using LauncherDoRafa;

/// <summary>Donnie Alpha: dois ports sobre o larp (NVIDIA e AMD), com pasta, exe, releases e opções só deles.</summary>
static class DonnieAlphaTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        // as chaves e as pastas: nada em comum com o Donnie beta, o Donnie AMD ou os larp
        check(Larp.Is(Larp.AlphaKey) && Larp.Is(Larp.AlphaAmdKey) && Larp.IsAlpha(Larp.AlphaKey) && Larp.IsAlpha(Larp.AlphaAmdKey), "Alpha: both keys are larp ports");
        check(!Larp.IsAlpha(Larp.Key) && !Larp.IsAlpha(Larp.AmdKey) && !Larp.IsAlpha(Larp.IceKey) && !Larp.IsAlpha(Donnie.Key), "Alpha: no other port is Alpha");
        check(Larp.Of(Larp.AlphaKey) == Larp.AlphaPort && Larp.Of(Larp.AlphaAmdKey) == Larp.AlphaAmdPort, "Alpha: Of maps its keys");
        check(Larp.Of(Larp.Key) == Larp.NvidiaPort && Larp.Of(Larp.AmdKey) == Larp.AmdPort && Larp.Of(Larp.IceKey) == Larp.IcePort, "Alpha: the larp ports are unchanged");
        check(Larp.AlphaPort.Nvidia && !Larp.AlphaAmdPort.Nvidia, "Alpha: NVIDIA and AMD packages");
        var folders = new[] { Larp.AlphaPort.Folder, Larp.AlphaAmdPort.Folder, Larp.NvidiaPort.Folder, Larp.AmdPort.Folder, Larp.IcePort.Folder, Donnie.Folder, Donnie.AmdFolder };
        check(folders.Distinct(StringComparer.OrdinalIgnoreCase).Count() == folders.Length, "Alpha: its own folders (" + string.Join(", ", folders) + ")");
        check(Larp.AlphaPort.ExeFile == "donnie-alpha.exe" && Larp.NvidiaPort.ExeFile == Larp.ExeName, "Alpha: donnie-alpha.exe, larp keeps larp.exe");

        // o shader heap no padrão do driver, lido do começo do log do larp (report #76: o ajuste tinha sumido)
        check(LarpPort.HeapAtDriverDefaultText("larp           build v1.3.0\nnvidia         shader heap: 512 MiB, the driver's default (`larp nv-profile` raises it)\n"), "Heap: 512 at the driver's default is seen");
        check(!LarpPort.HeapAtDriverDefaultText("nvidia         shader heap: 1024 MiB, from the driver profile\n"), "Heap: a saved profile is not flagged");
        check(!LarpPort.HeapAtDriverDefaultText("[advisor] shader heap: 512 MiB, the driver's default\n") && !LarpPort.HeapAtDriverDefault(null), "Heap: only the header line, and no log means no");
        Directory.CreateDirectory(root);
        var heapLog = Path.Combine(root, "heap-log.txt");
        File.WriteAllText(heapLog, "larp           build v1.3.0\nnvidia         shader heap: 512 MiB, the driver's default\n");
        check(LarpPort.HeapAtDriverDefault(heapLog), "Heap: read from the log file");

        // o exe dentro do pacote (bin\donnie-alpha.exe), e o larp.exe de outra pasta nunca serve
        var game = Path.Combine(root, "game");
        var bin = Path.Combine(game, Larp.AlphaPort.Folder, "bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "donnie-alpha.exe"), "x");
        Directory.CreateDirectory(Path.Combine(game, Larp.NvidiaPort.Folder, "Larp", "bin"));
        File.WriteAllText(Path.Combine(game, Larp.NvidiaPort.Folder, "Larp", "bin", "larp.exe"), "x");
        check(Larp.AlphaPort.Exe(game, null) == Path.Combine(bin, "donnie-alpha.exe"), "Alpha: finds bin\\donnie-alpha.exe");
        check(Larp.AlphaAmdPort.Exe(game, null) is null, "Alpha AMD: not installed means no exe");
        check(LarpPort.PackageDir(Path.Combine(bin, "donnie-alpha.exe")) == Path.Combine(game, Larp.AlphaPort.Folder), "Alpha: runs from the package folder");
        check(ModMenu.PortDir(Larp.AlphaKey, game) == bin, "Alpha: the mod menu goes beside donnie-alpha.exe");

        // as releases: donniealpha-v<versão> no repositório do Donnie, um zip por placa
        var cfg = new Config();
        var nv = PortSource.DonnieAlpha(cfg);
        var amd = PortSource.DonnieAlphaAmd(cfg);
        check(nv.Owner == cfg.DonnieOwner && nv.Repo == cfg.DonnieRepo && amd.Repo == cfg.DonnieRepo, "Alpha: releases come from the Donnie repository");
        check(nv.FromUpstreamTag("donniealpha-v1.0.0") == "v1.0.0" && nv.UpstreamTag("v1.0.0") == "donniealpha-v1.0.0", "Alpha: its tag prefix");
        check(nv.FromUpstreamTag("donnie-v0.2.2") is null && nv.FromUpstreamTag("donnieamd-v0.2.2") is null, "Alpha: Donnie beta and AMD releases are not Alpha");
        check(PortSource.Donnie(cfg).FromUpstreamTag("donniealpha-v1.0.0") is null && PortSource.DonnieAmd(cfg).FromUpstreamTag("donniealpha-v1.0.0") is null, "Alpha: Donnie beta and AMD never take an Alpha release");
        check(nv.AssetFileFor("v1.0.0") == "donnie-alpha-1.0.0-windows-nvidia.zip" && amd.AssetFileFor("v1.0.0") == "donnie-alpha-1.0.0-windows-amd.zip", "Alpha: one zip per card");
        check(nv.RequireAsset && amd.RequireAsset && !"donnie-alpha-1.0.0-windows-amd.zip".Contains(nv.AssetName) && !"donnie-alpha-1.0.0-windows-nvidia.zip".Contains(amd.AssetName), "Alpha: the other card's zip never matches");
        check(!"donnie-alpha-1.0.0-windows-nvidia.zip".Contains(cfg.DonnieAssetName), "Alpha: Donnie beta's asset name does not match an Alpha zip");

        // JOGAR: aberto pelo launcher (LAUNCHERDORAFA_DONNIE=1), nada de DONNIE_* ou LARP_* de fora
        var options = new Settings();
        var names = new[] { "DONNIE_DEV", "DONNIE_ALPHA_STREAM_SMALL", "LARP_LIXO" };
        foreach (var v in names) Environment.SetEnvironmentVariable(v, "0");
        try
        {
            var p = Larp.AlphaPort.PlayInfo(Path.Combine(bin, "donnie-alpha.exe"), game, Larp.AlphaPort.Current(options));
            check(p.Environment["LAUNCHERDORAFA_DONNIE"] == "1", "Alpha: started as from the launcher");
            check(!p.Environment.ContainsKey("DONNIE_DEV") && !p.Environment.ContainsKey("DONNIE_ALPHA_STREAM_SMALL") && !p.Environment.ContainsKey("LARP_LIXO"), "Alpha: nothing inherited");
            check(p.Environment["LARP_DATA_DIR"] == Larp.AlphaPort.DataDir && p.Environment["LARP_CACHE_DIR"] == Larp.AlphaPort.CacheDir, "Alpha: its own data and cache");
            check(p.ArgumentList[0] == "run" && p.ArgumentList.Contains("--execute"), "Alpha: run --execute, as larp");
            var larp = Larp.NvidiaPort.PlayInfo(Path.Combine(bin, "donnie-alpha.exe"), game, Larp.NvidiaPort.Current(options));
            check(!larp.Environment.ContainsKey("LAUNCHERDORAFA_DONNIE"), "Alpha: larp itself is started as before");
        }
        finally { foreach (var v in names) Environment.SetEnvironmentVariable(v, null); }

        // as opções: as do larp, guardadas à parte
        check(Larp.AlphaPort.Options == Larp.NvidiaOptions && Larp.AlphaAmdPort.Options == Larp.AmdOptions, "Alpha: larp's options");
        Larp.AlphaPort.Store(options)["LP_FPS"] = "40";
        check(options.LarpOptions.Count == 0 && options.DonnieAlphaAmdOptions.Count == 0 && options.DonnieAlphaOptions["LP_FPS"] == "40", "Alpha: options stored apart");
        check(Larp.AlphaPort.HeapWanted(new Dictionary<string, string> { ["LP_HEAP"] = "off" }) is null && Larp.AlphaAmdPort.HeapWanted(new Dictionary<string, string>()) is null, "Alpha: the NVIDIA heap only on NVIDIA");

        // o que ele diz quando a cópia do jogo veio pela metade é reconhecido
        var known = ErrorReports.Classify("Error: the game's own DLLs are missing: libHttpClient.GDK.dll, XboxBvhBuilder.dll not in D:\\GTA: the copy of the game is incomplete");
        check(known?.Code == "arquivos_jogo" && known.Fix == FixAction.ChangeFolder, "Alpha: missing title DLLs is a game-files problem (" + known?.Code + ")");
    }
}
