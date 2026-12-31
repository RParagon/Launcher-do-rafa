using System.Linq;
using Avalonia;
using Avalonia.Controls;

namespace LauncherDoRafa;

/// <summary>
/// A primeira abertura em fila (pedido do Rafa, 13/12: "muita coisa se sobrepõe... um monte de coisa uma em cima da
/// outra"). Antes, o aviso de port experimental abria por cima do Presente de Natal, que abria por cima da Biblioteca.
/// Agora um passo de cada vez (aviso → onde instalar → atalhos → quais ports) e o resto (presente, avisos do canto,
/// easter egg) espera não ter nenhuma tela dessas na frente. Na primeira abertura de todas o presente nem abre
/// sozinho: fica no botão dele, com a bolinha.
/// </summary>
public partial class MainWindow
{
    /// <summary>Esta é a primeira abertura do launcher neste PC (o aviso ainda não tinha sido aceito ao abrir).</summary>
    private bool _firstRunSession;
    /// <summary>As boas-vindas em persa estão na tela (elas não têm um Border no XAML).</summary>
    private bool _persianWelcomeOpen;
    /// <summary>O que pediu para abrir durante a abertura (a intro): abre quando ela acabar, não por baixo dela.</summary>
    private readonly System.Collections.Generic.List<System.Action> _afterIntro = [];

    /// <summary>Alguma tela da primeira abertura (ou das que pedem atenção) está na frente: nada abre por cima.</summary>
    private bool OnboardingOpen =>
        NoticeOverlay.IsVisible || (InstallOverlay.IsVisible && _installFirstTime) || ShortcutsOverlay.IsVisible
        || PickPortsOverlay.IsVisible || PlayStyleOverlay.IsVisible || ReadyOverlay.IsVisible || WhatsNewOverlay.IsVisible || OutageOverlay.IsVisible || _persianWelcomeOpen || NatalOverlay.IsVisible || NewYearOverlay.IsVisible;

    /// <summary>Uma tela qualquer por cima da principal: os avisos que aparecem sozinhos esperam.</summary>
    private bool BusyOverlayOpen =>
        OnboardingOpen || IntroOverlay.IsVisible || SettingsOverlay.IsVisible || ModsOverlay.IsVisible || InstallOverlay.IsVisible
        || DonateOverlay.IsVisible || StarsNagOverlay.IsVisible || PreloadOverlay.IsVisible || VersionsOverlay.IsVisible
        || PcCheckOverlay.IsVisible || FoldersOverlay.IsVisible || SavesOverlay.IsVisible || ExtraModsOverlay.IsVisible;

    /// <summary>Tem algum port instalado na pasta do jogo (a primeira tela e a abertura dependem disso).</summary>
    private bool AnyPortInstalled => HasFolder && AllPorts.Any(IsPortInstalled);

    private void InitOnboarding()
    {
        _firstRunSession = !_settings.NoticeSeen;
        // quando uma tela da fila fecha, o que estava esperando (o presente) tenta de novo, depois do próximo passo
        // já ter aberto (o Post deixa o clique terminar primeiro)
        IntroOverlay.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty || e.NewValue is not false || _afterIntro.Count == 0) return;
            var todo = _afterIntro.ToList();
            _afterIntro.Clear();
            foreach (var a in todo) a();
        };
        foreach (var o in new Control[] { IntroOverlay, NoticeOverlay, InstallOverlay, ShortcutsOverlay, PickPortsOverlay, PlayStyleOverlay, ReadyOverlay, WhatsNewOverlay, OutageOverlay, SettingsOverlay, NatalOverlay, NewYearOverlay })
            o.PropertyChanged += (_, e) =>
            {
                if (e.Property == IsVisibleProperty && e.NewValue is false)
                    Avalonia.Threading.Dispatcher.UIThread.Post(ResumeWaitingOffers, Avalonia.Threading.DispatcherPriority.Background);
            };
    }

    /// <summary>
    /// O próximo passo da primeira abertura que ainda falta, um só. Sem nenhum faltando, acabou: o que esperava
    /// (o presente) pode aparecer.
    /// </summary>
    private void NextOnboardingStep()
    {
        if (IntroOverlay.IsVisible) { AfterIntro(NextOnboardingStep); return; }
        if (!_settings.NoticeSeen) { ShowNotice(); return; }
        if (!_settings.InstallAsked && Installer.Drives().Count > 0) { OpenInstall(firstTime: true); return; }
        if (!_settings.ShortcutsAsked && Shortcuts.Supported) { OpenShortcuts(firstTime: true); return; }
        if (OfferPlayStyle()) return;
        if (OfferPickPorts()) return;
        if (OfferReady()) return;
        ResumeWaitingOffers();
    }

    /// <summary>Faz agora, ou quando a abertura (a intro) sumir. Uma vez cada.</summary>
    private void AfterIntro(System.Action a)
    {
        if (!IntroOverlay.IsVisible) { a(); return; }
        if (!_afterIntro.Contains(a)) _afterIntro.Add(a);
    }

    /// <summary>O presente que ficou esperando a fila: abre agora, se não tiver mais nada na frente.</summary>
    private void ResumeWaitingOffers()
    {
        if (!_modsOfferWaiting || BusyOverlayOpen) return;
        _modsOfferWaiting = false;
        OfferModsIfNew();
    }

    /// <summary>
    /// A arte e o nome da abertura: o port de sempre; sem nenhum instalado ainda, o port do momento (o mais jogado
    /// agora para a placa da pessoa, guardado da última vez que o servidor respondeu) e, sem esse dado, o Donnie.
    /// </summary>
    private string IntroPort()
    {
        if (AnyPortInstalled) return PortKey;
        var moment = _settings.MomentPort;
        return moment.Length > 0 && AllPorts.Contains(moment) ? moment : Donnie.Key;
    }

    /// <summary>
    /// Guarda o port do momento: o que tem mais gente jogando agora entre os da marca da placa da pessoa (ou todos,
    /// sem saber a placa). Fica para a próxima abertura (a abertura vem antes da rede).
    /// </summary>
    private void RememberMomentPort(OnlineCounts c)
    {
        var mine = SuggestedGpu();
        var top = c.Ports
            .Where(p => AllPorts.Contains(p.Key) && p.Value.Playing > 0)
            .Where(p => mine is null || VendorOf(p.Key) == mine || VendorOf(p.Key) == "both")
            .OrderByDescending(p => p.Value.Playing).Select(p => p.Key).FirstOrDefault();
        if (top is null || top == _settings.MomentPort || PreviewMode) return;
        _settings.MomentPort = top;
        _settings.Save();
    }
}
