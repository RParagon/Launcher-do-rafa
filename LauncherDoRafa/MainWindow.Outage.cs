namespace LauncherDoRafa;

/// <summary>
/// O pedido de desculpas pela queda do servidor (dezembro de 2026): uma tela só, uma vez, para quem já tinha o launcher
/// e atualizou. Aparece antes do O QUE MUDOU (o ENTENDI abre ele em seguida). Quem instala do zero não vê, e depois de
/// OutageNoticeUntil ninguém mais vê.
/// </summary>
public partial class MainWindow
{
    private static readonly DateTime OutageNoticeUntil = new(2027, 1, 31);
    private Action? _afterOutageNotice;

    private void InitOutageNotice()
    {
        OutageOkBtn.Click += (_, _) => CloseOutageNotice();
    }

    /// <summary>ENTENDI (ou Esc / B do controle): fecha e abre o que esperava (o O QUE MUDOU).</summary>
    private void CloseOutageNotice()
    {
        OutageOverlay.IsVisible = false;
        var next = _afterOutageNotice;
        _afterOutageNotice = null;
        next?.Invoke();
    }

    /// <summary>Mostra o pedido de desculpas se for a vez (quem atualizou e ainda não viu). then roda depois do ENTENDI.</summary>
    private bool MaybeShowOutageNotice(bool updated, Action? then)
    {
        if (_settings.OutageNoticeSeen) return false;
        // instalação nova (ou já passou da data): não viu a queda, e não vê o aviso numa atualização futura
        _settings.OutageNoticeSeen = true;
        _settings.Save();
        if (!updated || DateTime.Now.Date > OutageNoticeUntil) return false;
        _afterOutageNotice = then;
        OutageOverlay.IsVisible = true;
        return true;
    }

    /// <summary>Para as prévias.</summary>
    internal void DemoOutageNotice() => OutageOverlay.IsVisible = true;
}
