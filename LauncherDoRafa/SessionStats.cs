namespace LauncherDoRafa;

/// <summary>
/// As contas da página HISTÓRICO: as partidas guardadas no PC (SessionLog) juntadas por port ou por versão.
/// O FPS de um grupo é a média das partidas medidas, pesada pelo tempo de cada uma (uma partida de 2 horas conta mais
/// que uma de 5 minutos). As partidas que não abriram não entram no tempo nem no FPS, só na conta das falhas.
/// </summary>
public static class SessionStats
{
    public sealed record Summary(string Key, int Count, double Minutes, double? Avg, double? Low, int Crashed, int NotOpened, DateTime Last)
    {
        /// <summary>Das partidas, quantas caíram ou não abriram (0 a 1).</summary>
        public double FailRate => Count == 0 ? 0 : (Crashed + NotOpened) / (double)Count;
    }

    public static List<Summary> By(IEnumerable<SessionLog> sessions, Func<SessionLog, string> key) =>
        sessions.GroupBy(key)
            .Select(g =>
            {
                var list = g.ToList();
                var played = list.Where(s => s.Result != "nao_abriu").ToList();
                return new Summary(g.Key, list.Count, played.Sum(s => Math.Max(0, s.Minutes)),
                    Weighted(played, s => s.Avg), Weighted(played, s => s.Low),
                    list.Count(s => s.Result == "caiu"), list.Count(s => s.Result == "nao_abriu"), list.Max(s => s.When));
            })
            .OrderByDescending(s => s.Avg ?? -1).ThenByDescending(s => s.Minutes)
            .ToList();

    private static double? Weighted(List<SessionLog> list, Func<SessionLog, double?> value)
    {
        double sum = 0, weight = 0;
        foreach (var s in list)
        {
            if (value(s) is not { } v || !double.IsFinite(v)) continue;
            var w = Math.Max(1, s.Minutes); // menos de 1 minuto ainda conta um pouco
            sum += v * w;
            weight += w;
        }
        return weight > 0 ? sum / weight : null;
    }
}
