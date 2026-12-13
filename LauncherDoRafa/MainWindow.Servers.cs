using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// SERVIDORES: os servidores do sixm (Sixm.cs), o multiplayer de traidy2222, estilo RP. A lista é a pública dele; o
/// ENTRAR instala o mod dele (pela receita da página MODS), abre o jogo e, com o jogo aberto, pede para entrar.
///
/// Chega junto com o assistente de IA e o DLSS mais novo (IaLaunch): até o servidor dizer "lancado" (ou a liberação local
/// de teste, IaPreviewUnlocked / LAUNCHERDORAFA_IA=1), o menu tem o selo EM BREVE e a página é o "em breve", com a lista
/// ao vivo inteira (filtros e busca valem) só para ver: no lugar do ENTRAR, o selo EM BREVE. E os créditos.
/// </summary>
public partial class MainWindow
{
    private List<SixmServer>? _sixmServers;
    private DateTime _sixmAt;
    private bool _sixmOffline;
    private Task? _sixmLoad;
    private string _serversFilter = "todos";
    private string _serversSearch = "";
    private string _serversNote = "";
    private IBrush _serversNoteBrush = Brushes.White;
    private bool _serversBusy;
    private DispatcherTimer? _serversTimer;
    private StackPanel? _serverRows;
    private TextBox? _serversSearchBox;

    /// <summary>Liberado? O mesmo lançamento da IA e do DLSS mais novo.</summary>
    private bool ServersUnlocked => _iaLaunch.Launched || IaOverrideOn;

    private static readonly IBrush ServersCard = new SolidColorBrush(Color.Parse("#14FFFFFF"));
    private static readonly IBrush ServersCardLine = new SolidColorBrush(Color.Parse("#1FFFFFFF"));
    private static readonly IBrush ServersPink = new SolidColorBrush(Color.Parse("#FF6A95"));
    private static readonly IBrush ServersTeal = new SolidColorBrush(Color.Parse("#24D6C5"));

    private void InitServers()
    {
        // o clique do menu é do Multiplayer (MainWindow.Multiplayer.cs): CO-OP e SERVIDORES em abas
        // a lista muda o tempo todo (o site deles relê a cada 15 s): com a página aberta, a cada 30 s
        _serversTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _serversTimer.Tick += (_, _) => { if (ServersOverlay.IsVisible) _ = LoadServersAsync(force: true); };
        ServersOverlay.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            if (ServersOverlay.IsVisible) _serversTimer.Start();
            else { _serversTimer.Stop(); ServersPanel.Children.Clear(); ServersTop.Children.Clear(); _serverRows = null; _serversCount = null; _serversSearchBox = null; _sixmIntroThisVisit = false; } // RAM: a lista sai ao fechar
        };
        // o banner grande ao abrir; rolando a lista para baixo ele encolhe (a lista ganha a tela), no topo volta a crescer
        ServersHero.Transitions = [new Avalonia.Animation.DoubleTransition { Property = HeightProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];
        ServersScroll.ScrollChanged += (_, _) =>
        {
            UpdateServersFades();
            if (ServersScroll.Offset.Y > 1) SetServersHeroBig(false);
            else if (ServersScroll.Extent.Height - ServersScroll.Viewport.Height > 1) SetServersHeroBig(true);
        };
        ServersScroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            // a primeira rodada para baixo com o banner grande só encolhe o banner (a lista aparece inteira sem pular servidor)
            if (e.Delta.Y < 0 && _serversHeroBig && ServersScroll.Offset.Y <= 1) { SetServersHeroBig(false); e.Handled = true; }
            else if (e.Delta.Y > 0 && ServersScroll.Offset.Y <= 1) SetServersHeroBig(true);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ServersOverlay.SizeChanged += (_, _) => { if (_serversHeroBig) SizeServersHero(); };
        ServersTop.SizeChanged += (_, _) => { if (_serversHeroBig) SizeServersHero(); };
        if (ServersHero.Parent is Control heroDock) heroDock.SizeChanged += (_, _) => { if (_serversHeroBig) SizeServersHero(); };
        ApplyServersGate();
    }

    private bool _serversHeroBig = true;
    private TextBlock? _serversCount;

    /// <summary>
    /// O banner grande: tão alto que embaixo, na lista, aparecem só uns dois servidores (o resto aparece ao rolar). O
    /// pequeno é o tamanho do título e da frase.
    /// </summary>
    private double ServersHeroSmall()
    {
        ServersHeroContent.Measure(new Size(ServersHero.Bounds.Width > 0 ? ServersHero.Bounds.Width : 900, double.PositiveInfinity));
        return Math.Ceiling(ServersHeroContent.DesiredSize.Height);
    }

    private void SizeServersHero()
    {
        var small = ServersHeroSmall();
        if (!_serversHeroBig) { ServersHero.Height = small; return; }
        // o que sobra da página sem o banner: as abas em cima, a parte fixa da caixa (filtros) e uns dois servidores
        var dock = ServersHero.Parent as Control;
        var total = dock?.Bounds.Height ?? 0;
        if (total <= 0) { ServersHero.Height = small; return; }
        var tabs = dock is Panel p ? p.Children.OfType<Control>().TakeWhile(c => c != ServersHero).Sum(c => c.Bounds.Height + c.Margin.Top + c.Margin.Bottom) : 0;
        var top = ServersTop.Bounds.Height + ServersTop.Margin.Top + ServersTop.Margin.Bottom;
        const double rows = 160; // uns dois servidores (um e meio com descrição)
        ServersHero.Height = Math.Max(small, Math.Floor(total - tabs - top - rows - 2));
    }

    private void SetServersHeroBig(bool big)
    {
        if (_serversHeroBig == big && !double.IsNaN(ServersHero.Height)) return;
        _serversHeroBig = big;
        SizeServersHero();
    }

    /// <summary>As sombras da lista: em cima com servidor escondido para cima, embaixo com servidor escondido para baixo.</summary>
    private void UpdateServersFades()
    {
        var max = ServersScroll.Extent.Height - ServersScroll.Viewport.Height;
        ServersFadeTop.Opacity = Math.Clamp(ServersScroll.Offset.Y / 30, 0, 1);
        ServersFadeBottom.Opacity = max > 1 ? Math.Clamp((max - ServersScroll.Offset.Y) / 40, 0, 1) : 0;
    }

    /// <summary>O selo EM BREVE no menu (some com o lançamento) e a página aberta refeita.</summary>
    private void ApplyServersGate()
    {
        var on = ServersUnlocked;
        // o co-op já funciona: no menu, o "em breve" dos servidores é só um ponto rosa no ícone do Multiplayer
        ServersSoonBadge.IsVisible = false;
        ApplyNewDots(); // a bolinha rosa no ícone (em breve ou nova): MainWindow.NewDots.cs
        ToolTip.SetTip(NavServersBtn, on ? T("Multiplayer: co-op com os amigos e os servidores de outros jogadores")
                                         : T("Multiplayer: co-op com os amigos; os servidores chegam em breve, junto com o assistente de IA"));
        if (ServersOverlay.IsVisible) RenderServers();
    }

    private void OpenServers()
    {
        _serversNote = "";
        _serversHeroBig = true;
        ServersScroll.Offset = default;
        ServersOverlay.IsVisible = true;
        RenderServers();
        Dispatcher.UIThread.Post(SizeServersHero, DispatcherPriority.Loaded);
        _ = LoadServersAsync(force: false);
    }

    /// <summary>Busca a lista (no máximo a cada 15 s, como o site deles) e refaz a página aberta.</summary>
    private Task LoadServersAsync(bool force)
    {
        if (PreviewMode) return Task.CompletedTask;
        if (!force && _sixmServers is not null && DateTime.UtcNow - _sixmAt < TimeSpan.FromSeconds(15)) return Task.CompletedTask;
        if (_sixmLoad is { IsCompleted: false } running) return running;
        return _sixmLoad = Load();

        async Task Load()
        {
            var list = await Sixm.ListAsync(_cts.Token);
            _sixmOffline = list is null;
            if (list is not null) { _sixmServers = list; _sixmAt = DateTime.UtcNow; }
            if (ServersOverlay.IsVisible && !_serversBusy) RenderServers();
        }
    }

    // ------------------------------------------------------------------ a página

    private void RenderServers()
    {
        var panel = ServersPanel;
        // a busca está sendo digitada: refazer a página tiraria o foco da caixa
        if (_serversSearchBox is { IsFocused: true } && ServersTop.Children.Count > 0) { RenderServerRows(); return; }
        panel.Children.Clear();
        ServersTop.Children.Clear();
        var on = ServersUnlocked;

        // o título grande e a frase ficam em cima, sobre a arte (como no CO-OP); aqui só o que muda com o lançamento
        ServersHeroSoon.IsVisible = !on;
        ServersHeroText.Text = on ? T("Entre nos servidores de outros jogadores: modo livre, história e o que cada servidor inventar. Escolha um na lista e clique ENTRAR.")
                                  : T("Os servidores de outros jogadores: modo livre, história e o que cada servidor inventar. A lista já está aqui para você ver quem está jogando; entrar chega em breve.");

        if (!on) panel.Children.Add(ServersTeaserFeatures());
        else if (SixmState(PortKey) != SixmReady.Ready || !_settings.SixmIntroSeen || _sixmIntroThisVisit)
        {
            // pronto, o cartão (a versão e o aviso do autor) aparece só na primeira vez (pedido do usuário, 13/12); com algo
            // a fazer (instalar, ligar, trocar de port), sempre. Na visita em que apareceu, fica até fechar a página.
            panel.Children.Add(ServersStatusCard());
            if (SixmState(PortKey) == SixmReady.Ready && !_settings.SixmIntroSeen && !PreviewMode)
            {
                _settings.SixmIntroSeen = true;
                _settings.Save();
                _sixmIntroThisVisit = true;
            }
        }

        // fixos em cima da lista: os filtros, a busca e quantos estão jogando
        ServersTop.Children.Add(ServersToolbar(on));
        ServersTop.Children.Add(_serversCount = new TextBlock { FontSize = 11, FontWeight = FontWeight.Bold, Foreground = IaMuted, Margin = new Thickness(2, 0, 0, 0), IsVisible = false });
        panel.Children.Add(_serverRows = new StackPanel { Spacing = 8 });
        RenderServerRows();
        panel.Children.Add(ServersCredits());
    }

    private Border SoonPill() => new()
    {
        Background = new SolidColorBrush(Color.Parse("#26FF2A6D")), BorderBrush = new SolidColorBrush(Color.Parse("#73FF6A95")), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = T("EM BREVE"), FontSize = 10, FontWeight = FontWeight.Black, LetterSpacing = 1.2, Foreground = new SolidColorBrush(Color.Parse("#FF8AAE")) },
    };

    /// <summary>O "em breve": o que a página vai fazer.</summary>
    private Control ServersTeaserFeatures()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*"), RowDefinitions = new RowDefinitions("Auto,10,Auto") };
        (string Title, string Text)[] items =
        [
            (T("A lista ao vivo"), T("Os servidores abertos agora, quantos estão jogando e o que cada um é: RP, modo livre ou história.")),
            (T("Entrar com um clique"), T("O launcher instala o mod, abre o jogo e leva você para o servidor escolhido.")),
            (T("Carros, tiro e chat"), T("Os outros jogadores aparecem no seu jogo: dirigindo, a pé, brigando e conversando no chat.")),
            (T("Nos ports do larp"), T("Funciona no Donnie Alpha e nos outros ports do larp que carregam mods. Os outros ports ficam de fora por enquanto.")),
        ];
        for (var i = 0; i < items.Length; i++)
        {
            var box = new StackPanel { Spacing = 3 };
            box.Children.Add(new TextBlock { Text = items[i].Title, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            box.Children.Add(new TextBlock { Text = items[i].Text, FontSize = 11.5, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap, LineHeight = 16 });
            var card = new Border { Background = ServersCard, BorderBrush = ServersCardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 11), Child = box };
            Grid.SetColumn(card, i % 2 * 2);
            Grid.SetRow(card, i / 2 * 2);
            grid.Children.Add(card);
        }
        return grid;
    }

    /// <summary>Liberado: o port escolhido e o mod nele (instalar, ligar ou pronto), e o recado da última ação.</summary>
    private Control ServersStatusCard()
    {
        var box = new StackPanel { Spacing = 8 };
        var port = PortKey;
        var mod = SixmMod;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var text = new TextBlock { FontSize = 12.5, Foreground = IaText2, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, LineHeight = 18 };
        row.Children.Add(text);
        box.Children.Add(row);
        Button? action = null;

        var state = SixmState(port);
        switch (state)
        {
            case SixmReady.WrongPort:
                text.Text = F("O {0} não roda o sixm: ele precisa de um port do larp com carregador de mods.", PortName(port));
                var others = ExtraMods.Ports.Where(p => Sixm.Runs(p) && ExtraModsFolders(p) is not null && _cards.ContainsKey(p)).Take(4).ToList();
                var choices = new WrapPanel { Orientation = Orientation.Horizontal };
                if (others.Count == 0)
                    choices.Children.Add(new TextBlock
                    {
                        Text = T("Instale o Donnie Alpha (ou outro port do larp) na Biblioteca e volte aqui."), FontSize = 11.5, Foreground = Yellow, TextWrapping = TextWrapping.Wrap,
                    });
                foreach (var p in others)
                {
                    var b = ServersButton(F("USAR O {0}", PortName(p).ToUpperInvariant()), primary: false);
                    b.Margin = new Thickness(0, 0, 8, 0);
                    var target = p;
                    b.Click += (_, _) => { if (_cards.TryGetValue(target, out var card)) { card.Button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); OpenPage(ServersOverlay, OpenServers); } };
                    choices.Children.Add(b);
                }
                box.Children.Add(choices);
                break;
            case SixmReady.PortMissing:
                text.Text = F("Instale o {0} na Biblioteca para jogar nos servidores.", PortName(port));
                break;
            case SixmReady.NotInstalled:
                text.Text = F("Para entrar, o launcher instala o sixm no {0}: o mod do autor, baixado do GitHub dele (uns 9 MB).", PortName(port));
                action = ServersButton(T("INSTALAR O SIXM"), primary: true);
                action.Click += async (_, _) => await InstallSixmAsync(port);
                break;
            case SixmReady.Off:
                text.Text = F("O sixm está desligado no {0} (página MODS).", PortName(port));
                action = ServersButton(T("LIGAR O SIXM"), primary: true);
                action.Click += async (_, _) => await EnableSixmAsync(port);
                break;
            default:
                text.Text = F("✓ sixm {0} no {1}. Com o jogo aberto, no modo livre, clique ENTRAR num servidor.", SixmVersion(port), PortName(port));
                break;
        }
        if (action is not null)
        {
            action.IsEnabled = !_serversBusy;
            Grid.SetColumn(action, 1);
            action.Margin = new Thickness(12, 0, 0, 0);
            row.Children.Add(action);
        }
        if (state == SixmReady.Ready || state == SixmReady.NotInstalled)
            box.Children.Add(new TextBlock
            {
                Text = T(mod.Warning), FontSize = 10.5, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap, LineHeight = 15,
            });
        if (_serversNote.Length > 0)
            box.Children.Add(new TextBlock { Text = _serversNote, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = _serversNoteBrush, TextWrapping = TextWrapping.Wrap });
        return new Border { Background = ServersCard, BorderBrush = ServersCardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12), Child = box };
    }

    /// <summary>Filtros, busca e o ATUALIZAR, com quantos servidores e jogadores há agora.</summary>
    private Control ServersToolbar(bool on)
    {
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(0, 2, 0, 0) };
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (id, label) in new[] { ("todos", T("Todos")), ("rp", "RP"), ("livre", T("Modo livre")), ("historia", T("História")) })
        {
            var chip = new Button { Content = label, Padding = new Thickness(11, 4), FontSize = 11.5, FontWeight = FontWeight.Bold, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
            var sel = _serversFilter == id;
            chip.Background = sel ? new SolidColorBrush(Color.Parse("#33FF2A6D")) : ServersCard;
            chip.BorderBrush = sel ? new SolidColorBrush(Color.Parse("#99FF6A95")) : ServersCardLine;
            chip.BorderThickness = new Thickness(1);
            chip.CornerRadius = new CornerRadius(14);
            chip.Foreground = sel ? Brushes.White : IaMuted;
            chip.Click += (_, _) => { _serversFilter = id; RenderServers(); };
            chips.Children.Add(chip);
        }
        bar.Children.Add(chips);

        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var search = _serversSearchBox = new TextBox
        {
            Text = _serversSearch, Watermark = T("Procurar"), Width = 150, FontSize = 12, Padding = new Thickness(10, 5), VerticalAlignment = VerticalAlignment.Center,
        };
        search.TextChanged += (_, _) => { _serversSearch = search.Text ?? ""; RenderServerRows(); };
        right.Children.Add(search);
        var refresh = ServersButton(T("ATUALIZAR"), primary: false);
        refresh.Click += async (_, _) => await LoadServersAsync(force: true);
        right.Children.Add(refresh);
        Grid.SetColumn(right, 2);
        bar.Children.Add(right);
        return bar;
    }

    /// <summary>As linhas da lista (refeitas sozinhas ao digitar na busca).</summary>
    private void RenderServerRows()
    {
        if (_serverRows is not { } rows) return;
        rows.Children.Clear();
        var on = ServersUnlocked;
        if (_sixmServers is null)
        {
            rows.Children.Add(ServersInfo(_sixmOffline ? T("Não deu para ler a lista de servidores agora (sem internet, ou a lista do sixm está fora do ar). Tente ATUALIZAR daqui a pouco.")
                                                       : T("Carregando os servidores..."), _sixmOffline ? Yellow : IaMuted));
            return;
        }
        var total = _sixmServers.Sum(s => s.Players.Length);
        var fromLauncher = _sixmServers.Sum(LauncherIn);
        if (_serversCount is { } count)
        {
            count.Text = F("{0} servidores abertos agora · {1} jogando", _sixmServers.Count, total)
                         + (fromLauncher > 0 ? " · " + (fromLauncher == 1 ? T("1 do launcher") : F("{0} do launcher", fromLauncher)) : "");
            count.IsVisible = true;
        }
        var list = Sixm.Filter(_sixmServers, _serversFilter, _serversSearch).ToList();
        if (list.Count == 0)
        {
            rows.Children.Add(ServersInfo(_serversFilter == "rp" && _serversSearch.Trim().Length == 0
                ? T("Nenhum servidor de RP aberto agora. Os servidores dizem o que são pelas etiquetas; quando um de RP abrir, ele aparece aqui.")
                : T("Nenhum servidor com esse filtro agora."), IaMuted));
            return;
        }
        // antes do lançamento a lista vem inteira, só para ver: o botão de cada um é o EM BREVE (ainda não dá para entrar)
        foreach (var s in list) rows.Children.Add(ServerRow(s, on));
    }

    private static Border ServersInfo(string text, IBrush brush) => new()
    {
        Background = ServersCard, BorderBrush = ServersCardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12),
        Child = new TextBlock { Text = text, FontSize = 12, Foreground = brush, TextWrapping = TextWrapping.Wrap },
    };

    private Border ServerRow(SixmServer s, bool on)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var info = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        title.Children.Add(new TextBlock { Text = s.Name, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 380 });
        if (s.Official) title.Children.Add(Tag(T("OFICIAL"), ServersTeal));
        if (s.Rp) title.Children.Add(Tag("RP", ServersPink));
        info.Children.Add(title);
        if (s.Description.Length > 0)
            info.Children.Add(new TextBlock { Text = s.Description, FontSize = 11.5, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis });
        var tags = s.Tags.Where(t => t.ToLowerInvariant() is not ("official" or "rp" or "roleplay")).Take(5).ToList();
        info.Children.Add(new TextBlock
        {
            Text = (s.Story ? T("História") : T("Modo livre")) + (tags.Count > 0 ? " · " + string.Join(" · ", tags) : ""),
            FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#8C85A0")), TextTrimming = TextTrimming.CharacterEllipsis,
        });
        grid.Children.Add(info);

        var count = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0), MinWidth = 64 };
        count.Children.Add(new TextBlock
        {
            Text = s.MaxPlayers > 0 ? $"{s.Players.Length}/{s.MaxPlayers}" : s.Players.Length.ToString(), FontSize = 17, FontWeight = FontWeight.Black,
            Foreground = s.Full ? Yellow : s.Players.Length > 0 ? Green : Brushes.White, HorizontalAlignment = HorizontalAlignment.Right,
        });
        count.Children.Add(new TextBlock { Text = s.Full ? T("cheio") : T("jogando"), FontSize = 10, Foreground = IaMuted, HorizontalAlignment = HorizontalAlignment.Right });
        if (s.Players.Length > 0) ToolTip.SetTip(count, string.Join(", ", s.Players.Take(40)) + (s.Players.Length > 40 ? "..." : ""));
        // quantos entraram pelo launcher (o /ping de quem clicou ENTRAR aqui, com o jogo aberto)
        if (LauncherIn(s) is > 0 and var mine)
        {
            var chip = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#26FF2A6D")), BorderBrush = new SolidColorBrush(Color.Parse("#66FF6A95")), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 1), Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock { Text = mine == 1 ? T("1 do launcher") : F("{0} do launcher", mine), FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FF8AAE")) },
            };
            ToolTip.SetTip(chip, T("Quantos entraram neste servidor pelo botão ENTRAR do launcher e estão com o jogo aberto agora."));
            count.Children.Add(chip);
        }
        Grid.SetColumn(count, 1);
        grid.Children.Add(count);

        Control join;
        if (!on) join = SoonPill();
        else
        {
            var b = ServersButton(T("ENTRAR"), primary: true);
            b.IsEnabled = !_serversBusy && !s.Full && Sixm.SameProtocol(s);
            if (!Sixm.SameProtocol(s)) ToolTip.SetTip(b, T("Este servidor usa outra versão do sixm."));
            b.Click += async (_, _) => await JoinServerAsync(s);
            join = b;
        }
        join.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(join, 2);
        grid.Children.Add(join);
        return new Border
        {
            Background = ServersCard, BorderBrush = s.Official ? new SolidColorBrush(Color.Parse("#4024D6C5")) : ServersCardLine, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 11), Opacity = on ? 1 : 0.85, Child = grid,
        };

        static Border Tag(string text, IBrush color) => new()
        {
            BorderBrush = color, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, FontSize = 9, FontWeight = FontWeight.Black, LetterSpacing = 0.6, Foreground = color },
        };
    }

    /// <summary>Os créditos: o multiplayer é do autor, do jeito que ele publica.</summary>
    private Control ServersCredits()
    {
        var box = new StackPanel { Spacing = 6 };
        box.Children.Add(new TextBlock { Text = T("CRÉDITOS"), FontSize = 10, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = IaMuted });
        box.Children.Add(new TextBlock
        {
            Text = F("O multiplayer é o sixm, feito por {0} e quem contribui com ele, código aberto ({1}). O launcher não muda nada no mod: baixa a versão do GitHub do autor e mostra a lista pública de servidores dele. Problemas no jogo em servidor, fale com o autor na página do sixm.", Sixm.Author, Sixm.License),
            FontSize = 11.5, Foreground = IaText2, TextWrapping = TextWrapping.Wrap, LineHeight = 17,
        });
        var link = ServersButton(T("PÁGINA DO SIXM"), primary: false);
        link.HorizontalAlignment = HorizontalAlignment.Left;
        link.Click += (_, _) => OpenUrl(Sixm.Page);
        box.Children.Add(link);
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#0DFFFFFF")), BorderBrush = ServersCardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12), Margin = new Thickness(0, 6, 0, 0), Child = box,
        };
    }

    private static Button ServersButton(string text, bool primary) => new()
    {
        Content = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeight.Black, LetterSpacing = 0.8 },
        Padding = new Thickness(14, 6), CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1),
        Background = primary ? new SolidColorBrush(Color.Parse("#FF2A6D")) : new SolidColorBrush(Color.Parse("#1AFFFFFF")),
        BorderBrush = primary ? new SolidColorBrush(Color.Parse("#FF6A95")) : ServersCardLine,
        Foreground = Brushes.White, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
    };

    // ------------------------------------------------------------------ o mod no port

    private enum SixmReady { WrongPort, PortMissing, NotInstalled, Off, Ready }

    private static ExtraMods.Mod SixmMod => ExtraMods.All.First(m => m.Id == Sixm.ModId);

    private SixmReady SixmState(string port)
    {
        if (!Sixm.Runs(port)) return SixmReady.WrongPort;
        if (PreviewMode) return _demoSixmInstalled ? SixmReady.Ready : SixmReady.NotInstalled;
        if (ExtraModsFolders(port) is not { } f) return SixmReady.PortMissing;
        try
        {
            if (!ExtraMods.Installed(f).TryGetValue(Sixm.ModId, out var r)) return SixmReady.NotInstalled;
            if (r.Off) return SixmReady.Off;
            return ExtraMods.Complete(SixmMod, port, f) ? SixmReady.Ready : SixmReady.NotInstalled;
        }
        catch { return SixmReady.NotInstalled; }
    }

    private bool _demoSixmInstalled;

    private string SixmVersion(string port)
    {
        if (PreviewMode) return "p11.189";
        try { return ExtraModsFolders(port) is { } f && ExtraMods.Installed(f).TryGetValue(Sixm.ModId, out var r) ? r.Version : ""; }
        catch { return ""; }
    }

    private void ServersSay(string text, IBrush brush)
    {
        _serversNote = text;
        _serversNoteBrush = brush;
        if (ServersOverlay.IsVisible) RenderServers();
    }

    private async Task InstallSixmAsync(string port)
    {
        if (_serversBusy || PreviewMode || !ServersUnlocked) return;
        if (SaveBackups.GameRunning()) { ServersSay(T("Feche o jogo antes."), Yellow); return; }
        if (UpdateBusy) { ServersSay(T("Espere terminar o que está rodando."), Yellow); return; }
        if (ExtraModsFolders(port) is not { } folders) { RenderServers(); return; }
        _serversBusy = true;
        try
        {
            // como na página MODS: um mod mexe no jogo por dentro, o save vai para o backup antes
            if (SaveFolderOf(port) is { } save && await Task.Run(() => SaveBackups.HasSomething(save)))
            {
                ServersSay(T("Guardando uma cópia do seu save..."), Yellow);
                var dest = SaveDest;
                await Task.Run(() => SaveBackups.Create(save, dest, auto: false, label: "antes do sixm "));
            }
            ServersSay(F("Baixando o {0}...", "sixm"), Yellow);
            var progress = Throttle(new Progress<(long done, long total)>(p =>
            {
                if (_serversBusy && p.total > 0 && p.done < p.total) { _serversNote = F("Baixando o {0}...", "sixm") + $" {p.done * 100 / p.total}%"; RenderServers(); }
            }));
            var tag = await ExtraMods.DownloadAndInstallAsync(SixmMod, port, folders, progress, _cts.Token);
            _extraModsLatest[Sixm.ModId + "|" + port] = tag;
            _serversBusy = false;
            ServersSay(F("✓ sixm instalado no {0}. Agora é só escolher um servidor.", PortName(port)), Green);
        }
        catch (Exception ex) { _serversBusy = false; ServersSay(F("Não deu certo: {0}", ex.Message), Red); }
        finally { _serversBusy = false; }
    }

    private async Task EnableSixmAsync(string port)
    {
        if (_serversBusy || PreviewMode || !ServersUnlocked) return;
        if (SaveBackups.GameRunning()) { ServersSay(T("Feche o jogo antes."), Yellow); return; }
        if (ExtraModsFolders(port) is not { } folders) { RenderServers(); return; }
        _serversBusy = true;
        try
        {
            await Task.Run(() => ExtraMods.SetEnabled(Sixm.ModId, folders, on: true));
            _serversBusy = false;
            ServersSay(T("✓ sixm ligado."), Green);
        }
        catch (Exception ex) { _serversBusy = false; ServersSay(F("Não deu certo: {0}", ex.Message), Red); }
        finally { _serversBusy = false; }
    }

    /// <summary>
    /// ENTRAR: com o jogo aberto, pede para entrar (Sixm.RequestJoin); fechado, abre pelo JOGAR (com o LARP_CONTROL) e
    /// pede para clicar de novo quando estiver no modo livre: o sixm só entra num servidor com o jogo carregado.
    /// </summary>
    private async Task JoinServerAsync(SixmServer server)
    {
        if (_serversBusy || !ServersUnlocked) return;
        var port = PortKey;
        var state = SixmState(port);
        if (state != SixmReady.Ready)
        {
            ServersSay(state == SixmReady.WrongPort ? T("Escolha um port do larp primeiro (acima).") : T("Instale o sixm primeiro (acima)."), Yellow);
            return;
        }
        if (PreviewMode) return;
        if (SaveBackups.GameRunning())
        {
            try
            {
                Sixm.RequestJoin(server);
                _sixmJoined = server.Fingerprint.ToLowerInvariant(); // conta como "do launcher" nesse servidor enquanto o jogo estiver aberto
                _ = PingOnlineAsync();
                ServersSay(F("Pedido enviado: o jogo vai entrar no \"{0}\". Se nada acontecer em alguns segundos, aperte F8 no jogo e escolha o servidor por lá (o jogo precisa ter sido aberto pelo launcher com o sixm ligado).", server.Name), Green);
            }
            catch (Exception ex) { ServersSay(F("Não deu certo: {0}", ex.Message), Red); }
            return;
        }
        if (!_primaryIsPlay || UpdateBusy)
        {
            ServersSay(T("Abra o jogo pelo JOGAR (na página do port) e volte aqui com ele aberto."), Yellow);
            return;
        }
        ServersSay(F("Abrindo o jogo... Quando estiver no modo livre, volte aqui e clique ENTRAR no \"{0}\" de novo (ou aperte F8 no jogo).", server.Name), Yellow);
        CloseAllPanels();
        ShowPortView();
        await LaunchAsync();
    }

    /// <summary>O servidor do sixm em que a pessoa pediu para entrar pelo ENTRAR (o certificado), enquanto o jogo está aberto.</summary>
    private string? _sixmJoined;

    /// <summary>
    /// O servidor do sixm em que a pessoa está, para o painel: o que o sixm gravou ao entrar com este jogo aberto (pelo
    /// ENTRAR, pelo F8 ou voltando sozinho ao último), senão o pedido pelo ENTRAR.
    /// </summary>
    private string? SixmServerNow()
    {
        if (PreviewMode || !Sixm.Runs(PortKey)) return _sixmJoined;
        var since = _gameSeenAt == default ? DateTime.Now : _gameSeenAt;
        string? home = null;
        try { home = PortDataDir(); } catch { }
        return Sixm.JoinedSince(since, home, _sixmServers) ?? _sixmJoined;
    }

    /// <summary>Quantos do launcher estão nesse servidor agora (a conta do servidor do launcher).</summary>
    private int LauncherIn(SixmServer s) =>
        (_lastOnline?.Servers is { Count: > 0 } live ? live : _demoLauncherServers) is { } map && map.TryGetValue(s.Fingerprint, out var n) ? n : 0;

    private Dictionary<string, int>? _demoLauncherServers;

    /// <summary>O cartão do sixm apareceu pela primeira vez nesta visita: fica até fechar a página.</summary>
    private bool _sixmIntroThisVisit;

    private static bool SameServers(Dictionary<string, int>? a, Dictionary<string, int>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a is null || b is null || a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value));

    // ------------------------------------------------------------------ prévia

    /// <summary>"servidores" (o em breve) e "servidoreslista" (liberado, com o sixm instalado no Donnie Alpha).</summary>
    private void DemoServers(string state)
    {
        var list = state is "servidoreslista" or "servidoresdireto";
        _settings.SixmIntroSeen = state == "servidoresdireto"; // "servidoresdireto": depois da primeira vez, sem o cartão do sixm
        if (list) _iaLaunch.Set(new IaProxyStatus(true, [], 20, 60, Lancado: true), DateTime.UtcNow);
        _demoSixmInstalled = list;
        ApplyIaGate();
        _sixmServers = Sixm.Parse("""
            {"servers":[
             {"name":"SixM Official EU 24/7 (Free Roam)","description":"Hosted and maintained by the official SixM team.","tags":["eu","freeroam","official"],"players":["a","b","c","d","e","f","g","h","i"],"max_players":64,"fingerprint":"87cf312a68986f640e94ab7e7492be70cbb672bd84565e1627abd5ab4dc2735d","version":11,"join":"203.0.113.10:30120"},
             {"name":"Cidade RP Brasil","description":"Polícia, gangues e empregos. Whitelist aberta.","tags":["rp","br","freeroam"],"players":["Rafa","Joana","Lucas","Pedro","Ana"],"max_players":32,"fingerprint":"9e0596d9620b66c74938b89d1e691c030f942bddcabbc1424472df02a6e49ca4","version":11,"join":"203.0.113.20:30120"},
             {"name":"saiukia's streets (story mode)","description":"","tags":["story"],"players":["x","y","z","w"],"max_players":8,"fingerprint":"9e0596d9620b66c74938b89d1e691c030f942bddcabbc1424472df02a6e49ca4","version":11,"join":"203.0.113.30:30120"},
             {"name":"Tel-Aviv","description":"","tags":[],"players":["p","q","r"],"max_players":3,"fingerprint":"e19e5d1fa4ef1d3baf67264ffca96e4b80bf44acca5d9167beb20afa9a2d046b","version":11,"join":"203.0.113.40:30120"},
             {"name":"SixM Official NZ 24/7 (free roam)","description":"The first public sixm server: free roam, fists, shared cars.","tags":["freeroam","official","fight"],"players":["j"],"max_players":60,"fingerprint":"5aff897ad9d5935bf9c01a90d6fc2095878475bb28a8d3b83f0ffe9d9762b240","version":11,"join":"203.0.113.50:50538"}
            ]}
            """);
        _sixmAt = DateTime.UtcNow;
        // quantos do launcher: 3 no primeiro servidor e 1 no segundo
        var demo = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (_sixmServers.Count > 0) demo[_sixmServers[0].Fingerprint] = 3;
        if (_sixmServers.Count > 1) demo[_sixmServers[1].Fingerprint] = 1;
        _demoLauncherServers = demo; // a prévia troca as contas do online depois; esta fica
        DemoLibrary(collapsed: false); // o menu aberto, para aparecer o item com o selo
        OpenPage(ServersOverlay, OpenServers);
    }
}
