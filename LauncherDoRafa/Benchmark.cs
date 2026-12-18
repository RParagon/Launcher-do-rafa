using System.Globalization;
using System.Text;

namespace LauncherDoRafa;

/// <summary>Um teste de FPS guardado no PC (Benchmark).</summary>
public sealed class BenchResult
{
    public string Port { get; set; } = "";
    public string Version { get; set; } = "";
    public DateTime When { get; set; }
    /// <summary>O preset aceso no teste ("" = personalizado) e a chave das configurações (SessionMeasure.ConfigKey).</summary>
    public string Preset { get; set; } = "";
    public string CfgKey { get; set; } = "";
    public string Gpu { get; set; } = "";
    public int Samples { get; set; }
    public double Avg { get; set; }
    public double Median { get; set; }
    /// <summary>O pior momento (a pior leitura de 2 s) e o 1% pior das leituras.</summary>
    public double Worst { get; set; }
    public double P1 { get; set; }
    public double? GpuBusy { get; set; }
}

/// <summary>
/// O TESTE DE FPS (benchmark guiado): 90 segundos medidos com o mundo do jogo na tela, sempre do mesmo jeito (a pessoa
/// carrega o save e fica parada no mesmo lugar), para comparar versões, presets e ports lado a lado e colar no Discord.
/// O FPS vem do título da janela do jogo a cada 2 s (o que o port mostra), então o "pior" é o de 2 s, não de um quadro.
/// Ideia do VI-Engine, Ember, AmericasLauncher e AHMAD (bench kit).
/// </summary>
public static class Benchmark
{
    public static readonly TimeSpan Length = TimeSpan.FromSeconds(90);
    /// <summary>Leituras seguidas com o mundo na tela antes de começar (2 s cada: 10 s).</summary>
    public const int InWorldTicks = 5;
    /// <summary>Port sem a conta de desenhos no título: começa depois disso com o jogo na frente.</summary>
    public static readonly TimeSpan FallbackStart = TimeSpan.FromSeconds(120);
    public const int Keep = 40;

    /// <summary>As contas de um teste; null = poucas leituras (menos de 20: o jogo saiu da frente quase o tempo todo).</summary>
    public static BenchResult? Compute(IReadOnlyList<double> fps)
    {
        var list = fps.Where(x => x > 0 && double.IsFinite(x)).ToList();
        if (list.Count < 20) return null;
        var sorted = list.OrderBy(x => x).ToList();
        var median = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        return new BenchResult
        {
            Samples = list.Count, Avg = Math.Round(list.Average(), 1), Median = Math.Round(median, 1),
            Worst = Math.Round(sorted[0], 1), P1 = Math.Round(sorted[(int)Math.Floor((sorted.Count - 1) * 0.01)], 1),
        };
    }

    /// <summary>O texto para colar no Discord: uma tabela em bloco de código, o mais novo primeiro.</summary>
    public static string DiscordText(IEnumerable<BenchResult> results, Func<string, string> portName)
    {
        var list = results.OrderByDescending(r => r.When).Take(8).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("**" + Tr.T("Teste de FPS (90 s, Launcher do Rafa)") + "**" + (list.FirstOrDefault()?.Gpu is { Length: > 0 } g ? " · " + g : ""));
        sb.AppendLine("```");
        var rows = list.Select(r => (Name: $"{portName(r.Port)} {r.Version}".Trim() + (r.Preset.Length > 0 ? " · " + r.Preset : ""),
            Fps: string.Format(CultureInfo.InvariantCulture, "{0,5:0} {1,5:0} {2,5:0}", r.Avg, r.Median, r.Worst))).ToList();
        var w = Math.Min(42, rows.Select(r => r.Name.Length).DefaultIfEmpty(10).Max());
        sb.AppendLine($"{"".PadRight(w)}  {Tr.T("média"),5} {Tr.T("mediana"),5} {Tr.T("pior"),5}");
        foreach (var r in rows) sb.AppendLine($"{(r.Name.Length > w ? r.Name[..w] : r.Name.PadRight(w))}  {r.Fps}");
        sb.Append("```");
        return sb.ToString();
    }
}
