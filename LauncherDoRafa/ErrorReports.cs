using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>Um relatório de erro: o que aconteceu, com qual port e, se tiver, o log dele.</summary>
/// <param name="Kind">Título curto ("O jogo caiu", "Erro ao instalar o Victory"...).</param>
/// <param name="Message">O que aconteceu, em uma ou poucas linhas.</param>
/// <param name="Port">Port e versão para ler ("Victory NVIDIA v2026.11.29.01"). Vazio = não se aplica.</param>
/// <param name="LogFile">O log para anexar (só o fim dele vai). null = sem log.</param>
/// <param name="Signature">O que identifica "o mesmo erro" (agrupa no servidor e não manda o mesmo várias vezes no dia).</param>
public sealed record ErrorReport(string Kind, string Message, string Port = "", string? LogFile = null, string? Signature = null)
{
    /// <summary>"nvidia", "amd", "sixmoon", "donnie", "darner", "coolfox"... (a chave do port).</summary>
    public string PortKey { get; init; } = "";
    /// <summary>A versão do port (tag ou wave).</summary>
    public string Version { get; init; } = "";
    /// <summary>Um erro conhecido (KnownProblem.Code): vai sem log, só para a conta.</summary>
    public string? Known { get; init; }
    /// <summary>
    /// Da partida, para o autor do port achar a causa: as opções do port, se o mod menu estava ligado e com quantos
    /// minutos caiu. Lido depois que o jogo fechou (não pesa no jogo). null = não é de uma partida.
    /// </summary>
    public IReadOnlyDictionary<string, string>? GameSettings { get; init; }
    public bool? ModMenuOn { get; init; }
    public double? Minutes { get; init; }
}

/// <summary>Um problema que já se sabe o que é, com o que a pessoa pode fazer (e o botão que faz).</summary>
public sealed record KnownProblem(string Code, string Advice, FixAction Fix = FixAction.None, string FixLabel = "")
{
    /// <summary>Com Fix = ChangePort: o port para onde trocar (a chave). null = o port que menos cai na placa do PC.</summary>
    public string? PortTarget { get; init; }
}

/// <summary>Uma partida, para a conta de compatibilidade: funcionou ou não, em que PC e a que FPS.</summary>
/// <param name="Result">"ok" (jogou e fechou), "caiu" (caiu no meio) ou "nao_abriu".</param>
/// <param name="Settings">As configurações do port que valeram na partida (para o painel ligar FPS e configuração).</param>
public sealed record SessionReport(string Result, string PortKey, string Version, double Minutes, double? FpsAvg, double? FpsLow, string? Known = null,
    IReadOnlyDictionary<string, string>? Settings = null)
{
    /// <summary>Quantas leituras de FPS "em jogo" valeram (uma a cada 4 s com a pessoa jogando de verdade).</summary>
    public int Samples { get; init; }
    /// <summary>Minutos jogando de verdade (janela na frente e mexendo), que foram medidos.</summary>
    public double ActiveMinutes { get; init; }
    /// <summary>O FPS na tela com a geração de quadros ligada (o FpsAvg é sempre o do jogo, sem os quadros gerados).</summary>
    public double? FpsFrameGen { get; init; }
    /// <summary>O que o jogo usou do PC na partida (RAM, memória de vídeo, o que sobrou): GameUsage. null = não medido.</summary>
    public GameUsage.Result? Usage { get; init; }
    /// <summary>Partida aberta pelo botão MOD MENU: o resumo do que o menu fez (ModMenu.Report). null = sem mod menu.</summary>
    public IReadOnlyDictionary<string, object?>? ModMenu { get; init; }
    /// <summary>A mediana, o 1% das piores leituras e o menor FPS mantido por ~8 s (SessionMeasure).</summary>
    public double? FpsMedian { get; init; }
    public double? FpsP1 { get; init; }
    public double? FpsHold { get; init; }
    /// <summary>A chave das configurações da partida (SessionMeasure.ConfigKey): no servidor, junta as partidas iguais.</summary>
    public string? CfgKey { get; init; }
    /// <summary>O que limitou o FPS na partida (FpsLimit.Finding.Code); null = nada ou não deu para dizer.</summary>
    public string? Limit { get; init; }
}

/// <summary>
/// Manda os erros (o launcher que deu erro ou caiu, o jogo que não abriu ou caiu) e o resultado de cada partida para
/// o servidor do launcher (servidor-online, o mesmo do contador de online). Lá os erros iguais viram uma linha só, com
/// a conta, e as partidas viram a tabela de compatibilidade por placa (quantos PCs rodaram, FPS médio). O alerta no
/// Discord sai do servidor, só para erro de um tipo novo: o webhook não fica mais aqui, no código público.
///
/// Privacidade: o código do PC é sorteado na instalação (Settings.InstallId); o nome do usuário do Windows e o do PC
/// saem dos caminhos e do log antes de enviar; vai só o fim do log (o que mostra o erro), a placa, o processador, a
/// memória e a versão do Windows. Dá para desligar em PASTAS.
/// Sem spam: o mesmo erro vai uma vez por dia, e no máximo 12 relatórios de erro por dia em cada PC.
/// </summary>
public static class ErrorReports
{
    private const int MaxPerDay = 12;
    /// <summary>Quanto do fim do log vai (o servidor aceita até uns 600 KB).</summary>
    private const int LogTailBytes = 500_000;

    /// <summary>Onde o launcher guarda um erro que o derrubou, para mandar quando abrir de novo.</summary>
    public static string PendingCrashFile => Path.Combine(Settings.Dir, "erro-pendente.txt");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>
    /// Manda o relatório (em segundo plano; nunca joga erro). true = foi. Não manda se a pessoa desligou, se não tem
    /// servidor configurado, se o mesmo erro já foi hoje ou se já foram muitos hoje.
    /// </summary>
    public static async Task<bool> SendAsync(Settings settings, Config cfg, ErrorReport report)
    {
        try
        {
            if (!settings.SendErrorReports || !Online.Enabled(cfg)) return false;

            var now = DateTimeOffset.UtcNow;
            var sig = Hash(report.Signature ?? report.Kind + "|" + report.Message + "|" + report.Port);
            lock (settings.ErrorReportsSent)
            {
                foreach (var old in settings.ErrorReportsSent.Where(p => now - p.Value > TimeSpan.FromDays(1)).Select(p => p.Key).ToList())
                    settings.ErrorReportsSent.Remove(old);
                if (settings.ErrorReportsSent.ContainsKey(sig) || settings.ErrorReportsSent.Count >= MaxPerDay) return false;
                settings.ErrorReportsSent[sig] = now; // marca antes: dois erros iguais ao mesmo tempo não vão os dois
            }
            settings.Save();

            var log = report.Known is null && report.LogFile is { } f && File.Exists(f) ? Redact(Tail(f)) : "";
            var body = Pc(settings, new Dictionary<string, object?>
            {
                ["sig"] = sig,
                ["kind"] = report.Kind,
                ["message"] = Clip(Redact(report.Message), 2000),
                ["known"] = report.Known,
                ["port"] = report.PortKey,
                ["version"] = report.Version.Length > 0 ? report.Version : report.Port,
                ["log"] = log,
                // para o autor do port: o driver (vem junto do nome da placa), o agendamento de GPU, a memória total
                ["gpu_full"] = Clip(GpuInfo.Current, 300),
                ["hags"] = PcCheck.HardwareScheduling(),
                ["commit_gb"] = CommitLimitGb(),
                ["context"] = report.Minutes is null && report.GameSettings is null ? null : new Dictionary<string, object?>
                {
                    ["settings"] = CleanSettings(report.GameSettings)?.Take(40).ToDictionary(p => p.Key, p => p.Value),
                    ["mod_menu"] = report.ModMenuOn,
                    ["minutes"] = report.Minutes is { } m ? Math.Round(m, 1) : null,
                },
            });
            return await PostAsync(cfg, "/report", body);
        }
        catch { return false; } // sem internet, servidor fora: não atrapalha nada
    }

    /// <summary>Manda o resultado de uma partida (para a tabela de compatibilidade). Nunca joga erro.</summary>
    public static async Task<bool> SendSessionAsync(Settings settings, Config cfg, SessionReport s)
    {
        try
        {
            if (!settings.SendErrorReports || !Online.Enabled(cfg)) return false;
            var body = Pc(settings, new Dictionary<string, object?>
            {
                ["result"] = s.Result,
                ["port"] = s.PortKey,
                ["version"] = s.Version,
                ["minutes"] = Math.Round(s.Minutes, 1),
                ["fps_avg"] = s.FpsAvg is { } a ? Math.Round(a, 1) : null,
                ["fps_low"] = s.FpsLow is { } l ? Math.Round(l, 1) : null,
                ["fps_fg"] = s.FpsFrameGen is { } g ? Math.Round(g, 1) : null,
                ["fps_median"] = s.FpsMedian,
                ["fps_p1"] = s.FpsP1,
                ["fps_hold"] = s.FpsHold,
                ["cfg_key"] = s.CfgKey,
                ["gpu_busy"] = s.Usage?.GpuBusy,
                ["fps_limit"] = s.Limit,
                ["mod_menu"] = s.ModMenu,
                // o pico de RAM, de memória reservada e de memória de vídeo do jogo, e o mínimo livre no Windows (GB)
                ["ram_game"] = s.Usage?.RamGb,
                ["commit_game"] = s.Usage?.CommitGb,
                ["vram_game"] = s.Usage?.VramGb,
                ["ram_free_min"] = s.Usage?.RamFreeMinGb,
                ["commit_free_min"] = s.Usage?.CommitFreeMinGb,
                ["known"] = s.Known,
                ["samples"] = s.Samples,
                ["active_minutes"] = Math.Round(s.ActiveMinutes, 1),
                // só as opções com valor (vazio = o padrão do port), sem caminhos de pasta
                ["settings"] = CleanSettings(s.Settings)?.Take(60).ToDictionary(p => p.Key, p => p.Value),
            });
            return await PostAsync(cfg, "/session", body);
        }
        catch { return false; }
    }

    /// <summary>Só as opções com valor (vazio = o padrão do port), sem caminhos de pasta.</summary>
    private static IEnumerable<KeyValuePair<string, string>>? CleanSettings(IReadOnlyDictionary<string, string>? s) =>
        s?.Where(p => p.Value.Length is > 0 and <= 60 && !p.Value.Contains('\\') && !p.Value.Contains(':'));

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PerfInfo
    {
        public uint Cb; public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache,
            KernelTotal, KernelPaged, KernelNonpaged, PageSize; public uint HandleCount, ProcessCount, ThreadCount;
    }
    [System.Runtime.InteropServices.DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetPerformanceInfo(out PerfInfo info, uint cb);

    /// <summary>A memória total que o Windows deixa usar (RAM + memória virtual), em GB: pouca derruba os ports. null = não deu para ler.</summary>
    private static double? CommitLimitGb()
    {
        try
        {
            if (!OperatingSystem.IsWindows()) return null;
            var size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<PerfInfo>();
            if (!GetPerformanceInfo(out var p, size)) return null;
            return Math.Round((double)p.CommitLimit * (double)p.PageSize / (1L << 30));
        }
        catch { return null; }
    }

    /// <summary>O PC para o REPORTAR UM PROBLEMA: placa (com o driver), memória, processador, Windows, sem nada da pessoa.</summary>
    public static Dictionary<string, object?> PcSummary()
    {
        var ram = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        return new Dictionary<string, object?>
        {
            ["gpu"] = MainGpu(),
            ["gpu_full"] = Clip(GpuInfo.Current, 300),
            ["vram"] = GpuInfo.VideoMemory > 0 ? Math.Round(GpuInfo.VideoMemory / (double)(1UL << 30)) : null,
            ["ram"] = ram > 0 ? Math.Round(ram / (double)(1L << 30)) : null,
            ["commit_gb"] = CommitLimitGb(),
            ["cpu"] = CpuName(),
            ["os"] = Environment.OSVersion.VersionString,
            ["hags"] = PcCheck.HardwareScheduling(),
        };
    }

    /// <summary>O que vai em todo relatório: o código do PC (sorteado) e o PC sem nada da pessoa.</summary>
    private static Dictionary<string, object?> Pc(Settings settings, Dictionary<string, object?> d)
    {
        d["pc"] = settings.InstallId;
        d["launcher"] = AppInfo.Version.ToString(3);
        d["gpu"] = MainGpu();
        d["vram"] = GpuInfo.VideoMemory > 0 ? Math.Round(GpuInfo.VideoMemory / (double)(1UL << 30)) : null;
        var ram = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        d["ram"] = ram > 0 ? Math.Round(ram / (double)(1L << 30)) : null;
        d["cpu"] = CpuName();
        d["os"] = Environment.OSVersion.VersionString;
        return d;
    }

    private static async Task<bool> PostAsync(Config cfg, string path, Dictionary<string, object?> body)
    {
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var resp = await Http.PostAsync(cfg.OnlineUrl.TrimEnd('/') + path, content);
        return resp.IsSuccessStatusCode;
    }

    /// <summary>A placa principal, sem a versão do driver (a de mais memória de vídeo, que é a que roda o jogo).</summary>
    public static string MainGpu() => MainGpuOf(GpuInfo.Current);

    /// <summary>A placa principal de uma lista "placa driver | placa driver" (a dedicada, não a integrada).</summary>
    /// <summary>
    /// A Radeon do processador: "Radeon(TM) Graphics", "Radeon Vega 8 Graphics", "Radeon 780M Graphics" (as 610M a 890M dos
    /// Ryzen), "Radeon 8060S" (Strix Halo). Report #175 (15/12): um Ryzen 7 8700G com RTX 2080 Ti contava como placa AMD, porque
    /// a "AMD Radeon 780M Graphics" vem antes na lista, e o launcher mandava trocar o VODKA pelo Sherex AMD.
    /// </summary>
    public static bool IntegratedRadeon(string card) =>
        Regex.IsMatch(card, @"Radeon\s*(\(TM\))?\s*(Vega\s*\d+\s*)?Graphics|Radeon\s*(\(TM\))?\s*\d{3,4}M\b|Radeon\s*(\(TM\))?\s*80\d0S\b", RegexOptions.IgnoreCase);

    public static string MainGpuOf(string gpuFull)
    {
        var cards = gpuFull.Split(" | ", StringSplitOptions.RemoveEmptyEntries)
                                   .Select(c => Regex.Replace(c, @"\s+[\d.]+$", "").Trim()).ToList();
        return cards.FirstOrDefault(c => !c.Contains("Intel", StringComparison.OrdinalIgnoreCase)
                                         && !IntegratedRadeon(c))
               ?? cards.FirstOrDefault() ?? "";
    }

    private static string? _cpu;

    /// <summary>O nome do processador (do registro do Windows), ex.: "AMD Ryzen 5 5600 6-Core Processor".</summary>
    public static string CpuName()
    {
        if (_cpu is not null) return _cpu;
        _cpu = "";
        try
        {
            if (OperatingSystem.IsWindows())
                _cpu = (Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                    "ProcessorNameString", "") as string)?.Trim() ?? "";
        }
        catch { /* sem o nome */ }
        return _cpu;
    }

    // ------------------------------------------------------------------ problemas conhecidos

    /// <summary>
    /// Erros que já se sabe o que são: a pessoa recebe o que fazer (em vez de achar que é bug), e o relatório vai sem
    /// log, só para a conta. Lê o texto do erro (a linha da queda ou a mensagem).
    /// </summary>
    /// <summary>
    /// Por que o port não abriu, do que ele escreveu na janela (o arquivo do JOGAR). A última linha costuma ser o "pause"
    /// do script ("Pressione qualquer tecla para continuar"): o motivo de verdade vem antes, no "Error: ..." e no "Caused by:"
    /// (o RAZDA4A XEN, o Victory e a família escrevem assim). Visto no painel em 02/12: DLL do FSR faltando, DLL do jogo
    /// corrompida, DLLs do jogo faltando e placa sem Direct3D 12, todos chegando só como "Pressione qualquer tecla".
    /// </summary>
    public static string? StartFailureReason(string tail)
    {
        static bool Pause(string l) =>
            Regex.IsMatch(l, @"^(pressione qualquer tecla|press any key|presione cualquier tecla|appuyez sur une touche|нажмите любую клавишу)", RegexOptions.IgnoreCase);
        var lines = tail.Split('\n').Select(l => ShaderPreload.StripAnsi(l).Trim()).Where(l => l.Length > 0 && !Pause(l)).ToList();
        if (lines.Count == 0) return null;
        // o último "Error: ..." e o que vem no "Caused by:" logo depois (a causa de verdade)
        var e = lines.FindLastIndex(l => l.StartsWith("Error:", StringComparison.Ordinal));
        if (e >= 0)
        {
            var error = lines[e]["Error:".Length..].Trim();
            var c = lines.FindIndex(e + 1, l => l.StartsWith("Caused by:", StringComparison.Ordinal));
            var cause = c >= 0 && c + 1 < lines.Count ? lines[c + 1].Trim() : null;
            return cause is { Length: > 0 } ? $"{error}: {cause}" : error;
        }
        return lines[^1];
    }

    /// <summary>
    /// O launcher conferiu a placa de mais memória de vídeo do PC (PcCheck.MeshShaders, guardado por placa e driver):
    /// true = ela tem mesh shaders. null = não conferiu ainda. Um "sem mesh shaders" com ela tendo vira outro aviso.
    /// </summary>
    public static volatile string? GpuMeshChecked;

    /// <summary>
    /// A pasta do jogo está dentro do OneDrive (GameLocator.InOneDrive, conferido ao mudar a pasta): a causa provável
    /// de queda ao ler os arquivos do jogo, que entra no conselho de alguns erros conhecidos (report #113).
    /// </summary>
    public static volatile bool GameInOneDrive;

    /// <summary>
    /// Os arquivos do jogo que faltam na pasta, vieram menores ou têm o começo errado (pela lista do torrent do jogo, sem
    /// ler os arquivos inteiros). Quem define é a janela (com a pasta escolhida); null = não dá para conferir.
    /// </summary>
    public static Func<IReadOnlyList<string>?>? GameFileGaps;

    private static IReadOnlyList<string>? SafeGameFileGaps()
    {
        try { return GameFileGaps?.Invoke(); } catch { return null; }
    }

    /// <summary>Os erros conhecidos em que o OneDrive (arquivos só na nuvem ou travados) também costuma ser a causa.</summary>
    private static readonly string[] OneDriveCodes = ["arquivos_jogo", "vigia_30s", "carregamento_travou"];

    /// <summary>Com a pasta do jogo no OneDrive, o conselho diz isso também (sem esconder o problema conhecido).</summary>
    private static KnownProblem? WithOneDrive(KnownProblem? known) =>
        GameInOneDrive && known is not null && OneDriveCodes.Contains(known.Code)
            ? known with { Advice = known.Advice + " " + Tr.T("A pasta do jogo está dentro do OneDrive, o que também costuma causar isso: mova ela para fora dele (ex.: C:\\Jogos\\GTA VI) e escolha de novo.") }
            : known;

    /// <summary>
    /// A queda com o que veio antes dela no log. "unhandled exception 0xc0000005/0x80000003 at ...-image-....dll+0x..."
    /// é só onde o jogo parou, e não diz por quê; o motivo costuma estar nas linhas de antes. Painel, 03 e 04/12: no
    /// Donnie AMD, 30 quedas em 27 PCs (em +0x23cf683, "write 0x0", e +0x5149aec) chegavam como erro desconhecido, e
    /// os logs mostravam a memória da placa acima do que cabe nela (vram_mb maior que vram_budget_mb), o Windows
    /// recusando memória (0x8007000E) ou a placa parando (0x887A0005) logo antes. Sem esse contexto, o mesmo de Classify.
    /// </summary>
    public static KnownProblem? Classify(string? crash, string? logPath) => WithOneDrive(ClassifyCrash(crash, logPath));

    private static KnownProblem? ClassifyCrash(string? crash, string? logPath)
    {
        // +0x1ce6e13 (a conferência dos arquivos) com "os error 32" antes: outro programa estava com um .rpf aberto (o
        // programa de download, o antivírus). Os arquivos estão bons: baixar de novo não resolve
        if (crash is not null && logPath is not null && crash.Contains("+0x1ce6e13", StringComparison.OrdinalIgnoreCase)
            && Tail(logPath).Replace("\r", "").Split('\n').LastOrDefault(InUse) is { } inUse)
            return ClassifyText(inUse);
        if (ClassifyText(crash) is { } known) return known;
        // só o código de saída (nenhuma linha de queda no log): o motivo pode estar numa linha do log que não parece queda
        if (crash is not null && IsExitCodeOnly(crash))
            return ExitOnlyCause(logPath) is { } cause ? ClassifyText(cause) : null;
        if (crash is null || !crash.Contains("unhandled exception", StringComparison.OrdinalIgnoreCase)) return null;
        if (logPath is null) return StoppedAt(crash); // sem o log: só o ponto da parada
        var lines = Tail(logPath).Replace("\r", "").Split('\n');
        var end = Array.FindLastIndex(lines, l => l.Contains(crash.Length > 60 ? crash[^60..] : crash, StringComparison.Ordinal));
        if (end < 0) end = lines.Length;
        var before = lines[Math.Max(0, end - 200)..end];
        // a placa sem o recurso do D3D12, o compilador de shaders sem memória ou a placa integrada, escritos antes da queda
        if (before.LastOrDefault(CauseLine) is { } said && ClassifyText(said) is { } fromLog) return fromLog;

        // o jogo pediu um pedaço de um arquivo .rpf e ele não descompactou (DirectStorage, "request failed: zlib ...
        // hr=0x8007000d", dados inválidos): o arquivo está corrompido, e todo port cai no mesmo carregamento (report #41,
        // 04/12: levels.rpf, RTX 5080, "todos os ports fecham na tela de carregamento")
        var bad = before.LastOrDefault(l => l.Contains("request failed", StringComparison.OrdinalIgnoreCase)
                                            && l.Contains("0x8007000d", StringComparison.OrdinalIgnoreCase));
        if (bad is not null)
        {
            var name = Regex.Match(bad, @"([\w.-]+\.rpf)", RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups[1].Value : ".rpf";
            return new KnownProblem("arquivos_jogo", Tr.F("O jogo não conseguiu ler o arquivo {0}: ele está corrompido na pasta do jogo, e qualquer port cai no mesmo carregamento. Copie esse arquivo de novo (de uma cópia boa e completa) ou baixe a pasta do jogo outra vez.", name));
        }

        // a última medida da memória da placa antes de cair ("gpu memory heartbeat ... vram_mb=7787 vram_budget_mb=7069"):
        // sai de tempos em tempos, então procura no fim do log inteiro, não só nas linhas de perto da queda
        var beat = lines[..end].LastOrDefault(l => l.Contains("vram_budget_mb=", StringComparison.Ordinal));
        if (beat is not null
            && Regex.Match(beat, @"\bvram_mb=(\d+)") is { Success: true } used
            && Regex.Match(beat, @"\bvram_budget_mb=(\d+)") is { Success: true } budget
            && long.Parse(used.Groups[1].Value) > long.Parse(budget.Groups[1].Value))
            return new KnownProblem("vram_cheia", Tr.T("A memória da placa de vídeo encheu (o jogo passou do que cabe nela) e o port caiu. Use o preset mais leve ou baixe a resolução e as texturas em CONFIGURAR, e feche o que usa a placa enquanto joga (navegador, gravação de tela, overlays)."),
                FixAction.PresetPerformance, Tr.T("USAR O PRESET MAIS LEVE"));

        var context = string.Join('\n', before).ToLowerInvariant();
        if (context.Contains("0x8007000e") || context.Contains("recursos de memória insuficientes") || context.Contains("e_outofmemory")
            || context.Contains("not enough memory resources"))
            return ClassifyText("0x8007000e");
        if (context.Contains("0x887a0005") || context.Contains("0x887a0006") || context.Contains("0x887a0007")
            || context.Contains("device removed") || context.Contains("dxgi_error_device"))
            return ClassifyText("device removed");
        return StoppedAt(crash);
    }

    /// <summary>
    /// O título e o texto do cartão "O JOGO FECHOU": o título vai até o primeiro ponto ou dois-pontos que fecha a frase
    /// (seguido de espaço ou no fim), não o de um nome de arquivo. Report #252 (18/12): o título saía "não conseguiu ler
    /// o appdata0" e o texto começava em "rpf: ele falta".
    /// </summary>
    public static (string Title, string Text) Headline(string advice)
    {
        advice = advice.TrimStart('⚠', ' ');
        var m = Regex.Match(advice, @"[.:](?=\s|$)");
        return m.Success && m.Index is > 8 and < 90 ? (advice[..m.Index], advice[(m.Index + 1)..].Trim()) : (advice, "");
    }

    /// <summary>A mensagem de ExitCodeText: a queda só tem o código de saída, sem uma linha de erro no log.</summary>
    public static bool IsExitCodeOnly(string crash) => crash.StartsWith("O jogo saiu com o código ", StringComparison.Ordinal);

    /// <summary>"os error 32": o Windows não deixou abrir um arquivo porque outro programa está com ele aberto.</summary>
    private static bool InUse(string line) =>
        Regex.IsMatch(line, @"os error 32\b|being used by another process|sendo usado por outro processo", RegexOptions.IgnoreCase);

    /// <summary>
    /// Linhas que explicam uma queda sem parecer uma: a placa sem as "enhanced barriers" do D3D12 (RX 470 a 590 no
    /// Sherex e em outros), o compilador de shaders sem memória ("LLVM ERROR: out of memory") e a placa sem o shader
    /// model 6.6 ("... and the game needs 6.6", Intel HD 620). O port escreve e sai só com o código de saída.
    /// </summary>
    private static bool CauseLine(string line)
    {
        var low = line.ToLowerInvariant();
        return low.Contains("no d3d12 enhanced barriers") || low.Contains("llvm error: out of memory") || low.Contains("the game needs 6.6")
               || NoD3D12(low) || NoResources(low);
    }

    /// <summary>
    /// A placa sem Direct3D 12 ("host device: no D3D12 device", "no host D3D12 device"): placas de antes de 2012, como a
    /// Radeon HD 5570. Report #249 (18/12: Donnie Alpha AMD): a tela ficou branca e o jogo saiu sem linha de queda, e a
    /// linha que explica estava só no começo do log.
    /// </summary>
    private static bool NoD3D12(string low) =>
        low.Contains("there is no host gpu") || low.Contains("no host d3d12 device") || low.Contains("host device: no d3d12 device");

    /// <summary>
    /// "os error 1450" (ERROR_NO_SYSTEM_RESOURCES, 0x800705AA): o Windows recusou ler os arquivos do jogo por falta de
    /// recursos, quase sempre a memória virtual pequena demais para o jogo. Report #195 (16/12: Victory num notebook com
    /// RTX 4060, 16 GB de RAM e 21 GB de memória virtual no total): centenas de "dstorage: a read of the file failed ...
    /// (os error 1450)" ao carregar a história, e o jogo fechou sem linha de queda.
    /// </summary>
    private static bool NoResources(string low) =>
        low.Contains("os error 1450") || low.Contains("0x800705aa") || low.Contains("insufficient system resources")
        || low.Contains("recursos de sistema suficientes");

    /// <summary>
    /// A queda só com o código de saída: a última linha do fim do log que diz o motivo (CauseLine ou "os error 32"), ou
    /// null. Lê só o fim do log.
    /// </summary>
    public static string? ExitOnlyCause(string? logPath)
    {
        if (logPath is null || !File.Exists(logPath)) return null;
        var lines = Tail(logPath).Replace("\r", "").Split('\n');
        for (var i = lines.Length - 1; i >= 0 && i >= lines.Length - 400; i--)
            if (CauseLine(lines[i]) || InUse(lines[i])) return lines[i].Trim();
        return null;
    }

    /// <summary>
    /// O que depende do port e da placa (chave do port, GpuInfo.Current), depois do Classify:
    /// - VODKA numa Radeon: ele é feito só para NVIDIA, qualquer queda ali vira "use o Sherex AMD" (o mesmo motor para AMD);
    /// - o Old Wolf sem as enhanced barriers: trocar para ele não resolve, então o conselho é o driver.
    /// crash = a linha da queda (null = não caiu: nada muda).
    /// </summary>
    public static KnownProblem? ForPort(string port, string gpuFull, string? crash, KnownProblem? known)
    {
        if (crash is null) return known;
        var main = MainGpuOf(gpuFull);
        if (port is Larp.VodkaKey or Larp.WhiskeyKey && (main.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || main.Contains("AMD", StringComparison.OrdinalIgnoreCase))
            && !main.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            return new KnownProblem("vodka_placa_errada", port == Larp.WhiskeyKey ? Tr.T("O Whiskey é o VODKA feito só para placas NVIDIA, e a sua é AMD (Radeon): nela o driver cai ao montar os shaders. O Sherex AMD é o mesmo motor do VODKA, feito para Radeon: troque para ele.") : Tr.T("O VODKA nas Radeon ainda é experimental (desde a v0.7.7), e a sua é AMD. O Sherex AMD é o mesmo motor do VODKA feito para Radeon: troque para ele. Se quiser continuar no VODKA, use o FSR e deixe a geração de quadros desligada."),
                FixAction.ChangePort, Tr.T("TROCAR PARA O SHEREX AMD")) { PortTarget = Larp.SherexKey };
        // o Vodka Continued nas Radeon também é experimental (o README deles)
        if (port == Larp.VodkaContKey && (main.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || main.Contains("AMD", StringComparison.OrdinalIgnoreCase))
            && !main.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            return new KnownProblem("vodkacont_radeon", Tr.T("O Vodka Continued nas Radeon ainda é experimental, e a sua é AMD. O Sherex AMD é o motor do VODKA feito para Radeon: troque para ele. Se quiser continuar no Vodka Continued, use o FSR e deixe a geração de quadros desligada."),
                FixAction.ChangePort, Tr.T("TROCAR PARA O SHEREX AMD")) { PortTarget = Larp.SherexKey };
        // o Tequila nas Radeon também ("early support" no README deles)
        if (port == Larp.TequilaKey && (main.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || main.Contains("AMD", StringComparison.OrdinalIgnoreCase))
            && !main.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            return new KnownProblem("tequila_radeon", Tr.T("O Tequila nas Radeon ainda é teste e não funciona em toda placa, e a sua é AMD. O Sherex AMD é o motor do VODKA feito para Radeon: troque para ele. Se quiser continuar no Tequila, use o FSR e deixe a geração de quadros desligada."),
                FixAction.ChangePort, Tr.T("TROCAR PARA O SHEREX AMD")) { PortTarget = Larp.SherexKey };
        // o Project Kovak nas Radeon é experimental (o runtime.md deles): caiu numa AMD, o VODKA RDNA é o mesmo motor feito para ela
        if (port == Larp.KovakKey && (main.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || main.Contains("AMD", StringComparison.OrdinalIgnoreCase))
            && !main.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            return new KnownProblem("kovak_radeon", Tr.T("O Project Kovak é testado nas NVIDIA RTX; nas Radeon ele ainda é experimental, e a sua é AMD. O VODKA RDNA é o mesmo motor do VODKA feito para Radeon: troque para ele. Se quiser continuar no Kovak, use o FSR e deixe o que é da NVIDIA desligado."),
                FixAction.ChangePort, Tr.T("TROCAR PARA O VODKA RDNA")) { PortTarget = Larp.VodkaRdnaKey };
        if (port == OldWolf.Key && known?.Code == "placa_sem_barreiras")
            return known with
            {
                Advice = Tr.T("Sua placa de vídeo não tem um recurso do Direct3D 12 (as \"enhanced barriers\") que esta versão do Old Wolf pede. Atualize o driver da placa; se continuar, tente outra versão em VERSÕES."),
                Fix = FixAction.Driver, FixLabel = Tr.T("ATUALIZAR O DRIVER"), PortTarget = null,
            };
        return known;
    }

    /// <summary>
    /// O que o ponto da parada diz sozinho, sem nada antes dela no log que explique (docs/troubleshooting-and-crashes.md do
    /// larp; os endereços são do jogo 1.0.2.1, os mesmos em todos os ports).
    /// </summary>
    private static readonly string[] NvidiaDriverSites = ["0x460b97", "0xfd8ab9", "0xb1722c", "0xb17200", "0x528d58"];

    private static KnownProblem? StoppedAt(string crash)
    {
        var t = crash.ToLowerInvariant();
        // o driver da NVIDIA cai montando shaders em segundo plano: os pontos do 621.47 (32.0.16.2147) que o VODKA 0.9.2
        // reconhece (issue #31 deles). Reports #321 e #332 (23 e 24/12): RTX 3060 e RTX 3080, os dois com esse driver
        if (NvidiaDriverSites.Any(x => Regex.IsMatch(t, @"nvwgf2umx\.dll\+" + x + @"\b")))
            return new KnownProblem("driver_nvidia_shader", Tr.T("O driver da NVIDIA caiu ao montar um shader em segundo plano. É uma falha conhecida do driver 621.47, não dos arquivos do jogo nem do save. Instale outra versão do driver (uma mais nova, ou a anterior se não houver). Até lá, desligar a geração de quadros em CONFIGURAR pode diminuir as quedas."),
                FixAction.Driver, Tr.T("ATUALIZAR O DRIVER"));
        // o carregamento do mapa parou de andar (issue #3453 do larp, aberta): a 2ª queda mais comum do larp (painel, 08/12)
        if (t.Contains("+0x2279daa"))
            return new KnownProblem("carregamento_travou", Tr.T("O jogo parou porque o carregamento do mapa travou (modelos e texturas que não chegaram a tempo). É um problema conhecido do port, ainda aberto pelos autores. Salve com frequência; se \"Memória para texturas\" estiver em 1500 ou 2000 MB em CONFIGURAR, voltar para o padrão ou 3000 MB pode ajudar."));
        // o vigia do próprio jogo: 30 s sem o jogo andar e ele se fecha
        // 0x80000003 em +0x1dac734 na abertura (Game Init, logo depois de preparar o som): uma conferência do próprio jogo,
        // de causa ainda não conhecida, vista em PCs bem diferentes (docs/crash-addresses.md do Darner, v2026.12.04.01).
        // No larp, VODKA, jaxe e VIctory AMD (a mesma imagem b99f876b74d4a77f). Report #113 e anteriores.
        if (t.Contains("0x80000003") && t.Contains("+0x1dac734"))
        {
            // Discord, 16/12 (VODKA, RTX 4060): "faltavam arquivos essenciais que ficaram quando joguei de um HD para o
            // outro". Com a pasta do jogo à mão, o launcher olha antes: faltando arquivo do jogo (ou menor, ou com o começo
            // errado), é isso que vem primeiro, com o CORRIGIR OS ARQUIVOS
            if (!GameInOneDrive && SafeGameFileGaps() is { Count: > 0 } gaps)
                return new KnownProblem("arquivos_jogo",
                    Tr.F("O jogo parou na abertura porque faltam arquivos dele na pasta (ou vieram pela metade): {0}. Acontece muito depois de copiar ou mover a pasta do jogo para outro disco. Clique em CORRIGIR OS ARQUIVOS: o launcher baixa pelo torrent do jogo só o que falta, sem apagar nada.",
                        string.Join(", ", gaps.Take(5).Select(g => g.Split('/')[^1])) + (gaps.Count > 5 ? Tr.F(" e mais {0}", gaps.Count - 5) : "")),
                    FixAction.RepairGameFiles, Tr.T("CORRIGIR OS ARQUIVOS"));
            return new KnownProblem("assert_inicio",
                Tr.F("O jogo parou numa conferência dele mesmo durante a abertura, logo depois de preparar o som. A causa ainda não é conhecida: já aconteceu em PCs bem diferentes, em vários ports. O que costuma ajudar, nesta ordem: 1) {0}; 2) confira os arquivos do jogo em SEU PC ESTÁ PRONTO? (principalmente se você copiou ou moveu a pasta do jogo para outro disco); 3) veja se o PC tem 16 GB de RAM visíveis para o Windows e a memória virtual ligada (a placa de vídeo integrada pode reservar parte da RAM na BIOS); 4) tente outra versão em VERSÕES ou outro port.",
                    GameInOneDrive ? Tr.T("a pasta do jogo está no OneDrive: mova ela para fora dele (ex.: C:\\Jogos\\GTA VI) e escolha de novo")
                                   : Tr.T("se a pasta do jogo estiver no OneDrive, mova ela para fora dele (ex.: C:\\Jogos\\GTA VI)")),
                GameInOneDrive ? FixAction.ChangeFolder : FixAction.Versions,
                GameInOneDrive ? Tr.T("ESCOLHER OUTRA PASTA") : Tr.T("TENTAR OUTRA VERSÃO"));
        }
        if (t.Contains("+0x2215c35") || t.Contains("+0x23cf683"))
            return new KnownProblem("vigia_30s", Tr.T("O jogo ficou 30 segundos sem responder e se fechou sozinho. Costuma acontecer enquanto os shaders são montados pela primeira vez ou com o disco lento. Abra de novo: o que já foi montado fica guardado."));
        return null;
    }

    /// <summary>
    /// O port recusou a linha de comando que o launcher usou (o erro do clap, a biblioteca de linha de comando dos ports em
    /// Rust): "error: unrecognized subcommand 'play'" seguido de "Usage: darner.exe [OPTIONS] &lt;COMMAND&gt;" e
    /// "For more information, try '--help'.". Devolve a linha do "error:", ou null. Report #109 (12/12): o Darner da base
    /// nova não tem o "play", saía na hora e a partida entrava como "ok" de 0 minutos.
    /// </summary>
    public static string? CommandLineError(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.Replace("\r", "").Split('\n');
        if (!lines.Any(l => l.TrimStart().StartsWith("Usage:", StringComparison.Ordinal)
                            || l.Contains("try '--help'", StringComparison.Ordinal)))
            return null;
        return lines.Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("error: ", StringComparison.Ordinal));
    }

    public static KnownProblem? Classify(string? text) => WithOneDrive(ClassifyText(text));

    /// <summary>
    /// Um exemplo de cada erro conhecido (o texto que o port escreve), para o catálogo do assistente de IA: o conselho
    /// sai do próprio Classify, então o que a IA sabe acompanha o que o launcher diz. Um erro novo no ClassifyText ganha
    /// uma linha aqui.
    /// </summary>
    internal static readonly (string Gatilho, string Exemplo)[] CatalogueSamples =
    [
        ("error: unrecognized subcommand (o port recusou o comando de abrir)", "error: unrecognized subcommand 'play'"),
        ("there is no host GPU / no host D3D12 device", "there is no host gpu"),
        ("does not support AVX2", "cpu does not support avx2"),
        ("no title executable found", "no title executable found"),
        ("larp + amdxc64.dll+ (driver AMD ao montar shader)", "larp: crash in amdxc64.dll+0x1234"),
        ("malformed image / could not read file magic", "malformed image"),
        ("do not start as RPF9 / not an RPF9 archive", "3 archives do not start as rpf9"),
        ("N of the game's archives are not beside <pasta>: x.rpf", "2 of the game's archives are not beside D:\\GTA VI: data.rpf; packs.rpf"),
        ("own DLLs are missing / the package is incomplete", "the title's own dlls are missing"),
        ("fidelityfx ... did not load / os error 126", "fidelityfx dll did not load"),
        ("memory allocation of N bytes failed / 0x8007000E / out of memory", "memory allocation of 1048576 bytes failed"),
        (".victory-root / inside the victory source tree", "refusing: inside the victory source tree"),
        ("no mesh shaders / shader model 6.6 not supported", "no d3d12 mesh shaders"),
        ("contains a virus / 0x800700E1 / Win32 225", "operation did not complete because the file contains a virus"),
        ("command list did not close / host GPU failure", "a host command list did not close 0x80070057"),
        ("device removed / 0x887A0005 / DXGI_ERROR_DEVICE_HUNG", "dxgi_error_device_removed"),
        ("0x80000003 em +0x1ce6e13 ou +0x29defb1", "unhandled exception 0x80000003 at x-image.dll+0x1ce6e13"),
        ("0x80000003 em +0x1330a44 ou +0x1330a4a (.rpf que não descompacta)", "unhandled exception 0x80000003 at x-image.dll+0x1330a44"),
        ("os error 32 (arquivo do jogo aberto por outro programa; com +0x1ce6e13)", "could not open movies.rpf (os error 32)"),
        ("no D3D12 enhanced barriers (RX 470 a 590)", "the host device has no d3d12 enhanced barriers"),
        ("LLVM ERROR: out of memory (compilador de shaders)", "llvm error: out of memory"),
        ("os error 1450 / 0x800705AA (sem recursos do sistema: memória virtual)", "dstorage: a read of the file failed (os error 1450)"),
        ("shader model 6.5 ... and the game needs 6.6 (placa integrada)", "the gpu supports shader model 6.5 and the game needs 6.6"),
        ("0x80000003 em +0x2237178 (appdata0.rpf)", "unhandled exception 0x80000003 at x-image.dll+0x2237178"),
        ("+0x3e42541 (ttdb_graphics.ttpf)", "unhandled exception 0xc0000005 at x-image.dll+0x3e42541"),
        ("+0x2219650 (tamanho de imagem)", "unhandled exception 0x80000003 at x-image.dll+0x2219650"),
        ("+0xb5a5f8 (cool_fox na abertura)", "unhandled exception 0xc0000005 at x.dll+0xb5a5f8"),
        ("0xC0E90002 / Win32 4551 (Controle Inteligente de Aplicativos)", "0xc0e90002"),
        ("0xC0000135 / DLL was not found", "0xc0000135"),
        ("0xC000012D / 0xC0000017 (o Windows sem memória para o jogo)", "0xc000012d"),
        ("0xC0000142 / 0xC0000022 (DLL que não iniciou, acesso negado)", "0xc0000142"),
        ("+0x2279daa (carregamento do mapa travou)", "unhandled exception 0x80000003 at x-image.dll+0x2279daa"),
        ("0x80000003 em +0x1dac734 (conferência na abertura)", "unhandled exception 0x80000003 at x-image.dll+0x1dac734"),
        ("nvwgf2umx.dll+0xb1722c, 0xb17200, 0x460b97, 0xfd8ab9 ou 0x528d58 (driver 621.47 da NVIDIA)", "unhandled exception 0xc0000005 at nvwgf2umx.dll+0xb1722c"),
        ("+0x2215c35 ou +0x23cf683 (vigia de 30 s)", "unhandled exception 0x80000003 at x-image.dll+0x2215c35"),
    ];

    /// <summary>O catálogo dos erros conhecidos: o gatilho, o código e o que fazer (o mesmo texto que a pessoa vê).</summary>
    public static List<(string Gatilho, KnownProblem Problem)> Catalogue()
    {
        var list = new List<(string, KnownProblem)>();
        foreach (var (gatilho, exemplo) in CatalogueSamples)
            if (ClassifyCrash(exemplo, null) is { } k) list.Add((gatilho, k));
        // o único que depende do log inteiro (a última medida da memória da placa antes de cair)
        list.Add(("log com vram_mb maior que vram_budget_mb antes da queda", new KnownProblem("vram_cheia",
            Tr.T("A memória da placa de vídeo encheu (o jogo passou do que cabe nela) e o port caiu. Use o preset mais leve ou baixe a resolução e as texturas em CONFIGURAR, e feche o que usa a placa enquanto joga (navegador, gravação de tela, overlays)."),
            FixAction.PresetPerformance, Tr.T("USAR O PRESET MAIS LEVE"))));
        return list;
    }

    private static KnownProblem? ClassifyText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        // primeiro as regras do painel (CrashRules): uma causa nova, ou um conselho corrigido, sem lançar versão
        if (CrashRules.Match(text) is { } painel) return painel;
        var t = text.ToLowerInvariant();
        // a linha de comando recusada pelo port (CommandLineError): a versão instalada mudou o jeito de abrir
        if (t.StartsWith("error: ", StringComparison.Ordinal)
            && (t.Contains("unrecognized subcommand") || t.Contains("unexpected argument") || t.Contains("required arguments were not provided")))
            return new KnownProblem("linha_de_comando", Tr.T("O port não aceitou o comando que o launcher usou para abrir o jogo: a versão instalada mudou o jeito de abrir. Atualize o launcher ou escolha outra versão do port em VERSÕES."),
                FixAction.Versions, Tr.T("TENTAR OUTRA VERSÃO"));
        // placa sem Direct3D 12 no nível que o jogo pede (GT 730, placas de vídeo antigas): antes do "device removed",
        // porque o 0x887A0004 (DXGI_ERROR_UNSUPPORTED) também aparece aqui e virava "a placa parou de responder"
        // a placa não tem as "enhanced barriers" do D3D12 (Radeon RX 470, 480, 570, 580 e 590: o Sherex e outros param
        // aqui, saindo só com o código de saída). O Old Wolf é o port feito para essas placas
        if (t.Contains("no d3d12 enhanced barriers"))
            return new KnownProblem("placa_sem_barreiras", Tr.T("Sua placa de vídeo não tem um recurso do Direct3D 12 que este port precisa (as \"enhanced barriers\"; acontece nas Radeon RX 470, 480, 570, 580 e 590 e em outras placas mais antigas). Nenhum ajuste resolve neste port: o Old Wolf foi feito para essas placas."),
                FixAction.ChangePort, Tr.T("TROCAR PARA O OLD WOLF")) { PortTarget = OldWolf.Key };
        // a placa só tem o shader model 6.5 ("... and the game needs 6.6"): as integradas da Intel, como a HD 620. Nenhum
        // port roda nela (o Old Wolf também precisa do 6.6)
        if (t.Contains("the game needs 6.6") || Regex.IsMatch(t, @"shader model 6\.[0-5]\b.*\bneeds 6\.6"))
            return new KnownProblem("placa_integrada", Tr.T("A placa de vídeo deste PC não roda o jogo: ela não tem o shader model 6.6 que o jogo exige (acontece nas placas integradas ao processador, como as Intel HD e UHD). Nenhum port resolve: é preciso uma placa de vídeo dedicada mais nova. Se o PC tiver uma, confira se o monitor está ligado nela e se o driver dela está instalado."));
        // outro programa está com um arquivo do jogo aberto ("os error 32", ex.: movies.rpf): o programa de download ou o
        // antivírus. Os arquivos estão bons: baixar de novo não resolve
        if (InUse(text))
        {
            var file = Regex.Match(text, @"([\w.-]+\.rpf)", RegexOptions.IgnoreCase) is { Success: true } f ? f.Groups[1].Value : null;
            return new KnownProblem("arquivo_em_uso", Tr.F("Outro programa estava com {0} aberto, e o jogo não conseguiu ler. Costuma ser o programa que baixou o jogo (torrent ou gerenciador de downloads) ou o antivírus. Feche o programa de download por completo, também o ícone perto do relógio, adicione a pasta do jogo nas exclusões do antivírus e reinicie o PC. Não precisa baixar o jogo de novo: os arquivos estão bons.",
                    file ?? Tr.T("um arquivo do jogo")),
                FixAction.Antivirus, Tr.T("ABRIR O ANTIVÍRUS"));
        }
        if (NoD3D12(t))
            return new KnownProblem("sem_d3d12", Tr.T("Sua placa de vídeo não roda o Direct3D 12 do jogo (placas antigas, como a GT 730, ou sem driver de vídeo instalado). Atualize o driver da placa; se continuar, o jogo precisa de uma placa mais nova."),
                FixAction.Driver, Tr.T("ATUALIZAR O DRIVER"));
        if (t.Contains("does not support avx2"))
            return new KnownProblem("cpu_sem_avx2", Tr.T("O processador deste PC não tem AVX2, que o jogo exige. Nenhum ajuste ou port resolve: é preciso um processador com AVX2 (Intel Core de 4ª geração ou mais novo, ou AMD Ryzen)."));
        if (t.Contains("no title executable found"))
            return new KnownProblem("arquivos_jogo", Tr.T("O jogo não está na pasta escolhida. Escolha a pasta que tem o game_scarlett_master.exe e os arquivos .rpf."),
                FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA"));
        // o driver da AMD cai montando um shader do Yotikz: a Compatibilidade AMD (YOTIKZ_HOST_MAX_WAVE=32) existe para isso, e
        // vem ligada. Report #178 (15/12): RX 6600 XT com ela desligada à mão, caiu no amdxc64.dll aos 2 minutos
        if (t.Contains("yotikz:") && t.Contains("amdxc64.dll+"))
            return new KnownProblem("yotikz_amd_compat", Tr.T("O driver da AMD caiu ao montar um shader do Yotikz. O Yotikz pula esse shader na próxima vez, e o launcher já abre o jogo de novo sozinho (até 10 vezes por JOGAR). Se mesmo assim não passou da abertura, o Yotikz não roda com esta placa e este driver: troque para o Sherex AMD ou o larp AMD, feitos para placas Radeon."),
                FixAction.ChangePort, Tr.T("TROCAR DE PORT"));
        // o driver da AMD cai montando um shader do larp: corrigido por eles na v1.2.3-amd.1, só no pacote de AMD
        if (t.Contains("larp:") && t.Contains("amdxc64.dll+"))
            return new KnownProblem("driver_amd_shader", Tr.T("O driver da AMD caiu ao montar um shader do larp. Os autores corrigiram no larp AMD a partir da v1.2.3-amd.1: use o larp AMD, escolha essa versão ou uma mais nova em VERSÕES e limpe o cache de shaders antes de jogar."),
                FixAction.Versions, Tr.T("TENTAR OUTRA VERSÃO"));
        // uma DLL do jogo vazia ou cortada (cópia incompleta, ou zerada pelo disco ou pelo antivírus)
        if (t.Contains("malformed image") || t.Contains("could not read file magic"))
        {
            // "preparing D:\jogo\amd_fidelityfx_loader_xbox.dll: malformed image: ..." (reports #129 e #131): diz qual arquivo
            var bad = System.Text.RegularExpressions.Regex.Match(text, @"preparing\s+(?<p>.+?\.dll)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var name = bad.Success ? bad.Groups["p"].Value.Trim().Split('\\', '/')[^1] : null; // a barra do Windows também no Linux (testes)
            // o painel tem o arquivo certo: o botão baixa e troca só ele (GameRepair), em vez de mandar copiar à mão
            if (name is { Length: > 0 } ? GameRepair.CanRepair([name]) : GameRepair.CanRepairAny())
                return new KnownProblem("arquivos_jogo", name is { Length: > 0 }
                        ? Tr.F("O arquivo do jogo {0} está estragado (veio cortado no download ou na cópia, ou o antivírus mexeu nele), e nenhum port abre assim. Clique em CORRIGIR: o launcher baixa o arquivo certo e troca só ele.", name)
                        : Tr.T("Um arquivo do jogo está vazio ou corrompido (veio cortado no download ou na cópia, ou o antivírus mexeu nele). Clique em CORRIGIR: o launcher confere os arquivos do jogo e troca os estragados pelos certos."),
                    FixAction.RepairGameFiles, Tr.T("CORRIGIR OS ARQUIVOS"));
            return new KnownProblem("arquivos_jogo", name is { Length: > 0 }
                    ? Tr.F("O arquivo do jogo {0} está estragado (veio cortado no download ou na cópia), e nenhum port abre assim. Copie esse arquivo de novo da sua cópia original do jogo para a pasta do jogo (ou copie a pasta inteira de novo). O botão abaixo confere todos os arquivos do jogo e mostra se falta algum.", name)
                    : Tr.T("Um arquivo do jogo está vazio ou corrompido (veja o nome no erro: libHttpClient.GDK.dll, XboxBvhBuilder.dll...). Copie a pasta do jogo de novo, inteira, de uma cópia só. O botão abaixo confere todos os arquivos do jogo."),
                FixAction.CheckGameFiles, Tr.T("CONFERIR OS ARQUIVOS DO JOGO"));
        }
        // os arquivos .rpf do jogo faltando ou estragados (o Donnie confere antes de rodar: os 22 da versão do jogo
        // começam com "RPF9"; um download interrompido ou retomado deixa o começo zerado). Report #42, 04/12
        if (t.Contains("do not start as rpf9") || t.Contains("is not an rpf9 archive") || t.Contains("cannot read the startup archive"))
            return new KnownProblem("arquivos_jogo", Tr.T("Os arquivos .rpf do jogo estão estragados (o nome deles está no erro): o começo deles não é o de um arquivo do jogo, o que acontece com download interrompido ou retomado, cópia pela metade ou disco com problema. Copie a pasta do jogo de novo, inteira, de uma cópia só."),
                FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA"));
        // a pasta escolhida é a de um port ou do launcher, não a do jogo (report #110: "...not beside E:\Games\GTA VI\
        // Launcher do Rafa\sixmoon: anim.rpf; ..."): diz isso, e onde o jogo está se der para achar
        if (t.Contains("archives are not beside")
            && Regex.Match(text, @"archives are not beside (.+?)(?::\s|\s*$)", RegexOptions.IgnoreCase) is { Success: true } beside
            && GameLocator.PortPathSign(beside.Groups[1].Value))
        {
            var folder = beside.Groups[1].Value.Trim();
            var above = GameLocator.GameAbove(["game_scarlett_master.exe"], folder);
            return new KnownProblem("arquivos_jogo",
                Tr.F("A pasta escolhida ({0}) é a de um port ou do launcher, não a do jogo, e por isso o port não achou os arquivos do jogo. Os arquivos .rpf precisam estar ao lado do game_scarlett_master.exe: escolha a pasta do jogo, a que tem o game_scarlett_master.exe e os .rpf.", folder)
                + (above is null ? "" : " " + Tr.F("O jogo parece estar em {0}.", above)),
                FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA"));
        }
        // o .exe está na pasta e os .rpf não: um download pela metade, um .zip não extraído, uma subpasta ou uma pasta
        // vizinha com eles. Diz o que fazer com o que achou (só no PC onde a pasta existe)
        if (t.Contains("archives are not beside")
            && Regex.Match(text, @"archives are not beside (.+?)(?::\s|\s*$)", RegexOptions.IgnoreCase) is { Success: true } at
            && GameLocator.WhereAreArchives(at.Groups[1].Value) is { } where)
        {
            var (fix, label) = GameLocator.WhereAreArchivesFix(where);
            return new KnownProblem("arquivos_jogo", GameLocator.WhereAreArchivesAdvice(where), fix, label);
        }
        if (t.Contains("of the game's archives are not beside"))
        {
            // os nomes vêm no fim da linha do port ("...: data.rpf; packs.rpf"): a pessoa só vê este aviso, não o log, e
            // o texto dizia "o nome deles está no erro" sem mostrar nenhum (print do Discord, 11/12/2026)
            var tail = text[(t.IndexOf("archives are not beside", StringComparison.Ordinal) + 23)..];
            var names = Regex.Matches(tail, @"([\w.-]+\.rpf)", RegexOptions.IgnoreCase).Select(m => m.Groups[1].Value)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
            if (names.Count > 0)
                return new KnownProblem("arquivos_jogo", Tr.F("Faltam arquivos do jogo na pasta escolhida: {0}. Eles precisam estar na mesma pasta do game_scarlett_master.exe. Copie o jogo inteiro para ela ou escolha a pasta certa; se um deles estiver com outro nome, como \"data (1).rpf\", tire o \" (1)\".", string.Join(", ", names)),
                    FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA"));
        }
        if (t.Contains("of the game's archives are not beside"))
            return new KnownProblem("arquivos_jogo", Tr.T("Faltam arquivos .rpf do jogo na pasta escolhida (o nome deles está no erro). Escolha a pasta que tem o game_scarlett_master.exe e todos os arquivos do jogo; se um deles estiver com outro nome, como \"appdata0 (1).rpf\", tire o \" (1)\"."),
                FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA"));
        // as DLLs do próprio jogo não estão na pasta (a pasta escolhida não é a do jogo, ou a cópia veio pela metade)
        if (t.Contains("own dlls are missing") || t.Contains("the package is incomplete"))
            return GameRepair.CanRepair(GameLocator.RequiredFiles)
                ? new KnownProblem("arquivos_jogo", Tr.T("Faltam arquivos do jogo na pasta escolhida (libHttpClient.GDK.dll, XboxBvhBuilder.dll, Bink2Scarlett.dll...): a cópia veio pela metade ou o antivírus apagou. Clique em CORRIGIR: o launcher baixa os que faltam. Se a pasta escolhida não for a do jogo, escolha a certa em ALTERAR."),
                    FixAction.RepairGameFiles, Tr.T("CORRIGIR OS ARQUIVOS"))
                : new KnownProblem("arquivos_jogo", Tr.T("Faltam arquivos do jogo na pasta escolhida (libHttpClient.GDK.dll, XboxBvhBuilder.dll, Bink2Scarlett.dll...): ela não é a pasta do jogo inteira, ou a cópia veio pela metade. Escolha a pasta que tem o game_scarlett_master.exe e todas as DLLs do jogo."),
                    FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA"));
        // a DLL do FSR da pasta do port não carregou: faltando (o antivírus apaga) ou de outra versão
        if (t.Contains("fidelityfx") && (t.Contains("did not load") || t.Contains("os error 126")))
            return new KnownProblem("port_incompleto", Tr.T("Falta um arquivo do port (as DLLs do FSR, na pasta fidelityfx): o antivírus costuma apagar. Adicione a pasta do jogo nas exclusões do antivírus e reinstale o port em VERSÕES (a mesma versão serve)."),
                FixAction.Versions, Tr.T("REINSTALAR EM VERSÕES"));
        if (NoResources(t))
            return new KnownProblem("sem_recursos", Tr.T("O Windows ficou sem recursos para ler os arquivos do jogo (\"os error 1450\") e o jogo fechou. Quase sempre é a memória virtual pequena demais: deixe ela em \"Gerenciado pelo sistema\" num SSD com uns 30 GB livres, feche o que pesa (navegador, gravação de tela) e reinicie o PC."),
                FixAction.VirtualMemory, Tr.T("AJUSTAR A MEMÓRIA VIRTUAL"));
        // o compilador de shaders (LLVM, do driver ou do port) ficou sem memória montando um shader
        if (t.Contains("llvm error: out of memory"))
            return new KnownProblem("sem_memoria", Tr.T("O PC ficou sem memória enquanto os shaders eram montados (o compilador de shaders precisa de bastante RAM + memória virtual nessa hora). Deixe a memória virtual em \"Gerenciado pelo sistema\" num SSD com uns 30 GB livres e feche o navegador, o Discord e o que mais pesar antes de jogar."),
                FixAction.VirtualMemory, Tr.T("AJUSTAR A MEMÓRIA VIRTUAL"));
        if (t.Contains("memory allocation of") || t.Contains("0x8007000e") || t.Contains("recursos de memória insuficientes")
            || t.Contains("out of memory") || t.Contains("e_outofmemory") || t.Contains("not enough memory"))
            return new KnownProblem("sem_memoria", Tr.T("O Windows ficou sem memória (RAM + memória virtual). Deixe a memória virtual em \"Gerenciado pelo sistema\" num SSD com uns 30 GB livres e feche o que pesa (navegador, gravação de tela) antes de jogar."),
                FixAction.VirtualMemory, Tr.T("AJUSTAR A MEMÓRIA VIRTUAL"));
        if (t.Contains("inside the victory source tree") || t.Contains("outside the repository") || t.Contains(".victory-root"))
            return new KnownProblem("codigo_fonte", Tr.T("Tem um arquivo .victory-root na pasta do jogo (veio do código-fonte de um port extraído ali), e os ports se recusam a gravar nessa pasta. Apagar esse arquivo resolve: ele é vazio."),
                FixAction.RemoveSourceMarker, Tr.T("APAGAR O ARQUIVO"));
        // Só o que diz que falta mesh shaders (ou o shader model 6.6) na placa. Antes era qualquer linha com "mesh shader":
        // o Darner escreve linhas normais assim no pré-compilar ("a wave reduction in a mesh shader", que é um shader
        // que ele não traduz, e até "host mesh shader support mesh=true"), e quem tinha uma RTX 5050 lia "Sua placa não
        // tem mesh shaders" (Discord, 04/12).
        // report #246 (RX 5600, sem mesh shaders): sem placa que sirva, o port abriu no desenhista de software do Windows
        // ("host GPU: Microsoft Basic Render Driver ... vram_mb=0") e caiu nele (d3d10warp.dll) montando os shaders
        if (t.Contains("host gpu: microsoft basic render driver") || t.Contains("at d3d10warp.dll+"))
        {
            if (GpuMeshChecked == "1")
                return new KnownProblem("placa_software", Tr.T("O port não conseguiu usar a sua placa de vídeo e abriu no desenhista de software do Windows (Microsoft Basic Render Driver), que não roda o jogo. Reinstale o driver da placa (o mais novo do site da NVIDIA ou da AMD) e reinicie o PC."));
            return new KnownProblem("placa_software", Tr.T("O port não achou na sua placa o que ele precisa (os mesh shaders do DirectX 12) e abriu no desenhista de software do Windows, que não roda o jogo. Isso acontece nas GeForce GTX 10 ou mais antigas e nas Radeon RX 5000 ou mais antigas: o Old Wolf foi feito para essas placas. Numa placa mais nova, reinstale o driver dela."),
                FixAction.ChangePort, Tr.T("TROCAR PARA O OLD WOLF")) { PortTarget = OldWolf.Key };
        }
        if (t.Contains("no d3d12 mesh shaders") || t.Contains("no mesh shaders") || t.Contains("no device with mesh shaders")
            || t.Contains("mesh shaders are not supported") || t.Contains("mesh shaders not supported") || t.Contains("mesh shader tier: not supported")
            || t.Contains("no shader model 6.6") || t.Contains("no sm 6.6") || t.Contains("shader model 6.6 is not supported")
            || t.Contains("shader model 6.6 not supported") || t.Contains("requires shader model 6.6"))
        {
            // o launcher já conferiu que a placa principal tem: o port deve ter ido para outra placa do PC
            if (GpuMeshChecked == "1")
                return new KnownProblem("mesh_outra_placa", Tr.T("O port disse que a placa de vídeo não tem mesh shaders, mas o launcher conferiu que a sua tem. Ele pode ter usado outra placa do PC (a integrada do processador, comum em notebooks). Mande um report pelo launcher com o log, para a gente ver qual placa ele escolheu."));
            return new KnownProblem("sem_mesh_shaders", Tr.T("Sua placa não tem mesh shaders (GeForce GTX 10 ou mais antiga, Radeon RX 5000 ou mais antiga): este port não desenha o mundo nela. O Old Wolf foi feito para essas placas, como a RX 580."),
                FixAction.ChangePort, Tr.T("TROCAR PARA O OLD WOLF"));
        }
        if (t.Contains("contém um vírus") || t.Contains("contains a virus") || t.Contains("software possivelmente indesejado")
            || t.Contains("potentially unwanted software") || t.Contains("0x800700e1")
            // Win32 225 (ERROR_VIRUS_INFECTED) ao abrir o programa do port: "An error occurred trying to start process ... (225)"
            || t.Contains("win32exception (225)") || t.Contains("(225):"))
            return new KnownProblem("antivirus", Tr.T("O antivírus (Windows Defender) bloqueou um arquivo do port: é um falso positivo comum em programas novos. Adicione a pasta do jogo e a pasta Temp\\LauncherDoRafa nas exclusões do antivírus e clique em TENTAR NOVAMENTE."),
                FixAction.Antivirus, Tr.T("ABRIR O ANTIVÍRUS"));
        // o port gravou um comando que a placa recusou e para o jogo ("a host command list did not close ... 0x80070057",
        // depois "host GPU failure"): visto no Donnie 0.1.9 e no sixmoon 1.2.5 (reports #33 a #37, 04/12). Sai sem código
        // de queda, e a partida entrava como "ok". O "host GPU failure: host GPU device removed" é outra coisa: a placa parou
        // (report #176, 15/12: VODKA v0.7.3 numa RTX 5070, aos 6 s, com a geração de quadros do DLSS): vai no driver_caiu
        if (t.Contains("command list did not close") || t.Contains("host gpu failure") && !t.Contains("device removed"))
            return new KnownProblem("comando_invalido", Tr.T("O port mandou para a placa de vídeo um comando que ela recusou e fechou o jogo (\"a host command list did not close\"). É uma falha do port, não do seu PC. Tente outra versão em VERSÕES ou outro port; mande um report com o log se acontecer sempre no mesmo lugar."),
                FixAction.Versions, Tr.T("TENTAR OUTRA VERSÃO"));
        if (t.Contains("dxgi_error_device_removed") || t.Contains("device removed") || t.Contains("0x887a0004") || t.Contains("0x887a0005")
            || t.Contains("0x887a0006") || t.Contains("device_hung") || t.Contains("0x887a0007"))
            return new KnownProblem("driver_caiu", Tr.T("A placa de vídeo parou de responder ao jogo (device removed). Pode ser esta versão do port: tente uma anterior em VERSÕES. Se continuar, atualize o driver de vídeo e tire overclock ou undervolt."),
                FixAction.Versions, Tr.T("TENTAR OUTRA VERSÃO"));
        // 0x80000003 nesses pontos: a conferência dos dados do jogo na abertura (arquivos .rpf cortados, de outra cópia ou
        // com blocos zerados): docs/crash-addresses.md do Victory. Visto no foxhound, no cool_fox e no Victory.
        // +0x1330a44 e +0x1330a4a: a descompactação (zlib) de um pedaço de .rpf que não bate (issue #4904 do VODKA; reports #327
        // e #328, 23/12: a mesma parada no larp e no VODKA, na hora de escolher o jogador)
        if (t.Contains("+0x1ce6e13") || t.Contains("+0x29defb1") || t.Contains("+0x1330a44") || t.Contains("+0x1330a4a"))
            return TorrentRepair.Available
                // o torrent do jogo confere cada pedaço de cada arquivo e baixa só os que não batem
                ? new KnownProblem("arquivos_jogo", Tr.T("O jogo parou ao conferir os próprios arquivos: algum arquivo .rpf da pasta do jogo está incompleto, zerado ou é de outra cópia. Clique em CONFERIR PELO TORRENT: o launcher confere todos os arquivos de dados, pedaço por pedaço, e baixa só os pedaços que não batem (nada é apagado). Ler tudo leva alguns minutos. Se o programa que baixou o jogo ainda estiver aberto, feche ele antes."),
                    FixAction.CheckGameTorrent, Tr.T("CONFERIR PELO TORRENT"))
                : new KnownProblem("arquivos_jogo", Tr.T("O jogo parou ao conferir os próprios arquivos: algum arquivo .rpf da pasta do jogo está incompleto, zerado ou é de outra cópia. Em SEU PC ESTÁ PRONTO? o launcher aponta quais: troque só esses, por arquivos da mesma cópia do jogo. Se o programa que baixou o jogo ainda estiver aberto, feche ele antes de jogar."),
                    FixAction.None, "");
        // 0x80000003 no primeiro segundo: o jogo não abriu o appdata0.rpf. Era a queda nº 1 do larp sem explicação (painel,
        // 06 a 08/12: 103 quedas em 94 PCs)
        if (t.Contains("+0x2237178") || t.Contains("+0x2237320"))
            return TorrentRepair.Available
                ? new KnownProblem("arquivos_jogo", Tr.T("O jogo parou logo ao abrir porque não conseguiu ler o appdata0.rpf: ele falta, está corrompido ou com outro nome (como \"appdata0 (1).rpf\"). Clique em CORRIGIR OS ARQUIVOS: o launcher confere ele pelo torrent do jogo e baixa só o que falta (uns 16 MB)."),
                    FixAction.RepairAppData, Tr.T("CORRIGIR OS ARQUIVOS"))
                : new KnownProblem("arquivos_jogo", Tr.T("O jogo parou logo ao abrir porque não conseguiu ler o appdata0.rpf: ele falta, está corrompido ou com outro nome (como \"appdata0 (1).rpf\"). Ele precisa estar na mesma pasta do game_scarlett_master.exe, junto com os outros .rpf."),
                    FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA"));
        if (t.Contains("+0x3e42541"))
            return TorrentRepair.Available
                ? new KnownProblem("arquivos_jogo", Tr.T("Falta um arquivo na pasta do jogo: data\\ttdb\\graphics\\ttdb_graphics.ttpf. Sem ele o jogo fecha logo depois da tela inicial. Clique em CORRIGIR OS ARQUIVOS: o launcher baixa pelo torrent do jogo só os arquivos que faltam."),
                    FixAction.RepairGameFiles, Tr.T("CORRIGIR OS ARQUIVOS"))
                : new KnownProblem("arquivos_jogo", Tr.T("Falta um arquivo na pasta do jogo: data\\ttdb\\graphics\\ttdb_graphics.ttpf. Sem ele o jogo fecha logo depois da tela inicial. A cópia do jogo está incompleta: copie a pasta de novo, inteira."),
                    FixAction.ChangeFolder, Tr.T("ESCOLHER OUTRA PASTA"));
        // 0x80000003 em +0x2219650 na abertura, a toda partida desde uma mudança de configuração: o perfil de console não
        // aguenta o tamanho de imagem escolhido (no Series S, a imagem de 1920x1080 do DLAA; docs/crash-addresses.md do
        // Victory e do Donnie). Report #14 do painel (Leila, 03/12): não abria mais desde o Alt+F4.
        // Com o jogo preparado com orçamentos maiores ("-p<hash>" no nome da imagem: o Donnie no Series X em 4K ou DLAA,
        // heap_budget.rs) a mesma parada é falta de memória do próprio jogo para essa imagem, não o Series S: 21 quedas
        // em 8 PCs no Donnie 0.1.6 (painel, 03/12), todas com a imagem "-p...". O conserto é o mesmo (voltar ao padrão).
        if (t.Contains("+0x2219650") && System.Text.RegularExpressions.Regex.IsMatch(t, @"-image-[0-9a-f]+-p[0-9a-f]+\.dll"))
            return new KnownProblem("tamanho_imagem", Tr.T("O jogo parou porque ficou sem memória para o tamanho de imagem escolhido (Series X em 4K ou DLAA). O launcher volta as configurações do port para o padrão e é só jogar de novo; depois, prefira 1440p ou o DLSS em Qualidade."),
                FixAction.SceneSize, Tr.T("CORRIGIR A IMAGEM"));
        if (t.Contains("+0x2219650"))
            return new KnownProblem("tamanho_imagem", Tr.T("O jogo parou na abertura porque o perfil de console não aguenta o tamanho de imagem escolhido (no Series S, a imagem 1920x1080 do DLAA). O launcher volta essa opção para 720p (ou as configurações do port para o padrão) e é só jogar de novo."),
                FixAction.SceneSize, Tr.T("CORRIGIR A IMAGEM"));
        // cool_fox: cai 2 a 3 s depois de abrir, logo depois de a placa recusar pipelines do jogo ("host pipeline refused ...
        // 0x80070057"), lendo um ponteiro nulo em +0xb5a5f8. Painel, 25/11 a 02/12: 73 quedas em 34 PCs, quase todas em
        // placas mais antigas ou mais fracas (GTX 1650/1660/1080 Ti, RX 580/5600 XT/6600M). É do port: o que resolve é outro port.
        if (t.Contains("+0xb5a5f8"))
            return new KnownProblem("port_placa", Tr.T("Este port caiu logo na abertura com a sua placa de vídeo (a placa recusou partes do jogo). Isso acontece no cool_fox com várias placas. Experimente outro port: o VIctory AMD ou o sixmoon nas AMD, o Victory NVIDIA ou o sixmoon nas NVIDIA."),
                FixAction.ChangePort, Tr.T("TROCAR DE PORT"));
        // 0xc0e90002 (STATUS_SYSTEM_INTEGRITY_POLICY_VIOLATION) ou o Win32 4551: o Controle Inteligente de Aplicativos (ou
        // uma política de controle de aplicativos) barrou a cópia do jogo que o port prepara (victory-image-....dll, sem
        // assinatura). Aparece como "Imagem Incorreta ... não foi projetado para ser executado no Windows".
        if (t.Contains("0xc0e90002") || t.Contains("c0e90002") || t.Contains("(4551)") || t.Contains("integrity policy"))
            return new KnownProblem("smart_app_control", Tr.T("O Windows bloqueou os arquivos que o port prepara para abrir o jogo (Controle Inteligente de Aplicativos): ele não deixa rodar arquivos novos sem assinatura digital, e os ports não têm. Para jogar, desligue em Segurança do Windows → Controle de aplicativos e do navegador → Controle Inteligente de Aplicativos. Atenção: desligado, ele só volta reinstalando o Windows."),
                FixAction.SmartAppControl, Tr.T("ABRIR A SEGURANÇA DO WINDOWS"));
        // códigos de saída do Windows sem linha no log (ideia do Kira Launcher, pente fino 18/12/2026)
        if (t.Contains("0xc000012d") || t.Contains("0xc0000017"))
            return new KnownProblem("sem_memoria", Tr.T("O Windows não tinha mais memória para dar ao jogo (RAM + memória virtual) e ele fechou. Aumente a memória virtual (16 a 32 GB, num SSD) e feche o que pesa (navegador, gravação de tela) antes de jogar."),
                FixAction.VirtualMemory, Tr.T("AJUSTAR A MEMÓRIA VIRTUAL"));
        if (t.Contains("0xc0000142") || t.Contains("0xc0000022"))
            return new KnownProblem("dll_bloqueada", Tr.T("O Windows não deixou um arquivo do port abrir (acesso negado ou a DLL não conseguiu iniciar). Quase sempre é o antivírus segurando o arquivo: adicione a pasta do jogo nas exclusões. Se continuar, instale o Visual C++ 2015-2022 (x64) da Microsoft."),
                FixAction.Antivirus, Tr.T("ABRIR O ANTIVÍRUS"));
        if (t.Contains("0xc0000135") || t.Contains("dll was not found") || t.Contains("não foi encontrad") || t.Contains("missing dll"))
            return new KnownProblem("arquivo_faltando", Tr.T("Falta um arquivo do port ou do jogo. Confira se a pasta do jogo está completa e clique em TENTAR NOVAMENTE para o launcher baixar o port de novo."));
        // report #184 (VODKA, 36 min): o jogo sumiu sem erro nenhum, e o resumo de memória do larp mostrava a memória
        // livre do PC (RAM + memória virtual) caindo de 12 GB para 2,4 GB: o Windows fecha o jogo quando ela acaba
        if (LastCommitFreeMb(t) is < 3072)
            return new KnownProblem("sem_memoria", Tr.T("O Windows ficou sem memória (RAM + memória virtual) e fechou o jogo: no fim, sobravam menos de 3 GB. Aumente a memória virtual (16 a 32 GB, num SSD) e feche o que pesa (navegador, gravação de tela) antes de jogar."),
                FixAction.VirtualMemory, Tr.T("AJUSTAR A MEMÓRIA VIRTUAL"));
        return null;
    }

    /// <summary>
    /// O relatório de queda que o próprio jogo grava (o Breakpad dele: data\7952987A\temp\&lt;exe&gt;-AAAAMMDD-HHMMSS-&lt;pid&gt;.crash.log,
    /// com o tempo de jogo, o quadro e a missão), o mais novo desde <paramref name="since"/>, dentro da pasta de dados do
    /// port (até 5 níveis). null = não tem. Ideia do TZ-VI Launcher (pente fino, 18/12/2026): vai junto no report.
    /// </summary>
    public static string? GameCrashReport(string? home, DateTime since)
    {
        if (string.IsNullOrWhiteSpace(home) || !Directory.Exists(home)) return null;
        try
        {
            var opts = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true };
            return new DirectoryInfo(home).EnumerateFiles("*.crash.log", opts)
                .Where(f => f.LastWriteTime >= since).OrderByDescending(f => f.LastWriteTime).FirstOrDefault()?.FullName;
        }
        catch { return null; }
    }

    /// <summary>O resumo de um relatório de queda do jogo: o tempo de jogo e a missão ("" = sem nada útil).</summary>
    public static string GameCrashSummary(string text)
    {
        string? Field(string key) => text.Replace("\r", "").Split('\n').Select(l => l.Trim())
            .FirstOrDefault(l => l.StartsWith(key, StringComparison.OrdinalIgnoreCase)) is { } l ? l[key.Length..].Trim() : null;
        var parts = new List<string>();
        if (Field("Game Running Time:") is { Length: > 0 } t) parts.Add("tempo de jogo " + t);
        if (Field("Current Mission Name:") is { Length: > 0 } m && m.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0] is var id && id != "0x0" && id != "0")
            parts.Add("missão " + m);
        return string.Join(" · ", parts);
    }

    /// <summary>A última memória livre do PC (RAM + memória virtual, MB) que o resumo de memória do larp escreveu.</summary>
    public static int? LastCommitFreeMb(string text)
    {
        var at = text.LastIndexOf("pc_commit_free_mb=", StringComparison.Ordinal);
        if (at < 0) return null;
        var digits = new string(text.AsSpan(at + "pc_commit_free_mb=".Length).ToArray().TakeWhile(char.IsAsciiDigit).ToArray());
        return int.TryParse(digits, out var mb) ? mb : null;
    }

    // ------------------------------------------------------------------ texto

    /// <summary>Tira o nome do usuário e do PC (aparecem nos caminhos: C:\Users\&lt;nome&gt;\...).</summary>
    public static string Redact(string text)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // a pasta do usuário escrita de três jeitos: C:\Users\nome, C:/Users/nome e C:\\Users\\nome (em JSON)
        // (as regras do Bundle.ps1 do Whiplash Launcher)
        if (profile.Length > 3)
            foreach (var form in new[] { profile.Replace("\\", "\\\\"), profile, profile.Replace('\\', '/') })
                text = text.Replace(form, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        // os nomes mais compridos primeiro: um nome que contém o outro não sobra pela metade
        foreach (var name in new[] { Environment.UserName, Environment.MachineName }.OrderByDescending(n => n.Length))
            if (name.Length >= 3)
                text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])", "<oculto>", RegexOptions.IgnoreCase);
        // as chaves de API do assistente de IA (guardadas no PC) nunca vão num relatório
        return IaPrivacy.StripSecrets(text);
    }

    /// <summary>O fim do log (o erro fica no fim), começando numa linha inteira. O jogo pode estar escrevendo nele.</summary>
    internal static string Tail(string path)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var start = Math.Max(0, s.Length - LogTailBytes);
            s.Seek(start, SeekOrigin.Begin);
            using var r = new StreamReader(s, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = r.ReadToEnd();
            if (start > 0 && text.IndexOf('\n') is var nl and >= 0) text = $"[... começo do log cortado ...]\n{text[(nl + 1)..]}";
            return text;
        }
        catch { return ""; }
    }

    // ------------------------------------------------------------------ logs dos ports

    /// <summary>O log mais novo de uma pasta de logs (*.log ou *.txt). null = não tem.</summary>
    public static string? NewestLog(string? dir)
    {
        try
        {
            if (dir is null || !Directory.Exists(dir)) return null;
            return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.TopDirectoryOnly)
                .Where(f => f.Extension.Equals(".log", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase))
                // o preparo dos shaders do Darner, que segue por trás depois de o jogo fechar: não é o log da partida
                .Where(f => !f.Name.EndsWith("-native-pipelines.log", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
        }
        catch { return null; }
    }

    /// <summary>
    /// O jeito como os ports da família do Victory (Rust) caem: "panicked at", "memory allocation of N bytes failed",
    /// exceção do Windows (0xC0000005...), breakpoint (0x80000003), driver que caiu. Devolve a linha do erro, ou null.
    /// </summary>
    public static string? CrashLine(string path)
    {
        var tail = Tail(path);
        if (tail.Length == 0) return null;
        string[] marks = ["panicked at", "memory allocation of", "stack overflow", "exception_access_violation", "0xc0000005",
                          "0x80000003", "0xc0000409", "fatal error", "unhandled exception", "device removed", "dxgi_error_device",
                          "host gpu failure", "command list did not close"];
        var lines = tail.Replace("\r", "").Split('\n');
        string? reporter = null;
        for (var i = lines.Length - 1; i >= 0 && i >= lines.Length - 400; i--)
        {
            var low = lines[i].ToLowerInvariant();
            // "first-chance exception": o programa trata e segue (o foxhound escreve; o ScriptHook VI do mod menu gera
            // de propósito ao ler memória protegida). Não é queda: contado assim, o foxhound aparecia com 15% de quedas.
            if (low.Contains("first-chance") || low.Contains("first chance")) continue;
            // report #243: o pânico ao compilar um pipeline o larp segura ("compilation panicked, marking this pipeline
            // failed", logo depois) e o jogo segue: não é a queda
            if (low.Contains("panicked at") && lines.Skip(i + 1).Take(6).Any(l => l.Contains("marking this pipeline failed", StringComparison.OrdinalIgnoreCase))) continue;
            // +0x22106e0: o relator de quedas do próprio jogo para aqui, um segundo depois da queda de verdade, que está
            // acima no log (reports #325 e #331, 23/12). Só vale se não houver outra
            if (low.Contains("unhandled exception 0x80000003") && low.Contains("+0x22106e0")) { reporter ??= lines[i].Trim(); continue; }
            if (reporter is not null && !low.Contains("unhandled exception")) continue;
            if (marks.Any(low.Contains)) return lines[i].Trim();
        }
        return reporter;
    }

    /// <summary>Código de saída de queda: exceção do Windows (0xC00000xx/0xC0000xxx), breakpoint, placa removida, abort.</summary>
    public static bool CrashExitCode(int code)
    {
        var u = unchecked((uint)code);
        return (u & 0xF0000000) == 0xC0000000 || u is 0x80000003 or 0x887A0005 or 0x887A0006 or 0x887A0007 or 3;
    }

    public static string ExitCodeText(int code)
    {
        var u = unchecked((uint)code);
        var what = u switch
        {
            0xC0000005 => "acesso inválido à memória",
            0xC0000094 => "divisão por zero",
            0xC0000409 => "estouro de pilha (stack buffer)",
            0xC00000FD => "estouro de pilha",
            0xC0000135 => "DLL faltando (Visual C++?)",
            0xC0000017 => "sem memória",
            0xC000012D => "limite de memória (RAM + memória virtual)",
            0xC000001D => "instrução inválida: processador sem AVX2/BMI2 ou parada do próprio port",
            0xC0000142 => "uma DLL não conseguiu iniciar",
            0xC0000022 => "acesso negado",
            0x80000003 => "breakpoint (assert do jogo)",
            0x887A0005 or 0x887A0006 or 0x887A0007 => "a placa de vídeo parou de responder (device removed)",
            3 => "abort",
            _ => "queda",
        };
        return $"O jogo saiu com o código 0x{u:X8} ({what}).";
    }

    /// <summary>
    /// A pessoa fechou a janela de preparo dos shaders do sixmoon 3 (play.rs, Ended::Stopped): não é queda nem "não abriu".
    /// No painel de 22/12, 6 das 24 "falhas" dele eram isto.
    /// </summary>
    public static bool StoppedByPlayer(string? line) =>
        line is not null && line.Contains("the preparation was stopped; what was done is kept", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Linha que é queda mesmo com o jogo saindo com 0: a placa caiu ou a memória acabou (o jogo pode fechar "limpo" depois
    /// disso). Um "panicked at" ou uma exceção perto do fechamento, com saída 0, foi tratada: o jogo seguiu ou fechou normal.
    /// </summary>
    public static bool HardCrash(string line)
    {
        var low = line.ToLowerInvariant();
        return low.Contains("device removed") || low.Contains("dxgi_error_device") || low.Contains("memory allocation of")
            || low.Contains("host gpu failure") || low.Contains("command list did not close"); // o port para ali (0x80070057)
    }

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
}
