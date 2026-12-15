using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// Os ports de Windows no Linux, pelo Proton da Steam (como o ViceLauncher, github.com/LuckyHead11/ViceLauncher, faz no
/// cliente de Linux dele). O launcher acha um Proton instalado (Experimental, GE-Proton ou Proton N, em qualquer
/// biblioteca da Steam, também na do Flatpak), dá a cada port um prefixo próprio e roda
/// "proton waitforexitandrun &lt;exe&gt; &lt;argumentos&gt;". As variáveis do port que são caminhos do Linux viram caminhos do
/// Wine (Z:\...), e as DLLs que os mods põem ao lado do .exe (o LDR Menu é o d3dcompiler_47.dll) carregam no lugar das
/// do Wine (WINEDLLOVERRIDES).
///
/// Só vale para os ports da família do larp: um .exe só, com tudo nas variáveis LARP_* (o próprio larp fala do
/// vkd3d-proton nos logs). Os outros ports abrem por janelas e scripts de Windows e ficam como antes (só no Windows).
/// </summary>
public static class Proton
{
    /// <summary>Um Proton achado: o nome da pasta, a pasta e o script "proton" dela, e de que raiz da Steam veio.</summary>
    public sealed record Install(string Name, string Dir, string SteamRoot)
    {
        public string Script => Path.Combine(Dir, "proton");
    }

    /// <summary>As DLLs que os mods do launcher põem ao lado do .exe e que o Wine tem embutidas (sem dxgi/d3d11: são as do vkd3d/DXVK).</summary>
    public const string Overrides = "d3dcompiler_47,xinput1_4,winmm,version,dinput8=n,b";

    /// <summary>As raízes da Steam deste usuário (nativa, Debian, Flatpak, Snap).</summary>
    public static List<string> SteamRoots(string? home = null)
    {
        home ??= Environment.GetEnvironmentVariable("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } x ? x : Path.Combine(home, ".local", "share");
        string[] candidates =
        [
            Path.Combine(home, ".local", "share", "Steam"),
            Path.Combine(home, ".steam", "steam"),
            Path.Combine(home, ".steam", "root"),
            Path.Combine(home, ".steam", "debian-installation"),
            Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
            Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", "data", "Steam"),
            Path.Combine(home, "snap", "steam", "common", ".local", "share", "Steam"),
            Path.Combine(data, "Steam"),
        ];
        var roots = new List<string>();
        foreach (var c in candidates)
        {
            string real;
            try { real = Real(c); } catch { continue; }
            if (roots.Contains(real)) continue;
            if (Directory.Exists(Path.Combine(real, "steamapps")) || Directory.Exists(Path.Combine(real, "compatibilitytools.d"))) roots.Add(real);
        }
        return roots;
    }

    private static string Real(string path)
    {
        var info = new DirectoryInfo(path);
        if (!info.Exists) return Path.GetFullPath(path);
        return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? info.FullName;
    }

    /// <summary>As bibliotecas da Steam de uma raiz: ela mesma e as do libraryfolders.vdf ("path" "...").</summary>
    public static List<string> Libraries(string root)
    {
        var libs = new List<string> { root };
        try
        {
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase))
                    libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
        }
        catch { /* sem o arquivo: só a raiz */ }
        return libs.Where(l => Directory.Exists(Path.Combine(l, "steamapps"))).Distinct().ToList();
    }

    /// <summary>Uma pasta de Proton de verdade: o script "proton" e o toolmanifest.vdf ou um Wine dentro (não um "proton" qualquer no PATH).</summary>
    public static bool IsProtonDir(string dir) =>
        File.Exists(Path.Combine(dir, "proton"))
        && (File.Exists(Path.Combine(dir, "toolmanifest.vdf")) || File.Exists(Path.Combine(dir, "files", "bin", "wine")) || File.Exists(Path.Combine(dir, "dist", "bin", "wine")));

    /// <summary>Os Protons instalados, do melhor para o pior (<see cref="Rank"/>).</summary>
    public static List<Install> Find(string? home = null)
    {
        var found = new List<Install>();
        void Add(string dir, string root)
        {
            try
            {
                if (!IsProtonDir(dir)) return;
                var real = Real(dir);
                if (found.Any(f => f.Dir == real)) return;
                found.Add(new Install(Path.GetFileName(real.TrimEnd('/')), real, root));
            }
            catch { /* sem acesso */ }
        }
        IEnumerable<string> Subdirs(string dir)
        {
            try { return Directory.Exists(dir) ? Directory.GetDirectories(dir) : []; } catch { return []; }
        }
        var roots = SteamRoots(home);
        foreach (var root in roots)
        {
            foreach (var d in Subdirs(Path.Combine(root, "compatibilitytools.d"))) Add(d, root);
            foreach (var lib in Libraries(root))
                foreach (var d in Subdirs(Path.Combine(lib, "steamapps", "common")))
                    if (Path.GetFileName(d).Contains("Proton", StringComparison.OrdinalIgnoreCase)) Add(d, root);
        }
        foreach (var sys in new[] { "/usr/share/steam/compatibilitytools.d", "/usr/local/share/steam/compatibilitytools.d" })
            foreach (var d in Subdirs(sys)) Add(d, roots.FirstOrDefault() ?? "");
        return found.OrderByDescending(Rank).ToList();
    }

    /// <summary>
    /// Qual Proton vem primeiro: o Experimental (o que a Steam recomenda para jogos novos), depois o GE-Proton e o Proton
    /// numerado, o mais novo antes. Um nome sem número fica no fim.
    /// </summary>
    public static (int Tier, int Major, int Minor) Rank(Install p)
    {
        var n = p.Name.ToLowerInvariant();
        var m = Regex.Match(n, @"(\d+)(?:[.\-](\d+))?");
        var major = m.Success ? int.Parse(m.Groups[1].Value) : 0;
        var minor = m.Success && m.Groups[2].Success && m.Groups[2].Value.Length < 6 ? int.Parse(m.Groups[2].Value) : 0;
        var tier = n.Contains("experimental") ? 3 : n.StartsWith("ge-proton") ? 2 : n.StartsWith("proton") ? 1 : 0;
        return (tier, major, minor);
    }

    /// <summary>O Proton a usar: o escolhido à mão (o nome ou a pasta), se existir; senão o melhor achado.</summary>
    public static Install? Pick(string? wanted = null, string? home = null)
    {
        var all = Find(home);
        if (!string.IsNullOrWhiteSpace(wanted))
        {
            if (all.FirstOrDefault(p => p.Name == wanted || p.Dir == wanted) is { } chosen) return chosen;
            if (Directory.Exists(wanted) && IsProtonDir(wanted)) return new Install(Path.GetFileName(wanted.TrimEnd('/')), wanted, SteamRoots(home).FirstOrDefault() ?? "");
        }
        return all.FirstOrDefault();
    }

    /// <summary>O .exe é um programa de Windows? (começa com "MZ"; sem ler, pela extensão)</summary>
    public static bool IsWindowsProgram(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            Span<byte> head = stackalloc byte[2];
            return f.Read(head) == 2 && head[0] == (byte)'M' && head[1] == (byte)'Z';
        }
        catch { return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); }
    }

    /// <summary>Um caminho absoluto do Linux como o Wine vê (o Z: é a raiz /).</summary>
    public static string ToWine(string path) => "Z:" + Path.GetFullPath(path).Replace('/', '\\');

    /// <summary>Um valor de variável que é um caminho do Linux (absoluto, e ele ou a pasta dele existe): vira caminho do Wine.</summary>
    public static string WineValue(string value)
    {
        if (value.Length < 2 || value[0] != '/' || value.Contains('\n')) return value;
        try
        {
            var full = Path.GetFullPath(value);
            if (File.Exists(full) || Directory.Exists(full) || Directory.Exists(Path.GetDirectoryName(full))) return ToWine(full);
        }
        catch { /* não é caminho */ }
        return value;
    }

    /// <summary>A pasta do prefixo do Proton de um port (cada um no seu: um não estraga o do outro).</summary>
    public static string PrefixOf(string port) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherDoRafa", "proton", port);

    /// <summary>Tem placa NVIDIA neste Linux? (o driver dela, ou o vendor 0x10de numa placa do DRM)</summary>
    public static bool HasNvidia()
    {
        if (File.Exists("/proc/driver/nvidia/version")) return true;
        try
        {
            foreach (var card in Directory.GetDirectories("/sys/class/drm"))
            {
                var vendor = Path.Combine(card, "device", "vendor");
                if (File.Exists(vendor) && File.ReadAllText(vendor).Trim().Equals("0x10de", StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch { /* sem /sys */ }
        return false;
    }

    /// <summary>
    /// O mesmo JOGAR, pelo Proton: "proton waitforexitandrun &lt;exe&gt; &lt;argumentos&gt;", com o prefixo do port, as
    /// variáveis da Steam que o script do Proton pede e as do port (os caminhos já do jeito do Wine).
    /// </summary>
    public static ProcessStartInfo Wrap(ProcessStartInfo psi, string port, Install proton, bool? nvidia = null)
    {
        var prefix = PrefixOf(port);
        Directory.CreateDirectory(prefix);
        var exeDir = Path.GetDirectoryName(Path.GetFullPath(psi.FileName)) ?? "/";
        var wrapped = new ProcessStartInfo(proton.Script)
        {
            WorkingDirectory = string.IsNullOrEmpty(psi.WorkingDirectory) ? exeDir : psi.WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = psi.RedirectStandardOutput,
            RedirectStandardError = psi.RedirectStandardError,
            CreateNoWindow = psi.CreateNoWindow,
        };
        wrapped.ArgumentList.Add("waitforexitandrun");
        wrapped.ArgumentList.Add(Path.GetFullPath(psi.FileName));
        foreach (var a in psi.ArgumentList) wrapped.ArgumentList.Add(WineValue(a));
        if (psi.ArgumentList.Count == 0 && !string.IsNullOrWhiteSpace(psi.Arguments))
            foreach (var a in SplitArgs(psi.Arguments)) wrapped.ArgumentList.Add(WineValue(a));

        var env = wrapped.Environment;
        // só as variáveis que o port pôs (LARP_HOME, LARP_DATA_DIR...) viram caminho do Wine: as herdadas do Linux
        // (HOME, TMPDIR, XDG_RUNTIME_DIR) o próprio Proton usa e têm de ficar como estão
        foreach (var (k, v) in psi.Environment)
            if (v is not null) env[k] = v == Environment.GetEnvironmentVariable(k) ? v : WineValue(v);
        env["STEAM_COMPAT_DATA_PATH"] = prefix;
        env["STEAM_COMPAT_CLIENT_INSTALL_PATH"] = proton.SteamRoot.Length > 0 ? proton.SteamRoot : prefix;
        env["STEAM_COMPAT_INSTALL_PATH"] = exeDir;
        env["STEAM_COMPAT_TOOL_PATHS"] = proton.Dir;
        env["SteamAppId"] = "0";
        env["SteamGameId"] = "0";
        env["STEAM_COMPAT_APP_ID"] = "0";
        // as DLLs dos mods ao lado do .exe primeiro (o LDR Menu, o truekeys de teclado), depois as do Wine
        env["WINEDLLOVERRIDES"] = env.TryGetValue("WINEDLLOVERRIDES", out var mine) && !string.IsNullOrWhiteSpace(mine) ? mine + ";" + Overrides : Overrides;
        if (nvidia ?? HasNvidia())
        {
            // o DLSS e o Reflex passam pela NVAPI, que o Proton só liga quando pedem
            env.TryAdd("PROTON_ENABLE_NVAPI", "1");
            env.TryAdd("PROTON_HIDE_NVIDIA_GPU", "0");
        }
        return wrapped;
    }

    /// <summary>Os argumentos de uma linha de comando do Windows (separados por espaço; "entre aspas" fica junto).</summary>
    public static List<string> SplitArgs(string line)
    {
        var args = new List<string>();
        var cur = new System.Text.StringBuilder();
        bool quoted = false, any = false;
        foreach (var ch in line)
        {
            if (ch == '"') { quoted = !quoted; any = true; continue; }
            if (char.IsWhiteSpace(ch) && !quoted)
            {
                if (any) { args.Add(cur.ToString()); cur.Clear(); any = false; }
                continue;
            }
            cur.Append(ch); any = true;
        }
        if (any) args.Add(cur.ToString());
        return args;
    }

    /// <summary>O que dizer quando não tem Proton nenhum.</summary>
    public const string Missing =
        "Este port é um programa de Windows e, no Linux, roda pelo Proton da Steam, mas não achei nenhum Proton instalado. Na Steam, abra a Biblioteca, procure \"Proton Experimental\" e instale. Depois clique em JOGAR de novo.";
}
