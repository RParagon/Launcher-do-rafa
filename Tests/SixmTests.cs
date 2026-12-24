using System.IO.Compression;
using LauncherDoRafa;

/// <summary>
/// SERVIDORES (o sixm de traidy2222): a leitura da lista pública, o comando de entrar que vai para o jogo, os filtros, a
/// receita do mod (só nos ports do larp, as duas DLLs do zip do autor) e o LARP_CONTROL no JOGAR com o sixm ligado.
/// </summary>
static class SixmTests
{
    const string Fp1 = "87cf312a68986f640e94ab7e7492be70cbb672bd84565e1627abd5ab4dc2735d";
    const string Fp2 = "9e0596d9620b66c74938b89d1e691c030f942bddcabbc1424472df02a6e49ca4";

    public static void Run(string root, Action<bool, string> check)
    {
        Directory.CreateDirectory(root);

        // ---- a lista (o formato do GET /api/servers deles, 13/12/2026)
        var json = $$"""
            {"servers":[
              {"name":"Pequeno","description":"","tags":["story"],"address":null,"port":30120,"players":["a"],"max_players":8,"fingerprint":"{{Fp2}}","version":11,"join":"162.35.35.85:30120","key":"k","seen":1,"since":1},
              {"name":"Oficial\nEU","description":"Hosted\u0007 by the team.","tags":["eu","freeroam","official"],"address":null,"port":30120,"players":["a","b","c"],"max_players":64,"fingerprint":"{{Fp1.ToUpperInvariant()}}","version":11,"join":"88.99.60.186:30120"},
              {"name":"Pelo túnel","tags":["roleplay"],"address":"mcgraw-snacks.tun.ply.gg","port":50538,"players":[],"max_players":0,"fingerprint":"{{Fp1}}","version":11},
              {"name":"Sem certificado","players":[],"fingerprint":"abc","join":"1.2.3.4:30120"},
              {"name":"Endereço ruim","players":[],"fingerprint":"{{Fp1}}","join":"1.2.3.4:30120\nmod x"},
              {"name":"Porta ruim","players":[],"fingerprint":"{{Fp1}}","join":"1.2.3.4:99999"},
              {"name":"Protocolo novo","tags":["rp"],"players":["a","b"],"max_players":2,"fingerprint":"{{Fp2}}","version":12,"join":"[2001:db8::1]:30120"},
              "lixo"
            ],"store":"upstash"}
            """;
        var list = Sixm.Parse(json);
        check(list.Count == 4, $"sixm: invalid servers are dropped (got {list.Count})");
        check(list[0].Name == "Oficial EU" && list[0].Players.Length == 3, "sixm: most players first, and no line breaks in a name");
        check(list[0].Description == "Hosted  by the team.", "sixm: control characters become spaces");
        check(list[0].Fingerprint == Fp1, "sixm: fingerprint lowercased");
        check(list[0].Official && !list[0].Story && !list[0].Rp, "sixm: official tag");
        var tunnel = list.Single(s => s.Name == "Pelo túnel");
        check(tunnel.Join == "mcgraw-snacks.tun.ply.gg:50538" && tunnel.Rp, "sixm: address and port make the join address when join is missing; roleplay counts as RP");
        var newer = list.Single(s => s.Name == "Protocolo novo");
        check(newer.Full && !Sixm.SameProtocol(newer) && Sixm.SameProtocol(list[0]), "sixm: full servers and other protocols are marked");
        check(Sixm.Parse("{}").Count == 0 && Sixm.Parse("""{"servers":3}""").Count == 0, "sixm: an empty or odd answer is an empty list");

        // ---- endereços e certificados (as regras do links.rs deles)
        check(Sixm.ValidAddress("88.99.60.186:30120") && Sixm.ValidAddress("host-1.example.com:1") && Sixm.ValidAddress("[::1]:30120"), "sixm: good addresses");
        check(!Sixm.ValidAddress("") && !Sixm.ValidAddress("1.2.3.4") && !Sixm.ValidAddress("1.2.3.4:0") && !Sixm.ValidAddress("1.2.3.4:65536")
              && !Sixm.ValidAddress("a b:1") && !Sixm.ValidAddress("x;y:1") && !Sixm.ValidAddress(":30120"), "sixm: bad addresses");
        check(Sixm.ValidFingerprint(Fp1) && !Sixm.ValidFingerprint(Fp1[..63]) && !Sixm.ValidFingerprint(Fp1[..63] + "g"), "sixm: fingerprint is 64 hex digits");

        // ---- o comando de entrar
        check(Sixm.JoinLine(list[0], 42) == $"ldr42 mod sixm join 88.99.60.186:30120 {Fp1}", "sixm: the join line has the links.rs format");
        var threw = false;
        try { Sixm.JoinLine(list[0] with { Join = "1.2.3.4:1\nmod sixm quit" }, 1); } catch (ArgumentException) { threw = true; }
        check(threw, "sixm: a join line never carries a second command");
        var control = Path.Combine(root, "control", "sixm-control.txt");
        Sixm.ResetControl(control);
        check(File.Exists(control) && File.ReadAllText(control) == "", "sixm: the control file starts empty");
        Sixm.RequestJoin(list[0], control);
        Sixm.RequestJoin(tunnel, control);
        var lines = File.ReadAllLines(control);
        check(lines.Length == 2 && lines[0].EndsWith($"mod sixm join 88.99.60.186:30120 {Fp1}") && lines[1].Contains("mcgraw-snacks.tun.ply.gg:50538")
              && lines.All(l => l.StartsWith("ldr") && l.Split(' ').Length == 6), "sixm: each join is one appended line");
        Sixm.ResetControl(control);
        check(File.ReadAllText(control) == "", "sixm: a new game empties the control file");

        // ---- filtros
        check(Sixm.Filter(list, "todos", "").Count() == 4, "sixm: all");
        check(Sixm.Filter(list, "rp", "").Select(s => s.Name).OrderBy(n => n).SequenceEqual(new[] { "Pelo túnel", "Protocolo novo" }), "sixm: RP");
        check(Sixm.Filter(list, "historia", "").Single().Name == "Pequeno", "sixm: story");
        check(Sixm.Filter(list, "livre", "").Count() == 3, "sixm: free roam");
        check(Sixm.Filter(list, "todos", "EU").Single().Name == "Oficial EU" && Sixm.Filter(list, "todos", "team").Count() == 1, "sixm: search by name, description and tags");

        // ---- a versão no site do autor (saiu do GitHub em 22/12): o zip do jogador e o SHA-256 dele
        const string sums = "a648e2216b6c6845b31bc6f3124a6006666b1a336d677bf55a2a43853b7d88ee  SixM-Windows-Launcher.zip\r\n"
            + "a69724fac250c3a6831d8137439a1fedaac550fd9a140bc5de4de3a814f8cdc6  sixm-mod-p11.zip\r\n"
            + "a52d0c2548a710db08df41ecb19d56eaddffc3caacd3fb144d6cd8849826b697  sixm-server-p11.zip\n";
        check(Sixm.ParseSums(sums, "{\"build\":199}") is { Tag: "p11.199-a69724fa" } rel && rel.Asset.Url == "https://fastermp.app/downloads/sixm-mod-p11.zip"
              && rel.Asset.Sha256 == "a69724fac250c3a6831d8137439a1fedaac550fd9a140bc5de4de3a814f8cdc6", "sixm: the player zip from the author's site, with its SHA-256");
        check(Sixm.ParseSums(sums, "")?.Tag == "p11-a69724fa" && Sixm.ParseSums("<html>not found</html>", "") is null, "sixm: no build number, or no list");

        // ---- a receita: só nos ports do larp, as duas DLLs soltas na "mods"
        var mod = ExtraMods.All.Single(m => m.Id == Sixm.ModId);
        check(mod.Owner == "traidy2222" && mod.Repo == "sixm" && mod.Darner is null, "sixm: the author's repository, larp recipe only");
        check(mod.On(Larp.Key) && mod.On(Larp.AlphaKey) && mod.On(Larp.ClancyKey), "sixm: on larp ports");
        check(Sixm.Runs(Larp.Key) && Sixm.Runs(Larp.AlphaKey) && Sixm.Runs(Larp.ClancyKey) && Sixm.Runs(Larp.VodkaKey), "sixm: runs on larp ports");
        check(!Sixm.Runs(Darner.Key) && !Sixm.Runs(Donnie.Key) && !Sixm.Runs("sixmoon") && !Sixm.Runs("revictory") && !Sixm.Runs("nvidia") && !Sixm.Runs(LarpXmem.Key),
              "sixm: not on VIctory-like ports, Donnie, sixmoon or ports without a loader");
        check(System.Text.RegularExpressions.Regex.IsMatch("sixm-mod-p11.zip", mod.Larp.Asset) && !System.Text.RegularExpressions.Regex.IsMatch("sixm-server-p11.zip", mod.Larp.Asset),
              "sixm: the player zip, not the server zip");

        var game = Path.Combine(root, "game");
        var bin = Path.Combine(game, "donnie-alpha", "bin");
        Directory.CreateDirectory(bin);
        var exe = Path.Combine(bin, "donnie-alpha.exe");
        File.WriteAllText(exe, "x");
        var f = ExtraMods.FoldersOf(Larp.AlphaKey, game)!;
        var zip = Path.Combine(root, "sixm-mod-p11.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (var name in new[] { "sixm.dll", "sixm_host.dll" })
                using (var w = new StreamWriter(z.CreateEntry(name).Open())) w.Write(name);
        }
        var lp = Larp.Of(Larp.AlphaKey);
        var none = new Dictionary<string, string>();
        check(!lp.PlayInfo(exe, game, none).Environment.ContainsKey("LARP_CONTROL"), "sixm: no LARP_CONTROL without the mod");
        ExtraMods.Install(mod, Larp.AlphaKey, f, zip, "p11.189");
        check(File.Exists(Path.Combine(f.Mods, "sixm.dll")) && File.Exists(Path.Combine(f.Mods, "sixm_host.dll")) && ExtraMods.Complete(mod, Larp.AlphaKey, f),
              "sixm: both DLLs loose in the mods folder");
        check(ExtraMods.IsOn(Larp.AlphaKey, game, Sixm.ModId), "sixm: installed and on");
        var psi = lp.PlayInfo(exe, game, none);
        check(psi.Environment.TryGetValue("LARP_CONTROL", out var ctl) && ctl == Sixm.ControlFile, "sixm: JOGAR passes LARP_CONTROL with the mod on");
        ExtraMods.SetEnabled(Sixm.ModId, f, false);
        check(!ExtraMods.IsOn(Larp.AlphaKey, game, Sixm.ModId) && !lp.PlayInfo(exe, game, none).Environment.ContainsKey("LARP_CONTROL"), "sixm: off, no LARP_CONTROL");
        ExtraMods.SetEnabled(Sixm.ModId, f, true);
        ExtraMods.Remove(mod, f);
        check(!File.Exists(Path.Combine(f.Mods, "sixm.dll")) && !File.Exists(Path.Combine(f.Mods, "sixm_host.dll")), "sixm: removing takes both DLLs out");

        // ---- o servidor em que o sixm entrou (last-server.txt: "host:porta [certificado]"), para o painel
        check(Sixm.ParseLastServer($"88.99.60.186:30120 {Fp1.ToUpperInvariant()}\n", null) == Fp1, "sixm last: the pin that came with it");
        check(Sixm.ParseLastServer("162.35.35.85:30120", list) == Fp2, "sixm last: only the address, found in the list");
        check(Sixm.ParseLastServer("9.9.9.9:30120", list) is null && Sixm.ParseLastServer("", list) is null
              && Sixm.ParseLastServer("1.2.3.4:30120 abc", null) is null, "sixm last: unknown address or bad pin, none");
        var home = Path.Combine(root, "last-home");
        var last = Path.Combine(home, "mods-data", "sixm", "last-server.txt");
        check(Sixm.LastServerFiles(home).Contains(last), "sixm last: the port's folder is looked at");

        // o modo em que o jogo abre (report #168): sem escolha, "story"; a escolha da pessoa fica
        var local = Path.Combine(root, "sixm-local");
        var mode = Path.Combine(local, "larp", "mods-data", "sixm", Sixm.StartModeFile);
        check(Sixm.StartInStoryUnlessChosen(null, local) == 1 && File.ReadAllText(mode) == "story", "sixm start mode: story when nothing was chosen");
        File.WriteAllText(mode, "free\n");
        check(Sixm.StartInStoryUnlessChosen(null, local) == 0 && File.ReadAllText(mode) == "free\n", "sixm start mode: the player's choice stays");
        File.WriteAllText(mode, "lixo");
        check(Sixm.StartInStoryUnlessChosen(null, local) == 1 && File.ReadAllText(mode) == "story", "sixm start mode: a file sixm can't read becomes story");
        Directory.CreateDirectory(Path.GetDirectoryName(last)!);
        File.WriteAllText(last, $"88.99.60.186:30120 {Fp1}");
        File.SetLastWriteTime(last, DateTime.Now.AddMinutes(-10));
        check(Sixm.JoinedSince(DateTime.Now.AddMinutes(-5), home, list) is null, "sixm last: joined before this game, not counted");
        File.SetLastWriteTime(last, DateTime.Now);
        check(Sixm.JoinedSince(DateTime.Now.AddMinutes(-5), home, list) == Fp1, "sixm last: joined with this game open, counted");
    }
}
