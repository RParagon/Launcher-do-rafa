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
        HistoryClearBtn.Content = T("APAGAR O HISTÓRICO");
        RenderHistory();
    }

    private void ClearHistory()
    {
        if (_settings.Sessions.Count == 0) return;
        if (!_historyClearArmed)
        {
            _historyClearArmed = true;
            HistoryClearBtn.Content = T("CLIQUE DE NOVO PARA APAGAR");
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
                var b = new Button { Classes = { "libfilter" }, Content = key.Length == 0 ? T("TODOS") : HistoryName(key), Margin = new Thickness(0, 0, 6, 6) };
                b.Classes.Set("selected", key == _historyPort);
                b.Click += (_, _) => { _historyPort = key; RenderHistory(); };
                HistoryFilters.Children.Add(b);
            }

        HistoryList.Children.Clear();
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

        HistoryList.Children.Add(HistoryHeading(byPort ? T("PORTS LADO A LADO") : F("VERSÕES DO {0}", HistoryName(_historyPort).ToUpperInvariant())));
        var table = new StackPanel { Spacing = 0 };
        table.Children.Add(HistoryTableRow(byPort ? T("PORT") : T("VERSÃO"), T("PARTIDAS"), T("TEMPO"), T("FPS MÉDIO"), T("MÍNIMO"), T("CAIU"), header: true));
        var best = groups.Where(g => g.Avg is not null && g.Minutes >= 10).Select(g => g.Avg!.Value).DefaultIfEmpty(0).Max();
        foreach (var g in groups)
        {
            var failed = g.Crashed + g.NotOpened;
            table.Children.Add(HistoryTableRow(
                byPort ? HistoryName(g.Key) : g.Key, g.Count.ToString("N0", Tr.Culture), Duration(g.Minutes),
                g.Avg is { } a ? Math.Round(a).ToString("N0", Tr.Culture) : "—", g.Low is { } l ? Math.Round(l).ToString("N0", Tr.Culture) : "—",
                failed == 0 ? "0" : F("{0} ({1}%)", failed, Math.Round(100 * g.FailRate)),
                best: groups.Count > 1 && g.Avg is { } av && g.Minutes >= 10 && av >= best - 0.5, bad: g.Count >= 3 && g.FailRate >= 0.3));
        }
        HistoryList.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#D90D0619")), BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 6), Child = table,
        });

        HistoryList.Children.Add(HistoryHeading(T("PARTIDAS")));
        var rows = new StackPanel { Spacing = 0 };
        foreach (var s in mine.OrderByDescending(s => s.When).Take(80))
        {
            var ok = s.Result == "ok";
            var result = s.Result switch { "caiu" => T("o jogo caiu"), "nao_abriu" => T("não abriu"), _ => T("fechou normal") };
            var name = (byPort ? HistoryName(s.Port) + "  " : "") + s.Version;
            var fps = s.Avg is { } avg ? (s.Low is { } low ? F("{0} FPS (mín. {1})", Math.Round(avg), Math.Round(low)) : F("{0} FPS", Math.Round(avg))) : "";
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("118,*,86,150,110"), Margin = new Thickness(0, 5) };
            void Cell(int col, string text, string color, FontWeight weight = FontWeight.Normal)
            {
                var t = new TextBlock { Text = text, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse(color)), FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(t, col);
                grid.Children.Add(t);
            }
            Cell(0, When(s.When), "#B3FFFFFF");
            Cell(1, name.Trim(), "#FFFFFF", FontWeight.SemiBold);
            Cell(2, s.Result == "nao_abriu" ? "" : Duration(s.Minutes), "#CCFFFFFF");
            Cell(3, fps, "#CCFFFFFF");
            Cell(4, result, ok ? "#993DDC97" : "#FFD166", ok ? FontWeight.Normal : FontWeight.SemiBold);
            rows.Children.Add(grid);
        }
        HistoryList.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#D90D0619")), BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 6), Child = rows,
        });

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
        _historyPort = onePort ? Larp.Key : "";
        ShowHistory();
    }
}
