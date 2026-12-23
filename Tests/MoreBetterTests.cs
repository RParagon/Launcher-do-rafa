using LauncherDoRafa;

/// <summary>
/// O Larp More Better nos dois formatos de pacote: até a v0.6.3 (launch.ps1 e settings.ini) e da v0.7 em diante
/// (larp-launcher.exe, version.json com "config_schema" e o lmb.toml). Tudo numa pasta temporária: nada na pasta do port
/// deste PC.
/// </summary>
static class MoreBetterTests
{
    // o version.json da 0.8.1 e o da v0.6.3, como vêm nos pacotes
    private const string New = """{"version": "0.8.1", "compat_version": "v0.8.1", "config_schema": 1, "cache_epoch": "v080-a", "shader_hash": "1b3e"}""";
    private const string Old = """{"version": "v0.6.3"}""";

    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "ldr-lmb-" + Guid.NewGuid().ToString("N"));
        var mb = Larp.LarpMbPort;
        var home = Path.Combine(root, "larp-more-better");
        var toml = Path.Combine(home, "lmb.toml");
        var game = Path.Combine(root, "jogo");
        var bin = Path.Combine(game, "larp-more-better", "bin");
        var exe = Path.Combine(bin, "larp.exe");
        void Put(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
        PortData.Apply(new Settings { PortHomes = new() { [Larp.LarpMbKey] = home } });
        try
        {
            check(mb.Home == home && mb.MoreBetterToml == toml, "Larp More Better: the test runs in its own data folder");
            Put(exe, "x");

            // --- a v0.6.3 continua como era
            Put(Path.Combine(bin, "version.json"), Old);
            Put(Path.Combine(bin, "dlss", "nvngx_dlss.dll"), "x");
            var ini = Path.Combine(home, "data", "7952987A", "settings.ini");
            Put(ini, "[picture]\r\nframe_generation = 2x\r\nframe_generator = fsr\r\nupscaler = dlss\r\nupscaler_mode = performance\r\nresolution = 2560x1440\r\nframe_rate = 90\r\n"
                     + "borderless = off\r\nsync_interval = 1\r\nreflex = default\r\nshadow_quality = high ; nota\r\n");
            var before = mb.PlayInfo(exe, game, new Dictionary<string, string> { ["LP_UPSCALER"] = "dlss quality" });
            check(!before.ArgumentList.Contains("--config") && !File.Exists(toml), "Larp More Better v0.6.3: no --config and no lmb.toml");
            check(Larp.MoreBetterDefaults.All(d => before.Environment[d.Name] == d.Value) && before.Environment["LARP_CACHE_DIR"] == mb.CacheDir
                  && before.Environment["LARP_DLSS_PATH"] == Path.Combine(bin, "dlss") && before.Environment["LARP_FRAME_RATE"] == "60"
                  && before.Environment["LARP_DS_TRIGGERS"] == "1" && before.Environment["LARP_UPSCALER"] == "dlss", "Larp More Better v0.6.3: opens as before");
            check(LarpPort.GameMenuChoices(mb.DataDir)["LP_GAME_FG"] == "2x", "Larp More Better v0.6.3: the F10 choices come from settings.ini");

            // --- o pacote da 0.8: a DLL do DLSS na streamline\, o version.json com config_schema
            Directory.Delete(Path.Combine(bin, "dlss"), true);
            Put(Path.Combine(bin, "dlss", "nvngx_dlssd.dll"), "x");
            Put(Path.Combine(bin, "streamline", "nvngx_dlss.dll"), "x");
            Put(Path.Combine(bin, "streamline", "sl.interposer.dll"), "x");
            Put(Path.Combine(bin, "version.json"), New);
            var psi = mb.PlayInfo(exe, game, new Dictionary<string, string>());
            var args = psi.ArgumentList.ToList();
            check(args[0] == "run" && args[1].EndsWith("game_scarlett_master.exe") && args[2] == "--execute" && args.IndexOf("--config") is > 0 and var at && args[at + 1] == toml
                  && at < args.IndexOf("--") && args[^1] == "-skipToIIS", "Larp More Better 0.8: larp.exe run with --config <lmb.toml>, before the game's arguments");
            check(psi.Environment["LARP_DATA_DIR"] == mb.DataDir && psi.Environment["LARP_CACHE_DIR"] == Path.Combine(mb.CacheDir, "v080-a") && psi.Environment["LARP_TRAINER"] == "1",
                  "Larp More Better 0.8: the same data folder, a cache folder for the new shaders");
            check(!Larp.MoreBetterDefaults.Any(d => psi.Environment.ContainsKey(d.Name))
                  && !new[] { "LARP_SDL_PATH", "LARP_STREAMLINE_DIR", "LARP_DLSS_PATH", "LARP_FSR_PATH", "LARP_FRAME_RATE", "LARP_DS_TRIGGERS", "LARP_PROMPTS" }.Any(psi.Environment.ContainsKey),
                  "Larp More Better 0.8: nothing of the old launch.ps1 locks the F10 rows");

            // o F10 da v0.6.3 vai para o lmb.toml uma vez, e o settings.ini fica para quem voltar
            var text = File.ReadAllText(toml);
            check(text.StartsWith("[display]\nframe_rate = 90\nwindow_mode = \"windowed\"\n") && text.Contains("\n[graphics.game]\n")
                  && text.Contains("\nframe_generation = \"2x\"\n") && text.Contains("\nupscaler_mode = \"performance\"\n") && text.Contains("\nresolution = \"2560x1440\"\n")
                  && text.Contains("\nshadow_quality = \"high\"\n"), "Larp More Better 0.8: the v0.6.3 F10 choices go to lmb.toml");
            check(!text.Contains("sync_interval") && !text.Contains("reflex") && File.Exists(ini), "Larp More Better 0.8: defaults and retired rows stay out, settings.ini stays");
            File.WriteAllText(toml, "[display]\nframe_rate = 0\n");
            mb.PlayInfo(exe, game, new Dictionary<string, string>());
            check(File.ReadAllText(toml) == "[display]\nframe_rate = 0\n", "Larp More Better 0.8: an existing lmb.toml is never rewritten");

            // o CONFIGURAR continua por variável
            var chosen = mb.PlayInfo(exe, game, new Dictionary<string, string>
            {
                ["LP_FPS"] = "120", ["LP_UPSCALER"] = "dlss quality", ["LP_CONSOLE"] = "s", ["LP_BUDGET"] = "2500", ["LP_HDR"] = "1", ["LP_DSTRIG"] = "0", ["LP_PROMPTS"] = "xbox",
            });
            check(chosen.Environment["LARP_FRAME_RATE"] == "120" && chosen.Environment["LARP_UPSCALER"] == "dlss" && chosen.Environment["LARP_HDR"] == "1"
                  && chosen.Environment["LARP_DS_TRIGGERS"] == "0" && chosen.Environment["LARP_PROMPTS"] == "xbox"
                  && chosen.ArgumentList.Contains("series-s") && chosen.ArgumentList.Contains("2500"), "Larp More Better 0.8: CONFIGURE still applies (DLSS found in streamline\\)");
            check(mb.PlayInfo(exe, game, new Dictionary<string, string> { ["LP_FPS"] = "60" }).Environment["LARP_FRAME_RATE"] == "60", "Larp More Better 0.8: 60 fps chosen here wins over the F10");
            File.Delete(Path.Combine(bin, "streamline", "nvngx_dlss.dll"));
            check(mb.PlayInfo(exe, game, new Dictionary<string, string> { ["LP_UPSCALER"] = "dlss quality" }).Environment["LARP_UPSCALER"] == "fsr", "Larp More Better 0.8: without the DLSS file, FSR");

            // o F10 da 0.8 lido e a geração de quadros desligada no lmb.toml (com os nomes que o motor grava)
            File.WriteAllText(toml, "[graphics]\nupscaler = \"fsr\" # nota\nfg_backend = \"mvfg\"\nfg_multiplier = \"3x\"\n[display]\nresolution = \"match_monitor\"\n");
            File.SetLastWriteTimeUtc(toml, DateTime.UtcNow.AddMinutes(1));
            var menu = LarpPort.GameMenuChoices(mb.DataDir);
            check(menu["LP_GAME_FG"] == "3x" && menu["LP_GAME_FG_TYPE"] == "mvfg" && menu["LP_GAME_UPSCALER"] == "fsr" && menu["LP_GAME_RES"] == "match_monitor",
                  "Larp More Better 0.8: the F10 choices come from lmb.toml");
            check(LarpPort.FrameGenOn(mb.DataDir) && LarpPort.TurnOffFrameGen(mb.DataDir) && !LarpPort.FrameGenOn(mb.DataDir)
                  && File.ReadAllText(toml).Contains("fg_multiplier = \"off\"\n") && File.ReadAllText(toml).Contains("fg_backend = \"mvfg\"\n"), "Larp More Better 0.8: frame generation turned off in lmb.toml");

            // de volta à v0.6.3: tudo como antes, com o lmb.toml guardado
            Put(Path.Combine(bin, "version.json"), Old);
            var back = mb.PlayInfo(exe, game, new Dictionary<string, string>());
            check(!back.ArgumentList.Contains("--config") && back.Environment["LARP_CACHE_DIR"] == mb.CacheDir && back.Environment["LARP_ANISO_16"] == "1" && File.Exists(toml),
                  "Larp More Better: going back to v0.6.3 works");

            // o version.json estranho nunca derruba o JOGAR, e a pasta do cache nunca sai do lugar
            foreach (var (json, schema) in new[] { ("", 0), ("[]", 0), ("{\"config_schema\": \"1\"}", 0), ("{\"config_schema\": 0}", 0), ("{\"config_schema\": 2}", 2) })
            {
                Put(Path.Combine(bin, "version.json"), json);
                check(MoreBetterPackage.Of(bin).Schema == schema, "Larp More Better: version.json " + json);
            }
            foreach (var epoch in new[] { "..", "a/b", "v08.", "../x", "c:x", new string('a', 33) })
            {
                Put(Path.Combine(bin, "version.json"), $$"""{"config_schema": 1, "cache_epoch": "{{epoch}}"}""");
                check(MoreBetterPackage.CacheDir(mb.CacheDir, MoreBetterPackage.Of(bin)) == mb.CacheDir, "Larp More Better: cache_epoch refused: " + epoch);
            }
            check(MoreBetterPackage.Seed(null) == "[display]\nframe_rate = 60\n" && MoreBetterPackage.Seed("frame_rate = unlimited\n") == "[display]\nframe_rate = 0\n",
                  "Larp More Better 0.8: 60 fps on a first install, unlimited kept");
        }
        finally
        {
            PortData.Apply(new Settings());
            try { Directory.Delete(root, true); } catch { /* fica para a limpeza do Windows */ }
        }
    }
}
