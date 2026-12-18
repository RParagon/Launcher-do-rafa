using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>O botão "Xbox" da página SAVES: baixa, aponta e abre o Xbox Save Sync (XboxSaveSync.cs) para o port escolhido.</summary>
public partial class MainWindow
{
    /// <summary>O port para o qual o primeiro clique já explicou o que vai acontecer.</summary>
    private string? _xboxSyncArmed;

    /// <summary>Primeiro clique explica (de quem é o programa, o que ele faz e o risco); o segundo baixa, aponta a pasta e abre.</summary>
    private async Task XboxSyncAsync()
    {
        if (_savesBusy) return;
        var port = SavePortKey;
        var gray = new SolidColorBrush(Color.Parse("#B3FFFFFF"));
        if (!OperatingSystem.IsWindows())
        {
            SavesNote.Foreground = Yellow;
            SavesNote.Text = T("A sincronização com o Xbox só existe no Windows: ela usa o app Xbox.");
            return;
        }
        if (_xboxSyncArmed != port)
        {
            _xboxSyncArmed = port;
            SavesNote.Foreground = Yellow;
            SavesNote.Text = F("Isto abre o Xbox Save Sync, um programa do lukemarshburn (não é do launcher). Ele puxa o seu save da nuvem do Xbox para o {0} e fica na bandeja; com o modo de teste dele desligado, manda o progresso de volta quando o jogo fecha. Precisa do app Xbox do Windows, na conta em que você joga. É um uso não oficial do Xbox Live, e mandar para o Xbox troca os saves de lá: deixe o modo de teste ligado nas primeiras vezes. Clique em Xbox de novo para baixar e abrir.", PortName(PortKey));
            return;
        }
        _xboxSyncArmed = null;
        var src = SaveSource;
        if (src is null)
        {
            SavesNote.Foreground = Yellow;
            SavesNote.Text = T("Ainda não tem a pasta de saves deste port: abra o jogo e salve uma vez, e depois volte aqui.");
            return;
        }
        if (XboxSaveSync.DataDirOf(src) is not { } dataDir)
        {
            SavesNote.Foreground = Yellow;
            SavesNote.Text = T("A pasta de saves deste port não está no formato que o Xbox Save Sync usa (uma pasta 7952987A). Clique em Automática, ao lado da pasta, ou escolha a pasta 7952987A do port.");
            return;
        }
        if (XboxSaveSync.Running())
        {
            var same = string.Equals(System.IO.Path.TrimEndingDirectorySeparator(XboxSaveSync.CurrentDataDir()), dataDir, StringComparison.OrdinalIgnoreCase);
            SavesNote.Foreground = same ? gray : Yellow;
            SavesNote.Text = same
                ? T("O Xbox Save Sync já está aberto com os saves deste port: procure o ícone dele na bandeja, ao lado do relógio.")
                : T("O Xbox Save Sync já está aberto com os saves de outro port. Feche ele pela bandeja (botão direito no ícone, Exit) e clique em Xbox de novo.");
            return;
        }
        _savesBusy = true;
        try
        {
            SavesNote.Foreground = gray;
            SavesNote.Text = T("Baixando o Xbox Save Sync do GitHub do autor...");
            var last = -1;
            var progress = new Progress<(long done, long total)>(p =>
            {
                if (p.total <= 0) return;
                var pct = (int)(p.done * 100 / p.total);
                if (pct == last) return;
                last = pct;
                SavesNote.Text = F("Baixando o Xbox Save Sync do GitHub do autor... {0}%", last);
            });
            await XboxSaveSync.EnsureAsync(progress, CancellationToken.None);
            XboxSaveSync.Configure(dataDir, Installed?.Exe);
            XboxSaveSync.Open();
            SavesNote.Foreground = Green;
            SavesNote.Text = F("✓ Xbox Save Sync aberto com os saves do {0}. A janela dele é em inglês: \"Testing mode\" é o modo de teste (ligado, nada é escrito no Xbox). Antes de puxar, salve e feche o jogo no Xbox e espere um minuto.", PortName(PortKey));
        }
        catch (Exception ex)
        {
            SavesNote.Foreground = Red;
            SavesNote.Text = F("Não deu para abrir o Xbox Save Sync: {0}", ex.Message);
        }
        finally { _savesBusy = false; RefreshSaves(); }
    }
}
