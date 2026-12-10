using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LauncherDoRafa;

/// <summary>Uma ação do truekeys que dá para trocar na tela de teclas: as linhas do truekeys.ini que ela move juntas.</summary>
/// <param name="Id">Nome estável (fica no settings.json).</param>
/// <param name="Targets">(seção, uma ação da linha) de cada linha: a linha é a primeira da seção que tem essa ação.</param>
/// <param name="AlsoOption">Uma opção de [options] que acompanha a tecla (aim_key acompanha o mirar).</param>
public sealed record TrueKeysAction(string Id, string Group, string Label, string Default, (string Section, string Token)[] Targets, string? AlsoOption = null);

/// <summary>
/// As teclas do truekeys (FiveNine/truekeys) no launcher. O truekeys.ini, na pasta do jogo, tem umas 500 linhas no formato
/// "Tecla = AÇÕES" por seção ([native], [foot], [vehicle]...). Aqui só se troca o lado esquerdo das linhas das ações
/// principais: o resto do arquivo (comentários, seções, o que a pessoa editou à mão) fica como está. As trocas também ficam
/// no settings.json, porque o arquivo só aparece no primeiro JOGAR com o truekeys, e o instalador dele recria o arquivo
/// numa atualização: o launcher põe as trocas de volta a cada JOGAR.
/// Nomes de tecla: os do config.rs do truekeys (letras, números, F1-F24, Space, LCtrl, Semicolon...), que são códigos
/// de tecla virtual do Windows (Semicolon = 0xBA, que no teclado ABNT é o Ç).
/// </summary>
public static class TrueKeysKeys
{
    public const string Sensitivity = "mouse.sensitivity";
    public const double DefaultSensitivity = 1.0;

    public static readonly TrueKeysAction[] Actions =
    [
        new("forward", "A pé", "Andar para frente", "W", [("foot", "@LS_UP")]),
        new("back", "A pé", "Andar para trás", "S", [("foot", "@LS_DOWN")]),
        new("left", "A pé", "Andar para a esquerda", "A", [("foot", "@LS_LEFT")]),
        new("right", "A pé", "Andar para a direita", "D", [("foot", "@LS_RIGHT")]),
        new("jump", "A pé", "Pular e escalar", "Space", [("native", "JUMP")]),
        new("sprint", "A pé", "Correr", "LShift", [("native", "SPRINT")]),
        new("duck", "A pé", "Agachar (e mergulhar nadando)", "LCtrl", [("native", "DUCK")]),
        new("enter", "A pé", "Entrar no veículo", "F", [("native", "ENTER")]),
        new("context", "A pé", "Interagir, conversar, pegar", "E", [("native", "CONTEXT")]),
        new("cover", "A pé", "Se proteger", "Q", [("native", "COVER")]),
        new("aim", "Armas", "Mirar", "Mouse2", [("native", "AIM")], AlsoOption: "aim_key"),
        new("attack", "Armas", "Atirar e socar", "Mouse1", [("native", "ATTACK"), ("native", "MELEE_GRAPPLE_ATTACK")]),
        new("reload", "Armas", "Recarregar e agarrar", "R", [("native", "RELOAD"), ("foot", "MELEE_ATTACK")]),
        new("throw", "Armas", "Arremesso rápido", "G", [("native", "QUICK_THROW")]),
        new("detonate", "Armas", "Detonar", "T", [("native", "DETONATE")]),
        new("accelerate", "Veículo", "Acelerar", "W", [("vehicle", "VEH_ACCELERATE*level"), ("native", "VEH_BOAT_ACCELERATE")]),
        new("brake", "Veículo", "Frear e dar ré", "S", [("native", "VEH_BRAKE"), ("vehicle", "LOCKPICK_LEFT_UD")]),
        new("steerleft", "Veículo", "Virar para a esquerda", "A", [("vehicle", "@STEER_LEFT")]),
        new("steerright", "Veículo", "Virar para a direita", "D", [("vehicle", "@STEER_RIGHT")]),
        new("handbrake", "Veículo", "Freio de mão", "Space", [("native", "VEH_HANDBRAKE")]),
        new("exit", "Veículo", "Sair do veículo", "F", [("native", "VEH_EXIT")]),
        new("horn", "Veículo", "Buzina", "G", [("native", "VEH_HORN")]),
        new("lights", "Veículo", "Farol", "H", [("native", "VEH_HEADLIGHT_NEXT")]),
        new("boost", "Veículo", "Turbo", "B", [("native", "VEH_CAR_BOOST")]),
        new("vehduck", "Veículo", "Abaixar no banco", "X", [("native", "VEH_DUCK")]),
        new("radio", "Veículo", "Menu do rádio", "Q", [("vehicle", "toggle:key:F15")]),
        new("vehattack", "Veículo", "Atirar do veículo", "Mouse1", [("native", "VEH_ATTACK")]),
        new("vehaim", "Veículo", "Mirar do veículo", "Mouse2", [("native", "VEH_AIM")]),
        new("map", "Geral", "Mapa", "M", [("native", "MAP")]),
        new("phone", "Geral", "Celular", "N", [("native", "PHONE")]),
        new("radar", "Geral", "Radar (segurar: lugares perto)", "Z", [("native", "SELECT_RADAR_MODE")]),
        new("ping", "Geral", "Marcar no mapa", "B", [("native", "PING")]),
        new("lookback", "Geral", "Olhar para trás", "C", [("native", "LOOK_BEHIND")]),
        new("camera", "Geral", "Trocar a câmera", "V", [("native", "NEXT_CAMERA")]),
        new("pause", "Geral", "Pausar", "P", [("common", "key:Esc")]),
    ];

    public static string FilePath(string game) => Path.Combine(game, TrueKeys.Ini);

    /// <summary>As teclas que valem agora: as do arquivo (se ele existe e tem a linha), senão a troca salva, senão o padrão.</summary>
    public static Dictionary<string, string> Current(string? iniText, IReadOnlyDictionary<string, string> saved)
    {
        var lines = iniText is null ? null : SplitLines(iniText);
        var d = new Dictionary<string, string>();
        foreach (var a in Actions)
            d[a.Id] = (lines is null ? null : KeyOf(lines, a.Targets[0])) ?? saved.GetValueOrDefault(a.Id) ?? a.Default;
        return d;
    }

    public static double CurrentSensitivity(string? iniText, IReadOnlyDictionary<string, string> saved)
    {
        string? v = null;
        if (iniText is not null)
            foreach (var (section, line, _) in Walk(SplitLines(iniText)))
                if (section == "mouse" && Pair(line) is ("sensitivity", var value)) { v = value; break; }
        v ??= saved.GetValueOrDefault(Sensitivity);
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : DefaultSensitivity;
    }

    /// <summary>
    /// Põe as trocas salvas no texto do truekeys.ini (o lado esquerdo das linhas de cada ação; a sensibilidade em [mouse]).
    /// Linha que não existe mais (outra versão do truekeys) fica de fora. Devolve o texto novo (igual quando não muda nada).
    /// </summary>
    public static string Apply(string iniText, IReadOnlyDictionary<string, string> saved)
    {
        var newline = iniText.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = SplitLines(iniText);
        foreach (var a in Actions)
        {
            if (!saved.TryGetValue(a.Id, out var key) || !IsKey(key)) continue;
            foreach (var target in a.Targets)
                if (Find(lines, target) is { } i) lines[i] = WithKey(lines[i], key);
            if (a.AlsoOption is { } option) SetValue(lines, "options", option, key);
        }
        if (saved.TryGetValue(Sensitivity, out var sens)
            && double.TryParse(sens, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0)
            SetValue(lines, "mouse", "sensitivity", s.ToString("0.###", CultureInfo.InvariantCulture));
        var text = string.Join(newline, lines);
        return text;
    }

    /// <summary>Grava as trocas no truekeys.ini da pasta do jogo, se ele existe. true = o arquivo mudou.</summary>
    public static bool ApplyToGame(string game, IReadOnlyDictionary<string, string> saved)
    {
        var path = FilePath(game);
        if (!File.Exists(path)) return false;
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        var after = Apply(text, saved);
        if (after == text) return false;
        // o truekeys relê o arquivo em um segundo, até com o jogo aberto: escreve inteiro de uma vez
        var temp = path + ".launcher";
        File.WriteAllText(temp, after, new UTF8Encoding(bom));
        File.Move(temp, path, overwrite: true);
        return true;
    }

    /// <summary>Uma tecla que o truekeys entende (as do config.rs dele). A rodinha do mouse fica de fora: não é tecla.</summary>
    public static bool IsKey(string key)
    {
        if (key.Length == 1) return char.IsAsciiLetterOrDigit(key[0]);
        if ((key[0] is 'F' or 'f') && int.TryParse(key[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var f)) return f is >= 1 and <= 24;
        return Vk.ContainsKey(key);
    }

    /// <summary>Tecla apertada no launcher → nome do truekeys (null: tecla que ele não lê).</summary>
    public static string? FromAvaloniaKey(Avalonia.Input.Key key)
    {
        if (key is >= Avalonia.Input.Key.A and <= Avalonia.Input.Key.Z) return key.ToString();
        if (key is >= Avalonia.Input.Key.D0 and <= Avalonia.Input.Key.D9) return ((char)('0' + (key - Avalonia.Input.Key.D0))).ToString();
        if (key is >= Avalonia.Input.Key.NumPad0 and <= Avalonia.Input.Key.NumPad9) return "Num" + (key - Avalonia.Input.Key.NumPad0);
        if (key is >= Avalonia.Input.Key.F1 and <= Avalonia.Input.Key.F24) return "F" + (key - Avalonia.Input.Key.F1 + 1);
        return key switch
        {
            Avalonia.Input.Key.Back => "Backspace",
            Avalonia.Input.Key.Tab => "Tab",
            Avalonia.Input.Key.Enter => "Enter",
            Avalonia.Input.Key.Pause => "Pause",
            Avalonia.Input.Key.CapsLock => "CapsLock",
            Avalonia.Input.Key.Escape => "Esc",
            Avalonia.Input.Key.Space => "Space",
            Avalonia.Input.Key.PageUp => "PageUp",
            Avalonia.Input.Key.PageDown => "PageDown",
            Avalonia.Input.Key.End => "End",
            Avalonia.Input.Key.Home => "Home",
            Avalonia.Input.Key.Left => "Left",
            Avalonia.Input.Key.Up => "Up",
            Avalonia.Input.Key.Right => "Right",
            Avalonia.Input.Key.Down => "Down",
            Avalonia.Input.Key.Insert => "Insert",
            Avalonia.Input.Key.Delete => "Delete",
            Avalonia.Input.Key.Multiply => "NumMul",
            Avalonia.Input.Key.Add => "NumAdd",
            Avalonia.Input.Key.Subtract => "NumSub",
            Avalonia.Input.Key.Decimal => "NumDecimal",
            Avalonia.Input.Key.Divide => "NumDiv",
            Avalonia.Input.Key.LeftShift => "LShift",
            Avalonia.Input.Key.RightShift => "RShift",
            Avalonia.Input.Key.LeftCtrl => "LCtrl",
            Avalonia.Input.Key.RightCtrl => "RCtrl",
            Avalonia.Input.Key.LeftAlt => "LAlt",
            Avalonia.Input.Key.RightAlt => "RAlt",
            Avalonia.Input.Key.OemSemicolon => "Semicolon",
            Avalonia.Input.Key.OemPlus => "Equals",
            Avalonia.Input.Key.OemComma => "Comma",
            Avalonia.Input.Key.OemMinus => "Minus",
            Avalonia.Input.Key.OemPeriod => "Period",
            Avalonia.Input.Key.OemQuestion => "Slash",
            Avalonia.Input.Key.OemTilde => "Grave",
            Avalonia.Input.Key.OemOpenBrackets => "LBracket",
            Avalonia.Input.Key.OemPipe => "Backslash",
            Avalonia.Input.Key.OemCloseBrackets => "RBracket",
            Avalonia.Input.Key.OemQuotes => "Quote",
            _ => null,
        };
    }

    /// <summary>O nome que a pessoa vê (o símbolo do teclado ABNT, como na tela de teclas do Victory).</summary>
    public static string Display(string key) =>
        Vk.TryGetValue(key, out var vk) && vk is >= 0x60 and not (>= 0xA0 and <= 0xA5)
            ? Bindings.Display("0x" + vk.ToString("X2", CultureInfo.InvariantCulture))
            : key.ToLowerInvariant() switch
            {
                "lshift" => Tr.T("Shift esquerdo"),
                "rshift" => Tr.T("Shift direito"),
                "lctrl" => Tr.T("Ctrl esquerdo"),
                "rctrl" => Tr.T("Ctrl direito"),
                "lalt" => Tr.T("Alt esquerdo"),
                "ralt" => Tr.T("Alt direito"),
                "capslock" => "Caps Lock",
                "pageup" => "Page Up",
                "pagedown" => "Page Down",
                _ => Bindings.Display(key),
            };

    private static readonly Dictionary<string, int> Vk = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Mouse1"] = 0x01, ["Mouse2"] = 0x02, ["Mouse3"] = 0x04, ["Mouse4"] = 0x05, ["Mouse5"] = 0x06,
        ["Backspace"] = 0x08, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["Pause"] = 0x13, ["CapsLock"] = 0x14, ["Esc"] = 0x1B,
        ["Escape"] = 0x1B, ["Space"] = 0x20, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
        ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["Insert"] = 0x2D, ["Delete"] = 0x2E,
        ["Num0"] = 0x60, ["Num1"] = 0x61, ["Num2"] = 0x62, ["Num3"] = 0x63, ["Num4"] = 0x64, ["Num5"] = 0x65,
        ["Num6"] = 0x66, ["Num7"] = 0x67, ["Num8"] = 0x68, ["Num9"] = 0x69, ["NumMul"] = 0x6A, ["NumAdd"] = 0x6B,
        ["NumSub"] = 0x6D, ["NumDecimal"] = 0x6E, ["NumDiv"] = 0x6F, ["LShift"] = 0xA0, ["RShift"] = 0xA1,
        ["LCtrl"] = 0xA2, ["RCtrl"] = 0xA3, ["LAlt"] = 0xA4, ["RAlt"] = 0xA5, ["Semicolon"] = 0xBA, ["Equals"] = 0xBB,
        ["Comma"] = 0xBC, ["Minus"] = 0xBD, ["Period"] = 0xBE, ["Slash"] = 0xBF, ["Grave"] = 0xC0, ["LBracket"] = 0xDB,
        ["Backslash"] = 0xDC, ["RBracket"] = 0xDD, ["Quote"] = 0xDE,
    };

    private static List<string> SplitLines(string text) => text.Replace("\r\n", "\n").Split('\n').ToList();

    /// <summary>Cada linha com a seção em que está ("aim : -" vira "aim").</summary>
    private static IEnumerable<(string Section, string Line, int Index)> Walk(List<string> lines)
    {
        var section = "";
        for (var i = 0; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (t.StartsWith('[') && t.IndexOf(']') is var end and > 0)
            {
                section = t[1..end].Split(':')[0].Trim().ToLowerInvariant();
                continue;
            }
            yield return (section, lines[i], i);
        }
    }

    /// <summary>"Tecla = valor # comentário" → (tecla, valor), ou null para comentário e linha vazia.</summary>
    private static (string Key, string Value)? Pair(string line)
    {
        var body = line.Split('#')[0];
        var eq = body.IndexOf('=');
        if (eq <= 0 || body.TrimStart().StartsWith(';')) return null;
        return (body[..eq].Trim(), body[(eq + 1)..].Trim());
    }

    private static int? Find(List<string> lines, (string Section, string Token) target)
    {
        foreach (var (section, line, i) in Walk(lines))
            if (section == target.Section && Pair(line) is (_, var value)
                && value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(target.Token, StringComparer.Ordinal))
                return i;
        return null;
    }

    private static string? KeyOf(List<string> lines, (string Section, string Token) target) =>
        Find(lines, target) is { } i && Pair(lines[i]) is (var key, _) ? key : null;

    /// <summary>Troca só o nome da tecla, mantendo o alinhamento e o comentário da linha.</summary>
    private static string WithKey(string line, string key)
    {
        var eq = line.IndexOf('=');
        var lead = line[..(line.Length - line.TrimStart().Length)];
        var old = line[..eq].TrimEnd();
        var gap = line[old.Length..eq];
        return lead + key + gap + line[eq..];
    }

    private static void SetValue(List<string> lines, string section, string name, string value)
    {
        foreach (var (s, line, i) in Walk(lines))
            if (s == section && Pair(line) is (var key, _) && key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                var eq = line.IndexOf('=');
                var hash = line.IndexOf('#', eq);
                lines[i] = line[..(eq + 1)] + " " + value + (hash > 0 ? "   " + line[hash..] : "");
                return;
            }
    }
}
