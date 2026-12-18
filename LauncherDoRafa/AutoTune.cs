namespace LauncherDoRafa;

/// <summary>
/// O ajuste automático entre partidas: com o FPS medido (SessionMeasure) e o uso da placa (GameUsage), sobe ou desce um
/// degrau de preset (Qualidade, Equilíbrio, Desempenho). Só mexe quando as opções batem com um preset (o que a pessoa
/// mudou à mão fica como está), só depois de duas partidas seguidas pedindo a mesma coisa com as mesmas configurações
/// (uma partida ruim sozinha não conta), e não desce o preset quando quem segura é o processador (baixar gráficos não
/// adianta: diz isso). Ideia do Nuance (adaptatif) e do hleb (optimizer_core).
/// </summary>
public static class AutoTune
{
    public enum Move { None, Lighter, Heavier, Cpu }

    /// <summary>O FPS que se busca: abaixo de 90% dele desce; com 40% a mais (e o 1% pior acima dele) sobe.</summary>
    public const double Target = 60;
    /// <summary>Partidas mais curtas que isso não contam (abrir e fechar não diz nada do FPS).</summary>
    public const double MinMinutes = 10;

    /// <summary>O que uma partida pede, sozinha.</summary>
    public static Move Want(double? median, double? p1, double? gpuBusy)
    {
        if (median is not { } m) return Move.None;
        if (m < Target * 0.9)
            return gpuBusy is <= 65 ? Move.Cpu : gpuBusy is null or >= 80 ? Move.Lighter : Move.None;
        if (m >= Target * 1.4 && p1 is { } low && low >= Target * 0.8 && gpuBusy is null or < 90) return Move.Heavier;
        return Move.None;
    }

    /// <summary>
    /// O degrau novo (índice do preset; 0 = o mais pesado) e o porquê, pelas duas últimas partidas medidas deste port, ou
    /// null. current = o preset que as opções de agora acendem (null = personalizado: não mexe).
    /// </summary>
    public static (int Index, Move Move)? Decide(int? current, int presetCount, IReadOnlyList<SessionLog> portSessions)
    {
        var last = portSessions.Where(s => s.Result == "ok" && s.Minutes >= MinMinutes && (s.Median ?? s.Avg) is not null).TakeLast(2).ToList();
        if (last.Count < 2 || last[0].CfgKey != last[1].CfgKey || last[1].CfgKey is null) return null;
        var a = Want(last[0].Median ?? last[0].Avg, last[0].P1, last[0].GpuBusy);
        var b = Want(last[1].Median ?? last[1].Avg, last[1].P1, last[1].GpuBusy);
        if (a != b || b == Move.None) return null;
        if (b == Move.Cpu) return (current ?? -1, Move.Cpu);
        if (current is not { } cur) return null;
        var next = b == Move.Lighter ? cur + 1 : cur - 1;
        return next >= 0 && next < presetCount ? (next, b) : null;
    }
}
