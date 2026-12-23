using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LauncherDoRafa;

/// <summary>
/// O volante nativo do launcher: a leitura (winmm, a mesma da rafa_volante.dll), a configuração guardada e a variável que
/// a DLL lê no jogo (mods/volante/rafa_volante.c). O volante vira o controle 1 do port, sem driver e sem mod de fora.
/// </summary>
public static class Wheel
{
    public const string EnvVar = "LAUNCHERDORAFA_VOLANTE";
    public const string DllName = "rafa_volante.dll";
    public const int AxisCount = 6;

    /// <summary>O que um aparelho mostra agora: os seis eixos (0 a 65535) e os botões (um bit cada).</summary>
    public sealed record State(int[] Axis, uint Buttons);
    /// <summary>Um aparelho ligado: o número dele no winmm, "VID:PID" e o nome.</summary>
    public sealed record Device(uint Index, string Id, string Name);

    public static string Dir(string game) => Path.Combine(game, "volante");
    public static string Dll(string game) => Path.Combine(Dir(game), DllName);

    /// <summary>O carregador ao lado do .exe do port e a DLL do volante na pasta do jogo?</summary>
    public static bool Installed(string port, string game) =>
        ModMenu.PortDir(port, game) is { } dir && ModMenu.IsLoader(Path.Combine(dir, ModMenu.LoaderFile)) && File.Exists(Dll(game));

    /// <summary>A configuração da pessoa com os ajustes, no formato da DLL. null = sem configuração.</summary>
    public static string? EnvValue(string config, int sensitivity, int force) =>
        config.Length == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{config};sens={Math.Clamp(sensitivity, 25, 400)};dz=20;ffb={Math.Clamp(force, 0, 100)}");

    /// <summary>Liga o volante para o próximo jogo aberto (o port herda a variável do launcher), ou tira a variável.</summary>
    public static void SetForNextLaunch(string? value) => Environment.SetEnvironmentVariable(EnvVar, value);

    // ---- leitura

    [StructLayout(LayoutKind.Sequential)]
    private struct JoyInfoEx
    {
        public uint Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, Reserved1, Reserved2;
    }

    [DllImport("winmm.dll")] private static extern uint joyGetNumDevs();
    [DllImport("winmm.dll")] private static extern uint joyGetPosEx(uint id, ref JoyInfoEx info);
    [DllImport("winmm.dll", EntryPoint = "joyGetDevCapsW")] private static extern uint joyGetDevCaps(nuint id, byte[] caps, uint size);
    [DllImport("winmm.dll")] private static extern uint joyConfigChanged(uint flags);
    private const int CapsSize = 728; // sizeof(JOYCAPSW): wMid, wPid, szPname[32]...

    /// <summary>Os volantes, pedais e controles que o Windows vê agora. Pode demorar: fora da linha da tela.</summary>
    public static List<Device> Devices()
    {
        var list = new List<Device>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            joyConfigChanged(0); // conectado depois de o launcher abrir
            for (uint i = 0; i < Math.Min(joyGetNumDevs(), 16); i++)
            {
                var caps = new byte[CapsSize];
                if (joyGetDevCaps(i, caps, CapsSize) != 0) continue;
                var id = $"{BitConverter.ToUInt16(caps, 0):X4}:{BitConverter.ToUInt16(caps, 2):X4}";
                if (list.Any(d => d.Id == id) || Read(i) is null) continue;
                list.Add(new Device(i, id, OemName(id) ?? id));
            }
        }
        catch { /* sem winmm: nenhum */ }
        return list;
    }

    public static State? Read(uint index)
    {
        var info = new JoyInfoEx { Size = (uint)Marshal.SizeOf<JoyInfoEx>(), Flags = 0xFF }; // JOY_RETURNALL
        try { if (joyGetPosEx(index, ref info) != 0) return null; }
        catch { return null; }
        return new State([(int)info.X, (int)info.Y, (int)info.Z, (int)info.R, (int)info.U, (int)info.V], info.Buttons);
    }

    private static string? OemName(string id)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var path = $@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_{id[..4]}&PID_{id[5..]}";
        try
        {
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using var key = root.OpenSubKey(path);
                if (key?.GetValue("OEMName") is string { Length: > 0 } name) return name;
            }
        }
        catch { /* fica o VID:PID */ }
        return null;
    }
}

/// <summary>
/// O passo a passo que descobre qual eixo é o quê: a pessoa solta tudo, gira para cada lado, pisa em cada pedal e aperta os
/// botões. Cada marca usa eixos diferentes, então nada aqui depende do modelo.
/// </summary>
public sealed class WheelSetup
{
    public enum Step { Rest, Left, Right, Gas, Brake, Buttons, Done }

    /// <summary>Os botões, na ordem em que são pedidos: o nome e o bit do XInput. 0 = liga e desliga a direção (para andar a pé).</summary>
    public static readonly (string Label, int Bits)[] ButtonList =
    [
        ("A (✕)", 0x1000), ("B (○)", 0x2000), ("X (□)", 0x4000), ("Y (△)", 0x8000), ("LB (L1)", 0x0100), ("RB (R1)", 0x0200),
        ("Menu (Options)", 0x0010), ("View (Touchpad)", 0x0020), ("L3", 0x0040), ("R3", 0x0080), ("Direção ligada / a pé", 0),
    ];

    private const int MinMove = 65536 / 10; // menos que isso é tremida, não é a pessoa mexendo
    private readonly Dictionary<string, Wheel.State> _rest = [];
    private readonly Dictionary<(string Dev, int Axis), int> _peak = [];
    private readonly Dictionary<string, uint> _held = [];
    private (string Dev, int Axis) _steer;
    private int _left, _right;
    private ((string Dev, int Axis) At, int Idle, int Full) _gas, _brake;
    private string _pedals = "";
    private readonly List<(int Bits, string Dev, int Button)> _buttons = [];

    public Step Current { get; private set; }
    public int ButtonIndex { get; private set; }

    /// <summary>A leitura de agora, por aparelho. No passo dos botões, um botão novo apertado já passa para o próximo.</summary>
    public void Feed(IReadOnlyDictionary<string, Wheel.State> now)
    {
        if (Current == Step.Rest)
        {
            foreach (var (dev, s) in now) _rest[dev] = s;
        }
        else if (Current is Step.Left or Step.Right or Step.Gas or Step.Brake)
        {
            foreach (var (dev, s) in now)
            {
                if (!_rest.TryGetValue(dev, out var rest)) continue;
                for (var a = 0; a < Wheel.AxisCount; a++)
                    if (Math.Abs(s.Axis[a] - rest.Axis[a]) > Math.Abs(_peak.GetValueOrDefault((dev, a), rest.Axis[a]) - rest.Axis[a])) _peak[(dev, a)] = s.Axis[a];
            }
        }
        var advance = false;
        foreach (var (dev, s) in now)
        {
            var pressed = s.Buttons & ~_held.GetValueOrDefault(dev, s.Buttons);
            _held[dev] = s.Buttons;
            if (Current != Step.Buttons || advance || pressed == 0 || !Mine(dev)) continue;
            var button = System.Numerics.BitOperations.TrailingZeroCount(pressed);
            if (_buttons.Any(b => b.Dev == dev && b.Button == button)) continue; // já usado
            _buttons.Add((ButtonList[ButtonIndex].Bits, dev, button));
            advance = true;
        }
        if (advance) NextButton();
    }

    /// <summary>O volante ou os pedais escolhidos (a DLL lê até dois aparelhos).</summary>
    private bool Mine(string dev) => dev == _steer.Dev || dev == _pedals;

    /// <summary>CONTINUAR (ou PULAR, nos botões). false = não vi nada mexer neste passo: continua nele.</summary>
    public bool Next()
    {
        switch (Current)
        {
            case Step.Rest:
                if (_rest.Count == 0) return false;
                break;
            case Step.Left:
                if (Best(_ => true) is not { } left) return false;
                (_steer, _left) = (left.At, left.Value);
                break;
            case Step.Right:
                // o mesmo eixo, para o outro lado
                if (Best(at => at == _steer) is not { } right || Math.Sign(right.Value - Rest(_steer)) == Math.Sign(_left - Rest(_steer))) { _peak.Clear(); return false; }
                _right = right.Value;
                break;
            case Step.Gas or Step.Brake:
                var brake = Current == Step.Brake;
                bool Ok((string Dev, int Axis) at) => at != _steer && (at.Dev == _steer.Dev || _pedals.Length == 0 || at.Dev == _pedals)
                    // os dois pedais no mesmo eixo (volantes antigos): o freio é o outro lado dele
                    && (!brake || at != _gas.At || Math.Sign(_peak[at] - Rest(at)) != Math.Sign(_gas.Full - _gas.Idle));
                if (Best(Ok) is not { } pedal) { _peak.Clear(); return false; }
                if (pedal.At.Dev != _steer.Dev) _pedals = pedal.At.Dev;
                if (brake) _brake = (pedal.At, Rest(pedal.At), pedal.Value); else _gas = (pedal.At, Rest(pedal.At), pedal.Value);
                break;
            case Step.Buttons:
                NextButton();
                return true;
            case Step.Done:
                return true;
        }
        _peak.Clear();
        Current++;
        return true;
    }

    private void NextButton()
    {
        if (++ButtonIndex >= ButtonList.Length) Current = Step.Done;
    }

    private int Rest((string Dev, int Axis) at) => _rest[at.Dev].Axis[at.Axis];

    private ((string Dev, int Axis) At, int Value)? Best(Func<(string Dev, int Axis), bool> ok)
    {
        var moved = _peak.Where(p => Math.Abs(p.Value - Rest(p.Key)) >= MinMove && ok(p.Key)).OrderByDescending(p => Math.Abs(p.Value - Rest(p.Key))).ToList();
        return moved.Count == 0 ? null : (moved[0].Key, moved[0].Value);
    }

    /// <summary>O resultado no formato da DLL (sem a sensibilidade e a força, que ficam à parte).</summary>
    public string Result()
    {
        int Dev(string d) => d == _steer.Dev ? 0 : 1;
        string Pedal(((string Dev, int Axis) At, int Idle, int Full) p) => $"{Dev(p.At.Dev)}.{p.At.Axis},{p.Idle},{p.Full}";
        var parts = new List<string> { "dev=" + _steer.Dev };
        if (_pedals.Length > 0) parts.Add("ped=" + _pedals);
        parts.Add($"s={_steer.Axis},{_left},{Rest(_steer)},{_right}");
        parts.Add("g=" + Pedal(_gas));
        parts.Add("b=" + Pedal(_brake));
        var pad = _buttons.Where(b => b.Bits != 0).Select(b => $"{b.Bits:X}:{Dev(b.Dev)}.{b.Button}").ToList();
        if (pad.Count > 0) parts.Add("btn=" + string.Join(",", pad));
        foreach (var b in _buttons.Where(b => b.Bits == 0)) parts.Add($"tg={Dev(b.Dev)}.{b.Button}");
        return string.Join(";", parts);
    }
}
