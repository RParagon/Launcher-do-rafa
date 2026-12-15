using LauncherDoRafa;

/// <summary>As abas por categoria, os detalhes e as teclas dos mods da página MODS, e a lista de mods do PortWatch.</summary>
static class ModsCatalogTests
{
    public static void Run(Action<bool, string> check)
    {
        var keys = ExtraMods.Categories.Select(c => c.Key).ToHashSet();
        foreach (var mod in ExtraMods.All)
        {
            var cats = ExtraMods.CategoriesOf(mod.Id);
            check(cats.Length > 0 && cats.All(keys.Contains), $"mods: {mod.Id} has a known category");
            check(ExtraMods.About(mod.Id).Length > 40, $"mods: {mod.Id} has the full text for the details");
            foreach (var port in ExtraMods.Ports.Where(mod.On))
                check(ExtraMods.KeysOf(mod.Id, port).All(r => r.Label.Length > 0 && (r.Keys.Length > 0 || r.Hint.Length > 0)), $"mods: {mod.Id} keys on {port} say something");
        }
        check(ExtraMods.CategoriesOf("menyoo").SequenceEqual(["menus", "multiplayer"]), "mods: a menu with co-op is on both tabs");
        check(ExtraMods.CategoriesOf("import:meu-mod").SequenceEqual(["outros"]), "mods: an imported mod goes to Others");
        check(ExtraMods.KeysOf("kerosene", Larp.Key)[0].Keys.SequenceEqual(["F5"]) && ExtraMods.KeysOf("kerosene", Darner.Key)[0].Keys.SequenceEqual(["F6"]),
            "mods: Kerosene's key follows the recipe (F5 on larp, F6 on Darner)");

        var clashes = ExtraMods.KeyClashes([
            ("VODKA", ExtraMods.PortHotkeys(Larp.VodkaKey)),
            ("HVT", ExtraMods.KeysOf("hvt-contracts", Larp.VodkaKey)),
            ("VISE", ExtraMods.KeysOf("vise", Larp.VodkaKey)),
        ]);
        check(clashes.ContainsKey("F10") && clashes["F10"].SequenceEqual(["VODKA", "HVT"]) && !clashes.ContainsKey("F4"), "mods: the same key on the port and a mod is flagged, a lone key is not");

        var json = """
        {"mods":[{"id":"kerosene","repo":"ACDevkit/Kerosene","category":"menus","likes":41,
          "works":[{"build":"cnf","name":"cnf","yes":17,"n":18},{"build":"vodka","name":"vodka","yes":13,"n":13}],
          "gh":{"stars":639,"image":"https://raw.githubusercontent.com/ACDevkit/Kerosene/main/a.png","lead":"menu"}},
          {"id":"x","repo":"a/b","gh":{"image":"http://evil.example/x.png"}},{"repo":"sem/id"}]}
        """;
        var map = PortWatchMods.Parse(json);
        check(map is { Count: 2 } && map["acdevkit/kerosene"] is { Likes: 41, Stars: 639, Works.Count: 2 } k && k.Image is not null
              && k.Url == "https://portwatch-vi.xyz/mods/#kerosene", "portwatch mods: reads likes, stars, image and votes (repo key ignores case)");
        check(map!["a/b"].Image is null, "portwatch mods: an image outside GitHub over https is dropped");
        check(PortWatchMods.For(map["ACDevkit/Kerosene"], Larp.VodkaKey, "nvidia") is { Yes: 13, Of: 13 }
              && PortWatchMods.For(map["ACDevkit/Kerosene"], Larp.AmdKey, "amd") is { Yes: 17 }, "portwatch mods: the vote of the port in the launcher");
        check(PortWatchMods.Parse("{}") is null && PortWatchMods.Parse("nada") is null, "portwatch mods: not the format, nothing");
    }
}
