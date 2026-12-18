using Avalonia;
using Avalonia.Controls;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// v4.6.0 (pedido do Rafa, 18/12, olhando o RecompLauncher; só a ideia, nenhum código dele):
///  - a primeira abertura como a de um console novo: os passos com "PASSO 2 DE 6", os pontinhos e o VOLTAR; o passo
///    novo "Como você vai jogar?" (na mesa ou na TV com controle) e o "Tudo pronto" no fim, com o port escolhido;
///  - o modo TV: tela cheia, tudo maior, a legenda dos botões sempre embaixo; segurar ☰ por 1 segundo liga e desliga;
///  - a legenda com os símbolos do controle de PlayStation (✕ ○ □ △) quando um controle da Sony está conectado.
/// </summary>
public partial class MainWindow
{
    // ------------------------------------------------------------------ símbolos do controle

    private bool _padSony;
    private DateTime _padSonyCheck;

    /// <summary>A legenda usa os símbolos do PlayStation (escolhido, ou no automático com um controle da Sony ligado).</summary>
    private bool PsGlyphs => _settings.PadGlyphs == "ps" || (_settings.PadGlyphs == "" && _padSony);

    /// <summary>O nome de um botão (ou vários separados por espaço) no controle de PlayStation.</summary>
    public static string PsKey(string key) => string.Join(' ', key.Split(' ').Select(k => k switch
    {
        "A" => "✕", "B" => "○", "X" => "□", "Y" => "△", "LB" => "L1", "RB" => "R1", "LT" => "L2", "RT" => "R2", "RS" => "R", "LS" => "L",
        "Start" => "Options", "View" => "Create", _ => k,
    }));

    /// <summary>A cor do símbolo: os do PlayStation têm as cores deles (✕ azul, ○ vermelho, □ rosa, △ verde).</summary>
    private static string PsColor(string key, string xboxColor) => key switch
    {
        "A" => "#7EB6FF", "B" => "#FF6B6B", "X" => "#F48FB1", "Y" => "#3DDC97", _ => xboxColor,
    };

    private (string Key, string Color) Glyph(string key, string color) => PsGlyphs ? (PsKey(key), PsColor(key, color)) : (key, color);

    /// <summary>De vez em quando (com o controle ligado), confere se é um da Sony: a legenda troca os símbolos sozinha.</summary>
    private void CheckPadKind()
    {
        if (!_pad.Connected || DateTime.UtcNow < _padSonyCheck) return;
        _padSonyCheck = DateTime.UtcNow.AddSeconds(5);
        var sony = Gamepad.SonyConnected();
        if (sony == _padSony) return;
        _padSony = sony;
        RefreshPadGlyphs();
    }

    private void RefreshPadGlyphs()
    {
        _padHintsFor = ""; // a legenda se monta de novo
        BuildPadHelp();
        if (PadHints.IsVisible) ShowPadHints();
    }

    private void InitPadGlyphsCombo()
    {
        (string Value, string Label)[] options = [("", T("Automático")), ("xbox", "Xbox (A B X Y)"), ("ps", "PlayStation (✕ ○ □ △)")];
        ConfigPadGlyphsCombo.ItemsSource = options.Select(o => o.Label).ToList();
        ConfigPadGlyphsCombo.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => o.Value == _settings.PadGlyphs));
        ConfigPadGlyphsCombo.SelectionChanged += (_, _) =>
        {
            if (ConfigPadGlyphsCombo.SelectedIndex is var i && (i < 0 || options[i].Value == _settings.PadGlyphs)) return;
            _settings.PadGlyphs = options[i].Value;
            _settings.Save();
            RefreshPadGlyphs();
        };
        NavSound.Enabled = _settings.NavSounds;
        ConfigNavSoundToggle.IsChecked = _settings.NavSounds;
        ConfigNavSoundToggle.IsCheckedChanged += (_, _) =>
        {
            if (ConfigNavSoundToggle.IsChecked == true == _settings.NavSounds) return;
            _settings.NavSounds = NavSound.Enabled = ConfigNavSoundToggle.IsChecked == true;
            _settings.Save();
            NavSound.Play(NavSound.Kind.Select); // ligou: já ouve como fica
        };
        ConfigTvToggle.IsChecked = _settings.TvMode;
        ConfigTvToggle.IsCheckedChanged += (_, _) =>
        {
            if (ConfigTvToggle.IsChecked == true != _settings.TvMode) SetTvMode(ConfigTvToggle.IsChecked == true);
        };
    }

    // ------------------------------------------------------------------ ☰: tocar = JOGAR, segurar 1 s = modo TV

    private bool _startPending;
    private DateTime _startAt;
    private static readonly TimeSpan StartHold = TimeSpan.FromSeconds(1);

    /// <summary>O ☰ foi apertado: espera soltar (JOGAR) ou dar 1 segundo segurando (modo TV).</summary>
    private void StartPressed()
    {
        _startPending = true;
        _startAt = DateTime.UtcNow;
    }

    /// <summary>A cada leitura do controle: o ☰ que estava esperando virou toque ou segurada.</summary>
    private void StartTick()
    {
        if (!_startPending) return;
        if (!_pad.IsHeld(PadButton.Start))
        {
            _startPending = false;
            StartTapped();
        }
        else if (DateTime.UtcNow - _startAt >= StartHold)
        {
            _startPending = false;
            NavSound.Play(NavSound.Kind.Select);
            SetTvMode(!_settings.TvMode);
        }
    }

    /// <summary>Um toque no ☰: JOGAR na tela principal; numa janela de cima, nada (como antes).</summary>
    private void StartTapped()
    {
        if (PadLayer() != DesignRoot) return;
        NavSound.Play(NavSound.Kind.Select);
        PadActivate(LibraryShown ? ContinuePlayBtn : PrimaryBtn);
        ShowPadHints();
    }

    // ------------------------------------------------------------------ modo TV

    private void SetTvMode(bool on)
    {
        _settings.TvMode = on;
        // no modo TV a biblioteca fica em fileiras, como num console (se a pessoa não tinha escolhido outra ordem)
        if (on && _settings.LibrarySort == "") { _settings.LibrarySort = "fileiras"; BuildLibrarySort(); if (LibraryShown) BuildLibrary(); }
        _settings.Save();
        ConfigTvToggle.IsChecked = on;
        ApplyTvMode();
        if (!PreviewMode)
            SetStatus(on ? T("Modo TV ligado: tela cheia e tudo maior. Segure ☰ no controle por 1 segundo para voltar.")
                         : T("Modo TV desligado. Segure ☰ no controle por 1 segundo para ligar de novo."), Green);
    }

    private void ApplyTvMode()
    {
        if (_settings.TvMode) WindowState = WindowState.FullScreen;
        else if (WindowState == WindowState.FullScreen) WindowState = _settings.WindowMode == "maximized" ? WindowState.Maximized : WindowState.Normal;
        FitDesign();
        _padHintsFor = ""; // a legenda troca o "Modo TV" pelo "Sair do modo TV"
        if (_settings.TvMode) ShowPadHints();
        else if (!_pad.Connected) PadHints.IsVisible = false;
    }

    // ------------------------------------------------------------------ passos da primeira abertura

    private List<string>? _wizard;
    private bool _readyShown;
    private bool _playStyleTv;

    /// <summary>
    /// Os passos desta primeira abertura, na ordem (contados uma vez, para o "PASSO 2 DE 6" não mudar no meio): o aviso,
    /// onde instalar, os atalhos, como jogar, os ports e o "Tudo pronto".
    /// </summary>
    private List<string> WizardSteps() => _wizard ??= WizardPlan(
        Installer.Drives().Count > 0, Shortcuts.Supported, !(AllPorts.Any(p => !IsTopKey(p) && IsPortInstalled(p)) || AllPorts.Length < 4));

    public static List<string> WizardPlan(bool install, bool shortcuts, bool ports) =>
        ["notice", .. install ? new[] { "install" } : [], .. shortcuts ? new[] { "shortcuts" } : [], "play", .. ports ? new[] { "ports" } : [], "ready"];

    /// <summary>A faixa de cima de cada passo: "PASSO 2 DE 6", os pontinhos e o VOLTAR. Fora da primeira abertura, some.</summary>
    private void WizardStrip(ContentControl host, string step, bool firstTime = true)
    {
        var steps = _firstRunSession && firstTime ? WizardSteps() : [];
        var index = steps.IndexOf(step);
        host.IsVisible = index >= 0;
        if (index < 0) { host.Content = null; return; }
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < steps.Count; i++)
            dots.Children.Add(new Border
            {
                Width = i == index ? 22 : 7, Height = 7, CornerRadius = new CornerRadius(3.5),
                Background = new SolidColorBrush(Color.Parse(i == index ? "#FF2A6D" : i < index ? "#99FF6A95" : "#33FFFFFF")),
            });
        grid.Children.Add(dots);
        var label = new TextBlock
        {
            Text = F("PASSO {0} DE {1}", index + 1, steps.Count), FontSize = 9.5, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2,
            Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
        };
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        if (index > 0)
        {
            var back = new Button { Content = T("‹ VOLTAR"), Classes = { "link" }, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
            back.Click += (_, _) => WizardBack(step);
            Grid.SetColumn(back, 2);
            grid.Children.Add(back);
        }
        host.Content = grid;
    }

    /// <summary>VOLTAR: fecha este passo e abre o anterior de novo (ele é perguntado outra vez).</summary>
    private void WizardBack(string step)
    {
        if (_installing) return;
        var steps = WizardSteps();
        var index = steps.IndexOf(step);
        if (index <= 0) return;
        foreach (var o in new Control[] { NoticeOverlay, InstallOverlay, ShortcutsOverlay, PlayStyleOverlay, PickPortsOverlay, ReadyOverlay }) o.IsVisible = false;
        switch (steps[index - 1])
        {
            case "notice": _settings.NoticeSeen = false; break;
            case "install": _settings.InstallAsked = false; break;
            case "shortcuts": _settings.ShortcutsAsked = false; break;
            case "play": _settings.PlayStyleAsked = false; break;
            case "ports": _settings.PortsPicked = false; break;
        }
        _readyShown = false;
        _settings.Save();
        NextOnboardingStep();
    }

    /// <summary>Esc (ou o B) num passo da primeira abertura que tem VOLTAR: volta um passo. true = voltou.</summary>
    private bool WizardEsc()
    {
        foreach (var (overlay, host, step) in new (Control, ContentControl, string)[]
                 {
                     (InstallOverlay, InstallWizard, "install"), (ShortcutsOverlay, ShortcutsWizard, "shortcuts"), (PlayStyleOverlay, PlayStyleWizard, "play"),
                     (PickPortsOverlay, PickPortsWizard, "ports"), (ReadyOverlay, ReadyWizard, "ready"),
                 })
            if (overlay.IsVisible && host.IsVisible && WizardSteps().IndexOf(step) > 0)
            {
                WizardBack(step);
                return true;
            }
        return false;
    }

    /// <summary>"Como você vai jogar?": só na primeira abertura. true = abriu.</summary>
    private bool OfferPlayStyle()
    {
        if (_settings.PlayStyleAsked || !_firstRunSession) return false;
        _playStyleTv = _settings.TvMode || _pad.Connected; // com um controle ligado, já vem na TV
        PlayStyleNote.Text = _pad.Connected ? T("Controle conectado.") : "";
        BuildPlayStyle();
        WizardStrip(PlayStyleWizard, "play");
        PlayStyleOverlay.IsVisible = true;
        return true;
    }

    private void InitPlayStyle()
    {
        PlayStyleDoneBtn.Click += (_, _) => ClosePlayStyle();
        ReadyBtn.Click += (_, _) => CloseReady();
    }

    private void BuildPlayStyle()
    {
        PlayStyleChoices.Children.Clear();
        PlayStyleChoices.Children.Add(PlayStyleCard(false, T("NA MESA"), T("Mouse e teclado, com a janela do launcher como sempre."),
            "M3,4 L21,4 A1,1 0 0 1 22,5 L22,15 A1,1 0 0 1 21,16 L3,16 A1,1 0 0 1 2,15 L2,5 A1,1 0 0 1 3,4 Z M8,20 L16,20 M12,16 L12,20"));
        PlayStyleChoices.Children.Add(PlayStyleCard(true, T("NA TV, COM CONTROLE"), T("Tela cheia, tudo maior e a legenda dos botões sempre embaixo. Dá para fazer tudo pelo controle."),
            "M6,11 L10,11 M8,9 L8,13 M15,12 L15.01,12 M18,10 L18.01,10 M17.32,5 L6.68,5 A4,4 0 0 0 2.7,8.59 C2.68,8.74 2.67,8.88 2.65,9.02 C2.57,9.69 2,14.46 2,16 A3,3 0 0 0 5,19 C6,19 6.5,18.5 7,18 L8.41,16.59 A2,2 0 0 1 9.83,16 L14.17,16 A2,2 0 0 1 15.59,16.59 L17,18 C17.5,18.5 18,19 19,19 A3,3 0 0 0 22,16 C22,14.46 21.43,9.69 21.35,9.02 C21.33,8.88 21.32,8.74 21.3,8.59 A4,4 0 0 0 17.32,5 Z"));
    }

    private Button PlayStyleCard(bool tv, string title, string text, string icon)
    {
        var chosen = _playStyleTv == tv;
        var body = new StackPanel { Spacing = 6, Margin = new Thickness(16, 16, 16, 14) };
        body.Children.Add(new Path
        {
            Data = Geometry.Parse(icon), Width = 40, Height = 40, Stretch = Stretch.Uniform, StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            Stroke = new SolidColorBrush(Color.Parse(chosen ? "#FF6A95" : "#B3ABC2")), HorizontalAlignment = HorizontalAlignment.Left,
        });
        body.Children.Add(new TextBlock { Text = title, FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 24, Foreground = Brushes.White });
        body.Children.Add(new TextBlock { Text = text, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#C9C1D6")), TextWrapping = TextWrapping.Wrap });
        var b = new Button
        {
            Content = body, Padding = new Thickness(0), CornerRadius = new CornerRadius(14), MinHeight = 150,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top,
            Margin = new Thickness(tv ? 6 : 0, 0, tv ? 0 : 6, 0),
        };
        b.Classes.Add("preset");
        if (chosen) b.Classes.Add("chosen");
        b.Click += (_, _) =>
        {
            _playStyleTv = tv;
            BuildPlayStyle();
            // o controle continua no cartão escolhido
            Dispatcher.UIThread.Post(() => PlayStyleChoices.Children.OfType<Button>().ElementAtOrDefault(tv ? 1 : 0)?.Focus(NavigationMethod.Directional), DispatcherPriority.Background);
        };
        return b;
    }

    private void ClosePlayStyle()
    {
        PlayStyleOverlay.IsVisible = false;
        _settings.PlayStyleAsked = true;
        _settings.Save();
        if (_playStyleTv != _settings.TvMode) SetTvMode(_playStyleTv);
        NextOnboardingStep();
    }

    /// <summary>O "Tudo pronto" do fim da primeira abertura. true = abriu.</summary>
    private bool OfferReady()
    {
        if (!_firstRunSession || _readyShown) return false;
        _readyShown = true;
        var port = _settings.Gpu;
        var name = InfoOf(port).Name;
        ReadyArt.Source = (IsDonnieKey(port) ? DonnieCover() : PortThumbFor(port, 480)) ?? Cover();
        ReadyTitle.Text = F("{0} TE ESPERA", name.ToUpper(Tr.Culture));
        ReadyList.Children.Clear();
        void Row(string text)
        {
            var g = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            g.Children.Add(new Path
            {
                Data = Geometry.Parse("M20,6 L9,17 L4,12"), Width = 13, Height = 13, Stretch = Stretch.Uniform, StrokeThickness = 2.4,
                StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Stroke = new SolidColorBrush(Color.Parse("#3DDC97")), VerticalAlignment = VerticalAlignment.Center,
            });
            g.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxWidth = 330, VerticalAlignment = VerticalAlignment.Center });
            ReadyList.Children.Add(g);
        }
        Row(port == RecommendedPort() ? F("{0}: o que menos cai na sua placa", name) : F("Começa pelo {0}", name));
        if (_settings.InstallDir is { Length: > 0 } dir) Row(F("Tudo instalado em {0}", dir));
        Row(_settings.TvMode ? T("Na TV, com controle (segure ☰ por 1 segundo para trocar)") : T("Na mesa, com mouse e teclado"));
        if (_settings.WantedPorts.Count > 0) Row(F("{0} ports no menu, mais o Donnie", _settings.WantedPorts.Count));
        ReadyNote.Text = IsPortInstalled(port) ? "" : T("Falta só baixar o port: é o botão grande na tela dele.");
        WizardStrip(ReadyWizard, "ready");
        ReadyOverlay.IsVisible = true;
        return true;
    }

    private void CloseReady()
    {
        ReadyOverlay.IsVisible = false;
        ShowPortView();
        // o controle já fica no botão grande do port (INSTALAR ou JOGAR)
        Dispatcher.UIThread.Post(() => { if (PrimaryBtn.IsEffectivelyVisible && PrimaryBtn.IsEffectivelyEnabled) PrimaryBtn.Focus(NavigationMethod.Directional); }, DispatcherPriority.Background);
    }
}
