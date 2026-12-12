namespace LauncherDoRafa;

/// <summary>
/// As opções do VIctory AMD e do foxhound no CONFIGURAR do launcher (antes abria a janela de cada um, a do VIctory AMD
/// junto com um terminal). Os valores são exatamente os que os launchers deles gravam (jaxe.ini do jaxe.ps1, antes victory.ini do VIctory.ps1;
/// launcher.ini do Foxhound.exe), então as duas janelas continuam lendo o mesmo e a do port segue para o avançado.
/// </summary>
public static class VamdSettings
{
    private static readonly (string, string)[] OffOn = [("Off", "Desligado"), ("On", "Ligado")];

    /// <summary>Os padrões do jaxe.ps1 ($Defaults, os mesmos do VIctory.ps1).</summary>
    public static readonly Dictionary<string, string> Defaults = new()
    {
        ["Quality"] = "Auto", ["Resolution"] = "Auto", ["Console"] = "Auto", ["FrameRate"] = "Locked 30", ["RayTracing"] = "Off",
        ["Window"] = "Borderless", ["Overlay"] = "Off", ["Mouse"] = "On", ["Performance"] = "Off", ["Upscaler"] = "Auto",
        ["UpscaleQuality"] = "Performance", ["FrameGen"] = "Off", ["Precompile"] = "On", ["Ultrawide"] = "Off", ["SkipIntro"] = "Off",
    };

    public static readonly VictoryOption[] Options =
    [
        new("Quality", "Qualidade", "Automática escolhe pela sua placa, pela memória de vídeo e pela RAM.",
            [("Auto", "Automática (pela placa)"), ("High", "Alta"), ("Medium", "Média"), ("Low", "Baixa")], Section: "IMAGEM"),
        new("Console", "Perfil do console", "Series S (o Automático escolhe): recomendado, FPS mais firme e menos memória. Series X: mais detalhe, bem mais pesado (muitas vezes ~20 FPS).",
            [("Auto", "Automático"), ("Series S", "Series S"), ("Series X (heavier)", "Series X (mais pesado)")]),
        new("Resolution", "Resolução", "Automática: a do perfil (Series S 1080p, Series X 4K). Outro tamanho usa o mod VI-Ultrawide (baixado uma vez).",
            [("Auto", "Automática"), ("1080p", "1080p"), ("1440p", "1440p"), ("4K", "4K")]),
        new("Upscaler", "Upscaler", "FSR 4 / FSR 3: o do PC (mais nítido, precisa para a geração de quadros). Desligado: o do próprio jogo, que pode deixar rastros.",
            [("Auto", "Automático"), ("FSR 4", "FSR 4"), ("FSR 3", "FSR 3"), ("Off", "Desligado (o do jogo)")]),
        new("UpscaleQuality", "Qualidade do FSR", "Só no perfil Series X (o FSR do PC até 4K). No Series S o próprio jogo renderiza em 720p para 1080p.",
            [("Performance", "Desempenho"), ("Balanced", "Equilibrado"), ("Quality", "Qualidade")]),
        new("FrameGen", "Geração de quadros", "Precisa do upscaler ligado. Dobra os quadros na tela, não a velocidade do jogo. Abaixo de uns 25 FPS de verdade borra o que se mexe.",
            [("Off", "Desligada"), ("Auto (newest for this card)", "Automática (a mais nova para a placa)"), ("FSR 3 FG", "FSR 3"), ("FSR 4 FG", "FSR 4")]),
        new("FrameRate", "Limite de FPS", "Travado em 30 é o ritmo do jogo e o mais estável.",
            [("Locked 30", "Travado em 30"), ("Uncapped (unstable)", "Sem limite (instável)")]),
        new("RayTracing", "Ray tracing", "Software: a luz do jogo calculada sem o ray tracing da placa. Mais pesado.",
            [("Off", "Desligado"), ("Software", "Software")]),
        new("Window", "Janela", "Sem borda ocupa a tela toda; janela com a barra de título.",
            [("Borderless", "Sem borda (tela cheia)"), ("Windowed", "Janela")], Section: "TELA"),
        new("Ultrawide", "Ultrawide", "Monitor mais largo que 16:9 (21:9, 32:9): o jogo no tamanho do monitor, com o FOV e o HUD certos (mod VI-Ultrawide). Pode quebrar o mapa do pause.", OffOn),
        new("Overlay", "Painel F3 ao abrir", "Mostra o painel de FPS e números já no começo (F3 liga e desliga no jogo).", OffOn),
        new("Mouse", "Mouse e teclado", "Mouse e teclado no jogo, inclusive no carro.", [("On", "Ligado"), ("Off", "Desligado")], Section: "OUTROS"),
        new("Performance", "Modo desempenho", "Menos memória de vídeo e RAM (texturas de no máximo 512 px). No Series X também desliga o FSR e a geração de quadros. Deixe desligado em placas de 16 GB e PCs com 32 GB.", OffOn),
        new("Precompile", "Compilar os shaders antes", "Antes de cada partida compila os shaders das partidas anteriores, para o jogo não travar. Um segundo quando nada mudou; minutos depois de uma atualização.",
            [("On", "Ligado"), ("Off", "Desligado")]),
        new("SkipIntro", "Pular os vídeos de abertura", "Passa rápido os vídeos do começo. As cenas do jogo continuam.", OffOn),
    ];

    public static Dictionary<string, string> Current(string dir)
    {
        if (JaxeScript.Read(dir) is { } js) return CurrentNew(dir, js);
        var ini = VictoryAmd.ReadIni(dir);
        return Options.ToDictionary(o => o.Var, o => ini.TryGetValue(o.Var, out var v) && v.Length > 0
            ? Normalize(o, v) : Defaults.GetValueOrDefault(o.Var, o.Values[0].Value));
    }

    /// <summary>Como a janela dele: "FSR 4 (algo)" vale como "FSR 4" (o que vem antes do parêntese).</summary>
    private static string Normalize(VictoryOption o, string v)
    {
        if (o.Values.Any(x => x.Value == v)) return v;
        var bare = v.Split(" (")[0];
        return o.Values.FirstOrDefault(x => x.Value.Split(" (")[0] == bare).Value ?? v;
    }

    public static void Save(string dir, IReadOnlyDictionary<string, string> changed)
    {
        if (JaxeScript.Read(dir) is { } js) { VictoryAmd.SetValues(dir, changed.ToDictionary(p => p.Key, p => js.Raw(p.Key, p.Value))); return; }
        VictoryAmd.SetValues(dir, changed);
    }

    public static void Reset(string dir)
    {
        if (JaxeScript.Read(dir) is { } js) { VictoryAmd.SetValues(dir, OptionsFor(dir).ToDictionary(o => o.Var, o => js.Defaults[o.Var])); return; }
        VictoryAmd.SetValues(dir, Options.ToDictionary(o => o.Var, o => Defaults[o.Var]));
    }

    // ---- o jaxe novo (v2026.12.07 em diante): outro jaxe.ini, com perfis por placa e as opções do jogo (D_*)

    /// <summary>
    /// As opções desta pasta: as do jaxe.ini novo quando o script instalado é dele, senão as de sempre (v2026.12.03.1 e
    /// antes, e o Donnie AMD). No jaxe novo vale só o que o script instalado conhece: uma opção que a versão não tem
    /// some, um valor que a lista dela não tem sai, e o padrão é o do $Defaults dela.
    /// </summary>
    public static VictoryOption[] OptionsFor(string dir)
    {
        if (JaxeScript.Read(dir) is not { } js) return Options;
        var list = new List<VictoryOption>();
        string? section = null, shown = null;
        foreach (var o in NewOptions)
        {
            section = o.Section ?? section;
            if (!js.Defaults.TryGetValue(o.Var, out var def)) continue;
            var values = o.Var == "Profile"
                ? o.Values.Where(v => v.Value == "Auto" || js.SeriesProfiles.Contains(v.Value)).ToArray()
                : js.Choices.TryGetValue(o.Var, out var have)
                    ? o.Values.Where(v => have.Contains(v.Value) || (o.Var == "StreamBudget" && System.Text.RegularExpressions.Regex.IsMatch(v.Value, @"^\d+ MB$"))).ToArray()
                    : o.Values;
            if (values.Length < 2) continue;
            // o padrão da versão primeiro (o "Voltar ao padrão" e a lista mostram o dele)
            values = values.OrderBy(v => v.Value == def ? 0 : 1).ToArray();
            // a seção vai na primeira opção que ficou dela (a primeira pode não existir nesta versão)
            list.Add(o with { Values = values, Section = section != shown ? section : null });
            shown = section;
        }
        return list.ToArray();
    }

    private static Dictionary<string, string> CurrentNew(string dir, JaxeScript js)
    {
        var ini = VictoryAmd.ReadIni(dir);
        return OptionsFor(dir).ToDictionary(o => o.Var, o =>
        {
            var v = ini.TryGetValue(o.Var, out var x) && x.Length > 0 ? JaxeScript.Bare(x) : js.Defaults[o.Var];
            if (o.Values.Any(y => y.Value == v)) return v;
            // "FSR 4 (algo)" vale como "FSR 4"; um "1700 MB" fora da lista fica como está
            var bare = v.Split(" (")[0];
            return o.Values.FirstOrDefault(y => y.Value.Split(" (")[0] == bare).Value ?? v;
        });
    }

    private static readonly (string, string)[] NewOffOn = [("Off", "Desligado"), ("On", "Ligado")];
    private static readonly (string, string)[] LowMedHigh = [("Profile", "Do perfil"), ("low", "Baixa"), ("medium", "Média"), ("high", "Alta")];

    /// <summary>As opções do jaxe novo (as da janela dele, v2026.12.12.2), na ordem dela.</summary>
    public static readonly VictoryOption[] NewOptions =
    [
        new("Profile", "Perfil", "O jaxe escolhe a resolução, o upscaler, a qualidade e a memória pelo perfil da sua placa. As opções em \"Do perfil\" seguem ele.",
            [("Auto", "Automático (pela placa)"), ("RX 9000", "RX 9000"), ("RX 7000", "RX 7000"), ("RX 6000", "RX 6000"), ("Other", "Outra placa")], Section: "IMAGEM"),
        new("Console", "Perfil do console", "O que o jogo acha que é a sua plataforma. Series X: detalhe total (placas de 12 GB ou mais, 24 GB de RAM). Series S: menos memória e menos trabalho para a placa (8 GB, 16 GB de RAM).",
            [("Profile", "Do perfil"), ("Series X", "Series X"), ("Series S", "Series S")]),
        new("Resolution", "Resolução", "O tamanho em que o jogo desenha a imagem. A do monitor vai até 4K; a do jogo é 4K no Series X. Menor é mais rápido.",
            [("Profile", "Do perfil"), ("Monitor", "A do monitor"), ("Game", "A do jogo"), ("4K", "4K"), ("1440p", "1440p"), ("1080p", "1080p"), ("936p", "936p"), ("720p", "720p")]),
        new("Ultrawide", "Ultrawide", "O jogo em tamanho ultrawide, com o campo de visão e o HUD certos (um mod da comunidade, baixado uma vez). Automático usa o tamanho deste monitor. Pode quebrar o mapa do pause.",
            [("Off", "Desligado"), ("Auto (this monitor)", "Automático (este monitor)"), ("2560x1080 (21:9)", "2560x1080 (21:9)"), ("3440x1440 (21:9)", "3440x1440 (21:9)"), ("3840x1600 (21:9)", "3840x1600 (21:9)"),
             ("5120x2160 (21:9)", "5120x2160 (21:9)"), ("3840x1080 (32:9)", "3840x1080 (32:9)"), ("5120x1440 (32:9)", "5120x1440 (32:9)")]),
        new("Hdr", "HDR", "HDR10 num monitor HDR. Ligue o HDR no Windows antes; sem ele a imagem continua normal. Automático liga quando o Windows está com HDR.",
            [("Auto", "Automático"), ("Off", "Desligado"), ("On", "Ligado")]),
        new("Upscaler", "Upscaler", "O que amplia a imagem. FSR: o FSR 4 nas RX 9000, o 3.1 nas outras. XeSS: o da Intel, em qualquer placa. O do jogo: o FSR que vem nele. A geração de quadros precisa do FSR ou do XeSS.",
            [("Profile", "Do perfil"), ("Game", "O do jogo"), ("FSR", "FSR"), ("XeSS", "XeSS"), ("Off", "Desligado")], Section: "UPSCALER"),
        new("FsrVersion", "Versão do FSR", "Automática: FSR 4 nas RX 9000, 3.1 nas outras. O 3.1 numa RX 9000 é mais leve.",
            [("Auto", "Automática"), ("4.1 (FSR 4)", "FSR 4.1"), ("3.1 (FSR 3)", "FSR 3.1")]),
        new("UpscaleQuality", "Qualidade do upscaler", "De que tamanho parte a imagem antes de ampliar. Nativo é o mais nítido (só antisserrilhado) e o mais pesado.",
            [("Profile", "Do perfil"), ("Native", "Nativo"), ("Ultra Quality", "Ultra qualidade"), ("Quality", "Qualidade"), ("Balanced", "Equilibrado"), ("Performance", "Desempenho"), ("Ultra Performance", "Ultra desempenho")]),
        new("FrameRate", "Limite de FPS", "O jogo anda na velocidade certa em qualquer limite. \"30 no jogo, 60 na tela\": o jogo a 30 e a geração de quadros do FSR até 60 (mais suave nos PCs fracos).",
            [("Profile", "Do perfil"), ("30", "30"), ("40", "40"), ("45", "45"), ("60", "60"), ("70", "70"), ("75", "75"), ("90", "90"), ("120", "120"), ("240", "240"), ("Uncapped", "Sem limite"), ("30 game, 60 shown", "30 no jogo, 60 na tela")], Section: "QUADROS"),
        new("FrameGen", "Geração de quadros", "Quadros a mais entre os do jogo: mais suave, não mais rápido. Use a partir de uns 40 FPS de verdade. XeSS 3x e 4x só nas Intel Arc; com o OptiScaler, em qualquer placa.",
            [("Off", "Desligada"), ("FSR 2x", "FSR 2x"), ("XeSS 2x", "XeSS 2x"), ("XeSS 3x", "XeSS 3x"), ("XeSS 4x", "XeSS 4x"), ("XeSS 3x (OptiScaler)", "XeSS 3x (OptiScaler)"), ("XeSS 4x (OptiScaler)", "XeSS 4x (OptiScaler)"),
             ("ANR 2x (OptiScaler)", "ANR 2x (OptiScaler)"), ("ANR 3x (OptiScaler)", "ANR 3x (OptiScaler)"), ("ANR 4x (OptiScaler)", "ANR 4x (OptiScaler)")]),
        new("AntiLag", "Anti-Lag 2 (AMD)", "Menos atraso entre o comando e a imagem. Placas AMD (RX 6000 em diante, driver de 2024 ou mais novo); funciona sem geração de quadros ou com a FSR 2x.", NewOffOn),
        new("StreamBudget", "Memória para o streaming", "Quanta memória da placa o jogo usa para carregar texturas e prédios. Automático ajusta pela placa. Se chão ou paredes somem, aumente.",
            [("Auto", "Automática"), ("1600 MB", "1600 MB"), ("2000 MB", "2000 MB"), ("2500 MB", "2500 MB"), ("3000 MB", "3000 MB"), ("3600 MB", "3600 MB"), ("4000 MB", "4000 MB"), ("4500 MB", "4500 MB"),
             ("5000 MB", "5000 MB"), ("5500 MB", "5500 MB"), ("6000 MB", "6000 MB"), ("Game's own (6236 MB)", "A do jogo (6236 MB)")], Section: "MEMÓRIA"),
        new("CrashFix", "Correção de queda AMD", "Para placas AMD que fecham com \"device removed\" logo depois de entrar no mundo. Automática: ligada nas RX 6000. Em todas: escolha se o jogo fecha na loja de armas ou ao mergulhar.",
            [("Auto", "Automática"), ("On (all AMD cards)", "Ligada (todas as AMD)"), ("Off", "Desligada")]),
        new("D_texture_detail", "Texturas", "A nitidez das texturas. Menos economiza memória de vídeo (placas de 8 GB: um nível abaixo).",
            [("Profile", "Do perfil"), ("full", "Completas"), ("1 level down", "Um nível abaixo"), ("2 levels down", "Dois níveis abaixo")], Section: "DETALHE"),
        new("D_texture_streaming_quality", "Carregamento de texturas", "Quanto e quão rápido o jogo carrega texturas. Mais pede mais memória de vídeo e disco.", LowMedHigh),
        new("D_lod_scale", "Detalhe à distância", "Até onde prédios e objetos ficam com todo o detalhe. Menos é mais rápido (0,5 dá 2 a 3 FPS).",
            [("Profile", "Do perfil"), ("0.5", "0,5"), ("0.75", "0,75"), ("1", "1"), ("1.5", "1,5")]),
        new("D_grass_lod", "Grama", "Até onde a grama e as plantas aparecem. Menos é mais rápido.",
            [("Profile", "Do perfil"), ("0.25", "0,25"), ("0.5", "0,5"), ("1", "1"), ("1.5", "1,5")]),
        new("D_small_cull_threshold", "Objetos pequenos", "Com números maiores, objetos pequenos e distantes somem antes (mais rápido, aparecem mais tarde). 0: todos.",
            [("Profile", "Do perfil"), ("0", "0 (todos)"), ("1", "1"), ("2", "2"), ("4", "4")]),
        new("D_directional_shadow_quality", "Sombras", "O detalhe das sombras do sol.", LowMedHigh),
        new("D_reflection_quality", "Reflexos", "O detalhe dos reflexos (água, vidro, carros).", LowMedHigh),
        new("D_global_illumination_quality", "Iluminação global", "A luz que rebate. Baixa é mais rápida mas pisca; média não.", LowMedHigh),
        new("D_rt_directional_shadows", "Sombras do sol com RT", "Sombras do sol com ray tracing (só no Series X).", LowMedHigh),
        new("D_rt_dynamic_shadows", "Sombras do que se mexe com RT", "Sombras com ray tracing das coisas em movimento (só no Series X). Desligado é mais rápido.",
            [("Profile", "Do perfil"), ("off", "Desligadas"), ("on", "Ligadas")]),
        new("D_volumetrics_quality", "Neblina e nuvens", "Neblina, nuvens e feixes de luz. Pesa na placa no alto.", LowMedHigh),
        new("D_particle_quality", "Partículas", "Fumaça, faíscas e explosões.", LowMedHigh),
        new("D_hair_gpu_memory_budget", "Cabelo", "O detalhe do cabelo e a memória de vídeo dele.", LowMedHigh),
        new("D_motion_blur", "Desfoque de movimento", "O desfoque de movimento do jogo. No perfil fica desligado.",
            [("Profile", "Do perfil"), ("off", "Desligado"), ("on", "Ligado")]),
        new("Vignette", "Vinheta", "As bordas escurecidas da tela, as do próprio jogo.", NewOffOn),
        new("DepthOfField", "Profundidade de campo", "O fundo ou a frente desfocados em volta do que está em foco (mirando, nas cenas, na câmera do celular). Mudar refaz alguns shaders uma vez.", NewOffOn),
        new("D_upscaler_sharpening", "Nitidez", "A nitidez depois do FSR ou do XeSS.",
            [("Profile", "Do perfil"), ("off", "Desligada"), ("0.2", "20%"), ("0.4", "40%"), ("0.6", "60%"), ("0.8", "80%"), ("1.0", "100%")]),
        new("D_exposure", "Brilho (exposição)", "O brilho da imagem final: abaixo de 0 mais escuro, acima mais claro. Também muda no jogo (F10).",
            [("Profile", "Do perfil"), ("-1.0", "-1"), ("-0.5", "-0,5"), ("0.0", "0"), ("+0.5", "+0,5"), ("+1.0", "+1")]),
        new("Window", "Janela", "Sem borda ocupa a tela sem trocar o modo de vídeo (melhor com Alt+Tab). Tela cheia toma a tela. A correção de \"sem sinal\" é só para monitores de 240 Hz que ficam pretos.",
            [("Borderless", "Sem borda"), ("Fullscreen", "Tela cheia"), ("Windowed", "Janela"), ("Borderless (No Signal fix)", "Sem borda (correção de \"sem sinal\")")], Section: "TELA"),
        new("Overlay", "Painel F9 ao abrir", "O painel de desempenho (FPS, upscaler, memória) já no começo. O F9 liga e desliga no jogo.", NewOffOn),
        new("Intro", "Vídeos de abertura", "Pular vai direto para o jogo.", [("Skip", "Pular"), ("Play", "Mostrar")]),
        new("Controls", "Controles", "Automático: mouse e teclado com mira 1:1 até você usar um controle. No jogo, F10 > Controls troca as teclas.",
            [("Auto", "Automático"), ("Mouse and keyboard", "Mouse e teclado sempre"), ("Controller only", "Só o controle")], Section: "CONTROLE"),
        new("Prompts", "Botões na tela", "Os ícones de botão do jogo. Automático: PlayStation com um DualSense ou DualShock ligado, teclas com mouse e teclado, senão Xbox.",
            [("Auto", "Automático"), ("Keyboard", "Teclado"), ("PlayStation", "PlayStation"), ("Xbox", "Xbox")]),
        new("FirstPerson", "Primeira pessoa", "Começa com a câmera nos olhos do personagem. V ou o menu F10 trocam no jogo.", NewOffOn),
        new("Compile", "Shaders novos durante o jogo", "Suave: sem esperas, mas algo raro pode aparecer atrasado. Completo: o jogo espera cada shader (nada falta, mas engasga até ter todos).",
            [("Smooth", "Suave"), ("Complete", "Completo")], Section: "SHADERS"),
        new("CompileThreads", "Linhas para os shaders", "Quantas linhas do processador montam os shaders. Se o jogo fecha montando shaders (amdxc64 no log), tente Metade.",
            [("Auto", "Automático"), ("Max", "Todas"), ("Fewer", "Metade"), ("Few", "Um quarto")]),
        new("WaveWidth", "Largura de onda dos shaders", "Avançado: deixe no Automático, a não ser que digam o contrário.", [("Auto", "Automática"), ("32", "32"), ("64", "64")]),
        new("ModMenu", "Menu de mods VISE (F5)", "O menu de mods VISE e o extensor de scripts (de terceiros, baixado uma vez). F5 abre. Só no modo história.", NewOffOn, Section: "MODS"),
        new("Kerosene", "Menu Kerosene (F12)", "O menu Kerosene no jogo (F12).", NewOffOn),
        new("Mods", "Mods da pasta mods", "Carrega os .dll e .asi da pasta mods dele ao abrir o jogo. Desligado: nenhum (para ver se um mod causa problema).", NewOffOn),
        new("Ultimate", "Edição Ultimate", "O jogo recebe o conteúdo da edição Ultimate (saves feitos com ela precisam dela). Desligado: só a edição padrão.", NewOffOn),
    ];

    /// <summary>
    /// Desfaz, uma vez, a "imagem de antes" das v3.1.10/v3.1.11: elas gravaram WorldDetail=High (que a v3.1.7 nunca
    /// gravava) e, fora do Series X, UpscaleQuality=Quality no jaxe.ini. Com isso o VIctory AMD ficou mais pesado nas
    /// placas de 8 GB. Aqui ele volta a ser como na v3.1.7: sem a linha WorldDetail (vale o padrão do jaxe) e com a
    /// Qualidade do FSR em Desempenho. Só mexe em quem tem a marca dessas versões (WorldDetail=High). Devolve se mudou.
    /// </summary>
    public static bool UndoRestoredLook(string dir)
    {
        var ini = VictoryAmd.ReadIni(dir);
        if (!ini.TryGetValue("WorldDetail", out var wd) || !wd.StartsWith("High", StringComparison.OrdinalIgnoreCase)) return false;
        var seriesX = ini.TryGetValue("Console", out var c) && c.StartsWith("Series X", StringComparison.OrdinalIgnoreCase);
        if (!seriesX && ini.TryGetValue("UpscaleQuality", out var uq) && uq == "Quality")
            VictoryAmd.SetValues(dir, new Dictionary<string, string> { ["UpscaleQuality"] = "Performance" });
        VictoryAmd.RemoveValue(dir, "WorldDetail");
        return true;
    }
}

public static class FoxhoundSettings
{
    public static readonly Dictionary<string, string> Defaults = new()
    {
        ["resolution"] = "1440", ["dlss"] = "balanced", ["framegen"] = "0", ["display"] = "fullscreen", ["vram"] = "auto",
        ["textures"] = "auto", ["water"] = "light", ["ambient"] = "0.8", ["fps"] = "title", ["profile"] = "1",
        ["fsr"] = "off", ["fsr_mode"] = "quality", ["fg_min"] = "on", ["rt"] = "off", ["pc_memory"] = "normal", ["priority"] = "normal", ["pads"] = "direct",
        ["fps_counter"] = "off", ["stats"] = "off", ["log"] = "full",
    };

    public static readonly VictoryOption[] Options =
    [
        new("resolution", "Resolução", "O perfil do console e o tamanho da imagem. 1440p no perfil Series X é o testado; para placas com menos de 12 GB, o Series S.",
            [("1080", "1080p (perfil Series S, mais leve)"), ("1440", "1440p (perfil Series X, testado)"), ("3440", "3440x1440 ultrawide (perfil Series X)"), ("4k", "4K (perfil Series X)")], Section: "IMAGEM"),
        new("dlss", "DLSS", "Placas NVIDIA RTX. Precisa do Streamline da NVIDIA (o launcher oferece baixar). Cena menor = menos trabalho para a placa.",
            [("off", "Desligado (o do jogo)"), ("dlaa", "DLAA (cena inteira)"), ("quality", "Qualidade (67%)"), ("balanced", "Equilibrado (58%)"), ("performance", "Desempenho (50%)"), ("ultraperformance", "Ultra desempenho (33%)")]),
        new("fsr", "FSR (upscaling)", "O FSR da AMD faz a imagem a partir de uma cena menor, em qualquer placa, quando o DLSS está desligado. FSR 4 só nas Radeon RX 9000 com driver atual; nas outras roda o FSR 3.1. Precisa do foxhound 0.8.3 ou mais novo.",
            [("off", "Desligado"), ("auto", "FSR (4 onde tem, senão 3.1)"), ("3", "FSR 3.1")]),
        new("fsr_mode", "Qualidade do FSR", "O tamanho da cena de onde o FSR parte. Menor é mais rápido e menos nítido.",
            [("quality", "Qualidade (67%)"), ("balanced", "Equilibrado (58%)"), ("performance", "Desempenho (50%)"), ("ultraperformance", "Ultra desempenho (33%)")]),
        new("framegen", "Geração de quadros", "DLSS Frame Generation: RTX 40 ou mais nova, com o DLSS ligado, o agendamento de GPU do Windows e tela cheia. 3x e 4x só nas RTX 50 (sem teste). FSR 3: qualquer placa.",
            [("0", "Desligada"), ("1", "Ligada (2x, precisa do DLSS)"), ("3", "3x (só RTX 50, sem teste)"), ("4", "4x (só RTX 50, sem teste)"), ("5", "5x (só RTX 50, sem teste)"), ("6", "6x (só RTX 50, sem teste)"), ("fsr", "AMD FSR 3 (2x)"), ("lossless", "Lossless Scaling (você abre)")]),
        new("fg_min", "Geração de quadros abaixo de 30 fps", "No padrão ela roda sempre que está ligada. Na outra escolha, fica parada enquanto o jogo roda abaixo de 30 fps firmes (um quadro gerado entre dois lentos aparece atrasado).",
            [("on", "Manter ligada"), ("30", "Desligar enquanto estiver abaixo de 30 fps")]),
        new("fps", "Limite de FPS", "30 é o do jogo. 40 e 60 deixam mais suave, mas 60 ainda não é alcançado e já fez o jogo parar no primeiro carregamento com DLSS.",
            [("title", "30 (do jogo)"), ("40", "40 (experimental)"), ("60", "60 (irregular nas cenas pesadas)"), ("none", "Sem limite (experimental)")]),
        new("display", "Tela", "Como a janela do jogo aparece.",
            [("fullscreen", "Tela cheia (sem borda)"), ("borderless", "Janela sem borda"), ("windowed", "Janela com barra de título")], Section: "TELA"),
        new("vram", "Limite de VRAM", "O máximo da memória da placa que ele usa. Automático: o que o Windows dá. Menos deixa memória para outros programas.",
            [("auto", "Automático"), ("6", "6 GB"), ("8", "8 GB"), ("10", "10 GB"), ("12", "12 GB"), ("16", "16 GB"), ("20", "20 GB"), ("24", "24 GB")], Section: "MEMÓRIA"),
        new("textures", "Texturas", "Tudo carregado: mais nítido. Sob demanda: menos memória, mas numa placa cheia as texturas ficam borradas ou somem.",
            [("auto", "Automático (tudo)"), ("sharp", "Tudo carregado (nítido)"), ("ondemand", "Sob demanda (menos VRAM)")]),
        new("pc_memory", "Memória do PC", "Para PCs com 16 GB de RAM: o foxhound usa menos memória do PC. Em teste.",
            [("normal", "Normal"), ("save", "Economizar (PCs de 16 GB, em teste)")]),
        new("priority", "Prioridade do processo", "A prioridade que o Windows dá ao jogo. Mais alta pode firmar os quadros quando outros programas estão ocupados.",
            [("normal", "Normal"), ("above", "Acima do normal"), ("high", "Alta")]),
        new("water", "Água", "Com a luz da água podem aparecer manchas escuras perto de barcos e pessoas. Sem as manchas: água mais escura e mais rápida.",
            [("light", "Com a luz (pode ter manchas)"), ("nopatches", "Sem manchas (mais escura, mais rápida)")], Section: "LUZ"),
        new("ambient", "Áreas escuras", "Sem ray tracing, uma estimativa faz a luz indireta. Mais alto clareia salas e sombras.",
            [("0.6", "Mais escuras (0,6)"), ("0.8", "Como testado (0,8)"), ("1.0", "Mais claras (1,0)"), ("1.3", "Claras (1,3)"), ("1.6", "Bem claras (1,6)")]),
        new("rt", "Ray tracing", "Em teste, desligado no padrão. Por software: a luz do próprio jogo com ray tracing (custa fps e até 4 GB a mais da placa). Por hardware: usa o ray tracing da placa (só placas com DXR 1.1; nas outras fica desligado).",
            [("off", "Desligado"), ("software", "Por software (em teste)"), ("hardware", "Por hardware (em teste)")]),
        new("profile", "Perfil", "Jogadores separados no mesmo PC: cada perfil tem os seus saves e as suas opções do jogo.",
            [("1", "Perfil 1 (os saves até agora)"), ("2", "Perfil 2"), ("3", "Perfil 3"), ("4", "Perfil 4")], Section: "OUTROS"),
        new("pads", "Controles de PlayStation", "O DualSense e o DualShock 4 são lidos direto, por cabo ou Bluetooth. Escolha \"Só pelo Windows\" quando o Steam Input ou o DS4Windows já transformam o controle num de Xbox.",
            [("direct", "Ler direto (USB e Bluetooth)"), ("windows", "Só pelo Windows (Steam Input, DS4Windows)")]),
        new("fps_counter", "Contador de fps", "Um número pequeno com o fps num canto da tela.", [("off", "Desligado"), ("on", "Ligado")]),
        new("stats", "Estatísticas na tela", "Uma caixa no canto com o fps, o quadro mais longo e a memória em uso. F3 esconde e mostra durante o jogo.", [("off", "Desligado"), ("on", "Ligado")]),
        new("log", "Log", "O que cada partida grava no arquivo de log (cerca de 50 MB por hora no completo).", [("full", "Completo (para relatar erros)"), ("warn", "Só avisos")]),
    ];

    public static Dictionary<string, string> Current()
    {
        var ini = Foxhound.ReadIni();
        return Options.ToDictionary(o => o.Var, o => Foxhound.Get(ini, o.Var) is { } v && o.Values.Any(x => x.Value == v) ? v : Defaults[o.Var]);
    }

    public static void Save(IReadOnlyDictionary<string, string> changed) => Foxhound.SetValues(changed);

    public static void Reset() => Foxhound.SetValues(Defaults);

    /// <summary>A geração de quadros do DLSS (1, 3x, 4x): só roda com o DLSS ligado (Launcher.cs do foxhound).</summary>
    public static bool DlssFrameGen(string fg) => fg is "1" or "3" or "4" or "5" or "6";

    /// <summary>
    /// O que precisa mudar junto para a escolha valer (como a janela do foxhound faz): a geração de quadros do DLSS
    /// com o DLSS desligado liga o DLSS (Equilibrado); desligar o DLSS com ela ligada a desliga (senão ela ficava
    /// marcada e não rodava, sem aviso). null = nada a mudar; senão as mudanças e o porquê.
    /// </summary>
    public static (Dictionary<string, string> Also, string Why)? Fix(IReadOnlyDictionary<string, string> selected, IReadOnlyDictionary<string, string> changed)
    {
        var fg = selected.GetValueOrDefault("framegen", "0");
        var dlss = selected.GetValueOrDefault("dlss", "balanced");
        if (!DlssFrameGen(fg) || dlss != "off") return null;
        return changed.ContainsKey("dlss")
            ? (new() { ["framegen"] = "0" }, Tr.T("A geração de quadros do DLSS só roda com o DLSS ligado: ela foi desligada junto. Para gerar quadros sem DLSS, escolha AMD FSR 3."))
            : (new() { ["dlss"] = "balanced" }, Tr.T("A geração de quadros do DLSS precisa do DLSS: ele foi ligado no Equilibrado."));
    }
}

/// <summary>
/// O que o jaxe.ps1 instalado (v2026.12.07 em diante) conhece: os padrões ($Defaults), as listas de cada opção da janela
/// dele (Add-Choice e Add-Slider), os perfis por placa ($SeriesProfiles) e se ainda aceita o -Warm. Lido do próprio
/// script, então cada versão instalada vale por si. Null nas versões de antes (v2026.12.03.1, o VIctory.ps1) e no Donnie
/// AMD enquanto ele usar o jaxe.ini antigo: lá ficam as opções de sempre.
/// </summary>
public sealed class JaxeScript
{
    public required Dictionary<string, string> Defaults { get; init; }
    public required Dictionary<string, HashSet<string>> Choices { get; init; }
    public required HashSet<string> SeriesProfiles { get; init; }
    public required bool HasWarm { get; init; }
    private Dictionary<(string, string), string> RawValues { get; init; } = [];

    private static readonly Dictionary<string, (DateTime, JaxeScript?)> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>"★ full" (a estrela que a janela dele põe no valor recomendado) vale "full".</summary>
    public static string Bare(string v) => System.Text.RegularExpressions.Regex.Replace(v, "^\u2605\\s*", "");

    /// <summary>O valor do jeito que a lista dele tem (com a estrela, quando tem).</summary>
    public string Raw(string key, string bare) => RawValues.GetValueOrDefault((key, bare), bare);

    /// <summary>Só na prévia: o jaxe novo sem pasta instalada.</summary>
    public static JaxeScript? Forced { get; set; }

    /// <summary>Um jaxe novo com todas as opções e o primeiro valor de cada como padrão (para a prévia e os testes).</summary>
    public static JaxeScript FromOptions(IEnumerable<VictoryOption> options) => new()
    {
        Defaults = options.ToDictionary(o => o.Var, o => o.Values[0].Value),
        Choices = options.ToDictionary(o => o.Var, o => o.Values.Select(v => v.Value).ToHashSet()),
        SeriesProfiles = ["RX 9000", "RX 7000", "RX 6000", "Other"], HasWarm = false,
    };

    public static JaxeScript? Read(string dir)
    {
        if (Forced is not null) return Forced;
        var path = VictoryAmd.ScriptPath(dir);
        try
        {
            if (!File.Exists(path)) return null;
            var stamp = File.GetLastWriteTimeUtc(path);
            lock (Cache)
                if (Cache.TryGetValue(path, out var c) && c.Item1 == stamp) return c.Item2;
            var parsed = Parse(File.ReadAllText(path));
            lock (Cache) Cache[path] = (stamp, parsed);
            return parsed;
        }
        catch { return null; }
    }

    public static JaxeScript? Parse(string text)
    {
        var lines = text.Replace("\r", "").Split('\n');
        var start = Array.FindIndex(lines, l => l.StartsWith("$Defaults = [ordered]@{"));
        if (start < 0) return null;
        var defaults = new Dictionary<string, string>();
        for (var i = start + 1; i < lines.Length && !lines[i].TrimStart().StartsWith('}'); i++)
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(lines[i], @"(\w+)\s*=\s*'([^']*)'"))
                defaults[m.Groups[1].Value] = m.Groups[2].Value;
        // o jaxe.ini novo: perfis por placa e "Profile" nas opções; o antigo tinha Quality e Console=Auto
        if (!defaults.TryGetValue("Console", out var console) || console != "Profile" || defaults.ContainsKey("Quality")) return null;
        var choices = new Dictionary<string, HashSet<string>>();
        var raw = new Dictionary<(string, string), string>();
        foreach (var l in lines)
        {
            var m = System.Text.RegularExpressions.Regex.Match(l, @"^\s*Add-(?:Choice|Slider)\s+\S+\s+'[^']*'\s+'(\w+)'\s+\(?@\((.*)$");
            if (!m.Success) continue;
            var set = new HashSet<string>();
            foreach (System.Text.RegularExpressions.Match v in System.Text.RegularExpressions.Regex.Matches(m.Groups[2].Value, @"(\$Star\s*\+\s*)?(?:'([^']*)'|""([^""]*)"")"))
            {
                var value = v.Groups[2].Success ? v.Groups[2].Value : v.Groups[3].Value;
                set.Add(value);
                if (v.Groups[1].Success) raw[(m.Groups[1].Value, value)] = "\u2605 " + value;
            }
            choices[m.Groups[1].Value] = set;
        }
        var profiles = new HashSet<string>();
        if (lines.FirstOrDefault(l => l.StartsWith("$SeriesProfiles = ")) is { } sp)
            foreach (System.Text.RegularExpressions.Match v in System.Text.RegularExpressions.Regex.Matches(sp, "'([^']*)'")) profiles.Add(v.Groups[1].Value);
        var param = lines.FirstOrDefault(l => l.StartsWith("param(")) ?? "";
        return new JaxeScript
        {
            Defaults = defaults, Choices = choices, SeriesProfiles = profiles, RawValues = raw,
            HasWarm = param.Contains("$Warm", StringComparison.OrdinalIgnoreCase),
        };
    }
}
