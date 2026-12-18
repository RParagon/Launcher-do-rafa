using System.Runtime.InteropServices;

namespace LauncherDoRafa;

/// <summary>
/// O guardião durante o jogo (qualquer port): avisa por cima do jogo quando a memória do PC está acabando (o Windows
/// vai travar ou o jogo cair) e quando o jogo parou de responder por vários segundos (a placa travou), para salvar e
/// fechar antes de o PC congelar. Só avisa: quem fecha é a pessoa (o botão FECHAR O JOGO fica no launcher). O Whiplash
/// continua com o dele, que fecha sozinho (ele reserva 30 a 45 GB). Ideia do VIctory-Launcher e do StallGuard do furrVI.
/// </summary>
public sealed class GameGuard
{
    public enum Alert { None, Memory, Hung }

    /// <summary>Memória virtual livre abaixo disso, ou RAM livre abaixo de <see cref="RamLowGb"/>, em 2 leituras seguidas.</summary>
    public const double CommitLowGb = 1.0, RamLowGb = 0.6;
    /// <summary>O jogo sem responder por esse tempo (o Windows já chama de "não respondendo" com 5 s).</summary>
    public static readonly TimeSpan HungFor = TimeSpan.FromSeconds(8);
    /// <summary>Um aviso do mesmo tipo no máximo a cada 10 minutos.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(10);

    private int _lowSamples, _lastSample = -1;
    private DateTime? _hungSince;
    private DateTime _lastMemory = DateTime.MinValue, _lastHung = DateTime.MinValue;

    /// <summary>
    /// Uma volta do relógio da partida (2 s). sample = o número da leitura de memória (GameUsage.Latest): a mesma
    /// leitura não conta duas vezes.
    /// </summary>
    public Alert Feed(DateTime now, double? ramFreeGb, double? commitFreeGb, int sample, bool hung)
    {
        if (sample != _lastSample)
        {
            _lastSample = sample;
            var low = commitFreeGb is < CommitLowGb || ramFreeGb is < RamLowGb;
            _lowSamples = low ? _lowSamples + 1 : 0;
            if (_lowSamples >= 2 && now - _lastMemory >= Quiet) { _lastMemory = now; return Alert.Memory; }
        }
        if (!hung) { _hungSince = null; return Alert.None; }
        _hungSince ??= now;
        if (now - _hungSince >= HungFor && now - _lastHung >= Quiet) { _lastHung = now; return Alert.Hung; }
        return Alert.None;
    }

    /// <summary>Alguma janela principal dos processos do jogo está "não respondendo" para o Windows?</summary>
    public static bool AnyHung(IEnumerable<int> pids)
    {
        if (!OperatingSystem.IsWindows()) return false;
        foreach (var id in pids)
        {
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById(id);
                var h = p.MainWindowHandle;
                if (h != IntPtr.Zero && IsHungAppWindow(h)) return true;
            }
            catch { /* já fechou */ }
        }
        return false;
    }

    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr hwnd);
}
