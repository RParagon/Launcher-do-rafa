using System.Net;
using System.Security.Cryptography;
using System.Text;
using MonoTorrent;
using MonoTorrent.Client;
using MonoTorrent.PieceWriter;
using ReusableTasks;

namespace LauncherDoRafa;

/// <summary>
/// "Ajudar a distribuir": envia para outros jogadores os pedaços dos torrents do launcher que já estão neste PC e batem com
/// o hash do próprio torrent. Mais fontes = o download do jogo, dos presentes e o CORRIGIR OS ARQUIVOS andam mais rápido
/// para todo mundo.
///
/// Só com a pessoa ligando (Configurações › Downloads), e com cuidado:
/// - só leitura: nada é criado, gravado, cortado ou movido (<see cref="ReadOnlyWriter"/>), e nada é baixado (todos os
///   arquivos ficam "não baixar" depois de conferir);
/// - os arquivos são abertos só para ler e deixando os outros lerem e gravarem: o jogo e o CORRIGIR abrem normalmente;
/// - do jogo, por padrão só os arquivos pequenos (até 256 MB: uns 1,7 GB do torrent 1.0.2.1, os que mais faltam nas
///   cópias); a pasta inteira só se a pessoa marcar;
/// - a conferência fica guardada (o "fast resume" da biblioteca) junto com o tamanho e a data de cada arquivo: mudou
///   algum, confere de novo;
/// - só com o launcher aberto, e pausa (soltando os arquivos) com o jogo aberto.
/// </summary>
public sealed class TorrentShare : IAsyncDisposable
{
    /// <summary>Do jogo, sem a pasta inteira: os arquivos até este tamanho.</summary>
    public static long SmallFileMax { get; set; } = 256L << 20; // (os testes diminuem)

    /// <summary>Um torrent para compartilhar: o .torrent e a pasta onde os arquivos estão.</summary>
    /// <param name="Game">O torrent do jogo (na pasta do jogo).</param>
    public sealed record Item(string Key, string Name, byte[] TorrentBytes, string Dir, bool Game);

    public enum State { Starting, Checking, Sharing, Paused, Nothing }

    /// <param name="CheckPercent">Conferindo: quanto já foi.</param>
    /// <param name="Peers">Para quantos está enviando agora.</param>
    /// <param name="Sent">Enviado desde que começou (bytes).</param>
    /// <param name="Ready">Quanto dá para enviar (os pedaços que batem).</param>
    public sealed record Status(State State, double CheckPercent, int Peers, int Connected, long UpRate, long Sent, long Ready, int Torrents);

    /// <param name="CacheDir">Onde guardar a conferência (null = %APPDATA%\LauncherDoRafa\torrent-compartilhar).</param>
    /// <param name="Network">false = sem DHT, UPnP nem descoberta local (os testes).</param>
    /// <param name="Port">Porta para receber conexões (0 = a preferida livre).</param>
    public sealed record Options(string? CacheDir = null, bool Network = true, int Port = 0, IPAddress? Bind = null);

    /// <summary>
    /// O que dá para compartilhar agora: os presentes (.torrent) que terminaram de baixar e continuam inteiros na pasta, e o
    /// torrent do jogo na pasta do jogo (a com o game_scarlett_master.exe 1.0.2.1) ou onde o launcher baixou ele.
    /// Os magnets ficam de fora (a lista de arquivos deles não fica guardada).
    /// </summary>
    public static List<Item> Items(Settings settings, string? gameDir)
    {
        var list = new List<Item>();
        string? gameKey = null;
        try { gameKey = TorrentRepair.GameTorrent()?.InfoHashes.V1OrV2.ToHex(); } catch { /* sem a DLL do MonoTorrent */ }
        foreach (var src in TorrentRepair.SourcesProvider())
        {
            if (src.TorrentBytes is null) continue;
            var rec = settings.TorrentFor(src.Key);
            var recOk = rec is { Complete: true } && Directory.Exists(rec.SavePath) && rec.Files.All(f =>
            {
                var p = Path.Combine(rec.SavePath, f.Path);
                return File.Exists(p) && new FileInfo(p).Length == f.Size;
            });
            if (src.Key == gameKey)
            {
                // a pasta do jogo (mesmo baixado fora do launcher); senão onde o launcher terminou de baixar
                var dir = gameDir is { Length: > 0 } && Directory.Exists(gameDir) && TorrentRepair.Refusal(gameDir) is null ? gameDir
                        : recOk ? rec!.SavePath : null;
                if (dir is not null) list.Add(new Item(src.Key, src.Name, src.TorrentBytes, dir, Game: true));
                continue;
            }
            if (recOk) list.Add(new Item(src.Key, src.Name, src.TorrentBytes, rec!.SavePath, Game: false));
        }
        return list;
    }

    /// <summary>Quanto do torrent do jogo entra sem a pasta inteira (para a tela dizer).</summary>
    public static long SmallBytes(Torrent t) => t.Files.Where(f => f.Length <= SmallFileMax).Sum(f => f.Length);

    private readonly Options _opt;
    private readonly ClientEngine _engine;
    private readonly List<(TorrentManager Manager, Item Item, HashSet<int> Pieces)> _managers = [];
    private readonly List<ReadOnlyWriter> _writers = [];
    private int _toHash, _hashed;
    private volatile State _state = State.Starting;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Quantos torrents usaram a conferência guardada (sem ler os arquivos de novo).</summary>
    public int SavedChecks { get; private set; }

    /// <summary>A porta em que recebe conexões.</summary>
    public int Port { get; }

    public TorrentShare(int limitBytes, Options? opt = null)
    {
        _opt = opt ?? new Options();
        var cache = _opt.CacheDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LauncherDoRafa", "torrent-compartilhar");
        Directory.CreateDirectory(cache);
        Port = _opt.Port > 0 ? _opt.Port : TorrentDownloads.FreePort();
        var bind = _opt.Bind ?? IPAddress.Any;
        var factories = Factories.Default.WithPieceWriterCreator(_ =>
        {
            var w = new ReadOnlyWriter();
            lock (_writers) _writers.Add(w);
            return w;
        });
        _engine = new ClientEngine(new EngineSettingsBuilder
        {
            CacheDirectory = cache,
            AutoSaveLoadFastResume = false,          // a conferência é guardada aqui, com a data de cada arquivo (Stamp)
            AutoSaveLoadMagnetLinkMetadata = false,
            AutoSaveLoadDhtCache = _opt.Network,
            AllowPortForwarding = _opt.Network,
            AllowLocalPeerDiscovery = _opt.Network,
            DhtEndPoint = _opt.Network ? new IPEndPoint(IPAddress.Any, Port) : null,
            ListenEndPoints = Port > 0
                ? _opt.Network
                    ? new Dictionary<string, IPEndPoint> { ["ipv4"] = new(bind, Port), ["ipv6"] = new(IPAddress.IPv6Any, Port) }
                    : new Dictionary<string, IPEndPoint> { ["ipv4"] = new(bind, Port) }
                : new Dictionary<string, IPEndPoint>(),
            UsePartialFiles = false,                 // o arquivo tem o nome dele (nada de ".!mt")
            DiskCacheBytes = 0,
            MaximumConnections = 200,
            MaximumHalfOpenConnections = 20,
            ConnectionTimeout = TimeSpan.FromSeconds(8),
            MaximumDownloadRate = 0,
            MaximumUploadRate = Math.Max(0, limitBytes),
        }.ToSettings(), factories);
    }

    /// <summary>Confere (ou usa a conferência guardada) e começa a enviar. Pode demorar: a pasta inteira lê o disco todo.</summary>
    public async Task StartAsync(IReadOnlyList<Item> items, bool wholeGame, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _state = State.Checking;
            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                Torrent torrent;
                try { torrent = Torrent.Load(item.TorrentBytes); } catch { continue; }
                var manager = await _engine.AddAsync(torrent, item.Dir, new TorrentSettingsBuilder
                {
                    CreateContainingDirectory = false,
                    AllowDht = _opt.Network && !torrent.IsPrivate,
                    AllowPeerExchange = !torrent.IsPrivate,
                    MaximumConnections = 60,
                    UploadSlots = 6,
                }.ToSettings());
                // o que entra: do jogo, os arquivos pequenos (ou todos); dos presentes, todos
                var chosen = manager.Files.Where(f => f.Length > 0 && (!item.Game || wholeGame || f.Length <= SmallFileMax)
                                                      && Inside(item.Dir, f.FullPath)).ToList();
                foreach (var f in manager.Files)
                    await manager.SetFilePriorityAsync(f, chosen.Contains(f) ? Priority.Normal : Priority.DoNotDownload);
                var pieces = new HashSet<int>();
                foreach (var f in chosen) for (var p = f.StartPieceIndex; p <= f.EndPieceIndex; p++) pieces.Add(p);
                _managers.Add((manager, item, pieces));
                Interlocked.Add(ref _toHash, pieces.Count);
            }

            foreach (var (manager, item, pieces) in _managers)
            {
                ct.ThrowIfCancellationRequested();
                var stampFile = StampPath(manager, wholeGame);
                var stamp = Stamp(manager, wholeGame);
                if (!await LoadCheckAsync(manager, stampFile, stamp))
                {
                    void OnHashed(object? _, PieceHashedEventArgs e) { if (manager.State == TorrentState.Hashing && pieces.Contains(e.PieceIndex)) Interlocked.Increment(ref _hashed); }
                    manager.PieceHashed += OnHashed;
                    try
                    {
                        var hashing = manager.HashCheckAsync(autoStart: false);
                        while (!hashing.IsCompleted)
                        {
                            if (ct.IsCancellationRequested) { try { await manager.StopAsync(TimeSpan.FromSeconds(5)); } catch { } ct.ThrowIfCancellationRequested(); }
                            await Task.WhenAny(hashing, Task.Delay(300, CancellationToken.None));
                        }
                        await hashing;
                    }
                    finally { manager.PieceHashed -= OnHashed; }
                    await SaveCheckAsync(manager, stampFile, Stamp(manager, wholeGame));
                }
                else { Interlocked.Add(ref _hashed, pieces.Count); SavedChecks++; }
                // nada para baixar: só envia o que já tem
                foreach (var f in manager.Files)
                    if (f.Priority != Priority.DoNotDownload) await manager.SetFilePriorityAsync(f, Priority.DoNotDownload);
            }
            var any = false;
            foreach (var (manager, item, _) in _managers)
            {
                if (manager.Bitfield.TrueCount == 0) continue; // nada que bate: nem anuncia
                any = true;
                await AddPublicTrackersAsync(manager);
                await manager.StartAsync();
            }
            _state = any ? State.Sharing : State.Nothing;
        }
        finally { _gate.Release(); }
    }

    private static bool Inside(string dir, string full)
    {
        var root = Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return Path.GetFullPath(full).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Muda o limite de envio na hora (bytes/s; 0 = sem limite).</summary>
    public async Task SetLimitAsync(int limitBytes)
    {
        try { await _engine.UpdateSettingsAsync(new EngineSettingsBuilder(_engine.Settings) { MaximumUploadRate = Math.Max(0, limitBytes) }.ToSettings()); }
        catch { /* fica o de antes */ }
    }

    /// <summary>Para de enviar e solta todos os arquivos (o jogo abriu). <see cref="ResumeAsync"/> continua.</summary>
    public async Task PauseAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_state != State.Sharing) return;
            foreach (var (manager, _, _) in _managers)
                if (manager.State is TorrentState.Downloading or TorrentState.Seeding)
                    try { await manager.StopAsync(TimeSpan.FromSeconds(5)); } catch { /* ignora */ }
            lock (_writers) foreach (var w in _writers) w.CloseAll();
            _state = State.Paused;
        }
        finally { _gate.Release(); }
    }

    public async Task ResumeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_state != State.Paused) return;
            foreach (var (manager, _, _) in _managers)
                if (manager.Bitfield.TrueCount > 0 && manager.State == TorrentState.Stopped)
                    try { await manager.StartAsync(); } catch { /* ignora */ }
            _state = State.Sharing;
        }
        finally { _gate.Release(); }
    }

    public Status Snapshot()
    {
        long sent = 0, ready = 0;
        int peers = 0, connected = 0;
        foreach (var (m, _, _) in _managers)
        {
            sent += m.Monitor.DataBytesSent;
            peers += m.UploadingTo;
            connected += m.OpenConnections;
            if (m.HasMetadata)
                ready += (long)m.Bitfield.TrueCount * m.Torrent!.PieceLength;
        }
        var pct = _toHash == 0 ? 100 : Math.Min(100, 100.0 * Volatile.Read(ref _hashed) / _toHash);
        return new Status(_state, pct, peers, connected, _engine.TotalUploadRate, sent, ready, _managers.Count(x => x.Manager.Bitfield.TrueCount > 0));
    }

    // ---- a conferência guardada

    /// <summary>O tamanho e a data de todos os arquivos do torrent na pasta: mudou algum, a conferência não vale mais.</summary>
    internal static string Stamp(TorrentManager manager, bool wholeGame)
    {
        var sb = new StringBuilder(wholeGame ? "inteira\n" : "pequenos\n");
        foreach (var f in manager.Files)
        {
            var info = new FileInfo(f.FullPath);
            sb.Append(f.Path).Append('|').Append(f.Priority == Priority.DoNotDownload ? '-' : '+').Append('|');
            if (info.Exists) sb.Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks);
            sb.Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private string StampPath(TorrentManager manager, bool wholeGame)
    {
        var dirHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(manager.SavePath).ToLowerInvariant())))[..12];
        return Path.Combine(_engine.Settings.CacheDirectory, $"{manager.InfoHashes.V1OrV2.ToHex()}-{dirHash}-{(wholeGame ? "inteira" : "pequenos")}.conferido");
    }

    private static async Task<bool> LoadCheckAsync(TorrentManager manager, string file, string stamp)
    {
        try
        {
            if (!File.Exists(file)) return false;
            var bytes = await File.ReadAllBytesAsync(file);
            var nl = Array.IndexOf(bytes, (byte)'\n');
            if (nl <= 0 || Encoding.ASCII.GetString(bytes, 0, nl) != stamp) return false;
            using var ms = new MemoryStream(bytes, nl + 1, bytes.Length - nl - 1);
            if (!FastResume.TryLoad(ms, out var fr) || fr is null) return false;
            await manager.LoadFastResumeAsync(fr);
            return true;
        }
        catch { return false; }
    }

    private static async Task SaveCheckAsync(TorrentManager manager, string file, string stamp)
    {
        try
        {
            var fr = await manager.SaveFastResumeAsync();
            using var ms = new MemoryStream();
            ms.Write(Encoding.ASCII.GetBytes(stamp + "\n"));
            fr.Encode(ms);
            await File.WriteAllBytesAsync(file, ms.ToArray());
        }
        catch { /* na próxima confere de novo */ }
    }

    private static readonly string[] PublicTrackers =
    [
        "udp://tracker.opentrackr.org:1337/announce",
        "udp://open.demonii.com:1337/announce",
        "udp://open.stealth.si:80/announce",
        "udp://tracker.torrent.eu.org:451/announce",
        "udp://exodus.desync.com:6969/announce",
        "https://tracker.opentrackr.org:443/announce",
    ];

    private async Task AddPublicTrackersAsync(TorrentManager manager)
    {
        if (!_opt.Network || manager.TrackerManager.Private) return;
        var known = manager.TrackerManager.Tiers.SelectMany(t => t.Trackers).Select(t => t.Uri.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var url in PublicTrackers.Where(u => !known.Contains(u)))
            try { await manager.TrackerManager.AddTrackerAsync(new Uri(url)); } catch { /* um a menos */ }
    }

    public async ValueTask DisposeAsync()
    {
        try { await _engine.StopAllAsync(TimeSpan.FromSeconds(5)); } catch { /* ignora */ }
        lock (_writers) foreach (var w in _writers) w.CloseAll();
        _engine.Dispose();
    }
}

/// <summary>
/// O gravador do compartilhar: só lê. Nunca cria, grava, aumenta, corta nem move arquivo. Lê com o próprio arquivo aberto
/// só para leitura e deixando os outros lerem, gravarem e apagarem (o jogo, o CORRIGIR e o download abrem normalmente).
/// </summary>
internal sealed class ReadOnlyWriter : IPieceWriter
{
    private readonly Dictionary<string, FileStream> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    /// <summary>Quantas vezes algo tentou mexer num arquivo (para os testes: tem que ficar 0 gravações).</summary>
    public int Blocked;

    public int OpenFiles { get { lock (_lock) return _open.Count; } }
    public int MaximumOpenFiles => 32;

    public void CloseAll()
    {
        lock (_lock)
        {
            foreach (var s in _open.Values) s.Dispose();
            _open.Clear();
        }
    }

    public ReusableTask CloseAsync(ITorrentManagerFile file)
    {
        lock (_lock)
            if (_open.Remove(file.FullPath, out var s)) s.Dispose();
        return ReusableTask.CompletedTask;
    }

    public ReusableTask<bool> CreateAsync(ITorrentManagerFile file, FileCreationOptions options)
    {
        Interlocked.Increment(ref Blocked);
        return ReusableTask.FromResult(false);
    }

    public ReusableTask<bool> ExistsAsync(ITorrentManagerFile file) => ReusableTask.FromResult(File.Exists(file.FullPath));

    public ReusableTask FlushAsync(ITorrentManagerFile file) => ReusableTask.CompletedTask;

    public ReusableTask<long?> GetLengthAsync(ITorrentManagerFile file)
    {
        try
        {
            var info = new FileInfo(file.FullPath);
            return ReusableTask.FromResult(info.Exists ? info.Length : (long?)null);
        }
        catch { return ReusableTask.FromResult<long?>(null); }
    }

    public ReusableTask MoveAsync(ITorrentManagerFile file, string fullPath, bool overwrite)
    {
        Interlocked.Increment(ref Blocked);
        return ReusableTask.CompletedTask;
    }

    public ReusableTask<int> ReadAsync(ITorrentManagerFile file, long offset, Memory<byte> buffer)
    {
        try
        {
            FileStream s;
            lock (_lock)
            {
                if (!_open.TryGetValue(file.FullPath, out s!))
                {
                    if (!File.Exists(file.FullPath)) return ReusableTask.FromResult(0);
                    if (_open.Count >= MaximumOpenFiles) { foreach (var o in _open.Values) o.Dispose(); _open.Clear(); }
                    s = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
                    _open[file.FullPath] = s;
                }
            }
            lock (s)
            {
                if (offset >= s.Length) return ReusableTask.FromResult(0);
                s.Position = offset;
                var read = 0;
                while (read < buffer.Length && s.Read(buffer.Span[read..]) is var n and > 0) read += n;
                return ReusableTask.FromResult(read);
            }
        }
        catch (Exception) { return ReusableTask.FromResult(0); } // sumiu, sem permissão, disco desligado: esse pedaço não vai
    }

    public ReusableTask<bool> SetLengthAsync(ITorrentManagerFile file, long length)
    {
        Interlocked.Increment(ref Blocked);
        return ReusableTask.FromResult(false);
    }

    public ReusableTask SetMaximumOpenFilesAsync(int maximumOpenFiles) => ReusableTask.CompletedTask;

    public ReusableTask WriteAsync(ITorrentManagerFile file, long offset, ReadOnlyMemory<byte> buffer)
    {
        Interlocked.Increment(ref Blocked);
        return ReusableTask.CompletedTask;
    }

    public void Dispose() => CloseAll();
}
