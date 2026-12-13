using LauncherDoRafa;

/// <summary>Donnie Alpha: dois ports sobre o VODKA desde a 2.0 (NVIDIA e AMD), com pasta, exe, releases e opções só deles.</summary>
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

        // o cache do larp aproveitado no Alpha: entradas (pasta de 2 dígitos hex) viram hardlink, listas são copiadas
        var larpCache = Path.Combine(root, "seed", "larp", "cache");
        var alphaCache = Path.Combine(root, "seed", "donnie-alpha", "cache");
        var entry = Path.Combine(larpCache, "shaders", "ab", "cdef0123");
        var blob = Path.Combine(larpCache, "pipelines", "nvidia-551.23", "0f", "99aa");
        var list = Path.Combine(larpCache, "pipelines", "created-pipelines.bin");
        foreach (var f in new[] { entry, blob, list }) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "larp " + Path.GetFileName(f)); }
        File.WriteAllText(Path.Combine(larpCache, "shaders", "ab", ".tmp-12-0"), "pela metade");
        Directory.CreateDirectory(Path.Combine(larpCache, "images"));
        File.WriteAllText(Path.Combine(larpCache, "images", "x"), "textura");
        var mine = Path.Combine(alphaCache, "shaders", "ab", "ffff");
        Directory.CreateDirectory(Path.GetDirectoryName(mine)!);
        File.WriteAllText(mine, "do alpha");
        check(CacheSeed.IsEntry(entry) && CacheSeed.IsEntry(blob) && !CacheSeed.IsEntry(list), "Seed: entries are the files in two-hex-digit folders");
        check(CacheSeed.Wanted(larpCache, alphaCache) && !CacheSeed.Wanted(Path.Combine(root, "seed", "nada"), alphaCache), "Seed: wanted only with larp shaders to reuse");
        var seeded = CacheSeed.Seed(larpCache, alphaCache);
        var aEntry = Path.Combine(alphaCache, "shaders", "ab", "cdef0123");
        var aList = Path.Combine(alphaCache, "pipelines", "created-pipelines.bin");
        check(seeded.Linked == 2 && seeded.Copied == 1 && File.ReadAllText(aEntry) == "larp cdef0123"
              && File.Exists(Path.Combine(alphaCache, "pipelines", "nvidia-551.23", "0f", "99aa")), $"Seed: two entries linked, the list copied ({seeded})");
        check(!File.Exists(Path.Combine(alphaCache, "shaders", "ab", ".tmp-12-0")) && !Directory.Exists(Path.Combine(alphaCache, "images")), "Seed: half-written files and other folders stay out");
        check(File.ReadAllText(mine) == "do alpha", "Seed: what the Alpha already has stays");
        File.AppendAllText(aList, " +alpha");
        check(File.ReadAllText(list) == "larp created-pipelines.bin", "Seed: appending to the Alpha's list leaves larp's alone (a copy, not a link)");
        // trocar uma entrada (nome temporário e rename, como o larp faz) não mexe na do outro
        var tmp = aEntry + ".novo"; File.WriteAllText(tmp, "do alpha agora"); File.Move(tmp, aEntry, true);
        check(File.ReadAllText(entry) == "larp cdef0123", "Seed: replacing a linked entry leaves larp's file");
        check(!CacheSeed.Wanted(larpCache, alphaCache), "Seed: only once (the marker)");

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

        // as opções: desde o Alpha 2.0 (base VODKA), as do VODKA, guardadas à parte
        check(Larp.AlphaPort.OnVodka && Larp.AlphaAmdPort.OnVodka && Larp.VodkaPort.OnVodka && !Larp.NvidiaPort.OnVodka && !Larp.SherexPort.OnVodka, "Alpha: opened as VODKA");
        check(Larp.AlphaPort.Options == Larp.AlphaNvidiaOptions && Larp.AlphaAmdPort.Options == Larp.AlphaAmdOptions, "Alpha: its own option list");
        check(Larp.AlphaPort.Options.Select(x => x.Var).SequenceEqual(Larp.VodkaOptions.Select(x => x.Var)), "Alpha NVIDIA: VODKA's options");
        check(!Larp.AlphaPort.Options.Concat(Larp.AlphaAmdPort.Options).Any(x => x.Var is "LP_ZERO" or "LP_GUARD"), "Alpha: the 1.1.0 switches are gone (VODKA does both)");
        foreach (var v in new[] { "LP_RES", "LP_VSYNC", "LP_LANG", "LP_BANNER", "LP_OVERLAY", "LP_FRAMEGEN", "LP_UPSCALER" })
            check(Larp.AlphaPort.Options.Any(x => x.Var == v) && Larp.AlphaAmdPort.Options.Any(x => x.Var == v), "Alpha: has VODKA's " + v);
        check(Larp.AlphaPort.Options.Any(x => x.Var == "LP_REFLEX") && !Larp.AlphaAmdPort.Options.Any(x => x.Var == "LP_REFLEX"), "Alpha AMD: no Reflex");
        check(!Larp.AlphaAmdPort.Options.Where(x => x.Var is "LP_FRAMEGEN" or "LP_UPSCALER").SelectMany(x => x.Values).Any(v => v.Value.StartsWith("dlss", StringComparison.Ordinal)), "Alpha AMD: no DLSS on offer");
        check(Larp.AlphaPort.Options.First(x => x.Var == "LP_BUDGET").Values.All(v => v.Value.Length == 0 || int.Parse(v.Value) >= 2000), "Alpha: no texture budget under 2000 MB on offer");
        {
            // o que o launcher do VODKA passa na abertura chega ao Alpha com os nomes do VODKA; a memória de texturas abaixo de 2000 MB não é passada
            var exe = Path.Combine(Path.GetTempPath(), "ldr-alpha-opts", "bin", "donnie-alpha.exe");
            System.Diagnostics.ProcessStartInfo Play(LarpPort port, params (string K, string V)[] o) => port.PlayInfo(exe, @"D:\GTA", o.ToDictionary(x => x.K, x => x.V));
            var plain = Play(Larp.AlphaPort);
            check(!plain.ArgumentList.Contains("--stream-budget") && !plain.Environment.ContainsKey("LARP_RESOLUTION") && !plain.Environment.ContainsKey("DONNIE_ALPHA_ZERO_LOOPS"), "Alpha: nothing asked, nothing passed");
            check(plain.Environment["NO_COLOR"] == "1" && !plain.Environment.ContainsKey("LARP_DS_TRIGGERS"), "Alpha: VODKA's log and DualSense defaults");
            var asked = Play(Larp.AlphaAmdPort, ("LP_RES", "2560x1440"), ("LP_VSYNC", "1"), ("LP_LANG", "pt-BR"), ("LP_BANNER", "hide"), ("LP_OVERLAY", "1"), ("LP_FRAMEGEN", "fsr 2x"), ("LP_BUDGET", "2500"));
            check(asked.Environment["LARP_RESOLUTION"] == "2560x1440" && asked.Environment["LARP_VSYNC"] == "1" && asked.Environment["LARP_GAME_LANGUAGE"] == "pt-BR", "Alpha: resolution, V-Sync and game language reach the port");
            check(asked.Environment["LARP_HIDE_PIPELINE_BANNER"] == "1" && asked.Environment["LARP_PERF_OVERLAY"] == "1" && !asked.Environment.ContainsKey("LARP_LANGUAGE"), "Alpha: banner and overlay, and no larp menu language");
            check(asked.Environment["LARP_FRAME_GENERATOR"] == "fsr" && asked.Environment["LARP_FRAME_GENERATION"] == "2x", "Alpha: frame generation from the launcher");
            check(asked.ArgumentList.Contains("--stream-budget") && asked.ArgumentList.Contains("2500"), "Alpha: a budget of 2000 MB or more is passed");
            check(!Play(Larp.AlphaPort, ("LP_BUDGET", "1500")).ArgumentList.Contains("--stream-budget"), "Alpha: a stored budget under 2000 MB is not passed");
            check(!Play(Larp.AlphaAmdPort, ("LP_FRAMEGEN", "dlss 2x")).Environment.ContainsKey("LARP_FRAME_GENERATOR"), "Alpha AMD: a stored DLSS frame generation is not passed");
            var larp = Play(Larp.NvidiaPort, ("LP_BUDGET", "1500"));
            check(larp.Environment.ContainsKey("LARP_DS_TRIGGERS") && larp.ArgumentList.Contains("1500"), "Alpha: larp is started as before");
        }
        Larp.AlphaPort.Store(options)["LP_FPS"] = "40";
        check(options.LarpOptions.Count == 0 && options.DonnieAlphaAmdOptions.Count == 0 && options.DonnieAlphaOptions["LP_FPS"] == "40", "Alpha: options stored apart");
        check(Larp.AlphaPort.HeapWanted(new Dictionary<string, string> { ["LP_HEAP"] = "off" }) is null && Larp.AlphaAmdPort.HeapWanted(new Dictionary<string, string>()) is null, "Alpha: the NVIDIA heap only on NVIDIA");

        // o que ele diz quando a cópia do jogo veio pela metade é reconhecido
        var known = ErrorReports.Classify("Error: the game's own DLLs are missing: libHttpClient.GDK.dll, XboxBvhBuilder.dll not in D:\\GTA: the copy of the game is incomplete");
        check(known?.Code == "arquivos_jogo" && known.Fix == FixAction.ChangeFolder, "Alpha: missing title DLLs is a game-files problem (" + known?.Code + ")");
    }
}
