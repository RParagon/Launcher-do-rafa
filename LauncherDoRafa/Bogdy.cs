using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// VIctory Bogdy (github.com/ByBogdy/victory-bogdy, "BY BOGDY 6 PC EDITION"): port para placas Radeon RX 6000 ou mais
/// novas, com FSR 4, geração de quadros e o menu F1 dele (em português também). Código aberto (GPL-3.0-or-later). O
/// backup-bogdy.yml guarda aqui cada release da V1 em diante como "bogdy-v&lt;versão&gt;", sem mudar o pacote. Fica em
/// &lt;pasta do jogo&gt;\victory-bogdy (o zip traz o victory-amd.exe na raiz).
///
/// O launcher abre o victory-amd.exe direto, com os mesmos ajustes do scripts\PLAY_AMD.ps1 da V1.5 (que pede o
/// PowerShell 7; aqui não precisa):
///   run "&lt;jogo&gt;\game_scarlett_master.exe" --execute --console series-x|series-s [--stream-budget N] -- [-skipToIIS]
/// Os shaders são montados na primeira partida (o "prepare" dele só refaz os de partidas anteriores).
///
/// Saves, ajustes do F1 e cache ficam onde o launcher do próprio Bogdy guarda (%LOCALAPPDATA%\VIctoryBogdy): quem já
/// jogava por lá continua com o mesmo save e sem montar os shaders de novo.
///
/// O README ainda fala num arquivo de tabelas BCPack: era do motor antigo. Na V1 elas já vêm dentro do programa.
/// </summary>
public static class Bogdy
{
    public const string Key = "bogdy";
    public const string Folder = "victory-bogdy";
    public const string ExeName = "victory-amd.exe";
    public const string Name = "VIctory Bogdy";

    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VIctoryBogdy");
    public static string DataDir => Path.Combine(Home, "data");
    public static string CacheDir => Path.Combine(Home, "bogdy-cache");

    /// <summary>O victory-amd.exe instalado (o que o launcher guardou ao instalar, ou procurado na pasta).</summary>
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

    // ---- as opções do CONFIGURAR ("" = não dizer nada: vale o F1 ou o padrão do autor)

    public static readonly VictoryOption[] Options =
    [
        new("BG_PICTURE", "Modo de imagem", "O console, a resolução e o FSR de uma vez. O que você escolher aqui ganha do F1. No automático vale o modo do F1; se ele também estiver no padrão, Series S nas placas de até 8 GB e Series X nas outras.",
            [("", "Automático (o do F1)"), ("series-s-fsr", "Series S + FSR (mais rápido)"), ("series-s", "Series S"), ("1080p-fsr", "Series X, 1080p para 1440p com FSR"), ("1080p-to-1440p", "Series X, 1080p para 1440p"), ("native-1440p", "Series X, 1440p nativo (mais pesado)")], Section: "IMAGEM"),
        new("BG_FG", "Geração de quadros", "Desligue se o que se mexe aparece dobrado: acontece quando o fps de verdade está baixo.",
            [("", "A do F1 (padrão)"), ("off", "Desligada")]),
        new("BG_HDR", "HDR", "Saída em HDR10, quando o HDR do Windows está ligado.", [("", "Desligado (padrão)"), ("1", "Ligado")]),
        new("BG_FPS", "Limite de fps", "Quantos quadros por segundo o jogo busca, sem contar os da geração de quadros.",
            [("", "O do F1 (padrão)"), ("60", "60"), ("40", "40"), ("30", "30")], Section: "DESEMPENHO"),
        new("BG_BUDGET", "Memória para texturas", "Quanto da memória da placa o jogo usa para texturas e geometria. No automático, como o autor: 2000 MB nas placas de 6 GB, 2500 nas de 8 e a do jogo nas maiores.",
            [("", "Automático (pela placa)"), ("0", "A do jogo"), ("3000", "3000 MB"), ("2500", "2500 MB"), ("2000", "2000 MB"), ("1500", "1500 MB")]),
        new("BG_INTRO", "Vídeo de abertura", "Mostra o vídeo de abertura do jogo em vez de pular direto para o menu.",
            [("", "Pular (padrão)"), ("1", "Mostrar")]),
        new("BG_WAIT", "Engasgos ao dirigir", "Com \"Esperar no máximo 8 ms\", o que ainda não foi montado aparece um instante depois, em vez de travar a imagem.",
            [("", "Esperar montar (padrão)"), ("8", "Esperar no máximo 8 ms")], Section: "PROBLEMAS"),
        new("BG_THREADS", "Núcleos para montar os shaders", "Todos é o mais rápido. Se o jogo cai enquanto monta os shaders, use Poucos.",
            [("", "Todos (padrão)"), ("low", "Poucos")]),
    ];

    public static Dictionary<string, string> Current(Settings s) =>
        Options.ToDictionary(o => o.Var, o => s.BogdyOptions.GetValueOrDefault(o.Var, ""));

    /// <summary>Os ajustes de sempre do PLAY_AMD.ps1 da V1.5.</summary>
    private static readonly (string, string)[] Base =
    [
        ("BOGDY_DS_TRIGGERS", "1"), ("BOGDY_PROMPTS", "auto"), ("BOGDY_HOST_MAX_WAVE", "32"), ("BOGDY_WAIT_SPIN_US", "50"),
        ("BOGDY_SKIP_EMPTY_LISTS", "1"), ("BOGDY_TEX_PRERESERVE", "1"), ("BOGDY_TEX_SIZE_ONCE", "1"), ("BOGDY_HEAP_PASS_FAST", "1"),
        ("BOGDY_TEXTURE_AT_CACHE", "1"), ("BOGDY_OPT_VIEW_MIRROR", "1"), ("BOGDY_OPT_COPY_BATCH", "1"), ("BOGDY_OPT_RELEASE_HELD", "1"),
    ];

    /// <summary>O picture_mode do settings.ini (o menu F1), ou "" quando não tem ou está em "default".</summary>
    public static string SavedPicture(string settingsIni)
    {
        try
        {
            if (!File.Exists(settingsIni)) return "";
            var m = Regex.Matches(File.ReadAllText(settingsIni), @"(?m)^\s*picture_mode\s*=\s*([^;#\s]+)");
            return m.Count > 0 && m[^1].Groups[1].Value is var v && v != "default" ? v : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>Series S? O modo de imagem decide (como no script dele); sem nenhum, Series S nas placas de até 8 GB (o TROUBLESHOOTING dele).</summary>
    public static bool SeriesS(string picture, ulong videoMemory) => picture switch
    {
        "series-s-fsr" or "series-s" => true,
        "1080p-to-1440p" or "1080p-fsr" or "native-1440p" or "series-x" => false,
        _ => videoMemory > 0 && Mb(videoMemory) <= 8704,
    };

    /// <summary>A memória para texturas do script dele: até 6 GB, 2000 MB; até 8 GB, 2500; nas maiores, null (a do jogo).</summary>
    public static string? AutoBudget(ulong videoMemory) => Mb(videoMemory) switch { 0 => null, <= 6656 => "2000", <= 8704 => "2500", _ => null };

    private static ulong Mb(ulong bytes) => bytes >> 20;

    /// <summary>
    /// Na primeira vez, os ajustes do F1 que o autor escolheu para a versão (scripts\default-settings.ini), como o script
    /// dele. Nunca por cima de um settings.ini que já existe.
    /// </summary>
    public static void FirstSettings(string exe, string settingsIni)
    {
        var src = Path.Combine(Path.GetDirectoryName(exe)!, "scripts", "default-settings.ini");
        if (File.Exists(settingsIni) || !File.Exists(src)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(settingsIni)!);
        File.Copy(src, settingsIni, overwrite: false);
    }

    public static string SettingsIni(string titleId) => Path.Combine(DataDir, titleId, "settings.ini");

    /// <summary>JOGAR: "run --execute", como o PLAY_AMD.ps1.</summary>
    public static ProcessStartInfo PlayInfo(string exe, string game, IReadOnlyDictionary<string, string> o, string savedPicture, ulong videoMemory)
    {
        string V(string k) => o.GetValueOrDefault(k, "");
        var root = Path.GetDirectoryName(exe)!;
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true };
        PortEnv.Clean(psi, Key); // como o script dele: nenhuma BOGDY_* de fora (nem VICTORY_* e LARP_*, que ele também lê)
        psi.Environment["BOGDY_CACHE_DIR"] = CacheDir;
        psi.Environment["BOGDY_DATA_DIR"] = DataDir;
        psi.Environment["BOGDY_FSR_PATH"] = Path.Combine(root, "fsr");
        if (Directory.Exists(Path.Combine(root, "dlss"))) psi.Environment["BOGDY_DLSS_PATH"] = Path.Combine(root, "dlss");
        foreach (var (k, v) in Base) psi.Environment[k] = v;
        psi.Environment["BOGDY_PRELOAD_THREADS"] = V("BG_THREADS") == "low" ? "low" : "max";
        psi.Environment["BOGDY_TRAINER"] = "1"; // a página do controle que os mod menus usam para segurar os botões
        if (V("BG_PICTURE") is { Length: > 0 } picture) psi.Environment["VICTORY_PICTURE_MODE"] = picture;
        else picture = savedPicture;
        if (V("BG_FG") == "off") psi.Environment["BOGDY_FRAME_GENERATION"] = "off";
        if (V("BG_HDR") == "1") psi.Environment["BOGDY_HDR"] = "1";
        if (V("BG_FPS") is "30" or "40" or "60") psi.Environment["BOGDY_FRAME_RATE"] = V("BG_FPS");
        if (V("BG_WAIT") == "8") psi.Environment["BOGDY_PIPELINE_WAIT_MS"] = "8";

        psi.ArgumentList.Add("run");
        psi.ArgumentList.Add(Path.Combine(game.TrimEnd('\\', '/'), "game_scarlett_master.exe"));
        psi.ArgumentList.Add("--execute");
        psi.ArgumentList.Add("--console");
        psi.ArgumentList.Add(SeriesS(picture, videoMemory) ? "series-s" : "series-x");
        var budget = V("BG_BUDGET") switch { "" => AutoBudget(videoMemory), "0" => null, var mb => mb.All(char.IsAsciiDigit) ? mb : null };
        if (budget is not null)
        {
            psi.ArgumentList.Add("--stream-budget");
            psi.ArgumentList.Add(budget);
        }
        psi.ArgumentList.Add("--");
        if (V("BG_INTRO") != "1") psi.ArgumentList.Add("-skipToIIS");
        // o log vai para a saída do processo: o launcher guarda em jogo-bogdy.log
        return psi;
    }

    /// <summary>As opções principais (para o painel ligar FPS e configuração).</summary>
    public static Dictionary<string, string> MainSettings(Settings s) =>
        Current(s).ToDictionary(p => p.Key, p => p.Value.Length > 0 ? p.Value : "padrão");
}
