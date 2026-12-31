using System.Text;
using LauncherDoRafa;

/// <summary>A tela de teclas do truekeys: ler e trocar só o lado esquerdo das linhas certas do truekeys.ini.</summary>
static class TrueKeysKeysTests
{
    // um pedaço do truekeys.ini padrão (v0.2.2), com as linhas que a tela mexe e vizinhas que não podem mudar
    private static readonly string Ini = Raw.Replace("\r\n", "\n"); // o checkout do CI pode trazer este arquivo com CRLF

    private const string Raw = """
        [options]
        aim_key = Mouse2
        tap_ms = 120

        [native]
        # On foot
        Space = JUMP
        LCtrl = DUCK DIVE   # DIVE: swimming
        LShift = SPRINT ACCURATE_AIM VEH_PUSHBIKE_SPRINT_ALT   # bicycle sprint too
        F = ENTER QUICK_SWAP_WEAPON PARACHUTE_DETACH
        E = CONTEXT CONTEXT_Y LOOT TALK INTERACT_LOCKON_Y DYNAMIC_SCENARIO PICKUP
        Q = COVER
        R = RELOAD MELEE_FIRE
        G = QUICK_THROW QUICK_THROW_AIM
        T = DETONATE
        B = PING
        N = PHONE
        Z = SELECT_RADAR_MODE MAINTAIN_RADAR_MODE REVEAL_HUD
        C = LOOK_BEHIND
        V = NEXT_CAMERA
        M = MAP
        Mouse1 = ATTACK DRAW_WEAPON
        Mouse1 = MELEE_GRAPPLE_ATTACK MELEE_GRAPPLE_ATTACK_HOLD_ON
        Mouse2 = AIM INTERACT_LOCKON MELEE_STRAFE
        F = VEH_EXIT
        G = VEH_HORN
        H = VEH_HEADLIGHT_NEXT VEH_SHUFFLE
        X = VEH_DUCK
        Space = VEH_HANDBRAKE VEH_HANDBRAKE_ALT VEH_PUSHBIKE_JUMP
        B = VEH_CAR_BOOST
        Mouse1 = VEH_ATTACK VEH_CAR_ATTACK
        Mouse2 = VEH_AIM VEH_CAR_AIM
        W = VEH_BOAT_ACCELERATE VEH_FLY_THROTTLE_UP
        S = VEH_BRAKE VEH_CAR_BRAKE
        Num7 = VEH_FLY_SELECT_TARGET_LEFT
        Num9 = VEH_FLY_SELECT_TARGET_RIGHT
        W = GAME_MENU_STICK_UP FRONTEND_NAV_UP

        [mouse]
        camera = native
        sensitivity = 1.0
        aim_sensitivity = 0.7
        # Vehicles: off, on or auto.
        vehicle_auto_center = off

        [common]
        P = key:Esc   # pause, as Esc

        [foot]
        W = @LS_UP
        S = @LS_DOWN
        A = @LS_LEFT
        D = @LS_RIGHT
        R = MELEE_ATTACK MELEE_ATTACK_HOLD_ON

        [aim : -]
        X = key:Left   # switch shoulder

        [vehicle]
        W = LOCKPICK_LEFT_UD*-1 VEH_ACCELERATE*level VEH_CAR_ACCELERATE*level
        S = LOCKPICK_LEFT_UD
        A = @STEER_LEFT
        D = @STEER_RIGHT
        Num8 = pad:LS_UP
        Num5 = pad:LS_DOWN
        Q = toggle:key:F15 toggle:layer:radio

        [car : vehicle]
        Num8 = VEH_ARTICULATED_ARM_MOVE_UD*-1 VEH_MOVE_UD*-1
        Num5 = VEH_ARTICULATED_ARM_MOVE_UD VEH_MOVE_UD

        [heli : vehicle]
        A =
        Num8 = @PITCH_DOWN
        Num5 = @PITCH_UP
        Num4 = @ROLL_LEFT
        Num6 = @ROLL_RIGHT

        [plane : vehicle]
        Num8 = @PITCH_DOWN
        Num5 = @PITCH_UP
        Num4 = @ROLL_LEFT
        Num6 = @ROLL_RIGHT
        """;

    public static void Run(string root, Action<bool, string> check)
    {
        var none = new Dictionary<string, string>();
        var now = TrueKeysKeys.Current(Ini, none);
        check(TrueKeysKeys.Actions.All(a => now[a.Id] == a.Default), "truekeys keys: every action finds its line, with the default key");
        check(TrueKeysKeys.Actions.All(a => TrueKeysKeys.IsKey(a.Default)), "truekeys keys: every default is a key truekeys reads");
        check(TrueKeysKeys.Actions.Select(a => a.Id).Distinct().Count() == TrueKeysKeys.Actions.Length, "truekeys keys: ids are unique");
        check(TrueKeysKeys.Current(null, new Dictionary<string, string> { ["jump"] = "K" })["jump"] == "K", "truekeys keys: without the file, the saved key shows");
        var all = TrueKeysKeys.Actions.Concat(TrueKeysKeys.Info).ToList();
        check(all.Select(a => a.Id).Distinct().Count() == all.Count, "truekeys keys: fixed keys have ids of their own");
        check(all.All(a => TrueKeysKeys.Short(a.Id) != a.Id), "truekeys keys: every action has a short name for the drawn key");
        check(TrueKeysKeys.Info.All(a => TrueKeysKeys.IsKey(a.Default) || a.Default.StartsWith("Wheel")), "truekeys keys: fixed defaults are keys or the wheel");
        var info = TrueKeysKeys.Current("[foot]\nX = tap:key:Tab\nY = weapon:1\n", none, TrueKeysKeys.Info);
        check(info["holster"] == "X" && info["slot1"] == "Y" && info["focus"] == "CapsLock", "truekeys keys: fixed keys are read from the file, else the default");
        check(TrueKeysKeys.Apply(Ini, new Dictionary<string, string> { ["holster"] = "K" }) == Ini, "truekeys keys: fixed keys are never written");

        // o mapa por situação (as 11 abas, como no mapa do truekeys)
        var ids = all.ToDictionary(a => a.Id);
        var entries = TrueKeysMap.States.SelectMany(s => s.Entries).ToList();
        check(TrueKeysMap.States.Length == 11 && TrueKeysMap.States.Select(s => s.Id).Distinct().Count() == 11, "truekeys map: the 11 situations of the truekeys map");
        check(entries.All(e => e.Link is null || ids.ContainsKey(e.Link)), "truekeys map: every link is a launcher action");
        check(entries.All(e => e.Link is null || ids[e.Link].Default == e.Key || e.Key == "Wheel" && ids[e.Link].Default.StartsWith("Wheel")),
            "truekeys map: a linked entry starts on the action's default key");
        check(entries.All(e => e.Key is "Wheel" or "Move" || TrueKeysKeys.IsKey(e.Key)), "truekeys map: every key is one truekeys reads");
        check(TrueKeysKeys.Actions.All(a => entries.Any(e => e.Link == a.Id)), "truekeys map: every action you can change shows in some situation");
        check(TrueKeysMap.States.All(s => s.Entries.GroupBy(e => e.Key).All(g => g.Count() == 1)), "truekeys map: one entry per key in each situation");
        var bike = TrueKeysKeys.Apply("[bicycle : vehicle]\nW = VEH_PUSHBIKE_PEDAL VEH_PUSHBIKE_PEDAL_ALT\n[boat : vehicle]\nA = LOCKPICK_LEFT_LR*-1 VEH_BOAT_TURN_LR*-1 VEH_BOAT_TURN_LEFT_ONLY\n",
            new Dictionary<string, string> { ["accelerate"] = "Up", ["steerleft"] = "J" });
        check(bike.Contains("Up = VEH_PUSHBIKE_PEDAL") && bike.Contains("J = LOCKPICK_LEFT_LR*-1 VEH_BOAT_TURN"), "truekeys keys: pedal and boat steering move with accelerate and steer");
        // teclado sem o bloco numérico: um clique, e nada mais fica no numérico; as letras não batem com as outras do veículo
        var noPad = TrueKeysKeys.Apply(Ini, TrueKeysKeys.NoNumpad);
        check(!noPad.Contains("Num") && noPad.Contains("I = pad:LS_UP") && noPad.Contains("K = VEH_ARTICULATED_ARM_MOVE_UD VEH_MOVE_UD") && noPad.Split("I = @PITCH_DOWN").Length == 3
              && noPad.Split("L = @ROLL_RIGHT").Length == 3 && noPad.Contains("U = VEH_FLY_SELECT_TARGET_LEFT"), "truekeys no numpad: lean, arm, pitch, roll and targets all leave the numpad");
        check(TrueKeysKeys.Apply(noPad, TrueKeysKeys.NoNumpad.Keys.ToDictionary(k => k, k => ids[k].Default)) == Ini, "truekeys no numpad: going back gives the same file");
        check(TrueKeysKeys.NoNumpad.All(k => TrueKeysKeys.Actions.All(a => a.Id == k.Key || (TrueKeysKeys.NoNumpad.GetValueOrDefault(a.Id) ?? a.Default) != k.Value || !TrueKeysKeys.SameMoment(a, ids[k.Key]))),
            "truekeys no numpad: the letters don't clash with any default key of the vehicle");
        check(!TrueKeysKeys.SameMoment(ids["leanfwd"], ids["pitchdown"]) && TrueKeysKeys.SameMoment(ids["pitchdown"], ids["accelerate"]) && !TrueKeysKeys.SameMoment(ids["pitchdown"], ids["jump"])
              && TrueKeysKeys.SameMoment(ids["map"], ids["pitchup"]), "truekeys keys: a bike and an aircraft never share the moment");
        check(TrueKeysKeys.Apply(Ini, none) == Ini, "truekeys keys: nothing saved leaves the file as it is");
        // controle conectado com o jogo aberto: host_pad = keep deixa ele valer; desconectou, volta para ignore
        var pad = "[options]\r\nhost_pad = ignore   # comentario\r\n[mouse]\r\nhost_pad = ignore\r\n";
        var kept = TrueKeysKeys.WithHostPad(pad, keep: true);
        check(kept == "[options]\r\nhost_pad = keep   # comentario\r\n[mouse]\r\nhost_pad = ignore\r\n", "truekeys pad: keep only in [options], keeping the comment and CRLF");
        check(TrueKeysKeys.WithHostPad(kept, keep: false) == pad, "truekeys pad: back to ignore gives the same file");
        check(TrueKeysKeys.WithHostPad("[options]\nhold_ms = 1\n", keep: true) == "[options]\nhold_ms = 1\n", "truekeys pad: no host_pad line, no change");

        var saved = new Dictionary<string, string>
        {
            ["jump"] = "K", ["aim"] = "Mouse4", ["accelerate"] = "Up", ["duck"] = "C", ["pause"] = "F12",
            [TrueKeysKeys.Sensitivity] = "1.75", ["nada"] = "Q", ["horn"] = "nao-e-tecla",
        };
        var after = TrueKeysKeys.Apply(Ini, saved);
        var lines = after.Split('\n');
        check(lines.Contains("K = JUMP") && lines.Contains("Space = VEH_HANDBRAKE VEH_HANDBRAKE_ALT VEH_PUSHBIKE_JUMP"),
            "truekeys keys: jump moves, the handbrake on the same key stays");
        check(lines.Contains("C = DUCK DIVE   # DIVE: swimming"), "truekeys keys: the comment after the line stays");
        check(lines.Contains("aim_key = Mouse4") && lines.Contains("Mouse4 = AIM INTERACT_LOCKON MELEE_STRAFE"), "truekeys keys: aim moves aim_key too");
        check(lines.Contains("Up = LOCKPICK_LEFT_UD*-1 VEH_ACCELERATE*level VEH_CAR_ACCELERATE*level") && lines.Contains("Up = VEH_BOAT_ACCELERATE VEH_FLY_THROTTLE_UP")
              && lines.Contains("W = GAME_MENU_STICK_UP FRONTEND_NAV_UP") && lines.Contains("W = @LS_UP"),
            "truekeys keys: accelerate moves the car and boat lines, walking and menus keep W");
        check(lines.Contains("F12 = key:Esc   # pause, as Esc"), "truekeys keys: pause moves");
        check(lines.Contains("sensitivity = 1.75") && lines.Contains("aim_sensitivity = 0.7"), "truekeys keys: only [mouse] sensitivity changes");
        check(lines.Contains("G = VEH_HORN"), "truekeys keys: a saved value that is not a key is left out");
        check(TrueKeysKeys.Current(after, none)["jump"] == "K" && TrueKeysKeys.CurrentSensitivity(after, none) == 1.75,
            "truekeys keys: the file reads back what was written");
        check(TrueKeysKeys.Apply(after, saved) == after, "truekeys keys: applying twice changes nothing");
        // a câmera do veículo: um seletor no lugar de editar o truekeys.ini à mão
        check(TrueKeysKeys.HasAutoCenter(after) && TrueKeysKeys.CurrentAutoCenter(after, none) == "off" && TrueKeysKeys.CurrentAutoCenter(null, none) == "off",
            "truekeys auto center: off by default, as truekeys ships");
        var centered = TrueKeysKeys.Apply(after, new Dictionary<string, string> { [TrueKeysKeys.AutoCenter] = "auto" });
        check(centered.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Contains("vehicle_auto_center = auto") && TrueKeysKeys.CurrentAutoCenter(centered, none) == "auto"
              && TrueKeysKeys.Current(centered, none)["jump"] == "K", "truekeys auto center: the launcher writes the line, nothing else moves");
        check(TrueKeysKeys.Apply(after, new Dictionary<string, string> { [TrueKeysKeys.AutoCenter] = "sempre" }) == after
              && TrueKeysKeys.CurrentAutoCenter(null, new Dictionary<string, string> { [TrueKeysKeys.AutoCenter] = "on" }) == "on"
              && !TrueKeysKeys.HasAutoCenter("[mouse]\nsensitivity = 1.0\n"), "truekeys auto center: only off, on and auto; old files without the line are left alone");
        check(after.Split('\n').Length == Ini.Split('\n').Length, "truekeys keys: no line added or removed");

        // no arquivo de verdade: CRLF e BOM ficam, e o arquivo some se não existir
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, TrueKeys.Ini);
        check(!TrueKeysKeys.ApplyToGame(root, saved), "truekeys keys: no file, nothing written");
        File.WriteAllText(path, Ini.Replace("\n", "\r\n"), new UTF8Encoding(true));
        check(TrueKeysKeys.ApplyToGame(root, saved), "truekeys keys: the game file is changed");
        var bytes = File.ReadAllBytes(path);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        check(bytes[0] == 0xEF && text.Contains("K = JUMP\r\n") && !text.Replace("\r\n", "").Contains('\n'), "truekeys keys: BOM and CRLF are kept");
        check(!TrueKeysKeys.ApplyToGame(root, saved), "truekeys keys: same keys again, the file is not touched");
        check(!File.Exists(path + ".launcher"), "truekeys keys: no temporary file is left");

        check(TrueKeysKeys.FromAvaloniaKey(Avalonia.Input.Key.LeftCtrl) == "LCtrl" && TrueKeysKeys.FromAvaloniaKey(Avalonia.Input.Key.NumPad5) == "Num5"
              && TrueKeysKeys.FromAvaloniaKey(Avalonia.Input.Key.F11) == "F11" && TrueKeysKeys.FromAvaloniaKey(Avalonia.Input.Key.OemSemicolon) == "Semicolon",
            "truekeys keys: launcher keys map to truekeys names");
        check(TrueKeysKeys.Display("Semicolon") == Bindings.Display("0xBA") && TrueKeysKeys.Display("Num5") == Bindings.Display("0x65"),
            "truekeys keys: shown with the ABNT symbols, as on the Victory screen");
    }
}
