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
        var extra = HasFolder && ExtraMods.FoldersOf(PortKey, _settings.GamePath) is { } folders ? ExtraMods.EnabledIds(folders) : [];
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
        BindingsIntro.Text = T("Teclas do LDR Menu, o mod menu do launcher, no teclado do jogo. Clique num atalho (no teclado ou na lista) e aperte a tecla nova, com Ctrl, Shift ou Alt junto se quiser; clique numa tecla livre para pôr um atalho nela. Vale no próximo JOGAR COM MOD MENU.");
        // o teclado desenhado pede a janela larga, como a do truekeys
        BindingsCard.Width = double.NaN;
        BindingsCard.MaxWidth = _bindsInSettings ? double.PositiveInfinity : 980; // no CONFIGURAR, a largura das opções
        BindingsCard.Margin = new Thickness(16, 4, 16, 14); // redesign: a página fica abaixo da barra de cima
        BindingsMnkOff.IsVisible = false;
        BindingsPortBtn.IsVisible = false;
        BindingsFileBtn.IsVisible = false;
        SensitivityRow.IsVisible = false;
        BindingsResetBtn.IsVisible = true;
        BindingsResetBtn.Content = Cap(T("PADRÃO DO LDR MENU")).Replace("Ldr menu", "LDR Menu");
        ToolTip.SetTip(BindingsResetBtn, T("Volta todos os atalhos do LDR Menu para as teclas de fábrica"));
        // com o truekeys, as abas do alto levam de volta; sem ele, o botão de baixo
        BindingsLdrBtn.IsVisible = !TrueKeysKeysHere;
        BindingsLdrBtn.Content = Cap(T("TECLAS DO PORT"));
        ToolTip.SetTip(BindingsLdrBtn, T("Volta para as teclas do port"));
        BindingsNote.Text = "";
        BuildLdrKeysList();
        BindingsOverlay.IsVisible = true;
    }

    /// <summary>Saindo das teclas do mod menu para as do port: os botões e a largura voltam ao jeito de antes.</summary>
    private void LeaveLdrKeys()
    {
        var was = _ldrMode;
        _ldrMode = false;
        _ldrCapture = null;
        BindingsFileBtn.IsVisible = false;
        ToolTip.SetTip(BindingsResetBtn, T("Volta as teclas e a sensibilidade para as que vêm com o Victory"));
        // com o truekeys a aba MOD MENU fica no alto; sem ele, o botão de baixo
        BindingsLdrBtn.IsVisible = ModMenu.Supported(PortKey) && !TrueKeysKeysHere;
        BindingsLdrBtn.Content = Cap(T("TECLAS DO MOD MENU"));
        ToolTip.SetTip(BindingsLdrBtn, T("Escolher as teclas do LDR Menu (o mod menu) e ver as teclas fixas do port"));
        if (was)
        {
            BindingsCard.Width = double.NaN;
            BindingsCard.MaxWidth = double.PositiveInfinity;
            BindingsCard.Margin = new Thickness(16, 4, 16, 14);
        }
    }

    // ------------------------------------------------------------------ o teclado desenhado, com o LDR Menu

    private static readonly Color LdrColor = Color.Parse("#FF7AA2");     // atalho do LDR Menu
    private static readonly Color LdrMenuColor = Color.Parse("#A98BFF"); // a tecla que abre o menu
    private static readonly Color PortColor = Color.Parse("#5B9BFF");    // tecla fixa do port
    private static readonly Color ClashColor = Color.Parse("#FFD166");   // as duas coisas na mesma tecla
    private static readonly Color MovedColor = Color.Parse("#3DDC97");   // o atalho que mudou sozinho de tecla neste port

    /// <summary>A tecla de cada atalho como a pessoa deixou (escolhida, à mão ou a padrão).</summary>
    private Dictionary<string, string> _ldrWanted = new();
    /// <summary>A tecla de cada atalho neste port, depois de adaptar (o que o JOGAR grava no zrox.toml).</summary>
    private Dictionary<string, string> _ldrNow = new();
    private List<ModMenu.Move> _ldrMoves = [];

    /// <summary>Quais atalhos o launcher pode mudar de tecla: não o escrito à mão no zrox.toml (a câmera lenta sim, como no JOGAR).</summary>
    private bool LdrMovable(string name, Dictionary<string, string> chosen) =>
        name == "slow_motion" || chosen.ContainsKey(name) || !_ldrHand.ContainsKey(name);

    /// <summary>O que muda num port: com "adaptar sozinho", as trocas de tecla; sem, os atalhos que ficam desligados.</summary>
    private List<ModMenu.Move> LdrMovesFor(IReadOnlyList<(string Key, string Who)> taken, Dictionary<string, string> chosen) =>
        _settings.LdrKeysAdapt
            ? ModMenu.Adapt(_ldrWanted, taken, n => LdrMovable(n, chosen))
            : ModMenu.LdrKeyRows.Where(r => r.Name != "menu" && LdrMovable(r.Name, chosen) && _ldrWanted[r.Name] != "none"
                                            && taken.Any(t => t.Key.Equals(_ldrWanted[r.Name], StringComparison.OrdinalIgnoreCase)))
                .Select(r => new ModMenu.Move(r.Name, _ldrWanted[r.Name], "none", ModMenu.TakenBy(_ldrWanted[r.Name], taken)!)).ToList();
    private List<(string Key, string Who)> _ldrTakenNow = [];

    /// <summary>Os atalhos que caem nesta tecla do desenho (com ou sem Ctrl, Shift ou Alt).</summary>
    private List<(string Name, string Chord, string Label)> LdrOn(string zroxKey) =>
        ModMenu.LdrKeyRows.Where(r => _ldrNow[r.Name] != "none" && ModMenu.BaseKey(_ldrNow[r.Name]).Equals(zroxKey, StringComparison.OrdinalIgnoreCase))
            .Select(r => (r.Name, _ldrNow[r.Name], r.Label)).ToList();

    private List<string> PortOn(string zroxKey) =>
        _ldrTakenNow.Where(t => t.Key.Equals(zroxKey, StringComparison.OrdinalIgnoreCase)).Select(t => t.Who).Distinct().ToList();

    private void BuildLdrKeysList()
    {
        BindingsList.Children.Clear();
        var chosen = LdrChosen();
        _ldrTakenNow = LdrTaken();
        _ldrWanted = ModMenu.LdrKeyRows.ToDictionary(r => r.Name, r => LdrKeyOf(r.Name, chosen));
        _ldrMoves = LdrMovesFor(_ldrTakenNow, chosen);
        _ldrNow = _ldrWanted.ToDictionary(kv => kv.Key, kv => _ldrMoves.FirstOrDefault(m => m.Name == kv.Key)?.To ?? kv.Value);

        BindingsList.Children.Add(TkTabs());
        // adaptar sozinho: o atalho que bate com uma tecla do port vai para uma livre só nesse port
        var adapt = new CheckBox
        {
            IsChecked = _settings.LdrKeysAdapt, FontSize = 12, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 4),
            Content = T("Adaptar sozinho a cada port: o atalho que bate com uma tecla do port vai para uma tecla livre (Home, End, Insert...) só nesse port"),
        };
        ToolTip.SetTip(adapt, T("Desligado, o atalho que bate com uma tecla do port fica sem tecla nesse port (a opção continua no menu do F4)."));
        adapt.IsCheckedChanged += (_, _) =>
        {
            _settings.LdrKeysAdapt = adapt.IsChecked == true;
            if (!PreviewMode) _settings.Save();
            BindingsNote.Foreground = Green;
            BindingsNote.Text = T("✓ Salvo. Vale no próximo JOGAR COM MOD MENU.");
            BuildLdrKeysList();
        };
        BindingsList.Children.Add(adapt);
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 4) };
        head.Children.Add(new TextBlock
        {
            Text = T("O LDR Menu lê só o teclado (o mouse fica com o jogo). As teclas azuis são do port e não mudam: um atalho do mod menu não pode ir para elas."),
            FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A6FFFFFF")), TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
        });
        var legend = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 430 };
        foreach (var (color, name) in new[] { (LdrMenuColor, "Abre o menu"), (LdrColor, "Atalho do LDR Menu"), (MovedColor, "Mudou sozinho neste port"), (PortColor, "Tecla do port (fixa)"), (ClashColor, "Choque") })
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(10, 2, 0, 2) };
            item.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center });
            item.Children.Add(new TextBlock { Text = T(name), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#B3FFFFFF")) });
            legend.Children.Add(item);
        }
        Grid.SetColumn(legend, 1);
        head.Children.Add(legend);
        BindingsList.Children.Add(head);

        // o mesmo teclado do truekeys, com o numérico ao lado
        var board = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        board.Children.Add(BuildLdrKeyboard());
        var side = new StackPanel { Width = 150, Spacing = 12, VerticalAlignment = VerticalAlignment.Bottom };
        side.Children.Add(new TextBlock
        {
            Text = T("TECLADO NUMÉRICO"), FontSize = 9, FontWeight = FontWeight.Bold, LetterSpacing = 1.5, HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF")), Margin = new Thickness(0, 0, 0, -6),
        });
        var pad = new Canvas { Width = 3 * 40 - 4, Height = 4 * 40 - 4, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (key, cap, x, yy) in NumPad)
        {
            var cell = LdrCell(key, cap, (key == "Num0" ? 2 : 1) * 40 - 4, 36);
            Canvas.SetLeft(cell, x * 40);
            Canvas.SetTop(cell, yy * 40);
            pad.Children.Add(cell);
        }
        side.Children.Add(pad);
        board.Children.Add(side);
        BindingsList.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#14000000")), BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12),
            Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = board },
        });

        // os quadros, como os do truekeys: o menu e os atalhos, e as teclas do port
        var cards = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var rows = ModMenu.LdrKeyRows;
        cards.Children.Add(LdrCard(T("ABRIR O MENU E PODERES"), LdrColor, rows.Where(r => r.Name is "menu" or "invincible" or "never_wanted" or "clear_wanted" or "give_weapons" or "slow_motion"), chosen));
        cards.Children.Add(LdrCard(T("CRIAR E IR"), LdrColor, rows.Where(r => r.Name is "spawn_vehicle" or "spawn_companion" or "spawn_prop" or "teleport_waypoint"), chosen));
        cards.Children.Add(LdrCard(T("CÂMERA E OLHAR"), LdrColor, rows.Where(r => r.Name is "free_camera" or "first_person" or "look" or "inspect"), chosen));
        cards.Children.Add(LdrPortCard());
        cards.Children.Add(LdrConflictsCard(chosen));
        BindingsList.Children.Add(cards);
    }

    private Control BuildLdrKeyboard()
    {
        var canvas = new Canvas();
        double y = 0;
        foreach (var row in KeyboardRows)
        {
            // a fileira do F1 ao F12 é a do mod menu: aqui ela tem a altura das outras, para caber o nome do atalho
            var h = KeyUnit - KeyGap;
            foreach (var (key, cap, x, w) in row)
            {
                var cell = LdrCell(key, cap, w * KeyUnit - KeyGap, h);
                Canvas.SetLeft(cell, x * KeyUnit);
                Canvas.SetTop(cell, y);
                canvas.Children.Add(cell);
            }
            y += h + KeyGap + (row[0].Cap == "Esc" ? 6 : 0);
        }
        canvas.Width = 18.25 * KeyUnit - KeyGap;
        canvas.Height = y - KeyGap;
        return canvas;
    }

    /// <summary>O nome curto de cada atalho, para caber na tecla desenhada.</summary>
    private static readonly Dictionary<string, string> LdrShort = new()
    {
        ["menu"] = "Menu", ["spawn_vehicle"] = "Veículo", ["give_weapons"] = "Armas", ["clear_wanted"] = "Procurado",
        ["never_wanted"] = "Nunca procurado", ["invincible"] = "Invencível", ["spawn_companion"] = "Acompanhante", ["spawn_prop"] = "Objeto",
        ["inspect"] = "Em volta", ["look"] = "Olhar", ["teleport_waypoint"] = "Teleporte", ["free_camera"] = "Câmera livre",
        ["first_person"] = "1ª pessoa", ["slow_motion"] = "Câmera lenta",
    };

    /// <summary>"larp (modo a pé)" → "modo a pé": o que cabe na tecla desenhada.</summary>
    private static string ShortWho(string who)
    {
        var open = who.IndexOf('(');
        return open > 0 && who.EndsWith(')') ? who[(open + 1)..^1] : who;
    }

    /// <summary>"Shift+F5" → "⇧ " (o que vai antes do nome do atalho na tecla desenhada).</summary>
    private static string ModsMark(string chord) =>
        (chord.Contains("Ctrl+") ? "Ctrl " : "") + (chord.Contains("Shift+") ? "⇧ " : "") + (chord.Contains("Alt+") ? "Alt " : "");

    /// <summary>Uma tecla desenhada: a legenda no alto, na cor do que ela faz, e embaixo o atalho do mod menu ou o do port.</summary>
    private Control LdrCell(string? tkKey, string cap, double width, double height)
    {
        var zrox = tkKey is null ? null : ModMenu.ZroxKeyOf(tkKey);
        var ldr = zrox is null ? [] : LdrOn(zrox);
        var port = zrox is null ? [] : PortOn(zrox);
        var waiting = _ldrCapture is { } c && ldr.Any(o => o.Name == c);
        var clash = ldr.Count > 0 && port.Count > 0;
        var moved = ldr.Count > 0 && ldr.All(o => _ldrMoves.Any(m => m.Name == o.Name));
        var color = clash ? ClashColor : ldr.Any(o => o.Name == "menu") ? LdrMenuColor : moved ? MovedColor : ldr.Count > 0 ? LdrColor : port.Count > 0 ? PortColor : Color.Parse("#40FFFFFF");
        var used = ldr.Count > 0 || port.Count > 0;
        var panel = new StackPanel { Spacing = 1 };
        panel.Children.Add(new TextBlock { Text = T(cap), FontSize = 9, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(used ? color : Color.Parse("#59FFFFFF")) });
        if (used || waiting)
        {
            // a tecla do port vem primeiro: é ela que vale (o atalho do mod menu na tecla sozinha fica desligado aqui)
            var parts = port.Select(w => ShortWho(T(w))).Concat(ldr.Select(o => ModsMark(o.Chord) + T(LdrShort.GetValueOrDefault(o.Name, o.Label)))).Distinct().ToList();
            var words = waiting ? T("aperte…") : string.Join(" / ", parts.Take(2)) + (parts.Count > 2 ? " +" : "");
            var room = width - 10;
            var label = new TextBlock
            {
                Text = words, FontSize = 8.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, LineHeight = 10,
                TextWrapping = TextWrapping.Wrap, MaxLines = height > 40 ? 2 : 1, TextTrimming = TextTrimming.CharacterEllipsis,
                Width = Math.Max(room, words.Split(' ').Max(w => w.Length) * 5.1),
            };
            panel.Children.Add(new Viewbox
            {
                Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Width = room, MaxHeight = height > 40 ? 22 : 11,
                HorizontalAlignment = HorizontalAlignment.Left, Child = label,
            });
        }
        var b = new Button
        {
            Width = width, Height = height, Padding = new Thickness(5, 3), Content = panel, CornerRadius = new CornerRadius(6),
            HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top,
            BorderThickness = new Thickness(used ? 1.5 : 1),
            Background = new SolidColorBrush(waiting ? Color.Parse("#66FF2A6D") : used ? Color.FromArgb(0x26, color.R, color.G, color.B) : Color.Parse("#0AFFFFFF")),
            BorderBrush = new SolidColorBrush(waiting ? Color.Parse("#FF2A6D") : used ? color : Color.Parse("#1FFFFFFF")),
            // a tecla que o LDR Menu não lê fica apagada
            IsEnabled = zrox is not null, Cursor = new Cursor(StandardCursorType.Hand),
        };
        b.Classes.Add("tkkey");
        var tips = ldr.Select(o => F("{0}: {1}", o.Chord, T(o.Label))).Concat(port.Select(w => F("{0}: {1} · fixa", zrox!, T(w)))).ToList();
        if (tips.Count > 0) ToolTip.SetTip(b, string.Join("\n", tips));
        if (zrox is not null) b.Click += (_, _) => LdrKeyClicked(b, zrox, ldr, port);
        return b;
    }

    /// <summary>
    /// Clicou numa tecla do desenho: um atalho nela espera a tecla nova (mais de um, pergunta qual); uma tecla livre
    /// oferece os atalhos para pôr nela; uma do port só explica.
    /// </summary>
    private void LdrKeyClicked(Control from, string key, List<(string Name, string Chord, string Label)> ldr, List<string> port)
    {
        if (port.Count > 0 && ldr.Count == 0)
        {
            BindingsNote.Foreground = Yellow;
            BindingsNote.Text = F("{0} é do {1}: é fixa no port e não pode ir para o mod menu.", key, T(port[0]));
            return;
        }
        if (ldr.Count == 1) { StartLdrCapture(ldr[0].Name); return; }
        var menu = new MenuFlyout();
        foreach (var o in ldr)
        {
            var item = new MenuItem { Header = F("Trocar a tecla de: {0} ({1})", T(o.Label), o.Chord) };
            var n = o.Name;
            item.Click += (_, _) => StartLdrCapture(n);
            menu.Items.Add(item);
        }
        if (ldr.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = F("Pôr em {0}:", key), IsEnabled = false });
            foreach (var r in ModMenu.LdrKeyRows)
            {
                var item = new MenuItem { Header = F("{0} (agora: {1})", T(r.Label), _ldrWanted[r.Name] == "none" ? T("Nenhuma") : _ldrWanted[r.Name]) };
                var n = r.Name;
                item.Click += (_, _) => SetLdrKey(n, key);
                menu.Items.Add(item);
            }
        }
        menu.ShowAt(from);
    }

    /// <summary>Um quadro de atalhos: o que faz, a tecla (clique para trocar), ✕ tira e ↺ volta ao padrão.</summary>
    private Control LdrCard(string title, Color color, IEnumerable<(string Name, string Key, string Label)> rows, Dictionary<string, string> chosen)
    {
        var list = new StackPanel { Spacing = 4 };
        list.Children.Add(new TextBlock
        {
            Text = title, FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2, Foreground = new SolidColorBrush(color), Margin = new Thickness(0, 0, 0, 2),
        });
        foreach (var (name, def, label) in rows)
        {
            var key = _ldrWanted[name];
            var move = _ldrMoves.FirstOrDefault(m => m.Name == name);
            // adaptado neste port, não há choque: só mostra para onde foi
            var who = move is { To: not "none" } ? null : ModMenu.TakenBy(key, _ldrTakenNow);
            var waiting = _ldrCapture == name;
            var chip = new Button
            {
                Content = waiting ? T("aperte uma tecla…") : key == "none" ? T("Nenhuma") : key, MinWidth = 44, FontSize = 10.5, Padding = new Thickness(8, 3),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            };
            chip.Classes.Add("ghost");
            if (waiting) { chip.Background = new SolidColorBrush(Color.Parse("#55FF2A6D")); chip.BorderBrush = Pink; }
            else if (who is not null) chip.BorderBrush = new SolidColorBrush(ClashColor);
            else if (move is not null) chip.BorderBrush = new SolidColorBrush(MovedColor);
            else if (key != def) chip.BorderBrush = new SolidColorBrush(Color.Parse("#99FFD166"));
            ToolTip.SetTip(chip, F("Padrão: {0} · clique para trocar", def));
            var n = name;
            chip.Click += (_, _) => StartLdrCapture(n);
            var keys = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            keys.Children.Add(chip);
            // a tecla do menu não pode ficar sem: sem ela não há menu
            if (name != "menu" && key != "none") keys.Children.Add(TinyButton("✕", T("Tirar o atalho (a opção continua no menu)"), () => SetLdrKey(n, "none")));
            if (chosen.ContainsKey(name)) keys.Children.Add(TinyButton("↺", F("Voltar para a padrão ({0})", def), () => SetLdrKey(n, null)));

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            text.Children.Add(new TextBlock { Text = T(label), FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White });
            string? hint = null;
            if (move is { To: not "none" }) hint = F("Neste port vai para {0}: {1} é do {2}.", move.To, ModMenu.BaseKey(move.From), T(move.Who));
            else if (key == "none") hint = T("Sem atalho: fica só no menu.");
            else if (who is not null && name == "menu") hint = F("{0} também é do {1}: os dois abrem juntos. Escolha outra tecla.", ModMenu.BaseKey(key), T(who));
            else if (who is not null && key.Equals(ModMenu.BaseKey(key), StringComparison.OrdinalIgnoreCase)) hint = F("Desligado neste port: {0} é do {1}. Escolha outra tecla para usar aqui.", key, T(who));
            else if (who is not null) hint = F("O {0} também é do {1}: o port reage junto. Escolha outra tecla.", ModMenu.BaseKey(key), T(who));
            else if (_ldrHand.ContainsKey(name) && !chosen.ContainsKey(name)) hint = T("Trocada à mão no zrox.toml do port.");
            if (hint is not null)
                text.Children.Add(new TextBlock { Text = hint, FontSize = 9.5, TextWrapping = TextWrapping.Wrap,
                                                  Foreground = new SolidColorBrush(who is not null ? ClashColor : move is not null ? MovedColor : Color.Parse("#8CFFFFFF")) });
            // em quais ports essa tecla é do port (o que acontece em cada um fica no quadro CONFLITOS NOS PORTS)
            var ports = ModMenu.PortsUsing(key).Where(p => p != PortKey).Select(ModMenu.PortName).ToList();
            if (ports.Count > 0)
            {
                var also = new TextBlock
                {
                    Text = F("Bate também com: {0}", string.Join(", ", ports.Take(3)) + (ports.Count > 3 ? F(" e mais {0}", ports.Count - 3) : "")),
                    FontSize = 9.5, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#8CFFFFFF")),
                };
                ToolTip.SetTip(also, string.Join("\n", ports));
                text.Children.Add(also);
            }
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(text);
            Grid.SetColumn(keys, 1);
            row.Children.Add(keys);
            list.Children.Add(row);
        }
        return Card(list, color);
    }

    /// <summary>
    /// CONFLITOS NOS PORTS: em cada port do launcher (sem contar os mods da página MODS), os atalhos que batem com as teclas
    /// dele e o que acontece com cada um (vai para outra tecla, ou fica sem). Ports com o mesmo resultado ficam juntos.
    /// </summary>
    private Control LdrConflictsCard(Dictionary<string, string> chosen)
    {
        var list = new StackPanel { Spacing = 6 };
        list.Children.Add(new TextBlock
        {
            Text = T("CONFLITOS NOS PORTS"), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2, Foreground = new SolidColorBrush(ClashColor), Margin = new Thickness(0, 0, 0, 2),
        });
        var hint = new SolidColorBrush(Color.Parse("#8CFFFFFF"));
        var groups = ModMenu.Ports
            .Select(p => (Port: p, Text: string.Join(", ", LdrMovesFor(ModMenu.TakenKeys(p, []), chosen).Select(m =>
                F("{0} {1} → {2}", T(ModMenu.LdrKeyRows.First(r => r.Name == m.Name).Label), m.From, m.To == "none" ? T("sem atalho") : m.To)))))
            .Where(x => x.Text.Length > 0)
            .GroupBy(x => x.Text).ToList();
        if (groups.Count == 0)
            list.Children.Add(new TextBlock { Text = T("Com estas teclas, nenhum port bate com o LDR Menu."), FontSize = 11, Foreground = hint, TextWrapping = TextWrapping.Wrap });
        foreach (var g in groups)
        {
            var here = g.Any(x => x.Port == PortKey);
            var item = new StackPanel { Spacing = 1 };
            item.Children.Add(new TextBlock
            {
                Text = string.Join(", ", g.Select(x => ModMenu.PortName(x.Port))) + (here ? " · " + T("este port") : ""), FontSize = 11, FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(here ? MovedColor : Colors.White), TextWrapping = TextWrapping.Wrap,
            });
            item.Children.Add(new TextBlock { Text = g.Key, FontSize = 10, Foreground = hint, TextWrapping = TextWrapping.Wrap });
            list.Children.Add(item);
        }
        list.Children.Add(new TextBlock
        {
            Text = _settings.LdrKeysAdapt ? T("Cada troca vale só naquele port: nos outros, o atalho fica na tecla que você escolheu.")
                                          : T("Com \"Adaptar sozinho\" desligado, esses atalhos ficam sem tecla nesses ports."),
            FontSize = 9.5, Foreground = hint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
        });
        var card = Card(list, ClashColor);
        card.Width = 556;
        return card;
    }

    /// <summary>O quadro das teclas do port (e dos mods da página MODS instalados nele): fixas, só para ver.</summary>
    private Control LdrPortCard()
    {
        var list = new StackPanel { Spacing = 4 };
        list.Children.Add(new TextBlock
        {
            Text = T("TECLAS DO PORT (FIXAS)"), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2, Foreground = new SolidColorBrush(PortColor), Margin = new Thickness(0, 0, 0, 2),
        });
        var hint = new SolidColorBrush(Color.Parse("#8CFFFFFF"));
        if (_ldrTakenNow.Count == 0)
            list.Children.Add(new TextBlock { Text = T("Este port não usa nenhuma tecla dos atalhos do LDR Menu."), FontSize = 11, Foreground = hint, TextWrapping = TextWrapping.Wrap });
        foreach (var (key, who) in _ldrTakenNow.DistinctBy(t => (t.Key, t.Who)))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(new TextBlock { Text = T(who), FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#B3FFFFFF")), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var chip = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x26, PortColor.R, PortColor.G, PortColor.B)), BorderBrush = new SolidColorBrush(PortColor),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3), MinWidth = 44,
                Child = new TextBlock { Text = key, FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
            };
            Grid.SetColumn(chip, 1);
            row.Children.Add(chip);
            list.Children.Add(row);
        }
        if (_ldrTakenNow.Count > 0)
            list.Children.Add(new TextBlock
            {
                Text = T("O port olha só a tecla: com Ctrl, Shift ou Alt ela continua sendo dele."), FontSize = 9.5, Foreground = hint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
            });
        return Card(list, PortColor);
    }

    private static Border Card(Control child, Color color) => new()
    {
        Width = 274, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 10), CornerRadius = new CornerRadius(10),
        Background = new SolidColorBrush(Color.Parse("#0DFFFFFF")), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, color.R, color.G, color.B)),
        BorderThickness = new Thickness(1), Child = child,
    };

    private Button TinyButton(string text, string tip, Action click)
    {
        var b = new Button { Content = text, FontSize = 10.5, Padding = new Thickness(6, 3), Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        b.Classes.Add("ghost");
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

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
