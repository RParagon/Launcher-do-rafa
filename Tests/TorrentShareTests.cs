using System.Net;
using LauncherDoRafa;
using MonoTorrent;

/// <summary>
/// O "Ajudar a distribuir" (TorrentShare), de ponta a ponta e sem internet: uma cópia do "jogo" com arquivos estragados,
/// faltando e grandes compartilha o que bate; outra pasta é consertada (TorrentRepair) só com ela como fonte. A pasta que
/// compartilha nunca muda (nem a data), nada é criado nela, e a conferência guardada vale até um arquivo mudar.
/// </summary>
static class TorrentShareTests
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var rnd = new Random(11);
        byte[] Rpf(int size) { var b = new byte[size]; rnd.NextBytes(b); "9FPR"u8.CopyTo(b); return b; }
        byte[] Bytes(int size) { var b = new byte[size]; rnd.NextBytes(b); return b; }
        var files = new (string Rel, byte[] Data)[]
        {
            ("Bink2Scarlett.dll", Bytes(5000)),
            ("anim.rpf", Rpf(70000)),
            ("appdata0.rpf", Rpf(8880)),
            ("audio.rpf", Rpf(100000)),          // "grande": só vai com a pasta inteira
            ("levels.rpf", Rpf(90000)),
            ("pack/story000/story000.rpf", Rpf(60000)),
            ("xbs_logo.png", Bytes(3000)),
        };
        var encoded = TorrentRepairTests.MakeTorrent("jogo-teste", files, 16384);
        var torrent = Torrent.Load(encoded);
        var key = torrent.InfoHashes.V1OrV2.ToHex();
        var share = Path.Combine(root, "compartilha");
        string S(string rel) => Path.Combine(share, rel.Replace('/', Path.DirectorySeparatorChar));
        foreach (var (rel, data) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(S(rel))!);
            File.WriteAllBytes(S(rel), data);
        }
        using (var fs = new FileStream(S("levels.rpf"), FileMode.Open)) { fs.Position = 40000; fs.Write(new byte[5000]); } // estragado no meio
        File.Delete(S("xbs_logo.png"));                                                   // falta
        File.WriteAllBytes(S("Bink2Scarlett.dll"), Bytes(9000));                           // trocado (maior)
        var old = DateTime.UtcNow.AddDays(-2);
        var present = files.Select(f => f.Rel).Where(r => File.Exists(S(r))).ToList();
        foreach (var rel in present) File.SetLastWriteTimeUtc(S(rel), old);
        var before = present.ToDictionary(r => r, r => File.ReadAllBytes(S(r)));

        var savedMax = TorrentShare.SmallFileMax;
        TorrentShare.SmallFileMax = 95000;
        var cache = Path.Combine(root, "cache");
        var item = new TorrentShare.Item(key, torrent.Name, encoded, share, Game: true);
        try
        {
            var port = TorrentRepairTests.FreePort();
            var opt = new TorrentShare.Options(cache, Network: false, Port: port, Bind: IPAddress.Loopback);
            var sharer = new TorrentShare(0, opt);
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                    await sharer.StartAsync([item], wholeGame: false, cts.Token);
                var st = sharer.Snapshot();
                check(st.State == TorrentShare.State.Sharing, "share: starts sharing what matches (" + st.State + ")");
                check(st.Ready > 0 && st.Ready < torrent.Size, "share: only part of the torrent is ready (" + st.Ready + " of " + torrent.Size + ")");
                check(sharer.SavedChecks == 0, "share: the first time it checks the files");

                // outra pasta, sem o appdata0.rpf, conserta só com o compartilhar como fonte
                var game = Path.Combine(root, "jogo");
                foreach (var (rel, data) in files)
                {
                    var p = Path.Combine(game, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                    File.WriteAllBytes(p, data);
                }
                File.Delete(Path.Combine(game, "appdata0.rpf"));
                var savedSrc = TorrentRepair.SourcesProvider;
                TorrentRepair.SourcesProvider = () => [new TorrentSource(key, torrent.Name, encoded, null)];
                try
                {
                    var ropt = new TorrentRepair.Options([new IPEndPoint(IPAddress.Loopback, port)], Network: false, NoSources: TimeSpan.FromSeconds(30), CacheDir: Path.Combine(root, "cache-reparo"));
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                    var r = await TorrentRepair.RepairAsync(game, ["appdata0.rpf"], null, ropt, cts.Token);
                    check(r.Fixed.Contains("appdata0.rpf") && File.ReadAllBytes(Path.Combine(game, "appdata0.rpf")).SequenceEqual(files.First(f => f.Rel == "appdata0.rpf").Data),
                        "share: another player repairs appdata0.rpf from it");
                }
                catch (Exception ex) { check(false, "share: another player repairs appdata0.rpf from it (" + ex.Message + ")"); }
                finally { TorrentRepair.SourcesProvider = savedSrc; }
                check(sharer.Snapshot().Sent > 0, "share: it counts what was sent");

                // pausado (o jogo abriu): solta os arquivos
                await sharer.PauseAsync();
                check(sharer.Snapshot().State == TorrentShare.State.Paused, "share: pauses");
                var released = true;
                foreach (var rel in present)
                    try { using var _ = new FileStream(S(rel), FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
                    catch (IOException) { released = false; }
                check(released, "share: paused, no file is held open");
                await sharer.ResumeAsync();
                check(sharer.Snapshot().State == TorrentShare.State.Sharing, "share: resumes");
            }
            finally { await sharer.DisposeAsync(); }

            foreach (var rel in present)
                check(File.ReadAllBytes(S(rel)).SequenceEqual(before[rel]) && File.GetLastWriteTimeUtc(S(rel)) == old, $"share: {rel} was not touched");
            check(!File.Exists(S("xbs_logo.png")), "share: a missing file is not created");
            check(Directory.GetFiles(share, "*", SearchOption.AllDirectories).Length == present.Count, "share: nothing new appears in the folder");

            // de novo: usa a conferência guardada
            var again = new TorrentShare(0, opt with { Port = TorrentRepairTests.FreePort() });
            try
            {
                await again.StartAsync([item], wholeGame: false, CancellationToken.None);
                check(again.SavedChecks == 1 && again.Snapshot().State == TorrentShare.State.Sharing, "share: the saved check is reused");
            }
            finally { await again.DisposeAsync(); }

            // um arquivo mudou: confere de novo
            File.SetLastWriteTimeUtc(S("anim.rpf"), old.AddMinutes(1));
            var changed = new TorrentShare(0, opt with { Port = TorrentRepairTests.FreePort() });
            try
            {
                await changed.StartAsync([item], wholeGame: false, CancellationToken.None);
                check(changed.SavedChecks == 0, "share: a changed file makes it check again");
            }
            finally { await changed.DisposeAsync(); }

            // a pasta inteira: o arquivo grande entra
            var whole = new TorrentShare(0, opt with { Port = TorrentRepairTests.FreePort() });
            try
            {
                var small = 0L;
                var s0 = new TorrentShare(0, opt with { Port = TorrentRepairTests.FreePort() });
                try { await s0.StartAsync([item], wholeGame: false, CancellationToken.None); small = s0.Snapshot().Ready; }
                finally { await s0.DisposeAsync(); }
                await whole.StartAsync([item], wholeGame: true, CancellationToken.None);
                check(whole.Snapshot().Ready > small, "share: the whole folder shares more (" + whole.Snapshot().Ready + " > " + small + ")");
            }
            finally { await whole.DisposeAsync(); }

            // nada bate: não anuncia
            var empty = Path.Combine(root, "vazia");
            Directory.CreateDirectory(empty);
            var none = new TorrentShare(0, opt with { Port = TorrentRepairTests.FreePort() });
            try
            {
                await none.StartAsync([item with { Dir = empty }], wholeGame: false, CancellationToken.None);
                check(none.Snapshot().State == TorrentShare.State.Nothing, "share: with nothing that matches it does not share");
                check(Directory.GetFileSystemEntries(empty).Length == 0, "share: an empty folder stays empty");
            }
            finally { await none.DisposeAsync(); }
        }
        finally { TorrentShare.SmallFileMax = savedMax; }
    }
}
