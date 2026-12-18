using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LauncherDoRafa;

/// <summary>
/// Abrir um port direto: "LauncherDoRafa.exe --play &lt;port&gt;" abre o launcher já na página do port e clica em JOGAR
/// (o mesmo botão: se faltar instalar ou atualizar, é isso que ele faz). Serve para o atalho de um port na área de
/// trabalho e para a Steam (jogo que não é da Steam: Big Picture, controle, Remote Play). Ideia do AmericasLauncher
/// (pente fino nos launchers do PortWatch, 18/12/2026).
///
/// Como o convite do co-op: a abertura guarda o pedido num arquivo e a janela (desta abertura ou da que já estava
/// aberta perto do relógio) pega e apaga.
/// </summary>
public static class PlayLink
{
    public const string Arg = "--play";
    private static string File_ => Path.Combine(Settings.Dir, "jogar-port.txt");

    /// <summary>O port de "--play &lt;port&gt;" (só letras, números, - e _). null = não veio.</summary>
    public static string? Parse(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var a = args[i];
            string? v = null;
            if (a.Equals(Arg, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count) v = args[i + 1];
            else if (a.StartsWith(Arg + "=", StringComparison.OrdinalIgnoreCase)) v = a[(Arg.Length + 1)..];
            if (v is not null && Regex.IsMatch(v.Trim(), "^[A-Za-z0-9_-]{1,40}$")) return v.Trim().ToLowerInvariant();
        }
        return null;
    }

    public static void Save(string[] args)
    {
        if (Parse(args) is not { } port) return;
        try { Directory.CreateDirectory(Settings.Dir); File.WriteAllText(File_, port); }
        catch { /* sem como guardar: abre normal */ }
    }

    /// <summary>O pedido esperando (some ao ler; vale 2 minutos). null = nenhum.</summary>
    public static string? Take()
    {
        try
        {
            if (!File.Exists(File_)) return null;
            var fresh = DateTime.UtcNow - File.GetLastWriteTimeUtc(File_) < TimeSpan.FromMinutes(2);
            var port = Parse([Arg, File.ReadAllText(File_)]);
            File.Delete(File_);
            return fresh ? port : null;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ atalho do port na área de trabalho

    /// <summary>O nome do atalho: "&lt;port&gt; · Launcher do Rafa.lnk", sem caracteres que o Windows recusa.</summary>
    public static string ShortcutName(string portName) =>
        new string($"{portName} · Launcher do Rafa".Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim() + ".lnk";

    /// <summary>Cria (ou atualiza) o atalho do port na área de trabalho. Devolve o caminho.</summary>
    public static string DesktopShortcut(string port, string portName)
    {
        if (!OperatingSystem.IsWindows() || Environment.ProcessPath is not { } exe) throw new PlatformNotSupportedException();
        var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName(portName));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
        var s = shell.CreateShortcut(lnk);
        s.TargetPath = exe;
        s.Arguments = $"{Arg} {port}";
        s.WorkingDirectory = Path.GetDirectoryName(exe);
        s.IconLocation = exe + ",0";
        s.Description = $"Jogar {portName} pelo Launcher do Rafa";
        s.Save();
        return lnk;
    }

    // ------------------------------------------------------------------ Steam (jogo que não é da Steam)

    /// <summary>A Steam está aberta (ela regrava o shortcuts.vdf ao fechar: mexer com ela aberta se perde).</summary>
    public static bool SteamRunning()
    {
        try { return Process.GetProcessesByName("steam").Any(); }
        catch { return false; }
    }

    /// <summary>Os shortcuts.vdf de cada conta da Steam neste PC (userdata\&lt;id&gt;\config). Vazio = sem Steam.</summary>
    public static List<string> SteamShortcutFiles()
    {
        var list = new List<string>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (k?.GetValue("SteamPath") is not string steam || !Directory.Exists(Path.Combine(steam, "userdata"))) return list;
            foreach (var user in Directory.EnumerateDirectories(Path.Combine(steam, "userdata")))
                if (Path.GetFileName(user) is { } id && id.All(char.IsAsciiDigit) && id != "0" && Directory.Exists(Path.Combine(user, "config")))
                    list.Add(Path.Combine(user, "config", "shortcuts.vdf"));
        }
        catch { /* sem Steam */ }
        return list;
    }

    /// <summary>
    /// O id que a Steam dá a um jogo de fora: CRC32 do exe entre aspas com o nome, com o bit de cima ligado (o mesmo
    /// cálculo do Steam ROM Manager), para a capa e o atalho baterem.
    /// </summary>
    public static uint SteamAppId(string quotedExe, string name)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(quotedExe + name))
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc | 0x80000000;
    }

    /// <summary>
    /// Põe o port como jogo de fora na Steam (todas as contas deste PC), com uma cópia do arquivo antes. Não duplica (o
    /// mesmo exe com o mesmo "--play"). Devolve quantas contas ganharam o atalho. Com a Steam aberta, nada é gravado.
    /// </summary>
    public static int AddToSteam(string port, string portName, string launcherExe, IEnumerable<string>? files = null)
    {
        var added = 0;
        foreach (var file in files ?? SteamShortcutFiles())
        {
            var root = File.Exists(file) ? Vdf.Read(File.ReadAllBytes(file)) : new Vdf.Node(Vdf.Map, "shortcuts", new List<Vdf.Node>());
            if (root is null || root.Key != "shortcuts" || root.Value is not List<Vdf.Node> items) continue; // formato que não conheço: não mexe
            var quoted = $"\"{launcherExe}\"";
            var launch = $"{Arg} {port}";
            if (items.Any(e => e.Value is List<Vdf.Node> f && Vdf.Str(f, "exe") == quoted && Vdf.Str(f, "LaunchOptions") == launch)) continue;
            var name = $"{portName} (Launcher do Rafa)";
            var next = items.Select(e => int.TryParse(e.Key, out var n) ? n : -1).DefaultIfEmpty(-1).Max() + 1;
            items.Add(new Vdf.Node(Vdf.Map, next.ToString(), new List<Vdf.Node>
            {
                new(Vdf.Int, "appid", unchecked((int)SteamAppId(quoted, name))),
                new(Vdf.Text, "AppName", name),
                new(Vdf.Text, "Exe", quoted),
                new(Vdf.Text, "StartDir", $"\"{Path.GetDirectoryName(launcherExe)}\""),
                new(Vdf.Text, "icon", launcherExe),
                new(Vdf.Text, "ShortcutPath", ""),
                new(Vdf.Text, "LaunchOptions", launch),
                new(Vdf.Int, "IsHidden", 0),
                new(Vdf.Int, "AllowDesktopConfig", 1),
                new(Vdf.Int, "AllowOverlay", 1),
                new(Vdf.Int, "OpenVR", 0),
                new(Vdf.Int, "Devkit", 0),
                new(Vdf.Text, "DevkitGameID", ""),
                new(Vdf.Int, "DevkitOverrideAppID", 0),
                new(Vdf.Int, "LastPlayTime", 0),
                new(Vdf.Text, "FlatpakAppID", ""),
                new(Vdf.Map, "tags", new List<Vdf.Node>()),
            }));
            // a cópia é a de antes da primeira vez (não a regrava: a original fica)
            if (File.Exists(file) && !File.Exists(file + ".antes-do-launcher-do-rafa")) File.Copy(file, file + ".antes-do-launcher-do-rafa");
            File.WriteAllBytes(file, Vdf.Write(root));
            added++;
        }
        return added;
    }

    /// <summary>
    /// O VDF binário da Steam (shortcuts.vdf): cada item é um tipo (1 byte), a chave (texto terminado em 0) e o valor;
    /// 0x08 fecha um mapa. Lido e regravado sem perder nada dos tipos que conheço; com um tipo desconhecido, null.
    /// </summary>
    public static class Vdf
    {
        public const byte Map = 0x00, Text = 0x01, Int = 0x02, Float = 0x03, UInt64 = 0x07, End = 0x08, Int64 = 0x0A;

        public sealed record Node(byte Type, string Key, object Value);

        public static string? Str(List<Node> fields, string key) =>
            fields.FirstOrDefault(f => f.Type == Text && f.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value as string;

        public static Node? Read(byte[] data)
        {
            try
            {
                var i = 0;
                var node = ReadNode(data, ref i);
                return node is { Type: Map } ? node : null;
            }
            catch { return null; }
        }

        private static string ReadString(byte[] d, ref int i)
        {
            var start = i;
            while (d[i] != 0) i++;
            var s = Encoding.UTF8.GetString(d, start, i - start);
            i++;
            return s;
        }

        private static Node? ReadNode(byte[] d, ref int i)
        {
            var type = d[i++];
            if (type == End) return null;
            var key = ReadString(d, ref i);
            switch (type)
            {
                case Map:
                    var list = new List<Node>();
                    while (ReadNode(d, ref i) is { } child) list.Add(child);
                    return new Node(Map, key, list);
                case Text: return new Node(Text, key, ReadString(d, ref i));
                case Int: { var v = BitConverter.ToInt32(d, i); i += 4; return new Node(Int, key, v); }
                case Float: { var v = BitConverter.ToSingle(d, i); i += 4; return new Node(Float, key, v); }
                case UInt64: { var v = BitConverter.ToUInt64(d, i); i += 8; return new Node(UInt64, key, v); }
                case Int64: { var v = BitConverter.ToInt64(d, i); i += 8; return new Node(Int64, key, v); }
                default: throw new InvalidDataException($"tipo {type}");
            }
        }

        public static byte[] Write(Node root)
        {
            using var ms = new MemoryStream();
            WriteNode(ms, root);
            ms.WriteByte(End); // o arquivo termina com dois 0x08: o do mapa de cima e o do arquivo
            return ms.ToArray();
        }

        private static void WriteString(Stream s, string v)
        {
            var b = Encoding.UTF8.GetBytes(v);
            s.Write(b);
            s.WriteByte(0);
        }

        private static void WriteNode(Stream s, Node n)
        {
            s.WriteByte(n.Type);
            WriteString(s, n.Key);
            switch (n.Value)
            {
                case List<Node> list:
                    foreach (var c in list) WriteNode(s, c);
                    s.WriteByte(End);
                    break;
                case string t: WriteString(s, t); break;
                case int v: s.Write(BitConverter.GetBytes(v)); break;
                case float v: s.Write(BitConverter.GetBytes(v)); break;
                case ulong v: s.Write(BitConverter.GetBytes(v)); break;
                case long v: s.Write(BitConverter.GetBytes(v)); break;
                default: throw new InvalidDataException("valor desconhecido");
            }
        }
    }
}
