using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// Passa o Windows Defender no port que acabou de ser instalado (MpCmdRun -Scan -ScanType 3, sem remover nada) e diz o
/// resultado: "conferido pelo Windows Defender" em vez de pedir para pôr exclusão no antivírus. Ideia do Palm e do
/// ViceLauncher (pente fino nos launchers do PortWatch, 18/12/2026).
///
/// Sem Defender (outro antivírus ligado, Windows sem ele): não diz nada. Um aviso do Defender vira um alerta amarelo,
/// não um bloqueio: alarme falso é comum em ports.
/// </summary>
public static class DefenderScan
{
    public enum Outcome { Clean, Threat, Unavailable }

    public sealed record Result(Outcome Outcome, string Threat = "");

    /// <summary>O MpCmdRun mais novo (o da pasta Platform, que o Windows Update atualiza) ou o de Program Files.</summary>
    public static string? Find()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var platform = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows Defender", "Platform");
            if (Directory.Exists(platform))
                foreach (var dir in Directory.EnumerateDirectories(platform).OrderByDescending(d => Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version()))
                    if (File.Exists(Path.Combine(dir, "MpCmdRun.exe"))) return Path.Combine(dir, "MpCmdRun.exe");
            var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", "MpCmdRun.exe");
            return File.Exists(old) ? old : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// O resultado pela saída e pelo código do MpCmdRun: 0 = nada achado; 2 = achou (a linha "Threat : nome"); qualquer
    /// outro (Defender desligado, outro antivírus) = não deu para conferir.
    /// </summary>
    public static Result Interpret(int exitCode, string output)
    {
        if (exitCode == 0) return new Result(Outcome.Clean);
        if (exitCode == 2)
        {
            var m = Regex.Match(output ?? "", @"^\s*Threat\s*:\s*(.+?)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return new Result(Outcome.Threat, m.Success ? m.Groups[1].Value : "");
        }
        return new Result(Outcome.Unavailable);
    }

    /// <summary>Confere um arquivo ou uma pasta (até 5 minutos). Nunca lança: sem Defender, Unavailable.</summary>
    public static async Task<Result> ScanAsync(string path, CancellationToken ct)
    {
        if (Find() is not { } mp || !(File.Exists(path) || Directory.Exists(path))) return new Result(Outcome.Unavailable);
        try
        {
            var psi = new ProcessStartInfo(mp) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "-Scan", "-ScanType", "3", "-File", path, "-DisableRemediation" }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return new Result(Outcome.Unavailable);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromMinutes(5));
            var output = p.StandardOutput.ReadToEndAsync(limit.Token);
            _ = p.StandardError.ReadToEndAsync(limit.Token);
            try { await p.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch { /* já fechou */ } return new Result(Outcome.Unavailable); }
            return Interpret(p.ExitCode, await output);
        }
        catch { return new Result(Outcome.Unavailable); }
    }

    /// <summary>O que conferir de um port instalado: a pasta do programa dele; solto na pasta do jogo, só o .exe.</summary>
    public static string? TargetOf(string gameDir, string exe)
    {
        if (string.IsNullOrEmpty(exe)) return null;
        var full = Path.GetFullPath(Path.Combine(gameDir, exe));
        var dir = Path.GetDirectoryName(full);
        if (dir is null) return null;
        return string.Equals(dir.TrimEnd('\\', '/'), Path.GetFullPath(gameDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase) ? full : dir;
    }
}
