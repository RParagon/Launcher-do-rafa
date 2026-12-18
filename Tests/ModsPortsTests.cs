using LauncherDoRafa;

/// <summary>
/// MODS nos ports da segunda leva (12/12/2026): Donnie Alpha, Clancy, Sherex AMD, Port Gellhorn, 4 Players Co-op, MiniXS,
/// Donnie, sixmoon, SandBar e Turing. As pastas de cada um, as receitas, a sugestão para quem está num port sem carregador
/// e o LARP_NO_MODS que sai só com um mod ligado.
/// </summary>
static class ModsPortsTests
{
    private static string Exe(string dir, string name)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, "x");
        return path;
    }

    private static string? NoMods(System.Diagnostics.ProcessStartInfo psi) => psi.Environment.TryGetValue("LARP_NO_MODS", out var v) ? v : null;

    public static void Run(string game, Action<bool, string> check)
    {
        Directory.CreateDirectory(game);
        var oldDonnie = Environment.GetEnvironmentVariable("DONNIE_HOME");
        var oldSixmoon = Environment.GetEnvironmentVariable("SIXMOON_HOME");
        Environment.SetEnvironmentVariable("DONNIE_HOME", Path.Combine(game, "_donnie-home"));
        Environment.SetEnvironmentVariable("SIXMOON_HOME", Path.Combine(game, "_sixmoon-home"));
        try { Body(game, check); }
        finally
        {
            Environment.SetEnvironmentVariable("DONNIE_HOME", oldDonnie);
            Environment.SetEnvironmentVariable("SIXMOON_HOME", oldSixmoon);
        }
    }

    private static void Body(string game, Action<bool, string> check)
    {
        var all = ExtraMods.All.ToDictionary(m => m.Id);
        string[] added = [Larp.AlphaKey, Larp.AlphaAmdKey, Larp.ClancyKey, Larp.SherexKey, Larp.GellhornKey, Larp.Coop4Key, MiniVi.Key, Donnie.Key, "sixmoon", SandBar.Key, Turing.Key];
        check(added.All(ExtraMods.Supported), "MODS: the second wave of ports is on the list");
        check(ExtraMods.Ports.Distinct().Count() == ExtraMods.Ports.Length, "MODS: no port twice on the list");
        string[] without = ["nvidia", "amd", "foxhound", "coolfox", "mandy", "scarlett", Donnie.AmdKey, OldWolf.Key, Belobug.Key, Bogdy.Key, Leila.Key, Whiplash.AmdKey, Whiplash.NvidiaKey, "xmem", LarpXmem.Key, PengVin.Key];
        check(!without.Any(ExtraMods.Supported), "MODS: the ports with no mod loader stay out");
        var oldWolf = Exe(Path.Combine(game, OldWolf.Folder), OldWolf.ExeName);
        check(ExtraMods.FoldersOf(OldWolf.Key, game) is null, "MODS: Old Wolf installed still has no mods folder");

        // o larp com a "bin": a "mods" ao lado dela
        foreach (var (port, folder, exe) in new[]
                 {
                     (Larp.AlphaKey, "donnie-alpha", "donnie-alpha.exe"), (Larp.AlphaAmdKey, "donnie-alpha-amd", "donnie-alpha.exe"),
                     (Larp.ClancyKey, "clancy", "clancy.exe"), (Larp.Coop4Key, "coop4", "larp-coop.exe"),
                 })
        {
            var bin = Path.Combine(game, folder, "bin");
            check(ExtraMods.FoldersOf(port, game) is null, $"MODS {port}: not installed, no folders");
            Exe(bin, exe);
            var f = ExtraMods.FoldersOf(port, game);
            check(f is not null && f.Bin == bin && f.Mods == Path.Combine(game, folder, "mods") && f.Root == Path.Combine(game, folder), $"MODS {port}: mods beside bin");
        }
        // o .exe na raiz do pacote: a "mods" ao lado dele
        foreach (var (port, folder, exe) in new[] { (Larp.SherexKey, "sherex-amd", "vodka.exe"), (Larp.GellhornKey, "port-gellhorn", "larp.exe"), (MiniVi.Key, MiniVi.Folder, MiniVi.ExeName) })
        {
            var dir = Path.Combine(game, folder);
            Exe(dir, exe);
            var f = ExtraMods.FoldersOf(port, game);
            check(f is not null && f.Bin == dir && f.Mods == Path.Combine(dir, "mods") && f.Root == dir, $"MODS {port}: mods beside the exe");
        }
        // a "mods" da pasta do port (DONNIE_HOME, SIXMOON_HOME, VICTORY_HOME)
        Exe(Path.Combine(game, Donnie.Folder), Donnie.ExeName);
        var fd = ExtraMods.FoldersOf(Donnie.Key, game);
        check(fd is not null && fd.Mods == Path.Combine(game, "_donnie-home", "mods") && fd.Root == Path.Combine(game, "_donnie-home"), "MODS Donnie: <DONNIE_HOME>\\mods");
        Exe(Path.Combine(game, "sixmoon"), "sixmoon.exe");
        var fs = ExtraMods.FoldersOf("sixmoon", game);
        check(fs is not null && fs.Mods == Path.Combine(game, "_sixmoon-home", "mods"), "MODS sixmoon: <SIXMOON_HOME>\\mods");
        Exe(Path.Combine(game, SandBar.Folder), SandBar.ExeName);
        Exe(Path.Combine(game, Turing.Folder), Turing.ExeName);
        var fsb = ExtraMods.FoldersOf(SandBar.Key, game);
        var ftu = ExtraMods.FoldersOf(Turing.Key, game);
        check(fsb is not null && fsb.Mods == Path.Combine(SandBar.Home, "mods") && fsb.Root == Path.Combine(game, SandBar.Folder), "MODS SandBar: its VICTORY_HOME mods, record beside victory.exe");
        check(ftu is not null && ftu.Mods == Path.Combine(Turing.Home, "mods") && ftu.Root == Path.Combine(game, Turing.Folder), "MODS Turing: its VICTORY_HOME mods");

        // as receitas
        check(all["vise"].For(Larp.AlphaKey) == all["vise"].Larp && all["vise"].For(Larp.ClancyKey) == all["vise"].Larp && all["vise"].For(Donnie.Key) == all["vise"].Darner,
              "MODS: the larp ports take the larp recipe, Donnie and the VIctory ones the Darner one");
        check(added.All(p => !all["kerosene"].On(p) && !all["spotify-radio"].On(p)), "MODS: no Kerosene (nor its addons) on the new ports");
        check(all["vise"].On(Larp.AlphaKey) && all["vicecam"].On(Larp.AlphaKey) && all["larpfpv"].On(Larp.GellhornKey) && all["menyoo"].On(Larp.Coop4Key), "MODS: the larp ports take the .asi mods too");
        check(ExtraMods.DllOnly(Donnie.Key) && ExtraMods.DllOnly("sixmoon") && ExtraMods.DllOnly(SandBar.Key) && ExtraMods.DllOnly(Turing.Key) && !ExtraMods.DllOnly(Darner.Key) && !ExtraMods.DllOnly(Larp.AlphaKey),
              "MODS: the ports that load only loose .dll files");
        check(new[] { Donnie.Key, "sixmoon", SandBar.Key, Turing.Key }.All(p => !all["vicecam"].On(p) && !all["vimenu"].On(p) && !all["vicemon"].On(p) && !all["larpfpv"].On(p)),
              "MODS: no loose .asi mod where only .dll loads");
        check(new[] { Donnie.Key, "sixmoon", SandBar.Key, Turing.Key }.All(p => all["fp-drivecam"].On(p) && all["protagonist-swap"].On(p) && all["vise"].On(p) && all["flying-cars"].On(p)),
              "MODS: the .dll mods and the ones beside the exe stay where only .dll loads");
        check(all["vicecam"].On(Darner.Key) && all["vicecam"].On(JaxeNvidia.Key) && all["kerosene"].On(Larp.Key) && all["kerosene"].On(Darner.Key), "MODS: the first ports are unchanged");

        // quem está num port sem carregador: um com carregador instalado, ou o Donnie Alpha da placa
        check(ExtraMods.Suggest([], amd: false) == Larp.AlphaKey && ExtraMods.Suggest([], amd: true) == Larp.AlphaAmdKey, "MODS: suggests Donnie Alpha for the card");
        check(ExtraMods.Suggest(["foxhound", Larp.ClancyKey, Larp.Key], amd: true) == Larp.ClancyKey, "MODS: suggests an installed port with a loader first");

        // importar: nos que só carregam .dll, um .asi é recusado; uma .dll vai para a mods da pasta do port
        var asi = Exe(Path.Combine(game, "_baixados"), "Meu.asi");
        var dll = Exe(Path.Combine(game, "_baixados"), "Meu.dll");
        try { ExtraMods.Import(Donnie.Key, fd!, asi); check(false, "MODS Donnie: an .asi is refused"); }
        catch (InvalidDataException) { check(!Directory.Exists(fd!.Mods) || !Directory.EnumerateFiles(fd.Mods).Any(), "MODS Donnie: an .asi is refused, nothing written"); }
        ExtraMods.Import(Donnie.Key, fd!, dll);
        check(File.Exists(Path.Combine(fd!.Mods, "Meu.dll")) && ExtraMods.AnyOn(Donnie.Key, game), "MODS Donnie: a .dll goes to <DONNIE_HOME>\\mods");

        // o Sherex, o Gellhorn e o 4 Players Co-op abrem sem mods; com um mod ligado, a pasta mods vale
        var none = new Dictionary<string, string>();
        // o preset do Gellhorn (o do pacote dele traz LARP_NO_MODS=1: "Only larp itself runs")
        Directory.CreateDirectory(Path.Combine(game, "port-gellhorn", "presets"));
        File.WriteAllText(Path.Combine(game, "port-gellhorn", "presets", "larp-rx7600.txt"), "# Only larp itself runs\nLARP_NO_MODS=1\n");
        foreach (var (port, exe) in new[]
                 {
                     (Larp.SherexKey, Path.Combine(game, "sherex-amd", "vodka.exe")), (Larp.GellhornKey, Path.Combine(game, "port-gellhorn", "larp.exe")),
                     (Larp.Coop4Key, Path.Combine(game, "coop4", "bin", "larp-coop.exe")),
                 })
        {
            var lp = Larp.Of(port);
            check(NoMods(lp.PlayInfo(exe, game, none)) == "1" && !ExtraMods.AnyOn(port, game), $"MODS {port}: no mod, opens without mods as its authors do");
            var f = ExtraMods.FoldersOf(port, game)!;
            var name = ExtraMods.Import(port, f, dll);
            check(!lp.PlayInfo(exe, game, none).Environment.ContainsKey("LARP_NO_MODS"), $"MODS {port}: a mod on, the mods folder loads");
            ExtraMods.SetEnabled(ExtraMods.ImportPrefix + name.ToLowerInvariant(), f, false);
            check(NoMods(lp.PlayInfo(exe, game, none)) == "1", $"MODS {port}: the mod off, back to no mods");
        }
        var alphaExe = Path.Combine(game, "donnie-alpha", "bin", "donnie-alpha.exe");
        check(!Larp.AlphaPort.PlayInfo(alphaExe, game, none).Environment.ContainsKey("LARP_NO_MODS"), "MODS Donnie Alpha: loads its mods folder (no LARP_NO_MODS)");
        File.Delete(oldWolf);
    }
}
