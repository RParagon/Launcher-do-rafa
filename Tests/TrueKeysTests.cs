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
            void Pack(string dll, bool installer = true)
            {
                var zip = Path.Combine(root, "tk.zip");
                File.Delete(zip);
                using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
                    foreach (var (name, text) in new[] { ("truekeys.dll", dll), ("truekeys-installer.exe", "x"), ("LICENSE.txt", "MIT") })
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
        }
        finally { TrueKeys.GameLoaderSha = realSha; }

        check(TrueKeys.Supported(Larp.Key, false) && !TrueKeys.Supported(Whiplash.AmdKey, false) && TrueKeys.Supported(Whiplash.AmdKey, true)
              && !TrueKeys.Supported("amd", false) && !TrueKeys.Supported(Donnie.AmdKey, false), "Only the ports that load the game folder's DLL");
        check(TrueKeys.Env(Larp.Key).Contains(("LARP_CONTROLS", "mnk")) && TrueKeys.Env("nvidia").Contains(("VICTORY_MNK", "1")), "The port delivers the mouse");
        check(new[] { Larp.VodkaKey, "vamd", JaxeNvidia.Key, SandBar.Key, OldWolf.Key, "xmem", "foxhound", "revictory" }.All(p => TrueKeys.Supported(p, false) && TrueKeys.Env(p).Length > 0)
              && TrueKeys.Env(Larp.VodkaKey).Contains(("LARP_MNK", "1")) && TrueKeys.Env("vamd").Contains(("JAXE_CONTROLS", "mnk")), "VODKA, jaxe and the VIctory ports get truekeys too");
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
        check(back.Contains("never_wanted = \"none\"") && back.Contains("spawn_companion = \"none\"") && !back.Contains("clear_wanted"), "Without the mods, their keys come back");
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
        var hand = ModMenu.WithValue(fresh, "keys", "spawn_vehicle", "none");
        check(!ModMenu.WithFreeKeys(hand, [], new List<string>()).Contains(ModMenu.FreedMark) && ModMenu.WithFreeKeys(hand, [], new List<string>()).Contains("spawn_vehicle = \"none\""),
              "A key the person turned off stays off");
        var slow = ModMenu.WithFreeKeys(ModMenu.WithValue(fresh, "keys", "slow_motion", "Insert"), ModMenu.TakenKeys(Darner.Key, ["vise"]), said = new List<string>());
        check(slow.Contains("slow_motion = \"none\"") && said.Count == 2, "The slow motion key on Insert gives way to VISE, and the F4 clash is told");
    }
}
