using System.Diagnostics;
using LauncherDoRafa;

/// <summary>Os ports de Windows no Linux pelo Proton da Steam: achar o Proton, e a linha de comando e as variáveis dele.</summary>
static class ProtonTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        check(MainWindow.LinuxPorts.Contains(Larp.VodkaKey) && MainWindow.LinuxPorts.Contains(Larp.SherexKey) && MainWindow.LinuxPorts.Contains("xmem")
            && !MainWindow.LinuxPorts.Contains("whiplash"), "proton: the larp family is offered on Linux, the Windows-only ports are not");
        if (OperatingSystem.IsWindows()) return; // o resto são caminhos e processos do Linux

        if (Directory.Exists(root)) Directory.Delete(root, true);
        var home = Path.Combine(root, "home");
        var steam = Path.Combine(home, ".local", "share", "Steam");
        var common = Path.Combine(steam, "steamapps", "common");
        void Proton(string dir, bool real = true)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "proton"), "#!/usr/bin/env python3\n");
            if (real) File.WriteAllText(Path.Combine(dir, "toolmanifest.vdf"), "\"manifest\" {}\n");
        }
        Proton(Path.Combine(common, "Proton 8.0"));
        Proton(Path.Combine(common, "Proton - Experimental"));
        Proton(Path.Combine(steam, "compatibilitytools.d", "GE-Proton9-20"));
        Proton(Path.Combine(common, "Proton 9.0 (Beta)"));
        Proton(Path.Combine(common, "Proton Falso"), real: false); // um script "proton" sem o resto não é Proton
        Directory.CreateDirectory(Path.Combine(common, "Outro Jogo"));

        // uma segunda biblioteca no libraryfolders.vdf
        var lib2 = Path.Combine(root, "disco2", "SteamLibrary");
        Proton(Path.Combine(lib2, "steamapps", "common", "Proton 7.0"));
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam + "\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + lib2 + "\"\n\t}\n}\n");

        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", null);
        try
        {
            check(LauncherDoRafa.Proton.SteamRoots(home).SequenceEqual([steam]), "proton: finds the Steam root (" + string.Join(", ", LauncherDoRafa.Proton.SteamRoots(home)) + ")");
            var found = LauncherDoRafa.Proton.Find(home).Select(p => p.Name).ToList();
            check(found.SequenceEqual(["Proton - Experimental", "GE-Proton9-20", "Proton 9.0 (Beta)", "Proton 8.0", "Proton 7.0"]),
                "proton: Experimental first, then GE, then the numbered ones newest first, from every library; not a bare script (" + string.Join(" | ", found) + ")");
            check(LauncherDoRafa.Proton.Pick(null, home)?.Name == "Proton - Experimental", "proton: picks Experimental by default");
            check(LauncherDoRafa.Proton.Pick("Proton 8.0", home)?.Name == "Proton 8.0", "proton: a chosen one wins");
            check(LauncherDoRafa.Proton.Pick(null, Path.Combine(root, "vazio")) is null, "proton: none installed, none picked");
        }
        finally { Environment.SetEnvironmentVariable("XDG_DATA_HOME", xdg); }

        check(LauncherDoRafa.Proton.SplitArgs("-a \"com espaço\" b").SequenceEqual(["-a", "com espaço", "b"]), "proton: splits a Windows command line");
        check(LauncherDoRafa.Proton.ToWine("/jogos/gta 6/larp.exe") == @"Z:\jogos\gta 6\larp.exe", "proton: Linux path as Wine sees it");
        check(LauncherDoRafa.Proton.WineValue("1") == "1" && LauncherDoRafa.Proton.WineValue("/nao/existe/isso/aqui") == "/nao/existe/isso/aqui",
            "proton: values that are not paths stay as they are");

        // o JOGAR pelo Proton
        var game = Path.Combine(root, "jogo");
        Directory.CreateDirectory(game);
        var exe = Path.Combine(game, "larp.exe");
        File.WriteAllBytes(exe, [(byte)'M', (byte)'Z', 0, 0]);
        check(LauncherDoRafa.Proton.IsWindowsProgram(exe), "proton: MZ is a Windows program");
        var sh = Path.Combine(game, "run.sh");
        File.WriteAllText(sh, "#!/bin/sh\n");
        check(!LauncherDoRafa.Proton.IsWindowsProgram(sh), "proton: a script is not");

        var data = Path.Combine(root, "dados");
        Directory.CreateDirectory(data);
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = game, UseShellExecute = false };
        psi.ArgumentList.Add("-windowed");
        psi.Environment["LARP_DATA_DIR"] = data;
        psi.Environment["LARP_FRAME_RATE"] = "60";
        var homeNow = Environment.GetEnvironmentVariable("HOME");
        var install = new LauncherDoRafa.Proton.Install("Proton - Experimental", Path.Combine(root, "px"), steam);
        var w = LauncherDoRafa.Proton.Wrap(psi, "vodka", install, nvidia: true);
        check(w.FileName == install.Script && w.ArgumentList.SequenceEqual(["waitforexitandrun", exe, "-windowed"]), "proton: proton waitforexitandrun <exe> <args> (" + string.Join(' ', w.ArgumentList) + ")");
        check(w.Environment["LARP_DATA_DIR"] == LauncherDoRafa.Proton.ToWine(data) && w.Environment["LARP_FRAME_RATE"] == "60",
            "proton: the port's folder variables become Wine paths (the saves stay where the launcher backs them up)");
        check(homeNow is null || w.Environment["HOME"] == homeNow, "proton: inherited Linux variables (HOME) are not converted");
        check(w.Environment["STEAM_COMPAT_DATA_PATH"] == LauncherDoRafa.Proton.PrefixOf("vodka") && Directory.Exists(LauncherDoRafa.Proton.PrefixOf("vodka"))
            && w.Environment["STEAM_COMPAT_CLIENT_INSTALL_PATH"] == steam && w.Environment["STEAM_COMPAT_INSTALL_PATH"] == game
            && w.Environment["STEAM_COMPAT_TOOL_PATHS"] == install.Dir && w.Environment["SteamAppId"] == "0", "proton: the Steam variables the script needs, a prefix per port");
        check(w.Environment["WINEDLLOVERRIDES"]!.Contains("d3dcompiler_47") && w.Environment["PROTON_ENABLE_NVAPI"] == "1", "proton: the mods' DLLs load first, NVAPI on NVIDIA (DLSS)");
        check(!LauncherDoRafa.Proton.Wrap(psi, "vodka", install, nvidia: false).Environment.ContainsKey("PROTON_ENABLE_NVAPI"), "proton: no NVAPI without NVIDIA");
        check(LauncherDoRafa.Proton.PrefixOf("vodka") != LauncherDoRafa.Proton.PrefixOf("sherex"), "proton: each port has its own prefix");

        // o jogo no Linux: "larp.exe", e cortado em 15 letras
        check(SaveBackups.IsGameProcess("larp.exe") && SaveBackups.IsGameProcess("game_scarlett_m") && SaveBackups.IsGameProcess("larp") && !SaveBackups.IsGameProcess("bash"),
            "proton: the game process is seen under Wine's names");
    }
}
