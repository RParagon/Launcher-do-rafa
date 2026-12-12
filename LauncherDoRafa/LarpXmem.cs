using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// larp-xmem (DekompileDisDih/larp-xmem): o larp no Linux com placa AMD (RDNA 2 a 4), no RADV e no Proton comuns, sem
/// Mesa nem Wine modificados. Só existe no Linux. Código aberto (GPL-3.0).
///
/// O repositório saiu do GitHub em 09/12/2026 e ficou parado na 1.6.1, sem pacote pronto. O build-larpxmem.yml compila
/// o commit dessa versão (a partir da cópia em git.gtahub.st) e publica "larpxmem-v&lt;versão&gt;" no repositório do
/// launcher, no formato de pacote que os scripts deles já conhecem (bin/larp.exe ao lado de linux/). O Launcher do Rafa:
///   instalar/atualizar  baixa o larp-xmem-linux.zip em ~/.local/share/LauncherDoRafa/larp-xmem e roda o linux/setup.sh
///                       (o prefixo do Proton com Windows 11, o d3dcompiler_47.dll e as DLLs do FSR e do XeSS)
///   JOGAR               linux/run.sh --no-tail &lt;pasta do jogo&gt;, com as opções do CONFIGURAR (LARP_*=valor)
/// O que o PC precisa ter: o umu-launcher (umu-run), um Proton (o do Steam serve), curl e cabextract.
/// Prefixo do Proton, saves, cache e o play.log ficam em ~/.local/share/LauncherDoRafa/larp-xmem-dados (o LARP_HOME):
/// fora da pasta do pacote, como os scripts deles pedem, e sem mexer num larp que a pessoa já use por fora.
/// </summary>
public static class LarpXmem
{
    public const string Key = "larpxmem";
    public const string Name = "larp-xmem";
    public const string AssetName = "larp-xmem-linux.zip";
    public const string MirrorPrefix = "larpxmem-";
    /// <summary>A pasta do pacote, dentro de <see cref="Base"/>.</summary>
    public const string Folder = "larp-xmem";

    /// <summary>Só aparece no Linux (no Windows não roda).</summary>
    public static bool Available => OperatingSystem.IsLinux();

    public static string Base => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherDoRafa");
    /// <summary>A pasta do pacote: bin/larp.exe, bin/shader-replace e linux/.</summary>
    public static string Root => Path.Combine(Base, Folder);
    /// <summary>O LARP_HOME: prefixo do Proton, saves, cache, DLLs do FSR e o play.log.</summary>
    public static string Home => Path.Combine(Base, "larp-xmem-dados");
    public static string DataDir => Path.Combine(Home, "data");
    public static string CacheDir => Path.Combine(Home, "cache");
    public static string LogFile => Path.Combine(Home, "play.log");
    public static string Exe => Path.Combine(Root, "bin", "larp.exe");
    public static string RunScript => Path.Combine(Root, "linux", "run.sh");
    public static string SetupScript => Path.Combine(Root, "linux", "setup.sh");
    /// <summary>O que o setup.sh escreveu na instalação.</summary>
    public static string SetupLog => Path.Combine(Base, "larp-xmem-setup.log");

    /// <summary>O pacote está na pasta (o zip foi extraído inteiro).</summary>
    public static bool Installed => File.Exists(Exe) && File.Exists(RunScript) && File.Exists(SetupScript);

    /// <summary>O setup.sh terminou pelo menos uma vez: o prefixo do Proton existe (o run.sh confere o mesmo arquivo).</summary>
    public static bool Prepared => File.Exists(Path.Combine(Home, "pfx", "pfx", "system.reg"));

    public static bool Built => Installed && Prepared;

    // ---- as opções do CONFIGURAR (as do launcher deles; viram LARP_*=valor no ambiente do run.sh)

    private static readonly (string, string)[] OffOn = [("", "Desligado"), ("1", "Ligado")];

    public static readonly VictoryOption[] Options =
    [
        new("LARP_CONSOLE", "Perfil do console", "Series X (o padrão) tem mais detalhe; Series S é mais leve e pede menos memória da placa.",
            [("", "Series X (padrão)"), ("series-s", "Series S (mais leve)")], Section: "IMAGEM"),
        new("LARP_UPSCALER_SCALE", "FSR", "O FSR da AMD aumenta a imagem a partir de uma resolução menor. Com um Proton que tem o FSR 4, é o FSR 4. Mais para o lado de Desempenho, mais fps e menos nitidez.",
            [("", "Equilibrado (padrão)"), ("quality", "Qualidade"), ("performance", "Desempenho"), ("native", "Nativo (sem aumentar)")]),
        new("LARP_FRAME_GENERATION", "Geração de quadros", "A geração de quadros da AMD (FSR): dobra os quadros mostrados. Também dá para mudar no menu do jogo (F10).",
            [("", "A do F10 (padrão)"), ("2x", "Ligada (2x)"), ("off", "Desligada")]),
        new("LARP_DISPLAY_MODE", "Janela", "Tela cheia sem borda é o padrão.",
            [("", "Tela cheia sem borda (padrão)"), ("windowed", "Janela")]),
        new("LARP_HDR", "HDR", "No automático, o HDR liga no Wayland quando o monitor tem. Se a imagem ficar lavada, desligue.",
            [("", "Automático (padrão)"), ("on", "Ligado"), ("off", "Desligado")]),
        new("LARP_FRAME_RATE", "Limite de fps", "Quantos quadros por segundo o jogo busca (o do próprio jogo é 30). Um limite logo abaixo da média deixa o ritmo mais uniforme.",
            [("", "60 (padrão)"), ("40", "40"), ("30", "30")], Section: "DESEMPENHO"),
        new("LP_BUDGET", "Memória para texturas", "Quanto da memória da placa o jogo usa para texturas e geometria. No automático, o larp-xmem escolhe pela placa. Numa placa de 8 GB que enche, tente 6144.",
            [("", "Automático (padrão)"), ("8192", "8192 MB"), ("6144", "6144 MB"), ("4096", "4096 MB")]),
        new("LARP_TEXTURE_DETAIL", "Detalhe das texturas", "Um nível abaixo usa bem menos memória da placa, com texturas um pouco menos nítidas.",
            [("", "Completo (padrão)"), ("1 level down", "Um nível abaixo")]),
        new("LARP_RADV_TRANSFER_QUEUE", "Fila de cópia do RADV", "Usa a fila de cópia da própria placa para mandar os dados (o larp-xmem recomenda: tempo de quadro bem menor nas AMD). Se a imagem vier corrompida, desligue.",
            [("", "Ligada (padrão)"), ("0", "Desligada")]),
        new("LARP_GAMEMODE", "GameMode", "Roda o jogo pelo gamemoderun, se o GameMode estiver instalado.", OffOn, Section: "LINUX"),
        new("LARP_MANGOHUD", "MangoHud", "Mostra o MangoHud por cima do jogo, se estiver instalado.", OffOn),
        new("LARP_GAMESCOPE", "Gamescope", "Roda o jogo dentro do gamescope, se estiver instalado.", OffOn),
        new("LARP_LINUX_GPU", "Placa de vídeo", "No automático, os scripts descobrem a placa. Escolha só se eles errarem (um PC com duas placas).",
            [("", "Automático (padrão)"), ("amd", "AMD"), ("nvidia", "NVIDIA")]),
    ];

    public static Dictionary<string, string> Current(Settings s) =>
        Options.ToDictionary(o => o.Var, o => s.LarpXmemOptions.GetValueOrDefault(o.Var, ""));

    public static Dictionary<string, string> MainSettings(Settings s) =>
        Current(s).ToDictionary(p => p.Key, p => p.Value.Length > 0 ? p.Value : "padrão");

    /// <summary>
    /// O ambiente dos scripts deles: nenhuma LARP_* de fora, as pastas deste port, sem o linux.env da pessoa (um larp que
    /// ela use por fora tem o dele) e os padrões que o launcher deles grava (os que o README recomenda).
    /// </summary>
    private static ProcessStartInfo Bash(string script, IReadOnlyDictionary<string, string>? o, params string[] args)
    {
        var psi = new ProcessStartInfo("bash") { WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add(script);
        foreach (var a in args) psi.ArgumentList.Add(a);
        PortEnv.Clean(psi, Key);
        psi.Environment["LARP_HOME"] = Home;
        psi.Environment["LARP_LINUX_CONFIG"] = "/dev/null";
        // os scripts só guardam o que já está definido: prefixo e pastas de outro larp não entram aqui
        foreach (var name in new[] { "WINEPREFIX", "GAMEID" }) psi.Environment.Remove(name);
        if (o is null) return psi;
        foreach (var (k, v) in Recommended) psi.Environment[k] = v;
        foreach (var (k, v) in o)
            if (v.Length > 0 && k.StartsWith("LARP_", StringComparison.Ordinal)) psi.Environment[k] = v;
        return psi;
    }

    /// <summary>Os padrões do launcher deles (XMEM_RECOMMENDED_DEFAULTS; o resto já é automático dentro do larp.exe).</summary>
    public static readonly (string Var, string Value)[] Recommended =
    [
        ("LARP_RADV_TRANSFER_QUEUE", "1"), ("LARP_WAIT_SPIN_US", "50"), ("LARP_PIPELINE_WAIT_MS", "8"),
        ("WINEDEBUG", "-all"), ("VKD3D_DEBUG", "none"), ("VKD3D_SHADER_DEBUG", "none"), ("DXVK_LOG_LEVEL", "none"),
        ("GLIBC_TUNABLES", "glibc.pthread.rseq=0"), ("DISABLE_LSFGVK", "1"),
    ];

    /// <summary>
    /// JOGAR: linux/run.sh --no-tail &lt;pasta do jogo&gt; (ele acha o game_scarlett_master.exe) e, com a memória para
    /// texturas escolhida, "-- --stream-budget N", como o launcher deles passa. O log da partida fica no play.log.
    /// </summary>
    public static ProcessStartInfo PlayInfo(string game, IReadOnlyDictionary<string, string> o)
    {
        var psi = Bash(RunScript, o, "--no-tail", game.TrimEnd('/'));
        if (o.GetValueOrDefault("LP_BUDGET", "") is { Length: > 0 } mb && mb.All(char.IsAsciiDigit))
        {
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add("--stream-budget");
            psi.ArgumentList.Add(mb);
        }
        return psi;
    }

    /// <summary>O linux/setup.sh deles (o prefixo do Proton, o d3dcompiler e as DLLs do FSR e do XeSS).</summary>
    public static ProcessStartInfo SetupInfo() => Bash(SetupScript, null);

    /// <summary>"missing required runtime tool(s): umu-run cabextract": o que o setup.sh disse que falta instalar.</summary>
    public static string[]? MissingTools(string output) =>
        Regex.Match(output, @"missing required (?:runtime|build) tool\(s\):\s*(.+)") is { Success: true } m
            ? m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) : null;

    /// <summary>O setup.sh não achou nenhum Proton (o do Steam, ou o da variável PROTONPATH).</summary>
    public static bool NoProton(string output) => output.Contains("no Steam Proton installation found", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// As versões do larp-xmem são as que o build-larpxmem.yml publica no repositório do launcher (a origem saiu do ar):
/// a lista e o download vêm do Updater comum, e depois de extrair roda o linux/setup.sh deles.
/// </summary>
public sealed class LarpXmemUpdater(Config cfg)
{
    /// <summary>Valor de "total" no progresso: baixou, agora o setup.sh está preparando (o texto vem em <see cref="Step"/>).</summary>
    public const long Preparing = XmemUpdater.Building;

    private readonly Updater _releases = new(cfg, Source(cfg));

    public static PortSource Source(Config c) =>
        new(c.LauncherOwner, c.LauncherRepo, LarpXmem.AssetName, "larp.exe", LarpXmem.MirrorPrefix, LarpXmem.Folder) { MirrorOnly = true };

    /// <summary>A última linha que o setup.sh escreveu (o launcher mostra embaixo do botão).</summary>
    public string Step { get; private set; } = "";

    public Task<ReleaseInfo> GetLatestAsync(CancellationToken ct) => _releases.GetLatestAsync(ct);
    public Task<ReleaseInfo> GetVersionAsync(string tag, CancellationToken ct) => _releases.GetVersionAsync(tag, ct);
    public Task<List<VersionChoice>> ListVersionsAsync(CancellationToken ct) => _releases.ListVersionsAsync(ct);

    /// <summary>
    /// Baixa e extrai o pacote na pasta dele e roda o setup.sh. Retorna o run.sh. Falta de ferramenta no sistema (ou de
    /// um Proton) vira um erro que diz o que instalar.
    /// </summary>
    public async Task<string> InstallAsync(ReleaseInfo rel, IProgress<(long done, long total)> progress, CancellationToken ct)
    {
        if (!LarpXmem.Available) throw new PlatformNotSupportedException("O larp-xmem só roda no Linux.");
        Directory.CreateDirectory(LarpXmem.Base);
        await _releases.InstallAsync(rel, LarpXmem.Base, progress, ct);
        if (!LarpXmem.Installed)
            throw new InvalidOperationException(Tr.F("O pacote do larp-xmem veio incompleto (falta {0}). Tente de novo.", Path.GetRelativePath(LarpXmem.Root, File.Exists(LarpXmem.Exe) ? LarpXmem.RunScript : LarpXmem.Exe)));
        await SetupAsync(progress, ct);
        return LarpXmem.RunScript;
    }

    /// <summary>O setup.sh sozinho (o pacote já está na pasta, mas o prefixo do Proton ainda não foi preparado).</summary>
    public async Task SetupAsync(IProgress<(long done, long total)> progress, CancellationToken ct)
    {
        progress.Report((0, Preparing));
        var psi = LarpXmem.SetupInfo();
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        var output = new System.Text.StringBuilder();
        var log = LarpXmem.SetupLog;
        await using var file = new StreamWriter(log, append: true) { AutoFlush = true };
        await file.WriteLineAsync($"> {psi.FileName} {string.Join(' ', psi.ArgumentList)}");
        using var p = new Process { StartInfo = psi };
        void Line(string? l)
        {
            if (string.IsNullOrWhiteSpace(l)) return;
            lock (output) { output.AppendLine(l); try { file.WriteLine(l); } catch { /* log cheio: segue */ } }
            Step = $"setup.sh: {l.Trim()}";
            progress.Report((0, Preparing));
        }
        p.OutputDataReceived += (_, e) => Line(e.Data);
        p.ErrorDataReceived += (_, e) => Line(e.Data);
        try { p.Start(); }
        catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException(Tr.F("Instale o {0} primeiro (o larp-xmem precisa dele).", psi.FileName)); }
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        using (ct.Register(() => { try { p.Kill(entireProcessTree: true); } catch { /* já saiu */ } }))
            await p.WaitForExitAsync(ct);
        if (p.ExitCode == 0) return;
        string text;
        lock (output) text = output.ToString();
        throw new InvalidOperationException(SetupError(text, p.ExitCode, log));
    }

    /// <summary>O que dizer quando o setup.sh para: o que falta instalar, a falta de um Proton, ou a última linha dele.</summary>
    public static string SetupError(string output, int exitCode, string log)
    {
        if (LarpXmem.MissingTools(output) is { Length: > 0 } missing)
            return Tr.F("Para o larp-xmem, instale no sistema: {0}. Depois clique em tentar de novo.", string.Join(", ", missing.Select(t => t == "umu-run" ? "umu-launcher (umu-run)" : t)));
        if (LarpXmem.NoProton(output))
            return Tr.T("O larp-xmem não achou nenhum Proton. Instale o Proton Experimental pelo Steam (ou um GE-Proton) e clique em tentar de novo.");
        var lastLine = output.TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "";
        return Tr.F("O {0} parou ({1}). O log completo fica em {2}.", "setup.sh", lastLine.Length > 0 ? lastLine : exitCode.ToString(), log);
    }
}
