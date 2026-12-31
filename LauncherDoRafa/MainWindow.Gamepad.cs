using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace LauncherDoRafa;

/// <summary>
/// O launcher inteiro no controle (como a tela de um console):
///   direcional / analógico esquerdo  anda entre os botões e opções (a seleção fica em destaque)
///   A  escolhe · B  volta (fecha a janela de cima) · analógico direito  rola
///   na tela principal: ☰ Start  JOGAR · Y  CONFIGURAR · X  VERSÕES · ⧉ View  PASTAS · LB/RB  troca o port
///   numa lista (ComboBox): A abre, direcional escolhe, A confirma, B fecha
/// A legenda dos botões aparece embaixo quando o controle é usado e some quando o mouse mexe.
/// Só lê o controle com a janela do launcher na frente (com o jogo aberto, o controle é só do jogo).
/// </summary>
public partial class MainWindow
{
    private readonly Gamepad _pad = new();
    private DispatcherTimer? _padNavTimer;
    private DateTime _padUsedAt;
    private ComboBox? _padCombo;
    /// <summary>Onde estava a seleção na tela principal antes de abrir uma janela de cima (o B volta para lá).</summary>
    private Control? _padMainFocus;

    /// <summary>Botões que o controle não alcança (minimizar, maximizar, fechar: um A sem querer fecharia o launcher).</summary>
    private static readonly HashSet<string> PadSkip = ["MinBtn", "MaxBtn", "CloseBtn"];

    /// <summary>A ajuda do controle (o clique no ícone verde lá em cima): cada botão e o que ele faz no launcher.</summary>
    private void BuildPadHelp()
    {
        PadHelpList.Children.Clear();
        PadHelpList.Children.Add(new TextBlock { Text = T("CONTROLE CONECTADO"), FontSize = 10, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = new SolidColorBrush(Color.Parse("#3DDC97")) });
        PadHelpList.Children.Add(new TextBlock { Text = T("Dá para usar o launcher inteiro pelo controle, como num console:"), FontSize = 11.5, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        (string Key, string What)[] rows =
        [
            (T("Direcional"), T("anda entre os botões (o escolhido fica em destaque)")),
            ("A", T("escolhe / aperta")),
            ("B", T("volta e fecha a tela de cima")),
            ("Start", T("JOGAR (segure 1 s: modo TV)")),
            ("Y", T("configurações do port")),
            ("X", T("versões")),
            ("LB  RB", T("troca de port")),
            ("LT", T("menu do port (⋯)")),
            ("View", T("configurações do launcher")),
            (T("Analógico direito"), T("rola a tela")),
        ];
        foreach (var (key0, what) in rows)
        {
            var key = PsGlyphs ? PsKey(key0) : key0;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            g.Children.Add(new Border
            {
                MinWidth = 46, Padding = new Thickness(7, 2), CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 10, 0),
                Background = new SolidColorBrush(Color.Parse("#22FFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")), BorderThickness = new Thickness(1),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Child = new TextBlock { Text = key, FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center },
            });
            var t = new TextBlock { Text = what, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#D7D0E3")), TextWrapping = TextWrapping.Wrap, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            PadHelpList.Children.Add(g);
        }
        PadHelpList.Children.Add(new TextBlock { Text = T("Com o jogo aberto, o controle é só do jogo. A legenda dos botões aparece embaixo enquanto você usa o controle."), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
    }

    private void SetupGamepad()
    {
        BuildPadHelp();
        _padNavTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Input, (_, _) => PollPad());
        _padNavTimer.Start();
        PointerMoved += (_, _) =>
        {
            if (PadHints.IsVisible && !_settings.TvMode && DateTime.UtcNow - _padUsedAt > TimeSpan.FromSeconds(1)) PadHints.IsVisible = false; // no modo TV fica
        };
        Activated += (_, _) => { _pad.Reset(); _startPending = false; }; // voltou do jogo: o botão que estava apertado lá não vale aqui
    }

    private bool? _padWasConnected;

    private void PollPad()
    {
        if (!IsVisible || _inBackground || QuietMode.Active || !IsActive) return;
        var (pressed, scroll) = _pad.Poll();
        // o controle ligou ou desligou: o ícone verde lá em cima e, quando liga, a legenda dos botões por uns segundos
        if (_padWasConnected != _pad.Connected)
        {
            var first = _padWasConnected is not null;
            _padWasConnected = _pad.Connected;
            PadBtn.IsVisible = _pad.Connected;
            if (_pad.Connected && first) { _padUsedAt = DateTime.UtcNow; ShowPadHints(); }
        }
        CheckPadKind(); // da Sony: a legenda com ✕ ○ □ △
        if (scroll != 0) PadScroll(scroll);
        foreach (var b in pressed) OnPad(b);
        StartTick(); // ☰: tocar = JOGAR, segurar 1 s = modo TV
    }

    private void OnPad(PadButton b)
    {
        _padUsedAt = DateTime.UtcNow;
        if (IntroOverlay.IsVisible) { EndIntro(); return; }

        // uma lista aberta pelo controle: o direcional escolhe, A confirma, B fecha
        if (_padCombo is { IsDropDownOpen: true } combo)
        {
            if (b is PadButton.Up or PadButton.Down)
            {
                var was = combo.SelectedIndex;
                combo.SelectedIndex = Math.Clamp(combo.SelectedIndex + (b == PadButton.Down ? 1 : -1), 0, Math.Max(0, combo.ItemCount - 1));
                if (combo.SelectedIndex != was) NavSound.Play(NavSound.Kind.Move);
            }
            else if (b is PadButton.A or PadButton.B)
            {
                NavSound.Play(b == PadButton.A ? NavSound.Kind.Select : NavSound.Kind.Back);
                combo.IsDropDownOpen = false;
                combo.Focus(NavigationMethod.Directional);
                _padCombo = null;
            }
            ShowPadHints();
            return;
        }
        _padCombo = null;
        // o teclado na tela aberto: X apaga, Y espaço, Start e B fecham (o resto anda e escolhe as teclas)
        if (PadKeyboardButton(b)) { NavSound.Play(b == PadButton.A ? NavSound.Kind.Select : b == PadButton.B ? NavSound.Kind.Back : NavSound.Kind.Move); ShowPadHints(); return; }
        // ☰ espera: soltar logo é JOGAR, segurar 1 segundo liga ou desliga o modo TV (StartTick)
        if (b == PadButton.Start) { StartPressed(); ShowPadHints(); return; }

        var layer = PadLayer();
        var main = layer == DesignRoot;
        if (main) _padMainFocus = PadFocused(layer) ?? _padMainFocus;
        var focusBefore = PadFocused(layer);
        var sliderBefore = (focusBefore as Slider)?.Value;
        switch (b)
        {
            case PadButton.Up or PadButton.Down or PadButton.Left or PadButton.Right:
                PadMove(layer, b);
                break;
            case PadButton.A:
                if (PadFocused(layer) is { } focused) PadActivate(focused);
                else PadMove(layer, PadButton.Down); // nada escolhido ainda: escolhe o principal
                break;
            case PadButton.B:
                PadBack();
                break;
            case PadButton.Y when main:
                if (LibraryShown) ShowPortView(); // o CONFIGURAR é do port (a engrenagem lá em cima saiu: repetia)
                OpenSettings();
                break;
            case PadButton.X when main && VersionsBtn.IsEffectivelyVisible:
                PadActivate(VersionsBtn);
                break;
            case PadButton.LT when main:
                PadOpenPortMenu(PadFocused(layer));
                break;
            case PadButton.View when main:
                PadActivate(NavFoldersBtn);
                break;
            case PadButton.LB or PadButton.RB when main:
                PadSwitchPort(b == PadButton.RB ? 1 : -1);
                break;
            case PadButton.LB or PadButton.RB:
                PadScroll(b == PadButton.LB ? 8 : -8); // numa janela de cima: rola uma página
                break;
        }
        PadSound(b, layer, focusBefore, sliderBefore);
        // abriu uma janela de cima (ou um menu): já escolhe a primeira opção dela
        var after = PadLayer();
        if (after != layer && after != DesignRoot)
            Dispatcher.UIThread.Post(() => { var l = PadLayer(); if (PadFocused(l) is null) PadMove(l, PadButton.Down); }, DispatcherPriority.Background);
        ShowPadHints();
    }

    /// <summary>
    /// O sonzinho de cada botão (NavSound): o tique só quando a seleção andou mesmo (no fim de uma fileira, parado, não
    /// toca), o plim ao confirmar e o de voltar no B.
    /// </summary>
    private void PadSound(PadButton b, Control layer, Control? focusBefore, double? sliderBefore)
    {
        switch (b)
        {
            case PadButton.Up or PadButton.Down or PadButton.Left or PadButton.Right:
                var now = PadFocused(PadLayer());
                if (now is not null && (now != focusBefore || now is Slider s && s.Value != sliderBefore)) NavSound.Play(NavSound.Kind.Move);
                break;
            case PadButton.A:
                NavSound.Play(focusBefore is not null ? NavSound.Kind.Select : NavSound.Kind.Move); // sem nada escolhido, o A só escolhe o principal
                break;
            case PadButton.X or PadButton.Y or PadButton.View or PadButton.LT when layer == DesignRoot:
                NavSound.Play(NavSound.Kind.Select);
                break;
            case PadButton.B:
                NavSound.Play(NavSound.Kind.Back);
                break;
            case PadButton.LB or PadButton.RB when layer == DesignRoot:
                NavSound.Play(NavSound.Kind.Move);
                break;
        }
    }

    /// <summary>A camada em que o controle mexe: a janela de cima aberta (a mais da frente), o menu de idioma, ou a tela principal.</summary>
    private Control PadLayer()
    {
        if (LanguageBtn.Flyout is Flyout { IsOpen: true, Content: Control menu }) return menu;
        if (_cardMenu is { IsOpen: true, Content: Control portMenu }) return portMenu;
        if (ModDetailOverlay.IsVisible && ExtraModsOverlay.IsVisible) return ModDetailOverlay; // os detalhes de um mod, dentro da página MODS
        return DesignRoot.Children.OfType<Control>()
                   .LastOrDefault(c => c.IsVisible && c.Name is { } n && n.EndsWith("Overlay", StringComparison.Ordinal) && n != "IntroOverlay")
               ?? DesignRoot;
    }

    /// <summary>O que dá para escolher na camada: botões, listas e caixas de marcar, visíveis e ligados.</summary>
    private static List<Control> PadTargets(Control layer) =>
        layer.GetVisualDescendants().OfType<Control>()
            .Where(c => (c is Button or ComboBox or ToggleSwitch or Slider or TextBox || PadActions.TryGetValue(c, out _))
                        && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.Focusable
                        && !(c.Name is { } n && PadSkip.Contains(n))
                        && c.FindAncestorOfType<ScrollBar>() is null
                        && c.Bounds.Width > 0 && c.Bounds.Height > 0)
            .ToList();

    private Control? PadFocused(Control layer)
    {
        var f = FocusManager?.GetFocusedElement() as Control;
        while (f is not null && f is not (Button or ComboBox or ToggleSwitch or Slider or TextBox) && !PadActions.TryGetValue(f, out _)) f = f.GetVisualParent() as Control;
        return f is not null && f.GetVisualAncestors().Contains(layer) && f.IsEffectivelyVisible ? f : null;
    }

    private static Point? Center(Control c, Visual root) =>
        c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), root);

    /// <summary>
    /// Anda para o mais perto na direção apertada (o que está mais à frente nela e mais alinhado). Sem nada escolhido:
    /// escolhe o principal da camada (JOGAR na tela principal; numa janela de cima, o primeiro que não é o ✕).
    /// </summary>
    private void PadMove(Control layer, PadButton dir)
    {
        var targets = PadTargets(layer);
        if (targets.Count == 0) return;
        var current = PadFocused(layer);
        if (current is null)
        {
            PadFocus(layer == DesignRoot && LibraryShown && ContinuePlayBtn.IsEffectivelyEnabled ? ContinuePlayBtn
                : layer == DesignRoot && PrimaryBtn.IsEffectivelyVisible && PrimaryBtn.IsEffectivelyEnabled ? PrimaryBtn : PadDefault(targets, layer));
            return;
        }
        // um controle deslizante escolhido: esquerda e direita mudam o valor (para cima e para baixo saem dele)
        if (current is Slider slider && dir is PadButton.Left or PadButton.Right)
        {
            var step = slider.SmallChange > 0 ? slider.SmallChange : (slider.Maximum - slider.Minimum) / 20;
            slider.Value = Math.Clamp(slider.Value + (dir == PadButton.Right ? step : -step), slider.Minimum, slider.Maximum);
            return;
        }
        if (Center(current, layer) is not { } from) return;
        // tela principal: a barra lateral (os ports) é uma coluna à parte. Para cima e para baixo fica na mesma coluna;
        // para a esquerda, do lado do jogo, entra no port escolhido; para a direita, da barra lateral, volta ao JOGAR.
        if (layer == DesignRoot)
        {
            var inSide = InSidebar(current);
            // do banner para baixo: entra nos cartões pelo de cima (a pasta do jogo)
            if (dir == PadButton.Down && !inSide && current.GetVisualAncestors().Contains(HeroContent) && ChangeFolderBtn.IsEffectivelyVisible
                && ChangeFolderBtn.IsEffectivelyEnabled && targets.Contains(ChangeFolderBtn))
            {
                PadFocus(ChangeFolderBtn);
                return;
            }
            if (dir is PadButton.Up or PadButton.Down)
            {
                var same = targets.Where(t => t == current || InSidebar(t) == inSide).ToList();
                if (same.Count > 1) targets = same;
            }
            else if (dir == PadButton.Right && inSide)
            {
                // na mesma linha da barra lateral ainda tem algo à direita (a engrenagem → a versão → o recolher): vai nele
                var sameRow = targets.Where(t => t != current && InSidebar(t) && Center(t, layer) is { } p && Math.Abs(p.Y - from.Y) < 14 && p.X > from.X + 4)
                                     .OrderBy(t => Center(t, layer)!.Value.X).FirstOrDefault();
                if (sameRow is not null)
                {
                    PadFocus(sameRow);
                    return;
                }
                var main = LibraryShown ? (Control)ContinuePlayBtn : PrimaryBtn;
                if (main.IsEffectivelyVisible && main.IsEffectivelyEnabled && targets.Contains(main))
                {
                    PadFocus(main);
                    return;
                }
            }
        }
        // dentro de uma lista com rolagem: fica nela enquanto houver o que escolher naquela direção (só sai no fim)
        var list = current.FindAncestorOfType<ScrollViewer>();
        // ...quando o próximo dela está fora da tela (é preciso rolar até ele). Um que já aparece disputa com o resto da
        // tela pela distância: antes o para cima da tela do port ia para um item da lista lá do outro lado e nunca chegava
        // nas abas JOGAR/CONFIGURAR/MODS em cima
        var inList = list is null ? null : Nearest(list);
        var anywhere = Nearest(null);
        var best = inList is not null && (anywhere is null || !InView(inList, list!)) ? inList : anywhere ?? inList;
        // nada bem naquela direção (para cima ou para baixo): a linha mais perto dela, mesmo que de lado (a sensibilidade do
        // mouse, à direita e acima das abas do truekeys, ficava de fora)
        if (best is null && dir is PadButton.Up or PadButton.Down) best = Nearest(null, wide: true);
        if (best is null && layer == DesignRoot && dir == PadButton.Left && !InSidebar(current))
            best = SelectedPortButton(); // não tem mais nada à esquerda: entra na lista dos ports, no escolhido
        else if (best is not null && layer == DesignRoot && dir == PadButton.Left && !InSidebar(current) && InSidebar(best))
            best = SelectedPortButton() ?? best; // entra sempre pelo port escolhido
        if (best is not null) PadFocus(best);

        Control? Nearest(ScrollViewer? only, bool wide = false)
        {
            Control? found = null;
            var bestScore = double.MaxValue;
            foreach (var t in targets)
            {
                var tList = t.FindAncestorOfType<ScrollViewer>();
                if (t == current || (only is not null && tList != only) || Center(t, layer) is not { } to) continue;
                // um item de outra lista, escondido fora da parte visível dela, não conta (descia do recolher para um port
                // escondido da lista lateral, e não para a engrenagem logo abaixo)
                if (tList is not null && tList != list && !PartlyInView(t, tList)) continue;
                double dx = to.X - from.X, dy = to.Y - from.Y;
                var ahead = dir switch { PadButton.Down => dy, PadButton.Up => -dy, PadButton.Right => dx, _ => -dx };
                var side = dir is PadButton.Up or PadButton.Down ? Math.Abs(dx) : Math.Abs(dy);
                if (ahead <= 4 || (!wide && side > ahead * 3 + 60)) continue; // só o que está mesmo naquela direção
                // para os lados, ficar na mesma linha pesa mais (no rodapé das teclas, o ← ia para uma tecla do desenho
                // em vez da sensibilidade do mouse, logo ao lado)
                var score = wide ? ahead * 4 + side : ahead + side * (dir is PadButton.Left or PadButton.Right ? 4 : 2.2);
                if (score < bestScore) { bestScore = score; found = t; }
            }
            return found;
        }
    }

    /// <summary>Se o item aparece inteiro na parte visível da lista (sem precisar rolar).</summary>
    private static bool InView(Control c, ScrollViewer list) =>
        c.TranslatePoint(default, list) is { } p && p.Y >= -1 && p.Y + c.Bounds.Height <= list.Viewport.Height + 1;

    private static bool PartlyInView(Control c, ScrollViewer list) =>
        c.TranslatePoint(default, list) is { } p && p.Y + c.Bounds.Height > 1 && p.Y < list.Viewport.Height - 1;

    private bool InSidebar(Control c) => c.GetVisualAncestors().Contains(Sidebar);

    private Button? SelectedPortButton() =>
        new[] { VendorNvidiaBtn, VendorSixmoonBtn, VendorDonnieBtn, VendorAlphaBtn, VendorDarnerBtn, VendorFoxhoundBtn, VendorAmdBtn, VendorVamdBtn, VendorCoolFoxBtn, VendorMandyBtn, VendorJaxeNvBtn, VendorScarlettBtn, VendorReVictoryBtn, VendorOldWolfBtn, VendorBelobugBtn, VendorReviveBtn, VendorBogdyBtn, VendorLarpBtn, VendorLarpAmdBtn, VendorLarpIceBtn, VendorLarpDilihBtn, VendorVodkaBtn, VendorVodkaContBtn, VendorTequilaBtn, VendorClancyBtn, VendorGellhornBtn, VendorSherexBtn, VendorWhiskeyBtn, VendorVodkaRdnaBtn, VendorKovakBtn, VendorYotikzBtn, VendorPalmlineBtn, VendorLarpMbBtn, VendorKelvaroqBtn, VendorRadeonCityBtn, VendorCoop4Btn, VendorSixmoon3Btn, VendorSandBarBtn, VendorMiniViBtn, VendorTuringBtn, VendorLeilaBtn, VendorWhipAmdBtn, VendorWhipNvBtn, VendorXmemBtn, VendorLarpXmemBtn, VendorPengVinBtn }
            .FirstOrDefault(b => b.Classes.Contains("selected") && b.IsEffectivelyVisible);

    private static Control PadDefault(List<Control> targets, Visual layer) =>
        targets.Where(t => t.Name?.EndsWith("CloseBtn", StringComparison.Ordinal) != true)
               .OrderBy(t => Center(t, layer)?.Y ?? 0).ThenBy(t => Center(t, layer)?.X ?? 0)
               .FirstOrDefault() ?? targets[0];

    private static void PadFocus(Control c)
    {
        c.Focus(NavigationMethod.Directional); // com destaque (o :focus-visible dos estilos)
        c.BringIntoView();                     // dentro de uma lista comprida, rola até ele
        // uma capa das fileiras da biblioteca: a fileira inteira aparece (com o título em cima), não só a capa
        if (c.FindAncestorOfType<ScrollViewer>() is { } shelf && shelf.Classes.Contains("shelf") && shelf.Parent is Control whole) whole.BringIntoView();
    }

    /// <summary>A: o mesmo que clicar (botão), abrir (lista) ou marcar (caixa de marcar).</summary>
    private void PadActivate(Control c)
    {
        if (!c.IsEffectivelyEnabled || !c.IsEffectivelyVisible) return;
        switch (c)
        {
            case TextBox tb: // o controle não digita: abre o teclado na tela para esta caixa
                tb.Focus(NavigationMethod.Directional);
                OpenPadKeyboard(tb);
                break;
            case ComboBox cb:
                _padCombo = cb;
                cb.IsDropDownOpen = true;
                break;
            case ToggleSwitch ts:
                ts.IsChecked = !(ts.IsChecked ?? false);
                break;
            case ToggleButton tb: // CheckBox e companhia
                tb.IsChecked = !(tb.IsChecked ?? false);
                tb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                break;
            case not Button when PadActions.TryGetValue(c, out var act): // uma área clicável que não é botão (PadClickable)
                act();
                break;
            case Button btn:
                if (btn.Flyout is { } fly)
                {
                    fly.ShowAt(btn);
                    Dispatcher.UIThread.Post(() => PadMove(PadLayer(), PadButton.Down), DispatcherPriority.Background);
                }
                else if (btn.Command is { } cmd && cmd.CanExecute(btn.CommandParameter)) cmd.Execute(btn.CommandParameter);
                else btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                break;
        }
    }

    /// <summary>
    /// LT: o menu de opções (o "⋯" e o botão direito do mouse) do port escolhido: o da lista ao lado, o card da
    /// biblioteca, ou o port aberto. Sem isto, arquivar, fixar a versão, abrir a pasta e desinstalar só davam com o mouse.
    /// </summary>
    private void PadOpenPortMenu(Control? focused)
    {
        if (focused is Button { Tag: string libPort } libCard && libCard.Classes.Contains("libcard"))
        {
            OpenCardMenu(libCard, libPort, PlacementMode.BottomEdgeAlignedLeft);
            return;
        }
        var side = focused is Button fb ? _cards.FirstOrDefault(c => ReferenceEquals(c.Value.Button, fb)) : default;
        var port = side.Key ?? (LibraryShown ? null : PortKey);
        if (port is null) return;
        if (side.Key is not null) // o AMD (beta e Alpha) divide o botão
            port = port == Donnie.Key && IsDonnieAmd ? Donnie.AmdKey : port == Larp.AlphaKey && IsAlphaAmd ? Larp.AlphaAmdKey : port;
        var anchor = side.Value?.Button ?? SelectedPortButton() ?? (Control)PrimaryBtn;
        OpenCardMenu(anchor, port, PlacementMode.RightEdgeAlignedTop);
    }

    /// <summary>O que o A (e o Enter) faz nas áreas clicáveis que não são botões: ver <see cref="PadClickable"/>.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, Action> PadActions = new();

    /// <summary>
    /// Uma área que só o clique do mouse abria (o cartão de um vídeo, a caixa dos prints do relato, a última partida...)
    /// passa a valer também para o controle e o teclado: entra na navegação do direcional e do Tab, ganha o contorno
    /// amarelo quando escolhida, e o A (ou Enter / Espaço) faz o mesmo que o clique.
    /// </summary>
    internal static void PadClickable(Control c, Action act)
    {
        c.Focusable = true;
        c.FocusAdorner = new Avalonia.Controls.Templates.FuncTemplate<Control>(() => new Border
        {
            BorderBrush = new SolidColorBrush(Color.Parse("#FFD166")), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8), Margin = new Thickness(-3),
        });
        PadActions.AddOrUpdate(c, act);
        c.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space) || !ReferenceEquals(e.Source, c)) return;
            e.Handled = true;
            act();
        };
    }

    /// <summary>B: fecha o menu de idioma ou a janela de cima (o mesmo que o Esc do teclado).</summary>
    private void PadBack()
    {
        if (LanguageBtn.Flyout is { IsOpen: true } fly) { fly.Hide(); LanguageBtn.Focus(NavigationMethod.Directional); return; }
        if (_cardMenu is { IsOpen: true } portMenu)
        {
            portMenu.Hide();
            if (_cardMenuAnchor is { IsEffectivelyVisible: true } anchor) anchor.Focus(NavigationMethod.Directional);
            return;
        }
        if (PadLayer() == DesignRoot)
        {
            if (!LibraryShown) { ShowLibrary(); Dispatcher.UIThread.Post(() => PadFocus(ContinuePlayBtn), DispatcherPriority.Background); } // B na tela do port: volta à biblioteca
            return;
        }
        RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape, Source = this });
        Dispatcher.UIThread.Post(() =>
        {
            // voltou para a tela principal: a seleção volta para onde estava antes de abrir a janela
            var layer = PadLayer();
            if (layer == DesignRoot && _padMainFocus is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } back) PadFocus(back);
            else if (PadFocused(layer) is null) PadMove(layer, PadButton.Down);
        }, DispatcherPriority.Background);
    }

    /// <summary>Analógico direito (ou LB/RB numa janela de cima): rola a lista em que está a seleção, ou a primeira da camada.</summary>
    private void PadScroll(double amount)
    {
        var layer = PadLayer();
        var sv = PadFocused(layer)?.FindAncestorOfType<ScrollViewer>()
                 ?? layer.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(s => s.IsEffectivelyVisible && s.Extent.Height > s.Viewport.Height);
        if (sv is null) return;
        var y = Math.Clamp(sv.Offset.Y - amount * 22, 0, Math.Max(0, sv.Extent.Height - sv.Viewport.Height));
        sv.Offset = new Vector(sv.Offset.X, y);
        _padUsedAt = DateTime.UtcNow;
    }

    /// <summary>LB/RB na tela principal: o port anterior ou o próximo (NVIDIA, AMD, SIXMOON, COOL FOX).</summary>
    private void PadSwitchPort(int step)
    {
        // na ordem em que aparecem na barra lateral (do mais estável para o menos)
        var ports = RankedPorts().Where(_cards.ContainsKey).Select(p => _cards[p].Button).ToArray();
        if (ports.Length == 0) return;
        var now = Array.FindIndex(ports, p => p.Classes.Contains("selected"));
        var next = ports[((now < 0 ? 0 : now) + step + ports.Length) % ports.Length];
        PadActivate(next);
        PadFocus(next);
    }

    /// <summary>Para a prévia e os testes: aperta botões como se viessem do controle. Devolve o nome do que ficou escolhido.</summary>
    public string DemoPad(params PadButton[] presses)
    {
        foreach (var p in presses)
        {
            OnPad(p);
            Dispatcher.UIThread.RunJobs();
        }
        var f = PadFocused(PadLayer());
        return f is null ? "(nada)" : f.Name ?? (f as ContentControl)?.Content?.ToString() ?? f.GetType().Name;
    }

    /// <summary>
    /// Para a verificação da prévia (--check-pad): na tela aberta agora, anda com o direcional a partir do que o controle
    /// escolhe primeiro, em todas as direções, e devolve o que dá para escolher na tela e mesmo assim nenhum caminho
    /// alcança, mais as caixas de texto (o controle não digita). Também confere se o B fecha a janela de cima.
    /// </summary>
    public (int Total, List<string> Unreachable, List<string> TextBoxes, bool BackOk) PadAudit()
    {
        void Settle() { for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); UpdateLayout(); } }
        Settle();
        var layer = PadLayer();
        var texts = layer.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible && t.IsEffectivelyEnabled && t.Bounds.Width > 0).Select(PadName).ToList();
        if (PadTargets(layer).Count == 0) return (0, [], texts, true);
        if (PadFocused(layer) is null) PadMove(layer, PadButton.Down);
        Settle();
        if (Environment.GetEnvironmentVariable("LAUNCHERDORAFA_PADDEBUG") == "1")
            foreach (var t in PadTargets(layer)) Console.WriteLine($"  alvo {PadName(t)} {Center(t, layer)} {t.FindAncestorOfType<ScrollViewer>()?.Name}");
        var seen = new HashSet<Control>();
        var queue = new Queue<Control>();
        if (PadFocused(layer) is { } first) { seen.Add(first); queue.Enqueue(first); }
        while (queue.Count > 0 && seen.Count < 600)
        {
            var node = queue.Dequeue();
            foreach (var dir in new[] { PadButton.Up, PadButton.Down, PadButton.Left, PadButton.Right })
            {
                if (node is Slider && dir is PadButton.Left or PadButton.Right) continue; // muda o valor, não anda
                if (!node.IsEffectivelyVisible || PadLayer() != layer) break;
                // a rolagem volta ao topo e desce só até o item (quem chega nele vindo de cima)
                foreach (var sv in layer.GetVisualDescendants().OfType<ScrollViewer>()) sv.Offset = default;
                Settle();
                PadFocus(node);
                Settle();
                PadMove(layer, dir);
                Settle();
                if (PadFocused(layer) is { } got && seen.Add(got)) queue.Enqueue(got);
                if (Environment.GetEnvironmentVariable("LAUNCHERDORAFA_PADDEBUG") == "1") Console.WriteLine($"  {PadName(node)} {dir} -> {(PadFocused(layer) is { } g ? PadName(g) : "-")}");
            }
        }
        var missing = PadTargets(layer).Where(t => !seen.Contains(t)).Select(PadName).ToList();
        var total = PadTargets(layer).Count;
        var backOk = true;
        if (layer != DesignRoot)
        {
            PadBack();
            Settle();
            backOk = PadLayer() != layer;
        }
        return (total, missing, texts, backOk);
    }

    private static string PadName(Control c)
    {
        if (c.Name is { Length: > 0 } n) return n;
        if (c is ContentControl { Content: string s }) return "\"" + s + "\"";
        var text = c.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
        return c.GetType().Name + (text is null ? "" : " \"" + (text.Length > 40 ? text[..40] + "…" : text) + "\"");
    }

    // ------------------------------------------------------------------ legenda dos botões

    private string _padHintsFor = "";

    /// <summary>A legenda embaixo (o que cada botão faz agora). Muda conforme a tela: principal, janela de cima, lista aberta.</summary>
    private void ShowPadHints()
    {
        var layer = PadLayer();
        var kind = _padCombo is { IsDropDownOpen: true } ? "combo" : PadKeyboardOpen ? "keyboard" : layer == DesignRoot ? "main" : "overlay";
        if (kind != _padHintsFor)
        {
            _padHintsFor = kind;
            PadHintsList.Children.Clear();
            var hints = kind switch
            {
                "keyboard" => new[] { ("A", T("Tecla"), "#5DC21E"), ("X", T("Apagar"), "#2F8FFF"), ("Y", T("Espaço"), "#F5C400"), ("☰", T("Pronto"), "#FFFFFF"), ("B", T("Fechar"), "#E63946") },
                "combo" => new[] { ("✥", T("Escolher"), "#FFFFFF"), ("A", T("Confirmar"), "#5DC21E"), ("B", T("Fechar"), "#E63946") },
                "main" => new[] { ("A", T("Escolher"), "#5DC21E"), ("☰", T("Jogar"), "#FFFFFF"), ("Y", T("Configurar"), "#F5C400"),
                                  ("X", T("Versões"), "#2F8FFF"), ("LT", T("Opções"), "#FFFFFF"), ("⧉", T("Pastas"), "#FFFFFF"), ("LB RB", T("Port"), "#FFFFFF") },
                _ => new[] { ("A", T("Escolher"), "#5DC21E"), ("B", T("Voltar"), "#E63946"), ("RS", T("Rolar"), "#FFFFFF") },
            };
            foreach (var (key, label, color) in hints)
            {
                var (k, c) = Glyph(key, color); // os símbolos do PlayStation, com um controle da Sony
                PadHintsList.Children.Add(PadHint(k, label, c));
            }
            if (kind == "main") PadHintsList.Children.Add(PadHint(T("segure ☰"), _settings.TvMode ? T("Sair do modo TV") : T("Modo TV"), "#FFFFFF"));
        }
        PadHints.IsVisible = true;
    }

    private static Control PadHint(string key, string label, string color)
    {
        var chip = new Border
        {
            MinWidth = 18, Height = 18, CornerRadius = new CornerRadius(9), Padding = new Thickness(key.Length > 1 ? 6 : 0, 0),
            Background = new SolidColorBrush(Color.Parse(color), 0.18), BorderBrush = new SolidColorBrush(Color.Parse(color)), BorderThickness = new Thickness(1.2),
            Child = new TextBlock
            {
                Text = key, FontSize = key.Length > 1 ? 8.5 : 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(color)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(chip);
        row.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#E6FFFFFF")), VerticalAlignment = VerticalAlignment.Center });
        return row;
    }
}
