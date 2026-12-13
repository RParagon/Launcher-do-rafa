using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using QRCoder;

namespace LauncherDoRafa;

/// <summary>
/// VÍDEOS DA COMUNIDADE na página do port (embaixo dos cartões, como nas lojas de jogos): vídeos de quem joga (com o áudio do jogo e o launcher aparecendo), com as especificações
/// do PC de quem gravou, aprovados no painel (servidor-online/videos.py). Assistir: no próprio launcher (VideoPlayerHost),
/// ou no navegador sem o WebView2. Mandar: um por PC por port, até 300 MB (MP4), com um Pix de R$ 1 (contra spam); o dono
/// troca quando quiser (o novo passa por aprovação; o servidor pode pôr uma espera, VIDEO_REPLACE_DAYS). Sem limite de vídeos por port (o servidor manda "max": 0);
/// se o servidor puser um teto (VIDEO_MAX_APPROVED), com ele cheio o launcher manda para o canal de specs e prints do Discord.
/// O Pix só é pedido depois de o servidor dizer que o envio vai ser aceito.
/// </summary>
public partial class MainWindow
{
    private sealed record VideoItem(long Id, string Nick, double Ts, double Mb, List<(string Key, string Value)> Specs, bool Thumb);

    private JsonElement? _videosInfo;
    private string _videosPort = "";
    private string? _videoFile;
    private string _videoPixPayload = "";
    private int _videoReq;
    private bool _videoSending;
    private static readonly HttpClient VideoUpload = new() { Timeout = TimeSpan.FromHours(3) };

    private void InitVideos()
    {
        // o selo VÍDEOS ao lado das etiquetas leva até a galeria, embaixo dos cartões
        VideosBtn.Click += (_, _) => ScrollToVideos();
        VideosAllBtn.Click += (_, _) => { _videosMine = false; ShowVideos(); };
        VideosMineBtn.Click += (_, _) => { _videosMine = true; ShowVideos(); };
        PortScroll.SizeChanged += (_, _) => SizeVideos();
        PortScroll.ScrollChanged += (_, _) => SyncVideosTab();
        VideosNote.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Avalonia.Threading.Dispatcher.UIThread.Post(SizeVideos); };
        LibraryView.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && LibraryView.IsVisible && _videosMode) SetVideosMode(false); };
        VideosDiscordBtn.Click += (_, _) => OpenUrl(_cfg.DiscordInvite);
        VideoPlayerCloseBtn.Click += (_, _) => CloseVideoPlayer();
        VideoPlayerBrowserBtn.Click += (_, _) => { if (_playing is { } p) { CloseVideoPlayer(); OpenUrl(VideoLink(p.Id)); } };
        VideoPlayerShareBtn.Click += async (_, _) => { if (_playing is { } p) await CopyVideoLinkAsync(p.Id, VideoPlayerShareBtn, T("🔗 COPIAR LINK")); };
        KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape && VideoPlayerOverlay.IsVisible) { CloseVideoPlayer(); e.Handled = true; } };
        SizeChanged += (_, _) => { if (VideoPlayerOverlay.IsVisible) FitVideoPlayer(); };
        VideoPlayerSlot.SizeChanged += (_, e) => { if (VideoPlayerHostBox.Content is VideoPlayerHost h) h.Fill(e.NewSize); };
        VideosShareBtn.Click += async (_, _) => { if (_myVideoId is { } id) await CopyVideoLinkAsync(id, VideosShareBtn, T("Copiar o link do meu vídeo")); };
        VideosSendBtn.Click += (_, _) =>
        {
            VideosSendPanel.IsVisible = !VideosSendPanel.IsVisible;
            if (VideosSendPanel.IsVisible) ResetVideoSend();
        };
        VideosPickBtn.Click += async (_, _) => await PickVideoAsync();
        VideosCopyPixBtn.Click += async (_, _) =>
        {
            if (Clipboard is { } cb && _videoPixPayload.Length > 0) await cb.SetTextAsync(_videoPixPayload);
            VideosCopyPixBtn.Content = T("✓ COPIADO");
            await Task.Delay(2000);
            VideosCopyPixBtn.Content = T("COPIAR PIX");
        };
        // a primeira tela da página do port (banner e cartões) tem a altura da janela; a galeria fica logo abaixo
        // 24 px a menos: o atalho VÍDEOS DA COMUNIDADE fica embaixo dos cartões, e não por cima do texto deles
        PortScroll.SizeChanged += (_, e) => { ContentGrid.Height = e.NewSize.Height; UpdateScrollHint(); };
        // a sombra de baixo: mostra que a página continua (os vídeos), e some ao rolar
        PortScroll.ScrollChanged += (_, _) => UpdateScrollHint();
        PortScroll.PropertyChanged += (_, e) => { if (e.Property == Visual.IsVisibleProperty || e.Property == Layoutable.MarginProperty) UpdateScrollHint(); };
        PortScrollHintBtn.Click += (_, _) => ScrollToVideos();
        // a página do port rola de tela em tela: a do JOGAR e a dos vídeos, cada uma enchendo a janela (antes parava
        // no meio e os vídeos apareciam cortados embaixo); depois dos vídeos, os detalhes rolam normal
        PortScroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (!VideosSection.IsVisible || e.Delta.Y == 0) return;
            var vy = VideosSection.TranslatePoint(new Point(0, 0), PortStack)?.Y ?? 0;
            if (vy <= 0) return;
            var o = PortScroll.Offset.Y;
            if (e.Delta.Y < 0 && o < vy - 1) { SizeVideos(); PortScroll.Offset = new Vector(0, vy); e.Handled = true; }
            else if (e.Delta.Y > 0 && o > 1 && o <= vy + 1) { PortScroll.Offset = default; e.Handled = true; }
            else if (e.Delta.Y > 0 && o > vy + 1 && o < vy + 80) { PortScroll.Offset = new Vector(0, vy); e.Handled = true; }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// A sombra na borda de baixo da página do port: aparece enquanto tem conteúdo embaixo (os vídeos) e a pessoa ainda
    /// está no topo; some suave ao rolar. Fica na mesma margem da PortScroll (que muda com o tamanho da janela).
    /// </summary>
    private void UpdateScrollHint()
    {
        var m = PortScroll.Margin;
        PortScrollHint.Margin = new Thickness(m.Left, 0, m.Right, m.Bottom);
        var below = PortScroll.Extent.Height - PortScroll.Viewport.Height - PortScroll.Offset.Y;
        var show = PortScroll.IsVisible && below > 24;
        // a sombra de baixo agora é só a da janela (toca a borda e vai de ponta a ponta); esta, com margem, sobrava
        PortScrollHint.IsVisible = false;
        PortScrollHint.Opacity = show ? (PortScroll.Offset.Y < 40 ? 1 : 0.55) : 0;
        PortScrollHintBtn.IsVisible = false; // o atalho agora é o botão VÍDEOS, ao lado do CONFIGURAR
        PortScrollHintText.Text = T("VÍDEOS DA COMUNIDADE");
    }

    private string VideosBase => $"{_cfg.OnlineUrl.TrimEnd('/')}/videos";

    /// <summary>O vídeo aprovado desta pessoa no port aberto (para o COPIAR O LINK DO MEU VÍDEO). null = não tem.</summary>
    private long? _myVideoId;

    /// <summary>O vídeo tocando no player do launcher (null = fechado).</summary>
    private VideoItem? _playing;
    /// <summary>A miniatura clicada (para o player crescer a partir dela e voltar para ela ao fechar).</summary>
    private Control? _playingFrom;
    private int _playerAnim; // cada animação nova cancela a anterior

    /// <summary>
    /// Assiste no próprio launcher: o cartão do player sai da miniatura clicada e cresce, fluido, até cobrir a área do
    /// port; aí o vídeo começa. Sem o WebView2 neste PC, abre no navegador, como antes.
    /// </summary>
    private void PlayVideo(VideoItem it, Control from, IImage? poster)
    {
        if (!VideoPlayerHost.Available) { OpenUrl(VideoLink(it.Id)); return; }
        _playing = it;
        _playingFrom = from;
        string Spec(string key) => it.Specs.FirstOrDefault(s => s.Key == key).Value ?? "";
        VideoPlayerTitle.Text = F("{0} jogando o {1}", it.Nick, PortName(PortKey));
        VideoPlayerSub.Text = string.Join(" · ", new[] { Spec("Placa"), Spec("Processador"), Spec("RAM"),
            Spec("FPS médio") is { Length: > 0 } f ? F("{0} FPS", f) : "" }.Where(x => x.Length > 0));
        VideoPlayerPoster.Source = poster;
        VideoPlayerPoster.IsVisible = true;
        VideoPlayerHostBox.Content = null;
        VideoPlayerOverlay.IsVisible = true;

        var start = RectOf(from) ?? PlayerTarget();
        AnimatePlayer(start, PlayerTarget(), 0, 1, open: true, done: () =>
        {
            if (_playing != it) return;
            var host = new VideoPlayerHost();
            host.CloseRequested += () => Avalonia.Threading.Dispatcher.UIThread.Post(CloseVideoPlayer);
            host.Ready += () => Avalonia.Threading.Dispatcher.UIThread.Post(() => VideoPlayerPoster.IsVisible = false);
            host.Play($"{VideosBase}/arquivo/{it.Id}");
            VideoPlayerHostBox.Content = host;
            // o player do tamanho do quadro preto, agora e a cada mudança de tamanho (maximizar, tela cheia)
            host.Fill(VideoPlayerSlot.Bounds.Size);
            Avalonia.Threading.DispatcherTimer.RunOnce(() => host.Fill(VideoPlayerSlot.Bounds.Size), TimeSpan.FromMilliseconds(300));
        });
    }

    /// <summary>Onde está este controle, nas coordenadas do player (null = fora da tela).</summary>
    private Rect? RectOf(Control c)
    {
        if (!c.IsEffectivelyVisible || c.TranslatePoint(new Point(0, 0), VideoPlayerOverlay) is not { } p) return null;
        // a miniatura (16:9) mais a margem do cartão do player, para a imagem casar com a miniatura no começo
        return new Rect(p.X - 12, p.Y - 12, c.Bounds.Width + 24, c.Bounds.Height + 24);
    }

    /// <summary>O tamanho final: a área do port (embaixo do topo do launcher), com uma pequena margem.</summary>
    private Rect PlayerTarget()
    {
        if (PortScroll.IsEffectivelyVisible && PortScroll.TranslatePoint(new Point(0, 0), VideoPlayerOverlay) is { } p
            && PortScroll.Bounds.Width > 200 && PortScroll.Bounds.Height > 150)
            return new Rect(p.X, p.Y, PortScroll.Bounds.Width, PortScroll.Bounds.Height);
        var b = VideoPlayerOverlay.Bounds;
        return new Rect(24, 52, Math.Max(320, b.Width - 48), Math.Max(240, b.Height - 72));
    }

    private void PlaceCard(Rect r)
    {
        VideoPlayerCard.Margin = new Thickness(r.X, r.Y, 0, 0);
        VideoPlayerCard.Width = Math.Max(40, r.Width);
        VideoPlayerCard.Height = Math.Max(30, r.Height);
    }

    /// <summary>
    /// Leva o cartão de um retângulo a outro, quadro a quadro (o ritmo da tela), com a curva que desacelera no fim.
    /// O fundo escurece junto e o título aparece no fim (open) ou some no começo (fechando).
    /// </summary>
    private void AnimatePlayer(Rect from, Rect to, double backFrom, double backTo, bool open, Action done)
    {
        var id = ++_playerAnim;
        var ms = open ? 380.0 : 300.0;
        TimeSpan? t0 = null;
        void Frame(TimeSpan now)
        {
            if (id != _playerAnim) return;
            t0 ??= now;
            var t = Math.Clamp((now - t0.Value).TotalMilliseconds / ms, 0, 1);
            PlayerFrame(from, to, backFrom, backTo, open, t);
            if (t < 1) RequestAnimationFrame(Frame);
            else done();
        }
        PlayerFrame(from, to, backFrom, backTo, open, 0);
        RequestAnimationFrame(Frame);
    }

    /// <summary>Um quadro da animação: t de 0 a 1.</summary>
    private void PlayerFrame(Rect from, Rect to, double backFrom, double backTo, bool open, double t)
    {
        static double Lerp(double a, double b, double t) => a + (b - a) * t;
        var e = 1 - Math.Pow(1 - t, 4); // desacelera suave no fim (quartic out)
        PlaceCard(new Rect(Lerp(from.X, to.X, e), Lerp(from.Y, to.Y, e), Lerp(from.Width, to.Width, e), Lerp(from.Height, to.Height, e)));
        VideoPlayerBackdrop.Opacity = Lerp(backFrom, backTo, e);
        VideoPlayerCard.Opacity = open ? Math.Min(1, 0.6 + t * 2) : 1 - Math.Max(0, t - 0.6) * 2.5;
        VideoPlayerHeader.Opacity = open ? Math.Max(0, (t - 0.55) / 0.45) : Math.Max(0, 1 - t * 3);
    }

    private void FitVideoPlayer()
    {
        if (_playing is null) return;
        _playerAnim++; // redimensionou no meio da animação: vai direto para o tamanho certo
        PlaceCard(PlayerTarget());
        VideoPlayerHeader.Opacity = VideoPlayerCard.Opacity = VideoPlayerBackdrop.Opacity = 1;
    }

    private void CloseVideoPlayer()
    {
        if (!VideoPlayerOverlay.IsVisible || _playing is null) return;
        _playing = null;
        VideoPlayerPoster.IsVisible = true; // a capa volta para a animação de fechar
        VideoPlayerHostBox.Content = null; // fecha o WebView2 (o som para na hora); a capa fica no lugar durante a volta
        var from = new Rect(VideoPlayerCard.Margin.Left, VideoPlayerCard.Margin.Top, VideoPlayerCard.Bounds.Width, VideoPlayerCard.Bounds.Height);
        var back = _playingFrom is { } c ? RectOf(c) : null;
        var to = back ?? new Rect(from.Center.X - from.Width * 0.4, from.Center.Y - from.Height * 0.4, from.Width * 0.8, from.Height * 0.8);
        AnimatePlayer(from, to, VideoPlayerBackdrop.Opacity, 0, open: false, done: () =>
        {
            if (_playing is not null) return; // abriram outro no meio da volta
            VideoPlayerOverlay.IsVisible = false;
            VideoPlayerPoster.Source = null;
        });
    }

    /// <summary>O link para mandar no Discord: a página /v/&lt;id&gt; do servidor (com a capa, o PC e o vídeo tocando lá).</summary>
    private string VideoLink(long id) => $"{_cfg.OnlineUrl.TrimEnd('/')}/v/{id}";

    private async Task CopyVideoLinkAsync(long id, Button button, string label)
    {
        try { if (Clipboard is { } cb) await cb.SetTextAsync(VideoLink(id)); }
        catch { return; }
        button.Content = T("✓ LINK COPIADO, É SÓ COLAR NO DISCORD");
        await Task.Delay(2500);
        button.Content = label;
    }

    /// <summary>Trocou de port: volta para o topo e carrega a galeria dele.</summary>
    private void PortVideosChanged()
    {
        PortScroll.Offset = new Vector(0, 0);
        if (_videosPort == PortKey) return;
        _videosPort = PortKey;
        _videosInfo = null;
        if (!_videoSending) VideosSendPanel.IsVisible = false;
        VideosBtnText.Text = T("VÍDEOS");
        ShowVideos();
        if (!PreviewMode) _ = LoadVideosAsync();
    }

    private bool _videosMode, _videosMine;

    /// <summary>A aba VÍDEOS rola a página do port até a galeria (pedido do Rafa: os vídeos ao rolar a página).</summary>
    private void ScrollToVideos()
    {
        // vindo de outra tela (Configurar, Saves, Comunidade, biblioteca...): fecha ela e volta para a página do port antes
        CloseAllPanels();
        if (!PortScroll.IsVisible || LibraryView.IsVisible) ShowPortView();
        SetVideosMode(true);
    }

    private void SetVideosMode(bool on)
    {
        if (on && _terminalMode) on = false; // jogando ou pré-compilando: o terminal fica sozinho na tela
        if (!on) { PortScroll.Offset = new Vector(0, 0); SyncVideosTab(); return; }
        SizeVideos();
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var y = VideosSection.TranslatePoint(new Point(0, 0), PortStack)?.Y ?? 0;
            PortScroll.Offset = new Vector(0, Math.Max(0, y));
            SyncVideosTab();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>A aba VÍDEOS acende quando a galeria ocupa a tela; no topo, a do JOGAR.</summary>
    private void SyncVideosTab()
    {
        var y = VideosSection.IsVisible ? VideosSection.TranslatePoint(new Point(0, 0), PortStack)?.Y ?? double.MaxValue : double.MaxValue;
        var now = PortScroll.Offset.Y + PortScroll.Viewport.Height / 2 > y;
        if (now == _videosMode) return;
        _videosMode = now;
        SyncPortTabs();
    }

    /// <summary>O destaque e a coluna do lado enchem a altura que sobra embaixo do título.</summary>
    /// <summary>O convite: sozinho na coluna, da altura do destaque; com vídeos ao lado, um cartão embaixo deles.</summary>
    private void SizeVideoInvite()
    {
        var alone = VideosSide.Children.Count == 0 && VideosInvite.IsVisible;
        DockPanel.SetDock(VideosInvite, alone ? Dock.Top : Dock.Bottom);
        VideosInvite.Height = alone ? Math.Max(180, double.IsNaN(VideosFeature.Height) ? 300 : VideosFeature.Height) : 200;
        VideosInvite.Margin = alone ? default : new Thickness(0, 12, 0, 0);
    }

    /// <summary>Os cartões menores (fora o destaque), já montados: os que cabem na coluna do lado e o resto na grade de baixo.</summary>
    private List<Border> _videoCards = [];

    /// <summary>
    /// Enche a coluna do lado com os cartões que cabem na altura do destaque (150 cada, 12 entre eles; o convite de mandar
    /// o seu ocupa um lugar). O resto vai para TODOS OS VÍDEOS, embaixo, e a coluna ganha o "mais N vídeos ↓" até lá.
    /// Os cartões são os mesmos (a miniatura não baixa de novo): só trocam de lugar.
    /// </summary>
    private void DistributeVideoCards()
    {
        VideosSide.Children.Clear();
        VideosList.Children.Clear();
        var h = double.IsNaN(VideosFeature.Height) ? 340 : VideosFeature.Height;
        var room = h - (VideosInvite.Children.Count > 0 ? 212 : 0) + 12;
        var fit = Math.Max(0, (int)(room / 162));
        if (_videoCards.Count > fit) fit = Math.Max(0, (int)((room - 46) / 162)); // o botão "mais N vídeos" também ocupa
        if (fit == 0 && _videoCards.Count > 0 && VideosInvite.Children.Count == 0) fit = 1;
        for (var i = 0; i < _videoCards.Count; i++)
        {
            var card = _videoCards[i];
            if (i < fit) { card.Margin = default; VideosSide.Children.Add(card); }
            else { card.Margin = new Thickness(6); VideosList.Children.Add(card); }
        }
        var rest = _videoCards.Count - fit;
        VideosAllBox.IsVisible = rest > 0;
        VideosAllTitle.Text = F("Mais vídeos ({0})", rest);
        if (rest > 0)
        {
            var more = new Button { Classes = { "ghost" }, Height = 34, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, FontSize = 11,
                Content = rest == 1 ? T("Mais 1 vídeo ↓") : F("Mais {0} vídeos ↓", rest) };
            more.Click += (_, _) =>
            {
                var y = VideosAllBox.TranslatePoint(new Point(0, 0), PortStack)?.Y ?? 0;
                PortScroll.Offset = new Vector(0, Math.Max(0, y - 8));
            };
            VideosSide.Children.Add(more);
        }
        VideosSideBox.IsVisible = VideosSide.Children.Count > 0 || VideosInvite.Children.Count > 0;
        SizeVideoInvite();
        SyncVideosColumns();
    }

    private void SizeVideos()
    {
        var used = 58 + (VideosNote.IsVisible ? VideosNote.Bounds.Height + 10 : 0);
        // com a seção já no lugar, a medida exata: do topo da seção até o destaque
        if (VideosFeature.TranslatePoint(new Point(0, 0), VideosSection) is { } p && p.Y > 0) used = p.Y;
        var view = PortScroll.Viewport.Height > 0 ? PortScroll.Viewport.Height : PortScroll.Bounds.Height;
        VideosFeature.Height = Math.Max(240, Math.Floor(view - used));
        DistributeVideoCards();
    }

    private async Task LoadVideosAsync()
    {
        if (!Online.Enabled(_cfg)) { VideosNote.Text = T("Sem conexão com o servidor do launcher agora."); return; }
        var port = PortKey;
        try
        {
            using var doc = await GitHub.Http.GetFromJsonAsync<JsonDocument>($"{VideosBase}?port={port}&uid={Uri.EscapeDataString(_settings.InstallId)}", _cts.Token);
            if (doc is null || port != PortKey) return;
            _videosInfo = doc.RootElement.Clone();
            ShowVideos();
        }
        catch { if (port == PortKey) VideosNote.Text = T("Não deu para carregar os vídeos agora."); }
    }

    private static List<VideoItem> VideoItems(JsonElement info)
    {
        var list = new List<VideoItem>();
        foreach (var v in info.GetProperty("videos").EnumerateArray())
        {
            var specs = new List<(string, string)>();
            if (v.TryGetProperty("specs", out var s) && s.ValueKind == JsonValueKind.Object)
                foreach (var p in s.EnumerateObject())
                    specs.Add((p.Name, p.Value.ValueKind == JsonValueKind.Number ? p.Value.GetDouble().ToString("0.#", Tr.Culture) : p.Value.GetString() ?? ""));
            list.Add(new VideoItem(v.GetProperty("id").GetInt64(), v.GetProperty("nick").GetString() ?? "", v.GetProperty("ts").GetDouble(),
                v.TryGetProperty("mb", out var mb) ? mb.GetDouble() : 0, specs, v.TryGetProperty("thumb", out var th) && th.GetBoolean()));
        }
        return list;
    }

    private void ShowVideos()
    {
        VideosMain.Children.Clear();
        VideosSide.Children.Clear();
        VideosInvite.Children.Clear();
        VideosList.Children.Clear();
        VideosAllBox.IsVisible = false;
        _videoCards = [];
        VideosSideBox.IsVisible = true;
        VideosTitle.Text = T("VÍDEOS");
        VideosAllBtn.Classes.Set("selected", !_videosMine);
        VideosMineBtn.Classes.Set("selected", _videosMine);
        var name = InfoOf(PortKey).Name;
        ToolTip.SetTip(VideosTitle, F("Gente de verdade jogando o {0}, com o PC de cada um. Cada vídeo é conferido antes de aparecer aqui.", name));
        if (_videosInfo is not { } info)
        {
            VideosNote.Text = "";
            VideosSendBtn.IsVisible = VideosDiscordBtn.IsVisible = VideosShareBtn.IsVisible = false;
            VideosMain.Children.Add(new Border { CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });
            VideosSide.Children.Add(new Border { CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.Parse("#14FFFFFF")), Height = 150 });
            SyncVideosColumns();
            return;
        }
        var items = VideoItems(info);
        var open = info.GetProperty("aberto").GetBoolean();
        var code = info.TryGetProperty("codigo", out var c) ? c.GetString() ?? "" : "";
        var mine = info.TryGetProperty("meu", out var m) && m.ValueKind == JsonValueKind.Object ? m : (JsonElement?)null;
        var max = info.TryGetProperty("max", out var mx) ? mx.GetInt32() : 0; // 0 = sem limite
        // o vídeo desta pessoa no ar: o botão de copiar o link dele (para mandar no Discord)
        _myVideoId = mine is { } myv && myv.GetProperty("status").GetString() == "aprovado" ? myv.GetProperty("id").GetInt64() : null;
        VideosShareBtn.IsVisible = _myVideoId is not null;
        VideosBtnText.Text = items.Count > 0 ? F("VÍDEOS ({0})", items.Count) : T("VÍDEOS");
        if (items.Count == 0 && open)
        {
            // nenhum vídeo ainda: no lugar do destaque, um convite largo para ser o primeiro
            VideosMain.Children.Add(VideoFirstBanner());
            VideosSideBox.IsVisible = false;
            VideosSendBtn.IsVisible = false; // o botão do banner faz isso
            VideosDiscordBtn.IsVisible = false;
            VideosNote.Text = "";
            SyncVideosColumns();
            return;
        }
        var shown = _videosMine ? items.Where(SameGpuAsMine).ToList() : items;
        if (shown.Count == 0)
            VideosMain.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.Parse("#B80E0A14")), BorderBrush = new SolidColorBrush(Color.Parse("#17FFFFFF")), BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = GpuName() is { Length: > 0 } g ? F("Ainda não tem vídeo com a {0}.", ShortGpu(g)) : T("Ainda não tem vídeo com a sua placa."),
                    FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            });
        // vaga livre: um cartão para mandar o seu
        if ((max <= 0 || items.Count < max) && (open || code is "pendente" or "espera"))
            VideosInvite.Children.Add(VideoInviteTile(open, code));
        if (shown.Count > 0)
        {
            // o destaque, ao lado até dois (um, com o cartão de mandar o seu) e embaixo TODOS OS VÍDEOS, todos à mostra
            VideosMain.Children.Add(VideoCard(shown[0], featured: true));
            _videoCards = shown.Skip(1).Select(it => new Border { Child = VideoCard(it, featured: false) }).ToList();
        }
        else _videoCards = [];
        DistributeVideoCards();
        VideosInvite.IsVisible = VideosInvite.Children.Count > 0;
        VideosSideBox.IsVisible = VideosSide.Children.Count > 0 || VideosInvite.IsVisible;
        SyncVideosColumns();
        SizeVideoInvite();

        VideosSendText.Text = mine is { } mm && mm.GetProperty("status").GetString() == "aprovado" ? T("Trocar meu vídeo") : T("Enviar meu vídeo");
        VideosSendBtn.IsVisible = open || _videoSending;
        VideosDiscordBtn.IsVisible = !open && code is "cheio" or "fila";
        VideosNote.Text = code switch
        {
            "cheio" => F("Este port já tem {0} vídeos. Mande o seu no nosso Discord, no canal de specs e prints: é lá que o pessoal compartilha.", max),
            "fila" => T("Muitos vídeos esperando aprovação agora. Mande no Discord, no canal de specs e prints, ou tente daqui a alguns dias."),
            "pendente" => T("O seu vídeo está esperando aprovação. Assim que for aprovado, aparece aqui."),
            "espera" when mine is { } me => F("Você pode trocar o seu vídeo a partir de {0}.",
                DateTimeOffset.FromUnixTimeMilliseconds((long)(me.GetProperty("pode_em").GetDouble() * 1000)).LocalDateTime.ToString("g", Tr.Culture)),
            _ => "",
        };
    }

    /// <summary>Sem a coluna do lado (o convite para ser o primeiro), o destaque ocupa a largura toda.</summary>
    private void SyncVideosColumns()
    {
        var side = VideosSideBox.IsVisible;
        VideosFeature.ColumnDefinitions[1].Width = new GridLength(side ? 12 : 0);
        VideosFeature.ColumnDefinitions[2].Width = new GridLength(side ? 250 : 0);
    }

    private static string ShortGpu(string gpu) => System.Text.RegularExpressions.Regex.Replace(gpu, @"^(NVIDIA GeForce|AMD Radeon|NVIDIA|AMD|Intel\(R\)|Intel)\s+", "").Trim();

    private bool SameGpuAsMine(VideoItem it)
    {
        var mine = ShortGpu(GpuName());
        var theirs = ShortGpu(it.Specs.FirstOrDefault(s => s.Key == "Placa").Value ?? "");
        return mine.Length > 0 && theirs.Length > 0 && string.Equals(mine, theirs, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Um vídeo na maquete: a capa (a miniatura do servidor quando tem), o PC e o FPS em verde, quem gravou em Bebas e
    /// "há 1 h · 212 MB". O destaque é grande e tem o play no meio.
    /// </summary>
    private Control VideoCard(VideoItem it, bool featured)
    {
        var poster = (IImage?)(featured ? ArtAt((int)(it.Id % 997)) : ArtThumbAt((int)(it.Id % 997))) ?? SceneArt.Source;
        var image = new Image { Stretch = Stretch.UniformToFill, Source = poster };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        if (it.Thumb) _ = LoadThumbAsync(it.Id, image);
        string Spec(string key) => it.Specs.FirstOrDefault(s => s.Key == key).Value ?? "";
        var gpu = ShortGpu(Spec("Placa"));
        var fps = Spec("FPS médio") is { Length: > 0 } f && double.TryParse(f, System.Globalization.NumberStyles.Any, Tr.Culture, out var fv) ? F("{0} FPS", Math.Round(fv)) : "";
        var kick = string.Join(" · ", new[] { featured ? T("EM DESTAQUE") : "", gpu.ToUpper(Tr.Culture), fps }.Where(x => x.Length > 0));
        var shade = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#F00B0810"), 0), new GradientStop(Color.Parse("#000B0810"), featured ? 0.55 : 0.8) },
            },
        };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = featured ? new Thickness(18, 0, 18, 14) : new Thickness(12, 0, 12, 10) };
        text.Children.Add(new TextBlock { Text = kick, FontSize = 10.5, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1, Foreground = new SolidColorBrush(Color.Parse("#3DDC97")), TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock
        {
            Text = it.Nick.ToUpper(Tr.Culture), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = featured ? 46 : 26,
            Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, featured ? -6 : -3),
        });
        text.Children.Add(new TextBlock { Text = Ago(it.Ts) + " · " + F("{0} MB", it.Mb.ToString("0", Tr.Culture)), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#D7D0E3")) });
        var shareLabel = T("Copiar link");
        var share = new Button
        {
            Content = shareLabel, Classes = { "mk2", "sm" }, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(10), Opacity = 0,
        };
        ToolTip.SetTip(share, T("Copia o link do vídeo para mandar no Discord: lá ele aparece com a capa e o PC, e toca ali mesmo."));
        share.Click += async (_, _) => await CopyVideoLinkAsync(it.Id, share, shareLabel);
        var layers = new Panel { Children = { image, shade, text } };
        Border? play = null;
        if (featured)
        {
            play = new Border
            {
                Width = 58, Height = 58, CornerRadius = new CornerRadius(29), Background = new SolidColorBrush(Color.Parse("#D9FF2A6D")),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, BoxShadow = BoxShadows.Parse("0 6 24 0 #80000000"),
                Child = new Avalonia.Controls.Shapes.Path
                {
                    Width = 16, Height = 18, Stretch = Stretch.Uniform, Stroke = Brushes.White, StrokeThickness = 2, StrokeJoin = PenLineJoin.Round, Margin = new Thickness(4, 0, 0, 0),
                    Data = Geometry.Parse("M0,0 L10,6 L0,12 Z"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            layers.Children.Add(play);
        }
        layers.Children.Add(share);
        var card = new Border
        {
            CornerRadius = new CornerRadius(16), ClipToBounds = true, Background = new SolidColorBrush(Color.Parse("#120E1A")),
            BorderBrush = new SolidColorBrush(Color.Parse("#17FFFFFF")), BorderThickness = new Thickness(1),
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Child = layers,
        };
        if (!featured) card.Height = 150;
        var tip = string.Join("\n", it.Specs.Select(s => $"{T(s.Key)}: {s.Value}"));
        ToolTip.SetTip(card, (tip.Length > 0 ? tip + "\n\n" : "") + (VideoPlayerHost.Available ? T("Clique para assistir") : T("Clique para assistir (abre no navegador)")));
        card.PointerEntered += (_, _) => { share.Opacity = 1; if (play is not null) play.Background = new SolidColorBrush(Color.Parse("#FF2A6D")); };
        card.PointerExited += (_, _) => { share.Opacity = 0; if (play is not null) play.Background = new SolidColorBrush(Color.Parse("#D9FF2A6D")); };
        card.PointerReleased += (_, e) => { if (e.Source is Visual v && v.FindAncestorOfType<Button>(true) is not null) return; PlayVideo(it, card, image.Source); };
        PadClickable(card, () => PlayVideo(it, card, image.Source));
        return card;
    }

    private static readonly Dictionary<long, Bitmap?> VideoThumbs = new();

    /// <summary>Um vídeo como nas lojas de jogos: a miniatura 16:9 com o play no meio, quem gravou e o PC.</summary>
    private Control VideoTile(VideoItem it)
    {
        var image = new Image { Stretch = Stretch.UniformToFill, Source = SceneArt.Source, Opacity = 0.55 };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        if (it.Thumb) _ = LoadThumbAsync(it.Id, image);
        var play = new Border
        {
            Width = 54, Height = 54, CornerRadius = new CornerRadius(27), Background = new SolidColorBrush(Color.Parse("#CCFF2A6D")),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            BoxShadow = BoxShadows.Parse("0 6 24 0 #80000000"),
            Child = new Avalonia.Controls.Shapes.Path
            {
                Width = 18, Height = 20, Stretch = Stretch.Uniform, Fill = Brushes.White, Margin = new Thickness(4, 0, 0, 0),
                Data = Geometry.Parse("M0,0 L10,6 L0,12 Z"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var size = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#CC000000")), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8),
            Child = new TextBlock { Text = F("{0} MB", it.Mb.ToString("0", Tr.Culture)), FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
        };
        var shade = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#00000000"), 0.45), new GradientStop(Color.Parse("#B3000000"), 1) },
            },
        };
        var thumb = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Background = new SolidColorBrush(Color.Parse("#120E1A")) };
        thumb.Child = new Panel { Children = { image, shade, play, size } };
        thumb.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Height - e.NewSize.Width * 9 / 16) > 1) thumb.Height = Math.Round(e.NewSize.Width * 9 / 16); };

        string Spec(string key) => it.Specs.FirstOrDefault(s => s.Key == key).Value ?? "";
        var gpu = System.Text.RegularExpressions.Regex.Replace(Spec("Placa"), @"^(NVIDIA GeForce|AMD Radeon|NVIDIA|AMD)\s+", "");
        var line = string.Join(" · ", new[] { gpu, Spec("RAM"), Spec("FPS médio") is { Length: > 0 } f ? F("{0} FPS", f) : "" }.Where(x => x.Length > 0));
        var info = new StackPanel { Spacing = 1, Margin = new Thickness(2, 8, 2, 0) };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        head.Children.Add(new TextBlock { Text = it.Nick, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 160 });
        head.Children.Add(new TextBlock { Text = Ago(it.Ts), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#66FFFFFF")), VerticalAlignment = VerticalAlignment.Center });
        info.Children.Add(head);
        info.Children.Add(new TextBlock { Text = line, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#A6FFFFFF")), TextTrimming = TextTrimming.CharacterEllipsis });
        // o link para o Discord (a página com a capa, o PC e o vídeo tocando lá): um botão pequeno, que não abre o vídeo
        var shareLabel = T("🔗 COPIAR LINK");
        var share = new Button
        {
            Content = shareLabel, FontSize = 9.5, FontWeight = FontWeight.Bold, Padding = new Thickness(7, 2), Margin = new Thickness(0, 4, 0, 0),
            Background = new SolidColorBrush(Color.Parse("#26FFFFFF")), Foreground = new SolidColorBrush(Color.Parse("#FF7AA2")),
            BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(7), HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        ToolTip.SetTip(share, T("Copia o link do vídeo para mandar no Discord: lá ele aparece com a capa e o PC, e toca ali mesmo."));
        share.Click += async (_, _) => await CopyVideoLinkAsync(it.Id, share, shareLabel);
        info.Children.Add(share);
        var tip = string.Join("\n", it.Specs.Select(s => $"{T(s.Key)}: {s.Value}"));
        var tile = new Border
        {
            Margin = new Thickness(0, 0, 12, 4), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Background = Brushes.Transparent,
            Child = new StackPanel { Children = { thumb, info } },
        };
        ToolTip.SetTip(tile, (tip.Length > 0 ? tip + "\n\n" : "") + (VideoPlayerHost.Available ? T("Clique para assistir") : T("Clique para assistir (abre no navegador)")));
        tile.PointerEntered += (_, _) => { play.Background = new SolidColorBrush(Color.Parse("#FF2A6D")); image.Opacity = it.Thumb && image.Source != SceneArt.Source ? 1 : 0.7; };
        tile.PointerExited += (_, _) => { play.Background = new SolidColorBrush(Color.Parse("#CCFF2A6D")); image.Opacity = it.Thumb && image.Source != SceneArt.Source ? 0.9 : 0.55; };
        tile.PointerReleased += (_, _) => PlayVideo(it, thumb, image.Source);
        PadClickable(tile, () => PlayVideo(it, thumb, image.Source));
        return tile;
    }

    /// <summary>A miniatura que o servidor tirou do vídeo (guardada enquanto o launcher está aberto).</summary>
    private async Task LoadThumbAsync(long id, Image target)
    {
        if (VideoThumbs.TryGetValue(id, out var cached))
        {
            if (cached is not null) { target.Source = cached; target.Opacity = 0.9; }
            return;
        }
        try
        {
            var bytes = await GitHub.Http.GetByteArrayAsync($"{VideosBase}/miniatura/{id}", _cts.Token);
            using var ms = new MemoryStream(bytes);
            var bmp = new Bitmap(ms);
            VideoThumbs[id] = bmp;
            target.Source = bmp;
            target.Opacity = 0.9;
        }
        catch { VideoThumbs[id] = null; }
    }

    /// <summary>
    /// A vaga livre na galeria (pedido do Rafa: o "+" sozinho ficava feio): a arte do jogo por trás, o ícone de enviar num
    /// círculo rosa, o título em Bebas, o que mandar e o botão. Sem outros vídeos ao lado, ele enche a coluna inteira.
    /// </summary>
    private Control VideoInviteTile(bool open, string code)
    {
        var title = open ? T("MANDE O SEU JOGANDO") : code == "pendente" ? T("SEU VÍDEO ESTÁ EM APROVAÇÃO") : T("VOCÊ JÁ MANDOU O SEU");
        var sub = open ? T("Grave o port rodando no seu PC e mostre para a galera como fica na sua placa. MP4 até 300 MB.")
            : code == "pendente" ? T("Assim que for aprovado, ele aparece aqui para todo mundo.") : T("Valeu! Cada pessoa manda um por port.");
        var g = new Grid();
        var art = new Image { Source = ArtThumbAt(PortArtCount + 9 + Math.Max(0, StableArtIndex(PortKey)) % 30), Stretch = Stretch.UniformToFill, Opacity = 0.55 };
        g.Children.Add(art);
        g.Children.Add(new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#F50B0912"), 0), new GradientStop(Color.Parse("#B30B0912"), 0.5), new GradientStop(Color.Parse("#400B0912"), 1) },
            },
        });
        var icon = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(17), HorizontalAlignment = HorizontalAlignment.Left,
            Background = open ? (IBrush)this.FindResource("PlayGradient")! : new SolidColorBrush(Color.Parse("#33FFFFFF")),
            Child = new Avalonia.Controls.Shapes.Path
            {
                Width = 14, Height = 14, Stretch = Stretch.Uniform, Stroke = Brushes.White, StrokeThickness = 2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Data = Geometry.Parse(open ? "M7,12 L7,1 M2,6 L7,1 L12,6 M1,14 L13,14" : "M1,7 L5,11 L13,2"),
            },
        };
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 12, 14, 14), Spacing = 4,
            Children =
            {
                icon,
                new TextBlock { Text = title, FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 24, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, -4) },
                new TextBlock { Text = sub, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#C9C1D6")), TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        if (open)
        {
            var go = new Button { Content = T("Enviar meu vídeo"), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            go.Classes.Add("mk1");
            go.Click += (_, _) => { VideosSendPanel.IsVisible = true; ResetVideoSend(); };
            text.Children.Add(go);
        }
        g.Children.Add(text);
        var box = new Border
        {
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")),
            Background = new SolidColorBrush(Color.Parse("#B80E0A14")), ClipToBounds = true, Child = g,
            Cursor = open ? new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) : null,
        };
        if (open)
        {
            box.PointerReleased += (_, e) => { if (e.Source is not Button && !IsInside<Button>(e.Source)) { VideosSendPanel.IsVisible = true; ResetVideoSend(); } };
            PadClickable(box, () => { VideosSendPanel.IsVisible = true; ResetVideoSend(); });
        }
        return box;
    }

    /// <summary>
    /// O port ainda não tem vídeo: um banner largo chamando para ser o primeiro, com a arte do jogo por trás, o título na
    /// paleta do jogo (o rosa, o laranja e o amarelo dos títulos), por que ajuda e o botão para mandar.
    /// </summary>
    private Control VideoFirstBanner()
    {
        var name = InfoOf(PortKey).Name;
        // a arte como fundo (um pincel não manda na altura: quem manda é o texto)
        var art = new Border
        {
            Background = SceneArt.Source is Bitmap bmp ? new ImageBrush(bmp) { Stretch = Stretch.UniformToFill, Opacity = 0.35, AlignmentY = AlignmentY.Center } : null,
        };
        var shade = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#F20B0912"), 0), new GradientStop(Color.Parse("#CC0B0912"), 0.55), new GradientStop(Color.Parse("#400B0912"), 1) },
            },
        };
        var title = new TextBlock
        {
            Text = F("SEJA O PRIMEIRO A MOSTRAR O {0} RODANDO", name.ToUpperInvariant()), FontSize = 22, FontWeight = FontWeight.Black,
            FontStyle = FontStyle.Italic, TextWrapping = TextWrapping.Wrap, LineHeight = 25,
            Foreground = new LinearGradientBrush // a paleta do jogo, como o título do banner
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#FF6FA6"), 0), new GradientStop(Color.Parse("#FFA45C"), 0.55), new GradientStop(Color.Parse("#FFD45C"), 1) },
            },
            Effect = new DropShadowEffect { BlurRadius = 8, OffsetX = 0, OffsetY = 2, Color = Colors.Black, Opacity = 0.8 },
        };
        var body = new TextBlock
        {
            Text = F("Ninguém mandou vídeo do {0} ainda. Um vídeo seu jogando, com o seu PC junto, mostra para quem tem uma máquina parecida o que esperar antes de baixar. É assim que a comunidade escolhe o port certo, e quem faz o port vê o que precisa melhorar.", name),
            FontSize = 12.5, LineHeight = 18, Foreground = new SolidColorBrush(Color.Parse("#D9FFFFFF")), TextWrapping = TextWrapping.Wrap, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left,
        };
        var send = new Button
        {
            Content = new TextBlock { Text = T("ENVIAR O PRIMEIRO VÍDEO"), FontSize = 12, FontWeight = FontWeight.Black, LetterSpacing = 1.2, Foreground = Brushes.White },
            Padding = new Thickness(18, 9), CornerRadius = new CornerRadius(10), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#FF2A6D"), 0), new GradientStop(Color.Parse("#FF8A3D"), 1) },
            },
            BorderThickness = new Thickness(0),
        };
        send.Click += (_, _) => { VideosSendPanel.IsVisible = true; ResetVideoSend(); };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.Add(send);
        actions.Children.Add(new TextBlock
        {
            Text = T("MP4 até 300 MB · o seu PC vai junto · conferido antes de aparecer"), FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF")), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        });
        var text = new StackPanel { Spacing = 8, Margin = new Thickness(24, 20, 24, 20), VerticalAlignment = VerticalAlignment.Center, Children = { title, body, actions } };
        return new Border
        {
            CornerRadius = new CornerRadius(14), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 4), MinHeight = 190,
            BorderBrush = new SolidColorBrush(Color.Parse("#55FF7AA2")), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#120E1A")),
            Child = new Panel { Children = { art, shade, text } },
        };
    }

    /// <summary>Enquanto carrega: um cartão vazio no formato do vídeo.</summary>
    private static Control VideoSkeleton()
    {
        var b = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.Parse("#14FFFFFF")), Margin = new Thickness(0, 0, 12, 4) };
        b.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Height - e.NewSize.Width * 9 / 16) > 1) b.Height = Math.Round(e.NewSize.Width * 9 / 16); };
        return b;
    }

    // ------------------------------------------------------------------ mandar

    private void ResetVideoSend()
    {
        if (_videoSending) return;
        _videoFile = null;
        _videoReq++;
        var maxMb = _videosInfo is { } i && i.TryGetProperty("max_mb", out var mm) ? mm.GetInt32() : 300;
        var pix = _videosInfo is { } j && j.TryGetProperty("pix", out var p) && p.GetBoolean();
        VideosRules.Text = F("Um vídeo seu jogando o {0}, MP4 de até {1} MB, de preferência com o áudio do jogo e o launcher aparecendo no começo (Win + Alt + R grava a tela com o som pela Game Bar do Windows). Vão junto, para dar credibilidade: a sua placa, o processador, a RAM, o Windows, a versão do port e o seu FPS médio.",
            InfoOf(PortKey).Name, maxMb)
            + (pix ? " " + T("Custa R$ 1 por Pix, para evitar spam. Você pode trocar o seu vídeo quando quiser.") : " " + T("Você pode trocar o seu vídeo quando quiser."));
        VideosFileText.Text = T("Nenhum vídeo escolhido.");
        VideosPixPanel.IsVisible = false;
        VideosProgress.IsVisible = false;
        VideosSendNote.Text = "";
        VideosPickBtn.IsEnabled = true;
    }

    private async Task PickVideoAsync()
    {
        if (_videoSending) return;
        IReadOnlyList<IStorageFile> files;
        try
        {
            files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = T("Escolha o vídeo (.mp4)"), AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(T("Vídeo MP4")) { Patterns = ["*.mp4"] }],
            });
        }
        catch { files = []; }
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        var maxMb = _videosInfo is { } i && i.TryGetProperty("max_mb", out var mm) ? mm.GetInt32() : 300;
        var size = new FileInfo(path).Length;
        if (size > maxMb * 1024L * 1024)
        {
            VideosSendNote.Foreground = Red;
            VideosSendNote.Text = F("Esse vídeo tem {0} MB: o máximo é {1} MB. Corte ou grave em qualidade um pouco menor.", size / 1048576, maxMb);
            return;
        }
        if (!IsMp4(path))
        {
            VideosSendNote.Foreground = Red;
            VideosSendNote.Text = T("Esse arquivo não é um vídeo MP4. Grave em MP4 (a Game Bar do Windows e o OBS gravam assim).");
            return;
        }
        _videoFile = path;
        VideosFileText.Text = F("{0} · {1} MB", System.IO.Path.GetFileName(path), (size / 1048576.0).ToString("0.#", Tr.Culture));
        await StartVideoSendAsync();
    }

    private static bool IsMp4(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            var head = new byte[12];
            return f.Read(head, 0, 12) == 12 && head[4] == (byte)'f' && head[5] == (byte)'t' && head[6] == (byte)'y' && head[7] == (byte)'p';
        }
        catch { return false; }
    }

    /// <summary>Pergunta ao servidor se pode mandar e pede o Pix (ou manda direto, sem Pix exigido).</summary>
    private async Task StartVideoSendAsync()
    {
        if (_videoFile is null) return;
        var req = ++_videoReq;
        VideosSendNote.Foreground = new SolidColorBrush(Color.Parse("#99FFFFFF"));
        VideosSendNote.Text = T("Conferindo com o servidor...");
        try
        {
            // um Pix deste port já pago e ainda sem vídeo (o envio falhou ou o launcher fechou antes): usa ele
            if (_settings.VideoPix.TryGetValue(PortKey, out var saved) && await PixApprovedAsync(saved))
            {
                if (req != _videoReq) return;
                await UploadVideoAsync(saved);
                return;
            }
            using var resp = await GitHub.Http.PostAsync($"{VideosBase}/pix", Json(new { port = PortKey, uid = _settings.InstallId }), _cts.Token);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(_cts.Token));
            var root = doc.RootElement;
            if (!resp.IsSuccessStatusCode)
            {
                VideosSendNote.Foreground = Red;
                VideosSendNote.Text = root.TryGetProperty("erro", out var e) ? T(e.GetString() ?? "") : T("Não deu para mandar agora.");
                return;
            }
            if (root.TryGetProperty("sem_pix", out var free) && free.GetBoolean()) { await UploadVideoAsync(null); return; }
            var id = root.GetProperty("id").GetString();
            if (!string.IsNullOrEmpty(id)) { _settings.VideoPix[PortKey] = id; _settings.Save(); }
            _videoPixPayload = root.GetProperty("pix").GetString() ?? "";
            using (var data = new QRCodeGenerator().CreateQrCode(_videoPixPayload, QRCodeGenerator.ECCLevel.M))
            using (var ms = new MemoryStream(new PngByteQRCode(data).GetGraphic(8)))
                VideosQr.Source = new Bitmap(ms);
            VideosPixPanel.IsVisible = true;
            VideosSendNote.Text = T("Esperando o Pix de R$ 1...");
            // espera o Pix cair (até 30 minutos, como o Pix expira)
            for (var i = 0; i < 360 && req == _videoReq; i++)
            {
                await Task.Delay(5000);
                if (await PixApprovedAsync(id))
                {
                    if (req != _videoReq) return;
                    VideosPixPanel.IsVisible = false;
                    await UploadVideoAsync(id);
                    return;
                }
                if (_cts.IsCancellationRequested) return;
            }
            if (req == _videoReq) { VideosSendNote.Foreground = Yellow; VideosSendNote.Text = T("O Pix expirou. Escolha o vídeo de novo para gerar outro."); VideosPixPanel.IsVisible = false; }
        }
        catch (OperationCanceledException) { }
        catch
        {
            VideosSendNote.Foreground = Red;
            VideosSendNote.Text = T("Não deu para falar com o servidor agora.");
        }
    }

    /// <summary>As especificações que vão junto com o vídeo (aparecem embaixo dele).</summary>
    private Dictionary<string, object> VideoSpecs()
    {
        var specs = new Dictionary<string, object>();
        if (GpuName() is { Length: > 0 } gpu) specs["Placa"] = gpu;
        if (ErrorReports.CpuName() is { Length: > 0 } cpu) specs["Processador"] = cpu;
        if (PreloadGuard.TotalRamGb() is { } ram) specs["RAM"] = $"{Math.Round(ram)} GB";
        if (OperatingSystem.IsWindows()) specs["Windows"] = Environment.OSVersion.Version.Build >= 22000 ? "11" : "10";
        specs["Port"] = InfoOf(PortKey).Name + (Installed?.Tag is { Length: > 0 } tag ? " " + tag : "");
        var last = _settings.Sessions.LastOrDefault(s => s.Port == PortKey && s.Avg is not null);
        if (last?.Avg is { } fps) specs["FPS médio"] = Math.Round(fps, 1);
        return specs;
    }

    private async Task UploadVideoAsync(string? pid)
    {
        if (_videoFile is not { } path) return;
        var port = PortKey;
        _videoSending = true;
        VideosPickBtn.IsEnabled = false;
        VideosProgress.IsVisible = true;
        VideosProgress.Value = 0;
        VideosSendNote.Foreground = new SolidColorBrush(Color.Parse("#99FFFFFF"));
        VideosSendNote.Text = T("Enviando o vídeo... pode continuar usando o launcher.");
        try
        {
            var specs = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(VideoSpecs())));
            var url = $"{VideosBase}/enviar?port={port}&uid={Uri.EscapeDataString(_settings.InstallId)}&pid={Uri.EscapeDataString(pid ?? "")}" +
                      $"&nick={Uri.EscapeDataString((VideosNick.Text ?? "").Trim())}";
            await using var file = File.OpenRead(path);
            var total = file.Length;
            var (status, body) = (await VideoPartsSupportedAsync(port) ? await SendVideoPartsAsync(file, total, url, specs) : null) ?? await SendVideoWholeAsync(file, total, url, specs);
            if (status is >= 200 and < 300)
            {
                ForgetVideoPix(port, pid);
                VideosSendNote.Foreground = Green;
                VideosSendNote.Text = T("✓ Vídeo enviado! Ele aparece aqui assim que for aprovado. Valeu por ajudar o projeto!");
                VideosProgress.Value = 100;
                await LoadVideosAsync();
                return;
            }
            string? err = null, code = null;
            try
            {
                using var d = JsonDocument.Parse(body);
                err = d.RootElement.TryGetProperty("erro", out var e) ? e.GetString() : null;
                code = d.RootElement.TryGetProperty("codigo", out var c) ? c.GetString() : null;
            }
            catch { /* sem JSON */ }
            // o Pix já virou um envio (o que chegou mesmo com a resposta perdida): o próximo envio gera outro Pix
            if (err == "esse Pix já foi usado num envio" || code == "pendente") ForgetVideoPix(port, pid);
            VideosSendNote.Foreground = Red;
            VideosSendNote.Text = (err is not null ? T(err) : F("O servidor recusou o envio ({0}).", status))
                + (KeepsVideoPix(port, pid) ? " " + T("O seu Pix já está pago e fica guardado: escolha o vídeo de novo e ele vai sem cobrar outro.") : "");
        }
        catch (OperationCanceledException) { }
        catch
        {
            VideosSendNote.Foreground = Red;
            VideosSendNote.Text = KeepsVideoPix(port, pid)
                ? T("O envio caiu no meio. O seu Pix já está pago e fica guardado: escolha o vídeo de novo e ele vai sem cobrar outro.")
                : T("O envio caiu no meio. Tente de novo.");
        }
        finally
        {
            _videoSending = false;
            VideosPickBtn.IsEnabled = true;
        }
    }

    internal const int VideoPartBytes = 2 << 20;

    /// <summary>
    /// O vídeo em partes de 2 MB: o proxy do servidor corta um pedido aos 60 s, e um vídeo grande nunca chegava inteiro em
    /// internet comum (report #70, 08/12). Uma parte que falha é mandada de novo; o servidor diz de onde continuar.
    /// </summary>
    private async Task<(int Status, string Body)?> SendVideoPartsAsync(FileStream file, long total, string url, string specs)
    {
        var partUrl = url.Replace("/enviar?", "/parte?") + $"&envio={Guid.NewGuid():N}&total={total}";
        var buf = new byte[VideoPartBytes];
        long pos = 0;
        for (var failures = 0; ;)
        {
            file.Position = pos;
            var n = await file.ReadAtLeastAsync(buf, (int)Math.Min(buf.Length, total - pos), throwOnEndOfStream: false, _cts.Token);
            var status = 0;
            var body = "";
            try
            {
                using var content = new ByteArrayContent(buf, 0, n);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("video/mp4");
                using var req = new HttpRequestMessage(HttpMethod.Post, partUrl + $"&pos={pos}") { Content = content };
                req.Headers.Add("X-Specs", specs);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                limit.CancelAfter(TimeSpan.FromSeconds(90));
                using var resp = await VideoUpload.SendAsync(req, limit.Token);
                status = (int)resp.StatusCode;
                body = await resp.Content.ReadAsStringAsync(limit.Token);
            }
            catch (Exception) when (!_cts.IsCancellationRequested) { /* a conexão caiu: tenta a mesma parte de novo */ }
            var next = VideoPartNext(status, body);
            if (next.Finished) return (status, body);
            if (next.Pos is { } to && to >= 0 && to < total)
            {
                // andou: zera as falhas. Voltou ou ficou no mesmo lugar: conta como falha (não fica em volta para sempre)
                if (to > pos) failures = 0; else if (++failures > 6) return (status, body);
                pos = to;
                VideosProgress.Value = 100.0 * pos / total;
                continue;
            }
            if (!next.Retry) return (status, body);
            if (++failures > 6) throw new HttpRequestException("o envio caiu");
            await Task.Delay(TimeSpan.FromSeconds(Math.Min(15, 2 * failures)), _cts.Token);
        }
    }

    /// <summary>O que fazer com a resposta de uma parte do vídeo.</summary>
    internal static (bool Finished, long? Pos, bool Retry) VideoPartNext(int status, string body)
    {
        long? pos = null;
        var ok = false;
        string? error = null;
        try
        {
            using var d = JsonDocument.Parse(body);
            if (d.RootElement.TryGetProperty("pos", out var p) && p.TryGetInt64(out var at)) pos = at;
            ok = d.RootElement.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
            error = d.RootElement.TryGetProperty("erro", out var e) ? e.GetString() : null;
        }
        catch { /* sem JSON (a página de erro do proxy) */ }
        if (status == 200 && ok) return (true, null, false);
        if (status is 200 or 409 && pos is not null) return (false, pos, false);
        // sem resposta, erro do proxy ou do servidor, ou a parte anterior ainda sendo gravada: vale tentar de novo
        return (false, null, status is 0 or 408 or 423 or >= 500 || error == "o envio parou no meio");
    }

    /// <summary>O servidor aceita o vídeo em partes? (a lista dos vídeos diz; um servidor de antes não tem o campo)</summary>
    private async Task<bool> VideoPartsSupportedAsync(string port)
    {
        try
        {
            using var d = JsonDocument.Parse(await VideoUpload.GetStringAsync($"{VideosBase}?port={port}&uid={Uri.EscapeDataString(_settings.InstallId)}", _cts.Token));
            return d.RootElement.TryGetProperty("partes", out var p) && p.ValueKind == JsonValueKind.True;
        }
        catch (Exception) when (!_cts.IsCancellationRequested) { return false; }
    }

    /// <summary>O vídeo inteiro num pedido só (servidor sem o envio em partes).</summary>
    private async Task<(int Status, string Body)> SendVideoWholeAsync(FileStream file, long total, string url, string specs)
    {
        file.Position = 0;
        using var content = new StreamContent(new ProgressReadStream(file, done =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => VideosProgress.Value = 100.0 * done / Math.Max(1, total))), 1 << 20);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("video/mp4");
        content.Headers.ContentLength = total;
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        req.Headers.Add("X-Specs", specs);
        using var resp = await VideoUpload.SendAsync(req, _cts.Token);
        return ((int)resp.StatusCode, await resp.Content.ReadAsStringAsync(_cts.Token));
    }

    /// <summary>O Pix (de vídeo) com esse id já caiu? Falso também quando não deu para perguntar.</summary>
    private async Task<bool> PixApprovedAsync(string? id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        try
        {
            using var st = await GitHub.Http.GetFromJsonAsync<JsonDocument>($"{_cfg.OnlineUrl.TrimEnd('/')}/doar/status?id={Uri.EscapeDataString(id)}", _cts.Token);
            return st?.RootElement.TryGetProperty("status", out var s) == true && s.GetString() == "approved";
        }
        catch { return false; }
    }

    /// <summary>O Pix pago deste port continua guardado para o próximo envio?</summary>
    private bool KeepsVideoPix(string port, string? pid) => pid is not null && _settings.VideoPix.TryGetValue(port, out var s) && s == pid;

    /// <summary>O vídeo chegou (ou o Pix já foi usado): o Pix guardado deste port sai.</summary>
    private void ForgetVideoPix(string port, string? pid)
    {
        if (pid is null || !_settings.VideoPix.TryGetValue(port, out var s) || s != pid) return;
        _settings.VideoPix.Remove(port);
        _settings.Save();
    }

    /// <summary>Um stream que avisa quanto já foi lido (a barra do envio).</summary>
    private sealed class ProgressReadStream(Stream inner, Action<long> onRead) : Stream
    {
        private long _done;
        private DateTime _last;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => Count(await inner.ReadAsync(buffer, ct));
        private int Count(int n)
        {
            _done += n;
            if (DateTime.Now - _last > TimeSpan.FromMilliseconds(200) || n == 0) { _last = DateTime.Now; onRead(_done); }
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Para as prévias: o player aberto (t = 1) ou no meio da animação, a partir do primeiro vídeo.</summary>
    internal void DemoVideoPlayer(double t)
    {
        if (VideosMain.Children.OfType<Control>().FirstOrDefault() is not { } thumb) return;
        _playing = new VideoItem(1, "Juvitando", 0, 212.4, [("Placa", "NVIDIA GeForce RTX 4070"), ("Processador", "AMD Ryzen 7 5700X3D"), ("RAM", "32 GB"), ("FPS médio", "31.4")], false);
        _playingFrom = thumb;
        VideoPlayerTitle.Text = F("{0} jogando o {1}", "Juvitando", PortName(PortKey));
        VideoPlayerSub.Text = "NVIDIA GeForce RTX 4070 · AMD Ryzen 7 5700X3D · 32 GB · 31.4 FPS";
        VideoPlayerPoster.Source = SceneArt.Source;
        VideoPlayerOverlay.IsVisible = true;
        PlayerFrame(RectOf(thumb) ?? PlayerTarget(), PlayerTarget(), 0, 1, true, t);
    }

    /// <summary>Para as prévias: a página com dois vídeos de exemplo e o envio aberto.</summary>
    internal void DemoVideos(bool sendOpen = false, bool empty = false, bool many = false)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (empty)
        {
            _videosInfo = JsonDocument.Parse("""{"videos":[],"aberto":true,"motivo":"","codigo":"","meu":null,"pix":true,"preco":1.0,"max_mb":300,"max":0,"troca_dias":0.0}""").RootElement.Clone();
            _videosPort = PortKey;
            ShowVideos();
            VideosSendPanel.IsVisible = false;
            Avalonia.Threading.Dispatcher.UIThread.Post(ScrollToVideos, Avalonia.Threading.DispatcherPriority.Background);
            return;
        }
        var json = """
        {"videos":[{"id":1,"nick":"Juvitando","ts":T1,"mb":212.4,"specs":{"Placa":"NVIDIA GeForce RTX 4070","Processador":"AMD Ryzen 7 5700X3D","RAM":"32 GB","Windows":"11","Port":"Victory NVIDIA v2026.11.30.02","FPS médio":31.4}},
                     {"id":2,"nick":"Kaique","ts":T2,"mb":148.0,"specs":{"Placa":"NVIDIA GeForce RTX 3060","Processador":"Intel Core i5-12400F","RAM":"16 GB","Windows":"10","Port":"Victory NVIDIA v2026.11.29.05","FPS médio":24.8}}MAIS],
         "aberto":true,"motivo":"","codigo":"","meu":null,"pix":true,"preco":1.0,"max_mb":300,"max":0,"troca_dias":0.0}
        """.Replace("T1", (now - 3600).ToString()).Replace("T2", (now - 90000).ToString())
            // "videosmuitos": mais sete, para a grade TODOS OS VÍDEOS
            .Replace("MAIS", many ? string.Concat(new[] { ("Lucia_BR", "RTX 4060", 27.1), ("NightRider", "RX 7600", 29.3), ("Jason77", "RTX 3070", 30.2), ("ViceKing", "RTX 5060", 33.0), ("Morena RP", "RTX 2060", 18.4), ("Turbo", "RX 6700 XT", 31.7), ("Cal", "RTX 4070 SUPER", 36.5) }
                .Select((v, i) => ",{\"id\":" + (i + 3) + ",\"nick\":\"" + v.Item1 + "\",\"ts\":" + (now - 3600 * (i + 3) * 5) + ",\"mb\":" + (120 + i * 17)
                    + ",\"specs\":{\"Placa\":\"" + (v.Item2.StartsWith("RX", StringComparison.Ordinal) ? "AMD Radeon " : "NVIDIA GeForce ") + v.Item2 + "\",\"FPS médio\":"
                    + v.Item3.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}")) : "");
        _videosInfo = JsonDocument.Parse(json).RootElement.Clone();
        _videosPort = PortKey;
        ShowVideos();
        if (!sendOpen) { VideosSendPanel.IsVisible = false; Avalonia.Threading.Dispatcher.UIThread.Post(ScrollToVideos, Avalonia.Threading.DispatcherPriority.Background); return; }
        VideosSendPanel.IsVisible = true;
        ResetVideoSend();
        Avalonia.Threading.Dispatcher.UIThread.Post(ScrollToVideos, Avalonia.Threading.DispatcherPriority.Background);
    }
}
