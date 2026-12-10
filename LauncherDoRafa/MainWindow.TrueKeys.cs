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
        try
        {
            var on = play && _settings.TrueKeys.Length > 0 && TrueKeysHere;
            var pad = on && _settings.TrueKeys != TrueKeys.Always && Controllers.Scan().Any;
            if (on && !pad)
            {
                if (!TrueKeys.Downloaded())
                {
                    // ligado por padrão e ainda não baixado: baixa agora, do GitHub do autor (com o SHA-256 conferido)
                    SetStatus(F("Baixando o {0}...", "truekeys"), Yellow);
                    _settings.TrueKeysTag = _trueKeysLatest = await TrueKeys.DownloadAsync(_cts.Token);
                }
                _settings.TrueKeysGame = game; // antes de mexer: se parar no meio, o launcher sabe que pode desfazer
                _settings.Save();
                await Task.Run(() => TrueKeys.PutAsync(game));
                _trueKeysActive = true;
                // as teclas trocadas no launcher (o instalador pode ter acabado de criar ou recriar o arquivo)
                try { if (_settings.TrueKeysKeys.Count > 0) await Task.Run(() => TrueKeysKeys.ApplyToGame(game, _settings.TrueKeysKeys)); }
                catch (Exception ex) { Debug.WriteLine($"truekeys: as teclas do launcher não entraram no arquivo: {ex.Message}"); }
                return null;
            }
            if (SameFolder(_settings.TrueKeysGame, game)) await Task.Run(() => TrueKeys.Restore(game));
            return pad ? T("Controle conectado: o truekeys ficou de fora desta vez.") : null;
        }
        catch (Exception ex)
        {
            return F("O truekeys não entrou nesta partida: {0}", ex.Message);
        }
    }

    private static bool SameFolder(string a, string b) =>
        a.Length > 0 && b.Length > 0
        && System.IO.Path.GetFullPath(a).TrimEnd('\\', '/').Equals(System.IO.Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>As variáveis que o port precisa com o truekeys (as do AVANÇADO, postas depois, ganham).</summary>
    private IEnumerable<(string Name, string Value)> TrueKeysEnv(string port) => _trueKeysActive ? TrueKeys.Env(port) : [];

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
        var soft = new SolidColorBrush(Color.Parse("#A6FFFFFF"));
        TextBlock Line(string text, IBrush brush, double size = 11) => new() { Text = text, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap };

        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = "truekeys", FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        text.Children.Add(Line(F("por {0}", TrueKeys.Owner) + (version is { Length: > 0 } ? "  ·  " + version : ""), soft, 10.5));
        text.Children.Add(Line(T("Mouse e teclado de verdade: cada tecla faz a ação do próprio jogo, o mouse gira a câmera direto e os avisos mostram as teclas."), Brushes.White, 12));
        text.Children.Add(Line(F("O teclado e mouse padrão do launcher nestes ports: {0}. O autor testou no larp e no Whiplash; nos outros está em teste.",
            string.Join(", ", TrueKeys.Ports.Where(AllPorts.Contains).Select(PortName))), soft));
        text.Children.Add(Line(T("Controle ou teclado: com um controle conectado no JOGAR, o jogo usa o controle; sem controle, o truekeys."), soft));
        if (on)
        {
            text.Children.Add(newer ? Line(F("✓ Ligado. Saiu a {0}.", _trueKeysLatest!), Green)
                : TrueKeysHere ? Line(T("✓ Ligado: entra no próximo JOGAR."), Green)
                : Line(F("✓ Ligado, mas não funciona no {0}: nele o jogo abre sem o truekeys.", PortName(PortKey)), Yellow));
            var always = new CheckBox
            {
                IsChecked = _settings.TrueKeys == TrueKeys.Always, IsEnabled = !_extraModsBusy,
                Content = Line(T("Usar mesmo com um controle conectado"), Brushes.White),
            };
            always.IsCheckedChanged += (_, _) =>
            {
                if (PreviewMode) return;
                _settings.TrueKeys = always.IsChecked == true ? TrueKeys.Always : TrueKeys.Auto;
                _settings.Save();
            };
            text.Children.Add(always);
        }

        var buttons = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), MinWidth = 110 };
        void Add(string label, bool main, Action click, bool enabled = true)
        {
            var b = new Button { Content = label, Padding = new Thickness(12, 7), FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Stretch,
                                 HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = !_extraModsBusy && enabled };
            b.Classes.Add("ghost");
            if (main) { b.Background = new SolidColorBrush(Color.Parse("#55FF2A6D")); b.BorderBrush = Pink; }
            b.Click += (_, _) => click();
            buttons.Children.Add(b);
        }
        if (!on) Add(T("LIGAR"), true, () => _ = ChangeTrueKeysAsync(true), HasFolder);
        else
        {
            if (newer) Add(T("ATUALIZAR"), true, () => _ = ChangeTrueKeysAsync(true));
            Add(T("DESLIGAR"), false, () => _ = ChangeTrueKeysAsync(false));
            Add(T("MUDAR TECLAS"), false, () => { if (TrueKeysHere) OpenTrueKeysBindings(); else OpenTrueKeysIni(); });
        }
        Add(T("VER AS TECLAS"), false, () => OpenUrl(TrueKeys.ControlMap));
        Add(T("PÁGINA DO MOD"), false, () => OpenUrl(TrueKeys.Page));

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text, buttons } };
        Grid.SetColumn(buttons, 1);
        return new Border
        {
            Child = row, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse(on ? "#553DDC97" : "#1FFFFFFF")),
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
