using System.Text;
using LauncherDoRafa;

/// <summary>
/// Saves entre ports (relato #127, Sherex AMD: "escolho um save, ele vem, mas quando jogo não aparece nada"): depois de
/// trazer, restaurar ou importar, cada save fica no formato exato que o XGameSave dos ports lê. Os nomes de pasta
/// esperados vêm do próprio Rust (saves.rs do Sherex AMD: folder_names_match_the_ports) e de uma conta à parte em Python.
/// </summary>
static class SaveLayoutTests
{
    const string User = "0009000000000001";
    const string Scid = "00000000-0000-0000-0000-00007952987a";
    const string Player = "Player~333dc56ddffd8ea0";
    const string Sarc1 = "SARC0001~f3a9b5e1a0576e49";
    const string Sarc15 = "SARC0015~f3ad35e1a05a7da0";
    const string Settings = "SettingsProfileSettings~0b4e25fca06268d0";

    /// <summary>O manifest escrito à mão (u32 LE + UTF-8), sem usar o código que está sendo testado.</summary>
    static byte[] Manifest(params string[] names)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        foreach (var n in names) { var b = Encoding.UTF8.GetBytes(n); w.Write((uint)b.Length); w.Write(b); }
        w.Flush();
        return ms.ToArray();
    }

    static DateTime At(int minutes) => new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(minutes);

    /// <summary>Uma versão de um save: blobs "0", "1"... e o manifest.</summary>
    static void Version(string dir, int n, string name, DateTime when, params (string Blob, string Data)[] blobs)
    {
        var v = Path.Combine(dir, "v" + n);
        Directory.CreateDirectory(v);
        for (var i = 0; i < blobs.Length; i++) { var f = Path.Combine(v, i.ToString()); File.WriteAllText(f, blobs[i].Data); File.SetLastWriteTimeUtc(f, when); }
        var m = Path.Combine(v, "manifest");
        File.WriteAllBytes(m, Manifest([name, "", .. blobs.Select(b => b.Blob)]));
        File.SetLastWriteTimeUtc(m, when);
    }

    static Dictionary<string, string> Snapshot(string dir) => !Directory.Exists(dir) ? [] :
        Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(dir, f).Replace('\\', '/'), f => Convert.ToHexString(File.ReadAllBytes(f)));

    static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) => a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

    static string Read(string saves, string folder, string file, string config = Scid) =>
        File.ReadAllText(Path.Combine(saves, User, config, folder, "v1", file));

    public static void Run(string root, Action<bool, string> check)
    {
        // ---- os nomes, iguais aos do port
        check(SaveLayout.ContainerFolder("Player") == Player && SaveLayout.ContainerFolder("SARC0015") == Sarc15
              && SaveLayout.ContainerFolder("SettingsProfileSettings") == Settings && SaveLayout.ContainerFolder("SARC0001") == Sarc1,
            "save layout: pasta = nome~fnv1a64, os mesmos valores do teste do Rust");
        check(SaveLayout.ContainerFolder("Slot 1/Ação.dat") == "Slot%201%2FA%C3%A7%C3%A3o%2Edat~03963f6c5bb721c4", "save layout: caracteres especiais viram %XX (bytes UTF-8, maiúsculas)");
        check(SaveLayout.ContainerFolder(new string('x', 120)) == new string('x', 100) + "~9dc30f7223c50905", "save layout: nome longo cortado em 100, hash do nome inteiro");
        check(SaveLayout.FileName(Scid) == Scid && SaveLayout.DefaultConfig == Scid, "save layout: a configuração de sempre é o SCID em minúsculas");
        check(SaveLayout.Decode("Slot%201%2FA%C3%A7%C3%A3o%2Edat") == "Slot 1/Ação.dat" && SaveLayout.Decode(".display") is null && SaveLayout.Decode("a%2") is null,
            "save layout: decode volta o nome; .display e % quebrado não são blob");
        check(SaveLayout.VersionNumber("v12") == 12 && SaveLayout.VersionNumber("v01") is null && SaveLayout.VersionNumber("v0") is null
              && SaveLayout.VersionNumber("v1.new") is null && SaveLayout.VersionNumber("v") is null, "save layout: só v<N> sem zero na frente é versão");
        check(SaveLayout.ParseManifest(Manifest("SARC0001", "Slot", "data")) is ["SARC0001", "Slot", "data"]
              && SaveLayout.Manifest("SARC0001", "Slot", ["data"]).AsSpan().SequenceEqual(Manifest("SARC0001", "Slot", "data")), "save layout: manifest igual ao do port");

        // ---- uma pasta com tudo o que o port não enxerga
        var saves = Path.Combine(root, "a", "7952987A", "saves");
        // formato antigo (um arquivo por blob + .display), na pasta certa
        var flat = Path.Combine(saves, User, Scid, "Player");
        Directory.CreateDirectory(flat);
        File.WriteAllText(Path.Combine(flat, "profile"), "perfil");
        File.WriteAllText(Path.Combine(flat, "extra%20blob"), "x");
        File.WriteAllText(Path.Combine(flat, ".display"), "Jogador");
        File.SetLastWriteTimeUtc(Path.Combine(flat, "profile"), At(1));
        File.SetLastWriteTimeUtc(Path.Combine(flat, "extra%20blob"), At(1));
        // outro usuário, e uma pasta com nome que não bate com o manifest
        Version(Path.Combine(saves, "0009000000000002", Scid, "slot-um"), 1, "SARC0001", At(2), ("data", "historia 1"));
        // outra configuração; v1, v3 completas, v2 também: vale a v3; v5 rasgada (sem blob): vale a v3
        var upper = Path.Combine(saves, User, "outra-configuracao", Sarc15);
        Version(upper, 1, "SARC0015", At(3), ("data", "v1"));
        Version(upper, 2, "SARC0015", At(4), ("data", "v2"));
        Version(upper, 3, "SARC0015", At(5), ("data", "v3"), ("meta", "m3"));
        Version(upper, 5, "SARC0015", At(9), ("data", "v5"), ("meta", "m5"));
        File.Delete(Path.Combine(upper, "v5", "1"));
        Directory.CreateDirectory(Path.Combine(upper, "v6.new")); // sobra de uma gravação interrompida
        // o mesmo nome em dois lugares: vale o mais novo
        Version(Path.Combine(saves, User, "default", Settings), 1, "SettingsProfileSettings", At(1), ("cfg", "velho"));
        Version(Path.Combine(saves, User, Scid, Settings), 4, "SettingsProfileSettings", At(7), ("cfg", "novo"));
        // um save todo rasgado: nenhuma versão completa, e não vira um save "v1" do formato antigo
        Version(Path.Combine(saves, User, Scid, "SARC0009~0000000000000000"), 1, "SARC0009", At(1), ("data", "x"));
        File.Delete(Path.Combine(saves, User, Scid, "SARC0009~0000000000000000", "v1", "0"));
        // XGameSaveFiles: fica como está
        Directory.CreateDirectory(Path.Combine(saves, "files", User, Scid));
        File.WriteAllText(Path.Combine(saves, "files", User, Scid, "foto"), "arquivo do jogo");

        var found = SaveLayout.Containers(saves);
        check(found.Select(c => c.Name).SequenceEqual(["Player", "SARC0001", "SARC0015", "SettingsProfileSettings"]),
            "save layout: acha os saves em qualquer usuário/configuração/formato, um de cada nome: " + string.Join(",", found.Select(c => c.Name)));
        check(SaveLayout.ReadableByPort(saves).Count(r => r.Config == Scid) == 1, "save layout: antes, o port só enxergava 1 deles (o perfil de configurações)");

        var result = SaveLayout.Normalize(saves);
        check(result is { Changed: true, Containers: 4, Story: 2, Config: Scid }, $"save layout: arrumou e agora o port lê 4, 2 da história ({result})");
        check(Read(saves, Player, "0") == "x" && Read(saves, Player, "1") == "perfil"
              && SaveLayout.ParseManifest(File.ReadAllBytes(Path.Combine(saves, User, Scid, Player, "v1", "manifest"))) is ["Player", "Jogador", "extra blob", "profile"],
            "save layout: formato antigo vira v1, com o nome de exibição e os blobs");
        check(Read(saves, Sarc1, "0") == "historia 1", "save layout: o de outro usuário, em pasta de nome errado, vai para a pasta certa");
        check(Read(saves, Sarc15, "0") == "v3" && Read(saves, Sarc15, "1") == "m3", "save layout: a versão completa mais alta vale (a rasgada não)");
        check(Read(saves, Settings, "0") == "novo", "save layout: o mesmo nome em dois lugares: o mais novo");
        check(!Directory.Exists(Path.Combine(saves, User, "default")) && !Directory.Exists(Path.Combine(saves, "0009000000000002"))
              && Directory.GetDirectories(Path.Combine(saves, User)).Select(Path.GetFileName).SequenceEqual([Scid]),
            "save layout: uma configuração só, a de sempre (minúsculas)");
        check(File.ReadAllText(Path.Combine(saves, "files", User, Scid, "foto")) == "arquivo do jogo", "save layout: saves\\files fica");
        check(File.GetLastWriteTimeUtc(Path.Combine(saves, User, Scid, Sarc15, "v1", "0")) == At(5), "save layout: a data do save continua a dele");
        check(!Directory.Exists(saves + ".ldr-novo") && !Directory.Exists(saves + ".ldr-antigo"), "save layout: não sobra pasta temporária");

        // segunda vez: nada muda
        var before = Snapshot(saves);
        var again = SaveLayout.Normalize(saves);
        check(again is { Changed: false, Containers: 4, Story: 2 } && Same(before, Snapshot(saves)), "save layout: rodar de novo não mexe em nada");

        // a configuração com outra caixa de letra (no Linux/Proton é outra pasta para o port): vai para a de sempre
        var caseTree = Path.Combine(root, "caixa", "saves");
        Version(Path.Combine(caseTree, User, Scid.ToUpperInvariant(), Sarc15), 2, "SARC0015", At(1), ("data", "caixa"));
        var cased = SaveLayout.Normalize(caseTree);
        check(cased is { Changed: true, Story: 1 } && Directory.GetDirectories(Path.Combine(caseTree, User)).Select(Path.GetFileName).SequenceEqual([Scid])
              && Read(caseTree, Sarc15, "0") == "caixa", "save layout: SCID em maiúsculas vira o de sempre, em minúsculas");

        // falhou no meio: nada é apagado
        var broken = Path.Combine(root, "b", "saves");
        Version(Path.Combine(broken, User, "outra", Sarc1), 2, "SARC0001", At(1), ("data", "nao perca"));
        var b0 = Snapshot(broken);
        File.WriteAllText(broken + ".ldr-novo", "um arquivo no caminho da pasta nova");
        var threw = false;
        try { SaveLayout.Normalize(broken); } catch (IOException) { threw = true; }
        check(threw && Same(b0, Snapshot(broken)), "save layout: se não dá para montar a pasta nova, a velha fica igual");
        File.Delete(broken + ".ldr-novo");

        // a troca parou no meio (sem a pasta saves, só a velha ao lado): a velha volta e é arrumada
        var torn = Path.Combine(root, "d", "saves");
        Version(Path.Combine(torn + ".ldr-antigo", "0009000000000002", Scid, Sarc1), 1, "SARC0001", At(1), ("data", "salvo"));
        check(SaveLayout.Normalize(torn) is { Changed: true, Story: 1 } && Read(torn, Sarc1, "0") == "salvo" && !Directory.Exists(torn + ".ldr-antigo"),
            "save layout: uma troca interrompida não perde a pasta velha");

        // a configuração que o port já usa (outra caixa de letra, por exemplo) é mantida
        check(SaveLayout.ConfigFolderOf(saves) == Scid && SaveLayout.ConfigFolderOf(broken) == "outra" && SaveLayout.ConfigFolderOf(Path.Combine(root, "nada")) is null, "save layout: acha a configuração que o port já usa");
        var keep = SaveLayout.Normalize(broken, "00000000-0000-0000-0000-00007952987A");
        check(keep.Story == 1 && Read(broken, Sarc1, "0", "00000000-0000-0000-0000-00007952987A") == "nao perca", "save layout: usa a configuração que o port já tinha");

        // só lixo: não é save, e não é apagado
        var junk = Path.Combine(root, "c", "saves");
        Directory.CreateDirectory(junk);
        File.WriteAllText(Path.Combine(junk, "slot.dat"), "?");
        check(SaveLayout.Normalize(junk) is { Changed: false, Containers: 0 } && File.Exists(Path.Combine(junk, "slot.dat")) && SaveLayout.LastSaved(junk) is null,
            "save layout: pasta sem save de verdade fica como está e não conta como save");

        check(SaveLayout.PolicyFor(Larp.SherexKey) == SaveLayout.Policy.Always && SaveLayout.PolicyFor(Larp.VodkaKey) == SaveLayout.Policy.Always
              && SaveLayout.PolicyFor(Donnie.Key) == SaveLayout.Policy.Always && SaveLayout.PolicyFor(MiniVi.Key) == SaveLayout.Policy.Always
              && SaveLayout.PolicyFor(Darner.Key) == SaveLayout.Policy.IfAlreadyUsed, "save layout: quais ports têm o formato conferido");

        // no JOGAR (Discord, 15/12, Port Gellhorn: o save aparecia em SAVES e não no "Carregar jogo"): um save copiado à mão
        // fora do formato é arrumado na pasta que o jogo lê; só nos ports conferidos, e sem save nada muda
        var hand = Path.Combine(root, "jogar");
        Version(Path.Combine(hand, "saves", "0009000000000002", "copiado", "SARC0001"), 1, "SARC0001", At(1), ("data", "a mao"));
        check(SaveLayout.ReadableByPort(Path.Combine(hand, "saves")).Count == 0, "no JOGAR: antes, o port não lia o save copiado à mão");
        check(SaveLayout.FixForPlay(Darner.Key, hand) is null && SaveLayout.ReadableByPort(Path.Combine(hand, "saves")).Count == 0, "no JOGAR: port sem o formato conferido: não mexe");
        check(SaveLayout.FixForPlay(Larp.GellhornKey, hand) is { Changed: true, Story: 1 } && Read(Path.Combine(hand, "saves"), Sarc1, "0") == "a mao",
              "no JOGAR: o save copiado à mão vai para o formato que o port lê");
        check(SaveLayout.FixForPlay(Larp.GellhornKey, hand) is { Changed: false } && SaveLayout.FixForPlay(Larp.GellhornKey, Path.Combine(root, "nada")) is null
              && SaveLayout.FixForPlay(Larp.GellhornKey, null) is null, "no JOGAR: já no formato, ou sem pasta: nada muda");

        BringBetweenPorts(Path.Combine(root, "trazer"), check);
        StrayFolders(Path.Combine(root, "perdidos"), check);
        DeepZips(Path.Combine(root, "zips"), check);
    }

    /// <summary>
    /// Discord, 16/12 (Sherex AMD): "fiz o backup pelo programinha tudo certinho, mas o save não abre". O save foi para
    /// uma pasta que o jogo não lê (data\7952987A com o jogo lendo data\00000000): no JOGAR ele vem para a do jogo.
    /// </summary>
    static void StrayFolders(string root, Action<bool, string> check)
    {
        var data = Path.Combine(root, "sherex-amd", "data");
        var game = Path.Combine(data, "00000000"); // o jogo sem MicrosoftGame.config
        var stray = Path.Combine(data, "7952987A"); // onde o programa de saves do Sherex grava sempre
        Version(Path.Combine(game, "saves", User, Scid, Settings), 1, "SettingsProfileSettings", At(1), ("cfg", "do jogo"));
        Version(Path.Combine(stray, "saves", User, Scid, Sarc15), 2, "SARC0015", At(30), ("data", "a historia da pessoa"));
        Version(Path.Combine(stray, "saves", User, Scid, Settings), 1, "SettingsProfileSettings", At(0), ("cfg", "velho"));
        var r = SaveLayout.FixForPlay(Larp.SherexKey, game, [stray, null, game]);
        var saves = Path.Combine(game, "saves");
        check(r is { Changed: true, Story: 1 } && r.From.Count == 1 && Read(saves, Sarc15, "0") == "a historia da pessoa",
            $"no JOGAR: o save posto em data\\7952987A vai para data\\00000000, a pasta que o jogo lê ({r})");
        check(Read(saves, Settings, "0") == "do jogo", "no JOGAR: de cada nome, o mais novo (as configurações do jogo ficaram)");
        check(File.Exists(Path.Combine(stray, "saves", User, Scid, Sarc15, "v2", "0")), "no JOGAR: a outra pasta fica como estava");
        check(SaveLayout.FixForPlay(Larp.SherexKey, game, [stray]) is { Changed: false, From.Count: 0 }, "no JOGAR: na segunda vez, nada muda");

        // a pessoa jogou depois: um save velho de outra pasta não volta por cima nem ressuscita
        Version(Path.Combine(saves, User, Scid, Sarc15), 2, "SARC0015", At(60), ("data", "jogou mais"));
        Directory.Delete(Path.Combine(saves, User, Scid, Sarc15, "v1"), recursive: true); // o port apaga a versão de antes
        Version(Path.Combine(stray, "saves", User, Scid, Sarc1), 1, "SARC0001", At(40), ("data", "velho"));
        check(SaveLayout.FixForPlay(Larp.SherexKey, game, [stray]) is { Changed: false } && File.ReadAllText(Path.Combine(saves, User, Scid, Sarc15, "v2", "0")) == "jogou mais"
              && !Directory.Exists(Path.Combine(saves, User, Scid, Sarc1)), "no JOGAR: pasta de fora mais velha que o último save do jogo: não entra");

        // o jogo ainda sem pasta de saves nenhuma (nunca abriu com este dump)
        var fresh = Path.Combine(root, "novo", "data", "00000000");
        check(SaveLayout.FixForPlay(Larp.SherexKey, fresh, [stray]) is { Changed: true } && Read(Path.Combine(fresh, "saves"), Sarc1, "0") == "velho",
            "no JOGAR: sem save nenhum na pasta do jogo, o de fora vem");
        check(SaveLayout.FixForPlay(Darner.Key, fresh, [stray]) is null, "no JOGAR: port sem o formato conferido: não mexe");

        // o "blobs" do Sherex 2.x: uma versão nova com a quantidade errada (manifest cortado) não vale; vale a anterior
        var torn = Path.Combine(root, "blobs", "saves");
        var dir = Path.Combine(torn, User, Scid, Sarc1);
        Version(dir, 1, "SARC0001", At(1), ("data", "inteiro"));
        Version(dir, 2, "SARC0001", At(2), ("data", "cortado"));
        File.WriteAllBytes(Path.Combine(dir, "v2", "blobs"), BitConverter.GetBytes(2u));
        File.WriteAllBytes(Path.Combine(dir, "v1", "blobs"), BitConverter.GetBytes(1u));
        check(SaveLayout.Containers(torn) is [{ Version: 1 }], "save layout: \"blobs\" que não bate com o manifest: vale a versão anterior, como no port");
    }

    static string Zip(string path, params (string Name, string Data)[] files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
            foreach (var (name, data) in files)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(data);
            }
        return path;
    }

    static string ManifestText(params string[] names) => Encoding.Latin1.GetString(Manifest(names));

    /// <summary>Um zip de save que não tem saves/ na raiz: antes, ia inteiro para a pasta e o jogo nunca via.</summary>
    static void DeepZips(string root, Action<bool, string> check)
    {
        var backups = Path.Combine(root, "backups");
        var m = ManifestText("SARC0001", "", "data");
        var cases = new (string Label, (string, string)[] Files)[]
        {
            ("7952987A/saves (programa do Sherex)", [($"7952987A/saves/{User}/{Scid}/{Sarc1}/v1/0", "fundo"), ($"7952987A/saves/{User}/{Scid}/{Sarc1}/v1/manifest", m)]),
            ("data/7952987A + lixo fora", [($"data/7952987A/saves/{User}/{Scid}/{Sarc1}/v1/0", "fundo"), ($"data/7952987A/saves/{User}/{Scid}/{Sarc1}/v1/manifest", m),
                ("data/7952987A/storage/x", "st"), ("leia-me.txt", "oi"), ("cache/shader.bin", "?")]),
            ("Meu Save/saves (pasta a mais)", [($"Meu Save/saves/{User}/outra/{Sarc1}/v3/0", "fundo"), ($"Meu Save/saves/{User}/outra/{Sarc1}/v3/manifest", m)]),
            ("só o conteúdo de saves", [($"{User}/{Scid}/{Sarc1}/v1/0", "fundo"), ($"{User}/{Scid}/{Sarc1}/v1/manifest", m)]),
            ("formato antigo, sem saves", [("SARC0001/data", "fundo"), ("SARC0001/.display", "Slot")]),
            ("Saves/ com S maiúsculo e \\ nos nomes (zips do ViceLauncher)", [($"Saves\\{User}\\{Scid}\\{Sarc1}\\v1\\0", "fundo"), ($"Saves\\{User}\\{Scid}\\{Sarc1}\\v1\\manifest", m)]),
        };
        var i = 0;
        foreach (var (label, files) in cases)
        {
            var zip = Zip(Path.Combine(root, $"z{i}.zip"), files);
            var to = Path.Combine(root, "port" + i++, "data", "00000000");
            Directory.CreateDirectory(Path.Combine(to, "storage"));
            File.WriteAllText(Path.Combine(to, "storage", "meu"), "storage da pessoa");
            var (_, layout) = SaveBackups.RestoreTo(zip, to, backups, SaveLayout.Policy.Always);
            var saves = Path.Combine(to, "saves");
            check(layout is { Story: 1 } && Read(saves, Sarc1, "0") == "fundo", $"zip {label}: o jogo lê o save ({layout})");
            check(!File.Exists(Path.Combine(to, "leia-me.txt")) && !Directory.Exists(Path.Combine(to, "cache")) && !Directory.Exists(Path.Combine(to, "data")) && !Directory.Exists(Path.Combine(to, "7952987A")),
                $"zip {label}: nada de fora do save entra na pasta");
            var storage = files.Any(f => f.Item1.Contains("storage/")) ? "x" : "meu";
            check(File.Exists(Path.Combine(to, "storage", storage)), $"zip {label}: o storage só muda se o zip traz um");
        }
        // numa pasta de port de outro formato (restaurar sem o formato do XGameSave): o zip vai inteiro, como antes
        var plain = Path.Combine(root, "outro-formato");
        SaveBackups.Restore(Zip(Path.Combine(root, "inteiro.zip"), ("perfil/saves/slot.bin", "x"), ("config.ini", "y")), plain, backups);
        check(File.Exists(Path.Combine(plain, "perfil", "saves", "slot.bin")) && File.Exists(Path.Combine(plain, "config.ini")),
            "zip: port de outro formato recebe o zip inteiro, como antes");
    }

    /// <summary>O TRAZER de verdade: o zip "do port" (SaveBackups.Create) restaurado na pasta do outro port.</summary>
    public static void BringBetweenPorts(string root, Action<bool, string> check)
    {
        var backups = Path.Combine(root, "backups");
        // o port de onde vem: versão antiga, formato antigo, outra configuração
        var from = Path.Combine(root, "vodka", "data", "7952987A");
        var flat = Path.Combine(from, "saves", User, "default", "SARC0001");
        Directory.CreateDirectory(flat);
        File.WriteAllText(Path.Combine(flat, "data"), "historia do vodka");
        Version(Path.Combine(from, "saves", User, "default", "Profile"), 2, "SettingsProfileSettings", At(10), ("cfg", "configuracoes do vodka"));
        Directory.CreateDirectory(Path.Combine(from, "storage"));
        File.WriteAllText(Path.Combine(from, "storage", "x"), "storage do vodka");
        // o port para onde vai (Sherex AMD), com o save e as configurações da pessoa
        var to = Path.Combine(root, "sherex", "data", "7952987A");
        Version(Path.Combine(to, "saves", User, Scid, Sarc15), 3, "SARC0015", At(1), ("data", "save antigo do sherex"));
        Version(Path.Combine(to, "saves", User, Scid, Settings), 7, "SettingsProfileSettings", At(1), ("cfg", "configuracoes do sherex"));

        var zip = SaveBackups.Create(from, backups, auto: false, label: "do VODKA ");
        var (safety, layout) = SaveBackups.RestoreTo(zip, to, backups, SaveLayout.PolicyFor(Larp.SherexKey), keepGameSettings: true);
        var saves = Path.Combine(to, "saves");
        check(layout is { Changed: true, Story: 1 } && Read(saves, Sarc1, "0") == "historia do vodka", $"trazer: o save do VODKA (formato antigo, outra configuração) o Sherex lê ({layout})");
        check(!Directory.Exists(Path.Combine(saves, User, Scid, Sarc15)), "trazer: o save que estava no Sherex saiu (foi para o backup)");
        check(Read(saves, Settings, "0") == "configuracoes do sherex" && SaveLayout.Containers(saves).Count(c => c.Name == "SettingsProfileSettings") == 1,
            "trazer: as configurações do jogo do Sherex ficaram (as do VODKA não vieram)");
        check(File.ReadAllText(Path.Combine(to, "storage", "x")) == "storage do vodka", "trazer: storage vem como está");
        check(safety is not null && File.Exists(safety) && SaveBackups.Verify(zip, from), "trazer: o save de antes ficou no backup \"antes de restaurar\"");

        // um port sem o formato conferido e sem save no formato: fica como veio
        var other = Path.Combine(root, "darner", "data", "7952987A");
        var (_, none) = SaveBackups.RestoreTo(zip, other, backups, SaveLayout.PolicyFor(Darner.Key));
        check(none is null && File.Exists(Path.Combine(other, "saves", User, "default", "SARC0001", "data")), "trazer: port sem o formato conferido e sem save nele: não mexe");
        // o mesmo port, já com saves no formato: arruma
        var (_, fixedUp) = SaveBackups.RestoreTo(safety!, other, backups, SaveLayout.PolicyFor(Darner.Key));
        check(fixedUp is null, "trazer: (o zip de antes do Sherex já está no formato)");
        var (_, second) = SaveBackups.RestoreTo(zip, other, backups, SaveLayout.PolicyFor(Darner.Key));
        check(second is { Changed: true, Story: 1 }, "trazer: port sem o formato conferido, mas que já usa o formato: arruma");

        // veio só lixo: o launcher sabe que não tem save para o port
        var junkFrom = Path.Combine(root, "lixo");
        Directory.CreateDirectory(Path.Combine(junkFrom, "saves"));
        File.WriteAllText(Path.Combine(junkFrom, "saves", "slot.dat"), "?");
        var junkZip = SaveBackups.Create(junkFrom, backups, auto: false, label: "lixo ");
        var (_, empty) = SaveBackups.RestoreTo(junkZip, to, backups, SaveLayout.Policy.Always, keepGameSettings: true);
        check(empty is { Story: 0 }, $"trazer: sem save da história, o resultado diz (para o aviso em vez do ✓) ({empty})");
    }

    /// <summary>
    /// A pasta do id do jogo, lida do MicrosoftGame.config como os ports leem (Title::from_manifest do runtime.rs). Os
    /// valores esperados saíram do próprio código Rust do Bogdy v2.4.0 (igual no larp/Yotikz), rodado nesses mesmos
    /// arquivos; o launcher lia de outro jeito e, nesses casos, punha o save numa pasta que o jogo não abre.
    /// </summary>
    public static void TitleIds(string root, Action<bool, string> check)
    {
        var n = 0;
        string Id(byte[] bytes)
        {
            var g = Path.Combine(root, "title-id", (n++).ToString());
            Directory.CreateDirectory(g);
            File.WriteAllBytes(Path.Combine(g, "MicrosoftGame.config"), bytes);
            return SaveBackups.TitleFolderFor(g);
        }
        string IdOf(string text) => Id(Encoding.UTF8.GetBytes(text));
        var real = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Game configVersion=\"1\">\n  <Identity Name=\"X\" Publisher=\"Y\" Version=\"1.0.2.1\"/>\n  <TitleId>7952987A</TitleId>\n</Game>";
        check(IdOf(real) == "7952987A", "id do jogo: o MicrosoftGame.config de sempre dá 7952987A");
        check(IdOf("<Game><Identity><TitleId>1</TitleId></Identity><TitleId>7952987A</TitleId></Game>") == "7952987A", "id do jogo: só o Game/TitleId conta (um TitleId dentro de outro elemento não)");
        check(IdOf("<Game><!-- <TitleId>1</TitleId> --><TitleId> 7952987a </TitleId></Game>") == "7952987A", "id do jogo: comentário fica de fora, espaços e minúsculas valem");
        check(IdOf("<Root><Game><TitleId>7952987A</TitleId></Game></Root>") == "00000000", "id do jogo: Game tem de ser a raiz (o port lê 0)");
        check(IdOf("<game><TitleId>7952987A</TitleId></game>") == "00000000", "id do jogo: Game com outra caixa de letra o port não acha (0)");
        check(IdOf("<Game><TitleId>0x7952987A</TitleId></Game>") == "00000000", "id do jogo: 0x na frente o port não aceita (0)");
        check(IdOf("<Game><TitleId>007952987A</TitleId></Game>") == "7952987A", "id do jogo: zeros na frente, mais de 8 dígitos, valem (o launcher lia 0)");
        check(IdOf("<Game><TitleId>17952987A</TitleId></Game>") == "00000000", "id do jogo: maior que 32 bits é 0");
        check(IdOf("<Game><TitleId>+7952987A</TitleId></Game>") == "7952987A", "id do jogo: + na frente vale, como no Rust");
        check(IdOf("<Game><TitleId></TitleId><TitleId>7952987A</TitleId></Game>") == "00000000", "id do jogo: vale o primeiro TitleId, mesmo vazio");
        check(IdOf("\ufeff<Game><TitleId>7952987A</TitleId></Game>") == "7952987A", "id do jogo: com a marca de UTF-8 no começo");
        check(IdOf("<Game><TitleId><![CDATA[1]]>7952987A</TitleId></Game>") == "00000000", "id do jogo: o texto vai só até a primeira tag (CDATA)");
        check(Id(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("<Game><TitleId>7952987A</TitleId></Game>")).ToArray()) == "00000000",
            "id do jogo: em UTF-16 o port não lê o arquivo (0); o launcher lia 7952987A e punha o save onde o jogo não abre");
        check(Id([.. Encoding.ASCII.GetBytes("<Game><TitleId>7952987A</TitleId>"), 0xE9, .. Encoding.ASCII.GetBytes("</Game>")]) == "00000000",
            "id do jogo: fora do UTF-8 o port não lê o arquivo (0)");
        var none = Path.Combine(root, "title-id", "sem");
        Directory.CreateDirectory(none);
        check(SaveBackups.TitleFolderFor(none) == "00000000", "id do jogo: sem o MicrosoftGame.config, 00000000");
    }
}
