using Avalonia.Controls;

namespace LauncherDoRafa;

/// <summary>
/// O "--play &lt;port&gt;" (atalho do port na área de trabalho ou na Steam): vai para a página do port e clica em JOGAR
/// quando o botão estiver pronto. É o mesmo clique de sempre: se faltar instalar, atualizar ou pré-compilar, ele faz isso.
/// </summary>
public partial class MainWindow
{
    private bool _playLinkBusy;

    private async Task TakePlayLinkAsync()
    {
        if (PreviewMode || _playLinkBusy || PlayLink.Take() is not { } port) return;
        if (!AllPorts.Contains(port))
        {
            SetStatus(F("O atalho pede o port \"{0}\", que não existe nesta versão do launcher.", port), Yellow);
            return;
        }
        _playLinkBusy = true;
        try
        {
            ShowPortView();
            await SwitchVendorAsync(port);
            // a abertura ainda confere a pasta, as versões e as atualizações: espera o botão ficar pronto (até 1 minuto)
            for (var i = 0; i < 120 && (!PrimaryBtn.IsEnabled || _launching || _primaryAction is null); i++) await Task.Delay(500);
            if (PortKey != port) return; // a pessoa trocou de port enquanto isso: não abre nada sozinho
            if (_primaryAction is { } go && PrimaryBtn.IsEnabled && !_launching) await go();
            else SetStatus(F("Abri a página do {0}. Clique em JOGAR quando estiver pronto.", InfoOf(port).Name), Yellow);
        }
        finally { _playLinkBusy = false; }
    }

    /// <summary>O atalho do port na área de trabalho (menu ⋯ do card).</summary>
    private void MakeDesktopShortcut(string port)
    {
        var name = InfoOf(port).Name;
        try
        {
            PlayLink.DesktopShortcut(port, name);
            SetStatus(F("Atalho \"{0}\" criado na área de trabalho: ele abre o launcher e já clica em JOGAR.", name), Green);
        }
        catch (Exception ex) { SetStatus(F("Não deu para criar o atalho: {0}", ex.Message), Red); }
    }

    /// <summary>O port como jogo de fora na Steam (menu ⋯ do card). Com a Steam aberta, não grava (ela apagaria ao fechar).</summary>
    private async Task AddPortToSteamAsync(string port)
    {
        var name = InfoOf(port).Name;
        if (Environment.ProcessPath is not { } exe) return;
        if (await Task.Run(PlayLink.SteamRunning))
        {
            SetStatus(T("Feche a Steam (inclusive perto do relógio) e tente de novo: com ela aberta, a Steam apaga o atalho ao fechar."), Yellow);
            return;
        }
        try
        {
            var files = await Task.Run(PlayLink.SteamShortcutFiles);
            if (files.Count == 0) { SetStatus(T("Não achei a Steam neste PC (ou ela nunca foi aberta com uma conta)."), Yellow); return; }
            var added = await Task.Run(() => PlayLink.AddToSteam(port, name, exe, files));
            SetStatus(added > 0
                ? F("{0} adicionado à Steam. Abra a Steam: ele aparece na biblioteca (dá para usar no Big Picture e com o controle).", name)
                : F("O {0} já estava na Steam.", name), Green);
        }
        catch (Exception ex) { SetStatus(F("Não deu para adicionar à Steam: {0}", ex.Message), Red); }
    }
}
