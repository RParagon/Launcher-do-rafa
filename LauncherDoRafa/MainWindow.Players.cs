using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>JOGADORES, na página dos saves: cada pessoa (ou campanha) com o save dela neste port (SavePlayers).</summary>
public partial class MainWindow
{
    private string? ActivePlayer => _settings.SavePlayer.GetValueOrDefault(SavePortKey) is { Length: > 0 } p ? p : null;

    /// <summary>A pasta que o jogo lê com este port (a mesma conta do RESTAURAR).</summary>
    private string? PlayerSaveFolder =>
        _settings.CustomSaveDir(SavePortKey) is { Length: > 0 } custom ? custom
        : GameSaveFolder ?? SaveSource ?? (PortDataRoot is { } root ? System.IO.Path.Combine(root, SaveBackups.TitleId) : null);

    private void RenderPlayers()
    {
        var players = PreviewMode
            ? [new SaveBackup("rafa.zip", "Rafa", new DateTime(2026, 12, 10, 22, 5, 0), 0, false), new SaveBackup("irmao.zip", "Irmão", new DateTime(2026, 12, 9, 18, 30, 0), 0, false)]
            : SavePlayers.List(SaveDest, SavePortKey);
        var active = PreviewMode ? "Rafa" : ActivePlayer;
        // o zip de quem estava jogando sumiu (apagado à mão): ninguém marcado
        if (active is not null && !players.Any(p => p.Name.Equals(active, StringComparison.OrdinalIgnoreCase))) active = null;

        PlayersHint.Text = players.Count == 0
            ? T("Mais de uma pessoa neste PC? Dê um nome ao save de cada uma: trocar de jogador guarda o save de quem estava e põe o do outro, sem misturar.")
            : F("Trocar guarda o save de quem estava jogando e põe o do outro. Só neste port ({0}), com o jogo fechado.", PortName(PortKey));
        PlayersList.Children.Clear();
        ToolTip.SetTip(PlayersList, PlayersHint.Text);
        if (players.Count == 0)
            PlayersList.Children.Add(new TextBlock { Text = PlayersHint.Text, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        // maquete: linhas de lista (o ícone num quadrado, o nome, a missão embaixo e o "Jogar com este")
        foreach (var p in players)
        {
            var mine = active is not null && p.Name.Equals(active, StringComparison.OrdinalIgnoreCase);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
            row.Children.Add(new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.Parse(mine ? "#223DDC97" : "#14FFFFFF")),
                Child = new Avalonia.Controls.Shapes.Path
                {
                    Width = 15, Height = 15, Stretch = Stretch.Uniform, StrokeThickness = 2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
                    Stroke = new SolidColorBrush(Color.Parse(mine ? "#3DDC97" : "#D7D0E3")),
                    Data = Geometry.Parse("M19,21 V19 A4,4 0 0 0 15,15 H9 A4,4 0 0 0 5,19 V21 M12,11 A4,4 0 1 0 12,3 A4,4 0 1 0 12,11 Z"),
                },
            });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            text.Children.Add(new TextBlock { Text = p.Name, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            if (PreviewMode)
                text.Children.Add(new TextBlock { Text = mine ? T("jogando agora") + " · 70%" : "A festa · 4% · 09/12", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")) });
            else
            {
                var folder = PlayerSaveFolder;
                var line = mine ? ProgressLine(() => SaveProgress.InFolder(folder)) : ProgressLine(() => SaveProgress.InZip(p.Path));
                if (mine) text.Children.Add(new TextBlock { Text = T("jogando agora"), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#7CF0BE")) });
                text.Children.Add(line);
                if (!mine) ToolTip.SetTip(text, F("Guardado em {0}", p.When.ToString("g", Tr.Culture)));
            }
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            if (!mine)
            {
                var armed = _restoreArmed == "player:" + p.Name;
                var use = new Button { Content = armed ? Cap(T("CONFIRMAR")) : T("Jogar com este"), VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_savesBusy, Margin = new Thickness(10, 0, 0, 0) };
                use.Classes.Add(armed ? "mk1" : "mk2"); use.Classes.Add("sm");
                use.Click += async (_, _) => await PlayerActionAsync("switch", p.Name);
                Grid.SetColumn(use, 2);
                row.Children.Add(use);
            }
            var armedDel = _restoreArmed == "playerdel:" + p.Name;
            var del = new Button { Content = armedDel ? Cap(T("CONFIRMAR")) : "✕", VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_savesBusy, Margin = new Thickness(6, 0, 0, 0) };
            del.Classes.Add(armedDel ? "mk1" : "mkx"); if (armedDel) del.Classes.Add("sm");
            ToolTip.SetTip(del, T("Tira da lista. O save dele não é apagado: vai para BACKUPS."));
            del.Click += async (_, _) => await PlayerActionAsync("remove", p.Name);
            Grid.SetColumn(del, 3);
            row.Children.Add(del);

            PlayersList.Children.Add(new Border
            {
                Child = row, BorderBrush = new SolidColorBrush(Color.Parse("#10FFFFFF")), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 9),
            });
        }
        PlayerNameBox.Watermark = T("Nome do jogador");
        PlayersNewRow.IsVisible = players.Count < SavePlayers.MaxPlayers;
        PlayerSaveBtn.IsEnabled = PlayerNewBtn.IsEnabled = !_savesBusy;
    }

    /// <summary>
    /// "store": o save atual passa a ser o deste jogador. "switch": joga com ele (sem zip = jogador novo, do zero).
    /// "remove": sai da lista e o save dele vira um backup. Trocar e tirar pedem um segundo clique (CONFIRMAR).
    /// </summary>
    private async Task PlayerActionAsync(string what, string? rawName)
    {
        if (_savesBusy) return;
        void Note(string text, IBrush color) { SavesNote.Foreground = color; SavesNote.Text = text; }
        var name = SavePlayers.Clean(rawName);
        if (name.Length == 0) { Note(T("Escreva o nome do jogador primeiro."), Yellow); return; }
        var dest = SaveDest;
        var port = SavePortKey;
        var existing = SavePlayers.List(dest, port);
        var known = existing.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (known is not null) name = known.Name;
        var active = ActivePlayer is { } a && existing.Any(p => p.Name.Equals(a, StringComparison.OrdinalIgnoreCase)) ? a : null;

        if (what == "remove")
        {
            if (_restoreArmed != "playerdel:" + name)
            {
                _restoreArmed = "playerdel:" + name;
                Note(F("Clique em CONFIRMAR para tirar {0} da lista. O save dele vai para BACKUPS.", name), Yellow);
                RefreshSaves();
                return;
            }
            _restoreArmed = null;
            try
            {
                var moved = await Task.Run(() => SavePlayers.Remove(name, dest, port));
                if (name.Equals(ActivePlayer, StringComparison.OrdinalIgnoreCase)) { _settings.SavePlayer.Remove(port); _settings.Save(); }
                Note(moved is null ? F("✓ {0} saiu da lista.", name) : F("✓ {0} saiu da lista. O save dele ficou em {1}", name, System.IO.Path.GetFileName(moved)), Green);
            }
            catch (Exception ex) { Note(F("Não deu para tirar: {0}", ex.Message), Red); }
            RefreshSaves();
            return;
        }

        if (PlayerSaveFolder is not { } src)
        {
            Note(T("Não achei a pasta dos saves. Jogue e salve uma vez, ou escolha a pasta em ALTERAR."), Yellow);
            return;
        }
        if (SaveBackups.GameRunning()) { Note(T("Feche o jogo antes de trocar de jogador: aberto, ele grava o save de novo por cima."), Yellow); return; }
        if (known is null && existing.Count >= SavePlayers.MaxPlayers) { Note(F("Já são {0} jogadores neste port. Tire um para criar outro.", SavePlayers.MaxPlayers), Yellow); return; }

        if (what == "store")
        {
            if (!SaveBackups.HasSomething(src)) { Note(T("Ainda não tem save para guardar: jogue e salve uma vez."), Yellow); return; }
            // já existe um save com esse nome e não é o de quem está jogando: confirma antes de trocar o zip dele
            if (known is not null && !name.Equals(active, StringComparison.OrdinalIgnoreCase) && _restoreArmed != "playerstore:" + name)
            {
                _restoreArmed = "playerstore:" + name;
                Note(F("{0} já tem um save guardado. Clique de novo em ESTE SAVE É DELE para trocar pelo save atual (o antigo vai para BACKUPS).", name), Yellow);
                return;
            }
        }
        else if (name.Equals(active, StringComparison.OrdinalIgnoreCase)) { Note(F("{0} já é quem está jogando.", name), Green); return; }
        else if (_restoreArmed != "player:" + name)
        {
            _restoreArmed = "player:" + name;
            Note(known is not null
                ? active is not null ? F("Clique em CONFIRMAR para jogar com {0}. O save de {1} é guardado antes.", name, active)
                                     : F("Clique em CONFIRMAR para jogar com {0}. O save atual é guardado antes (aparece em BACKUPS).", name)
                : F("{0} é um jogador novo e começa do zero. Clique de novo em COMEÇAR DO ZERO para confirmar: o save atual é guardado antes.", name), Yellow);
            RefreshSaves();
            return;
        }

        var replacing = what == "store" && _restoreArmed == "playerstore:" + name;
        _restoreArmed = null;
        _savesBusy = true;
        RefreshSaves();
        try
        {
            if (what == "store")
            {
                await Task.Run(() =>
                {
                    if (replacing) SavePlayers.Remove(name, dest, port); // o antigo dele vira um backup comum
                    SavePlayers.Store(name, src, dest, port);
                });
                Note(F("✓ O save atual agora é o de {0}.", name), Green);
            }
            else
            {
                await Task.Run(() => SavePlayers.Switch(name, active, src, dest, port));
                Note(known is not null ? F("✓ Agora é {0} quem joga. No jogo, use Carregar jogo.", name)
                                       : F("✓ {0} começa do zero: abra o jogo e comece uma história nova.", name), Green);
            }
            _settings.SavePlayer[port] = name;
            _settings.Save();
            PlayerNameBox.Text = "";
        }
        catch (Exception ex) { Note(F("Não deu para trocar de jogador: {0}", ex.Message), Red); }
        finally { _savesBusy = false; RefreshSaves(); }
    }
}
