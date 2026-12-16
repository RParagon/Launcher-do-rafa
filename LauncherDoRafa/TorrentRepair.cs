using System.Net;
using MonoTorrent;
using MonoTorrent.Client;
using MonoTorrent.PieceWriter;
using ReusableTasks;

namespace LauncherDoRafa;

/// <summary>
/// Corrige os arquivos de dados do jogo (.rpf e .ttpf) pelo torrent do jogo (GTA6.Xbox.v1.0.2.1.torrent, nos EXTRAS do
/// painel): confere pedaço por pedaço (o hash do próprio torrent) só os arquivos suspeitos e baixa só os pedaços que não
/// batem. Um appdata0.rpf que falta (report #194: a queda em +0x2237178) são 16 MB; um levels.rpf com um bloco zerado,
/// só os pedaços zerados, não os 76 GB.
///
/// Com calma para não perder nada:
/// - só a pasta com o game_scarlett_master.exe 1.0.2.1 (a do torrent): outra versão não é misturada;
/// - as DLLs, o .exe e o MicrosoftGame.Config da raiz nunca são tocados (o truekeys troca uma DLL; o CORRIGIR do
///   GameRepair cuida delas);
/// - um arquivo maior do que o do torrent (outra cópia) não é mexido nem cortado;
/// - nada é apagado, movido ou cortado: só os pedaços que não batem são regravados, com o que veio do torrent;
/// - um pedaço que divide espaço com outro arquivo (o fim de um e o começo do outro) fica na memória até o hash dele
///   bater, e aí só a parte do arquivo escolhido vai para o disco (SafeWriter): o vizinho não recebe nada;
/// - o progresso da retomada fica numa pasta própria (torrent-reparo), separado do download de presentes.
/// </summary>
public static class TorrentRepair
{
    public const string AppData0 = "appdata0.rpf";

    /// <summary>De onde vêm os torrents (nos testes dá para trocar).</summary>
    public static Func<IReadOnlyList<TorrentSource>> SourcesProvider { get; set; } = () => TorrentDownloads.Sources;

    // object, não Torrent: um campo do tipo da biblioteca faria a classe toda depender de a DLL dela carregar (painel,
    // 25/11 a 02/12: "Could not load MonoTorrent.Client" em 19 PCs). Assim o Available só diz "não" nesses PCs.
    private static string? _cachedKey;
    private static object? _cachedTorrent;

    /// <summary>O torrent do jogo: o que tem o appdata0.rpf na raiz. null = nenhum (painel fora, sem a receita).</summary>
    public static Torrent? GameTorrent()
    {
        foreach (var s in SourcesProvider())
        {
            if (s.TorrentBytes is null) continue;
            if (_cachedKey == s.Key && _cachedTorrent is Torrent c) return c;
            try
            {
                var t = Torrent.Load(s.TorrentBytes);
                if (t.Files.Any(f => Norm(f.Path).Equals(AppData0, StringComparison.OrdinalIgnoreCase)))
                {
                    (_cachedKey, _cachedTorrent) = (s.Key, t);
                    return t;
                }
            }
            catch { /* .torrent que não abre: ignora */ }
        }
        return null;
    }

    /// <summary>Dá para corrigir pelo torrent (tem a receita do jogo e a biblioteca carrega)?</summary>
    public static bool Available
    {
        get
        {
            try { return HasGameTorrent(); }
            catch { return false; } // a DLL do MonoTorrent não carregou
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool HasGameTorrent() => GameTorrent() is not null;

    /// <summary>Caminho do torrent com "/" (a biblioteca usa o separador do sistema).</summary>
    public static string Norm(string path) => path.Replace('\\', '/').TrimStart('/');

    /// <summary>
    /// Arquivo que o torrent pode corrigir: tudo, menos o que fica na raiz e é programa (.dll, .exe) ou o
    /// MicrosoftGame.Config (o truekeys troca uma DLL; essas o GameRepair confere pela SHA-256).
    /// </summary>
    public static bool Repairable(string rel)
    {
        rel = Norm(rel);
        if (rel.Contains('/')) return !rel.Split('/').Any(p => p is ".." or ".");
        var ext = Path.GetExtension(rel);
        return !ext.Equals(".dll", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)
               && !rel.Equals("MicrosoftGame.Config", StringComparison.OrdinalIgnoreCase);
    }

    public enum Why { Missing, Short, Header, Check }

    /// <param name="Expected">O tamanho no torrent.</param>
    /// <param name="Have">O tamanho na pasta (null = falta).</param>
    public sealed record Suspect(string Rel, long Expected, long? Have, Why Why)
    {
        /// <summary>O que falta com certeza (o resto do arquivo pode ter pedaços ruins também).</summary>
        public long MissingBytes => Math.Max(0, Expected - (Have ?? 0));
    }

    /// <param name="Files">Os que vão ser conferidos e corrigidos.</param>
    /// <param name="Larger">Maiores que os do torrent (outra cópia): não são mexidos.</param>
    public sealed record Plan(List<Suspect> Files, List<string> Larger)
    {
        public long MissingBytes => Files.Sum(f => f.MissingBytes);
        /// <summary>O quanto será lido para conferir (o tamanho dos arquivos que já estão na pasta).</summary>
        public long CheckBytes => Files.Sum(f => f.Have ?? 0);
    }

    /// <summary>
    /// O que conferir. <paramref name="all"/>: todos os arquivos de dados (a queda em +0x1ce6e13 não diz qual). Senão, só os
    /// suspeitos: os que faltam, os menores do que deviam (download cortado), os .rpf sem o "9FPR" no começo e sempre o
    /// appdata0.rpf (8 KB; é ele a queda em +0x2237178). null = sem o torrent do jogo.
    /// </summary>
    public static Plan? PlanFor(string gameDir, bool all)
    {
        if (GameTorrent() is not { } t) return null;
        var files = new List<Suspect>();
        var larger = new List<string>();
        var anyGoodHeader = false;
        var headerBad = new List<Suspect>();
        foreach (var f in t.Files)
        {
            var rel = Norm(f.Path);
            if (f.Length <= 0 || !Repairable(rel)) continue;
            var full = Path.Combine(gameDir, rel.Replace('/', Path.DirectorySeparatorChar));
            FileInfo info;
            try { info = new FileInfo(full); } catch { continue; }
            if (!info.Exists) { files.Add(new(rel, f.Length, null, Why.Missing)); continue; }
            if (GameLocator.CloudOnly(info.Attributes)) continue; // só na nuvem do OneDrive: ler baixaria tudo (o aviso do OneDrive diz)
            if (info.Length > f.Length) { larger.Add(rel); continue; }
            if (info.Length < f.Length) { files.Add(new(rel, f.Length, info.Length, Why.Short)); continue; }
            if (rel.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
            {
                switch (RpfHeader(full))
                {
                    case true: anyGoodHeader = true; break;
                    case false: headerBad.Add(new(rel, f.Length, info.Length, Why.Header)); continue;
                }
            }
            if (all || rel.Equals(AppData0, StringComparison.OrdinalIgnoreCase)) files.Add(new(rel, f.Length, info.Length, Why.Check));
        }
        // nenhum .rpf com o começo certo: outro formato de cópia, o começo não diz nada (mas o hash do torrent diz)
        files.AddRange(headerBad.Select(s => anyGoodHeader ? s : s with { Why = Why.Check }));
        return new Plan(files, larger);
    }

    /// <summary>O .rpf começa com "9FPR"? null = não deu para ler.</summary>
    public static bool? RpfHeader(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 16);
            Span<byte> h = stackalloc byte[4];
            return fs.Read(h) == 4 && h[0] == (byte)'9' && h[1] == (byte)'F' && h[2] == (byte)'P' && h[3] == (byte)'R';
        }
        catch { return null; }
    }

    /// <summary>Por que não dá para usar o torrent nesta pasta (null = dá).</summary>
    public static string? Refusal(string gameDir)
    {
        if (!File.Exists(Path.Combine(gameDir, "game_scarlett_master.exe")))
            return Tr.T("Esta pasta não tem o game_scarlett_master.exe: não é a pasta do jogo, e nada foi mexido.");
        var check = GameHashCheck.Check(gameDir);
        if (check is not null && check.Different.Contains("game_scarlett_master.exe", StringComparer.OrdinalIgnoreCase))
            return Tr.T("O game_scarlett_master.exe desta pasta é de outra versão do jogo (não a 1.0.2.1). O torrent do launcher é da 1.0.2.1, e misturar as versões estragaria a pasta: nada foi mexido.");
        return null;
    }

    public sealed record Status(bool Checking, double Percent, long DownRate, int Peers, long Left);

    /// <param name="Fixed">Arquivos que tinham pedaços errados ou faltando e agora batem com o torrent.</param>
    /// <param name="AlreadyOk">Conferidos e já estavam certos.</param>
    public sealed record Result(List<string> Fixed, List<string> AlreadyOk);

    /// <summary>Para os testes: fontes conhecidas (sem a internet, a DHT e os trackers), o tempo sem fontes e a pasta do cache.</summary>
    public sealed record Options(IReadOnlyList<IPEndPoint>? Peers = null, bool Network = true, TimeSpan? NoSources = null, string? CacheDir = null);

    /// <summary>
    /// Confere os arquivos (só os pedaços deles) e baixa do torrent o que não bate, gravando só nesses arquivos. Lança
    /// exceção com a mensagem para a tela se não der (sem fontes, sem espaço, outra versão).
    /// </summary>
    public static Task<Result> RepairAsync(string gameDir, IReadOnlyCollection<string> rels, IProgress<Status>? progress, CancellationToken ct) =>
        RepairAsync(gameDir, rels, progress, new Options(), ct);

    public static async Task<Result> RepairAsync(string gameDir, IReadOnlyCollection<string> rels, IProgress<Status>? progress, Options opt, CancellationToken ct)
    {
        var torrent = GameTorrent() ?? throw new InvalidOperationException(Tr.T("O torrent do jogo não está disponível agora (o painel do launcher não respondeu). Tente de novo daqui a pouco."));
        gameDir = Path.GetFullPath(gameDir);
        var root = gameDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var wanted = new HashSet<string>(rels.Select(Norm).Where(Repairable), StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0) return new Result([], []);

        // os caminhos dos escolhidos (dentro da pasta do jogo, sempre) e o espaço que falta
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var absent = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // os que faltam: se não chegar nada deles, não deixa um vazio no lugar
        long need = 0;
        foreach (var f in torrent.Files.Where(f => f.Length > 0 && wanted.Contains(Norm(f.Path))))
        {
            var full = Path.GetFullPath(Path.Combine(gameDir, Norm(f.Path).Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
            var have = File.Exists(full) ? new FileInfo(full).Length : 0;
            if (have > f.Length) continue; // outra cópia: não mexe (o PlanFor já tira)
            need += f.Length - have;
            allowed.Add(full);
            if (!File.Exists(full)) absent.Add(full);
        }
        if (allowed.Count == 0) return new Result([], []);
        try
        {
            var free = new DriveInfo(Path.GetPathRoot(gameDir)!).AvailableFreeSpace;
            if (free < need + (256L << 20))
                throw new IOException(Tr.F("Falta espaço no disco da pasta do jogo: precisa de {0} livres para corrigir.", Fmt(need + (256L << 20))));
        }
        catch (ArgumentException) { /* disco que não dá para conferir: segue */ }

        var cache = opt.CacheDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LauncherDoRafa", "torrent-reparo");
        Directory.CreateDirectory(cache);
        SafeWriter? writer = null;
        var factories = Factories.Default.WithPieceWriterCreator(max => writer = new SafeWriter(new DiskWriter(max), allowed));
        var port = opt.Network ? TorrentDownloads.FreePort() : 0;
        var engine = new ClientEngine(new EngineSettingsBuilder
        {
            CacheDirectory = cache,
            AutoSaveLoadFastResume = false,        // confere de novo a cada vez: o que vale é o que está no disco agora
            AutoSaveLoadMagnetLinkMetadata = false,
            AutoSaveLoadDhtCache = opt.Network,
            AllowPortForwarding = opt.Network,
            AllowLocalPeerDiscovery = opt.Network,
            DhtEndPoint = opt.Network ? new IPEndPoint(IPAddress.Any, port) : null,
            ListenEndPoints = opt.Network
                ? new Dictionary<string, IPEndPoint> { ["ipv4"] = new(IPAddress.Any, port), ["ipv6"] = new(IPAddress.IPv6Any, port) }
                : new Dictionary<string, IPEndPoint>(),
            UsePartialFiles = false,               // nada de ".!mt": o arquivo continua com o nome dele
            DiskCacheBytes = 0,                    // tudo passa pelo SafeWriter na hora
            MaximumHalfOpenConnections = 40,
            MaximumConnections = 300,
            ConnectionTimeout = TimeSpan.FromSeconds(8),
            MaximumUploadRate = 256 * 1024,
        }.ToSettings(), factories);

        TorrentManager? manager = null;
        try
        {
            manager = await engine.AddAsync(torrent, gameDir, new TorrentSettingsBuilder
            {
                CreateContainingDirectory = false,
                AllowDht = opt.Network,
                AllowPeerExchange = true,
                MaximumConnections = 200,
                UploadSlots = 4,
            }.ToSettings());
            var w = writer ?? throw new InvalidOperationException("SafeWriter");
            w.Attach(manager);

            // confere que o torrent cai na pasta do jogo do jeito esperado; o resto fica de fora (nem é conferido)
            var selected = new List<ITorrentManagerFile>();
            foreach (var f in manager.Files)
            {
                var full = Path.GetFullPath(f.FullPath);
                if (allowed.Contains(full) && f.Length > 0) selected.Add(f);
                else await manager.SetFilePriorityAsync(f, Priority.DoNotDownload);
            }
            if (selected.Count != allowed.Count)
                throw new InvalidOperationException(Tr.T("Os arquivos do torrent não caem na pasta do jogo como esperado: nada foi mexido."));

            // 1) confere só os pedaços desses arquivos
            // (os pedaços dos outros arquivos passam na hora, sem ler: contam também)
            var toHash = manager.Torrent!.PieceCount;
            var hashed = 0;
            manager.PieceHashed += (_, e) => { if (manager.State == TorrentState.Hashing) Interlocked.Increment(ref hashed); };
            var hashing = manager.HashCheckAsync(autoStart: false);
            while (!hashing.IsCompleted)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(new Status(true, Math.Min(100, 100.0 * Volatile.Read(ref hashed) / Math.Max(1, toHash)), 0, 0, 0));
                await Task.WhenAny(hashing, Task.Delay(400, ct));
            }
            await hashing;
            var okBefore = selected.Where(f => f.BitField.AllTrue).ToList();
            if (okBefore.Count == selected.Count)
                return new Result([], selected.Select(f => Norm(f.Path)).ToList());

            // 2) baixa só o que não bateu
            long Left() => selected.Sum(f => Math.Min(f.Length, (long)(f.BitField.Length - f.BitField.TrueCount) * manager.Torrent!.PieceLength));
            var startLeft = Math.Max(1, Left());
            await manager.StartAsync();
            foreach (var p in opt.Peers ?? []) await manager.AddPeerAsync(new PeerInfo(new Uri($"ipv4://{p.Address}:{p.Port}")));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var noSources = opt.NoSources ?? TimeSpan.FromMinutes(3);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (manager.State == TorrentState.Error)
                    throw manager.Error?.Exception ?? new IOException(Tr.T("Erro desconhecido no torrent."));
                if (selected.All(f => f.BitField.AllTrue)) break;
                if (manager.Monitor.DataBytesReceived == 0 && clock.Elapsed > noSources)
                    throw new TimeoutException(Tr.T("Ninguém está compartilhando o torrent do jogo agora (nenhuma fonte respondeu). Tente de novo daqui a pouco."));
                var left = Left();
                progress?.Report(new Status(false, Math.Clamp(100.0 * (startLeft - left) / startLeft, 0, 100), manager.Monitor.DownloadRate,
                    manager.Peers.Available, left));
                await Task.Delay(500, ct);
            }
            await w.DrainAsync(); // os pedaços já conferidos que ainda estão indo para o disco
            var changed = w.Changed.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var fixedOnes = selected.Where(f => changed.Contains(Path.GetFullPath(f.FullPath))).ToList();
            return new Result(fixedOnes.Select(f => Norm(f.Path)).ToList(), selected.Except(fixedOnes).Select(f => Norm(f.Path)).ToList());
        }
        finally
        {
            // um arquivo que faltava e de que não chegou nenhum pedaço conferido: o criado vazio sai (volta a faltar, como
            // antes). Com algum pedaço certo, fica: a próxima vez confere e continua dali.
            var empty = manager?.Files.Where(f => absent.Contains(Path.GetFullPath(f.FullPath)) && f.BitField.TrueCount == 0)
                .Select(f => Path.GetFullPath(f.FullPath)).ToList() ?? [];
            if (manager is not null)
            {
                try { await manager.StopAsync(TimeSpan.FromSeconds(5)); } catch { /* ignora */ }
                try { await engine.RemoveAsync(manager, RemoveMode.CacheDataOnly); } catch { /* ignora */ } // os arquivos ficam
            }
            try { if (writer is not null) await writer.DrainAsync(); } catch { /* ignora */ }
            try { await engine.StopAllAsync(TimeSpan.FromSeconds(5)); } catch { /* ignora */ }
            engine.Dispose(); // solta os arquivos
            foreach (var f in empty)
                try { if (File.Exists(f)) File.Delete(f); } catch { /* ignora */ }
        }
    }

    public static string Fmt(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB"
        : bytes >= 1L << 20 ? $"{bytes / (double)(1L << 20):0} MB" : $"{Math.Max(1, bytes / 1024)} KB";
}

/// <summary>
/// O gravador do conserto pelo torrent: em volta do DiskWriter da biblioteca, só deixa gravar nos arquivos escolhidos.
/// - Arquivo que não foi escolhido: nunca é criado, cortado, aumentado, movido nem gravado. O que a biblioteca mandaria
///   gravar nele (o pedaço que divide espaço com um escolhido) fica só na memória, para as leituras dela baterem.
/// - Pedaço que divide espaço entre dois arquivos: fica na memória até o hash dele bater; só então vai para o disco. Um
///   que não bate (fonte com dado errado) é jogado fora: o vizinho que estava certo nunca recebe um dado não conferido.
/// - Arquivo escolhido: nunca é cortado (só cresce até o tamanho do torrent).
/// </summary>
internal sealed class SafeWriter : IPieceWriter
{
    private readonly IPieceWriter _inner;
    private readonly HashSet<string> _allowed;
    private readonly object _lock = new();
    private readonly Dictionary<int, List<(ITorrentManagerFile File, long Offset, byte[] Data)>> _pending = new();
    private readonly Dictionary<string, List<(long Offset, byte[] Data)>> _memory = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> _verified = new();
    private readonly List<Task> _flushes = new();
    private HashSet<int> _shared = new();
    private int _pieceLength = 1;

    public SafeWriter(IPieceWriter inner, HashSet<string> allowed)
    {
        _inner = inner;
        _allowed = allowed;
    }

    /// <summary>Quantas vezes algo tentou mexer num arquivo que não foi escolhido (para os testes).</summary>
    public int Blocked;

    public void Attach(TorrentManager manager)
    {
        _pieceLength = manager.Torrent!.PieceLength;
        // os pedaços que tocam mais de um arquivo: o primeiro e o último de cada um
        var count = new Dictionary<int, int>();
        foreach (var f in manager.Files.Where(f => f.Length > 0))
            foreach (var p in new[] { f.StartPieceIndex, f.EndPieceIndex }.Distinct())
                count[p] = count.GetValueOrDefault(p) + 1;
        _shared = count.Where(kv => kv.Value > 1).Select(kv => kv.Key).ToHashSet();
        manager.PieceHashed += (_, e) => OnHashed(e.PieceIndex, e.HashPassed);
    }

    private bool Allowed(ITorrentManagerFile f) => _allowed.Contains(Path.GetFullPath(f.FullPath));

    private int PieceOf(ITorrentManagerFile f, long offset) => (int)((f.OffsetInTorrent + offset) / _pieceLength);

    private void OnHashed(int piece, bool passed)
    {
        List<(ITorrentManagerFile File, long Offset, byte[] Data)>? items;
        lock (_lock)
        {
            if (!passed) { _pending.Remove(piece); return; } // dado errado de alguma fonte: nada disso vai para o disco
            _verified.Add(piece);
            if (!_pending.TryGetValue(piece, out items)) return;
        }
        var t = Task.Run(async () =>
        {
            foreach (var (file, offset, data) in items)
            {
                if (Allowed(file)) await WriteIfDifferentAsync(file, offset, data);
                else Remember(file, offset, data);
            }
            lock (_lock) _pending.Remove(piece);
        });
        lock (_lock) _flushes.Add(t);
    }

    public async Task DrainAsync()
    {
        Task[] all;
        lock (_lock) all = _flushes.ToArray();
        await Task.WhenAll(all);
    }

    private void Remember(ITorrentManagerFile file, long offset, byte[] data)
    {
        lock (_lock)
        {
            if (!_memory.TryGetValue(file.FullPath, out var list)) _memory[file.FullPath] = list = new();
            list.Add((offset, data));
        }
    }

    public int OpenFiles => _inner.OpenFiles;
    public int MaximumOpenFiles => _inner.MaximumOpenFiles;

    public ReusableTask CloseAsync(ITorrentManagerFile file) => _inner.CloseAsync(file);

    public ReusableTask<bool> CreateAsync(ITorrentManagerFile file, FileCreationOptions options)
    {
        if (Allowed(file)) return _inner.CreateAsync(file, options);
        Interlocked.Increment(ref Blocked);
        return ReusableTask.FromResult(false);
    }

    public ReusableTask<bool> ExistsAsync(ITorrentManagerFile file) => _inner.ExistsAsync(file);

    public ReusableTask FlushAsync(ITorrentManagerFile file) => Allowed(file) ? _inner.FlushAsync(file) : ReusableTask.CompletedTask;

    public ReusableTask<long?> GetLengthAsync(ITorrentManagerFile file) => _inner.GetLengthAsync(file);

    public ReusableTask MoveAsync(ITorrentManagerFile file, string fullPath, bool overwrite) =>
        throw new InvalidOperationException("O conserto pelo torrent não move arquivos.");

    public async ReusableTask<int> ReadAsync(ITorrentManagerFile file, long offset, Memory<byte> buffer)
    {
        var n = 0;
        // o que não foi escolhido e não existe não é criado (a leitura do DiskWriter criaria)
        if (Allowed(file) || File.Exists(file.FullPath))
        {
            try { n = await _inner.ReadAsync(file, offset, buffer); }
            catch (Exception) when (!Allowed(file)) { n = 0; }
        }
        if (n < buffer.Length) buffer.Span[n..].Clear();
        // por cima, o que está na memória (pedaços esperando o hash, partes dos vizinhos)
        var segs = new List<(long Start, long End)>();
        lock (_lock)
        {
            void Apply(long o, byte[] d)
            {
                var s = Math.Max(o, offset);
                var e = Math.Min(o + d.Length, offset + buffer.Length);
                if (s >= e) return;
                d.AsSpan((int)(s - o), (int)(e - s)).CopyTo(buffer.Span[(int)(s - offset)..]);
                segs.Add((s - offset, e - offset));
            }
            if (_memory.TryGetValue(file.FullPath, out var mem)) foreach (var (o, d) in mem) Apply(o, d);
            foreach (var list in _pending.Values)
                foreach (var (f, o, d) in list)
                    if (ReferenceEquals(f, file) || f.FullPath == file.FullPath) Apply(o, d);
        }
        foreach (var (s, e) in segs.OrderBy(x => x.Start))
            if (s <= n) n = (int)Math.Max(n, e);
        return n;
    }

    public ReusableTask<bool> SetLengthAsync(ITorrentManagerFile file, long length)
    {
        if (Allowed(file))
        {
            long current;
            try { current = File.Exists(file.FullPath) ? new FileInfo(file.FullPath).Length : 0; }
            catch { current = long.MaxValue; }
            if (current < length) return _inner.SetLengthAsync(file, length); // só cresce
        }
        Interlocked.Increment(ref Blocked);
        return ReusableTask.FromResult(false);
    }

    public ReusableTask SetMaximumOpenFilesAsync(int maximumOpenFiles) => _inner.SetMaximumOpenFilesAsync(maximumOpenFiles);

    public ReusableTask WriteAsync(ITorrentManagerFile file, long offset, ReadOnlyMemory<byte> buffer)
    {
        var piece = PieceOf(file, offset);
        lock (_lock)
        {
            if (_shared.Contains(piece) && !_verified.Contains(piece))
            {
                if (!_pending.TryGetValue(piece, out var list)) _pending[piece] = list = new();
                list.Add((file, offset, buffer.ToArray()));
                return ReusableTask.CompletedTask;
            }
        }
        if (Allowed(file)) return WriteIfDifferentAsync(file, offset, buffer);
        Interlocked.Increment(ref Blocked);
        Remember(file, offset, buffer.ToArray());
        return ReusableTask.CompletedTask;
    }

    private readonly HashSet<string> _changed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Os arquivos em que algum byte mudou de verdade (o resto só foi conferido).</summary>
    public IReadOnlyCollection<string> Changed { get { lock (_lock) return _changed.ToList(); } }

    /// <summary>
    /// Grava só se o que está no disco for diferente: um pedaço baixado de novo só porque o vizinho não bate (a DLL do
    /// truekeys no pedaço 0) não regrava nada no arquivo escolhido, nem muda a data dele.
    /// </summary>
    private async ReusableTask WriteIfDifferentAsync(ITorrentManagerFile file, long offset, ReadOnlyMemory<byte> data)
    {
        try
        {
            using var fs = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            if (fs.Length >= offset + data.Length)
            {
                var old = new byte[data.Length];
                fs.Position = offset;
                var read = 0;
                while (read < old.Length && fs.Read(old, read, old.Length - read) is var n and > 0) read += n;
                if (read == old.Length && old.AsSpan().SequenceEqual(data.Span)) return;
            }
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        await _inner.WriteAsync(file, offset, data);
        lock (_lock) _changed.Add(Path.GetFullPath(file.FullPath));
    }

    public void Dispose() => _inner.Dispose();
}
