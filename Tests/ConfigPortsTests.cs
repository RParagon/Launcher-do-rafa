using LauncherDoRafa;

/// <summary>O CONFIGURAR de cada port: as variáveis que cada escolha monta, iguais às do launcher dele.</summary>
static class ConfigPortsTests
{
    public static void Run(Action<bool, string> check)
    {
        ReVictoryTests(check);
        JaxeTests(check);
        StaleFixes(check);
    }

    private static void StaleFixes(Action<bool, string> check)
    {
        // Victory NVIDIA: sem 1080 no Series S (S_MODES no menu.rs: com a cena em 1080 o jogo para nas telas de abertura)
        var sres = VictorySettings.Options.First(o => o.Var == "VICTORY_MENU_S_RES");
        check(sres.Values.All(v => v.Value != "1080") && VictorySettings.SeriesSSizes.All(s => s.Height != "1080"), "Victory NVIDIA: no 1080 on Series S");
        // cool_fox: os tamanhos que o jogo tem (MODES no resolution.rs), escala até 0,5 e até 4 níveis de textura
        var cf = CoolFoxSettings.Options;
        check(cf.First(o => o.Var == "VICTORY_OUTPUT").Values.Select(v => v.Value).SequenceEqual(["", "1280x720", "1664x936", "1920x1080", "2560x1440", "3840x2160"]), "cool_fox: output sizes the game has");
        check(cf.First(o => o.Var == "VICTORY_RENDER_SCALE").Values.Any(v => v.Value == "0.5") && cf.First(o => o.Var == "VICTORY_TEXTURE_DROP_MIPS").Values.Any(v => v.Value == "4"), "cool_fox: scale 0.5 and 4 mips");
        // Whiplash AMD (v1): o DRED leve do scripts\play.ps1 deles
        check(Whiplash.AmdEnv(new Dictionary<string, string>(), "x")["VICTORY_D3D12_DRED"] == "light", "Whiplash AMD: DRED light as play.ps1");
    }

    private static void JaxeTests(Action<bool, string> check)
    {
        // o jaxe.ps1 antigo (v2026.12.03.1 e o Donnie AMD): Quality e Console=Auto, com o -Warm
        const string old = "param([switch]$NoGui, [switch]$Warm)\n$Defaults = [ordered]@{\n    GameDir = ''; Quality = 'Auto'; Console = 'Auto'; Mouse = 'On'\n}\n";
        check(JaxeScript.Parse(old) is null, "jaxe: the old jaxe.ini keeps the old options");
        // o novo (como a v2026.12.12.2): perfis, "Profile", sem -Warm, listas e estrela no valor recomendado
        const string neu = "param([switch]$NoGui, [int]$Tune = 0, [switch]$Benchmark)\n"
            + "$Defaults = [ordered]@{\n    GameDir = ''; Profile = 'Auto'; Console = 'Profile'; Upscaler = 'Profile'; FrameGen = 'Off'; AntiLag = 'On'; StreamBudget = 'Auto'\n"
            + "    D_texture_detail = 'Profile'\n}\n"
            + "$SeriesProfiles = 'RX 9000', 'RX 7000', 'RX 6000', 'Other'\n"
            + "Add-Choice $sec 'Console profile' 'Console' @('Profile', 'Series X', 'Series S')\n"
            + "Add-Choice $sec 'Upscaler' 'Upscaler' @('Profile', 'Game', 'FSR', 'Off')\n"
            + "Add-Choice $sec 'Frame generation' 'FrameGen' @('Off', 'FSR 2x', 'XeSS 2x')\n"
            + "Add-Choice $sec 'Streaming memory' 'StreamBudget' (@('Auto') + (16..60 | ForEach-Object { \"$($_ * 100) MB\" }) + @(\"Game's own (6236 MB)\"))\n"
            + "Add-Choice $sec 'Textures' 'D_texture_detail' @('Profile', ($Star + 'full'), '1 level down', '2 levels down')\n";
        var js = JaxeScript.Parse(neu);
        check(js is { HasWarm: false } && js.Defaults["AntiLag"] == "On" && js.SeriesProfiles.Contains("RX 6000"), "jaxe: the new jaxe.ini, its defaults and no -Warm");
        check(js!.Choices["Upscaler"].SetEquals(["Profile", "Game", "FSR", "Off"]) && js.Choices["StreamBudget"].Contains("Game's own (6236 MB)"), "jaxe: the lists of the installed version");
        check(js.Raw("D_texture_detail", "full") == "\u2605 full" && JaxeScript.Bare("\u2605 full") == "full" && js.Raw("Console", "Series S") == "Series S", "jaxe: the starred value is written as the script has it");
        JaxeScript.Forced = js;
        try
        {
            var opts = VamdSettings.OptionsFor("x");
            check(opts.Any(o => o.Var == "Profile") && !opts.Any(o => o.Var == "Ultimate") && !opts.Any(o => o.Var == "Quality"), "jaxe: only the options this version has");
            check(opts.First(o => o.Var == "Upscaler").Values.All(v => v.Value != "XeSS"), "jaxe: a value this version lacks is left out");
            check(opts.First(o => o.Var == "StreamBudget").Values.Any(v => v.Value == "3000 MB"), "jaxe: streaming memory steps");
            check(opts.First(o => o.Var == "AntiLag").Values[0].Value == "On", "jaxe: the version's default comes first");
            check(opts.First().Section == "IMAGEM" && opts.First(o => o.Var == "Upscaler").Section == "UPSCALER" && opts.First(o => o.Var == "D_texture_detail").Section == "DETALHE", "jaxe: each section on its first shown option");
        }
        finally { JaxeScript.Forced = null; }
    }

    private static void ReVictoryTests(Action<bool, string> check)
    {
        var none = new Dictionary<string, string>();
        // os padrões do launcher dele (v0.10.0) numa AMD
        var amd = ReVictory.Env(none, nvidia: false, logical: 16);
        check(amd["VICTORY_NVIDIA"] == "0" && amd["VICTORY_FSR_VERSION"] == "4" && amd["VICTORY_INPLACE"] == "1" && !amd.ContainsKey("VICTORY_FRAMEGEN_VERSION"), "ReVIctory AMD: FSR 4, inplace 1, no NVIDIA mode");
        check(amd["VICTORY_HDR10"] == "auto" && amd["VICTORY_PERFORMANCE_MODE"] == "1" && !amd.ContainsKey("VICTORY_TITLE_QUALITY") && amd["VICTORY_LOD_SCALE"] == "0.85", "ReVIctory: HDR, PC quality and performance mode on by default");
        check(amd["VICTORY_JOIN_BORROW"] == "1" && amd["VICTORY_RT_PRESET"] == "nort" && amd["VICTORY_CARD_BUFFERS_MIN_KB"] == "256" && amd["VICTORY_PIPELINE_WAIT_MS"] == "5", "ReVIctory: gpu-opt on by default, new fast set");
        check(!amd.ContainsKey("VICTORY_THIN_THREADS") && amd["VICTORY_WIDE_THREADS"] == "5", "ReVIctory: auto threads leave THIN to the game");
        check(amd["VICTORY_KBM_GTA"] == "1" && amd["VICTORY_MOUSE_CAMERA"] == "direct" && amd["VICTORY_PROMPTS"] == "auto", "ReVIctory: full KBM and auto prompts by default");
        check(!amd.ContainsKey("VICTORY_BVH_BUILDER") && !amd.ContainsKey("VICTORY_RELAY") && amd["VICTORY_FSR_4K"] == "0" && amd["VICTORY_DLSS"] == "0", "ReVIctory: no stale base vars, upscaler off");
        check(!amd.ContainsKey("VICTORY_OUTPUT") && !amd.ContainsKey("VICTORY_ULTRAWIDE"), "ReVIctory: 4K output by default");
        // NVIDIA: o modo NVIDIA e DLSS + geração de quadros do DLSS 2x quando o upscaler e a geração estão ligados
        var nv = ReVictory.Env(new Dictionary<string, string> { ["REV_FSR"] = "quality", ["REV_FRAMEGEN"] = "1" }, nvidia: true, logical: 16);
        check(nv["VICTORY_NVIDIA"] == "1" && nv["VICTORY_RELAY_COPY"] == "0" && nv["VICTORY_FSR_VERSION"] == "3" && !nv.ContainsKey("VICTORY_INPLACE"), "ReVIctory NVIDIA: NVIDIA set, FSR 3.1, no inplace");
        check(nv["VICTORY_DLSS"] == "1" && nv["VICTORY_DLSS_FRAMEGEN"] == "1" && nv["VICTORY_DLSS_FG_MULT"] == "2" && nv["VICTORY_FSR_FRAMEGEN"] == "0" && nv["VICTORY_FSR_4K"] == "quality", "ReVIctory NVIDIA: DLSS + DLSS FG 2x");
        var nvFsrFg = ReVictory.Env(new Dictionary<string, string> { ["REV_FSR"] = "quality", ["REV_FRAMEGEN"] = "1", ["REV_DLSS_FG"] = "0" }, nvidia: true, logical: 16);
        check(nvFsrFg["VICTORY_FSR_FRAMEGEN"] == "1" && nvFsrFg["VICTORY_DLSS_FRAMEGEN"] == "0" && !nvFsrFg.ContainsKey("VICTORY_DLSS_FG_MULT"), "ReVIctory NVIDIA: DLSS FG off uses FSR frame gen");
        var amdDlss = ReVictory.Env(new Dictionary<string, string> { ["REV_FSR"] = "quality", ["REV_FRAMEGEN"] = "1", ["REV_DLSS_FG"] = "4" }, nvidia: false, logical: 16);
        check(amdDlss["VICTORY_DLSS"] == "0" && amdDlss["VICTORY_FSR_FRAMEGEN"] == "1" && !amdDlss.ContainsKey("VICTORY_DLSS_FG_MULT"), "ReVIctory AMD: no DLSS whatever was saved");
        // saída, ultrawide e Series S
        var uw = ReVictory.Env(new Dictionary<string, string> { ["REV_OUTPUT"] = "3440x1440" }, false, 16);
        check(uw["VICTORY_OUTPUT"] == "3440x1440" && uw["VICTORY_ULTRAWIDE"] == "1", "ReVIctory: 21:9 output turns ultrawide on");
        var s = ReVictory.Env(new Dictionary<string, string> { ["REV_SERIES_S"] = "1", ["REV_OUTPUT"] = "2560x1440" }, false, 16);
        check(s["VICTORY_OUTPUT"] == "1920x1080" && !s.ContainsKey("VICTORY_ULTRAWIDE"), "ReVIctory: Series S keeps 1080p");
        var s720 = ReVictory.Env(new Dictionary<string, string> { ["REV_SERIES_S"] = "1", ["REV_OUTPUT"] = "1280x720" }, false, 16);
        check(s720["VICTORY_OUTPUT"] == "1280x720", "ReVIctory: Series S keeps smaller outputs");
        // as escolhas que desligam
        var off = ReVictory.Env(new Dictionary<string, string> { ["REV_GPU_OPT"] = "0", ["REV_PERF"] = "0", ["REV_HDR"] = "0", ["REV_KBM"] = "0", ["REV_RT"] = "1", ["REV_THREADS"] = "max", ["REV_INPLACE"] = "0", ["REV_PROMPTS"] = "xbox", ["REV_HDR_PEAK"] = "1000" }, false, 40);
        check(!off.ContainsKey("VICTORY_JOIN_BORROW") && off.ContainsKey("VICTORY_TITLE_QUALITY") && !off.ContainsKey("VICTORY_HDR10") && !off.ContainsKey("VICTORY_HDR_MAX_NITS"), "ReVIctory: gpu-opt, performance mode and HDR off");
        check(!off.ContainsKey("VICTORY_KBM_GTA") && off["VICTORY_HW_RT"] == "1" && off["VICTORY_THIN_THREADS"] == "32" && !off.ContainsKey("VICTORY_INPLACE") && !off.ContainsKey("VICTORY_PROMPTS"), "ReVIctory: KBM off, RT, max threads, no inplace, Xbox prompts");
        var safe = ReVictory.Env(new Dictionary<string, string> { ["REV_SAFE"] = "1" }, false, 16);
        check(safe["VICTORY_UNDER_WIDE"] == "0" && !safe.ContainsKey("VICTORY_PORT_GUARD") && !safe.ContainsKey("VICTORY_JOIN_BORROW"), "ReVIctory: safe mode turns the four off");
        check(ReVictory.NvidiaCard("NVIDIA GeForce RTX 4070 32.0.15") && ReVictory.NvidiaCard("Intel(R) UHD 630 | NVIDIA GeForce RTX 3060") && !ReVictory.NvidiaCard("AMD Radeon RX 9070 XT") && !ReVictory.NvidiaCard(""), "ReVIctory: NVIDIA card detection");
    }
}
