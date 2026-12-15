using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// A página RANKING: os ports na ordem da nota do PortWatch (PortWatch.cs), com o FPS nas placas da marca do PC, quanto
/// funciona, quanto cai e a memória que pede. "PARA O MEU PC" tira os que não têm relato na marca da placa ou pedem mais
/// memória do que o PC tem. Os que o launcher tem abrem com um clique; os outros levam para a página deles no PortWatch,
/// e neles a pessoa vota "QUERO NO LAUNCHER" (PortVotes.cs): cada PC em até 5, e o painel mostra os mais pedidos.
/// Só carrega quando a pessoa abre a página.
/// </summary>
public partial class MainWindow
{
    private string _rankFilter = "meu";
    private int _rankLoad;
    private PortWatch.Ranking? _ranking;
    private bool _rankStale;
    private PortVoteBoard? _votes;
    private readonly HashSet<string> _voting = [];
    private string _voteError = "";

    private void InitRanking()
    {
        RankingSiteBtn.Click += (_, _) => OpenUrl(PortWatch.SiteUrl);
        NavRankingBtn.Click += (_, _) => OpenPage(RankingOverlay, OpenRanking);
        RankingCloseBtn.Click += (_, _) => RankingOverlay.IsVisible = false;
        RankingRefreshBtn.Click += (_, _) => _ = _rankMode == "jogadores" ? LoadPlayersAsync(force: true) : LoadRankingAsync(force: true);
    }

    private void OpenRanking()
    {
        _voteError = "";
        RankingOverlay.IsVisible = true;
        BuildRankingFilters();
        if (_rankMode == "jogadores") { RenderRanking(); _ = LoadPlayersAsync(force: false); return; }
        if (_ranking is not null) RenderRanking();
        _ = LoadRankingAsync(force: false);
    }

    /// <summary>A marca da placa do PC ("nvidia", "amd" ou null), a memória de vídeo e a RAM, para o filtro.</summary>
    private static (string? Vendor, double? VramGb, double? RamGb) RankingPc() =>
        (SuggestedGpu(), GpuInfo.VideoMemory > 0 ? GpuInfo.VideoMemory / (double)(1UL << 30) : null, PcCheck.RamGb() is { } r ? r : null);

    private void BuildRankingFilters()
    {
        RankingFilters.Children.Clear();
        AddRankModeButtons();
        if (_rankMode == "jogadores") { AddPlayersFilters(); return; }
        foreach (var (key, label) in new[] { ("meu", T("Para o meu PC")), ("launcher", T("No launcher")), ("todos", T("Todos")) })
        {
            var b = new Button { Classes = { "libfilter" }, Content = label, Margin = new Thickness(0, 0, 6, 0), FontSize = 11.5, Padding = new Thickness(13, 5) };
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
            var votes = PreviewMode ? Task.FromResult<PortVoteBoard?>(null) : PortVotes.LoadAsync(_cfg, _settings.InstallId, _cts.Token);
            var (data, stale) = await PortWatch.LoadAsync(GitHub.Http, force, _cts.Token);
            if ((await votes) is { } v) _votes = v;
            if (load != _rankLoad) return;
            if (data is not null) { _ranking = data; _rankStale = stale; }
            if (_rankMode == "ports") RenderRanking(failed: data is null);
        }
        catch (OperationCanceledException) { }
        finally { if (load == _rankLoad) RankingRefreshBtn.IsEnabled = true; }
    }

    /// <summary>Para as prévias: a página com um community.json de exemplo e a placa dada.</summary>
    internal void DemoRanking(string json, string filter = "meu", PortVoteBoard? votes = null)
    {
        _ranking = PortWatch.Parse(json);
        _votes = votes;
        _rankFilter = filter;
        _demoRankPc = ("nvidia", 12, 32);
        RankingOverlay.IsVisible = true;
        BuildRankingFilters();
        RenderRanking();
    }

    private (string? Vendor, double? VramGb, double? RamGb)? _demoRankPc;

    private void RenderRanking(bool failed = false)
    {
        RankingSiteBtn.IsVisible = _rankMode != "jogadores";
        if (_rankMode == "jogadores") { RenderPlayersRank(); return; }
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
        // maquete: os três primeiros num pódio de arte (o #1 no meio, maior e com a borda verde); o resto em linhas
        if (shown.Count >= 3)
        {
            var podium = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,1.15*,12,*"), Margin = new Thickness(0, 0, 0, 4) };
            int[] cols = [2, 0, 4];
            for (var i = 0; i < 3; i++)
            {
                var (pb, pn, pport, _) = shown[i];
                var card = PodiumCard(pb, pn, pport, vendor, i == 0);
                Grid.SetColumn(card, cols[i]);
                podium.Children.Add(card);
            }
            RankingList.Children.Add(podium);
            foreach (var (b, n, port, why) in shown.Skip(3)) RankingList.Children.Add(RankingRow(b, n, port, why, vendor));
        }
        else
            foreach (var (b, n, port, why) in shown) RankingList.Children.Add(RankingRow(b, n, port, why, vendor));

        // a placa e a data dos dados ficam na linha dos filtros; a fonte, no rodapé
        var pc = vendor is null ? T("Não deu para ler a sua placa: nada é cortado pela marca")
            : F("Sua placa: {0}{1}", vendor == "amd" ? "AMD" : "NVIDIA", vram is { } v ? F(", {0} GB", Math.Round(v)) : "");
        if (rank.Updated is { } up) pc += " · " + F("dados de {0}", up.ToLocalTime().ToString("g", Tr.Culture));
        RankingPcText.Text = pc;
        var note = F("Nota dos relatos do PortWatch Lab · {0} testers · {1} relatos", rank.Testers.ToString("N0", Tr.Culture), rank.Reports.ToString("N0", Tr.Culture));
        ToolTip.SetTip(RankingNote, T("O launcher só lê a lista pública do site."));
        if (_rankStale || failed) note = T("Sem internet: mostrando a última lista guardada.") + " " + note;
        if (_votes is { } vb)
            note += " · " + (vb.Mine.Count > 0 ? F("Você votou em {0} de {1} ports para o launcher", vb.Mine.Count, vb.Max) : F("Vote em até {0} ports que você quer no launcher", vb.Max));
        if (_voteError.Length > 0) note = "⚠ " + _voteError;
        RankingNote.Text = note;
        RankingNote.Foreground = _rankStale || failed || _voteError.Length > 0 ? Yellow : new SolidColorBrush(Color.Parse("#B8B2C6"));
    }

    /// <summary>Um degrau do pódio: a arte inteira, "#1 · NOTA", a nota grande e o nome em Bebas, e os números embaixo.</summary>
    private Control PodiumCard(PortWatch.Build b, int place, string? port, string? vendor, bool first)
    {
        var bebas = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue");
        var g = new Grid();
        g.Children.Add(new Image { Source = (port is not null ? PortThumbFor(port) : null) ?? ArtThumbAt(PortArtCount + place * 3), Stretch = Stretch.UniformToFill });
        g.Children.Add(new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#F50B0912"), 0), new GradientStop(Color.Parse("#990B0912"), 0.5), new GradientStop(Color.Parse("#000B0912"), 0.85) },
            },
        });
        var parts = new List<string>();
        if (b.FpsFor(vendor) is { } fps) parts.Add(F("{0} FPS", fps.ToString("0.#", Tr.Culture)));
        if (b.Works is { } w) parts.Add(F("{0}% funciona", Math.Round(100 * w)));
        if (first) parts.Add(F("{0} testers", b.Testers.ToString("N0", Tr.Culture)));
        g.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, 10),
            Children =
            {
                new TextBlock { Text = F("#{0} · NOTA", place), FontSize = 9.5, FontWeight = FontWeight.ExtraBold, LetterSpacing = 0.8, Foreground = new SolidColorBrush(Color.Parse("#FF6A95")) },
                new TextBlock { Text = (b.Score ?? 0).ToString("0.0", Tr.Culture), FontFamily = bebas, FontSize = first ? 58 : 44, Foreground = Brushes.White, Margin = new Thickness(0, -2, 0, -10) },
                new TextBlock { Text = (port is not null ? InfoOf(port).Name : b.Name).ToUpper(Tr.Culture), FontFamily = bebas, FontSize = first ? 26 : 22, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, -3) },
                new TextBlock { Text = string.Join(" · ", parts), FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#D7D0E3")), TextTrimming = TextTrimming.CharacterEllipsis },
            },
        });
        var btn = new Button
        {
            Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Height = first ? 186 : 146,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Content = new Border
            {
                CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = g, BorderThickness = new Thickness(first ? 2 : 1),
                BorderBrush = new SolidColorBrush(Color.Parse(first ? "#3DDC97" : "#17FFFFFF")), BoxShadow = first ? BoxShadows.Parse("0 0 24 0 #403DDC97") : default,
            },
        };
        btn.Classes.Add("plain");
        ToolTip.SetTip(btn, port is not null ? T("ABRIR NO LAUNCHER") : T("VER NO PORTWATCH"));
        btn.Click += async (_, _) => { if (port is not null) await OpenPortFromPageAsync(port); else OpenUrl(b.Url); };
        // o voto no canto da arte: o clique nele para nele (não abre o PortWatch do card)
        if (port is null && VoteButton(b, compact: true) is { } vote)
        {
            vote.HorizontalAlignment = HorizontalAlignment.Right;
            vote.VerticalAlignment = VerticalAlignment.Top;
            vote.Margin = new Thickness(0, 8, 8, 0);
            vote.Click += (_, e) => e.Handled = true;
            g.Children.Add(vote);
        }
        return btn;
    }

    /// <summary>
    /// O "QUERO NO LAUNCHER" de um port que o launcher não tem: o coração cheio quando este PC já votou, e quantos PCs
    /// pediram. null = o servidor não respondeu os votos (sem internet ou ainda sem a função): o botão não aparece.
    /// </summary>
    private Button? VoteButton(PortWatch.Build b, bool compact)
    {
        if (_votes is not { } vb) return null;
        var mine = vb.Mine.Contains(b.Id);
        var n = vb.Votes.GetValueOrDefault(b.Id);
        var label = compact ? (mine ? "♥ " : "♡ ") + n.ToString("N0", Tr.Culture)
            : (mine ? "♥ " + T("VOTADO") : "♡ " + T("QUERO NO LAUNCHER")) + (n > 0 ? " · " + n.ToString("N0", Tr.Culture) : "");
        var btn = new Button
        {
            Classes = { "ghost" }, Content = label, Height = compact ? 26 : 30, Padding = new Thickness(compact ? 10 : 12, 0), FontSize = compact ? 11 : 10.5,
            FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            Foreground = new SolidColorBrush(Color.Parse(mine ? "#FF6A95" : "#E6FFFFFF")), IsEnabled = !_voting.Contains(b.Id),
            Background = compact ? new SolidColorBrush(Color.Parse("#CC0B0912")) : null,
        };
        if (!compact) btn.MinWidth = 150;
        ToolTip.SetTip(btn, mine ? T("Você votou para este port entrar no launcher. Clique para tirar o voto.")
            : F("Vote para este port entrar no launcher. Cada PC vota em até {0} ports; os mais pedidos vão para a lista do Rafa.", vb.Max)
              + (n > 0 ? " " + F("{0} PCs já pediram.", n.ToString("N0", Tr.Culture)) : ""));
        btn.Click += async (_, _) => await ToggleVoteAsync(b.Id, !mine);
        return btn;
    }

    private async Task ToggleVoteAsync(string id, bool want)
    {
        if (_votes is not { } vb || !_voting.Add(id)) return;
        _voteError = "";
        RenderRanking();
        try
        {
            if (PreviewMode)
            {
                if (want) vb.Mine.Add(id); else vb.Mine.Remove(id);
                vb.Votes[id] = Math.Max(0, vb.Votes.GetValueOrDefault(id) + (want ? 1 : -1));
                return;
            }
            var (ok, votes, mine, error) = await PortVotes.VoteAsync(_cfg, _settings.InstallId, id, want, _cts.Token);
            if (!ok) { _voteError = error; return; }
            vb.Votes[id] = votes;
            if (mine is not null) { vb.Mine.Clear(); vb.Mine.UnionWith(mine); }
        }
        finally
        {
            _voting.Remove(id);
            if (_rankMode == "ports") RenderRanking();
        }
    }

    private Control RankingRow(PortWatch.Build b, int place, string? port, string why, string? vendor)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto") };
        // redesign (maquete): a posição e a arte do port (Luigi Brescacin) antes do nome
        var art = new Image { Source = (port is not null ? PortThumbFor(port) : null) ?? ArtThumbAt(PortArtCount + place * 3), Stretch = Stretch.UniformToFill };
        grid.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = "#" + place, Width = 26, FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 22, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.Parse(place <= 3 ? "#FFD166" : "#80FFFFFF")),
                },
                new Border { Width = 76, Height = 44, CornerRadius = new CornerRadius(9), ClipToBounds = true, Child = art },
            },
        });

        var info = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = port is not null ? InfoOf(port).Name : b.Name, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        if (port is not null && !string.Equals(InfoOf(port).Name, b.Name, StringComparison.OrdinalIgnoreCase))
            head.Children.Add(new TextBlock { Text = b.Name, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF")), VerticalAlignment = VerticalAlignment.Center });
        if (port is not null) head.Children.Add(VersionPill(T("NO LAUNCHER"), "#3DDC97"));
        if (b.Retired) head.Children.Add(VersionPill(T("PARADO"), "#B8B2C6"));
        info.Children.Add(head);

        var parts = new List<string>();
        if (b.FpsFor(vendor) is { } fps)
            parts.Add(vendor is not null && b.ReportsFor(vendor) > 0
                ? F("{0} FPS nas {1}", fps.ToString("0.#", Tr.Culture), vendor == "amd" ? "AMD" : "NVIDIA")
                : F("{0} FPS", fps.ToString("0.#", Tr.Culture)));
        if (b.Works is { } w) parts.Add(F("funciona em {0}%", Math.Round(100 * w)));
        if (b.CrashesPerHour is { } c) parts.Add(c < 0.05 ? T("quase não cai") : F("{0} quedas/h", c.ToString("0.#", Tr.Culture)));
        if (b.VramGb is { } vr) parts.Add(F("{0} GB", Math.Round(vr)));
        parts.Add(F("{0} testers", b.Testers.ToString("N0", Tr.Culture)));
        info.Children.Add(new TextBlock { Text = string.Join(" · ", parts), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#D5CFE2")), TextWrapping = TextWrapping.Wrap });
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
            Text = s.ToString("0.0", Tr.Culture), FontSize = 22, FontWeight = FontWeight.Black, HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = new SolidColorBrush(Color.Parse(s >= 80 ? "#3DDC97" : s >= 60 ? "#FFD166" : "#FF9AA5")),
        });
        score.Children.Add(new TextBlock { Text = T("NOTA"), FontSize = 8.5, FontWeight = FontWeight.Bold, LetterSpacing = 1.5, HorizontalAlignment = HorizontalAlignment.Right, Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF")) });
        Grid.SetColumn(score, 2);
        grid.Children.Add(score);

        var btn = new Button { Classes = { "ghost" }, Height = 30, Padding = new Thickness(12, 0), FontSize = 10.5, MinWidth = 150, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (port is not null)
        {
            btn.Content = port == PortKey ? T("ABRIR") : T("ABRIR NO LAUNCHER");
            btn.Click += async (_, _) => await OpenPortFromPageAsync(port);
        }
        else
        {
            btn.Content = T("VER NO PORTWATCH");
            btn.Click += (_, _) => OpenUrl(b.Url);
        }
        if (port is null && VoteButton(b, compact: false) is { } vote)
        {
            vote.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(vote, 3);
            grid.Children.Add(vote);
        }
        Grid.SetColumn(btn, 4);
        grid.Children.Add(btn);

        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#0AFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10), Child = grid,
            Opacity = why.Length > 0 ? 0.72 : 1,
        };
    }


    /// <summary>Sai da página e abre a tela do port (o mesmo caminho do card da biblioteca).</summary>
    private async Task OpenPortFromPageAsync(string port)
    {
        if (UpdateBusy && port != PortKey) { WarnWhileBusy(T("Espere terminar o que está rodando para trocar.")); return; }
        ClosePages();
        ShowPortView();
        if (port != PortKey) await SwitchVendorAsync(port);
    }
}
