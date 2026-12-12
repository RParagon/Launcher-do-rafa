using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Net.Http.Json;
using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>
/// A aba PROBLEMAS COMUNS da página Reports: os problemas mais comuns de cada port (o /problemas do servidor: juntos, anônimos, 7 dias). Só
/// lê quando a pessoa abre a tela, com o launcher na frente: nada roda enquanto o jogo está aberto.
/// </summary>
public partial class MainWindow
{
    private string _reportsPort = "nvidia";
    private int _reportsLoad;

    /// <summary>A aba PROBLEMAS COMUNS (carrega quando a pessoa abre a aba).</summary>
    private void OpenCommonProblems()
    {
        _reportsPort = PortKey;
        BuildReportsPorts();
        _ = LoadReportsAsync();
    }

    private bool _reportsWired;

    /// <summary>A lista de ports da maquete: a arte pequena e o nome, o escolhido aceso; a busca filtra pelo nome.</summary>
    private void BuildReportsPorts()
    {
        if (!_reportsWired)
        {
            _reportsWired = true;
            ReportsPortSearch.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) BuildReportsPorts(); };
            ReportsNewBtn.Click += (_, _) => ShowReportsTab("new");
            ReportsMineLink.Click += (_, _) => ShowReportsTab("mine");
        }
        ReportsPorts.Children.Clear();
        var q = (ReportsPortSearch.Text ?? "").Trim();
        foreach (var port in AllPorts)
        {
            var info = InfoOf(port);
            if (q.Length > 0 && !info.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)) continue;
            var on = port == _reportsPort;
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children =
                {
                    new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = new Image { Source = PortThumbFor(port, 160) ?? Cover(), Stretch = Stretch.UniformToFill } },
                    new TextBlock { Text = info.Name, FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                },
            };
            var b = new Button
            {
                Classes = { "plain" }, Padding = new Thickness(6, 5), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(8), Content = row, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Background = new SolidColorBrush(Color.Parse(on ? "#1FFFFFFF" : "#00FFFFFF")),
            };
            if (on) b.Classes.Add("on");
            b.Click += (_, _) => { _reportsPort = port; BuildReportsPorts(); _ = LoadReportsAsync(); };
            ReportsPorts.Children.Add(b);
        }
    }

    private static TextBlock Line(string text, double size, string color, FontWeight weight = FontWeight.Normal) => new()
    {
        Text = text, FontSize = size, Foreground = new SolidColorBrush(Color.Parse(color)), FontWeight = weight, TextWrapping = TextWrapping.Wrap,
    };

    private static string Tops(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var list) && list.GetArrayLength() > 0
            ? string.Join(" · ", list.EnumerateArray().Select(x => $"{x.GetProperty("name").GetString()} ({x.GetProperty("count").GetInt32()})"))
            : "?";

    private async Task LoadReportsAsync()
    {
        var load = ++_reportsLoad;
        var port = _reportsPort;
        ReportsTitle.Text = InfoOf(port).Name.ToUpper(Tr.Culture);
        ReportsPill.IsVisible = false;
        ReportsList.Children.Clear();
        ReportsNote.Text = T("Carregando…");
        if (!Online.Enabled(_cfg)) { ReportsNote.Text = T("Sem o servidor do launcher: não dá para ver os relatórios."); return; }
        try
        {
            using var doc = await GitHub.Http.GetFromJsonAsync<JsonDocument>($"{_cfg.OnlineUrl.TrimEnd('/')}/problemas?port={port}&days=7", _cts.Token);
            if (load != _reportsLoad || doc is null) return;
            RenderReports(doc.RootElement);
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (load == _reportsLoad) ReportsNote.Text = T("Não deu para carregar os relatórios agora.");
        }
    }

    /// <summary>Para as prévias: a tela com um /problemas de exemplo.</summary>
    internal void DemoReports(string json)
    {
        _reportsPort = "nvidia";
        ReportsOverlay.IsVisible = true;
        ShowReportsTab("common");
        BuildReportsPorts();
        ReportsTitle.Text = InfoOf("nvidia").Name.ToUpper(Tr.Culture);
        ReportsList.Children.Clear();
        using var doc = JsonDocument.Parse(json);
        RenderReports(doc.RootElement);
    }

    private void RenderReports(JsonElement root)
    {
        {
            var totals = root.GetProperty("totals");
            int sessions = totals.TryGetProperty("sessions", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
            int failed = totals.TryGetProperty("failed", out var f) && f.ValueKind == JsonValueKind.Number ? f.GetInt32() : 0;
            int pcs = totals.TryGetProperty("pcs", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
            ReportsNote.Text = F("{0} partidas em {1} PCs nos últimos 7 dias · {2}% caíram ou não abriram.",
                sessions.ToString("N0", Tr.Culture), pcs.ToString("N0", Tr.Culture), sessions > 0 ? Math.Round(100.0 * failed / sessions) : 0);
            var issues = root.GetProperty("issues");
            // a pílula ao lado do nome (maquete): tudo certo, ou quantos problemas
            var n = issues.GetArrayLength();
            ReportsPill.IsVisible = true;
            ReportsPill.Background = new SolidColorBrush(Color.Parse(n == 0 ? "#243DDC97" : "#2BFF2A6D"));
            ReportsPillText.Foreground = new SolidColorBrush(Color.Parse(n == 0 ? "#7CF0BE" : "#FF8AB0"));
            ReportsPillText.Text = n == 0 ? T("nenhum problema em 7 dias") : F("{0} problemas em 7 dias", n);
            if (n == 0)
            {
                ReportsList.Children.Add(Line(T("Nenhum problema relatado nesse port nos últimos 7 dias."), 12, "#A79FB7"));
                return;
            }
            foreach (var i in issues.EnumerateArray())
            {
                // maquete: o problema em negrito, embaixo a linha do log e as placas; à direita "81 vezes · 81 PCs"
                var known = i.TryGetProperty("known", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() is { Length: > 0 };
                var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                var texts = new StackPanel { Spacing = 2 };
                texts.Children.Add(new TextBlock { Text = T(i.GetProperty("kind").GetString() ?? "") + (known ? "  ·  " + T("conhecido, com solução") : ""), FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
                var sub = new List<string>();
                if (i.GetProperty("line").GetString() is { Length: > 0 } line) sub.Add(line);
                sub.Add(Tops(i, "gpus"));
                texts.Children.Add(new TextBlock { Text = string.Join(" · ", sub), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextTrimming = TextTrimming.CharacterEllipsis });
                ToolTip.SetTip(texts, T("Placas") + ": " + Tops(i, "gpus") + "\n" + T("Drivers") + ": " + Tops(i, "drivers") + "\n" + T("Versões") + ": " + Tops(i, "versions"));
                head.Children.Add(texts);
                var pill = new Border
                {
                    Background = new SolidColorBrush(Color.Parse(known ? "#243DDC97" : "#24FFD166")), CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 0, 0, 0),
                    Child = new TextBlock { Text = F("{0} vezes · {1} PCs", i.GetProperty("count").GetInt32(), i.GetProperty("pcs").GetInt32()), FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(known ? "#7CF0BE" : "#FFD166")) },
                };
                Grid.SetColumn(pill, 1);
                head.Children.Add(pill);
                ReportsList.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#B80E0A14")), BorderBrush = new SolidColorBrush(Color.Parse("#17FFFFFF")),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10), Child = head,
                });
            }
        }
    }
}
