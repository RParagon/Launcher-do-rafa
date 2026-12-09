using LauncherDoRafa;

/// <summary>VIctory Bogdy: o comando do JOGAR igual ao PLAY_AMD.ps1 dele, sem tocar nos outros ports.</summary>
static class BogdyTests
{
    private const ulong GB = 1UL << 30;

    public static void Run(string root, Action<bool, string> check)
    {
        var dir = Path.Combine(root, Bogdy.Folder);
        Directory.CreateDirectory(Path.Combine(dir, "scripts"));
        var exe = Path.Combine(dir, Bogdy.ExeName);
        File.WriteAllText(exe, "x");
        check(Bogdy.Exe(root, null) == exe, "Bogdy: finds its exe");
        check(ModMenu.PortDir(Bogdy.Key, root) == dir, "Bogdy: the mod menu goes beside its exe");

        string Args(System.Diagnostics.ProcessStartInfo p) => string.Join(' ', p.ArgumentList.Where((_, i) => i != 1));
        Dictionary<string, string> none = [];
        foreach (var v in new[] { "BOGDY_LIXO", "LARP_LIXO", "VICTORY_LIXO" }) Environment.SetEnvironmentVariable(v, "1");
        try
        {
            var p = Bogdy.PlayInfo(exe, root, none, "", 16 * GB);
            check(Args(p) == "run --execute --console series-x -- -skipToIIS", "Bogdy: 16 GB: " + Args(p));
            check(p.Environment["BOGDY_PRELOAD_THREADS"] == "max" && p.Environment["BOGDY_HOST_MAX_WAVE"] == "32" && p.Environment["BOGDY_DATA_DIR"] == Bogdy.DataDir, "Bogdy: the author's defaults");
            check(!p.Environment.Keys.Any(k => k.EndsWith("_LIXO")), "Bogdy: nothing from outside");
            check(!p.Environment.ContainsKey("VICTORY_PICTURE_MODE") && !p.Environment.ContainsKey("BOGDY_FRAME_RATE"), "Bogdy: F1 rules when nothing is chosen");
        }
        finally { foreach (var v in new[] { "BOGDY_LIXO", "LARP_LIXO", "VICTORY_LIXO" }) Environment.SetEnvironmentVariable(v, null); }

        check(Args(Bogdy.PlayInfo(exe, root, none, "", 8 * GB)) == "run --execute --console series-s --stream-budget 2500 -- -skipToIIS", "Bogdy: 8 GB");
        check(Args(Bogdy.PlayInfo(exe, root, none, "1080p-fsr", 6 * GB)) == "run --execute --console series-x --stream-budget 2000 -- -skipToIIS", "Bogdy: the F1 picture mode decides the console");
        var tuned = Bogdy.PlayInfo(exe, root, new Dictionary<string, string> { ["BG_PICTURE"] = "series-s-fsr", ["BG_BUDGET"] = "0", ["BG_FG"] = "off", ["BG_FPS"] = "40", ["BG_INTRO"] = "1" }, "native-1440p", 8 * GB);
        check(Args(tuned) == "run --execute --console series-s --" && tuned.Environment["VICTORY_PICTURE_MODE"] == "series-s-fsr"
              && tuned.Environment["BOGDY_FRAME_GENERATION"] == "off" && tuned.Environment["BOGDY_FRAME_RATE"] == "40", "Bogdy: CONFIGURAR wins over F1: " + Args(tuned));

        var ini = Path.Combine(root, "data", "T", "settings.ini");
        File.WriteAllText(Path.Combine(dir, "scripts", "default-settings.ini"), "; picture_mode = x\npicture_mode = default\n");
        Bogdy.FirstSettings(exe, ini);
        check(File.Exists(ini) && Bogdy.SavedPicture(ini) == "", "Bogdy: the author's settings on the first start");
        File.WriteAllText(ini, "picture_mode = series-s ; meu\n");
        Bogdy.FirstSettings(exe, ini);
        check(Bogdy.SavedPicture(ini) == "series-s", "Bogdy: the player's settings stay");
    }
}
