using System.Diagnostics;

namespace LauncherDoRafa;

/// <summary>
/// O comando exato com que o launcher abriu o port (o botão COPIAR COMANDO do terminal): as variáveis de ambiente que
/// o launcher pôs ou mudou, o programa e os argumentos. Serve para repetir no Prompt de Comando e para pedir ajuda.
/// </summary>
public static class CommandLine
{
    /// <summary>Um argumento como o cmd espera: entre aspas só quando precisa.</summary>
    public static string Quote(string arg) =>
        arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c is '"' or '&' or '|' or '<' or '>' or '^' or '%') ? arg : "\"" + arg.Replace("\"", "\\\"") + "\"";

    /// <param name="baseEnv">O ambiente do próprio launcher: só o que difere dele aparece. null = o atual.</param>
    /// <param name="profile">A pasta do usuário, que vira %USERPROFILE% (sem o nome da pessoa). null = a atual.</param>
    public static string Describe(ProcessStartInfo psi, IDictionary<string, string?>? baseEnv = null, string? profile = null)
    {
        var lines = new List<string>();
        if (!psi.UseShellExecute)
        {
            if (baseEnv is null)
            {
                baseEnv = new Dictionary<string, string?>(StringComparer.Ordinal);
                foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables()) baseEnv[(string)e.Key] = (string?)e.Value;
            }
            foreach (var (k, v) in psi.Environment.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
                if (!baseEnv.TryGetValue(k, out var old) || old != v) lines.Add($"set {Quote($"{k}={v}")}");
        }
        if (psi.WorkingDirectory is { Length: > 0 } wd) lines.Add("cd /d " + Quote(wd));
        var args = psi.ArgumentList.Count > 0 ? string.Join(" ", psi.ArgumentList.Select(Quote)) : psi.Arguments;
        lines.Add((Quote(psi.FileName) + " " + args).TrimEnd());
        var text = string.Join("\n", lines);
        profile ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return profile.Length > 3 ? text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase) : text;
    }
}
