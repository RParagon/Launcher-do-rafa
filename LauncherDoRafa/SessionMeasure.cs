using System.Security.Cryptography;
using System.Text;

namespace LauncherDoRafa;

/// <summary>
/// As contas de uma partida, das leituras de FPS em jogo (uma a cada 4 s, depois dos 3 minutos de aquecimento e já
/// sem menu e tela de carregamento: FpsStats): a mediana, o 1% das piores leituras, o menor FPS mantido por ~8 s (duas
/// leituras seguidas) e a chave das configurações (para comparar só partidas com as mesmas configurações). Ideia do
/// VIctory-Launcher, ViceLauncher, TZ-VI e furrVI (pente fino nos launchers do PortWatch).
/// </summary>
public static class SessionMeasure
{
    public sealed record Result(double? Median, double? P1, double? Hold, int Used);

    public static Result Compute(IReadOnlyList<double> fps)
    {
        var list = fps.ToList();
        if (list.Count < 3) return new Result(null, null, null, list.Count);
        var sorted = list.OrderBy(x => x).ToList();
        var median = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        var p1 = sorted[(int)Math.Floor((sorted.Count - 1) * 0.01)];
        var hold = Enumerable.Range(0, list.Count - 1).Select(i => (list[i] + list[i + 1]) / 2).Min();
        return new Result(Math.Round(median, 1), Math.Round(p1, 1), Math.Round(hold, 1), list.Count);
    }

    /// <summary>
    /// Uma chave curta das configurações da partida (as com valor, em ordem): a mesma chave = as mesmas configurações.
    /// Vazia = tudo no padrão do port.
    /// </summary>
    public static string ConfigKey(IReadOnlyDictionary<string, string>? settings)
    {
        var parts = (settings ?? new Dictionary<string, string>())
            .Where(p => p.Value.Length > 0)
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value}");
        var text = string.Join("\n", parts);
        return text.Length == 0 ? "" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12].ToLowerInvariant();
    }

    /// <summary>
    /// A diferença para a partida anterior do mesmo port, versão e configurações (as duas com FPS medido): "+3", "-5",
    /// "igual". null = não tem com o que comparar.
    /// </summary>
    public static string? VersusPrevious(IReadOnlyList<SessionLog> sessions, SessionLog now)
    {
        if ((now.Median ?? now.Avg) is not { } cur) return null;
        var prev = sessions.Where(s => !ReferenceEquals(s, now) && s.When < now.When && s.Port == now.Port && s.Version == now.Version
                                       && s.CfgKey == now.CfgKey && (s.Median ?? s.Avg) is not null)
            .OrderByDescending(s => s.When).FirstOrDefault();
        if (prev is null) return null;
        var d = (int)Math.Round(cur - (prev.Median ?? prev.Avg)!.Value);
        return d == 0 ? "=" : d > 0 ? $"+{d}" : d.ToString();
    }
}
