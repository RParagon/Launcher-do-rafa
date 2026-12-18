using System.Diagnostics;
using Microsoft.Win32;

namespace LauncherDoRafa;

/// <summary>
/// O tempo que o Windows espera a placa de vídeo antes de reiniciar o driver (TDR, 2 s no padrão). Um quadro pesado
/// (shader montando, cena cheia) passa disso e o jogo cai com "device removed". Subir para 10 s só é oferecido depois
/// de uma queda assim, e tem DESFAZER (volta exatamente o que estava). Ideia do VIctory-Launcher (launcher-pc.ps1, que
/// também só mexe depois do "device removed") e do VI-Engine.
/// Fica no registro do Windows (HKLM): pede permissão de administrador e vale depois de reiniciar o PC.
/// </summary>
public static class Tdr
{
    public const string KeyPath = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    public const int Delay = 10, DdiDelay = 20;

    /// <summary>Os valores de agora (null = não existe: o padrão do Windows).</summary>
    public static (int? Delay, int? DdiDelay) Current()
    {
        if (!OperatingSystem.IsWindows()) return (null, null);
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(KeyPath);
            return (k?.GetValue("TdrDelay") as int?, k?.GetValue("TdrDdiDelay") as int?);
        }
        catch { return (null, null); }
    }

    /// <summary>Já está alto o bastante (por nós ou por outra pessoa)?</summary>
    public static bool Raised(int? delay) => delay is >= Delay;

    /// <summary>Os comandos do reg.exe para pôr os valores (ou apagar, null = voltar ao padrão do Windows).</summary>
    public static List<string> Commands(int? delay, int? ddiDelay)
    {
        string Set(string name, int? v) => v is { } x
            ? $"add \"HKLM\\{KeyPath}\" /v {name} /t REG_DWORD /d {x} /f"
            : $"delete \"HKLM\\{KeyPath}\" /v {name} /f";
        return [Set("TdrDelay", delay), Set("TdrDdiDelay", ddiDelay)];
    }

    /// <summary>
    /// Roda os comandos como administrador (uma janela de permissão do Windows só, pelo cmd). true = o Windows aceitou
    /// e terminou sem erro; false = a pessoa recusou ou deu erro.
    /// </summary>
    public static async Task<bool> RunElevatedAsync(IEnumerable<string> regArgs)
    {
        if (!OperatingSystem.IsWindows()) return false;
        // o "delete" de um valor que não existe dá erro: não conta (o resultado é o mesmo)
        var line = string.Join(" & ", regArgs.Select(a => "reg " + a + (a.StartsWith("delete", StringComparison.Ordinal) ? " 2>nul" : "")));
        try
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + line + " & exit /b 0")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            if (p is null) return false;
            await p.WaitForExitAsync();
            return p.ExitCode == 0;
        }
        catch { return false; } // recusou a permissão
    }
}
