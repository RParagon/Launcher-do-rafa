using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// PengVIn: o jogo direto no Linux, sem Wine nem Proton (um programa nativo, em Rust), para placa AMD (RDNA 2, 3 ou 4;
/// o mais afinado é para a RDNA 4). Só existe no Linux, e o autor já avisou que não vai ter Windows. Código aberto
/// (GPL-3.0-or-later). Ainda em alpha.
///
/// A origem oficial é o Radicle (rad:z2K8fticzSEZb5PF9YDFk2GHY3V3b), que o launcher não fala. O build-pengvin.yml
/// compila o commit do canal estável (lido do espelho em git.gtahub.st/Panzanella/PengVIn, com o hash conferido no
/// Radicle) e publica "pengvin-v&lt;versão&gt;-&lt;commit&gt;" no repositório do launcher. O Launcher do Rafa:
///   instalar/atualizar  baixa o pengvin-linux.zip em ~/.local/share/LauncherDoRafa/pengvin e roda "pengvin setup"
///                       (o RADV modificado dele: baixa o Mesa e compila na máquina, uma vez; demora)
///   JOGAR               "pengvin run --game &lt;pasta do jogo&gt;", com as opções do CONFIGURAR (--set chave=valor)
/// O que o PC precisa ter para o setup: git, um compilador de C/C++, python3, ninja, glslang e os pacotes de
/// desenvolvimento do X11/Wayland. O próprio pengvin confere e diz o comando da distribuição para instalar o que falta.
///
/// Nada do PengVIn que a pessoa já use por fora é mexido: a configuração daqui é um arquivo próprio (--config) e os
/// saves, o cache, os logs e o RADV compilado ficam em ~/.local/share/LauncherDoRafa/pengvin-dados (paths.* por --set).
/// O "pengvin install" (o atalho no menu e a cópia em ~/.local/share/PengVIn) e o atualizador dele (que pede o
/// Radicle) não são usados: a versão é a que o launcher baixou.
/// </summary>
public static class PengVin
{
    public const string Key = "pengvin";
    public const string Name = "PengVIn";
    public const string AssetName = "pengvin-linux.zip";
    public const string MirrorPrefix = "pengvin-";
    /// <summary>A pasta do pacote, dentro de <see cref="Base"/>.</summary>
    public const string Folder = "pengvin";
    public const string ExeName = "pengvin";

    /// <summary>Só aparece no Linux (no Windows não roda).</summary>
    public static bool Available => OperatingSystem.IsLinux();

    public static string Base => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherDoRafa");
    /// <summary>A pasta do pacote: o programa "pengvin", a licença e o README.</summary>
    public static string Root => Path.Combine(Base, Folder);
    public static string Exe => Path.Combine(Root, ExeName);
    /// <summary>Tudo que o PengVIn grava pelo launcher: a configuração, os saves, o cache, os logs e o RADV compilado.</summary>
    public static string Home => Path.Combine(Base, "pengvin-dados");
    /// <summary>O arquivo de configuração daqui (--config): o menu do PengVIn dentro do jogo grava nele.</summary>
    public static string ConfigFile => Path.Combine(Home, "config.toml");
    public static string DataDir => Path.Combine(Home, "saves");
    public static string CacheDir => Path.Combine(Home, "cache");
    /// <summary>Um &lt;partida&gt;.log e um &lt;partida&gt;.json por partida (last.log e last.json apontam para a última).</summary>
    public static string LogDir => Path.Combine(Home, "runs");
    /// <summary>O Mesa baixado e o RADV compilado (e as DLLs do FSR).</summary>
    public static string DepsDir => Path.Combine(Home, "deps");
    /// <summary>O que o "pengvin setup" escreveu.</summary>
    public static string SetupLog => Path.Combine(Base, "pengvin-setup.log");
    /// <summary>Com que programa e com que driver o setup terminou da última vez (<see cref="SetupMark"/>).</summary>
    public static string SetupMarkFile => Path.Combine(Home, "ldr-setup.txt");

    public static bool Installed => File.Exists(Exe);

    /// <summary>
    /// O que identifica um setup feito: o programa (tamanho e data) e o driver escolhido. Mudou a versão ou o driver, o
    /// setup roda de novo (com tudo em dia ele só confere e sai).
    /// </summary>
    public static string SetupMark(string exe, string driver)
    {
        var f = new FileInfo(exe);
        return f.Exists ? $"{f.Length}|{f.LastWriteTimeUtc.Ticks}|{driver}" : "";
    }

    /// <summary>O "pengvin setup" terminou para este programa e este driver.</summary>
    public static bool Prepared(IReadOnlyDictionary<string, string> o)
    {
        try { return Installed && File.Exists(SetupMarkFile) && File.ReadAllText(SetupMarkFile).Trim() == SetupMark(Exe, o.GetValueOrDefault(DriverVar, "")); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static void MarkPrepared(IReadOnlyDictionary<string, string> o)
    {
        Directory.CreateDirectory(Home);
        File.WriteAllText(SetupMarkFile, SetupMark(Exe, o.GetValueOrDefault(DriverVar, "")));
    }

    // ---- as opções do CONFIGURAR: cada uma é uma chave do config.toml do PengVIn (ConfigKeys), passada como
    //      --set chave=valor (vazio = não passa nada: vale o padrão dele, ou o que a pessoa mudou no menu do PengVIn
    //      dentro do jogo). Os nomes PV_* são só do launcher (os relatórios só aceitam letras, números e "_").

    public const string DriverVar = "PV_DRIVER";

    /// <summary>A chave do config.toml do PengVIn de cada opção daqui.</summary>
    public static readonly IReadOnlyDictionary<string, string> ConfigKeys = new Dictionary<string, string>
    {
        ["PV_CONSOLE"] = "title.console", ["PV_UPSCALER"] = "display.upscaler", ["PV_QUALITY"] = "display.upscaler_quality",
        ["PV_FRAMEGEN"] = "display.frame_generation", ["PV_FULLSCREEN"] = "display.fullscreen", ["PV_HDR"] = "display.hdr",
        ["PV_FPS"] = "display.frame_interval", ["PV_VSYNC"] = "display.vsync", ["PV_PRECOMPILE"] = "run.precompile",
        ["PV_PERF_HUD"] = "display.perf_hud", ["PV_MANGOHUD"] = "display.hud", [DriverVar] = "driver.vulkan",
    };

    private static readonly (string, string)[] OffOn = [("", "Desligado (padrão)"), ("true", "Ligado")];

    public static readonly VictoryOption[] Options =
    [
        new("PV_CONSOLE", "Perfil do console", "Series X (o padrão) tem mais detalhe; Series S é mais leve e pede menos memória da placa.",
            [("", "Series X (padrão)"), ("series-s", "Series S (mais leve)")], Section: "IMAGEM"),
        new("PV_UPSCALER", "Upscaler", "Quem aumenta a imagem a partir de uma resolução menor. O FSR 4 é o da AMD (o PengVIn baixa as DLLs dele na primeira vez). Vale ao abrir o jogo.",
            [("", "O do jogo (padrão)"), ("fsr4", "FSR 4"), ("fsr3", "FSR 3.1"), ("off", "Desligado (resolução cheia)")]),
        new("PV_QUALITY", "Qualidade do FSR", "Mais para o lado de Desempenho, mais fps e menos nitidez. Só vale com o FSR escolhido acima.",
            [("", "Qualidade (padrão)"), ("native", "Nativo (sem aumentar)"), ("ultra_quality", "Ultra qualidade"), ("balanced", "Equilibrado"), ("performance", "Desempenho"), ("ultra_performance", "Ultra desempenho")]),
        new("PV_FRAMEGEN", "Geração de quadros", "A geração de quadros da AMD (FSR): dobra os quadros mostrados. Pede o FSR como upscaler.", OffOn),
        new("PV_FULLSCREEN", "Tela cheia", "O padrão do PengVIn é abrir em janela.", [("", "Janela (padrão)"), ("true", "Tela cheia")]),
        new("PV_HDR", "HDR", "Liga o HDR, se o monitor e o sistema tiverem.", OffOn),
        new("PV_FPS", "Limite de fps", "Quantos quadros por segundo o jogo busca. Um limite logo abaixo da média deixa o ritmo mais uniforme.",
            [("", "100 (padrão)"), ("16.667", "60"), ("25", "40"), ("33.333", "30"), ("0", "Sem limite")], Section: "DESEMPENHO"),
        new("PV_VSYNC", "VSync", "Segura os quadros no ritmo do monitor: menos imagem cortada.", OffOn),
        new("PV_PRECOMPILE", "Shaders antes de abrir", "O PengVIn compila os shaders antes de abrir o jogo: demora na primeira vez e evita engasgos depois. \"Só os já usados\" abre mais rápido.",
            [("", "Todos (padrão)"), ("first", "Só os já usados"), ("off", "Nenhum")]),
        new("PV_PERF_HUD", "Painel de desempenho", "O painel do próprio PengVIn por cima do jogo. Dentro do jogo, F3 troca o modo.",
            [("", "Desligado (padrão)"), ("fps", "Só o fps"), ("full", "Completo")]),
        new("PV_MANGOHUD", "MangoHud", "Mostra o MangoHud por cima do jogo, se estiver instalado.", OffOn, Section: "LINUX"),
        new(DriverVar, "Driver de vídeo", "No automático, placa AMD usa o RADV modificado do PengVIn (compilado na sua máquina na instalação: é o que ele recomenda). \"O do sistema\" pula essa compilação e usa o driver que já está instalado.",
            [("", "Automático (padrão)"), ("radv", "RADV modificado do PengVIn"), ("host", "O do sistema")]),
    ];

    public static Dictionary<string, string> Current(Settings s) =>
        Options.ToDictionary(o => o.Var, o => s.PengVinOptions.GetValueOrDefault(o.Var, ""));

    public static Dictionary<string, string> MainSettings(Settings s) =>
        Current(s).ToDictionary(p => p.Key, p => p.Value.Length > 0 ? p.Value : "padrão");

    /// <summary>
    /// O começo de todo comando: o arquivo de configuração daqui e as pastas daqui. Com --config o arquivo tem de
    /// existir (<see cref="EnsureConfig"/>).
    /// </summary>
    private static ProcessStartInfo Command(string verb, IReadOnlyDictionary<string, string>? o)
    {
        var psi = new ProcessStartInfo(Exe) { WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true };
        PortEnv.Clean(psi, Key);
        psi.ArgumentList.Add(verb);
        psi.ArgumentList.Add("--config");
        psi.ArgumentList.Add(ConfigFile);
        foreach (var (key, dir) in new[] { ("paths.saves", DataDir), ("paths.cache", CacheDir), ("paths.logs", LogDir), ("paths.deps", DepsDir) })
            Set(psi, key, dir);
        if (o is null) return psi;
        foreach (var opt in Options)
            if (o.GetValueOrDefault(opt.Var, "") is { Length: > 0 } v && opt.Values.Any(c => c.Value == v)) Set(psi, ConfigKeys[opt.Var], v);
        return psi;
    }

    private static void Set(ProcessStartInfo psi, string key, string value)
    {
        psi.ArgumentList.Add("--set");
        psi.ArgumentList.Add($"{key}={value}");
    }

    /// <summary>A pasta de dados e o config.toml (vazio: tudo no padrão do PengVIn) existem.</summary>
    public static void EnsureConfig()
    {
        Directory.CreateDirectory(Home);
        if (!File.Exists(ConfigFile)) File.WriteAllText(ConfigFile, "# Configuração do PengVIn pelo Launcher do Rafa. O menu do PengVIn dentro do jogo grava aqui.\n");
    }

    /// <summary>O zip não guarda a permissão de execução em todo extrator: o programa tem de poder rodar.</summary>
    public static void MakeExecutable()
    {
        if (!OperatingSystem.IsWindows() && File.Exists(Exe))
            File.SetUnixFileMode(Exe, File.GetUnixFileMode(Exe) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
    }

    /// <summary>JOGAR: pengvin run --game &lt;pasta do jogo&gt; (a pasta com o game_scarlett_master.exe e o shaders.rpf).</summary>
    public static ProcessStartInfo PlayInfo(string game, IReadOnlyDictionary<string, string> o)
    {
        var psi = Command("run", o);
        psi.ArgumentList.Add("--game");
        psi.ArgumentList.Add(game.Length > 1 ? game.TrimEnd('/') : game);
        return psi;
    }

    /// <summary>
    /// O "pengvin setup": sem passo nenhum, ele faz o que o driver e as opções escolhidas pedem (o RADV modificado numa
    /// placa AMD, o FSR). Com tudo em dia, só confere.
    /// </summary>
    public static ProcessStartInfo SetupInfo(IReadOnlyDictionary<string, string> o) => Command("setup", o);

    /// <summary>
    /// "install first: git, ninja" seguido, na linha de baixo, do comando da distribuição ("sudo apt install git
    /// ninja-build"): o que o setup disse que falta. Null = não foi falta de pacote.
    /// </summary>
    public static (string Names, string Command)? MissingPackages(string output)
    {
        var m = Regex.Match(output, @"install first:\s*(.+?)\s*\r?\n\s*(sudo [^\r\n]+)?");
        return m.Success ? (m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim()) : null;
    }

    /// <summary>O processador não tem AVX2 (o programa é compilado para x86-64-v3): ele nem abre.</summary>
    public static bool HasAvx2 => !System.Runtime.Intrinsics.X86.X86Base.IsSupported || System.Runtime.Intrinsics.X86.Avx2.IsSupported;
}

/// <summary>
/// As versões do PengVIn são as que o build-pengvin.yml publica no repositório do launcher: a lista e o download vêm
/// do Updater comum, e depois de extrair roda o "pengvin setup".
/// </summary>
public sealed class PengVinUpdater(Config cfg)
{
    /// <summary>Valor de "total" no progresso: baixou, agora o setup está preparando (o texto vem em <see cref="Step"/>).</summary>
    public const long Preparing = XmemUpdater.Building;

    private readonly Updater _releases = new(cfg, Source(cfg));

    public static PortSource Source(Config c) =>
        new(c.LauncherOwner, c.LauncherRepo, PengVin.AssetName, "", PengVin.MirrorPrefix, PengVin.Folder) { MirrorOnly = true };

    /// <summary>A última linha que o setup escreveu (o launcher mostra embaixo do botão).</summary>
    public string Step { get; private set; } = "";

    public Task<ReleaseInfo> GetLatestAsync(CancellationToken ct) => _releases.GetLatestAsync(ct);
    public Task<ReleaseInfo> GetVersionAsync(string tag, CancellationToken ct) => _releases.GetVersionAsync(tag, ct);
    public Task<List<VersionChoice>> ListVersionsAsync(CancellationToken ct) => _releases.ListVersionsAsync(ct);

    /// <summary>
    /// Baixa e extrai o pacote na pasta dele e roda o setup. Retorna o programa. Falta de pacote no sistema vira um erro
    /// que diz o que instalar.
    /// </summary>
    public async Task<string> InstallAsync(ReleaseInfo rel, IReadOnlyDictionary<string, string> options, IProgress<(long done, long total)> progress, CancellationToken ct)
    {
        if (!PengVin.Available) throw new PlatformNotSupportedException("O PengVIn só roda no Linux.");
        if (!PengVin.HasAvx2) throw new InvalidOperationException(Tr.T("O PengVIn pede um processador com AVX2, e o deste PC não tem."));
        Directory.CreateDirectory(PengVin.Base);
        await _releases.InstallAsync(rel, PengVin.Base, progress, ct);
        if (!PengVin.Installed)
            throw new InvalidOperationException(Tr.F("O pacote do PengVIn veio incompleto (falta {0}). Tente de novo.", PengVin.ExeName));
        PengVin.MakeExecutable();
        await SetupAsync(options, progress, ct);
        return PengVin.Exe;
    }

    /// <summary>O setup sozinho (o pacote já está na pasta, mas o driver ainda não foi preparado, ou a escolha mudou).</summary>
    public async Task SetupAsync(IReadOnlyDictionary<string, string> options, IProgress<(long done, long total)> progress, CancellationToken ct)
    {
        progress.Report((0, Preparing));
        PengVin.EnsureConfig();
        PengVin.MakeExecutable();
        var psi = PengVin.SetupInfo(options);
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        var output = new System.Text.StringBuilder();
        var log = PengVin.SetupLog;
        await using var file = new StreamWriter(log, append: true) { AutoFlush = true };
        await file.WriteLineAsync($"> {psi.FileName} {string.Join(' ', psi.ArgumentList)}");
        using var p = new Process { StartInfo = psi };
        void Line(string? l)
        {
            if (string.IsNullOrWhiteSpace(l)) return;
            lock (output) { output.AppendLine(l); try { file.WriteLine(l); } catch { /* log cheio: segue */ } }
            Step = $"setup: {l.Trim()}";
            progress.Report((0, Preparing));
        }
        p.OutputDataReceived += (_, e) => Line(e.Data);
        p.ErrorDataReceived += (_, e) => Line(e.Data);
        try { p.Start(); }
        catch (System.ComponentModel.Win32Exception e) { throw new InvalidOperationException(Tr.F("O PengVIn não abriu ({0}). Ele pede um Linux de 64 bits com glibc 2.39 ou mais novo.", e.Message)); }
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        using (ct.Register(() => { try { p.Kill(entireProcessTree: true); } catch { /* já saiu */ } }))
            await p.WaitForExitAsync(ct);
        if (p.ExitCode == 0) { PengVin.MarkPrepared(options); return; }
        string text;
        lock (output) text = output.ToString();
        throw new InvalidOperationException(SetupError(text, p.ExitCode, log));
    }

    /// <summary>O que dizer quando o setup para: o que falta instalar (com o comando da distribuição), ou a última linha dele.</summary>
    public static string SetupError(string output, int exitCode, string log)
    {
        if (PengVin.MissingPackages(output) is { } missing)
            return missing.Command.Length > 0
                ? Tr.F("Para o PengVIn, falta instalar no sistema: {0}. Rode no terminal: {1}. Depois clique em tentar de novo.", missing.Names, missing.Command)
                : Tr.F("Para o PengVIn, falta instalar no sistema: {0}. Depois clique em tentar de novo.", missing.Names);
        var lastLine = output.TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "";
        return Tr.F("O {0} parou ({1}). O log completo fica em {2}.", "pengvin setup", lastLine.Length > 0 ? lastLine : exitCode.ToString(), log);
    }
}
