using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// TECLAS DO MOD MENU, na janela TECLAS E MOUSE: a tecla que abre o LDR Menu e cada atalho dele, clique e aperte a nova
/// (com Ctrl, Shift ou Alt junto, se quiser). Embaixo, as teclas do próprio port, que o launcher não troca (as do larp
/// são fixas no código dele). Pedido de 10/12, depois do F10 dos ports do larp criar um acompanhante do mod menu: a
/// pessoa escolhe para onde cada atalho vai, e uma tecla do port não pode ser escolhida para o mod menu.
/// As escolhas valem em todos os ports (Settings.LdrKeys) e entram no zrox.toml a cada JOGAR COM MOD MENU
/// (ModMenu.WithChosenKeys); o que bater com um port fica desligado só nele.
/// </summary>
public partial class MainWindow
{
    private bool _ldrMode;
    /// <summary>Esperando a tecla nova deste atalho (nome no zrox.toml).</summary>
    private string? _ldrCapture;

    private List<(string Key, string Who)> LdrTaken()
    {
        var extra = HasFolder && ExtraMods.FoldersOf(PortKey, _settings.GamePath) is { } folders ? ExtraMods.Installed(folders).Keys.ToList() : [];
        return ModMenu.TakenKeys(PortKey, extra);
    }

    private Dictionary<string, string> _ldrHand = new();

    /// <summary>A tecla que vale agora: a escolhida aqui, senão a escrita à mão no zrox.toml, senão a padrão.</summary>
    private string LdrKeyOf(string name, Dictionary<string, string> chosen) =>
        chosen.TryGetValue(name, out var c) ? c : _ldrHand.TryGetValue(name, out var h) ? h : ModMenu.DefaultKey(name);

    private Dictionary<string, string> LdrChosen() => ModMenu.Chosen(_settings.LdrKeys, _settings.LdrSlowKey);

    private void OpenLdrKeys()
    {
        LeaveTrueKeysMode();
        _ldrMode = true;
        _capture = null;
        _ldrCapture = null;
        _ldrHand = HasFolder && !PreviewMode ? ModMenu.HandKeys(PortKey, _settings.GamePath) : new();
        BindingsIntro.Text = T("Os atalhos do LDR Menu, o mod menu do launcher. Clique numa tecla e aperte a nova (pode segurar Ctrl, Shift ou Alt junto); Esc cancela. Vale no próximo JOGAR COM MOD MENU, em todos os ports. As teclas do próprio port ficam no fim: são fixas, e não dá para usar uma delas no mod menu.");
        BindingsMnkOff.IsVisible = false;
        BindingsPortBtn.IsVisible = false;
        BindingsFileBtn.IsVisible = false;
        SensitivityRow.IsVisible = false;
        BindingsResetBtn.IsVisible = true;
        BindingsResetBtn.Content = T("PADRÃO DO LDR MENU");
        ToolTip.SetTip(BindingsResetBtn, T("Volta todos os atalhos do LDR Menu para as teclas de fábrica"));
        BindingsLdrBtn.IsVisible = true;
        BindingsLdrBtn.Content = T("TECLAS DO PORT");
        ToolTip.SetTip(BindingsLdrBtn, T("Volta para as teclas do port"));
        BindingsNote.Text = "";
        BuildLdrKeysList();
        BindingsOverlay.IsVisible = true;
    }

    /// <summary>Saindo das teclas do mod menu para as do port: os botões voltam ao jeito de antes.</summary>
    private void LeaveLdrKeys()
    {
        _ldrMode = false;
        _ldrCapture = null;
        BindingsFileBtn.IsVisible = false;
        ToolTip.SetTip(BindingsResetBtn, T("Volta as teclas e a sensibilidade para as que vêm com o Victory"));
        BindingsLdrBtn.IsVisible = ModMenu.Supported(PortKey);
        BindingsLdrBtn.Content = T("TECLAS DO MOD MENU");
        ToolTip.SetTip(BindingsLdrBtn, T("Escolher as teclas do LDR Menu (o mod menu) e ver as teclas fixas do port"));
    }

    private void BuildLdrKeysList()
    {
        BindingsList.Children.Clear();
        var chosen = LdrChosen();
        var taken = LdrTaken();
        var hintBrush = new SolidColorBrush(Color.Parse("#8CFFFFFF"));
        BindingsList.Children.Add(GroupTitle(T("LDR MENU")));
        foreach (var (name, def, label) in ModMenu.LdrKeyRows)
        {
            var key = LdrKeyOf(name, chosen);
            var who = ModMenu.TakenBy(key, taken);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = T(label), FontSize = 13, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            string? hint = null;
            IBrush hintColor = hintBrush;
            if (key == "none") hint = T("Sem atalho: fica só no menu.");
            else if (who is not null && name == "menu")
                (hint, hintColor) = (F("{0} também é do {1}: os dois abrem juntos. Escolha outra tecla.", ModMenu.BaseKey(key), who), Yellow);
            else if (who is not null && key.Equals(ModMenu.BaseKey(key), StringComparison.OrdinalIgnoreCase))
                (hint, hintColor) = (F("Desligado neste port: {0} é do {1}. Escolha outra tecla para usar aqui.", key, who), Yellow);
            else if (who is not null)
                (hint, hintColor) = (F("O {0} também é do {1}: o port reage junto. Escolha outra tecla.", ModMenu.BaseKey(key), who), Yellow);
            else if (_ldrHand.ContainsKey(name) && !chosen.ContainsKey(name)) hint = T("Trocada à mão no zrox.toml do port.");
            else if (key != def) hint = F("Padrão: {0}", def);
            if (hint is not null) text.Children.Add(new TextBlock { Text = hint, FontSize = 10.5, Foreground = hintColor, TextWrapping = TextWrapping.Wrap });

            var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var waiting = _ldrCapture == name;
            var chip = new Button
            {
                Content = waiting ? T("aperte uma tecla…") : key == "none" ? T("Nenhuma") : key,
                MinWidth = 84, FontSize = 12, Padding = new Thickness(12, 6), Margin = new Thickness(4, 0, 0, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            chip.Classes.Add("ghost");
            if (waiting) { chip.Background = new SolidColorBrush(Color.Parse("#55FF2A6D")); chip.BorderBrush = Pink; }
            else if (who is not null) chip.BorderBrush = Yellow;
            ToolTip.SetTip(chip, waiting ? T("Aperte a tecla nova (Esc cancela)") : T("Clique para trocar"));
            var n = name;
            chip.Click += (_, _) => StartLdrCapture(n);
            chips.Children.Add(chip);
            // a tecla do menu não pode ficar sem: sem ela não há menu
            if (name != "menu" && key != "none") chips.Children.Add(SmallButton("✕", T("Tirar o atalho (a opção continua no menu)"), () => SetLdrKey(n, "none")));
            if (chosen.ContainsKey(name)) chips.Children.Add(SmallButton("↺", F("Voltar para a padrão ({0})", def), () => SetLdrKey(n, null)));

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(text);
            Grid.SetColumn(chips, 1);
            row.Children.Add(chips);
            BindingsList.Children.Add(row);
        }

        // as teclas do port (e dos mods da página MODS instalados nele): fixas, só para ver
        BindingsList.Children.Add(GroupTitle(T("TECLAS DO PORT (FIXAS)")));
        if (taken.Count == 0)
            BindingsList.Children.Add(new TextBlock { Text = T("Este port não usa nenhuma tecla dos atalhos do LDR Menu."), FontSize = 12, Foreground = hintBrush, TextWrapping = TextWrapping.Wrap });
        foreach (var group in taken.GroupBy(t => t.Who))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(new TextBlock { Text = T(group.Key), FontSize = 13, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            foreach (var k in group.Select(t => t.Key).Distinct())
                chips.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#14FFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5),
                    Margin = new Thickness(4, 0, 0, 0), MinWidth = 40,
                    Child = new TextBlock { Text = k, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
                });
            Grid.SetColumn(chips, 1);
            row.Children.Add(chips);
            BindingsList.Children.Add(row);
        }
        if (taken.Count > 0)
            BindingsList.Children.Add(new TextBlock
            {
                Text = T("Essas teclas são do port com ou sem Ctrl, Shift ou Alt (ele olha só a tecla). Um atalho do LDR Menu na tecla sozinha fica desligado neste port; com Ctrl, Shift ou Alt ele continua ligado, mas o port reage junto."),
                FontSize = 10.5, Foreground = hintBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
            });
    }

    private static TextBlock GroupTitle(string text) => new()
    {
        Text = text, FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2,
        Foreground = new SolidColorBrush(Color.Parse("#FF7AA2")), Margin = new Thickness(0, 8, 0, 2),
    };

    private void StartLdrCapture(string name)
    {
        _ldrCapture = name;
        BindingsNote.Foreground = Yellow;
        BindingsNote.Text = T("Aperte a tecla nova (pode segurar Ctrl, Shift ou Alt). Esc cancela.");
        BuildLdrKeysList();
    }

    private void OnLdrCaptureKey(KeyEventArgs e)
    {
        if (_ldrCapture is null || !BindingsOverlay.IsVisible) return;
        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            _ldrCapture = null;
            BindingsNote.Text = "";
            BuildLdrKeysList();
            return;
        }
        // só Ctrl, Shift ou Alt: espera a tecla de verdade
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        var chord = ModMenu.ChordOf(e.Key, e.KeyModifiers);
        if (chord is null)
        {
            BindingsNote.Foreground = Red;
            BindingsNote.Text = T("Essa tecla o LDR Menu não lê. Tente outra (letras, números, F1 a F12, setas, Insert, Home...).");
            return;
        }
        SetLdrKey(_ldrCapture, chord);
    }

    /// <summary>Grava a tecla de um atalho (null = volta à padrão, "none" = sem atalho). Uma tecla do port é recusada.</summary>
    private void SetLdrKey(string name, string? chord)
    {
        var chosen = LdrChosen();
        var taken = LdrTaken();
        var target = chord ?? ModMenu.DefaultKey(name);
        if (chord is not null && chord != "none" && ModMenu.TakenBy(chord, taken) is { } who)
        {
            BindingsNote.Foreground = Red;
            BindingsNote.Text = F("{0} é do {1}: as duas coisas aconteceriam juntas. Escolha outra tecla.", ModMenu.BaseKey(chord), who);
            return;
        }
        _ldrCapture = null;
        var old = LdrKeyOf(name, chosen);
        string? note = null;
        // a mesma tecla em outro atalho: os dois trocam de tecla (o Z-ROX faria os dois de uma vez)
        if (target != "none")
        {
            var other = ModMenu.LdrKeyRows.FirstOrDefault(r => r.Name != name && LdrKeyOf(r.Name, chosen).Equals(target, StringComparison.OrdinalIgnoreCase));
            if (other.Name is not null)
            {
                var give = other.Name == "menu" || (old != "none" && ModMenu.TakenBy(old, taken) is null) ? old : "none";
                if (other.Name == "menu" && give == "none")
                {
                    BindingsNote.Foreground = Red;
                    BindingsNote.Text = F("{0} abre o LDR Menu. Escolha outra tecla.", target);
                    return;
                }
                Store(chosen, other.Name, give);
                note = give == "none" ? F("Salvo. \"{0}\" usava {1} e ficou sem atalho.", T(other.Label), target)
                                      : F("Salvo. \"{0}\" usava {1} e ficou com {2}.", T(other.Label), target, give);
            }
        }
        Store(chosen, name, target);
        _settings.LdrKeys = chosen;
        // a câmera lenta passou a ser escolhida aqui: o seletor antigo não volta por baixo
        _settings.LdrSlowKey = "";
        if (!PreviewMode) _settings.Save();
        BindingsNote.Foreground = note is null ? Green : Yellow;
        BindingsNote.Text = note ?? T("✓ Salvo. Vale no próximo JOGAR COM MOD MENU.");
        BuildLdrKeysList();
    }

    /// <summary>Guarda a escolha; a tecla padrão (sem nada à mão no zrox.toml) não precisa ficar guardada.</summary>
    private void Store(Dictionary<string, string> chosen, string name, string key)
    {
        if (key == ModMenu.DefaultKey(name) && !_ldrHand.ContainsKey(name)) chosen.Remove(name);
        else chosen[name] = key;
    }

    private void ResetLdrKeys()
    {
        _ldrCapture = null;
        _settings.LdrKeys = new();
        _settings.LdrSlowKey = "";
        if (!PreviewMode) _settings.Save();
        BindingsNote.Foreground = Green;
        BindingsNote.Text = T("✓ Os atalhos do LDR Menu voltaram para as teclas de fábrica.");
        BuildLdrKeysList();
    }
}
