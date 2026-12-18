using System.Runtime.InteropServices;

namespace LauncherDoRafa;

/// <summary>
/// Os sons de navegação do controle (pedido do Rafa: "um sonzinho bem leve, algo clean"): um tique curtinho ao andar, um
/// "plim" de duas notas subindo ao confirmar e as mesmas notas descendo ao voltar. Feitos aqui mesmo (senos puros, baixinhos,
/// sem arquivo) e tocados pelo próprio Windows (PlaySound, da memória). Um som novo corta o anterior: são curtos, não somam.
/// </summary>
public static class NavSound
{
    public enum Kind { Move, Select, Back }

    private const int Rate = 22050;
    private static readonly Dictionary<Kind, GCHandle> Pinned = [];
    private static DateTime _last;

    /// <summary>Desligado nas preferências (ou no meio da abertura, que tem a sirene): não toca.</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>O WAV (mono, 16 bits) de cada som.</summary>
    public static byte[] Build(Kind kind) => kind switch
    {
        // tique: 28 ms, uma nota só, some rápido (o som de passar o dedo numa lista de console)
        Kind.Move => Wav(Tone(1318.5, 0.028, 0.09, 0.006)),
        // confirmar: duas notas subindo (Mi → Si), a segunda um pouco mais longa
        Kind.Select => Wav([.. Tone(987.8, 0.045, 0.11, 0.016), .. Tone(1480.0, 0.09, 0.10, 0.03)]),
        // voltar: as duas descendo, mais baixinho
        _ => Wav([.. Tone(1318.5, 0.04, 0.08, 0.014), .. Tone(880.0, 0.07, 0.075, 0.025)]),
    };

    /// <summary>Uma nota: seno com um pouco da oitava (fica mais "vidro", menos apito), ataque de 2 ms e cauda que some.</summary>
    internal static short[] Tone(double hz, double seconds, double volume, double decay)
    {
        var n = (int)(seconds * Rate);
        var s = new short[n];
        for (var i = 0; i < n; i++)
        {
            var t = i / (double)Rate;
            var attack = Math.Clamp(t / 0.002, 0, 1);
            var tail = Math.Clamp((seconds - t) / 0.004, 0, 1); // termina no zero: sem estalo no fim
            var env = attack * Math.Exp(-t / decay) * tail;
            var v = volume * env * (Math.Sin(2 * Math.PI * hz * t) + 0.18 * Math.Sin(4 * Math.PI * hz * t));
            s[i] = (short)Math.Clamp(v * short.MaxValue, short.MinValue, short.MaxValue);
        }
        return s;
    }

    private static byte[] Wav(short[] samples)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var data = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + data); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(data);
        foreach (var x in samples) w.Write(x);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Toca (sem esperar). Fora do Windows, desligado ou logo depois de outro tique (segurando o direcional): nada.</summary>
    public static void Play(Kind kind)
    {
        if (!Enabled || !OperatingSystem.IsWindows()) return;
        var now = DateTime.UtcNow;
        if (kind == Kind.Move && now - _last < TimeSpan.FromMilliseconds(45)) return;
        _last = now;
        try
        {
            if (!Pinned.TryGetValue(kind, out var h))
                Pinned[kind] = h = GCHandle.Alloc(Build(kind), GCHandleType.Pinned); // fica na memória: o Windows lê dela enquanto toca
            PlaySound(h.AddrOfPinnedObject(), IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
        }
        catch { /* sem som: a navegação segue igual */ }
    }

    private const uint SND_ASYNC = 0x0001, SND_NODEFAULT = 0x0002, SND_MEMORY = 0x0004;

    [DllImport("winmm.dll", SetLastError = false)]
    private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);
}
