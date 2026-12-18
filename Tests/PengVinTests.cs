using LauncherDoRafa;

/// <summary>O PengVIn (Linux): o que o launcher passa para o programa dele e o que entende do que ele diz.</summary>
static class PengVinTests
{
    public static void Run(Action<bool, string> check)
    {
        check(PengVin.Key == "pengvin" && !Larp.Is(PengVin.Key) && !MainWindow.IsWindowsPort(PengVin.Key) && MainWindow.LinuxPorts.Contains(PengVin.Key),
            "PengVIn: its own key, a Linux port and not a Windows one");
        check(PengVin.Root != PengVin.Home && !PengVin.Home.StartsWith(PengVin.Root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && PengVin.Root != LarpXmem.Root && PengVin.Home != LarpXmem.Home,
            "PengVIn: the data folder is outside the package folder (a new version replaces the package), and neither is larp-xmem's");
        check(PengVin.Options.Select(o => o.Var).Distinct().Count() == PengVin.Options.Length
            && PengVin.Options.All(o => o.Values.Length >= 2 && o.Values[0].Value.Length == 0), "PengVIn: each option once, the first value is the default");
        check(PengVin.Options.All(o => PengVin.ConfigKeys.ContainsKey(o.Var)) && PengVin.ConfigKeys.Count == PengVin.Options.Length
            && PengVin.ConfigKeys.Values.Distinct().Count() == PengVin.ConfigKeys.Count, "PengVIn: every option has its own config.toml key");
        // os relatórios do servidor só guardam chaves de letras, números e "_" (relatorios.py)
        check(PengVin.Options.All(o => o.Var.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')), "PengVIn: option names the reports server keeps");

        var src = PengVinUpdater.Source(new Config());
        check(src.MirrorOnly && src.MirrorPrefix == "pengvin-" && src.AssetName == "pengvin-linux.zip" && src.SubDir == PengVin.Folder && src.ExeName.Length == 0,
            "PengVIn: only the launcher's own builds (the origin is on Radicle), into its folder; the program is not a .exe");
        check(GitHub.CompareVersions("v0.2.4-11111111", "v0.2.3-9c429fc9") > 0 && GitHub.CompareVersions("v0.2.3-11111111", "v0.2.3-9c429fc9") == 0,
            "PengVIn: a newer version wins; two builds of the same version are told apart by date");

        string[] paths = ["--config", PengVin.ConfigFile, "--set", "paths.saves=" + PengVin.DataDir, "--set", "paths.cache=" + PengVin.CacheDir,
            "--set", "paths.logs=" + PengVin.LogDir, "--set", "paths.deps=" + PengVin.DepsDir];
        var plain = PengVin.PlayInfo("/jogos/gta/", new Dictionary<string, string>());
        check(plain.FileName == PengVin.Exe && plain.ArgumentList.SequenceEqual(["run", .. paths, "--game", "/jogos/gta"]),
            "PengVIn: run with the launcher's own config file and folders, then --game <game folder> (" + string.Join(' ', plain.ArgumentList) + ")");
        check(plain.WorkingDirectory == PengVin.Root && !plain.UseShellExecute, "PengVIn: runs from the package folder, not through a shell");

        var asked = PengVin.PlayInfo("/jogos/gta", new Dictionary<string, string>
        {
            ["PV_CONSOLE"] = "series-s", ["PV_UPSCALER"] = "fsr4", ["PV_QUALITY"] = "", ["PV_FPS"] = "16.667", ["PV_DRIVER"] = "host", ["PV_FRAMEGEN"] = "true",
        });
        check(asked.ArgumentList.SequenceEqual(["run", .. paths, "--set", "title.console=series-s", "--set", "display.upscaler=fsr4", "--set", "display.frame_generation=true",
            "--set", "display.frame_interval=16.667", "--set", "driver.vulkan=host", "--game", "/jogos/gta"]),
            "PengVIn: the chosen options go as --set key=value, the defaults are left out (" + string.Join(' ', asked.ArgumentList) + ")");
        var odd = PengVin.PlayInfo("/jogos/gta", new Dictionary<string, string> { ["PV_FPS"] = "0 --game /outra", ["PV_DRIVER"] = "bogus", ["PV_LIXO"] = "1" });
        check(odd.ArgumentList.SequenceEqual(plain.ArgumentList), "PengVIn: a value that is not one of the choices is not passed");

        var setup = PengVin.SetupInfo(new Dictionary<string, string> { ["PV_DRIVER"] = "radv" });
        check(setup.ArgumentList.SequenceEqual(["setup", .. paths, "--set", "driver.vulkan=radv"]), "PengVIn: setup with the same folders and the driver chosen, and no step (it decides what is needed)");

        // o setup feito vale para aquele programa e aquele driver
        var exe = Path.Combine(Path.GetTempPath(), "ldr-pengvin-teste-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(exe, "v1");
            var mark = PengVin.SetupMark(exe, "");
            check(mark.Length > 0 && mark == PengVin.SetupMark(exe, "") && mark != PengVin.SetupMark(exe, "host"), "PengVIn: changing the driver asks for the setup again");
            File.WriteAllText(exe, "versao2");
            check(mark != PengVin.SetupMark(exe, ""), "PengVIn: a new version asks for the setup again");
        }
        finally { File.Delete(exe); }
        check(PengVin.SetupMark(exe, "") == "", "PengVIn: no program, no setup done");

        // o que o "pengvin setup" diz quando falta alguma coisa (copiado de uma saída de verdade, 0.2.3)
        const string lacking = "pengvin: mesa: install first: glslangValidator, flex, xcb-randr, xshmfence >= 1.1\n  sudo apt install glslang-tools flex libxcb-randr0-dev libxshmfence-dev\n";
        check(PengVin.MissingPackages(lacking) is ("glslangValidator, flex, xcb-randr, xshmfence >= 1.1", "sudo apt install glslang-tools flex libxcb-randr0-dev libxshmfence-dev"),
            "PengVIn: the missing packages and the distribution's command are read from setup");
        check(PengVin.MissingPackages("pengvin: mesa: install first: ninja\n  Arch: ninja\n  Fedora: ninja-build\n") is ("ninja", ""), "PengVIn: a distribution it does not know gives the names only");
        check(PengVin.MissingPackages("mesa: current in /x/deps/mesa-inst\n") is null, "PengVIn: no missing packages in a clean run");
        var says = PengVinUpdater.SetupError(lacking, 12, "/tmp/x.log");
        check(says.Contains("sudo apt install glslang-tools") && says.Contains("glslangValidator") && !says.Contains("/tmp/x.log"), "PengVIn: missing packages name the command to run (" + says + ")");
        var saysOther = PengVinUpdater.SetupError("mesa: fetching mesa-26.3.1\npengvin: mesa: ninja failed\n", 40, "/tmp/x.log");
        check(saysOther.Contains("ninja failed") && saysOther.Contains("/tmp/x.log"), "PengVIn: anything else shows the last line and where the log is");
    }
}
