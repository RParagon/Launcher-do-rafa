using LauncherDoRafa;

/// <summary>
/// Darner da base nova: TECLAS E MOUSE no controls.ini (o mesmo do F1 > Controls, DARNER_CONTROLS_INI) e o cache de
/// shaders em cache-next. As regras são as do crates\darner-hle\src\modules\gameinput\mouse.rs (v2026.12.11.02).
/// </summary>
static class DarnerControlsTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        var before = Environment.GetEnvironmentVariable("DARNER_HOME");
        var home = Path.Combine(root, "darner-ldr");
        Environment.SetEnvironmentVariable("DARNER_HOME", home);
        var wheel = Bindings.AllowWheel;
        try
        {
            Upsert(check);
            ReadOrder(check);
            Defaults(check);
            KeyNames(check);
            Sensitivity(check);
            Changes(check, root);
            Migration(check, root, home);
            Caches(check, root);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DARNER_HOME", before);
            Bindings.AllowWheel = wheel;
        }
    }

    static void Upsert(Action<bool, string> check)
    {
        const string text = "# minhas teclas\r\n[controls]\r\nA = Space ; o pulo\r\nsprint = Shift\r\nwalk = G\r\n";
        check(DarnerControls.Upsert(text, "sprint", ["a"], "Enter") == "# minhas teclas\r\n[controls]\r\nsprint = Enter\r\nwalk = G\r\n",
            "darner controls: upsert replaces the first line of the key or an alias, drops the others, keeps comments and other lines");
        check(DarnerControls.Upsert("walk = G\n", "enabled", [], "1") == "walk = G\nenabled = 1\n", "darner controls: upsert appends a missing key (keeps \\n)");
        check(DarnerControls.Upsert("", "profile", [], "darner") == "# Mouse & Keyboard controls for darner (editable live via F10 -> Controls)\nprofile = darner\n",
            "darner controls: upsert on an empty file writes Darner's header");
        check(DarnerControls.Upsert("﻿jump = E\r\n", "invert_y", [], "1") == "﻿jump = E\r\ninvert_y = 1\r\n", "darner controls: upsert keeps a BOM and CRLF");
        check(DarnerControls.Upsert("view = V\nback = M\nselect = N\n", "view", ["back", "select"], "Tab") == "view = Tab\n", "darner controls: every alias of view collapses into one line");
        check(DarnerControls.Upsert("; sprint = X\nsprint = Shift\n", "sprint", ["a"], "Q") == "; sprint = X\nsprint = Q\n", "darner controls: a commented line is not a key");
        var reset = DarnerControls.RemoveKeys("# eu\nsensitivity = 2\nenabled = 1\nA = Space\nwalk = G\nflightgear = H\nconfirm = Enter\nkeyboard_driving = 1\n", DarnerControls.BindingKeyNames.ToArray());
        check(reset == "# eu\nsensitivity = 2\nenabled = 1\nkeyboard_driving = 1\n", "darner controls: PADRÃO removes every binding line (aliases too) and keeps the options");
        var bytes = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes("jump = E\r\n")).ToArray();
        check(DarnerControls.Decode(bytes) == "jump = E\r\n", "darner controls: a UTF-16 file is read like decode_controls");
    }

    static List<string> K(DarnerControls.View v, string action) => v.Keys[action];

    static void ReadOrder(Action<bool, string> check)
    {
        var v = DarnerControls.Read("profile = darner\nsprint = Shift\nA = Space\n");
        check(K(v, "A").SequenceEqual(["Space"]), "darner controls: the old name (A) wins over the new one (sprint), as build_bindings reads");
        v = DarnerControls.Read("profile = darner\nmenu = Esc\nstart = P\nlook_behind = C\nrs = Mouse3\nmove_up = Up\nmoveup = W\n");
        check(K(v, "Menu").SequenceEqual(["Esc"]) && K(v, "RS").SequenceEqual(["Mouse3"]) && K(v, "MoveUp").SequenceEqual(["W"]),
            "darner controls: menu before start, rs before look_behind, moveup before move_up");
        v = DarnerControls.Read("profile = darner\nx = foo\njump = B\nview = none\nb =\n");
        check(K(v, "X").SequenceEqual(["B"]), "darner controls: a line with no usable key falls to the next name");
        check(K(v, "View").Count == 0, "darner controls: none leaves the button without keys");
        check(K(v, "B").SequenceEqual(["R", "Backspace"]), "darner controls: an empty value counts as missing (the profile's keys)");
        v = DarnerControls.Read("profile = darner\nsprint = Shift, CapsLock, LShift\nshoot_key = Mouse1, WheelUp\n");
        check(K(v, "A").SequenceEqual(["Shift", "0x14", "0xA0"]) && K(v, "RT").SequenceEqual(["Mouse1", "WheelUp"]), "darner controls: Darner's key names become the launcher's");
        v = DarnerControls.Read("profile = custom\naim_key = Z, Mouse2\n");
        check(K(v, "LT").SequenceEqual(["Z"]), "darner controls: outside the darner profile a trigger reads one key (single_key)");
        check(DarnerControls.Read("enabled = 1").Enabled && !DarnerControls.Read("enabled = 0").Enabled && !DarnerControls.Read("").Enabled && !DarnerControls.Read(null).Enabled,
            "darner controls: enabled = 1 turns mouse & keyboard on; without it, off");
    }

    static void Defaults(Action<bool, string> check)
    {
        check(DarnerControls.Lines.Select(l => l.Action).SequenceEqual(Bindings.Actions.Select(a => a.Name)), "darner controls: one controls.ini line per TECLAS action");
        var none = DarnerControls.Read(null);
        check(none.Profile == "darner" && K(none, "A").SequenceEqual(["Shift", "Enter"]) && K(none, "B").SequenceEqual(["R", "Backspace"])
              && K(none, "RS").SequenceEqual(["Mouse3"]) && K(none, "RT").SequenceEqual(["Mouse1"]) && K(none, "LT").SequenceEqual(["Mouse2"]),
            "darner controls: no file shows Darner's own profile (darner::PRESET)");
        var darner = DarnerControls.Read("profile = darner\nsprint = Q\n");
        check(K(darner, "A").SequenceEqual(["Q"]) && K(darner, "X").SequenceEqual(["Space"]) && K(darner, "LB").SequenceEqual(["Tab"]), "darner controls: darner profile fills what is missing from PRESET");
        var classic = DarnerControls.Read("profile = classic\n");
        check(K(classic, "X").SequenceEqual(["Space", "B"]) && K(classic, "RB").SequenceEqual(["Q", "Mouse3"]) && K(classic, "Y").SequenceEqual(["F", "E"])
              && K(classic, "B").SequenceEqual(["Backspace"]) && K(classic, "LT").SequenceEqual(["Z"]) && K(classic, "View").SequenceEqual(["V", "M"]),
            "darner controls: classic profile shows CLASSIC_PRESET");
        check(DarnerControls.Read("sensitivity = 2\n").Profile == "classic", "darner controls: no profile and no keys is Classic PC (infer_profile)");
        var custom = DarnerControls.Read("profile = custom\njump = E\n");
        check(K(custom, "RS").SequenceEqual(["C"]) && K(custom, "RT").SequenceEqual(["X"]), "darner controls: custom uses the built-in keys for what is missing");
        check(DarnerControls.Read("profile = darner\nrs = foo\n").Keys["RS"].SequenceEqual(["C"]), "darner controls: a darner line with no usable key gets the built-in key, not PRESET");
    }

    static void KeyNames(Action<bool, string> check)
    {
        Bindings.AllowWheel = true;
        var names = new List<string>();
        foreach (var key in Enum.GetValues<Avalonia.Input.Key>())
            if (Bindings.FromAvaloniaKey(key) is { } n) names.Add(n);
        names.AddRange(["Mouse1", "Mouse2", "Mouse3", "Mouse4", "Mouse5", "WheelUp", "WheelDown", "Shift", "Ctrl", "Alt", "Enter", "Backspace", "Esc", "Space", "Tab"]);
        var bad = names.Where(n => !Bindings.IsValidKey(n) || DarnerControls.ToDarner(n) is not { } d || DarnerControls.ParseVk(d) != DarnerControls.ParseVk(n)
                                   || DarnerControls.FromDarner(d) is not { } back || !back.Equals(n, StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        check(bad.Count == 0, "darner controls: every key the launcher can write is read by Darner's parse_vk and comes back the same" + (bad.Count > 0 ? ": " + string.Join(", ", bad) : ""));
        check(DarnerControls.ToDarner("0x70") == "F1" && DarnerControls.ToDarner("0x14") == "CapsLock" && DarnerControls.ToDarner("0x6B") == "NumAdd"
              && DarnerControls.ToDarner("0xA0") == "LShift" && DarnerControls.ToDarner("0xE2") == "0xE2" && DarnerControls.ToDarner("Mouse1") == "Mouse1"
              && DarnerControls.ToDarner("shift") == "Shift" && DarnerControls.ToDarner("WheelUp") == "WheelUp" && DarnerControls.ToDarner("q") == "Q",
            "darner controls: launcher names are written as Darner's names (F1, CapsLock, NumAdd...)");
        check(DarnerControls.FromDarner("CAPSLOCK") == "0x14" && DarnerControls.FromDarner("Escape") == "Esc" && DarnerControls.FromDarner("SPACE") == "Space"
              && DarnerControls.FromDarner("MOUSE3") == "Mouse3" && DarnerControls.FromDarner("NUMADD") == "0x6B" && DarnerControls.FromDarner("LMB") == "Mouse1"
              && DarnerControls.FromDarner("Return") == "Enter" && DarnerControls.FromDarner("bogus") is null && DarnerControls.FromDarner("0x00") is null,
            "darner controls: Darner's names (F1, Classic PC, hand edits) come back as the launcher's; unknown ones are dropped like Darner does");
    }

    static void Sensitivity(Action<bool, string> check)
    {
        check(DarnerControls.LegacySensitivity("Sensitivity = 0.135") is { } one && Math.Abs(one - 1) < 1e-9, "darner controls: the old 0.135 is the multiplier 1.0 (legacy_sensitivity)");
        check(DarnerControls.LegacySensitivity("sensitivity = 0.27") is { } two && Math.Abs(two - 2) < 1e-9, "darner controls: 0.27 is 2.0");
        check(DarnerControls.LegacySensitivity("Sensitivity = 0.001") == DarnerControls.MinSensitivity && DarnerControls.LegacySensitivity("Sensitivity = 9") == DarnerControls.MaxSensitivity
              && DarnerControls.LegacySensitivity("A = Space") is null, "darner controls: converted sensitivity is clamped to 0.05-10");
        check(DarnerControls.Read("sensitivity = 1.5").Sensitivity == 1.5 && DarnerControls.Read("mouse_sensitivity = 2").Sensitivity == 2
              && DarnerControls.Read("sensitivity = 0.001").Sensitivity == 1 && DarnerControls.Read(null).Sensitivity == 1, "darner controls: sensitivity (or mouse_sensitivity) as the game reads it, 1.0 by default");
        var st = DarnerControls.Load(Path.Combine(Path.GetTempPath(), "nao-existe-" + Guid.NewGuid() + ".ini"), null);
        st.Sensitivity = 2.5;
        check(DarnerControls.WithChanges("profile = darner\nmouse_sensitivity = 3\n", st) == "profile = darner\nsensitivity = 2.50\n", "darner controls: sensitivity is written as Darner writes it (two decimals, mouse_sensitivity collapses)");
        st.Sensitivity = 20;
        check(DarnerControls.WithChanges("profile = darner\n", st).Contains("sensitivity = 10.00"), "darner controls: sensitivity is clamped to 10");
    }

    static void Changes(Action<bool, string> check, string root)
    {
        var dir = Path.Combine(root, "changes");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "controls.ini");
        const string original = "# feito à mão\r\nprofile = darner\r\nA = Space\r\nwalk = G\r\nsensitivity = 1.25\r\nenabled = 1\r\n";
        File.WriteAllText(path, original);
        var st = DarnerControls.Load(path, null);
        check(st.FromFile && st.Sensitivity == 1.25 && st.Keys["A"].SequenceEqual(["Space"]), "darner controls: TECLAS reads the controls.ini");
        DarnerControls.Save(st, path, null);
        check(File.ReadAllText(path) == original, "darner controls: saving with nothing changed leaves the file as it is");
        st.Keys["A"] = ["Shift", "0x14"];
        DarnerControls.Save(st, path, null);
        var text = File.ReadAllText(path);
        var parsed = DarnerControls.Parse(text);
        check(text.StartsWith("# feito à mão\r\nprofile = darner\r\nsprint = Shift, CapsLock\r\nwalk = G\r\nsensitivity = 1.25\r\nenabled = 1\r\n", StringComparison.Ordinal)
              && !parsed.ContainsKey("a"), "darner controls: a changed key goes in place as sprint (the A line goes), the rest stays");
        check(DarnerControls.Lines.All(l => parsed.ContainsKey(l.Key)) && parsed["profile"] == "darner", "darner controls: every action gets its one line; the darner profile stays");
        st.Keys["View"].Clear();
        DarnerControls.Save(st, path, null);
        check(DarnerControls.Parse(File.ReadAllText(path))["view"] == "none" && DarnerControls.Load(path, null).Keys["View"].Count == 0,
            "darner controls: a button without keys is written as none (not left out: the profile would put its keys back)");

        var classic = DarnerControls.WithChanges("profile = classic\n", With(DarnerControls.Read("profile = classic\n"), "X", ["Space"]));
        var cp = DarnerControls.Parse(classic);
        check(cp["profile"] == "custom" && cp["walk"] == "G" && cp["horn"] == "G" && cp["jump"] == "Space", "darner controls: editing classic turns it custom and keeps the classic keys the screen does not show");
        var sensOnly = DarnerControls.Read("profile = classic\n");
        var stSens = With(sensOnly, null, null);
        stSens.Sensitivity = 2;
        check(DarnerControls.Parse(DarnerControls.WithChanges("profile = classic\n", stSens))["profile"] == "classic", "darner controls: changing only the sensitivity keeps the profile");

        var fresh = Path.Combine(dir, "novo", "controls.ini");
        var legacy = Path.Combine(dir, "bindings.ini");
        File.WriteAllText(legacy, "Sensitivity = 0.27\r\nA = Space\r\nRT = Mouse1\r\nLookUp = I\r\n");
        var shown = DarnerControls.Load(fresh, legacy);
        check(!shown.FromFile && shown.Keys["A"].SequenceEqual(["Space"]) && shown.Keys["RT"].SequenceEqual(["Mouse1"]) && shown.Keys["B"].Count == 0 && Math.Abs(shown.Sensitivity - 2) < 1e-9,
            "darner controls: without controls.ini, the old bindings.ini shows as Darner imports it (import_legacy)");
        DarnerControls.SetEnabled(fresh, legacy, true);
        var created = DarnerControls.Parse(File.ReadAllText(fresh));
        check(created["profile"] == "darner" && created["enabled"] == "1" && created["sprint"] == "Space" && created["look_up"] == "I" && created["handbrake"] == "Space",
            "darner controls: the first file the launcher writes is the one Darner would have made (darner profile, imported keys)");
        File.Delete(fresh);
        DarnerControls.Save(DarnerControls.Load(fresh, null), fresh, null);
        check(File.Exists(fresh) && DarnerControls.Parse(File.ReadAllText(fresh))["profile"] == "darner", "darner controls: saving without a file creates it with the darner profile");

        File.WriteAllText(path, "# eu\nprofile = classic\nsensitivity = 2\nenabled = 1\njump = E\nwalk = G\nlookup = I\n");
        DarnerControls.Reset(path);
        var after = File.ReadAllText(path);
        check(after == "# eu\nprofile = darner\nsensitivity = 2\nenabled = 1\n", "darner controls: PADRÃO writes profile = darner and drops the binding lines");
        var back = DarnerControls.Load(path, null);
        check(back.Keys["X"].SequenceEqual(["Space"]) && back.Sensitivity == 2, "darner controls: after PADRÃO the screen shows the Darner profile, sensitivity kept");
    }

    static Bindings.State With(DarnerControls.View v, string? action, List<string>? keys)
    {
        var st = new Bindings.State { Sensitivity = v.Sensitivity };
        foreach (var (k, list) in v.Keys) st.Keys[k] = list.ToList();
        if (action is not null) st.Keys[action] = keys!;
        return st;
    }

    static void Migration(Action<bool, string> check, string root, string home)
    {
        var game = Path.Combine(root, "jogo");
        var bin = Path.Combine(game, Darner.Folder);
        var exe = Path.Combine(bin, Darner.ExeName);
        Directory.CreateDirectory(bin);
        File.WriteAllText(exe, "darner");
        var data = Path.Combine(home, "data");
        var order = DarnerControls.MigrationSources(exe, data);
        check(order.SequenceEqual([Path.Combine(game, "controls.ini"), Path.Combine(game, "data", "7952987A", "controls.ini"), Path.Combine(bin, "controls.ini"),
                                   Path.Combine(data, "7952987A", "controls.ini")]),
            "darner controls: the old places are looked at in Darner's order (game folder, its data, darner.exe's folder, the title settings folder)");
        check(DarnerControls.MigrationSources(null, data).SequenceEqual([Path.Combine(data, "7952987A", "controls.ini")]), "darner controls: without darner.exe only the settings folder");

        var target = DarnerControls.FilePath;
        check(target == Path.Combine(home, "controls.ini"), "darner controls: the launcher's controls.ini is in the Darner folder");
        Directory.CreateDirectory(Path.Combine(data, "7952987A"));
        File.WriteAllText(Path.Combine(data, "7952987A", "controls.ini"), "jump = E\n");
        File.WriteAllText(Path.Combine(bin, "controls.ini"), "jump = Q\n");
        check(DarnerControls.Migrate(exe, target, data) == Path.Combine(bin, "controls.ini") && File.ReadAllText(target) == "jump = Q\n",
            "darner controls: the first existing old controls.ini (the F1 one beside darner.exe) is copied once");
        File.WriteAllText(Path.Combine(game, "controls.ini"), "jump = Z\n");
        check(DarnerControls.Migrate(exe, target, data) is null && File.ReadAllText(target) == "jump = Q\n", "darner controls: once it exists nothing is copied again");

        var gameExe = Path.Combine(game, "game_scarlett_master.exe");
        var nw = Darner.PlayInfo(exe, gameExe, newBase: true);
        check(nw.Environment["DARNER_CONTROLS_INI"] == target && !nw.Environment.ContainsKey("DARNER_MNK_BINDINGS"), "darner controls: the new base starts with DARNER_CONTROLS_INI on the launcher's controls.ini");
        var old = Darner.PlayInfo(exe, gameExe, newBase: false);
        check(!old.Environment.ContainsKey("DARNER_CONTROLS_INI"), "darner controls: the old base starts as before (no DARNER_CONTROLS_INI)");

        File.Delete(target);
        foreach (var f in DarnerControls.MigrationSources(exe, data).Where(File.Exists)) File.Delete(f);
        File.WriteAllText(DarnerControls.LegacyFile, "A = Space\r\n");
        var legacy = Darner.PlayInfo(exe, gameExe, newBase: true);
        check(legacy.Environment["DARNER_MNK_BINDINGS"] == DarnerControls.LegacyFile && !File.Exists(target),
            "darner controls: with no controls.ini yet, the launcher's old bindings.ini goes to DARNER_MNK_BINDINGS (Darner imports it)");
        File.Delete(DarnerControls.LegacyFile);
    }

    static void Caches(Action<bool, string> check, string root)
    {
        var home = Path.Combine(root, "cache-home");
        Directory.CreateDirectory(home);
        var next = Path.Combine(home, "cache-next");
        var old = Path.Combine(home, "cache");
        check(Darner.CacheDirsIn(home).SequenceEqual([next, old]), "darner cache: both folders (cache-next of the new base, cache of the old one)");
        check(Darner.CacheDirIn(home, newBase: true) == next && Darner.CacheDirIn(home, newBase: false) == old, "darner cache: new base cache-next, old base cache");
        check(Darner.CacheDirIn(home) == next, "darner cache: unknown version and nothing there: cache-next");
        Directory.CreateDirectory(old);
        check(Darner.CacheDirIn(home) == old, "darner cache: unknown version with only the old cache: cache");
        Directory.CreateDirectory(next);
        check(Darner.CacheDirIn(home) == next, "darner cache: unknown version with both: cache-next first");
    }
}
