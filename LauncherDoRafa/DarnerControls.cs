using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace LauncherDoRafa;

/// <summary>
/// TECLAS E MOUSE do Darner da BASE NOVA (v2026.12.10.01 em diante): o controls.ini, o mesmo arquivo do F1 &gt; Controls
/// do jogo. A base nova não lê mais o bindings.ini da pasta do Darner (só o controls.ini; o bindings.ini antigo ela só
/// importa uma vez, de DARNER_MNK_BINDINGS ou %LOCALAPPDATA%\darner\bindings.ini: darner::read_legacy), por isso as
/// teclas que o launcher gravava lá não valiam mais.
///
/// Tudo aqui segue crates\darner-hle\src\modules\gameinput\mouse.rs (v2026.12.11.02):
///   - onde ele procura (store(), o primeiro que dá para ler): DARNER_CONTROLS_INI; &lt;pasta acima do darner.exe&gt;\controls.ini
///     e \data\7952987A\controls.ini; &lt;pasta do darner.exe&gt;\controls.ini; a pasta de trabalho; e a pasta do
///     settings.ini do jogo (&lt;home&gt;\data\7952987A). O F1 grava onde achou, ou em DARNER_CONTROLS_INI, ou ao lado do
///     darner.exe (default_controls_save_path). O launcher abre a base nova com DARNER_CONTROLS_INI =
///     &lt;pasta do Darner&gt;\controls.ini: um arquivo só para o launcher e o F1, que fica na pasta do launcher (passa pelas
///     atualizações do Darner e sai no "apagar tudo");
///   - o formato (parse_ini_text): "chave = Tecla1, Tecla2", chave sem diferença de maiúsculas, ; e # comentam, linha vazia
///     não conta, a última repetida ganha. Cada botão aceita o nome antigo do bindings.ini e o nome novo (build_bindings),
///     na ordem de lá (para a maioria o antigo primeiro); "none" ou "unbound" deixa sem tecla;
///   - o perfil (profile = darner | classic | modern | custom): sem arquivo, o Darner usa o perfil darner (darner::PRESET);
///     no darner, o que faltar no arquivo vem do PRESET (load_profile); mudar uma tecla mantém o darner e transforma o
///     classic e o modern em custom (mark_custom);
///   - a sensibilidade é um MULTIPLICADOR (1,0 = padrão, de 0,05 a 10: MIN_SENS/MAX_SENS), não a do bindings.ini do
///     Victory (0,135, a do analógico: darner::legacy_sensitivity divide por 0,135);
///   - enabled = 1 liga o mouse e teclado (sem a linha: desligado).
/// </summary>
public static class DarnerControls
{
    public const string FileName = "controls.ini";

    /// <summary>O controls.ini que o launcher e o F1 usam na base nova (DARNER_CONTROLS_INI).</summary>
    public static string FilePath => Path.Combine(Darner.Home, FileName);

    /// <summary>O bindings.ini que o launcher gravava para a base antiga (na pasta do Darner).</summary>
    public static string LegacyFile => Path.Combine(Darner.Home, "bindings.ini");

    /// <summary>Uma ação da tela TECLAS numa linha do controls.ini: o nome novo, os outros nomes (apagados ao gravar) e a ordem que o Darner lê.</summary>
    public sealed record Line(string Action, string Key, string[] Aliases, string[] ReadOrder);

    /// <summary>As ações da tela (Bindings.Actions) e a linha de cada uma (build_bindings e CONTROLS no mouse.rs).</summary>
    public static readonly Line[] Lines =
    [
        new("MoveUp", "move_up", ["moveup"], ["moveup", "move_up"]),
        new("MoveDown", "move_down", ["movedown"], ["movedown", "move_down"]),
        new("MoveLeft", "move_left", ["moveleft"], ["moveleft", "move_left"]),
        new("MoveRight", "move_right", ["moveright"], ["moveright", "move_right"]),
        new("RT", "shoot_key", ["rt"], ["rt", "shoot_key"]),
        new("LT", "aim_key", ["lt"], ["lt", "aim_key"]),
        new("RB", "cover", ["rb"], ["rb", "cover"]),
        new("LB", "weapon_wheel", ["lb"], ["lb", "weapon_wheel"]),
        new("A", "sprint", ["a"], ["a", "sprint"]),
        new("B", "reload", ["b"], ["b", "reload"]),
        new("X", "jump", ["x"], ["x", "jump"]),
        new("Y", "enter_vehicle", ["y"], ["y", "enter_vehicle"]),
        new("LS", "crouch", ["ls"], ["ls", "crouch"]),
        new("RS", "look_behind", ["rs"], ["rs", "look_behind"]),
        new("Menu", "menu", ["start"], ["menu", "start"]),
        new("View", "view", ["back", "select"], ["view", "back", "select"]),
        new("DpadUp", "dpad_up", ["dpadup"], ["dpadup", "dpad_up"]),
        new("DpadDown", "dpad_down", ["dpaddown"], ["dpaddown", "dpad_down"]),
        new("DpadLeft", "dpad_left", ["dpadleft"], ["dpadleft", "dpad_left"]),
        new("DpadRight", "dpad_right", ["dpadright"], ["dpadright", "dpad_right"]),
    ];

    /// <summary>Todas as chaves de tecla do controls.ini e os outros nomes delas (CONTROLS no mouse.rs).</summary>
    public static readonly (string Key, string[] Aliases)[] Controls =
    [
        ("move_up", ["moveup"]), ("move_down", ["movedown"]), ("move_left", ["moveleft"]), ("move_right", ["moveright"]),
        ("look_up", ["lookup"]), ("look_down", ["lookdown"]), ("look_left", ["lookleft"]), ("look_right", ["lookright"]),
        ("sprint", ["a"]), ("jump", ["x"]), ("reload", ["b"]), ("enter_vehicle", ["y"]), ("interact", []),
        ("weapon_wheel", ["lb"]), ("cover", ["rb"]), ("crouch", ["ls"]), ("look_behind", ["rs"]), ("focus", []),
        ("menu", ["start"]), ("view", ["back", "select"]),
        ("dpad_up", ["dpadup"]), ("dpad_down", ["dpaddown"]), ("dpad_left", ["dpadleft"]), ("dpad_right", ["dpadright"]),
        ("shoot_key", ["rt"]), ("aim_key", ["lt"]), ("handbrake", ["driverhandbrake"]), ("right_stick_mouse", ["rightstickmouse"]),
        ("walk", []), ("horn", []), ("radio_wheel", []), ("headlights", []), ("left_stick_drag", []), ("right_stick_drag", []),
        ("flight_throttle_up", ["flightthrottleup"]), ("flight_throttle_down", ["flightthrottledown"]),
        ("flight_yaw_left", ["flightyawleft"]), ("flight_yaw_right", ["flightyawright"]),
        ("flight_pitch_down", ["flightpitchdown"]), ("flight_pitch_up", ["flightpitchup"]),
        ("flight_roll_left", ["flightrollleft"]), ("flight_roll_right", ["flightrollright"]),
        ("flight_fire", ["flightfire"]), ("flight_gear", ["flightgear"]),
    ];

    /// <summary>Os nomes que o PADRÃO tira do arquivo (binding_key_names no mouse.rs): todas as teclas, nada das opções.</summary>
    public static IReadOnlyList<string> BindingKeyNames { get; } =
        Controls.SelectMany(c => c.Aliases.Prepend(c.Key)).Concat(["melee", "confirm", "cancel", "pause", "map"]).ToArray();

    /// <summary>O perfil Darner (darner::PRESET em mouse\darner.rs): o padrão de um controls.ini novo.</summary>
    public static readonly (string Key, string Value)[] Preset =
    [
        ("move_up", "W"), ("move_down", "S"), ("move_left", "A"), ("move_right", "D"),
        ("look_up", "none"), ("look_down", "none"), ("look_left", "none"), ("look_right", "none"),
        ("shoot_key", "Mouse1"), ("aim_key", "Mouse2"),
        ("sprint", "Shift, Enter"), ("reload", "R, Backspace"), ("jump", "Space"),
        ("enter_vehicle", "F"), ("weapon_wheel", "Tab"), ("cover", "Q"),
        ("crouch", "Ctrl"), ("look_behind", "Mouse3"), ("view", "V"), ("menu", "Esc"),
        ("dpad_up", "Up"), ("dpad_down", "Down"), ("dpad_left", "Left"), ("dpad_right", "Right"),
        ("handbrake", "Space"), ("focus", "none"), ("right_stick_mouse", "none"),
        ("confirm", "none"), ("cancel", "none"), ("interact", "none"), ("map", "none"), ("pause", "none"),
    ];

    /// <summary>O perfil Classic PC (CLASSIC_PRESET no mouse.rs).</summary>
    public static readonly (string Key, string Value)[] ClassicPreset =
    [
        ("move_up", "W"), ("move_down", "S"), ("move_left", "A"), ("move_right", "D"), ("walk", "G"),
        ("sprint", "SHIFT"), ("jump", "SPACE, B"), ("crouch", "CTRL"), ("reload", "BACKSPACE"), ("enter_vehicle", "F, E"),
        ("interact", "none"), ("weapon_wheel", "TAB"), ("cover", "Q, MOUSE3"), ("look_behind", "C"), ("focus", "CAPSLOCK"),
        ("confirm", "ENTER"), ("cancel", "BACKSPACE"), ("view", "V, M"), ("menu", "ESC"), ("pause", "P"), ("map", "none"),
        ("dpad_up", "UP, T"), ("dpad_down", "DOWN"), ("dpad_left", "LEFT"), ("dpad_right", "RIGHT"),
        ("aim_key", "Z"), ("shoot_key", "X"), ("handbrake", "SPACE"), ("right_stick_mouse", "ALT"),
        ("horn", "G"), ("radio_wheel", "Q"), ("headlights", "H"),
        ("left_stick_drag", "MOUSE4"), ("right_stick_drag", "R, MOUSE5"),
        ("flight_throttle_up", "W, NUMADD"), ("flight_throttle_down", "S, NUMSUBTRACT"),
        ("flight_yaw_left", "A, NUM7"), ("flight_yaw_right", "D, NUM9"),
        ("flight_pitch_down", "NUM8, I"), ("flight_pitch_up", "NUM5, K"),
        ("flight_roll_left", "NUM4, J"), ("flight_roll_right", "NUM6, L"),
        ("flight_fire", "SPACE, NUM0"), ("flight_gear", "G"),
    ];

    /// <summary>
    /// A tecla de cada botão quando a linha existe mas nenhuma tecla dela serve (o padrão do key_for no build_bindings).
    /// Os gatilhos: Mouse2/Mouse1 no perfil darner, Z/X nos outros (single_key).
    /// </summary>
    private static string BuiltIn(string action, string profile) => action switch
    {
        "MoveUp" => "W", "MoveDown" => "S", "MoveLeft" => "A", "MoveRight" => "D",
        "RT" => profile == "darner" ? "Mouse1" : "X", "LT" => profile == "darner" ? "Mouse2" : "Z",
        "RB" => "Q", "LB" => "Tab", "A" => "Shift", "B" => "R", "X" => "Space", "Y" => "F", "LS" => "Ctrl", "RS" => "C",
        "Menu" => "Esc", "View" => "V", "DpadUp" => "Up", "DpadDown" => "Down", "DpadLeft" => "Left", "DpadRight" => "Right",
        _ => "none",
    };

    public const double MinSensitivity = 0.05, MaxSensitivity = 10, DefaultSensitivity = 1.0;

    /// <summary>O que o jogo vai usar, lido de um controls.ini.</summary>
    public sealed class View
    {
        /// <summary>darner, classic, modern ou custom (como o Darner trata o arquivo).</summary>
        public string Profile = "darner";
        public bool Enabled;
        public double Sensitivity = DefaultSensitivity;
        /// <summary>As teclas de cada ação, nos nomes do launcher (Bindings).</summary>
        public Dictionary<string, List<string>> Keys = new(StringComparer.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ nomes das teclas

    /// <summary>A tecla (código virtual do Windows) de um nome, como o parse_vk do Darner. null = o Darner ignora.</summary>
    public static int? ParseVk(string name)
    {
        var s = name.Trim().ToUpperInvariant();
        if (s.Length == 1 && char.IsAsciiLetterOrDigit(s[0])) return s[0];
        if (s.StartsWith("0X", StringComparison.Ordinal)
            && byte.TryParse(s[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex))
            return hex;
        return s switch
        {
            "WHEELUP" => 0x0E, "WHEELDOWN" => 0x0F,
            "MOUSE1" or "LMB" or "LEFTMOUSE" => 0x01, "MOUSE2" or "RMB" or "RIGHTMOUSE" => 0x02, "MOUSE3" or "MMB" => 0x04,
            "MOUSE4" or "XBUTTON1" => 0x05, "MOUSE5" or "XBUTTON2" => 0x06,
            "SPACE" or "SPACEBAR" => 0x20, "SHIFT" => 0x10,
            "LSHIFT" or "LEFT_SHIFT" or "LEFTSHIFT" => 0xA0, "RSHIFT" or "RIGHT_SHIFT" or "RIGHTSHIFT" => 0xA1,
            "CTRL" or "CONTROL" => 0x11,
            "LCTRL" or "LCONTROL" or "LEFT_CTRL" or "LEFTCTRL" => 0xA2, "RCTRL" or "RCONTROL" or "RIGHT_CTRL" or "RIGHTCTRL" => 0xA3,
            "ALT" or "MENU" => 0x12,
            "LALT" or "LMENU" or "LEFT_ALT" or "LEFTALT" => 0xA4, "RALT" or "RMENU" or "RIGHT_ALT" or "RIGHTALT" => 0xA5,
            "TAB" => 0x09, "ENTER" or "RETURN" => 0x0D, "ESC" or "ESCAPE" => 0x1B, "BACKSPACE" or "BACK" => 0x08,
            "UP" or "ARROW_UP" => 0x26, "DOWN" or "ARROW_DOWN" => 0x28, "LEFT" or "ARROW_LEFT" => 0x25, "RIGHT" or "ARROW_RIGHT" => 0x27,
            "CAPSLOCK" or "CAPS" => 0x14, "INSERT" or "INS" => 0x2D, "DELETE" or "DEL" => 0x2E,
            "HOME" => 0x24, "END" => 0x23, "PAGEUP" or "PGUP" => 0x21, "PAGEDOWN" or "PGDN" => 0x22,
            "F1" => 0x70, "F2" => 0x71, "F3" => 0x72, "F4" => 0x73, "F5" => 0x74, "F6" => 0x75,
            "F7" => 0x76, "F8" => 0x77, "F9" => 0x78, "F10" => 0x79, "F11" => 0x7A, "F12" => 0x7B,
            "NUM0" or "NUMPAD0" => 0x60, "NUM1" or "NUMPAD1" => 0x61, "NUM2" or "NUMPAD2" => 0x62, "NUM3" or "NUMPAD3" => 0x63,
            "NUM4" or "NUMPAD4" => 0x64, "NUM5" or "NUMPAD5" => 0x65, "NUM6" or "NUMPAD6" => 0x66, "NUM7" or "NUMPAD7" => 0x67,
            "NUM8" or "NUMPAD8" => 0x68, "NUM9" or "NUMPAD9" => 0x69,
            "NUMMULTIPLY" or "NUMPADMULTIPLY" or "NUM*" => 0x6A, "NUMADD" or "NUMPADADD" or "NUMPLUS" or "NUM+" => 0x6B,
            "NUMSUBTRACT" or "NUMPADSUBTRACT" or "NUMMINUS" or "NUM-" => 0x6D, "NUMDECIMAL" or "NUMPADDECIMAL" or "NUM." => 0x6E,
            "NUMDIVIDE" or "NUMPADDIVIDE" or "NUM/" => 0x6F,
            "MINUS" or "-" => 0xBD, "EQUALS" or "PLUS" or "=" => 0xBB, "COMMA" or "," => 0xBC, "PERIOD" or "DOT" or "." => 0xBE,
            "SLASH" or "/" => 0xBF, "SEMICOLON" or ";" => 0xBA, "LBRACKET" or "[" => 0xDB, "RBRACKET" or "]" => 0xDD,
            "BACKSLASH" or "\\" => 0xDC, "GRAVE" or "TILDE" or "`" => 0xC0, "QUOTE" or "'" => 0xDE,
            _ => null,
        };
    }

    /// <summary>O nome que o Darner grava para uma tecla (vk_name no mouse.rs): o que o F1 mostra.</summary>
    public static string VkName(int vk)
    {
        if (vk == 0x0E) return "WheelUp";
        if (vk == 0x0F) return "WheelDown";
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9') return ((char)vk).ToString();
        return vk switch
        {
            0x01 => "Mouse1", 0x02 => "Mouse2", 0x04 => "Mouse3", 0x05 => "Mouse4", 0x06 => "Mouse5",
            0x20 => "Space", 0x10 => "Shift", 0xA0 => "LShift", 0xA1 => "RShift", 0x11 => "Ctrl", 0xA2 => "LCtrl", 0xA3 => "RCtrl",
            0x12 => "Alt", 0xA4 => "LAlt", 0xA5 => "RAlt", 0x09 => "Tab", 0x0D => "Enter", 0x1B => "Esc", 0x08 => "Backspace",
            0x26 => "Up", 0x28 => "Down", 0x25 => "Left", 0x27 => "Right", 0x14 => "CapsLock", 0x2D => "Insert", 0x2E => "Delete",
            0x24 => "Home", 0x23 => "End", 0x21 => "PageUp", 0x22 => "PageDown",
            >= 0x70 and <= 0x7B => "F" + (vk - 0x70 + 1).ToString(CultureInfo.InvariantCulture),
            >= 0x60 and <= 0x69 => "Num" + (vk - 0x60).ToString(CultureInfo.InvariantCulture),
            0x6A => "NumMultiply", 0x6B => "NumAdd", 0x6D => "NumSubtract", 0x6E => "NumDecimal", 0x6F => "NumDivide",
            0xBD => "Minus", 0xBB => "Equals", 0xBC => "Comma", 0xBE => "Period", 0xBF => "Slash", 0xBA => "Semicolon",
            0xDB => "LBracket", 0xDD => "RBracket", 0xDC => "Backslash", 0xC0 => "Grave", 0xDE => "Quote",
            _ => "0x" + vk.ToString("X2", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>O nome que a tela TECLAS usa para uma tecla (os de Bindings: A-Z, 0-9, os nomes de lá e 0xNN para o resto).</summary>
    public static string LauncherName(int vk)
    {
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9') return ((char)vk).ToString();
        return vk switch
        {
            0x01 => "Mouse1", 0x02 => "Mouse2", 0x04 => "Mouse3", 0x05 => "Mouse4", 0x06 => "Mouse5",
            0x0E => "WheelUp", 0x0F => "WheelDown",
            0x08 => "Backspace", 0x09 => "Tab", 0x0D => "Enter", 0x10 => "Shift", 0x11 => "Ctrl", 0x12 => "Alt", 0x1B => "Esc",
            0x20 => "Space", 0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down",
            _ => "0x" + vk.ToString("X2", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Nome do launcher → nome do Darner ("0x70" vira "F1", "0x14" vira "CapsLock"). null = tecla que o Darner não lê.</summary>
    public static string? ToDarner(string launcherName) => ParseVk(launcherName) is { } vk and > 0 and < 255 ? VkName(vk) : null;

    /// <summary>Nome do Darner (o do F1, do Classic PC, de quem editou à mão) → nome do launcher. null = o Darner ignora essa.</summary>
    public static string? FromDarner(string darnerName) => ParseVk(darnerName) is { } vk and > 0 and < 255 ? LauncherName(vk) : null;

    // ------------------------------------------------------------------ o arquivo

    /// <summary>O texto do controls.ini: UTF-16 pela marca no começo, senão UTF-8 (decode_controls). null = não existe.</summary>
    public static string? ReadText(string path)
    {
        try { return File.Exists(path) ? Decode(File.ReadAllBytes(path)) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static string Decode(byte[] bytes) =>
        bytes is [0xFF, 0xFE, ..] ? Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2)
        : bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2)
        : new UTF8Encoding(false, false).GetString(bytes);

    /// <summary>As linhas como o .lines() do Rust: separa no \n, tira o \r do fim e não cria uma linha vazia depois do último \n.</summary>
    private static List<string> SplitLines(string text)
    {
        var lines = text.Split('\n').Select(l => l.EndsWith('\r') ? l[..^1] : l).ToList();
        if (lines.Count > 0 && lines[^1].Length == 0 && (text.Length == 0 || text.EndsWith('\n'))) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    /// <summary>A parte de uma linha antes do comentário (; ou #), sem espaços.</summary>
    private static string Code(string line)
    {
        var cut = line.IndexOfAny([';', '#']);
        return (cut >= 0 ? line[..cut] : line).Trim();
    }

    /// <summary>As chaves do arquivo como o Darner lê (parse_ini_text): minúsculas, sem comentários e seções, a última ganha.</summary>
    public static Dictionary<string, string> Parse(string text)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in SplitLines(text.TrimStart('﻿')))
        {
            var t = Code(line);
            if (t.Length == 0 || t.StartsWith('[')) continue;
            var eq = t.IndexOf('=');
            if (eq < 0) continue;
            var key = t[..eq].Trim().TrimStart('﻿').ToLowerInvariant();
            var val = t[(eq + 1)..].Trim();
            if (key.Length > 0 && val.Length > 0) d[key] = val;
        }
        return d;
    }

    /// <summary>
    /// Troca "chave = valor" no lugar, mantendo comentários, seções e as outras linhas; as linhas dos outros nomes da mesma
    /// chave saem, para só uma linha decidir (upsert_ini_key no mouse.rs). Sem a chave, ela vai no fim.
    /// </summary>
    public static string Upsert(string text, string key, IReadOnlyCollection<string> aliases, string value)
    {
        bool Target(string k) => k.Equals(key, StringComparison.OrdinalIgnoreCase) || aliases.Any(a => k.Equals(a, StringComparison.OrdinalIgnoreCase));
        var eol = text.Contains("\r\n") ? "\r\n" : "\n";
        var output = new List<string>();
        var replaced = false;
        foreach (var raw in SplitLines(text.TrimStart('﻿')))
        {
            var code = Code(raw);
            var eq = code.IndexOf('=');
            if (code.Length > 0 && !code.StartsWith('[') && eq >= 0 && Target(code[..eq].Trim()))
            {
                if (!replaced) { output.Add($"{key} = {value}"); replaced = true; }
                continue;
            }
            output.Add(raw);
        }
        if (!replaced)
        {
            if (output.Count == 0) output.Add("# Mouse & Keyboard controls for darner (editable live via F10 -> Controls)");
            output.Add($"{key} = {value}");
        }
        return (text.StartsWith('﻿') ? "﻿" : "") + string.Join(eol, output) + eol;
    }

    /// <summary>O texto sem as linhas de <paramref name="names"/> (remove_ini_keys no mouse.rs).</summary>
    public static string RemoveKeys(string text, IReadOnlyCollection<string> names)
    {
        var eol = text.Contains("\r\n") ? "\r\n" : "\n";
        var kept = SplitLines(text.TrimStart('﻿')).Where(raw =>
        {
            var code = Code(raw);
            if (code.Length == 0 || code.StartsWith('[')) return true;
            var eq = code.IndexOf('=');
            return eq < 0 || !names.Any(n => code[..eq].Trim().Equals(n, StringComparison.OrdinalIgnoreCase));
        }).ToList();
        return kept.Count == 0 ? "" : string.Join(eol, kept) + eol;
    }

    private static bool Off(string v) => v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase);

    private static bool HasBinding(Dictionary<string, string> entries, string key) =>
        entries.ContainsKey(key) || Controls.Any(c => c.Key == key && c.Aliases.Any(entries.ContainsKey));

    /// <summary>
    /// O perfil que o Darner dá ao arquivo (infer_profile, simplificado): o escrito nele; sem "profile" e sem nenhuma tecla,
    /// o Classic PC; sem "profile" e com teclas, o de teclas próprias (custom).
    /// </summary>
    public static string ProfileOf(Dictionary<string, string> entries)
    {
        var named = entries.GetValueOrDefault("profile")?.Trim().ToLowerInvariant() switch
        {
            "darner" => "darner", "classic" => "classic", "modern" or "default" => "modern", "custom" => "custom", _ => null,
        };
        if (named is not null) return named;
        return BindingKeyNames.Any(entries.ContainsKey) ? "custom" : "classic";
    }

    /// <summary>As teclas que o perfil põe quando a linha falta: o PRESET no darner, o do Classic PC no classic, o padrão interno nos outros.</summary>
    public static string DefaultFor(string action, string profile)
    {
        var line = Lines.First(l => l.Action == action);
        var preset = profile switch { "darner" => Preset, "classic" => ClassicPreset, _ => [] };
        foreach (var (k, v) in preset) if (k == line.Key) return v;
        return BuiltIn(action, profile);
    }

    private static List<string> Keys(string value)
    {
        var t = value.Trim();
        if (t.Equals("none", StringComparison.OrdinalIgnoreCase) || t.Equals("unbound", StringComparison.OrdinalIgnoreCase)) return [];
        return t.Split(',').Select(p => FromDarner(p)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>O que o jogo vai usar com este texto (null = sem arquivo: o perfil darner).</summary>
    public static View Read(string? text)
    {
        var entries = Parse(text ?? Initial(null));
        var view = new View { Profile = ProfileOf(entries) };
        foreach (var line in Lines)
        {
            List<string>? keys = null;
            var named = false;
            foreach (var name in line.ReadOrder)
            {
                if (!entries.TryGetValue(name, out var raw)) continue;
                named = true;
                var t = raw.Trim();
                if (t.Equals("none", StringComparison.OrdinalIgnoreCase) || t.Equals("unbound", StringComparison.OrdinalIgnoreCase)) { keys = []; break; }
                var parsed = Keys(t);
                if (parsed.Count > 0) { keys = parsed; break; }
            }
            // a linha existe mas nenhuma tecla serve: o padrão interno; a linha falta: o do perfil
            keys ??= Keys(named ? BuiltIn(line.Action, view.Profile) : DefaultFor(line.Action, view.Profile));
            // fora do perfil darner, cada gatilho lê uma tecla só (single_key)
            if (view.Profile != "darner" && line.Action is "LT" or "RT" && keys.Count > 1) keys = keys.Take(1).ToList();
            view.Keys[line.Action] = keys;
        }
        var sens = entries.TryGetValue("sensitivity", out var s) ? s : entries.GetValueOrDefault("mouse_sensitivity");
        if (sens is not null && double.TryParse(sens, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) && v >= 0.01)
            view.Sensitivity = v;
        view.Enabled = entries.TryGetValue("enabled", out var en) && !Off(en);
        return view;
    }

    /// <summary>
    /// O controls.ini que o Darner monta quando não acha nenhum (store() no mouse.rs): o perfil darner e, se houver o
    /// bindings.ini antigo (DARNER_MNK_BINDINGS), as teclas dele importadas (import_legacy) e a sensibilidade convertida.
    /// </summary>
    public static string Initial(string? legacyText)
    {
        var text = "";
        foreach (var (k, v) in Preset) text = Upsert(text, k, [], v);
        text = Upsert(text, "profile", [], "darner");
        if (legacyText is null) return text;
        var legacy = Parse(legacyText);
        foreach (var (key, aliases) in Controls.Where(c => Preset.Any(p => p.Key == c.Key)))
        {
            var found = aliases.Prepend(key).Select(n => legacy.GetValueOrDefault(n)).FirstOrDefault(x => x is not null);
            var value = found is null ? null : CleanBinding(found);
            text = Upsert(text, key, aliases, value ?? (key == "handbrake" ? "Space" : "none"));
        }
        if (LegacySensitivity(legacyText) is { } sens)
            text = Upsert(text, "sensitivity", [], sens.ToString("0.###", CultureInfo.InvariantCulture));
        return text;
    }

    /// <summary>Uma lista de teclas nos nomes do Darner (clean_binding): "none", ou null se alguma não servir.</summary>
    public static string? CleanBinding(string text)
    {
        var t = text.Trim();
        if (t.Equals("none", StringComparison.OrdinalIgnoreCase) || t.Equals("unbound", StringComparison.OrdinalIgnoreCase)) return "none";
        var names = t.Split(',').Select(p => ParseVk(p) is { } vk ? VkName(vk) : null).ToList();
        return names.Count > 0 && names.All(n => n is not null) ? string.Join(", ", names) : null;
    }

    /// <summary>A sensibilidade do bindings.ini antigo (a do analógico, 0,135 = padrão) como o multiplicador do controls.ini.</summary>
    public static double? LegacySensitivity(string legacyText) =>
        Parse(legacyText).GetValueOrDefault("sensitivity") is { } s
        && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 && double.IsFinite(v)
            ? Math.Clamp(v / 0.135, MinSensitivity, MaxSensitivity) : null;

    private static bool SameKeys(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.Select(ToDarner).OfType<string>().SequenceEqual(b.Select(ToDarner).OfType<string>(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// O texto com as mudanças da tela: as teclas (todas as ações, uma linha cada, só se alguma mudou) e a sensibilidade
    /// (só se mudou). Mudar uma tecla mantém o perfil darner; o classic e o modern viram custom, como no F1 (o classic
    /// guarda antes as teclas dele que faltavam, para nada mudar de lugar).
    /// </summary>
    public static string WithChanges(string text, Bindings.State st)
    {
        var entries = Parse(text);
        var now = Read(text);
        var bindsChanged = Lines.Any(l => !SameKeys(now.Keys[l.Action], st.Keys.GetValueOrDefault(l.Action) ?? []));
        if (bindsChanged)
        {
            if (now.Profile == "classic")
                foreach (var (k, v) in ClassicPreset)
                    if (!HasBinding(entries, k)) text = Upsert(text, k, [], v);
            foreach (var line in Lines)
            {
                var keys = (st.Keys.GetValueOrDefault(line.Action) ?? []).Select(ToDarner).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                text = Upsert(text, line.Key, line.Aliases, keys.Count > 0 ? string.Join(", ", keys) : "none");
            }
            if (now.Profile != "darner" && entries.GetValueOrDefault("profile")?.Trim().ToLowerInvariant() != "custom")
                text = Upsert(text, "profile", [], "custom");
        }
        if (Math.Abs(st.Sensitivity - now.Sensitivity) > 0.0005)
        {
            var v = Math.Clamp(st.Sensitivity, MinSensitivity, MaxSensitivity);
            text = Upsert(text, "sensitivity", ["mouse_sensitivity"], v.ToString("0.00", CultureInfo.InvariantCulture));
        }
        return text;
    }

    private static string? LegacyText(string? legacyPath) => legacyPath is null ? null : ReadText(legacyPath);

    /// <summary>O que a tela TECLAS mostra: o controls.ini, ou (sem ele) o que o Darner vai montar na próxima abertura.</summary>
    public static Bindings.State Load(string path, string? legacyPath)
    {
        var text = ReadText(path);
        var view = Read(text ?? Initial(LegacyText(legacyPath)));
        var st = new Bindings.State { Sensitivity = view.Sensitivity, FromFile = text is not null };
        foreach (var (k, v) in view.Keys) st.Keys[k] = v;
        return st;
    }

    public static View Current(string path, string? legacyPath) => Read(ReadText(path) ?? Initial(LegacyText(legacyPath)));

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".new";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Grava as mudanças da tela no controls.ini (sem ele, cria como o Darner criaria e muda por cima).</summary>
    public static void Save(Bindings.State st, string path, string? legacyPath)
    {
        var before = ReadText(path);
        var text = WithChanges(before ?? Initial(LegacyText(legacyPath)), st);
        if (before is null || text != before) Write(path, text);
    }

    /// <summary>PADRÃO: profile = darner e nenhuma linha de tecla (o Darner põe as do perfil); sensibilidade e o resto ficam.</summary>
    public static void Reset(string path)
    {
        var text = RemoveKeys(ReadText(path) ?? "", BindingKeyNames.ToArray());
        Write(path, Upsert(text, "profile", [], "darner"));
    }

    /// <summary>O "mouse e teclado" do arquivo: enabled = 1 ou 0.</summary>
    public static void SetEnabled(string path, string? legacyPath, bool on)
    {
        var text = ReadText(path) ?? Initial(LegacyText(legacyPath));
        Write(path, Upsert(text, "enabled", [], on ? "1" : "0"));
    }

    // ------------------------------------------------------------------ o JOGAR

    /// <summary>
    /// Onde estava o controls.ini antes de o launcher dizer onde ele fica, na ordem do Darner (store() no mouse.rs): a pasta
    /// acima do darner.exe (a do jogo) e o data\7952987A dela, a pasta do darner.exe (também a de trabalho: o launcher abre
    /// nela) e a do settings.ini do jogo (&lt;home&gt;\data\7952987A).
    /// </summary>
    public static List<string> MigrationSources(string? exe, string dataDir)
    {
        var list = new List<string>();
        if (exe is { Length: > 0 } && Path.GetDirectoryName(exe) is { Length: > 0 } bin)
        {
            if (Path.GetDirectoryName(bin) is { Length: > 0 } root)
            {
                list.Add(Path.Combine(root, FileName));
                list.Add(Path.Combine(root, "data", Darner.TitleId, FileName));
            }
            list.Add(Path.Combine(bin, FileName));
        }
        list.Add(Path.Combine(dataDir, Darner.TitleId, FileName));
        return list.DistinctBy(p => p.Replace('/', '\\').ToLowerInvariant()).ToList();
    }

    /// <summary>
    /// Uma vez, antes do controls.ini do launcher existir: copia o primeiro que o Darner usava (as teclas mudadas no F1
    /// continuam). Devolve de onde copiou (null = nada a copiar ou já existe).
    /// </summary>
    public static string? Migrate(string? exe, string target, string dataDir)
    {
        if (File.Exists(target)) return null;
        var full = Path.GetFullPath(target);
        foreach (var source in MigrationSources(exe, dataDir))
        {
            if (!File.Exists(source) || Path.GetFullPath(source).Equals(full, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, overwrite: false);
                return source;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { continue; }
        }
        return null;
    }

    /// <summary>
    /// O JOGAR da base nova: DARNER_CONTROLS_INI no controls.ini da pasta do Darner (o F1 grava nele também). Ainda sem
    /// ele, o bindings.ini que o launcher gravava para a base antiga vai em DARNER_MNK_BINDINGS, que o Darner importa do
    /// jeito dele (darner::read_legacy).
    /// </summary>
    public static ProcessStartInfo ApplyEnv(ProcessStartInfo psi, string? exe)
    {
        var target = FilePath;
        try { Migrate(exe, target, Darner.DataDir); } catch (Exception ex) { Debug.WriteLine($"darner controls.ini: {ex.Message}"); }
        psi.Environment["DARNER_CONTROLS_INI"] = target;
        if (!File.Exists(target) && File.Exists(LegacyFile)) psi.Environment["DARNER_MNK_BINDINGS"] = LegacyFile;
        return psi;
    }
}
