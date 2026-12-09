using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace LauncherDoRafa;

/// <summary>Alguém com quem este PC se liga direto: o anfitrião com cada amigo, e cada amigo só com o anfitrião.</summary>
/// <param name="Key">32 bytes que o servidor sorteou para esta dupla e só ela conhece.</param>
public sealed record CoopPeer(int Seat, byte[] Key, IPEndPoint[] Addresses);

/// <summary>
/// A ligação direta do co-op (UDP), sem o servidor no meio. Cada PC descobre o próprio endereço na internet (STUN), o
/// servidor da sala entrega os endereços, e os dois lados mandam pacotes ao mesmo tempo: é o que abre a passagem nos
/// roteadores, sem configurar porta. Em algumas redes isso não funciona; <see cref="Send"/> devolve false, e o
/// <see cref="Coop"/> usa o servidor para aquela pessoa.
///
/// Pacote: "LDP1", um contador (8 bytes) e o conteúdo em AES-GCM com a chave da dupla. O contador só sobe: um pacote
/// repetido ou atrasado não vale. Conteúdo: [0, ouvindo você?] = sinal; [1, lugar, estado] = o estado de alguém da sala.
/// </summary>
public sealed class CoopDirect : IDisposable
{
    private const uint Magic = 0x3150444C; // "LDP1"
    private const int Header = 12, Tag = 16, MaxPacket = 1200;
    private const int LostMs = 4000, TickMs = 250, StunMs = 20_000, EagerMs = 30_000;
    public const int MaxAddresses = 8;
    private const uint StunCookie = 0x2112A442;
    private static readonly (string Host, int Port)[] StunServers = [("stun.cloudflare.com", 3478), ("stun.l.google.com", 19302)];

    private sealed class Link(CoopPeer peer, bool host) : IDisposable
    {
        public CoopPeer Peer = peer;
        public readonly AesGcm Aes = new(peer.Key, Tag);
        /// <summary>O lado de quem manda entra no nonce: os dois usam a mesma chave sem nunca repetir um.</summary>
        public readonly byte Mine = host ? (byte)1 : (byte)0;
        /// <summary>Começa no relógio: uma ligação refeita com a mesma chave continua acima da anterior.</summary>
        public ulong Out = (ulong)DateTime.UtcNow.Ticks;
        public ulong In;
        public IPEndPoint? Active;
        public long Heard = long.MinValue / 2, HeardMe = long.MinValue / 2, ActiveAt = long.MinValue / 2;
        public long Since = Environment.TickCount64, Probed;
        public bool Hears(long now) => now - Heard < LostMs;
        public bool Up(long now) => Active is not null && Hears(now) && now - HeardMe < LostMs;
        public void Dispose() => Aes.Dispose();
    }

    private readonly object _gate = new();
    private readonly Dictionary<int, Link> _links = [];
    private readonly Socket _socket;
    private readonly bool _v6, _stun, _loopback;
    private readonly CancellationTokenSource _cts = new();
    private readonly Action<int, int, byte[]> _state;
    private readonly Action<string[]> _addresses;
    private readonly byte[] _stunId = RandomNumberGenerator.GetBytes(12);
    private readonly Dictionary<AddressFamily, IPEndPoint> _public = [];
    private List<IPEndPoint> _stunAt = [];
    private string _told = "";
    private long _stunNext;
    private bool _host;

    /// <param name="state">Chegou um estado: (de quem veio a ligação, de quem é o estado, os bytes). Vem de outra thread.</param>
    /// <param name="addresses">Os endereços deste PC, para o servidor passar aos outros. Chamado quando mudam.</param>
    /// <param name="loopback">Só nos testes: aceita e oferece 127.0.0.1, e não usa a internet.</param>
    public CoopDirect(Action<int, int, byte[]> state, Action<string[]> addresses, bool loopback = false)
    {
        (_state, _addresses, _loopback, _stun) = (state, addresses, loopback, !loopback);
        try
        {
            _socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp) { DualMode = true };
            _socket.Bind(new IPEndPoint(IPAddress.IPv6Any, 0));
            _v6 = true;
        }
        catch (SocketException)
        {
            _socket?.Dispose(); // IPv6 desligado no Windows
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _socket.Bind(new IPEndPoint(IPAddress.Any, 0));
        }
        // sem isto, um "porta fechada" de um endereço faz o Windows dar erro na próxima leitura de todos
        if (OperatingSystem.IsWindows()) _socket.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null);
        _ = Task.Run(ReceiveAsync);
        _ = Task.Run(TickAsync);
    }

    private int Port => ((IPEndPoint)_socket.LocalEndPoint!).Port;

    /// <summary>Um endereço que pode ser de um jogador ("1.2.3.4:5000", "[2001:db8::1]:5000"), ou null.</summary>
    public static IPEndPoint? Parse(string? text, bool loopback = false)
    {
        if (text is not { Length: > 0 and < 60 } || !IPEndPoint.TryParse(text, out var e) || e.Port < 1024) return null;
        var a = e.Address.IsIPv4MappedToIPv6 ? e.Address.MapToIPv4() : e.Address;
        if (IPAddress.IsLoopback(a)) return loopback ? new IPEndPoint(a, e.Port) : null;
        if (a.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = a.GetAddressBytes();
            if (b[0] is 0 or >= 224 || (b[0] == 169 && b[1] == 254)) return null;
        }
        else if ((a.GetAddressBytes()[0] & 0xE0) != 0x20 && !a.IsIPv6UniqueLocal) return null; // só os da internet e os de rede privada
        return new IPEndPoint(a, e.Port);
    }

    /// <summary>Com quem se ligar agora. A mesma dupla (a mesma chave) continua ligada; quem saiu da lista cai.</summary>
    public void SetPeers(bool host, IReadOnlyCollection<CoopPeer> peers)
    {
        lock (_gate)
        {
            var fresh = false;
            foreach (var (seat, link) in _links.ToList())
            {
                if (host == _host && peers.Any(p => p.Seat == seat && p.Key.AsSpan().SequenceEqual(link.Peer.Key))) continue;
                link.Dispose();
                _links.Remove(seat);
            }
            _host = host;
            foreach (var p in peers)
            {
                if (_links.TryGetValue(p.Seat, out var link))
                {
                    if (!link.Peer.Addresses.SequenceEqual(p.Addresses)) link.Since = Environment.TickCount64; // endereço novo: insiste de novo
                    link.Peer = p;
                }
                else { _links[p.Seat] = new Link(p, host); fresh = true; }
            }
            if (fresh) _stunNext = 0; // o roteador pode ter esquecido a passagem: confere o endereço antes de tentar
        }
    }

    public bool Up(int seat)
    {
        lock (_gate) return _links.TryGetValue(seat, out var l) && l.Up(Environment.TickCount64);
    }

    /// <summary>Manda o estado de <paramref name="origin"/> para o lugar <paramref name="seat"/>. false = não há ligação direta.</summary>
    public bool Send(int seat, int origin, ReadOnlySpan<byte> state)
    {
        Span<byte> plain = stackalloc byte[2 + state.Length];
        (plain[0], plain[1]) = (1, (byte)origin);
        state.CopyTo(plain[2..]);
        lock (_gate)
        {
            if (!_links.TryGetValue(seat, out var l) || !l.Up(Environment.TickCount64)) return false;
            return Put(l, l.Active!, plain);
        }
    }

    /// <summary>Fecha o pacote e manda. Chamar com o _gate na mão.</summary>
    private bool Put(Link l, IPEndPoint to, ReadOnlySpan<byte> plain)
    {
        var b = new byte[Header + plain.Length + Tag];
        BinaryPrimitives.WriteUInt32LittleEndian(b, Magic);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(4), ++l.Out);
        l.Aes.Encrypt(Nonce(l.Mine, l.Out), plain, b.AsSpan(Header, plain.Length), b.AsSpan(Header + plain.Length), b.AsSpan(0, Header));
        return Raw(b, to);
    }

    private bool Raw(byte[] b, IPEndPoint to)
    {
        if (!_v6 && to.AddressFamily == AddressFamily.InterNetworkV6) return false;
        try
        {
            _socket.SendTo(b, _v6 && to.AddressFamily == AddressFamily.InterNetwork ? new IPEndPoint(to.Address.MapToIPv6(), to.Port) : to);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { return false; } // sem rota até esse endereço
    }

    private static byte[] Nonce(byte side, ulong counter)
    {
        var n = new byte[12];
        n[0] = side;
        BinaryPrimitives.WriteUInt64LittleEndian(n.AsSpan(4), counter);
        return n;
    }

    /// <summary>Chamar com o _gate na mão.</summary>
    private void Probe(Link l, IPEndPoint to, long now) => Put(l, to, [0, l.Hears(now) ? (byte)1 : (byte)0]);

    private async Task ReceiveAsync()
    {
        var buf = new byte[2048];
        var any = new IPEndPoint(_v6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var r = await _socket.ReceiveFromAsync(buf.AsMemory(), SocketFlags.None, any, _cts.Token);
                var from = (IPEndPoint)r.RemoteEndPoint;
                if (from.Address.IsIPv4MappedToIPv6) from = new IPEndPoint(from.Address.MapToIPv4(), from.Port);
                Got(buf.AsSpan(0, r.ReceivedBytes), from);
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { try { await Task.Delay(50, _cts.Token); } catch (OperationCanceledException) { return; } }
        }
    }

    private void Got(ReadOnlySpan<byte> b, IPEndPoint from)
    {
        if (GotStun(b, from)) return;
        if (b.Length is < Header + Tag + 2 or > MaxPacket || BinaryPrimitives.ReadUInt32LittleEndian(b) != Magic) return;
        var counter = BinaryPrimitives.ReadUInt64LittleEndian(b[4..]);
        var plain = new byte[b.Length - Header - Tag];
        int seat;
        lock (_gate)
        {
            // pelo endereço primeiro; se não, qual das (até 3) chaves abre
            Link? l = null;
            foreach (var x in _links.Values.OrderByDescending(x => from.Equals(x.Active)))
                if (Open(x, b, counter, plain)) { l = x; break; }
            if (l is null || counter <= l.In) return;
            var now = Environment.TickCount64;
            var first = !l.Hears(now);
            l.In = counter;
            l.Heard = now;
            // fica no mesmo caminho enquanto ele funciona (na mesma casa, o da rede local e o da internet chegam juntos)
            if (from.Equals(l.Active) || now - l.ActiveAt > 2000) { l.Active = from; l.ActiveAt = now; }
            if (plain[0] == 0)
            {
                if (plain[1] == 1) l.HeardMe = now;
                if (first || plain[1] == 0) Probe(l, from, now); // responde já: a ligação fecha sem esperar o próximo sinal
                return;
            }
            if (plain[0] != 1) return;
            l.HeardMe = now; // só manda estado quem está ouvindo
            seat = l.Peer.Seat;
        }
        _state(seat, plain[1], plain[2..]);
    }

    private static bool Open(Link l, ReadOnlySpan<byte> b, ulong counter, byte[] plain)
    {
        try
        {
            l.Aes.Decrypt(Nonce((byte)(1 - l.Mine), counter), b.Slice(Header, plain.Length), b[^Tag..], plain, b[..Header]);
            return true;
        }
        catch (CryptographicException) { return false; }
    }

    private async Task TickAsync()
    {
        try
        {
            while (true)
            {
                var now = Environment.TickCount64;
                bool ask;
                lock (_gate) { ask = now >= _stunNext; if (ask) _stunNext = now + StunMs; }
                if (ask) { Tell(); if (_stun) await AskStunAsync(); }
                lock (_gate)
                {
                    foreach (var l in _links.Values)
                    {
                        var up = l.Up(now);
                        // insiste no começo; depois, de vez em quando (a rede de um dos dois pode mudar)
                        if (now - l.Probed < (up ? 1000 : now - l.Since < EagerMs ? TickMs - 50 : 2000)) continue;
                        l.Probed = now;
                        if (up) { Probe(l, l.Active!, now); continue; }
                        foreach (var to in l.Peer.Addresses.Append(l.Hears(now) ? l.Active : null).OfType<IPEndPoint>().Distinct()) Probe(l, to, now);
                    }
                }
                await Task.Delay(TickMs, _cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    // ---------------------------------------------------------------- os endereços deste PC

    private async Task AskStunAsync()
    {
        if (_stunAt.Count == 0)
        {
            var found = new List<IPEndPoint>();
            foreach (var (host, port) in StunServers)
            {
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                    limit.CancelAfter(3000);
                    var all = await Dns.GetHostAddressesAsync(host, limit.Token);
                    foreach (var family in new[] { AddressFamily.InterNetwork, AddressFamily.InterNetworkV6 })
                        if (all.FirstOrDefault(a => a.AddressFamily == family) is { } ip) found.Add(new IPEndPoint(ip, port));
                }
                catch (Exception) when (!_cts.IsCancellationRequested) { /* sem este: o outro basta */ }
            }
            lock (_gate) _stunAt = found;
        }
        var q = new byte[20];
        q[1] = 1; // Binding Request
        BinaryPrimitives.WriteUInt32BigEndian(q.AsSpan(4), StunCookie);
        _stunId.CopyTo(q, 8);
        foreach (var to in _stunAt) Raw(q, to);
    }

    /// <summary>A resposta do STUN: o endereço com que este PC aparece na internet.</summary>
    private bool GotStun(ReadOnlySpan<byte> b, IPEndPoint from)
    {
        if (b.Length < 20 || b[0] != 1 || b[1] != 1 || BinaryPrimitives.ReadUInt32BigEndian(b[4..]) != StunCookie) return false;
        lock (_gate) if (!b.Slice(8, 12).SequenceEqual(_stunId) || !_stunAt.Contains(from)) return true;
        if (ReadStun(b) is not { } mine) return true;
        lock (_gate) _public[mine.AddressFamily] = mine;
        Tell();
        return true;
    }

    /// <summary>O XOR-MAPPED-ADDRESS (RFC 5389) de uma resposta, ou null.</summary>
    public static IPEndPoint? ReadStun(ReadOnlySpan<byte> b)
    {
        for (var at = 20; at + 4 <= b.Length;)
        {
            int type = BinaryPrimitives.ReadUInt16BigEndian(b[at..]), len = BinaryPrimitives.ReadUInt16BigEndian(b[(at + 2)..]);
            var v = b[(at + 4)..];
            if (len > v.Length) return null;
            if (type == 0x0020 && ((len == 8 && v[1] == 1) || (len == 20 && v[1] == 2)))
            {
                var ip = v[4..len].ToArray();
                for (var i = 0; i < ip.Length; i++) ip[i] ^= b[4 + i];
                return new IPEndPoint(new IPAddress(ip), BinaryPrimitives.ReadUInt16BigEndian(v[2..]) ^ (int)(StunCookie >> 16));
            }
            at += 4 + (len + 3) / 4 * 4;
        }
        return null;
    }

    private void Tell()
    {
        var list = new List<IPEndPoint>();
        lock (_gate) list.AddRange(_public.Values);
        if (_loopback) list.Add(new IPEndPoint(IPAddress.Loopback, Port));
        else
        {
            // os da rede local também: na mesma casa (ou num Radmin, Hamachi, ZeroTier, Tailscale) a ligação é por eles
            try
            {
                var local = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Count > 0)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                    .Where(a => _v6 || a.AddressFamily == AddressFamily.InterNetwork).ToList();
                list.AddRange(local.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => new IPEndPoint(a, Port)));
                list.AddRange(local.Where(a => a.AddressFamily == AddressFamily.InterNetworkV6 && !a.IsIPv6LinkLocal).Take(2).Select(a => new IPEndPoint(a, Port)));
            }
            catch (NetworkInformationException) { /* fica só o da internet */ }
        }
        var texts = list.Select(e => Parse(e.ToString(), _loopback)?.ToString()).OfType<string>().Distinct().Take(MaxAddresses).ToArray();
        var key = string.Join(' ', texts);
        lock (_gate)
        {
            if (key == _told) return;
            _told = key;
        }
        _addresses(texts);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _socket.Dispose();
        lock (_gate)
        {
            foreach (var l in _links.Values) l.Dispose();
            _links.Clear();
        }
    }
}
