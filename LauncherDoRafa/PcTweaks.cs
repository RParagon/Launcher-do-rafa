using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LauncherDoRafa;

/// <summary>
/// Coisas do Windows que derrubam o FPS ou o jogo sem aparecer em lugar nenhum, para o "SEU PC ESTÁ PRONTO?". Ideias do
/// pente fino nos launchers do PortWatch (18/12/2026): GTA6Repo, LeonidaNet, Scarlett e Kozaku (a placa de alto
/// desempenho no notebook), furrVI e VI-Engine (a RAM abaixo da velocidade dela), Kozaku (gravação em segundo plano,
/// plano de energia, HD mecânico) e GTA6Repo, LarpX e Kozaku (programas que atrapalham).
///
/// Tudo aqui só lê, menos três coisas que só mexem no usuário atual (HKCU, sem administrador) e têm volta:
///   - a placa de alto desempenho para o exe do port (só quando o PC tem duas placas e não há escolha da pessoa);
///   - desligar a gravação em segundo plano da Xbox Game Bar (pelo botão);
///   - trocar o plano "Economia de energia" pelo "Equilibrado" (pelo botão).
/// </summary>
public static class PcTweaks
{
    // ------------------------------------------------------------------ placa de alto desempenho (notebook)

    private const string GpuPrefKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    /// <summary>
    /// Uma placa integrada ao processador (Intel UHD/Iris/Arc integrada, AMD "Radeon Graphics"/Vega dos Ryzen). Num
    /// notebook com ela e uma dedicada, o Windows pode abrir o port na integrada: o jogo fica a 5 fps ou não abre.
    /// </summary>
    public static bool IsIntegrated(string desc)
    {
        var d = desc.ToLowerInvariant();
        if (d.Contains("intel")) return !System.Text.RegularExpressions.Regex.IsMatch(d, @"\barc(\(tm\))?\s*[ab]\d{3}"); // Arc A770/B580: dedicadas
        return d.Contains("radeon(tm) graphics") || d == "amd radeon graphics" || d.Contains("radeon vega") || d.Contains("vega 8")
               || d.Contains("vega 6") || d.Contains("vega 3") || d.Contains("radeon 780m") || d.Contains("radeon 760m")
               || d.Contains("radeon 680m") || d.Contains("radeon 660m") || d.Contains("radeon 890m") || d.Contains("radeon 880m");
    }

    /// <summary>Duas placas, uma integrada e uma dedicada (os nomes do registro do Windows).</summary>
    public static bool IsHybrid(IReadOnlyCollection<string> cards) =>
        cards.Count >= 2 && cards.Any(IsIntegrated) && cards.Any(c => !IsIntegrated(c));

    /// <summary>As placas que o Windows tem instaladas (o nome do driver), sem as da Microsoft.</summary>
    public static List<string> InstalledCards()
    {
        var list = new List<string>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls is null) return list;
            foreach (var name in cls.GetSubKeyNames())
            {
                if (name.Length != 4 || !name.All(char.IsAsciiDigit)) continue;
                using var k = cls.OpenSubKey(name);
                if (k?.GetValue("DriverDesc") is string desc && !desc.Contains("Microsoft", StringComparison.OrdinalIgnoreCase)) list.Add(desc.Trim());
            }
        }
        catch { /* sem o registro: lista vazia */ }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static readonly Lazy<bool> Hybrid = new(() => IsHybrid(InstalledCards()));

    /// <summary>Este PC tem uma placa integrada e uma dedicada.</summary>
    public static bool HybridPc => Hybrid.Value;

    /// <summary>
    /// Num PC com duas placas, manda o Windows abrir este exe na de alto desempenho ("GpuPreference=2;", o mesmo que
    /// Configurações > Sistema > Tela > Gráficos grava). Não troca uma escolha que a pessoa já fez para o exe.
    /// Devolve true quando gravou agora.
    /// </summary>
    public static bool EnsureHighPerformance(string exe)
    {
        if (!OperatingSystem.IsWindows() || !HybridPc) return false;
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(exe).Equals("cmd.exe", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            var full = Path.GetFullPath(exe);
            using var k = Registry.CurrentUser.CreateSubKey(GpuPrefKey);
            if (k.GetValue(full) is string { Length: > 0 }) return false; // a pessoa (ou o launcher antes) já escolheu
            k.SetValue(full, "GpuPreference=2;", RegistryValueKind.String);
            return true;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------ velocidade da RAM (XMP/EXPO)

    /// <summary>
    /// A velocidade nominal dos pentes e a configurada agora (MT/s), do SMBIOS (tipo 17). null = não deu para ler. A
    /// nominal é o que o pente diz suportar; a configurada é a que a placa-mãe está usando. Com o XMP/EXPO desligado na
    /// BIOS, a configurada fica bem abaixo (3600 rodando a 2133), e o jogo perde FPS e engasga.
    /// </summary>
    public static (int Rated, int Configured)? RamSpeeds()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            const uint rsmb = 0x52534D42; // 'RSMB'
            var size = GetSystemFirmwareTable(rsmb, 0, IntPtr.Zero, 0);
            if (size == 0 || size > 1 << 20) return null;
            var buf = new byte[size];
            var h = GCHandle.Alloc(buf, GCHandleType.Pinned);
            try { if (GetSystemFirmwareTable(rsmb, 0, h.AddrOfPinnedObject(), size) != size) return null; }
            finally { h.Free(); }
            return ParseRamSpeeds(buf);
        }
        catch { return null; }
    }

    /// <summary>Lê o RawSMBIOSData (8 bytes de cabeçalho e a tabela): o menor par (nominal, configurada) dos pentes.</summary>
    public static (int Rated, int Configured)? ParseRamSpeeds(byte[] raw)
    {
        if (raw.Length < 8) return null;
        var len = (int)Math.Min(BitConverter.ToUInt32(raw, 4), (uint)(raw.Length - 8));
        var t = raw.AsSpan(8, len);
        int rated = 0, configured = 0;
        var i = 0;
        while (i + 4 <= t.Length)
        {
            int type = t[i], flen = t[i + 1];
            if (flen < 4 || i + flen > t.Length) break;
            if (type == 17 && flen >= 0x22)
            {
                var sizeField = BitConverter.ToUInt16(t.Slice(i + 0x0C, 2));
                if (sizeField != 0) // 0 = soquete vazio
                {
                    int speed = BitConverter.ToUInt16(t.Slice(i + 0x15, 2)), conf = BitConverter.ToUInt16(t.Slice(i + 0x20, 2));
                    if (speed == 0xFFFF && flen >= 0x58) speed = (int)BitConverter.ToUInt32(t.Slice(i + 0x54, 4));
                    if (conf == 0xFFFF && flen >= 0x5C) conf = (int)BitConverter.ToUInt32(t.Slice(i + 0x58, 4));
                    if (speed > 0 && conf > 0)
                    {
                        // o pente mais lento manda: um pente a 2133 segura todos
                        if (rated == 0 || speed < rated) rated = speed;
                        if (configured == 0 || conf < configured) configured = conf;
                    }
                }
            }
            if (type == 127) break; // fim da tabela
            // depois da parte formatada vêm as strings, terminadas por dois zeros
            var j = i + flen;
            while (j + 1 < t.Length && !(t[j] == 0 && t[j + 1] == 0)) j++;
            i = j + 2;
        }
        return rated > 0 && configured > 0 ? (rated, configured) : null;
    }

    /// <summary>A RAM rodando bem abaixo do que os pentes suportam (mais de 10% abaixo).</summary>
    public static bool RamBelowRated((int Rated, int Configured) s) => s.Configured < s.Rated * 0.9;

    // ------------------------------------------------------------------ gravação em segundo plano (Xbox Game Bar)

    private const string GameDvrKey = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";

    /// <summary>
    /// "Gravar o que aconteceu" da Xbox Game Bar ligado: o Windows grava os últimos minutos o tempo todo, com a placa
    /// de vídeo. Custa FPS e memória de vídeo. null = não deu para saber.
    /// </summary>
    public static bool? BackgroundRecording()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(GameDvrKey);
            if (k is null) return false;
            return k.GetValue("HistoricalCaptureEnabled") is int h && h == 1 && !(k.GetValue("AppCaptureEnabled") is int a && a == 0);
        }
        catch { return null; }
    }

    /// <summary>Desliga a gravação em segundo plano (só ela: os prints e o Win+Alt+R continuam). true = desligou.</summary>
    public static bool StopBackgroundRecording()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(GameDvrKey);
            k.SetValue("HistoricalCaptureEnabled", 0, RegistryValueKind.DWord);
            return true;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------ energia

    public static readonly Guid PowerSaverPlan = new("a1841308-3541-4fab-bc81-f71556f20b4a");
    public static readonly Guid BalancedPlan = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    /// <summary>O plano de energia ativo. null = não deu para saber.</summary>
    public static Guid? ActivePowerPlan()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var p) != 0 || p == IntPtr.Zero) return null;
            try { return Marshal.PtrToStructure<Guid>(p); }
            finally { LocalFree(p); }
        }
        catch { return null; }
    }

    /// <summary>Troca para o plano Equilibrado (o padrão do Windows). true = trocou.</summary>
    public static bool UseBalancedPlan()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { var g = BalancedPlan; return PowerSetActiveScheme(IntPtr.Zero, ref g) == 0; }
        catch { return false; }
    }

    /// <summary>Notebook na bateria (sem o carregador): o Windows segura a placa e o processador. null = sem bateria ou não deu.</summary>
    public static bool? OnBattery()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            if (!GetSystemPowerStatus(out var s)) return null;
            if ((s.BatteryFlag & 128) != 0 || s.BatteryFlag == 255) return null; // sem bateria / desconhecido
            return s.ACLineStatus == 0;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ HD mecânico

    /// <summary>
    /// O disco da letra (ex.: "D:\") é mecânico (HD, com "seek penalty"). O jogo lê milhares de pedaços dos .rpf ao
    /// andar pela cidade: num HD ele engasga, demora a carregar e às vezes cai esperando. null = não deu para saber.
    /// </summary>
    public static bool? IsSpinningDisk(string drive)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var letter = drive.TrimEnd('\\', '/');
            if (letter.Length != 2 || letter[1] != ':') return null;
            using var h = CreateFile(@"\\.\" + letter, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) return null;
            var query = new StoragePropertyQuery { PropertyId = 7 /* StorageDeviceSeekPenaltyProperty */, QueryType = 0 };
            if (!DeviceIoControl(h, 0x2D1400 /* IOCTL_STORAGE_QUERY_PROPERTY */, ref query, Marshal.SizeOf<StoragePropertyQuery>(),
                    out var desc, Marshal.SizeOf<SeekPenaltyDescriptor>(), out _, IntPtr.Zero)) return null;
            return desc.IncursSeekPenalty != 0;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ programas que atrapalham

    /// <summary>Um programa que costuma atrapalhar o port, e por quê (o grupo).</summary>
    public sealed record Conflict(string Name, string Kind);

    /// <summary>"controle": controle repetido ou trocado; "overlay": se pendura no Direct3D 12 do port e derruba; "peso": come memória de vídeo.</summary>
    private static readonly (string Process, string Name, string Kind)[] Known =
    [
        ("ds4windows", "DS4Windows", "controle"),
        ("rewasdengine", "reWASD", "controle"),
        ("rewasd", "reWASD", "controle"),
        ("x360ce", "x360ce", "controle"),
        ("joytokey", "JoyToKey", "controle"),
        ("rtss", "RivaTuner (RTSS)", "overlay"),
        ("msiafterburner", "MSI Afterburner", "overlay"),
        ("overwolf", "Overwolf", "overlay"),
        ("medal", "Medal", "overlay"),
        ("obs64", "OBS Studio", "overlay"),
        ("obs32", "OBS Studio", "overlay"),
        ("discordhookhelper64", "Overlay do Discord", "overlay"),
        ("wallpaper32", "Wallpaper Engine", "peso"),
        ("wallpaper64", "Wallpaper Engine", "peso"),
        ("lively", "Lively Wallpaper", "peso"),
    ];

    /// <summary>Os programas conhecidos entre estes nomes de processo (sem o .exe, como o Process.ProcessName).</summary>
    public static List<Conflict> ConflictsIn(IEnumerable<string> processNames)
    {
        var set = new HashSet<string>(processNames.Select(n => n.ToLowerInvariant()));
        return Known.Where(k => set.Contains(k.Process)).Select(k => new Conflict(k.Name, k.Kind)).DistinctBy(c => c.Name).ToList();
    }

    /// <summary>Os programas que atrapalham abertos agora.</summary>
    public static List<Conflict> RunningConflicts()
    {
        try
        {
            var names = new List<string>();
            foreach (var p in Process.GetProcesses()) { try { names.Add(p.ProcessName); } catch { } finally { p.Dispose(); } }
            return ConflictsIn(names);
        }
        catch { return []; }
    }

    // ------------------------------------------------------------------ Windows

    [DllImport("kernel32.dll")] private static extern uint GetSystemFirmwareTable(uint provider, uint id, IntPtr buffer, uint size);
    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr guid);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid guid);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr mem);
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, ref StoragePropertyQuery query, int inSize,
        out SeekPenaltyDescriptor desc, int outSize, out int returned, IntPtr overlapped);

    [StructLayout(LayoutKind.Sequential)]
    private struct StoragePropertyQuery
    {
        public int PropertyId, QueryType;
        public byte AdditionalParameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SeekPenaltyDescriptor
    {
        public int Version, Size;
        public byte IncursSeekPenalty;
    }
}
