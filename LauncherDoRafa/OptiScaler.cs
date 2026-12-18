using System.Text.Json;
using SharpCompress.Archives;

namespace LauncherDoRafa;

/// <summary>
/// O OptiScaler (github.com/optiscaler/OptiScaler, GPL-3.0) num port: FSR 4, XeSS e a geração de quadros dele em
/// qualquer placa. O pacote da release oficial (um .7z) vai para a pasta do executável do port, com o OptiScaler.dll
/// como dxgi.dll (o vodka.exe e o clancy.exe carregam o dxgi.dll da pasta deles). Baixado na hora do site oficial:
/// nada dele vai no launcher.
/// O que foi posto fica num manifesto fora da pasta do port: REMOVER apaga só isso (e o log dele), e um arquivo do
/// port com o mesmo nome nunca é sobrescrito. O OptiScaler.ini que já existe fica (as escolhas do jogador).
/// Só nos ports em que se sabe que funciona (VODKA e Clancy). Ideia do Ignite.
/// </summary>
public static class OptiScaler
{
    public const string Repo = "optiscaler/OptiScaler";
    public const string Proxy = "dxgi.dll", Ini = "OptiScaler.ini", Log = "OptiScaler.log", LicensesDir = "OptiScaler-licenses";

    /// <summary>Os ports em que o OptiScaler foi visto funcionando.</summary>
    public static bool Supports(string port) => port is Larp.VodkaKey or Larp.ClancyKey;

    public sealed class Manifest
    {
        public string Tag { get; set; } = "";
        /// <summary>Os arquivos postos, relativos à pasta do executável, com "/".</summary>
        public List<string> Files { get; set; } = [];
    }

    public static string ManifestPath(string port) => Path.Combine(Settings.Dir, $"optiscaler-{port}.json");

    public static Manifest? ReadManifest(string port)
    {
        try { return File.Exists(ManifestPath(port)) ? JsonSerializer.Deserialize<Manifest>(File.ReadAllText(ManifestPath(port))) : null; }
        catch { return null; }
    }

    /// <summary>Está instalado (pelo launcher) e o dxgi.dll ainda está lá? Uma atualização do port pode ter apagado.</summary>
    public static bool Installed(string port, string? exeDir) =>
        exeDir is not null && ReadManifest(port) is { } m && m.Files.Contains(Proxy) && File.Exists(Path.Combine(exeDir, Proxy));

    /// <summary>O asset da release: o pacote (Optiscaler_0.9.x.7z, ou um .zip).</summary>
    public static bool IsPackage(string name) =>
        name.StartsWith("optiscaler", StringComparison.OrdinalIgnoreCase) && (name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));

    /// <summary>Para onde vai um arquivo do pacote (relativo, com "/"); null = fica de fora (os scripts, o leia-me).</summary>
    public static string? Dest(string rel)
    {
        var parts = rel.Replace('\\', '/').Split('/');
        if (parts.Any(p => p is "" or "." or "..")) return null;
        var name = parts[^1];
        if (parts.Length == 1)
        {
            if (name.StartsWith("setup_", StringComparison.OrdinalIgnoreCase) && (name.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))) return null;
            if (name.Contains("readme", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) return null;
            if (name.Equals("OptiScaler.dll", StringComparison.OrdinalIgnoreCase)) return Proxy;
            return name;
        }
        if (parts[0].Equals("licenses", StringComparison.OrdinalIgnoreCase)) return string.Join('/', new[] { LicensesDir }.Concat(parts[1..]));
        return string.Join('/', parts);
    }

    /// <summary>O que copiar (do pacote → para a pasta). null = não é o pacote do OptiScaler (sem o OptiScaler.dll na raiz).</summary>
    public static List<(string Src, string Dest)>? Plan(IEnumerable<string> files)
    {
        var list = files.Select(f => f.Replace('\\', '/')).ToList();
        if (!list.Any(f => f.Equals("OptiScaler.dll", StringComparison.OrdinalIgnoreCase))) return null;
        return list.Select(f => (Src: f, Dest: Dest(f))).Where(x => x.Dest is not null).Select(x => (x.Src, x.Dest!)).ToList();
    }

    /// <summary>Os arquivos do port que seriam sobrescritos (fora o .ini e o que o launcher mesmo pôs antes).</summary>
    public static List<string> Conflicts(List<(string Src, string Dest)> plan, Func<string, bool> exists, IEnumerable<string> owned)
    {
        var mine = owned.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return plan.Where(p => !p.Dest.Equals(Ini, StringComparison.OrdinalIgnoreCase) && !mine.Contains(p.Dest) && exists(p.Dest)).Select(p => p.Dest).ToList();
    }

    /// <summary>
    /// Põe o pacote (já baixado) na pasta do executável. Devolve os arquivos do port que impediram (nada mudou), ou
    /// vazio = instalado. Apaga o que a versão anterior pôs e esta não traz.
    /// </summary>
    public static List<string> Install(string port, string package, string tag, string exeDir)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "LauncherDoRafa", "optiscaler-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var archive = ArchiveFactory.OpenArchive(package))
                foreach (var e in archive.Entries.Where(e => !e.IsDirectory && e.Key is { Length: > 0 }))
                {
                    var rel = e.Key!.Replace('\\', '/').TrimStart('/');
                    if (rel.Split('/').Any(p => p is ".." or "")) continue;
                    var dest = Path.Combine(tmp, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    using var from = e.OpenEntryStream();
                    using var to = File.Create(dest);
                    from.CopyTo(to);
                }
            var files = Directory.Exists(tmp) ? Directory.EnumerateFiles(tmp, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(tmp, f).Replace('\\', '/')).ToList() : [];
            // o pacote pode vir dentro de uma pasta só
            var root = tmp;
            if (Plan(files) is null && Directory.GetDirectories(tmp) is [var only] && Directory.GetFiles(tmp).Length == 0)
            {
                root = only;
                files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')).ToList();
            }
            var plan = Plan(files) ?? throw new InvalidDataException("o pacote não tem o OptiScaler.dll");
            var owned = ReadManifest(port)?.Files ?? [];
            var conflicts = Conflicts(plan, d => File.Exists(Path.Combine(exeDir, d)), owned);
            if (conflicts.Count > 0) return conflicts;
            var files2 = new List<string>();
            foreach (var (src, dest) in plan)
            {
                var to = Path.GetFullPath(Path.Combine(exeDir, dest));
                if (!to.StartsWith(Path.GetFullPath(exeDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                if (dest.Equals(Ini, StringComparison.OrdinalIgnoreCase) && File.Exists(to))
                {
                    // as escolhas do jogador ficam; o .ini só sai no REMOVER se foi o launcher que pôs
                    if (owned.Contains(dest, StringComparer.OrdinalIgnoreCase)) files2.Add(dest);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(Path.Combine(root, src), to, overwrite: true);
                files2.Add(dest);
            }
            var now = files2.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var old in owned.Where(o => !now.Contains(o))) TryDelete(Path.Combine(exeDir, old));
            Directory.CreateDirectory(Settings.Dir);
            File.WriteAllText(ManifestPath(port), JsonSerializer.Serialize(new Manifest { Tag = tag, Files = files2 }));
            return [];
        }
        finally { try { Directory.Delete(tmp, true); } catch { /* fica no Temp */ } }
    }

    /// <summary>Tira só o que o launcher pôs (e o log), e as pastas que ficaram vazias. O manifesto sai junto.</summary>
    public static void Remove(string port, string exeDir)
    {
        if (ReadManifest(port) is not { } m) return;
        foreach (var f in m.Files.Append(Log)) TryDelete(Path.Combine(exeDir, f));
        foreach (var dir in m.Files.Select(f => Path.GetDirectoryName(f.Replace('/', Path.DirectorySeparatorChar))).Where(d => !string.IsNullOrEmpty(d)).Distinct()
                     .OrderByDescending(d => d!.Length))
            try { var full = Path.Combine(exeDir, dir!); if (Directory.Exists(full) && !Directory.EnumerateFileSystemEntries(full).Any()) Directory.Delete(full); } catch { /* fica */ }
        TryDelete(ManifestPath(port));
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* aberto: fica */ }
    }
}

/// <summary>
/// Geração de quadros por fora do port, pela placa: o Smooth Motion do app da NVIDIA (RTX 40 e 50), o AFMF da AMD
/// (Alt+R) e o Lossless Scaling (Steam), se estiver instalado. Só dicas: o launcher não liga nada disso.
/// </summary>
public static class FrameGenTips
{
    public const int LosslessAppId = 993090;

    public static string? For(string gpu)
    {
        if (FrameGenCard.RtxSeries(gpu) >= 40)
            return "Smooth Motion: no app da NVIDIA, em Gráficos, escolha o jogo e ligue o Smooth Motion. Dobra os quadros por fora do port (RTX 40 e 50).";
        if (gpu.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || gpu.Contains("AMD", StringComparison.OrdinalIgnoreCase))
            return "AFMF: com o jogo aberto, aperte Alt+R e ligue o AMD Fluid Motion Frames. Dobra os quadros por fora do port.";
        return null;
    }

    /// <summary>As pastas de biblioteca da Steam (a principal e as do libraryfolders.vdf).</summary>
    public static List<string> SteamLibraries(string steam, string? vdf)
    {
        var list = new List<string> { steam };
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(vdf ?? "", "\"path\"\\s+\"([^\"]+)\""))
        {
            var p = m.Groups[1].Value.Replace(@"\\", @"\");
            if (!list.Contains(p, StringComparer.OrdinalIgnoreCase)) list.Add(p);
        }
        return list;
    }

    /// <summary>O Lossless Scaling está instalado pela Steam?</summary>
    public static bool LosslessInstalled()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (k?.GetValue("SteamPath") is not string steam || !Directory.Exists(steam)) return false;
            var vdfPath = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            var vdf = File.Exists(vdfPath) ? File.ReadAllText(vdfPath) : null;
            return SteamLibraries(steam, vdf).Any(lib => File.Exists(Path.Combine(lib, "steamapps", $"appmanifest_{LosslessAppId}.acf")));
        }
        catch { return false; }
    }
}
