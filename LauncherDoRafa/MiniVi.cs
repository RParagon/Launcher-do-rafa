using System.Diagnostics;

namespace LauncherDoRafa;

/// <summary>
/// MiniXS (github.com/Androtim/MiniXS), o antigo MiniVI. Até a v2026.12.04 era um fork do VIctory NVIDIA; a v2 foi refeita
/// sobre o larp (larpcity/larp), com o foco de sempre: pouca memória de vídeo e de RAM, para placas de 8 a 16 GB, NVIDIA e
/// AMD. Código aberto (GPL-3.0-or-later). A chave do port no launcher continua "minivi" (saves, estatísticas e
/// escolhas de quem já usa), só o nome na tela mudou.
///
/// O workflow build-minivi.yml compila o MiniXS.exe do código publicado (a versão estável mais nova deles, como o README
/// ensina) e publica aqui como "minixs-&lt;tag deles&gt;", com o D3D12Core.dll do Agility SDK 1.620.2 (pasta D3D12, que ele
/// exige) e as DLLs do FSR da AMD (pasta fidelityfx), conferidas pelos mesmos hashes dos scripts deles. O prefixo é novo
/// porque as tags antigas (v2026.12.04.10) contariam como mais novas que a v2.1.0. Fica em &lt;pasta do jogo&gt;\minivi.
///
/// O launcher abre o MiniXS.exe direto, como o README deles ensina:
///   play "&lt;jogo&gt;\game_scarlett_master.exe" [--series-s] [--res R] [--dlss M] [--framegen N] [--fg-type T] [--fps N] [--stream-budget MB]
/// O victory-settings.txt do MiniVI não é mais lido. As escolhas do jogo ficam no menu F10 (ou F1) dele; o que está no
/// CONFIGURAR do launcher vai na linha de comando e vale mais. Vazio = não manda nada: fica o do menu.
/// Não tem pré-compilação separada no launcher: como o larp, ele monta os shaders na primeira partida.
///
/// Saves, cache, logs e o Streamline continuam em %LOCALAPPDATA%\victory-minivi.
/// </summary>
public static class MiniVi
{
    public const string Key = "minivi";
    public const string Folder = "minivi";
    public const string ExeName = "MiniXS.exe";

    /// <summary>A pasta dele: %LOCALAPPDATA%\victory-minivi (VICTORY_HOME).</summary>
    public const string HomeFolder = "victory-minivi";
    /// <summary>A escolhida em PASTAS, ou %LOCALAPPDATA%\victory-minivi.</summary>
    public static string Home => PortData.ChosenOr(Key, DefaultHome);
    public static string DefaultHome => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), HomeFolder);
    public static string DataDir => Path.Combine(Home, "data");
    /// <summary>O cache da v2. O da versão antiga (a pasta "cache") não serve nela: o DropOldCache apaga.</summary>
    public static string CacheDir => Path.Combine(Home, "cache-minixs");
    /// <summary>O log de cada partida (minivi-play-&lt;hora&gt;.log: o nome não mudou).</summary>
    public static string LogDir => Path.Combine(Home, "logs");
    public const string LogPattern = "minivi-play-*.log";

    /// <summary>O MiniXS.exe instalado (o que o launcher guardou ao instalar, ou procurado na pasta). O MiniVI.exe antigo não conta.</summary>
    public static string? Exe(string game, string? installedExe)
    {
        if (installedExe is { Length: > 0 } && Path.GetFileName(installedExe).Equals(ExeName, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(game, installedExe))) return Path.Combine(game, installedExe);
        var root = Path.Combine(game, Folder);
        try
        {
            if (!Directory.Exists(root)) return null;
            return Directory.EnumerateFiles(root, ExeName, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, MatchCasing = MatchCasing.CaseInsensitive })
                .OrderBy(f => f.Length).FirstOrDefault();
        }
        catch { return null; }
    }

    // ---- as opções do CONFIGURAR (a linha de comando do "play")

    public static readonly VictoryOption[] Options =
    [
        new("MX_CONSOLE", "Perfil do console", "O Series S pede menos da placa: é o que os autores recomendam até 12 GB. O Series X tem mais detalhe e usa bem mais memória de vídeo. No automático, o launcher escolhe pela memória da sua placa.",
            [("", "Automático (pela placa)"), ("x", "Series X"), ("s", "Series S (mais leve)")], Section: "IMAGEM"),
        new("MX_RES", "Resolução", "Só no Series X: o tamanho da imagem. 1080p → 1440p desenha em 1080p e mostra em 1440p (mais leve). 4K pesa bem mais e usa muito mais memória de vídeo.",
            [("", "A do menu F10 (padrão)"), ("4k", "4K"), ("1440p", "1440p"), ("1080to1440", "1080p → 1440p"), ("1080p", "1080p")], OnlyWhenVar: "MX_CONSOLE", OnlyWhenValue: "x"),
        new("MX_DLSS", "DLSS ou FSR", "Desenha menor e aumenta a imagem com o DLSS (só nas RTX; o launcher baixa os arquivos da NVIDIA quando precisa) ou com o FSR da AMD (qualquer placa). Se escolher aqui, vale mais que o menu F10 do jogo.",
            [("", "O do menu F10 (padrão)"), ("dlaa", "DLAA"), ("quality", "DLSS Qualidade"), ("balanced", "DLSS Equilibrado"), ("performance", "DLSS Desempenho"), ("fsr", "FSR"), ("off", "Desligado (o do jogo)")]),
        new("MX_RT", "Ray tracing", "A luz, as sombras e os reflexos do próprio jogo, por hardware. Desligado, uma luz estimada faz o papel dele: mais leve e usa menos memória de vídeo.",
            [("", "Ligado (padrão)"), ("0", "Desligado")]),
        new("MX_FG", "Geração de quadros", "Quadros gerados entre os do jogo: mostra mais quadros, o jogo responde no ritmo de antes. 3x e 4x, só nas RTX 50.",
            [("", "A do menu F10 (padrão)"), ("off", "Desligada"), ("2", "2x"), ("3", "3x (RTX 50)"), ("4", "4x (RTX 50)")], Section: "DESEMPENHO"),
        new("MX_FG_TYPE", "Geração de quadros feita pelo", "A do DLSS é das RTX 40 e mais novas; a do FSR, da AMD, roda nas outras placas (no máximo 2x).",
            [("", "Automático (padrão)"), ("dlss", "DLSS"), ("fsr", "FSR 3 da AMD")]),
        new("MX_FPS", "Limite de FPS", "Um limite que o PC sempre alcança deixa o ritmo mais estável. 30 é o ritmo do jogo.",
            [("", "O do menu F10 (padrão)"), ("60", "60"), ("40", "40"), ("30", "30 (o do jogo)")]),
        new("MX_BUDGET", "Memória para texturas", "Quanto da memória da placa o jogo usa para texturas e geometria. No automático, o MiniXS calcula pela placa. Se a memória de vídeo enche e o jogo trava, baixe: ele tira detalhe das texturas para caber.",
            [("", "Automático (padrão)"), ("3000", "3000 MB"), ("2500", "2500 MB"), ("1500", "1500 MB")]),
        new("MX_SCREEN", "Tela cheia sem borda", "Uma janela sem borda do tamanho da tela no lugar da janela comum.", [("", "Desligado"), ("1", "Ligado")], Section: "TELA"),
        new("MX_MNK", "Mouse e teclado", "No automático, teclado e mouse funcionam até você usar um controle. Ligado, fica só no mouse e teclado, com as teclas na tela.",
            [("", "Automático (padrão)"), ("1", "Ligado")], Section: "CONTROLES"),
        new("MX_HEAP", "Shader heap do driver", "Só nas NVIDIA: um ajuste do driver que evita o travamento 0x887A0005 (device lost). Ao clicar em JOGAR, o Windows pede permissão de administrador uma vez para o MiniXS gravar. No automático: 2048 MB nas placas de 12 GB ou mais e 1024 nas outras.",
            [("", "Automático"), ("2048", "2048 MB"), ("1024", "1024 MB"), ("off", "Não mexer no driver")], Section: "DRIVER"),
    ];

    public static Dictionary<string, string> Current(Settings s) =>
        Options.ToDictionary(o => o.Var, o => s.MiniXsOptions.GetValueOrDefault(o.Var, ""));

    /// <summary>Series S ou X: o escolhido, ou pela memória da placa (a tabela do setup-and-quickstart.md deles: Series S até 12 GB).</summary>
    public static bool SeriesS(IReadOnlyDictionary<string, string> o) => LarpPort.SeriesS(new Dictionary<string, string> { ["LP_CONSOLE"] = o.GetValueOrDefault("MX_CONSOLE", "") });

    /// <summary>O shader heap que o JOGAR deve deixar no driver da NVIDIA, ou null (não mexer, ou a placa não é NVIDIA).</summary>
    public static int? HeapWanted(IReadOnlyDictionary<string, string> o) => LarpPort.NvidiaHeap(o.GetValueOrDefault("MX_HEAP", ""));

    /// <summary>Onde o launcher põe o Streamline da NVIDIA: um dos lugares onde o "play" procura o DLSS.</summary>
    public static string StreamlineDir => Path.Combine(Home, "nvidia-sdk", "Streamline", "bin", "x64");

    // ---- abrir

    /// <summary>
    /// Apaga o cache de shaders da versão antiga (MiniVI, sobre o VIctory): a v2 não usa, e eram alguns GB parados. Só a
    /// pasta "cache" dentro da pasta deste port; os saves ("data") não são tocados.
    /// </summary>
    public static void DropOldCache()
    {
        try { if (Directory.Exists(Path.Combine(Home, "cache"))) Directory.Delete(Path.Combine(Home, "cache"), recursive: true); }
        catch (Exception ex) { Debug.WriteLine($"MiniXS: o cache antigo ficou: {ex.Message}"); }
    }

    /// <summary>JOGAR: "play &lt;jogo&gt;\game_scarlett_master.exe" com as escolhas do CONFIGURAR.</summary>
    public static ProcessStartInfo PlayInfo(string exe, string game, IReadOnlyDictionary<string, string> o)
    {
        string V(string k) => o.GetValueOrDefault(k, "");
        var dir = Path.GetDirectoryName(exe)!;
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true };
        PortEnv.Clean(psi, Key); // nenhuma VICTORY_* nem LARP_* de fora
        try { Directory.CreateDirectory(DataDir); Directory.CreateDirectory(CacheDir); } catch { /* ele diz por quê */ }
        psi.Environment["VICTORY_HOME"] = Home; // a pasta dos logs
        psi.Environment["LARP_DATA_DIR"] = DataDir;
        psi.Environment["LARP_CACHE_DIR"] = CacheDir;
        psi.Environment["LARP_TRAINER"] = "1"; // a página do controle que os mod menus usam para segurar os botões
        if (Streamline.InstalledIn(StreamlineDir))
        {
            psi.Environment["LARP_DLSS_PATH"] = StreamlineDir;
            psi.Environment["LARP_STREAMLINE_DIR"] = StreamlineDir;
        }
        var ffx = Path.Combine(dir, "fidelityfx");
        if (Directory.Exists(ffx)) psi.Environment["LARP_FSR_PATH"] = ffx;
        if (V("MX_RT") == "0") psi.Environment["LARP_HW_RT"] = "0";
        if (V("MX_SCREEN") == "1") psi.Environment["LARP_DISPLAY_MODE"] = "borderless";
        if (V("MX_MNK") == "1")
        {
            psi.Environment["LARP_CONTROLS"] = "mnk";
            psi.Environment["LARP_PROMPTS"] = "keys";
        }
        if (V("MX_DLSS") == "fsr") psi.Environment["LARP_UPSCALER"] = "fsr"; // o --dlss dele não tem o FSR

        void Add(params string[] a) { foreach (var x in a) psi.ArgumentList.Add(x); }
        Add("play", Path.Combine(game.TrimEnd('\\', '/'), "game_scarlett_master.exe"));
        if (SeriesS(o)) Add("--series-s");
        else if (V("MX_CONSOLE") == "x" && V("MX_RES") is { Length: > 0 } res) Add("--res", res);
        if (V("MX_DLSS") is { Length: > 0 } dlss and not "fsr") Add("--dlss", dlss);
        if (V("MX_FG") is { Length: > 0 } fg) Add("--framegen", fg);
        if (V("MX_FG_TYPE") is { Length: > 0 } type) Add("--fg-type", type);
        if (V("MX_FPS") is { Length: > 0 } fps) Add("--fps", fps);
        if (V("MX_BUDGET") is { Length: > 0 } mb) Add("--stream-budget", mb);
        return psi;
    }

    /// <summary>As opções principais (para o painel ligar FPS e configuração).</summary>
    public static Dictionary<string, string> MainSettings(Settings s) =>
        Current(s).ToDictionary(p => p.Key, p => p.Value.Length > 0 ? p.Value : "padrão");
}
