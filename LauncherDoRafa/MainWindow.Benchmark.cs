using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// TESTE DE FPS (Benchmark): o botão em HISTÓRICO arma o teste; no próximo JOGAR (ou já, com o jogo aberto), quando o
/// mundo aparece e fica 10 s na tela, mede 90 s. Avisa por cima do jogo quando começa e quando termina. Os resultados
/// ficam em HISTÓRICO, lado a lado, com COPIAR PARA O DISCORD.
/// </summary>
public partial class MainWindow
{
    private enum BenchState { Off, Armed, Measuring }
    private BenchState _bench;
    private int _benchInWorld;
    private DateTime _benchStart, _benchArmedInFront = DateTime.MinValue;
    private readonly List<double> _benchSamples = [];
    private string _benchPort = "";

    private void ArmBenchmark()
    {
        _bench = BenchState.Armed;
        _benchInWorld = 0;
        _benchArmedInFront = DateTime.MinValue;
        _benchPort = PortKey;
        _benchSamples.Clear();
        HistoryOverlay.IsVisible = false;
        SetStatus(T("Teste de FPS ligado: clique em JOGAR, carregue o seu save e fique parado num lugar (sempre o mesmo, para comparar). Ele começa sozinho quando o mundo aparecer e dura 90 segundos."), Yellow);
    }

    /// <summary>Uma volta do relógio da partida (2 s), com o jogo aberto.</summary>
    private void BenchTick(List<int> pids)
    {
        if (_bench == BenchState.Off || PortKey != _benchPort) return;
        var inFront = GameSplash.GameInFront(pids);
        var cap = inFront ? GameSplash.ReadCaption(pids) : null;
        if (_bench == BenchState.Armed)
        {
            if (!inFront || cap is null) { _benchInWorld = 0; return; }
            if (_benchArmedInFront == DateTime.MinValue) _benchArmedInFront = DateTime.Now;
            // o mundo na tela: muitos desenhos por quadro (o menu e o carregamento desenham pouco); sem a conta no título, pelo tempo
            var inWorld = cap.Value.Draws is { } d ? d >= MinWorldDraws : DateTime.Now - _benchArmedInFront >= Benchmark.FallbackStart;
            _benchInWorld = inWorld ? _benchInWorld + 1 : 0;
            if (_benchInWorld < Benchmark.InWorldTicks) return;
            _bench = BenchState.Measuring;
            _benchStart = DateTime.Now;
            _benchSamples.Clear();
            BenchCard(T("Teste de FPS começou"), T("Fique parado por 90 segundos, sem mexer a câmera."));
            return;
        }
        if (inFront && cap is { Fps: > 0 and <= MaxPlausibleFps } c) _benchSamples.Add(c.Fps);
        if (DateTime.Now - _benchStart < Benchmark.Length) return;
        _bench = BenchState.Off;
        if (Benchmark.Compute(_benchSamples) is not { } r)
        {
            BenchCard(T("Teste de FPS não valeu"), T("O jogo saiu da frente quase o tempo todo. Arme de novo em HISTÓRICO."));
            return;
        }
        var sel = SelectedSettings();
        var preset = Presets.FirstOrDefault(p => p.Values.All(v => sel.GetValueOrDefault(v.Key) == v.Value)).Name;
        r.Port = PortKey;
        r.Version = Installed?.Tag ?? "";
        r.When = DateTime.Now;
        r.Preset = preset is null ? "" : T(preset);
        r.CfgKey = SessionMeasure.ConfigKey(PortSettingsNow());
        r.Gpu = GpuName();
        _settings.Benchmarks.Add(r);
        if (_settings.Benchmarks.Count > Benchmark.Keep) _settings.Benchmarks.RemoveRange(0, _settings.Benchmarks.Count - Benchmark.Keep);
        _settings.Save();
        BenchCard(F("Teste de FPS: {0} FPS", Math.Round(r.Avg)), F("Mediana {0} · pior {1}. O resultado fica em HISTÓRICO.", Math.Round(r.Median), Math.Round(r.Worst)));
        SetStatus(F("✓ Teste de FPS pronto: {0} FPS de média, mediana {1}, pior momento {2}. Compare e copie em HISTÓRICO.", Math.Round(r.Avg), Math.Round(r.Median), Math.Round(r.Worst)), Green);
    }

    private void BenchCard(string title, string text) => _ = Task.Run(async () =>
    {
        try
        {
            if (await GameSplash.WaitForGameWindowAsync(TimeSpan.FromSeconds(4), CancellationToken.None) is { } rect)
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => GameSplash.ShowAsync(title, text, null, rect));
        }
        catch { /* sem o cartão: fica o status do launcher */ }
    });

    /// <summary>Os testes do port escolhido em HISTÓRICO (ou de todos), lado a lado, com COPIAR PARA O DISCORD.</summary>
    private Control? BenchmarkBlock(string port)
    {
        var list = _settings.Benchmarks.Where(b => port.Length == 0 || b.Port == port).OrderByDescending(b => b.When).Take(8).ToList();
        if (list.Count == 0) return null;
        var box = new StackPanel { Spacing = 4, Margin = new Thickness(0, 10, 0, 6) };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        head.Children.Add(new TextBlock { Text = T("TESTES DE FPS"), FontSize = 11, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = Pink, VerticalAlignment = VerticalAlignment.Center });
        var copy = new Button { Content = T("COPIAR PARA O DISCORD"), Padding = new Thickness(10, 4), FontSize = 10 };
        copy.Classes.Add("ghost");
        copy.Click += async (_, _) =>
        {
            try { if (Clipboard is { } cb) await cb.SetTextAsync(Benchmark.DiscordText(list, PortName)); copy.Content = T("✓ COPIADO"); }
            catch { /* sem a área de transferência */ }
        };
        Grid.SetColumn(copy, 1);
        head.Children.Add(copy);
        box.Children.Add(head);
        var best = list.Max(b => b.Avg);
        foreach (var b in list)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(new StackPanel
            {
                Spacing = 1,
                Children =
                {
                    new TextBlock { Text = $"{PortName(b.Port)} {b.Version}".Trim() + (b.Preset.Length > 0 ? " · " + b.Preset : ""), FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = When(b.When) + " · " + F("mediana {0} · pior {1}", Math.Round(b.Median), Math.Round(b.Worst)), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")) },
                },
            });
            var fps = new TextBlock { Text = F("{0} FPS", Math.Round(b.Avg)), FontSize = 14, FontWeight = FontWeight.Black, VerticalAlignment = VerticalAlignment.Center,
                                      Foreground = b.Avg >= best - 0.5 ? Green : Brushes.White, Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(fps, 1);
            row.Children.Add(fps);
            box.Children.Add(new Border { Child = row, Padding = new Thickness(0, 6), BorderBrush = new SolidColorBrush(Color.Parse("#10FFFFFF")), BorderThickness = new Thickness(0, 0, 0, 1) });
        }
        return box;
    }
}
