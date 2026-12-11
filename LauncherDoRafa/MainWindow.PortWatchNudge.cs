namespace LauncherDoRafa;

/// <summary>
/// O aviso do PortWatch (10/12/2026): o launcher foi aceito na lista de mods do portwatch-vi.xyz, e quem gosta dele pode
/// deixar uma curtida lá (assim mais gente acha). Um aviso só, no canto, como o da caixinha: aparece da terceira vez que
/// o launcher abre em diante, quando nada mais está na tela, e some de vez no primeiro clique (curtir, agora não ou ✕).
/// </summary>
public partial class MainWindow
{
    public const string PortWatchUrl = "https://portwatch-vi.xyz/mods/#launcher-do-rafa";

    private void InitPortWatchNudge()
    {
        PortWatchNudgeGoBtn.Click += (_, _) => { OpenUrl(PortWatchUrl); ClosePortWatchNudge(); };
        PortWatchNudgeLaterBtn.Click += (_, _) => ClosePortWatchNudge();
        PortWatchNudgeCloseBtn.Click += (_, _) => ClosePortWatchNudge();
    }

    private void ClosePortWatchNudge()
    {
        PortWatchNudge.IsVisible = false;
        if (PreviewMode) return;
        _settings.PortWatchNudgeDone = true;
        _settings.Save();
    }

    private async Task MaybeShowPortWatchNudgeAsync()
    {
        if (PreviewMode || _settings.PortWatchNudgeDone) return;
        // o DonateNudgeOpens conta as aberturas (o aviso da caixinha soma antes): quem acabou de chegar conhece o launcher primeiro
        if (_settings.DonateNudgeOpens <= 2) return;
        await Task.Delay(TimeSpan.FromSeconds(20)); // depois da caixinha (12 s): os dois não aparecem juntos
        if (SaveBackups.GameRunning() || IntroOverlay.IsVisible || StarsNagOverlay.IsVisible || DonateOverlay.IsVisible
            || DonateNudge.IsVisible || NoticeOverlay.IsVisible || Progress.IsVisible || _askedThisRun) return; // fica para a próxima vez
        _askedThisRun = true;
        PortWatchNudge.IsVisible = true;
    }
}
