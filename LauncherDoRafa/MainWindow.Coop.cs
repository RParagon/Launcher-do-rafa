using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// CO-OP no menu da esquerda: criar uma sala e mandar o link, ou entrar com o código de um amigo, quem está na sala e o
/// passo a passo. A sala em si é do <see cref="Coop"/> (continua com a janela escondida e o jogo aberto).
/// </summary>
public partial class MainWindow
{
    private DispatcherTimer? _coopTimer;
    private bool _coopBusy;
    private List<CoopPlayer>? _coopDemo;

    private void InitCoop()
    {
        NavCoopBtn.IsVisible = PreviewMode || (Coop.Supported && Online.Enabled(_cfg));
        NavCoopBtn.Click += (_, _) => OpenPage(CoopOverlay, OpenCoop);
        CoopCloseBtn.Click += (_, _) => CoopOverlay.IsVisible = false;
        // o co-op na mesma tela é um port à parte (o 4 Players Co-op): a página dele, com o INSTALAR e o JOGAR
        CoopLocalBtn.Click += async (_, _) => { ClosePages(); RefreshNav(); ShowPortView(); await SwitchVendorAsync(Larp.Coop4Key); };
        // ...e também liga em qualquer port, pelo Carregador do Rafa, no lugar do mod menu (ModMenu.EngineCoop4)
        CoopLocalHereBtn.Click += (_, _) => UseLocalCoopHere();
        CoopName.Text = _settings.CoopName;
        CoopCreateBtn.Click += async (_, _) => await CreateCoopAsync();
        CoopJoinBtn.Click += (_, _) => JoinCoop();
        CoopCode.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; JoinCoop(); } };
        CoopLeaveBtn.Click += (_, _) => { Coop.Current.Leave(); CoopSay(T("Você saiu da sala."), false); };
        CoopCopyBtn.Click += async (_, _) =>
        {
            try
            {
                if (Clipboard is not { } cb) return;
                await cb.SetTextAsync(Coop.Link(_cfg, Coop.Current.Code));
                CoopCopyBtn.Content = Cap(T("✓ LINK COPIADO"));
                await Task.Delay(2500);
                CoopCopyBtn.Content = T("Copiar link");
            }
            catch { CoopSay(T("Não deu para copiar. Passe o código para o amigo."), true); }
        };
        Action changed = () => Dispatcher.UIThread.Post(RefreshCoop);
        Coop.Current.Changed += changed;
        Closed += (_, _) => { Coop.Current.Changed -= changed; _coopTimer?.Stop(); };
        // "no jogo" ou não muda sem aviso da sala: confere de segundo em segundo, só com a página na tela
        _coopTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => { if (CoopOverlay.IsVisible && IsVisible) RefreshCoop(); });
        _coopTimer.Start();
        if (!PreviewMode) Opened += async (_, _) => { TakeCoopInvite(); await TakePlayLinkAsync(); };
        RefreshCoop();
    }

    private void OpenCoop()
    {
        CoopHelpBox.IsVisible = true; // redesign: a ajuda inteira abre no link "Ajuda", numa janelinha
        CoopName.Watermark = T("Seu nome na sala"); // aqui, e não no XAML: o tradutor não passa no Watermark
        CoopCode.Watermark = T("Código ou link");
        ToolTip.SetTip(CoopPrivacy, CoopPrivacy.Text);
        CoopOverlay.IsVisible = true;
        RefreshCoop();
    }

    /// <summary>O launcher foi aberto pelo link de um convite: a página do co-op, com o código pronto. Entrar é a pessoa que clica.</summary>
    private void TakeCoopInvite()
    {
        if (!Coop.Supported || Coop.TakeInvite() is not { } code) return;
        OpenPage(CoopOverlay, OpenCoop);
        if (Coop.Current.Code == code && Coop.Current.Phase != CoopPhase.Failed) return; // já está nela
        if (Coop.Current.Phase is not (CoopPhase.Off or CoopPhase.Failed))
        {
            CoopSay(F("Convite para a sala {0}. Para entrar nela, saia desta primeiro.", code), false);
            CoopCode.Text = code;
            return;
        }
        CoopCode.Text = code;
        CoopSay(F("Convite para a sala {0}: confira o seu nome e clique em ENTRAR.", code), false);
        CoopJoinBtn.Focus();
    }

    private string TakeCoopName()
    {
        var name = new string((CoopName.Text ?? "").Where(c => !char.IsControl(c) && c is not ('~' or '<' or '>' or '|')).ToArray()).Trim();
        if (name.Length > 20) name = name[..20].Trim();
        if (name != _settings.CoopName) { _settings.CoopName = name; _settings.Save(); }
        return name.Length > 0 ? name : T("Amigo");
    }

    /// <summary>
    /// O co-op na mesma tela no port escolhido: fica escolhido no MOD MENU e ligado para o próximo JOGAR. Num port sem o
    /// Carregador do Rafa (ou no próprio 4 Players Co-op, que já é isso), só explica.
    /// </summary>
    private void UseLocalCoopHere()
    {
        ClosePages(); RefreshNav(); ShowPortView();
        if (PortKey == Larp.Coop4Key) { SetStatus(T("Este port já é o co-op na mesma tela: é só clicar em JOGAR."), Green); return; }
        if (!ModMenu.Supported(PortKey))
        {
            SetStatus(T("Este port não abre com o co-op na mesma tela. Escolha outro port, ou use o port 4 Players Co-op."), Yellow);
            return;
        }
        SetModEngine(ModMenu.EngineCoop4);
        if (ModToggle.IsChecked != true) ModToggle.IsChecked = true;
    }

    /// <summary>O co-op é do LDR Menu: entrar numa sala já deixa ele escolhido e ligado para o próximo JOGAR.</summary>
    private void TurnOnLdrMenuForCoop()
    {
        if (ModMenuEngine != ModMenu.EngineLrafa) SetModEngine(ModMenu.EngineLrafa);
        if (ModToggle.IsChecked != true) ModToggle.IsChecked = true;
    }

    private async Task CreateCoopAsync()
    {
        if (_coopBusy || PreviewMode) return;
        _coopBusy = true;
        CoopSay(T("Criando a sala..."), false);
        RefreshCoop();
        try
        {
            var error = await Coop.Current.CreateAsync(_cfg, TakeCoopName());
            if (error.Length > 0) { CoopSay(CoopError(error), true); return; }
            TurnOnLdrMenuForCoop();
            CoopSay("", false);
        }
        finally { _coopBusy = false; RefreshCoop(); }
    }

    private void JoinCoop()
    {
        if (_coopBusy || PreviewMode) return;
        if (Coop.ParseCode(CoopCode.Text) is not { } code)
        {
            CoopSay(T("O código tem 6 letras e números. Cole o código ou o link que o amigo mandou."), true);
            return;
        }
        CoopSay("", false);
        Coop.Current.Join(_cfg, code, TakeCoopName());
        TurnOnLdrMenuForCoop();
    }

    private static string CoopError(string error) => error switch
    {
        "cheia" => T("Essa sala está cheia: cabem 4 pessoas."),
        "nao_existe" => T("Essa sala não existe mais. Confira o código ou peça um convite novo."),
        "versao" => T("O seu launcher e o servidor estão em versões diferentes. Atualize o launcher e tente de novo."),
        "lotado" => T("O servidor do co-op está lotado agora. Tente de novo em alguns minutos."),
        "muitas" => T("Você criou muitas salas seguidas. Espere um pouco ou use a última."),
        _ => T("Não consegui falar com o servidor do co-op. Confira a internet e tente de novo."),
    };

    private void CoopSay(string text, bool bad)
    {
        CoopNote.Text = text;
        CoopNote.IsVisible = text.Length > 0;
        CoopNote.Foreground = bad ? Yellow : new SolidColorBrush(Color.Parse("#D9FFFFFF"));
    }

    private void RefreshCoop()
    {
        if (_closed) return;
        var c = Coop.Current;
        var phase = _coopDemo is null ? c.Phase : CoopPhase.InRoom;
        var inside = phase is CoopPhase.InRoom or CoopPhase.Reconnecting or CoopPhase.Connecting;
        CoopStart.IsVisible = !inside;
        CoopRoom.IsVisible = inside;
        CoopDot.IsVisible = inside;
        CoopCreateBtn.IsEnabled = CoopJoinBtn.IsEnabled = !_coopBusy;
        if (phase == CoopPhase.Failed && c.Error.Length > 0) CoopSay(CoopError(c.Error), true);
        if (!inside) return;

        CoopRoomCode.Text = _coopDemo is null ? c.Code : "K7M2QX";
        var players = _coopDemo ?? c.Players();
        var me = players.FirstOrDefault(p => p.Me);
        CoopRoomStatus.Text = phase switch
        {
            CoopPhase.Connecting => T("Entrando na sala..."),
            CoopPhase.Reconnecting => T("A conexão caiu. Reconectando..."),
            _ when players.Any(p => p.Direct == false) && c.RelayFull => T("A ligação direta não funcionou nesta rede, e o servidor está sem vaga agora. Tente outro anfitrião ou use um Radmin VPN, Hamachi ou ZeroTier entre vocês."),
            _ when me is { InGame: true } => players.Count > 1 ? T("Tudo certo. No jogo: F4 > Co-op.") : T("O seu jogo está na sala. Falta o amigo entrar."),
            _ => T("Agora clique em JOGAR na página do port e carregue o modo história."),
        };
        CoopPlayers.Children.Clear();
        foreach (var p in players)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(new TextBlock
            {
                Text = p.Name + (p.Me ? " " + T("(você)") : "") + (p.Host ? " · " + T("anfitrião") : ""),
                FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis,
            });
            var state = new TextBlock
            {
                Text = (p.InGame ? T("no jogo") : T("fora do jogo")) + p.Direct switch { true => " · " + T("ligação direta"), false => " · " + T("pelo servidor"), _ => "" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
                Foreground = p.InGame ? Green : new SolidColorBrush(Color.Parse("#A6FFFFFF")),
            };
            Grid.SetColumn(state, 1);
            row.Children.Add(state);
            CoopPlayers.Children.Add(row);
        }
    }

    private void DemoCoop(bool room)
    {
        if (room) _coopDemo = [new(0, "Rafa", true, true, true), new(1, "Juvitando", false, false, true, true), new(2, "Um nome bem comprido", false, false, false, false)];
        OpenPage(CoopOverlay, OpenCoop);
        if (!room) { CoopCode.Text = "K7M2QX"; CoopSay(F("Convite para a sala {0}: confira o seu nome e clique em ENTRAR.", "K7M2QX"), false); }
    }
}
