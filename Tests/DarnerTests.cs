using LauncherDoRafa;

/// <summary>
/// Darner da base nova (v2026.12.10.01 em diante, sem o "play"; report #109): o JOGAR com "run ... --execute", o "play"
/// para as antigas, o erro do clap como "não abriu" e o CONFIGURAR sem opções para a base nova.
/// </summary>
static class DarnerTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        var before = Environment.GetEnvironmentVariable("DARNER_HOME");
        var home = Path.Combine(root, "darner-ldr");
        Environment.SetEnvironmentVariable("DARNER_HOME", home);
        try
        {
            // a versão instalada decide
            check(Darner.NewBaseTag("v2026.12.08.01") == false, "darner: v2026.12.08.01 is the old base (play)");
            check(Darner.NewBaseTag("v2026.12.04.01") == false, "darner: v2026.12.04.01 is the old base");
            check(Darner.NewBaseTag("v2026.12.10.01") == true, "darner: v2026.12.10.01 is the first new-base version");
            check(Darner.NewBaseTag("v2026.12.11.02") == true, "darner: v2026.12.11.02 (report #109) is the new base");
            check(Darner.NewBaseTag("darner-v2026.12.10.05") == true, "darner: a mirror tag is read too");
            check(Darner.NewBaseTag("v2027.01.02.01") == true, "darner: later years are the new base");
            check(Darner.NewBaseTag("") is null && Darner.NewBaseTag(null) is null && Darner.NewBaseTag("local") is null, "darner: unknown tags decide nothing");

            // JOGAR
            var game = Path.Combine(root, "jogo com espaço");
            Directory.CreateDirectory(Path.Combine(game, Darner.Folder));
            var exe = Path.Combine(game, Darner.Folder, Darner.ExeName);
            File.WriteAllText(exe, "darner");
            var gameExe = Path.Combine(game, "game_scarlett_master.exe");
            var old = Darner.PlayInfo(exe, gameExe, newBase: false);
            check(old.ArgumentList.SequenceEqual(new[] { "play", gameExe }), "darner: old base opens with play <game exe>");
            var nw = Darner.PlayInfo(exe, gameExe, newBase: true);
            check(nw.ArgumentList.SequenceEqual(new[] { "run", gameExe, "--execute" }), "darner: new base opens with run <game exe> --execute");
            check(!nw.ArgumentList.Contains("play") && !nw.ArgumentList.Contains("--console"), "darner: no play and no --console (the F1 menu chooses the console)");
            check(nw.Environment["DARNER_HOME"] == home && Directory.Exists(home), "darner: always the launcher's DARNER_HOME");
            check(!nw.Environment.Keys.Any(k => k.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)), "darner: no VICTORY_* from other ports");
            var marked = new System.Diagnostics.ProcessStartInfo(exe);
            marked.Environment["DARNER_HOME_PICKED"] = "1";
            marked.Environment["DARNER_CACHE_DIR_PICKED"] = "1";
            marked.Environment["DARNER_DATA_DIR_PICKED"] = "1";
            marked.Environment["DARNER_PANEL"] = "1";
            Darner.With(marked);
            check(!marked.Environment.ContainsKey("DARNER_HOME_PICKED") && !marked.Environment.ContainsKey("DARNER_CACHE_DIR_PICKED")
                  && !marked.Environment.ContainsKey("DARNER_DATA_DIR_PICKED"), "darner: no *_PICKED markers (the launcher's DARNER_HOME counts as set outside)");
            check(marked.Environment["DARNER_PANEL"] == "1", "darner: the player's own DARNER_* stay");

            // PRÉ-COMPILAR
            var oldPre = Darner.PreloadSteps(exe, game + "\\", gameExe, newBase: false)[0];
            check(oldPre.ArgumentList[0] == "preload" && oldPre.ArgumentList[1] == game && oldPre.ArgumentList.Contains("--all"), "darner: old preload takes the game folder");
            var newPre = Darner.PreloadSteps(exe, game, gameExe, newBase: true)[0];
            check(newPre.ArgumentList.SequenceEqual(new[] { "preload", gameExe, "--all", "--jobs", newPre.ArgumentList[4] }) && int.Parse(newPre.ArgumentList[4]) > 0,
                "darner: new preload takes the game exe, --all and --jobs N");

            // o "play" recusado pela base nova (a saída de verdade do report #109)
            const string clap = "error: unrecognized subcommand 'play'\r\n\r\n  tip: a similar subcommand exists: 'run'\r\n\r\nUsage: darner.exe [OPTIONS] <COMMAND>\r\n\r\nFor more information, try '--help'.\r\n";
            check(Darner.PlayRefused(clap, 2), "darner: clap refusing play is detected");
            check(Darner.PlayRefused(null, 2) && !Darner.PlayRefused(null, 0) && !Darner.PlayRefused(null, null), "darner: without output, only clap's exit code 2 counts");
            check(!Darner.PlayRefused("log            C:\\darner-ldr\\logs\\darner-play-1.log\nconsole        Series X\n", 1), "darner: other output is not a refused play");
            check(!Darner.PlayRefused("error: unrecognized subcommand 'warm'\nUsage: darner.exe", 2), "darner: another refused subcommand is not play");

            // lembra que este darner.exe abre com o "run"
            check(!Darner.RememberedRun(exe) && !Darner.IsNewBase("", exe) && !Darner.IsNewBase("v2026.12.08.01", exe), "darner: nothing remembered yet");
            check(Darner.IsNewBase("v2026.12.11.02", exe), "darner: the tag alone switches to run");
            Darner.RememberRun(exe);
            check(Darner.RememberedRun(exe) && Darner.IsNewBase("", exe) && Darner.IsNewBase("v2026.12.08.01", exe), "darner: a refused play is remembered for this darner.exe");
            File.WriteAllText(exe, "another darner.exe");
            check(!Darner.IsNewBase("v2026.12.08.01", exe), "darner: another darner.exe decides by its tag again");

            // o erro do clap vira "não abriu", com um aviso claro
            check(ErrorReports.CommandLineError(clap) == "error: unrecognized subcommand 'play'", "clap: the error line is found");
            check(ErrorReports.CommandLineError("error: something went wrong in the game\nok\n") is null, "clap: an error line without Usage/--help is not a command line error");
            check(ErrorReports.CommandLineError("") is null && ErrorReports.CommandLineError(null) is null, "clap: nothing in, nothing out");
            check(ErrorReports.Classify("error: unrecognized subcommand 'play'")?.Code == "linha_de_comando", "clap: known problem for a refused command");
            check(ErrorReports.Classify("error: unexpected argument '--set' found")?.Code == "linha_de_comando", "clap: unexpected argument too");
            // report #246: sem placa que sirva, o port abriu no desenhista de software do Windows e caiu nele
            check(ErrorReports.Classify("INFO larp_gpu::host: host GPU: Microsoft Basic Render Driver vendor=0x1414 device=0x008c vram_mb=0")?.Code == "placa_software"
                  && ErrorReports.Classify("larp: unhandled exception 0xc0000094 at d3d10warp.dll+0x1f7e77")?.PortTarget == OldWolf.Key, "Windows' software renderer: known problem, Old Wolf");
            // report #243: o pânico de um pipeline que o larp segura não é a linha da queda
            var caught = Path.Combine(Path.GetTempPath(), "ldr-crash-" + Guid.NewGuid().ToString("N") + ".log");
            File.WriteAllText(caught, "thread 'larp-pipelines-1' (8116) panicked at crates\\larp-shader\\src\\structure.rs:311:35:\nindex out of bounds\nnote: run with RUST_BACKTRACE=1\n"
                + "ERROR larp_gpu::pipeline::make: host pipeline: compilation panicked, marking this pipeline failed key=c6\nINFO fps 16.5\n");
            var real = Path.Combine(Path.GetTempPath(), "ldr-crash-" + Guid.NewGuid().ToString("N") + ".log");
            File.WriteAllText(real, "INFO fps 30\nthread 'main' panicked at crates\\larp\\src\\main.rs:10:5:\nboom\n");
            check(ErrorReports.CrashLine(caught) is null && ErrorReports.CrashLine(real)?.Contains("panicked at") == true, "A caught pipeline panic is not the crash line; a real panic is");
            File.Delete(caught); File.Delete(real);

            // CONFIGURAR: nada do darner-settings.txt para a base nova
            check(DarnerSettings.OptionsFor(newBase: true).Length == 0, "darner settings: no launcher options for the new base");
            check(DarnerSettings.OptionsFor(newBase: false).Any(o => o.Var == "DARNER_MENU_CONSOLE"), "darner settings: the old options stay for the old base");
            check(Darner.TitleSettingsFile == Path.Combine(home, "data", "7952987A", "settings.ini"), "darner: the new base's settings.ini in the launcher's DARNER_HOME");

            // o que baixar antes do JOGAR na base nova (as escolhas do F1, sdk_offer.rs)
            Directory.CreateDirectory(Path.GetDirectoryName(Darner.MenuFile)!);
            File.WriteAllText(Darner.MenuFile, "\uFEFFupscaler = fsr\r\nframe_generation=\r\nconsole=series-s\r\n");
            var menu = Darner.MenuValues();
            check(menu.GetValueOrDefault("upscaler") == "fsr" && !menu.ContainsKey("frame_generation") && menu["console"] == "series-s", "darner: the F1 choices are read (empty values are as unset)");
            var none = new Dictionary<string, string>();
            check(Darner.NeedsDlssNew(none, "NVIDIA GeForce RTX 5080") && !Darner.NeedsFsrNew(none, "NVIDIA GeForce RTX 5080"), "darner new: an RTX by default uses DLSS only");
            check(!Darner.NeedsDlssNew(none, "NVIDIA GeForce GTX 1660") && Darner.NeedsFsrNew(none, "NVIDIA GeForce GTX 1660"), "darner new: no RTX, FSR by default");
            check(Darner.NeedsFsrNew(menu, "NVIDIA GeForce RTX 4070"), "darner new: FSR picked in F1");
            var fg = new Dictionary<string, string> { ["frame_generation"] = "2x" };
            check(Darner.NeedsFsrNew(fg, "NVIDIA GeForce RTX 3080") && Darner.NeedsDlssNew(fg, "NVIDIA GeForce RTX 3080"), "darner new: frame generation on an RTX 30 is FSR's (and DLSS upscaling)");
            check(!Darner.NeedsFsrNew(fg, "NVIDIA GeForce RTX 4090"), "darner new: frame generation on an RTX 40 is DLSS's");
            Native(root, home, game, exe, gameExe, check);
            check(Darner.RtxGeneration("NVIDIA GeForce RTX 5080") == 50 && Darner.RtxGeneration("NVIDIA GeForce RTX 2060 SUPER") == 20 && Darner.RtxGeneration("AMD Radeon RX 7800 XT") is null, "darner: RTX generation");
        }
        finally { Environment.SetEnvironmentVariable("DARNER_HOME", before); }
    }

    /// <summary>A versão que roda o jogo como programa do Windows (v2026.12.23.01).</summary>
    private static void Native(string root, string home, string game, string exe, string gameExe, Action<bool, string> check)
    {
        const string tag = "v2026.12.23.01";
        check(Darner.HasNative(tag) && Darner.HasNative("darner-" + tag) && Darner.HasNative("v2027.01.01.01"), "darner native: v2026.12.23.01 and later");
        check(!Darner.HasNative("v2026.12.22.01") && !Darner.HasNative("v2026.12.14.08") && !Darner.HasNative(null) && !Darner.HasNative("local"), "darner native: not the earlier or unknown versions");

        check(Darner.UseNative(tag, true, false, false, false, false, false), "darner native: used by default");
        check(!Darner.UseNative("v2026.12.22.01", true, false, false, false, false, false) && !Darner.UseNative(tag, false, false, false, false, false, false),
            "darner native: needs the version and the game exe it looks for");
        check(!Darner.UseNative(tag, true, true, false, false, false, false) && !Darner.UseNative(tag, true, false, true, false, false, false)
              && !Darner.UseNative(tag, true, false, false, true, false, false) && !Darner.UseNative(tag, true, false, false, false, true, false)
              && !Darner.UseNative(tag, true, false, false, false, false, true), "darner native: mod menu, mods, wheel, truekeys always or the classic choice open the classic way");
        check(!Darner.PickedClassic(null, null) && Darner.PickedClassic(null, "classic") && !Darner.PickedClassic("native", "classic")
              && Darner.PickedClassic(" Classic ", "native") && Darner.PickedClassic("what", "classic"), "darner native: the environment goes before the F1 choice (native.rs)");

        // sem nenhum argumento: com qualquer um o darner.exe abre do jeito clássico
        var psi = Darner.NativeInfo(exe, gameExe, keyboard: true);
        check(psi.ArgumentList.Count == 0 && psi.Arguments.Length == 0 && psi.FileName == exe, "darner native: darner.exe with no arguments");
        check(psi.Environment["DARNER_GAME_DIR"] == game && psi.Environment["DARNER_HOME"] == home && psi.Environment.ContainsKey("DARNER_CONTROLS_INI"), "darner native: the game folder, the same home and keys");
        check(psi.Environment["DARNER_MNK"] == "1" && !Darner.NativeInfo(exe, gameExe, keyboard: false).Environment.ContainsKey("DARNER_MNK"), "darner native: its own keyboard and mouse only when asked");

        check(!Darner.HasMods(home), "darner native: no mods folder");
        var mods = Path.Combine(home, "mods");
        Directory.CreateDirectory(mods);
        File.WriteAllText(Path.Combine(mods, "leia.txt"), "");
        check(!Darner.HasMods(home), "darner native: a text file is not a mod");
        File.WriteAllText(Path.Combine(mods, "Mod.ASI"), "");
        check(Darner.HasMods(home), "darner native: an .asi is a mod");

        // o darner.exe de dentro da pasta native é o jogo montado, nunca o port
        var native = Path.Combine(game, Darner.Folder, Darner.NativeFolder);
        Directory.CreateDirectory(native);
        File.WriteAllText(Path.Combine(native, Darner.ExeName), "game");
        check(Darner.Exe(game, null) == exe, "darner native: the port's exe next to the native folder");
        var kept = File.ReadAllBytes(exe);
        File.Delete(exe);
        check(Darner.Exe(game, null) is null, "darner native: native\\darner.exe is never taken for the port");
        File.WriteAllBytes(exe, kept);

        // parar o preparo por trás (preparing.lock preso, preparing.stop)
        var (held, stop) = (Path.Combine(native, "preparing.lock"), Path.Combine(native, "preparing.stop"));
        bool Stop(TimeSpan wait) => Task.Run(() => Darner.StopBackgroundAsync(game, CancellationToken.None, wait)).GetAwaiter().GetResult();
        check(Stop(TimeSpan.Zero), "darner native: nothing in the background");
        File.WriteAllText(held, "");
        check(Stop(TimeSpan.Zero) && !File.Exists(stop), "darner native: a leftover lock file is not work in progress");
        if (OperatingSystem.IsWindows())
        {
            using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                check(!Stop(TimeSpan.FromMilliseconds(300)) && !File.Exists(stop), "darner native: work that does not stop is reported, without leaving the stop file");
            var working = new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var asked = false;
            var worker = Task.Run(async () =>
            {
                for (var i = 0; i < 200 && !(asked = File.Exists(stop)); i++) await Task.Delay(20);
                working.Dispose();
            });
            check(Stop(TimeSpan.FromSeconds(10)) && asked && !File.Exists(stop), "darner native: the background work is asked to stop, and the stop file goes away");
            worker.Wait();
        }
        using (var me = System.Diagnostics.Process.GetCurrentProcess()) check(!Darner.IsBackground(me), "darner native: another program is not Darner's background work");

        // o log do preparo por trás não é o da partida
        var logs = Path.Combine(root, "logs");
        Directory.CreateDirectory(logs);
        var play = Path.Combine(logs, "darner-play-1-native.log");
        File.WriteAllText(play, "x");
        File.SetLastWriteTimeUtc(play, DateTime.UtcNow.AddMinutes(-5));
        File.WriteAllText(Path.Combine(logs, "darner-play-1-native-pipelines.log"), "x");
        check(ErrorReports.NewestLog(logs) == play, "darner native: the game's log, not the background preparation's");
    }
}
