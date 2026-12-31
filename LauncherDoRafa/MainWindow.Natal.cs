using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// O Natal no launcher (datas em Natal.cs): a neve leve com o varal de luzes no fundo (desliga em Configurações), o aviso
/// grande BOAS FESTAS EM VICE CITY com o agradecimento, uma vez por pessoa, e o espaço de sugestões até 27/12, que chegam
/// no painel (servidor-online/sugestoes.py). O botão no menu da esquerda reabre o aviso enquanto as sugestões estão abertas.
/// </summary>
public partial class MainWindow
{
    private const int MaxIdea = 1000;
    private bool _ideaSending, _natalDemo, _partyDemo;
    private DispatcherTimer? _natalWait, _newYearTick;

    private void InitNatal()
    {
        NatalCloseBtn.Click += (_, _) => CloseNatal();
        NatalOkBtn.Click += (_, _) => CloseNatal();
        NewYearCloseBtn.Click += (_, _) => CloseNewYear();
        NewYearOkBtn.Click += (_, _) => CloseNewYear();
        IdeasBtn.Click += (_, _) => OpenNatal();
        IdeaSendBtn.Click += async (_, _) => await SendIdeaAsync();
        IdeaText.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) IdeaCount.Text = $"{IdeaText.Text?.Length ?? 0}/{MaxIdea}";
        };
        ConfigNatalToggle.IsChecked = _settings.NatalLook;
        ConfigNatalToggle.IsCheckedChanged += (_, _) =>
        {
            if (ConfigNatalToggle.IsChecked == true == _settings.NatalLook) return;
            _settings.NatalLook = ConfigNatalToggle.IsChecked == true;
            _settings.Save();
            SyncSnow();
        };
        foreach (var snow in new Control[] { NatalOverlay, NewYearOverlay, IntroOverlay })
            snow.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) SyncSnow(); };
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty || e.Property == IsVisibleProperty) SyncSnow(); };
        Activated += (_, _) => SyncSnow();
        Deactivated += (_, _) => SyncSnow();
        IdeasBtn.IsVisible = !PreviewMode && Natal.SuggestionsOpen(DateTimeOffset.UtcNow) && Online.Enabled(_cfg);
        SyncSnow();
    }

    /// <summary>
    /// A neve só anda com a janela em uso e sem jogo aberto; fora disso fica parada, sem gastar nada. Com o aviso na
    /// frente, só a dele (a do fundo está coberta).
    /// </summary>
    private void SyncSnow()
    {
        var season = _natalDemo || !PreviewMode && Natal.Season(DateTime.Now);
        Snow.Party = _partyDemo || !_natalDemo && NewYear.Look(DateTime.Now); // de 31/12 em diante, fogos no lugar da neve
        Snow.IsVisible = season && _settings.NatalLook;
        var move = !PreviewMode && IsVisible && IsActive && WindowState != WindowState.Minimized && !QuietMode.Active;
        Snow.Running = move && Snow.IsVisible && !NatalOverlay.IsVisible && !NewYearOverlay.IsVisible && !IntroOverlay.IsVisible;
        NatalSnow.Running = move && NatalOverlay.IsVisible;
        NewYearSnow.Running = move && NewYearOverlay.IsVisible;
    }

    /// <summary>
    /// Depois da abertura: o aviso, uma vez. Com outra tela na frente (o presente, o O QUE MUDOU) ou um download, espera ela
    /// sair. Quem abriu o launcher pela primeira vez vê na próxima: primeiro ele conhece o launcher. Na virada do ano
    /// (NewYear), no lugar dele vem a contagem, e em toda abertura.
    /// </summary>
    private void MaybeShowNatal()
    {
        var newYear = NewYear.Showing(DateTime.Now);
        if (PreviewMode || _firstRunSession || !newYear && (_settings.NatalSeen || !Natal.Greeting(DateTime.Now))) return;
        Action open = newYear ? OpenNewYear : OpenNatal;
        _askedThisRun = true; // nesta abertura o aviso é este, não o da caixinha
        if (NatalCanOpen()) { open(); return; }
        var left = 300; // uns 10 minutos
        _natalWait = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) =>
        {
            if (--left <= 0 || !newYear && _settings.NatalSeen) { _natalWait!.Stop(); return; }
            if (NatalCanOpen()) { _natalWait!.Stop(); open(); }
        });
        _natalWait.Start();
    }

    private bool NatalCanOpen() =>
        IsActive && !BusyOverlayOpen && !Progress.IsVisible && !_preloadRunning && !QuietMode.Active && !SaveBackups.GameRunning()
        && !Pages.Any(p => p.Page.IsVisible) && !BindingsOverlay.IsVisible && !CrashOverlay.IsVisible;

    private void OpenNatal()
    {
        _natalWait?.Stop();
        NatalArt.Source ??= LoadArt("art/p09.jpg", 1280);
        // o tradutor da tela não passa no Watermark; e a fonte dos títulos só tem o alfabeto latino: nas outras línguas, a
        // altura normal da linha (a apertada cortava as letras)
        IdeaText.Watermark = T("Ex.: eu queria poder... porque hoje, para fazer isso, eu preciso...");
        IdeaNick.Watermark = T("Seu nome (opcional)");
        var latin = Tr.Lang is not ("ru" or "fa");
        NatalTitle1.LineHeight = latin ? 118 : double.NaN;
        NatalTitle2.LineHeight = latin ? 74 : double.NaN;
        var open = _natalDemo || Natal.SuggestionsOpen(DateTimeOffset.UtcNow) && Online.Enabled(_cfg);
        IdeaCard.IsVisible = open;
        IdeasBtn.IsVisible = open;
        NatalOverlay.IsVisible = true;
        if (_natalDemo || _settings.NatalSeen) return;
        _settings.NatalSeen = true;
        _settings.Save();
    }

    private void CloseNatal()
    {
        NatalOverlay.IsVisible = false;
        NatalArt.Source = null; // RAM: a arte grande sai da memória
        ScheduleTrim();
    }

    /// <summary>A contagem para 2027 e, depois da meia-noite, o FELIZ 2027. Com a tela aberta, uma vira a outra na hora.</summary>
    private void OpenNewYear()
    {
        _natalWait?.Stop();
        if (!NewYear.Showing(DateTime.Now)) return; // esperou uma tela sair e já passou das 18h do dia 1º
        ShowNewYear(DateTime.Now);
        _newYearTick ??= new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => SyncNewYear(DateTime.Now));
        _newYearTick.IsEnabled = !NewYear.Arrived(DateTime.Now);
    }

    private void ShowNewYear(DateTime now)
    {
        NewYearArt.Source ??= LoadArt("art/p10.jpg", 1280);
        var latin = Tr.Lang is not ("ru" or "fa"); // como no aviso de Natal
        NewYearTitle1.LineHeight = NewYearTitle2.LineHeight = latin ? 118 : double.NaN;
        SyncNewYear(now);
        NewYearOverlay.IsVisible = true;
    }

    private void SyncNewYear(DateTime now)
    {
        var arrived = NewYear.Arrived(now);
        NewYearBefore.IsVisible = !arrived;
        NewYearAfter.IsVisible = arrived;
        if (arrived) { _newYearTick?.Stop(); return; }
        var left = NewYear.Left(now);
        if (NewYearCount.Text != left) NewYearCount.Text = left;
    }

    private void CloseNewYear()
    {
        _newYearTick?.Stop();
        NewYearOverlay.IsVisible = false;
        NewYearArt.Source = null; // RAM: a arte grande sai da memória
        ScheduleTrim();
    }

    private void IdeaSay(string text, string color)
    {
        IdeaNote.Text = text;
        IdeaNote.Foreground = new SolidColorBrush(Color.Parse(color));
    }

    private async Task SendIdeaAsync()
    {
        if (_ideaSending) return;
        var text = (IdeaText.Text ?? "").Trim();
        // o mesmo básico do servidor, antes de mandar
        if (text.Count(char.IsLetter) < 15 || System.Text.RegularExpressions.Regex.Matches(text, @"\w{2,}").Count < 3)
        {
            IdeaSay(T("Conte um pouco mais da ideia (pelo menos uma frase)."), "#FFD166");
            IdeaText.Focus();
            return;
        }
        _ideaSending = true;
        IdeaSendBtn.IsEnabled = false;
        IdeaSay(T("Mandando..."), "#FFD166");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            using var resp = await GitHub.Http.PostAsync($"{_cfg.OnlineUrl.TrimEnd('/')}/sugestoes/enviar",
                Json(new { uid = _settings.InstallId, nick = (IdeaNick.Text ?? "").Trim(), texto = text, launcher = AppInfo.Version.ToString(3) }), timeout.Token);
            if (!resp.IsSuccessStatusCode)
            {
                IdeaSay((int)resp.StatusCode switch
                {
                    400 => T("Conte um pouco mais da ideia (pelo menos uma frase)."),
                    403 => T("O envio deste PC foi bloqueado: fale no Discord."),
                    410 => T("As sugestões de Natal já fecharam. Obrigado a todo mundo que mandou!"),
                    429 => T("Ainda não dá para mandar outra: é 1 por minuto e até 5 por pessoa. O que você escreveu continua aqui."),
                    _ => T("Não deu para mandar agora. O que você escreveu continua aqui."),
                }, "#FF9AA5");
                return;
            }
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(timeout.Token));
            var left = doc.RootElement.TryGetProperty("restam", out var r) ? r.GetInt32() : 0;
            IdeaText.Text = "";
            IdeaSay(left > 0 ? T("Recebida! Muito obrigado pelo presente. Tem mais uma? Pode mandar.") : T("Recebida! Muito obrigado pelo presente."), "#7EF0BD");
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { }
        catch { IdeaSay(T("Não deu para mandar agora. O que você escreveu continua aqui."), "#FF9AA5"); }
        finally
        {
            _ideaSending = false;
            IdeaSendBtn.IsEnabled = true;
        }
    }

    /// <summary>Para as prévias: "anonovo" a contagem; "anonovofim" depois da meia-noite.</summary>
    internal void DemoNewYear(string state) => ShowNewYear(state == "anonovofim" ? NewYear.Midnight : NewYear.Midnight.AddSeconds(-20952));

    /// <summary>Para as prévias: "anonovofundo" só os fogos; "natalneve" só a neve; "natal" o aviso com as sugestões; "natalfim" depois do dia 27.</summary>
    internal void DemoNatal(string state)
    {
        _natalDemo = true;
        _partyDemo = state == "anonovofundo";
        if (_partyDemo) { SyncSnow(); return; }
        IdeasBtn.IsVisible = true;
        SyncSnow();
        if (state == "natalneve") return;
        OpenNatal();
        if (state == "natalfim") IdeaCard.IsVisible = IdeasBtn.IsVisible = false;
    }
}
