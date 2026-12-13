using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// AJUDA: quando a IA não responde, um caminho em vez de só o erro: tentar de novo, a IA no PC (passo a passo do
/// Ollama, que o launcher confere e até baixa o modelo), a chave grátis própria ou o Discord.
/// </summary>
public partial class MainWindow
{
    private static readonly HttpClient IaLocalHttp = new() { Timeout = Timeout.InfiniteTimeSpan }; // o modelo leva minutos
    private string? _iaLastText;
    private CancellationTokenSource? _iaPullCts;

    /// <summary>O que fazer quando o assistente não respondeu: os botões embaixo do erro.</summary>
    private Control IaWhatNow(IaError e)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        Button B(string text, Action click, bool main = false)
        {
            var b = new Button { Classes = { main ? "mk2" : "mklk", "sm" }, Content = text, Margin = new Thickness(0, 0, 8, 4) };
            b.Click += (_, _) => click();
            row.Children.Add(b);
            return b;
        }
        if (_iaLastText is { Length: > 0 } last && e.Code != "limite")
            B(T("TENTAR DE NOVO"), () => _ = IaSendAsync(last), main: true);
        B(T("Usar a IA no meu PC (grátis, sem limite)"), AddIaLocalGuide);
        if (IaProviderNow.Proxy)
            B(T("Usar a minha chave grátis"), () => OpenIaConfig(IaProviders.GroqId));
        B(T("Perguntar no Discord"), () => OpenUrl("https://discord.gg/XYz2nQbBRT"));
        return row;
    }

    /// <summary>
    /// O passo a passo da IA no PC, conferido de verdade: 1) o Ollama instalado, 2) aberto, 3) com o modelo certo para
    /// a placa (o launcher baixa); aí um botão troca o "Quem responde" para ele. Com o LM Studio como alternativa.
    /// </summary>
    private void AddIaLocalGuide()
    {
        if (!IaOverlay.IsVisible) OpenIa();
        var model = _settings.IaModels.GetValueOrDefault(IaProviders.OllamaId) is { Length: > 0 } m ? m : IaLocal.RecommendModel(GpuInfo.VideoMemory);
        var box = new StackPanel { Spacing = 8 };
        var card = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#14FFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12), MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, Child = box,
        };
        box.Children.Add(new TextBlock { Text = T("IA NO SEU PC"), FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Green, LetterSpacing = 1 });
        box.Children.Add(new TextBlock
        {
            Text = T("Grátis, sem limite e nada sai do PC. O Ollama roda o modelo na sua placa; o launcher confere cada passo."),
            FontSize = 12, Foreground = IaText2, TextWrapping = TextWrapping.Wrap,
        });
        var steps = new StackPanel { Spacing = 8 };
        box.Children.Add(steps);
        var status = new TextBlock { FontSize = 11, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap };
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 5, IsVisible = false };
        box.Children.Add(bar);
        box.Children.Add(status);
        var lm = new TextBlock
        {
            Text = T("Prefere o LM Studio? Instale, baixe um modelo (ex.: Qwen3 8B), ligue o servidor em Developer > Start Server e escolha \"LM Studio (no PC)\" em Configurar provedores."),
            FontSize = 10.5, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap,
        };
        var lmLink = new Button { Classes = { "mklk" }, Content = T("Baixar o LM Studio"), HorizontalAlignment = HorizontalAlignment.Left };
        lmLink.Click += (_, _) => OpenUrl(IaLocal.LmStudioDownload);
        box.Children.Add(lm);
        box.Children.Add(lmLink);
        IaList.Children.Add(card);
        IaScrollEnd();

        Control Step(int n, bool done, string title, string sub, Button? action)
        {
            var mark = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), VerticalAlignment = VerticalAlignment.Top,
                Background = done ? new SolidColorBrush(Color.Parse("#3DDC97")) : new SolidColorBrush(Color.Parse("#26FFFFFF")),
                Child = new TextBlock { Text = done ? "✓" : n.ToString(), FontSize = 11, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = done ? Brushes.Black : Brushes.White },
            };
            var texts = new StackPanel { Spacing = 1, Margin = new Thickness(10, 0, 10, 0) };
            texts.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = done ? IaMuted : Brushes.White, TextWrapping = TextWrapping.Wrap });
            if (sub.Length > 0) texts.Children.Add(new TextBlock { Text = sub, FontSize = 10.5, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap });
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            g.Children.Add(mark);
            Grid.SetColumn(texts, 1); g.Children.Add(texts);
            if (action is not null && !done) { Grid.SetColumn(action, 2); action.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(action); }
            return g;
        }
        Button Btn(string text, Action click, bool main = true)
        {
            var b = new Button { Classes = { main ? "mk2" : "mklk", "sm" }, Content = text };
            b.Click += (_, _) => click();
            return b;
        }

        async Task Refresh()
        {
            status.Text = T("Conferindo…");
            var exe = IaLocal.OllamaExe();
            var models = await IaLocal.OllamaModelsAsync(IaLocalHttp, CancellationToken.None);
            var running = models is not null;
            var installed = exe is not null || running;
            var hasModel = running && IaLocal.HasModel(models!, model);
            var using_ = IaProviderNow.Id == IaProviders.OllamaId;
            steps.Children.Clear();
            steps.Children.Add(Step(1, installed, T("Instalar o Ollama"), T("Baixe no site oficial e instale (Next, Next). Depois clique em Conferir de novo."),
                Btn(T("Baixar o Ollama"), () => OpenUrl(IaLocal.OllamaDownload))));
            steps.Children.Add(Step(2, running, T("Abrir o Ollama"), T("Ele fica aberto perto do relógio, sem janela."),
                installed && exe is not null ? Btn(T("Abrir"), () =>
                {
                    if (!IaLocal.StartOllama(exe)) { status.Text = T("Não deu para abrir. Abra o Ollama pelo menu Iniciar."); return; }
                    status.Text = T("Abrindo…");
                    _ = Task.Delay(4000).ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = Refresh()));
                }) : null));
            var size = IaLocal.ModelSize(model);
            steps.Children.Add(Step(3, hasModel, F("Baixar o modelo {0}", model),
                size.Length > 0 ? F("Uns {0}, uma vez só. Escolhido pela sua placa.", size) : T("Uma vez só."),
                running ? Btn(T("Baixar"), () => _ = Pull()) : null));
            steps.Children.Add(Step(4, using_ && hasModel, T("Usar no launcher"), T("A AJUDA passa a responder com a IA do seu PC. Dá para voltar para o grátis em Configurar provedores."),
                hasModel ? Btn(T("USAR O OLLAMA"), () =>
                {
                    _settings.IaProvider = IaProviders.OllamaId;
                    _settings.IaModels[IaProviders.OllamaId] = model;
                    _settings.Save();
                    RefreshIaSide();
                    status.Text = T("Pronto! Pode perguntar.");
                    status.Foreground = Green;
                    _ = Refresh();
                }) : null));
            var again = Btn(T("Conferir de novo"), () => _ = Refresh(), main: false);
            again.HorizontalAlignment = HorizontalAlignment.Left;
            steps.Children.Add(again);
            if (status.Foreground != Green)
                status.Text = !installed ? T("O Ollama não está instalado.") : !running ? T("O Ollama está instalado, mas fechado.")
                    : !hasModel ? T("Falta só o modelo.") : using_ ? T("Tudo certo: a AJUDA já usa a IA do seu PC.") : T("Tudo pronto. Clique em USAR O OLLAMA.");
            IaScrollEnd();
        }

        async Task Pull()
        {
            _iaPullCts?.Cancel();
            _iaPullCts = new CancellationTokenSource();
            bar.IsVisible = true; bar.Value = 0;
            status.Foreground = IaMuted;
            status.Text = F("Baixando {0}…", model);
            var progress = new Progress<IaLocal.PullLine>(p =>
            {
                if (p.Fraction is { } f) { bar.Value = f; status.Text = F("Baixando {0}… {1}%", model, (int)(f * 100)); }
                else if (p.Status.Length > 0 && p.Status != "success") status.Text = F("Baixando {0}… ({1})", model, p.Status);
            });
            var error = await IaLocal.PullAsync(IaLocalHttp, model, progress, _iaPullCts.Token);
            bar.IsVisible = false;
            if (error is not null) { status.Text = error; status.Foreground = Yellow; return; }
            status.Text = T("Modelo baixado.");
            await Refresh();
        }

        _ = Refresh();
    }
}
