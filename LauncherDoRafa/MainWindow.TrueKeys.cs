using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>O truekeys (mouse e teclado do próprio jogo, em quase todos os ports): o cartão na página MODS e o JOGAR (veja TrueKeys).</summary>
public partial class MainWindow
{
    /// <summary>Esta partida abriu com o truekeys.</summary>
    private bool _trueKeysActive;
    private string? _trueKeysLatest;

    private bool TrueKeysHere => TrueKeys.Supported(PortKey, IsWhiplashV2);

    /// <summary>
    /// Antes de abrir o jogo: põe o truekeys (ligado, num port em que ele funciona e sem controle conectado) ou devolve a DLL
    /// do jogo. Nunca impede o JOGAR: se não der, o jogo abre sem ele, com o motivo. Uma instalação que a pessoa fez por
    /// conta própria, com o truekeys desligado aqui, fica como está. Devolve o que dizer, ou null.
    /// </summary>
    private async Task<string?> PrepareTrueKeysAsync(bool play)
    {
        _trueKeysActive = false;
        var game = _settings.GamePath;
        if (PreviewMode || !OperatingSystem.IsWindows() || !HasFolder) return null;
        await _trueKeysRestoring; // a DLL do jogo voltando depois da partida anterior: termina antes de mexer de novo
        try
        {
            // a DLL do jogo estragada (de um truekeys antigo que não devolveu, ou cortada), com a original guardada ao lado:
            // volta a original, com o truekeys ligado ou não (sem isso, o jogo não abria: report #167)
            try { await Task.Run(() => TrueKeys.RepairLoader(game)); }
            catch (Exception ex) { Debug.WriteLine($"truekeys: a DLL do jogo não voltou: {ex.Message}"); }
            // no VODKA e no Sherex a pessoa pode escolher o teclado e mouse do próprio motor (CONFIGURAR > CONTROLES)
            var own = play && _settings.TrueKeys.Length > 0 && TrueKeysHere && OwnKeyboardMouse;
            var native = play && IsDarner && _darnerNative; // o Darner nativo não carrega a DLL da pasta do jogo
            var on = play && _settings.TrueKeys.Length > 0 && TrueKeysHere && !own && !native;
            var pad = on && _settings.TrueKeys != TrueKeys.Always && (WheelReady || Controllers.Scan().Any);
            if (on && !pad)
            {
                if (!TrueKeys.Downloaded())
                {
                    // ligado por padrão e ainda não baixado: baixa agora, do GitHub do autor (com o SHA-256 conferido)
                    SetStatus(F("Baixando o {0}...", "truekeys"), Yellow);
                    _settings.TrueKeysTag = _trueKeysLatest = await TrueKeys.DownloadAsync(_cts.Token);
                }
                else await UpdateTrueKeysAsync();
                _settings.TrueKeysGame = game; // antes de mexer: se parar no meio, o launcher sabe que pode desfazer
                _settings.Save();
                var verified = _settings.TrueKeysVerified.Split('|', 2) is [var sha, var at] && SameFolder(at, game) ? sha : null;
                await Task.Run(() => TrueKeys.PutAsync(game, verified: verified));
                _trueKeysActive = true;
                try { _settings.TrueKeysVerified = TrueKeys.DllSha() + "|" + System.IO.Path.GetFullPath(game); _settings.Save(); }
                catch (Exception ex) { Debug.WriteLine($"truekeys: não guardei a conferência: {ex.Message}"); }
                // as teclas trocadas no launcher (o instalador pode ter acabado de criar ou recriar o arquivo)
                try { if (_settings.TrueKeysKeys.Count > 0) await Task.Run(() => TrueKeysKeys.ApplyToGame(game, _settings.TrueKeysKeys)); }
                catch (Exception ex) { Debug.WriteLine($"truekeys: as teclas do launcher não entraram no arquivo: {ex.Message}"); }
                // começa só com teclado e mouse: se um controle conectar com o jogo aberto, o TrueKeysPadTick deixa ele valer
                _trueKeysPad = false;
                try { await Task.Run(() => TrueKeysKeys.HostPadToGame(game, keep: false)); }
                catch (Exception ex) { Debug.WriteLine($"truekeys: host_pad não voltou para ignore: {ex.Message}"); }
                // o F10 do VODKA mostra as teclas dele "(off)" com o truekeys: é assim mesmo, e o jeito de voltar fica dito
                return TrueKeys.UsesVodkaEngine(PortKey) && TrueKeys.KnowsVodka(_settings.TrueKeysTag)
                    ? F("Teclado e mouse pelo truekeys: no F10 do {0}, as teclas dele aparecem \"(off)\", e é assim mesmo.", PortName(PortKey))
                    : null;
            }
            // report #241: o truekeys ainda na pasta (de uma partida com outra pasta guardada, ou de uma vez que não voltou):
            // com o modo próprio do motor ou um controle, a DLL do jogo volta também (o Restore só troca a do truekeys)
            if (SameFolder(_settings.TrueKeysGame, game) || TrueKeys.InGame(game)) await Task.Run(() => TrueKeys.Restore(game));
            if (own) return F("Teclado e mouse do próprio {0} (CONFIGURAR > CONTROLES): o truekeys ficou de fora, e as teclas mudam no F10 > Controles.", PortName(PortKey));
            if (native && _settings.TrueKeys.Length > 0 && TrueKeysHere)
                return T("Teclado e mouse do próprio Darner nesta versão (o truekeys não funciona nela). As teclas mudam no F1, em Controls.");
            return pad ? T("Controle conectado: o truekeys ficou de fora desta vez.") : null;
        }
        catch (Exception ex)
        {
            return F("O truekeys não entrou nesta partida: {0}", ex.Message);
        }
    }

    /// <summary>
    /// O jogo fechou (ou o launcher abriu sem jogo rodando): a DLL do jogo volta para o lugar. O truekeys só fica na pasta
    /// durante a partida; o próximo JOGAR põe de novo (sem o instalador, veja TrueKeys.PutAsync). Com um jogo ainda aberto,
    /// não mexe (ele está usando a DLL).
    /// </summary>
    private Task RestoreTrueKeysAfterGame() => _trueKeysRestoring = RestoreTrueKeysCoreAsync();

    /// <summary>A devolução em andamento: o próximo JOGAR espera por ela antes de pôr o truekeys de novo.</summary>
    private Task _trueKeysRestoring = Task.CompletedTask;

    private async Task RestoreTrueKeysCoreAsync()
    {
        if (PreviewMode || !OperatingSystem.IsWindows() || !HasFolder) return;
        var game = _settings.GamePath;
        if (!SameFolder(_settings.TrueKeysGame, game)) return;
        try
        {
            await Task.Run(() =>
            {
                if (SaveBackups.GameRunning() || !TrueKeys.InGame(game)) return;
                TrueKeys.Restore(game, keepIcons: true);
            });
            _trueKeysActive = false;
        }
        catch (Exception ex) { Debug.WriteLine($"truekeys: a DLL do jogo não voltou depois da partida: {ex.Message}"); }
    }

    /// <summary>
    /// VODKA ou Sherex com "Teclado e mouse: do próprio jogo" no CONFIGURAR (LP_KBM = own): o motor cuida do teclado e do
    /// mouse (LARP_MNK=1, OpenEnvironment) e o truekeys não entra na partida. O Yotikz com "Do Yotikz" ou "Desligado" (LP_MNK), também.
    /// </summary>
    private bool OwnKeyboardMouse =>
        TrueKeys.UsesVodkaEngine(PortKey) && CurLarp.Options.Any(o => o.Var == "LP_KBM") && CurLarp.Store(_settings).GetValueOrDefault("LP_KBM", "") == "own"
        // o Yotikz: "Do Yotikz" ou "Desligado" no Teclado e mouse (LP_MNK) deixam o truekeys de fora
        || PortKey == Larp.YotikzKey && CurLarp.Store(_settings).GetValueOrDefault("LP_MNK", "") is "own" or "off";

    private static bool SameFolder(string a, string b) =>
        a.Length > 0 && b.Length > 0
        && System.IO.Path.GetFullPath(a).TrimEnd('\\', '/').Equals(System.IO.Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>As variáveis que o port precisa com o truekeys (as do AVANÇADO, postas depois, ganham).</summary>
    /// <summary>O controle está valendo nesta partida (host_pad = keep no truekeys.ini).</summary>
    private bool _trueKeysPad;
    private bool _trueKeysPadBusy;
    private int _trueKeysPadCount;

    /// <summary>
    /// Com o jogo aberto e o truekeys posto pelo launcher: um controle que conecta depois do JOGAR passa a valer sozinho,
    /// e ao desconectar volta a ser só teclado e mouse. O truekeys relê o truekeys.ini em um segundo, e o host_pad decide
    /// se o que o host manda como controle chega ao jogo (report #101, 10/12: "os controles não reconhecem mais", com o
    /// controle ligado depois de clicar em JOGAR). Quem marcou "usar mesmo com um controle conectado" fica como escolheu.
    /// Chamado a cada volta do vigia do jogo; procura os controles a cada duas.
    /// </summary>
    private void TrueKeysPadTick()
    {
        if (!_trueKeysActive || _settings.TrueKeys == TrueKeys.Always || _trueKeysPadBusy || (_trueKeysPadCount++ & 1) == 1) return;
        var game = _settings.GamePath;
        var was = _trueKeysPad;
        _trueKeysPadBusy = true;
        Task.Run(() =>
        {
            var pad = WheelReady || Controllers.Scan().Any; // o volante entra como controle
            return pad != was && TrueKeysKeys.HostPadToGame(game, pad) is not null ? pad : was;
        }).ContinueWith(t =>
        {
            _trueKeysPadBusy = false;
            if (!t.IsCompletedSuccessfully || t.Result == _trueKeysPad || !_trueKeysActive) return;
            _trueKeysPad = t.Result;
            SetStatus(t.Result ? T("Controle conectado: o jogo já aceita o controle.") : T("Controle desconectado: de volta ao teclado e mouse do truekeys."), Green);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private IEnumerable<(string Name, string Value)> TrueKeysEnv(string port) => _trueKeysActive ? TrueKeys.Env(port, _settings.TrueKeysTag) : [];

    /// <summary>
    /// No JOGAR, com o truekeys ligado: saiu uma versão nova no GitHub do autor? Baixa antes de pôr no jogo (o instalador
    /// dele atualiza o truekeys.ini sem perder as teclas). Antes só o botão ATUALIZAR da página MODS fazia isso, e quase
    /// ninguém apertava: no 13/12 havia gente no VODKA com a 0.2.2 de dias antes, sem as correções de teclado e mouse dele
    /// (report #145). Sem internet ou com o GitHub fora, joga com a que já tem, sem atrasar o JOGAR mais que uns segundos.
    /// </summary>
    private async Task UpdateTrueKeysAsync()
    {
        try
        {
            if (_trueKeysLatest is null)
            {
                using var quick = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                quick.CancelAfter(TimeSpan.FromSeconds(8));
                _trueKeysLatest = (await TrueKeys.LatestAsync(quick.Token))?.Tag;
            }
            if (!TrueKeys.IsNewer(_trueKeysLatest, _settings.TrueKeysTag)) return;
            SetStatus(F("Atualizando o {0} para a {1}...", "truekeys", _trueKeysLatest!), Yellow);
            _settings.TrueKeysTag = _trueKeysLatest = await TrueKeys.DownloadAsync(_cts.Token);
            _settings.Save();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !_cts.IsCancellationRequested)
        {
            Debug.WriteLine($"truekeys: não deu para atualizar, fica a {_settings.TrueKeysTag}: {ex.Message}");
        }
    }

    private async Task CheckTrueKeysAsync()
    {
        if (PreviewMode || _trueKeysLatest is not null) return;
        try { _trueKeysLatest = (await TrueKeys.LatestAsync(_cts.Token))?.Tag; }
        catch { /* sem internet: o LIGAR tenta de novo e diz o erro */ }
        if (_trueKeysLatest is not null && ExtraModsOverlay.IsVisible && !_extraModsBusy) RefreshExtraMods();
    }

    /// <summary>O cartão do truekeys: um interruptor só, para todos os ports.</summary>
    private Border TrueKeysCard()
    {
        var on = PreviewMode || _settings.TrueKeys.Length > 0;
        var version = PreviewMode ? "v0.1.8" : on ? _settings.TrueKeysTag : _trueKeysLatest;
        var newer = on && !PreviewMode && _trueKeysLatest is not null && _trueKeysLatest != _settings.TrueKeysTag;
        var soft = new SolidColorBrush(Color.Parse("#B8B2C6"));
        TextBlock Line(string text, IBrush brush, double size = 11.5) => new() { Text = text, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap };

        var text = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Top };
        // o nome, o estado e o autor numa linha só
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = "truekeys", FontSize = 16, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        if (on) head.Children.Add(VersionPill(T("LIGADO"), "#3DDC97"));
        head.Children.Add(new TextBlock
        {
            Text = F("por {0}", TrueKeys.Owner) + (version is { Length: > 0 } ? "  ·  " + version : ""), FontSize = 11.5, Foreground = soft, VerticalAlignment = VerticalAlignment.Center,
        });
        text.Children.Add(head);
        text.Children.Add(Line(T("Mouse e teclado de verdade: cada tecla faz a ação do próprio jogo, o mouse gira a câmera direto e os avisos mostram as teclas."), Brushes.White, 12.5));
        // a lista dos ports abre sob pedido (eram três parágrafos)
        var ports = TrueKeys.Ports.Where(AllPorts.Contains).Select(PortName).ToList();
        var more = new Button { Classes = { "link" }, Padding = new Thickness(0), Content = _trueKeysPortsOpen ? T("Esconder os ports") : F("Ver os {0} ports", ports.Count), HorizontalAlignment = HorizontalAlignment.Left };
        more.Click += (_, _) => { _trueKeysPortsOpen = !_trueKeysPortsOpen; RefreshExtraMods(); };
        text.Children.Add(Line(F("Com um controle conectado, o jogo usa o controle, até se ele ligar depois do JOGAR. Funciona em {0} ports; o autor testou no larp e no Whiplash.", ports.Count), soft));
        text.Children.Add(more);
        if (_trueKeysPortsOpen) text.Children.Add(Line(string.Join(", ", ports), soft, 11));
        if (on)
        {
            if (newer) text.Children.Add(Line(F("Saiu a {0}.", _trueKeysLatest!), Green));
            else if (!TrueKeysHere) text.Children.Add(Line(F("Não funciona no {0}: nele o jogo abre sem o truekeys.", PortName(PortKey)), Yellow));
            var always = new ToggleSwitch
            {
                Classes = { "modtoggle" }, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center,
                IsChecked = _settings.TrueKeys == TrueKeys.Always, IsEnabled = !_extraModsBusy,
            };
            always.IsCheckedChanged += (_, _) =>
            {
                if (PreviewMode) return;
                _settings.TrueKeys = always.IsChecked == true ? TrueKeys.Always : TrueKeys.Auto;
                _settings.Save();
            };
            text.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { always, new TextBlock { Text = T("Usar mesmo com um controle conectado"), FontSize = 12.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center } },
            });
        }

        var buttons = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16, 0, 0, 0), Width = 150 };
        // ligado/desligado é uma chave, como no MOD MENU
        var power = new ToggleSwitch
        {
            Classes = { "modtoggle" }, OnContent = "", OffContent = "", MinWidth = 0, IsChecked = on, VerticalAlignment = VerticalAlignment.Center,
            IsEnabled = !_extraModsBusy && (on || HasFolder), HorizontalAlignment = HorizontalAlignment.Right,
        };
        power.IsCheckedChanged += (_, _) => { if (power.IsChecked != on) _ = ChangeTrueKeysAsync(power.IsChecked == true); };
        var state = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        state.Children.Add(new TextBlock { Text = on ? T("Ligado") : T("Desligado"), FontSize = 12, FontWeight = FontWeight.Bold, Foreground = on ? Green : soft, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(power, 1);
        state.Children.Add(power);
        buttons.Children.Add(state);
        void Add(string label, bool main, Action click, bool enabled = true)
        {
            var b = new Button { Content = label, Height = 30, Padding = new Thickness(8, 0), FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Stretch,
                                 HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = !_extraModsBusy && enabled };
            b.Classes.Add(main ? "cta" : "ghost");
            b.Click += (_, _) => click();
            buttons.Children.Add(b);
        }
        if (on)
        {
            if (newer) Add(T("ATUALIZAR"), true, () => _ = ChangeTrueKeysAsync(true));
            Add(T("MUDAR TECLAS"), false, () => { if (TrueKeysHere) OpenTrueKeysBindings(); else OpenTrueKeysIni(); });
        }
        Add(T("VER AS TECLAS"), false, () => OpenUrl(TrueKeys.ControlMap));
        var page = new Button { Classes = { "link" }, Content = T("Página do mod"), HorizontalAlignment = HorizontalAlignment.Center };
        page.Click += (_, _) => OpenUrl(TrueKeys.Page);
        buttons.Children.Add(page);

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text, buttons } };
        Grid.SetColumn(buttons, 1);
        return new Border
        {
            Child = row, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 14), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#0AFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse(on ? "#733DDC97" : "#1FFFFFFF")),
        };
    }

    /// <summary>O truekeys.ini da pasta do jogo, no Bloco de Notas: o que salvar vale na hora, até com o jogo aberto.</summary>
    private void OpenTrueKeysIni()
    {
        if (PreviewMode) return;
        var ini = System.IO.Path.Combine(_settings.GamePath, TrueKeys.Ini);
        var note = BindingsOverlay.IsVisible ? BindingsNote : ExtraModsNote;
        if (!File.Exists(ini))
        {
            note.Foreground = Yellow;
            note.Text = T("As teclas ficam no truekeys.ini, que aparece na pasta do jogo depois do primeiro JOGAR com ele.");
            return;
        }
        try { Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { ini } })?.Dispose(); }
        catch (Exception ex) { note.Foreground = Red; note.Text = F("Não deu certo: {0}", ex.Message); }
    }

    /// <summary>LIGAR (baixa e deixa pronto para o próximo JOGAR), ATUALIZAR ou DESLIGAR (devolve a DLL do jogo já).</summary>
    private async Task ChangeTrueKeysAsync(bool on)
    {
        if (_extraModsBusy || PreviewMode) return;
        void Say(string text, IBrush brush) { ExtraModsNote.Foreground = brush; ExtraModsNote.Text = text; }
        if (SaveBackups.GameRunning()) { Say(T("Feche o jogo antes."), Yellow); return; }
        if (UpdateBusy || _launching) { Say(T("Espere terminar o que está rodando."), Yellow); return; }
        _extraModsBusy = true;
        RefreshExtraMods();
        try
        {
            if (on)
            {
                Say(F("Baixando o {0}...", "truekeys"), Yellow);
                _settings.TrueKeysTag = _trueKeysLatest = await TrueKeys.DownloadAsync(_cts.Token);
                if (_settings.TrueKeys.Length == 0) _settings.TrueKeys = TrueKeys.Auto;
                _settings.Save();
                Say(T("✓ truekeys ligado: entra no próximo JOGAR."), Green);
            }
            else
            {
                var game = _settings.TrueKeysGame;
                if (game.Length > 0 && Directory.Exists(game)) await Task.Run(() => TrueKeys.Restore(game));
                _settings.TrueKeys = "";
                _settings.TrueKeysGame = "";
                _settings.Save();
                Say(T("✓ truekeys desligado. As suas teclas ficam guardadas."), Green);
            }
        }
        catch (Exception ex) { Say(F("Não deu certo: {0}", ex.Message), Red); }
        finally
        {
            _extraModsBusy = false;
            RefreshExtraMods();
        }
    }
}
