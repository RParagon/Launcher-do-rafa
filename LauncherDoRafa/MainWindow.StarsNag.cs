using Avalonia;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// O pedido de estrela no GitHub: um aviso pequeno no canto, depois de uma partida que fechou normal (era uma tela cheia
/// na abertura, o "alerta de procurado", em cima de quem só queria jogar). Só aparece enquanto tem mais gente online do
/// que estrelas, no máximo a cada 2 dias, e não trava nada: dá para usar o launcher com ele aberto. Quem diz "Já dei"
/// vê de vez em quando o pedido para indicar um amigo (o botão copia um convite com o link); some quando bate a meta
/// (Config.StarsGoal). Só o GitHub dá a estrela: o botão abre o repositório.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Um pedido por abertura do launcher: estrela, caixinha ou PortWatch, o que vier primeiro. Antes os três podiam
    /// aparecer em sequência na mesma abertura.
    /// </summary>
    private bool _askedThisRun;
    private static readonly TimeSpan StarsNagEvery = TimeSpan.FromDays(2);
    /// <summary>Depois do "JÁ DEI ESTRELA": volta a cada quantas aberturas do launcher (indicar um amigo).</summary>
    private const int StarsNagDoneEveryStarts = 5;
    private int? _nagOnline;
    private int? _nagStars;

    /// <summary>Vale pedir: a pessoa não disse que já deu, não bateu a meta, e tem mais gente online agora do que estrelas.</summary>
    private bool StarsCampaignOn =>
        _nagOnline is { } on && _nagStars is { } st && on > st && st < _cfg.StarsGoal;

    private void InitStarsNag()
    {
        StarsNagGoBtn.Click += async (_, _) =>
        {
            if (_settings.StarsNagDone)
            {
                // quem já deu estrela: o convite para um amigo vai para a área de transferência
                if (Clipboard is { } cb) await cb.SetTextAsync(InviteText);
                StarsNagGoText.Text = T("✓ COPIADO");
                StarsNagLaterBtn.IsEnabled = StarsNagCloseBtn.IsEnabled = true;
                return;
            }
            OpenUrl(RepoUrl);
            StarsNagGoText.Text = T("VALEU!");
            StarsNagLaterBtn.IsEnabled = StarsNagCloseBtn.IsEnabled = true;
            _settings.StarsNagLast = DateTime.Now;
            _settings.Save();
        };
        StarsNagDoneBtn.Click += (_, _) =>
        {
            if (_settings.StarsNagDone) { OpenUrl(RepoUrl); return; } // CONFERIR MINHA ESTRELA
            // a partir daqui só os lembretes de agradecimento (poucos, uma vez por semana)
            if (!_settings.StarsNagDone) { _settings.StarsNagDone = true; _settings.StarsNagAfterDone = 0; }
            _settings.Save();
            StarsNagLaterBtn.IsEnabled = true;
            CloseStarsNag();
            SetStatus(T("Valeu demais! Cada estrela ajuda o projeto a crescer."), Green);
        };
        StarsNagLaterBtn.Click += (_, _) => CloseStarsNag();
        StarsNagCloseBtn.Click += (_, _) => CloseStarsNag();
    }

    /// <summary>Depois de uma partida que fechou normal: mostra o aviso se a campanha está valendo e não apareceu nos últimos dias.</summary>
    private async Task MaybeShowStarsNagAsync()
    {
        if (PreviewMode) return;
        if (_settings.StarsNagDone)
        {
            // quem já deu estrela: uma vez a cada 5 partidas, pedindo para indicar um amigo
            _settings.StarsNagStarts++;
            _settings.Save();
            if (_settings.StarsNagStarts < StarsNagDoneEveryStarts) return;
        }
        else if (_settings.StarsNagLast is { } last && DateTime.Now - last < StarsNagEvery) return;
        await Task.Delay(1500); // a pessoa acabou de voltar do jogo: deixa a tela assentar
        var on = _settings.StarsNagDone ? _nagStars is not { } st || st < _cfg.StarsGoal : StarsCampaignOn;
        if (!on || _askedThisRun || SaveBackups.GameRunning() || IntroOverlay.IsVisible) return;
        _askedThisRun = true;
        ShowStarsNag();
    }

    private void ShowStarsNag()
    {
        var done = _settings.StarsNagDone;
        StarsNagGoText.Text = done ? T("COPIAR CONVITE") : T("DAR ESTRELA");
        StarsNagDoneBtn.Content = T("Já dei");
        StarsNagDoneBtn.IsVisible = !done; // quem já deu: só o convite e o AGORA NÃO
        StarsNagTitle.Text = done ? T("Chama um amigo?") : T("Curtiu a partida?");
        Avalonia.Controls.ToolTip.SetTip(StarsNagGoBtn, done ? InviteText : T("Abre o repositório no GitHub: entre (criar conta é grátis) e clique em \"Star\"."));
        if (done && !PreviewMode) { _settings.StarsNagAfterDone++; _settings.StarsNagStarts = 0; }
        StarsNagLaterBtn.IsEnabled = StarsNagCloseBtn.IsEnabled = true;
        StarsNagLaterBtn.Content = T("AGORA NÃO");
        UpdateStarsNag();
        StarsNagOverlay.IsVisible = true;
        _settings.StarsNagLast = DateTime.Now;
        _settings.Save();
    }

    private void CloseStarsNag()
    {
        StarsNagOverlay.IsVisible = false;
    }

    /// <summary>Os números de agora (o contador do servidor e as estrelas do GitHub).</summary>
    private void UpdateStarsNag()
    {
        var goal = _cfg.StarsGoal;
        var stars = _nagStars;
        StarsNagFact.Text = _settings.StarsNagDone
            ? T("Valeu pela estrela! Manda o convite para quem joga com você: o botão copia ele.")
            : stars is { } st
                ? F("Uma estrela no GitHub ajuda o launcher a chegar em mais gente. São {0} de {1}.", st.ToString("N0", Tr.Culture), goal.ToString("N0", Tr.Culture))
                : T("Uma estrela no GitHub ajuda o launcher a chegar em mais gente. É grátis e leva 10 segundos.");
        StarsNagBar.Value = stars is { } s ? Math.Min(100, 100.0 * s / goal) : 0;
        StarsNagBar.IsVisible = stars is not null;
    }

    /// <summary>O convite que vai para a área de transferência (para colar no grupo ou mandar pra um amigo).</summary>
    private string InviteText => F("Bora jogar GTA VI no PC com o Launcher do Rafa! Instala e atualiza os ports com um clique: {0} (e dá uma estrela lá ⭐)", RepoUrl);

    /// <summary>Para as prévias: a tela no meio da animação, com números de exemplo.</summary>
    internal void DemoStarsNag()
    {
        _nagOnline = 642; _nagStars = 311;
        ShowStarsNag();
    }
}
