using LauncherDoRafa;

/// <summary>
/// A pasta do jogo: dentro do OneDrive (report #113), a de um port ou do launcher no lugar da do jogo (report #110), e
/// as quedas que vêm disso (os erros conhecidos "arquivos_jogo" e "assert_inicio", em +0x1dac734).
/// </summary>
static class PastaJogoTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        // "malformed image" com o caminho: o conselho diz qual arquivo e o botão confere os arquivos do jogo (reports #129 e #131)
        {
            var k = ErrorReports.Classify(@"Error: preparing D:\gta 6\GTA6.Xbox.v1.0.2.1-CYBERLEEK\amd_fidelityfx_loader_xbox.dll: malformed image: Invalid import data dir virtual address", null);
            check(k is { Code: "arquivos_jogo", Fix: FixAction.CheckGameFiles } && k.Advice.Contains("amd_fidelityfx_loader_xbox.dll"),
                  "Malformed game DLL: names the file and offers the game-file check: " + k?.Advice);
            var k2 = ErrorReports.Classify("malformed image: Could not read file magic", null);
            check(k2 is { Code: "arquivos_jogo", Fix: FixAction.CheckGameFiles }, "Malformed game DLL without a path: still offers the check");
        }
        // DLL do jogo vazia ou estragada (reports #129 e o do Hari: "Could not read file magic"): avisa antes do JOGAR
        {
            var cfgDll = new Config();
            var g = Path.Combine(root, "dll-quebrada");
            Directory.CreateDirectory(g);
            foreach (var n in cfgDll.GameExeNames.Take(1)) File.WriteAllBytes(Path.Combine(g, n), [(byte)'M', (byte)'Z', 0]);
            foreach (var f in GameLocator.RequiredFiles)
                File.WriteAllBytes(Path.Combine(g, f), f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? [(byte)'M', (byte)'Z', 1, 2] : [9, 9]);
            check(GameLocator.BrokenDlls(cfgDll, g).Count == 0, "Game DLLs: good ones are not flagged");
            File.WriteAllBytes(Path.Combine(g, "XboxBvhBuilder.dll"), []);
            File.WriteAllBytes(Path.Combine(g, "Bink2Scarlett.dll"), [0, 0, 0, 0]);
            var broken = GameLocator.BrokenDlls(cfgDll, g);
            check(broken.SequenceEqual(new[] { "XboxBvhBuilder.dll", "Bink2Scarlett.dll" }), "Game DLLs: empty and not-MZ ones are flagged: " + string.Join(",", broken));
            File.Delete(Path.Combine(g, "Bink2Scarlett.dll"));
            check(GameLocator.BrokenDlls(cfgDll, g).SequenceEqual(new[] { "XboxBvhBuilder.dll" }), "Game DLLs: a missing one is left to MissingFiles");
            check(GameLocator.BrokenDlls(cfgDll, Path.Combine(root, "nao-existe")).Count == 0, "Game DLLs: no folder, nothing flagged");
        }
        // OneDrive pelas variáveis (a pasta pode ter qualquer nome) e pelo nome de uma pasta do caminho
        Func<string, string?> env = name => name switch
        {
            "OneDrive" => @"C:\Users\Ana\OneDrive",
            "OneDriveCommercial" => @"D:\Sync Empresa\",
            _ => null,
        };
        Func<string, string?> none = _ => null;
        check(GameLocator.InOneDrive(@"C:\Users\Ana\OneDrive\Documentos\GTA 6", env), "OneDrive: under the OneDrive variable");
        check(GameLocator.InOneDrive(@"D:\Sync Empresa\Jogos\GTA VI", env), "OneDrive: under OneDriveCommercial, whatever its name");
        check(GameLocator.InOneDrive("d:/sync empresa", env), "OneDrive: the root itself, any slash and case");
        check(!GameLocator.InOneDrive(@"D:\Sync Empresa 2\GTA VI", env), "OneDrive: a folder that only starts like the root is not inside it");
        check(GameLocator.InOneDrive(@"C:\Users\Ana\OneDrive - Contoso\Jogos\GTA VI", none), "OneDrive: a path folder starting with OneDrive");
        check(GameLocator.InOneDrive(@"E:\OneDrive\GTA VI", none), "OneDrive: a OneDrive folder on another disk");
        check(!GameLocator.InOneDrive(@"E:\Games\GTA VI", env), "OneDrive: a regular folder is not");
        check(!GameLocator.InOneDrive(@"E:\Games\MyOneDriveStuff\GTA VI", none), "OneDrive: only folders that start with OneDrive count");
        check(!GameLocator.InOneDrive("", env), "OneDrive: no folder");
        check(GameLocator.CloudOnly(FileAttributes.Offline | FileAttributes.Archive), "Cloud-only: Offline");
        check(GameLocator.CloudOnly((FileAttributes)0x400000), "Cloud-only: RecallOnDataAccess");
        check(GameLocator.CloudOnly((FileAttributes)0x40000 | FileAttributes.ReadOnly), "Cloud-only: RecallOnOpen");
        check(!GameLocator.CloudOnly(FileAttributes.Archive | FileAttributes.ReadOnly | FileAttributes.Normal), "Cloud-only: a normal file is not");
        var od = PcCheck.OneDriveItem(true, 0);
        check(od is { Code: "folder", Level: PcItem.Warn, Fix: FixAction.ChangeFolder } && od.Detail.Contains("Sempre manter neste dispositivo") && od.Detail.Contains(@"C:\Jogos\GTA VI"),
            "OneDrive item: warning, how to move it and the button to choose another folder");
        check(PcCheck.OneDriveItem(true, 3) is { Level: PcItem.Bad } bad && bad.Detail.StartsWith("3 arquivo(s)"), "OneDrive item: files only in the cloud are a problem");
        check(PcCheck.OneDriveItem(false, 2).Title == "Arquivos do jogo só na nuvem", "Cloud-only files outside OneDrive get their own title");

        // RAM: um total quebrado (a placa integrada reservando parte na BIOS)
        check(PcCheck.OddRam(7) && PcCheck.OddRam(14) && PcCheck.OddRam(15) && !PcCheck.OddRam(8) && !PcCheck.OddRam(12) && !PcCheck.OddRam(16), "Odd RAM totals");
        check(PcCheck.LowRam(7).Detail.Contains("BIOS") && PcCheck.LowRam(7).Level == PcItem.Warn, "7 GB: mentions the integrated graphics in the BIOS");
        check(!PcCheck.LowRam(8).Detail.Contains("BIOS"), "8 GB: the plain low-RAM warning");

        // a pasta de um port ou do launcher (report #110: E:\Games\GTA VI\Launcher do Rafa\sixmoon)
        string[] exe = ["game_scarlett_master.exe"];
        var game = Path.Combine(root, "Games", "GTA VI");
        Directory.CreateDirectory(game);
        File.WriteAllText(Path.Combine(game, "game_scarlett_master.exe"), "x");
        File.WriteAllText(Path.Combine(game, "data.rpf"), "9FPR");
        File.WriteAllText(Path.Combine(game, "victory.exe"), "x"); // o Victory NVIDIA fica na própria pasta do jogo
        var sixmoon = Path.Combine(game, Installer.FolderName, "sixmoon");
        Directory.CreateDirectory(sixmoon);
        check(GameLocator.LooksLikePortFolder(sixmoon), "Port folder: a port's data folder inside the launcher's folder");
        check(GameLocator.WrongFolder(exe, sixmoon) is { Above: { } up } && up == game, "Port folder: the game two levels up is suggested");
        check(GameLocator.FixPortFolder(new Config(), sixmoon) == game, "Port folder: picking it uses the game folder above");
        check(GameLocator.WrongFolder(exe, game) is null, "The game folder (with a port's exe beside it) is not a port folder");
        check(GameLocator.FixPortFolder(new Config(), game) == game, "The game folder stays as it is");
        var advice = GameLocator.WrongFolderAdvice(GameLocator.WrongFolder(exe, sixmoon)!.Value);
        check(advice.Contains(sixmoon) && advice.Contains("O jogo está em " + game), "Port folder: the advice names both folders");

        var loose = Path.Combine(root, "baixados", "meu-larp");
        Directory.CreateDirectory(loose);
        File.WriteAllText(Path.Combine(loose, "larp.exe"), "x");
        check(GameLocator.WrongFolder(exe, loose) is { Above: null } w && GameLocator.WrongFolderAdvice(w).Contains("Escolha a pasta onde está o game_scarlett_master.exe"),
            "Port folder: a port's exe, no game above: says what to choose");
        var vic = Path.Combine(root, "baixados", "outro");
        Directory.CreateDirectory(vic);
        File.WriteAllText(Path.Combine(vic, "victory-xmem.exe"), "x");
        check(GameLocator.LooksLikePortFolder(vic), "Port folder: any victory*.exe");
        var installed = Path.Combine(root, "D-instalado");
        var inside = Path.Combine(installed, "logs");
        Directory.CreateDirectory(inside);
        check(GameLocator.WrongFolder(exe, inside) is null && GameLocator.WrongFolder(exe, inside, installed) is not null, "Port folder: inside the launcher's install folder");
        var plain = Path.Combine(root, "Jogos", "vazio");
        Directory.CreateDirectory(plain);
        check(GameLocator.WrongFolder(exe, plain) is null, "An empty regular folder is not a port folder");
        var copy = Path.Combine(root, "Games2", Darner.Folder);
        Directory.CreateDirectory(copy);
        File.WriteAllText(Path.Combine(copy, "game_scarlett_master.exe"), "copy");
        check(GameLocator.WrongFolder(exe, copy) is { Above: null }, "A port folder with only a copy of the game's exe is still a port folder");
        check(GameLocator.PortPathSign(@"E:\Games\GTA VI\Launcher do Rafa\sixmoon") && !GameLocator.PortPathSign(@"E:\Launcher do Rafa\game_scarlett_master.exe")
              && !GameLocator.PortPathSign(@"D:\Jogos\GTA VI"), "Port path by name only");

        // os erros conhecidos
        const string assertLine = "larp: unhandled exception 0x80000003 at larp-image-b99f876b74d4a77f.dll+0x1dac734";
        var known = ErrorReports.Classify(assertLine, null);
        check(known is { Code: "assert_inicio", Fix: FixAction.Versions } && known.Advice.Contains("A causa ainda não é conhecida") && known.Advice.Contains("16 GB"),
            "+0x1dac734: the game's own check at start, cause unknown");
        var log = Path.Combine(root, "jogo-larp.log");
        File.WriteAllText(log, "INFO audio ready\n" + assertLine + "\n");
        check(ErrorReports.Classify(assertLine, log)?.Code == "assert_inicio", "+0x1dac734 with the log");
        File.WriteAllText(log, "ERROR CreateCommittedResource failed 0x8007000E\n" + assertLine + "\n");
        check(ErrorReports.Classify(assertLine, log)?.Code == "sem_memoria", "+0x1dac734: running out of memory before it wins");
        check(ErrorReports.Classify("larp: unhandled exception 0xc0000005 at larp-image-b99f876b74d4a77f.dll+0x1dac734", null)?.Code != "assert_inicio", "+0x1dac734: only the breakpoint");
        // Discord, 16/12 (VODKA): faltavam arquivos depois de mover o jogo de um HD para o outro. Com a conferência da
        // pasta achando falta, o aviso diz quais e vem com o CORRIGIR OS ARQUIVOS
        ErrorReports.GameFileGaps = () => ["appdata0.rpf", "data/ttdb/graphics/ttdb_graphics.ttpf"];
        var gaps = ErrorReports.Classify(assertLine, null);
        check(gaps is { Code: "arquivos_jogo", Fix: FixAction.RepairGameFiles } && gaps.Advice.Contains("appdata0.rpf, ttdb_graphics.ttpf") && gaps.Advice.Contains("outro disco"),
            "+0x1dac734 with game files missing: CORRIGIR OS ARQUIVOS, naming them");
        ErrorReports.GameFileGaps = () => [];
        check(ErrorReports.Classify(assertLine, null)?.Code == "assert_inicio", "+0x1dac734 with the folder complete: as before");
        ErrorReports.GameFileGaps = () => throw new IOException("sem acesso");
        check(ErrorReports.Classify(assertLine, null)?.Code == "assert_inicio", "+0x1dac734: a check that fails does not hide the warning");
        ErrorReports.GameFileGaps = null;
        check(known?.Advice.Contains("outro disco") == true, "+0x1dac734: the advice mentions a folder moved to another drive");

        const string beside = @"Error: 12 of the game's archives are not beside E:\Games\GTA VI\Launcher do Rafa\sixmoon: anim.rpf; appdata0.rpf; ...";
        var missing = ErrorReports.Classify(beside);
        check(missing is { Code: "arquivos_jogo", Fix: FixAction.ChangeFolder, FixLabel: "ESCOLHER OUTRA PASTA" }
              && missing.Advice.Contains("é a de um port ou do launcher") && missing.Advice.Contains("ao lado do game_scarlett_master.exe"),
            "Archives not beside a port's folder: the chosen folder is not the game's");
        var real = ErrorReports.Classify($"Error: 12 of the game's archives are not beside {sixmoon}: anim.rpf; appdata0.rpf");
        check(real?.Advice.Contains("O jogo parece estar em " + game) == true, "Archives not beside a port's folder: names the game folder above when it exists");

        // o pacote baixado de um port escolhido como pasta do jogo (Downloads\larp-v1.3.0-windows-FULL)
        check(GameLocator.PortPackageName("larp-v1.3.0-windows-FULL") && GameLocator.PortPackageName("Sherex-AMD-1.15.28")
              && GameLocator.PortPackageName("port-gellhorn-0.12.2") && GameLocator.PortPackageName("vodka_2.1.0"), "Port package names: a port's name and a version");
        check(!GameLocator.PortPackageName("GTA6.Xbox.v1.0.2.1") && !GameLocator.PortPackageName("GTA VI 1.0.2.1") && !GameLocator.PortPackageName("GTA VI")
              && !GameLocator.PortPackageName("Jogos 2026.1"), "Port package names: the game's own folder names are not");
        check(GameLocator.PortPathSign(@"C:\Users\Ana\Downloads\larp-v1.3.0-windows-FULL") && !GameLocator.PortPathSign(@"D:\GTA6.Xbox.v1.0.2.1"),
            "Port path by a package name");
        var package = Path.Combine(root, "Downloads", "larp-v1.3.0-windows-FULL");
        Directory.CreateDirectory(Path.Combine(package, "bin"));
        File.WriteAllText(Path.Combine(package, "bin", "larp.exe"), "x");
        File.WriteAllText(Path.Combine(package, "amd_fidelityfx_loader_xbox.dll"), "x"); // o pacote pode trazer uma DLL com o nome de uma do jogo
        check(GameLocator.WrongFolder(exe, package) is not null, "Port package folder: chosen as the game folder is caught");
        var binOnly = Path.Combine(root, "baixados", "pacote");
        Directory.CreateDirectory(Path.Combine(binOnly, "bin"));
        File.WriteAllText(Path.Combine(binOnly, "bin", "vodka.exe"), "x");
        check(GameLocator.LooksLikePortFolder(binOnly), "Port folder: a port's exe under bin\\");
        var versioned = Path.Combine(root, "Jogos", "GTA6.Xbox.v1.0.2.1");
        Directory.CreateDirectory(versioned);
        File.WriteAllText(Path.Combine(versioned, "game_scarlett_master.exe"), "x");
        File.WriteAllText(Path.Combine(versioned, "data.rpf"), "9FPR");
        check(GameLocator.WrongFolder(exe, versioned) is null, "A real game folder with a version in its name is not a port folder");
        var noRpf = Path.Combine(root, "Jogos", "GTA VI sem rpf");
        Directory.CreateDirectory(noRpf);
        File.WriteAllText(Path.Combine(noRpf, "game_scarlett_master.exe"), "x");
        File.WriteAllText(Path.Combine(noRpf, "libHttpClient.GDK.dll"), "x");
        File.WriteAllText(Path.Combine(noRpf, "victory.exe"), "x");
        check(GameLocator.WrongFolder(exe, noRpf) is null, "The game folder with its .rpf missing (and a port's exe beside) is not a port folder");

        // onde estão os .rpf que faltam ao lado do .exe
        string GameNoRpf(string name)
        {
            var d = Path.Combine(root, "rpf", name, "GTA VI");
            Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(d, "game_scarlett_master.exe"), "x");
            return d;
        }
        var g1 = GameNoRpf("baixando");
        File.WriteAllText(Path.Combine(g1, "GTA6.part1.rar.crdownload"), "x");
        check(GameLocator.WhereAreArchives(g1) is { Kind: "baixando" } w1 && GameLocator.WhereAreArchivesAdvice(w1).Contains("Termine o download"), "Archives: a half-finished download");
        var g2 = GameNoRpf("zip");
        File.WriteAllText(Path.Combine(g2, "GTA6-dados.7z"), "x");
        check(GameLocator.WhereAreArchives(g2) is { Kind: "compactado" } w2 && GameLocator.WhereAreArchivesAdvice(w2).Contains("GTA6-dados.7z")
              && GameLocator.WhereAreArchivesFix(w2).Fix == FixAction.None, "Archives: still inside a .7z, extract it here");
        var g3 = GameNoRpf("subpasta");
        Directory.CreateDirectory(Path.Combine(g3, "GTA VI"));
        File.WriteAllText(Path.Combine(g3, "GTA VI", "data.rpf"), "9FPR");
        check(GameLocator.WhereAreArchives(g3) is { Kind: "subpasta" } w3 && w3.Path == Path.Combine(g3, "GTA VI")
              && GameLocator.WhereAreArchivesFix(w3).Fix == FixAction.ChangeFolder, "Archives: in a folder inside the chosen one");
        var g4 = GameNoRpf("vizinha");
        var side = Path.Combine(Path.GetDirectoryName(g4)!, "GTA VI dados");
        Directory.CreateDirectory(side);
        File.WriteAllText(Path.Combine(side, "packs.rpf"), "9FPR");
        check(GameLocator.WhereAreArchives(Path.Combine(g4, "game_scarlett_master.exe")) is { Kind: "ao_lado" } w4 && w4.Path == side, "Archives: in a sibling folder (the path of the .exe works too)");
        check(GameLocator.WhereAreArchives(game) is null && GameLocator.WhereAreArchives(plain) is null && GameLocator.WhereAreArchives(GameNoRpf("nada")) is null,
            "Archives: nothing to say with the .rpf there, without the .exe, or with no reason found");
        var byError = ErrorReports.Classify($"Error: 12 of the game's archives are not beside {g2}: anim.rpf; appdata0.rpf");
        check(byError is { Code: "arquivos_jogo" } && byError.Advice.Contains("GTA6-dados.7z"), "Archives not beside: the advice says what to extract");
        check(PcCheck.MissingArchives(g3) is { Code: "folder", Level: PcItem.Bad, Fix: FixAction.ChangeFolder } && PcCheck.MissingArchives(game) is null,
            "PC check: where the .rpf files are, with the folder button");

        // só o código de saída: o motivo no fim do log
        var exitLog = Path.Combine(root, "sherex.log");
        var exitOnly = ErrorReports.ExitCodeText(unchecked((int)0xC0000005));
        File.WriteAllText(exitLog, "INFO starting\nERROR the host device has no D3D12 enhanced barriers\n");
        var barriers = ErrorReports.Classify(exitOnly, exitLog);
        check(barriers is { Code: "placa_sem_barreiras", Fix: FixAction.ChangePort, PortTarget: OldWolf.Key } && ErrorReports.ExitOnlyCause(exitLog)!.Contains("enhanced barriers"),
            "Exit code only: a card without enhanced barriers goes to Old Wolf");
        check(ErrorReports.ForPort(OldWolf.Key, "", exitOnly, barriers) is { Code: "placa_sem_barreiras", Fix: FixAction.Driver, PortTarget: null }, "Without enhanced barriers on Old Wolf itself: the driver, not a switch");
        File.WriteAllText(exitLog, "INFO compiling\nLLVM ERROR: out of memory\n");
        check(ErrorReports.Classify(exitOnly, exitLog) is { Code: "sem_memoria", Fix: FixAction.VirtualMemory } llvm && llvm.Advice.Contains("30 GB") && llvm.Advice.Contains("Discord"),
            "Exit code only: the shader compiler out of memory");
        // report #195: o Windows sem recursos (memória virtual pequena), centenas de leituras recusadas e o jogo fecha
        File.WriteAllText(exitLog, "INFO loading\nWARN victory_hle::modules::dstorage: dstorage: a read of the file failed error=Não existem recursos de sistema suficientes para concluir o serviço solicitado. (os error 1450) offset=472907776 size=332882 done=0 tries=6\n[22:50:04] gta6: script heaps unreadable\n");
        check(ErrorReports.Classify(exitOnly, exitLog) is { Code: "sem_recursos", Fix: FixAction.VirtualMemory } res && res.Advice.Contains("30 GB"),
            "Exit code only: os error 1450 (no system resources) points to the virtual memory");
        check(ErrorReports.Classify("Insufficient system resources exist to complete the requested service. (os error 1450)") is { Code: "sem_recursos" }, "os error 1450 in English too");
        // report #249: Radeon HD 5570, tela branca; a linha da placa sem D3D12 só no começo do log
        File.WriteAllText(exitLog, "WARN larp_gpu::host: host device: skipping unsupported adapter vendor=4098\nERROR larp_gpu::host: host device: no D3D12 device; command lists will not run\nINFO loading\nERROR vodka::copyback: copies back: stopping\n");
        check(ErrorReports.Classify(exitOnly, exitLog) is { Code: "sem_d3d12", Fix: FixAction.Driver }, "Exit code only: a card without D3D12 (HD 5570)");
        check(ErrorReports.Classify("dlss           FSR not there: no host D3D12 device") is { Code: "sem_d3d12" }, "no host D3D12 device still says sem_d3d12");
        // report #252: o título do cartão não corta no ponto de um nome de arquivo
        var head = ErrorReports.Headline("O jogo parou logo ao abrir porque não conseguiu ler o appdata0.rpf: ele falta, está corrompido.");
        check(head.Title == "O jogo parou logo ao abrir porque não conseguiu ler o appdata0.rpf" && head.Text == "ele falta, está corrompido.",
            "Crash card title: cut after appdata0.rpf, not inside it");
        check(ErrorReports.Headline("⚠ A placa caiu. Atualize o driver.") == ("A placa caiu", "Atualize o driver."), "Crash card title: first sentence");
        check(ErrorReports.Headline("Curto. resto") == ("Curto. resto", ""), "Crash card title: too short a title keeps the whole text");
        File.WriteAllText(exitLog, "INFO fine\nINFO still fine\n");
        check(ErrorReports.Classify(exitOnly, exitLog) is null && ErrorReports.ExitOnlyCause(exitLog) is null, "Exit code only, nothing in the log: no guess");
        File.WriteAllText(exitLog, "INFO larp: the gpu supports shader model 6.5 and the game needs 6.6\n");
        check(ErrorReports.Classify(exitOnly, exitLog) is { Code: "placa_integrada", Fix: FixAction.None } igpu && !igpu.Advice.Contains("Old Wolf"),
            "Shader model 6.5 vs 6.6: unsupported card, no Old Wolf");
        check(ErrorReports.Classify("the host gpu reports shader model 6.5 and the game needs 6.6") is { Code: "placa_integrada" }, "Shader model 6.5 vs 6.6 in the crash line itself");

        // VODKA numa Radeon: o Sherex AMD
        const string amdPc = "AMD Radeon RX 580 Series 31.0.21921.1000";
        var vodka = ErrorReports.ForPort(Larp.VodkaKey, amdPc, "vodka: unhandled exception 0xc0000005 at amdxc64.dll+0x861b9f", null);
        check(vodka is { Code: "vodka_placa_errada", Fix: FixAction.ChangePort, PortTarget: Larp.SherexKey }, "VODKA on a Radeon: switch to Sherex AMD");
        check(ErrorReports.ForPort(Larp.VodkaKey, "NVIDIA GeForce RTX 4060 32.0.15.6094 | AMD Radeon(TM) Graphics 31.0.1", "crash", null) is null,
            "VODKA on NVIDIA with an AMD integrated card: nothing changes");
        check(ErrorReports.ForPort(Larp.VodkaKey, amdPc, null, null) is null && ErrorReports.ForPort(Larp.SherexKey, amdPc, "crash", null) is null, "Only a VODKA crash");
        check(ErrorReports.Classify("larp: crash in amdxc64.dll+0x1234")?.Advice.Contains("RX 9000") == false, "The AMD shader crash does not claim it is only RX 9000");

        // +0x1ce6e13 com "os error 32": outro programa com o arquivo aberto, não arquivo estragado
        const string check1ce = "larp: unhandled exception 0x80000003 at larp-image-b99f876b74d4a77f.dll+0x1ce6e13";
        File.WriteAllText(exitLog, "WARN could not open E:\\Games\\GTA VI\\movies.rpf: The process cannot access the file (os error 32)\n" + check1ce + "\n");
        var inUse = ErrorReports.Classify(check1ce, exitLog);
        check(inUse is { Code: "arquivo_em_uso", Fix: FixAction.Antivirus } && inUse.Advice.Contains("movies.rpf") && inUse.Advice.Contains("Não precisa baixar o jogo de novo"),
            "+0x1ce6e13 with os error 32: a file in use, do not download again");
        check(ErrorReports.Classify(check1ce, null) is { Code: "arquivos_jogo" } c1 && !c1.Advice.Contains("Baixe"), "+0x1ce6e13 alone: no 'download it again'");
        check(ErrorReports.Classify("error: os error 320") is null || ErrorReports.Classify("error: os error 320")!.Code != "arquivo_em_uso", "os error 320 is not os error 32");

        // +0x1330a44: um .rpf que não descompacta (reports #327 e #328); o driver 621.47 da NVIDIA (reports #321 e #332)
        check(ErrorReports.Classify("larp: unhandled exception 0x80000003 at larp-image-b99f876b74d4a77f.dll+0x1330a44", null) is { Code: "arquivos_jogo" }, "+0x1330a44: a corrupted .rpf");
        const string nv = "larp: unhandled exception 0xc0000005 at nvwgf2umx.dll+0xb1722c (read 0x1a8: nothing mapped there)";
        check(ErrorReports.Classify(nv, null) is { Code: "driver_nvidia_shader", Fix: FixAction.Driver }, "nvwgf2umx.dll+0xb1722c: the NVIDIA driver 621.47");
        check(ErrorReports.Classify(nv.Replace("0xb1722c", "0xb1722c9"), null)?.Code != "driver_nvidia_shader", "another nvwgf2umx.dll address is not that fault");
        // +0x22106e0 é o relator de quedas do jogo: a queda é a de cima (reports #325 e #331)
        const string reporter = "larp: unhandled exception 0x80000003 at larp-image-b99f876b74d4a77f.dll+0x22106e0";
        File.WriteAllText(exitLog, $"boot 0xc0000005 noted\n{nv}\n  rax 0x0\n{reporter}\n  rax 0x0\n");
        check(ErrorReports.CrashLine(exitLog) == nv, "+0x22106e0 after another crash: the first one is the cause");
        File.WriteAllText(exitLog, $"INFO x\n{reporter}\n");
        check(ErrorReports.CrashLine(exitLog) == reporter, "+0x22106e0 alone is still the crash line");

        // AVX2: um item para todos os ports
        check(PcCheck.Avx2Item(false) is { Code: "avx2", Level: PcItem.Bad } && PcCheck.Avx2Item(true) is null, "AVX2 item for every port");

        // com a pasta no OneDrive, o conselho diz isso também
        ErrorReports.GameInOneDrive = true;
        try
        {
            var od1 = ErrorReports.Classify(assertLine, null);
            check(od1 is { Code: "assert_inicio", Fix: FixAction.ChangeFolder } && od1.Advice.Contains("a pasta do jogo está no OneDrive"), "+0x1dac734 in OneDrive: moving it comes first");
            var od2 = ErrorReports.Classify("larp: unhandled exception 0x80000003 at larp-image-b99f876b74d4a77f.dll+0x2237178", null);
            check(od2 is { Code: "arquivos_jogo" } && od2.Advice.Contains("appdata0.rpf") && od2.Advice.Contains("dentro do OneDrive"), "Game files in OneDrive: the known problem and OneDrive");
            check(ErrorReports.Classify("does not support avx2")?.Advice.Contains("OneDrive") == false, "OneDrive is not mentioned where it has nothing to do");
        }
        finally { ErrorReports.GameInOneDrive = false; }
    }
}
