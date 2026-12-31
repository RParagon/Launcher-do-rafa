using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LauncherDoRafa;

/// <summary>larp iceboerg, MiniXS, atualização pequena do larp, missão e porcentagem dos saves e a página MODS.</summary>
static class PortwatchTests
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        await Light(Path.Combine(root, "leve"), check);
        Saves(Path.Combine(root, "saves-prontos"), check);
        Mods(Path.Combine(root, "mods"), check);
        Ports(Path.Combine(root, "ports"), check);
        // com internet, à mão: baixa e instala os mods de verdade (LDR_TESTAR_MODS=1)
        if (Environment.GetEnvironmentVariable("LDR_TESTAR_MODS") == "1") await RealMods(Path.Combine(root, "mods-reais"), check);
    }

    private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    private static void Put(string root, string path, string text)
    {
        var f = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
    }

    private static string Zip(string path, params (string Name, string Text)[] files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path)) File.Delete(path);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in files)
        {
            using var s = zip.CreateEntry(name).Open();
            s.Write(Encoding.UTF8.GetBytes(text));
        }
        return path;
    }

    // ---- atualização pequena do larp

    private static async Task Light(string dir, Action<bool, string> check)
    {
        static object File_(string path, string text, bool light) => new { caminho = path, tamanho = Encoding.UTF8.GetByteCount(text), sha256 = Sha(Encoding.UTF8.GetBytes(text)), leve = light };
        string Json(params object[] files) => JsonSerializer.Serialize(new { formato = 1, arquivos = files });
        var good = LightPackage.Parse(Json(File_("Larp/bin/larp.exe", "novo", true), File_("Larp/bin/dlss/nvngx.dll", "dll", false)));
        check(good is { Count: 2 }, "Light manifest must parse");
        check(LightPackage.Parse(Json(File_("../fora.exe", "x", true))) is null, "Light manifest cannot leave the folder");
        check(LightPackage.Parse("{\"formato\":2,\"arquivos\":[]}") is null && LightPackage.Parse("<html>") is null, "Unknown or broken manifest means the full package");
        check(!await LightPackage.FitsAsync(good!, dir, default), "A new install needs the full package");
        Put(dir, "Larp/bin/dlss/nvngx.dll", "dlX");
        check(!await LightPackage.FitsAsync(good!, dir, default), "A different DLL of the same size needs the full package");
        Put(dir, "Larp/bin/dlss/nvngx.dll", "dll");
        check(await LightPackage.FitsAsync(good!, dir, default), "Identical DLLs allow the light package");
        using (var zip = ZipFile.OpenRead(Zip(Path.Combine(dir, "a.zip"), ("Larp/bin/larp.exe", "novo")))) check(LightPackage.Matches(zip, good!), "Light zip matches its list");
        using (var zip = ZipFile.OpenRead(Zip(Path.Combine(dir, "b.zip"), ("Larp/bin/larp.exe", "novo"), ("extra.txt", "x")))) check(!LightPackage.Matches(zip, good!), "An extra file is refused");

        Put(dir, "Larp/bin/shader-replace/velho.dxil", "x"); Put(dir, "Larp/bin/shader-replace/novo.dxil", "x"); Put(dir, "Larp/data/save", "x");
        check(LightPackage.RemoveOldShaders(dir, ["Larp/bin/larp.exe"]) == 0, "A package without shaders removes nothing");
        check(LightPackage.RemoveOldShaders(dir, ["Larp/bin/larp.exe", "Larp/bin/shader-replace/novo.dxil"]) == 1, "Only the old shader goes");
        check(File.Exists(Path.Combine(dir, "Larp/bin/shader-replace/novo.dxil")) && File.Exists(Path.Combine(dir, "Larp/data/save")), "Current shader and data stay");
    }

    // ---- missão e porcentagem (nos saves prontos que vão dentro do launcher)

    private static void Saves(string dir, Action<bool, string> check)
    {
        foreach (var ready in ReadySave.All.Where(r => r.Available))
        {
            var zip = ready.ExtractToTemp();
            try
            {
                var inZip = SaveProgress.InZip(zip);
                var at70 = ready.Resource.Contains("historia-70", StringComparison.Ordinal); // os de capítulo têm uma missão por espaço
                check(inZip.Count >= 1 && inZip.All(s => (!at70 || s.Percent == 70) && s.Percent is > 0 and <= 100 && s.Mission.Length > 0), "Ready saves read mission and percent: " + ready.Resource);
                check(inZip.All(s => s.Slot.StartsWith("SARC")), "The profile is not a save slot");
                check(inZip.All(s => s.When.Year == 2026), "The time comes from the save itself, not from the zip");
                check(inZip.All(s => !s.Damaged && !s.Ps5), "Ready saves pass the game's own header checksum, and are Xbox saves: " + ready.Resource);
                var folder = Path.Combine(dir, Path.GetFileNameWithoutExtension(ready.Resource));
                ZipFile.ExtractToDirectory(zip, folder);
                check(SaveProgress.InFolder(folder).SequenceEqual(inZip), "Folder and zip read the same");
            }
            finally { File.Delete(zip); }
        }
        var accents = SaveProgress.InFolder(Path.Combine(dir, "historia-70-dinheiro"));
        check(accents.Any(s => s.Mission == "(Salvamento automático) Carros da companhia"), "Titles keep their accents");
        // o cabeçalho: um byte trocado no título já não confere com a soma; um save de PS5 (versão 1) confere e é reconhecido
        var money = Path.Combine(dir, "historia-70-dinheiro");
        var datas = Directory.GetFiles(money, "*", SearchOption.AllDirectories)
            .Select(f => (File: f, Bytes: File.ReadAllBytes(f), Stamp: File.GetLastWriteTime(f)))
            .Where(x => x.Bytes.Length >= SaveProgress.HeaderBytes && x.Bytes.AsSpan(0, 4).SequenceEqual("ASAV"u8)).ToList();
        var count = SaveProgress.InFolder(money).Count;
        check(datas.Count >= count && count > 0 && datas.All(x => SaveProgress.HeaderIntact(x.Bytes) == true)
              && SaveProgress.HeaderIntact(datas[0].Bytes.AsSpan(0, 0x100)) is null && SaveProgress.HeaderIntact(new byte[0x200]) is null,
            "Header checksum: every real save passes; a short file or another format is not judged");
        void Rewrite(Func<byte[], byte[]> change)
        {
            foreach (var x in datas) { File.WriteAllBytes(x.File, change((byte[])x.Bytes.Clone())); File.SetLastWriteTime(x.File, x.Stamp); }
        }
        Rewrite(b => { b[0x15C] ^= 0x01; return b; });
        check(SaveProgress.InFolder(money) is { } bent && bent.Count == count && bent.All(s => s.Damaged && !s.Ps5), "One changed byte in the header: the save is marked as damaged");
        Rewrite(b => { b[4] = 1; BitConverter.GetBytes(SaveProgress.HeaderChecksum(b)).CopyTo(b, 0x160); return b; });
        check(SaveProgress.InFolder(money) is { } ps && ps.Count == count && ps.All(s => s.Ps5 && !s.Damaged), "A PS5 save (header version 1) is recognised, not called damaged");
        Rewrite(b => b);
        check(SaveProgress.InFolder(money).All(s => !s.Damaged && !s.Ps5), "Back to the original bytes, nothing is flagged");
        // a partida gravou algum save?
        foreach (var f in Directory.GetFiles(Path.Combine(money, "saves"), "*", SearchOption.AllDirectories)) File.SetLastWriteTime(f, new DateTime(2026, 12, 18, 19, 0, 0));
        check(SaveProgress.SavedSince(money, new DateTime(2026, 12, 18, 19, 30, 0)) == false, "Saved during the session: nothing written since it started");
        File.SetLastWriteTime(datas[0].File, new DateTime(2026, 12, 18, 20, 0, 0));
        check(SaveProgress.SavedSince(money, new DateTime(2026, 12, 18, 19, 30, 0)) == true
              && SaveProgress.SavedSince(Path.Combine(dir, "nao-existe"), DateTime.MinValue) is null && SaveProgress.SavedSince(null, DateTime.MinValue) is null,
            "Saved during the session: one file written after it started counts; no saves folder means unknown");
        var manifest = Directory.GetFiles(Path.Combine(dir, "historia-70"), "manifest", SearchOption.AllDirectories);
        foreach (var m in manifest) File.WriteAllBytes(m, [255, 255, 255, 127, 1]);
        check(SaveProgress.InFolder(Path.Combine(dir, "historia-70")).Count == 0, "A broken manifest is skipped, not an error");
        check(SaveProgress.InFolder(null).Count == 0 && SaveProgress.InZip(Path.Combine(dir, "nada.zip")).Count == 0, "No folder, no saves");
    }

    // ---- a página MODS

    private static void Mods(string game, Action<bool, string> check)
    {
        var bin = Path.Combine(game, Larp.Of(Larp.Key).Folder, "Larp", "bin");
        check(ExtraMods.FoldersOf(Larp.Key, game) is null, "No larp, no mods");
        Directory.CreateDirectory(bin); File.WriteAllText(Path.Combine(bin, Larp.ExeName), "larp");
        var f = ExtraMods.FoldersOf(Larp.Key, game)!;
        check(f.Bin == bin && f.Mods == Path.Combine(Path.GetDirectoryName(bin)!, "mods"), "larp: mods sits beside bin");
        check(ExtraMods.FoldersOf("foxhound", game) is null, "Only the ports with their own mod loader");
        {
            var all = ExtraMods.All.ToDictionary(m => m.Id);
            var vodka = Path.Combine(game, "vodka");
            Directory.CreateDirectory(vodka); File.WriteAllText(Path.Combine(vodka, Larp.VodkaExeName), "x");
            var fv = ExtraMods.FoldersOf(Larp.VodkaKey, game);
            check(fv is not null && fv.Bin == vodka && fv.Mods == Path.Combine(vodka, "mods") && fv.Root == vodka, "VODKA: mods beside vodka.exe");
            var diag = Path.Combine(game, JaxeNvidia.Folder, "target", "diag");
            Directory.CreateDirectory(diag); File.WriteAllText(Path.Combine(diag, JaxeNvidia.ExeName), "x");
            var fj = ExtraMods.FoldersOf(JaxeNvidia.Key, game);
            check(fj is not null && fj.Bin == diag && fj.Mods == Path.Combine(diag, "mods"), "jaxe NVIDIA: mods beside jaxe.exe");
            var rv = Path.Combine(game, ReVictory.Folder);
            Directory.CreateDirectory(rv); File.WriteAllText(Path.Combine(rv, ReVictory.ExeName), "x");
            var fr = ExtraMods.FoldersOf("revictory", game);
            check(fr is not null && fr.Mods == Path.Combine(ReVictory.Home, "mods") && fr.Root == rv, "ReVIctory: its LOCALAPPDATA mods folder");
            check(!all["kerosene"].On(Larp.VodkaKey) && !all["spotify-radio"].On(JaxeNvidia.Key) && all["vise"].On(Larp.VodkaKey) && all["vimenu"].On("revictory"),
                  "The new ports have everything but Kerosene and its addons");
            check(all["vise"].For(Larp.VodkaKey) == all["vise"].Larp && all["vise"].For("vamd") == all["vise"].Darner && !all["larpfpv"].On("revictory"),
                  "VODKA takes the larp recipe, jaxe and ReVIctory the Darner one");
            Directory.Delete(vodka, true); Directory.Delete(Path.Combine(game, JaxeNvidia.Folder), true); Directory.Delete(rv, true);
        }

        var kerosene = ExtraMods.All.Single(m => m.Id == "kerosene");
        var swap = ExtraMods.All.Single(m => m.Id == "protagonist-swap");
        var vise = ExtraMods.All.Single(m => m.Id == "vise");
        string At(string p) => Path.Combine(f.Root, p);
        string[] Tree() => Directory.GetFiles(f.Root, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(f.Root, p).Replace('\\', '/')).Order().ToArray();

        // um xinput1_4.dll de outra coisa já estava lá
        Put(f.Root, "bin/xinput1_4.dll", "de outro programa");
        Put(f.Root, "mods/meu.asi", "da pessoa");
        var before = Tree();
        var v1 = Zip(Path.Combine(game, "k1.zip"), ("install.bat", "x"), ("bin/xinput1_4.dll", "carregador"), ("mods/ViceHook.dll", "1"), ("mods/Kerosene.asi", "1"), ("mods/Kerosene/velho.txt", "1"));
        ExtraMods.Install(kerosene, Larp.Key, f, v1, "v1");
        check(File.ReadAllText(At("bin/xinput1_4.dll")) == "carregador" && File.Exists(At("mods/Kerosene/velho.txt")) && !File.Exists(At("install.bat")), "Kerosene goes to bin and mods only");
        check(ExtraMods.Active(Larp.Key, game).Single().Id == "kerosene", "Installed and complete");
        Put(f.Root, "mods/Kerosene/settings.txt", "do jogo");

        // atualizar: sai o que a versão nova não tem; o arquivo original continua guardado
        var v2 = Zip(Path.Combine(game, "k2.zip"), ("bin/xinput1_4.dll", "carregador 2"), ("mods/ViceHook.dll", "2"), ("mods/Kerosene.asi", "2"));
        ExtraMods.Install(kerosene, Larp.Key, f, v2, "v2");
        check(!File.Exists(At("mods/Kerosene/velho.txt")) && File.ReadAllText(At("mods/ViceHook.dll")) == "2" && ExtraMods.Installed(f)["kerosene"].Version == "v2", "Update replaces the old version");
        check(File.ReadAllText(At("mods/Kerosene/settings.txt")) == "do jogo", "Update keeps what the mod saved");

        // pacote sem um arquivo essencial: nada muda
        var now = Tree();
        Throws(() => ExtraMods.Install(kerosene, Larp.Key, f, Zip(Path.Combine(game, "k3.zip"), ("bin/xinput1_4.dll", "x")), "v3"), check, "An incomplete package is refused");
        check(Tree().SequenceEqual(now) && File.ReadAllText(At("mods/ViceHook.dll")) == "2", "A refused package changes nothing");
        Throws(() => ExtraMods.Install(kerosene, Larp.Key, f, Zip(Path.Combine(game, "k4.zip"), ("bin/xinput1_4.dll", "x"), ("mods/ViceHook.dll", "x"), ("mods/Kerosene.asi", "x"), ("mods/../../fora.txt", "x")), "v4"), check, "A path that leaves the folder is refused");
        check(Tree().SequenceEqual(now) && !File.Exists(Path.Combine(f.Root, "..", "fora.txt")), "Nothing is written outside");

        // dois carregadores no mesmo nome
        var vz = Zip(Path.Combine(game, "v.zip"), ("VISE-x/xinput1_4.dll", "vise"), ("VISE-x/vise_core.dll", "1"), ("VISE-x/vise.ini", "[vise]"), ("VISE-x/plugins/vise-menu.asi", "1"),
            ("VISE-x/plugins/vise-mnk.asi", "1"), ("VISE-x/plugins/hello.asi", "1"), ("VISE-x/scripts/lib/a.luau", "1"), ("VISE-x/profiles/p.json", "1"), ("VISE-x/Install-VISE.cmd", "x"));
        Throws(() => ExtraMods.Install(vise, Larp.Key, f, vz, "v1"), check, "VISE and Kerosene cannot be installed together");

        // o Protagonist Swap 3 é um arquivo só, sem zip
        var swapDll = Path.Combine(game, "protagonist-swap.dll"); File.WriteAllText(swapDll, "swap");
        ExtraMods.Install(swap, Larp.Key, f, swapDll, "v3.1.1");
        check(File.ReadAllText(At("mods/protagonist-swap.dll")) == "swap", "Protagonist Swap is one file");
        ExtraMods.Remove(swap, f);
        ExtraMods.Remove(kerosene, f);
        check(Tree().SequenceEqual(before.Append("mods/Kerosene/settings.txt").Order()), "Removing leaves the folder as it was: " + string.Join(", ", Tree()));
        check(File.ReadAllText(At("bin/xinput1_4.dll")) == "de outro programa", "The replaced file is back");

        ExtraMods.Install(vise, Larp.Key, f, vz, "v1");
        check(File.Exists(At("bin/scripts/lib/a.luau")) && File.Exists(At("bin/profiles/p.json")) && !File.Exists(At("bin/plugins/vise-mnk.asi")) && !File.Exists(At("bin/plugins/hello.asi")), "VISE without its keyboard plugin and sample");
        Put(f.Root, "bin/vise.ini", "mexido");
        ExtraMods.Install(vise, Larp.Key, f, vz, "v2");
        check(File.ReadAllText(At("bin/vise.ini")) == "mexido", "A changed ini survives the update");
        File.Delete(At("bin/vise_core.dll"));
        check(ExtraMods.Active(Larp.Key, game).Count == 0, "A missing DLL is noticed");
        ExtraMods.Remove(vise, f);
        var menyoo = ExtraMods.All.Single(m => m.Id == "menyoo");
        var mz = Zip(Path.Combine(game, "m.zip"), ("Menyoo-x/dxgi.dll", "menyoo"), ("Menyoo-x/menyooStuff/menyooConfig.ini", "open_key = 118"), ("Menyoo-x/menyooStuff/languages/pt-BR.json", "{}"),
            ("Menyoo-x/config/names.json", "x"), ("Menyoo-x/relay/menyoo-relay.exe", "x"), ("Menyoo-x/menyoo-preview.exe", "x"), ("Menyoo-x/Install-Menyoo.cmd", "x"));
        Put(f.Root, "bin/dxgi.dll", "reshade");
        ExtraMods.Install(menyoo, Larp.Key, f, mz, "v3");
        check(File.ReadAllText(At("bin/dxgi.dll")) == "menyoo" && File.Exists(At("bin/menyooStuff/languages/pt-BR.json")) && !Tree().Any(p => p.EndsWith(".exe") && !p.EndsWith("larp.exe")), "Menyoo: only its DLL and folder");
        ExtraMods.Remove(menyoo, f);
        check(File.ReadAllText(At("bin/dxgi.dll")) == "reshade" && !Directory.Exists(At("bin/menyooStuff")), "Menyoo leaves, the old dxgi.dll is back");

        // os plugins do VISE: só com ele instalado, e ele só sai depois deles
        var flying = ExtraMods.All.Single(m => m.Id == "flying-cars");
        var fz = Zip(Path.Combine(game, "f.zip"), ("README.md", "x"), ("bin/plugins/FlyingCars.asi", "fly"), ("bin/plugins/FlyingCars/FlyingCars.ini", "a=1"), ("bin/scripts/FlyingCars.luau", "lua"));
        Throws(() => ExtraMods.Install(flying, Larp.Key, f, fz, "v1"), check, "A VISE plugin needs VISE");
        ExtraMods.Install(vise, Larp.Key, f, vz, "v1");
        ExtraMods.Install(flying, Larp.Key, f, fz, "v1");
        check(File.Exists(At("bin/plugins/FlyingCars.asi")) && File.Exists(At("bin/plugins/FlyingCars/FlyingCars.ini")) && File.Exists(At("bin/scripts/FlyingCars.luau")), "Flying Cars beside VISE");
        Throws(() => ExtraMods.Remove(vise, f), check, "VISE stays while a plugin uses it");
        var lightbar = ExtraMods.All.Single(m => m.Id == "lightbar");
        var lua = Path.Combine(game, "lightbar.luau"); File.WriteAllText(lua, "-- lightbar");
        ExtraMods.Install(lightbar, Larp.Key, f, lua, "v1.1.0");
        check(File.ReadAllText(At("bin/scripts/lightbar.luau")) == "-- lightbar", "A single .luau, not a zip");
        var fpv = ExtraMods.All.Single(m => m.Id == "larpfpv");
        check(!fpv.On(Darner.Key) && fpv.On(Larp.Key), "LarpFPV is larp only");
        ExtraMods.Install(fpv, Larp.Key, f, Zip(Path.Combine(game, "fpv.zip"), ("Larp\\mods\\LarpFPV.dll", "a"), ("Larp\\mods\\LarpFPV\\libfpv.dll", "b"), ("Larp\\mods\\LarpFPV\\mods\\larp_fpv.toml", "c"), ("licenses\\GPL-3.0.txt", "x")), "v0.7");
        check(File.Exists(At("mods/LarpFPV.dll")) && File.Exists(At("mods/LarpFPV/mods/larp_fpv.toml")) && !File.Exists(At("mods/GPL-3.0.txt")), "LarpFPV in mods");

        // a leva de 18/12/2026: cada zip no formato que o script de release do autor monta
        ExtraMods.Mod M(string id) => ExtraMods.All.Single(m => m.Id == id);
        var radio = M("custom-radio");
        (string, string)[] rz(string links) => [("GTA6-Custom-Radio/plugins/gta6-custom-radio.asi", "radio"), ("GTA6-Custom-Radio/plugins/gta6-custom-radio/youtube.txt", links),
            ("GTA6-Custom-Radio/plugins/gta6-custom-radio/radio.ini", "volume=1"), ("GTA6-Custom-Radio/plugins/gta6-custom-radio/fonts/a.ttf", "f"),
            ("GTA6-Custom-Radio/Install-GTA6-Custom-Radio.cmd", "x"), ("GTA6-Custom-Radio/README.txt", "x"), ("GTA6-Custom-Radio/VERSION", "1")];
        ExtraMods.Install(radio, Larp.Key, f, Zip(Path.Combine(game, "r1.zip"), rz("")), "v1.9.2");
        check(File.Exists(At("bin/plugins/gta6-custom-radio.asi")) && File.Exists(At("bin/plugins/gta6-custom-radio/fonts/a.ttf")) && !Tree().Any(p => p.EndsWith(".cmd") || p.EndsWith("VERSION")),
            "Custom Radio: only the plugins folder, not the author's installer");
        Put(f.Root, "bin/plugins/gta6-custom-radio/youtube.txt", "meus links");
        ExtraMods.Install(radio, Larp.Key, f, Zip(Path.Combine(game, "r2.zip"), rz("novo")), "v1.9.3");
        check(File.ReadAllText(At("bin/plugins/gta6-custom-radio/youtube.txt")) == "meus links", "Custom Radio: the person's list of links survives the update");
        ExtraMods.Remove(radio, f);
        check(!File.Exists(At("bin/plugins/gta6-custom-radio.asi")) && File.Exists(At("bin/plugins/gta6-custom-radio/youtube.txt")), "Custom Radio leaves, the links stay");
        Directory.Delete(At("bin/plugins/gta6-custom-radio"), true);

        ExtraMods.Install(M("gps-hud"), Larp.Key, f, Zip(Path.Combine(game, "g.zip"), ("plugins/GpsArrows.asi", "g"), ("README.md", "x")), "v1.6.0");
        ExtraMods.Install(M("native-first-person"), Larp.Key, f, Zip(Path.Combine(game, "n.zip"), ("NativeFirstPerson.asi", "n"), ("NativeFirstPerson.ini", "fov=90")), "v0.2.1");
        ExtraMods.Install(M("native-quit"), Larp.Key, f, Zip(Path.Combine(game, "q.zip"), ("NativeQuit.asi", "q"), ("NativeQuit.ini", "a=1")), "v0.1.1");
        var nf = Path.Combine(game, "nofilter.luau"); File.WriteAllText(nf, "-- nofilter");
        ExtraMods.Install(M("nofilter"), Larp.Key, f, nf, "v1.2.0");
        check(File.Exists(At("bin/plugins/GpsArrows.asi")) && File.Exists(At("bin/plugins/NativeFirstPerson.asi")) && File.Exists(At("bin/plugins/NativeFirstPerson.ini"))
              && File.Exists(At("bin/plugins/NativeQuit.asi")) && File.Exists(At("bin/scripts/nofilter.luau")) && !File.Exists(At("bin/README.md")) && !File.Exists(At("bin/plugins/README.md")),
            "The new VISE plugins and scripts land beside VISE");
        ExtraMods.Remove(M("native-first-person"), f); ExtraMods.Remove(M("native-quit"), f); // os .ini saem iguais como vieram
        ExtraMods.Install(M("x3gps"), Larp.Key, f, Zip(Path.Combine(game, "x.zip"), ("x3GPS.dll", "x"), ("LICENSE.txt", "l")), "v0.2.0");
        var pd = Path.Combine(game, "VI-Presence.dll"); File.WriteAllText(pd, "p");
        ExtraMods.Install(M("vi-presence"), Larp.Key, f, pd, "v1.3.0");
        check(File.Exists(At("mods/x3GPS.dll")) && File.Exists(At("mods/VI-Presence.dll")) && !File.Exists(At("mods/LICENSE.txt")), "x3GPS and VI-Presence: one DLL each in mods");
        check(!M("x3gps").On(Darner.Key) && M("vi-presence").On(Darner.Key) && M("vi-presence").On(Donnie.Key) && !M("leonida-fpv").On(Donnie.Key), "A lone DLL loads on the DLL-only ports, a folder does not");
        var lfz = Zip(Path.Combine(game, "lf.zip"), ("Larp\\mods\\LeonidaFPV.dll", "a"), ("Larp\\mods\\LeonidaFPV\\libfpv.dll", "b"), ("Larp\\mods\\LeonidaFPV\\mods\\leonida_fpv.toml", "c"), ("licenses\\GPL-3.0.txt", "x"), ("README.txt", "x"));
        Throws(() => ExtraMods.Install(M("leonida-fpv"), Larp.Key, f, lfz, "v1.1.0"), check, "LeonidaFPV and LarpFPV are not installed together");
        ExtraMods.Remove(fpv, f);
        ExtraMods.Install(M("leonida-fpv"), Larp.Key, f, lfz, "v1.1.0");
        check(File.Exists(At("mods/LeonidaFPV.dll")) && File.Exists(At("mods/LeonidaFPV/mods/leonida_fpv.toml")) && !File.Exists(At("mods/README.txt")), "LeonidaFPV in mods");
        Throws(() => ExtraMods.Install(fpv, Larp.Key, f, Zip(Path.Combine(game, "fpv2.zip"), ("Larp\\mods\\LarpFPV.dll", "a"), ("Larp\\mods\\LarpFPV\\libfpv.dll", "b")), "v1"), check, "...in either order");
        // os que usam o ViceHook pedem o Kerosene, e só aparecem onde o Kerosene entra
        var els = Path.Combine(game, "ViceNativeELS.asi"); File.WriteAllText(els, "e");
        Throws(() => ExtraMods.Install(M("native-els"), Larp.Key, f, els, "v1.1.0"), check, "A ViceHook mod needs Kerosene");
        check(M("native-els").On(Larp.Key) && M("native-els").On(Darner.Key) && !M("native-els").On(Larp.VodkaKey) && !M("native-els").On(Donnie.Key)
              && M("safe-exit").On(Larp.Key) && !M("safe-exit").On(Darner.Key) && M("vice-unbound").On(Darner.Key), "ViceHook mods: where Kerosene goes, and never a .asi on a DLL-only port");
        check(M("native-els").Conflicts.Contains("lightbar") && M("lightbar").Conflicts.Contains("native-els"), "The two emergency-light mods exclude each other, both ways");

        // a segunda leva de 18/12/2026
        ExtraMods.Install(M("taxi"), Larp.Key, f, Zip(Path.Combine(game, "t1.zip"), ("taxi-leonida-service.luau", "t"), (".data/taxi-leonida-service.json", "{}"), ("taxi_us/a.opus", "o"), ("taxi_fonts/n.ttf", "f"), ("README.md", "x")), "v1.7.2");
        check(File.Exists(At("bin/scripts/taxi-leonida-service.luau")) && File.Exists(At("bin/scripts/taxi_us/a.opus")) && File.Exists(At("bin/scripts/taxi_fonts/n.ttf")) && !File.Exists(At("bin/scripts/README.md")),
            "Taxi Leonida: a zip with the files loose goes into VISE's scripts");
        Put(f.Root, "bin/scripts/.data/taxi-leonida-service.json", "meus ajustes");
        ExtraMods.Install(M("taxi"), Larp.Key, f, Zip(Path.Combine(game, "t2.zip"), ("Taxi-Leonida-v1.7.3/scripts/taxi-leonida-service.luau", "t2"), ("Taxi-Leonida-v1.7.3/scripts/.data/taxi-leonida-service.json", "{}"),
            ("Taxi-Leonida-v1.7.3/scripts/taxi_us/a.opus", "o")), "v1.7.3");
        check(File.ReadAllText(At("bin/scripts/taxi-leonida-service.luau")) == "t2" && File.ReadAllText(At("bin/scripts/.data/taxi-leonida-service.json")) == "meus ajustes",
            "Taxi Leonida: the other zip layout works too, and the person's settings survive the update");
        ExtraMods.Remove(M("taxi"), f);
        Directory.Delete(At("bin/scripts/.data"), true);
        ExtraMods.Install(M("street-scene"), Larp.Key, f, Zip(Path.Combine(game, "ss.zip"), ("scripts/street_scene.luau", "s"), ("scripts/street_scene_settings.luau", "s"), ("scripts/street_race/a.wav", "w"), ("LICENSE", "x")), "v1.3.0");
        ExtraMods.Install(M("completionist"), Larp.Key, f, Zip(Path.Combine(game, "c.zip"), ("scripts/completionist.luau", "c"), ("scripts/lib/completionist_data.luau", "d"), ("README.md", "x"), ("CREDITS.md", "x")), "v1.3.0");
        ExtraMods.Install(M("no-honor"), Larp.Key, f, Zip(Path.Combine(game, "nh.zip"), ("mods.json", "{}"), ("README.md", "x"), ("scripts/no_honor.luau", "n"), ("LICENSE", "x"), ("install-linux.sh", "x")), "v1.1.0");
        var la = Path.Combine(game, "show-me-the-logos.asi"); File.WriteAllText(la, "l");
        ExtraMods.Install(M("district-logos"), Larp.Key, f, la, "1.0.0");
        check(File.Exists(At("bin/scripts/street_race/a.wav")) && File.Exists(At("bin/scripts/lib/completionist_data.luau")) && File.Exists(At("bin/scripts/no_honor.luau"))
              && File.Exists(At("bin/plugins/show-me-the-logos.asi")) && !Tree().Any(p => p.EndsWith("mods.json") && !p.EndsWith("ldr-mods.json") || p.EndsWith(".sh") || p.EndsWith("CREDITS.md")),
            "Street Scene, CompletionistVI, No Honor and the district logos: only the scripts and the plugin");
        // conquistas: as três não ficam juntas; as duas de visual de console usam o mesmo Achievements.dll
        var ach = Path.Combine(game, "Achievements.dll"); File.WriteAllText(ach, "a");
        ExtraMods.Install(M("sumonoir"), Larp.Key, f, ach, "v3.2.0");
        Throws(() => ExtraMods.Install(M("meritline"), Larp.Key, f, ach, "v1.7.0"), check, "Only one achievements mod at a time");
        Throws(() => ExtraMods.Install(M("local-achievements"), Larp.Key, f, Zip(Path.Combine(game, "la.zip"), ("mods/local_achievements.dll", "x")), "v1"), check, "...the one already in the list included");
        ExtraMods.Remove(M("sumonoir"), f);
        // os que mexem no programa do VODKA só aparecem no VODKA
        check(M("quicksave").On(Larp.VodkaKey) && !M("quicksave").On(Larp.Key) && !M("quicksave").On(Larp.VodkaRdnaKey) && !M("quicksave").On(Darner.Key)
              && M("wheel").On(Larp.VodkaKey) && !M("wheel").On(Larp.AmdKey), "Rotating Quicksave and the wheel mod are VODKA only");
        check(M("heavy-weight").On(Larp.Key) && M("heavy-weight").On(Darner.Key) && !M("heavy-weight").On(Larp.VodkaKey) && M("meritline").On(Larp.VodkaKey) && !M("meritline").On(Darner.Key),
            "Heavy Weight goes where Kerosene goes; Meritline on the larp family");

        // o sixmoon 8 na lista de aplicativos do Windows: só da 8 em diante e com o programa no lugar
        var six = Path.Combine(game, "six8"); Directory.CreateDirectory(Path.Combine(six, "bin")); File.WriteAllText(Path.Combine(six, "bin", "sixmoon.exe"), "x");
        check(Sixmoon8.Entry("sixmoon 8", "8.0.1", six) is { Version: "8.0.1" } && Sixmoon8.Entry("sixmoon 10", "10.0.0", six) is not null && Sixmoon8.Entry("sixmoon 7", "7.9.1", six) is null
              && Sixmoon8.Entry("outro", "8.0.0", six) is null && Sixmoon8.Entry("sixmoon 8", null, six) is null && Sixmoon8.Entry("sixmoon 8", "8.0.0", six + "x") is null, "sixmoon 8: found in Windows' list, never 7");
        // a leva de 31/12: o formato de cada zip, pelo script de release do autor
        string AssetOf(string id) => M(id).Larp.Asset;
        bool Takes(string id, string asset) => System.Text.RegularExpressions.Regex.IsMatch(asset, AssetOf(id), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        check(Takes("local-achievements", "local-interactive-6.0.0.zip") && Takes("local-achievements", "local-achievements-5.1.0.zip") && !Takes("local-achievements", "local-interactive-6.0.0-linux-test.zip"),
            "Local-Interactive: the renamed zip, and never the Linux one");
        check(Takes("extended-shops", "ExtendedShops-1.3.5.zip") && !Takes("extended-shops", "ExtendedShops-Setup-1.3.5.exe") && Takes("vice-living", "ViceLiving.zip") && !Takes("vice-living", "ViceLiving-ReVIve-loader.zip")
              && Takes("vi-copblips", "VI-CopBlips.asi") && Takes("larpfpv", "LarpFPV-v0.17.0-Windows-Larp-Vodka-x64.zip") && !Takes("larpfpv", "LarpFPV-v0.17.0-Linux-PengVIn-x86_64.zip")
              && Takes("spotify-radio", "ViceWave-2.1.0-Kerosene-Workshop.zip") && !Takes("spotify-radio", "ViceWave-2.1.0-win64.zip") && Takes("bsvi", "BetterSettings.asi") && !Takes("larpfpv", "LarpFPV-source-v0.17.0.zip") && !Takes("vi-copblips", "VI-CopBlips.dll"), "31/12 batch: the right file of each release");
        ExtraMods.Install(M("drivehud"), Larp.Key, f, Zip(Path.Combine(game, "dh.zip"), ("evail-drivehud-3.0.0/install.cmd", "x"), ("evail-drivehud-3.0.0/files/drivehud.dll", "d"), ("evail-drivehud-3.0.0/files/setup.ps1", "x")), "v3.0.0");
        ExtraMods.Install(M("extended-shops"), Larp.Key, f, Zip(Path.Combine(game, "es.zip"), ("ExtendedShops-1.3.5/bin/plugins/ExtendedShops.asi", "e"), ("ExtendedShops-1.3.5/bin/plugins/ExtendedShops/logo.png", "l"),
            ("ExtendedShops-1.3.5/bin/scripts/ExtendedShops_pause_icon.luau", "s"), ("ExtendedShops-1.3.5/ExtendedShops-Setup-1.3.5.exe", "x"), ("ExtendedShops-1.3.5/README.md", "x")), "v1.3.5");
        check(File.Exists(At("mods/drivehud.dll")) && File.Exists(At("bin/plugins/ExtendedShops/logo.png")) && File.Exists(At("bin/scripts/ExtendedShops_pause_icon.luau"))
              && !Tree().Any(p => p.EndsWith(".cmd") || p.EndsWith(".ps1") || p.EndsWith("Setup-1.3.5.exe")), "DriveHUD and ExtendedShops: only what the game loads");
        // o Vice Living: muita foto (a lista vai aos poucos), e o que a pessoa comprou fica ao atualizar e ao remover
        (string, string)[] Living(string v) => [("Install.cmd", "x"), ("mods/ViceLiving.asi", v), ("mods/ViceLiving/models-own.txt", "vazio"), ("plugins/ViceLivingLink.asi", v),
            ("scripts/vice_living_phone.luau", v), .. Enumerable.Range(0, 450).Select(i => ($"mods/ViceLiving/phone/p{i}.jpg", v + i))];
        var hook = File.Exists(At("bin/ViceHook.dll"));
        if (!hook) File.WriteAllText(At("bin/ViceHook.dll"), "ponte");
        ExtraMods.Install(M("vice-living"), Larp.Key, f, Zip(Path.Combine(game, "vl1.zip"), Living("a")), "v1.27");
        File.WriteAllText(At("bin/plugins/ViceLiving/homes.ini"), "minha casa");
        File.WriteAllText(At("bin/plugins/ViceLiving/models-own.txt"), "meus modelos");
        ExtraMods.Install(M("vice-living"), Larp.Key, f, Zip(Path.Combine(game, "vl2.zip"), Living("b")), "v1.28");
        check(File.ReadAllText(At("bin/plugins/ViceLiving/phone/p449.jpg")) == "b449" && File.ReadAllText(At("bin/plugins/ViceLiving/homes.ini")) == "minha casa" && File.ReadAllText(At("bin/plugins/ViceLiving/models-own.txt")) == "meus modelos"
              && ExtraMods.Installed(f)["vice-living"] is { Version: "v1.28", Files.Count: >= 453 }, "Vice Living: updated, and the player's homes stay");
        ExtraMods.SetEnabled("vice-living", f, false);
        check(!File.Exists(At("bin/plugins/ViceLiving.asi")) && File.Exists(At("bin/plugins/ViceLiving/homes.ini")), "Vice Living off: the homes stay where they are");
        ExtraMods.SetEnabled("vice-living", f, true);
        check(File.Exists(At("bin/plugins/ViceLiving/phone/p0.jpg")) && ExtraMods.Complete(M("vice-living"), Larp.Key, f), "Vice Living back on");
        foreach (var id in new[] { "vice-living", "extended-shops", "drivehud" }) ExtraMods.Remove(M(id), f);
        check(!File.Exists(At("bin/plugins/ViceLiving/phone/p449.jpg")) && File.Exists(At("bin/plugins/ViceLiving/homes.ini")) && !File.Exists(At("mods/drivehud.dll")), "Removed: only what the player made is left");
        Directory.Delete(At("bin/plugins/ViceLiving"), true);
        if (!hook) File.Delete(At("bin/ViceHook.dll"));
        check(ExtraMods.NewBatch.All(id => ExtraMods.All.Any(m => m.Id == id) && ExtraMods.About(id) is { Length: > 0 } && ExtraMods.CategoriesOf(id)[0] != "outros"), "The NEW badge: every mod of the batch is in the list, with its text and tab");

        // importar: um zip com a pasta de fora, e um .asi solto
        var iz = Zip(Path.Combine(game, "Meu Mod 1.0.zip"), ("MeuMod/README.md", "x"), ("MeuMod/Install.cmd", "x"), ("MeuMod/tool.exe", "x"), ("MeuMod/source/a.cpp", "x"),
            ("MeuMod/plugins/meu.asi", "p"), ("MeuMod/mods/outro.dll", "o"), ("MeuMod/meu.ini", "i"), ("MeuMod/extra.luau", "l"));
        var steps = ExtraMods.ImportRecipe(iz).Steps;
        check(steps.Length == 4 && !steps.Any(s => s.From.EndsWith(".exe") || s.From.EndsWith(".cmd") || s.From.EndsWith(".md") || s.From.Contains("source")), "Import leaves programs, docs and source out");
        var name = ExtraMods.Import(Larp.Key, f, iz);
        check(File.Exists(At("bin/plugins/meu.asi")) && File.Exists(At("mods/outro.dll")) && File.Exists(At("mods/meu.ini")) && File.Exists(At("bin/scripts/extra.luau")) && !Tree().Any(p => p.EndsWith("tool.exe")), "Import puts each file in its folder");
        var solo = Path.Combine(game, "Solto.asi"); File.WriteAllText(solo, "s");
        ExtraMods.Import(Larp.Key, f, solo);
        check(File.Exists(At("mods/Solto.asi")) && ExtraMods.Active(Larp.Key, game).Any(m => m.Name == "Solto") && ExtraMods.Installed(f)["import:meu mod 1.0"].Name == name, "A loose .asi goes to mods, and imports are listed");
        Throws(() => ExtraMods.ImportRecipe(Zip(Path.Combine(game, "nada.zip"), ("README.md", "x"), ("setup.exe", "x"))), check, "A zip with no mod is refused");
        ExtraMods.RemoveAll(f);
        check(ExtraMods.Installed(f).Count == 0 && !File.Exists(At("mods/Solto.asi")) && !File.Exists(At("bin/vise_core.dll")), "Remove all, plugins before VISE");
        check(!Directory.Exists(At("bin/plugins")) && !Directory.Exists(At("bin/scripts")) && File.Exists(At("bin/larp.exe")), "Empty folders go, larp stays");
    }

    private static async Task RealMods(string game, Action<bool, string> check)
    {
        Put(game, Larp.Of(Larp.Key).Folder + "/Larp/bin/larp.exe", "x");
        Put(game, Darner.Folder + "/" + Darner.ExeName, "x");
        var home = Environment.GetEnvironmentVariable("DARNER_HOME");
        Environment.SetEnvironmentVariable("DARNER_HOME", Path.Combine(game, "darner-home"));
        try
        {
            foreach (var port in new[] { Larp.Key, Darner.Key })
            {
                var f = ExtraMods.FoldersOf(port, game)!;
                var only = Environment.GetEnvironmentVariable("LDR_TESTAR_MODS_SO")?.Split(',');
                foreach (var mod in ExtraMods.All.Where(m => m.On(port) && (only is null || only.Contains(m.Id))))
                {
                    var bases = ExtraMods.All.Where(m => mod.Needs.Contains(m.Id)).ToList();
                    foreach (var b in bases) await ExtraMods.DownloadAndInstallAsync(b, port, f, null, default);
                    var tag = await ExtraMods.DownloadAndInstallAsync(mod, port, f, null, default);
                    var files = ExtraMods.Installed(f)[mod.Id].Files;
                    check(ExtraMods.Active(port, game).Any(m => m.Id == mod.Id), $"{mod.Name} {tag} in {port}");
                    Console.WriteLine($"{port}: {mod.Name} {tag}, {files.Count} files: {string.Join(", ", files.Where(x => x.Path.EndsWith(".dll") || x.Path.EndsWith(".asi")).Select(x => x.Place + "/" + x.Path))}");
                    ExtraMods.Remove(mod, f);
                    foreach (var b in bases) ExtraMods.Remove(b, f);
                    check(Directory.GetFiles(f.Bin).Length == 1 && (!Directory.Exists(f.Mods) || !Directory.EnumerateFileSystemEntries(f.Mods).Any()), $"{mod.Name} leaves nothing behind in {port}");
                }
            }
        }
        finally { Environment.SetEnvironmentVariable("DARNER_HOME", home); }
    }

    private static void Throws(Action a, Action<bool, string> check, string message)
    {
        var threw = false;
        try { a(); } catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException) { threw = true; }
        check(threw, message);
    }

    // ---- larp iceboerg e MiniXS

    private static void Ports(string game, Action<bool, string> check)
    {
        var exe = Path.Combine(game, "larp-iceboerg", "bin", "larp.exe");
        Put(game, "larp-iceboerg/bin/larp.exe", "x");
        Environment.SetEnvironmentVariable("LARP_LIXO", "1");
        var ice = Larp.Of(Larp.IceKey);
        var plain = ice.PlayInfo(exe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "x" });
        check(plain.ArgumentList[0] == "run" && !plain.ArgumentList.Contains("series-s"), "iceboerg: Series X when chosen");
        check(!plain.Environment.ContainsKey("LARP_FRAME_RATE") && plain.Environment["LARP_PRELOAD_THREADS"] == "max", "iceboerg: the author's defaults");
        check(!plain.Environment.ContainsKey("LARP_LIXO"), "iceboerg: no LARP_* from outside");
        var tuned = ice.PlayInfo(exe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "s", ["LP_WAVE"] = "32", ["LP_THREADS"] = "low", ["LP_WAIT"] = "8", ["LP_FGVER"] = "3.1" });
        check(tuned.ArgumentList.Contains("series-s") && tuned.Environment["LARP_HOST_MAX_WAVE"] == "32" && !tuned.Environment.ContainsKey("LARP_PRELOAD_THREADS")
              && tuned.Environment["LARP_PIPELINE_WAIT_MS"] == "8" && tuned.Environment["LARP_FSR_FG_VERSION"] == "3.1", "iceboerg: CONFIGURAR reaches the program");
        LarpPort.IceSeriesSLight(game, "T");
        var ini = Path.Combine(game, "T", "settings.ini");
        check(File.ReadAllText(ini).Contains("global_illumination_quality = medium"), "iceboerg: Series S light written once");
        File.WriteAllText(ini, "[picture]\nglobal_illumination_quality = high\n");
        LarpPort.IceSeriesSLight(game, "T");
        check(File.ReadAllText(ini).Contains("= high") && !File.ReadAllText(ini).Contains("medium"), "iceboerg: the player's own choice stays");

        // larp DILIH (RicerBoy/DropItLikeItsHot): os comandos do launch.ps1 da CNF, sem as opções de DRIVER do larp
        var dilih = Larp.Of(Larp.DilihKey);
        check(Larp.Is(Larp.DilihKey) && !Larp.IsAlpha(Larp.DilihKey) && dilih == Larp.DilihPort && dilih.Dilih && dilih.Nvidia && !dilih.Ice, "DILIH: its own larp port");
        var lpFolders = new[] { Larp.NvidiaPort.Folder, Larp.AmdPort.Folder, Larp.IcePort.Folder, Larp.DilihPort.Folder, Larp.AlphaPort.Folder, Larp.AlphaAmdPort.Folder };
        check(lpFolders.Distinct(StringComparer.OrdinalIgnoreCase).Count() == lpFolders.Length, "DILIH: its own folder");
        check(!dilih.Options.Any(o => o.Var is "LP_HEAP" or "LP_SOMBRA") && dilih.HeapWanted(new Dictionary<string, string>()) is null
              && !dilih.SkipHeavyShadow(new Dictionary<string, string> { ["LP_SOMBRA"] = "off" }, true), "DILIH: no nv-profile, no shadow swap");
        var dexe = Path.Combine(game, "larp-dilih", "bin", "larp.exe");
        Put(game, "larp-dilih/bin/larp.exe", "x");
        check(dilih.Exe(game, null) == dexe, "DILIH: finds bin\\larp.exe");
        var dp = dilih.PlayInfo(dexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "s", ["LP_BUDGET"] = "2000" });
        check(dp.ArgumentList[0] == "run" && dp.ArgumentList[2] == "--execute" && dp.ArgumentList.Contains("series-s") && dp.ArgumentList.Contains("2000") && dp.ArgumentList.Last() == "-skipToIIS",
              "DILIH: arguments: " + string.Join(' ', dp.ArgumentList));
        check(dp.Environment["LARP_FRAME_RATE"] == "60" && dp.Environment["LARP_CACHE_DIR"] == dilih.CacheDir && !dp.Environment.ContainsKey("LARP_MFG_UNLOCKER") && !dp.Environment.ContainsKey("LARP_LIXO"),
              "DILIH: environment like the CNF script, MFG Unlocker off");
        var dset = new Settings();
        dset.LarpDilihOptions["LP_FPS"] = "40";
        check(dilih.Current(dset)["LP_FPS"] == "40" && Larp.NvidiaPort.Current(dset)["LP_FPS"] == "", "DILIH: its own settings");

        // VODKA (skuza-oss/vodka): o vodka.exe na raiz do pacote, os mesmos comandos do larp, o nvprofile dele à parte
        var vodka = Larp.Of(Larp.VodkaKey);
        check(Larp.Is(Larp.VodkaKey) && vodka == Larp.VodkaPort && vodka.Vodka && vodka.Nvidia && !vodka.Dilih && vodka.ExeFile == "vodka.exe", "VODKA: its own larp port, vodka.exe");
        // a geração de quadros do menu do jogo (settings.ini do larp) vai para o painel; sem o arquivo, nada
        var iniDir = Path.Combine(Path.GetTempPath(), "ldr-ini-" + Guid.NewGuid().ToString("N"));
        check(LarpPort.GameMenuChoices(iniDir).Count == 0, "larp settings.ini: no data folder, nothing");
        Directory.CreateDirectory(Path.Combine(iniDir, "7952987A"));
        File.WriteAllText(Path.Combine(iniDir, "7952987A", "settings.ini"), "[picture]\r\n# comentário = x\r\nframe_generation = 2x\r\nframe_generator = fsr\r\nupscaler_mode=performance\r\n");
        var menu = LarpPort.GameMenuChoices(iniDir);
        check(menu["LP_GAME_FG"] == "2x" && menu["LP_GAME_FG_TYPE"] == "fsr" && menu["LP_GAME_UPSCALER_MODE"] == "performance"
              && menu["LP_GAME_UPSCALER"] == "padrão" && !menu.ContainsKey("# comentário"), "larp settings.ini: frame generation and upscaler read for the panel");
        // desligar a geração de quadros no F10: só a linha dela muda, e uma segunda vez não faz nada
        check(LarpPort.FrameGenOn(iniDir) && LarpPort.TurnOffFrameGen(iniDir) && !LarpPort.FrameGenOn(iniDir) && !LarpPort.TurnOffFrameGen(iniDir),
              "larp settings.ini: frame generation turned off once");
        var after = File.ReadAllText(Path.Combine(iniDir, "7952987A", "settings.ini"));
        check(after.Contains("frame_generation = off\r\n") && after.Contains("frame_generator = fsr") && after.Contains("upscaler_mode=performance"),
              "larp settings.ini: the other lines stay as they were");
        // report #239: "default" é a geração de quadros desligada (o motor abre sem ela)
        var iniDef = Path.Combine(Path.GetTempPath(), "ldr-ini-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(iniDef, "7952987A"));
        File.WriteAllText(Path.Combine(iniDef, "7952987A", "settings.ini"), "[picture]\r\nframe_generation = default\r\n");
        check(!LarpPort.FrameGenOn(iniDef), "larp settings.ini: frame_generation = default is off");
        check(LarpPort.SmallCardForFrameGen(8UL << 30) && LarpPort.SmallCardForFrameGen(10UL << 30) && !LarpPort.SmallCardForFrameGen(12UL << 30)
              && !LarpPort.SmallCardForFrameGen(0), "frame generation: cards up to 10 GB count as small");
        check(Larp.AlphaPort.Options.Any(x => x.Var == "LP_FG_MODS") && Larp.Of(Larp.AlphaAmdKey).Options.Any(x => x.Var == "LP_FG_MODS"), "Donnie Alpha: the frame generation with mod menu option is in CONFIGURE");
        try { Directory.Delete(iniDir, true); } catch { }
        // o .exe de cada port da família larp é visto como o jogo aberto (sem isso: "não abriu", 0 minutos, sem FPS)
        // (todos: o Whiskey ficou de fora da lista e toda partida dele virava "o jogo não abriu", 14/12)
        check(Larp.All.Select(p => p.Key).Distinct().Count() == Larp.All.Length && Larp.All.All(p => Larp.Is(p.Key) && Larp.Of(p.Key) == p),
              "larp family: Larp.All has every port once");
        foreach (var lp in Larp.All)
        {
            var proc = Path.GetFileNameWithoutExtension(lp.ExeFile);
            check(SaveBackups.IsGameProcess(proc), $"{lp.Name}: {lp.ExeFile} is seen as the game running");
            check(GameSplash.GameProcesses.Contains(proc, StringComparer.OrdinalIgnoreCase), $"{lp.Name}: {lp.ExeFile} gets the FPS and the window checks");
            check(GameLocator.PortExeNames.Contains(lp.ExeFile, StringComparer.OrdinalIgnoreCase), $"{lp.Name}: {lp.ExeFile} marks a port folder");
        }
        var vFolders = lpFolders.Append(Larp.VodkaPort.Folder).ToArray();
        check(vFolders.Distinct(StringComparer.OrdinalIgnoreCase).Count() == vFolders.Length && !string.Equals(Path.GetFileName(vodka.Home), "larp", StringComparison.OrdinalIgnoreCase),
              "VODKA: its own folder (not %LOCALAPPDATA%\\larp, its own default)");
        check(!vodka.Options.Any(o => o.Var is "LP_HEAP" or "LP_SOMBRA" or "LP_MOUSE") && vodka.HeapWanted(new Dictionary<string, string>()) is null, "VODKA: no larp driver options");
        var vexe = Path.Combine(game, "vodka", "vodka.exe");
        Put(game, "vodka/vodka.exe", "x");
        Put(game, "vodka/larp.exe", "x"); // um larp.exe solto na pasta não conta
        check(vodka.Exe(game, null) == vexe && LarpPort.PackageDir(vexe) == Path.Combine(game, "vodka"), "VODKA: finds vodka.exe at the package root");
        var vp = vodka.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "x", ["LP_FPS"] = "40" });
        check(!vp.Environment.ContainsKey("LARP_MNK") && vodka.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_KBM"] = "own" }).Environment["LARP_MNK"] == "1",
              "VODKA: its bindings.ini decides by default; 'the game's own' forces its keyboard mode on");
        // Discord, 18/12: os conteúdos comprados (LARP_OWNED) sem precisar das variáveis extras
        check(!vp.Environment.ContainsKey("LARP_OWNED")
              && vodka.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_OWNED"] = "all" }).Environment["LARP_OWNED"] == "9PN4LLBR8RCH,9PLVSSH8849X"
              && vodka.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_OWNED"] = "vicecity" }).Environment["LARP_OWNED"] == "9PLVSSH8849X"
              && Larp.VodkaOptions.Any(o => o.Var == "LP_OWNED") && Larp.SherexOptions.Any(o => o.Var == "LP_OWNED") && Larp.KovakOptions.Any(o => o.Var == "LP_OWNED")
              && Larp.VodkaRdnaOptions.Any(o => o.Var == "LP_OWNED") && Larp.WhiskeyOptions.Any(o => o.Var == "LP_OWNED") && !Larp.ClancyOptions.Any(o => o.Var == "LP_OWNED"),
              "VODKA: the owned add-ons option");
        // report #171: o controle de PlayStation pelo SDL, quando o leitor próprio do VODKA não o abre
        check(!vp.Environment.ContainsKey("LARP_DS_SDL") && vodka.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_DSSDL"] = "1" }).Environment["LARP_DS_SDL"] == "1"
              && Larp.VodkaRdnaPort.Options.Any(o => o.Var == "LP_DSSDL"), "VODKA: 'PlayStation pad through SDL' sets LARP_DS_SDL=1, off by default");
        // report 104: a resolução, o V-Sync, o idioma, a faixa e o painel do launcher do VODKA (só na abertura do jogo)
        var vo = vodka.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_RES"] = "1280x720", ["LP_VSYNC"] = "1", ["LP_LANG"] = "pt-BR", ["LP_BANNER"] = "hide", ["LP_OVERLAY"] = "1" });
        check(vo.Environment["LARP_RESOLUTION"] == "1280x720" && vo.Environment["LARP_VSYNC"] == "1" && vo.Environment["LARP_GAME_LANGUAGE"] == "pt-BR"
              && vo.Environment["LARP_HIDE_PIPELINE_BANNER"] == "1" && vo.Environment["LARP_PERF_OVERLAY"] == "1", "VODKA: the launch-only options reach the game");
        var vbad = vodka.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_RES"] = "999x1", ["LP_LANG"] = "xx" });
        check(!vp.Environment.ContainsKey("LARP_RESOLUTION") && !vp.Environment.ContainsKey("LARP_VSYNC") && !vp.Environment.ContainsKey("LARP_GAME_LANGUAGE")
              && !vbad.Environment.ContainsKey("LARP_RESOLUTION") && !vbad.Environment.ContainsKey("LARP_GAME_LANGUAGE"), "VODKA: default and unknown values pass nothing");
        // cada larp só recebe o valor da lista dele: as 16:10 são do VODKA, o idioma do jogo também
        check(vodka.Options.Select(o => o.Var).Distinct().Count() == vodka.Options.Length && vodka.Options.Any(o => o.Var == "LP_RES")
              && !Larp.DilihPort.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_RES"] = "1920x1200", ["LP_LANG"] = "pt-BR", ["LP_ULTRAWIDE"] = "1" }).Environment.Keys
                  .Any(k => k is "LARP_RESOLUTION" or "LARP_LANGUAGE" or "LARP_GAME_LANGUAGE" or "LARP_ULTRAWIDE"),
              "VODKA: its resolutions and game language only in VODKA");
        // as opções de abertura dos larp: nada escolhido = nada novo passado; cada escolha vira a variável que o port lê
        string[] openVars = ["LARP_RESOLUTION", "LARP_DISPLAY_MODE", "LARP_UPSCALER", "LARP_UPSCALER_SCALE", "LARP_SHARPENING", "LARP_FRAME_GENERATION", "LARP_FRAME_GENERATOR", "LARP_REFLEX",
            "LARP_TEXTURE_DETAIL", "LARP_CONTROLS", "LARP_MOUSE_SENS", "LARP_MOUSE_INVERT_Y", "LARP_VEHICLE_AUTO_CENTER", "LARP_FIRST_PERSON", "LARP_LANGUAGE", "LARP_PERF_OVERLAY", "LARP_WEATHER_FIX",
            "LARP_NO_TEARING", "LARP_EXPOSURE", "LARP_MONITOR", "LARP_FSR_VERSION", "LARP_EVEN_PACING", "LARP_NO_VIGNETTE", "LARP_NO_DOF", "LARP_NO_LENS_FLARE", "LARP_ULTRAWIDE", "LARP_FG_BACKEND", "LARP_MOUSE_MODE"];
        var nothing = new Dictionary<string, string>();
        foreach (var port in new[] { Larp.NvidiaPort, Larp.AmdPort, Larp.DilihPort, Larp.VodkaPort, Larp.IcePort })
        {
            var none = port.PlayInfo(vexe, game, nothing).Environment;
            check(!openVars.Any(none.ContainsKey) && port.Options.Select(o => o.Var).Distinct().Count() == port.Options.Length
                  && port.Options.All(o => o.Values.Select(v => v.Value).Distinct().Count() == o.Values.Length) && port.Options[0].Section == "IMAGEM", port.Name + ": nothing chosen, nothing new passed");
        }
        var all = new Dictionary<string, string>
        {
            ["LP_RES"] = "2560x1440", ["LP_WINDOW"] = "borderless", ["LP_MONITOR"] = "2", ["LP_EXPOSURE"] = "0.5", ["LP_TEAR"] = "1", ["LP_UPSCALER"] = "fsr quality", ["LP_FSRVER"] = "3.1", ["LP_SHARP"] = "0.6",
            ["LP_FRAMEGEN"] = "mvfg 2x", ["LP_REFLEX"] = "boost", ["LP_TEXDETAIL"] = "2 levels down", ["LP_FPS"] = "120", ["LP_PACING"] = "1", ["LP_INPUT"] = "mnk", ["LP_MOUSE"] = "stick", ["LP_SENS"] = "0.75",
            ["LP_INVERTY"] = "1", ["LP_AUTOCENTER"] = "off", ["LP_PROMPTS"] = "keys", ["LP_DSTRIG"] = "0", ["LP_FP"] = "1", ["LP_LANG"] = "pt-BR", ["LP_OVERLAY"] = "mini", ["LP_WEATHER"] = "1",
            ["LP_VIGNETTE"] = "off", ["LP_FLARE"] = "off", ["LP_DOF"] = "off", ["LP_ULTRAWIDE"] = "1",
        };
        var ln = Larp.NvidiaPort.PlayInfo(vexe, game, all).Environment;
        check(ln["LARP_RESOLUTION"] == "2560x1440" && ln["LARP_DISPLAY_MODE"] == "borderless" && ln["LARP_EXPOSURE"] == "0.5" && ln["LARP_NO_TEARING"] == "1" && ln["LARP_UPSCALER"] == "fsr"
              && ln["LARP_UPSCALER_SCALE"] == "0.667" && ln["LARP_SHARPENING"] == "0.6" && ln["LARP_FRAME_GENERATOR"] == "mvfg" && ln["LARP_FRAME_GENERATION"] == "2x" && ln["LARP_REFLEX"] == "boost"
              && ln["LARP_TEXTURE_DETAIL"] == "2 levels down" && ln["LARP_FRAME_RATE"] == "120" && ln["LARP_CONTROLS"] == "mnk" && ln["LARP_MOUSE_CAMERA"] == "stick" && ln["LARP_MOUSE_SENS"] == "0.75"
              && ln["LARP_MOUSE_INVERT_Y"] == "1" && ln["LARP_VEHICLE_AUTO_CENTER"] == "off" && ln["LARP_PROMPTS"] == "keys" && ln["LARP_DS_TRIGGERS"] == "0" && ln["LARP_FIRST_PERSON"] == "1"
              && ln["LARP_LANGUAGE"] == "pt-BR" && ln["LARP_PERF_OVERLAY"] == "mini" && ln["LARP_WEATHER_FIX"] == "1"
              // o que o larp 1.3.1 não lê não vai
              && !ln.Keys.Any(k => k is "LARP_MONITOR" or "LARP_FSR_VERSION" or "LARP_EVEN_PACING" or "LARP_NO_VIGNETTE" or "LARP_NO_DOF" or "LARP_ULTRAWIDE" or "LARP_MOUSE_MODE"), "larp NVIDIA: the opening options");
        var la = Larp.AmdPort.PlayInfo(vexe, game, new Dictionary<string, string>(all) { ["LP_UPSCALER"] = "dlss quality", ["LP_FRAMEGEN"] = "dlss 2x", ["LP_REFLEX"] = "on" }).Environment;
        check(!la.ContainsKey("LARP_UPSCALER") && !la.ContainsKey("LARP_FRAME_GENERATOR") && !la.ContainsKey("LARP_REFLEX") && la["LARP_RESOLUTION"] == "2560x1440", "larp AMD: no DLSS or Reflex choice");
        var ld = Larp.DilihPort.PlayInfo(vexe, game, all).Environment;
        check(ld["LARP_MONITOR"] == "2" && ld["LARP_FSR_VERSION"] == "3" && ld["LARP_EVEN_PACING"] == "1" && ld["LARP_NO_VIGNETTE"] == "1" && ld["LARP_NO_LENS_FLARE"] == "1" && ld["LARP_NO_DOF"] == "1"
              && ld["LARP_MOUSE_MODE"] == "stick" && !ld.ContainsKey("LARP_MOUSE_CAMERA") && !ld.ContainsKey("LARP_LANGUAGE") && ld["LARP_FRAME_RATE"] == "120", "DILIH: its launcher's rows");
        var gpuBefore = FrameGenCard.Gpu;
        FrameGenCard.Gpu = () => "NVIDIA GeForce RTX 5080";
        var lv = Larp.VodkaPort.PlayInfo(vexe, game, new Dictionary<string, string>(all) { ["LP_FRAMEGEN"] = "dlss 3x", ["LP_FPS"] = "120" }).Environment;
        check(lv["LARP_ULTRAWIDE"] == "1" && lv["LARP_DISPLAY_MODE"] == "borderless" && lv["LARP_FRAME_GENERATOR"] == "dlss" && lv["LARP_FRAME_GENERATION"] == "3x" && lv["LARP_GAME_LANGUAGE"] == "pt-BR"
              && lv["LARP_FRAME_RATE"] == "60" && lv["LARP_DS_TRIGGERS"] == "0" && !lv.Keys.Any(k => k is "LARP_LANGUAGE" or "LARP_CONTROLS" or "LARP_MOUSE_SENS" or "LARP_MONITOR" or "LARP_EXPOSURE")
              && !Larp.VodkaPort.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_FRAMEGEN"] = "mvfg 2x" }).Environment.ContainsKey("LARP_FRAME_GENERATOR"), "VODKA: the F10 rows that have a variable");
        var newRows = new Dictionary<string, string> { ["LP_SMOOTH"] = "0", ["LP_TEXSHARP"] = "soft", ["LP_ANISO"] = "0", ["LP_FULLREFL"] = "1", ["LP_YELLOW"] = "50", ["LP_BARS"] = "1", ["LP_VIGNETTE"] = "off", ["LP_DOF"] = "off", ["LP_RAWREFL"] = "1", ["LP_STREAMSPEED"] = "soft", ["LP_DSSPEAKER"] = "both" };
        var lv9 = Larp.VodkaPort.PlayInfo(vexe, game, newRows).Environment;
        check(lv9["LARP_FRAME_PACING"] == "0" && lv9["LARP_SECONDARY_MIP_BIAS"] == "soft" && lv9["LARP_ANISO_16"] == "0" && lv9["LARP_FULL_REFLECTIONS"] == "1" && lv9["LARP_COLOR_FILTER"] == "50"
              && lv9["LARP_NO_LETTERBOX"] == "1" && lv9["LARP_VIGNETTE"] == "off" && lv9["LARP_DEPTH_OF_FIELD"] == "off" && !lv9.ContainsKey("LARP_NO_VIGNETTE") && !lv9.ContainsKey("LARP_NO_DOF"),
            "VODKA 0.9.0: the new F10 rows, with its own names");
        check(lv9["LARP_RR"] == "1" && lv9["LARP_RR_RAW"] == "1" && lv9["LARP_STREAM_SPEED_RULE"] == "soft" && lv9["LARP_DS_SPEAKER"] == "both", "VODKA 0.9.1 and 0.9.2: raw reflections, textures at speed, controller speaker");
        check(new[] { Larp.WhiskeyPort, Larp.VodkaRdnaPort }.All(p => p.PlayInfo(vexe, game, newRows).Environment is var e && !e.ContainsKey("LARP_FRAME_PACING") && !e.ContainsKey("LARP_VIGNETTE") && !e.ContainsKey("LARP_RR_RAW") && !e.ContainsKey("LARP_DS_SPEAKER"))
              && !Larp.KovakPort.PlayInfo(vexe, game, newRows).Environment.ContainsKey("KOVAK_FRAME_PACING"), "VODKA 0.9.0: the rows stay out of Whiskey, VODKA RDNA and Kovak");
        // report #281: a imagem que não cabe no Series S salva no F10
        var fix = new Dictionary<string, string>();
        check(Larp.ForceSafeImage(Larp.VodkaPort, fix, "NVIDIA GeForce RTX 3050") && fix["LP_RES"] == "1920x1080" && fix["LP_UPSCALER"] == "dlss quality"
              && Larp.ForceSafeImage(Larp.VodkaPort, fix, "NVIDIA GeForce GTX 1660") && fix["LP_UPSCALER"] == "fsr quality"
              && Larp.ForceSafeImage(Larp.SherexPort, fix, "AMD Radeon RX 6600") && fix["LP_UPSCALER"] == "fsr quality"
              && !Larp.ForceSafeImage(Larp.GellhornPort, new(), "NVIDIA GeForce RTX 3050"), "image size loop: 1080p with the upscaler on Quality, only where the port has both");
        // a do DLSS numa placa sem ela (report #161): a do FSR; numa RTX 40, 3x vira 2x
        FrameGenCard.Gpu = () => "NVIDIA GeForce RTX 3060";
        // o modelo do DLSS (M/L = DLSS 4.5) nos ports NVIDIA da família larp, com o nome de cada um; o DLSS 5 só no VODKA
        var presetM = new Dictionary<string, string> { ["LP_DLSSPRESET"] = "M" };
        string[] Vars(LarpPort p) => [.. p.Options.Select(o => o.Var)];
        check(Larp.VodkaPort.PlayInfo(vexe, game, presetM).Environment["LARP_DLSS_PRESET"] == "M"
              && Larp.NvidiaPort.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_DLSSPRESET"] = "L" }).Environment["LARP_DLSS_PRESET"] == "L"
              && Larp.KovakPort.PlayInfo(vexe, game, presetM).Environment["KOVAK_DLSS_PRESET"] == "M"
              && Larp.ClancyPort.PlayInfo(vexe, game, presetM).Environment["CLANCY_DLSS_PRESET"] == "M"
              && !Larp.VodkaPort.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_DLSSPRESET"] = "Z" }).Environment.ContainsKey("LARP_DLSS_PRESET")
              && !Larp.AmdPort.PlayInfo(vexe, game, presetM).Environment.ContainsKey("LARP_DLSS_PRESET")
              && !Larp.VodkaPort.PlayInfo(vexe, game, new Dictionary<string, string>()).Environment.ContainsKey("LARP_DLSS_PRESET"),
            "DLSS model: LARP_DLSS_PRESET (and KOVAK_/CLANCY_) only when chosen, never on AMD ports");
        check(new[] { Larp.VodkaPort, Larp.KovakPort, Larp.WhiskeyPort, Larp.ClancyPort, Larp.NvidiaPort, Larp.DilihPort, Larp.PalmlinePort }.All(p => Vars(p).Contains("LP_DLSSPRESET"))
              && new[] { Larp.AmdPort, Larp.IcePort, Larp.SherexPort, Larp.VodkaRdnaPort }.All(p => !Vars(p).Contains("LP_DLSSPRESET"))
              && Vars(Larp.VodkaPort).Contains("LP_NR") && Vars(Larp.VodkaPort).Contains("LP_NRSCALE")
              && new[] { Larp.KovakPort, Larp.WhiskeyPort, Larp.ClancyPort, Larp.NvidiaPort, Larp.VodkaRdnaPort }.All(p => !Vars(p).Contains("LP_NR")),
            "DLSS model on the NVIDIA larp-family ports; DLSS 5 only on VODKA");
        var lv30 = Larp.VodkaPort.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_FRAMEGEN"] = "dlss 2x" }).Environment;
        FrameGenCard.Gpu = () => "NVIDIA GeForce RTX 4070";
        var lv40 = Larp.NvidiaPort.PlayInfo(vexe, game, new Dictionary<string, string> { ["LP_FRAMEGEN"] = "dlss 3x" }).Environment;
        FrameGenCard.Gpu = gpuBefore;
        check(lv30["LARP_FRAME_GENERATOR"] == "fsr" && lv30["LARP_FRAME_GENERATION"] == "2x" && lv40["LARP_FRAME_GENERATOR"] == "dlss" && lv40["LARP_FRAME_GENERATION"] == "2x",
            "larp/VODKA: DLSS frame generation becomes FSR 2x on an RTX 30 and 2x on an RTX 40");
        var xessDir = Path.Combine(Path.GetTempPath(), "xess-fg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(xessDir, "xess"));
        File.WriteAllText(Path.Combine(xessDir, "xess", "libxess_fg.dll"), "");
        var onlyFg = LarpPort.XessFgFiles(xessDir);
        File.WriteAllText(Path.Combine(xessDir, "xess", "libxell.dll"), "");
        var both = LarpPort.XessFgFiles(xessDir);
        Directory.Delete(xessDir, true);
        check(LarpPort.AsksXessFg("\uFEFF[picture]\r\nframe_generation = 2x\r\nframe_generator = xess\r\n")
              && LarpPort.AsksXessFg("frame_generator=XeSS ; F10\nframe_generation=3x")
              && !LarpPort.AsksXessFg("frame_generator = xess\nframe_generation = off")
              && !LarpPort.AsksXessFg("frame_generator = fsr\nframe_generation = 2x")
              && !LarpPort.AsksXessFg("; frame_generator = xess\nframe_generation = 2x")
              && !LarpPort.AsksXessFg("frame_generator = xess\nframe_generation = 2x\nframe_generator = fsr")
              && !LarpPort.AsksXessFg("") && !LarpPort.AsksXessFg(null)
              && !onlyFg && both && !LarpPort.XessFgFiles(xessDir),
            "VODKA engine: the F10 XeSS frame generation is spotted, and the port needs both xess DLLs (report #218)");
        var li = Larp.IcePort.PlayInfo(vexe, game, new Dictionary<string, string>(all) { ["LP_FRAMEGEN"] = "fsr 2x", ["LP_MOUSE"] = "direct" }).Environment;
        check(li["LARP_RESOLUTION"] == "2560x1440" && li["LARP_FSR_VERSION"] == "3" && li["LARP_FRAME_GENERATOR"] == "fsr" && li["LARP_EVEN_PACING"] == "1" && li["LARP_LANGUAGE"] == "pt-BR" && li["LARP_MNK"] == "1"
              && !li.Keys.Any(k => k is "LARP_MOUSE_CAMERA" or "LARP_WEATHER_FIX" or "LARP_REFLEX" or "LARP_DS_TRIGGERS"), "larp iceboerg: the opening options its larp.exe reads");
        // o Donnie Alpha e o 4 Players Co-op ficam como estavam
        check(!Larp.AlphaPort.PlayInfo(vexe, game, all).Environment.Keys.Any(k => k is "LARP_RESOLUTION" or "LARP_UPSCALER" or "LARP_CONTROLS")
              && Larp.Coop4Port.PlayInfo(vexe, game, all).Environment["LARP_CONTROLS"] == "pad" && !Larp.AlphaPort.Options.Any(o => o.Var is "LP_RES" or "LP_UPSCALER"), "Alpha and 4 Players Co-op: unchanged");

        // ScarlettPort: como o launcher deles, as escolhas daqui são as que valem (SCARLETT_LAUNCHER_SETTINGS=1)
        var sc0 = string.Join(' ', Scarlett.PlayArgs(game, new Dictionary<string, string>(), pads: 1).Skip(2));
        check(sc0 == "--series-s --res 1440 --dlss off --fps 1000 --fg-type auto --set SCARLETT_LAUNCHER_SETTINGS=1", "ScarlettPort: the defaults, owned by the launcher: " + sc0);
        var sc1 = string.Join(' ', Scarlett.PlayArgs(game, new Dictionary<string, string>
        {
            ["SCARLETT_CONSOLE"] = "X", ["SCARLETT_DLSS"] = "ultraperformance", ["SCARLETT_FRAMEGEN"] = "6", ["SCARLETT_DLSS_PRESET"] = "k", ["SCARLETT_CONTROLS"] = "dualsense",
            ["SCARLETT_FULLSCREEN"] = "1", ["SCARLETT_DUALSENSE"] = "1", ["SCARLETT_SENS"] = "1.5", ["SCARLETT_MNK"] = "0",
        }, pads: 0).Skip(2));
        check(sc1 == "--res 1440 --dlss ultraperformance --fps 1000 --framegen 6 --fg-type auto --set SCARLETT_LAUNCHER_SETTINGS=1 --set SCARLETT_DLSS_PRESET=k --set SCARLETT_CONTROLS=dualsense"
              + " --set SCARLETT_FULLSCREEN=1 --set SCARLETT_DUALSENSE=1 --set SCARLETT_MOUSE_SENS=0.09", "ScarlettPort: the launcher's own rows: " + sc1);
        var sc2 = Scarlett.PlayArgs(game, new Dictionary<string, string> { ["SCARLETT_CONSOLE"] = "X", ["SCARLETT_FRAMEGEN"] = "4", ["SCARLETT_FGTYPE"] = "fsr4" }, pads: 1);
        var sc3 = Scarlett.PlayArgs(game, new Dictionary<string, string> { ["SCARLETT_CONSOLE"] = "X", ["SCARLETT_FRAMEGEN"] = "3", ["SCARLETT_FGTYPE"] = "fsr", ["SCARLETT_DLSS"] = "dlaa" }, pads: 1);
        check(string.Join(' ', sc2).Contains("--dlss off --fps 1000 --framegen 2 --fg-type fsr4") && string.Join(' ', sc3).Contains("--dlss quality --fps 1000 --framegen 2 --fg-type fsr")
              && Scarlett.Options.Select(o => o.Var).Distinct().Count() == Scarlett.Options.Length, "ScarlettPort: FSR frame generation is 2x; FSR 3 runs on DLSS, FSR 4 by itself");

        // foxhound: os valores mais novos que o launcher v0.8.2 dele vão na chave ".v2", como o Store do Launcher.cs
        var fini = new Dictionary<string, string> { ["dlss"] = "balanced" };
        Foxhound.Put(fini, "resolution", "3440");
        Foxhound.Put(fini, "fps", "none");
        Foxhound.Put(fini, "rt", "software");
        check(fini["resolution"] == "1440" && fini["resolution.v2"] == "3440;1440" && Foxhound.Get(fini, "resolution") == "3440" && Foxhound.Get(fini, "fps") == "none" && fini["rt"] == "software"
              && Foxhound.Get(fini, "dlss") == "balanced" && Foxhound.Get(fini, "nada") is null, "foxhound: newer values under .v2");
        fini["resolution"] = "1080"; // a v0.8.2 mexeu depois: a chave ganha
        Foxhound.Put(fini, "fps", "40");
        check(Foxhound.Get(fini, "resolution") == "1080" && fini["fps"] == "40" && !fini.ContainsKey("fps.v2")
              && FoxhoundSettings.Options.All(o => FoxhoundSettings.Defaults.ContainsKey(o.Var) && o.Values.Any(v => v.Value == FoxhoundSettings.Defaults[o.Var]))
              && FoxhoundSettings.Options.Select(o => o.Var).Distinct().Count() == FoxhoundSettings.Options.Length, "foxhound: the key wins when it changed; every row has its default");

        // xmem: o FSR 4 vai como VICTORY_FSR, e a geração de quadros com as três chaves do README dele
        var xa = Xmem.Assignments(new Dictionary<string, string> { ["VICTORY_FSR_4K"] = "balanced", ["VICTORY_FIDELITYFX_FRAMEGEN"] = "1", ["VICTORY_SKIP_BINK"] = "all", ["VICTORY_PANEL"] = "fps", ["MUTE"] = "" });
        var xb = Xmem.Assignments(new Dictionary<string, string> { ["VICTORY_FIDELITYFX_FRAMEGEN"] = "1", ["VICTORY_FSR_SHARPNESS"] = "0.4", ["VICTORY_FRAME_INTERVAL_MS"] = "16.667" });
        check(xa.SequenceEqual(["VICTORY_FSR=balanced", "VICTORY_FIDELITYFX_FRAMEGEN=1", "VICTORY_FIDELITYFX_FRAMEGEN_DIRECT=1", "VICTORY_UI_PLANE=3840x2160", "VICTORY_SKIP_INTRO=1", "VICTORY_PANEL=fps"])
              && xb.SequenceEqual(["VICTORY_FRAME_INTERVAL_MS=16.667"]) && Xmem.Options.Select(o => o.Var).Distinct().Count() == Xmem.Options.Length,
              "xmem: VICTORY_FSR, frame generation's three switches, intro skip: " + string.Join(' ', xa));
        check(vp.ArgumentList[0] == "run" && vp.ArgumentList[2] == "--execute" && !vp.ArgumentList.Contains("series-s") && vp.Environment["LARP_FRAME_RATE"] == "40"
              && vp.Environment["LARP_DLSS_PATH"] == Path.Combine(game, "vodka", "dlss") && !vp.Environment.ContainsKey("LARP_DS_TRIGGERS") && !vp.Environment.ContainsKey("LARP_MFG_UNLOCKER"),
              "VODKA: arguments and environment: " + string.Join(' ', vp.ArgumentList));

        // sixmoon 3 (git.sixmoon.org/SrMoon/sixmoon): o motor do larp com SIXMOON_* e o "play"; o sixmoon.exe na raiz do pacote
        var sm3 = Larp.Of(Larp.Sixmoon3Key);
        check(Larp.Is(Larp.Sixmoon3Key) && sm3 == Larp.Sixmoon3Port && sm3.Sixmoon3 && sm3.Nvidia && sm3.ExeFile == "sixmoon.exe"
              && !string.Equals(sm3.Folder, "sixmoon", StringComparison.OrdinalIgnoreCase), "sixmoon 3: its own larp port and folder (not sixmoon 1's)");
        check(sm3.Options.Length == 0 && sm3.HeapWanted(new Dictionary<string, string>()) is null && !sm3.SkipHeavyShadow(new Dictionary<string, string> { ["LP_SOMBRA"] = "off" }, true),
              "sixmoon 3: the settings are in its own window (none here)");
        var smHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sixmoon2");
        check(sm3.DefaultHome == smHome && Path.GetFileName(Larp.VodkaPort.DefaultHome) == "vodka", "sixmoon 3: the same folder as its window (%LOCALAPPDATA%\\sixmoon2)");
        var sexe = Path.Combine(game, "sixmoon3", "sixmoon.exe");
        Put(game, "sixmoon3/sixmoon.exe", "x");
        check(sm3.Exe(game, null) == sexe && LarpPort.PackageDir(sexe) == Path.Combine(game, "sixmoon3"), "sixmoon 3: finds sixmoon.exe at the package root");
        var gexe = Path.Combine(game, "game_scarlett_master.exe");
        var sp = sm3.PlayInfo(sexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "s", ["LP_FPS"] = "40" });
        check(sp.ArgumentList.SequenceEqual(new[] { "play", gexe }), "sixmoon 3: PLAY DIRECT is its window's play: " + string.Join(' ', sp.ArgumentList));
        check(sp.Environment["SIXMOON_DATA_DIR"] == sm3.DataDir && sp.Environment["SIXMOON_CACHE_DIR"] == sm3.CacheDir && sp.Environment["SIXMOON_GAME_EXE"] == gexe
              && !sp.Environment.Keys.Any(k => k.StartsWith("LARP_", StringComparison.Ordinal)) && !sp.Environment.ContainsKey("SIXMOON_FRAME_RATE"),
              "sixmoon 3: its own settings, not the launcher's");
        var sw = sm3.Sixmoon3Info(sexe, game, play: false);
        check(sw.ArgumentList.Count == 0 && sw.FileName == sexe && sw.Environment["SIXMOON_GAME_EXE"] == gexe && sw.Environment["SIXMOON_DATA_DIR"] == sm3.DataDir,
              "sixmoon 3: PLAY opens its window (sixmoon.exe alone) with the game and the folders from here");
        // um programa para cada marca de placa, lado a lado no pacote
        const string amdGpu = "AMD Radeon RX 9070 XT 32.0.32031.5009", intelGpu = "Intel(R) Arc(TM) B580 Graphics 32.0.101.8250";
        check(LarpPort.Sixmoon3ExeFor(sexe, amdGpu) == sexe, "sixmoon 3: an old package without the AMD build keeps sixmoon.exe");
        Put(game, "sixmoon3/sixmoon-amd.exe", "x");
        Put(game, "sixmoon3/sixmoon-intel.exe", "x");
        check(LarpPort.Sixmoon3ExeFor(sexe, amdGpu).EndsWith("sixmoon-amd.exe") && LarpPort.Sixmoon3ExeFor(sexe, intelGpu).EndsWith("sixmoon-intel.exe")
              && LarpPort.Sixmoon3ExeFor(sexe, "Intel(R) UHD Graphics 31.0 | NVIDIA GeForce RTX 4050 Laptop GPU 32.0") == sexe
              && LarpPort.Sixmoon3ExeFor(sexe, "AMD Radeon(TM) Graphics 31.0 | NVIDIA GeForce RTX 3060 Laptop GPU 32.0") == sexe && LarpPort.Sixmoon3ExeFor(sexe, "") == sexe,
              "sixmoon 3: the build for this PC's card (NVIDIA wins on a laptop with two)");
        foreach (var proc in new[] { "sixmoon-amd", "sixmoon-intel" })
            check(SaveBackups.IsGameProcess(proc) && GameSplash.GameProcesses.Contains(proc) && GameLocator.PortExeNames.Contains(proc + ".exe"), $"sixmoon 3: {proc} is seen as the game running");
        // o mod menu, os mods da página MODS e o truekeys: como no VODKA, ao lado do sixmoon.exe
        check(ModMenu.Supported(Larp.Sixmoon3Key) && ModMenu.PortDir(Larp.Sixmoon3Key, game) == Path.Combine(game, "sixmoon3"), "sixmoon 3: the mod menu loader next to sixmoon.exe");
        var smTaken = ModMenu.TakenKeys(Larp.Sixmoon3Key, []).Select(t => t.Key).ToList();
        check(smTaken.Contains("F1") && smTaken.Contains("F4") && smTaken.Contains("F10"), "sixmoon 3: its F1 menu and F4 cheats keep their keys");
        check(ExtraMods.FoldersOf(Larp.Sixmoon3Key, game) is { } smf && smf.Bin == Path.Combine(game, "sixmoon3") && smf.Mods == Path.Combine(game, "sixmoon3", "mods")
              && ExtraMods.All.First(m => m.Id == "vise").On(Larp.Sixmoon3Key) && !ExtraMods.All.First(m => m.Id == "kerosene").On(Larp.Sixmoon3Key),
              "sixmoon 3: the MODS page's mods in its mods folder (no Kerosene)");
        check(TrueKeys.Supported(Larp.Sixmoon3Key, false) && TrueKeys.Env(Larp.Sixmoon3Key).Contains(("SIXMOON_CONTROLS", "mnk")), "sixmoon 3: truekeys gets the mouse");
        // o cartão NOVIDADES de um backup: as notas do autor, sem o aviso do backup
        var mirrorNotes = "> **Backup automático** da release v3.4.0\r\n> feito pelo Launcher do Rafa.\r\n\r\n---\r\n\r\n## sixmoon 3.4.0\r\n- geração de quadros";
        check(MirrorNotes.WithoutHeader(mirrorNotes) == "## sixmoon 3.4.0\n- geração de quadros" && MirrorNotes.WithoutHeader("> uma citação do autor\n\nsó isso") == "> uma citação do autor\n\nsó isso"
              && MirrorNotes.WithoutHeader(null) == "", "backups: NOVIDADES shows the author's notes, not the backup notice");
        check(LarpPort.Sixmoon3Missing(sexe).SequenceEqual(new[] { "dlss", "d3d12" }), "sixmoon 3: DLSS and D3D12 missing before the first run");
        Put(game, "sixmoon3/dlss/nvngx_dlss.dll", "x");
        Put(game, "sixmoon3/dlss/nvngx_dlssg.dll", "x");
        Put(game, "sixmoon3/D3D12/D3D12Core.dll", "x");
        check(LarpPort.Sixmoon3Missing(sexe).Length == 0, "sixmoon 3: nothing to download once they are there");
        var s3src = PortSource.Sixmoon3(new Config());
        check(s3src.MirrorOnly && s3src.SubDir == "sixmoon3" && s3src.ExeName == "sixmoon.exe" && s3src.MirrorPrefix == "sixmoon3-"
              && !s3src.MirrorPrefix.StartsWith(new Config().SixmoonMirrorTagPrefix, StringComparison.Ordinal), "sixmoon 3: backups apart from sixmoon 1's");

        // Clancy (ka1qux/clancy-larp): bin\clancy.exe, as CLANCY_* no lugar das LARP_*, o console sempre dito
        var cl = Larp.Of(Larp.ClancyKey);
        check(Larp.Is(Larp.ClancyKey) && cl == Larp.ClancyPort && cl.Clancy && cl.ExeFile == "clancy.exe" && Path.GetFileName(cl.DefaultHome) == "clancy", "Clancy: its own larp port, clancy.exe");
        var cexe = Path.Combine(game, "clancy", "bin", "clancy.exe");
        Put(game, "clancy/bin/clancy.exe", "x");
        check(cl.Exe(game, null) == cexe && LarpPort.PackageDir(cexe) == Path.Combine(game, "clancy"), "Clancy: finds bin\\clancy.exe");
        var cp = cl.PlayInfo(cexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "s", ["LP_FPS"] = "40", ["LP_BUDGET"] = "1500", ["LP_HDR"] = "1" });
        check(string.Join(' ', cp.ArgumentList.Skip(2)) == "--execute --console series-s" && cp.ArgumentList[0] == "run", "Clancy: arguments (no budget under 2000, no title args): " + string.Join(' ', cp.ArgumentList));
        check(!cp.Environment.Keys.Any(k => k!.StartsWith("LARP_", StringComparison.Ordinal)) && cp.Environment["CLANCY_FRAME_RATE"] == "40" && cp.Environment["CLANCY_HDR"] == "1"
              && cp.Environment["CLANCY_DISPLAY_SIZE"] == "host" && cp.Environment["CLANCY_SKIP_INTRO"] == "1" && cp.Environment["CLANCY_GAME_DIR"] == game.TrimEnd('\\', '/')
              && cp.Environment["CLANCY_DATA_DIR"] == cl.DataDir && cp.Environment["CLANCY_CACHE_DIR"] == cl.CacheDir
              && cp.Environment["CLANCY_FSR_PATH"] == Path.Combine(game, "clancy", "bin", "fsr") && !cp.Environment.ContainsKey("CLANCY_DLSS_PATH") && !cp.Environment.ContainsKey("CLANCY_DS_TRIGGERS"),
              "Clancy: the CLANCY_* environment");
        Put(game, "clancy/bin/dlss/nvngx_dlss.dll", "x");
        var cp2 = cl.PlayInfo(cexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "x", ["LP_BUDGET"] = "2500", ["LP_INTRO"] = "1" });
        check(string.Join(' ', cp2.ArgumentList.Skip(2)) == "--execute --console series-x --stream-budget 2500" && !cp2.Environment.ContainsKey("CLANCY_SKIP_INTRO")
              && cp2.Environment["CLANCY_DLSS_PATH"] == Path.Combine(game, "clancy", "bin", "dlss") && cp2.Environment["CLANCY_FRAME_RATE"] == "60", "Clancy: series-x, budget, DLSS when the DLL is there");
        check(cl.Options.Any(o => o.Var == "LP_HEAP") && !cl.Options.Any(o => o.Var is "LP_SOMBRA" or "LP_MOUSE") && !cl.SkipHeavyShadow(new Dictionary<string, string> { ["LP_SOMBRA"] = "off" }, true)
              && cl.Var("FRAME_GENERATION") == "CLANCY_FRAME_GENERATION" && Larp.NvidiaPort.Var("FRAME_GENERATION") == "LARP_FRAME_GENERATION", "Clancy: its own options");
        // as opções do launcher do Clancy: nada escolhido = nada passado (vale o F10); cada escolha vira a variável dele
        check(!cp2.Environment.Keys.Any(k => k is "CLANCY_RESOLUTION" or "CLANCY_UPSCALER" or "CLANCY_VSYNC" or "CLANCY_FRAME_GENERATION" or "CLANCY_LANGUAGE" or "CLANCY_CONTROLS" or "CLANCY_NO_MODS"
                  or "CLANCY_DISPLAY_MODE" or "CLANCY_TEXTURE_DETAIL" or "CLANCY_PERF_OVERLAY" or "CLANCY_AUDIO_LOCK" or "CLANCY_XESS_FG" or "CLANCY_METRICS"), "Clancy: nothing chosen, nothing passed");
        var cp3 = cl.PlayInfo(cexe, game, new Dictionary<string, string>
        {
            ["LP_CONSOLE"] = "x", ["LP_RES"] = "3440x1440", ["LP_WINDOW"] = "borderless", ["LP_MONITOR"] = "2", ["LP_EXPOSURE"] = "-0.5", ["LP_VSYNC"] = "off", ["LP_FPS"] = "144",
            ["LP_UPSCALER"] = "dlss balanced", ["LP_FSRVER"] = "3.1", ["LP_SHARP"] = "0.4", ["LP_FRAMEGEN"] = "mvfg 3x", ["LP_TEXDETAIL"] = "1 level down", ["LP_OMM"] = "off", ["LP_PACING"] = "1",
            ["LP_PIPEALL"] = "1", ["LP_PIPEWAIT"] = "8", ["LP_INPUT"] = "pad", ["LP_SENS"] = "1.5", ["LP_INVERTY"] = "1", ["LP_PROMPTS"] = "playstation", ["LP_DSTRIG"] = "0", ["LP_FP"] = "1",
            ["LP_LANG"] = "pt-BR", ["LP_OVERLAY"] = "mini", ["LP_AUDIO"] = "off", ["LP_WEATHER"] = "1", ["LP_MODS"] = "off", ["LP_SDL"] = "1", ["LP_FGBACKEND"] = "streamline",
        });
        var ce = cp3.Environment;
        check(ce["CLANCY_RESOLUTION"] == "3440x1440" && ce["CLANCY_DISPLAY_MODE"] == "borderless" && ce["CLANCY_MONITOR"] == "2" && ce["CLANCY_EXPOSURE"] == "-0.5" && ce["CLANCY_VSYNC"] == "off"
              && ce["CLANCY_FRAME_RATE"] == "144" && ce["CLANCY_UPSCALER"] == "dlss" && ce["CLANCY_UPSCALER_SCALE"] == "0.58" && ce["CLANCY_FSR_VERSION"] == "3" && ce["CLANCY_SHARPENING"] == "0.4"
              && ce["CLANCY_FRAME_GENERATOR"] == "mvfg" && ce["CLANCY_FRAME_GENERATION"] == "3x" && ce["CLANCY_TEXTURE_DETAIL"] == "1 level down" && ce["CLANCY_RT_OMM"] == "0", "Clancy: picture and quality options");
        check(ce["CLANCY_EVEN_PACING"] == "1" && ce["CLANCY_PIPELINES_ALL"] == "1" && ce["CLANCY_PIPELINE_WAIT_MS"] == "8" && ce["CLANCY_CONTROLS"] == "pad" && ce["CLANCY_MOUSE_SENS"] == "1.5"
              && ce["CLANCY_MOUSE_INVERT_Y"] == "1" && ce["CLANCY_PROMPTS"] == "playstation" && ce["CLANCY_DS_TRIGGERS"] == "0" && ce["CLANCY_FIRST_PERSON"] == "1" && ce["CLANCY_LANGUAGE"] == "pt-BR"
              && ce["CLANCY_PERF_OVERLAY"] == "mini" && ce["CLANCY_AUDIO_LOCK"] == "0" && ce["CLANCY_WEATHER_FIX"] == "1" && ce["CLANCY_NO_MODS"] == "1"
              // o SDL e o Streamline só com os arquivos no pacote (e o Streamline só com a geração DLSS)
              && !ce.ContainsKey("CLANCY_SDL_PATH") && !ce.ContainsKey("CLANCY_FG_BACKEND") && !ce.Keys.Any(k => k!.StartsWith("LARP_", StringComparison.Ordinal)), "Clancy: performance, controls and game options");
        File.Delete(Path.Combine(game, "clancy", "bin", "dlss", "nvngx_dlss.dll"));
        var cp4 = cl.PlayInfo(cexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "s", ["LP_UPSCALER"] = "dlss native", ["LP_FRAMEGEN"] = "xess 2x", ["LP_RES"] = "999x1", ["LP_FRAMEGEN2"] = "" });
        check(cp4.Environment["CLANCY_UPSCALER"] == "fsr" && cp4.Environment["CLANCY_UPSCALER_SCALE"] == "0.667" && !cp4.Environment.ContainsKey("CLANCY_XESS_FG") && !cp4.Environment.ContainsKey("CLANCY_RESOLUTION"),
              "Clancy: no DLSS DLL = FSR, native on Series S = quality, XeSS only with its files, unknown resolution ignored");
        Put(game, "clancy/bin/xess/libxess_fg.dll", "x");
        Put(game, "clancy/bin/xess/libxell.dll", "x");
        var cp5 = cl.PlayInfo(cexe, game, new Dictionary<string, string> { ["LP_FRAMEGEN"] = "xess 3x" });
        check(cp5.Environment["CLANCY_XESS_FG"] == "3" && cp5.Environment["CLANCY_FRAME_GENERATION"] == "off" && LarpPort.FrameGenAsked(cp5, cl) && !LarpPort.FrameGenAsked(cp2, cl) && LarpPort.FrameGenAsked(cp3, cl),
              "Clancy: XeSS frame generation, and the launcher knows frame generation was asked");
        var ini0 = "resolution = 1920x1080\r\nshadow_quality = high\r\nwater_quality = ultra\r\n";
        var iniOn = Larp.ClancyIni(ini0, new Dictionary<string, string> { ["LP_ULTRA"] = "on", ["LP_TEXUP"] = "20" });
        var iniOff = Larp.ClancyIni(iniOn, new Dictionary<string, string>());
        check(iniOn.Contains("resolution = 1920x1080") && iniOn.Contains("texture_upgrades_a_frame = 20") && Larp.ClancyUltraKeys.All(k => iniOn.Contains(k + " = ultra"))
              && iniOff.Contains("texture_upgrades_a_frame = 20") && !iniOff.Contains("= ultra") && Larp.ClancyIni(ini0, new Dictionary<string, string>()).Contains("shadow_quality = high")
              && Larp.ClancyIni("", new Dictionary<string, string>()) == "", "Clancy: settings.ini (ultra quality on and off, texture upgrades)");
        check(Larp.ClancyOptions.Select(o => o.Var).Distinct().Count() == Larp.ClancyOptions.Length && Larp.ClancyOptions.All(o => o.Values.Select(v => v.Value).Distinct().Count() == o.Values.Length),
              "Clancy: no repeated option or value");
        var csrc = PortSource.Clancy(new Config());
        check(csrc.MirrorOnly && csrc.SubDir == "clancy" && csrc.ExeName == "clancy.exe" && csrc.MirrorPrefix == "clancy-", "Clancy: installs from the backups here");

        // Sherex AMD (lyrio4148-code/Sherex-AMD): o vodka.exe na raiz do pacote, como o JOGAR-sem-launcher.cmd deles
        var sh = Larp.Of(Larp.SherexKey);
        check(Larp.Is(Larp.SherexKey) && sh == Larp.SherexPort && sh.Sherex && !sh.Vodka && !sh.Nvidia && sh.ExeFile == "vodka.exe" && Path.GetFileName(sh.DefaultHome) == "sherex-amd",
              "Sherex: its own larp port, vodka.exe, %LOCALAPPDATA%\\sherex-amd");
        var shexe = Path.Combine(game, "sherex-amd", "vodka.exe");
        Put(game, "sherex-amd/vodka.exe", "x");
        Put(game, "vodka/vodka.exe", "x"); // o VODKA instalado ao lado não pode ser confundido com o Sherex
        check(sh.Exe(game, null) == shexe && LarpPort.PackageDir(shexe) == Path.Combine(game, "sherex-amd"), "Sherex: finds sherex-amd\\vodka.exe");
        var shp = sh.PlayInfo(shexe, game, new Dictionary<string, string>());
        check(string.Join(' ', shp.ArgumentList.Skip(2)) == "--execute --console series-s --stream-budget 2500 -- -skipToIIS" && shp.ArgumentList[0] == "run",
              "Sherex: arguments as the .cmd: " + string.Join(' ', shp.ArgumentList));
        check(shp.Environment["LARP_SHADER_REPLACE"] == Path.Combine(game, "sherex-amd", "shader-replace-amd-wide") && shp.Environment["LARP_FSR_PATH"] == Path.Combine(game, "sherex-amd", "fsr")
              && shp.Environment["LARP_FSR_VERSION"] == "4" && shp.Environment["LARP_RT"] == "hardware" && shp.Environment["LARP_RT_HOLD_FRAMES"] == "300" && shp.Environment["LARP_KEPT_MIPS_MB"] == "256"
              && shp.Environment["LARP_NO_MODS"] == "1" && shp.Environment["LARP_GAME_DIR"] == game.TrimEnd('\\', '/') && shp.Environment["LARP_DATA_DIR"] == sh.DataDir
              && !shp.Environment.ContainsKey("LARP_TRAINER") && !shp.Environment.ContainsKey("LARP_DS_TRIGGERS") && shp.Environment["NO_COLOR"] == "1",
              "Sherex: the .cmd's environment");
        var shp2 = sh.PlayInfo(shexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "x", ["LP_BUDGET"] = "3000", ["LP_FSRVER"] = "3.1", ["LP_RES"] = "2560x1440", ["LP_LANG"] = "pt-BR", ["LP_INTRO"] = "1" });
        check(string.Join(' ', shp2.ArgumentList.Skip(2)) == "--execute --console series-x --stream-budget 3000 --" && shp2.Environment["LARP_FSR_VERSION"] == "3"
              && shp2.Environment["LARP_RESOLUTION"] == "2560x1440" && shp2.Environment["LARP_GAME_LANGUAGE"] == "pt-BR" && !shp2.Environment.ContainsKey("LARP_LANGUAGE"),
              "Sherex: CONFIGURAR wins over the .cmd's defaults: " + string.Join(' ', shp2.ArgumentList));
        // teclado e mouse (Discord, 13/12: o mouse não virava a câmera no Sherex): o LARP_MNK=0 do .cmd não é mais forçado
        // (sem truekeys, ou com um antigo, o Sherex ficava sem teclado e mouse); ele só vem do truekeys novo (TrueKeys.Env),
        // e "do próprio jogo" liga o modo do motor, como o launcher do Sherex
        var shOwn = sh.PlayInfo(shexe, game, new Dictionary<string, string> { ["LP_KBM"] = "own" });
        check(!shp.Environment.ContainsKey("LARP_MNK") && !Larp.SherexDefaults.Any(d => d.Name == "LARP_MNK") && shOwn.Environment["LARP_MNK"] == "1" && sh.Options.Any(o => o.Var == "LP_KBM")
              && Larp.VodkaPort.Options.Any(o => o.Var == "LP_KBM") && !Larp.Of(Larp.GellhornKey).Options.Any(o => o.Var == "LP_KBM"),
              "Sherex and VODKA: keyboard and mouse by truekeys (LARP_MNK=0) or the engine's own (LARP_MNK=1)");
        check(sh.HeapWanted(new Dictionary<string, string>()) is null && !sh.Options.Any(o => o.Var is "LP_HEAP" or "LP_REFLEX" or "LP_FG_MODS")
              && !sh.Options.Any(o => o.Values.Any(v => v.Value.StartsWith("dlss", StringComparison.Ordinal))), "Sherex: nothing of NVIDIA's");
        var shsrc = PortSource.Sherex(new Config());
        check(shsrc.MirrorOnly && shsrc.SubDir == "sherex-amd" && shsrc.ExeName == "vodka.exe" && shsrc.MirrorPrefix == "sherex-"
              && !shsrc.MirrorPrefix.StartsWith(new Config().VodkaMirrorTagPrefix, StringComparison.Ordinal), "Sherex: installs from its own backups");

        // Radeon City (Motatech2009/RadeonCity): o Sherex AMD 2.4.28 com o motor deles no lugar do vodka.exe, os perfis
        // da RX 7600 (Runtime.cs deles: Create e ApplySherexOptions) e 30 fps
        var rc = Larp.Of(Larp.RadeonCityKey);
        check(Larp.Is(Larp.RadeonCityKey) && rc == Larp.RadeonCityPort && rc.Sherex && rc.RadeonCity && !sh.RadeonCity && !rc.Nvidia && rc.ExeFile == "vodka.exe"
              && Path.GetFileName(rc.DefaultHome) == "radeon-city" && rc.Options == Larp.RadeonCityOptions && Larp.All.Contains(rc)
              && rc.Store(new Settings()) != sh.Store(new Settings()), "Radeon City: its own Sherex port, vodka.exe, %LOCALAPPDATA%\\radeon-city, its own options");
        var rcexe = Path.Combine(game, "radeon-city", "vodka.exe");
        Put(game, "radeon-city/vodka.exe", "x");
        check(rc.Exe(game, null) == rcexe && sh.Exe(game, null) == shexe, "Radeon City: finds radeon-city\\vodka.exe (and the Sherex keeps its own)");
        var rcp = rc.PlayInfo(rcexe, game, new Dictionary<string, string>());
        var rcBudget = Larp.RadeonCityBudget(GpuInfo.VideoMemory);
        check(string.Join(' ', rcp.ArgumentList.Skip(2)) == "--execute --console series-s" + (rcBudget == "" ? "" : " --stream-budget " + rcBudget)
              + (Larp.EightGiBClass(GpuInfo.VideoMemory) ? " --card-budget 6500" : "") + " -- -skipToIIS", "Radeon City: arguments as their launcher: " + string.Join(' ', rcp.ArgumentList));
        check(rcp.Environment["LARP_SHADER_REPLACE"] == Path.Combine(game, "radeon-city", "shader-replace-amd-wide") && rcp.Environment["LARP_FRAME_RATE"] == "30"
              && rcp.Environment["LARP_UPSCALER"] == "fsr" && rcp.Environment["LARP_UPSCALER_SCALE"] == "0.58" && rcp.Environment["LARP_FSR_VERSION"] == "3"
              && rcp.Environment["LARP_TEXTURE_DETAIL"] == "1" && rcp.Environment["LARP_DRAW_SCALE"] == "0.75" && rcp.Environment["LARP_RC_CITY_STREAMING"] == "1"
              && rcp.Environment["LARP_RC_NEAR_TEXTURES"] == "1" && rcp.Environment["LARP_RC_SESSION_METRICS"] == "1" && rcp.Environment["LARP_NO_MODS"] == "1"
              && rcp.Environment["LARP_RT"] == "hardware" && rcp.Environment["LARP_DATA_DIR"] == rc.DataDir, "Radeon City: the 30 FPS profile by default");
        var rcNear = rc.PlayInfo(rcexe, game, new Dictionary<string, string> { ["LP_RCPROFILE"] = "near", ["LP_FPS"] = "60", ["LP_BUDGET"] = "3000" });
        check(rcNear.Environment["LARP_UPSCALER_SCALE"] == "0.6666667" && rcNear.Environment["LARP_FSR_VERSION"] == "4" && rcNear.Environment["LARP_FRAME_RATE"] == "60"
              && rcNear.ArgumentList.Contains("3000"), "Radeon City: the near textures profile, 60 fps and the chosen budget");
        var rcOwn = rc.PlayInfo(rcexe, game, new Dictionary<string, string> { ["LP_RCPROFILE"] = "near", ["LP_FSRVER"] = "3.1", ["LP_UPSCALER"] = "fsr quality" });
        check(rcOwn.Environment["LARP_FSR_VERSION"] == "3" && rcOwn.Environment["LARP_UPSCALER_SCALE"] == Larp.ClancyScale("quality"), "Radeon City: CONFIGURAR wins over the profile");
        var rcOff = rc.PlayInfo(rcexe, game, new Dictionary<string, string> { ["LP_RCPROFILE"] = "off" });
        check(!rcOff.Environment.ContainsKey("LARP_UPSCALER_SCALE") && !rcOff.Environment.ContainsKey("LARP_RC_CITY_STREAMING") && rcOff.Environment["LARP_RC_SESSION_METRICS"] == "1",
              "Radeon City: no profile leaves the F10's");
        const ulong G = 1UL << 30;
        var rx = Larp.RadeonCityEnv("", 8 * G, 12, true).ToDictionary(x => x.Name, x => x.Value);
        var big = Larp.RadeonCityEnv("", 16 * G, 16, false).ToDictionary(x => x.Name, x => x.Value);
        check(rx["LARP_RC_RDNA3"] == "0" && rx["LARP_SUBRENDER_WORKERS"] == "6" && rx["LARP_DSTORAGE_WORKERS"] == "6" && rx["LARP_DETAIL_GOVERNOR"] == "1" && rx["LARP_VRAM_RESERVE_PCT"] == "85"
              && !big.ContainsKey("LARP_RC_RDNA3") && big["LARP_SUBRENDER_WORKERS"] == "8" && !big.ContainsKey("LARP_DETAIL_GOVERNOR") && big["LARP_ALIAS_OVERLAP_LIMIT"] == "1"
              && Larp.RadeonCityBudget(6 * G) == "2000" && Larp.RadeonCityBudget(8 * G) == "2800" && Larp.RadeonCityBudget(12 * G) == "" && Larp.EightGiBClass(8 * G) && !Larp.EightGiBClass(12 * G),
              "Radeon City: the card decides like their RadeonHardware (RX 7600 of 8 GB, 16 GB card)");
        check(Larp.RadeonCityOptions.Select(o => o.Var).Distinct().Count() == Larp.RadeonCityOptions.Length && Larp.RadeonCityOptions.All(o => o.Values.Select(v => v.Value).Distinct().Count() == o.Values.Length)
              && Larp.RadeonCityOptions.Any(o => o.Var == "LP_RCPROFILE") && !Larp.SherexOptions.Any(o => o.Var == "LP_RCPROFILE"), "Radeon City: no repeated option or value");
        var rcsrc = PortSource.RadeonCity(new Config());
        check(rcsrc.MirrorOnly && rcsrc.SubDir == "radeon-city" && rcsrc.ExeName == "vodka.exe" && rcsrc.MirrorPrefix == "radeoncity-", "Radeon City: installs from the backups here");

        // Whiskey (nerofrizzy/Whiskey): o VODKA renomeado, whiskey.exe na raiz, tudo o mais do VODKA
        var wk = Larp.Of(Larp.WhiskeyKey);
        check(Larp.Is(Larp.WhiskeyKey) && wk == Larp.WhiskeyPort && wk.Vodka && wk.Whiskey && wk.Nvidia && !wk.VodkaRdna && wk.ExeFile == "whiskey.exe"
              && Path.GetFileName(wk.DefaultHome) == "whiskey" && wk.Options == Larp.WhiskeyOptions
              && wk.Options.Select(o => o.Var).SequenceEqual(Larp.VodkaOptions.Select(o => o.Var).Where(v => !Larp.VodkaOnlyVars.Contains(v))) && TrueKeys.UsesVodkaEngine(Larp.WhiskeyKey),
              "Whiskey: its own port on the VODKA engine, whiskey.exe, %LOCALAPPDATA%\\whiskey, VODKA's options without DLSS 5");
        var wkexe = Path.Combine(game, "whiskey", "whiskey.exe");
        Put(game, "whiskey/whiskey.exe", "x");
        check(wk.Exe(game, null) == wkexe, "Whiskey: finds whiskey\\whiskey.exe (not the VODKA beside it)");
        var wkp = wk.PlayInfo(wkexe, game, new Dictionary<string, string> { ["LP_KBM"] = "own" });
        check(wkp.ArgumentList[0] == "run" && wkp.Environment["LARP_DATA_DIR"] == wk.DataDir && wkp.Environment["LARP_MNK"] == "1"
              && !wkp.Environment.ContainsKey("LARP_RT") && wkp.Environment["NO_COLOR"] == "1", "Whiskey: opens like the VODKA");
        var wksrc = PortSource.Whiskey(new Config());
        check(wksrc.MirrorOnly && wksrc.SubDir == "whiskey" && wksrc.ExeName == "whiskey.exe" && wksrc.MirrorPrefix == "whiskey-", "Whiskey: installs from its own backups");

        // Vodka Continued (ClemEsBot1/vodka-continued): a continuação do VODKA, vodka-continued.exe na raiz, tudo o mais do VODKA
        var vc = Larp.Of(Larp.VodkaContKey);
        check(Larp.Is(Larp.VodkaContKey) && vc == Larp.VodkaContPort && vc.Vodka && vc.Continued && vc.Nvidia && !vc.Whiskey && !vc.VodkaRdna && vc.ExeFile == "vodka-continued.exe"
              && Path.GetFileName(vc.DefaultHome) == "vodka-continued" && vc.Options == Larp.VodkaOptions && TrueKeys.UsesVodkaEngine(Larp.VodkaContKey),
              "Vodka Continued: its own port on the VODKA engine, vodka-continued.exe, %LOCALAPPDATA%\\vodka-continued, all of VODKA's options");
        var vcexe = Path.Combine(game, "vodka-continued", "vodka-continued.exe");
        Put(game, "vodka-continued/vodka-continued.exe", "x");
        Put(game, "vodka-continued/native/vodka-native.exe", "x");
        check(vc.Exe(game, null) == vcexe && Larp.VodkaPort.Exe(game, null) != vcexe, "Vodka Continued: finds its own program (Legacy renderer), and VODKA does not take it");
        var vcp = vc.PlayInfo(vcexe, game, new Dictionary<string, string> { ["LP_KBM"] = "own", ["LP_ANISO"] = "0" });
        check(vcp.ArgumentList[0] == "run" && vcp.ArgumentList.Contains("--execute") && vcp.Environment["LARP_DATA_DIR"] == vc.DataDir && vcp.Environment["LARP_MNK"] == "1"
              && vcp.Environment["NO_COLOR"] == "1", "Vodka Continued: opens like the VODKA, with its own data folder");
        var vcset = new Settings();
        vcset.SetInstalled(game, new InstallRecord(), Larp.VodkaContKey);
        check(!ReferenceEquals(vc.Store(vcset), Larp.VodkaPort.Store(vcset)) && vcset.InstalledFor(game, Larp.VodkaContKey) is not null && vcset.InstalledFor(game, Larp.VodkaKey) is null, "Vodka Continued: its choices and installs are not VODKA's");
        var vcsrc = PortSource.VodkaCont(new Config());
        check(vcsrc.MirrorOnly && vcsrc.SubDir == "vodka-continued" && vcsrc.ExeName == "vodka-continued.exe" && vcsrc.MirrorPrefix == "vodkacont-"
              && !vcsrc.MirrorPrefix.StartsWith(PortSource.Vodka(new Config()).MirrorPrefix), "Vodka Continued: installs from its own backups, never mixed with VODKA's");
        check(ErrorReports.ForPort(Larp.VodkaContKey, "AMD Radeon RX 7800 XT 32.0.1", "larp: unhandled exception 0xc0000005", null) is { Code: "vodkacont_radeon", PortTarget: Larp.SherexKey }
              && ErrorReports.ForPort(Larp.VodkaContKey, "NVIDIA GeForce RTX 4070 32.0.1", "larp: unhandled exception 0xc0000005", null) is null, "Vodka Continued: a crash on a Radeon points to Sherex");

        // Tequila (recompdev/tequila): fork do VODKA, tequila.exe na raiz, a versão clássica, sem as linhas que ele não lê
        var tq = Larp.Of(Larp.TequilaKey);
        check(Larp.Is(Larp.TequilaKey) && tq == Larp.TequilaPort && tq.Vodka && tq.Tequila && tq.Nvidia && !tq.Continued && !tq.VodkaRdna && tq.ExeFile == "tequila.exe"
              && Path.GetFileName(tq.DefaultHome) == "tequila" && TrueKeys.UsesVodkaEngine(Larp.TequilaKey), "Tequila: its own port on the VODKA engine, tequila.exe, %LOCALAPPDATA%\\tequila");
        check(tq.Options == Larp.TequilaOptions && Larp.NotInTequila.All(x => Larp.VodkaOptions.Any(o => o.Var == x) && tq.Options.All(o => o.Var != x))
              && tq.Options.Any(o => o.Var == "LP_NR") && tq.Options.Any(o => o.Var == "LP_FRAMEGEN"), "Tequila: VODKA's options without the lines it does not read");
        var tqexe = Path.Combine(game, "tequila", "tequila.exe");
        Put(game, "tequila/tequila.exe", "x");
        Put(game, "tequila/native/tequila-native.exe", "x");
        check(tq.Exe(game, null) == tqexe && Larp.VodkaPort.Exe(game, null) != tqexe, "Tequila: finds its own program, and VODKA does not take it");
        var tqp = tq.PlayInfo(tqexe, game, new Dictionary<string, string> { ["LP_YELLOW"] = "50", ["LP_KBM"] = "own" });
        check(tqp.ArgumentList[0] == "run" && tqp.ArgumentList.Contains("--execute") && tqp.Environment["LARP_DATA_DIR"] == tq.DataDir && tqp.Environment["LARP_MNK"] == "1"
              && tqp.Environment["LARP_ENGINE"] == "classic" && !tqp.Environment.ContainsKey("LARP_COLOR_FILTER"), "Tequila: opens the classic version, with its own data folder and without the variables it does not read");
        check(!vcp.Environment.ContainsKey("LARP_ENGINE"), "Vodka Continued: LARP_ENGINE is only Tequila's");
        var tqset = new Settings();
        tqset.SetInstalled(game, new InstallRecord(), Larp.TequilaKey);
        check(!ReferenceEquals(tq.Store(tqset), Larp.VodkaPort.Store(tqset)) && !ReferenceEquals(tq.Store(tqset), vc.Store(tqset)) && tqset.InstalledFor(game, Larp.TequilaKey) is not null
              && tqset.InstalledFor(game, Larp.VodkaKey) is null && tqset.InstalledFor(game, Larp.VodkaContKey) is null, "Tequila: its choices and installs are its own");
        var tqsrc = PortSource.Tequila(new Config());
        check(tqsrc.MirrorOnly && tqsrc.SubDir == "tequila" && tqsrc.ExeName == "tequila.exe" && tqsrc.MirrorPrefix == "tequila-", "Tequila: installs from its own backups");
        check(ErrorReports.ForPort(Larp.TequilaKey, "AMD Radeon RX 7800 XT 32.0.1", "larp: unhandled exception 0xc0000005", null) is { Code: "tequila_radeon", PortTarget: Larp.SherexKey }
              && ErrorReports.ForPort(Larp.TequilaKey, "NVIDIA GeForce RTX 4070 32.0.1", "larp: unhandled exception 0xc0000005", null) is null, "Tequila: a crash on a Radeon points to Sherex");

        // VODKA RDNA (VGLALALA/vodka-rdna): o VODKA para Radeon, vodka.exe, sem nada da NVIDIA, ray tracing em hardware
        var rd = Larp.Of(Larp.VodkaRdnaKey);
        check(Larp.Is(Larp.VodkaRdnaKey) && rd == Larp.VodkaRdnaPort && rd.Vodka && rd.VodkaRdna && !rd.Nvidia && !rd.Whiskey && rd.ExeFile == "vodka.exe"
              && Path.GetFileName(rd.DefaultHome) == "vodka-rdna" && TrueKeys.UsesVodkaEngine(Larp.VodkaRdnaKey), "VODKA RDNA: its own port on the VODKA engine, vodka.exe, %LOCALAPPDATA%\\vodka-rdna");
        check(rd.Options.Any(o => o.Var == "LP_FSRVER") && rd.Options.Any(o => o.Var == "LP_KBM") && !rd.Options.Any(o => o.Var is "LP_HEAP" or "LP_REFLEX" or "LP_FG_MODS")
              && !rd.Options.Any(o => o.Values.Any(v => v.Value.StartsWith("dlss", StringComparison.Ordinal))) && rd.HeapWanted(new Dictionary<string, string>()) is null,
              "VODKA RDNA: FSR options, nothing of NVIDIA's");
        var rdexe = Path.Combine(game, "vodka-rdna", "vodka.exe");
        Put(game, "vodka-rdna/vodka.exe", "x");
        check(rd.Exe(game, null) == rdexe, "VODKA RDNA: finds vodka-rdna\\vodka.exe (not the VODKA's)");
        var rdp = rd.PlayInfo(rdexe, game, new Dictionary<string, string> { ["LP_FSRVER"] = "3.1" });
        check(rdp.Environment["LARP_RT"] == "hardware" && rdp.Environment["LARP_FSR_VERSION"] == "3" && !rdp.Environment.ContainsKey("LARP_DLSS_PATH")
              && rdp.Environment["LARP_FSR_PATH"] == Path.Combine(game, "vodka-rdna", "fsr") && !rdp.Environment.ContainsKey("LARP_MNK"),
              "VODKA RDNA: hardware ray tracing, FSR, no DLSS path when the package has none");
        var rdsrc = PortSource.VodkaRdna(new Config());
        check(rdsrc.MirrorOnly && rdsrc.SubDir == "vodka-rdna" && rdsrc.ExeName == "vodka.exe" && rdsrc.MirrorPrefix == "vodkardna-"
              && !rdsrc.MirrorPrefix.StartsWith(new Config().VodkaMirrorTagPrefix + "v", StringComparison.Ordinal), "VODKA RDNA: installs from its own backups");

        // Project Kovak (wagnur/Project-Kovak): o VODKA renomeado, kovak.exe na raiz, e todas as variáveis KOVAK_* (nenhuma LARP_*)
        var kv = Larp.Of(Larp.KovakKey);
        check(Larp.Is(Larp.KovakKey) && kv == Larp.KovakPort && kv.Vodka && kv.Kovak && kv.Nvidia && !kv.VodkaRdna && !kv.Whiskey && kv.ExeFile == "kovak.exe"
              && Path.GetFileName(kv.DefaultHome) == "kovak" && kv.Options == Larp.KovakOptions && TrueKeys.UsesVodkaEngine(Larp.KovakKey) && kv.Var("FRAME_GENERATION") == "KOVAK_FRAME_GENERATION",
              "Project Kovak: its own port on the VODKA engine, kovak.exe, %LOCALAPPDATA%\\kovak, KOVAK_* names");
        check(kv.Options.Any(o => o.Var == "LP_KBM") && kv.Options.Any(o => o.Var == "LP_DSSDL") && kv.Options.Any(o => o.Var == "LP_PADCURSOR") && kv.Options.Any(o => o.Var == "LP_ULTRAWIDE")
              && kv.Options.First(o => o.Var == "LP_CONSOLE").Values.Select(v => v.Value).SequenceEqual(["", "x"]) && Larp.VodkaOptions.All(o => o.Var != "LP_PADCURSOR"),
              "Project Kovak: VODKA's options, Series S by default like its launcher, plus the pad cursor");
        var kvexe = Path.Combine(game, "kovak", "kovak.exe");
        Put(game, "kovak/kovak.exe", "x");
        check(kv.Exe(game, null) == kvexe, "Project Kovak: finds kovak\\kovak.exe (not the VODKA beside it)");
        var kvp = kv.PlayInfo(kvexe, game, new Dictionary<string, string> { ["LP_KBM"] = "own", ["LP_DSSDL"] = "1", ["LP_PADCURSOR"] = "1", ["LP_CONSOLE"] = "" });
        var kvEnv = kvp.Environment.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!);
        check(kvp.ArgumentList[0] == "run" && kvp.ArgumentList[1] == Path.Combine(game, "game_scarlett_master.exe") && kvp.ArgumentList[2] == "--execute"
              && kvp.ArgumentList.SkipWhile(a => a != "--console").Skip(1).FirstOrDefault() == "series-s" && kvp.ArgumentList.Contains("-skipToIIS"),
              "Project Kovak: run <game> --execute --console series-s -- -skipToIIS, like its launcher");
        check(!kvEnv.Keys.Any(k => k.StartsWith("LARP_", StringComparison.Ordinal))
              && kvEnv["KOVAK_DATA_DIR"] == kv.DataDir && kvEnv["KOVAK_CACHE_DIR"] == kv.CacheDir && kvEnv["KOVAK_GAME_DIR"] == game.TrimEnd('\\', '/')
              && kvEnv["KOVAK_RT"] == "hardware" && kvEnv["KOVAK_MNK"] == "1" && kvEnv["KOVAK_DS_SDL"] == "1" && kvEnv["KOVAK_DUALSENSE"] == "auto"
              && kvEnv["KOVAK_HIDE_PAD_CURSOR"] == "1" && kvEnv["KOVAK_FSR_PATH"] == Path.Combine(game, "kovak", "fsr") && kvEnv["KOVAK_DLSS_PATH"] == Path.Combine(game, "kovak", "dlss")
              && kvEnv["NO_COLOR"] == "1", "Project Kovak: every variable the launcher sets goes as KOVAK_* (it reads no LARP_*)");
        var kvx = kv.PlayInfo(kvexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "x" });
        check(kvx.ArgumentList.SkipWhile(a => a != "--console").Skip(1).FirstOrDefault() == "series-x" && !kvx.Environment.ContainsKey("KOVAK_DUALSENSE")
              && !kvx.Environment.ContainsKey("KOVAK_HIDE_PAD_CURSOR"), "Project Kovak: Series X only when chosen; SDL and the pad cursor only when chosen");
        // uma LARP_* que ficou no Windows não chega ao Kovak, e uma KOVAK_* não chega a outro port
        var kvClean = new System.Diagnostics.ProcessStartInfo("x");
        kvClean.Environment["KOVAK_RT"] = "off";
        PortEnv.Clean(kvClean, Larp.VodkaKey);
        check(!kvClean.Environment.ContainsKey("KOVAK_RT"), "Project Kovak: its KOVAK_* variables are cleaned from other ports");
        var kvsrc = PortSource.Kovak(new Config());
        check(kvsrc.MirrorOnly && kvsrc.SubDir == "kovak" && kvsrc.ExeName == "kovak.exe" && kvsrc.MirrorPrefix == "kovak-" && new Config().KovakOwner == "wagnur"
              && new Config().KovakRepo == "Project-Kovak", "Project Kovak: installs from its own backups");

        // Palmline (DismalWraps/Palmline): o larp renomeado, palmline.exe, e todas as variáveis PALMLINE_* (nenhuma LARP_*)
        var pl = Larp.Of(Larp.PalmlineKey);
        check(Larp.Is(Larp.PalmlineKey) && pl == Larp.PalmlinePort && pl.Palmline && pl.Nvidia && !pl.Vodka && !pl.Clancy && !pl.Yotikz && pl.ExeFile == "palmline.exe"
              && Path.GetFileName(pl.DefaultHome) == "palmline" && pl.Options == Larp.PalmlineOptions && pl.Var("FRAME_GENERATION") == "PALMLINE_FRAME_GENERATION"
              && Larp.All.Contains(pl), "Palmline: its own larp-family port, palmline.exe, %LOCALAPPDATA%\\palmline, PALMLINE_* names");
        check(pl.Options.All(o => o.Var != "LP_SOMBRA") && pl.Options.Any(o => o.Var == "LP_HEAP") && pl.Options.Any(o => o.Var == "LP_UPSCALER")
              && pl.Options.All(o => !o.Help.Contains("F10") && o.Values.All(v => !v.Label.Contains("F10")))
              && pl.Options.First(o => o.Var == "LP_HEAP").Help.Contains("Palmline (shader heap)") && !pl.SkipHeavyShadow(new Dictionary<string, string> { ["LP_SOMBRA"] = "off" }, true),
              "Palmline: larp's options with its F1 menu and its own shader heap profile, without larp's shadow shader");
        var plexe = Path.Combine(game, "palmline", "palmline.exe");
        Put(game, "palmline/palmline.exe", "x");
        check(pl.Exe(game, null) == plexe, "Palmline: finds palmline\\palmline.exe");
        var plp = pl.PlayInfo(plexe, game, new Dictionary<string, string> { ["LP_FPS"] = "120", ["LP_UPSCALER"] = "dlss quality", ["LP_CONSOLE"] = "x", ["LP_BUDGET"] = "2500" });
        var plEnv = plp.Environment.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!);
        check(plp.ArgumentList[0] == "run" && plp.ArgumentList[1] == Path.Combine(game, "game_scarlett_master.exe") && plp.ArgumentList[2] == "--execute"
              && !plp.ArgumentList.Contains("--console") && plp.ArgumentList.SkipWhile(a => a != "--stream-budget").Skip(1).FirstOrDefault() == "2500" && plp.ArgumentList.Contains("-skipToIIS"),
              "Palmline: run <game> --execute [--stream-budget] -- -skipToIIS, like larp");
        check(!plEnv.Keys.Any(k => k.StartsWith("LARP_", StringComparison.Ordinal))
              && plEnv["PALMLINE_DATA_DIR"] == pl.DataDir && plEnv["PALMLINE_CACHE_DIR"] == pl.CacheDir && plEnv["PALMLINE_GAME_DIR"] == game.TrimEnd('\\', '/')
              && plEnv["PALMLINE_FRAME_RATE"] == "120" && plEnv["PALMLINE_UPSCALER"] == "fsr" && plEnv["PALMLINE_SKIP_INTRO"] == "1"
              && !plEnv.ContainsKey("PALMLINE_DLSS_PATH") && !plEnv.ContainsKey("PALMLINE_FSR_PATH"),
              "Palmline: every variable the launcher sets goes as PALMLINE_*; no DLSS/FSR folder when the package has none (it looks beside palmline.exe)");
        Put(game, "palmline/dlss/nvngx_dlss.dll", "x");
        Put(game, "palmline/fsr/amd_fidelityfx_loader_dx12.dll", "x");
        var plp2 = pl.PlayInfo(plexe, game, new Dictionary<string, string> { ["LP_UPSCALER"] = "dlss quality" });
        check(plp2.Environment["PALMLINE_DLSS_PATH"] == Path.Combine(game, "palmline", "dlss") && plp2.Environment["PALMLINE_FSR_PATH"] == Path.Combine(game, "palmline", "fsr")
              && plp2.Environment["PALMLINE_UPSCALER"] == "dlss", "Palmline: DLSS and FSR folders when the package has them");
        check(!pl.PalmlinePrepared(plexe) && LarpPort.PalmlineStamp(plexe).Length > 0 && LarpPort.PalmlineStamp(Path.Combine(game, "nada.exe")) == "",
              "Palmline: not prepared until its shaders and warm ran for this palmline.exe");
        var plClean = new System.Diagnostics.ProcessStartInfo("x");
        plClean.Environment["PALMLINE_UPSCALER"] = "dlss";
        PortEnv.Clean(plClean, Larp.Key);
        check(!plClean.Environment.ContainsKey("PALMLINE_UPSCALER"), "Palmline: its PALMLINE_* variables are cleaned from other ports");
        var plsrc = PortSource.Palmline(new Config());
        check(plsrc.MirrorOnly && plsrc.SubDir == "palmline" && plsrc.ExeName == "palmline.exe" && plsrc.MirrorPrefix == "palmline-" && plsrc.AssetName == "palmline-windows.zip"
              && new Config().PalmlineOwner == "DismalWraps" && new Config().PalmlineRepo == "Palmline", "Palmline: installs from its own backups");
        check(PortWatch.LauncherPort("palmline", "nvidia") == Larp.PalmlineKey, "Palmline: PortWatch's palmline is the launcher's");

        // Larp More Better (larp-more-better/larp-more-better): o larp com LARP_*, bin\larp.exe e os padrões fixos do launch.ps1 deles
        var mb = Larp.Of(Larp.LarpMbKey);
        check(Larp.Is(Larp.LarpMbKey) && mb == Larp.LarpMbPort && mb.MoreBetter && mb.Nvidia && !mb.Kelvaroq && !mb.Palmline && mb.ExeFile == "larp.exe"
              && Path.GetFileName(mb.DefaultHome) == "larp-more-better" && mb.Options == Larp.MoreBetterOptions && mb.Var("FRAME_GENERATION") == "LARP_FRAME_GENERATION"
              && Larp.All.Contains(mb) && !mb.Options.Any(o => o.Var == "LP_SOMBRA"), "Larp More Better: its own port, bin\\larp.exe, %LOCALAPPDATA%\\larp-more-better, LARP_* names, no shadow shader option");
        var mbexe = Path.Combine(game, "larp-more-better", "bin", "larp.exe");
        Put(game, "larp-more-better/bin/larp.exe", "x");
        Put(game, "larp-more-better/larp-launcher.exe", "x");
        check(mb.Exe(game, null) == mbexe, "Larp More Better: finds bin\\larp.exe (not their larp-launcher.exe)");
        var mbp = mb.PlayInfo(mbexe, game, new Dictionary<string, string> { ["LP_FPS"] = "120" });
        check(mbp.Environment["LARP_SDL_PATH"] == Path.GetDirectoryName(mbexe) && !mbp.Environment.ContainsKey("LARP_STREAMLINE_DIR")
              && Larp.MoreBetterDefaults.All(d => mbp.Environment.ContainsKey(d.Name)) && mbp.Environment["LARP_SWAPCHAIN_BUFFERS"] == "3"
              && mbp.Environment["LARP_DATA_DIR"] == mb.DataDir && mbp.ArgumentList[0] == "run" && mbp.ArgumentList.Contains("-skipToIIS"),
              "Larp More Better: the SDL folder and their launch.ps1 defaults on every start, larp's run command");
        Put(game, "larp-more-better/bin/streamline/sl.interposer.dll", "x");
        check(mb.PlayInfo(mbexe, game, new Dictionary<string, string>()).Environment["LARP_STREAMLINE_DIR"] == Path.Combine(game, "larp-more-better", "bin", "streamline"),
              "Larp More Better: their Streamline folder when the package has it");
        check(!mb.SkipHeavyShadow(new Dictionary<string, string> { ["LP_SOMBRA"] = "off" }, true), "Larp More Better: never larp's shadow shader");
        var mbsrc = PortSource.LarpMb(new Config());
        check(mbsrc.MirrorOnly && mbsrc.SubDir == "larp-more-better" && mbsrc.ExeName == "larp.exe" && mbsrc.MirrorPrefix == "larpmb-" && mbsrc.AssetName == "larp-more-better-windows.zip",
              "Larp More Better: installs from its own backups");
        check(PortWatch.LauncherPort("larp-more-better", "both") == Larp.LarpMbKey, "Larp More Better: PortWatch's larp-more-better is the launcher's");
        MoreBetterTests.Run(check);

        // Kelvaroq (fablinoo/kelvaroq): native\kelvaroq-engine.exe com só as KELVAROQ_* que o launcher deles põe
        var kq = Larp.Of(Larp.KelvaroqKey);
        check(Larp.Is(Larp.KelvaroqKey) && kq == Larp.KelvaroqPort && kq.Kelvaroq && !kq.MoreBetter && !kq.Palmline && kq.ExeFile == "kelvaroq-engine.exe"
              && Path.GetFileName(kq.DefaultHome) == "kelvaroq" && kq.Options == Larp.KelvaroqOptions && kq.Var("FRAME_GENERATION") == "KELVAROQ_FRAME_GENERATION"
              && Larp.All.Contains(kq), "Kelvaroq: its own port, kelvaroq-engine.exe, %LOCALAPPDATA%\\kelvaroq, KELVAROQ_* names");
        var kqexe = Path.Combine(game, "kelvaroq", "native", "kelvaroq-engine.exe");
        Put(game, "kelvaroq/native/kelvaroq-engine.exe", "x");
        Put(game, "kelvaroq/Kelvaroq.exe", "x");
        check(kq.Exe(game, null) == kqexe, "Kelvaroq: finds native\\kelvaroq-engine.exe");
        var kqp = kq.PlayInfo(kqexe, game, new Dictionary<string, string>());
        var kqEnv = kqp.Environment.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!);
        check(kqp.ArgumentList.SequenceEqual(new[] { "run", Path.Combine(game, "game_scarlett_master.exe"), "--console", "series-x", "--execute", "--", "-skipToIIS" })
              && kqp.WorkingDirectory == Path.GetDirectoryName(kqexe),
              "Kelvaroq: run <game> --console series-x --execute -- -skipToIIS from native\\, like their launcher");
        check(!kqEnv.Keys.Any(k => k.StartsWith("LARP_", StringComparison.Ordinal))
              && kqEnv["KELVAROQ_GAME_DIR"] == game.TrimEnd('\\', '/') && kqEnv["KELVAROQ_CACHE_DIR"] == Path.Combine(kq.CacheDir, "series-x") && kqEnv["KELVAROQ_DATA_DIR"] == kq.DataDir
              && kqEnv["KELVAROQ_AUTO_SEND"] == "0" && kqEnv["KELVAROQ_ALLOCATOR"] == "system" && kqEnv["KELVAROQ_INDIRECT_GUARD"] == "0"
              && !kqEnv.ContainsKey("KELVAROQ_DLSS_PATH") && !kqEnv.ContainsKey("KELVAROQ_FSR_PATH"),
              "Kelvaroq: their launcher's KELVAROQ_* defaults, the guard off (their amd-fps-fix), no DLSS/FSR folder when the package has none");
        Put(game, "kelvaroq/native/streamline/sl.interposer.dll", "x");
        Put(game, "kelvaroq/native/fsr/amd_fidelityfx_loader_dx12.dll", "x");
        Put(game, "kelvaroq/native/engine-switches.txt", "# comment\nKELVAROQ_VRAM_SPILL=0\nKELVAROQ_OTHER=1\nnot a switch=0\n");
        var kqp2 = kq.PlayInfo(kqexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "s", ["LP_BUDGET"] = "2500", ["LP_GUARD"] = "1", ["LP_INTRO"] = "1" });
        check(kqp2.ArgumentList.SequenceEqual(new[] { "run", Path.Combine(game, "game_scarlett_master.exe"), "--console", "series-s", "--stream-budget", "2500", "--execute", "--" })
              && kqp2.Environment["KELVAROQ_CACHE_DIR"] == Path.Combine(kq.CacheDir, "series-s") && kqp2.Environment["KELVAROQ_INDIRECT_GUARD"] == "1"
              && kqp2.Environment["KELVAROQ_DLSS_PATH"] == Path.Combine(game, "kelvaroq", "native", "streamline") && kqp2.Environment["KELVAROQ_FSR_PATH"] == Path.Combine(game, "kelvaroq", "native", "fsr")
              && kqp2.Environment["KELVAROQ_VRAM_SPILL"] == "0" && !kqp2.Environment.ContainsKey("KELVAROQ_OTHER"),
              "Kelvaroq: Series S, stream budget, guard and intro from CONFIGURAR; their DLSS/FSR folders; engine-switches.txt =0 lines");
        check(LarpPort.KelvaroqSwitchesOff(Path.Combine(game, "nada")).Count == 0, "Kelvaroq: no engine-switches.txt, no switches");
        var kqClean = new System.Diagnostics.ProcessStartInfo("x");
        kqClean.Environment["KELVAROQ_INDIRECT_GUARD"] = "1";
        PortEnv.Clean(kqClean, Larp.Key);
        check(!kqClean.Environment.ContainsKey("KELVAROQ_INDIRECT_GUARD"), "Kelvaroq: its KELVAROQ_* variables are cleaned from other ports");
        var kqsrc = PortSource.Kelvaroq(new Config());
        check(kqsrc.MirrorOnly && kqsrc.SubDir == "kelvaroq" && kqsrc.ExeName == "kelvaroq-engine.exe" && kqsrc.MirrorPrefix == "kelvaroq-" && kqsrc.AssetName == "kelvaroq-windows.zip"
              && new Config().KelvaroqOwner == "fablinoo" && new Config().KelvaroqRepo == "kelvaroq", "Kelvaroq: installs from its own backups");
        check(PortWatch.LauncherPort("kelvaroq", "both") == Larp.KelvaroqKey, "Kelvaroq: PortWatch's kelvaroq is the launcher's");

        // Yotikz (Kosko4578/yotikz): fork do larp com YOTIKZ_* próprias (não um larp renomeado); abre como o Yotikz.exe deles (play.rs)
        var yz = Larp.Of(Larp.YotikzKey);
        check(Larp.Is(Larp.YotikzKey) && yz == Larp.YotikzPort && yz.Yotikz && !yz.Vodka && yz.ExeFile == "yotikz.exe" && Path.GetFileName(yz.DefaultHome) == "yotikz"
              && yz.Options == Larp.YotikzOptions && yz.Var("SHADER_REPLACE") == "YOTIKZ_SHADER_REPLACE"
              && PortWatch.LauncherPort("yotikz", "amd") == Larp.YotikzKey && MainWindow.IsWindowsPort(Larp.YotikzKey),
              "Yotikz: its own larp-family port, bin\\yotikz.exe, %LOCALAPPDATA%\\yotikz, in the RANKING");
        // truekeys e mod menu sim (DLLs da pasta do jogo com DllMain; d3dcompiler_47 + LoadLibraryExW + yotikz-image-); a página MODS não
        check(TrueKeys.Supported(Larp.YotikzKey, false) && !TrueKeys.UsesVodkaEngine(Larp.YotikzKey)
              && TrueKeys.Env(Larp.YotikzKey).SequenceEqual([("YOTIKZ_MNK_BINDINGS", "")])
              && ModMenu.Supported(Larp.YotikzKey) && !ExtraMods.Ports.Contains(Larp.YotikzKey)
              && Larp.YotikzOptions.Single(o => o.Var == "LP_MNK").Values.Select(v => v.Value).SequenceEqual(["", "own", "off"]),
              "Yotikz: truekeys takes its own keyboard and mouse out (no YOTIKZ_MNK_BINDINGS), the mod menu loads, no MODS page; LP_MNK truekeys/own/off");
        Put(game, "yotikz/Yotikz.exe", "app");
        Put(game, "yotikz/bin/yotikz.exe", "x");
        var yzexe = Path.Combine(game, "yotikz", "bin", "yotikz.exe");
        check(yz.Exe(game, null) == yzexe && yz.Exe(game, Path.Combine("yotikz", "Yotikz.exe")) == yzexe, "Yotikz: the layer in bin\\, never their app at the root");
        check(ModMenu.PortDir(Larp.YotikzKey, game) == Path.Combine(game, "yotikz", "bin"), "Yotikz: the mod menu goes beside bin\\yotikz.exe, not their app");
        // a queda no compilador do driver (reports #178 e #179): o slot marcado 2 no compiling.slots, como o app deles lê
        var slotsDir = Path.Combine(game, "yzcache", "pipelines");
        Directory.CreateDirectory(slotsDir);
        var slots = new byte[64 * 128];
        File.WriteAllBytes(Path.Combine(slotsDir, "compiling.slots"), slots);
        var calm = !Larp.YotikzDriverCrashed(Path.Combine(game, "yzcache"));
        slots[5 * 128] = 2;
        File.WriteAllBytes(Path.Combine(slotsDir, "compiling.slots"), slots);
        check(calm && Larp.YotikzDriverCrashed(Path.Combine(game, "yzcache")) && !Larp.YotikzDriverCrashed(Path.Combine(game, "nada")) && Larp.YotikzDriverRestarts == 10,
              "Yotikz: a crash in the driver's compiler is read from compiling.slots (a slot marked 2), up to 10 restarts as their app");
        check(Larp.YotikzMedium(8UL << 30, 32) && Larp.YotikzMedium(12UL << 30, 16) && Larp.YotikzMedium(0, null) && !Larp.YotikzMedium(12UL << 30, 32),
              "Yotikz: MEDIUM up to 9 GB of video memory or 20 GB of RAM, as their app");
        Directory.CreateDirectory(yz.DataDir);
        var yzIni = Path.Combine(yz.DataDir, SaveBackups.TitleFolderFor(game), "settings.ini");
        if (File.Exists(yzIni)) File.Delete(yzIni); // o de uma rodada antes
        var yzMed = yz.YotikzInfo(yzexe, game, new Dictionary<string, string>(), 8UL << 30, 16, amd: false);
        var yzEnv = yzMed.Environment.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!);
        check(yzMed.ArgumentList.SequenceEqual(["run", Path.Combine(game, "game_scarlett_master.exe"), "--execute", "--console", "series-s", "--stream-budget", "3000", "--", "-skipToIIS"])
              && yzMed.WorkingDirectory == Path.Combine(game, "yotikz"),
              "Yotikz: an 8 GB card, as their app: run <game> --execute --console series-s --stream-budget 3000 -- -skipToIIS, from the package folder");
        check(yzEnv["YOTIKZ_CACHE_DIR"] == yz.CacheDir && yzEnv["YOTIKZ_DATA_DIR"] == yz.DataDir && yzEnv["YOTIKZ_FRAME_RATE"] == "30" && !yzEnv.ContainsKey("YOTIKZ_FRAME_CAP")
              && yzEnv["YOTIKZ_RESOLUTION"] == "1920x1080" && yzEnv["YOTIKZ_DLSS_PATH"] == Path.Combine(game, "yotikz", "bin", "dlss")
              && yzEnv["YOTIKZ_FSR_PATH"] == Path.Combine(game, "yotikz", "bin", "fsr") && yzEnv["YOTIKZ_FULLSCREEN"] == "1"
              && yzEnv["YOTIKZ_MNK_BINDINGS"] == Path.Combine(yz.Home, "bindings.ini") && File.ReadAllText(yzEnv["YOTIKZ_MNK_BINDINGS"]).Contains("NativeAim = 1")
              && !yzEnv.ContainsKey("YOTIKZ_HOST_MAX_WAVE") && !yzEnv.ContainsKey("YOTIKZ_OWNED") && !yzEnv.Keys.Any(k => k.StartsWith("LARP_", StringComparison.Ordinal)),
              "Yotikz: MEDIUM's 30 fps and 1920x1080, its folders, DLSS and FSR in bin\\, their bindings, no LARP_*");
        check(File.Exists(yzIni) && File.ReadAllText(yzIni).Contains("texture_quality = low"), "Yotikz: MEDIUM writes their low shadows, mirrors and textures (a new settings.ini)");
        File.WriteAllText(yzIni, "[picture]\nresolution = 2560x1440\n");
        var yzHigh = yz.YotikzInfo(yzexe, game, new Dictionary<string, string> { ["LP_FPS"] = "50", ["LP_RT"] = "0", ["LP_MNK"] = "off", ["LP_WINDOW"] = "window",
            ["LP_FASTMATH"] = "2", ["LP_SHADERWAIT"] = "needed", ["LP_INTRO"] = "1", ["LP_RES"] = "3440x1440" }, 16UL << 30, 32, amd: true);
        var yzHEnv = yzHigh.Environment.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!);
        check(yzHigh.ArgumentList.SequenceEqual(["run", Path.Combine(game, "game_scarlett_master.exe"), "--execute", "--"]) && File.ReadAllText(yzIni).Contains("2560x1440")
              && yzHEnv["YOTIKZ_FRAME_RATE"] == "60" && yzHEnv["YOTIKZ_FRAME_CAP"] == "50" && yzHEnv["YOTIKZ_RAY_TRACING"] == "0" && !yzHEnv.ContainsKey("YOTIKZ_MNK_BINDINGS")
              && !yzHEnv.ContainsKey("YOTIKZ_FULLSCREEN") && yzHEnv["YOTIKZ_FAST_MATH"] == "2" && yzHEnv["YOTIKZ_SHADER_WAIT"] == "needed" && yzHEnv["YOTIKZ_RESOLUTION"] == "3440x1440"
              && yzHEnv["YOTIKZ_HOST_MAX_WAVE"] == "32" && yzHEnv["YOTIKZ_D3D12_DRED"] == "1",
              "Yotikz: a 16 GB Radeon: Series X, the 50 cap over the game's 60, the choices, AMD compatibility and device-removed data; the settings.ini kept");
        var yzS = yz.YotikzInfo(yzexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "s", ["LP_BUDGET"] = "2000", ["LP_AMDCOMPAT"] = "off" }, 16UL << 30, 32, amd: true);
        check(yzS.ArgumentList.SkipWhile(a => a != "--console").Skip(1).FirstOrDefault() == "series-s" && yzS.ArgumentList.SkipWhile(a => a != "--stream-budget").Skip(1).FirstOrDefault() == "2000"
              && !yzS.Environment.ContainsKey("YOTIKZ_HOST_MAX_WAVE") && !yzS.Environment.ContainsKey("YOTIKZ_RESOLUTION") && yzS.Environment["YOTIKZ_FRAME_RATE"] == "60",
              "Yotikz: Series S and the budget when chosen; AMD compatibility off when chosen");
        var yzClean = new System.Diagnostics.ProcessStartInfo("x");
        yzClean.Environment["YOTIKZ_RAY_TRACING"] = "0";
        yzClean.Environment["YOTIKZ_LOG"] = "debug";
        yzClean.Environment["LARP_RT"] = "off";
        PortEnv.Clean(yzClean, Larp.YotikzKey);
        check(!yzClean.Environment.ContainsKey("YOTIKZ_RAY_TRACING") && yzClean.Environment["YOTIKZ_LOG"] == "debug" && !yzClean.Environment.ContainsKey("LARP_RT"),
              "Yotikz: from the Windows environment only their measuring switches stay (play.rs MEASURES)");
        var yzsrc = PortSource.Yotikz(new Config());
        check(yzsrc.MirrorOnly && yzsrc.SubDir == "yotikz" && yzsrc.ExeName == "yotikz.exe" && yzsrc.MirrorPrefix == "yotikz-" && new Config().YotikzOwner == "Kosko4578"
              && new Config().YotikzRepo == "yotikz", "Yotikz: installs from its own backups");

        // Port Gellhorn (luannzin/port-gellhorn): o larp.exe na raiz, com o preset do pacote, como o play.rs deles
        var gh = Larp.Of(Larp.GellhornKey);
        check(Larp.Is(Larp.GellhornKey) && gh == Larp.GellhornPort && gh.Gellhorn && !gh.Nvidia && gh.ExeFile == "larp.exe" && Path.GetFileName(gh.DefaultHome) == "port-gellhorn",
              "Gellhorn: its own larp port, larp.exe, %LOCALAPPDATA%\\port-gellhorn");
        var ghexe = Path.Combine(game, "port-gellhorn", "larp.exe");
        Put(game, "port-gellhorn/larp.exe", "x");
        Put(game, "port-gellhorn/presets/larp-rx7600.txt", string.Join("\n",
            "# The settings of one small PC on larp.", "", "# FSR upscales.", "LARP_UPSCALER=fsr", "# Half size.", "LARP_UPSCALER_SCALE=performance",
            "LARP_FRAME_GENERATION=off", "LARP_FRAME_RATE=60", "", "# In every run of ours here:", "LARP_SSE4A_PATCH=1", "# Ported:", "# two lines of why.", "LARP_WAIT_SPIN_US=50",
            "LARP_FSR_VERSION=3", "LARP_NO_MODS=1", "NOT_LARP=1", "LARP_BAD=two words", "",
            "# This card only: at most 512 MB of unused mips.", "LARP_KEPT_MIPS_MB=512", "# This card only: streamed textures keep within 2500 MB.", "--stream-budget=2500", ""));
        check(gh.Exe(game, null) == ghexe && LarpPort.PackageDir(ghexe) == Path.Combine(game, "port-gellhorn"), "Gellhorn: finds port-gellhorn\\larp.exe");
        var ghPreset = Larp.GellhornPreset(LarpPort.GellhornPresetFile(ghexe));
        check(ghPreset.Count == 10 && ghPreset.Single(l => l.Name == "LARP_KEPT_MIPS_MB").ThisCardOnly && ghPreset.Single(l => l.Name == "--stream-budget") is { Value: "2500", ThisCardOnly: true }
              && !ghPreset.Single(l => l.Name == "LARP_WAIT_SPIN_US").ThisCardOnly && !ghPreset.Any(l => l.Name is "NOT_LARP" or "LARP_BAD"),
              "Gellhorn: reads the preset as their settings.rs (" + ghPreset.Count + " lines)");
        var ghp = gh.PlayInfo(ghexe, game, new Dictionary<string, string>());
        check(string.Join(' ', ghp.ArgumentList.Skip(2)) == "--execute --console series-s" && ghp.ArgumentList[0] == "run", "Gellhorn: arguments as play.rs (no budget off the RX 7600, no title args): " + string.Join(' ', ghp.ArgumentList));
        var ghe = ghp.Environment;
        check(ghe["LARP_SSE4A_PATCH"] == "1" && ghe["LARP_WAIT_SPIN_US"] == "50" && ghe["LARP_FSR_VERSION"] == "3" && ghe["LARP_NO_MODS"] == "1"
              && !ghe.ContainsKey("LARP_KEPT_MIPS_MB") && !ghe.ContainsKey("LARP_UPSCALER") && !ghe.ContainsKey("LARP_UPSCALER_SCALE") && !ghe.ContainsKey("LARP_FRAME_GENERATION") && !ghe.ContainsKey("LARP_FRAME_RATE")
              && ghe["LARP_RESOLUTION"] == "1920x1080" && ghe["LARP_CONTROLS"] == "mnk" && ghe["LARP_KEYBOARD_DRIVING"] == "1" && ghe["LARP_SKIP_INTRO"] == "1"
              && ghe["LARP_GAME_DIR"] == game.TrimEnd('\\', '/') && ghe["LARP_DATA_DIR"] == gh.DataDir && ghe["NO_COLOR"] == "1" && ghe["LARP_FSR_PATH"] == Path.Combine(game, "port-gellhorn", "fsr")
              && !ghe.ContainsKey("LARP_TRAINER") && !ghe.ContainsKey("LARP_DS_TRIGGERS") && !ghe.ContainsKey("LARP_DLSS_PATH"),
              "Gellhorn: the preset's environment, without F10's four and the card-only lines");
        var ghp2 = gh.PlayInfo(ghexe, game, new Dictionary<string, string> { ["LP_CARD"] = "1" });
        check(string.Join(' ', ghp2.ArgumentList.Skip(2)) == "--execute --console series-s --stream-budget 2500" && ghp2.Environment["LARP_KEPT_MIPS_MB"] == "512",
              "Gellhorn: the RX 7600's lines when asked: " + string.Join(' ', ghp2.ArgumentList));
        var ghp3 = gh.PlayInfo(ghexe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "x", ["LP_BUDGET"] = "3000", ["LP_FSRVER"] = "4", ["LP_FPS"] = "40", ["LP_INPUT"] = "auto", ["LP_INTRO"] = "1", ["LP_RES"] = "2560x1440" });
        check(string.Join(' ', ghp3.ArgumentList.Skip(2)) == "--execute --console series-x --stream-budget 3000" && ghp3.Environment["LARP_FSR_VERSION"] == "4" && ghp3.Environment["LARP_FRAME_RATE"] == "40"
              && !ghp3.Environment.ContainsKey("LARP_CONTROLS") && !ghp3.Environment.ContainsKey("LARP_KEYBOARD_DRIVING") && !ghp3.Environment.ContainsKey("LARP_SKIP_INTRO") && !ghp3.Environment.ContainsKey("LARP_RESOLUTION"),
              "Gellhorn: CONFIGURAR wins over the preset: " + string.Join(' ', ghp3.ArgumentList));
        var ghp4 = gh.PlayInfo(ghexe, game, new Dictionary<string, string> { ["LP_RES"] = "2560x1440", ["LP_INPUT"] = "pad", ["LP_CARD"] = "0" });
        check(ghp4.Environment["LARP_RESOLUTION"] == "2560x1440" && ghp4.Environment["LARP_CONTROLS"] == "pad" && !ghp4.Environment.ContainsKey("LARP_KEYBOARD_DRIVING"), "Gellhorn: 1440p on Series S, gamepad only");
        check(LarpPort.GellhornThisCard("AMD Radeon RX 7600 31.0.24033.1003", "") && LarpPort.GellhornThisCard("AMD Radeon RX 7600", "")
              && !LarpPort.GellhornThisCard("AMD Radeon RX 7600 XT 31.0.24033.1003", "") && !LarpPort.GellhornThisCard("AMD Radeon RX 7600S 31.0", "")
              && LarpPort.GellhornThisCard("Intel(R) UHD Graphics 630 31.0 | AMD Radeon RX 7600 31.0", "") && !LarpPort.GellhornThisCard("AMD Radeon RX 7600 31.0", "0")
              && LarpPort.GellhornThisCard("", "1"), "Gellhorn: the RX 7600 alone, as their pc.rs measured()");
        var ghIni = Larp.GellhornIni("; larp\n[picture]\nupscaler = default\nframe_rate = 30 ; mine\n\n[untested]\ntaa = on\n", ghPreset, seriesS: true);
        check(ghIni == "; larp\n[picture]\nupscaler = fsr\nframe_rate = 30 ; mine\nupscaler_mode = performance\nframe_generation = off\n\n[untested]\ntaa = on\n",
              "Gellhorn: settings.ini gets the preset only where nothing was chosen: " + ghIni);
        check(Larp.GellhornIni("[picture]\nupscaler = fsr\nupscaler_mode = native\nframe_generation = 2x\nframe_rate = 60\n", ghPreset, seriesS: true).Contains("upscaler_mode = performance\n")
              && Larp.GellhornIni("[picture]\nupscaler = fsr\nupscaler_mode = 1.0\nframe_generation = 2x\nframe_rate = 60\n", ghPreset, seriesS: true).Contains("upscaler_mode = performance\n")
              && Larp.GellhornIni("[picture]\nupscaler = fsr\nupscaler_mode = native\nframe_generation = 2x\nframe_rate = 60\n", ghPreset, seriesS: false) == "[picture]\nupscaler = fsr\nupscaler_mode = native\nframe_generation = 2x\nframe_rate = 60\n"
              && Larp.GellhornIni("", ghPreset, seriesS: true) == "[picture]\nupscaler = fsr\nupscaler_mode = performance\nframe_generation = off\nframe_rate = 60\n",
              "Gellhorn: no render scale of 1 on Series S; a new file");
        check(!gh.Options.Any(o => o.Var is "LP_HEAP" or "LP_REFLEX" or "LP_FG_MODS" or "LP_UPSCALER" or "LP_FRAMEGEN") && !gh.Options.Any(o => o.Values.Any(v => v.Value.StartsWith("dlss", StringComparison.Ordinal)))
              && gh.HeapWanted(new Dictionary<string, string>()) is null, "Gellhorn: nothing of NVIDIA's, F10's own in settings.ini");
        var ghsrc = PortSource.Gellhorn(new Config());
        check(ghsrc.MirrorOnly && ghsrc.SubDir == "port-gellhorn" && ghsrc.ExeName == "larp.exe" && ghsrc.MirrorPrefix == "gellhorn-", "Gellhorn: installs from its own backups");

        // 4 Players Co-op (vyksav/4PlayersCoop): o larp v1.2.4 com o bin\larp-coop.exe e o ScriptHook VI do mod em runtime\shvi
        var c4 = Larp.Of(Larp.Coop4Key);
        check(Larp.Is(Larp.Coop4Key) && c4 == Larp.Coop4Port && c4.Coop4 && !c4.Nvidia && c4.ExeFile == "larp-coop.exe" && Path.GetFileName(c4.DefaultHome) == "coop4", "4 Players Co-op: its own larp port, larp-coop.exe");
        var c4exe = Path.Combine(game, "coop4", "bin", "larp-coop.exe");
        Put(game, "coop4/bin/larp-coop.exe", "x");
        Put(game, "coop4/bin/larp.exe", "x");
        Put(game, "coop4/runtime/shvi/probe_status.txt", "old");
        check(c4.Exe(game, null) == c4exe && LarpPort.PackageDir(c4exe) == Path.Combine(game, "coop4"), "4 Players Co-op: opens larp-coop.exe, not the larp.exe beside it");
        var c4p = c4.PlayInfo(c4exe, game, new Dictionary<string, string> { ["LP_FPS"] = "40" });
        check(string.Join(' ', c4p.ArgumentList.Skip(2)) == "--execute --console series-s -- -skipToIIS" && c4p.ArgumentList[0] == "run", "4 Players Co-op: arguments, Series S by default: " + string.Join(' ', c4p.ArgumentList));
        check(c4p.Environment["VICTORY_SCRIPTHOOK"] == "1" && c4p.Environment["VICTORY_SCRIPTHOOK_DIR"] == Path.Combine(game, "coop4", "runtime") && c4p.Environment["LARP_NO_MODS"] == "1"
              && c4p.Environment["LARP_CONTROLS"] == "pad" && c4p.Environment["LARP_DS_TRIGGERS"] == "1" && c4p.Environment["LARP_PROMPTS"] == "auto" && c4p.Environment["LARP_FRAME_RATE"] == "40"
              && c4p.Environment["LARP_DATA_DIR"] == c4.DataDir && c4p.Environment["LARP_CACHE_DIR"] == c4.CacheDir && !c4p.Environment.ContainsKey("LARP_TRAINER")
              && c4p.Environment["LARP_DLSS_PATH"] == Path.Combine(game, "coop4", "bin", "dlss") && c4p.Environment["LARP_FSR_PATH"] == Path.Combine(game, "coop4", "bin", "fsr")
              && !File.Exists(Path.Combine(game, "coop4", "runtime", "shvi", "probe_status.txt")), "4 Players Co-op: the environment of their launch-coop.ps1");
        var c4x = c4.PlayInfo(c4exe, game, new Dictionary<string, string> { ["LP_CONSOLE"] = "x", ["LP_INTRO"] = "1", ["LP_BUDGET"] = "2000" });
        check(string.Join(' ', c4x.ArgumentList.Skip(2)) == "--execute --stream-budget 2000 --", "4 Players Co-op: Series X when asked: " + string.Join(' ', c4x.ArgumentList));
        check(!c4.Options.Any(o => o.Var is "LP_HEAP" or "LP_SOMBRA" or "LP_MOUSE" or "LP_FG_MODS") && c4.Options.Any(o => o.Var == "LP_CONSOLE") && c4.HeapWanted(new Dictionary<string, string>()) is null
              && !ModMenu.Ports.Contains(Larp.Coop4Key) && ExtraMods.Ports.Contains(Larp.Coop4Key), "4 Players Co-op: its own options, no driver changes, no mod menu (the MODS page yes: its larp loads mods)");
        // o co-op na mesma tela em qualquer port: a escolha "coop4" do MOD MENU, na pasta dele (à parte do Menu do Rafa)
        var coopShvi = Path.Combine(game, "shvi-coop", "shvi");
        check(ModMenu.NormalizeEngine("coop4") == ModMenu.EngineCoop4 && !ModMenu.ZroxFamily(ModMenu.EngineCoop4)
              && ModMenu.ShviDirOf(game, ModMenu.EngineCoop4) == coopShvi && ModMenu.ShviDirOf(game, ModMenu.EngineShvi) == Path.Combine(game, "shvi")
              && ModMenu.ShviDirOf(game, ModMenu.EngineLrafa) == Path.Combine(game, "shvi"), "Same-screen co-op in any port: its own shvi folder");
        Directory.CreateDirectory(coopShvi);
        File.WriteAllText(Path.Combine(coopShvi, "probe_status.txt"), "old");
        ModMenu.SetForNextLaunch(true, ModMenu.EngineCoop4, game);
        check(Environment.GetEnvironmentVariable(ModMenu.EngineVar) == "coop4" && Environment.GetEnvironmentVariable(ModMenu.EnvVar) == "1"
              && Environment.GetEnvironmentVariable(ModMenu.CoopDirVar) == Path.Combine(game, "shvi-coop")
              && !File.Exists(Path.Combine(coopShvi, "probe_status.txt")), "Same-screen co-op in any port: the loader choice, the plugin folder, last session's status gone");
        ModMenu.SetForNextLaunch(true, ModMenu.EngineLrafa, game);
        check(Environment.GetEnvironmentVariable(ModMenu.CoopDirVar) is null && Environment.GetEnvironmentVariable(ModMenu.EngineVar) == "lrafa", "Another mod menu: no co-op folder in the environment");
        ModMenu.SetForNextLaunch(false);
        check(Environment.GetEnvironmentVariable(ModMenu.EnvVar) is null && Environment.GetEnvironmentVariable(ModMenu.CoopDirVar) is null, "Plain PLAY: nothing of the mod menu in the environment");
        File.WriteAllText(Path.Combine(coopShvi, "shvi.log"), "[00:00:01.000] story_probe: loaded (protected drivers)\n[00:00:09.000] story_probe: gameplay visible, waiting for deliberate clone creation\n");
        var coopRep = ModMenu.Report(game, "modmenu-x", DateTime.Now.AddMinutes(-1), ModMenu.EngineCoop4);
        check((string?)coopRep["engine"] == "coop4" && coopRep["started"] is true && coopRep["opened"] is true, "Same-screen co-op in any port: the session report reads its own shvi.log");
        // os caches fora do launcher (LIMPAR TODOS OS CACHES): só pastas de cache conhecidas, nunca o Temp nem a pasta inteira do driver
        var sysCaches = SystemCaches.Candidates(Path.Combine(game, "Local"), Path.Combine(game, "LocalLow"));
        check(sysCaches.Contains(Path.Combine(game, "Local", "D3DSCache")) && sysCaches.Contains(Path.Combine(game, "Local", "NVIDIA", "DXCache"))
              && sysCaches.Contains(Path.Combine(game, "Local", "AMD", "DxCache")) && sysCaches.Contains(Path.Combine(game, "Local", "Intel", "ShaderCache"))
              && sysCaches.All(d => d.Contains("Cache", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(d) is not ("Temp" or "NVIDIA" or "AMD" or "Intel" or "Local" or "LocalLow"))
              && SystemCaches.Candidates("", null).Count == 0, "System caches: DirectX and the driver's cache folders only");
        var c4src = PortSource.Coop4(new Config());
        check(c4src.MirrorOnly && c4src.SubDir == "coop4" && c4src.ExeName == "larp-coop.exe" && c4src.MirrorPrefix == "coop4-", "4 Players Co-op: installs from the backups here");

        var mx = Path.Combine(game, MiniVi.Folder, MiniVi.ExeName);
        Put(game, MiniVi.Folder + "/" + MiniVi.ExeName, "x");
        var x = MiniVi.PlayInfo(mx, game, new Dictionary<string, string> { ["MX_CONSOLE"] = "x", ["MX_RES"] = "1440p", ["MX_DLSS"] = "quality", ["MX_FG"] = "2", ["MX_RT"] = "0" });
        check(x.ArgumentList[0] == "play" && string.Join(' ', x.ArgumentList.Skip(2)) == "--res 1440p --dlss quality --framegen 2", "MiniXS: arguments: " + string.Join(' ', x.ArgumentList));
        check(x.Environment["LARP_HW_RT"] == "0" && !x.Environment.ContainsKey("LARP_LIXO"), "MiniXS: environment");
        var s = MiniVi.PlayInfo(mx, game, new Dictionary<string, string> { ["MX_CONSOLE"] = "s", ["MX_RES"] = "4k", ["MX_DLSS"] = "fsr" });
        check(s.ArgumentList.Contains("--series-s") && !s.ArgumentList.Contains("--res") && !s.ArgumentList.Contains("--dlss") && s.Environment["LARP_UPSCALER"] == "fsr", "MiniXS: Series S has no resolution choice; FSR is not a --dlss value");
        Environment.SetEnvironmentVariable("LARP_LIXO", null);
    }
}
