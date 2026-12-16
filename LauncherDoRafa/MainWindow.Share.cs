using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// "Ajudar a distribuir" (TorrentShare), nas Configurações › Downloads: desligado de início, pergunta antes de ligar (com o
/// aviso do IP), só com o launcher aberto, pausa com o jogo aberto e mostra para quantos está enviando (aqui e na pílula de
/// cima). No fim de um download pelo torrent (presente ou CORRIGIR OS ARQUIVOS), convida uma vez.
/// </summary>
public partial class MainWindow
{
    private TorrentShare? _share;
    private CancellationTokenSource? _shareCts;
    private Task _shareWork = Task.CompletedTask;
    private DispatcherTimer? _shareTimer;
    private long _shareSentSeen;
    private bool _sharePausedForGame, _sharePausedByUser, _shareGameChecking, _sharePausedForDownload;
    /// <summary>O CORRIGIR OS ARQUIVOS baixou algo pelo torrent (para o convite no fim).</summary>
    private bool _shareRepairDownloaded;
    private DateTime _shareGameCheckedAt, _shareSavedAt;
    private string? _shareError;
    /// <summary>A prévia: o que a tela mostraria compartilhando (sem abrir conexão nenhuma).</summary>
    private TorrentShare.Status? _shareDemo;

    private ToggleSwitch _shareToggle = null!, _sharePauseGameToggle = null!;
    private Border _shareLive = null!;
    private Ellipse _shareDot = null!;
    private TextBlock _shareLiveTitle = null!, _shareLiveSub = null!, _sharePeers = null!, _shareRate = null!, _shareToday = null!, _shareSmallText = null!;
    private Button _sharePauseBtn = null!;
    private StackPanel _shareOptions = null!, _shareLimits = null!;
    private CheckBox _shareSmallCheck = null!, _shareWholeCheck = null!;
    private bool _shareSyncing;

    private static readonly (int Kb, string Label)[] ShareLimits = [(512, "512 KB/s"), (1024, "1 MB/s"), (3072, "3 MB/s"), (0, "Sem limite")];

    private void InitShare()
    {
        BuildShareRows();
        ShareAskYesBtn.Click += (_, _) => { ShareAskOverlay.IsVisible = false; SetShareEnabled(true); };
        ShareAskNoBtn.Click += (_, _) => { ShareAskOverlay.IsVisible = false; SyncShareRows(); };
        ShareOfferYesBtn.Click += (_, _) => { ShareOfferOverlay.IsVisible = false; SetShareEnabled(true); };
        ShareOfferNoBtn.Click += (_, _) => ShareOfferOverlay.IsVisible = false;
        SharePill.Click += (_, _) => OpenShareSettings();
        UpdatePill.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) PlaceSharePill(); };
        Closed += (_, _) => { SaveShareSent(force: true); _shareCts?.Cancel(); _ = StopShareCoreAsync(); };
        _shareTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _shareTimer.Tick += (_, _) => ShareTick();
        _shareTimer.Start();
        // dá tempo para o painel mandar os presentes (o torrent do jogo) antes de começar
        if (_settings.ShareEnabled && !PreviewMode) DispatcherTimer.RunOnce(() => RestartShare(), TimeSpan.FromSeconds(20));
    }

    private void OpenShareSettings()
    {
        _foldersTab = "share";
        FoldersSearch.Text = "";
        OpenPage(FoldersOverlay, OpenFolders);
        ApplyFoldersNav();
    }

    // ------------------------------------------------------------------ as linhas da tela

    private void BuildShareRows()
    {
        ShareRows.Children.Clear();
        var muted = new SolidColorBrush(Color.Parse("#A79FB7"));

        // 1) a chave
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        head.Classes.Add("cfgrow");
        var headText = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        title.Children.Add(new TextBlock { Text = T("Ajudar a distribuir"), FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        title.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#FF2A6D")), CornerRadius = new CornerRadius(6), Padding = new Thickness(5, 1), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = T("NOVO"), FontSize = 8.5, FontWeight = FontWeight.Black, LetterSpacing = 0.6, Foreground = Brushes.White },
        });
        headText.Children.Add(title);
        headText.Children.Add(new TextBlock
        {
            Text = T("Envia para outros jogadores os arquivos que você já baixou e o launcher conferiu. Quanto mais gente ajuda, mais rápido baixa para todo mundo."),
            FontSize = 10.5, Foreground = muted, TextWrapping = TextWrapping.Wrap,
        });
        head.Children.Add(headText);
        _shareToggle = new ToggleSwitch { OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        _shareToggle.Classes.Add("modtoggle");
        Grid.SetColumn(_shareToggle, 1);
        _shareToggle.IsCheckedChanged += (_, _) =>
        {
            if (_shareSyncing) return;
            if (_shareToggle.IsChecked == true && !_settings.ShareEnabled) AskShare();
            else if (_shareToggle.IsChecked != true && _settings.ShareEnabled) SetShareEnabled(false);
        };
        head.Children.Add(_shareToggle);
        ShareRows.Children.Add(head);

        // 2) o que está acontecendo agora
        _shareDot = new Ellipse { Width = 8, Height = 8, Fill = Green, VerticalAlignment = VerticalAlignment.Center };
        _shareLiveTitle = new TextBlock { FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White };
        _shareLiveSub = new TextBlock { FontSize = 10.5, Foreground = muted, TextWrapping = TextWrapping.Wrap };
        Control Stat(out TextBlock value, string label)
        {
            value = new TextBlock { Text = "—", FontSize = 14, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White };
            var sp = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            sp.Children.Add(value);
            sp.Children.Add(new TextBlock { Text = T(label), FontSize = 10, Foreground = muted });
            return sp;
        }
        _sharePauseBtn = new Button { Content = T("Pausar"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        _sharePauseBtn.Classes.Add("mk2"); _sharePauseBtn.Classes.Add("sm");
        _sharePauseBtn.Click += async (_, _) => await ToggleSharePauseAsync();
        var live = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto,Auto") };
        live.Children.Add(_shareDot);
        var liveText = new StackPanel { Spacing = 1, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        liveText.Children.Add(_shareLiveTitle);
        liveText.Children.Add(_shareLiveSub);
        Grid.SetColumn(liveText, 1); live.Children.Add(liveText);
        var c2 = Stat(out _sharePeers, "jogadores"); Grid.SetColumn(c2, 2); live.Children.Add(c2);
        var c3 = Stat(out _shareRate, "enviando"); Grid.SetColumn(c3, 3); live.Children.Add(c3);
        var c4 = Stat(out _shareToday, "hoje"); Grid.SetColumn(c4, 4); live.Children.Add(c4);
        Grid.SetColumn(_sharePauseBtn, 5); live.Children.Add(_sharePauseBtn);
        _shareLive = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1D1424")), BorderBrush = new SolidColorBrush(Color.Parse("#3A2A40")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11), Padding = new Thickness(12, 10), Margin = new Thickness(0, 2, 0, 8), Child = live,
        };
        ShareRows.Children.Add(_shareLive);

        // 3) as opções
        _shareOptions = new StackPanel { Spacing = 0 };
        var limitRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        limitRow.Classes.Add("cfgrow");
        limitRow.Children.Add(RowText(T("Limite de envio"), T("O máximo que sai da sua internet")));
        _shareLimits = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (kb, label) in ShareLimits)
        {
            var b = new Button { Classes = { "libfilter" }, Content = new TextBlock { Text = T(label) }, Tag = kb };
            b.Click += async (_, _) =>
            {
                _settings.ShareLimitKB = kb;
                _settings.Save();
                SyncShareRows();
                if (_share is { } s) await s.SetLimitAsync(kb * 1024);
            };
            _shareLimits.Children.Add(b);
        }
        Grid.SetColumn(_shareLimits, 1);
        limitRow.Children.Add(_shareLimits);
        _shareOptions.Children.Add(limitRow);

        var pauseRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        pauseRow.Classes.Add("cfgrow");
        pauseRow.Children.Add(RowText(T("Pausar enquanto o jogo está aberto"), T("Não usa a internet nem o disco durante a partida")));
        _sharePauseGameToggle = new ToggleSwitch { OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        _sharePauseGameToggle.Classes.Add("modtoggle");
        _sharePauseGameToggle.IsCheckedChanged += (_, _) =>
        {
            if (_shareSyncing) return;
            _settings.SharePauseInGame = _sharePauseGameToggle.IsChecked == true;
            _settings.Save();
        };
        Grid.SetColumn(_sharePauseGameToggle, 1);
        pauseRow.Children.Add(_sharePauseGameToggle);
        _shareOptions.Children.Add(pauseRow);

        var what = new StackPanel { Spacing = 4, Margin = new Thickness(0, 8, 0, 8) };
        what.Children.Add(new TextBlock { Text = T("O que compartilhar"), FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        _shareSmallCheck = new CheckBox { IsChecked = true, IsEnabled = false, FontSize = 11, Foreground = Brushes.White };
        _shareSmallText = new TextBlock { FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#DDDDDD")), TextWrapping = TextWrapping.Wrap };
        _shareSmallCheck.Content = _shareSmallText;
        _shareWholeCheck = new CheckBox
        {
            FontSize = 11, Foreground = Brushes.White,
            Content = new TextBlock { Text = T("A pasta do jogo inteira · lê o disco todo uma vez para conferir"), FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#DDDDDD")), TextWrapping = TextWrapping.Wrap },
        };
        _shareWholeCheck.IsCheckedChanged += (_, _) =>
        {
            if (_shareSyncing) return;
            _settings.ShareWholeGame = _shareWholeCheck.IsChecked == true;
            _settings.Save();
            if (_settings.ShareEnabled) RestartShare();
        };
        what.Children.Add(_shareSmallCheck);
        what.Children.Add(_shareWholeCheck);
        _shareOptions.Children.Add(what);
        ShareRows.Children.Add(_shareOptions);

        ShareRows.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#221D28")), Margin = new Thickness(0, 2, 0, 8) });
        ShareRows.Children.Add(new TextBlock
        {
            Text = "⚠ " + T("Quem compartilha aparece com o próprio IP na lista pública de fontes do torrent, como acontece durante o download, só que por mais tempo. Em alguns países o provedor pode mandar aviso. Desligue quando quiser: nada fica rodando depois de fechar o launcher."),
            FontSize = 10.5, Foreground = Yellow, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        });
        SyncShareRows();
    }

    /// <summary>
    /// Quanto do torrent do jogo entra sem a pasta inteira. Separado (e sem inline): se a DLL do MonoTorrent não carrega
    /// (painel, 25/11 a 02/12: 19 PCs), o erro fica nesta chamada e não na montagem da tela.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static long? ShareSmallBytes() => TorrentRepair.GameTorrent() is { } t ? TorrentShare.SmallBytes(t) : null;

    private static StackPanel RowText(string title, string sub)
    {
        var sp = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        sp.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = sub, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextWrapping = TextWrapping.Wrap });
        return sp;
    }

    private void SyncShareRows()
    {
        _shareSyncing = true;
        try
        {
            _shareToggle.IsChecked = _settings.ShareEnabled;
            _sharePauseGameToggle.IsChecked = _settings.SharePauseInGame;
            _shareWholeCheck.IsChecked = _settings.ShareWholeGame;
            foreach (var b in _shareLimits.Children.OfType<Button>()) b.Classes.Set("selected", b.Tag is int kb && kb == _settings.ShareLimitKB);
            long? small = null;
            try { small = ShareSmallBytes(); } catch { /* a DLL do MonoTorrent não carregou */ }
            _shareSmallText.Text = T("Os presentes e os arquivos pequenos do jogo") + (small is > 0 ? " · " + TorrentRepair.Fmt(small.Value) : "")
                                   + " · " + T("os que mais ajudam no CORRIGIR OS ARQUIVOS");
            _shareLive.IsVisible = _settings.ShareEnabled;
            _shareOptions.Opacity = _settings.ShareEnabled ? 1 : 0.55;
        }
        finally { _shareSyncing = false; }
        ShowShareStatus();
    }

    // ------------------------------------------------------------------ ligar e desligar

    private void AskShare()
    {
        ShareAskLimit.Text = _settings.ShareLimitKB > 0
            ? F("Envia no máximo {0} (dá para mudar), só dos arquivos que o launcher já conferiu.", ShareLimitText(_settings.ShareLimitKB))
            : T("Envia sem limite (dá para mudar), só dos arquivos que o launcher já conferiu.");
        ShareAskOverlay.IsVisible = true;
    }

    private string ShareLimitText(int kb) => kb <= 0 ? T("Sem limite") : kb >= 1024 ? $"{kb / 1024.0:0.#} MB/s".Replace('.', ',') : $"{kb} KB/s";

    private void SetShareEnabled(bool on)
    {
        _settings.ShareEnabled = on;
        _settings.ShareOffered = true; // decidiu: o convite não aparece mais
        _settings.Save();
        _sharePausedByUser = false;
        SyncShareRows();
        if (on) RestartShare();
        else _ = StopShareAsync();
    }

    /// <summary>Para (se estiver) e começa de novo com o que tem agora (a pasta do jogo, os presentes, as opções).</summary>
    private void RestartShare()
    {
        if (PreviewMode) return;
        var prev = _shareWork;
        _shareWork = RestartShareCoreAsync(prev);
    }

    private async Task RestartShareCoreAsync(Task prev)
    {
        try { await prev; } catch { /* a anterior já disse */ }
        await StopShareCoreAsync();
        if (!_settings.ShareEnabled || _sharePausedByUser) { ShowShareStatus(); return; }
        _shareError = null;
        var cts = _shareCts = new CancellationTokenSource();
        var gameDir = HasFolder ? _settings.GamePath : null;
        var whole = _settings.ShareWholeGame;
        TorrentShare? share = null;
        try
        {
            var items = await Task.Run(() => TorrentShare.Items(_settings, gameDir), cts.Token);
            share = new TorrentShare(_settings.ShareLimitKB * 1024);
            _share = share;
            _shareSentSeen = 0;
            ShowShareStatus();
            await Task.Run(() => share.StartAsync(items, whole, cts.Token), cts.Token);
            if (_sharePausedForGame) await share.PauseAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _shareError = ex.Message;
            if (share is not null) { try { await share.DisposeAsync(); } catch { } if (ReferenceEquals(_share, share)) _share = null; }
        }
        ShowShareStatus();
    }

    private Task StopShareAsync()
    {
        var prev = _shareWork;
        _shareWork = Task.Run(async () => { try { await prev; } catch { } await StopShareCoreAsync(); });
        return _shareWork;
    }

    private async Task StopShareCoreAsync()
    {
        _shareCts?.Cancel();
        var s = _share;
        _share = null;
        if (s is not null)
        {
            SaveShareSent(s.Snapshot().Sent, force: true);
            try { await s.DisposeAsync(); } catch { /* ignora */ }
        }
        Dispatcher.UIThread.Post(ShowShareStatus);
    }

    private async Task ToggleSharePauseAsync()
    {
        _sharePausedByUser = !_sharePausedByUser;
        if (_sharePausedByUser) await StopShareAsync();
        else RestartShare();
        ShowShareStatus();
    }

    /// <summary>O conserto pelo torrent e o download dos presentes mexem nos mesmos arquivos: para antes, volta depois.</summary>
    private Task PauseShareForDownloadAsync()
    {
        if (_share is null) return Task.CompletedTask;
        _sharePausedForDownload = true;
        return StopShareAsync();
    }

    /// <summary>Terminou um download pelo torrent: volta a compartilhar e, se baixou algo, convida (uma vez).</summary>
    private void AfterTorrentDownload(bool downloaded)
    {
        if (_settings.ShareEnabled && !_sharePausedByUser && (_sharePausedForDownload || downloaded)) RestartShare();
        _sharePausedForDownload = false;
        if (downloaded && !_settings.ShareEnabled && !_settings.ShareOffered) OfferShare();
    }

    private void OfferShare()
    {
        ShareOfferText.Text = F("Continue enviando os arquivos que você baixou para outros jogadores enquanto o launcher fica aberto. No máximo {0} e pausa quando o jogo abre.",
            ShareLimitText(_settings.ShareLimitKB));
        _settings.ShareOffered = true;
        _settings.Save();
        ShareOfferOverlay.IsVisible = true;
    }

    // ------------------------------------------------------------------ a cada 2 s

    private void ShareTick()
    {
        var s = _share;
        if (s is not null && _settings.SharePauseInGame && !_shareGameChecking && DateTime.UtcNow - _shareGameCheckedAt > TimeSpan.FromSeconds(5))
        {
            _shareGameChecking = true;
            _shareGameCheckedAt = DateTime.UtcNow;
            _ = Task.Run(async () =>
            {
                try
                {
                    var running = SaveBackups.GameRunning();
                    if (running && !_sharePausedForGame) { _sharePausedForGame = true; await s.PauseAsync(); }
                    else if (!running && _sharePausedForGame) { _sharePausedForGame = false; await s.ResumeAsync(); }
                }
                catch { /* na próxima */ }
                finally { _shareGameChecking = false; }
            });
        }
        else if (s is not null && !_settings.SharePauseInGame && _sharePausedForGame)
        {
            _sharePausedForGame = false;
            _ = s.ResumeAsync();
        }
        if (s is not null) SaveShareSent(s.Snapshot().Sent);
        ShowShareStatus();
    }

    /// <summary>Soma o que saiu ao "hoje" (que zera quando o dia muda).</summary>
    private void SaveShareSent(long sentNow = -1, bool force = false)
    {
        var day = DateTime.Now.ToString("yyyy-MM-dd");
        if (_settings.ShareDay != day) { _settings.ShareDay = day; _settings.ShareSentToday = 0; }
        if (sentNow >= 0)
        {
            if (sentNow > _shareSentSeen) _settings.ShareSentToday += sentNow - _shareSentSeen;
            _shareSentSeen = sentNow;
        }
        if (force || DateTime.UtcNow - _shareSavedAt > TimeSpan.FromMinutes(1))
        {
            _shareSavedAt = DateTime.UtcNow;
            try { _settings.Save(); } catch { /* na próxima */ }
        }
    }

    private void ShowShareStatus()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(ShowShareStatus); return; }
        if (_shareLive is null) return;
        var st = _shareDemo ?? _share?.Snapshot();
        var muted = new SolidColorBrush(Color.Parse("#A79FB7"));
        string title, sub;
        IBrush dot;
        if (_sharePausedByUser) { title = T("Pausado"); sub = T("Você pausou. Volta quando clicar em Continuar (ou na próxima vez que abrir o launcher)."); dot = Yellow; }
        else if (_shareError is { } err) { title = T("Não deu para compartilhar"); sub = err; dot = Red; }
        else if (st is null) { title = T("Começando…"); sub = T("Só enquanto o launcher está aberto. Pausa sozinho quando o jogo abre."); dot = muted; }
        else switch (st.State)
        {
            case TorrentShare.State.Starting:
                title = T("Começando…"); sub = T("Só enquanto o launcher está aberto. Pausa sozinho quando o jogo abre."); dot = muted; break;
            case TorrentShare.State.Checking:
                title = F("Conferindo os arquivos… {0}%", st.CheckPercent.ToString("0"));
                sub = T("Só na primeira vez (ou quando um arquivo muda): o launcher confere pelo torrent o que pode enviar."); dot = Yellow; break;
            case TorrentShare.State.Paused:
                title = T("Pausado: o jogo está aberto"); sub = T("Volta sozinho quando o jogo fechar."); dot = Yellow; break;
            case TorrentShare.State.Nothing:
                title = T("Nada para compartilhar ainda");
                sub = T("Nenhum arquivo daqui bate com os torrents do launcher (a pasta do jogo precisa ser a da versão 1.0.2.1)."); dot = muted; break;
            default:
                title = T("Compartilhando agora");
                sub = F("{0} prontos para enviar. Só enquanto o launcher está aberto; pausa sozinho quando o jogo abre.", TorrentRepair.Fmt(st.Ready)); dot = Green; break;
        }
        _shareLiveTitle.Text = title;
        _shareLiveSub.Text = sub;
        _shareDot.Fill = dot;
        var sharing = st is { State: TorrentShare.State.Sharing } && !_sharePausedByUser;
        _sharePeers.Text = sharing ? st!.Peers.ToString() : "—";
        _shareRate.Text = sharing ? RateText(st!.UpRate) : "—";
        _shareToday.Text = _settings.ShareDay == DateTime.Now.ToString("yyyy-MM-dd") && _settings.ShareSentToday > 0 ? TorrentRepair.Fmt(_settings.ShareSentToday) : "0";
        _sharePauseBtn.Content = _sharePausedByUser ? T("Continuar") : T("Pausar");
        _sharePauseBtn.IsVisible = _settings.ShareEnabled;
        // a pílula de cima: só enviando de verdade
        SharePill.IsVisible = _settings.ShareEnabled && sharing && st!.Peers > 0;
        if (SharePill.IsVisible)
        {
            SharePillText.Text = st!.Peers.ToString();
            ToolTip.SetTip(SharePill, F("Compartilhando: enviando para {0} jogadores ({1}). Clique para ver.", st.Peers, RateText(st.UpRate)));
        }
        PlaceSharePill();
    }

    private static string RateText(long bytesPerSecond) =>
        bytesPerSecond >= 1 << 20 ? $"{bytesPerSecond / (double)(1 << 20):0.0} MB/s".Replace('.', ',') : $"{bytesPerSecond / 1024} KB/s";

    /// <summary>A pílula fica à esquerda da do launcher novo, quando as duas aparecem.</summary>
    private void PlaceSharePill() =>
        SharePill.Margin = new Thickness(0, 0, UpdatePill.IsVisible ? UpdatePill.Bounds.Width + 16 : 8, 0);

    // ------------------------------------------------------------------ prévia

    /// <summary>"configcompartilhar": ligado e enviando; "compartilharpergunta": a pergunta; "compartilharconvite": o convite.</summary>
    private void DemoShare(string state)
    {
        _settings.ShareEnabled = state == "configcompartilhar";
        _settings.ShareDay = DateTime.Now.ToString("yyyy-MM-dd");
        _settings.ShareSentToday = (long)(3.4 * (1L << 30));
        _shareDemo = new TorrentShare.Status(TorrentShare.State.Sharing, 100, 12, 31, 820 * 1024, 0, (long)(1.7 * (1L << 30)), 1);
        SyncShareRows();
        if (state is "configcompartilhar" or "compartilharpergunta") OpenShareSettings();
        if (state == "compartilharpergunta") AskShare();
        if (state == "compartilharconvite") { _settings.ShareOffered = false; _shareDemo = null; OfferShare(); }
    }
}
