using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// A página HISTÓRICO: as partidas guardadas neste PC (as mesmas do SUA ÚLTIMA PARTIDA), de todos os ports. Em cima, os
/// ports lado a lado (ou, com um port escolhido, as versões dele): partidas, tempo de jogo, FPS médio, mínimo e quanto
/// caiu. Embaixo, partida por partida. Nada sai do PC, e APAGAR O HISTÓRICO limpa tudo.
/// </summary>
public partial class MainWindow
{
    /// <summary>"" = todos os ports.</summary>
    private string _historyPort = "";
    private bool _historyClearArmed;

    private void InitHistory()
    {
        NavHistoryBtn.Click += (_, _) => OpenPage(HistoryOverlay, OpenHistory);
        HistoryCloseBtn.Click += (_, _) => HistoryOverlay.IsVisible = false;
        HistoryClearBtn.Click += (_, _) => ClearHistory();
        HistoryBenchBtn.Click += (_, _) => ArmBenchmark();
        // a linha SUA ÚLTIMA PARTIDA da tela do port leva para cá, já no port
        LastSessionBox.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        LastSessionBox.PointerPressed += (_, _) => { _historyPort = PortKey; OpenPage(HistoryOverlay, ShowHistory); };
        PadClickable(LastSessionBox, () => { _historyPort = PortKey; OpenPage(HistoryOverlay, ShowHistory); });
    }

    private void OpenHistory()
    {
        _historyPort = "";
        ShowHistory();
    }

    private void ShowHistory()
    {
        HistoryOverlay.IsVisible = true;
        _historyClearArmed = false;
        HistoryClearBtn.Content = T("Apagar o histórico");
        RenderHistory();
        RenderHistoryProfile();
        _ = LoadHistoryProfileAsync();
    }

    private void ClearHistory()
    {
        if (_settings.Sessions.Count == 0) return;
        if (!_historyClearArmed)
        {
            _historyClearArmed = true;
            HistoryClearBtn.Content = Cap(T("CLIQUE DE NOVO PARA APAGAR"));
            return;
        }
        _settings.Sessions.Clear();
        if (!PreviewMode) _settings.Save();
        _historyPort = "";
        ShowHistory();
        ShowLastSession();
    }

    /// <summary>O nome do port de uma partida (os que saíram do launcher ficam com a chave).</summary>
    private string HistoryName(string port) => AllPorts.Contains(port) || RemovedPorts.ContainsKey(port) ? InfoOf(port).Name : port;

    private void RenderHistory()
    {
        var all = _settings.Sessions;
        if (_historyPort.Length > 0 && all.All(s => s.Port != _historyPort)) _historyPort = "";

        HistoryFilters.Children.Clear();
        var ports = all.GroupBy(s => s.Port).OrderByDescending(g => g.Max(s => s.When)).Select(g => g.Key).ToList();
        if (ports.Count > 1)
            foreach (var key in new[] { "" }.Concat(ports))
            {
                var b = new Button { Classes = { "libfilter" }, Content = key.Length == 0 ? T("Todos") : HistoryName(key), Margin = new Thickness(6, 0, 0, 0) };
                b.Classes.Set("selected", key == _historyPort);
                b.Click += (_, _) => { _historyPort = key; RenderHistory(); };
                HistoryFilters.Children.Add(b);
            }

        RenderHistoryStats(all);
        HistoryList.Children.Clear();
        HistoryPorts.Children.Clear();
        HistoryClearBtn.IsVisible = all.Count > 0;
        if (all.Count == 0)
        {
            HistoryList.Children.Add(Line(T("Nenhuma partida ainda. Jogue pelo launcher e ela aparece aqui quando o jogo fechar."), 12, "#B3FFFFFF"));
            HistoryNote.Text = "";
            return;
        }

        var mine = _historyPort.Length == 0 ? all : all.Where(s => s.Port == _historyPort).ToList();
        var byPort = _historyPort.Length == 0;
        var groups = byPort ? SessionStats.By(mine, s => s.Port) : SessionStats.By(mine, s => s.Version.Length > 0 ? s.Version : "?");

        // à esquerda (maquete): o tempo de cada port (ou de cada versão, com um port escolhido), com a arte e a barra
        HistoryPortsTitle.Text = byPort ? T("Tempo por port") : F("Tempo por versão do {0}", HistoryName(_historyPort));
        var most = groups.Select(g => g.Minutes).DefaultIfEmpty(1).Max();
        foreach (var g in groups.OrderByDescending(g => g.Minutes))
        {
            var key = byPort ? g.Key : _historyPort;
            var fill = new Border { Height = 5, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left, Background = (IBrush)this.FindResource("PlayGradient")! };
            var track = new Border { Height = 5, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Color.Parse("#17FFFFFF")), Child = fill, Margin = new Thickness(0, 6, 0, 0) };
            var share = most > 0 ? g.Minutes / most : 0;
            track.SizeChanged += (_, e) => fill.Width = Math.Max(4, e.NewSize.Width * share);
            var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            top.Children.Add(new TextBlock { Text = byPort ? HistoryName(g.Key) : g.Key, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            var time = new TextBlock { Text = Duration(g.Minutes), FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White };
            Grid.SetColumn(time, 1);
            top.Children.Add(time);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            row.Children.Add(new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(9), ClipToBounds = true, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new Image { Source = (AllPorts.Contains(key) ? PortThumbFor(key, 160) : null) ?? Cover(), Stretch = Stretch.UniformToFill },
            });
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { top, track } };
            Grid.SetColumn(right, 1);
            row.Children.Add(right);
            var failed = g.Crashed + g.NotOpened;
            ToolTip.SetTip(row, F("{0} partidas", g.Count) + (g.Avg is { } a ? " · " + F("{0} FPS", Math.Round(a)) : "") + (g.Low is { } l ? " · " + F("mín. {0}", Math.Round(l)) : "")
                                + " · " + (failed == 0 ? T("nunca caiu") : F("caiu {0} ({1}%)", failed, Math.Round(100 * g.FailRate))));
            HistoryPorts.Children.Add(row);
        }

        // à direita, em cima: os testes de FPS (TESTE DE FPS), lado a lado
        if (BenchmarkBlock(_historyPort) is { } bench) HistoryList.Children.Add(bench);
        // à direita: as partidas, uma por linha (o nome e a versão, quando, quanto tempo, o FPS e como terminou)
        foreach (var s in mine.OrderByDescending(s => s.When).Take(80))
        {
            var (result, kind) = s.Result switch { "caiu" => (T("o jogo caiu"), "r"), "nao_abriu" => (T("não abriu"), "y"), _ => (T("fechou normal"), "ok") };
            var (bg, fg) = kind switch { "ok" => ("#243DDC97", "#7CF0BE"), "y" => ("#24FFD166", "#FFD166"), _ => ("#2BFF2A6D", "#FF8AB0") };
            var name = (byPort ? HistoryName(s.Port) + " " : "") + s.Version;
            var parts = new List<string> { When(s.When) };
            if (s.Result != "nao_abriu") parts.Add(Duration(s.Minutes));
            if (s.Avg is { } avg) parts.Add(F("{0} FPS", Math.Round(avg)));
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            grid.Children.Add(new StackPanel
            {
                Spacing = 1, VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = name.Trim(), FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = string.Join(" · ", parts), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextTrimming = TextTrimming.CharacterEllipsis },
                },
            });
            var pill = new Border
            {
                Background = new SolidColorBrush(Color.Parse(bg)), CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock { Text = result, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(fg)) },
            };
            if (s.Low is { } low) ToolTip.SetTip(grid, F("{0} FPS (mín. {1})", Math.Round(s.Avg ?? 0), Math.Round(low)));
            Grid.SetColumn(pill, 1);
            grid.Children.Add(pill);
            HistoryList.Children.Add(new Border { Child = grid, Padding = new Thickness(0, 10), BorderBrush = new SolidColorBrush(Color.Parse("#10FFFFFF")), BorderThickness = new Thickness(0, 0, 0, 1) });
        }

        var total = SessionStats.By(mine, _ => "").First();
        HistoryNote.Text = F("{0} partidas · {1} de jogo · guarda as últimas {2}", total.Count.ToString("N0", Tr.Culture), Duration(total.Minutes), KeepSessions);
    }

    private static TextBlock HistoryHeading(string text) => new()
    {
        Text = text, FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2, Foreground = new SolidColorBrush(Color.Parse("#FF7AA2")), Margin = new Thickness(0, 4, 0, 0),
    };

    private static Grid HistoryTableRow(string name, string count, string time, string avg, string low, string failed, bool header = false, bool best = false, bool bad = false)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,80,110,90,80,90"), Margin = new Thickness(0, 5) };
        void Cell(int col, string text, string color, bool right, FontWeight weight)
        {
            var t = new TextBlock
            {
                Text = text, FontSize = header ? 9 : 11.5, LetterSpacing = header ? 1.2 : 0, Foreground = new SolidColorBrush(Color.Parse(header ? "#80FFFFFF" : color)),
                FontWeight = header ? FontWeight.Bold : weight, TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(t, col);
            grid.Children.Add(t);
        }
        Cell(0, name, "#FFFFFF", false, FontWeight.SemiBold);
        Cell(1, count, "#CCFFFFFF", true, FontWeight.Normal);
        Cell(2, time, "#CCFFFFFF", true, FontWeight.Normal);
        Cell(3, best ? "▲ " + avg : avg, best ? "#3DDC97" : "#FFFFFF", true, FontWeight.Bold);
        Cell(4, low, "#CCFFFFFF", true, FontWeight.Normal);
        Cell(5, failed, bad ? "#FFD166" : "#CCFFFFFF", true, bad ? FontWeight.SemiBold : FontWeight.Normal);
        return grid;
    }

    /// <summary>Para as prévias: a página com partidas de exemplo em três ports.</summary>
    internal void DemoHistory(bool onePort)
    {
        var now = DateTime.Now;
        _settings.Sessions =
        [
            new() { Port = Larp.Key, Version = "v1.3.0", When = now.AddDays(-6), Minutes = 95, Avg = 54, Low = 38, Result = "ok" },
            new() { Port = "nvidia", Version = "v2026.11.29.01", When = now.AddDays(-5), Minutes = 42, Avg = 31, Low = 19, Result = "caiu" },
            new() { Port = "nvidia", Version = "v2026.11.29.01", When = now.AddDays(-5).AddHours(1), Minutes = 0, Result = "nao_abriu" },
            new() { Port = Darner.Key, Version = "v0.9.2", When = now.AddDays(-4), Minutes = 120, Avg = 44, Low = 30, Result = "ok" },
            new() { Port = Larp.Key, Version = "v1.3.0", When = now.AddDays(-3), Minutes = 61, Avg = 57, Low = 40, Result = "ok" },
            new() { Port = Larp.Key, Version = "v1.3.1", When = now.AddDays(-1), Minutes = 134, Avg = 61, Low = 44, Result = "ok" },
            new() { Port = Darner.Key, Version = "v0.9.3", When = now.AddHours(-20), Minutes = 18, Avg = 41, Low = 22, Result = "caiu" },
            new() { Port = Larp.Key, Version = "v1.3.1", When = now.AddHours(-2), Minutes = 87, Avg = 60, Low = 43, Result = "ok" },
        ];
        _settings.Benchmarks =
        [
            new() { Port = Larp.Key, Version = "v1.3.0", When = now.AddDays(-3), Preset = "Equilíbrio", Avg = 57.4, Median = 58, Worst = 41, Samples = 45 },
            new() { Port = Larp.Key, Version = "v1.3.1", When = now.AddHours(-3), Preset = "Equilíbrio", Avg = 61.2, Median = 62, Worst = 47, Samples = 45 },
        ];
        _historyPort = onePort ? Larp.Key : "";
        _historyRank = PlayersRank.Parse("""
            {"dias":7,"jogadores":1873,"top":[],
             "eu":{"horas":8.6,"posicao_geral":12,"posicao":5,"port_nome":"larp","apelido":"Rafa","mostrar":true,"oculto":false}}
            """);
        ShowHistory();
    }

    /// <summary>Os números grandes do histórico (maquete): tempo jogado, a melhor média de FPS, as quedas da semana e o port mais jogado.</summary>
    private void RenderHistoryStats(List<SessionLog> all)
    {
        HistoryStats.Children.Clear();
        HistoryStats.IsVisible = all.Count > 0;
        if (all.Count == 0) return;
        var minutes = all.Sum(x => x.Minutes);
        var best = all.Where(x => x.Avg is not null).GroupBy(x => x.Port).Select(g => (g.Key, Avg: g.Average(x => x.Avg!.Value))).OrderByDescending(x => x.Avg).FirstOrDefault();
        var crashes = all.Count(x => x.Result == "caiu" && x.When >= DateTime.Now.AddDays(-7));
        var top = all.GroupBy(x => x.Port).OrderByDescending(g => g.Sum(x => x.Minutes)).First().Key;
        (string Big, string Small)[] tiles =
        [
            (minutes < 60 ? F("{0} MIN", Math.Round(minutes)) : F("{0} H {1:00}", (int)(minutes / 60), Math.Round(minutes % 60)), F("jogadas em {0} partidas", all.Count)),
            (best.Key is null ? "—" : F("{0} FPS", Math.Round(best.Avg)), best.Key is null ? T("sem FPS medido ainda") : F("melhor média · {0}", HistoryName(best.Key))),
            (crashes.ToString(), T("quedas nos últimos 7 dias")),
            (HistoryName(top).ToUpperInvariant(), T("port mais jogado")),
        ];
        for (var i = 0; i < tiles.Length; i++)
        {
            var t = new Border
            {
                Classes = { "pagecard" }, Padding = new Thickness(14, 10), Margin = new Thickness(i == 0 ? 0 : 5, 0, i == tiles.Length - 1 ? 0 : 5, 0),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = tiles[i].Big, FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 30, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = tiles[i].Small, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            Grid.SetColumn(t, i);
            HistoryStats.Children.Add(t);
        }
    }
}
