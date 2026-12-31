using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Saves, Mods, Pastas, Presente de Natal, Relatórios e Mural como páginas: aparecem no lugar da biblioteca (a área de conteúdo),
/// com a barra lateral e a de cima ainda à vista e clicáveis, em vez de janelas por cima de tudo. O item do menu acende
/// com a página aberta. São as mesmas telas de antes, só que encaixadas nessa área.
/// </summary>
public partial class MainWindow
{
    private (Border Page, Button? Nav)[] Pages => [(SavesOverlay, NavSavesBtn), (ExtraModsOverlay, NavExtraModsBtn), (FoldersOverlay, NavFoldersBtn), (RankingOverlay, NavMuralBtn), (HistoryOverlay, NavHistoryBtn), (ModsOverlay, ModsBtn), (CoopOverlay, NavServersBtn), (ReportsOverlay, NavMuralBtn), (MuralOverlay, NavMuralBtn), (IaOverlay, NavIaBtn), (ServersOverlay, NavServersBtn), (AmericasMOverlay, NavServersBtn)];

    private void InitPages()
    {
        foreach (var (page, _) in Pages)
        {
            page.Background = Brushes.Transparent; // o vidro escuro fica na janela inteira (PageShade, SyncPageBackdrop)
            page.BoxShadow = BoxShadows.Parse("inset 14 0 24 -14 #8C000000"); // a sombra do menu lateral por cima da página
            if (page.Child is Border card)
            {
                card.Width = double.NaN;
                card.HorizontalAlignment = HorizontalAlignment.Stretch;
                card.VerticalAlignment = VerticalAlignment.Stretch;
                // página, não janela: sem moldura em volta (o conteúdo tem os cartões dele), sem X nem PRONTO
                card.Margin = new Thickness(16, 4, 16, 14);
                card.Padding = new Thickness(0);
                card.Background = Brushes.Transparent;
                card.BorderThickness = new Thickness(0);
                card.CornerRadius = new CornerRadius(0);
            }
            // as páginas já redesenhadas não têm mais o cartão em volta: o conteúdo fica direto na página
            page.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) { RefreshNav(); SyncPageBackdrop(); } };
        }
        // Co-op e Presente: a arte é o fundo da janela inteira (vai por baixo da barra de cima), sem o vidro escuro
        CoopOverlay.Background = ModsOverlay.Background = Brushes.Transparent;
        // redesign: uma tela de cada vez. Abrir Saves, Mods, Configurar, Teclas ou qualquer página fecha a que estava
        // aberta (antes as Teclas ficavam por cima das outras e só fechavam no Pronto ou no Esc)
        foreach (var c in Pages.Select(p => (Control)p.Page).Append(SettingsOverlay).Append(BindingsOverlay).ToArray())
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && c.IsVisible) CloseAllPanels(except: c); };
        // RAM: a grade de mods (uma arte por cartão) sai da memória ao fechar a tela; abrir de novo monta outra vez
        ExtraModsOverlay.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !ExtraModsOverlay.IsVisible && !_extraModsBusy) { ExtraModsGrid.Children.Clear(); ScheduleTrim(); }
        };
        // minimizado ou em outro programa por um tempo: devolve ao Windows a memória parada (como no modo jogo).
        // Só fora da frente: com a janela em uso, devolver faria a tela engasgar ao voltar a desenhar.
        var idle = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        idle.Tick += (_, _) =>
        {
            idle.Stop();
            if (!IsActive && !PreviewMode && !Progress.IsVisible && !_preloadRunning) QuietMode.Trim();
        };
        Deactivated += (_, _) => { idle.Stop(); idle.Start(); };
        Activated += (_, _) => idle.Stop();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty && WindowState == WindowState.Minimized)
                Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (WindowState == WindowState.Minimized && !PreviewMode && !Progress.IsVisible && !_preloadRunning) QuietMode.Trim(); }, TimeSpan.FromSeconds(2));
        };
        PlacePages();
        // a faixa de aviso (versão nova...) tem lugar reservado em cima do conteúdo: as páginas descem junto
        UpdateBanner.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) PlacePages(); };
        InitCommunity();
    }

    /// <summary>Redesign (beta): com uma página aberta, a página do port (ou a biblioteca) some e fica só a arte
    /// desfocada atrás do vidro da página.</summary>
    /// <summary>
    /// RAM: o fundo desfocado não precisa da arte inteira (o desfoque de 36 apaga o detalhe): usa uma cópia de 320 px,
    /// uns 0,2 MB no lugar de 3,7 MB. Fica guardada enquanto a arte original existir.
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Media.Imaging.Bitmap, Avalonia.Media.Imaging.Bitmap> BlurSmall = new();
    internal static IImage? BlurSource(IImage? src) => src is Avalonia.Media.Imaging.Bitmap b && b.PixelSize.Width > 64
        ? BlurSmall.GetValue(b, x =>
        {
            // o desfoque pronto, uma vez por arte: reduz a uns 36 px (some o detalhe) e amplia de novo para 320 com
            // interpolação suave. Fica parecido com o BlurEffect de raio 36, sem custo nenhum por quadro.
            int H(int w) => Math.Max(1, (int)(w * (double)x.PixelSize.Height / x.PixelSize.Width));
            using var tiny = x.CreateScaledBitmap(new PixelSize(36, H(36)), Avalonia.Media.Imaging.BitmapInterpolationMode.MediumQuality);
            return tiny.CreateScaledBitmap(new PixelSize(320, H(320)), Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        })
        : src;

    /// <summary>
    /// Os downloads avisam o progresso a cada pedaço recebido (milhares de vezes por segundo), e cada aviso mexe na barra,
    /// no texto, no JOGAR e no "continuar jogando": a tela travava atualizando um port. Passa no máximo uns 10 por
    /// segundo; o fim (feito = total) e os avisos especiais (total zero ou negativo) passam sempre.
    /// </summary>
    internal static IProgress<(long, long)> Throttle(IProgress<(long, long)> inner) => new ThrottledProgress(inner);
    private sealed class ThrottledProgress(IProgress<(long, long)> inner) : IProgress<(long, long)>
    {
        private long _last;
        public void Report((long, long) v)
        {
            var now = Environment.TickCount64;
            var last = Interlocked.Read(ref _last);
            if (v.Item2 > 0 && v.Item1 < v.Item2 && now - last < 100) return;
            Interlocked.Exchange(ref _last, now);
            inner.Report(v);
        }
    }

    private Avalonia.Threading.DispatcherTimer? _trimTimer;
    /// <summary>
    /// RAM: as artes que saíram da tela só são soltas quando o coletor de lixo passa, e ele quase não passa (a memória
    /// das imagens fica fora dele). Uns segundos depois de trocar de tela ou de port, uma coleta solta essas artes.
    /// </summary>
    private void ScheduleTrim()
    {
        if (PreviewMode) return;
        _trimTimer ??= new Avalonia.Threading.DispatcherTimer(TimeSpan.FromSeconds(4), Avalonia.Threading.DispatcherPriority.Background, (_, _) =>
        {
            _trimTimer!.Stop();
            // baixando ou preparando: deixa para depois (nada de pausa no meio)
            if (Progress.IsVisible || _preloadRunning) { _trimTimer.Start(); return; }
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
        });
        _trimTimer.Stop();
        _trimTimer.Start();
    }

    private void SyncPageBackdrop()
    {
        var any = Pages.Any(p => p.Page.IsVisible) || SettingsOverlay.IsVisible || BindingsOverlay.IsVisible;
        PortScroll.Opacity = any ? 0 : 1;
        LibraryView.Opacity = any ? 0 : 1;
        BackdropBlur.IsVisible = any || LibraryView.IsVisible;
        // cada tela com a sua arte (maquete): Saves, Mods, Comunidade, Histórico... cada uma de um jeito
        var idx = SettingsOverlay.IsVisible ? 11 : BindingsOverlay.IsVisible ? 13 : Array.FindIndex(Pages, p => p.Page.IsVisible);
        var art = idx >= 0 ? ArtAt(PortArtCount + 12 + idx * 2) : LibraryView.IsVisible ? ArtAt(PortArtCount + 30) : SceneArt.Source as Avalonia.Media.Imaging.Bitmap;
        if (art is not null) { Backdrop.Source = art; BackdropBlur.Source = BlurSource(art); }
        else { Backdrop.Source = SceneArt.Source; BackdropBlur.Source = BlurSource(SceneArt.Source); }
        ScheduleTrim();
        var coop = CoopOverlay.IsVisible; var gift = ModsOverlay.IsVisible; var servers = ServersOverlay.IsVisible || AmericasMOverlay.IsVisible;
        PageShade.IsVisible = any;
        PageShadeSolid.IsVisible = !coop && !gift && !servers;
        PageShadeH.Background = coop ? CoopShadeH.Background : servers ? ServersShadeH.Background : gift ? GiftShadeH.Background : null;
        PageShadeV.Background = coop ? CoopShadeV.Background : servers ? ServersShadeV.Background : gift ? GiftShadeV.Background : null;
        if (coop || gift || servers)
        {
            Backdrop.Source = coop ? CoopArt.Source : servers ? ServersArt.Source : GiftArt.Source;
            BackdropBlur.IsVisible = false;
        }
        // a desfocada cobre a arte inteira: a de baixo não precisa ser desenhada
        Backdrop.IsVisible = !BackdropBlur.IsVisible;
        SyncPortTabs();
    }

    /// <summary>
    /// As abas lá em cima (maquete): nas telas do port (Saves, Mods, Configurar, Teclas) a aba dela acende; nas telas
    /// gerais (Comunidade, Histórico, Co-op, Biblioteca, Configurações do launcher) as abas saem e fica o título da tela.
    /// </summary>
    private void SyncPortTabs()
    {
        var page = Pages.FirstOrDefault(p => p.Page.IsVisible).Page;
        Button? on = SettingsOverlay.IsVisible ? PortTabConfig
            : BindingsOverlay.IsVisible ? PortTabKeys
            : page == SavesOverlay ? PortTabSaves : page == ExtraModsOverlay ? PortTabMods
            : page is null ? (_videosMode ? PortTabVideos : PortTabPlay) : null;
        PortTabs.IsVisible = PortScroll.IsVisible && !LibraryView.IsVisible && on is not null;
        // o Yotikz não carrega mods (o núcleo novo não tem o mods.rs do larp): sem a aba MODS. O mod menu fica na chavinha do
        // JOGAR e o truekeys na aba TECLAS. O Palmline também não: ele só carrega mod com o código-fonte junto (modding.md
        // deles), e tem o mod menu do Raxu no F2. Nem o Kelvaroq (o carregador dele é outro: KELVAROQ_MODS) nem o
        // Larp More Better (o carregador nativo dele, pelo winmm.dll, ainda não foi conferido com os mods daqui)
        PortTabMods.IsVisible = PortKey is not (Larp.YotikzKey or Larp.PalmlineKey or Larp.KelvaroqKey or Larp.LarpMbKey);
        // maquete: nas telas gerais o título fica na barra de cima, na altura dos botões
        BarTitle.Text = page == MuralOverlay || page == RankingOverlay || page == ReportsOverlay ? T("COMUNIDADE")
            : page == HistoryOverlay ? T("HISTÓRICO")
            : page == FoldersOverlay ? T("CONFIGURAÇÕES")
            : page == IaOverlay ? T("AJUDA")
            : page == ServersOverlay || page == CoopOverlay || page == AmericasMOverlay ? T("MULTIPLAYER")
            : page is null && !SettingsOverlay.IsVisible && !BindingsOverlay.IsVisible && LibraryView.IsVisible ? T("BIBLIOTECA")
            : "";
        BarTitle.IsVisible = !PortTabs.IsVisible && BarTitle.Text.Length > 0;
        foreach (var t in new[] { PortTabPlay, PortTabConfig, PortTabMods, PortTabSaves, PortTabKeys, PortTabVideos }) t.Classes.Set("selected", t == on);
    }

    /// <summary>As páginas ocupam só a área de conteúdo (à direita da barra lateral e abaixo da barra de cima).</summary>
    private double? _pagesLeft;
    private void PlacePages(double? width = null)
    {
        var left = width ?? _pagesLeft ?? ShellGrid.ColumnDefinitions[0].Width.Value;
        _pagesLeft = left;
        var top = 50 + (UpdateBanner.IsVisible ? UpdateBanner.Bounds.Height + 8 : 0) + (SprintBanner.IsVisible ? SprintBanner.Bounds.Height + 8 : 0);
        foreach (var (page, _) in Pages) page.Margin = new Thickness(left, top, 0, 0);
        // o Configurar e as Teclas acompanham a barra lateral aberta ou fechada
        SettingsOverlay.Margin = new Thickness(left, 50, 0, 0);
        PlaceBindings();
    }

    /// <summary>Abre uma página do menu (fecha a que estiver aberta e as configurações).</summary>
    private void OpenPage(Border page, Action open)
    {
        if (SettingsOverlay.IsVisible) CloseSettings();
        foreach (var (p, _) in Pages) if (p != page) p.IsVisible = false;
        open();
        RefreshNav();
    }

    private void ClosePages()
    {
        foreach (var (p, _) in Pages) p.IsVisible = false;
    }

    /// <summary>Fecha as páginas, o Configurar e as Teclas (menos a que está abrindo agora).</summary>
    private void CloseAllPanels(Control? except = null)
    {
        foreach (var (p, _) in Pages) if (p != except) p.IsVisible = false;
        // as teclas abertas como seção do CONFIGURAR ficam junto com ele (é a mesma tela)
        if (except != SettingsOverlay && SettingsOverlay.IsVisible && !(except == BindingsOverlay && _bindsInSettings)) CloseSettings();
        if (except != BindingsOverlay && BindingsOverlay.IsVisible) CloseBindings();
    }

    /// <summary>O item do menu aceso: o da página aberta; sem página, a Biblioteca (se ela estiver à vista).</summary>
    private void RefreshNav()
    {
        var open = Pages.FirstOrDefault(p => p.Page.IsVisible);
        // Mural, Ranking e Reports dividem o item Comunidade: ele acende com qualquer um dos três aberto
        foreach (var group in Pages.Where(p => p.Nav is not null && p.Nav != ModsBtn).GroupBy(p => p.Nav!))
            group.Key.Classes.Set("selected", group.Any(p => p.Page.IsVisible));
        NavHomeBtn.Classes.Set("selected", open.Page is null && LibraryShown);
        NavPortBtn.Classes.Set("selected", open.Page is null && !LibraryShown);
    }
}
