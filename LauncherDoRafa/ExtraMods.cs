using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// Mods de outros autores, instalados com um clique (a página MODS), no larp (todos) e no Darner.
///
/// O launcher não guarda nem redistribui nenhum: baixa a versão mais nova do GitHub do próprio autor, confere o SHA-256 que
/// o GitHub publica e põe os arquivos onde as instruções do autor mandam. Tudo que escreve fica anotado em ldr-mods.json; o
/// que já estava no lugar é guardado e volta ao remover.
///
/// Estes mods são DLLs que o port carrega sozinho ao abrir: com um instalado, ele liga em qualquer JOGAR (o LDR Menu é
/// outra coisa: só liga com a chavinha do mod menu, pelo carregador d3dcompiler_47.dll, que aqui ninguém toca).
///
/// Onde fica cada coisa:
///   larp    Bin  = a pasta do larp.exe      Mods = a pasta "mods" ao lado da "bin"    ldr-mods.json ao lado da "bin"
///   Darner  Bin  = a pasta do darner.exe    Mods = &lt;DARNER_HOME&gt;\mods                 ldr-mods.json em &lt;DARNER_HOME&gt;
/// </summary>
public static class ExtraMods
{
    public const string RecordFile = "ldr-mods.json";
    private const string BackupSuffix = ".antes-do-mod";

    public enum Place { Bin, Mods }

    /// <summary>Um passo da instalação: um arquivo do zip, ou uma pasta (terminada em "/"), e para onde vai.</summary>
    public sealed record Step(string From, Place To, string Into = "");

    /// <summary>Como instalar num tipo de port: qual arquivo da release, os passos, os arquivos sem os quais não funciona e as teclas.</summary>
    public sealed record Recipe(string Asset, Step[] Steps, (Place Place, string Path)[] Needs, string Keys);

    /// <summary>Um mod da lista. Summary, Warning e Keys são textos do Tr.</summary>
    public sealed record Mod(string Id, string Name, string Author, string Owner, string Repo, string TagPrefix, string Summary, string Warning,
                             Recipe Larp, Recipe Darner, string[] Conflicts)
    {
        public string Page => $"https://github.com/{Owner}/{Repo}";
        public Recipe For(string port) => port == LauncherDoRafa.Darner.Key ? Darner : Larp;
    }

    private static readonly Step[] ViseSteps =
    [
        // o plugins/vise-mnk.asi (teclado e mouse) fica de fora: o larp e o Darner já têm o deles. O hello.asi é só um exemplo.
        new("*/xinput1_4.dll", Place.Bin), new("*/vise_core.dll", Place.Bin), new("*/vise.ini", Place.Bin),
        new("*/profiles/", Place.Bin, "profiles"),
        new("*/plugins/vise-menu.asi", Place.Bin, "plugins"), new("*/plugins/vise-luau.asi", Place.Bin, "plugins"), new("*/plugins/vise-vfs.asi", Place.Bin, "plugins"),
        new("*/scripts/", Place.Bin, "scripts"),
    ];
    private static readonly Recipe Vise = new(@"^VISE-Runner-Bundle-.+-windows-x64\.zip$", ViseSteps,
        [(Place.Bin, "xinput1_4.dll"), (Place.Bin, "vise_core.dll"), (Place.Bin, "plugins/vise-menu.asi")],
        "No jogo: F4 ou Insert (controle: RB + seta esquerda).");

    // Só o dxgi.dll e a pasta dele, como no INSTALL.md do autor: o larp e o Darner carregam o dxgi.dll da própria pasta. A licença
    // deixa usar as releases oficiais, e não redistribuir: por isso nunca vai para as nossas releases.
    private static readonly Recipe Menyoo = new(@"^Menyoo-DX12-.+-Windows-x64\.zip$", [new("*/dxgi.dll", Place.Bin), new("*/menyooStuff/", Place.Bin, "menyooStuff")],
        [(Place.Bin, "dxgi.dll"), (Place.Bin, "menyooStuff/menyooConfig.ini")],
        "No jogo: F7 (controle: RB + seta para baixo). O co-op fica em Online.");

    public static readonly Mod[] All =
    [
        new("kerosene", "Kerosene", "ACDevkit", "ACDevkit", "Kerosene", "v",
            "Mod menu do modo história: carros, pedestres, armas, teleportes, clima e hora, noclip, câmera livre e primeira pessoa.", "",
            new(@"^Kerosene-.+-larp\.zip$", [new("bin/xinput1_4.dll", Place.Bin), new("mods/", Place.Mods)],
                [(Place.Bin, "xinput1_4.dll"), (Place.Mods, "ViceHook.dll"), (Place.Mods, "Kerosene.asi")],
                "No jogo: F5 (controle: RB + seta esquerda)."),
            new(@"^Kerosene-.+-victory-darner\.zip$", [new("mods/", Place.Mods)],
                [(Place.Mods, "ViceHook.dll"), (Place.Mods, "Kerosene.asi")],
                "No jogo: F6 (controle: RB + seta esquerda)."),
            ["vise"]),
        new("protagonist-swap", "Protagonist Swap", "Sweet Victory", "Sweet-Victory", "protagonist-swap-mod", "alpha-",
            "Jogue a história com outro personagem no lugar da Lucia ou do Jason, com o rosto, o corpo e as roupas dele.",
            "O save fica com as roupas do personagem escolhido. Antes de remover: no menu dele, ponha Mod em OFF, salve, carregue esse save, jogue um pouco com a Lucia e com o Jason e salve de novo.",
            new(@"^ProtagonistSwapMod-.+\.zip$", [new("for-CNF/winmm.dll", Place.Bin)], [(Place.Bin, "winmm.dll")],
                "No jogo: F5 (controle: RB + seta direita)."),
            new(@"^ProtagonistSwapMod-.+\.zip$", [new("for-Darner/protagonist-swap.dll", Place.Mods)], [(Place.Mods, "protagonist-swap.dll")],
                "No jogo: F5 (controle: RB + seta direita)."),
            []),
        new("vise", "VISE", "Letilav", "letilav0", "VISE", "v",
            "Mod menu e carregador de scripts: carros, objetos, roupas, trocar de personagem, armas diferentes, teleportes e câmera livre.", "",
            Vise, Vise, ["kerosene"]),
        new("menyoo", "Menyoo DX12", "joeplenty", "joeplenty", "menyoo-dx12", "v",
            "Mod menu com co-op próprio, o plano B se o Co-op do launcher falhar com vocês. Também tem carros, dinheiro, primeira pessoa e editor de objetos.",
            "Código fechado, do autor: se algo falhar nele, fale com ele na página do mod. Jogue com o MOD MENU do launcher desligado. No co-op, todos precisam do Menyoo, na mesma versão.",
            Menyoo, Menyoo, []),
    ];

    public static readonly string[] Ports = [Larp.Key, Larp.AmdKey, Larp.IceKey, Larp.DilihKey, Darner.Key];
    public static bool Supported(string port) => Ports.Contains(port);

    // ------------------------------------------------------------------ as pastas

    /// <summary>As pastas de um port instalado (veja acima).</summary>
    public sealed record Folders(string Bin, string Mods, string Root)
    {
        public string Of(Place p) => p == Place.Bin ? Bin : Mods;
        public string Record => Path.Combine(Root, RecordFile);
    }

    /// <summary>null = o port não está instalado (ou é de um formato em que os mods não entram).</summary>
    public static Folders? FoldersOf(string port, string game)
    {
        if (!Supported(port) || ModMenu.PortDir(port, game) is not { } bin) return null;
        if (port == Darner.Key)
            return File.Exists(Path.Combine(bin, Darner.ExeName)) ? new Folders(bin, Path.Combine(Darner.Home, "mods"), Darner.Home) : null;
        // o carregador do Kerosene procura a "mods" ao lado da "bin"
        if (!File.Exists(Path.Combine(bin, Larp.ExeName)) || !Path.GetFileName(bin).Equals("bin", StringComparison.OrdinalIgnoreCase)) return null;
        var root = Path.GetDirectoryName(bin)!;
        return new Folders(bin, Path.Combine(root, "mods"), root);
    }

    // ------------------------------------------------------------------ o que está instalado

    public sealed class FileRecord
    {
        public Place Place { get; set; }
        public string Path { get; set; } = "";
        public string Sha256 { get; set; } = "";
        /// <summary>Já tinha um arquivo com este nome: está ao lado, com o BackupSuffix, e volta ao remover.</summary>
        public bool Replaced { get; set; }
    }

    public sealed class ModRecord
    {
        public string Version { get; set; } = "";
        public List<FileRecord> Files { get; set; } = [];
    }

    public static Dictionary<string, ModRecord> Installed(Folders f)
    {
        try
        {
            return File.Exists(f.Record) ? JsonSerializer.Deserialize<Dictionary<string, ModRecord>>(File.ReadAllText(f.Record)) ?? [] : [];
        }
        catch (JsonException) { return []; }
    }

    private static void Save(Folders f, Dictionary<string, ModRecord> all)
    {
        if (all.Count == 0) { File.Delete(f.Record); return; }
        Directory.CreateDirectory(f.Root);
        File.WriteAllText(f.Record + ".tmp", JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(f.Record + ".tmp", f.Record, overwrite: true);
    }

    /// <summary>Os arquivos principais estão no lugar? Um antivírus pode ter tirado, ou o port foi reinstalado.</summary>
    public static bool Complete(Mod mod, string port, Folders f) =>
        mod.For(port).Needs.All(n => File.Exists(Path.Combine(f.Of(n.Place), n.Path)));

    /// <summary>Os mods que ligam com este port agora (para dizer, quando o jogo cai, que pode ser um deles).</summary>
    public static List<Mod> Active(string port, string? game)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(game) || FoldersOf(port, game) is not { } f) return [];
            var have = Installed(f);
            return All.Where(m => have.ContainsKey(m.Id) && Complete(m, port, f)).ToList();
        }
        catch { return []; }
    }

    // ------------------------------------------------------------------ baixar e instalar

    /// <summary>A versão mais nova do mod para este port, pela página do GitHub (sem gastar a cota da API). null = sem internet, ou a release veio sem o arquivo.</summary>
    public static async Task<(string Tag, ReleaseAsset Asset)?> LatestAsync(Mod mod, string port, CancellationToken ct)
    {
        if (await GitHub.LatestFromPagesAsync(mod.Owner, mod.Repo, mod.TagPrefix, ct) is not { } rel) return null;
        var asset = rel.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, mod.For(port).Asset, RegexOptions.IgnoreCase));
        return asset is null ? null : (rel.Tag, asset);
    }

    public static async Task<string> DownloadAndInstallAsync(Mod mod, string port, Folders f, IProgress<(long done, long total)>? progress, CancellationToken ct)
    {
        var (tag, asset) = await LatestAsync(mod, port, ct) ?? throw new IOException(Tr.F("Não deu para achar o {0} no GitHub do autor. Confira a internet e tente de novo.", mod.Name));
        // sem o SHA-256 do GitHub não há como saber se o arquivo chegou como o autor publicou
        if (asset.Sha256 is not { Length: 64 }) throw new IOException(Tr.F("O GitHub não informou a assinatura (SHA-256) do {0}: não instalei. Tente mais tarde.", mod.Name));
        Directory.CreateDirectory(GitHub.PartialDir);
        var zip = Path.Combine(GitHub.PartialDir, asset.Name);
        try
        {
            await GitHub.DownloadAsync(asset, zip, progress, ct);
            await Task.Run(() => Install(mod, port, f, zip, tag), ct);
            return tag;
        }
        finally { try { File.Delete(zip); } catch { /* fica para a limpeza */ } }
    }

    /// <summary>
    /// Instala (ou atualiza) a partir do zip. Primeiro extrai tudo numa pasta ao lado e confere; só então troca os arquivos.
    /// Se algo falhar no meio da troca, tira o que pôs e devolve o que havia: nunca fica um mod pela metade.
    /// </summary>
    public static void Install(Mod mod, string port, Folders f, string zipPath, string version)
    {
        var recipe = mod.For(port);
        var all = Installed(f);
        foreach (var other in All.Where(m => mod.Conflicts.Contains(m.Id) && all.ContainsKey(m.Id)))
            throw new InvalidOperationException(Tr.F("O {0} e o {1} não funcionam juntos. Remova o {1} antes.", mod.Name, other.Name));

        Directory.CreateDirectory(f.Root);
        var staging = Path.Combine(f.Root, ".ldr-mods-" + Guid.NewGuid().ToString("N"));
        try
        {
            var plan = new List<(Place Place, string Path, string Temp)>();
            using (var zip = ZipFile.OpenRead(zipPath))
                foreach (var (place, path, entry) in Plan(zip, recipe.Steps))
                {
                    var temp = Path.Combine(staging, plan.Count.ToString());
                    Directory.CreateDirectory(staging);
                    entry.ExtractToFile(temp);
                    plan.Add((place, path, temp));
                }
            foreach (var need in recipe.Needs)
                if (!plan.Any(p => p.Place == need.Place && p.Path.Equals(need.Path, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException(Tr.F("O pacote do {0} mudou de formato (faltou {1}): não instalei nada.", mod.Name, need.Path));

            if (all.ContainsKey(mod.Id)) Remove(mod, f); // atualização: sai a versão velha (as configurações mexidas ficam)
            all = Installed(f);
            var record = new ModRecord { Version = version };
            all[mod.Id] = record;
            try
            {
                foreach (var (place, path, temp) in plan)
                {
                    var dest = Path.Combine(f.Of(place), path);
                    var sha = Sha(temp);
                    var replaced = false;
                    if (File.Exists(dest))
                    {
                        if (IsConfig(path)) continue; // a configuração da pessoa fica
                        // um arquivo de outro mod desta lista: só um pode ter esse nome
                        if (all.Any(m => m.Key != mod.Id && m.Value.Files.Any(x => x.Place == place && x.Path.Equals(path, StringComparison.OrdinalIgnoreCase))))
                            throw new InvalidOperationException(Tr.F("Outro mod instalado já usa o arquivo {0}. Remova ele antes.", path));
                        if (Sha(dest) != sha)
                        {
                            if (File.Exists(dest + BackupSuffix)) File.Delete(dest);
                            else File.Move(dest, dest + BackupSuffix);
                        }
                        replaced = File.Exists(dest + BackupSuffix);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    // anota antes de escrever: se falhar no meio, o Remove sabe desfazer
                    record.Files.Add(new FileRecord { Place = place, Path = path, Sha256 = sha, Replaced = replaced });
                    Save(f, all);
                    File.Move(temp, dest, overwrite: true);
                }
                if (!Complete(mod, port, f))
                    throw new IOException(Tr.F("Os arquivos do {0} sumiram logo depois de instalar: o antivírus deve ter tirado. O mod não foi instalado.", mod.Name));
            }
            catch
            {
                Remove(mod, f);
                throw;
            }
        }
        finally { try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { /* só temporários */ } }
    }

    /// <summary>Tira os arquivos do mod e devolve os que ele tinha trocado. O que o mod criou jogando (as configurações dele) fica.</summary>
    public static void Remove(Mod mod, Folders f)
    {
        var all = Installed(f);
        if (!all.TryGetValue(mod.Id, out var record)) return;
        var roots = new[] { f.Bin, f.Mods, f.Root }.Select(d => Path.GetFullPath(d).TrimEnd('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // da frente para trás, gravando a cada um: se um arquivo estiver preso, o que falta continua anotado
        foreach (var file in record.Files.ToList())
        {
            var dest = Inside(f.Of(file.Place), file.Path);
            if (dest is not null)
            {
                var exists = File.Exists(dest);
                var changed = exists && IsConfig(file.Path) && Sha(dest) != file.Sha256;
                if (exists && !changed) File.Delete(dest);
                if (file.Replaced && File.Exists(dest + BackupSuffix) && !File.Exists(dest)) File.Move(dest + BackupSuffix, dest);
                // as pastas que ficaram vazias, sem passar das do port
                for (var d = Path.GetDirectoryName(dest); d is not null && !roots.Contains(d.TrimEnd('\\', '/')) && Directory.Exists(d)
                     && !Directory.EnumerateFileSystemEntries(d).Any(); d = Path.GetDirectoryName(d)) Directory.Delete(d);
            }
            record.Files.Remove(file);
            Save(f, all);
        }
        all.Remove(mod.Id);
        Save(f, all);
    }

    /// <summary>Um arquivo de configuração, que a pessoa pode ter mexido.</summary>
    private static bool IsConfig(string path) => path.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);

    /// <summary>O caminho dentro da pasta; null se sair dela.</summary>
    private static string? Inside(string dir, string path)
    {
        var root = Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, path));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    /// <summary>Os arquivos do zip que cada passo leva, e para onde. "*/" no começo é a pasta de fora do zip, com qualquer nome.</summary>
    private static IEnumerable<(Place Place, string Path, ZipArchiveEntry Entry)> Plan(ZipArchive zip, Step[] steps)
    {
        foreach (var step in steps)
            foreach (var e in zip.Entries)
            {
                if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) continue;
                var name = e.FullName.Replace('\\', '/'); // o zip do Protagonist Swap vem com barras do Windows
                var from = step.From;
                if (from.StartsWith("*/", StringComparison.Ordinal))
                {
                    var slash = name.IndexOf('/');
                    if (slash < 0) continue;
                    name = name[(slash + 1)..];
                    from = from[2..];
                }
                string rel;
                if (from.EndsWith('/'))
                {
                    if (!name.StartsWith(from, StringComparison.OrdinalIgnoreCase)) continue;
                    rel = name[from.Length..];
                }
                else
                {
                    if (!name.Equals(from, StringComparison.OrdinalIgnoreCase)) continue;
                    rel = name[(name.LastIndexOf('/') + 1)..];
                }
                if (rel.Split('/').Any(p => p is "" or "." or "..") || rel.Contains(':')) throw new InvalidDataException(e.FullName);
                yield return (step.To, step.Into.Length > 0 ? step.Into + "/" + rel : rel, e);
            }
    }

    private static string Sha(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }
}
