using System.IO.Compression;
using System.Text;
using LauncherDoRafa;

/// <summary>MODS: desligar sem remover, ligar de volta e os perfis (ExtraMods.SetEnabled e ApplySet).</summary>
static class ModsOffTests
{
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

    private static bool Throws(Action a)
    {
        try { a(); return false; } catch (InvalidOperationException) { return true; }
    }

    public static void Run(string game, Action<bool, string> check)
    {
        var bin = Path.Combine(game, Larp.Of(Larp.Key).Folder, "Larp", "bin");
        Directory.CreateDirectory(bin); File.WriteAllText(Path.Combine(bin, Larp.ExeName), "larp");
        var f = ExtraMods.FoldersOf(Larp.Key, game)!;
        string At(string p) => Path.Combine(f.Root, p);
        string[] Tree() => Directory.GetFiles(f.Root, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(f.Root, p).Replace('\\', '/'))
            .Where(p => p != ExtraMods.RecordFile).Order().ToArray();
        var all = ExtraMods.All.ToDictionary(m => m.Id);

        Put(f.Root, "bin/xinput1_4.dll", "de outro programa");
        var clean = Tree();
        var kz = Zip(Path.Combine(game, "k.zip"), ("bin/xinput1_4.dll", "kerosene"), ("mods/ViceHook.dll", "1"), ("mods/Kerosene.asi", "1"));
        var vz = Zip(Path.Combine(game, "v.zip"), ("VISE-x/xinput1_4.dll", "vise"), ("VISE-x/vise_core.dll", "1"), ("VISE-x/vise.ini", "[vise]"), ("VISE-x/plugins/vise-menu.asi", "1"));
        var fz = Zip(Path.Combine(game, "f.zip"), ("bin/plugins/FlyingCars.asi", "fly"), ("bin/plugins/FlyingCars/FlyingCars.ini", "a=1"), ("bin/scripts/FlyingCars.luau", "lua"));

        ExtraMods.Install(all["kerosene"], Larp.Key, f, kz, "v1");
        var withKerosene = Tree();

        // desligar: os arquivos saem de onde o larp carrega e o que havia antes volta
        ExtraMods.SetEnabled("kerosene", f, false);
        check(File.ReadAllText(At("bin/xinput1_4.dll")) == "de outro programa" && !File.Exists(At("mods/Kerosene.asi")) && !File.Exists(At("mods/ViceHook.dll")),
            "Desligado: nada do mod fica onde o port carrega, e o arquivo trocado volta");
        check(ExtraMods.Installed(f)["kerosene"].Off && ExtraMods.EnabledIds(f).Count == 0 && ExtraMods.Active(Larp.Key, game).Count == 0, "Continua instalado, mas não conta como ligado");
        check(Tree().Count(p => p.StartsWith(ExtraMods.OffDir + "/")) == 3, "Os três arquivos ficam guardados na pasta dos desligados");
        ExtraMods.SetEnabled("kerosene", f, false);
        check(File.ReadAllText(At("bin/xinput1_4.dll")) == "de outro programa", "Desligar duas vezes não estraga o arquivo que voltou");

        // desligado não atrapalha o que não funciona junto com ele
        ExtraMods.Install(all["vise"], Larp.Key, f, vz, "v1");
        check(File.ReadAllText(At("bin/xinput1_4.dll")) == "vise" && ExtraMods.EnabledIds(f).Single() == "vise", "Com o Kerosene desligado, o VISE instala");
        check(Throws(() => ExtraMods.SetEnabled("kerosene", f, true)) && ExtraMods.Installed(f)["kerosene"].Off && File.ReadAllText(At("bin/xinput1_4.dll")) == "vise",
            "Ligar o Kerosene com o VISE ligado é recusado, e nada muda");

        // um plugin do VISE: desligar o VISE desliga o plugin junto; ligar o plugin liga o VISE
        ExtraMods.Install(all["flying-cars"], Larp.Key, f, fz, "v1");
        Put(f.Root, "bin/plugins/FlyingCars/FlyingCars.ini", "a=2 (mexido)");
        ExtraMods.SetEnabled("vise", f, false);
        check(ExtraMods.EnabledIds(f).Count == 0 && !File.Exists(At("bin/plugins/FlyingCars.asi")) && !File.Exists(At("bin/vise_core.dll")), "Desligar o VISE desliga o plugin dele");
        check(File.ReadAllText(At("bin/xinput1_4.dll")) == "de outro programa", "Sem nenhum ligado, o xinput original está no lugar");
        check(File.ReadAllText(At("bin/plugins/FlyingCars/FlyingCars.ini")) == "a=2 (mexido)" && File.Exists(At("bin/vise.ini")), "As configurações ficam onde estão");

        // perfis: troca entre dois conjuntos que não funcionam juntos
        check(ExtraMods.ApplySet(f, ["kerosene"]).SequenceEqual(["kerosene"]) && File.ReadAllText(At("bin/xinput1_4.dll")) == "kerosene" && File.Exists(At("mods/Kerosene.asi")),
            "Perfil só com o Kerosene");
        var set = ExtraMods.ApplySet(f, ["flying-cars", "sumiu"]).Order().ToArray();
        check(set.SequenceEqual(new[] { "flying-cars", "vise" }) && File.ReadAllText(At("bin/xinput1_4.dll")) == "vise" && File.ReadAllText(At("bin/plugins/FlyingCars.asi")) == "fly"
            && !File.Exists(At("mods/Kerosene.asi")), "Perfil com o plugin: sai o Kerosene, entra o VISE de que ele precisa; o que não está instalado é ignorado");
        check(File.ReadAllText(At("bin/plugins/FlyingCars/FlyingCars.ini")) == "a=2 (mexido)", "A configuração mexida continua a da pessoa");
        check(ExtraMods.ApplySet(f, []).Count == 0 && File.ReadAllText(At("bin/xinput1_4.dll")) == "de outro programa", "SEM MODS");

        // atualizar um desligado: fica ligado, sem sobra na pasta dos desligados
        ExtraMods.Install(all["kerosene"], Larp.Key, f, kz, "v2");
        check(!ExtraMods.Installed(f)["kerosene"].Off && File.ReadAllText(At("bin/xinput1_4.dll")) == "kerosene" && !Tree().Any(p => p.Contains("/kerosene/")), "Instalar de novo liga");
        ExtraMods.SetEnabled("kerosene", f, false);

        // remover com tudo desligado: a pasta volta ao que era (menos as configurações que os mods deixam)
        ExtraMods.Remove(all["flying-cars"], f);
        ExtraMods.Remove(all["vise"], f);
        ExtraMods.Remove(all["kerosene"], f);
        var left = Tree().Except(clean).ToArray();
        check(left.All(p => p.EndsWith(".ini")) && !Directory.Exists(At(ExtraMods.OffDir + "/kerosene")) && File.ReadAllText(At("bin/xinput1_4.dll")) == "de outro programa",
            "Remover um mod desligado não apaga o arquivo que voltou: " + string.Join(", ", left));

        // ligar de volta devolve exatamente o que estava
        ExtraMods.Install(all["kerosene"], Larp.Key, f, kz, "v1");
        ExtraMods.SetEnabled("kerosene", f, false);
        ExtraMods.SetEnabled("kerosene", f, true);
        check(Tree().Except(left).SequenceEqual(withKerosene) && File.ReadAllText(At("bin/xinput1_4.dll")) == "kerosene" && ExtraMods.Active(Larp.Key, game).Single().Id == "kerosene",
            "Desligar e ligar deixa igual a recém-instalado: " + string.Join(", ", Tree()));
        ExtraMods.Remove(all["kerosene"], f);
        check(File.ReadAllText(At("bin/xinput1_4.dll")) == "de outro programa", "E o REMOVER continua devolvendo o original");
    }
}
