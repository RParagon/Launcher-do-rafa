using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// A página RANKING: os ports na ordem da nota do PortWatch (PortWatch.cs), com o FPS nas placas da marca do PC, quanto
/// funciona, quanto cai e a memória que pede. "PARA O MEU PC" tira os que não têm relato na marca da placa ou pedem mais
/// memória do que o PC tem. Os que o launcher tem abrem com um clique; os outros levam para a página deles no PortWatch.
/// Só carrega quando a pessoa abre a página.
/// </summary>
public partial class MainWindow
{
    private string _rankFilter = "meu";
    private int _rankLoad;
    private PortWatch.Ranking? _ranking;
    private bool _rankStale;

    private void InitRanking()
    {
        NavRankingBtn.Click += (_, _) => OpenPage(RankingOverlay, OpenRanking);
        RankingCloseBtn.Click += (_, _) => RankingOverlay.IsVisible = false;
        RankingSiteBtn.Click += (_, _) => OpenUrl(PortWatch.SiteUrl);
        RankingRefreshBtn.Click += (_, _) => _ = LoadRankingAsync(force: true);
    }

    private void OpenRanking()
    {
        RankingOverlay.IsVisible = true;
        BuildRankingFilters();
        if (_ranking is not null) RenderRanking();
        _ = LoadRankingAsync(force: false);
    }

    /// <summary>A marca da placa do PC ("nvidia", "amd" ou null), a memória de vídeo e a RAM, para o filtro.</summary>
    private static (string? Vendor, double? VramGb, double? RamGb) RankingPc() =>
        (SuggestedGpu(), GpuInfo.VideoMemory > 0 ? GpuInfo.VideoMemory / (double)(1UL << 30) : null, PcCheck.RamGb() is { } r ? r : null);

    private void BuildRankingFilters()
    {
        RankingFilters.Children.Clear();
        foreach (var (key, label) in new[] { ("meu", T("PARA O MEU PC")), ("launcher", T("NO LAUNCHER")), ("todos", T("TODOS")) })
        {
            var b = new Button { Classes = { "libfilter" }, Content = label, Margin = new Thickness(0, 0, 6, 0) };
            b.Classes.Set("selected", key == _rankFilter);
            b.Click += (_, _) => { _rankFilter = key; BuildRankingFilters(); RenderRanking(); };
            RankingFilters.Children.Add(b);
        }
    }

    private async Task LoadRankingAsync(bool force)
    {
        var load = ++_rankLoad;
        if (_ranking is null) { RankingList.Children.Clear(); RankingList.Children.Add(Line(T("Carregando…"), 12, "#B3FFFFFF")); }
        RankingNote.Text = T("Carregando…");
        RankingRefreshBtn.IsEnabled = false;
        try
        {
            var (data, stale) = await PortWatch.LoadAsync(GitHub.Http, force, _cts.Token);
            if (load != _rankLoad) return;
            if (data is not null) { _ranking = data; _rankStale = stale; }
            RenderRanking(failed: data is null);
        }
        catch (OperationCanceledException) { }
        finally { if (load == _rankLoad) RankingRefreshBtn.IsEnabled = true; }
    }

    /// <summary>Para as prévias: a página com um community.json de exemplo e a placa dada.</summary>
    internal void DemoRanking(string json, string filter = "meu")
    {
        _ranking = PortWatch.Parse(json);
        _rankFilter = filter;
        _demoRankPc = ("nvidia", 12, 32);
        RankingOverlay.IsVisible = true;
        BuildRankingFilters();
        RenderRanking();
    }

    private (string? Vendor, double? VramGb, double? RamGb)? _demoRankPc;

    private void RenderRanking(bool failed = false)
    {
        RankingList.Children.Clear();
        if (_ranking is not { } rank)
        {
            RankingList.Children.Add(Line(T("Não deu para carregar o ranking agora. Confira a internet e clique em RECARREGAR."), 12, "#FFD166", FontWeight.SemiBold));
            RankingNote.Text = "";
            return;
        }
        var (vendor, vram, ram) = _demoRankPc ?? RankingPc();
        var shown = new List<(PortWatch.Build Build, int Place, string? Port, string Why)>();
        var place = 0;
        foreach (var b in rank.Builds)
        {
            if (b.Score is null) continue; // sem relato que dê nota: não entra no ranking
            place++;
            var port = PortWatch.LauncherPort(b.Id, vendor) is { } k && AllPorts.Contains(k) ? k : null;
            var why = PortWatch.WhyNot(b, vendor, vram, ram);
            var keep = _rankFilter switch
            {
                "meu" => why.Length == 0 && (!b.Retired || port is not null),
                "launcher" => port is not null,
                _ => true,
            };
            if (keep) shown.Add((b, place, port, why));
        }
        if (shown.Count == 0)
            RankingList.Children.Add(Line(T("Nenhum port do ranking bate com este filtro. Veja em TODOS."), 12, "#B3FFFFFF"));
        foreach (var (b, n, port, why) in shown) RankingList.Children.Add(RankingRow(b, n, port, why, vendor));

        var pc = vendor is null ? T("não deu para ler a sua placa: nada é cortado pela marca")
            : F("sua placa: {0}{1}", vendor == "amd" ? "AMD" : "NVIDIA", vram is { } v ? F(", {0} GB de vídeo", Math.Round(v)) : "");
        var note = F("{0} testers e {1} relatos no PortWatch · {2}", rank.Testers.ToString("N0", Tr.Culture), rank.Reports.ToString("N0", Tr.Culture), pc);
        if (rank.Updated is { } up) note += " · " + F("dados de {0}", up.ToLocalTime().ToString("g", Tr.Culture));
        if (_rankStale || failed) note = T("Sem internet: mostrando a última lista guardada.") + " " + note;
        RankingNote.Text = note;
        RankingNote.Foreground = _rankStale || failed ? Yellow : new SolidColorBrush(Color.Parse("#80FFFFFF"));
    }

    private Control RankingRow(PortWatch.Build b, int place, string? port, string why, string? vendor)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("34,*,Auto,Auto") };
        grid.Children.Add(new TextBlock
        {
            Text = "#" + place, FontSize = 13, FontWeight = FontWeight.Black, VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.Parse(place <= 3 ? "#FFD166" : "#80FFFFFF")),
        });

        var info = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = port is not null ? InfoOf(port).Name : b.Name, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        if (port is not null && !string.Equals(InfoOf(port).Name, b.Name, StringComparison.OrdinalIgnoreCase))
            head.Children.Add(new TextBlock { Text = b.Name, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF")), VerticalAlignment = VerticalAlignment.Center });
        if (port is not null) head.Children.Add(RankingTag(T("NO LAUNCHER"), "#3DDC97"));
        if (b.Retired) head.Children.Add(RankingTag(T("PARADO"), "#99B0A8C0"));
        info.Children.Add(head);

        var parts = new List<string>();
        if (b.FpsFor(vendor) is { } fps)
            parts.Add(vendor is not null && b.ReportsFor(vendor) > 0
                ? F("{0} FPS nas {1}", fps.ToString("0.#", Tr.Culture), vendor == "amd" ? "AMD" : "NVIDIA")
                : F("{0} FPS", fps.ToString("0.#", Tr.Culture)));
        if (b.Works is { } w) parts.Add(F("funciona em {0}%", Math.Round(100 * w)));
        if (b.CrashesPerHour is { } c) parts.Add(c < 0.05 ? T("quase não cai") : F("{0} quedas por hora", c.ToString("0.#", Tr.Culture)));
        if (b.VramGb is { } vr) parts.Add(F("{0} GB de vídeo", Math.Round(vr)));
        parts.Add(F("{0} testers", b.Testers.ToString("N0", Tr.Culture)));
        info.Children.Add(new TextBlock { Text = string.Join("  ·  ", parts), FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#B3FFFFFF")), TextWrapping = TextWrapping.Wrap });
        var whyText = why switch
        {
            "marca" => vendor == "amd" ? T("Sem nenhum relato em placa AMD.") : T("Sem nenhum relato em placa NVIDIA."),
            "vram" => T("Pede mais memória de vídeo do que a sua placa tem."),
            "ram" => T("Pede mais RAM do que o seu PC tem."),
            "nao-joga" => T("Ainda não chega a ser jogável, pelos relatos."),
            _ => "",
        };
        if (whyText.Length > 0) info.Children.Add(new TextBlock { Text = "⚠ " + whyText, FontSize = 10.5, Foreground = Yellow, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var score = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 14, 0) };
        var s = b.Score ?? 0;
        score.Children.Add(new TextBlock
        {
            Text = s.ToString("0.0", Tr.Culture), FontSize = 18, FontWeight = FontWeight.Black, HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = new SolidColorBrush(Color.Parse(s >= 80 ? "#3DDC97" : s >= 60 ? "#FFD166" : "#FF9AA5")),
        });
        score.Children.Add(new TextBlock { Text = T("NOTA"), FontSize = 8.5, FontWeight = FontWeight.Bold, LetterSpacing = 1.5, HorizontalAlignment = HorizontalAlignment.Right, Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF")) });
        Grid.SetColumn(score, 2);
        grid.Children.Add(score);

        var btn = new Button { Classes = { "ghost" }, Padding = new Thickness(12, 6), FontSize = 10.5, MinWidth = 128, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (port is not null)
        {
            btn.Content = port == PortKey ? T("ABRIR") : T("ABRIR NO LAUNCHER");
            btn.FontWeight = FontWeight.Bold;
            btn.Background = new SolidColorBrush(Color.Parse("#55FF2A6D"));
            btn.Click += async (_, _) => await OpenPortFromPageAsync(port);
        }
        else
        {
            btn.Content = T("VER NO PORTWATCH");
            btn.Click += (_, _) => OpenUrl(b.Url);
        }
        Grid.SetColumn(btn, 3);
        grid.Children.Add(btn);

        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#D90D0619")), BorderBrush = new SolidColorBrush(Color.Parse(port is not null ? "#403DDC97" : "#26FFFFFF")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10), Child = grid,
            Opacity = why.Length > 0 ? 0.72 : 1,
        };
    }

    private static Border RankingTag(string text, string color) => new()
    {
        Background = new SolidColorBrush(Color.Parse("#14FFFFFF")), CornerRadius = new CornerRadius(7), Padding = new Thickness(6, 1), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 8.5, FontWeight = FontWeight.Black, LetterSpacing = 1, Foreground = new SolidColorBrush(Color.Parse(color)) },
    };

    /// <summary>Sai da página e abre a tela do port (o mesmo caminho do card da biblioteca).</summary>
    private async Task OpenPortFromPageAsync(string port)
    {
        if (UpdateBusy && port != PortKey) { WarnWhileBusy(T("Espere terminar o que está rodando para trocar.")); return; }
        ClosePages();
        ShowPortView();
        if (port != PortKey) await SwitchVendorAsync(port);
    }
}
