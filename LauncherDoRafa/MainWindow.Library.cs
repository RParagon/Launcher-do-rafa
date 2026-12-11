using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace LauncherDoRafa;

/// <summary>
/// A BIBLIOTECA (a primeira tela): "continuar jogando" com o port escolhido por último (o botão espelha o principal da
/// tela do port: JOGAR, ATUALIZAR, ESCOLHER PASTA...) e uma fileira com a capa de cada port, que rola para o lado
/// (o último usado primeiro). Clicar num card abre a tela do port. E a barra lateral que recolhe (só os ícones), lembrada nas preferências.
/// </summary>
public partial class MainWindow
{
    private string _libFilter = "all";
    private string _libSearch = "";
    private readonly Dictionary<string, Border> _libCovers = [];

    private void InitLibrary()
    {
        NavHomeBtn.Click += (_, _) => ShowLibrary();
        ContinueOpenBtn.Click += (_, _) => ShowPortView();
        ContinuePlayBtn.Click += async (_, _) =>
        {
            ShowPortView(); // o que acontecer (baixar, atualizar, abrir) aparece na tela do port
            if (_primaryAction is not null && PrimaryBtn.IsEnabled) await _primaryAction();
        };
        SidebarToggleBtn.Click += (_, _) => { _settings.SidebarCollapsed = !_settings.SidebarCollapsed; _settings.Save(); AnimateSidebar(); };
        LibraryScroll.SizeChanged += (_, _) => SizeLibraryCovers();
        LibraryScroll.ScrollChanged += (_, _) => UpdateLibraryFades();
        LibrarySearch.Watermark = T("Buscar port ou autor");
        LibrarySearch.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBox.TextProperty) return;
            _libSearch = (LibrarySearch.Text ?? "").Trim();
            if (LibraryShown) { BuildLibrary(); LibraryScroll.Offset = new Vector(0, 0); }
        };
        BuildLibraryFilters();
        ApplySidebar();
        // o status e a barra da tela do port, espelhados no "continuar jogando" (atualizações, downloads, preparo)
        StatusText.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) MirrorStatus(); };
        StatusDot.PropertyChanged += (_, e) => { if (e.Property == Shape.FillProperty) MirrorStatus(); };
        Progress.PropertyChanged += (_, e) =>
        {
            if (e.Property == ProgressBar.ValueProperty || e.Property == IsVisibleProperty || e.Property == ProgressBar.IsIndeterminateProperty) MirrorStatus();
        };
        MirrorStatus();
    }

    private bool LibraryShown => LibraryView.IsVisible;

    private void ShowLibrary()
    {
        if (SettingsOverlay.IsVisible) CloseSettings();
        ClosePages();
        BuildLibrary();
        RefreshContinue();
        LibraryView.IsVisible = true;
        PortScroll.IsVisible = false;
        LibraryScroll.Offset = new Vector(0, 0); // começa pelo último usado
        NavHomeBtn.Classes.Set("selected", true);
        ApplySidebarVendor(); // um port aberto sem instalar sai da lista ao voltar para a biblioteca
    }

    private void ShowPortView()
    {
        LibraryView.IsVisible = false;
        PortScroll.IsVisible = true;
        NavHomeBtn.Classes.Set("selected", false);
        ApplySidebarVendor();
    }

    // ------------------------------------------------------------------ barra lateral recolhida

    private const double SidebarWide = 196, SidebarNarrow = 64;
    /// <summary>A duração da transição da barra (a prévia deixa mais lenta para conferir os quadros do meio).</summary>
    public static double SidebarAnimSeconds { get; set; } = 0.22;
    private int _sidebarAnim;

    /// <summary>
    /// Recolhe ou abre a barra com uma transição suave (~0,22 s, desacelerando no fim). Recolhendo, os textos somem já
    /// no começo (não ficam espremidos); abrindo, aparecem no fim, com um fade rápido. As páginas e a grade acompanham.
    /// </summary>
    private void AnimateSidebar()
    {
        var collapsing = _settings.SidebarCollapsed;
        var from = ShellGrid.ColumnDefinitions[0].Width.Value;
        var to = collapsing ? SidebarNarrow : SidebarWide;
        var run = ++_sidebarAnim;
        if (collapsing) ApplySidebar(width: from); // ícones já no modo recolhido, a largura anima abaixo
        var start = DateTime.Now;
        var Duration = SidebarAnimSeconds;
        void Frame(TimeSpan _)
        {
            if (run != _sidebarAnim) return; // outro clique no meio: vale o último
            var t = Math.Clamp((DateTime.Now - start).TotalSeconds / Duration, 0, 1);
            var k = 1 - Math.Pow(1 - t, 3); // ease out cubic
            SetSidebarWidth(from + (to - from) * k);
            if (t < 1) { RequestAnimationFrame(Frame); return; }
            if (!collapsing)
            {
                ApplySidebar(); // agora os textos voltam
                LeftColumn.Opacity = 0;
                var fadeStart = DateTime.Now;
                void Fade(TimeSpan _)
                {
                    if (run != _sidebarAnim) { LeftColumn.Opacity = 1; return; }
                    var f = Math.Clamp((DateTime.Now - fadeStart).TotalSeconds / 0.14, 0, 1);
                    LeftColumn.Opacity = 0.35 + 0.65 * f;
                    if (f < 1) RequestAnimationFrame(Fade);
                }
                RequestAnimationFrame(Fade);
            }
        }
        RequestAnimationFrame(Frame);
    }

    private void SetSidebarWidth(double w)
    {
        ShellGrid.ColumnDefinitions[0].Width = new GridLength(w);
        PlacePages(w);
    }

    private void ApplySidebar(double? width = null)
    {
        var collapsed = _settings.SidebarCollapsed;
        Sidebar.Classes.Set("collapsed", collapsed);
        LeftColumn.Opacity = 1;
        SetSidebarWidth(width ?? (collapsed ? SidebarNarrow : SidebarWide));
        LeftColumn.Margin = collapsed ? new Thickness(10, 10, 10, 10) : new Thickness(12, 10, 12, 10);
        SidebarToggleIcon.Data = Geometry.Parse(collapsed ? "M0,0 L6,5 L0,10 M6,0 L12,5 L6,10" : "M6,0 L0,5 L6,10 M12,0 L6,5 L12,10");
        ToolTip.SetTip(SidebarToggleBtn, collapsed ? T("Abrir o menu") : T("Recolher o menu"));
        foreach (var b in new[] { NavHomeBtn, NavSavesBtn, NavExtraModsBtn, NavFoldersBtn, NavRankingBtn, NavHistoryBtn, NavSettingsBtn, NavCoopBtn, NavReportsBtn, NavMuralBtn })
            b.HorizontalContentAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        ModsBtn.HorizontalContentAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        // a seta: recolhida, no meio da coluna (alinhada com os ícones); aberta, no canto direito ao lado da versão
        Grid.SetColumn(SidebarToggleBtn, collapsed ? 0 : 1);
        Grid.SetColumnSpan(SidebarToggleBtn, collapsed ? 2 : 1);
        SidebarToggleBtn.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Right;
    }

    // ------------------------------------------------------------------ continuar jogando

    /// <summary>A arte padrão do "continuar jogando" (Assets/banner.jpg), para voltar a ela depois do Donnie.</summary>
    private Avalonia.Media.IImage? _continueDefault;

    /// <summary>O port escolhido por último, com o botão principal dele (o mesmo texto e o mesmo estado).</summary>
    private void RefreshContinue()
    {
        var info = InfoOf(PortKey);
        var mandy = PortKey == "mandy";
        ContinueTitle.Text = HeroTitle.Text + (HeroSub.IsVisible ? " " + HeroSub.Text : "");
        // o Donnie com o banner dele de fundo (o nome já está na arte: sem o título e a logo por cima)
        var donnieArt = IsDonnieAny ? DonnieBanner() : null; // NVIDIA e AMD: a mesma marca
        _continueDefault ??= ContinueArt.Source;
        ContinueArt.Source = donnieArt ?? _continueDefault;
        ContinueLogo.Source = mandy ? MandyLogo() : null;
        ContinueLogo.IsVisible = ContinueLogo.Source is not null;
        ContinueTitle.IsVisible = donnieArt is null;
        ContinueMeta.Text = info.Name + "  ·  " + F("por {0}", info.Owner) + (Installed?.Tag is { Length: > 0 } tag ? "  ·  " + tag : "  ·  " + T("ainda não instalado"));
        ContinueText.Text = PrimaryText.Text;
        // texto longo ("ESCOLHER PASTA", "TENTAR NOVAMENTE"): letra e espaçamento menores, como no botão do port
        var longText = (ContinueText.Text ?? "").Length > 10;
        ContinueText.FontSize = longText ? 13 : 16;
        ContinueText.LetterSpacing = longText ? 1.5 : 3;
        ContinueIcon.Data = PrimaryIcon.Data;
        ContinueIcon.IsVisible = PrimaryIcon.IsVisible;
        ContinuePlayBtn.IsEnabled = PrimaryBtn.IsEnabled;
        if (_portHealth.TryGetValue(PortKey, out var h))
        {
            var (color, label) = HealthLook(h.Rate, h.Sessions);
            ContinueHealth.Text = label;
            ContinueHealthDot.Fill = new SolidColorBrush(Color.Parse(color));
            ContinueHealthBox.Background = new SolidColorBrush(Color.Parse(color)) { Opacity = 0.16 };
            ContinueHealthBox.IsVisible = true;
        }
        else ContinueHealthBox.IsVisible = false;
    }

    private void MirrorStatus()
    {
        ContinueStatusText.Text = StatusText.Text;
        ToolTip.SetTip(ContinueStatusText, StatusText.Text);
        ContinueStatusDot.Fill = StatusDot.Fill;
        ContinueStatusBox.IsVisible = !string.IsNullOrWhiteSpace(StatusText.Text);
        ContinueProgress.IsVisible = Progress.IsVisible;
        ContinueProgress.IsIndeterminate = Progress.IsIndeterminate;
        ContinueProgress.Value = Progress.Value;
    }

    // ------------------------------------------------------------------ a grade

    private void BuildLibraryFilters()
    {
        LibraryFilters.Children.Clear();
        var filters = new List<(string, string)> { ("all", T("Todos")), ("nvidia", "NVIDIA"), ("amd", "AMD"), ("installed", T("Instalados")) };
        LibraryFilters.IsVisible = AllPorts.Length > 1; // no Linux só tem o xmem: filtro não ajuda
        if (AllPorts.Any(OnlyBackup)) filters.Add(("backup", T("Só backup"))); // os que perderam o repositório oficial
        else if (_libFilter == "backup") _libFilter = "all";
        foreach (var (key, label) in filters)
        {
            var b = new Button { Classes = { "libfilter" }, Content = new TextBlock { Text = label } };
            b.Classes.Set("selected", key == _libFilter);
            b.Click += (_, _) => { _libFilter = key; BuildLibraryFilters(); BuildLibrary(); };
            LibraryFilters.Children.Add(b);
        }
    }

    /// <summary>De que placa é o port: "nvidia", "amd" ou "both".</summary>
    private static string VendorOf(string port) => port switch { "amd" or "vamd" or Donnie.AmdKey or "revictory" or "xmem" or Whiplash.AmdKey or Belobug.Key or Bogdy.Key or Larp.AmdKey or Larp.IceKey or Larp.AlphaAmdKey => "amd", "coolfox" or "mandy" or "scarlett" or Leila.Key or OldWolf.Key or MiniVi.Key => "both", _ => "nvidia" };

    /// <summary>O port que a biblioteca destaca para a placa da pessoa: o da marca dela que menos cai (com dados suficientes).</summary>
    private string? RecommendedPort()
    {
        // placa sem mesh shaders (RX 580, GTX 10): o Old Wolf é o único feito para ela
        if (NoMeshShaders) return OldWolf.Key;
        var mine = SuggestedGpu();
        if (mine is null) return null;
        return AllPorts.Where(p => VendorOf(p) == mine || VendorOf(p) == "both")
            .Select(p => (p, h: _portHealth.TryGetValue(p, out var h) ? h : default))
            .Where(x => x.h.Sessions >= 50)
            .OrderBy(x => x.h.Rate).Select(x => x.p).FirstOrDefault();
    }

    /// <summary>
    /// A ordem da fileira: o port escolhido agora, depois os usados (escolhidos ou jogados) do mais recente para o mais
    /// antigo, e o resto do mais estável para o menos.
    /// </summary>
    private IEnumerable<string> LibraryOrder()
    {
        var ranked = RankedPorts();
        return ranked
            .Select((p, i) => (p, i, used: p == PortKey ? DateTime.MaxValue : _settings.PortUsedAt.TryGetValue(p, out var t) ? t : DateTime.MinValue))
            .OrderByDescending(x => x.used).ThenBy(x => x.i).Select(x => x.p);
    }

    private void BuildLibrary()
    {
        LibraryRow.Children.Clear();
        _libCovers.Clear();
        var mine = SuggestedGpu();
        var recommended = RecommendedPort();
        // em Todos, NVIDIA e AMD: PRINCIPAIS primeiro, depois o cartão ARQUIVADOS com os que a pessoa arquivou (aberto
        // ou recolhido junto com a lista lateral; o port aberto agora fica na frente). Em Instalados e Só backup, todos.
        var sections = _libFilter is "all" or "nvidia" or "amd";
        var rest = new List<(string Port, bool Installed)>();
        foreach (var port in LibraryOrder())
        {
            var installed = HasFolder && _settings.InstalledFor(_settings.GamePath, port) is not null;
            var vendor = VendorOf(port);
            if (_libFilter == "installed" && !installed) continue;
            if (_libFilter is "nvidia" or "amd" && vendor != _libFilter && vendor != "both") continue;
            if (_libFilter == "backup" && !OnlyBackup(port)) continue;
            if (_libSearch.Length > 0)
            {
                // a busca olha o nome e o autor, e acha também os arquivados
                var found = InfoOf(port);
                if (!found.Name.Contains(_libSearch, StringComparison.OrdinalIgnoreCase) && !found.Owner.Contains(_libSearch, StringComparison.OrdinalIgnoreCase)) continue;
                LibraryRow.Children.Add(BuildLibraryCard(port, installed, mine, recommended == port));
                continue;
            }
            if (sections && IsArchived(port) && port != PortKey)
            {
                rest.Add((port, installed));
                continue;
            }
            LibraryRow.Children.Add(BuildLibraryCard(port, installed, mine, recommended == port));
        }
        if (rest.Count > 0)
        {
            LibraryRow.Children.Add(BuildMorePortsTile(rest.Count));
            if (_settings.SidebarMoreOpen)
                foreach (var (port, installed) in rest)
                    LibraryRow.Children.Add(BuildLibraryCard(port, installed, mine, recommended == port));
        }
        LibraryEmpty.IsVisible = LibraryRow.Children.Count == 0;
        LibraryEmpty.Text = _libSearch.Length > 0 ? F("Nenhum port com \"{0}\". Confira o nome ou troque o filtro.", _libSearch) : T("Nenhum port neste filtro.");
        SizeLibraryCovers();
    }

    /// <summary>O cartão ARQUIVADOS da biblioteca: abre ou fecha os ports arquivados na fileira.</summary>
    private Button BuildMorePortsTile(int count)
    {
        var open = _settings.SidebarMoreOpen;
        var text = new StackPanel
        {
            Spacing = 6, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(10, 0),
            Children =
            {
                new TextBlock { Text = open ? "◂" : "▸", FontSize = 26, FontWeight = FontWeight.Black, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Color.Parse("#FFA45C")) },
                new TextBlock
                {
                    Text = T("ANTIGOS"), FontSize = 12, FontWeight = FontWeight.Black, TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#FF6FA6")),
                },
                new TextBlock
                {
                    Text = open ? T("Recolher") : F("Ver mais {0}", count), FontSize = 11, TextAlignment = TextAlignment.Center,
                    Foreground = new SolidColorBrush(Color.Parse("#B3FFFFFF")),
                },
            },
        };
        var tile = new Button
        {
            Width = 132, Margin = new Thickness(0, 0, 14, 14), Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Content = new Border
            {
                CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), BorderBrush = new SolidColorBrush(Color.Parse("#4DFF6FA6")),
                Background = new SolidColorBrush(Color.Parse("#B307020F")), Child = text,
            },
        };
        ToolTip.SetTip(tile, T("Os ports que você arquivou (botão direito > Arquivar). Clique para mostrar ou esconder."));
        tile.Click += (_, _) => ToggleMorePorts();
        return tile;
    }

    private Button BuildLibraryCard(string port, bool installed, string? mine, bool recommended)
    {
        var info = InfoOf(port);
        var testing = info.Tags.Contains(T("EM TESTE"));
        var cover = new Border
        {
            Classes = { "libcover" }, CornerRadius = new CornerRadius(14), ClipToBounds = true, BorderThickness = new Thickness(2), Height = 220,
            BoxShadow = BoxShadows.Parse("0 10 26 0 #8C000000"),
        };
        var layers = new Grid();
        var img = new Image { Source = port is Donnie.Key or Donnie.AmdKey or Larp.AlphaKey or Larp.AlphaAmdKey ? DonnieCover() ?? Cover() : Cover(), Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapInterpolationMode(img, BitmapInterpolationMode.HighQuality);
        layers.Children.Add(img);
        layers.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse(info.Color)) { Opacity = 0.22 } }); // a cor do port, de leve
        layers.Children.Add(new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#F507020F"), 0), new GradientStop(Color.Parse("#9907020F"), 0.24), new GradientStop(Color.Parse("#0007020F"), 0.5) },
            },
        });
        var bottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 8, 9), Spacing = 2 };
        if (port == "mandy" && MandyLogo() is { } logo)
            bottom.Children.Add(new Image { Source = logo, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform });
        bottom.Children.Add(new TextBlock
        {
            Text = info.Name, FontSize = info.Name.Length > 12 ? 14 : 17, FontWeight = FontWeight.Black, FontStyle = FontStyle.Italic,
            TextWrapping = TextWrapping.Wrap, LineHeight = info.Name.Length > 12 ? 15 : 18,
            Foreground = new LinearGradientBrush // a paleta do jogo, como o título do banner
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#FF6FA6"), 0), new GradientStop(Color.Parse("#FFA45C"), 0.55), new GradientStop(Color.Parse("#FFD45C"), 1) },
            },
            Effect = new DropShadowEffect { BlurRadius = 6, OffsetX = 0, OffsetY = 2, Color = Colors.Black, Opacity = 0.9 },
        });
        layers.Children.Add(bottom);
        // placa sem mesh shaders (GTX 10, RX 5000, RX 580...): nenhum port roda nela; avisa no cartão, antes de tentar
        // (menos o Old Wolf, feito justamente para essas placas: ele emula os mesh shaders)
        var noMesh = port != OldWolf.Key && _settings.MeshShaderChecks.TryGetValue(GpuInfo.Current, out var mesh) && !mesh;
        var backup = OnlyBackup(port);
        var newName = NewNameOf(port);
        // SÓ BACKUP e o nome novo na paleta do jogo (o laranja do título), como os avisos da página do port
        var badge = noMesh ? (T("SUA PLACA NÃO RODA"), "#FF8A8A") : backup ? (T("SÓ BACKUP"), "#FFA45C")
            : recommended ? (T("PARA SUA PLACA"), "#7EF0BD") : newName is not null ? (F("AGORA: {0}", newName.ToUpperInvariant()), "#FFA45C")
            : testing ? (T("EM TESTE"), "#FFD166") : ((string, string)?)null;
        if (badge is { } bd)
            layers.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#CC07020F")), CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 3),
                Margin = new Thickness(8, 8, 24, 8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                BorderBrush = new SolidColorBrush(Color.Parse(bd.Item2)) { Opacity = 0.45 }, BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = bd.Item1, FontSize = 9, FontWeight = FontWeight.Black, LetterSpacing = 0.4, Foreground = new SolidColorBrush(Color.Parse(bd.Item2)), TextTrimming = TextTrimming.CharacterEllipsis },
            });
        var hasHealth = _portHealth.TryGetValue(port, out var h);
        if (hasHealth && h.Sessions >= 20)
            layers.Children.Add(new Ellipse
            {
                Width = 10, Height = 10, Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Fill = new SolidColorBrush(Color.Parse(HealthLook(h.Rate, h.Sessions).Color)), Stroke = new SolidColorBrush(Color.Parse("#99000000")), StrokeThickness = 2,
            });
        cover.Child = layers;
        _libCovers[port] = cover;

        // embaixo: o estado para a pessoa e a saúde
        var vendor = VendorOf(port);
        var wrongCard = mine is not null && vendor != "both" && vendor != mine;
        var unstable = hasHealth && h.Sessions >= 20 && h.Rate >= 0.25;
        var (status, color) = unstable ? (T("Instável agora"), "#FF9AA5")
            : wrongCard ? (vendor == "amd" ? T("Para placas AMD") : T("Para placas NVIDIA"), "#FFD166")
            : installed ? (T("Pronto para jogar"), "#7EF0BD")
            : (T("Instalar"), "#B7AFC6");
        // a mesma saúde da bolinha (verde, amarelo ou vermelho) e o mesmo texto da lista de ports e da página do port
        var (healthColor, healthLabel) = hasHealth && h.Sessions >= 20 ? HealthLook(h.Rate, h.Sessions) : ("#99B0A8C0", T("Poucos dados ainda"));
        var small = healthLabel;
        var lines = new StackPanel { Spacing = 0 };
        lines.Children.Add(new TextBlock { Text = status, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(color)), TextTrimming = TextTrimming.CharacterEllipsis });
        // a saúde na linha de baixo, na largura toda do cartão (ao lado do ⋯ ela cortava: "Estável · 94% sem c…")
        var healthLine = new TextBlock { Text = small, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse(healthColor)) { Opacity = 0.85 }, TextTrimming = TextTrimming.CharacterEllipsis };
        var meta = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto"), Margin = new Thickness(4, 8, 0, 0) };
        meta.Children.Add(lines);
        Grid.SetRow(healthLine, 1);
        Grid.SetColumnSpan(healthLine, 2);
        meta.Children.Add(healthLine);
        var more = BuildCardMenuButton(port); // o ⋯: atualizar sozinho, versão, pasta, desinstalar
        Grid.SetColumn(more, 1);
        meta.Children.Add(more);

        var card = new Button { Classes = { "libcard" }, Margin = new Thickness(0, 0, 14, 14) };
        card.Classes.Set("selected", port == PortKey);
        card.Content = new StackPanel { Children = { cover, meta } };
        ToolTip.SetTip(card, backup ? info.About + "\n\n" + OnlyBackupTip(port) : info.About);
        card.Click += async (_, e) =>
        {
            if (e.Source != card) return; // o clique veio do ⋯ (ou de algo dentro do card): continua na biblioteca
            ShowPortView(); await SwitchVendorAsync(port);
        };
        return card;
    }

    /// <summary>
    /// A grade: quantas colunas cabem na largura (5 na janela padrão; mais numa janela larga), com as capas no formato
    /// da arte do jogo (669 x 739, quase quadrada). Era uma fileira só, que mostrava 5 dos 29 ports e não tinha busca.
    /// </summary>
    private void SizeLibraryCovers()
    {
        const double gap = 14, bar = 10;
        var room = LibraryScroll.Bounds.Width > 0 ? LibraryScroll.Bounds.Width - bar : 738;
        var cols = Math.Max(3, (int)Math.Floor(room / (132 + gap))); // cada cartão leva a margem dele à direita
        var width = Math.Floor(room / cols) - gap;
        var height = Math.Round(width * 739 / 669);
        foreach (var c in _libCovers.Values)
        {
            c.Height = height;
            if (c.Parent?.Parent is Button card) card.Width = width;
        }
        // o cartão ANTIGOS, do tamanho de uma capa
        foreach (var tile in LibraryRow.Children.OfType<Button>().Where(b => !b.Classes.Contains("libcard")))
        {
            tile.Width = width;
            tile.Height = height;
        }
        Avalonia.Threading.Dispatcher.UIThread.Post(UpdateLibraryFades, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>A sombra embaixo: aparece enquanto tem port escondido para baixo.</summary>
    private void UpdateLibraryFades()
    {
        var max = LibraryScroll.Extent.Height - LibraryScroll.Viewport.Height;
        LibraryFadeBottom.Opacity = max > 1 ? Math.Clamp((max - LibraryScroll.Offset.Y) / 40, 0, 1) : 0;
    }

    /// <summary>Para as prévias: o clique na seta (a transição de verdade).</summary>
    public void DemoToggleSidebar() { _settings.SidebarCollapsed = !_settings.SidebarCollapsed; AnimateSidebar(); }

    /// <summary>Para as prévias: a biblioteca (com a barra lateral recolhida ou não).</summary>
    internal void DemoLibrary(bool collapsed)
    {
        _settings.SidebarCollapsed = collapsed;
        ApplySidebar();
        ShowLibrary();
    }
}
