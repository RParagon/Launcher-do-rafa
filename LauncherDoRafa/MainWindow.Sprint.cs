using System.Net.Http.Json;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// A meta curta da caixinha (o "sprint" do /doar/meta, servidor-online/doacao.py): quanto entrou no período, a meta e até
/// quando. Ex.: R$ 1.500 até segunda 23:59 para a próxima atualização sair antes de terça.
/// </summary>
public sealed record DonationSprint(double Goal, double Raised, int Donations, DateTimeOffset Until, bool Reached)
{
    /// <summary>Quanto tempo a faixa ainda mostra "meta batida" depois do fim (como no site).</summary>
    public static readonly TimeSpan ShowReachedFor = TimeSpan.FromDays(2);

    public double Percent => Goal <= 0 ? 0 : Math.Clamp(Raised * 100 / Goal, 0, 100);

    /// <summary>O "sprint" de dentro da resposta do /doar/meta; null sem meta curta (ou sem o campo, no servidor antigo).</summary>
    public static DonationSprint? Parse(JsonElement root)
    {
        try
        {
            if (!root.TryGetProperty("sprint", out var s) || s.ValueKind != JsonValueKind.Object) return null;
            var goal = s.GetProperty("meta").GetDouble();
            var until = s.GetProperty("ate").GetDouble();
            if (goal <= 0 || until <= 0) return null;
            var raised = s.TryGetProperty("arrecadado", out var a) && a.TryGetDouble(out var r) ? r : 0;
            var n = s.TryGetProperty("doacoes", out var d) && d.TryGetInt32(out var k) ? k : 0;
            var reached = s.TryGetProperty("batida", out var b) && b.ValueKind == JsonValueKind.True || raised >= goal;
            return new DonationSprint(goal, raised, n, DateTimeOffset.FromUnixTimeMilliseconds((long)(until * 1000)), reached);
        }
        catch { return null; }
    }

    /// <summary>A faixa aparece: durante a meta, e por 2 dias depois se ela bateu. Acabou sem bater, some.</summary>
    public bool Visible(DateTimeOffset now) => now <= Until || Reached && now <= Until + ShowReachedFor;

    /// <summary>"faltam 1d 14h" / "faltam 3h 20min" / "faltam 12min"; vazio depois do fim.</summary>
    public static string Left(TimeSpan t)
    {
        if (t <= TimeSpan.Zero) return "";
        if (t.TotalDays >= 1) return Tr.F("faltam {0}d {1}h", (int)t.TotalDays, t.Hours);
        if (t.TotalHours >= 1) return Tr.F("faltam {0}h {1}min", (int)t.TotalHours, t.Minutes);
        return Tr.F("faltam {0}min", Math.Max(1, (int)Math.Ceiling(t.TotalMinutes)));
    }
}

public partial class MainWindow
{
    private DonationSprint? _sprint;
    private bool _sprintClosed;
    private DispatcherTimer? _sprintTimer;
    private DateTime _sprintFetched;
    /// <summary>O que vem na próxima atualização: a "Próxima versão" do NOVIDADES.md do main no GitHub.</summary>
    private List<string> _sprintComing = [];

    private void InitSprint()
    {
        SprintBtn.Click += (_, _) => OpenDonate();
        SprintClose.Click += (_, _) => { _sprintClosed = true; ShowSprint(); }; // só nesta abertura
        SprintBanner.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) PlacePages(); };
        if (PreviewMode) return;
        _ = LoadSprintAsync();
        // o tempo que falta anda a cada 30 s; o valor é buscado de novo a cada 5 min
        _sprintTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _sprintTimer.Tick += (_, _) =>
        {
            if (DateTime.Now - _sprintFetched >= TimeSpan.FromMinutes(5)) _ = LoadSprintAsync();
            else ShowSprint();
        };
        _sprintTimer.Start();
    }

    private async Task LoadSprintAsync()
    {
        _sprintFetched = DateTime.Now;
        if (!Online.Enabled(_cfg)) return;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var doc = await GitHub.Http.GetFromJsonAsync<JsonDocument>($"{_cfg.OnlineUrl.TrimEnd('/')}/doar/meta", timeout.Token);
            if (doc is null) return;
            _sprint = DonationSprint.Parse(doc.RootElement);
            if (doc.RootElement.TryGetProperty("ativo", out var a) && a.ValueKind == JsonValueKind.True) _donateServer = true;
        }
        catch { /* sem resposta agora: fica o que já tinha */ }
        if (_sprint is not null)
            try
            {
                // o launcher instalado leva o NOVIDADES.md da versão dele; o que vem está no do main, que muda a cada merge
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var md = await GitHub.Http.GetStringAsync(
                    $"https://raw.githubusercontent.com/{_cfg.LauncherOwner}/{_cfg.LauncherRepo}/main/NOVIDADES.md", timeout.Token);
                _sprintComing = Changelog.Upcoming(md);
            }
            catch { /* sem a lista agora: o botão fica escondido */ }
        Dispatcher.UIThread.Post(ShowSprint);
    }

    /// <summary>A lista do O QUE VEM: etiqueta (NOVO/CORRIGIDO/MELHOROU), título e frase, como no O QUE MUDOU.</summary>
    private void BuildSprintComing()
    {
        SprintComingList.Children.Clear();
        SprintComingTitle.Text = F("Na próxima atualização ({0})", _sprintComing.Count);
        foreach (var item in _sprintComing)
        {
            var (tag, color) = WhatsNewKind(item);
            var (title, body) = WhatsNewSplit(Tr.News(item));
            var text = new StackPanel { Spacing = 2 };
            if (title is not null) text.Children.Add(new TextBlock { Text = title.Replace("**", ""), FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            text.Children.Add(new TextBlock { Text = body.Replace("**", ""), FontSize = 11.5, LineHeight = 16, Foreground = new SolidColorBrush(Color.Parse("#CCFFFFFF")), TextWrapping = TextWrapping.Wrap });
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            row.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse(color)) { Opacity = 0.16 }, BorderBrush = new SolidColorBrush(Color.Parse(color)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 1), Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Top, MinWidth = 74,
                Child = new TextBlock { Text = T(tag), FontSize = 9, FontWeight = FontWeight.ExtraBold, Foreground = new SolidColorBrush(Color.Parse(color)), HorizontalAlignment = HorizontalAlignment.Center },
            });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            SprintComingList.Children.Add(row);
        }
        SprintComingNote.Text = _sprint is { Reached: true }
            ? T("Obrigado por ajudar! 💜 A lista cresce a cada novidade pronta.")
            : T("Chega na próxima atualização. A lista cresce a cada novidade pronta.");
    }

    private void ShowSprint() => ShowSprint(DateTimeOffset.Now);

    private void ShowSprint(DateTimeOffset now)
    {
        if (_sprint is not { } s || _sprintClosed || !s.Visible(now)) { SprintBanner.IsVisible = false; return; }
        var money = Tr.Culture.Name.StartsWith("pt") ? new System.Globalization.CultureInfo("pt-BR") : Tr.Culture;
        var ended = now > s.Until;
        // 13/12: a grande atualização já saiu; a meta fica para quem puder ajudar, com o aviso de terça (pedido do usuário)
        SprintTitle.Text = s.Reached ? T("🎉 Meta batida!") : T("💜 Meta da caixinha");
        SprintText.Text = s.Reached
            ? T("Obrigado a cada um! Na terça tem novidade grande. 💜")
            : T("Vem algo grande na terça! Quem puder ajudar, cada real conta.");
        SprintRaised.Text = "R$ " + s.Raised.ToString(s.Raised >= 100 ? "N0" : "N2", money);
        SprintGoal.Text = F("de R$ {0}", s.Goal.ToString("N0", money)) + "  ·  " + s.Percent.ToString("0", Tr.Culture) + "%"
                          + (s.Donations > 0 ? "  ·  " + (s.Donations == 1 ? T("1 doação") : F("{0} doações", s.Donations.ToString("N0", Tr.Culture))) : "");
        SprintLeft.Text = ended ? "" : DonationSprint.Left(s.Until - now);
        SprintBar.Value = Math.Max(s.Percent, 2);
        SprintBtn.Content = T("AJUDAR");
        SprintBtn.IsVisible = !s.Reached && !ended && (DonateOn || PreviewMode);
        SprintInfoBtn.IsVisible = _sprintComing.Count > 0;
        SprintInfoText.Text = T("O QUE VEM");
        if (_sprintComing.Count > 0) BuildSprintComing();
        Avalonia.Controls.ToolTip.SetTip(SprintBanner, T("Doações pela caixinha do launcher e pelo site. O launcher continua grátis para todo mundo."));
        SprintBanner.IsVisible = true;
    }

    /// <summary>
    /// A marca da meta curta nas barras da caixinha (Mural e biblioteca), que mostram o total contra a meta grande
    /// (R$ 5.000): um risco nos R$ 1.500 e "faltam R$ 327 para a atualização sair antes de terça". Só quando a meta curta
    /// conta o total (o servidor soma desde o começo) e cabe dentro da grande.
    /// </summary>
    private void ShowSprintMark(Canvas layer, TextBlock text, double raised, int bigGoal)
    {
        var s = _sprint;
        var on = s is not null && s.Visible(DateTimeOffset.Now) && bigGoal > 0 && s.Goal < bigGoal && Math.Abs(s.Raised - raised) < 1;
        layer.IsVisible = text.IsVisible = on;
        if (!on) return;
        var money = Tr.Culture.Name.StartsWith("pt") ? new System.Globalization.CultureInfo("pt-BR") : Tr.Culture;
        var goal = "R$ " + s!.Goal.ToString("N0", money);
        text.Text = s.Reached
            ? F("🎉 {0} batidos! Obrigado 💜", goal)
            : F("🚀 Faltam R$ {0} para {1}. Vem algo grande na terça!", Math.Ceiling(s.Goal - raised).ToString("N0", money), goal);
        void Place()
        {
            layer.Children.Clear();
            var x = Math.Round(layer.Bounds.Width * s.Goal / bigGoal);
            if (layer.Bounds.Width <= 0) return;
            var tick = new Border { Width = 3, Height = layer.Height + 8, CornerRadius = new CornerRadius(2), Background = s.Reached ? new SolidColorBrush(Color.Parse("#3DDC97")) : Brushes.White,
                                    BoxShadow = BoxShadows.Parse("0 0 6 0 #CC9FE6FF") };
            Canvas.SetLeft(tick, x - 1.5);
            Canvas.SetTop(tick, -4);
            layer.Children.Add(tick);
            Avalonia.Controls.ToolTip.SetTip(layer, F("Meta para a próxima atualização: {0}", goal));
        }
        layer.SizeChanged -= OnMarkSize;
        layer.SizeChanged += OnMarkSize;
        layer.Tag = (Action)Place;
        Place();
    }

    private static void OnMarkSize(object? sender, SizeChangedEventArgs e)
    {
        if (sender is Canvas { Tag: Action place }) place();
    }

    /// <summary>Prévia: "metafds" (no meio da meta), "metafdsinfo" (com o O QUE VEM aberto) e "metafdsbatida".</summary>
    private void DemoSprint(string state)
    {
        var now = DateTimeOffset.Now;
        _sprint = state == "metafdsbatida"
            ? new DonationSprint(1500, 1612.40, 58, now.AddHours(-3), true)
            : new DonationSprint(1500, 620, 23, now.AddDays(1).AddHours(14).AddMinutes(5), false);
        _sprintComing = Changelog.Upcoming(DemoComing);
        ShowSprint(now);
        if (state == "metafdsinfo") Dispatcher.UIThread.Post(() => SprintInfoBtn.Flyout?.ShowAt(SprintInfoBtn), DispatcherPriority.Background);
    }

    private const string DemoComing = """
        ## Próxima versão

        - Novos saves prontos em SAVES > Escolher um save: o Capítulo 1 inteiro (missões 1 a 19) e o começo do Capítulo 3 (missões 1 a 5), com um save em cada missão.
        - Nova faixa da meta em cima do launcher: quanto a caixinha já juntou, quanto falta e quanto tempo resta.
        - Novo menu nos cartões de SAVES: botão direito para abrir a pasta, fazer backup ou apagar um save.

        ## v4.0.7 · 13/12/2026

        - Isto já saiu.
        """;
}
