using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace LauncherDoRafa;

/// <summary>Um backup na pasta de backups.</summary>
public sealed record SaveBackup(string Path, string Name, DateTime When, long Size, bool Auto);

/// <summary>
/// Backup dos saves do jogo em zip.
///
/// O save fica em &lt;data&gt;\&lt;id do jogo&gt;, nas pastas "saves" e "storage" (crates/victory-gpu/src/save_share.rs):
/// NVIDIA em %LOCALAPPDATA%\victory\data (ou %VICTORY_HOME%\data), AMD em &lt;pasta do XEN&gt;\data. Nesse caso o zip
/// leva saves/ e storage/ na raiz, o mesmo formato do EXPORT SAVE do F1 (dá para importar pelo F1 também).
/// Se a pessoa escolher outra pasta, o zip leva a pasta inteira.
/// </summary>
/// <summary>Um save pronto que vem dentro do launcher (pasta Dados/SavesDoLauncher, recurso "SavesProntos/..."), no mesmo formato dos backups.</summary>
public sealed record ReadySave(string Resource, string Title, string Detail)
{
    /// <summary>Os que existem. O arquivo fica em LauncherDoRafa/Dados/SavesDoLauncher/&lt;nome&gt;.zip.</summary>
    public static readonly ReadySave[] All =
    [
        new("SavesProntos/historia-20.zip", "20% da história",
            "Na missão Bye bye Don (20%), com a abertura já passada. Do ViceLauncher."),
        new("SavesProntos/historia-50.zip", "50% da história",
            "Na missão Dubious Provenance (49%), com saves de pontos anteriores também. Do ViceLauncher."),
        new("SavesProntos/historia-70.zip", "70% da história",
            "Para testar sem jogar desde o começo: a história já bem adiantada."),
        new("SavesProntos/historia-70-dinheiro.zip", "70% da história + dinheiro",
            "O mesmo ponto da história (Carros da companhia), com 999.999.999 de dinheiro. Feito pela comunidade."),
        new("SavesProntos/historia-100.zip", "100% da história",
            "A história inteira terminada (The End of the Road, 100%), para andar pelo mapa livre. Do ViceLauncher."),
        new("SavesProntos/capitulo-1-casa-do-jason.zip", "Capítulo 1: casa do Jason",
            "Logo no começo, na casa do Jason (Gone Fishing, 2%). Do ViceLauncher."),
        new("SavesProntos/capitulo-1.zip", "Capítulo 1: missões 1 a 19",
            "Um save em cada missão do capítulo 1, de Gone Fishing a Recalibration (21%). No jogo, escolha a missão em Carregar."),
        new("SavesProntos/capitulo-2-dois-personagens.zip", "Capítulo 2: os dois personagens",
            "Na missão Coffee Break (34%), com o Jason e a Lucia liberados. Do ViceLauncher."),
        new("SavesProntos/capitulo-2.zip", "Capítulo 2: missões 1 a 10",
            "Um save em cada missão do capítulo 2, de Down to Earth a Afternoon Delight (39%). No jogo, escolha a missão em Carregar."),
        new("SavesProntos/capitulo-3-inicio.zip", "Capítulo 3: início",
            "Na missão Welcome to Vice City (37%), o começo do capítulo 3. Do ViceLauncher."),
        new("SavesProntos/capitulo-3.zip", "Capítulo 3: missões 1 a 5",
            "Um save em cada missão do começo do capítulo 3, de Moses a Mami Knows Best (46%). No jogo, escolha a missão em Carregar."),
        new("SavesProntos/comeco-tudo-no-maximo.zip", "Começo com tudo no máximo",
            "Na primeira missão (Gone Fishing), com tudo no máximo (save modificado pela comunidade). Do ViceLauncher."),
    ];

    public bool Available => typeof(ReadySave).Assembly.GetManifestResourceNames().Contains(Resource);

    /// <summary>Copia o zip de dentro do .exe para um arquivo temporário (o Restore lê de um arquivo).</summary>
    public string ExtractToTemp()
    {
        var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"rafa_save_{Guid.NewGuid():N}.zip");
        using var res = typeof(ReadySave).Assembly.GetManifestResourceStream(Resource) ?? throw new FileNotFoundException(Resource);
        using var file = File.Create(tmp);
        res.CopyTo(file);
        return tmp;
    }
}

public static class SaveBackups
{
    private static readonly string[] Parts = ["saves", "storage"];
    public const string AutoPrefix = "auto ";
    public const int KeepAuto = 10;
    /// <summary>Id do jogo: a pasta do save é &lt;data&gt;\7952987A (o SCID ...7952987a do save_share.rs do Victory).</summary>
    public const string TitleId = "7952987A";

    /// <summary>Sem o MicrosoftGame.config ao lado do jogo, os ports usam o id 0 (run.rs: "A missing manifest leaves id 0").</summary>
    public const string NoManifestFolder = "00000000";

    /// <summary>
    /// A pasta (dentro de "data") que o port vai usar para ESTE dump: o &lt;TitleId&gt; do MicrosoftGame.config ao lado do
    /// game_scarlett_master.exe, em 8 dígitos hexadecimais (run.rs: data_subdir("{id:08X}/storage"), saves ao lado). Sem
    /// o arquivo (vários repacks vêm sem), "00000000": o save colocado em 7952987A nunca seria visto pelo jogo.
    ///
    /// Lido exatamente como os ports leem (<see cref="ManifestTitleId"/>): se o launcher entende o arquivo de um jeito e o
    /// port de outro, o save vai para uma pasta que o jogo não abre (Discord, 16/12: "não consigo puxar o save").
    /// </summary>
    public static string TitleFolderFor(string? gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir)) return TitleId;
        string text;
        // std::fs::read_to_string(...).unwrap_or_default(): sem o arquivo, sem acesso ou fora do UTF-8, id 0
        try { text = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(Path.Combine(gameDir, "MicrosoftGame.config"))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return NoManifestFolder; }
        return ManifestTitleId(text).ToString("X8");
    }

    /// <summary>
    /// O id do jogo como os ports tiram do MicrosoftGame.config (Title::from_manifest do runtime.rs, igual no Bogdy, no
    /// larp e nos forks): o texto do primeiro elemento Game/TitleId, sem espaços, lido como hexadecimal de 32 bits
    /// (u32::from_str_radix: "+" na frente vale, "0x" não, passar de 32 bits não vale); qualquer outra coisa é 0.
    /// </summary>
    public static uint ManifestTitleId(string text)
    {
        var body = ManifestElements(text).Where(e => e.Path == "Game/TitleId").Select(e => e.Text).FirstOrDefault();
        if (body is null) return 0;
        var digits = body.StartsWith('+') ? body[1..] : body;
        if (digits.Length == 0 || !digits.All(Uri.IsHexDigit)) return 0;
        ulong n = 0;
        foreach (var c in digits)
        {
            n = n * 16 + (ulong)Convert.ToInt32(c.ToString(), 16);
            if (n > uint.MaxValue) return 0;
        }
        return (uint)n;
    }

    /// <summary>
    /// Cada elemento do XML com o caminho a partir da raiz ("Game/TitleId") e o texto até o primeiro filho, sem espaços
    /// nas pontas e com as entidades trocadas; comentários, CDATA, declarações e atributos ficam de fora. A mesma
    /// leitura simples do elements() do runtime.rs dos ports, passo a passo (não é um leitor de XML de verdade).
    /// </summary>
    internal static List<(string Path, string Text)> ManifestElements(string text)
    {
        var output = new List<(string, string)>();
        var path = new List<string>();
        var rest = text;
        int open;
        while ((open = rest.IndexOf('<', StringComparison.Ordinal)) >= 0)
        {
            rest = rest[open..];
            int end;
            if (rest.StartsWith("<!--", StringComparison.Ordinal)) end = rest.IndexOf("-->", StringComparison.Ordinal) is var e1 and >= 0 ? e1 + 3 : -1;
            else if (rest.StartsWith("<![CDATA[", StringComparison.Ordinal)) end = rest.IndexOf("]]>", StringComparison.Ordinal) is var e2 and >= 0 ? e2 + 3 : -1;
            else end = rest.IndexOf('>', StringComparison.Ordinal) is var e3 and >= 0 ? e3 + 1 : -1;
            if (end < 0) break;
            // uma tag de 1 caractere ("<>" ou "<!-->"): o Rust cairia num índice inválido; aqui só segue
            var tag = end - 1 >= 1 ? rest[1..(end - 1)] : "";
            rest = rest[end..];
            if (tag.StartsWith('!') || tag.StartsWith('?')) continue;
            if (tag.StartsWith('/'))
            {
                var name = tag[1..].Trim();
                var at = path.FindLastIndex(n => n == name);
                if (at >= 0) path.RemoveRange(at, path.Count - at);
                continue;
            }
            var closed = tag.EndsWith('/');
            var element = tag.TrimEnd('/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            path.Add(element);
            var next = rest.IndexOf('<', StringComparison.Ordinal);
            var body = (next >= 0 ? rest[..next] : rest).Trim();
            foreach (var (entity, c) in new[] { ("&lt;", "<"), ("&gt;", ">"), ("&quot;", "\""), ("&apos;", "'"), ("&amp;", "&") })
                body = body.Replace(entity, c, StringComparison.Ordinal);
            output.Add((string.Join('/', path), body));
            if (closed) path.RemoveAt(path.Count - 1);
        }
        return output;
    }

    /// <summary>Pasta padrão dos backups: Documentos\Launcher do Rafa\Backups de saves.</summary>
    public static string DefaultBackupDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Launcher do Rafa", "Backups de saves");

    /// <summary>A pasta do save dentro de uma pasta "data": a subpasta (id do jogo) com "saves", a mexida por último.</summary>
    public static string? FindIn(string? dataDir)
    {
        if (string.IsNullOrWhiteSpace(dataDir) || !Directory.Exists(dataDir)) return null;
        if (Directory.Exists(Path.Combine(dataDir, "saves"))) return dataDir;
        try
        {
            return Directory.GetDirectories(dataDir)
                .Where(d => Directory.Exists(Path.Combine(d, "saves")))
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>É uma pasta no formato do Victory (com "saves")? Então o zip leva só saves/ e storage/.</summary>
    public static bool IsVictoryLayout(string dir) => Directory.Exists(Path.Combine(dir, "saves"));

    /// <summary>Quando a pessoa salvou por último nessa pasta (o arquivo mais novo em saves\). null = sem save.</summary>
    public static DateTime? LastSaved(string? dir)
    {
        if (dir is null) return null;
        var saves = Path.Combine(dir, "saves");
        if (!Directory.Exists(saves)) return null;
        try
        {
            DateTime? newest = null;
            foreach (var f in Directory.EnumerateFiles(saves, "*", SearchOption.AllDirectories).Take(5000))
            {
                var t = File.GetLastWriteTime(f);
                if (newest is null || t > newest) newest = t;
            }
            return newest;
        }
        catch { return null; }
    }

    /// <summary>
    /// Tem save de verdade? No formato do Victory, só conta arquivo dentro de saves\ (a pasta storage\ sozinha não é save:
    /// pode ter gigas que o jogo guarda, e o backup antes de atualizar ficava zipando aquilo sem fim para quem nem tinha
    /// save). Em outra pasta, qualquer arquivo.
    /// </summary>
    public static bool HasSomething(string? dir)
    {
        if (dir is null || !Directory.Exists(dir)) return false;
        try
        {
            var where = IsVictoryLayout(dir) ? Path.Combine(dir, "saves") : dir;
            return Directory.EnumerateFiles(where, "*", SearchOption.AllDirectories).Any();
        }
        catch { return false; }
    }

    /// <summary>O jogo está aberto? Com ele aberto não se restaura (ele grava o save de novo por cima).</summary>
    public static bool GameRunning()
    {
        var ps = GameProcesses();
        foreach (var p in ps) p.Dispose();
        return ps.Length > 0;
    }

    /// <summary>
    /// Programas com o nome de um jogo que não são o jogo: a janela do sixmoon 3 (o sixmoon.exe aberto sozinho, que espera
    /// a janela fechar). Sem isso, com a janela aberta o launcher dizia "o jogo está aberto".
    /// </summary>
    private static readonly HashSet<int> NotGame = new();

    public static void MarkNotGame(int pid) { lock (NotGame) NotGame.Add(pid); }

    /// <summary>O launcher reconhece esse programa (sem o .exe) como o jogo aberto? Sem isso, a partida vira "não abriu".</summary>
    public static bool IsGameProcess(string name) => GameNames.SelectMany(ProcessNames).Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Os nomes com que um programa do jogo aparece na lista de processos. No Windows, o nome do exe sem ".exe". No Linux
    /// (Proton/Wine) o processo leva o ".exe" no nome e o kernel corta em 15 letras ("game_scarlett_m"): sem isso o
    /// launcher não via o jogo aberto (nem o backup ao fechar, nem a tela de carregando sumia).
    /// </summary>
    public static IEnumerable<string> ProcessNames(string name)
    {
        yield return name;
        if (OperatingSystem.IsWindows()) yield break;
        var exe = name + ".exe";
        yield return exe;
        if (name.Length > 15) yield return name[..15];
        if (exe.Length > 15 && name.Length != 15) yield return exe[..15];
    }

    /// <summary>Os processos com um desses nomes (com os nomes do Linux), cada um uma vez só.</summary>
    public static Process[] ProcessesNamed(string name) =>
        ProcessNames(name).Distinct(StringComparer.Ordinal)
            .SelectMany(n => { try { return Process.GetProcessesByName(n); } catch { return []; } })
            .DistinctBy(p => p.Id).ToArray();

    // um port novo com um .exe de outro nome entra aqui (e em GameSplash.GameProcesses): sem ele, o launcher não via o
    // VODKA (vodka.exe) aberto, e toda partida chegava ao painel como "O jogo não abriu", sem minutos nem FPS (10/12).
    // O Whiskey (whiskey.exe) ficou de fora na entrada dele e teve o mesmo problema (14/12): o teste confere todos os da família larp
    private static readonly string[] GameNames = ["game_scarlett_master", "victory", "jaxe", "sixmoon", "sixmoon-amd", "sixmoon-intel", "donnie", "darner", "RAZDA4A_XEN", "Foxhound", "leonida", "leonida_sm", "ScarlettPort-Runtime", "scarlett", "whiplash", "whiplash-nvidia", "MiniVI", "MiniXS", "larp", "vodka", "whiskey", "vodka-continued", "vodka-native", "tequila", "kovak", "yotikz", "palmline", "kelvaroq-engine", "clancy", "larp-coop", "donnie-alpha", "victory-amd", "revive-runtime"];

    /// <summary>Os processos do jogo e do port abertos agora (quem chama guarda e confere HasExited, que é barato).</summary>
    public static Process[] GameProcesses()
    {
        var all = GameNames.SelectMany(ProcessesNamed).DistinctBy(p => p.Id).ToArray();
        // o Darner terminando os shaders por trás, com o jogo já fechado, não é o jogo aberto
        var behind = all.Where(Darner.IsBackground).ToArray();
        if (behind.Length > 0)
        {
            all = all.Except(behind).ToArray();
            foreach (var p in behind) p.Dispose();
        }
        lock (NotGame)
        {
            if (NotGame.Count == 0) return all;
            NotGame.RemoveWhere(id => !all.Any(p => p.Id == id)); // o pid de uma janela que já fechou não vale para outro programa
            var game = all.Where(p => !NotGame.Contains(p.Id)).ToArray();
            foreach (var p in all.Except(game)) p.Dispose();
            return game;
        }
    }

    /// <summary>Faz o zip. Escreve com outro nome primeiro: nunca fica um zip pela metade.</summary>
    /// <summary>
    /// Teto de um backup. Um save do jogo tem poucos MB (o maior visto: ~3 MB). Passou disso, a pasta não é (só) de save
    /// (a pasta do port inteira, com os gigas do cache de shaders, escolhida como pasta dos saves): zipar isso levava
    /// horas e deixava um .part de 13 GB no disco.
    /// </summary>
    public const long MaxBackupBytes = 1L << 30;

    /// <summary>A pasta escolhida tem muito mais que um save: o backup não é feito.</summary>
    public sealed class TooBigException(long bytes) : IOException(Tr.F("A pasta escolhida para os saves tem mais de {0} MB: não parece ser só o save (talvez a pasta inteira do port, com o cache). Escolha a pasta do save em SAVES.", bytes / 1048576))
    {
        public long Bytes { get; } = bytes;
    }

    /// <summary>Quanto o zip levaria (o mesmo que o Create põe dentro), parando de contar ao passar do teto.</summary>
    public static long BackupSize(string source)
    {
        long total = 0;
        try
        {
            IEnumerable<string> dirs = IsVictoryLayout(source) ? PartsToBackup(source).Select(p => Path.Combine(source, p)) : [source];
            foreach (var dir in dirs)
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                    if ((total += new FileInfo(f).Length) > MaxBackupBytes) return total;
        }
        catch { /* sem acesso: o Create diz */ }
        return total;
    }

    /// <summary>
    /// Os .zip.part que ficaram de um backup interrompido (o launcher fechado no meio): ocupam espaço à toa e nunca
    /// viram backup. Apaga os que não estão sendo escritos agora (mais de 10 minutos sem mexer).
    /// </summary>
    public static void CleanLeftovers(string? backupDir)
    {
        if (string.IsNullOrWhiteSpace(backupDir) || !Directory.Exists(backupDir)) return;
        try
        {
            foreach (var part in Directory.GetFiles(backupDir, "*.zip.part"))
                if (DateTime.Now - File.GetLastWriteTime(part) > TimeSpan.FromMinutes(10))
                    try { File.Delete(part); } catch { /* preso: na próxima */ }
        }
        catch { /* sem acesso */ }
    }

    /// <summary>
    /// A pasta não pode ser a dos saves: a do jogo (tem o game_scarlett_master.exe), a de um port (tem o .exe dele) ou
    /// grande demais para ser save. Escolhida por engano em SAVES, o backup tentava zipar o jogo inteiro (209 GB).
    /// </summary>
    public static bool NotASaveFolder(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
        try
        {
            string[] exes = ["game_scarlett_master.exe", "victory.exe", "jaxe.exe", "sixmoon.exe", "sixmoon-amd.exe", "sixmoon-intel.exe", "donnie.exe", "darner.exe", "RAZDA4A_XEN.exe", "leonida.exe", "Foxhound.exe", "whiplash.exe", "whiplash-nvidia.exe", "MiniVI.exe", "MiniXS.exe", "larp.exe", "vodka.exe", "whiskey.exe", "vodka-continued.exe", "vodka-native.exe", "vodka-continued-launcher.exe", "tequila.exe", "tequila-launcher.exe", "kovak.exe", "kovak-launcher.exe", "yotikz.exe", "palmline.exe", "kelvaroq-engine.exe", "clancy.exe", "larp-coop.exe", "donnie-alpha.exe", "victory-amd.exe"];
            if (exes.Any(e => File.Exists(Path.Combine(dir, e)))) return true;
            return BackupSize(dir) > MaxBackupBytes;
        }
        catch { return false; }
    }

    /// <summary>As pastas de saves escolhidas que não são de save (veja NotASaveFolder): os ports delas.</summary>
    public static List<string> BadCustomDirs(IReadOnlyDictionary<string, string> dirs) =>
        dirs.Where(p => NotASaveFolder(p.Value)).Select(p => p.Key).ToList();

    /// <summary>
    /// IMPORTAR SAVE: de um .zip ou de uma pasta qualquer, um .zip no formato que o Restore usa (saves/ e storage/ na
    /// raiz), numa pasta temporária. Acha o save onde estiver: o zip ou a pasta podem ter a pasta "data", a do jogo
    /// (7952987A), a "saves" em si, ou vir de dentro de outras pastas. Lança InvalidDataException com a explicação
    /// quando não tem save ali.
    /// </summary>
    public static string PrepareImport(string path)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "LauncherDoRafa", $"importar-{Guid.NewGuid():N}.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(tmp)!);
        if (Directory.Exists(path))
        {
            var root = SaveRootIn(path) ?? throw new InvalidDataException(Tr.T("Não achei um save nessa pasta (uma pasta \"saves\" com arquivos dentro)."));
            if (BackupSize(root) > MaxBackupBytes) throw new TooBigException(BackupSize(root));
            using var zip = ZipFile.Open(tmp, ZipArchiveMode.Create);
            foreach (var p in PartsToBackup(root)) AddFolder(zip, Path.Combine(root, p), p);
            return tmp;
        }
        using (var src = ZipFile.OpenRead(path))
        {
            // onde está o "saves/" dentro do zip: o prefixo mais curto antes dele
            string? prefix = null;
            foreach (var e in src.Entries)
            {
                var n = e.FullName.Replace('\\', '/');
                var i = n.StartsWith("saves/", StringComparison.OrdinalIgnoreCase) ? 0 : n.IndexOf("/saves/", StringComparison.OrdinalIgnoreCase) is var j and >= 0 ? j + 1 : -1;
                if (i < 0 || e.FullName.EndsWith('/')) continue;
                var pre = n[..i];
                if (prefix is null || pre.Length < prefix.Length) prefix = pre;
            }
            if (prefix is null) throw new InvalidDataException(Tr.T("Esse .zip não tem um save (uma pasta \"saves\" com arquivos dentro)."));
            long total = 0;
            using var zip = ZipFile.Open(tmp, ZipArchiveMode.Create);
            foreach (var e in src.Entries)
            {
                var n = e.FullName.Replace('\\', '/');
                if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var rel = n[prefix.Length..];
                if (!Parts.Any(p => rel.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)) || rel.Contains("../")) continue;
                if (rel.EndsWith('/')) { zip.CreateEntry(rel); continue; }
                if ((total += e.Length) > MaxBackupBytes) throw new TooBigException(total);
                using var input = e.Open();
                using var output = zip.CreateEntry(rel, CompressionLevel.Optimal).Open();
                input.CopyTo(output);
            }
        }
        return tmp;
    }

    /// <summary>A pasta com "saves" (com arquivos) dentro de <paramref name="dir"/>, até 4 níveis abaixo, ou ela mesma.</summary>
    private static string? SaveRootIn(string dir)
    {
        static bool HasSaves(string d) =>
            Directory.Exists(Path.Combine(d, "saves")) && Directory.EnumerateFiles(Path.Combine(d, "saves"), "*", SearchOption.AllDirectories).Any();
        var full = Path.GetFullPath(dir).TrimEnd('\\', '/');
        if (Path.GetFileName(full).Equals("saves", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(full) is { } up && HasSaves(up)) return up;
        var queue = new Queue<(string Dir, int Depth)>([(full, 0)]);
        string? best = null;
        DateTime bestWhen = DateTime.MinValue;
        while (queue.Count > 0)
        {
            var (d, depth) = queue.Dequeue();
            try
            {
                if (HasSaves(d))
                {
                    var when = LastSaved(d) ?? DateTime.MinValue; // várias (um jogo por id): a mexida por último
                    if (best is null || when > bestWhen) { best = d; bestWhen = when; }
                    continue;
                }
                if (depth < 4)
                    foreach (var sub in Directory.EnumerateDirectories(d).Take(200)) queue.Enqueue((sub, depth + 1));
            }
            catch { /* pasta sem acesso */ }
        }
        return best;
    }

    public static string Create(string source, string backupDir, bool auto, string? label = null)
    {
        if (BackupSize(source) is var size && size > MaxBackupBytes) throw new TooBigException(size);
        CleanLeftovers(backupDir); // .part de um backup que foi interrompido antes
        Directory.CreateDirectory(backupDir);
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
        var name = (label ?? (auto ? AutoPrefix + "save " : "save ")) + stamp;
        var to = Path.Combine(backupDir, name + ".zip");
        for (var n = 2; File.Exists(to); n++) to = Path.Combine(backupDir, $"{name} ({n}).zip");
        var part = to + ".part";
        try
        {
            using (var zip = ZipFile.Open(part, ZipArchiveMode.Create))
            {
                if (IsVictoryLayout(source))
                {
                    foreach (var p in PartsToBackup(source)) AddFolder(zip, Path.Combine(source, p), p);
                }
                else AddFolder(zip, source, "");
            }
            File.Move(part, to);
        }
        finally { try { if (File.Exists(part)) File.Delete(part); } catch { /* ignora */ } }
        if (auto) Prune(backupDir);
        return to;
    }

    /// <summary>
    /// Confere o zip contra a pasta de onde ele saiu: cada arquivo do save tem que estar no zip, com o mesmo tamanho e o
    /// mesmo conteúdo (SHA-256). É o que garante que o backup de antes de trocar a versão do port abre de verdade.
    /// </summary>
    public static bool Verify(string zipPath, string source)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var entries = zip.Entries.Where(e => !e.FullName.EndsWith('/'))
                .ToDictionary(e => e.FullName.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
            var files = new List<(string File, string Entry)>();
            if (IsVictoryLayout(source))
            {
                foreach (var p in PartsToBackup(source))
                {
                    var dir = Path.Combine(source, p);
                    files.AddRange(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                        .Select(f => (f, p + "/" + Path.GetRelativePath(dir, f).Replace('\\', '/'))));
                }
            }
            else
                files.AddRange(Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
                    .Select(f => (f, Path.GetRelativePath(source, f).Replace('\\', '/'))));
            if (files.Count == 0 || files.Count != entries.Count) return false;
            foreach (var (file, name) in files)
            {
                if (!entries.TryGetValue(name, out var entry) || entry.Length != new FileInfo(file).Length) return false;
                using var a = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var b = entry.Open();
                if (!System.Security.Cryptography.SHA256.HashData(a).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(b)))
                    return false;
            }
            return true;
        }
        catch { return false; }
    }

    /// <summary>Até quanto a pasta storage\ entra no backup. Acima disso é o que o jogo guarda (não o save) e só deixaria o backup lento.</summary>
    private const long MaxStorageBytes = 256L * 1024 * 1024;

    /// <summary>As partes do formato do Victory que vão no zip: saves\ sempre; storage\ só se for pequena.</summary>
    private static List<string> PartsToBackup(string source)
    {
        var parts = new List<string>();
        foreach (var p in Parts)
        {
            var dir = Path.Combine(source, p);
            if (!Directory.Exists(dir)) continue;
            if (p == "storage")
            {
                long total = 0;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                        if ((total += new FileInfo(f).Length) > MaxStorageBytes) break;
                }
                catch { continue; }
                if (total > MaxStorageBytes) continue;
            }
            parts.Add(p);
        }
        return parts;
    }

    private static void AddFolder(ZipArchive zip, string dir, string prefix)
    {
        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(dir, file).Replace('\\', '/');
            var entry = prefix.Length > 0 ? prefix + "/" + rel : rel;
            // aberto para leitura compartilhada: o jogo pode estar com o arquivo aberto
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var output = zip.CreateEntry(entry, CompressionLevel.Optimal).Open();
            input.CopyTo(output);
        }
        foreach (var sub in Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories))
            if (!Directory.EnumerateFileSystemEntries(sub).Any())
            {
                var rel = Path.GetRelativePath(dir, sub).Replace('\\', '/');
                zip.CreateEntry((prefix.Length > 0 ? prefix + "/" : "") + rel + "/");
            }
    }

    /// <summary>Os backups da pasta, do mais novo para o mais velho.</summary>
    public static List<SaveBackup> List(string? backupDir)
    {
        if (string.IsNullOrWhiteSpace(backupDir) || !Directory.Exists(backupDir)) return [];
        try
        {
            return Directory.GetFiles(backupDir, "*.zip")
                .Select(f => new FileInfo(f))
                .Select(f => new SaveBackup(f.FullName, Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTime, f.Length,
                    f.Name.StartsWith(AutoPrefix, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(b => b.When)
                .ToList();
        }
        catch { return []; }
    }

    /// <summary>Automáticos: guarda só os últimos 10. Os feitos na mão nunca são apagados.</summary>
    private static void Prune(string backupDir)
    {
        foreach (var old in List(backupDir).Where(b => b.Auto).Skip(KeepAuto))
            try { File.Delete(old.Path); } catch { /* fica para a próxima */ }
    }

    /// <summary>
    /// Restaura com o jogo fechado: faz antes um backup do save atual ("antes de restaurar ..."), apaga o
    /// que o zip traz (saves/ e storage/, ou a pasta inteira) e descompacta. Devolve o backup de segurança.
    /// </summary>
    /// <param name="keepGameSettings">
    /// Save pronto (de outra pessoa): mantém o perfil de configurações do jogo de quem está restaurando (a pasta
    /// SettingsProfileSettings~ dos saves: brilho, HDR, imagem, áudio, controles). Com o de outro PC o jogo podia
    /// carregar o save com a tela preta (som rodando, imagem não). Nos backups da própria pessoa: false (volta tudo).
    /// </param>
    /// <param name="safety">false = quem chama já guardou o save atual e conferiu a cópia (a troca de jogador).</param>
    public static string? Restore(string zipPath, string source, string backupDir, bool keepGameSettings = false, bool safety = true) =>
        RestoreTo(zipPath, source, backupDir, SaveLayout.Policy.Never, keepGameSettings, safety).Safety;

    /// <summary>
    /// O <see cref="Restore"/> que, num port que guarda os saves no formato do XGameSave (<paramref name="layout"/>), põe
    /// cada save que veio no formato exato que ele lê (<see cref="SaveLayout.Normalize"/>): um save de outro port, de outra
    /// versão ou de outro PC vinha e o jogo não mostrava nada (relato #127). Layout = null: não mexeu (o port não usa o
    /// formato, o zip não é do formato do Victory, ou não deu); senão, quantos saves o port lê agora.
    /// </summary>
    public static (string? Safety, SaveLayout.Result? Layout) RestoreTo(string zipPath, string source, string backupDir, SaveLayout.Policy layout,
        bool keepGameSettings = false, bool safety = true)
    {
        if (GameRunning()) throw new InvalidOperationException("game running");
        string? safetyZip = safety && HasSomething(source) ? Create(source, backupDir, auto: false, label: "antes de restaurar ") : null;

        using var zip = ZipFile.OpenRead(zipPath);
        var root = Path.GetFullPath(source) + Path.DirectorySeparatorChar;
        // cada entrada do zip e onde ela vai (null = fica de fora): o save pode vir com saves/ na raiz (o nosso), mais
        // fundo (7952987A/saves, data/7952987A/saves, uma pasta a mais por cima) ou só com o que fica dentro de saves
        // (o save mais fundo ou só o conteúdo de saves: só para a pasta de save de um port do formato do Victory)
        var savesFolder = layout != SaveLayout.Policy.Never
            && (IsVictoryLayout(source) || Path.GetFileName(Path.GetFullPath(source).TrimEnd('\\', '/')) is { Length: 8 } id && id.All(Uri.IsHexDigit));
        var (victory, entries) = ZipLayout(zip.Entries, deep: savesFolder);
        // confere tudo antes de apagar qualquer coisa
        foreach (var (_, n) in entries)
        {
            if (n is null) continue;
            var full = Path.GetFullPath(Path.Combine(source, n));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(n);
        }
        var names = entries.Select(e => e.To).OfType<string>().ToList();
        Directory.CreateDirectory(source);
        var savesDir = Path.Combine(source, "saves");
        // a pasta de configuração que o port já usa (antes de apagar) e se ele usa mesmo o formato
        var normalize = victory && (layout == SaveLayout.Policy.Always || layout == SaveLayout.Policy.IfAlreadyUsed && SaveLayout.UsesLayout(savesDir));
        var config = normalize ? SaveLayout.ConfigFolderOf(savesDir) : null;
        // guarda o perfil de configurações do jogo da pessoa antes de trocar os saves (volta depois, mesmo se o zip trouxer um)
        var kept = new List<(string Rel, string Temp)>();
        if (victory && keepGameSettings && Directory.Exists(savesDir))
        {
            // no formato do XGameSave, o save do perfil em qualquer pasta ou formato (o antigo não tem o "~")
            var mine = normalize
                ? SaveLayout.Scan(savesDir).Where(c => c.Name.StartsWith(SettingsProfile, StringComparison.Ordinal)).Select(c => c.Dir)
                : Directory.GetDirectories(savesDir, SettingsProfile + "~*", SearchOption.AllDirectories);
            foreach (var d in mine)
            {
                var temp = Path.Combine(Path.GetTempPath(), $"rafa_settings_{Guid.NewGuid():N}");
                CopyDir(d, temp);
                kept.Add((Path.GetRelativePath(source, d), temp));
            }
        }
        if (victory)
        {
            foreach (var p in Parts)
                if (names.Any(n => n.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)) && Directory.Exists(Path.Combine(source, p)))
                    Directory.Delete(Path.Combine(source, p), recursive: true);
        }
        else
        {
            foreach (var f in Directory.GetFiles(source)) File.Delete(f);
            foreach (var d in Directory.GetDirectories(source)) Directory.Delete(d, recursive: true);
        }
        foreach (var (e, to) in entries)
        {
            if (to is null) continue;
            var full = Path.GetFullPath(Path.Combine(source, to));
            if (to.EndsWith('/') || to.Length == 0) { Directory.CreateDirectory(full); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            e.ExtractToFile(full, overwrite: true);
        }
        // o perfil de configurações que veio no zip sai (em qualquer formato ou pasta): o da pessoa volta no lugar dele
        if (normalize && kept.Count > 0)
            foreach (var c in SaveLayout.Scan(savesDir).Where(c => c.Name.StartsWith(SettingsProfile, StringComparison.Ordinal)))
                if (Directory.Exists(c.Dir)) Directory.Delete(c.Dir, recursive: true);
        foreach (var (rel, temp) in kept)
        {
            // sempre o da pessoa: um zip de outra pessoa que traga o perfil dela não passa por cima
            var back = Path.Combine(source, rel);
            if (Directory.Exists(back)) Directory.Delete(back, recursive: true);
            CopyDir(temp, back);
            try { Directory.Delete(temp, recursive: true); } catch { /* temporário */ }
        }
        SaveLayout.Result? result = null;
        if (normalize)
        {
            // não dando (disco cheio, arquivo preso), fica o que veio do zip, como antes; quem chama confere o que o port lê
            try { result = SaveLayout.Normalize(savesDir, config); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine("save layout: " + ex.Message);
                result = SaveLayout.Summary(savesDir, config ?? SaveLayout.DefaultConfig);
            }
        }
        return (safetyZip, result);
    }

    /// <summary>
    /// Onde cada entrada do zip vai na pasta do save. Formato do Victory (true): o zip tem uma pasta "saves" em algum
    /// lugar; vale a mais rasa (no empate, a com o save mais novo), e só o saves/ e o storage/ dela entram, sem o que vem
    /// antes (um backup do programa de saves do Sherex, a pasta "data" inteira zipada, uma pasta a mais por cima). Sem
    /// pasta "saves", mas com saves dentro (o zip do conteúdo da pasta saves: 0009000000000001/..., SARC0001~...): tudo
    /// vai para saves/. Senão (false): o zip inteiro, como está (a pasta escolhida à mão de um port de outro formato).
    /// </summary>
    /// <param name="deep">false: só o saves/ na raiz conta (o de antes; para pastas de port de outro formato).</param>
    public static (bool Victory, List<(ZipArchiveEntry Entry, string? To)> Entries) ZipLayout(IEnumerable<ZipArchiveEntry> zipEntries, bool deep = true)
    {
        var all = zipEntries.Select(e => (Entry: e, Name: e.FullName.Replace('\\', '/').TrimStart('/'))).ToList();
        // o começo de cada "saves/" que aparece (como pasta: no começo ou depois de uma /)
        static string? PrefixOf(string name)
        {
            for (var at = 0; at <= name.Length - 6; at++)
                if ((at == 0 || name[at - 1] == '/') && string.Compare(name, at, "saves/", 0, 6, StringComparison.OrdinalIgnoreCase) == 0)
                    return name[..at];
            return null;
        }
        var prefix = all.Select(a => PrefixOf(a.Name)).OfType<string>()
            .GroupBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Prefix: g.First(), Depth: g.Key.Count(ch => ch == '/'),
                Newest: all.Where(a => a.Name.StartsWith(g.Key + "saves/", StringComparison.OrdinalIgnoreCase)).Select(a => a.Entry.LastWriteTime).DefaultIfEmpty().Max()))
            .Where(p => deep || p.Prefix.Length == 0)
            .OrderBy(p => p.Depth).ThenByDescending(p => p.Newest).Select(p => p.Prefix).FirstOrDefault();
        if (prefix is not null)
            // a parte sempre com o nome de sempre ("Saves/" de um zip feito à mão vira "saves/")
            return (true, all.Select(a => (a.Entry, Parts.FirstOrDefault(p => a.Name.StartsWith(prefix + p + "/", StringComparison.OrdinalIgnoreCase)) is { } part
                ? part + a.Name[(prefix.Length + part.Length)..] : (string?)null)).ToList());
        // sem pasta "saves": é o conteúdo dela? (uma versão v<N> com manifest, ou o formato antigo com .display). Pela
        // profundidade do save, o que falta na frente: o usuário e a configuração, ou só o usuário, ou nada
        int? Levels(string name)
        {
            var parts = name.Split('/');
            if (parts.Length >= 3 && parts[^1] == SaveLayout.ManifestFile && SaveLayout.VersionNumber(parts[^2]) is not null) return parts.Length - 3;
            if (parts.Length >= 2 && parts[^1] == ".display") return parts.Length - 2;
            return null;
        }
        if (deep && all.Select(a => Levels(a.Name)).OfType<int>().DefaultIfEmpty(-1).Min() is var depth and >= 0)
        {
            var front = "saves/" + (depth switch { 0 => SaveLayout.User + "/" + SaveLayout.DefaultConfig + "/", 1 => SaveLayout.User + "/", _ => "" });
            return (true, all.Select(a => (a.Entry, (string?)(front + a.Name))).ToList());
        }
        return (false, all.Select(a => (a.Entry, (string?)a.Name)).ToList());
    }

    /// <summary>O save em que o jogo guarda as configurações dele (brilho, HDR, áudio, controles).</summary>
    private const string SettingsProfile = "SettingsProfileSettings";

    /// <summary>
    /// Começar do zero (jogador novo): tira os saves e deixa o perfil de configurações do jogo (brilho, áudio,
    /// controles). No formato do Victory só a pasta saves\ é mexida. Quem chama guarda o save antes.
    /// </summary>
    /// <summary>A pasta de um espaço do jogo ("SARC0001~&lt;hash&gt;") dentro de saves\; null se não achar.</summary>
    public static string? SlotDir(string? source, string slot)
    {
        if (string.IsNullOrWhiteSpace(source) || !System.Text.RegularExpressions.Regex.IsMatch(slot, @"^SARC\d{1,6}$")) return null;
        var saves = Path.Combine(source, "saves");
        if (!Directory.Exists(saves)) return null;
        try { return Directory.EnumerateDirectories(saves, slot + "~*", SearchOption.AllDirectories).FirstOrDefault(); }
        catch { return null; }
    }

    /// <summary>
    /// Apaga um espaço do save (o cartão da tela SAVES), com um backup de tudo antes ("antes de apagar ..."). Devolve o
    /// zip do backup. Com o jogo aberto, não deixa.
    /// </summary>
    public static string DeleteSlot(string source, string backupDir, string slot)
    {
        if (GameRunning()) throw new InvalidOperationException("game running");
        var dir = SlotDir(source, slot) ?? throw new DirectoryNotFoundException(slot);
        var zip = Create(source, backupDir, auto: false, label: "antes de apagar " + slot + " ");
        Directory.Delete(dir, recursive: true);
        return zip;
    }

    public static void Clear(string source)
    {
        if (GameRunning()) throw new InvalidOperationException("game running");
        if (!Directory.Exists(source)) return;
        if (!IsVictoryLayout(source))
        {
            foreach (var f in Directory.GetFiles(source)) File.Delete(f);
            foreach (var d in Directory.GetDirectories(source)) Directory.Delete(d, recursive: true);
            return;
        }
        var saves = Path.Combine(source, "saves");
        var kept = new List<(string Rel, string Temp)>();
        foreach (var d in Directory.GetDirectories(saves, "SettingsProfileSettings~*", SearchOption.AllDirectories))
        {
            var temp = Path.Combine(Path.GetTempPath(), $"rafa_settings_{Guid.NewGuid():N}");
            CopyDir(d, temp);
            kept.Add((Path.GetRelativePath(source, d), temp));
        }
        Directory.Delete(saves, recursive: true);
        Directory.CreateDirectory(saves);
        foreach (var (rel, temp) in kept)
        {
            CopyDir(temp, Path.Combine(source, rel));
            try { Directory.Delete(temp, recursive: true); } catch { /* temporário */ }
        }
    }

    private static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, d)));
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(f, Path.Combine(to, Path.GetRelativePath(from, f)), overwrite: true);
    }
}
