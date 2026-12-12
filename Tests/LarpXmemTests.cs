using LauncherDoRafa;

/// <summary>O larp-xmem (Linux): o que o launcher passa para os scripts dele e o que entende do que eles dizem.</summary>
static class LarpXmemTests
{
    public static void Run(Action<bool, string> check)
    {
        check(LarpXmem.Key == "larpxmem" && !Larp.Is(LarpXmem.Key) && LarpXmem.Key != "xmem", "larp-xmem: its own key, not one of the Windows larp ports");
        check(LarpXmem.Root != LarpXmem.Home && !LarpXmem.Home.StartsWith(LarpXmem.Root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !LarpXmem.Root.StartsWith(Xmem.Root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && LarpXmem.Root != Xmem.Root,
            "larp-xmem: the data folder is outside the package folder (their scripts refuse it inside), and neither is VIctory xmem's");
        check(LarpXmem.Options.Select(o => o.Var).Distinct().Count() == LarpXmem.Options.Length
            && LarpXmem.Options.All(o => o.Values.Length >= 2 && o.Values[0].Value.Length == 0), "larp-xmem: each option once, the first value is the default");

        var src = LarpXmemUpdater.Source(new Config());
        check(src.MirrorOnly && src.MirrorPrefix == "larpxmem-" && src.AssetName == "larp-xmem-linux.zip" && src.SubDir == LarpXmem.Folder && src.ExeName == "larp.exe",
            "larp-xmem: only the launcher's own releases (the origin is gone), into its folder");

        string[] names = ["LARP_LIXO", "LARP_HOME", "WINEPREFIX", "GAMEID", "LARP_FRAME_RATE"];
        foreach (var v in names) Environment.SetEnvironmentVariable(v, "de-fora");
        try
        {
            var plain = LarpXmem.PlayInfo("/jogos/gta/", new Dictionary<string, string>());
            check(plain.FileName == "bash" && plain.ArgumentList.SequenceEqual([LarpXmem.RunScript, "--no-tail", "/jogos/gta"]), "larp-xmem: run.sh --no-tail <game folder> (" + string.Join(' ', plain.ArgumentList) + ")");
            check(plain.Environment["LARP_HOME"] == LarpXmem.Home && plain.Environment["LARP_LINUX_CONFIG"] == "/dev/null", "larp-xmem: its own LARP_HOME, and not the person's linux.env");
            check(!plain.Environment.ContainsKey("LARP_LIXO") && !plain.Environment.ContainsKey("WINEPREFIX") && !plain.Environment.ContainsKey("GAMEID") && !plain.Environment.ContainsKey("LARP_FRAME_RATE"),
                "larp-xmem: nothing inherited (another larp's prefix would be used instead of ours)");
            check(LarpXmem.Recommended.All(r => plain.Environment[r.Var] == r.Value) && plain.Environment["LARP_RADV_TRANSFER_QUEUE"] == "1", "larp-xmem: their launcher's recommended defaults");
            check(plain.WorkingDirectory == LarpXmem.Root, "larp-xmem: runs from the package folder");

            var asked = LarpXmem.PlayInfo("/jogos/gta", new Dictionary<string, string>
            {
                ["LARP_CONSOLE"] = "series-s", ["LARP_RADV_TRANSFER_QUEUE"] = "0", ["LARP_TEXTURE_DETAIL"] = "1 level down", ["LP_BUDGET"] = "6144", ["LARP_HDR"] = "",
            });
            check(asked.Environment["LARP_CONSOLE"] == "series-s" && asked.Environment["LARP_TEXTURE_DETAIL"] == "1 level down" && !asked.Environment.ContainsKey("LARP_HDR"), "larp-xmem: the chosen options reach run.sh, the defaults are left out");
            check(asked.Environment["LARP_RADV_TRANSFER_QUEUE"] == "0", "larp-xmem: a choice wins over the recommended default");
            check(asked.ArgumentList.SequenceEqual([LarpXmem.RunScript, "--no-tail", "/jogos/gta", "--", "--stream-budget", "6144"]) && !asked.Environment.ContainsKey("LP_BUDGET"),
                "larp-xmem: the texture budget goes as larp's own argument, as their launcher passes it");
            check(!LarpXmem.PlayInfo("/jogos/gta", new Dictionary<string, string> { ["LP_BUDGET"] = "6144; rm -rf" }).ArgumentList.Contains("--stream-budget"), "larp-xmem: a budget that is not a number is not passed");

            var setup = LarpXmem.SetupInfo();
            check(setup.ArgumentList.SequenceEqual([LarpXmem.SetupScript]) && setup.Environment["LARP_HOME"] == LarpXmem.Home && !setup.Environment.ContainsKey("WINEPREFIX")
                && !setup.Environment.ContainsKey("LARP_RADV_TRANSFER_QUEUE"), "larp-xmem: setup.sh with the same folders and no play options");
        }
        finally { foreach (var v in names) Environment.SetEnvironmentVariable(v, null); }

        // o que os scripts deles dizem quando falta alguma coisa
        var missing = LarpXmem.MissingTools("error: missing required runtime tool(s): umu-run cabextract\nInstall them with your package manager.\n");
        check(missing is ["umu-run", "cabextract"], "larp-xmem: the missing tools are read from setup.sh");
        check(LarpXmem.MissingTools("Setup complete.") is null, "larp-xmem: no missing tools in a clean run");
        var saysTools = LarpXmemUpdater.SetupError("error: missing required runtime tool(s): umu-run\n", 1, "/tmp/x.log");
        check(saysTools.Contains("umu-launcher (umu-run)") && !saysTools.Contains("/tmp/x.log"), "larp-xmem: a missing umu-run names the package to install (" + saysTools + ")");
        var saysProton = LarpXmemUpdater.SetupError("error: no Steam Proton installation found.\nInstall Proton Experimental via Steam, or set PROTONPATH=/path/to/proton.\n", 1, "/tmp/x.log");
        check(saysProton.Contains("Proton") && !saysProton.Contains("/tmp/x.log"), "larp-xmem: no Proton is said plainly");
        var saysOther = LarpXmemUpdater.SetupError("Initializing Windows 11 Proton prefix...\nwine: could not load kernel32.dll\n", 53, "/tmp/x.log");
        check(saysOther.Contains("could not load kernel32.dll") && saysOther.Contains("/tmp/x.log"), "larp-xmem: anything else shows the last line and where the log is");
    }
}
