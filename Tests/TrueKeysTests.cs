using System.IO.Compression;
using System.Security.Cryptography;
using LauncherDoRafa;

/// <summary>O truekeys na pasta do jogo (com um instalador de mentira) e a tecla da câmera lenta do LDR Menu no zrox.toml.</summary>
static class TrueKeysTests
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var game = Path.Combine(root, "game");
        var dir = Path.Combine(root, "tk");
        Directory.CreateDirectory(game);
        string At(string name) => Path.Combine(game, name);
        var realSha = TrueKeys.GameLoaderSha;
        File.WriteAllText(At(TrueKeys.Loader), "dll do jogo");
        TrueKeys.GameLoaderSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(At(TrueKeys.Loader))));
        try
        {
            void Pack(string dll, bool installer = true, string exe = "truekeys-installer.exe")
            {
                var zip = Path.Combine(root, "tk.zip");
                File.Delete(zip);
                using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
                    foreach (var (name, text) in new[] { ("truekeys.dll", dll), (exe, "x"), ("LICENSE.txt", "MIT") })
                        if (installer || !name.EndsWith(".exe"))
                        {
                            using var w = new StreamWriter(z.CreateEntry("truekeys-1/" + name).Open());
                            w.Write(text);
                        }
                TrueKeys.Unpack(zip, dir);
            }
            // o que o instalador do autor faz (installer/src/core.rs, install)
            var runs = 0;
            Task<(int, string)> Install(string exe, string g)
            {
                runs++;
                if (!File.Exists(At(TrueKeys.Original))) File.Move(At(TrueKeys.Loader), At(TrueKeys.Original));
                File.Copy(Path.Combine(dir, "truekeys.dll"), At(TrueKeys.Loader), true);
                File.WriteAllText(At(TrueKeys.Icons), "icones");
                if (!File.Exists(At(TrueKeys.Ini))) File.WriteAllText(At(TrueKeys.Ini), "[foot]");
                return Task.FromResult((0, "done"));
            }
            bool Stock() => File.ReadAllText(At(TrueKeys.Loader)) == "dll do jogo" && !File.Exists(At(TrueKeys.Original));

            // desde a v0.6.0 o instalador no zip se chama truekeys.exe; na pasta fica com o nome de sempre
            Pack("truekeys_dll_main 0", exe: "truekeys.exe");
            check(File.Exists(Path.Combine(dir, "truekeys-installer.exe")) && !File.Exists(Path.Combine(dir, "truekeys.exe")), "0.6.x package: truekeys.exe is the installer");
            Pack("truekeys_dll_main 1");
            TrueKeys.Restore(game);
            check(Stock(), "Restore leaves a stock folder alone");
            await TrueKeys.PutAsync(game, dir, Install);
            check(TrueKeys.InGame(game) && runs == 1, "Installed through the author's installer");
            await TrueKeys.PutAsync(game, dir, Install);
            check(runs == 1, "Up to date: the installer does not run on every PLAY");
            Pack("truekeys_dll_main 2");
            await TrueKeys.PutAsync(game, dir, Install);
            check(runs == 2 && File.ReadAllText(At(TrueKeys.Loader)).EndsWith('2'), "A new version is put in");
            File.WriteAllText(At(TrueKeys.Ini), "mexido");
            TrueKeys.Restore(game);
            check(Stock() && !File.Exists(At(TrueKeys.Icons)) && File.ReadAllText(At(TrueKeys.Ini)) == "mexido", "Restore brings the game's DLL back and keeps the keys");

            // só durante a partida: o fim dela devolve a DLL do jogo, e o próximo JOGAR põe a mesma sem o instalador
            await TrueKeys.PutAsync(game, dir, Install);
            var verified = TrueKeys.DllSha(dir);
            var before = runs;
            TrueKeys.Restore(game, keepIcons: true);
            check(Stock() && File.Exists(At(TrueKeys.Icons)) && File.ReadAllText(At(TrueKeys.Ini)) == "mexido", "End of a session: the game's DLL is back, the icons and keys stay");
            await TrueKeys.PutAsync(game, dir, Install, verified);
            check(runs == before && TrueKeys.InGame(game) && File.ReadAllText(At(TrueKeys.Original)) == "dll do jogo",
                "Next PLAY: the same truekeys goes back without the installer, with the game's DLL kept beside it");
            TrueKeys.Restore(game, keepIcons: true);
            Pack("truekeys_dll_main 3");
            await TrueKeys.PutAsync(game, dir, Install, verified);
            check(runs == before + 1 && File.ReadAllText(At(TrueKeys.Loader)).EndsWith('3'), "A new truekeys version goes through the installer");
            TrueKeys.Restore(game, keepIcons: true);
            File.WriteAllText(At(TrueKeys.Loader), "outra dll");
            var ran = false;
            try { await TrueKeys.PutAsync(game, dir, (_, _) => { ran = true; return Task.FromResult((1, "error: x")); }, TrueKeys.DllSha(dir)); }
            catch (IOException) { /* o instalador recusou */ }
            check(ran && File.ReadAllText(At(TrueKeys.Loader)) == "outra dll", "No quick swap over a DLL that is not the game's");
            File.WriteAllText(At(TrueKeys.Loader), "dll do jogo");
            File.Delete(At(TrueKeys.Original));
            File.Delete(At(TrueKeys.Icons));
            check(Stock(), "Back to a stock folder");

            async Task Fails(Func<string, string, Task<(int, string)>> run, string expect, string message)
            {
                var text = "";
                try { await TrueKeys.PutAsync(game, dir, run); } catch (IOException ex) { text = ex.Message; }
                check(text.Contains(expect) && text.Length > 0 && Stock(), message);
            }
            await Fails((_, _) => Task.FromResult((1, "game: x\nerror: no supported game exe")), "no supported game", "The installer's refusal is shown and the game is untouched");
            await Fails(async (e, g) => { await Install(e, g); File.Delete(At(TrueKeys.Loader)); return (0, ""); }, "", "An antivirus taking the DLL away gives the game's back");

            await TrueKeys.PutAsync(game, dir, Install);
            File.Delete(Path.Combine(dir, "truekeys.dll"));
            await Fails(Install, "", "Without the downloaded files the game's DLL comes back");

            Pack("truekeys_dll_main 3");
            var refused = false;
            try { Pack("truekeys_dll_main 4", installer: false); } catch (InvalidDataException) { refused = true; }
            check(refused && File.ReadAllText(Path.Combine(dir, "truekeys.dll")).EndsWith('3'), "An incomplete package keeps the version that was there");

            await TrueKeys.PutAsync(game, dir, Install);
            File.WriteAllText(At(TrueKeys.Original), "outra coisa");
            refused = false;
            try { TrueKeys.Restore(game); } catch (IOException) { refused = true; }
            check(refused && TrueKeys.InGame(game), "Never removes the only working DLL");
            File.WriteAllText(At(TrueKeys.Loader), "de outro mod");
            TrueKeys.Restore(game);
            check(File.ReadAllText(At(TrueKeys.Loader)) == "de outro mod", "Another mod's DLL is left alone");

            // a DLL do jogo estragada (cortada) com a original guardada: a original volta (report #167, "malformed image")
            var realDll = typeof(object).Assembly.Location; // uma DLL de verdade (a do .NET)
            File.WriteAllText(At(TrueKeys.Original), "dll do jogo");
            File.WriteAllBytes(At(TrueKeys.Loader), File.ReadAllBytes(realDll)[..1024]);
            check(!TrueKeys.LoadableDll(At(TrueKeys.Loader)) && TrueKeys.LoadableDll(realDll), "A cut DLL is not loadable, a whole one is");
            check(TrueKeys.RepairLoader(game) && Stock(), "A broken game DLL gets the kept original back");
            check(!TrueKeys.RepairLoader(game) && Stock(), "The game's own DLL is left alone");
            File.WriteAllText(At(TrueKeys.Original), "dll do jogo");
            File.Copy(realDll, At(TrueKeys.Loader), true);
            check(!TrueKeys.RepairLoader(game) && File.Exists(At(TrueKeys.Original)), "Another mod's whole DLL is left alone, even with the original kept");
            File.Delete(At(TrueKeys.Loader));
            check(TrueKeys.RepairLoader(game) && Stock(), "A missing game DLL comes back from the kept original");
            File.WriteAllBytes(At(TrueKeys.Loader), [1, 2, 3]);
            check(!TrueKeys.RepairLoader(game) && File.ReadAllBytes(At(TrueKeys.Loader)).Length == 3, "Without the kept original, nothing is touched");
            File.WriteAllText(At(TrueKeys.Loader), "dll do jogo");
        }
        finally { TrueKeys.GameLoaderSha = realSha; }

        check(TrueKeys.Supported(Larp.Key, false) && !TrueKeys.Supported(Whiplash.AmdKey, false) && TrueKeys.Supported(Whiplash.AmdKey, true)
              && !TrueKeys.Supported("amd", false) && !TrueKeys.Supported(Donnie.AmdKey, false), "Only the ports that load the game folder's DLL");
        check(TrueKeys.Env(Larp.Key).Contains(("LARP_CONTROLS", "mnk")) && TrueKeys.Env("nvidia").Contains(("VICTORY_MNK", "1")), "The port delivers the mouse");
        check(TrueKeys.Env(Bogdy.Key).Contains(("BOGDY_MNK", "0")), "Bogdy: com o truekeys, o teclado e mouse do próprio Bogdy sai (os dois juntos travavam mirar e atirar)");
        check(new[] { Larp.VodkaKey, "vamd", JaxeNvidia.Key, SandBar.Key, OldWolf.Key, "xmem", "foxhound", "revictory" }.All(p => TrueKeys.Supported(p, false) && TrueKeys.Env(p).Length > 0)
              && TrueKeys.Env(Larp.VodkaKey).Contains(("LARP_MNK", "0")) && !TrueKeys.Env(Larp.VodkaKey).Contains(("LARP_MNK", "1")) && TrueKeys.Env("vamd").Contains(("JAXE_CONTROLS", "mnk")), "VODKA, jaxe and the VIctory ports get truekeys too; VODKA's own keyboard mode is off with it (the two fight)");
        check(TrueKeys.Env(Larp.VodkaKey).Contains(("LARP_MOUSE_RAW_THREAD", "0")), "VODKA's own raw-input thread is off with truekeys, so the game window keeps the mouse WM_INPUT");
        check(new[] { Larp.SherexKey, Larp.GellhornKey, Larp.ClancyKey }.All(p => TrueKeys.Supported(p, false))
              && TrueKeys.Env(Larp.SherexKey).Contains(("LARP_MNK", "0")) && TrueKeys.Env(Larp.SherexKey).Contains(("LARP_MOUSE_RAW_THREAD", "0"))
              && TrueKeys.Env(Larp.GellhornKey).Contains(("LARP_CONTROLS", "mnk")) && TrueKeys.Env(Larp.ClancyKey).Contains(("LARP_CONTROLS", "mnk"))
              && !TrueKeys.Supported(Larp.Coop4Key, false), "Sherex (VODKA engine), Gellhorn and Clancy get truekeys; the co-op (one controller per player) does not");
        // o modo de teclado do VODKA briga com o truekeys: em todo port do motor dele ele fica desligado, e em nenhum port o
        // launcher força um modo de teclado com LARP_MNK=1 junto do truekeys (Discord, 13/12: mirar e atirar não iam)
        check(TrueKeys.Ports.Where(TrueKeys.UsesVodkaEngine).OrderBy(p => p).SequenceEqual(new[] { Larp.SherexKey, Larp.RadeonCityKey, Larp.VodkaKey, Larp.WhiskeyKey, Larp.VodkaContKey, Larp.TequilaKey, Larp.VodkaRdnaKey, Larp.KovakKey }.OrderBy(p => p))
              && TrueKeys.Ports.Where(TrueKeys.UsesVodkaEngine).All(p => TrueKeys.Env(p).Contains((Larp.Of(p).Var("MNK"), "0")) && TrueKeys.Env(p).Contains((Larp.Of(p).Var("MOUSE_RAW_THREAD"), "0")))
              && TrueKeys.Ports.All(p => !TrueKeys.Env(p).Contains(("LARP_MNK", "1")) && !TrueKeys.Env(p).Contains(("KOVAK_MNK", "1")) && (TrueKeys.Env(p).Length > 0 || Whiplash.IsWhiplash(p) || p == Revive.Key)),
              "Every VODKA-engine port runs with VODKA's own keyboard mode off under truekeys, and no port forces LARP_MNK=1 with it");
        // o Project Kovak lê só KOVAK_*: as do truekeys chegam com o nome dele (KOVAK_MNK=0 e KOVAK_MOUSE_RAW_THREAD=0, como o launcher deles faz)
        check(TrueKeys.Env(Larp.KovakKey).SequenceEqual([("KOVAK_CONTROLS", "mnk"), ("KOVAK_MNK", "0"), ("KOVAK_PROMPTS", "xbox"), ("KOVAK_MOUSE_RAW_THREAD", "0")])
              && TrueKeys.Env(Larp.KovakKey, "v0.2.2").All(e => e.Name.StartsWith("KOVAK_", StringComparison.Ordinal) && e.Name != "KOVAK_MNK")
              && TrueKeys.Supported(Larp.KovakKey, false), "Project Kovak: truekeys with the KOVAK_* names");
        // 13/12 (report #145, Discord): com um truekeys antigo (0.2.2, baixado dias antes) e o LARP_MNK=0, o VODKA ficava sem teclado
        check(TrueKeys.Env(Larp.VodkaKey, "v0.4.4").Contains(("LARP_MNK", "0")) && TrueKeys.Env(Larp.SherexKey, "v0.4.2").Contains(("LARP_MNK", "0"))
              && TrueKeys.Env(Larp.VodkaKey, "v0.2.2").All(e => e.Name != "LARP_MNK") && TrueKeys.Env(Larp.SherexKey, "v0.4.1").All(e => e.Name != "LARP_MNK")
              && TrueKeys.Env(Larp.VodkaKey, "").All(e => e.Name != "LARP_MNK") && TrueKeys.Env(Larp.VodkaKey, "v0.2.2").Contains(("LARP_MOUSE_RAW_THREAD", "0"))
              && TrueKeys.Env(Larp.Key, "v0.2.2").SequenceEqual(TrueKeys.Env(Larp.Key)),
              "VODKA's own keyboard mode goes off only with a truekeys that knows VODKA (0.4.2+); an older or unknown one leaves it to VODKA");
        check(TrueKeys.IsNewer("v0.4.4", "v0.2.2") && TrueKeys.IsNewer("v0.10.0", "v0.9.9") && !TrueKeys.IsNewer("v0.4.4", "v0.4.4")
              && !TrueKeys.IsNewer("v0.4.3", "v0.4.4") && !TrueKeys.IsNewer(null, "v0.4.4") && TrueKeys.IsNewer("v0.4.4", "")
              && TrueKeys.KnowsVodka("v0.4.2") && TrueKeys.KnowsVodka("0.5") && !TrueKeys.KnowsVodka("v0.4.1-rc.1") && !TrueKeys.KnowsVodka("x"),
              "truekeys versions compare as numbers (the PLAY update only moves forward)");
        var novo = new Settings();
        var first = novo.ApplyTrueKeysDefault();
        novo.TrueKeys = "";
        check(first && !novo.ApplyTrueKeysDefault() && novo.TrueKeys == "", "truekeys is the default once; turned off it stays off");
        var chosen = new Settings { TrueKeys = TrueKeys.Always };
        chosen.ApplyTrueKeysDefault();
        check(chosen.TrueKeys == TrueKeys.Always, "The default keeps an earlier choice");

        // a tecla da câmera lenta: só a linha dela muda, e o idioma continua igual a antes
        var fresh = ModMenu.WithLanguage("", "en");
        check(fresh.Contains("[mod]\nidioma = \"en\"\n"), "A new zrox.toml has the language");
        var keys = ModMenu.WithValue(fresh, "keys", "slow_motion", "CapsLock");
        check(keys.Contains("[keys]\nslow_motion = \"CapsLock\"") && keys.Contains("idioma = \"en\""), "The slow motion key goes in [keys]");
        var mine = "[keys]\r\nmenu = \"F3\"\r\nslow_motion = \"K\"\r\n\r\n[mod]\r\nammo = 10\r\n";
        check(ModMenu.WithValue(mine, "keys", "slow_motion", "J") == mine.Replace("\"K\"", "\"J\""), "The person's other keys stay");
        check(ModMenu.WithValue("[mod]\nslow_motion = \"x\"\n", "keys", "slow_motion", "J").StartsWith("[mod]\nslow_motion = \"x\"\n"), "The same name in another section is not touched");

        // os atalhos do LDR Menu que batem com o port ou com os mods da página MODS: soltos nesta partida, e de volta depois
        var said = new List<string>();
        var taken = ModMenu.TakenKeys(Larp.Key, ["kerosene", "menyoo"]);
        var freed = ModMenu.WithFreeKeys(fresh, taken, said);
        check(freed.Contains("spawn_vehicle = \"none\" " + ModMenu.FreedMark) && freed.Contains("clear_wanted = \"none\"") && freed.Contains("never_wanted = \"none\"")
              && freed.Contains("give_weapons = \"none\"") && freed.Contains("invincible = \"none\"") && freed.Contains("spawn_companion = \"none\"")
              && !freed.Contains("spawn_prop") && said.Count == 1, "F5/F6/F8/F9/F10 (larp), F5 (Kerosene) and F7 (Menyoo) are freed");
        check(ModMenu.WithFreeKeys(freed, taken, new List<string>()) == freed, "Freeing twice changes nothing");
        var back = ModMenu.WithFreeKeys(freed, ModMenu.TakenKeys(Larp.Key, []), new List<string>());
        check(back.Contains("never_wanted = \"none\"") && back.Contains("spawn_companion = \"none\"") && back.Contains("clear_wanted = \"none\""), "Without the mods, the port's own keys stay freed (F7 is larp's first person)");
        var backDarner = ModMenu.WithFreeKeys(freed, ModMenu.TakenKeys(Darner.Key, []), new List<string>());
        check(!backDarner.Contains("spawn_vehicle") && !backDarner.Contains("clear_wanted") && !backDarner.Contains("spawn_companion"), "On a port without those keys, they all come back");
        // o F10 abre o menu de todos os ports do larp: o acompanhante do LDR Menu não pode vir junto
        foreach (var p in new[] { Larp.Key, "larpamd", "larpice", "larpdilih", "vodka", "donniealpha", "donniealphaamd", MiniVi.Key })
            check(ModMenu.TakenKeys(p, []).Any(t => t.Key == "F10") && ModMenu.TakenKeys(p, []).Any(t => t.Key == "F9"), $"F10 and F9 are the port's own on {p}");
        var alpha = ModMenu.WithFreeKeys(fresh, ModMenu.TakenKeys("donniealpha", []), said = new List<string>());
        check(alpha.Contains("spawn_companion = \"none\" " + ModMenu.FreedMark) && said.Count == 1 && said[0].Contains("F10"), "Donnie Alpha: F10 no longer spawns a companion, and it is told");
        check(!ModMenu.TakenKeys(Darner.Key, []).Any(t => t.Key == "F10"), "Other ports keep the F10 shortcut");

        // TECLAS DO MOD MENU: as teclas escolhidas no launcher entram no zrox.toml marcadas, e saem quando voltam ao padrão
        check(ModMenu.IsChord("F10") && ModMenu.IsChord("Ctrl+Shift+K") && ModMenu.IsChord("none") && ModMenu.IsChord("Numpad5")
              && !ModMenu.IsChord("Shift+Ctrl+K") && !ModMenu.IsChord("Ctrl") && !ModMenu.IsChord("F13") && !ModMenu.IsChord("Mouse4") && !ModMenu.IsChord(""),
              "Only chords Z-ROX reads are accepted");
        check(ModMenu.ChordOf(Avalonia.Input.Key.F10, Avalonia.Input.KeyModifiers.Control | Avalonia.Input.KeyModifiers.Shift) == "Ctrl+Shift+F10"
              && ModMenu.ChordOf(Avalonia.Input.Key.NumPad3, Avalonia.Input.KeyModifiers.None) == "Numpad3"
              && ModMenu.ChordOf(Avalonia.Input.Key.D7, Avalonia.Input.KeyModifiers.Alt) == "Alt+7"
              && ModMenu.ChordOf(Avalonia.Input.Key.F13, Avalonia.Input.KeyModifiers.None) is null, "Pressed keys become Z-ROX chords");
        var larpTaken = ModMenu.TakenKeys(Larp.Key, []);
        check(ModMenu.TakenBy("Ctrl+F10", larpTaken) == "larp (menu do port)" && ModMenu.TakenBy("Home", larpTaken) is null && ModMenu.TakenBy("none", larpTaken) is null,
              "A port key is taken with or without modifiers");
        var picks = ModMenu.Chosen(new Dictionary<string, string> { ["spawn_companion"] = "Home", ["menu"] = "none", ["bogus"] = "F1", ["inspect"] = "Mouse4" }, "Insert");
        check(picks.Count == 2 && picks["spawn_companion"] == "Home" && picks["slow_motion"] == "Insert", "Bad choices are dropped and the old slow motion key is kept");
        check(ModMenu.Chosen(new Dictionary<string, string> { ["slow_motion"] = "K" }, "Insert")["slow_motion"] == "K", "The new screen wins over the old slow motion picker");
        var written = ModMenu.WithChosenKeys(fresh, picks);
        check(written.Contains("spawn_companion = \"Home\" " + ModMenu.ChosenMark) && written.Contains("slow_motion = \"Insert\" " + ModMenu.ChosenMark)
              && written.Contains("idioma = \"en\""), "Chosen keys go in [keys], marked");
        check(ModMenu.WithChosenKeys(written, picks) == written, "Writing twice changes nothing");
        var undone = ModMenu.WithChosenKeys(written, new Dictionary<string, string>());
        check(!undone.Contains("spawn_companion") && !undone.Contains("slow_motion"), "Back to default: the launcher's lines go");
        var handText = "[keys]\nspawn_prop = \"J\"\nlook = Ctrl+L # mine\nmenu = \"F3\"\n";
        check(ModMenu.WithChosenKeys(handText, new Dictionary<string, string>()) == handText, "Keys written by hand stay");
        var hk = ModMenu.HandKeys(handText + "never_wanted = \"none\" " + ModMenu.FreedMark + " F8\nfree_camera = \"K\" " + ModMenu.ChosenMark + "\n");
        check(hk.Count == 3 && hk["spawn_prop"] == "J" && hk["look"] == "Ctrl+L" && hk["menu"] == "F3", "Hand keys are read, launcher lines are not");
        // escolhida no launcher e batendo com o port: desligada só nesse port, e de volta no próximo JOGAR em outro
        var clash = ModMenu.WithFreeKeys(ModMenu.WithChosenKeys(fresh, new Dictionary<string, string> { ["spawn_prop"] = "F9" }), larpTaken, said = new List<string>());
        check(clash.Contains("spawn_prop = \"none\" " + ModMenu.FreedMark) && said.Count == 1 && said[0].Contains("F9"), "A chosen key the port uses is turned off there");
        var elsewhere = ModMenu.WithFreeKeys(ModMenu.WithChosenKeys(clash, new Dictionary<string, string> { ["spawn_prop"] = "F9" }), ModMenu.TakenKeys(Darner.Key, []), new List<string>());
        check(elsewhere.Contains("spawn_prop = \"F9\" " + ModMenu.ChosenMark), "On another port the chosen key is back");
        var menuClash = ModMenu.WithFreeKeys(ModMenu.WithChosenKeys(fresh, new Dictionary<string, string> { ["menu"] = "F10" }), larpTaken, said = new List<string>());
        check(menuClash.Contains("menu = \"F10\"") && said.Any(x => x.Contains("TECLAS DO MOD MENU")), "The menu key is never turned off, only told");
        check(ModMenu.LdrKeyRows.Skip(1).Select(r => (r.Name, r.Key)).SequenceEqual(ModMenu.LdrShortcuts), "The screen lists every shortcut with the DLL default");

        // adaptar sozinho: o atalho que bate com o port vai para uma tecla livre, só nesse port
        var defaults = ModMenu.LdrKeyRows.ToDictionary(r => r.Name, r => r.Key);
        var moves = ModMenu.Adapt(defaults, larpTaken, _ => true);
        string To(string n) => moves.First(m => m.Name == n).To;
        check(moves.Count == 9 && To("spawn_vehicle") == "Home" && To("give_weapons") == "End" && To("clear_wanted") == "Insert"
              && To("never_wanted") == "PageUp" && To("invincible") == "PageDown" && To("spawn_companion") == "Delete",
              "larp: F5 F6 F7 F8 F9 F10 go to Home End Insert PageUp PageDown Delete (" + string.Join(" ", moves.Select(m => m.Name + ">" + m.To)) + ")");
        check(To("free_camera") == "Shift+Home" && To("first_person") == "Shift+End" && To("slow_motion") == "Shift+Insert",
              "Shift shortcuts keep Shift on a free key");
        check(moves.All(m => ModMenu.TakenBy(m.To, larpTaken) is null) && moves.Select(m => m.To).Distinct().Count() == moves.Count
              && moves.All(m => !defaults.Values.Contains(m.To)), "Moved keys are free and all different");
        check(!moves.Any(m => m.Name == "menu") && ModMenu.Adapt(defaults, ModMenu.TakenKeys(Darner.Key, ["vise"]), _ => true).All(m => m.Name != "menu"), "The menu key never moves");
        var visePool = ModMenu.Adapt(defaults, [.. larpTaken, ("Insert", "VISE")], _ => true);
        check(visePool.First(m => m.Name == "clear_wanted").To == "PageUp", "A key a mod uses is skipped");
        check(ModMenu.Adapt(new Dictionary<string, string>(defaults) { ["spawn_vehicle"] = "Home" }, larpTaken, _ => true).First(m => m.Name == "give_weapons").To == "End",
              "A key another shortcut already has is skipped");
        check(ModMenu.Adapt(defaults, larpTaken, n => n != "spawn_vehicle").All(m => m.Name != "spawn_vehicle"), "A hand-written key is not moved");
        var full = ModMenu.Adapt(defaults, [.. larpTaken, .. ModMenu.AdaptPool.Select(k => (k, "x"))], _ => true);
        check(full.First(m => m.Name == "spawn_vehicle").To == "none", "With no free key, the shortcut is turned off");

        var adapted = ModMenu.WithFreeKeys(fresh, ModMenu.TakenKeys("donniealpha", []), said = new List<string>(), adapt: true);
        check(adapted.Contains("spawn_companion = \"Delete\" " + ModMenu.FreedMark) && adapted.Contains("spawn_vehicle = \"Home\" " + ModMenu.FreedMark)
              && said.Count == 1 && said[0].Contains("F10 → Delete"), "Donnie Alpha: shortcuts move to free keys, and it is told");
        check(ModMenu.WithFreeKeys(adapted, ModMenu.TakenKeys("donniealpha", []), new List<string>(), adapt: true) == adapted, "Adapting twice changes nothing");
        var home = ModMenu.WithFreeKeys(adapted, ModMenu.TakenKeys(Darner.Key, []), new List<string>(), adapt: true);
        check(!home.Contains("spawn_companion") && !home.Contains("spawn_vehicle") && !home.Contains(ModMenu.FreedMark), "On another port the keys go back to their own");
        var chosenAdapt = ModMenu.WithFreeKeys(ModMenu.WithChosenKeys(fresh, new Dictionary<string, string> { ["spawn_prop"] = "Ctrl+F9" }), larpTaken, new List<string>(), adapt: true);
        check(chosenAdapt.Contains("spawn_prop = \"Ctrl+") && !chosenAdapt.Contains("spawn_prop = \"Ctrl+F9"), "A chosen key the port uses also moves, with its Ctrl");
        check(ModMenu.WithFreeKeys(handText, larpTaken, new List<string>(), adapt: true).Contains("spawn_prop = \"J\""), "A hand-written key stays");
        check(ModMenu.PortsUsing("F10").Contains("donniealpha") && ModMenu.PortsUsing("F10").Contains(Whiplash.NvidiaKey) && !ModMenu.PortsUsing("F10").Contains(Darner.Key)
              && ModMenu.PortsUsing("Home").Count == 0 && ModMenu.PortName("donniealpha") == "Donnie Alpha", "Which ports use a key");
        check(ModMenu.TakenKeys(Bogdy.Key, []).Any(t => t.Key == "F9") && ModMenu.TakenKeys(MiniVi.Key, []).Any(t => t.Key == "F3"), "Bogdy and MiniXS keys are known");
        var hand = ModMenu.WithValue(fresh, "keys", "spawn_vehicle", "none");
        check(!ModMenu.WithFreeKeys(hand, [], new List<string>()).Contains(ModMenu.FreedMark) && ModMenu.WithFreeKeys(hand, [], new List<string>()).Contains("spawn_vehicle = \"none\""),
              "A key the person turned off stays off");
        var slow = ModMenu.WithFreeKeys(ModMenu.WithValue(fresh, "keys", "slow_motion", "Insert"), ModMenu.TakenKeys(Darner.Key, ["vise"]), said = new List<string>());
        check(slow.Contains("slow_motion = \"none\"") && said.Count == 2, "The slow motion key on Insert gives way to VISE, and the F4 clash is told");
    }
}
