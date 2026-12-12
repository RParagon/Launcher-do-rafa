using LauncherDoRafa;

/// <summary>Desinstalar e apagar tudo / Recomeçar do zero / aviso de port parado: o que sai, o que nunca sai e as configurações.</summary>
static class WipeTests
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var game = Path.Combine(root, "GTA VI");
        var port = Path.Combine(game, "larp");
        var home = Path.Combine(root, "AppData", "larp");
        var other = Path.Combine(root, "AppData", "vodka");
        var launcher = Path.Combine(root, "Launcher", "LauncherDoRafa.exe");
        Directory.CreateDirectory(Path.Combine(port, "Larp", "bin"));
        File.WriteAllText(Path.Combine(port, "Larp", "bin", "larp.exe"), "x");
        Directory.CreateDirectory(Path.Combine(home, "data", "7952987A", "saves"));
        File.WriteAllText(Path.Combine(home, "data", "7952987A", "saves", "slot0"), "save");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(game, FullWipe.GameExe), "game");
        File.WriteAllText(Path.Combine(game, "data.rpf"), "rpf");
        File.WriteAllText(Path.Combine(game, "amd_fidelityfx_dx12.dll"), "dll");
        File.WriteAllText(Path.Combine(game, "victory-nvidia.exe"), "v");
        Directory.CreateDirectory(Path.GetDirectoryName(launcher)!);
        File.WriteAllText(launcher, "me");

        // a lista do que sai de um port
        var logs = Path.Combine(root, "logs");
        Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(logs, "jogo-larp.log"), "l");
        File.WriteAllText(Path.Combine(logs, "jogo-larp-amd.log"), "l");
        File.WriteAllText(Path.Combine(logs, "launcher.log"), "l");
        var portLogs = FullWipe.LogsOf(logs, "larp").ToList();
        check(portLogs.Count == 1 && portLogs[0].EndsWith("jogo-larp.log"), "wipe: only this port's logs (not larp-amd's, not the launcher's)");
        var partial = Path.Combine(root, "downloads");
        Directory.CreateDirectory(partial);
        File.WriteAllText(Path.Combine(partial, "larp_v3.5_larp.zip.part"), "p");
        File.WriteAllText(Path.Combine(partial, "larp-amd_v1_larp.zip"), "p");
        var partials = FullWipe.PartialsOf(partial, port, game).ToList();
        check(partials.Count == 1 && partials[0].EndsWith("larp_v3.5_larp.zip.part"), "wipe: only this port's half downloads");
        var paths = FullWipe.PathsFor(port, null, home, [Path.Combine(home, "cache"), .. portLogs, .. partials]);
        check(paths.Count == 4 && paths.Contains(FullWipe.Norm(port)) && paths.Contains(FullWipe.Norm(home)), "wipe: program, home, log and download, nested ones folded in");
        check(FullWipe.PathsFor(null, Path.Combine(game, "victory-nvidia.exe"), home).Count == 2, "wipe: Victory NVIDIA = the root exe + its home");

        // o filtro de segurança
        string[] roots = [home, logs, partial];
        string[] keep = [launcher, other];
        check(FullWipe.WhyNot(port, game, roots, keep) is null, "wipe: the port folder inside the game folder can go");
        check(FullWipe.WhyNot(home, game, roots, keep) is null, "wipe: the port's own home can go");
        check(FullWipe.WhyNot(game, game, roots, keep) is not null, "wipe: never the game folder");
        check(FullWipe.WhyNot(root, game, [root], keep) is not null, "wipe: never a folder around the game folder");
        check(FullWipe.WhyNot(Path.Combine(game, FullWipe.GameExe), game, roots, keep) is not null, "wipe: never the game exe");
        check(FullWipe.WhyNot(Path.Combine(game, "data.rpf"), game, roots, keep) is not null, "wipe: never .rpf");
        check(FullWipe.WhyNot(Path.Combine(game, "amd_fidelityfx_dx12.dll"), game, roots, keep) is not null, "wipe: never a game DLL");
        check(FullWipe.WhyNot(Path.Combine(game, "victory-nvidia.exe"), game, roots, keep) is null, "wipe: the loose victory exe can go");
        check(FullWipe.WhyNot(other, game, roots, keep) is not null, "wipe: another port's folder never goes");
        check(FullWipe.WhyNot(Path.GetDirectoryName(launcher)!, game, [root], keep) is not null, "wipe: never the folder holding the launcher");
        check(FullWipe.WhyNot(Path.GetPathRoot(root)!, game, [Path.GetPathRoot(root)!], []) is not null, "wipe: never a drive root");
        check(FullWipe.WhyNot("relative/path", game, roots, keep) is not null, "wipe: never a relative path");
        var sneaky = Path.Combine(game, "mods");
        Directory.CreateDirectory(sneaky);
        File.WriteAllText(Path.Combine(sneaky, "x.rpf"), "rpf");
        check(FullWipe.WhyNot(sneaky, game, roots, keep) is not null, "wipe: a folder with game files inside never goes");

        // o backup dos saves e o apagar de verdade
        var zip = FullWipe.BackupSaves([("larp", Path.Combine(home, "data", "7952987A"))], "larp", Path.Combine(root, "Docs"), new DateTime(2026, 12, 12, 21, 40, 0));
        check(zip is not null && Path.GetFileName(zip) == "saves-backup-larp-20261212-2140.zip", "wipe: the saves zip has the agreed name");
        using (var z = System.IO.Compression.ZipFile.OpenRead(zip!))
            check(z.Entries.Any(e => e.FullName == "saves/slot0"), "wipe: single-port zip has saves/ at the root (importable)");
        check(FullWipe.BackupSaves([("x", Path.Combine(root, "nada"))], "x", Path.Combine(root, "Docs"), DateTime.Now) is null, "wipe: no saves, no zip");
        var all = paths.Append(Path.Combine(game, "data.rpf")).Append(other).ToList();
        var refused = await FullWipe.DeleteAsync(all, game, roots, keep, TimeSpan.FromMilliseconds(10));
        check(!Directory.Exists(port) && !Directory.Exists(home) && !File.Exists(Path.Combine(logs, "jogo-larp.log")), "wipe: everything of the port is gone");
        check(refused.Count == 2 && File.Exists(Path.Combine(game, "data.rpf")) && Directory.Exists(other), "wipe: the refused ones stay and are reported");
        check(File.Exists(Path.Combine(game, FullWipe.GameExe)) && File.Exists(launcher) && File.Exists(zip!), "wipe: the game, the launcher and the backup stay");
        check(FullWipe.Leftovers(paths).Count == 0, "wipe: 0 MB left");
        var nested = Path.Combine(game, "whiplash", "v2");
        Directory.CreateDirectory(nested);
        await FullWipe.DeleteAsync([nested], game, [], [], TimeSpan.Zero);
        check(!Directory.Exists(Path.Combine(game, "whiplash")) && Directory.Exists(game), "wipe: empty parent folders inside the game folder go, the game folder stays");

        // configurações
        var s = new Settings { InstallId = "pc-123", GamePath = game };
        s.PinnedVersion[Larp.Key] = "v3.5";
        s.LarpOptions["X"] = "1";
        s.WantedPorts.Add(Larp.Key);
        s.PortUsedAt[Larp.Key] = DateTime.Now;
        s.PortHomes[Larp.Key] = home;
        s.PinnedVersion[Larp.VodkaKey] = "v1";
        s.SetInstalled(game, new InstallRecord { Tag = "v3.5" }, Larp.Key);
        FullWipe.ForgetPort(s, Larp.Key, game);
        check(s.InstalledFor(game, Larp.Key) is null && !s.PinnedVersion.ContainsKey(Larp.Key) && s.LarpOptions.Count == 0 && s.WantedPorts.Count == 0
              && !s.PortUsedAt.ContainsKey(Larp.Key) && !s.PortHomes.ContainsKey(Larp.Key), "wipe: the port's settings are forgotten");
        check(s.PinnedVersion.ContainsKey(Larp.VodkaKey), "wipe: other ports' settings stay");
        var fresh = FullWipe.Fresh(s);
        check(fresh.InstallId == "pc-123" && fresh.GamePath == "" && fresh.PinnedVersion.Count == 0, "reset: first-run settings keep only the PC id");

        // aviso de port parado
        var now = new DateTime(2026, 12, 12);
        var u = new Settings();
        u.PortUsedAt["a"] = now.AddDays(-30);
        u.PortUsedAt["b"] = now.AddDays(-20);
        u.PortUsedAt["c"] = now.AddDays(-2);
        u.PortUsedAt["d"] = now.AddDays(-40);
        UnusedPorts.Candidate C(string p, int installedDaysAgo, long size) => new(p, now.AddDays(-installedDaysAgo), size);
        var list = new List<UnusedPorts.Candidate> { C("a", 60, 5), C("b", 60, 9), C("c", 60, 50), C("d", 3, 70), C("e", 13, 80), C("f", 30, 1) };
        check(UnusedPorts.Pick(list, u, current: null, now)?.Port == "b", "unused: the biggest idle one (c played 2 days ago, d just installed, e 13 days)");
        check(UnusedPorts.Pick(list, u, current: "b", now)?.Port == "a", "unused: never the current port");
        UnusedPorts.Keep(u, "a");
        UnusedPorts.Snooze(u, "b", now);
        check(UnusedPorts.Pick(list, u, current: null, now)?.Port == "f", "unused: Manter and Agora não skip the port (f: installed 30 days, never played)");
        check(UnusedPorts.Pick(list.Where(c => c.Port != "e").ToList(), u, current: null, now.AddDays(8))?.Port == "b", "unused: the snooze ends after 7 days");
        var only = new List<UnusedPorts.Candidate> { C("x", 100, 10) };
        var v = new Settings();
        v.PortUsedAt["x"] = now.AddDays(-50);
        check(UnusedPorts.Pick(only, v, null, now) is null, "unused: never the last played port");
        check(UnusedPorts.Pick([new UnusedPorts.Candidate("y", null, 10)], new Settings(), null, now) is null, "unused: no dates, no nudge");
        check(UnusedPorts.Pick([C("z", 14, 10)], new Settings(), null, now)?.Port == "z", "unused: 14 days is the threshold");
    }
}
