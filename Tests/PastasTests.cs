using LauncherDoRafa;

/// <summary>PASTAS: o larp, os da família dele e o MiniXS em outra pasta (sem gravar nada na conta do Windows).</summary>
static class PastasTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        var larp = Larp.Of(Larp.Key);
        check(larp.Home == larp.DefaultHome && PortData.Home(Larp.Key) == larp.DefaultHome, "larp: the default folder until one is chosen");
        var chosen = PortData.TargetFor(Larp.Key, Path.Combine(root, "D-Jogos"));
        check(chosen.EndsWith(Path.Combine("D-Jogos", "larp")), "larp: the chosen folder gets a larp folder of its own");
        check(PortData.TargetFor(Larp.AmdKey, Path.Combine(root, "D-Jogos")).EndsWith("larp-amd"), "larp AMD: its own folder, not larp's");
        var s = new Settings();
        s.PortHomes[Larp.Key] = chosen;
        s.PortHomes[MiniVi.Key] = Path.Combine(root, "mx", MiniVi.HomeFolder);
        var before = Environment.GetEnvironmentVariable("LARP_DATA_DIR");
        PortData.Apply(s);
        check(larp.Home == chosen && larp.DataDir == Path.Combine(chosen, "data") && larp.CacheDir == Path.Combine(chosen, "cache"), "larp: data and cache in the chosen folder");
        check(Larp.Of(Larp.AmdKey).Home == Larp.Of(Larp.AmdKey).DefaultHome, "larp AMD keeps its own folder");
        check(MiniVi.Home == s.PortHomes[MiniVi.Key] && PortData.DefaultHome(MiniVi.Key) == MiniVi.DefaultHome, "MiniXS: the chosen folder");
        check(Environment.GetEnvironmentVariable("LARP_DATA_DIR") == before, "no LARP_* left in the launcher's own environment");
        var game = Path.Combine(root, "game");
        Directory.CreateDirectory(Path.Combine(game, larp.Folder, "Larp", "bin"));
        var exe = Path.Combine(game, larp.Folder, "Larp", "bin", "larp.exe");
        File.WriteAllText(exe, "x");
        var psi = larp.PlayInfo(exe, game, new Dictionary<string, string>());
        check(psi.Environment["LARP_DATA_DIR"] == larp.DataDir && psi.Environment["LARP_CACHE_DIR"] == larp.CacheDir && larp.DataDir.StartsWith(chosen), "JOGAR opens larp with the chosen folder");
        PortData.Apply(new Settings());
        check(larp.Home == larp.DefaultHome && MiniVi.Home == MiniVi.DefaultHome, "back to the default folders");
    }
}
