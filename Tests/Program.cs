using System.Text.Json;
using System.IO.Compression;
using LauncherDoRafa;

// ponta a ponta no Windows (o runner windows-latest do Actions): fora do Windows, pula e diz isso
if (args.Contains("--windows-e2e")) Environment.Exit(await WindowsE2E.Run());

var root = Path.Combine(Path.GetTempPath(), "ldr-whiplash-v2-tests-" + Guid.NewGuid().ToString("N"));
LauncherDoRafa.CrashRules.Set([]); // as regras do painel guardadas neste PC não entram nos testes
Directory.CreateDirectory(root);
int passed = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); passed++; }
try
{
    var package = Path.Combine(root, "package");
    Directory.CreateDirectory(package);
    var exe = Path.Combine(package, "whiplash-nvidia.exe");
    File.WriteAllText(exe, "fixture");
    Check(SaveBackups.NotASaveFolder(package), "Whiplash binary folder must never be treated as a save folder");
    Check(!WhiplashV2.IsV2(exe), "Unmarked legacy executable must remain legacy");
    File.WriteAllText(Path.Combine(package, "whiplash-runtime.json"), "{\"generation\":2,\"port\":\"nvidia\",\"executable\":\"whiplash-nvidia.exe\",\"defaults\":{}}");
    Check(WhiplashV2.IsV2(exe), "v2 manifest must be recognized");
    var options = new Dictionary<string, string> { ["W2_CONSOLE"] = "s", ["W2_FPS"] = "40" };
    var nv = WhiplashV2.PlayInfo(Whiplash.NvidiaKey, exe, Path.Combine(root, "game with spaces"), options, Path.Combine(root, "nv-home"));
    Check(nv.ArgumentList[0] == "run" && nv.ArgumentList.Contains("--execute"), "NVIDIA v2 must use run --execute");
    Check(!nv.ArgumentList.Contains("play"), "NVIDIA v2 must never use play");
    Check(nv.ArgumentList.Contains("series-s"), "Console selection must reach CLI");
    Check(nv.Environment["WHIPLASH_FRAME_RATE"] == "40", "FPS launch override must reach runtime");
    Check(nv.Environment["WHIPLASH_DATA_DIR"] == Path.Combine(root, "nv-home", "data"), "v2 data must be isolated");
    Check(nv.Environment["WHIPLASH_DLSS_PATH"]!.Contains("nvidia-sdk"), "Direct NGX must receive DLSS path");
    var amd = WhiplashV2.PlayInfo(Whiplash.AmdKey, exe, root, new(), Path.Combine(root, "amd-home"));
    Check(amd.ArgumentList[0] == "run", "AMD v2 CLI");
    Check(amd.Environment["WHIPLASH_MEMORY_CARD_MB"] is not null, "AMD memory budget must be supplied");
    Check(!amd.Environment.Keys.Any(k => k.StartsWith("VICTORY_")), "v2 cannot inherit legacy environment");

    var legacy = Path.Combine(root, "old"); var current = Path.Combine(root, "v2");
    var oldSave = Path.Combine(legacy, "data", Whiplash.TitleId, "saves");
    var newSave = Path.Combine(current, "data", Whiplash.TitleId, "saves");
    Directory.CreateDirectory(oldSave); File.WriteAllText(Path.Combine(oldSave, "slot.dat"), "old-progress");
    var oldStorage = Path.Combine(legacy, "data", Whiplash.TitleId, "storage");
    Directory.CreateDirectory(oldStorage); File.WriteAllText(Path.Combine(oldStorage, "profile.dat"), "old-profile");
    File.WriteAllText(Path.Combine(Path.GetDirectoryName(oldSave)!, "settings.ini"), "old-graphics");
    WhiplashV2.CopySaves(legacy, current);
    Check(File.ReadAllText(Path.Combine(newSave, "slot.dat")) == "old-progress", "Initial save copy");
    Check(File.Exists(Path.Combine(current, "data", Whiplash.TitleId, "storage", "profile.dat")), "Copy storage together with saves");
    Check(!File.Exists(Path.Combine(current, "data", Whiplash.TitleId, "settings.ini")), "Do not import old graphics config");
    File.WriteAllText(Path.Combine(newSave, "slot.dat"), "new-progress");
    WhiplashV2.CopySaves(legacy, current);
    Check(File.ReadAllText(Path.Combine(newSave, "slot.dat")) == "new-progress", "Never overwrite v2 progress");
    Check(File.ReadAllText(Path.Combine(oldSave, "slot.dat")) == "old-progress", "Never change legacy save");
    var noManifestSave = Path.Combine(legacy, "data", "00000000", "saves");
    Directory.CreateDirectory(noManifestSave); File.WriteAllText(Path.Combine(noManifestSave, "slot.dat"), "no-manifest-progress");
    var noManifestHome = Path.Combine(root, "v2-no-manifest");
    WhiplashV2.CopySaves(legacy, noManifestHome, "00000000");
    Check(File.ReadAllText(Path.Combine(noManifestHome, "data", "00000000", "saves", "slot.dat")) == "no-manifest-progress", "Preserve progress without MicrosoftGame.config");

    var cfg = new Config();
    var source = PortSource.WhipNv(cfg);
    Check(source.MirrorPrefix == "whiplash-v2-nvidia-", "New releases must be invisible to legacy clients");
    Check(source.SubDir.Replace('\\', '/').EndsWith("/v2"), "New install must not mix binaries with legacy");
    Check(source.LegacySource?.MirrorPrefix == "whiplash-nvidia-", "Legacy versions remain available");
    Check(Updater.IsLegacyWhiplashVersion("v2026.11.29-b1"), "Date tags are legacy");
    Check(!Updater.IsLegacyWhiplashVersion("v2.0.0"), "v2 semver is current");
    var legacyPackage = Path.Combine(root, "legacy-package"); Directory.CreateDirectory(legacyPackage);
    var legacyNv = Path.Combine(legacyPackage, "whiplash-nvidia.exe"); File.WriteAllText(legacyNv, "fixture");
    var settings = new Settings();
    var legacyStart = Whiplash.PlayInfo(Whiplash.NvidiaKey, legacyNv, root, settings);
    Check(legacyStart.ArgumentList[0] == "play", "Old NVIDIA must retain play command");
    Check(legacyStart.Environment["VICTORY_HOME"] == Whiplash.Home(Whiplash.NvidiaKey), "Old data path stays unchanged");
    var legacyAmd = Whiplash.PlayInfo(Whiplash.AmdKey, Path.Combine(legacyPackage, "victory.exe"), root, settings);
    Check(legacyAmd.Environment.ContainsKey("VICTORY_GAME_DIR"), "Old AMD retains VICTORY environment");
    Check(Whiplash.PreloadSteps(Whiplash.NvidiaKey, exe, root, settings).Length == 0, "v2 NVIDIA has no fake preload step");
    WhiplashV2.Saved(Whiplash.AmdKey, settings)["W2_FPS"] = "40";
    Check(settings.WhipAmdOptions.Count == 0, "v2 settings never overwrite legacy settings");
    using (var memory = new MemoryStream())
    using (var zip = new ZipArchive(memory, ZipArchiveMode.Update))
    {
        bool rejected = false;
        try { WhiplashV2.ValidatePackage(zip, "whiplash-nvidia.exe"); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Incomplete v2 packages must be rejected before installation");
    }
    // quedas conhecidas pelo endereço (docs/troubleshooting-and-crashes.md do larp)
    string? Code(string line, string? log = null) => ErrorReports.Classify("larp: unhandled exception " + line, log)?.Code;
    Check(Code("0x80000003 at larp-image-b99f876b74d4a77f.dll+0x2237178") == "arquivos_jogo", "appdata0.rpf crash is a game files problem");
    var missingRpf = ErrorReports.Classify(@"error: 2 of the game's archives are not beside E:\Launcher do Rafa\game_scarlett_master.exe: data.rpf; packs.rpf");
    Check(missingRpf?.Code == "arquivos_jogo" && missingRpf.Fix == FixAction.ChangeFolder && missingRpf.Advice.Contains("data.rpf, packs.rpf") && !missingRpf.Advice.Contains("Launcher do Rafa"),
        "Missing archives: the advice names the files, not the folder");
    Check(ErrorReports.Classify("3 of the game's archives are not beside the title")?.Code == "arquivos_jogo", "Missing archives without names still get the advice");
    // report #175: a Radeon 780M do Ryzen 8700G não é a placa principal com uma RTX ao lado
    Check(ErrorReports.MainGpuOf("AMD Radeon 780M Graphics 32.0.21044.64 | NVIDIA GeForce RTX 2080 Ti 32.0.16.2140") == "NVIDIA GeForce RTX 2080 Ti"
          && ErrorReports.MainGpuOf("AMD Radeon(TM) Vega 8 Graphics 31.0.1 | AMD Radeon RX 6600 31.0.2") == "AMD Radeon RX 6600"
          && ErrorReports.MainGpuOf("AMD Radeon 780M Graphics 32.0.21044.64") == "AMD Radeon 780M Graphics"
          && !ErrorReports.IntegratedRadeon("AMD Radeon RX 7900 XTX") && !ErrorReports.IntegratedRadeon("AMD Radeon RX 7600M XT") && ErrorReports.IntegratedRadeon("AMD Radeon 8060S Graphics")
          && ErrorReports.ForPort(Larp.VodkaKey, "AMD Radeon 780M Graphics 32.0.21044.64 | NVIDIA GeForce RTX 2080 Ti 32.0.16.2140", "larp: unhandled exception 0xc0000005", null)?.Code != "vodka_placa_errada",
          "An integrated Radeon next to an RTX is not the main card (report #175)");
    // report #178: o Yotikz numa Radeon com a Compatibilidade AMD desligada
    Check(ErrorReports.Classify("yotikz: unhandled exception 0xc0000005 at amdxc64.dll+0xd5aab0 (write 0x2000000c: nothing mapped there)")?.Code == "yotikz_amd_compat", "Yotikz: AMD's compiler crash points to AMD compatibility (report #178)");
    // report #180: depois das 10 reaberturas, o que resolve é outro port
    Check(ErrorReports.Classify("yotikz: unhandled exception 0xc0000005 at amdxc64.dll+0xd5aab0")?.Fix == FixAction.ChangePort, "Yotikz: AMD compiler crash offers another port (report #180)");
    // report #184: o jogo sumiu sem erro, com a memória livre do PC no fim
    var mem = "larp_gpu::cardmem: card memory summary pools=Textures 1467 ram_mb=12668 committed_mb=19821 pc_ram_free_mb=10516 pc_commit_free_mb=12040 \n" +
              "larp_gpu::cardmem: card memory summary pools=Textures 1467 ram_mb=12668 committed_mb=19821 pc_ram_free_mb=10516 pc_commit_free_mb=2388 \n";
    Check(ErrorReports.Classify(mem)?.Code == "sem_memoria" && ErrorReports.LastCommitFreeMb(mem) == 2388
          && ErrorReports.Classify(mem.Replace("pc_commit_free_mb=2388", "pc_commit_free_mb=9000")) is null, "Out of commit memory at the end is a memory crash (report #184)");
    // report #176: a placa parou (device removed) não é "comando recusado"
    Check(ErrorReports.Classify("larp: host GPU failure: host GPU device removed after 1 submissions sent ahead of 1 lists; no GPU diagnostics requested.; device removed: O aplicativo está tentando usar um recurso ao qual ele não tem os privilégios de acesso necessários.")?.Code == "driver_caiu"
          && ErrorReports.Classify("larp: host GPU failure: a host command list did not close (0x80070057)")?.Code == "comando_invalido", "Device removed is the card stopping, not a refused command");
    Check(Code("0xc0000005 at amdxc64.dll+0x861b9f (read 0x8: nothing mapped there)") == "driver_amd_shader", "AMD shader compiler crash");
    Check(ErrorReports.Classify("this CPU does not support AVX2, which Xbox Series titles require")?.Code == "cpu_sem_avx2", "CPU without AVX2");
    var crashLog = Path.Combine(root, "jogo-larp.log");
    const string stuck = "larp: unhandled exception 0x80000003 at larp-image-b99f876b74d4a77f.dll+0x2279daa";
    File.WriteAllText(crashLog, "INFO nothing\n" + stuck + "\n");
    Check(ErrorReports.Classify(stuck, crashLog)?.Code == "carregamento_travou", "Streaming stall without another cause in the log");
    File.WriteAllText(crashLog, "WARN dstorage: request failed: zlib name=\"\" hr=0x8007000d\n" + stuck + "\n");
    Check(ErrorReports.Classify(stuck, crashLog)?.Code == "arquivos_jogo", "A damaged archive before the stall wins over the address");

    // a versão mais nova sem a API: tags da lista do git e arquivos da página da release
    var refs = "0001 refs/tags/larp-v1.2.4\n0002 refs/tags/larp-v1.10.0\n0003 refs/tags/larp-v1.10.0^{}\n0004 refs/tags/larpamd-v9.0.0\n0005 refs/heads/main\n";
    Check(GitHub.TagsWithPrefix(refs, "larp-").SequenceEqual(["larp-v1.10.0", "larp-v1.2.4"]), "Newest tag first, only this prefix");
    Check(GitHub.TagsWithPrefix("x refs/tags/v.1.0.0 x refs/tags/v1.1.0 ", "v").SequenceEqual(["v1.1.0", "v.1.0.0"]), "An odd tag (v.1.0.0) goes last");
    var sha = new string('a', 64);
    var files = GitHub.AssetsFromPage($"<a href=\"/o/r/releases/download/larp-v1/x-source.zip\">x</a><a href=\"/o/r/releases/download/larp-v1/x-FULL.zip\">x</a> sha256:{sha}");
    Check(files.Count == 2 && files[0].Sha256 is null && files[1] is { Name: "x-FULL.zip" } full && full.Sha256 == sha, "Each file keeps its own SHA-256");

    var seriesS = WhiplashV2.PlayInfo(Whiplash.AmdKey, exe, root, new Dictionary<string, string> { ["W2_CONSOLE"] = "s", ["W2_MODE"] = "4k" }, Path.Combine(root, "amd-s"));
    Check(seriesS.Environment["WHIPLASH_FSR_4K"] == "0", "FSR 4K is Series X only");
    foreach (var file in args.Where(File.Exists))
    {
        using var zip = ZipFile.OpenRead(file);
        var binary = Path.GetFileName(file).Contains("-amd-") ? "whiplash.exe" : "whiplash-nvidia.exe";
        WhiplashV2.ValidatePackage(zip, binary);
        Check(zip.GetEntry("LICENSE") is not null && zip.GetEntry("THIRD-PARTY-NOTICES.txt") is not null, "Real package must carry licenses");
        Console.WriteLine("Verified compiled package: " + Path.GetFileName(file));
    }
    await PortwatchTests.Run(root, Check);
    BogdyTests.Run(Path.Combine(root, "bogdy"), Check);
    DonnieAlphaTests.Run(Path.Combine(root, "donnie-alpha"), Check);
    ModsPortsTests.Run(Path.Combine(root, "mods-ports"), Check);
    LarpXmemTests.Run(Check);
    PengVinTests.Run(Check);
    CoopTests.Run(Check);
    await TrueKeysTests.Run(Path.Combine(root, "truekeys"), Check);
    TrueKeysKeysTests.Run(Path.Combine(root, "truekeys-keys"), Check);
    PastasTests.Run(Path.Combine(root, "pastas"), Check);
    RankingTests.Run(Check);
    ProtonTests.Run(Path.Combine(root, "proton"), Check);
    ModsCatalogTests.Run(Check);
    XboxSaveSyncTests.Run(Check);
    GameRepairTests.Run(Check);
    await TorrentRepairTests.Run(Path.Combine(root, "torrent-reparo"), Check);
    await TorrentShareTests.Run(Path.Combine(root, "torrent-compartilhar"), Check);
    PlayersRankTests.Run(Check);
    SprintSavesTests.Run(Check);
    await WebShootersTests.Run(Path.Combine(root, "webshooters"), Check);
    SixmTests.Run(Path.Combine(root, "sixm"), Check);
    AmericasMTests.Run(Check);
    HvtModTests.Run(Path.Combine(root, "hvt"), Check);
    ReviveTests.Run(Path.Combine(root, "revive"), Check);
    ArtOrderTests.Run(Check);
    UltrawideWarnTests.Run(Check);
    PlayersTests.Run(Path.Combine(root, "jogadores"), Check);
    SaveLayoutTests.Run(Path.Combine(root, "save-layout"), Check);
    SaveLayoutTests.TitleIds(Path.Combine(root, "save-layout"), Check);
    DlssTests.Run(Path.Combine(root, "dlss"), Check);
    await DlssTests.RunNetAsync(Path.Combine(root, "dlss"), Check);
    await DlssNrTests.Run(Path.Combine(root, "dlss-nr"), Check);
    ModsOffTests.Run(Path.Combine(root, "mods-desligar"), Check);
    await WipeTests.Run(Path.Combine(root, "apagar-tudo"), Check);
    DarnerTests.Run(Path.Combine(root, "darner"), Check);
    DarnerControlsTests.Run(Path.Combine(root, "darner-controls"), Check);
    PastaJogoTests.Run(Path.Combine(root, "pasta-jogo"), Check);
    PcTweaksTests.Run(Check);
    PreloadPauseTests.Run(Check);
    CrashExtrasTests.Run(Path.Combine(root, "crash-extras"), Check);
    PlayLinkTests.Run(Path.Combine(root, "play-link"), Check);
    CrashRulesTests.Run(Check);
    DefenderScanTests.Run(Check);
    QuickFindTests.Run(Check);
    SessionMeasureTests.Run(Check);
    FpsLimitTests.Run(Check);
    MoreAdvancedSaveTests.Run(Check);
    OtherLaunchersTests.Run(Check);
    GameGuardTests.Run(Check);
    AutoTuneTests.Run(Check);
    BenchmarkTests.Run(Check);
    FpsOverlayTests.Run(Check);
    OptiScalerTests.Run(Check);
    FirstRunTests.Run(Check);
    ShelvesTests.Run(Check);
    WheelTests.Run(Check);
    NatalTests.Run(Check);
    await IaTests.Run(Check);
    await CacheDiscoTests.Run(Path.Combine(root, "cache-disco"), Check);
    Console.WriteLine($"PASS: {passed} assertions");
}
finally { Directory.Delete(root, recursive: true); }
