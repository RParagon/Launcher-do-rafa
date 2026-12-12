using LauncherDoRafa;

/// <summary>
/// A pasta do jogo: dentro do OneDrive (report #113), a de um port ou do launcher no lugar da do jogo (report #110), e
/// as quedas que vêm disso (os erros conhecidos "arquivos_jogo" e "assert_inicio", em +0x1dac734).
/// </summary>
static class PastaJogoTests
{
    public static void Run(string root, Action<bool, string> check)
    {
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

        const string beside = @"Error: 12 of the game's archives are not beside E:\Games\GTA VI\Launcher do Rafa\sixmoon: anim.rpf; appdata0.rpf; ...";
        var missing = ErrorReports.Classify(beside);
        check(missing is { Code: "arquivos_jogo", Fix: FixAction.ChangeFolder, FixLabel: "ESCOLHER OUTRA PASTA" }
              && missing.Advice.Contains("é a de um port ou do launcher") && missing.Advice.Contains("ao lado do game_scarlett_master.exe"),
            "Archives not beside a port's folder: the chosen folder is not the game's");
        var real = ErrorReports.Classify($"Error: 12 of the game's archives are not beside {sixmoon}: anim.rpf; appdata0.rpf");
        check(real?.Advice.Contains("O jogo parece estar em " + game) == true, "Archives not beside a port's folder: names the game folder above when it exists");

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
