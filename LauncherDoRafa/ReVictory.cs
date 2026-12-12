using System.Diagnostics;

namespace LauncherDoRafa;

/// <summary>
/// ReVIctory (github.com/ReTerryDavis/ReVIctory): fork do VIctory feito para placas AMD RDNA 4 (RX 9070 XT), que mira
/// 30 fps firmes, com FSR 4 ou 3.1, geração de quadros e ray tracing. Código aberto (GPL-3.0). Não publica o programa
/// pronto: o workflow build-revictory.yml compila o victory.exe e publica aqui como "revictory-v&lt;data&gt;-&lt;commit&gt;",
/// com a pasta fidelityfx (as DLLs da AMD, MIT) ao lado. Fica em &lt;pasta do jogo&gt;\revictory (o victory.exe dele não
/// encosta no do Victory NVIDIA).
///
/// O victory.exe sem argumentos abre o launcher dele; com argumentos é a mesma engine do Victory:
///   run "&lt;jogo&gt;\game_scarlett_master.exe" --execute [--console series-s]   (JOGAR)
///   shaders / warm --used                                                   (PRÉ-COMPILAR)
/// As opções são variáveis VICTORY_*: o Launcher do Rafa monta as mesmas que o launcher dele monta para cada escolha
/// (apps/victory/src/launcher/choices.rs, igual ao scripts\play.ps1). Saves, cache e logs ficam em
/// %LOCALAPPDATA%\revictory, os mesmos do launcher dele.
/// </summary>
public static class ReVictory
{
    public const string Folder = "revictory";
    public const string ExeName = "victory.exe";

    /// <summary>A pasta dele: %LOCALAPPDATA%\revictory (a mesma do launcher dele).</summary>
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "revictory");
    public static string DataDir => Path.Combine(Home, "data");
    public static string CacheDir => Path.Combine(Home, "cache");
    public static string LogDir => Path.Combine(Home, "logs");

    /// <summary>O victory.exe instalado (o que o launcher guardou ao instalar, ou procurado na pasta).</summary>
    public static string? Exe(string game, string? installedExe)
    {
        if (installedExe is { Length: > 0 } && File.Exists(Path.Combine(game, installedExe))) return Path.Combine(game, installedExe);
        var root = Path.Combine(game, Folder);
        try
        {
            if (!Directory.Exists(root)) return null;
            return Directory.EnumerateFiles(root, ExeName, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3 })
                .OrderBy(f => f.Length).FirstOrDefault();
        }
        catch { return null; }
    }

    // ---- as opções do CONFIGURAR (guardadas no launcher; viram as variáveis VICTORY_* a cada JOGAR)

    private static readonly (string, string)[] OffOn = [("", "Desligado"), ("1", "Ligado")];

    private static readonly (string, string)[] OnRecommended = [("", "Ligado (recomendado)"), ("0", "Desligado")];

    /// <summary>
    /// As mesmas abas da janela dele (GRAPHICS, PERFORMANCE e GAME &amp; TOOLS), com os padrões do launcher dele: o que
    /// fica vazio é o padrão dele, e alguns mudam pela placa (numa NVIDIA ele liga DLSS, geração de quadros do DLSS 2x,
    /// FSR 3.1 e a memória no lugar desligada; numa AMD, FSR 4 e a memória no lugar em Janelas).
    /// </summary>
    public static readonly VictoryOption[] Options =
    [
        new("REV_FSR", "Upscaler (FSR ou DLSS)", "O upscaler no lugar do do jogo, até 4K. Qualidade parte de 1440p, Desempenho de 1080p; Nativo é sem reduzir (só o antisserrilhado). Os perfis mais baixos aliviam a placa, não o processador. Numa NVIDIA, com o DLSS ligado, é o DLSS que faz.",
            [("", "Desligado (o do jogo)"), ("native", "Nativo"), ("quality", "Qualidade"), ("balanced", "Equilibrado"), ("performance", "Desempenho"), ("ultra-performance", "Ultra desempenho")], Section: "IMAGEM"),
        new("REV_FSR_VERSION", "Versão do FSR", "FSR 4 nas placas que têm (RX 9000); nas outras, o FSR 3.1. O padrão é pela placa: FSR 4 na AMD, 3.1 na NVIDIA. Dá para trocar no jogo (F1).",
            [("", "Pela placa (padrão)"), ("4", "FSR 4"), ("3", "FSR 3.1")]),
        new("REV_DLSS", "DLSS (só NVIDIA)", "Numa placa NVIDIA, o DLSS no lugar do FSR (com o upscaler ligado). Nas outras placas não faz nada.", OnRecommended),
        new("REV_FRAMEGEN", "Geração de quadros", "Quadros feitos entre os do jogo. Precisa do upscaler ligado. Dá para trocar no jogo (F1).", OffOn),
        new("REV_DLSS_FG", "Geração de quadros do DLSS (só NVIDIA)", "Numa placa NVIDIA, com a geração de quadros ligada, a do DLSS no lugar da do FSR: quantos quadros por quadro do jogo.",
            [("", "2x (padrão)"), ("3", "3x"), ("4", "4x"), ("5", "5x"), ("6", "6x"), ("0", "Desligada (a do FSR)")]),
        new("REV_FRAMEGEN_3", "Geração de quadros feita pelo", "A do FSR 4 deixa menos rastro; a do FSR 3.1 é para placas sem o FSR 4. O padrão é pela placa: FSR 4 na AMD, 3.1 na NVIDIA.",
            [("", "Pela placa (padrão)"), ("0", "FSR 4"), ("1", "FSR 3.1")]),
        new("REV_CAP", "Limite de FPS", "O ritmo do jogo. 30 é o original e o mais firme (o padrão dele). Dá para trocar no jogo (F1).",
            [("", "30 (padrão)"), ("25.000", "40"), ("16.667", "60"), ("0.000", "Sem limite")]),
        new("REV_OUTPUT", "Resolução de saída", "O tamanho da imagem que o jogo entrega (o padrão é 4K). Nas telas que não são 16:9 ele já liga o modo ultrawide. No perfil Series S fica em 1920x1080 no máximo.",
            [("", "3840x2160 (4K, padrão)"), ("native", "A do monitor"), ("1280x720", "1280x720 (720p)"), ("1920x1080", "1920x1080 (1080p)"), ("2560x1440", "2560x1440 (1440p)"),
             ("1920x1200", "1920x1200 (16:10)"), ("2560x1600", "2560x1600 (16:10)"), ("2560x1080", "2560x1080 (21:9)"), ("3440x1440", "3440x1440 (21:9)"),
             ("3840x1600", "3840x1600 (21:9)"), ("3840x1080", "3840x1080 (32:9)"), ("5120x1440", "5120x1440 (32:9)"), ("5120x2160", "5120x2160 (21:9 5K2K)")]),
        new("REV_ULTRAWIDE", "Modo ultrawide", "A imagem mais larga, para telas 21:9 e 32:9. Liga sozinho quando a resolução de saída não é 16:9.", OffOn),
        new("REV_SERIES_S", "Perfil do console", "O console que o jogo acha que é: ele escolhe a resolução e a memória por isso. Series X (o padrão) tem mais detalhe; Series S é mais leve.",
            [("", "Series X (padrão)"), ("1", "Series S (mais leve)")]),
        new("REV_BORDERLESS", "Tela cheia sem borda", "A imagem na tela inteira, sem a moldura da janela.", OffOn),
        new("REV_HDR", "HDR", "HDR10 quando o Windows está com o HDR ligado no monitor (sozinho: sem HDR no Windows, fica a imagem de sempre).", OnRecommended),
        new("REV_HDR_PEAK", "Brilho máximo do HDR", "O pico de brilho que o jogo mira. O padrão é o que o monitor informa; nos OLED às vezes vale escolher.",
            [("", "O do monitor (padrão)"), ("400", "400 nits"), ("600", "600 nits"), ("800", "800 nits"), ("1000", "1000 nits"), ("1500", "1500 nits"), ("2000", "2000 nits"), ("4000", "4000 nits")], "REV_HDR", ""),
        new("REV_RT", "Ray tracing do jogo", "A luz indireta do próprio jogo, com ray tracing pela placa: interiores mais bem iluminados, uns um terço mais lento.", OffOn),
        new("REV_PCQ", "Qualidade de PC", "Sombras, volumétricos e água acima dos do console, e menos objetos cortados à distância.", OnRecommended),
        new("REV_PERF", "Modo desempenho", "Começa com o preset Baixo do jogo (o mais leve) e deixa mudar a qualidade no menu F1. Recomendado.", OnRecommended),
        new("REV_SKIP_INTRO", "Pular a abertura", "Pula só o vídeo de abertura em 4K (as cenas do jogo, as TVs, as ligações e os fundos do menu continuam).", OffOn),
        new("REV_FAST", "Renderizador rápido", "As opções do renderizador medidas para ganhar tempo. Recomendado.", OnRecommended, Section: "DESEMPENHO"),
        new("REV_STREAM", "Limites de streaming maiores", "Os limites de streaming do jogo acima dos do console. Recomendado.", OnRecommended),
        new("REV_SOFT", "Tabela de páginas por software", "O streaming por uma tabela de páginas dele: sem travadas dirigindo. Recomendado.", OnRecommended),
        new("REV_GPU_OPT", "Otimizações extras da placa", "Junta mais barreiras, buffers menores na memória da placa, shaders mais rápidos (FP16, matemática rápida) e, sem ray tracing, o preset sem RT. Ao mudar, pede PRÉ-COMPILAR de novo.", OnRecommended),
        new("REV_INPLACE", "Memória no lugar", "Mostra a memória do jogo direto para a placa em vez de copiar. Reserva até 4 GB de RAM logo na abertura. O padrão é pela placa: Janelas na AMD, desligada na NVIDIA.",
            [("", "Pela placa (padrão)"), ("0", "Desligada"), ("1", "Janelas"), ("2", "Janelas e buffers")]),
        new("REV_THREADS", "Linhas de trabalho", "Quantas linhas traduzem os comandos para a placa e atualizam as cópias. Automático deixa o jogo escolher pelos núcleos do processador.",
            [("", "Automático"), ("low", "Poucas"), ("medium", "Médio"), ("high", "Muitas"), ("max", "Máximo")]),
        new("REV_SAFE", "Modo seguro", "Desliga os jeitos novos e mais rápidos (o SAFE SETTINGS da janela dele): a primeira coisa a tentar quando algo dá errado.", OffOn),
        new("REV_KBM", "Mouse e teclado", "Mouse e teclado do jeito do PC: câmera direta no mouse, dirigir no teclado e a câmera do carro que volta sozinha. Desligado, só o controle mexe no jogo.", OnRecommended, Section: "CONTROLE"),
        new("REV_PROMPTS", "Botões na tela", "Os botões que o jogo mostra. Automático troca pelo último que você usou (controle ou teclado).",
            [("", "Automático (padrão)"), ("xbox", "Xbox"), ("playstation", "PlayStation"), ("keyboard", "Teclado")]),
        new("REV_YOUTUBE", "YouTube no celular do jogo", "Um app de YouTube no celular do personagem (o do ReVIctory).", OffOn),
    ];

    public static Dictionary<string, string> Current(Settings s) =>
        Options.ToDictionary(o => o.Var, o => s.ReVictoryOptions.GetValueOrDefault(o.Var, ""));

    // ---- as variáveis de cada escolha (as mesmas do choices.rs do launcher dele, v0.10.0)

    private static readonly (string, string)[] Base =
    [
        ("VICTORY_TEXTURE_NO_WAIT", "1"), ("VICTORY_RELAY_COPY", "1"), ("VICTORY_AMBIENT", "0.8"), ("VICTORY_FRAME_INTERVAL_MS", "33.333"),
    ];
    private static readonly (string, string)[] Safe = [("VICTORY_UNDER_WIDE", "0"), ("VICTORY_LAND_ECHO", "0")];
    private static readonly (string, string)[] NotSafe = [("VICTORY_THIN", "1"), ("VICTORY_JOIN_PARTS", "8"), ("VICTORY_UPLOAD_AHEAD", "1")];
    private static readonly (string, string)[] PcQuality =
    [
        ("VICTORY_TITLE_QUALITY", "directionalShadowQuality=1,localShadowQuality=1,volumetricsQuality=2,volumetricsRaymarchQuality=0,waterQuality=2,decalQuality=1,computeScratchQuality=1"),
        ("VICTORY_SMALL_CULL", "1.35"), ("VICTORY_LOD_SCALE", "0.85"),
    ];
    private static readonly (string, string)[] Fast =
    [
        ("VICTORY_PORT_GUARD", "1"), ("VICTORY_PORT_JOURNAL", "1"), ("VICTORY_PORT_DESCRIPTORS", "1"), ("VICTORY_PORT_CONSTANTS", "1"),
        ("VICTORY_CARD_BUFFERS_MIN_KB", "1024"), ("VICTORY_UP_QUEUE", "1"), ("VICTORY_JOIN_BARRIERS", "1"), ("VICTORY_WIDE_SPIN", "200"),
        ("VICTORY_PLACED_ORDER", "1"), ("VICTORY_GPU_ONLY", "1"), ("VICTORY_ASYNC_ALIAS", "1"),
        ("VICTORY_PIPELINE_WAIT_MS", "5"), ("VICTORY_PIPELINE_BOOK", "1"), ("VICTORY_PICKED_WRITES", "2"),
        ("VICTORY_PRECISE_BARRIERS", "1"), ("VICTORY_TITLE_CBV_ALIGN", "256"), ("VICTORY_TITLE_RING_PAGES", "64"), ("VICTORY_TITLE_PUMP_RETIRE", "1"),
        ("VICTORY_TITLE_PUMP_POLL", "1"), ("VICTORY_TITLE_PUMP_WAIT_US", "1500"), ("VICTORY_TITLE_POLL_MID", "1"), ("VICTORY_SEND_STAGE", "1"),
        ("VICTORY_TITLE_SUBMIT_MERGE", "1"),
    ];
    private static readonly (string, string)[] FastSoft = [("VICTORY_INDIRECT_BATCH_WIDE", "1"), ("VICTORY_CLAMP_SCAN", "1"), ("VICTORY_JOIN_SEND", "1")];
    private static readonly (string, string)[] Stream = [("VICTORY_TITLE_STREAM_RING", "32"), ("VICTORY_TITLE_TEX_JOB_CAPS", "2")];
    private static readonly (string, string)[] Soft = [("VICTORY_SOFT_PAGES", "1"), ("VICTORY_SOFT_TITLE_MAPS", "2"), ("VICTORY_SOFT_WRITE_PAGES", "1")];

    private static readonly (string, string)[] GpuOpt =
    [
        ("VICTORY_JOIN_BARRIERS_MORE", "1"), ("VICTORY_JOIN_CLAMP_BARRIERS", "1"), ("VICTORY_TARGET_BARRIERS", "1"),
        ("VICTORY_CARD_BUFFERS_MIN_KB", "256"), ("VICTORY_LEGACY_MUL", "data"), ("VICTORY_SUBMIT_PREP", "full"),
        ("VICTORY_PORT_CBV", "1"), ("VICTORY_WINDOWS_BAR_MB", "1024"), ("VICTORY_SHADER_OPT", "255"), ("VICTORY_FAST_MATH", "1"),
        ("VICTORY_NATIVE_FP16", "1"), ("VICTORY_MESH_SPLIT", "0"), ("VICTORY_JOIN_BORROW", "1"), ("VICTORY_RECOMP", "2"),
    ];

    /// <summary>O modo NVIDIA dele (ligado sozinho pela placa: o launcher dele não deixa escolher).</summary>
    private static readonly (string, string)[] Nvidia =
    [
        ("VICTORY_NVIDIA", "1"), ("VICTORY_MESH_SPLIT", "1"), ("VICTORY_PORT_CBV", "0"), ("VICTORY_PORT_CONSTANTS", "0"),
        ("VICTORY_SUBMIT_PREP", "0"), ("VICTORY_RELAY_COPY", "0"), ("VICTORY_TITLE_CBV_ALIGN", "all"), ("VICTORY_TITLE_RING_PAGES", "96"),
        ("VICTORY_CARD_BUFFERS_MIN_KB", "64"), ("VICTORY_CARD_BUFFERS_MB", "1536"), ("VICTORY_CARD_WINDOWS_MB", "0"), ("VICTORY_RIPE_BLOCKS", "0"),
        ("VICTORY_SYNC_FINE", "1"), ("VICTORY_WC_NO_BACK", "1"), ("VICTORY_WC_NO_BACK_MIN_KB", "1024"), ("VICTORY_NONCOHERENT_NO_BACK", "1"),
        ("VICTORY_LEAVE_OUT", "02384a60fda6f2d0,731a39171b568298"), ("VICTORY_FRAMEGEN_VERSION", "3"),
    ];

    /// <summary>Se a placa é NVIDIA (o launcher dele liga o modo NVIDIA e os padrões dela por isso).</summary>
    public static bool NvidiaCard(string gpu)
    {
        var cards = gpu.Split(" | ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return cards.Any(c => c.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            && !cards.Any(c => c.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || c.StartsWith("AMD", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// As linhas de trabalho (thin, wide) de cada perfil pelo número de núcleos (o threads_for do launcher dele). No
    /// Automático o thin é nulo: o jogo escolhe sozinho e só o wide vai.
    /// </summary>
    public static (int? Thin, int Wide) Threads(int logical, string profile = "")
    {
        var n = Math.Max(logical, 2);
        return profile switch
        {
            "low" => (Math.Clamp(n * 3 / 8, 2, 8), Math.Clamp(n / 5, 1, 4)),
            "medium" => (Math.Clamp(n / 2, 3, 12), Math.Clamp(n / 4, 2, 6)),
            "high" => (Math.Clamp(n * 3 / 4, 4, 24), Math.Clamp(n * 3 / 8, 2, 10)),
            "max" => (Math.Clamp(n, 4, 32), Math.Clamp(n / 2, 2, 12)),
            _ => (null, Math.Clamp(n / 3, 2, 10)),
        };
    }

    private static readonly string[] Profiles = ["native", "quality", "balanced", "performance", "ultra-performance"];

    private static (int W, int H)? Size(string s) =>
        s.Split('x') is [var a, var b] && int.TryParse(a, out var w) && int.TryParse(b, out var h) ? (w, h) : null;

    /// <summary>As variáveis com a placa desta máquina.</summary>
    public static Dictionary<string, string> Env(IReadOnlyDictionary<string, string> o) => Env(o, NvidiaCard(GpuInfo.Current), Environment.ProcessorCount);

    /// <summary>
    /// As variáveis de uma partida (e do PRÉ-COMPILAR, que leva as mesmas: a chave do cache depende delas), na mesma
    /// ordem do Choices::settings do launcher dele. Rápido, streaming, páginas por software, otimizações da placa, HDR,
    /// qualidade de PC, modo desempenho e mouse e teclado vêm ligados (o padrão dele).
    /// </summary>
    public static Dictionary<string, string> Env(IReadOnlyDictionary<string, string> o, bool nvidia, int logical)
    {
        string V(string k) => o.GetValueOrDefault(k, "");
        bool On(string k) => V(k) != "0"; // os que vêm ligados (um "1" de antes também liga)
        var forceSafe = V("REV_SAFE") == "1"; // o SAFE SETTINGS dele: desliga os quatro
        var fast = !forceSafe && On("REV_FAST");
        var stream = !forceSafe && On("REV_STREAM");
        var soft = !forceSafe && On("REV_SOFT");
        var gpuOpt = !forceSafe && On("REV_GPU_OPT");
        var safe = !fast && !stream && !soft && !gpuOpt;
        var rt = V("REV_RT") == "1";
        var hdr = On("REV_HDR");
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Put((string, string)[] set) { foreach (var (k, v) in set) env[k] = v; }
        Put(Base);
        Put(safe ? Safe : NotSafe);
        if (rt) env["VICTORY_HW_RT"] = "1";
        if (On("REV_PCQ")) Put(PcQuality);
        if (V("REV_BORDERLESS") == "1") env["VICTORY_BORDERLESS"] = "1";
        if (hdr) env["VICTORY_HDR10"] = "auto";
        if (V("REV_SKIP_INTRO") == "1") env["VICTORY_SKIP_BINK"] = "intro";
        if (fast) { Put(Fast); if (soft) Put(FastSoft); }
        if (stream) Put(Stream);
        if (soft) Put(Soft);
        if (gpuOpt) { Put(GpuOpt); if (!rt) env["VICTORY_RT_PRESET"] = "nort"; }
        if (nvidia) Put(Nvidia); else env["VICTORY_NVIDIA"] = "0";

        var fsr = Profiles.Contains(V("REV_FSR")) ? V("REV_FSR") : null;
        var framegen = V("REV_FRAMEGEN") == "1";
        var dlssFg = !nvidia ? 0 : V("REV_DLSS_FG") switch { "" => 2, "0" => 0, var x => int.TryParse(x, out var m) ? Math.Clamp(m, 2, 6) : 2 };
        var dlss = nvidia && On("REV_DLSS");
        var dlssFgOn = nvidia && framegen && fsr is not null && dlssFg >= 2;
        var dlssOn = nvidia && fsr is not null && (dlss || dlssFgOn);
        var fsrFgOn = framegen && fsr is not null && !dlssFgOn;
        env["VICTORY_DLSS"] = dlssOn ? "1" : "0";
        if (dlssFgOn) { env["VICTORY_DLSS_FRAMEGEN"] = "1"; env["VICTORY_FSR_FRAMEGEN"] = "0"; }
        else env["VICTORY_DLSS_FRAMEGEN"] = "0";
        if (fsrFgOn) env["VICTORY_FSR_FRAMEGEN"] = "1";
        if (fast)
        {
            var (thin, wide) = Threads(logical, V("REV_THREADS"));
            if (thin is { } t) env["VICTORY_THIN_THREADS"] = t.ToString();
            env["VICTORY_WIDE_THREADS"] = wide.ToString();
        }
        var inplace = V("REV_INPLACE") switch { "0" => "0", "1" => "1", "2" => "2", _ => nvidia ? "0" : "1" };
        if (inplace != "0") env["VICTORY_INPLACE"] = inplace;
        env["VICTORY_FSR_4K"] = fsr ?? "0";
        var fsr4 = V("REV_FSR_VERSION") switch { "4" => true, "3" => false, _ => !nvidia };
        env["VICTORY_FSR_VERSION"] = fsr4 ? "4" : "3";
        if (!fsrFgOn) env["VICTORY_FSR_FRAMEGEN"] = "0";
        if (dlssFgOn) env["VICTORY_DLSS_FG_MULT"] = dlssFg.ToString();
        if (V("REV_FRAMEGEN_3") switch { "1" => true, "0" => false, _ => nvidia }) env["VICTORY_FRAMEGEN_VERSION"] = "3";
        env["VICTORY_PROMPTS"] = V("REV_PROMPTS") switch { "xbox" => "", "playstation" => "playstation", "keyboard" => "keyboard", _ => "auto" };
        if (env["VICTORY_PROMPTS"].Length == 0) env.Remove("VICTORY_PROMPTS");
        if (On("REV_KBM"))
        {
            env["VICTORY_KBM_GTA"] = "1"; env["VICTORY_MOUSE_CAMERA"] = "direct"; env["VICTORY_MOUSE_RAW"] = "1";
            env["VICTORY_KEYBOARD_DRIVING"] = "1"; env["VICTORY_VEHICLE_AUTO_CENTER"] = "auto";
        }
        if (V("REV_YOUTUBE") == "1") env["VICTORY_PHONE_YOUTUBE"] = "1";
        if (hdr && V("REV_HDR_PEAK") is "400" or "600" or "800" or "1000" or "1500" or "2000" or "4000") env["VICTORY_HDR_MAX_NITS"] = V("REV_HDR_PEAK");
        var output = V("REV_OUTPUT").Trim();
        var outSize = Size(output);
        if (output.Length > 0 && (output.Equals("native", StringComparison.OrdinalIgnoreCase) || outSize is not null) && output != "3840x2160")
            env["VICTORY_OUTPUT"] = output;
        var seriesS = V("REV_SERIES_S") == "1";
        // O Series S só começa no tamanho do console: o padrão (4K), o do monitor e os acima de 1080p viram 1920x1080
        var clampS = seriesS && (outSize is null || outSize.Value.W > 1920 || outSize.Value.H > 1080);
        var eff = clampS ? (1920, 1080) : outSize ?? (3840, 2160);
        if (V("REV_ULTRAWIDE") == "1" || Math.Abs((double)eff.Item1 / eff.Item2 - 16.0 / 9.0) > 0.02) env["VICTORY_ULTRAWIDE"] = "1";
        env["VICTORY_FRAME_INTERVAL_MS"] = V("REV_CAP") is "25.000" or "16.667" or "0.000" ? V("REV_CAP") : "33.333";
        if (clampS) env["VICTORY_OUTPUT"] = "1920x1080";
        if (On("REV_PERF")) { env.Remove("VICTORY_TITLE_QUALITY"); env["VICTORY_PERFORMANCE_MODE"] = "1"; }
        return env;
    }

    /// <summary>As variáveis de sempre (pastas) e as das escolhas, num processo do victory.exe dele.</summary>
    private static ProcessStartInfo With(ProcessStartInfo psi, string exe, string game, IReadOnlyDictionary<string, string> o)
    {
        PortEnv.Clean(psi, "revictory"); // nada de VICTORY_* de fora (nem a VICTORY_HOME do Victory NVIDIA)
        psi.Environment["VICTORY_GAME_DIR"] = game.TrimEnd('\\', '/');
        // as DLLs do FSR (a pasta fidelityfx que o workflow põe ao lado do victory.exe)
        var ffx = Path.Combine(Path.GetDirectoryName(exe)!, "fidelityfx");
        if (File.Exists(Path.Combine(ffx, "amd_fidelityfx_upscaler_dx12.dll"))) psi.Environment["VICTORY_FIDELITYFX_DIR"] = ffx;
        foreach (var (k, v) in Env(o)) psi.Environment[k] = v;
        return psi;
    }

    /// <summary>JOGAR: "run" com as escolhas, o log em %LOCALAPPDATA%\revictory\logs (como o launcher dele).</summary>
    public static ProcessStartInfo PlayInfo(string exe, string game, IReadOnlyDictionary<string, string> o)
    {
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("run");
        psi.ArgumentList.Add(Path.Combine(game.TrimEnd('\\', '/'), "game_scarlett_master.exe"));
        psi.ArgumentList.Add("--execute");
        if (o.GetValueOrDefault("REV_SERIES_S") == "1") { psi.ArgumentList.Add("--console"); psi.ArgumentList.Add("series-s"); }
        With(psi, exe, game, o);
        Directory.CreateDirectory(LogDir);
        psi.Environment["VICTORY_LOG_FILE"] = Path.Combine(LogDir, $"play-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        return psi;
    }

    /// <summary>
    /// PRÉ-COMPILAR dentro do launcher: "shaders" (traduz os shaders do jogo) e "warm --used" (monta os pipelines das
    /// partidas anteriores), com as mesmas variáveis do JOGAR. Escrevem o progresso no formato do Victory.
    /// </summary>
    public static ProcessStartInfo[] PreloadSteps(string exe, string game, IReadOnlyDictionary<string, string> o)
    {
        var jobs = Math.Min(Math.Max(1, Environment.ProcessorCount / 2), PreloadGuard.Jobs()).ToString(); // pela RAM também
        // O "warm" desta versão do ReVIctory abre os arquivos de <cache>\pipelines sem criar a pasta: num PC que nunca
        // jogou, ela não existe e ele para com "os error 3" (o caminho não existe) depois de traduzir tudo. As versões
        // mais novas da família criam ("a first preload on a PC no run has written pipelines down on yet").
        try { Directory.CreateDirectory(Path.Combine(CacheDir, "pipelines")); } catch { /* sem a pasta, o warm diz por quê */ }
        ProcessStartInfo Step(params string[] args)
        {
            var psi = ShaderPreload.Embedded(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)! });
            foreach (var a in args) psi.ArgumentList.Add(a);
            return With(psi, exe, game, o);
        }
        return [Step("shaders", "--jobs", jobs), Step("warm", "--used", "--jobs", jobs)];
    }

    /// <summary>As opções principais (para o painel ligar FPS e configuração).</summary>
    public static Dictionary<string, string> MainSettings(Settings s) =>
        Current(s).ToDictionary(p => p.Key, p => p.Value.Length > 0 ? p.Value : "padrão");
}
