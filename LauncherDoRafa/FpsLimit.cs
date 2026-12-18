namespace LauncherDoRafa;

/// <summary>
/// "O que limita seu FPS": depois de uma partida boa (sem queda), cruza o que o launcher mediu (FPS da partida, uso da
/// placa, memória de vídeo, RAM e memória virtual que sobraram, shaders pré-compilados ou não) e diz uma causa só, a
/// mais provável, com o que fazer. Ideia do hleb (diagnose_core), Kozaku (fps_report) e VIctory-Launcher.
/// A ordem importa: falta de memória e memória de vídeo cheia derrubam o FPS de qualquer jeito, então vêm antes de
/// "placa ou processador"; engasgos sem shaders prontos vêm antes porque pré-compilar resolve na hora.
/// </summary>
public static class FpsLimit
{
    public sealed record Input(double? Median, double? P1, double? GpuBusy, double? VramPeakGb, double? VramTotalGb,
                               double? RamFreeMinGb, double? CommitFreeMinGb, bool Precompiled);

    public sealed record Finding(string Code, string Title, string Advice, FixAction Fix = FixAction.None, string FixLabel = "");

    /// <summary>Abaixo disso o FPS conta como "baixo" para falar de placa ou processador.</summary>
    public const double LowFps = 55;

    /// <summary>O nome curto de uma causa guardada na partida (SessionLog.Limit); "" = desconhecida.</summary>
    public static string TitleOf(string? code) => code switch
    {
        "ram" => Tr.T("Faltou memória"),
        "vram" => Tr.T("Memória de vídeo cheia"),
        "shaders" => Tr.T("Engasgos de shader"),
        "gpu" => Tr.T("A placa de vídeo"),
        "cpu" => Tr.T("O processador"),
        "stutter" => Tr.T("Engasgos"),
        _ => "",
    };

    public static Finding? Diagnose(Input i)
    {
        if (i.Median is not { } med || med <= 0) return null;

        if (i.CommitFreeMinGb is < 1.0 || i.RamFreeMinGb is < 0.5)
            return new Finding("ram", Tr.T("Faltou memória"),
                Tr.F("Faltou memória na partida: sobraram só {0} GB. O Windows passa a usar o disco e o FPS despenca. Feche o navegador e os programas pesados antes de jogar e deixe a memória virtual ligada num SSD.",
                    Math.Round(Math.Min(i.RamFreeMinGb ?? 99, i.CommitFreeMinGb ?? 99), 1)),
                FixAction.VirtualMemory, Tr.T("AJUSTAR A MEMÓRIA VIRTUAL"));

        if (i.VramPeakGb is { } vram && i.VramTotalGb is { } total && total > 1 && vram >= total * 0.93)
            return new Finding("vram", Tr.T("Memória de vídeo cheia"),
                Tr.F("A memória de vídeo encheu ({0} de {1} GB): a placa passa a buscar as texturas na RAM e o jogo engasga. Um preset mais leve (texturas e resolução menores) resolve.",
                    Math.Round(vram, 1), Math.Round(total, 1)),
                FixAction.PresetPerformance, Tr.T("USAR O PRESET MAIS LEVE"));

        var stutter = i.P1 is { } p1 && p1 < med * 0.45;
        if (stutter && !i.Precompiled)
            return new Finding("shaders", Tr.T("Engasgos de shader"),
                Tr.F("Muitos engasgos (o 1% pior foi {0} FPS, a mediana {1}): os shaders ainda estavam sendo montados durante o jogo. Pré-compilar antes tira a maior parte.",
                    Math.Round(i.P1!.Value), Math.Round(med)),
                FixAction.ShowPreload, Tr.T("PRÉ-COMPILAR"));

        if (med < LowFps && i.GpuBusy is { } gpu)
        {
            if (gpu >= 88)
                return new Finding("gpu", Tr.T("A placa de vídeo"),
                    Tr.F("Quem limita é a placa de vídeo ({0}% de uso). Baixe a resolução, ligue o DLSS ou FSR no modo desempenho ou use um preset mais leve.", Math.Round(gpu)),
                    FixAction.PresetPerformance, Tr.T("USAR O PRESET MAIS LEVE"));
            if (gpu <= 65)
                return new Finding("cpu", Tr.T("O processador"),
                    Tr.F("Quem limita é o processador: a placa ficou com só {0}% de uso. Baixar os gráficos quase não muda nada; menos gente e trânsito na rua, menos distância de visão e fechar o que está aberto ajudam. Resolução mais alta sai de graça.", Math.Round(gpu)));
        }

        if (stutter)
            return new Finding("stutter", Tr.T("Engasgos"),
                Tr.F("Engasgos mesmo com os shaders prontos (o 1% pior foi {0} FPS, a mediana {1}). Confira se o jogo está num SSD e feche os overlays e programas de gravação.",
                    Math.Round(i.P1!.Value), Math.Round(med)));
        return null;
    }
}
