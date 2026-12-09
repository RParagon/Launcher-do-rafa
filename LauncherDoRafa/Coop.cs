using System.IO.MemoryMappedFiles;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace LauncherDoRafa;

public enum CoopPhase { Off, Connecting, InRoom, Reconnecting, Failed }

/// <param name="Seat">O lugar na sala (0 a 3).</param>
/// <param name="InGame">O jogo dele está mandando a posição (com o LDR Menu ligado).</param>
/// <param name="Direct">Ligado direto a este PC (true) ou pelo servidor (false). null = não se liga a este PC (dois amigos se falam pelo anfitrião).</param>
public sealed record CoopPlayer(int Seat, string Name, bool Me, bool Host, bool InGame, bool? Direct = null);

/// <summary>
/// O co-op do LDR Menu, o lado do launcher: cria e entra nas salas (servidor-online/coop.py), liga este PC ao do anfitrião
/// (ou, sendo o anfitrião, aos dos amigos: <see cref="CoopDirect"/>) e serve de ponte entre a sala e o mod. O mod não usa a internet: ele e o launcher dividem 4 KB de memória (mods/zrox/lrafa-menu/src/
/// coop_proto.rs tem os mesmos números), e o launcher leva o estado do jogador para a sala e traz o dos amigos.
/// Uma sala por vez, fora da janela (trocar o idioma troca a janela, e a sala continua).
/// </summary>
public sealed class Coop
{
    public static readonly Coop Current = new();

    public const int MaxPlayers = 4;
    private const int StateSize = 576; // coop_proto.rs STATE_SIZE, coop.py TAMANHO
    private const int Protocol = 1;

    /// <summary>O estado mudou (pode vir de qualquer thread).</summary>
    public event Action? Changed;

    public CoopPhase Phase { get; private set; }
    /// <summary>O código da sala, ou "".</summary>
    public string Code { get; private set; } = "";
    /// <summary>Por que não deu (com Phase = Failed): cheia, nao_existe, versao, lotado.</summary>
    public string Error { get; private set; } = "";

    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private List<(int Seat, string Name)> _room = [];
    private int _me, _host;
    private readonly long[] _heard = new long[MaxPlayers];
    private readonly uint[] _times = new uint[MaxPlayers];
    private Shared? _shared;
    private CoopDirect? _direct;
    private ChannelWriter<(byte[] Data, WebSocketMessageType Type)>? _out;
    private byte[]? _addresses;
    private long _relayFull;

    /// <summary>Só nos testes, com vários launchers num PC: a memória dividida de cada um, e a ligação por 127.0.0.1.</summary>
    public string MemoryName { get; init; } = @"Local\LauncherDoRafa-coop-1";
    public static bool Loopback { get; set; }

    /// <summary>O servidor não tem vaga para quem está sem ligação direta (avisou há pouco).</summary>
    public bool RelayFull => Environment.TickCount64 - Interlocked.Read(ref _relayFull) < 12_000 && Interlocked.Read(ref _relayFull) != 0;

    public static bool Supported => OperatingSystem.IsWindows();

    // ---------------------------------------------------------------- código e link

    private const string Letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // coop.py LETRAS

    /// <summary>O código dentro do que a pessoa colou: só ele, o link da sala ou o launcherdorafa://. null = não tem.</summary>
    public static string? ParseCode(string? text)
    {
        var s = (text ?? "").Trim();
        if (s.Length > 300) return null;
        var m = Regex.Match(s, @"(?:^|/coop/|//coop/)([A-Za-z0-9]{6})/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!m.Success) return null;
        var code = m.Groups[1].Value.ToUpperInvariant();
        return code.All(Letters.Contains) ? code : null;
    }

    /// <summary>O código de um "launcherdorafa://coop/CODIGO" (o botão da página do convite). Nada mais passa.</summary>
    public static string? ParseInvite(string? arg) =>
        arg is { Length: < 60 } && arg.StartsWith(Scheme + "://coop/", StringComparison.OrdinalIgnoreCase) ? ParseCode(arg) : null;

    public static string Link(Config cfg, string code) => $"{cfg.OnlineUrl.TrimEnd('/')}/coop/{code}";

    // ---------------------------------------------------------------- o link que abre o launcher

    private const string Scheme = "launcherdorafa";
    private static string InviteFile => Path.Combine(Settings.Dir, "convite-coop.txt");

    /// <summary>
    /// Registra o launcherdorafa:// neste usuário do Windows (HKCU, sem administrador), apontando para este .exe: é o que
    /// faz o botão da página do convite abrir o launcher. Só grava se mudou (o .exe foi para outra pasta).
    /// </summary>
    public static void RegisterLink()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null || !Path.GetFileName(exe).StartsWith("LauncherDoRafa", StringComparison.OrdinalIgnoreCase)) return; // "dotnet run", a prévia
            if (exe.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return; // de dentro do .zip: some depois
            var command = $"\"{exe}\" \"%1\"";
            using var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey($@"Software\Classes\{Scheme}");
            using var cmd = root.CreateSubKey(@"shell\open\command");
            if (cmd.GetValue("") as string == command) return;
            root.SetValue("", "URL:Launcher do Rafa");
            root.SetValue("URL Protocol", "");
            cmd.SetValue("", command);
        }
        catch { /* sem permissão: o código digitado funciona do mesmo jeito */ }
    }

    /// <summary>Guarda o convite com que o launcher foi aberto, para a janela (desta instância ou da que já roda) pegar.</summary>
    public static void SaveInvite(string[] args)
    {
        if (args.Select(ParseInvite).FirstOrDefault(c => c is not null) is not { } code) return;
        try { Directory.CreateDirectory(Settings.Dir); File.WriteAllText(InviteFile, code); }
        catch { /* sem como guardar: a pessoa digita o código */ }
    }

    /// <summary>O convite esperando (some ao ler). null = nenhum.</summary>
    public static string? TakeInvite()
    {
        try
        {
            if (!File.Exists(InviteFile)) return null;
            var fresh = DateTime.UtcNow - File.GetLastWriteTimeUtc(InviteFile) < TimeSpan.FromMinutes(10);
            var code = ParseCode(File.ReadAllText(InviteFile));
            File.Delete(InviteFile);
            return fresh ? code : null;
        }
        catch { return null; }
    }

    // ---------------------------------------------------------------- sala

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

    /// <summary>Cria uma sala e entra nela como anfitrião. Devolve "" ou o motivo (lotado, muitas, internet).</summary>
    public async Task<string> CreateAsync(Config cfg, string name)
    {
        try
        {
            using var body = new StringContent("{}", Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync(cfg.OnlineUrl.TrimEnd('/') + "/coop", body);
            if (resp.StatusCode == HttpStatusCode.TooManyRequests) return "muitas";
            if (resp.StatusCode == HttpStatusCode.ServiceUnavailable) return "lotado";
            if (!resp.IsSuccessStatusCode) return "internet";
            using var doc = await resp.Content.ReadFromJsonAsync<JsonDocument>();
            var code = ParseCode(doc!.RootElement.GetProperty("codigo").GetString());
            if (code is null) return "internet";
            Join(cfg, code, name, doc.RootElement.GetProperty("chave").GetString() ?? "");
            return "";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { return "internet"; }
    }

    public void Join(Config cfg, string code, string name, string key = "")
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            _cts?.Cancel();
            _cts = cts = new CancellationTokenSource();
            _room = [];
            Array.Clear(_heard);
            Code = code;
            Error = "";
            Phase = CoopPhase.Connecting;
            _direct?.Dispose();
            _addresses = null;
            _out = null;
            Interlocked.Exchange(ref _relayFull, 0);
            try { _direct = new CoopDirect((via, origin, state) => Route(via, origin, state, cts.Token), list => TellAddresses(list, cts.Token), Loopback); }
            catch (System.Net.Sockets.SocketException) { _direct = null; }
            try { _shared ??= new Shared(MemoryName); }
            catch { _shared = null; } // sem a memória dividida: a sala funciona, o jogo não aparece (WaitingGame diz)
            _shared?.Leave();
        }
        QuietMode.KeepResponsive = true;
        Changed?.Invoke();
        var baseUrl = cfg.OnlineUrl.TrimEnd('/');
        var ws = new Uri((baseUrl.StartsWith("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws") + baseUrl[baseUrl.IndexOf("://", StringComparison.Ordinal)..] + $"/coop/{code}/ws");
        _ = Task.Run(() => RunAsync(ws, name, key, cts.Token));
        _ = Task.Run(() => PumpAsync(cts.Token));
    }

    public void Leave() => End(CoopPhase.Off, "", null);

    /// <summary>Encerra a sala. Com <paramref name="only"/>, só se a sala atual ainda for a dele.</summary>
    private void End(CoopPhase phase, string error, CancellationToken? only)
    {
        lock (_gate)
        {
            if (only is { } t && (_cts is null || _cts.Token != t)) return;
            _cts?.Cancel();
            _cts = null;
            _direct?.Dispose();
            _direct = null;
            _out = null;
            _room = [];
            Phase = phase;
            Error = error;
            if (phase == CoopPhase.Off) Code = "";
            _shared?.Leave();
        }
        QuietMode.KeepResponsive = false;
        Changed?.Invoke();
    }

    /// <summary>Quem está na sala agora.</summary>
    public List<CoopPlayer> Players()
    {
        lock (_gate)
            return _room.Select(p => new CoopPlayer(p.Seat, p.Name, p.Seat == _me, p.Seat == _host,
                p.Seat == _me ? GameConnected : _heard[p.Seat] != 0 && Environment.TickCount64 - _heard[p.Seat] < 6000,
                p.Seat != _me && (_me == _host || p.Seat == _host) ? _direct?.Up(p.Seat) ?? false : null)).ToList();
    }

    /// <summary>O LDR Menu deste PC está ligado nesta sala (o jogo aberto, com o personagem no mapa).</summary>
    public bool GameConnected => _shared is { } s && s.GameAlive;

    private async Task RunAsync(Uri url, string name, string key, CancellationToken ct)
    {
        // o mesmo número em toda reconexão: o servidor tira a conexão velha em vez de pôr um fantasma na sala
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var hello = JsonSerializer.SerializeToUtf8Bytes(new { v = Protocol, nome = name, chave = key, id });
        var wait = 1;
        while (!ct.IsCancellationRequested)
        {
            string? error = null;
            using (var ws = new ClientWebSocket())
            using (var link = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                ws.Options.KeepAliveInterval = TimeSpan.Zero; // a ponte manda o sinal dela
                ws.Options.CollectHttpResponseDetails = true;
                try
                {
                    using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        connect.CancelAfter(TimeSpan.FromSeconds(12));
                        await ws.ConnectAsync(url, connect.Token);
                        await ws.SendAsync(hello, WebSocketMessageType.Text, true, connect.Token);
                    }
                    var queue = Channel.CreateBounded<(byte[], WebSocketMessageType)>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
                    lock (_gate)
                    {
                        if (ct.IsCancellationRequested) return;
                        _out = queue.Writer;
                        if (_addresses is { } mine) _out.TryWrite((mine, WebSocketMessageType.Text));
                    }
                    var send = SendAsync(ws, queue.Reader, link.Token);
                    var receive = ReceiveAsync(ws, () => wait = 1, ct, link.Token);
                    await Task.WhenAny(send, receive);
                    link.Cancel(); // uma das duas acabou: a outra também
                    try { error = await receive; } catch { /* caiu: conecta de novo */ }
                    try { await send; } catch { /* idem */ }
                }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    if (ws.HttpStatusCode == HttpStatusCode.ServiceUnavailable) error = "lotado";
                }
                catch { return; }
            }
            if (ct.IsCancellationRequested) return;
            // "lotado" numa reconexão passa (os outros também estão voltando); na entrada, conta para a pessoa
            if (error is not null && (error != "lotado" || Phase == CoopPhase.Connecting)) { End(CoopPhase.Failed, error, ct); return; }
            lock (_gate)
            {
                if (ct.IsCancellationRequested) return;
                _out = null;
                if (Phase == CoopPhase.InRoom) Phase = CoopPhase.Reconnecting;
            }
            Changed?.Invoke();
            try { await Task.Delay(TimeSpan.FromSeconds(wait), ct); } catch (OperationCanceledException) { return; }
            wait = Math.Min(15, wait * 2);
        }
    }

    /// <summary>Um por vez (é a regra do WebSocket), e um sinal a cada 10 s sem nada a dizer.</summary>
    private static async Task SendAsync(ClientWebSocket ws, ChannelReader<(byte[] Data, WebSocketMessageType Type)> queue, CancellationToken ct)
    {
        while (true)
        {
            (byte[] Data, WebSocketMessageType Type) m;
            using (var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                quiet.CancelAfter(10_000);
                try { m = await queue.ReadAsync(quiet.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { m = ("{}"u8.ToArray(), WebSocketMessageType.Text); }
            }
            await ws.SendAsync(m.Data, m.Type, true, ct);
        }
    }

    // ---------------------------------------------------------------- quem passa o quê para quem

    /// <summary>O estado do jogador, do mod para a sala. Corre enquanto durar a sala: com o servidor fora do ar, a ligação direta continua.</summary>
    private async Task PumpAsync(CancellationToken ct)
    {
        var last = 0u;
        var state = new byte[StateSize];
        try
        {
            while (true)
            {
                await Task.Delay(20, ct);
                if (Phase is CoopPhase.InRoom or CoopPhase.Reconnecting && _shared is { } s && s.ReadMine(state, ref last)) Route(Mine, _me, state, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private const int Mine = -1, Server = -2;

    /// <summary>
    /// A partida roda no PC do anfitrião: cada amigo manda o seu estado só para ele, e ele passa o de cada um aos outros.
    /// Cada trecho vai pela ligação direta; sem ela, pelo servidor.
    /// </summary>
    /// <param name="via">De onde veio: <see cref="Mine"/>, <see cref="Server"/> ou o lugar de quem mandou pela ligação direta.</param>
    private void Route(int via, int origin, byte[] state, CancellationToken room)
    {
        if (origin is < 0 or >= MaxPlayers || state.Length != StateSize) return;
        lock (_gate)
        {
            if (room.IsCancellationRequested || _direct is not { } direct) return;
            var hosting = _me == _host;
            if (via != Mine)
            {
                // um amigo só fala por si; o anfitrião, por todos
                if (origin == _me || (via >= 0 && (hosting ? origin != via : via != _host)) || !Deliver(origin, state)) return;
                if (!hosting) return;
            }
            var missing = 0;
            foreach (var (seat, _) in _room)
                if (seat != _me && seat != origin && (hosting || seat == _host) && !direct.Send(seat, origin, state)) missing |= 1 << seat;
            if (missing != 0) _out?.TryWrite(([(byte)missing, (byte)origin, .. state], WebSocketMessageType.Binary));
        }
    }

    /// <summary>Entrega ao mod o estado de um amigo. false = velho (na troca de caminho, o mais lento chega depois) ou de quem não está na sala.</summary>
    private bool Deliver(int seat, byte[] state)
    {
        if (!_room.Any(p => p.Seat == seat)) return false;
        var now = Environment.TickCount64;
        var time = BitConverter.ToUInt32(state, 8); // coop_proto.rs: o relógio de quem mandou
        if (_heard[seat] != 0 && now - _heard[seat] < 2000 && (int)(time - _times[seat]) <= 0) return false;
        (_heard[seat], _times[seat]) = (now, time);
        _shared?.WriteState(seat, state);
        return true;
    }

    private void TellAddresses(string[] list, CancellationToken room)
    {
        lock (_gate)
        {
            if (room.IsCancellationRequested) return;
            _addresses = JsonSerializer.SerializeToUtf8Bytes(new { tipo = "enderecos", lista = list });
            _out?.TryWrite((_addresses, WebSocketMessageType.Text));
        }
    }

    /// <summary>Com quem se ligar direto, da mensagem da sala: quem veio com a chave da dupla.</summary>
    private static List<CoopPeer> ReadPeers(JsonElement players)
    {
        var list = new List<CoopPeer>();
        foreach (var p in players.EnumerateArray())
        {
            if (!p.TryGetProperty("par", out var par) || par.GetString() is not { Length: 64 } hex || !hex.All(char.IsAsciiHexDigit)) continue;
            var at = p.TryGetProperty("enderecos", out var e) && e.ValueKind == JsonValueKind.Array
                ? e.EnumerateArray().Take(CoopDirect.MaxAddresses).Select(a => CoopDirect.Parse(a.GetString(), Loopback)).OfType<IPEndPoint>().ToArray() : [];
            list.Add(new CoopPeer(p.GetProperty("lugar").GetInt32(), Convert.FromHexString(hex), at));
        }
        return list;
    }

    /// <summary>O que vem da sala. Devolve o erro que o servidor deu, ou null se a conexão só fechou.</summary>
    private async Task<string?> ReceiveAsync(ClientWebSocket ws, Action joined, CancellationToken room, CancellationToken ct)
    {
        var buf = new byte[8192];
        while (true)
        {
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct);
            quiet.CancelAfter(TimeSpan.FromSeconds(35)); // o servidor manda a sala a cada 10 s
            var n = 0;
            ValueWebSocketReceiveResult r;
            do
            {
                if (n == buf.Length) return null; // maior que qualquer mensagem do servidor
                r = await ws.ReceiveAsync(buf.AsMemory(n), quiet.Token);
                n += r.Count;
            } while (!r.EndOfMessage);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            if (r.MessageType == WebSocketMessageType.Binary)
            {
                if (n == StateSize + 1) Route(Server, buf[0], buf[1..n], room);
                continue;
            }
            using var doc = JsonDocument.Parse(buf.AsMemory(0, n));
            var m = doc.RootElement;
            switch (m.GetProperty("tipo").GetString())
            {
                case "sem_repasse": Interlocked.Exchange(ref _relayFull, Environment.TickCount64); break;
                case "erro": return m.GetProperty("erro").GetString() ?? "internet";
                case "sala":
                    var list = m.GetProperty("jogadores").EnumerateArray()
                        .Select(p => (Seat: p.GetProperty("lugar").GetInt32(), Name: p.GetProperty("nome").GetString() ?? ""))
                        .Where(p => p.Seat is >= 0 and < MaxPlayers).ToList();
                    int me = Math.Clamp(m.GetProperty("voce").GetInt32(), 0, MaxPlayers - 1), host = Math.Clamp(m.GetProperty("anfitriao").GetInt32(), 0, MaxPlayers - 1);
                    var peers = ReadPeers(m.GetProperty("jogadores"));
                    bool changed;
                    lock (_gate)
                    {
                        if (room.IsCancellationRequested) return null;
                        changed = Phase != CoopPhase.InRoom || me != _me || host != _host || !list.SequenceEqual(_room);
                        (_room, _me, _host, Phase) = (list, me, host, CoopPhase.InRoom);
                        _direct?.SetPeers(me == host, peers);
                        _shared?.WriteRoom(Code, me, host, list);
                    }
                    joined();
                    if (changed) Changed?.Invoke();
                    break;
            }
        }
    }

    /// <summary>
    /// A memória dividida com o mod. Os deslocamentos são os de coop_proto.rs. Cada bloco tem um contador: ímpar enquanto
    /// alguém escreve; quem lê confere que ele não mudou no meio.
    /// </summary>
    private sealed class Shared
    {
        private const int Size = 4096, AtMagic = 0, AtBeat = 4, AtRoom = 8, AtMe = 12, AtHost = 16, AtCode = 24,
            AtModBeat = 64, AtMineSeq = 68, AtMine = 72, AtFriends = 1024, Stride = 768,
            FSeq = 0, FHere = 4, FCount = 8, FName = 16, FNameLen = 88, FState = 104;
        private const uint Magic = 0x3143444C; // "LDC1"

        private readonly MemoryMappedFile _file;
        private readonly MemoryMappedViewAccessor _v;
        private readonly Timer _timer;
        private uint _beat, _modBeat, _roomId = (uint)Random.Shared.Next(1, int.MaxValue);
        private long _modSeen;
        private readonly string[] _names = new string[MaxPlayers];

        public Shared(string name)
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            _file = MemoryMappedFile.CreateOrOpen(name, Size);
            _v = _file.CreateViewAccessor(0, Size);
            _v.Write(AtMagic, Magic);
            _modBeat = _v.ReadUInt32(AtModBeat);
            _timer = new Timer(_ => Beat(), null, 0, 500);
        }

        private void Beat()
        {
            _v.Write(AtBeat, ++_beat);
            var mod = _v.ReadUInt32(AtModBeat);
            if (mod == _modBeat) return;
            _modBeat = mod;
            Volatile.Write(ref _modSeen, Environment.TickCount64);
        }

        public bool GameAlive => Volatile.Read(ref _modSeen) is var t and not 0 && Environment.TickCount64 - t < 5000;

        public void Leave()
        {
            _v.Write(AtRoom, 0u);
            for (var i = 0; i < MaxPlayers; i++) WriteFriend(i, false, "");
            if (++_roomId == 0) _roomId = 1;
        }

        public void WriteRoom(string code, int me, int host, List<(int Seat, string Name)> list)
        {
            var c = new byte[8];
            Encoding.ASCII.GetBytes(code, c);
            _v.WriteArray(AtCode, c, 0, c.Length);
            _v.Write(AtMe, me);
            _v.Write(AtHost, host);
            for (var i = 0; i < MaxPlayers; i++)
            {
                var name = list.Where(p => p.Seat == i && i != me).Select(p => p.Name).FirstOrDefault();
                WriteFriend(i, name is not null, name ?? "");
            }
            Thread.MemoryBarrier();
            _v.Write(AtRoom, _roomId); // por último: o mod só olha o resto com a sala aberta
        }

        private void WriteFriend(int i, bool here, string name)
        {
            var key = here ? "+" + name : "";
            if (_names[i] == key) return;
            _names[i] = key;
            var text = new byte[FNameLen];
            Encoding.UTF8.GetEncoder().Convert(name, text.AsSpan(0, FNameLen - 1), true, out _, out _, out _); // corta em letra inteira
            Write(i, at =>
            {
                _v.Write(at + FHere, here ? 1 : 0);
                _v.WriteArray(at + FName, text, 0, text.Length);
            });
        }

        public void WriteState(int i, ReadOnlySpan<byte> state)
        {
            var copy = state.ToArray();
            Write(i, at =>
            {
                _v.WriteArray(at + FState, copy, 0, copy.Length);
                _v.Write(at + FCount, _v.ReadUInt32(at + FCount) + 1);
            });
        }

        private void Write(int i, Action<int> body)
        {
            var at = AtFriends + i * Stride;
            var seq = _v.ReadUInt32(at + FSeq) & ~1u;
            _v.Write(at + FSeq, seq + 1);
            Thread.MemoryBarrier();
            body(at);
            Thread.MemoryBarrier();
            _v.Write(at + FSeq, seq + 2);
        }

        /// <summary>O estado do jogador, se o mod escreveu um novo desde <paramref name="last"/>.</summary>
        public bool ReadMine(byte[] state, ref uint last)
        {
            var seq = _v.ReadUInt32(AtMineSeq);
            if ((seq & 1) != 0 || seq == last || !GameAlive) return false;
            Thread.MemoryBarrier();
            _v.ReadArray(AtMine, state, 0, StateSize);
            Thread.MemoryBarrier();
            if (_v.ReadUInt32(AtMineSeq) != seq) return false;
            last = seq;
            return true;
        }
    }
}
