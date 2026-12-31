using Avalonia;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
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
    private readonly List<Border> _libCovers = [];

    private void InitLibrary()
    {
        NavHomeBtn.Click += (_, _) => ShowLibrary();
        ContinueOpenBtn.Click += (_, _) => ShowPortView();
        ContinuePlayBtn.Click += async (_, _) =>
        {
            ShowPortView(); // o que acontecer (baixar, atualizar, abrir) aparece na tela do port
            if (_primaryAction is not null && PrimaryBtn.IsEnabled) await _primaryAction();
        };
        // redesign: na biblioteca a arte do fundo fica desfocada, como nas telas de lista do Ignition
        LibraryView.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) SyncPageBackdrop(); };
        // as abas do port (redesign): aparecem só na página do port e abrem as telas de sempre
        SyncPortTabs();
        foreach (var c in new Control[] { PortScroll, SettingsOverlay, BindingsOverlay, LibraryView })
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) SyncPageBackdrop(); };
        void Tab(Button tab, Func<Button?> target) => tab.Click += (_, _) =>
        {
            if (target() is { IsEnabled: true } b) b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        };
        // o cartão do Donnie é mais alto (a placa de vídeo): a faixa do Juvitando vai para a esquerda dele
        PortTabPlay.Click += (_, _) => { CloseAllPanels(); if (_videosMode) SetVideosMode(false); PortScroll.Offset = default; };
        Tab(PortTabConfig, () => SettingsHintBtn);
        Tab(PortTabMods, () => NavExtraModsBtn);
        Tab(PortTabSaves, () => NavSavesBtn);
        Tab(PortTabKeys, () => ControlsKeysBtn);
        PortTabVideos.Click += (_, _) => ScrollToVideos(); // direto: o VideosBtn some no modo terminal e com outra tela aberta
        SidebarToggleBtn.Click += (_, _) => { _settings.SidebarOpen = !_settings.SidebarOpen; _settings.Save(); AnimateSidebar(); };
        LibraryScroll.SizeChanged += (_, _) => SizeLibraryCovers();
        // a roda do mouse anda uma fileira inteira por vez: nunca para com um cartão cortado embaixo
        LibraryScroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (ShelfWheel(e)) { e.Handled = true; return; } // Shift + roda em cima de uma fileira: anda nela
            if (_libRowH < 20 || e.Delta.Y == 0) return;
            var max = Math.Max(0, LibraryScroll.Extent.Height - LibraryScroll.Viewport.Height);
            var row = Math.Round(LibraryScroll.Offset.Y / _libRowH) - Math.Sign(e.Delta.Y);
            var to = Math.Clamp(row * _libRowH, 0, max);
            LibraryScroll.Offset = new Vector(0, to);
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        LibraryScroll.GetObservable(ScrollViewer.ViewportProperty).Subscribe(new Avalonia.Reactive.AnonymousObserver<Size>(_ => SizeLibraryCovers()));
        LibraryScroll.ScrollChanged += (_, _) =>
        {
            UpdateLibraryFades();
            // rolou a grade por outro jeito (teclado, barra, controle): o banner encolhe. Crescer, só com a roda para cima
            // no topo (InitBannerWheel): crescer aqui fazia o banner voltar sozinho quando a grade mudava de tamanho
            if (LibraryScroll.Offset.Y > 1) SetContinueBig(false);
        };
        InitBannerWheel();
        BestPortBtn.Click += async (_, _) => { if (_bestPort is { } best) { ShowPortView(); await SwitchVendorAsync(best); } };
        ContinueCard.Transitions = [new Avalonia.Animation.DoubleTransition { Property = HeightProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];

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
        InitRedesign();
        InitTopBarFit();
    }

    private bool LibraryShown => LibraryView.IsVisible;

    private void ShowLibrary()
    {
        CloseAllPanels();
        BuildLibrary();
        ScheduleTrim();
        RefreshContinue();
        LibraryView.IsVisible = true;
        PortScroll.IsVisible = false;
        LibraryScroll.Offset = new Vector(0, 0); // começa pelo último usado
        SetContinueBig(true);
        NavHomeBtn.Classes.Set("selected", true);
        NavPortBtn.Classes.Set("selected", false);
        ApplySidebarVendor(); // um port aberto sem instalar sai da lista ao voltar para a biblioteca
    }

    private void ShowPortView()
    {
        LibraryView.IsVisible = false;
        PortScroll.IsVisible = true;
        NavHomeBtn.Classes.Set("selected", false);
        NavPortBtn.Classes.Set("selected", !Pages.Any(p => p.Page.IsVisible));
        ApplySidebarVendor();
    }

    // ------------------------------------------------------------------ barra lateral recolhida

    private const double SidebarWide = 196, SidebarNarrow = 58;
    /// <summary>A duração da transição da barra (a prévia deixa mais lenta para conferir os quadros do meio).</summary>
    public static double SidebarAnimSeconds { get; set; } = 0.3;
    private int _sidebarAnim;

    /// <summary>
    /// Recolhe ou abre a barra com uma transição suave (~0,3 s, acelerando e desacelerando). Os textos não pulam:
    /// recolhendo, eles somem num fade no primeiro terço e só então a barra troca para os ícones; abrindo, a barra já
    /// troca no começo com os textos invisíveis, e eles aparecem num fade na segunda metade, com a largura quase pronta.
    /// </summary>
    private void AnimateSidebar()
    {
        var collapsing = !_settings.SidebarOpen;
        var from = ShellGrid.ColumnDefinitions[0].Width.Value;
        var to = collapsing ? SidebarNarrow : SidebarWide;
        var run = ++_sidebarAnim;
        var labels = Sidebar.GetLogicalDescendants().OfType<Control>().Where(c => c.Classes.Contains("navlabel")).ToList();
        var startOpacity = labels.FirstOrDefault(c => c.IsEffectivelyVisible)?.Opacity ?? 1;
        void Labels(double o) { foreach (var c in labels) c.Opacity = o; }
        var switched = false;
        if (!collapsing)
        {
            Labels(0);
            ApplySidebar(width: from); // já no modo aberto, com os textos invisíveis (cortados com "..." enquanto estreita)
            switched = true;
        }
        var start = DateTime.Now;
        var duration = SidebarAnimSeconds;
        void Frame(TimeSpan _)
        {
            if (run != _sidebarAnim) return; // outro clique no meio: vale o último
            var t = Math.Clamp((DateTime.Now - start).TotalSeconds / duration, 0, 1);
            var k = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2; // ease in-out cubic
            var w = from + (to - from) * k;
            if (collapsing)
            {
                Labels(startOpacity * (1 - Math.Clamp(t / 0.35, 0, 1)));
                if (!switched && t >= 0.35) { switched = true; ApplySidebar(width: w); }
            }
            else Labels(Math.Clamp((t - 0.45) / 0.55, 0, 1));
            SetSidebarWidth(w);
            if (t < 1) { RequestAnimationFrame(Frame); return; }
            if (!switched) ApplySidebar(width: w);
            Labels(1); // recolhida, quem esconde os textos é o estilo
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
        var collapsed = !_settings.SidebarOpen; // redesign: começa na barra fina de ícones; a seta embaixo abre com os nomes
        SidebarToggleBtn.IsVisible = true;
        Sidebar.Classes.Set("collapsed", collapsed);
        LeftColumn.Opacity = 1;
        SetSidebarWidth(width ?? (collapsed ? SidebarNarrow : SidebarWide));
        LeftColumn.Margin = collapsed ? new Thickness(9, 12, 9, 12) : new Thickness(12, 10, 12, 10);
        // recolhida, a coluna tem a largura da barra fina e fica à esquerda: na transição os ícones não pulam para o meio
        // da barra ainda larga, eles deslizam junto com a borda
        LeftColumn.Width = collapsed ? SidebarNarrow - 19 : double.NaN;
        LeftColumn.HorizontalAlignment = collapsed ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        // recolhida, a coluna tem 40: sem a margem da barra de rolagem, os quadrados de 40 (o "+" e os ports) cabem inteiros
        SidebarList.Margin = collapsed ? new Thickness(0) : new Thickness(0, 0, 6, 0);
        SidebarToggleIcon.Data = Geometry.Parse(collapsed ? "M0,0 L6,5 L0,10 M6,0 L12,5 L6,10" : "M6,0 L0,5 L6,10 M12,0 L6,5 L12,10");
        ToolTip.SetTip(SidebarToggleBtn, collapsed ? T("Abrir o menu") : T("Recolher o menu"));
        foreach (var b in new[] { NavPortBtn, NavHomeBtn, NavSavesBtn, NavExtraModsBtn, NavFoldersBtn, NavRankingBtn, NavHistoryBtn, NavIaBtn, NavSettingsBtn, NavCoopBtn, NavReportsBtn, NavMuralBtn, NavServersBtn })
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
        var donnieArt = IsDonnieAny ? DonnieBanner() : null; // o banner do Donnie já traz o nome: sem o título por cima
        _continueDefault ??= ContinueArt.Source;
        ContinueArt.Source = donnieArt ?? PortArtFor(PortKey) ?? _continueDefault;
        ContinueLogo.Source = mandy ? MandyLogo() : null;
        ContinueLogo.IsVisible = ContinueLogo.Source is not null;
        ContinueTitle.IsVisible = donnieArt is null;
        ContinueMeta.Text = info.Name + (Installed?.Tag is { Length: > 0 } tag
            ? "  ·  " + tag + "  ·  " + (_victoryNew is not null ? T("atualização disponível") : T("atualizado"))
            : "  ·  " + T("ainda não instalado"));
        ContinueText.Text = PrimaryText.Text;
        // maquete: CONTINUAR JOGANDO · NVIDIA e embaixo do nome "ontem · 1 h 27 min · 60 FPS" (os números do cartão de jogar)
        var vendor = VendorOf(PortKey) switch { "amd" => "AMD", "nvidia" => "NVIDIA", _ => "" };
        ContinueKicker.Text = T("CONTINUAR JOGANDO") + (vendor.Length > 0 ? "  ·  " + vendor : "");
        var nums = new[] { StatLast.Text, StatTime.Text, StatFps.Text }.Where(x => x is { Length: > 1 }).ToArray();
        if (nums.Length > 0) ContinueMeta.Text = string.Join("  ·  ", nums);
        ContinueIcon.Data = PrimaryIcon.Data;
        ContinueIcon.IsVisible = PrimaryIcon.IsVisible;
        ContinuePlayBtn.IsEnabled = PrimaryBtn.IsEnabled;
        ContinueHealthBox.IsVisible = false; // a saúde de cada port está na grade, embaixo da capa
    }

    private void MirrorStatus()
    {
        ContinueStatusText.Text = StatusText.Text;
        ToolTip.SetTip(ContinueStatusText, StatusText.Text);
        ContinueStatusDot.Fill = StatusDot.Fill;
        // só enquanto baixa ou prepara (maquete: o cartão fica limpo quando está tudo certo)
        ContinueStatusBox.IsVisible = Progress.IsVisible && !string.IsNullOrWhiteSpace(StatusText.Text);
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
            var count = key switch
            {
                "all" => AllPorts.Length,
                "installed" => HasFolder ? AllPorts.Count(x => _settings.InstalledFor(_settings.GamePath, x) is not null) : 0,
                "nvidia" or "amd" => AllPorts.Count(x => VendorOf(x) == key || VendorOf(x) == "both"),
                _ => -1,
            };
            var b = new Button { Classes = { "libfilter" }, Content = new TextBlock { Text = count >= 0 ? label + " · " + count : label } };
            b.Classes.Set("selected", key == _libFilter);
            b.Click += (_, _) => { _libFilter = key; BuildLibraryFilters(); BuildLibrary(); };
            LibraryFilters.Children.Add(b);
        }
        BuildLibrarySort();
    }

    /// <summary>
    /// A ordem da grade (pedido do Rafa, 16/12): os últimos jogados primeiro (a de sempre), os ports mais recentes no
    /// launcher, os mais antigos, ou os que menos caem. Fica salva nas preferências.
    /// </summary>
    private void BuildLibrarySort()
    {
        LibrarySort.Children.Clear();
        if (_settings.LibrarySort is not ("" or "recentes" or "antigos" or "estaveis" or "fileiras")) _settings.LibrarySort = "";
        LibrarySort.IsVisible = AllPorts.Length > 1;
        var sorts = new (string Key, string Label, string Tip)[]
        {
            ("", T("Últimos jogados"), T("O port que você jogou por último primeiro")),
            ("recentes", T("Mais recentes"), T("Os ports que entraram no launcher por último primeiro")),
            ("antigos", T("Mais antigos"), T("Os ports que estão no launcher há mais tempo primeiro")),
            ("estaveis", T("Menos caem"), T("Os que menos caíram nos últimos 14 dias primeiro (com pelo menos 20 partidas)")),
            ("fileiras", T("Em fileiras"), T("Como num console: continuar jogando, os da sua placa, os novos e todos, cada um na sua fileira")),
        };
        foreach (var (key, label, tip) in sorts)
        {
            var b = new Button { Classes = { "libfilter", "libsort" }, Content = new TextBlock { Text = label } };
            b.Classes.Set("selected", key == _settings.LibrarySort);
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) =>
            {
                if (_settings.LibrarySort == key) return;
                _settings.LibrarySort = key;
                _settings.Save();
                BuildLibrarySort();
                BuildLibrary();
                LibraryScroll.Offset = new Vector(0, 0);
            };
            LibrarySort.Children.Add(b);
        }
        LibraryRowTitle.Text = _settings.LibrarySort switch
        {
            "recentes" => T("Os mais recentes no launcher"),
            "antigos" => T("Os mais antigos no launcher"),
            "estaveis" => T("Os que menos caem"),
            "fileiras" => T("Sua biblioteca"),
            _ => T("Todos os ports"),
        };
    }

    /// <summary>
    /// A ordem em que cada port entrou no launcher, do mais antigo para o mais novo (pelas NOVIDADES). Port novo entra no
    /// FIM. Um port que não está aqui conta como o mais novo (o teste confere que todos estão).
    /// </summary>
    internal static readonly string[] PortAddedOrder =
    [
        "nvidia", "sixmoon", "amd", "coolfox", "foxhound", "vamd", "mandy", "scarlett", "revictory", "xmem", Whiplash.AmdKey,
        Whiplash.NvidiaKey, Leila.Key, Donnie.Key, Darner.Key, Donnie.AmdKey, JaxeNvidia.Key, OldWolf.Key, SandBar.Key, MiniVi.Key,
        Turing.Key, Belobug.Key, Larp.Key, Larp.AmdKey, Bogdy.Key, Larp.IceKey, Larp.AlphaKey, Larp.AlphaAmdKey, Larp.VodkaKey,
        Larp.DilihKey, Larp.Sixmoon3Key, Larp.ClancyKey, Larp.Coop4Key, LarpXmem.Key, Larp.GellhornKey, Larp.SherexKey, Revive.Key,
        Larp.VodkaRdnaKey, Larp.WhiskeyKey, Larp.KovakKey, Larp.YotikzKey, Larp.PalmlineKey, Larp.LarpMbKey, Larp.KelvaroqKey, Larp.RadeonCityKey,
        PengVin.Key, Larp.VodkaContKey, Larp.TequilaKey,
    ];

    private static int AddedIndex(string port) => Array.IndexOf(PortAddedOrder, port) is >= 0 and var i ? i : int.MaxValue;

    /// <summary>
    /// De que placa é o port: "nvidia", "amd" ou "both". Clancy, Yotikz, Palmline e Kovak rodam também nas Radeon (o
    /// Kovak ainda em teste nelas): "both", para aparecerem nos filtros NVIDIA e AMD (pedido do Rafa, 16/12). O VODKA também,
    /// em teste nas Radeon desde a v0.7.7 (17/12). O Larp More Better (o pacote "universal") e o Kelvaroq rodam nas duas.
    /// </summary>
    private static string VendorOf(string port) => port switch { "amd" or "vamd" or Donnie.AmdKey or "revictory" or "xmem" or LarpXmem.Key or PengVin.Key or Whiplash.AmdKey or Belobug.Key or Revive.Key or Bogdy.Key or Larp.AmdKey or Larp.IceKey or Larp.AlphaAmdKey or Larp.SherexKey or Larp.RadeonCityKey or Larp.VodkaRdnaKey or Larp.GellhornKey => "amd", "coolfox" or "mandy" or "scarlett" or Leila.Key or OldWolf.Key or MiniVi.Key or Larp.ClancyKey or Larp.YotikzKey or Larp.PalmlineKey or Larp.KovakKey or Larp.VodkaKey or Larp.LarpMbKey or Larp.KelvaroqKey or Larp.Sixmoon3Key => "both", _ => "nvidia" };

    /// <summary>O port que a biblioteca destaca para a placa da pessoa: o da marca dela que menos cai (com dados suficientes).</summary>
    private string? RecommendedPort()
    {
        // placa sem mesh shaders (RX 580, GTX 10): o Old Wolf é o único feito para ela
        if (NoMeshShaders) return OldWolf.Key;
        if (_demoBest is not null) return _demoBest;
        // com as duas marcas no PC (o vídeo integrado do Ryzen e uma RTX), quem roda o jogo é a RTX
        var mine = SuggestedGpu() ?? (GpuInfo.Current.Contains("RTX", StringComparison.OrdinalIgnoreCase) ? "nvidia" : null);
        if (mine is null) return null;
        // o VODKA, o Kovak e o sixmoon 3 nas Radeon têm pouco teste: as partidas deles vêm quase todas das NVIDIA, então não são destaque para AMD
        return AllPorts.Where(p => VendorOf(p) == mine || VendorOf(p) == "both")
            .Where(p => !(mine == "amd" && p is Larp.VodkaKey or Larp.VodkaContKey or Larp.TequilaKey or Larp.KovakKey or Larp.Sixmoon3Key))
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
        switch (_settings.LibrarySort)
        {
            case "recentes": return ranked.OrderByDescending(AddedIndex).ToList();
            case "antigos": return ranked.OrderBy(AddedIndex).ToList();
            // os com dados primeiro, do que menos cai; os com menos de 20 partidas no fim, os mais jogados antes
            case "estaveis":
                return ranked.Select(p => (p, h: _portHealth.TryGetValue(p, out var h) ? h : default))
                    .OrderBy(x => x.h.Sessions >= 20 ? x.h.Rate : double.MaxValue).ThenByDescending(x => x.h.Sessions)
                    .Select(x => x.p).ToList();
        }
        var order = ranked
            .Select((p, i) => (p, i, used: p == PortKey ? DateTime.MaxValue : _settings.PortUsedAt.TryGetValue(p, out var t) ? t : DateTime.MinValue))
            .OrderByDescending(x => x.used).ThenBy(x => x.i).Select(x => x.p).ToList();
        // os ports em destaque logo depois do port aberto agora (para quem tem placa que roda eles)
        foreach (var port in FeaturedPorts.Reverse())
            if (FeaturedUp(port) && port != PortKey && order.Remove(port)) order.Insert(Math.Min(1, order.Count), port);
        return order;
    }

    // ------------------------------------------------------------------ port em destaque

    /// <summary>
    /// Os ports em destaque na Biblioteca, os brasileiros (pedidos do Rafa): o sixmoon 3, do srmoon (24/12), e o Sherex AMD
    /// (13/12). Borda verde e amarela, o selo DESTAQUE BR e, para quem tem placa que roda (ou não sabemos a placa), sobem
    /// para logo depois do port aberto agora, nesta ordem. Para trocar o destaque, é só trocar as chaves aqui.
    /// </summary>
    private static readonly string[] FeaturedPorts = [Larp.Sixmoon3Key, Larp.SherexKey];

    /// <summary>
    /// O destaque sobe na grade: só para quem tem placa que roda ele (o Sherex num PC NVIDIA, ou o sixmoon 3 numa placa com
    /// menos de 10 GB, ficam no lugar de sempre, com o selo).
    /// </summary>
    private bool FeaturedUp(string port) => AllPorts.Contains(port) && _settings.LibrarySort == ""
        && (_libFilter == "all" || VendorOf(port) == _libFilter || VendorOf(port) == "both" && _libFilter is "nvidia" or "amd")
        && (SuggestedGpu() is not { } mine || VendorOf(port) == mine || VendorOf(port) == "both")
        && !(port == Larp.Sixmoon3Key && GpuInfo.VideoMemory is > 0 and < 9_500_000_000UL);

    /// <summary>
    /// O selo do canto: a bandeirinha do Brasil desenhada (a do emoji não aparece no Windows) e DESTAQUE BR. Curto (só
    /// BR) quando o cartão tem também o INSTALADO: os dois juntos não cabem num cartão de 220 px e ficavam um por cima
    /// do outro (print do Rafa, 13/12). O "Destaque do launcher" continua na dica do cartão.
    /// </summary>
    private static Border FeaturedPill(bool compact = false)
    {
        var flag = new Grid { Width = 15, Height = 10.5, VerticalAlignment = VerticalAlignment.Center };
        flag.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#009C3B")), CornerRadius = new CornerRadius(2) });
        flag.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M7.5,1.2 L13.6,5.25 L7.5,9.3 L1.4,5.25 Z"), Fill = new SolidColorBrush(Color.Parse("#FFDF00")),
        });
        flag.Children.Add(new Avalonia.Controls.Shapes.Ellipse
        {
            Width = 4.6, Height = 4.6, Fill = new SolidColorBrush(Color.Parse("#002776")),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        });
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#E60B0912")), CornerRadius = new CornerRadius(999), Padding = new Thickness(6, 2, 8, 2),
            BorderBrush = new SolidColorBrush(Color.Parse("#99FFDF00")), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 5,
                Children = { flag, new TextBlock { Classes = { "brlabel" }, Text = compact ? "BR" : T("DESTAQUE BR"), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 9, FontWeight = FontWeight.ExtraBold, LetterSpacing = 0.6, Foreground = new SolidColorBrush(Color.Parse("#FFDF00")), VerticalAlignment = VerticalAlignment.Center } },
            },
        };
    }

    private string? _bestPort, _demoBest;

    /// <summary>
    /// O "Melhor para o seu PC" em cima do banner: o RecommendedPort com o quanto ele não cai. Um clique abre o port. Some
    /// com o banner encolhido (não cabe) e quando ainda não há dados para a placa.
    /// </summary>
    private void ShowBestPort(string? port)
    {
        _bestPort = port;
        BestPortBtn.IsVisible = port is not null && _continueBig;
        if (port is null) return;
        BestPortText.Text = port == PortKey ? T("Este é o melhor para o seu PC") : F("Melhor para o seu PC: {0}", PortName(port));
        BestPortRate.IsVisible = _portHealth.TryGetValue(port, out var h) && h.Sessions >= 50;
        if (BestPortRate.IsVisible) BestPortRate.Text = F("{0}% sem cair", Math.Round(100 * (1 - h.Rate)));
        ToolTip.SetTip(BestPortBtn, port == OldWolf.Key ? T("O único feito para placas sem mesh shaders, como a sua.")
            : T("O port que menos cai nas placas da mesma marca da sua, pelas partidas de quem usa o launcher."));
    }

    /// <summary>O selo do cartão do recomendado, no canto onde os destaques levam o DESTAQUE BR.</summary>
    private static Border BestPill() => new()
    {
        Background = new SolidColorBrush(Color.Parse("#E60B0912")), CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2),
        BorderBrush = new SolidColorBrush(Color.Parse("#997CF0BE")), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = T("PARA O SEU PC"), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 9, FontWeight = FontWeight.ExtraBold, LetterSpacing = 0.6, Foreground = new SolidColorBrush(Color.Parse("#7CF0BE")) },
    };

    private void BuildLibrary()
    {
        LibraryRow.Children.Clear();
        LibraryShelves.Children.Clear();
        _libCovers.Clear();
        var mine = SuggestedGpu();
        var recommended = RecommendedPort();
        ShowBestPort(recommended);
        LibraryRow.IsVisible = !ShelvesOn;
        LibraryShelves.IsVisible = ShelvesOn;
        if (ShelvesOn)
        {
            BuildShelves(mine, recommended);
            return;
        }
        // em Todos, NVIDIA e AMD: PRINCIPAIS primeiro, depois o cartão ARQUIVADOS com os que a pessoa arquivou (aberto
        // ou recolhido junto com a lista lateral; o port aberto agora fica na frente). Em Instalados e Só backup, todos.
        var sections = _libFilter is "all" or "nvidia" or "amd";
        var rest = new List<(string Port, bool Installed)>();
        foreach (var port in LibraryOrder())
        {
            var installed = HasFolder && _settings.InstalledFor(_settings.GamePath, port) is not null || _demoInstalled.Contains(port);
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
            Spacing = 3, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4, 0),
            Children =
            {
                new TextBlock { Text = open ? "◂" : "▸", FontSize = 18, FontWeight = FontWeight.Black, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Color.Parse("#FFA45C")) },
                new TextBlock
                {
                    Text = T("ANTIGOS"), FontSize = 11, FontWeight = FontWeight.Black, TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#FF6FA6")),
                },
                new TextBlock
                {
                    Text = open ? T("Recolher") : F("Ver mais {0}", count), FontSize = 10.5, TextAlignment = TextAlignment.Center,
                    Foreground = new SolidColorBrush(Color.Parse("#B3FFFFFF")),
                },
            },
        };
        var tile = new Button
        {
            Width = 93, Margin = new Thickness(0, 0, 12, 14), Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Content = new Border
            {
                CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), BorderBrush = new SolidColorBrush(Color.Parse("#4DFF6FA6")),
                Background = new SolidColorBrush(Color.Parse("#B307020F")), Child = text,
            },
        };
        ToolTip.SetTip(tile, T("Os ports que você arquivou (botão direito > Arquivar). Clique para mostrar ou esconder."));
        tile.Click += (_, _) => ToggleMorePorts();
        return tile;
    }

    /// <summary>
    /// O cartão de port da maquete: a arte larga com tudo por cima, o INSTALADO em verde no canto, a linha rosa com a
    /// placa (NVIDIA · BETA), o nome em Bebas e a saúde embaixo ("97% sem cair"). O ⋯ continua no canto.
    /// </summary>
    private Button BuildLibraryCard(string port, bool installed, string? mine, bool recommended)
    {
        var info = InfoOf(port);
        var testing = info.Tags.Contains(T("EM TESTE"));
        var cover = new Border
        {
            Classes = { "libcover" }, CornerRadius = new CornerRadius(12), ClipToBounds = true, BorderThickness = new Thickness(2), Height = 112,
        };
        var layers = new Grid();
        var img = new Image { Source = PortThumbFor(port) ?? Cover(), Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapInterpolationMode(img, BitmapInterpolationMode.HighQuality);
        layers.Children.Add(img);
        layers.Children.Add(new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#F00B0912"), 0), new GradientStop(Color.Parse("#990B0912"), 0.4), new GradientStop(Color.Parse("#000B0912"), 0.75) },
            },
        });
        // placa sem mesh shaders (GTX 10, RX 5000, RX 580...): nenhum port roda nela; avisa no cartão, antes de tentar
        // (menos o Old Wolf, feito justamente para essas placas: ele emula os mesh shaders)
        var noMesh = port != OldWolf.Key && _settings.MeshShaderChecks.TryGetValue(GpuInfo.Current, out var mesh) && !mesh;
        var backup = OnlyBackup(port);
        var newName = NewNameOf(port);
        var hasHealth = _portHealth.TryGetValue(port, out var h);
        var known = hasHealth && h.Sessions >= 20;
        var vendor = VendorOf(port);
        var wrongCard = mine is not null && vendor != "both" && vendor != mine;
        var unstable = known && HealthBad(h.Rate);
        var pct = known ? Math.Round(100 * (1 - h.Rate)) : 0;
        var (status, color) = noMesh ? (T("Sua placa não roda"), "#FF8A8A")
            : unstable ? (F("{0}% sem cair", pct), "#FF6B7A")
            : known ? (F("{0}% sem cair", pct), "#A79FB7")
            : wrongCard ? (vendor == "amd" ? T("Para placas AMD") : T("Para placas NVIDIA"), "#FFD166")
            : recommended ? (T("Para sua placa"), "#7CF0BE")
            : (T("Poucos dados"), "#A79FB7");
        // a linha rosa: a placa e, se tiver, BETA / EM TESTE
        var kick = new List<string> { vendor switch { "amd" => "AMD", "nvidia" => "NVIDIA", _ => "NVIDIA · AMD" } };
        if (testing) kick.Add("BETA");
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 8, 8),
            Children =
            {
                new TextBlock { Text = string.Join(" · ", kick), FontSize = 9, FontWeight = FontWeight.ExtraBold, LetterSpacing = 0.8, Foreground = new SolidColorBrush(Color.Parse("#FF6A95")) },
                new TextBlock
                {
                    Text = info.Name.ToUpper(Tr.Culture), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = info.Name.Length > 14 ? 19 : 23,
                    Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, -3),
                },
                new TextBlock { Text = status, FontSize = 10, Foreground = new SolidColorBrush(Color.Parse(color)), TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        layers.Children.Add(text);
        // o ⋯ (atualizar sozinho, versão, pasta, desinstalar) e o INSTALADO no canto de cima
        var more = BuildCardMenuButton(port);
        more.Width = 22; more.Height = 16; more.CornerRadius = new CornerRadius(6);
        more.Background = new SolidColorBrush(Color.Parse("#990B0912"));
        more.VerticalAlignment = VerticalAlignment.Center;
        var corner = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var featured = FeaturedPorts.Contains(port);
        // a faixa de cima: o selo do destaque à esquerda e o INSTALADO + ⋯ à direita, cada um na sua coluna (antes os dois
        // ficavam soltos no mesmo canto e o selo passava por baixo do INSTALADO)
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(7, 7, 7, 0) };
        if (featured)
            top.Children.Add(new Border { Child = FeaturedPill(compact: installed), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 6, 0), ClipToBounds = true });
        else if (recommended)
            top.Children.Add(new Border { Child = BestPill(), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 6, 0), ClipToBounds = true });
        if (installed)
            corner.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#3DDC97")), CornerRadius = new CornerRadius(999), Padding = new Thickness(7, 1), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = T("INSTALADO"), FontSize = 9, FontWeight = FontWeight.ExtraBold, Foreground = new SolidColorBrush(Color.Parse("#0B2A1C")) },
            });
        corner.Children.Add(more);
        Grid.SetColumn(corner, 1);
        top.Children.Add(corner);
        layers.Children.Add(top);
        cover.Child = layers;
        _libCovers.Add(cover);

        var card = new Button { Classes = { "libcard" }, Margin = new Thickness(0, 0, 10, 10), Tag = port };
        // botão direito (ou a tecla de menu do teclado) no card: o mesmo menu do "⋯"
        card.ContextRequested += (_, e) => { e.Handled = true; OpenCardMenu(more, port, PlacementMode.BottomEdgeAlignedRight); };
        card.Classes.Set("selected", port == PortKey);
        card.Classes.Set("featured", featured);
        card.Content = cover;
        var extra = backup ? T("SÓ BACKUP") : newName is not null ? F("AGORA: {0}", newName.ToUpperInvariant()) : testing ? T("EM TESTE") : null;
        var health = known ? HealthLook(h.Rate, h.Sessions).Label : T("Poucos dados ainda");
        var tipHead = info.Name + (extra is null ? "" : "  ·  " + extra) + "\n" + health + "\n\n"
            + (featured ? T("Destaque do launcher: port brasileiro, feito pela comunidade daqui. Apoie o projeto!") + "\n\n" : "");
        ToolTip.SetTip(card, tipHead + (backup ? info.About + "\n\n" + OnlyBackupTip(port) : info.About));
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
    private double _libRowH;

    /// <summary>A altura do banner do "continuar jogando" depois de rolar (a de antes) e no topo da biblioteca (maior).</summary>
    private const double ContinueSmall = 150;
    private bool _continueBig = true;

    /// <summary>No topo: o banner cresce até sobrar uma fileira de ports embaixo (pedido do Rafa, 14/12).</summary>
    private double _continueBigH = 260;
    private double ContinueBigHeight() => Math.Max(ContinueSmall, _continueBigH);

    /// <summary>
    /// Os banners grandes da biblioteca e dos servidores, pela roda do mouse em qualquer lugar da tela (pedido do Rafa):
    /// a primeira rodada para baixo só encolhe o banner (a lista fica parada, a primeira fileira continua à vista); com a
    /// lista no topo, a roda para cima faz o banner crescer de novo. As listas continuam rolando só com o mouse em cima.
    /// </summary>
    private void InitBannerWheel()
    {
        AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (e.Delta.Y == 0 || InOtherOverlay(e.Source as Visual)) return;
            ScrollViewer list;
            bool big;
            Action<bool> set;
            if (ServersOverlay.IsVisible) { list = ServersScroll; big = _serversHeroBig; set = SetServersHeroBig; }
            else if (LibraryShown && !OtherPageOpen()) { list = LibraryScroll; big = _continueBig; set = SetContinueBig; }
            else return;
            if (e.Delta.Y < 0 && big) { set(false); e.Handled = true; }
            else if (e.Delta.Y > 0 && !big && list.Offset.Y <= 1 && !InScrolledList(e.Source as Visual, list)) { set(true); e.Handled = true; }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>A roda em cima de outra janela por cima (doação, mods, aviso...): não mexe no banner de baixo.</summary>
    private bool InOtherOverlay(Visual? v)
    {
        for (; v != null && v != this; v = v.GetVisualParent())
            if (v is Control c && c.Name is { } n && n.EndsWith("Overlay") && c != ServersOverlay) return true;
        return false;
    }

    /// <summary>Uma página aberta por cima da biblioteca (CO-OP, mods, saves...): a roda não mexe no banner escondido.</summary>
    private bool OtherPageOpen() =>
        ServersOverlay.Parent is Panel p && p.Children.OfType<Control>().Any(c => c.IsVisible && c.Name is { } n && n.EndsWith("Overlay"));

    /// <summary>A roda para cima em cima de outra lista que ainda tem o que subir (o AGORA, um texto): ela rola primeiro.</summary>
    private static bool InScrolledList(Visual? v, ScrollViewer list)
    {
        for (; v != null; v = v.GetVisualParent())
            if (v is ScrollViewer sv && sv != list && sv.Offset.Y > 1) return true;
        return false;
    }

    private void SetContinueBig(bool big)
    {
        if (_continueBig == big && ContinueCard.Height == (big ? ContinueBigHeight() : ContinueSmall)) return;
        _continueBig = big;
        ContinueCard.Height = big ? ContinueBigHeight() : ContinueSmall;
        BestPortBtn.IsVisible = big && _bestPort is not null;
    }

    private void SizeLibraryCovers()
    {
        const double gap = 12, bar = 10;
        _ = bar; _ = gap;
        var full = LibraryScroll.Bounds.Width > 0 ? LibraryScroll.Bounds.Width : 748;
        // a área de dentro (sem a barra de rolagem, quando ela aparece)
        var room = LibraryScroll.Viewport.Width > 0 ? Math.Min(full, LibraryScroll.Viewport.Width) : full - bar;
        // maquete: cartões largos, quatro por linha na janela padrão. A linha fecha exatamente com o banner de cima
        // (a margem de 10 do último cartão sobra fora): antes ficava um vão à direita
        // (a margem de 10 do último cartão também conta para a WrapPanel: sem ela no cálculo, o último pulava de linha)
        var cols = Math.Max(2, (int)Math.Floor(room / (148 + 10)));
        var width = Math.Floor(room / cols) - 10;
        // o que sobra do arredondamento (uns pixels) sai do banner de cima, para os dois fecharem na mesma linha
        if (LibraryScroll.Bounds.Width > 0)
        {
            var right = Math.Max(0, full - (cols * (width + 10) - 10));
            ContinueCard.Margin = new Thickness(0, 0, right, 0);
            LibraryHeader.Margin = new Thickness(2, 8, right, 6); // a ordem termina junto com a borda dos cartões
        }
        var height = Math.Round(width * 0.72);
        // em fileiras: cada uma tem o título em cima; a capa fica no formato de sempre (não estica para fechar a altura)
        var head = ShelvesOn ? ShelfHead : 0;
        // as fileiras enchem a altura certinho: a última que aparece termina na mesma linha do painel AGORA (antes um
        // cartão ficava cortado no meio, embaixo). A rolagem anda de fileira em fileira (InitLibrary), então continua assim
        // as fileiras se ajustam à altura com o banner pequeno (o de depois de rolar): com ele grande, no topo, a última
        // fileira fica um pouco para baixo, e os cartões não mudam de tamanho enquanto o banner encolhe ou cresce
        var viewH = LibraryScroll.Viewport.Height - (ContinueCard.Bounds.Height > 0 ? ContinueSmall - ContinueCard.Bounds.Height : 0);
        if (viewH > 40 && head == 0)
        {
            var rows = Math.Max(1, Math.Round((viewH + 10) / (height + 10)));
            var fitH = Math.Floor((viewH + 10) / rows - 10);
            if (fitH >= width * 0.58 && fitH <= width * 0.9) height = fitH;
        }
        _libRowH = height + 10 + head;
        // o banner grande: a grade (com o banner pequeno, viewH) menos uma fileira inteira
        if (viewH > 40)
        {
            var big = Math.Floor(ContinueSmall + viewH - (height + 2 + head));
            if (Math.Abs(big - _continueBigH) > 1)
            {
                _continueBigH = big;
                if (_continueBig) Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_continueBig) ContinueCard.Height = ContinueBigHeight(); });
            }
        }
        foreach (var c in _libCovers)
        {
            c.Height = height;
            if (c.Parent is Button card) card.Width = width;
            // o selo do destaque: com o INSTALADO e o ⋯ do lado, num cartão estreito (a barra lateral recolhida deixa os
            // cartões com uns 150 px) só a bandeirinha cabe; antes o "BR" ficava cortado por baixo do INSTALADO
            foreach (var label in c.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("brlabel")))
                label.IsVisible = label.Text != "BR" || width >= 190;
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
    public void DemoToggleSidebar() { _settings.SidebarOpen = !_settings.SidebarOpen; AnimateSidebar(); }

    /// <summary>Para as prévias: a biblioteca (com a barra lateral recolhida ou não).</summary>
    /// <summary>Só na prévia: ports que aparecem como instalados na biblioteca.</summary>
    private readonly HashSet<string> _demoInstalled = [];

    /// <summary>Para a prévia (LAUNCHERDORAFA_SIDEBAR=1): qualquer tela com a barra lateral aberta.</summary>
    public void DemoSidebarOpen()
    {
        _settings.SidebarOpen = true;
        ApplySidebar();
    }

    internal void DemoLibrary(bool collapsed)
    {
        _settings.SidebarOpen = !collapsed;
        ApplySidebar();
        ShowLibrary();
    }
}
