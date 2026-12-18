using System.IO.Compression;

namespace LauncherDoRafa;

/// <summary>
/// "Desinstalar e apagar tudo…" (no ⋯ de cada port) e "Recomeçar do zero" (Configurações, ESPAÇO USADO): o pessoal pediu
/// no Discord (12/12/2026) um jeito de tirar tudo o que o launcher criou para os ports e voltar como na primeira vez, sem
/// sobrar nenhum mega. O launcher (o .exe) fica, e o id anônimo do PC também.
///
/// A regra de segurança fica aqui, sem interface, para ter teste: só se apaga o que está DENTRO da pasta do jogo (nunca a
/// própria, nunca os arquivos do jogo) ou dentro das pastas do próprio port, e nunca uma pasta que contém algo que precisa
/// ficar (o launcher, as configurações, os backups dos saves, as pastas do Windows, a pasta de outro port).
/// </summary>
public static class FullWipe
{
    public const string GameExe = "game_scarlett_master.exe";

    /// <summary>Um arquivo do jogo: o .exe, o manifesto e os .rpf. Nunca sai, esteja onde estiver.</summary>
    public static bool IsGameFile(string path)
    {
        var name = Path.GetFileName(path);
        return name.Equals(GameExe, StringComparison.OrdinalIgnoreCase)
            || name.Equals("MicrosoftGame.config", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
    }

    public static string Norm(string path) => Path.GetFullPath(path).TrimEnd('\\', '/');

    public static bool Same(string a, string b) => string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>path fica dentro de dir (e não é a própria).</summary>
    public static bool Inside(string path, string dir) =>
        Norm(path).StartsWith(Norm(dir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool SameOrInside(string path, string dir) => Same(path, dir) || Inside(path, dir);

    /// <summary>
    /// Pode apagar? null = pode; senão, o motivo. <paramref name="roots"/>: as pastas do port (a de dados dele, a dos
    /// downloads) onde tudo pode sair, inclusive a própria. Dentro da pasta do jogo, só as subpastas e os victory*.exe
    /// soltos, e nada que tenha arquivo do jogo. <paramref name="keep"/>: o que nunca pode sair, nem junto com a pasta de cima.
    /// </summary>
    public static string? WhyNot(string path, string? game, IEnumerable<string> roots, IEnumerable<string> keep)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return Tr.T("caminho inválido");
        string full;
        try { full = Norm(path); } catch { return Tr.T("caminho inválido"); }
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root) || full.Length <= root.TrimEnd('\\', '/').Length) return Tr.T("é a raiz do disco");
        var g = string.IsNullOrWhiteSpace(game) ? null : Norm(game);
        if (g is not null && SameOrInside(g, full)) return Tr.T("é a pasta do jogo (ou fica em volta dela)");
        foreach (var k in keep)
            if (!string.IsNullOrWhiteSpace(k) && SameOrInside(k, full)) return Tr.F("guarda {0}", k);
        if (IsGameFile(full)) return Tr.T("é um arquivo do jogo");
        var inGame = g is not null && Inside(full, g);
        var inRoot = roots.Any(r => !string.IsNullOrWhiteSpace(r) && SameOrInside(full, r));
        if (!inGame && !inRoot) return Tr.T("fica fora da pasta do jogo e das pastas do port");
        if (inGame)
        {
            if (File.Exists(full) && Same(Path.GetDirectoryName(full)!, g!)
                && !(Path.GetFileName(full).StartsWith("victory", StringComparison.OrdinalIgnoreCase) && full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
                return Tr.T("é um arquivo solto na pasta do jogo");
            if (Directory.Exists(full) && HasGameFiles(full)) return Tr.T("tem arquivos do jogo dentro");
        }
        return null;
    }

    private static bool HasGameFiles(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Any(IsGameFile);
        }
        catch { return true; } // sem conseguir olhar: não apaga
    }

    /// <summary>
    /// O que sai de um port: a pasta do programa (dentro da do jogo), o .exe solto do Victory NVIDIA, a pasta de dados e
    /// o resto (mods, logs, downloads pela metade). Sem repetidos e sem o que já sai junto com uma pasta de cima.
    /// </summary>
    public static List<string> PathsFor(string? programDir, string? rootExe, string? home, IEnumerable<string>? extra = null)
    {
        var all = new List<string>();
        void Add(string? p) { if (!string.IsNullOrWhiteSpace(p) && Path.IsPathRooted(p)) all.Add(Norm(p)); }
        Add(programDir); Add(rootExe); Add(home);
        foreach (var e in extra ?? []) Add(e);
        var distinct = all.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return distinct.Where(p => !distinct.Any(o => !Same(o, p) && Inside(p, o))).ToList();
    }

    /// <summary>Os downloads pela metade e os pacotes baixados de um port: os da pasta de downloads com o nome dele na frente.</summary>
    public static IEnumerable<string> PartialsOf(string partialDir, string? programDir, string? game)
    {
        if (!Directory.Exists(partialDir)) yield break;
        string prefix;
        if (programDir is not null && game is not null && Inside(programDir, game))
            prefix = Path.GetRelativePath(Norm(game), Norm(programDir)).Split('\\', '/')[0];
        else if (programDir is null) prefix = "victory"; // o Victory NVIDIA (solto na pasta do jogo)
        else yield break;
        prefix = string.Concat(prefix.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ' ' ? '_' : c)) + "_";
        if (prefix.Equals("xen_", StringComparison.OrdinalIgnoreCase) is false && prefix.Length < 3) yield break;
        foreach (var f in Directory.EnumerateFiles(partialDir))
            if (Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) yield return f;
    }

    /// <summary>Os logs do launcher deste port (o do JOGAR e o da pré-compilação, com as cópias antigas).</summary>
    public static IEnumerable<string> LogsOf(string logDir, string port)
    {
        if (!Directory.Exists(logDir)) yield break;
        foreach (var f in Directory.EnumerateFiles(logDir))
        {
            var name = Path.GetFileName(f);
            if (name.StartsWith($"jogo-{port}.", StringComparison.OrdinalIgnoreCase) || name.StartsWith($"precompilar-{port}.", StringComparison.OrdinalIgnoreCase))
                yield return f;
        }
    }

    /// <summary>Quanto ocupa (arquivo ou pasta). O que não existe: 0.</summary>
    public static long SizeOf(string path)
    {
        try
        {
            if (File.Exists(path)) return new FileInfo(path).Length;
            if (!Directory.Exists(path)) return 0;
            return new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Sum(f => f.Length);
        }
        catch { return 0; }
    }

    /// <summary>O que sobrou depois de apagar: os arquivos (com o tamanho) que ainda existem nos caminhos apagados.</summary>
    public static List<(string File, long Size)> Leftovers(IEnumerable<string> paths)
    {
        var list = new List<(string, long)>();
        foreach (var p in paths)
        {
            try
            {
                if (File.Exists(p)) list.Add((p, new FileInfo(p).Length));
                else if (Directory.Exists(p))
                    foreach (var f in new DirectoryInfo(p).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                        list.Add((f.FullName, f.Length));
            }
            catch { /* sem acesso */ }
        }
        return list;
    }

    /// <summary>Apaga um arquivo ou pasta (tira o somente-leitura). true = não existe mais.</summary>
    public static bool TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); }
            else if (Directory.Exists(path))
            {
                foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 }))
                    try { if (f.IsReadOnly) f.IsReadOnly = false; } catch { /* segue */ }
                Directory.Delete(path, true);
            }
        }
        catch { /* em uso: a segunda tentativa ou a lista do que sobrou */ }
        return !File.Exists(path) && !Directory.Exists(path);
    }

    /// <summary>
    /// Apaga os caminhos (os que <see cref="WhyNot"/> deixa), tenta de novo uma vez o que estava em uso, e tira as
    /// pastas que ficaram vazias em volta, só dentro da pasta do jogo (nunca a própria). Devolve os recusados (com o motivo).
    /// </summary>
    public static async Task<List<(string Path, string Why)>> DeleteAsync(IReadOnlyList<string> paths, string? game,
        IReadOnlyList<string> roots, IReadOnlyList<string> keep, TimeSpan retryAfter)
    {
        var refused = new List<(string, string)>();
        var go = new List<string>();
        foreach (var p in paths)
        {
            if (!File.Exists(p) && !Directory.Exists(p)) continue;
            if (WhyNot(p, game, roots, keep) is { } why) refused.Add((p, why)); else go.Add(p);
        }
        var left = await Task.Run(() => go.Where(p => !TryDelete(p)).ToList());
        if (left.Count > 0)
        {
            await Task.Delay(retryAfter); // o antivírus ou o Explorer soltando o arquivo
            await Task.Run(() => left.ForEach(p => TryDelete(p)));
        }
        if (game is not null)
            foreach (var p in go) RemoveEmptyParents(p, game);
        return refused;
    }

    /// <summary>As pastas vazias acima de um caminho apagado, subindo até (sem incluir) a pasta do jogo.</summary>
    public static void RemoveEmptyParents(string path, string game)
    {
        try
        {
            var dir = Path.GetDirectoryName(Norm(path));
            while (dir is not null && Inside(dir, game) && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
                dir = Path.GetDirectoryName(dir);
            }
        }
        catch { /* fica */ }
    }

    // ------------------------------------------------------------------ saves

    /// <summary>
    /// O zip dos saves antes de apagar, em Documentos\Launcher do Rafa\saves-backup-&lt;port ou "todos"&gt;-&lt;data&gt;.zip.
    /// Um port só: saves/ e storage/ na raiz (o formato do EXPORT SAVE, dá para importar). Vários: uma pasta por port.
    /// null = não havia save nenhum.
    /// </summary>
    public static string? BackupSaves(IReadOnlyList<(string Label, string Dir)> saves, string label, string folder, DateTime now)
    {
        var real = saves.Where(s => Directory.Exists(s.Dir) && SaveBackups.HasSomething(s.Dir)).ToList();
        if (real.Count == 0) return null;
        Directory.CreateDirectory(folder);
        var safe = string.Concat(label.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ' ' ? '-' : c));
        var to = Path.Combine(folder, $"saves-backup-{safe}-{now:yyyyMMdd-HHmm}.zip");
        for (var n = 2; File.Exists(to); n++) to = Path.Combine(folder, $"saves-backup-{safe}-{now:yyyyMMdd-HHmm} ({n}).zip");
        var part = to + ".part";
        try
        {
            using (var zip = ZipFile.Open(part, ZipArchiveMode.Create))
                foreach (var (name, dir) in real)
                {
                    var prefix = real.Count == 1 ? "" : string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + "/";
                    var parts = SaveBackups.IsVictoryLayout(dir) ? new[] { "saves", "storage" } : [""];
                    foreach (var sub in parts)
                    {
                        var from = sub.Length == 0 ? dir : Path.Combine(dir, sub);
                        if (!Directory.Exists(from)) continue;
                        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                        {
                            var rel = Path.GetRelativePath(dir, f).Replace('\\', '/');
                            zip.CreateEntryFromFile(f, prefix + rel, CompressionLevel.Optimal);
                        }
                    }
                }
            File.Move(part, to);
        }
        finally { try { if (File.Exists(part)) File.Delete(part); } catch { /* ignora */ } }
        return to;
    }

    /// <summary>Documentos\Launcher do Rafa: onde fica o zip dos saves de antes de apagar.</summary>
    public static string BackupFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Launcher do Rafa");

    // ------------------------------------------------------------------ configurações

    /// <summary>As configurações de primeira vez, guardando só o id anônimo do PC (o mural, os relatórios e as doações usam ele).</summary>
    public static Settings Fresh(Settings old) => new() { InstallId = old.InstallId };

    /// <summary>O lugar das opções de um port nas configurações (os que guardam lá; os outros guardam na pasta de dados).</summary>
    public static Dictionary<string, string>? OptionsOf(Settings s, string port) => port switch
    {
        "amd" => s.XenOptions,
        "coolfox" => s.CoolFoxOptions,
        "mandy" => s.MandyOptions,
        "scarlett" => s.ScarlettOptions,
        "revictory" => s.ReVictoryOptions,
        "xmem" => s.XmemOptions,
        JaxeNvidia.Key => s.JaxeNvOptions,
        OldWolf.Key => s.OldWolfOptions,
        Belobug.Key => s.BelobugOptions,
        Bogdy.Key => s.BogdyOptions,
        MiniVi.Key => s.MiniXsOptions,
        Turing.Key => s.TuringOptions,
        Leila.Key => s.LeilaOptions,
        LarpXmem.Key => s.LarpXmemOptions,
        PengVin.Key => s.PengVinOptions,
        _ when Larp.Is(port) => Larp.Of(port).Store(s),
        _ => null,
    };

    /// <summary>Esquece tudo do port nas configurações: instalação nesta pasta, versão fixa, opções, pasta escolhida etc.</summary>
    public static void ForgetPort(Settings s, string port, string? game)
    {
        if (!string.IsNullOrWhiteSpace(game)) s.RemoveInstalled(game, port);
        OptionsOf(s, port)?.Clear();
        if (port == Whiplash.AmdKey) { s.WhipAmdOptions.Clear(); s.WhipAmdV2Options.Clear(); }
        if (port == Whiplash.NvidiaKey) s.WhipNvV2Options.Clear();
        s.PinnedVersion.Remove(port);
        s.WantedPorts.Remove(port);
        s.LogCheckedUntil.Remove(port);
        s.PortUsedAt.Remove(port);
        s.PortHomes.Remove(port);
        s.SaveSourceDirs.Remove(port);
        s.SavePlayer.Remove(port);
        s.ModProfiles.Remove(port);
        s.PresetApplied.Remove(port);
        s.UnusedNudgeKept.Remove(port);
        s.UnusedNudgeSnoozed.Remove(port);
    }
}

/// <summary>
/// O aviso de port parado: instalado e sem jogar há 14 dias, o launcher oferece desinstalar (com backup dos saves).
/// Um port por vez, o que mais ocupa primeiro. Nunca o escolhido agora nem o jogado por último, nem um recém-instalado.
/// </summary>
public static class UnusedPorts
{
    public const int Days = 14;
    public const int SnoozeDays = 7;

    public sealed record Candidate(string Port, DateTime? InstalledAt, long Size);

    /// <summary>O port a oferecer agora, ou null.</summary>
    public static Candidate? Pick(IEnumerable<Candidate> installed, Settings s, string? current, DateTime now)
    {
        var list = installed.ToList();
        var lastPlayed = s.PortUsedAt.Where(p => list.Any(c => c.Port == p.Key)).OrderByDescending(p => p.Value).Select(p => p.Key).FirstOrDefault();
        return list
            .Where(c => c.Port != current && c.Port != lastPlayed)
            .Where(c => !s.UnusedNudgeKept.Contains(c.Port))
            .Where(c => !(s.UnusedNudgeSnoozed.TryGetValue(c.Port, out var until) && until > now))
            .Where(c => IdleDays(c, s, now) is >= Days)
            .OrderByDescending(c => c.Size)
            .FirstOrDefault();
    }

    /// <summary>Há quantos dias o port não é jogado (contando da instalação, se é mais nova). null = sem como saber.</summary>
    public static int? IdleDays(Candidate c, Settings s, DateTime now)
    {
        DateTime? used = s.PortUsedAt.TryGetValue(c.Port, out var u) ? u : null;
        var last = used is null ? c.InstalledAt : c.InstalledAt is null ? used : (used > c.InstalledAt ? used : c.InstalledAt);
        return last is null ? null : (int)(now - last.Value).TotalDays;
    }

    public static void Keep(Settings s, string port) { s.UnusedNudgeKept.Add(port); s.UnusedNudgeSnoozed.Remove(port); }

    public static void Snooze(Settings s, string port, DateTime now) => s.UnusedNudgeSnoozed[port] = now.AddDays(SnoozeDays);
}
