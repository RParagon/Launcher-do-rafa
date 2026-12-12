using LauncherDoRafa;

/// <summary>O CONFIGURAR de cada port: as variáveis que cada escolha monta, iguais às do launcher dele.</summary>
static class ConfigPortsTests
{
    public static void Run(Action<bool, string> check)
    {
        ReVictoryTests(check);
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
