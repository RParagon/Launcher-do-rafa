using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// AJUDA: o assistente de IA dentro do launcher. Ele lê (os logs dos ports, a pasta do jogo, o PC, a checagem do SEU PC
/// ESTÁ PRONTO? e as opções) pelas ferramentas de leitura (IaHost, que usa o mesmo código do resto do launcher) e
/// sugere correções como botões: cada botão roda o fluxo normal do launcher, com as confirmações de sempre. A IA
/// nunca faz nada sozinha.
///
/// Lançamento (IaLaunch): até o servidor dizer "lancado" (IA_LANCADO=1), a AJUDA mostra o "em breve" (BuildIaTeaser) e
/// somem a aba do assistente nas Configurações e os "Perguntar à IA" (ApplyIaGate). O resto fica igual, pronto.
///
/// Provedores: o do Launcher do Rafa (grátis, pelo servidor do launcher, sem configurar), a chave grátis da pessoa
/// (OpenRouter, Groq, Gemini), um modelo no PC (Ollama, LM Studio) ou um endereço próprio. As chaves ficam cifradas.
/// </summary>
public partial class MainWindow
{
    private static readonly IaClient IaHttp = new();
    private IaSession _iaSession = new();
    private CancellationTokenSource? _iaCts;
    private bool _iaBusy;
    private IaKeyStore? _iaKeyStore;
    private IaKeyStore IaKeys => _iaKeyStore ??= new IaKeyStore(_settings.IaKeys, IaKeyStore.DefaultProtector);
    private readonly Dictionary<string, List<IaModel>> _iaModelLists = new();
    /// <summary>A conversa em texto (para o Copiar e o Mandar como report): quem falou e o quê.</summary>
    private readonly List<(string Who, string Text)> _iaTranscript = [];
    private readonly List<IaAction> _iaSuggested = [];
    /// <summary>O texto que ficou esperando o consentimento (mandado assim que a pessoa aceitar).</summary>
    private string? _iaPending;
    private TextBlock? _iaThinking;
    private bool _iaFilling;
    private readonly IaLaunchState _iaLaunch = new();
    private Task? _iaLaunchCheck;

    /// <summary>A liberação local para testar antes do lançamento (settings.json, launcher.json ou LAUNCHERDORAFA_IA=1).</summary>
    private bool IaOverrideOn => IaLaunch.Released || IaLaunch.Override(_settings.IaPreviewUnlocked, _cfg.IaPreviewUnlocked, Environment.GetEnvironmentVariable(IaLaunch.EnvVar));

    /// <summary>A AJUDA mostra o assistente (lançado no servidor ou liberado aqui); senão, o "em breve".</summary>
    private bool IaUnlocked => IaLaunch.Unlocked(_iaLaunch.Launched, IaOverrideOn, !IaProviderNow.Proxy);

    private IaProvider IaProviderNow => IaProviders.Get(_settings.IaProvider is { Length: > 0 } p ? p : IaProviders.RafaId);

    private IaEndpoint IaEndpointFor(IaProvider p) => new(p,
        p.Id == IaProviders.CustomId ? _settings.IaCustomUrl.Trim() : p.BaseUrl,
        p.NeedsKey || p.Id == IaProviders.CustomId ? IaKeys.Get(p.Id) : null,
        IaClient.PickModel(p, _settings.IaModels.GetValueOrDefault(p.Id), _iaModelLists.GetValueOrDefault(p.Id)));

    private IaContext IaContextNow => new(_settings.InstallId, AppInfo.Version.ToString(3), Tr.Lang, _cfg.OnlineUrl);

    private void InitIa()
    {
        IaKeys.RegisterAll(); // as chaves guardadas saem de qualquer texto que vai para fora (os relatórios de erro também)
        NavIaBtn.Click += (_, _) => OpenIa();
        IaInput.Watermark = T("Conte o que está acontecendo (Enter envia, Shift+Enter pula linha)"); // o Tr.Apply não traduz a marca d'água
        IaSendBtn.Click += async (_, _) => await IaSendAsync(IaInput.Text ?? "");
        IaCancelBtn.Click += (_, _) => _iaCts?.Cancel();
        IaInput.AddHandler(KeyDownEvent, async (_, e) =>
        {
            // Enter envia; Shift+Enter pula linha
            if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
            e.Handled = true;
            await IaSendAsync(IaInput.Text ?? "");
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        IaNewBtn.Click += (_, _) => IaNewConversation();
        IaCopyBtn.Click += async (_, _) => await IaCopyAsync();
        IaReportBtn.Click += (_, _) => IaSendAsReport();
        IaConfigLink.Click += (_, _) => OpenIaConfig();
        IaPrivacyLink.Click += (_, _) => ShowIaConsent(info: true);
        IaProviderBox.SelectionChanged += (_, _) =>
        {
            if (_iaFilling || IaProviderBox.SelectedIndex < 0) return;
            var p = IaProviders.All[IaProviderBox.SelectedIndex];
            if (p.Id == IaProviderNow.Id) return;
            _settings.IaProvider = p.Id;
            _settings.Save();
            RefreshIaSide();
            if (!IaConsented(p)) ShowIaConsent(info: false);
            else if (IaMissingSetup(p) is { } missing) AddIaNote(missing, link: true);
        };
        CrashAskIaBtn.Click += (_, _) =>
        {
            CrashOverlay.IsVisible = false;
            var diag = _diagnostic.Length > 2500 ? _diagnostic[..2500] + "…" : _diagnostic;
            OpenIa(F("O jogo fechou no {0}. O launcher disse: \"{1}\". O que eu faço?", PortName(PortKey), CrashCauseTitle.Text ?? "")
                   + (diag.Length > 0 ? "\n\n" + diag : ""));
        };
        ReportsAskIaBtn.Click += (_, _) =>
        {
            var text = (ReportText.Text ?? "").Trim();
            OpenIa(text.Length > 0 ? text : null);
        };
        ApplyIaGate();
        _ = RefreshIaLaunchAsync(); // ao abrir: o servidor diz se o assistente já foi lançado
    }

    // ------------------------------------------------------------------ lançamento (o "em breve")

    /// <summary>Pergunta ao servidor se o assistente foi lançado (com cache; sem internet = não lançado) e aplica.</summary>
    private Task RefreshIaLaunchAsync()
    {
        if (PreviewMode || !_iaLaunch.Stale(DateTime.UtcNow)) return Task.CompletedTask;
        if (!Online.Enabled(_cfg)) { _iaLaunch.Set(null, DateTime.UtcNow); ApplyIaGate(); return Task.CompletedTask; }
        if (_iaLaunchCheck is { IsCompleted: false } running) return running;
        return _iaLaunchCheck = Check();

        async Task Check()
        {
            IaProxyStatus? st = null;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                st = await IaHttp.ProxyStatusAsync(_cfg.OnlineUrl, cts.Token);
            }
            catch { /* sem internet ou servidor fora do ar: não lançado */ }
            _iaLaunch.Set(st, DateTime.UtcNow);
            ApplyIaGate();
        }
    }

    /// <summary>O que muda com o lançamento: o selo EM BREVE, a aba das Configurações, os "Perguntar à IA" e a página.</summary>
    private void ApplyIaGate()
    {
        var on = IaUnlocked;
        IaSoonBadge.IsVisible = !on; // a bolinha: MainWindow.NewDots.cs
        ToolTip.SetTip(NavIaBtn, on ? T("Ajuda: o assistente de IA olha a pasta do jogo, os logs e o seu PC e sugere o que fazer")
                                    : T("Ajuda: o assistente de IA chega em breve"));
        CrashAskIaBtn.IsVisible = ReportsAskIaBtn.IsVisible = on;
        ApplyDlssNovoGate(); // o DLSS mais novo chega no mesmo lançamento
        ApplyServersGate(); // e os SERVIDORES (o sixm) também
        ApplyPlayersRankGate(); // e o ranking de jogadores
        ApplyNewDots(); // as bolinhas de novidade acendem com o lançamento
        var tab = IaLaunch.ConfigTabVisible(_iaLaunch.Launched, IaOverrideOn);
        if (FoldersTabIa.IsVisible != tab)
        {
            FoldersTabIa.IsVisible = tab;
            if (!tab && _foldersTab == "ia") _foldersTab = "geral";
            ApplyFoldersNav();
        }
        if (IaOverlay.IsVisible) ShowIaPageContent();
    }

    /// <summary>A AJUDA aberta: o assistente, ou o "em breve" enquanto não foi lançado.</summary>
    private void ShowIaPageContent()
    {
        var on = IaUnlocked;
        IaTeaser.IsVisible = !on;
        if (!on)
        {
            if (IaTeaserPanel.Children.Count == 0) BuildIaTeaser();
            return;
        }
        RefreshIaSide();
        if (IaList.Children.Count == 0) RenderIaWelcome();
        if (!IaConsented(IaProviderNow)) ShowIaConsent(info: false);
    }

    /// <summary>
    /// O "em breve": o que o assistente vai fazer, a privacidade e, enquanto isso, o suporte de sempre (REPORTAR e Discord).
    /// </summary>
    private void BuildIaTeaser()
    {
        var panel = IaTeaserPanel;
        panel.Children.Clear();
        var pink = Color.Parse("#FF6A95");

        var kicker = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        kicker.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#26FF2A6D")), BorderBrush = new SolidColorBrush(Color.Parse("#73FF6A95")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = T("EM BREVE"), FontSize = 10, FontWeight = FontWeight.Black, LetterSpacing = 1.2, Foreground = new SolidColorBrush(Color.Parse("#FF8AAE")) },
        });
        kicker.Children.Add(new TextBlock { Text = T("NOVO NA AJUDA"), FontSize = 10, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = IaMuted, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(kicker);

        var head = new StackPanel { Spacing = 4 };
        head.Children.Add(new TextBlock
        {
            Text = T("Assistente de IA — em breve"), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 44,
            Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, -4, 0, -4),
        });
        head.Children.Add(new TextBlock
        {
            Text = T("Um ajudante dentro do launcher que olha o problema com você e diz o que fazer, sem precisar entender de computador."),
            FontSize = 12.5, Foreground = IaText2, TextWrapping = TextWrapping.Wrap, LineHeight = 19,
        });
        panel.Children.Add(head);

        Border Icon(string data, Color c) => new()
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x4D, c.R, c.G, c.B)), BorderThickness = new Thickness(1),
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(data), Width = 16, Height = 16, Stretch = Stretch.Uniform, Stroke = new SolidColorBrush(c), StrokeThickness = 1.7,
                StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var features = new (string Icon, string Color, string Title, string Text)[]
        {
            ("M1,3 L6,3 L7.5,5 L15,5 L15,13 L1,13 Z M5,9 L11,9", "#FF6A95", T("Lê os logs e a pasta do jogo por você"), T("Nada de caçar arquivo: ele olha os logs dos ports, a pasta do jogo e o seu PC.")),
            ("M2,1 L14,1 C15.1,1 16,1.9 16,3 L16,10 C16,11.1 15.1,12 14,12 L7,12 L3,15.5 L3,12 L2,12 C0.9,12 0,11.1 0,10 L0,3 C0,1.9 0.9,1 2,1 Z M4,5 L12,5 M4,8 L9,8", "#9B8CFF", T("Explica o erro em palavras simples"), T("O que aconteceu, por quê e o que fazer, sem código estranho.")),
            ("M3,3 L13,3 C14.1,3 15,3.9 15,5 L15,11 C15,12.1 14.1,13 13,13 L3,13 C1.9,13 1,12.1 1,11 L1,5 C1,3.9 1.9,3 3,3 Z M5,8 L7,10 L11,6", "#7EF0BD", T("Sugere a correção como um botão"), T("Você confere e clica: nada muda sem a sua confirmação.")),
            ("M1,2 L15,2 L15,11 L1,11 Z M5,14.5 L11,14.5 M8,11 L8,14.5", "#FFD166", T("Funciona com IA grátis ou no seu PC"), T("A IA grátis do launcher, a sua chave grátis ou um modelo rodando no próprio PC.")),
        };
        var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 2, -10, -10) };
        foreach (var f in features)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,12,*") };
            row.Children.Add(Icon(f.Icon, Color.Parse(f.Color)));
            var texts = new StackPanel { Spacing = 3 };
            texts.Children.Add(new TextBlock { Text = f.Title, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            texts.Children.Add(new TextBlock { Text = f.Text, FontSize = 11, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap, LineHeight = 16 });
            Grid.SetColumn(texts, 2);
            row.Children.Add(texts);
            grid.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#17FFFFFF")), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12), Margin = new Thickness(0, 0, 10, 10), Child = row,
            });
        }
        panel.Children.Add(grid);

        var privacy = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,*") };
        privacy.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M4,7 L4,5 C4,2.8 5.8,1 8,1 C10.2,1 12,2.8 12,5 L12,7 M3,7 L13,7 L13,15 L3,15 Z M8,10 L8,12"), Width = 14, Height = 14, Stretch = Stretch.Uniform,
            Stroke = new SolidColorBrush(Color.Parse("#7EF0BD")), StrokeThickness = 1.7, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0),
        });
        var privacyText = new TextBlock { FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#B3ABC2")), TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        privacyText.Inlines!.Add(new Run(T("Privacidade:")) { FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#7EF0BD")) });
        privacyText.Inlines.Add(new Run(" " + T("nada do seu nome, e-mail ou chaves sai do PC. Da pasta do jogo ele vê só nomes e tamanhos, você vê tudo o que ele leu e escolhe quem responde.")));
        Grid.SetColumn(privacyText, 2);
        privacy.Children.Add(privacyText);
        panel.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#127EF0BD")), BorderBrush = new SolidColorBrush(Color.Parse("#337EF0BD")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10), Child = privacy,
        });

        // enquanto isso: o suporte de sempre
        var cta = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 2, 0, 0) };
        var meanwhile = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        meanwhile.Children.Add(new TextBlock { Text = T("ENQUANTO ISSO"), FontSize = 10, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = new SolidColorBrush(pink) });
        meanwhile.Children.Add(new TextBlock { Text = T("O suporte de sempre continua aqui: mande um report ou chame no Discord."), FontSize = 11.5, Foreground = IaText2, TextWrapping = TextWrapping.Wrap });
        cta.Children.Add(meanwhile);
        if (Online.Enabled(_cfg) || PreviewMode)
        {
            var report = new Button { Classes = { "mk1" }, Content = T("REPORTAR"), Height = 38, MinWidth = 110, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            report.Click += (_, _) => { OpenPage(ReportsOverlay, OpenReports); ShowReportsTab("new"); };
            Grid.SetColumn(report, 1);
            cta.Children.Add(report);
        }
        var discord = new Button { Classes = { "mk2" }, Content = "DISCORD", Height = 38, MinWidth = 100, VerticalAlignment = VerticalAlignment.Center };
        discord.Click += (_, _) => OpenUrl(_cfg.DiscordInvite);
        Grid.SetColumn(discord, 2);
        cta.Children.Add(discord);
        panel.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.Parse("#14FFFFFF")), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 14, 0, 0), Child = cta });
    }

    /// <summary>Abre a página AJUDA. <paramref name="prefill"/> vai para a caixa de texto (a pessoa confere e manda).</summary>
    private void OpenIa(string? prefill = null)
    {
        OpenPage(IaOverlay, () =>
        {
            IaOverlay.IsVisible = true;
            ShowIaPageContent();
        });
        _ = RefreshIaLaunchAsync(); // o cache venceu: pergunta de novo (lançou agora = troca o "em breve" pelo assistente)
        if (!IaUnlocked) return;
        if (prefill is { Length: > 0 })
        {
            IaInput.Text = prefill.Length > 4000 ? prefill[..4000] : prefill;
            IaInput.CaretIndex = IaInput.Text.Length;
        }
        Avalonia.Threading.Dispatcher.UIThread.Post(() => IaInput.Focus(), Avalonia.Threading.DispatcherPriority.Background);
    }

    private bool IaConsented(IaProvider p) => _settings.IaConsent.Contains(p.Id);

    /// <summary>O que falta para o provedor funcionar (a chave, o endereço). null = nada.</summary>
    private string? IaMissingSetup(IaProvider p) =>
        p.NeedsKey && !IaKeys.Has(p.Id) ? F("Falta a sua chave do {0}. Crie uma grátis e cole em Configurações > Assistente de IA.", p.Name)
        : p.Id == IaProviders.CustomId && _settings.IaCustomUrl.Trim().Length == 0 ? T("Falta o endereço do provedor personalizado em Configurações > Assistente de IA.")
        : p.Proxy && !Online.Enabled(_cfg) ? T("O assistente grátis precisa do servidor do launcher, que está desligado nesta instalação. Use a sua chave grátis ou um modelo no PC.")
        : null;

    private string IaProviderLabel(IaProvider p) => p.Id switch
    {
        IaProviders.RafaId => T("Launcher do Rafa (grátis)"),
        IaProviders.OllamaId => T("Ollama (no PC)"),
        IaProviders.LmStudioId => T("LM Studio (no PC)"),
        IaProviders.CustomId => T("Personalizado"),
        _ => F("{0} (sua chave)", p.Name),
    };

    private void RefreshIaSide()
    {
        _iaFilling = true;
        IaProviderBox.ItemsSource = IaProviders.All.Select(IaProviderLabel).ToList();
        IaProviderBox.SelectedIndex = Array.IndexOf(IaProviders.All, IaProviderNow);
        _iaFilling = false;
        var p = IaProviderNow;
        IaModelText.Text = p.Proxy
            ? (_iaSession.Model is { Length: > 0 } m ? F("Modelo: {0}", m) : T("O servidor escolhe um modelo grátis."))
            : IaEndpointFor(p).Model is { Length: > 0 } model ? F("Modelo: {0}", model) : T("Escolha o modelo em Configurar provedores.");
        IaModelText.Text += p.Local || IaEndpointFor(p).Local ? "\n" + T("Tudo fica neste PC.") : "";
        var quota = new List<string>();
        if (p.Proxy && _iaSession.RestanteHora is { } h) quota.Add(h == 1 ? T("resta 1 pergunta nesta hora") : F("restam {0} perguntas nesta hora", h));
        if (p.Proxy && _iaSession.RestanteDia is { } d) quota.Add(F("{0} hoje", d));
        IaQuotaText.Text = string.Join(" · ", quota);
        IaQuotaText.IsVisible = quota.Count > 0;
    }

    // ------------------------------------------------------------------ a conversa na tela

    private static readonly IBrush IaMuted = new SolidColorBrush(Color.Parse("#A79FB7"));
    private static readonly IBrush IaText2 = new SolidColorBrush(Color.Parse("#E6FFFFFF"));
    private const string IaMono = "Cascadia Mono, Consolas, monospace";

    private void IaScrollEnd() => Avalonia.Threading.Dispatcher.UIThread.Post(() => IaScroll.ScrollToEnd(), Avalonia.Threading.DispatcherPriority.Background);

    private void RenderIaWelcome()
    {
        IaList.Children.Clear();
        var box = new StackPanel { Spacing = 10, Margin = new Thickness(0, 6, 0, 0) };
        box.Children.Add(new TextBlock
        {
            Text = T("COMO POSSO AJUDAR?"), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 34,
            Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, -6),
        });
        box.Children.Add(new TextBlock
        {
            Text = T("Eu olho a pasta do jogo, os logs dos ports, o seu PC e as opções, e digo o que fazer. Quando der para corrigir pelo launcher, aparece um botão: nada muda sem você clicar."),
            FontSize = 12, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap, LineHeight = 18,
        });
        var chips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var q in new[] { T("O jogo fecha ao abrir"), T("Está travando / FPS baixo"), T("Qual port é melhor para meu PC?"), T("Conferir minha pasta do jogo") })
        {
            var chip = new Button { Classes = { "libfilter" }, Content = q, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6) };
            chip.Click += async (_, _) => await IaSendAsync(q);
            chips.Children.Add(chip);
        }
        box.Children.Add(chips);
        IaList.Children.Add(box);
    }

    /// <summary>Um balão: a pessoa à direita, a IA à esquerda (com negrito, listas e `código`).</summary>
    private void AddIaBubble(bool user, string text)
    {
        if (IaList.Children.Count == 1 && IaList.Children[0] is StackPanel { Margin.Top: 6 }) IaList.Children.Clear(); // sai a tela de boas-vindas
        _iaTranscript.Add((user ? T("Você") : T("IA"), text));
        var content = user
            ? new SelectableTextBlock { Text = text, FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, LineHeight = 18 }
            : (Control)IaMarkdown(text);
        IaList.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse(user ? "#38FF2A6D" : "#12FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse(user ? "#55FF2A6D" : "#14FFFFFF")), BorderThickness = new Thickness(1),
            CornerRadius = user ? new CornerRadius(14, 14, 4, 14) : new CornerRadius(14, 14, 14, 4),
            Padding = new Thickness(12, 9), MaxWidth = 470,
            HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = content,
        });
        IaScrollEnd();
    }

    /// <summary>
    /// Markdown simples: parágrafos, listas ("- ", "* ", "1. "), títulos (#) em negrito, **negrito** e `código`. O
    /// resto sai como texto.
    /// </summary>
    internal static Control IaMarkdown(string text)
    {
        var panel = new StackPanel { Spacing = 5 };
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Trim().Length == 0 || line.Trim().StartsWith("```", StringComparison.Ordinal)) continue;
            var m = Regex.Match(line, @"^\s*(?:([-*•])|(\d+)[.)])\s+(.*)$");
            var heading = Regex.Match(line, @"^\s*#{1,4}\s+(.*)$");
            var body = m.Success ? m.Groups[3].Value : heading.Success ? heading.Groups[1].Value : line.Trim();
            var tb = new SelectableTextBlock { FontSize = 12, Foreground = IaText2, TextWrapping = TextWrapping.Wrap, LineHeight = 18 };
            if (heading.Success) tb.FontWeight = FontWeight.Bold;
            foreach (Match part in Regex.Matches(body, @"\*\*(.+?)\*\*|`([^`]+)`|([^*`]+|[*`])"))
            {
                if (part.Groups[1].Success) tb.Inlines!.Add(new Run(part.Groups[1].Value) { FontWeight = FontWeight.Bold, Foreground = Brushes.White });
                else if (part.Groups[2].Success) tb.Inlines!.Add(new Run(part.Groups[2].Value) { FontFamily = new FontFamily(IaMono), Foreground = new SolidColorBrush(Color.Parse("#FFD166")) });
                else tb.Inlines!.Add(new Run(part.Value));
            }
            if (!m.Success) { panel.Children.Add(tb); continue; }
            var bullet = new TextBlock
            {
                Text = m.Groups[2].Success ? m.Groups[2].Value + "." : "•", FontSize = 12, FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#FF8AB0")), Margin = new Thickness(2, 0, 8, 0), MinWidth = 12,
            };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { bullet, tb } };
            Grid.SetColumn(tb, 1);
            panel.Children.Add(row);
        }
        return panel;
    }

    /// <summary>"Leu o log do larp (120 linhas)": clicar mostra exatamente o que foi mandado para a IA.</summary>
    private string IaToolLabel(string name, JsonObject args)
    {
        var portText = IaJson.Str(args, "port");
        var port = IaResolvePort(portText) ?? PortKey;
        var pname = PortName(port);
        return name switch
        {
            "info_pc" => T("Olhou a placa, a memória e o Windows"),
            "conferir_pc" => T("Rodou o SEU PC ESTÁ PRONTO?"),
            "ports_instalados" => T("Olhou os ports instalados"),
            "configuracoes_port" => F("Leu as opções do {0}", pname),
            "partidas_recentes" => portText is null ? T("Olhou as últimas partidas") : F("Olhou as últimas partidas do {0}", pname),
            "ler_log" => (IaJson.Str(args, "qual") ?? "jogo") switch
            {
                "precompilar" => F("Leu o log da pré-compilação do {0} ({1} linhas)", pname, IaLogLines(args)),
                "launcher" => F("Leu o log do launcher ({0} linhas)", IaLogLines(args)),
                _ => F("Leu o log do {0} ({1} linhas)", pname, IaLogLines(args)),
            },
            "pasta_jogo" => T("Olhou a pasta do jogo (nomes e tamanhos)"),
            "classificar_erro" => T("Procurou o erro no catálogo do launcher"),
            "versoes_port" => F("Olhou as versões do {0}", pname),
            "novidades" => T("Leu as novidades do launcher"),
            _ => name,
        };
    }

    private static int IaLogLines(JsonObject args) => Math.Clamp(IaJson.Int(args, "linhas") ?? 120, 10, 400);

    private void AddIaToolRow(string label, string sent)
    {
        var detail = new Border
        {
            IsVisible = false, Background = new SolidColorBrush(Color.Parse("#66000000")), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8), Margin = new Thickness(20, 4, 0, 0), MaxHeight = 180,
            Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content = new SelectableTextBlock { Text = sent, FontFamily = new FontFamily(IaMono), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#C8D6D6D6")), TextWrapping = TextWrapping.Wrap },
            },
        };
        var arrow = new TextBlock { Text = "▸", FontSize = 10, Foreground = IaMuted, VerticalAlignment = VerticalAlignment.Center };
        var head = new Button
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = new Cursor(StandardCursorType.Hand),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 7,
                Children =
                {
                    new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M6.5,1 A5.5,5.5 0 1 0 6.51,1 Z M10.5,10.5 L14,14"), Width = 11, Height = 11, Stretch = Stretch.Uniform, Stroke = IaMuted, StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = label, FontSize = 11, Foreground = IaMuted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
                    arrow,
                },
            },
        };
        ToolTip.SetTip(head, T("Ver exatamente o que foi mandado para a IA"));
        head.Click += (_, _) => { detail.IsVisible = !detail.IsVisible; arrow.Text = detail.IsVisible ? "▾" : "▸"; };
        IaList.Children.Add(new StackPanel { Spacing = 0, Children = { head, detail } });
        IaScrollEnd();
    }

    private void AddIaNote(string text, bool link = false)
    {
        var row = new StackPanel { Spacing = 4 };
        row.Children.Add(new TextBlock { Text = text, FontSize = 11, FontStyle = FontStyle.Italic, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap });
        if (link)
        {
            var b = new Button { Classes = { "mklk" }, Content = T("Configurar provedores"), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += (_, _) => OpenIaConfig();
            row.Children.Add(b);
        }
        IaList.Children.Add(row);
        IaScrollEnd();
    }

    /// <summary>O que o botão de uma sugestão faz, em uma linha ("Limpar o cache do larp").</summary>
    private string IaActionTitle(IaAction a)
    {
        var p = a.Port is { } k ? PortName(k) : PortName(PortKey);
        return a.Tipo switch
        {
            "limpar_cache" => F("Limpar o cache do {0}", p),
            "escolher_pasta" => T("Escolher a pasta do jogo"),
            "usar_pasta_jogo" => T("Usar a pasta do jogo"),
            "trocar_versao" => a.Detalhe is { } v ? F("Trocar o {0} para a {1}", p, v) : F("Escolher outra versão do {0}", p),
            "abrir_versoes" => F("Abrir as versões do {0}", p),
            "reinstalar_port" => F("Reinstalar o {0}", p),
            "abrir_pasta_port" => F("Abrir a pasta do {0}", p),
            "abrir_pasta_saves" => F("Abrir a pasta dos saves do {0}", p),
            "abrir_conferir_pc" => T("Abrir o SEU PC ESTÁ PRONTO?"),
            "abrir_configurar" => F("Abrir o CONFIGURAR do {0}", p),
            "abrir_teclas" => F("Abrir as TECLAS do {0}", p),
            "trocar_port" => F("Abrir o {0}", p),
            "mudar_opcao" => F("Mudar {0} para {1} no {2}", IaOptionLabel(a.Port, a.Chave!), IaValueLabel(a.Port, a.Chave!, a.Valor!), p),
            "abrir_link" => F("Abrir {0}", Uri.TryCreate(a.Detalhe, UriKind.Absolute, out var u) ? u.Host : a.Detalhe ?? ""),
            _ => a.Tipo,
        };
    }

    private VictoryOption? IaFindOption(string? port, string key) =>
        (port is null || port == PortKey) ? CurrentOptions.FirstOrDefault(o => o.Var.Equals(key, StringComparison.OrdinalIgnoreCase)) : null;

    private string IaOptionLabel(string? port, string key) => IaFindOption(port, key) is { } o ? T(o.Label) : key;

    private string IaValueLabel(string? port, string key, string value) =>
        IaFindOption(port, key) is { } o && IaValueIndex(o, value) is var i and >= 0 ? T(o.Values[i].Label) : value.Length == 0 ? T("o padrão") : value;

    private static int IaValueIndex(VictoryOption o, string value) =>
        Array.FindIndex(o.Values, v => v.Value.Equals(value, StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? i
        : Array.FindIndex(o.Values, v => v.Label.Equals(value, StringComparison.OrdinalIgnoreCase) || T(v.Label).Equals(value, StringComparison.OrdinalIgnoreCase));

    /// <summary>"A IA sugere": o que fazer, o porquê e o botão. O clique roda o fluxo normal do launcher.</summary>
    private void AddIaActionCard(IaAction a)
    {
        _iaSuggested.Add(a);
        _iaTranscript.Add((T("IA sugere"), IaActionTitle(a) + (a.Motivo.Length > 0 ? " — " + a.Motivo : "")));
        var go = new Button { Classes = { "mk1", "sm" }, Content = T("FAZER ISSO"), VerticalAlignment = VerticalAlignment.Center };
        var texts = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = T("A IA SUGERE"), FontSize = 9.5, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = new SolidColorBrush(Color.Parse("#FF6A95")) });
        texts.Children.Add(new TextBlock { Text = IaActionTitle(a), FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        if (a.Motivo.Length > 0) texts.Children.Add(new TextBlock { Text = a.Motivo, FontSize = 11, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap });
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { texts, go } };
        Grid.SetColumn(go, 1);
        go.Click += async (_, _) =>
        {
            go.IsEnabled = false;
            var result = await RunIaActionAsync(a);
            go.Content = result is null ? T("✓ FEITO") : T("TENTAR DE NOVO");
            go.IsEnabled = result is not null;
            if (result is not null) AddIaNote(result);
        };
        IaList.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1FFF2A6D")), BorderBrush = new SolidColorBrush(Color.Parse("#66FF2A6D")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10), MaxWidth = 470,
            HorizontalAlignment = HorizontalAlignment.Left, Child = row,
        });
        IaScrollEnd();
    }

    /// <summary>Um erro do provedor: o texto dele e, no limite, quando dá para tentar de novo e a chave grátis própria.</summary>
    private void AddIaError(IaError e)
    {
        var box = new StackPanel { Spacing = 5 };
        box.Children.Add(new TextBlock { Text = e.Message, FontSize = 12, Foreground = Yellow, TextWrapping = TextWrapping.Wrap });
        if (e.Code == "limite")
        {
            if (e.RetryAfter is { } wait && wait > TimeSpan.Zero)
                box.Children.Add(new TextBlock
                {
                    Text = wait < TimeSpan.FromMinutes(1) ? F("Dá para tentar de novo em {0} segundos.", Math.Ceiling(wait.TotalSeconds))
                        : wait < TimeSpan.FromHours(1) ? F("Dá para tentar de novo em {0} minutos.", Math.Ceiling(wait.TotalMinutes))
                        : F("Dá para tentar de novo às {0}.", DateTime.Now.Add(wait).ToString("HH:mm", Tr.Culture)),
                    FontSize = 11.5, Foreground = IaText2, TextWrapping = TextWrapping.Wrap,
                });
            if (IaProviderNow.Proxy)
                box.Children.Add(new TextBlock { Text = T("Para não esperar, use a sua própria chave grátis (OpenRouter, Groq ou Gemini) ou um modelo no PC: o limite fica só seu."), FontSize = 11.5, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap });
        }
        else if (e.Code == "rede" && IaEndpointFor(IaProviderNow).Local)
        {
            // o Ollama ou o LM Studio não respondeu: o passo a passo conferido, não só "confira se está aberto"
            var guide = new Button { Classes = { "mk2", "sm" }, Content = T("Passo a passo da IA no PC"), HorizontalAlignment = HorizontalAlignment.Left };
            guide.Click += (_, _) => AddIaLocalGuide();
            var cfg = new Button { Classes = { "mklk" }, Content = T("Configurar provedores"), HorizontalAlignment = HorizontalAlignment.Left };
            cfg.Click += (_, _) => OpenIaConfig();
            box.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { guide, cfg } });
        }
        else if (e.Code is "chave" or "modelo" or "rede" && !IaProviderNow.Proxy)
        {
            var b = new Button { Classes = { "mklk" }, Content = T("Configurar provedores"), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += (_, _) => OpenIaConfig();
            box.Children.Add(b);
        }
        else if (e.Code == "sem_ferramentas")
            box.Children.Add(new TextBlock { Text = T("Este modelo não aceita ferramentas. Tente de novo: o launcher manda um diagnóstico pronto."), FontSize = 11, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap });
        // o grátis do launcher não respondeu: sempre um caminho (de novo, IA no PC, chave própria, Discord)
        if (IaProviderNow.Proxy && e.Code is "provedor" or "rede" or "tempo" or "limite")
            box.Children.Add(IaWhatNow(e));
        IaList.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1AFFD166")), BorderBrush = new SolidColorBrush(Color.Parse("#55FFD166")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9), MaxWidth = 470, HorizontalAlignment = HorizontalAlignment.Left, Child = box,
        });
        IaScrollEnd();
    }

    private void SetIaBusy(bool busy)
    {
        _iaBusy = busy;
        IaSendBtn.IsVisible = !busy;
        IaCancelBtn.IsVisible = busy;
        if (!busy && _iaThinking is { } t) { IaList.Children.Remove(t); _iaThinking = null; }
    }

    private void SetIaThinking(string text)
    {
        if (_iaThinking is null)
        {
            _iaThinking = new TextBlock { FontSize = 11, FontStyle = FontStyle.Italic, Foreground = IaMuted };
            IaList.Children.Add(_iaThinking);
        }
        else { IaList.Children.Remove(_iaThinking); IaList.Children.Add(_iaThinking); } // sempre por último
        _iaThinking.Text = text;
        IaScrollEnd();
    }

    // ------------------------------------------------------------------ mandar

    private async Task IaSendAsync(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || _iaBusy) return;
        if (!IaUnlocked) { OpenIa(); return; } // ainda não lançado: o "em breve"
        if (!IaOverlay.IsVisible) OpenIa();
        var p = IaProviderNow;
        if (!IaConsented(p)) { _iaPending = text; ShowIaConsent(info: false); return; }
        if (IaMissingSetup(p) is { } missing) { AddIaNote(missing, link: true); return; }
        if (text.Length > 6000) text = text[..6000];
        _iaLastText = text;
        var historyBefore = _iaSession.History.Count;
        IaInput.Text = "";
        AddIaBubble(user: true, text);
        SetIaBusy(true);
        SetIaThinking(T("Pensando…"));
        _iaCts = new CancellationTokenSource();
        var actions = new List<IaAction>();
        try
        {
            // o modelo do provedor: a lista dele, uma vez (o primeiro grátis com ferramentas, no OpenRouter)
            if (!p.Proxy && !_iaModelLists.ContainsKey(p.Id) && !_settings.IaModels.ContainsKey(p.Id))
                try { _iaModelLists[p.Id] = await IaHttp.ListModelsAsync(IaEndpointFor(p), _iaCts.Token); } catch (IaError e) when (e.Code != "cancelado") { }
            var agent = new IaAgent(IaHttp, new IaHost(this));
            // o que a pessoa escreveu (ou o erro colado da tela de queda) também sai sem o nome dela, e-mails e chaves
            var answer = await agent.SendAsync(_iaSession, IaEndpointFor(p), IaContextNow, IaPrivacy.Redact(text), ev =>
            {
                switch (ev)
                {
                    case IaToolEvent t:
                        AddIaToolRow(IaToolLabel(t.Name, t.Args), t.Sent);
                        SetIaThinking(T("Pensando…"));
                        break;
                    case IaActionEvent a: actions.Add(a.Action); break;
                    case IaNoteEvent n: AddIaNote(n.Text); break;
                }
            }, _iaCts.Token);
            SetIaBusy(false);
            AddIaBubble(user: false, answer);
            foreach (var a in actions.DistinctBy(x => (x.Tipo, x.Port, x.Detalhe, x.Chave, x.Valor)).Take(4)) AddIaActionCard(a);
        }
        catch (IaError e) when (e.Code == "cancelado") { SetIaBusy(false); AddIaNote(T("Cancelado.")); }
        catch (IaError e) when (e.Code == "em_breve")
        {
            // o servidor diz que ainda não foi lançado (o cache estava velho): volta para o "em breve"
            SetIaBusy(false);
            AddIaError(e);
            _iaLaunch.MarkNotLaunched(DateTime.UtcNow);
            ApplyIaGate();
        }
        catch (OperationCanceledException) { SetIaBusy(false); AddIaNote(T("Cancelado.")); }
        catch (IaError e)
        {
            // a pergunta que não teve resposta sai da conversa: o TENTAR DE NOVO manda limpa, sem rodada pela metade
            if (_iaSession.History.Count > historyBefore) _iaSession.History.RemoveRange(historyBefore, _iaSession.History.Count - historyBefore);
            SetIaBusy(false);
            AddIaError(e);
        }
        catch (Exception ex) { SetIaBusy(false); AddIaError(new IaError("provedor", F("Deu um erro inesperado: {0}", IaPrivacy.StripSecrets(ex.Message)))); }
        finally
        {
            SetIaBusy(false);
            _iaCts?.Dispose(); _iaCts = null;
            RefreshIaSide();
        }
    }

    private void IaNewConversation()
    {
        _iaCts?.Cancel();
        _iaSession = new IaSession();
        _iaTranscript.Clear();
        _iaSuggested.Clear();
        _iaThinking = null;
        RenderIaWelcome();
        RefreshIaSide();
    }

    private string IaTranscriptText() =>
        string.Join("\n\n", _iaTranscript.Select(t => $"{t.Who}: {t.Text}"));

    private async Task IaCopyAsync()
    {
        try
        {
            if (Clipboard is { } cb) await cb.SetTextAsync(IaTranscriptText());
            IaCopyBtn.Content = T("✓ COPIADO");
        }
        catch { IaCopyBtn.Content = T("NÃO DEU PARA COPIAR"); }
        await Task.Delay(2000);
        IaCopyBtn.Content = T("Copiar conversa");
    }

    /// <summary>Abre o REPORTAR UM PROBLEMA com o resumo da conversa no texto (a pessoa confere e manda pelo fluxo de sempre).</summary>
    private void IaSendAsReport()
    {
        var firstQuestion = _iaTranscript.FirstOrDefault(t => t.Who == T("Você")).Text ?? "";
        var lastAnswer = _iaTranscript.LastOrDefault(t => t.Who == T("IA")).Text ?? "";
        var sb = new StringBuilder();
        sb.AppendLine(firstQuestion.Trim());
        if (lastAnswer.Length > 0) sb.AppendLine().AppendLine(T("(O assistente de IA do launcher respondeu:)")).AppendLine(lastAnswer.Length > 1200 ? lastAnswer[..1200] + "…" : lastAnswer);
        if (_iaSuggested.Count > 0) sb.AppendLine().AppendLine(T("Sugestões da IA:")).AppendLine(string.Join("\n", _iaSuggested.Select(a => "- " + IaActionTitle(a))));
        var text = sb.ToString().Trim();
        OpenPage(ReportsOverlay, OpenReports);
        ShowReportsTab("new");
        ReportText.Text = text.Length > 2900 ? text[..2900] : text;
    }

    // ------------------------------------------------------------------ consentimento

    private void ShowIaConsent(bool info)
    {
        var p = IaProviderNow;
        var ep = IaEndpointFor(p);
        IaConsentPanel.Children.Clear();
        IaConsentPanel.Children.Add(new TextBlock
        {
            Text = info ? T("O QUE A IA VÊ") : T("ANTES DE COMEÇAR"), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"),
            FontSize = 34, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, -6),
        });
        void Section(string title, string color, params string[] lines)
        {
            IaConsentPanel.Children.Add(new TextBlock { Text = title, FontSize = 10, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = new SolidColorBrush(Color.Parse(color)), Margin = new Thickness(0, 4, 0, -4) });
            foreach (var l in lines)
                IaConsentPanel.Children.Add(new TextBlock { Text = "•  " + l, FontSize = 11.5, Foreground = IaText2, TextWrapping = TextWrapping.Wrap, LineHeight = 17 });
        }
        Section(T("O QUE ELA LÊ"), "#7EF0BD",
            T("O fim dos logs dos ports e do launcher (sem o seu nome de usuário, e-mails ou IPs)"),
            T("Os nomes e tamanhos dos arquivos da pasta do jogo, nunca o conteúdo deles"),
            T("A placa de vídeo, a memória, o processador e o Windows"),
            T("As opções do launcher e dos ports, e as suas últimas partidas"));
        Section(T("O QUE NUNCA VAI"), "#FF6A95",
            T("Os seus saves, as chaves e as senhas"),
            T("O conteúdo dos arquivos do jogo"),
            T("Nada é mudado sem você: cada correção é um botão que você confirma"));
        Section(T("QUEM RECEBE"), "#FFD166",
            p.Proxy ? T("O servidor do Launcher do Rafa, que passa a conversa para um modelo de IA grátis. Cada PC tem um limite de perguntas por hora.")
            : ep.Local ? T("Ninguém: o modelo roda neste PC e tudo fica nele.")
            : F("O {0}, com a sua chave. A chave fica cifrada neste PC e só vai para ele.", p.Name));
        if (!ep.Local)
            IaConsentPanel.Children.Add(new TextBlock { Text = T("Quer que nada saia do PC? Use um modelo local (Ollama ou LM Studio)."), FontSize = 11, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6, 0, 0) };
        if (info && IaConsented(p))
        {
            var ok = new Button { Classes = { "mk1" }, Content = T("ENTENDI") };
            ok.Click += (_, _) => IaConsentBox.IsVisible = false;
            row.Children.Add(ok);
        }
        else
        {
            var agree = new Button { Classes = { "mk1" }, Content = T("CONCORDO, COMEÇAR") };
            agree.Click += async (_, _) =>
            {
                _settings.IaConsent.Add(p.Id);
                _settings.Save();
                IaConsentBox.IsVisible = false;
                if (_iaPending is { } pending) { _iaPending = null; await IaSendAsync(pending); }
                else if (IaMissingSetup(p) is { } missing) AddIaNote(missing, link: true);
            };
            row.Children.Add(agree);
            if (!ep.Local)
            {
                var local = new Button { Classes = { "mk2" }, Content = T("Usar um modelo no PC") };
                local.Click += (_, _) => OpenIaConfig(IaProviders.OllamaId);
                row.Children.Add(local);
            }
        }
        IaConsentPanel.Children.Add(row);
        IaConsentBox.IsVisible = true;
    }

    // ------------------------------------------------------------------ Configurações > Assistente de IA

    /// <summary>O provedor sendo configurado (o mesmo da AJUDA).</summary>
    private void OpenIaConfig(string? provider = null)
    {
        if (!IaLaunch.ConfigTabVisible(_iaLaunch.Launched, IaOverrideOn)) { OpenIa(); return; } // ainda não lançado
        if (provider is not null && provider != IaProviderNow.Id) { _settings.IaProvider = provider; _settings.Save(); }
        OpenPage(FoldersOverlay, OpenFolders);
        _foldersTab = "ia";
        FoldersSearch.Text = "";
        ApplyFoldersNav();
        BuildIaConfig();
    }

    private TextBlock? _iaTestText;

    private void BuildIaConfig()
    {
        IaConfigRows.Children.Clear();
        var p = IaProviderNow;
        Grid Row(string title, string sub, Control? right)
        {
            var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            texts.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            if (sub.Length > 0) texts.Children.Add(new TextBlock { Text = sub, FontSize = 10.5, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap });
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Classes = { "cfgrow" }, Children = { texts } };
            if (right is not null) { Grid.SetColumn(right, 1); right.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(right); }
            return g;
        }
        var combo = new ComboBox { ItemsSource = IaProviders.All.Select(IaProviderLabel).ToList(), SelectedIndex = Array.IndexOf(IaProviders.All, p), Width = 200, FontSize = 11.5 };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0 || IaProviders.All[combo.SelectedIndex] == IaProviderNow) return;
            _settings.IaProvider = IaProviders.All[combo.SelectedIndex].Id;
            _settings.Save();
            Avalonia.Threading.Dispatcher.UIThread.Post(BuildIaConfig);
        };
        IaConfigRows.Children.Add(Row(T("Quem responde na AJUDA"),
            T("O grátis do launcher não precisa de nada. Com a sua chave grátis o limite é só seu; um modelo no PC deixa tudo nele."), combo));

        if (p.NeedsKey || p.Id == IaProviders.CustomId)
        {
            if (p.Id == IaProviders.CustomId)
            {
                var url = new TextBox { Text = _settings.IaCustomUrl, Watermark = "http://localhost:8080/v1", Width = 200, FontSize = 11.5 };
                url.LostFocus += (_, _) => { _settings.IaCustomUrl = (url.Text ?? "").Trim(); _settings.Save(); };
                IaConfigRows.Children.Add(Row(T("Endereço (formato OpenAI)"), T("O endereço base, que termina em /v1"), url));
            }
            var has = IaKeys.Has(p.Id);
            var key = new TextBox { PasswordChar = '•', Watermark = has ? T("chave guardada") : T("cole a chave aqui"), Width = 200, FontSize = 11.5 };
            var save = new Button { Classes = { "mk2", "sm" }, Content = T("Salvar") };
            save.Click += (_, _) =>
            {
                if ((key.Text ?? "").Trim().Length == 0) return;
                IaKeys.Set(p.Id, key.Text);
                _settings.Save();
                key.Text = "";
                BuildIaConfig();
            };
            var keyRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { key, save } };
            if (has)
            {
                var del = new Button { Classes = { "mklk" }, Content = T("Apagar") };
                del.Click += (_, _) => { IaKeys.Set(p.Id, null); _settings.Save(); BuildIaConfig(); };
                keyRow.Children.Add(del);
            }
            var sub = OperatingSystem.IsWindows() ? F("Fica cifrada neste PC (só o seu usuário do Windows abre) e só vai para o {0}. Nunca vai em relatório.", p.Name)
                : F("Só vai para o {0}. Nunca vai em relatório.", p.Name);
            IaConfigRows.Children.Add(Row(p.Id == IaProviders.CustomId ? T("Chave (se precisar)") : T("Sua chave de API"), sub, keyRow));
            if (p.KeyUrl.Length > 0)
            {
                var link = new Button { Classes = { "mklk" }, Content = T("Criar chave grátis"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
                link.Click += (_, _) => OpenUrl(p.KeyUrl);
                IaConfigRows.Children.Add(link);
            }
        }
        if (!p.Proxy)
        {
            var model = new TextBox { Text = _settings.IaModels.GetValueOrDefault(p.Id, ""), Watermark = IaClient.PickModel(p, null, _iaModelLists.GetValueOrDefault(p.Id)) is { Length: > 0 } d ? d : T("nome do modelo"), Width = 200, FontSize = 11.5 };
            model.LostFocus += (_, _) =>
            {
                var v = (model.Text ?? "").Trim();
                if (v.Length == 0) _settings.IaModels.Remove(p.Id); else _settings.IaModels[p.Id] = v;
                _settings.Save();
            };
            var list = new ComboBox { Width = 200, FontSize = 11, IsVisible = false, PlaceholderText = T("escolha da lista") };
            list.SelectionChanged += (_, _) =>
            {
                if (list.SelectedItem is string id) { model.Text = id; _settings.IaModels[p.Id] = id; _settings.Save(); }
            };
            var load = new Button { Classes = { "mk2", "sm" }, Content = T("Ver modelos") };
            load.Click += async (_, _) =>
            {
                load.IsEnabled = false;
                try
                {
                    var models = await IaHttp.ListModelsAsync(IaEndpointFor(p), CancellationToken.None, refresh: true);
                    _iaModelLists[p.Id] = models;
                    list.ItemsSource = models.Select(m => m.Id).ToList();
                    list.IsVisible = models.Count > 0;
                    if (_iaTestText is { } tt) { tt.Text = models.Count == 0 ? T("O provedor não mandou nenhum modelo.") : F("{0} modelos.", models.Count); tt.Foreground = models.Count == 0 ? Yellow : Green; }
                }
                catch (IaError e) { if (_iaTestText is { } tt) { tt.Text = e.Message; tt.Foreground = Yellow; } }
                load.IsEnabled = true;
            };
            IaConfigRows.Children.Add(Row(T("Modelo"),
                p.Id == IaProviders.OpenRouterId ? T("Só os grátis (terminam em :free), os que usam ferramentas primeiro. Vazio = o primeiro da lista.")
                : T("Vazio = o primeiro da lista do provedor. Dá para escrever outro."),
                new StackPanel { Spacing = 6, Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { model, load } }, list } }));
        }
        if (p.Local)
        {
            var guide = new Button { Classes = { "mk2", "sm" }, Content = T("Passo a passo") };
            guide.Click += (_, _) => { OpenIa(); AddIaLocalGuide(); };
            IaConfigRows.Children.Add(Row(T("Instalar a IA no PC"),
                T("O launcher confere se o Ollama está instalado e aberto e baixa o modelo certo para a sua placa."), guide));
        }
        var test = new Button { Classes = { "mk2", "sm" }, Content = T("Testar conexão") };
        _iaTestText = new TextBlock { FontSize = 11, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
        test.Click += async (_, _) =>
        {
            test.IsEnabled = false;
            _iaTestText.Text = T("Testando…"); _iaTestText.Foreground = IaMuted;
            var (ok, msg) = await IaHttp.TestAsync(IaEndpointFor(p), IaContextNow, CancellationToken.None);
            _iaTestText.Text = msg; _iaTestText.Foreground = ok ? Green : Yellow;
            test.IsEnabled = true;
        };
        IaConfigRows.Children.Add(Row(T("Testar conexão"), p.Proxy ? T("Confere se o assistente grátis está ligado e o limite.") : T("Confere a chave e o modelo com uma pergunta curtinha."), test));
        IaConfigRows.Children.Add(_iaTestText);
    }

    // ------------------------------------------------------------------ as ações (o clique da pessoa)

    /// <summary>
    /// Roda a sugestão pelo fluxo normal do launcher (com as confirmações dele). null = foi; senão o que dizer.
    /// </summary>
    private async Task<string?> RunIaActionAsync(IaAction a)
    {
        var port = a.Port ?? PortKey;
        if (a.Port is not null && !AllPorts.Contains(port)) return F("O port {0} não existe neste launcher.", port);
        async Task Go() { if (port != PortKey) await SwitchVendorAsync(port); else { ClosePages(); ShowPortView(); } }
        try
        {
            switch (a.Tipo)
            {
                case "limpar_cache":
                    OpenClearCacheOf(port);
                    _foldersTab = "space"; FoldersSearch.Text = ""; ApplyFoldersNav();
                    return null;
                case "escolher_pasta":
                    await PickFolderAsync();
                    return null;
                case "usar_pasta_jogo":
                    if (HasFolder && GameLocator.WrongFolder(_cfg.GameExeNames, _settings.GamePath, _settings.InstallDir) is { Above: { } above })
                    { ClosePages(); ShowPortView(); await UseGameFolderAsync(above); }
                    else await PickFolderAsync();
                    return null;
                case "trocar_versao" or "abrir_versoes" or "reinstalar_port":
                    await Go();
                    await OpenVersionsAsync();
                    if (a.Tipo == "trocar_versao" && a.Detalhe is { } v) VersionsNote.Text = F("A IA sugeriu a {0}: clique nela na lista.", v);
                    if (a.Tipo == "reinstalar_port") VersionsNote.Text = T("Para reinstalar, clique na versão instalada (a mesma serve).");
                    return null;
                case "abrir_pasta_port":
                {
                    var rec = HasFolder ? _settings.InstalledFor(_settings.GamePath, port) : null;
                    var dir = rec is not null ? PortFolderToOpen(port, rec) : PortProgramDir(port);
                    if (dir is null || !Directory.Exists(dir)) return F("O {0} não está instalado nesta pasta do jogo.", PortName(port));
                    OpenFolder(dir);
                    return null;
                }
                case "abrir_pasta_saves":
                    if (PortHomeOf(port) is { } home) { OpenFolder(home); return null; }
                    await Go();
                    OpenPage(SavesOverlay, OpenSaves);
                    return null;
                case "abrir_conferir_pc":
                    if (a.Port is not null) await Go();
                    OpenPcCheck(beforePlay: false);
                    return null;
                case "abrir_configurar":
                    await Go();
                    OpenSettings();
                    return null;
                case "abrir_teclas":
                    await Go();
                    OpenBindings();
                    return null;
                case "trocar_port":
                    await Go();
                    return null;
                case "mudar_opcao":
                    await Go();
                    return ApplyIaOption(a.Chave!, a.Valor!);
                case "abrir_link":
                    if (!IaTools.SafeLink(a.Detalhe)) return T("Esse link não está na lista dos permitidos.");
                    OpenUrl(a.Detalhe!);
                    return null;
            }
        }
        catch (Exception ex) { return F("Não deu: {0}", ex.Message); }
        return T("O launcher não conhece essa sugestão.");
    }

    /// <summary>
    /// mudar_opcao: abre o CONFIGURAR do port, mostra a opção e troca o valor pela própria lista (que grava como se a
    /// pessoa tivesse escolhido). A pessoa vê a mudança e pode voltar ali mesmo.
    /// </summary>
    private string? ApplyIaOption(string key, string value)
    {
        OpenSettings();
        if (!SettingsOverlay.IsVisible) return T("Este port não tem as opções no launcher.");
        var combo = _settingsCombos.FirstOrDefault(c => c.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        if (combo?.Tag is not VictoryOption opt) return F("O CONFIGURAR deste port não tem a opção {0}. Abri ele para você conferir.", key);
        var i = IaValueIndex(opt, value);
        if (combo.Parent?.Parent is Border line && _settingsPanels.FindIndex(p => p.Children.Contains(line)) is var tab and >= 0) SelectSettingsTab(tab);
        if (i < 0) return F("A opção {0} não tem o valor \"{1}\". Abri o CONFIGURAR para você escolher.", T(opt.Label), value);
        combo.SelectedIndex = i; // o SelectionChanged grava, como um clique
        combo.Focus();
        SetStatus(F("Pronto: {0} agora é {1} (sugestão da IA). Dá para voltar no CONFIGURAR.", T(opt.Label), T(opt.Values[i].Label)), Green);
        return null;
    }

    // ------------------------------------------------------------------ as ferramentas (só leitura)

    private string? IaResolvePort(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        static string N(string s) => Regex.Replace(s.ToLowerInvariant(), @"[\s_\-]", "");
        return AllPorts.FirstOrDefault(p => p.Equals(t, StringComparison.OrdinalIgnoreCase))
            ?? AllPorts.FirstOrDefault(p => InfoOf(p).Name.Equals(t, StringComparison.OrdinalIgnoreCase) || PortName(p).Equals(t, StringComparison.OrdinalIgnoreCase))
            ?? AllPorts.FirstOrDefault(p => N(p) == N(t) || N(InfoOf(p).Name) == N(t));
    }

    /// <summary>As ferramentas de leitura do assistente: o mesmo código que o launcher usa nas telas dele.</summary>
    private sealed class IaHost(MainWindow w) : IIaHost
    {
        private static readonly System.Text.Json.JsonSerializerOptions Pretty = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        private static string J(object? o) => System.Text.Json.JsonSerializer.Serialize(o, Pretty);

        public string? ResolvePort(string? text) => w.IaResolvePort(text);

        public string SystemPrompt(bool noTools) => IaKnowledge.Build(Tr.Lang,
            AllPorts.Select(p => new IaKnowledge.PortLine(p, w.InfoOf(p).Name, string.Join(", ", w.InfoOf(p).Tags))).ToList(),
            $"{w.PortKey} ({w.PortName(w.PortKey)})", noTools);

        private string PortArg(JsonObject args, out string? error)
        {
            error = null;
            var text = IaJson.Str(args, "port");
            if (text is null) return w.PortKey;
            if (w.IaResolvePort(text) is { } k) return k;
            error = $"port desconhecido: {text}. Os ports: {string.Join(", ", AllPorts)}";
            return w.PortKey;
        }

        public async Task<string> RunToolAsync(string name, JsonObject args, CancellationToken ct)
        {
            switch (name)
            {
                case "info_pc": return InfoPc();
                case "conferir_pc": return await ConferirPcAsync(ct);
                case "ports_instalados": return await PortsAsync(ct);
                case "configuracoes_port": { var p = PortArg(args, out var e); return e ?? Options(p); }
                case "partidas_recentes": return Sessions(IaJson.Str(args, "port") is null ? null : PortArg(args, out _));
                case "ler_log": { var p = PortArg(args, out var e); return e ?? await ReadLogAsync(p, IaJson.Str(args, "qual") ?? "jogo", IaLogLines(args), ct); }
                case "pasta_jogo": return await GameFolderAsync(ct);
                case "classificar_erro": return Classify(IaJson.Str(args, "texto") ?? "");
                case "versoes_port": { var p = PortArg(args, out var e); return e ?? await VersionsAsync(p, ct); }
                case "novidades": return News();
                default: return "ferramenta desconhecida";
            }
        }

        private static string InfoPc()
        {
            var pc = ErrorReports.PcSummary();
            pc["ram_livre_gb"] = PcCheck.FreeRamGb() is { } f ? Math.Round(f, 1) : null;
            pc["windows_64bits"] = Environment.Is64BitOperatingSystem;
            return J(pc);
        }

        private async Task<string> ConferirPcAsync(CancellationToken ct)
        {
            List<PcItem> items;
            if (PreviewMode) items = w.DemoPcItems();
            else
            {
                var full = GpuInfo.Current;
                var gpu = w.GpuName();
                bool? mesh = w._settings.MeshShaderChecks.TryGetValue(full, out var cached) ? cached : null;
                var (port, game, data, fg) = (w.PortKey, w.HasFolder ? w._settings.GamePath : null, w.PortDataDir(), w.FrameGenOn());
                items = await Task.Run(() => PcCheck.Run(port, game, data, gpu, mesh, fg), ct);
                if (await w.RequirementItemAsync(port) is { } req) items.Add(req);
                w._pcItems = items; // o botão do SEU PC ESTÁ PRONTO? mostra o mesmo
                w.ShowPcCheckButton();
            }
            return J(new
            {
                port = w.PortKey,
                itens = items.Select(i => new
                {
                    codigo = i.Code, nivel = i.Level switch { PcItem.Bad => "problema", PcItem.Warn => "atencao", _ => "ok" },
                    titulo = i.Title, detalhe = i.Detail, conserto = i.Fix == FixAction.None ? null : i.FixLabel,
                }),
            });
        }

        private async Task<string> PortsAsync(CancellationToken ct)
        {
            var game = w.HasFolder ? w._settings.GamePath : null;
            var rows = new List<object>();
            foreach (var p in AllPorts)
            {
                var rec = game is null ? null : w._settings.InstalledFor(game, p);
                var mine = w._settings.Sessions.Where(s => s.Port == p).ToList();
                if (rec is null && mine.Count == 0 && p != w.PortKey) { rows.Add(new { chave = p, nome = w.InfoOf(p).Name, instalado = false }); continue; }
                double? mb = null;
                if (rec is not null && w.PortProgramDir(p) is { } dir)
                    mb = await Task.Run(() => FolderMb(dir), ct);
                rows.Add(new
                {
                    chave = p, nome = w.InfoOf(p).Name, instalado = rec is not null, versao = rec?.Tag, anterior = rec?.Previous is { Length: > 0 } pv ? pv : null,
                    fixada = w._settings.PinnedVersion.GetValueOrDefault(p), escolhido = p == w.PortKey,
                    usado_em = w._settings.PortUsedAt.TryGetValue(p, out var used) ? used.ToString("yyyy-MM-dd HH:mm") : null,
                    partidas = mine.Count, quedas = mine.Count(s => s.Result != "ok"), tamanho_mb = mb,
                    placa = string.Join(", ", w.InfoOf(p).Tags),
                });
            }
            return J(new { pasta_do_jogo_escolhida = game is not null, ports = rows });
        }

        /// <summary>O tamanho de uma pasta em MB (no máximo 20 mil arquivos: é só uma ideia).</summary>
        private static double? FolderMb(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return null;
                long total = 0;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Take(20000)) total += f.Length;
                return Math.Round(total / 1048576.0, 1);
            }
            catch { return null; }
        }

        private string Options(string port)
        {
            if (port != w.PortKey)
                return J(new { port, aviso = $"As opções só são lidas do port escolhido agora ({w.PortKey}). Para ver as do {port}, sugira trocar_port e pergunte de novo." });
            var current = w.PortSettingsNow();
            var opts = w.CurrentOptions.Take(60).Select(o =>
            {
                var val = current.GetValueOrDefault(o.Var, "");
                var label = o.Values.FirstOrDefault(v => v.Value == val).Label ?? val;
                return new
                {
                    chave = o.Var, nome = T(o.Label), secao = o.Section, valor = val, valor_nome = T(label ?? ""),
                    valores = o.Values.Take(16).Select(v => v.Value.Length == 0 ? $"(padrão)={T(v.Label)}" : $"{v.Value}={T(v.Label)}"),
                };
            });
            var extra = current.Where(kv => !w.CurrentOptions.Any(o => o.Var == kv.Key) && kv.Value.Length is > 0 and <= 60 && !kv.Value.Contains('\\') && !kv.Value.Contains(':'))
                .Take(20).ToDictionary(kv => kv.Key, kv => kv.Value);
            return J(new { port, nome = w.PortName(port), opcoes = opts, outras = extra, mod_menu = w._settings.ModMenuOn, preset_todos = w._settings.DefaultPreset });
        }

        private string Sessions(string? port) => J(new
        {
            partidas = w._settings.Sessions.Where(s => port is null || s.Port == port).TakeLast(12).Reverse().Select(s => new
            {
                port = s.Port, versao = s.Version, quando = s.When.ToString("yyyy-MM-dd HH:mm"), minutos = Math.Round(s.Minutes, 1),
                fps = s.Avg is { } a ? Math.Round(a) : (double?)null, fps_min = s.Low is { } l ? Math.Round(l) : (double?)null,
                resultado = s.Result, erro_conhecido = s.Known,
                conselho = s.Known is { } k ? ErrorReports.Catalogue().FirstOrDefault(c => c.Problem.Code == k).Problem?.Advice : null,
            }),
            aviso_pendente = w._settings.PendingTip is { Length: > 0 } tip ? tip : null,
        });

        private async Task<string> ReadLogAsync(string port, string qual, int lines, CancellationToken ct)
        {
            var files = qual switch
            {
                "precompilar" => new[] { PreloadLogFile(port) },
                "launcher" => new[] { ErrorReports.PendingCrashFile }.Concat(NewestLauncherLogs()).ToArray(),
                _ => new[] { GameLogFile(port), w.PortPlayLog(port) ?? "" },
            };
            var sb = new StringBuilder();
            foreach (var f in files.Where(f => f.Length > 0 && File.Exists(f)).Distinct())
            {
                var text = await Task.Run(() => ErrorReports.Tail(f), ct);
                sb.AppendLine($"== {Path.GetFileName(f)} (modificado {File.GetLastWriteTime(f):yyyy-MM-dd HH:mm}) ==");
                sb.AppendLine(IaText.LastLines(ShaderPreload.StripAnsi(text), lines));
            }
            if (sb.Length == 0) return qual switch
            {
                "precompilar" => $"O {port} não tem log de pré-compilação.",
                "launcher" => "Sem erros guardados do launcher.",
                _ => $"O {port} não tem log de partida (nunca abriu por aqui, ou o log foi apagado).",
            };
            return sb.ToString();
        }

        private static IEnumerable<string> NewestLauncherLogs()
        {
            try
            {
                return new DirectoryInfo(LauncherLogDir).EnumerateFiles("*.log")
                    .Where(f => !f.Name.StartsWith("jogo-", StringComparison.OrdinalIgnoreCase) && !f.Name.StartsWith("precompilar-", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc).Take(1).Select(f => f.FullName).ToList();
            }
            catch { return []; }
        }

        private async Task<string> GameFolderAsync(CancellationToken ct)
        {
            var path = w._settings.GamePath;
            if (string.IsNullOrWhiteSpace(path)) return J(new { escolhida = false, aviso = "Nenhuma pasta do jogo escolhida ainda (sugira escolher_pasta)." });
            if (!Directory.Exists(path)) return J(new { escolhida = true, caminho = path, existe = false });
            var cfg = w._cfg;
            return await Task.Run(() =>
            {
                var rpfs = new List<object>();
                try
                {
                    foreach (var f in new DirectoryInfo(path).EnumerateFiles("*.rpf").OrderBy(f => f.Name).Take(80))
                        rpfs.Add(new { nome = f.Name, mb = Math.Round(f.Length / 1048576.0, 1), so_na_nuvem = GameLocator.CloudOnly(f.Attributes) });
                }
                catch { }
                var wrong = GameLocator.WrongFolder(cfg.GameExeNames, path, w._settings.InstallDir);
                var defect = PcCheck.GameFiles(path);
                string? drive = null; double? freeGb = null;
                try { var d = new DriveInfo(Path.GetPathRoot(path)!); drive = d.Name; freeGb = Math.Round(d.AvailableFreeSpace / 1073741824.0, 1); } catch { }
                string? dataDrive = null; double? dataFree = null;
                try { if (w.PortDataDir() is { } dd && Path.GetPathRoot(dd) is { } root) { var d = new DriveInfo(root); dataDrive = d.Name; dataFree = Math.Round(d.AvailableFreeSpace / 1073741824.0, 1); } } catch { }
                return J(new
                {
                    escolhida = true, caminho = path,
                    tem_game_scarlett_master_exe = GameLocator.LooksLikeGameFolder(cfg, path),
                    faltando = GameLocator.MissingFiles(cfg, path),
                    rpf = rpfs,
                    pasta_pack = Directory.Exists(Path.Combine(path, "pack")),
                    defeito = defect is null ? null : defect.Detail,
                    no_onedrive = GameLocator.InOneDrive(path), rpf_so_na_nuvem = GameLocator.CloudOnlyFiles(path),
                    pasta_de_port = wrong is not null, jogo_esta_em = wrong?.Above,
                    codigo_fonte_de_port = GameLocator.LooksLikeSourceCode(path), arquivo_victory_root = PcCheck.SourceMarkers(path).Count > 0,
                    disco = drive, livre_gb = freeGb, disco_dos_dados_do_port = dataDrive, livre_gb_dados = dataFree,
                });
            }, ct);
        }

        private static string Classify(string text)
        {
            if (text.Trim().Length == 0) return "texto vazio";
            var reason = ErrorReports.CommandLineError(text) ?? ErrorReports.StartFailureReason(text);
            var known = ErrorReports.Classify(text, null) ?? (reason is not null ? ErrorReports.Classify(reason) : null);
            return J(known is null
                ? new { conhecido = false, codigo = (string?)null, conselho = (string?)null, conserto = (string?)null, motivo = reason }
                : new { conhecido = true, codigo = (string?)known.Code, conselho = (string?)known.Advice, conserto = known.Fix == FixAction.None ? null : (string?)known.FixLabel, motivo = reason });
        }

        private async Task<string> VersionsAsync(string port, CancellationToken ct)
        {
            var rec = w.HasFolder ? w._settings.InstalledFor(w._settings.GamePath, port) : null;
            object? list = null;
            if (port == w.PortKey && w.PortUpdater is { } up && !PreviewMode)
            {
                try
                {
                    using var quick = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    quick.CancelAfter(TimeSpan.FromSeconds(10));
                    list = (await up.ListVersionsAsync(quick.Token)).Take(12).Select(v => new { versao = v.Tag, data = v.Published?.ToString("yyyy-MM-dd"), teste = v.Preview, do_backup = v.Backup });
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch { list = "não deu para carregar a lista agora"; }
            }
            return J(new
            {
                port, instalada = rec?.Tag, anterior = rec?.Previous is { Length: > 0 } pv ? pv : null, instalada_em = rec?.When?.ToString("yyyy-MM-dd"),
                fixada = w._settings.PinnedVersion.GetValueOrDefault(port),
                disponiveis = list ?? (port == w.PortKey ? null : $"A lista só é lida para o port escolhido ({w.PortKey})."),
            });
        }

        private static string News() => J(Changelog.All().Take(2).Select(s => new { versao = s.Title, mudancas = s.Items.Take(10).Select(i => i.Length > 220 ? i[..219] + "…" : i) }));

        public async Task<string> DiagnosticoAsync(CancellationToken ct)
        {
            var sb = new StringBuilder();
            async Task Part(string title, Func<Task<string>> get, int max)
            {
                string text;
                try { text = await get(); } catch (OperationCanceledException) { throw; } catch (Exception ex) { text = "erro: " + ex.Message; }
                sb.AppendLine($"## {title}").AppendLine(IaText.Clip(text, max)).AppendLine();
            }
            await Part("PC", () => Task.FromResult(InfoPc()), 1500);
            await Part("SEU PC ESTÁ PRONTO? (port escolhido)", () => ConferirPcAsync(ct), 3000);
            await Part("Ports", async () => J(JsonNode.Parse(await PortsAsync(ct))!["ports"]!.AsArray().Where(n => n?["instalado"]?.GetValue<bool>() == true || n?["escolhido"]?.GetValue<bool>() == true)), 2000);
            await Part("Pasta do jogo", () => GameFolderAsync(ct), 1500);
            await Part("Últimas partidas", () => Task.FromResult(Sessions(null)), 2000);
            await Part("Log da última partida do port escolhido (fim)", () => ReadLogAsync(w.PortKey, "jogo", 60, ct), 3000);
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------------ prévia

    /// <summary>As telas do assistente na prévia, com dados de exemplo (sem rede).</summary>
    private void DemoIa(string state)
    {
        // "iaembreve": antes do lançamento (o padrão); as outras, como se o servidor já tivesse lançado
        if (state != "iaembreve") _iaLaunch.Set(new IaProxyStatus(true, [], 20, 60, Lancado: true), DateTime.UtcNow);
        ApplyIaGate();
        if (state == "iaembreve")
        {
            DemoLibrary(collapsed: false); // o menu aberto, para aparecer o selo EM BREVE (com a biblioteca por baixo, que cabe)
            OpenIa();
            return;
        }
        if (state == "iaconfig")
        {
            _settings.IaProvider = IaProviders.OpenRouterId;
            _settings.IaModels[IaProviders.OpenRouterId] = "meta-llama/llama-3.3-70b-instruct:free";
            IaKeys.Set(IaProviders.OpenRouterId, "chave-de-demonstracao");
            OpenIaConfig();
            return;
        }
        if (state != "iaconsentimento") _settings.IaConsent.Add(IaProviders.RafaId);
        OpenIa();
        if (state == "iaconsentimento") return;
        if (state == "iaerro")
        {
            // o grátis não respondeu: o erro com o que fazer e o passo a passo da IA no PC
            _iaLastText = T("Qual port é melhor para meu PC?");
            AddIaBubble(true, _iaLastText);
            AddIaToolRow(T("Olhou a placa, a memória e o Windows"), """{"placa":"NVIDIA GeForce RTX 3060","vram_gb":12}""");
            AddIaError(new IaError("provedor", T("O assistente grátis não respondeu agora: muita gente usando ao mesmo tempo."), null, 502));
            AddIaLocalGuide();
            RefreshIaSide();
            return;
        }
        _iaSession.RestanteHora = 19; _iaSession.RestanteDia = 54; _iaSession.Model = "llama-3.3-70b";
        AddIaBubble(true, T("O jogo fecha ao abrir"));
        AddIaToolRow(T("Olhou as últimas partidas"), """{"partidas":[{"port":"larp","versao":"v1.2.6","minutos":0.4,"resultado":"caiu","erro_conhecido":"arquivos_jogo"}]}""");
        AddIaToolRow(F("Leu o log do {0} ({1} linhas)", "larp", 120), "== jogo-larp.log ==\n[larp] loading archives from %USERPROFILE%\\Jogos\\GTA VI\nlarp: unhandled exception 0x80000003 at larp-image-b99f876b74d4a77f.dll+0x2237178");
        AddIaToolRow(T("Olhou a pasta do jogo (nomes e tamanhos)"), """{"tem_game_scarlett_master_exe":true,"rpf":[{"nome":"appdata0 (1).rpf","mb":412.3}]}""");
        AddIaBubble(false, T("O larp fechou logo ao abrir porque não achou o **appdata0.rpf**: na pasta do jogo ele está como `appdata0 (1).rpf` (cópia do navegador).\n\n1. Abra a pasta do jogo.\n2. Renomeie `appdata0 (1).rpf` para `appdata0.rpf`.\n3. Clique em **JOGAR** de novo.\n\nSe continuar caindo, limpe o cache do larp."));
        AddIaActionCard(new IaAction("abrir_pasta_port", Larp.Key, null, null, null, T("para renomear o arquivo duplicado")));
        AddIaActionCard(new IaAction("limpar_cache", Larp.Key, null, null, null, T("o cache pode ter ficado estragado depois da queda")));
        if (state == "iaacao")
        {
            AddIaActionCard(new IaAction("mudar_opcao", Larp.Key, null, "LP_CONSOLE", "S", T("a sua placa tem 8 GB: o Series S cabe melhor")));
            AddIaNote(T("Este modelo não usa ferramentas: mandei um diagnóstico pronto do PC junto da pergunta."));
            AddIaError(new IaError("limite", T("Você usou as perguntas grátis desta hora."), TimeSpan.FromMinutes(23)));
        }
        RefreshIaSide();
    }
}
