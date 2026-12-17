using System.IO.Compression;
using LauncherDoRafa;

/// <summary>
/// Mods que só publicam o código (NicxHVTContracts 1.0.0: a release sem zip anexado): o commit da tag pela lista do git e a
/// instalação da pasta scripts do zip do código, por cima do VISE. E o Protagonist Swap com o arquivo próprio do VODKA.
/// </summary>
static class HvtModTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        Directory.CreateDirectory(root);

        // ---- o commit da tag na lista do git (info/refs): tag simples e anotada (a linha "^{}" é a do commit)
        var refs = "001e# service=git-upload-pack\n0000" +
                   "003dfc416359ba9a0dfc652d3203b1753876b016f43c refs/tags/1.0.0\n" +
                   "003f1111111111111111111111111111111111111111 refs/tags/1.0.0-b\n" +
                   "003f2222222222222222222222222222222222222222 refs/tags/v2.0.0\n" +
                   "00423333333333333333333333333333333333333333 refs/tags/v2.0.0^{}\n0000";
        check(GitHub.CommitOfTag(refs, "1.0.0") == "fc416359ba9a0dfc652d3203b1753876b016f43c", "source mods: the commit of a lightweight tag (not the one of 1.0.0-b)");
        check(GitHub.CommitOfTag(refs, "v2.0.0") == new string('3', 40), "source mods: an annotated tag gives its commit");
        check(GitHub.CommitOfTag(refs, "9.9.9") is null, "source mods: no such tag");

        // ---- o HVT Contracts: precisa do VISE, só o código, a pasta scripts
        var hvt = ExtraMods.All.Single(m => m.Id == "hvt-contracts");
        var vise = ExtraMods.All.Single(m => m.Id == "vise");
        check(hvt.Larp.Source && hvt.Needs.SequenceEqual(new[] { "vise" }) && hvt.On(Larp.SherexKey) && hvt.On(Larp.Key) && hvt.On(Darner.Key),
              "HVT Contracts: source-only recipe, needs VISE, on the larp and VIctory ports");
        check(System.Text.RegularExpressions.Regex.IsMatch("NicxHVTContracts-1.0.0.zip", hvt.Larp.Asset)
              && System.Text.RegularExpressions.Regex.IsMatch("NicxHVTContracts-v1.0.1.zip", hvt.Larp.Asset), "HVT Contracts: the source zip name and a future attached zip");

        var game = Path.Combine(root, "game");
        var dir = Path.Combine(game, "sherex-amd");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "vodka.exe"), "x");
        var f = ExtraMods.FoldersOf(Larp.SherexKey, game)!;
        var hvtZip = Zip(Path.Combine(root, "NicxHVTContracts-1.0.0.zip"), "NicxHVTContracts-fc41635/",
            "README.md", "scripts/hitman_contracts.luau", "scripts/hitman_contracts/icon_contracts.png", "scripts/lib/hitman_board.luau", "scripts/lib/hitman_view.luau");
        Throws(() => ExtraMods.Install(hvt, Larp.SherexKey, f, hvtZip, "1.0.0"), check, "HVT Contracts: refused without VISE");

        var viseZip = Zip(Path.Combine(root, "VISE-Runner-Bundle-0.5.2-windows-x64.zip"), "VISE-Runner-Bundle-0.5.2-windows-x64/",
            "xinput1_4.dll", "vise_core.dll", "vise.ini", "plugins/vise-menu.asi", "plugins/vise-luau.asi", "scripts/lib/phone_app.luau", "scripts/lib/npc_director.luau");
        ExtraMods.Install(vise, Larp.SherexKey, f, viseZip, "v0.5.2");
        ExtraMods.Install(hvt, Larp.SherexKey, f, hvtZip, "1.0.0");
        string S(string p) => Path.Combine(f.Bin, "scripts", p);
        check(File.Exists(S("hitman_contracts.luau")) && File.Exists(S("hitman_contracts/icon_contracts.png")) && File.Exists(S("lib/hitman_board.luau"))
              && File.Exists(S("lib/phone_app.luau")) && !File.Exists(Path.Combine(f.Bin, "README.md")) && ExtraMods.Complete(hvt, Larp.SherexKey, f),
              "HVT Contracts: its scripts beside VISE's own, nothing else from the zip");
        // atualizar o VISE com o HVT instalado (o JOGAR faz sozinho): antes parava em "o HVT usa o VISE: remova antes"
        ExtraMods.Install(vise, Larp.SherexKey, f, viseZip, "v0.5.3");
        check(ExtraMods.Installed(f)["vise"].Version == "v0.5.3" && ExtraMods.Complete(vise, Larp.SherexKey, f) && ExtraMods.Complete(hvt, Larp.SherexKey, f),
              "VISE: updates with a mod that needs it installed, and that mod stays complete");
        Throws(() => ExtraMods.Remove(vise, f), check, "VISE: removing it (not updating) is still refused while HVT uses it");
        ExtraMods.Remove(hvt, f);
        check(!File.Exists(S("hitman_contracts.luau")) && !File.Exists(S("lib/hitman_view.luau")) && File.Exists(S("lib/phone_app.luau")) && File.Exists(S("lib/npc_director.luau")),
              "HVT Contracts: removing takes only its files, VISE's libraries stay");

        // ---- Protagonist Swap: o do VODKA na mods (alpha-2.2), o winmm.dll nos outros do larp, o do Darner no VIctory
        var ps = ExtraMods.All.Single(m => m.Id == "protagonist-swap");
        check(ps.For(Larp.VodkaKey).Steps.Single().From == "for-VODKA/protagonist-swap.dll" && ps.For(Larp.SherexKey).Steps.Single().To == ExtraMods.Place.Mods
              && ps.For(Larp.Key).Steps.Single().From == "for-CNF/winmm.dll" && ps.For(Darner.Key).Steps.Single().From == "for-Darner/protagonist-swap.dll",
              "Protagonist Swap: VODKA engine gets its own file in mods; larp keeps winmm.dll; Darner its DLL");

        // ---- Menyoo DX12 4.3.1 (report #199): o zip traz só o menyooConfig.example.ini, não o menyooConfig.ini
        var menyoo = ExtraMods.All.Single(m => m.Id == "menyoo");
        var mgame = Path.Combine(root, "game-menyoo");
        var mdir = Path.Combine(mgame, "sherex-amd");
        Directory.CreateDirectory(mdir);
        File.WriteAllText(Path.Combine(mdir, "vodka.exe"), "x");
        var mf = ExtraMods.FoldersOf(Larp.SherexKey, mgame)!;
        var newZip = Zip(Path.Combine(root, "Menyoo-DX12-4.3.1-Windows-x64.zip"), "Menyoo-DX12-4.3.1-Windows-x64/",
            "dxgi.dll", "menyooStuff/menyooConfig.example.ini", "menyooStuff/version.txt");
        ExtraMods.Install(menyoo, Larp.SherexKey, mf, newZip, "v4.3.1");
        check(ExtraMods.Complete(menyoo, Larp.SherexKey, mf) && File.Exists(Path.Combine(mf.Bin, "menyooStuff", "menyooConfig.example.ini")),
            "Menyoo 4.3.1: installs with only menyooConfig.example.ini");
        var oldZip = Zip(Path.Combine(root, "Menyoo-DX12-4.3.0-Windows-x64.zip"), "Menyoo-DX12-4.3.0-Windows-x64/",
            "dxgi.dll", "menyooStuff/menyooConfig.ini");
        ExtraMods.Install(menyoo, Larp.SherexKey, mf, oldZip, "v4.3.0");
        check(ExtraMods.Complete(menyoo, Larp.SherexKey, mf), "Menyoo 4.3.0: the old layout still installs");
        var badZip = Zip(Path.Combine(root, "Menyoo-DX12-9.9.9-Windows-x64.zip"), "Menyoo-DX12-9.9.9-Windows-x64/", "dxgi.dll");
        Throws(() => ExtraMods.Install(menyoo, Larp.SherexKey, mf, badZip, "v9.9.9"), check, "Menyoo: a package with no config at all is still refused");

        // ---- Modmee 0.37+ (report #235): o zip "Universal" com o editor em payload/editor/plugins, e a payload do VISE fica de fora
        var modmee = ExtraMods.All.Single(m => m.Id == "modmee");
        foreach (var (label, prefix) in new[] { ("at the root", ""), ("inside a folder", "Modmee-Universal/") })
        {
            var gdir = Path.Combine(root, "game-modmee" + prefix.Length);
            var vdir = Path.Combine(gdir, "sherex-amd");
            Directory.CreateDirectory(vdir);
            File.WriteAllText(Path.Combine(vdir, "vodka.exe"), "x");
            var gf = ExtraMods.FoldersOf(Larp.SherexKey, gdir)!;
            ExtraMods.Install(vise, Larp.SherexKey, gf, viseZip, "v0.5.2");
            var uni = Zip(Path.Combine(root, "ModmeeCharacterEditor-0.38.4-Universal.zip"), prefix,
                "Install Modmee.exe", "Modmee-source.zip", "payload/files.sha256", "payload/editor/plugins/modmee.asi",
                "payload/editor/plugins/modmee_core/modmee_core.dll", "payload/editor/plugins/modmee_people.txt", "payload/vise/vise_core.dll");
            check(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(uni), modmee.Larp.Asset), "Modmee: the Universal zip name matches");
            ExtraMods.Install(modmee, Larp.SherexKey, gf, uni, "v0.38.4");
            check(ExtraMods.Complete(modmee, Larp.SherexKey, gf) && File.Exists(Path.Combine(gf.Bin, "plugins", "modmee_people.txt"))
                  && !File.Exists(Path.Combine(gf.Bin, "Install Modmee.exe")) && !File.Exists(Path.Combine(gf.Bin, "payload", "vise", "vise_core.dll")),
                  "Modmee 0.37+: the editor from payload/editor/plugins, " + label + "; not the installer or VISE's payload");
        }
    }

    static string Zip(string path, string prefix, params string[] names)
    {
        if (File.Exists(path)) File.Delete(path);
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var n in names)
            using (var w = new StreamWriter(z.CreateEntry(prefix + n).Open())) w.Write(n);
        return path;
    }

    static void Throws(Action a, Action<bool, string> check, string what)
    {
        try { a(); check(false, what + " (no exception)"); }
        catch (Exception) { check(true, what); }
    }
}
