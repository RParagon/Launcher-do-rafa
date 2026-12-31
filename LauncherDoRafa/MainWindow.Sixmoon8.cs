using System.Diagnostics;
using System.IO;

namespace LauncherDoRafa;

// O sixmoon 8 na página do sixmoon: o instalador do autor e, depois, o JOGAR que abre a janela dele.
public partial class MainWindow
{
    /// <summary>Prévia: como se o sixmoon 8 já estivesse instalado.</summary>
    private bool _demoSixmoon8;

    private (string Exe, string Version)? Sixmoon8Here => !IsSixmoon3 ? null : PreviewMode ? (_demoSixmoon8 ? ("", "8.0.0") : null) : Sixmoon8.Installed();

    /// <summary>O botão BAIXAR O SIXMOON 8 (some com ele instalado) e o JOGAR DIRETO, que é só do 7 (o 8 abre pela janela).</summary>
    private void ShowSixmoon8(bool playing)
    {
        var has = Sixmoon8Here is not null;
        Sixmoon8Btn.IsVisible = IsSixmoon3 && !has && playing;
        PlayDirectBtn.IsVisible = IsSixmoon3 && !has && playing;
    }

    private void SetReadySixmoon8(string version) =>
        SetReady(F("sixmoon {0} instalado. O JOGAR abre a janela dele, que se atualiza sozinha. Ele confere uma chave na internet a cada 24 horas.", version));

    /// <summary>Baixa o sixmoon-setup.exe da release do srmoon, confere o SHA-256, abre e espera a pessoa terminar.</summary>
    private async Task InstallSixmoon8Async()
    {
        if (PreviewMode || _launching) return;
        if (!OperatingSystem.IsWindows()) { OpenUrl(Sixmoon8.ReleasePage); return; } // no Linux, o pacote dele é outro (.tar.gz)
        if (SaveBackups.GameRunning()) { SetStatus(T("Feche o jogo antes."), Yellow); return; }
        _launching = true;
        var file = Path.Combine(GitHub.PartialDir, Sixmoon8.SetupName);
        try
        {
            SetPrimary(T("BAIXANDO…"), PlayIcon, null, enabled: false);
            SetStatus(T("Baixando o instalador do sixmoon 8 do GitHub do srmoon…"), Yellow);
            var (_, asset) = await Sixmoon8.LatestSetupAsync(_cts.Token) ?? throw new IOException(T("Não deu para achar o instalador no GitHub do autor. Confira a internet e tente de novo."));
            if (asset.Sha256 is not { Length: 64 }) throw new IOException(F("O GitHub não informou a assinatura (SHA-256) do {0}: não instalei. Tente mais tarde.", Sixmoon8.SetupName));
            Directory.CreateDirectory(GitHub.PartialDir);
            await GitHub.DownloadAsync(asset, file, null, _cts.Token);
            SetStatus(T("O instalador do sixmoon 8 abriu: siga os passos na janela dele. Ele baixa o resto do servidor do srmoon."), Yellow);
            using var p = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            if (p is not null) await p.WaitForExitAsync(_cts.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            if (IsSixmoon3) SetError(F("Não deu para instalar o sixmoon 8: {0}", ex.Message), InstallSixmoon8Async);
            return;
        }
        finally
        {
            _launching = false;
            try { File.Delete(file); } catch { /* ainda aberto: fica para a limpeza */ }
        }
        if (!IsSixmoon3) return; // trocou de port enquanto instalava
        if (Sixmoon8Here is { } six) SetReadySixmoon8(six.Version);
        else if (ResolveLaunchExe() is not null) SetReady(T("O sixmoon 8 não foi instalado. O 7 continua aqui."), warn: true);
        else SetNeedInstall();
    }
}
