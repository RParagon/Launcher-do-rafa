namespace LauncherDoRafa;

/// <summary>
/// Acha a pasta do build: a que tem o game_scarlett_master.exe (o seu próprio dump do jogo).
/// O launcher não fornece esse arquivo, só procura por ele.
/// </summary>
public static class GameLocator
{
    public static bool LooksLikeGameFolder(Config cfg, string path) =>
        cfg.GameExeNames.Count == 0 || cfg.GameExeNames.Any(n => File.Exists(Path.Combine(path, n)));

    /// <summary>
    /// Arquivos do próprio jogo que ficam ao lado do game_scarlett_master.exe no dump e que nenhum port traz: as DLLs
    /// (sem elas o port para com "the title's own DLLs are missing") e os 4 arquivos de dados .rpf (sem eles o Victory
    /// para com "N of the game's archives are not beside ...: data.rpf; packs.rpf; script.rpf; shaders.rpf").
    /// </summary>
    public static readonly string[] RequiredFiles =
        ["XboxBvhBuilder.dll", "amd_fidelityfx_loader_xbox.dll", "libHttpClient.GDK.dll", "Bink2Scarlett.dll",
         "data.rpf", "packs.rpf", "script.rpf", "shaders.rpf"];

    /// <summary>As DLLs do jogo que faltam na pasta (vazio = está completa, ou nem é a pasta do jogo).</summary>
    public static List<string> MissingFiles(Config cfg, string path) =>
        !LooksLikeGameFolder(cfg, path) || cfg.GameExeNames.Count == 0 ? []
        : RequiredFiles.Where(f => !File.Exists(Path.Combine(path, f))).ToList();

    /// <summary>
    /// As DLLs do jogo que estão na pasta mas vazias ou estragadas (não começam com "MZ", o começo de toda DLL): o port
    /// para com "preparing ...\XboxBvhBuilder.dll: malformed image: Could not read file magic" (reports #127 Hari, #129).
    /// Confere só os 2 primeiros bytes de cada uma: é rápido para fazer antes de todo JOGAR.
    /// </summary>
    public static List<string> BrokenDlls(Config cfg, string path)
    {
        var bad = new List<string>();
        if (!LooksLikeGameFolder(cfg, path) || cfg.GameExeNames.Count == 0) return bad;
        foreach (var f in RequiredFiles.Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
        {
            var file = Path.Combine(path, f);
            if (!File.Exists(file)) continue; // falta: MissingFiles diz
            if (!StartsWithMz(file)) bad.Add(f);
        }
        return bad;
    }

    /// <summary>
    /// O appdata0.rpf (8 KB, ao lado do .exe): sem ele, ou com outro começo que não o "9FPR", o jogo para no primeiro segundo
    /// com 0x80000003 em +0x2237178 (painel, 06 a 08/12: 103 quedas em 94 PCs; report #194). Não está em RequiredFiles porque
    /// os ports não conferem antes de abrir: por isso o aviso fica aqui, antes do JOGAR. null = está lá e começa certo (ou
    /// nem é a pasta do jogo, ou nenhum .rpf da pasta tem o começo "9FPR": outro formato de cópia).
    /// </summary>
    public static string? AppData0Problem(Config cfg, string path)
    {
        if (!LooksLikeGameFolder(cfg, path) || cfg.GameExeNames.Count == 0) return null;
        var file = Path.Combine(path, TorrentRepair.AppData0);
        if (!File.Exists(file))
            // os outros .rpf também faltam: é a pasta errada, o aviso de pasta incompleta diz
            return File.Exists(Path.Combine(path, "data.rpf")) ? "missing" : null;
        if (TorrentRepair.RpfHeader(file) != false) return null;
        return TorrentRepair.RpfHeader(Path.Combine(path, "data.rpf")) == true ? "broken" : null;
    }

    /// <summary>O arquivo começa com "MZ"? Sem conseguir ler (em uso, sem permissão), conta como bom: quem diz é o port.</summary>
    public static bool StartsWithMz(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> head = stackalloc byte[2];
            return fs.Read(head) == 2 && head[0] == (byte)'M' && head[1] == (byte)'Z';
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    /// <summary>A pasta é a do RAZDA4A XEN (a que o launcher instala dentro da pasta do jogo), e não o jogo.</summary>
    public static bool IsPortFolder(string path) =>
        Path.GetFileName(Path.GetFullPath(path).TrimEnd('\\', '/')).Equals(Xen.Folder, StringComparison.OrdinalIgnoreCase)
        || File.Exists(Path.Combine(path, Xen.RuntimeExe));

    /// <summary>
    /// Corrige uma escolha comum: a pasta do XEN (às vezes com uma cópia do game_scarlett_master.exe dentro, sem o
    /// resto do dump). Se a pasta de cima tem o jogo, devolve ela; senão, a própria pasta. Vale também para a pasta de
    /// qualquer port ou do launcher (LooksLikePortFolder) com o jogo uma ou duas pastas acima (report #110).
    /// </summary>
    public static string FixPortFolder(Config cfg, string path, string? launcherDir = null)
    {
        if (IsPortFolder(path))
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(path).TrimEnd('\\', '/'));
            return parent is not null && LooksLikeGameFolder(cfg, parent) ? parent : path;
        }
        return WrongFolder(cfg.GameExeNames, path, launcherDir) is { Above: { } above } ? above : path;
    }

    // ------------------------------------------------------------------ a pasta de um port, não a do jogo

    /// <summary>
    /// As pastas que o launcher e os ports criam: a do launcher instalado ("Launcher do Rafa", com os dados dos ports
    /// dentro: victory, sixmoon, donnie, darner...) e a de cada port dentro da pasta do jogo.
    /// </summary>
    public static readonly string[] PortFolderNames =
    [
        Installer.FolderName, "LauncherDoRafa", "victory", "sixmoon", Xen.Folder, CoolFox.Folder, Foxhound.Folder, VictoryAmd.Folder,
        JaxeNvidia.Folder, OldWolf.Folder, Belobug.Folder, Revive.Folder, Bogdy.Folder, SandBar.Folder, MiniVi.Folder, Turing.Folder, ReVictory.Folder,
        Leila.Folder, Scarlett.Folder, Mandy.Folder, Donnie.Folder, Donnie.AmdFolder, Darner.Folder, LarpXmem.Folder, PengVin.Folder,
        Whiplash.AmdFolder, Whiplash.NvidiaFolder, Larp.NvidiaPort.Folder, Larp.AmdPort.Folder, Larp.IcePort.Folder,
        Larp.DilihPort.Folder, Larp.VodkaPort.Folder, Larp.Sixmoon3Port.Folder, Larp.ClancyPort.Folder, Larp.SherexPort.Folder, Larp.WhiskeyPort.Folder, Larp.VodkaContPort.Folder, Larp.TequilaPort.Folder, Larp.VodkaRdnaPort.Folder, Larp.KovakPort.Folder, Larp.YotikzPort.Folder, Larp.PalmlinePort.Folder, Larp.LarpMbPort.Folder, Larp.KelvaroqPort.Folder, Larp.RadeonCityPort.Folder,
        Larp.GellhornPort.Folder, Larp.Coop4Port.Folder, Larp.AlphaPort.Folder, Larp.AlphaAmdPort.Folder,
    ];

    /// <summary>Os programas dos ports e do launcher (victory*.exe também conta: victory-amd.exe, victory-xmem.exe...).</summary>
    public static readonly string[] PortExeNames =
    [
        Installer.ExeName, "larp.exe", "vodka.exe", "whiskey.exe", "vodka-continued.exe", "tequila.exe", "kovak.exe", "yotikz.exe", "palmline.exe", "kelvaroq-engine.exe", "clancy.exe", "larp-coop.exe", "donnie.exe", "donnie-alpha.exe", "darner.exe",
        "jaxe.exe", "sixmoon.exe", "sixmoon-amd.exe", "sixmoon-intel.exe", "leonida.exe", "leila.exe", "MiniXS.exe", "MiniVI.exe", "Foxhound.exe", "whiplash.exe",
        "whiplash-nvidia.exe", Xen.RuntimeExe, Scarlett.RuntimeExe,
    ];

    /// <summary>
    /// Sinais de que a pasta é a de um port ou do launcher, e não a do jogo: tem o programa de um port (larp.exe,
    /// darner.exe, victory*.exe...), ela ou uma das duas de cima tem o nome da pasta de um port ou do launcher, ou fica
    /// dentro da pasta onde o launcher foi instalado. Não olha se o jogo está ali (WrongFolder faz isso).
    /// Report #110: escolheram "E:\Games\GTA VI\Launcher do Rafa\sixmoon" e o port disse que faltavam 12 arquivos.
    /// </summary>
    public static bool LooksLikePortFolder(string path, string? launcherDir = null)
    {
        try
        {
            if (PortPathSign(path)) return true;
            var full = Path.GetFullPath(path).TrimEnd('\\', '/');
            if (launcherDir is { Length: > 0 }
                && Path.GetFullPath(launcherDir).TrimEnd('\\', '/') is var ld
                && (full.Equals(ld, StringComparison.OrdinalIgnoreCase) || full.StartsWith(ld + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                return true;
            if (!Directory.Exists(full)) return false;
            // o programa do port ao lado ou em bin\ (o pacote de alguns ports traz o .exe em bin\larp.exe)
            var bin = Path.Combine(full, "bin");
            return Directory.EnumerateFiles(full, "*.exe", SearchOption.TopDirectoryOnly)
                .Concat(Directory.Exists(bin) ? Directory.EnumerateFiles(bin, "*.exe", SearchOption.TopDirectoryOnly) : [])
                .Select(Path.GetFileName)
                .Any(n => n is not null && (PortExeNames.Contains(n, StringComparer.OrdinalIgnoreCase)
                                            || n.StartsWith("victory", StringComparison.OrdinalIgnoreCase)));
        }
        catch { return false; }
    }

    /// <summary>
    /// Só pelo caminho (sem abrir nada: serve para o caminho que vem no log de um port): a pasta ou uma das duas de cima
    /// tem o nome da pasta de um port ou do launcher. Um caminho que termina num .exe é o do jogo achado, não conta.
    /// </summary>
    public static bool PortPathSign(string path)
    {
        var parts = path.Trim().TrimEnd('\\', '/').Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts[^1].EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        return parts.Reverse().Take(3).Any(p => PortFolderNames.Contains(p, StringComparer.OrdinalIgnoreCase) || PortPackageName(p));
    }

    /// <summary>
    /// Os nomes (e as chaves) dos ports, sem espaço, hífen nem maiúsculas: o começo do nome do pacote de um port
    /// ("larp-v1.3.0-windows-FULL", "Sherex-AMD-1.15.28", "port-gellhorn-0.12.2").
    /// </summary>
    private static readonly HashSet<string> PortStems = new(
        PortFolderNames.Concat([
            "larp", "larpamd", "vodka", "vodkardna", "whiskey", "vodkacontinued", "vodkacontinuedwin64", "tequila", "tequilawin64", "kovak", "projectkovak", "yotikz", "palmline", "larpmorebetter", "larpmb", "kelvaroq", "radeoncity", "sherex", "sherexamd", "gellhorn", "portgellhorn", "clancy", "clancylarp", "dropitlikeitshot",
            "larpdilih", "darner", "donnie", "donnieamd", "victory", "victoryamd", "victoryxmem", "xmem", "oldwolf", "whiplash", "minixs",
            "jaxe", "4playerscoop", "coop4", "larpxmem", "pengvin", "xen", "razda4axen", "coolfox", "leila", "turing", "sandbar", "belobug", "revive", "victoryx", "bogdy",
            "victorybogdy", "mandy", "foxhound", "sixmoon", "sixmoon3", "scarlettport", "revictory", "launcherdorafa",
        ]).Select(StemKey).Where(k => k.Length > 0));

    private static string StemKey(string name) => new(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>
    /// O nome de uma pasta é o do pacote baixado de um port: o nome do port e uma versão ("larp-v1.3.0-windows-FULL",
    /// "vodka_2.1.0"). A pasta do jogo ("GTA6.Xbox.v1.0.2.1", "GTA VI 1.0.2.1") não conta: o começo dela não é um port.
    /// </summary>
    public static bool PortPackageName(string folderName)
    {
        var m = System.Text.RegularExpressions.Regex.Match(folderName.Trim(), @"^(?<stem>.+?)[-_ .]+v?\d+(?:\.\d+)+(?:[-_ .].*)?$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success && PortStems.Contains(StemKey(m.Groups["stem"].Value));
    }

    /// <summary>A pasta uma ou duas acima desta que tem o jogo (o game_scarlett_master.exe). null = nenhuma.</summary>
    public static string? GameAbove(IReadOnlyCollection<string> gameExeNames, string path, int levels = 2)
    {
        if (gameExeNames.Count == 0) return null;
        try
        {
            var d = new DirectoryInfo(Path.GetFullPath(path).TrimEnd('\\', '/')).Parent;
            for (var i = 0; i < levels && d is not null; i++, d = d.Parent)
                if (gameExeNames.Any(n => File.Exists(Path.Combine(d.FullName, n)))) return d.FullName;
        }
        catch { /* sem acesso a uma pasta de cima: para ali */ }
        return null;
    }

    /// <summary>A pasta tem algo do próprio jogo além do .exe: os .rpf ou as DLLs dele (a cópia do .exe sozinha não conta).</summary>
    private static bool HasGameData(string path)
    {
        try
        {
            return HasGameArchives(path)
                   || RequiredFiles.Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).Any(f => File.Exists(Path.Combine(path, f)));
        }
        catch { return false; }
    }

    /// <summary>A pasta tem os arquivos de dados do jogo (.rpf). O pacote de um port pode trazer DLLs iguais às do jogo, nunca .rpf.</summary>
    public static bool HasGameArchives(string path)
    {
        try { return Directory.EnumerateFiles(path, "*.rpf", SearchOption.TopDirectoryOnly).Any(); }
        catch { return false; }
    }

    /// <summary>
    /// A pasta escolhida é a de um port ou do launcher, e não a do jogo: sem os .rpf do jogo (nem o .exe do jogo com as
    /// DLLs dele, que é o jogo com os .rpf faltando) e com os sinais de LooksLikePortFolder. Above = a pasta uma ou duas
    /// acima com o jogo, para sugerir (null = não achou). null = não parece ser esse o caso.
    /// </summary>
    public static (string Folder, string? Above)? WrongFolder(IReadOnlyCollection<string> gameExeNames, string path, string? launcherDir = null)
    {
        try
        {
            if (!Directory.Exists(path) || HasGameArchives(path)
                || gameExeNames.Any(n => File.Exists(Path.Combine(path, n))) && HasGameData(path)
                || !LooksLikePortFolder(path, launcherDir)) return null;
            return (Path.GetFullPath(path).TrimEnd('\\', '/'), GameAbove(gameExeNames, path));
        }
        catch { return null; }
    }

    /// <summary>O que dizer de uma pasta de WrongFolder: qual pasta escolher.</summary>
    public static string WrongFolderAdvice((string Folder, string? Above) wrong) =>
        wrong.Above is { } above
            ? Tr.F("A pasta escolhida ({0}) é a de um port ou do launcher, não a do jogo. O jogo está em {1}: escolha essa pasta, a que tem o game_scarlett_master.exe e os arquivos .rpf.", wrong.Folder, above)
            : Tr.F("A pasta escolhida ({0}) é a de um port ou do launcher, não a do jogo. Escolha a pasta onde está o game_scarlett_master.exe, junto com os arquivos .rpf do jogo (não a pasta do launcher nem a de um port).", wrong.Folder);

    // ------------------------------------------------------------------ os .rpf que faltam ao lado do .exe

    /// <summary>
    /// Onde estão os .rpf que faltam ao lado do .exe do jogo. Kind: "baixando" (download pela metade: .crdownload,
    /// .part), "compactado" (.zip, .rar ou .7z ainda não extraído), "subpasta" (uma pasta dentro da escolhida tem os
    /// .rpf) ou "ao_lado" (uma pasta vizinha tem os .rpf). Path = o arquivo ou a pasta achada.
    /// </summary>
    public sealed record ArchivesPlace(string Kind, string Path);

    private static readonly string[] PartialExts = [".crdownload", ".part", ".partial", ".!qb", ".!ut", ".opdownload"];
    private static readonly string[] PackedExts = [".zip", ".rar", ".7z"];

    /// <summary>
    /// O .exe do jogo está na pasta, mas os .rpf não (o port diz "12 of the game's archives are not beside ..."): procura
    /// por quê, do mais provável ao menos. null = a pasta tem os .rpf, não tem o .exe, ou não deu para achar o motivo.
    /// folder pode ser o caminho do .exe (como vem no erro do port).
    /// </summary>
    public static ArchivesPlace? WhereAreArchives(string folder, IReadOnlyCollection<string>? gameExeNames = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder)) return null;
            var dir = Path.GetFullPath(folder.Trim().Trim('"').TrimEnd('\\', '/'));
            if (dir.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) dir = Path.GetDirectoryName(dir) ?? dir;
            if (!Directory.Exists(dir) || HasGameArchives(dir)) return null;
            gameExeNames ??= ["game_scarlett_master.exe"];
            if (!gameExeNames.Any(n => File.Exists(Path.Combine(dir, n)))) return null;
            var files = Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly).ToList();
            bool Ext(string f, string[] exts) => exts.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase));
            if (files.FirstOrDefault(f => Ext(f, PartialExts)) is { } partial) return new("baixando", partial);
            if (files.Where(f => Ext(f, PackedExts)).OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault() is { } packed)
                return new("compactado", packed);
            // uma pasta dentro (até 2 níveis): "GTA VI\GTA VI" ou "GTA VI\arquivos"
            foreach (var sub in SafeDirs(dir))
            {
                if (HasGameArchives(sub)) return new("subpasta", sub);
                foreach (var sub2 in SafeDirs(sub))
                    if (HasGameArchives(sub2)) return new("subpasta", sub2);
            }
            // uma pasta vizinha: o .exe foi copiado para um lado, os .rpf para outro
            if (Path.GetDirectoryName(dir) is { } parent)
                foreach (var side in SafeDirs(parent))
                    if (!side.Equals(dir, StringComparison.OrdinalIgnoreCase) && HasGameArchives(side)) return new("ao_lado", side);
        }
        catch { /* sem acesso: sem o motivo */ }
        return null;
    }

    /// <summary>O que fazer, de ArchivesPlace: terminar o download e extrair, extrair aqui ou escolher a outra pasta.</summary>
    public static string WhereAreArchivesAdvice(ArchivesPlace where) => where.Kind switch
    {
        "baixando" => Tr.F("Os arquivos .rpf do jogo não estão ao lado do game_scarlett_master.exe, e tem um download pela metade nessa pasta ({0}). Termine o download, extraia tudo nessa mesma pasta e jogue de novo.", Path.GetFileName(where.Path)),
        "compactado" => Tr.F("Os arquivos .rpf do jogo ainda estão dentro de {0}, que não foi extraído. Extraia ele nessa mesma pasta, ao lado do game_scarlett_master.exe (botão direito → Extrair aqui), e jogue de novo.", Path.GetFileName(where.Path)),
        "subpasta" => Tr.F("Os arquivos .rpf do jogo estão numa pasta dentro da escolhida: {0}. Mova os .rpf para junto do game_scarlett_master.exe, ou escolha a pasta que tem os dois juntos.", where.Path),
        _ => Tr.F("Os arquivos .rpf do jogo estão em outra pasta: {0}. Eles precisam estar na mesma pasta do game_scarlett_master.exe: mova os .rpf para junto dele, ou o .exe para junto deles e escolha essa pasta.", where.Path),
    };

    /// <summary>O botão do conselho de WhereAreArchives: escolher a pasta quando os .rpf estão em outra; sem botão quando é extrair.</summary>
    public static (FixAction Fix, string Label) WhereAreArchivesFix(ArchivesPlace where) =>
        where.Kind is "subpasta" or "ao_lado" ? (FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA")) : (FixAction.None, "");

    // ------------------------------------------------------------------ OneDrive

    /// <summary>
    /// A pasta está dentro do OneDrive: abaixo de uma das pastas das variáveis OneDrive, OneDriveConsumer ou
    /// OneDriveCommercial, ou com uma pasta do caminho começando com "OneDrive" ("OneDrive - Empresa"). Com os
    /// "Arquivos sob demanda", o OneDrive deixa arquivos só na nuvem e o jogo trava ou cai ao ler (report #113:
    /// %USERPROFILE%\OneDrive\Documentos\GTA 6). env = de onde ler as variáveis (os testes passam outro).
    /// </summary>
    public static bool InOneDrive(string path, Func<string, string?>? env = null)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        env ??= Environment.GetEnvironmentVariable;
        static string Norm(string p) => p.Trim().Replace('/', '\\').TrimEnd('\\');
        var p = Norm(path);
        foreach (var name in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            if (env(name) is { Length: > 3 } root && Norm(root) is var r
                && (p.Equals(r, StringComparison.OrdinalIgnoreCase) || p.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)))
                return true;
        return p.Split('\\', StringSplitOptions.RemoveEmptyEntries).Any(s => s.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// O arquivo está só na nuvem (um "espaço reservado" do OneDrive e de outros serviços): Offline, ou
    /// RECALL_ON_DATA_ACCESS (0x400000) / RECALL_ON_OPEN (0x40000). Ler um desses baixa o arquivo na hora (ou trava).
    /// </summary>
    public static bool CloudOnly(FileAttributes a) =>
        (a & FileAttributes.Offline) != 0 || ((int)a & 0x400000) != 0 || ((int)a & 0x40000) != 0;

    /// <summary>Quantos .rpf da pasta do jogo (e de pack\) estão só na nuvem. Só lê os atributos, não baixa nada.</summary>
    public static int CloudOnlyFiles(string gameDir)
    {
        try
        {
            var files = Directory.EnumerateFiles(gameDir, "*.rpf", SearchOption.TopDirectoryOnly);
            var pack = Path.Combine(gameDir, "pack");
            if (Directory.Exists(pack)) files = files.Concat(Directory.EnumerateFiles(pack, "*.rpf", SearchOption.AllDirectories).Take(2000));
            return files.Count(f => { try { return CloudOnly(File.GetAttributes(f)); } catch { return false; } });
        }
        catch { return 0; }
    }

    /// <summary>
    /// A pasta parece ser o código-fonte de um port baixado do GitHub ("Download ZIP": VIctory-main etc.),
    /// e não o dump: tem Cargo.toml e a pasta crates.
    /// </summary>
    public static bool LooksLikeSourceCode(string path) =>
        File.Exists(Path.Combine(path, "Cargo.toml")) && Directory.Exists(Path.Combine(path, "crates"));

    /// <summary>
    /// Se a pasta escolhida não é a do build, procura até 2 níveis abaixo dela
    /// (ex.: escolheu "F:\" e o build está em "F:\GTA6.Xbox.v1.0.2.1").
    /// </summary>
    public static string? FindBelow(Config cfg, string path, int depth = 2)
    {
        if (cfg.GameExeNames.Count == 0) return null;
        if (LooksLikeGameFolder(cfg, path)) return path;
        if (depth <= 0) return null;
        foreach (var dir in SafeDirs(path))
        {
            var found = FindBelow(cfg, dir, depth - 1);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>Procura nas raízes dos discos e em pastas comuns de jogos (rápido: só 1-2 níveis).</summary>
    public static string? Detect(Config cfg)
    {
        if (!OperatingSystem.IsWindows() || cfg.GameExeNames.Count == 0) return null;

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady))
        {
            var root = drive.RootDirectory.FullName;
            foreach (var dir in SafeDirs(root))
            {
                var name = Path.GetFileName(dir);
                if (name.Equals("Windows", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("$", StringComparison.Ordinal) ||
                    name.Equals("ProgramData", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Users", StringComparison.OrdinalIgnoreCase)) continue;

                if (LooksLikeGameFolder(cfg, dir)) return dir;
                // Games\<build>, Jogos\<build>, XboxGames\<build> ...
                if (name is "Games" or "Jogos" or "XboxGames" or "Program Files" or "Program Files (x86)")
                    foreach (var sub in SafeDirs(dir))
                        if (LooksLikeGameFolder(cfg, sub)) return sub;
            }
        }
        return null;
    }

    private static IEnumerable<string> SafeDirs(string path)
    {
        try { return Directory.GetDirectories(path); }
        catch { return []; }
    }
}
