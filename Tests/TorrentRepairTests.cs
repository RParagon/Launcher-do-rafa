using System.Net;
using System.Net.Sockets;
using LauncherDoRafa;
using MonoTorrent;
using MonoTorrent.Client;

/// <summary>
/// O conserto pelo torrent (TorrentRepair), de ponta a ponta e sem internet: um "jogo" pequeno, um torrent dele com pedaços
/// de 16 KB (os arquivos dividem pedaços, como no torrent de verdade), uma fonte local e uma pasta estragada. Só os
/// arquivos escolhidos podem mudar; os outros (a DLL do truekeys, o Config, um vizinho com o fim estragado, um que falta)
/// ficam exatamente como estavam, byte a byte e na data.
/// </summary>
static class TorrentRepairTests
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        check(!TorrentRepair.Repairable("amd_fidelityfx_loader_xbox.dll"), "torrent repair: the root DLLs are never touched (truekeys)");
        check(!TorrentRepair.Repairable("game_scarlett_master.exe") && !TorrentRepair.Repairable("MicrosoftGame.Config"), "torrent repair: the exe and the Config are never touched");
        check(TorrentRepair.Repairable("appdata0.rpf") && TorrentRepair.Repairable("pack/story000/story000.rpf") && TorrentRepair.Repairable(@"data\ttdb\ui\platform.ttpf"), "torrent repair: data files are repairable");
        check(!TorrentRepair.Repairable("../appdata0.rpf") && !TorrentRepair.Repairable("pack/../../x.rpf"), "torrent repair: nothing outside the game folder");

        if (Directory.Exists(root)) Directory.Delete(root, true);
        var src = Path.Combine(root, "fonte");
        var game = Path.Combine(root, "jogo");
        Directory.CreateDirectory(src);
        var rnd = new Random(7);
        byte[] Rpf(int size) { var b = new byte[size]; rnd.NextBytes(b); "9FPR"u8.CopyTo(b); return b; }
        byte[] Bytes(int size) { var b = new byte[size]; rnd.NextBytes(b); return b; }
        var files = new (string Rel, byte[] Data)[]
        {
            ("Bink2Scarlett.dll", Bytes(5000)),
            ("amd_fidelityfx_loader_xbox.dll", Bytes(13312)),
            ("anim.rpf", Rpf(70000)),
            ("appdata0.rpf", Rpf(8880)),
            ("appxmanifest.xml", Bytes(3394)),
            ("audio.rpf", Rpf(100000)),
            ("MicrosoftGame.Config", Bytes(2542)),
            ("levels.rpf", Rpf(90000)),
            ("pack/story000/story000.rpf", Rpf(60000)),
            ("xbs_logo.png", Bytes(3000)),
        };
        foreach (var (rel, data) in files)
        {
            var p = Path.Combine(src, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllBytes(p, data);
        }
        var encoded = MakeTorrent("jogo-teste", files, 16384); // (o TorrentCreator da biblioteca não aceita "/" no Linux)
        var torrent = Torrent.Load(encoded);
        var saved = TorrentRepair.SourcesProvider;
        TorrentRepair.SourcesProvider = () => [new TorrentSource(torrent.InfoHashes.V1OrV2.ToHex(), torrent.Name, encoded, null)];

        // a pasta do jogo: uma cópia estragada
        foreach (var (rel, data) in files)
        {
            var p = Path.Combine(game, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllBytes(p, data);
        }
        string G(string rel) => Path.Combine(game, rel.Replace('/', Path.DirectorySeparatorChar));
        File.Delete(G("appdata0.rpf"));                                        // falta (a queda em +0x2237178)
        using (var fs = new FileStream(G("levels.rpf"), FileMode.Open)) { fs.Position = 40000; fs.Write(new byte[5000]); } // bloco zerado
        using (var fs = new FileStream(G("audio.rpf"), FileMode.Open)) fs.SetLength(30000); // download cortado
        File.WriteAllBytes(G("amd_fidelityfx_loader_xbox.dll"), Bytes(40000));  // o truekeys no lugar (maior que a do torrent)
        File.Delete(G("xbs_logo.png"));                                        // falta, mas não foi escolhido
        using (var fs = new FileStream(G("anim.rpf"), FileMode.Open)) { fs.Position = 69990; fs.Write(new byte[10]); } // vizinho do appdata0 com o fim estragado
        File.WriteAllBytes(G("MicrosoftGame.Config"), Bytes(2542));             // mexido pela pessoa
        var untouched = new[] { "amd_fidelityfx_loader_xbox.dll", "anim.rpf", "MicrosoftGame.Config", "Bink2Scarlett.dll", "appxmanifest.xml", "pack/story000/story000.rpf" };
        var old = DateTime.UtcNow.AddDays(-3);
        foreach (var rel in untouched) File.SetLastWriteTimeUtc(G(rel), old);
        var before = untouched.ToDictionary(r => r, r => File.ReadAllBytes(G(r)));

        try
        {
            var plan = TorrentRepair.PlanFor(game, all: false)!;
            check(plan.Files.Any(f => f.Rel == "appdata0.rpf" && f.Why == TorrentRepair.Why.Missing), "torrent repair: a missing appdata0.rpf is a suspect");
            check(plan.Files.Any(f => f.Rel == "audio.rpf" && f.Why == TorrentRepair.Why.Short), "torrent repair: a cut file is a suspect");
            check(plan.Files.All(f => TorrentRepair.Repairable(f.Rel)), "torrent repair: the plan never has root DLLs or the Config");
            check(!plan.Files.Any(f => f.Rel == "levels.rpf"), "torrent repair: a zeroed block inside is only found by the full check");
            check(TorrentRepair.PlanFor(game, all: true)!.Files.Any(f => f.Rel == "levels.rpf"), "torrent repair: the full check includes every data file");
            check(TorrentRepair.Refusal(game) is not null, "torrent repair: a folder without the 1.0.2.1 exe is refused");
            check(TorrentRepair.Available, "torrent repair: available with the game torrent");
            var k1 = ErrorReports.Classify("unhandled exception 0x80000003 at x-image.dll+0x2237178", null);
            check(k1?.Fix == FixAction.RepairAppData, "torrent repair: the appdata0.rpf crash gets CORRIGIR (torrent)");
            var k2 = ErrorReports.Classify("unhandled exception 0x80000003 at x-image.dll+0x1ce6e13", null);
            check(k2?.Fix == FixAction.CheckGameTorrent, "torrent repair: the .rpf check crash gets CONFERIR PELO TORRENT");

            // o aviso antes do JOGAR: appdata0.rpf faltando (com os outros .rpf lá) ou sem o começo certo
            var cfg = new Config();
            var pasta = Path.Combine(root, "aviso");
            Directory.CreateDirectory(pasta);
            File.WriteAllBytes(Path.Combine(pasta, "game_scarlett_master.exe"), [0x4d, 0x5a]);
            File.WriteAllBytes(Path.Combine(pasta, "data.rpf"), "9FPR...."u8.ToArray());
            check(GameLocator.AppData0Problem(cfg, pasta) == "missing", "torrent repair: a missing appdata0.rpf is warned before playing");
            File.WriteAllBytes(Path.Combine(pasta, "appdata0.rpf"), new byte[8880]);
            check(GameLocator.AppData0Problem(cfg, pasta) == "broken", "torrent repair: a zeroed appdata0.rpf is warned before playing");
            File.WriteAllBytes(Path.Combine(pasta, "appdata0.rpf"), "9FPR...."u8.ToArray());
            check(GameLocator.AppData0Problem(cfg, pasta) is null, "torrent repair: a good appdata0.rpf has no warning");
            File.Delete(Path.Combine(pasta, "data.rpf"));
            File.Delete(Path.Combine(pasta, "appdata0.rpf"));
            check(GameLocator.AppData0Problem(cfg, pasta) is null, "torrent repair: with no .rpf at all it is the incomplete-folder warning, not this one");

            // sem fontes: desiste, e o appdata0.rpf criado vazio sai (a pasta fica como estava)
            var cacheDir = Path.Combine(root, "cache");
            Exception? none = null;
            try { await TorrentRepair.RepairAsync(game, ["appdata0.rpf"], null, new TorrentRepair.Options(Network: false, NoSources: TimeSpan.FromSeconds(2), CacheDir: cacheDir), CancellationToken.None); }
            catch (Exception ex) { none = ex; }
            check(none is TimeoutException, "torrent repair: without sources it gives up with a message (" + none?.GetType().Name + ")");
            check(!File.Exists(G("appdata0.rpf")), "torrent repair: giving up leaves no empty appdata0.rpf behind");

            // a fonte local, com tudo certo
            var port = FreePort();
            using var seeder = new ClientEngine(new EngineSettingsBuilder
            {
                CacheDirectory = Path.Combine(root, "cache-fonte"),
                AllowPortForwarding = false,
                AllowLocalPeerDiscovery = false,
                AutoSaveLoadFastResume = false,
                AutoSaveLoadDhtCache = false,
                DhtEndPoint = null,
                ListenEndPoints = new Dictionary<string, IPEndPoint> { ["ipv4"] = new(IPAddress.Loopback, port) },
            }.ToSettings());
            var seed = await seeder.AddAsync(torrent, src, new TorrentSettingsBuilder { CreateContainingDirectory = false, AllowDht = false }.ToSettings());
            await seed.HashCheckAsync(autoStart: false);
            check(seed.Complete, "torrent repair: the local source has everything");
            await seed.StartAsync();

            var opt = new TorrentRepair.Options([new IPEndPoint(IPAddress.Loopback, port)], Network: false, NoSources: TimeSpan.FromSeconds(30), CacheDir: cacheDir);
            var want = new[] { "appdata0.rpf", "audio.rpf", "levels.rpf" };
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var r = await TorrentRepair.RepairAsync(game, want, null, opt, cts.Token);
            foreach (var rel in want)
                check(File.Exists(G(rel)) && File.ReadAllBytes(G(rel)).SequenceEqual(files.First(f => f.Rel == rel).Data), $"torrent repair: {rel} is exactly the torrent's again");
            check(want.All(r.Fixed.Contains), "torrent repair: the result lists what was fixed (" + string.Join(",", r.Fixed) + ")");
            foreach (var rel in untouched)
                check(File.ReadAllBytes(G(rel)).SequenceEqual(before[rel]) && File.GetLastWriteTimeUtc(G(rel)) == old, $"torrent repair: {rel} was not touched (not even rewritten)");
            check(!File.Exists(G("xbs_logo.png")), "torrent repair: a missing file that was not chosen is not created");
            check(new FileInfo(G("amd_fidelityfx_loader_xbox.dll")).Length == 40000, "torrent repair: the truekeys DLL is not cut to the torrent's size");

            // de novo: tudo confere, nada baixa
            // (o anim.rpf, vizinho do appdata0, continua com o fim estragado: o pedaço dividido não bate e é baixado de novo
            // para confirmar, mas nada é regravado)
            foreach (var rel in want) File.SetLastWriteTimeUtc(G(rel), old);
            var again = await TorrentRepair.RepairAsync(game, want, null, opt, CancellationToken.None);
            check(again.Fixed.Count == 0 && want.All(again.AlreadyOk.Contains), "torrent repair: checking good files fixes nothing (" + string.Join(",", again.Fixed) + ")");
            check(want.All(rel => File.GetLastWriteTimeUtc(G(rel)) == old), "torrent repair: good files are not even rewritten");
            await seeder.StopAllAsync();
        }
        finally
        {
            TorrentRepair.SourcesProvider = saved;
        }
        var k3 = ErrorReports.Classify("unhandled exception 0x80000003 at x-image.dll+0x2237178", null);
        check(TorrentRepair.Available || k3?.Fix == FixAction.ChangeFolder, "torrent repair: without the torrent the old advice stays");
    }

    /// <summary>Um .torrent v1 com vários arquivos (bencode), na ordem dada.</summary>
    internal static byte[] MakeTorrent(string name, (string Rel, byte[] Data)[] files, int pieceLength)
    {
        var all = files.SelectMany(f => f.Data).ToArray();
        var pieces = new MemoryStream();
        for (var i = 0; i < all.Length; i += pieceLength)
            pieces.Write(System.Security.Cryptography.SHA1.HashData(all.AsSpan(i, Math.Min(pieceLength, all.Length - i))));
        var o = new MemoryStream();
        void S(string t) => o.Write(System.Text.Encoding.UTF8.GetBytes(t));
        void B(byte[] b) { S(b.Length + ":"); o.Write(b); }
        void Str(string t) => B(System.Text.Encoding.UTF8.GetBytes(t));
        S("d"); Str("announce"); Str("udp://127.0.0.1:1/announce");
        Str("info"); S("d");
        Str("files"); S("l");
        foreach (var (rel, data) in files)
        {
            S("d"); Str("length"); S($"i{data.Length}e"); Str("path"); S("l");
            foreach (var part in rel.Split('/')) Str(part);
            S("ee");
        }
        S("e");
        Str("name"); Str(name);
        Str("piece length"); S($"i{pieceLength}e");
        Str("pieces"); B(pieces.ToArray());
        S("ee");
        return o.ToArray();
    }

    internal static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }
}

