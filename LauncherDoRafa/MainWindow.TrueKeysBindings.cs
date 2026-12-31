using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// A tela TECLAS E MOUSE no modo truekeys: as ações principais em português, clique e aperte a tecla nova. Grava no
/// truekeys.ini da pasta do jogo (o truekeys relê em um segundo, até com o jogo aberto) e guarda as trocas no launcher,
/// que as põe de volta a cada JOGAR (o arquivo só aparece no primeiro JOGAR, e o instalador pode recriá-lo). Pedido de
/// 10/12: antes o MUDAR TECLAS só abria o arquivo de 500 linhas no Bloco de Notas.
/// </summary>
public partial class MainWindow
{
    private bool _tkMode;
    private Dictionary<string, string> _tkKeys = new();

    /// <summary>O truekeys está ligado e funciona neste port: as teclas são as dele.</summary>
    private bool TrueKeysKeysHere => _settings.TrueKeys.Length > 0 && TrueKeysHere;

    private string? TrueKeysIniText()
    {
        if (PreviewMode || !HasFolder) return null;
        try { return File.Exists(TrueKeysKeys.FilePath(_settings.GamePath)) ? File.ReadAllText(TrueKeysKeys.FilePath(_settings.GamePath)) : null; }
        catch (IOException) { return null; }
    }

    private void OpenTrueKeysBindings()
    {
        _tkMode = true;
        _capture = null;
        var text = TrueKeysIniText();
        _tkKeys = TrueKeysKeys.Current(text, _settings.TrueKeysKeys);
        _tkInfo = TrueKeysKeys.Current(text, new Dictionary<string, string>(), TrueKeysKeys.Info);
        BindingsIntro.Text = T("Teclas do truekeys, o mouse e teclado padrão do launcher. Escolha a situação, clique numa tecla e aperte a nova: vale na hora, até com o jogo aberto.");
        // o teclado desenhado pede a janela de teclas mais larga
        BindingsCard.Width = double.NaN;
        BindingsCard.MaxWidth = _bindsInSettings ? double.PositiveInfinity : 980; // no CONFIGURAR, a largura das opções
        BindingsCard.Margin = new Thickness(16, 4, 16, 14); // redesign: a página fica abaixo da barra de cima
        BindingsMnkOff.IsVisible = false;
        BindingsPortBtn.IsVisible = false;
        BindingsFileBtn.IsVisible = true;
        BindingsResetBtn.IsVisible = true;
        BindingsResetBtn.Content = Cap(T("PADRÃO DO TRUEKEYS")).Replace("truekeys", "TrueKeys");
        ToolTip.SetTip(BindingsResetBtn, T("Volta as teclas e a sensibilidade para as que vêm com o truekeys"));
        SensitivityRow.IsVisible = true;
        SensitivityHint.Text = T("Quanto a câmera gira por movimento do mouse. Padrão: 1,0.");
        var sens = TrueKeysKeys.CurrentSensitivity(text, _settings.TrueKeysKeys);
        _bindsLoading = true;
        SensitivitySlider.Minimum = 0.2;
        SensitivitySlider.Maximum = 3;
        SensitivitySlider.SmallChange = 0.05;
        SensitivitySlider.LargeChange = 0.25;
        SensitivitySlider.Value = sens;
        _bindsLoading = false;
        SensitivityText.Text = sens.ToString("0.00", CultureInfo.InvariantCulture);
        BindingsNote.Foreground = Yellow;
        BindingsNote.Text = text is null && !PreviewMode ? T("O arquivo do truekeys aparece no primeiro JOGAR: o que mudar aqui já entra nele.") : "";
        // maquete: a pílula "TrueKeys ligado" e a legenda das cores na linha do título; a sensibilidade no rodapé
        var tkOn = PreviewMode || _settings.TrueKeys.Length > 0;
        BindingsPill.IsVisible = true;
        BindingsPill.Background = new SolidColorBrush(Color.Parse(tkOn ? "#243DDC97" : "#14FFFFFF"));
        BindingsPillText.Text = tkOn ? T("TrueKeys ligado") : T("TrueKeys desligado");
        BindingsPillText.Foreground = new SolidColorBrush(Color.Parse(tkOn ? "#7CF0BE" : "#D7D0E3"));
        BindingsIntro.IsVisible = false;
        ToolTip.SetTip(BindingsTitle, BindingsIntro.Text);
        BindingsLegend.Children.Clear();
        foreach (var k in Enum.GetValues<TrueKeysKeys.Kind>())
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(10, 2, 0, 2) };
            item.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(KindColor(k)), VerticalAlignment = VerticalAlignment.Center });
            item.Children.Add(new TextBlock { Text = T(KindName(k)), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#D7D0E3")) });
            BindingsLegend.Children.Add(item);
        }
        BindingsLegend.IsVisible = true;
        if (SensitivityRow.Parent is Panel from) from.Children.Remove(SensitivityRow);
        SensitivityRow.Margin = new Thickness(0);
        SensitivityHint.IsVisible = false;
        ToolTip.SetTip(SensitivityRow, SensitivityHint.Text);
        SensitivitySlider.Width = 120;
        BindingsFootSens.Children.Add(SensitivityRow);
        BuildTrueKeysList();
        BindingsOverlay.IsVisible = true;
    }

    /// <summary>A tela volta ao jeito do Victory (as faixas do slider e os botões que o modo truekeys mudou).</summary>
    private void LeaveTrueKeysMode()
    {
        if (!_tkMode) return;
        _tkMode = false;
        _bindsLoading = true;
        SensitivitySlider.Minimum = 0.02;
        SensitivitySlider.Maximum = 0.5;
        SensitivitySlider.SmallChange = 0.005;
        SensitivitySlider.LargeChange = 0.025;
        _bindsLoading = false;
        SensitivityHint.Text = T("Quanto a câmera gira por movimento do mouse. Padrão: 0,135.");
        BindingsPill.IsVisible = false;
        BindingsLegend.IsVisible = false;
        BindingsIntro.IsVisible = true;
        SensitivityHint.IsVisible = true;
        SensitivitySlider.Width = 170;
        // a sensibilidade volta para o alto da tela, acima da lista do Victory
        if (SensitivityRow.Parent is Panel from) from.Children.Remove(SensitivityRow);
        if (BindingsList.Parent is Panel list && !list.Children.Contains(SensitivityRow))
        {
            SensitivityRow.Margin = new Thickness(0, 0, 0, 6);
            list.Children.Insert(0, SensitivityRow);
        }
        BindingsFileBtn.IsVisible = false;
        ToolTip.SetTip(BindingsResetBtn, T("Volta as teclas e a sensibilidade para as que vêm com o Victory"));
        BindingsCard.Width = double.NaN;
        BindingsCard.MaxWidth = double.PositiveInfinity;
        BindingsCard.Margin = new Thickness(16, 4, 16, 14);
    }

    // ------------------------------------------------------------------ o teclado desenhado (como o mapa do truekeys)

    /// <summary>A aba do desenho: uma das situações do TrueKeysMap (a pé, mirando, carro...).</summary>
    private string _tkTab = "foot";
    private Dictionary<string, string> _tkInfo = new();

    private TrueKeysMap.State TkState => TrueKeysMap.States.FirstOrDefault(s => s.Id == _tkTab) ?? TrueKeysMap.States[0];

    private static Color KindColor(TrueKeysKeys.Kind k) => Color.Parse(k switch
    {
        TrueKeysKeys.Kind.Movement => "#5B9BFF",
        TrueKeysKeys.Kind.Action => "#F5A524",
        TrueKeysKeys.Kind.Combat => "#FF5A6E",
        TrueKeysKeys.Kind.Vehicle => "#3DDC97",
        TrueKeysKeys.Kind.Camera => "#2EC4D6",
        _ => "#A98BFF",
    });

    private static string KindName(TrueKeysKeys.Kind k) => k switch
    {
        TrueKeysKeys.Kind.Movement => "Movimento",
        TrueKeysKeys.Kind.Action => "Ações",
        TrueKeysKeys.Kind.Combat => "Combate",
        TrueKeysKeys.Kind.Vehicle => "Veículo",
        TrueKeysKeys.Kind.Camera => "Câmera e radar",
        _ => "Menus",
    };

    /// <summary>
    /// Teclado de 75% (como o do mapa do truekeys; o numérico fica ao lado do mouse): (tecla do truekeys ou null, legenda,
    /// coluna, largura), em unidades de tecla, por fileira. A legenda é o que está escrito na tecla de um teclado ABNT.
    /// </summary>
    private static readonly (string? Key, string Cap, double X, double W)[][] KeyboardRows =
    [
        [("Esc", "Esc", 0, 1), ("F1", "F1", 2, 1), ("F2", "F2", 3, 1), ("F3", "F3", 4, 1), ("F4", "F4", 5, 1),
         ("F5", "F5", 6.5, 1), ("F6", "F6", 7.5, 1), ("F7", "F7", 8.5, 1), ("F8", "F8", 9.5, 1),
         ("F9", "F9", 11, 1), ("F10", "F10", 12, 1), ("F11", "F11", 13, 1), ("F12", "F12", 14, 1),
         ("Insert", "Ins", 15.25, 1), ("Home", "Home", 16.25, 1), ("PageUp", "PgUp", 17.25, 1)],
        [("Grave", "'", 0, 1), ("1", "1", 1, 1), ("2", "2", 2, 1), ("3", "3", 3, 1), ("4", "4", 4, 1), ("5", "5", 5, 1),
         ("6", "6", 6, 1), ("7", "7", 7, 1), ("8", "8", 8, 1), ("9", "9", 9, 1), ("0", "0", 10, 1), ("Minus", "-", 11, 1),
         ("Equals", "=", 12, 1), ("Backspace", "Backspace", 13, 2), ("Delete", "Del", 15.25, 1), ("End", "End", 16.25, 1), ("PageDown", "PgDn", 17.25, 1)],
        [("Tab", "Tab", 0, 1.5), ("Q", "Q", 1.5, 1), ("W", "W", 2.5, 1), ("E", "E", 3.5, 1), ("R", "R", 4.5, 1), ("T", "T", 5.5, 1),
         ("Y", "Y", 6.5, 1), ("U", "U", 7.5, 1), ("I", "I", 8.5, 1), ("O", "O", 9.5, 1), ("P", "P", 10.5, 1),
         ("LBracket", "´", 11.5, 1), ("RBracket", "[", 12.5, 1), ("Backslash", "]", 13.5, 1.5)],
        [("CapsLock", "Caps", 0, 1.75), ("A", "A", 1.75, 1), ("S", "S", 2.75, 1), ("D", "D", 3.75, 1), ("F", "F", 4.75, 1),
         ("G", "G", 5.75, 1), ("H", "H", 6.75, 1), ("J", "J", 7.75, 1), ("K", "K", 8.75, 1), ("L", "L", 9.75, 1),
         ("Semicolon", "Ç", 10.75, 1), ("Quote", "~", 11.75, 1), ("Enter", "Enter", 12.75, 2.25)],
        [("LShift", "Shift", 0, 2.25), ("Z", "Z", 2.25, 1), ("X", "X", 3.25, 1), ("C", "C", 4.25, 1), ("V", "V", 5.25, 1),
         ("B", "B", 6.25, 1), ("N", "N", 7.25, 1), ("M", "M", 8.25, 1), ("Comma", ",", 9.25, 1), ("Period", ".", 10.25, 1),
         ("Slash", ";", 11.25, 1), ("RShift", "Shift", 12.25, 2.75), ("Up", "↑", 16.25, 1)],
        [("LCtrl", "Ctrl", 0, 1.25), (null, "Win", 1.25, 1.25), ("LAlt", "Alt", 2.5, 1.25), ("Space", "Espaço", 3.75, 6.25),
         ("RAlt", "Alt Gr", 10, 1.25), (null, "Menu", 11.25, 1.25), ("RCtrl", "Ctrl", 12.5, 1.25 + 1.25),
         ("Left", "←", 15.25, 1), ("Down", "↓", 16.25, 1), ("Right", "→", 17.25, 1)],
    ];

    private static readonly (string Key, string Cap, double X, double Y)[] NumPad =
    [
        ("Num7", "7", 0, 0), ("Num8", "8", 1, 0), ("Num9", "9", 2, 0), ("Num4", "4", 0, 1), ("Num5", "5", 1, 1), ("Num6", "6", 2, 1),
        ("Num1", "1", 0, 2), ("Num2", "2", 1, 2), ("Num3", "3", 2, 2), ("Num0", "0", 0, 3), ("NumDecimal", ",", 2, 3),
    ];

    private const double KeyUnit = 48, KeyGap = 4;

    /// <summary>Uma linha do mapa nesta aba: o que ela faz, a tecla que vale agora, e a ação do launcher que a move (se tem).</summary>
    private sealed record TkOn(TrueKeysMap.Entry Entry, string Key, TrueKeysAction? Action);

    /// <summary>A tecla que vale agora: a da ação ligada (trocada aqui ou no arquivo), senão a do mapa. A rodinha conta como uma.</summary>
    private string TkKeyOf(TrueKeysMap.Entry e)
    {
        var key = e.Link is null ? e.Key
            : _tkKeys.TryGetValue(e.Link, out var k) ? k
            : _tkInfo.TryGetValue(e.Link, out var i) ? i : e.Key;
        return key.StartsWith("Wheel", StringComparison.OrdinalIgnoreCase) && e.Key == "Wheel" ? "Wheel" : key;
    }

    private List<TkOn> TkEntries() =>
        TkState.Entries.Select(e => new TkOn(e, TkKeyOf(e), e.Link is null ? null : TrueKeysKeys.Actions.FirstOrDefault(a => a.Id == e.Link))).ToList();

    private List<TkOn> OnKey(string key) => TkEntries().Where(o => o.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>O pedaço que cabe na tecla: até a primeira barra ou parêntese ("Recarregar / agarrar..." → "Recarregar").</summary>
    private static string KeyText(string label)
    {
        var cut = label.IndexOfAny(['/', '(']);
        return (cut > 0 ? label[..cut] : label).Trim();
    }

    /// <summary>As teclas dos mods ligados no port (no teclado desenhado), refeitas a cada BuildTrueKeysList.</summary>
    private Dictionary<string, List<string>> _modKeysOnBoard = [];

    private void BuildTrueKeysList()
    {
        BindingsList.Children.Clear();
        _modKeysOnBoard = ModHotkeysOnKeyboard();
        // a sensibilidade vai para o fim: o teclado desenhado fica logo embaixo das abas

        // as situações (como as abas do mapa do truekeys) e a legenda das cores
        BindingsList.Children.Add(TkTabs());
        // a nota da situação vira a dica das abas (maquete: as abas e o teclado, sem texto no meio)
        if (BindingsList.Children.LastOrDefault() is Control tabs) ToolTip.SetTip(tabs, T(TkState.Note));
        // a câmera do veículo: nas abas de veículo fica logo em cima, à vista (nas outras, no fim, com a sensibilidade)
        var vehicleTab = _tkTab is "car" or "bicycle" or "boat" or "air";
        if (vehicleTab && AutoCenterRow() is { } centerTop) BindingsList.Children.Add(centerTop);
        if (_tkTab is "car" or "bicycle" or "air") BindingsList.Children.Add(NoNumpadRow());

        // o teclado, o mouse e o numérico, lado a lado; encolhem juntos se a janela for estreita
        var board = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        board.Children.Add(BuildKeyboard());
        board.Children.Add(BuildMouse());
        BindingsList.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#14000000")), BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12),
            Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = board },
        });

        // tudo o que vale nesta situação, em texto e por cor (como os quadros do mapa do truekeys)
        var cards = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var group in TkEntries().GroupBy(o => o.Entry.Kind).OrderBy(g => g.Key))
        {
            var color = KindColor(group.Key);
            var list = new StackPanel { Spacing = 4 };
            list.Children.Add(new TextBlock
            {
                Text = T(KindName(group.Key)).ToUpper(Tr.Culture), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2,
                Foreground = new SolidColorBrush(color), Margin = new Thickness(0, 0, 0, 2),
            });
            foreach (var o in group) list.Children.Add(ListRow(o));
            cards.Children.Add(new Border
            {
                Width = 274, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 10), CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.Parse("#0DFFFFFF")), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, color.R, color.G, color.B)),
                BorderThickness = new Thickness(1), Child = list,
            });
        }
        if (ModKeysCard() is { } modsCard) cards.Children.Add(modsCard); // as teclas dos mods da página MODS ligados neste port
        BindingsList.Children.Add(cards);
        if (!vehicleTab && AutoCenterRow() is { } center) BindingsList.Children.Add(center);
    }

    /// <summary>Teclado sem o bloco numérico: um clique põe inclinar, bico e girar em I K J L (e os alvos em U O), e outro devolve.</summary>
    private Control NoNumpadRow()
    {
        var on = TrueKeysKeys.NoNumpad.All(k => _tkKeys[k.Key].Equals(k.Value, StringComparison.OrdinalIgnoreCase));
        var button = new Button
        {
            Content = on ? T("VOLTAR PARA O NUMÉRICO") : T("USAR I J K L"), FontSize = 11, Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(13, 6), CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Center,
        };
        button.Classes.Add("ghost");
        button.Click += (_, _) =>
        {
            _capture = null;
            foreach (var (id, key) in TrueKeysKeys.NoNumpad)
                _tkKeys[id] = _settings.TrueKeysKeys[id] = on ? TrueKeysKeys.Actions.First(a => a.Id == id).Default : key;
            // as letras que a pessoa já usa em outra coisa dentro do veículo
            var clash = on ? [] : TrueKeysKeys.Actions.Where(a => !TrueKeysKeys.NoNumpad.ContainsKey(a.Id) && TrueKeysKeys.NoNumpad.Any(k =>
                _tkKeys[a.Id].Equals(k.Value, StringComparison.OrdinalIgnoreCase) && TrueKeysKeys.SameMoment(a, TrueKeysKeys.Actions.First(x => x.Id == k.Key)))).ToList();
            SaveTrueKeys(clash.Count > 0 ? F("Salvo. Atenção: {0} também está em {1}.", string.Join(", ", clash.Select(a => TrueKeysKeys.Display(_tkKeys[a.Id])).Distinct()), string.Join(", ", clash.Select(a => T(a.Label)))) : null);
            BuildTrueKeysList();
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = T("Teclado sem o bloco numérico?"), FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = T("Põe inclinar a moto e pilotar em I K J L, no lugar de 8 5 4 6, e os alvos da aeronave em U e O."), FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextWrapping = TextWrapping.Wrap },
            },
        });
        Grid.SetColumn(button, 1);
        row.Children.Add(button);
        row.Margin = new Thickness(0, 2, 0, 8); // solta como a da câmera, logo acima
        return row;
    }

    /// <summary>
    /// A câmera do veículo no truekeys ([mouse] vehicle_auto_center): três botões no lugar de abrir o truekeys.ini no Bloco
    /// de Notas e procurar a linha. null = o truekeys.ini instalado é de uma versão sem a opção.
    /// </summary>
    private Control? AutoCenterRow()
    {
        string? text = null;
        try { if (!PreviewMode && HasFolder && File.Exists(TrueKeysKeys.FilePath(_settings.GamePath))) text = File.ReadAllText(TrueKeysKeys.FilePath(_settings.GamePath)); }
        catch { /* sem o arquivo: vale o salvo */ }
        if (text is not null && !TrueKeysKeys.HasAutoCenter(text)) return null;
        var now = TrueKeysKeys.CurrentAutoCenter(text, _settings.TrueKeysKeys);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (mode, label, tip) in new[]
        {
            ("off", T("DESLIGADA"), T("A câmera fica onde o mouse deixou (o padrão do truekeys)")),
            ("auto", T("AUTOMÁTICA"), T("Recomendado: a câmera fica livre enquanto você mexe o mouse e volta para trás do veículo 1,5 s depois de parar")),
            ("on", T("SEMPRE"), T("A câmera volta sempre para trás do veículo, como no jogo original")),
        })
        {
            var on = mode == now;
            var b = new Button
            {
                Content = label, FontSize = 10.5, FontWeight = FontWeight.Bold, Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(on ? 2 : 1), Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.Parse(on ? "#2EFF2A6D" : "#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(on ? "#FF7AA2" : "#26FFFFFF")),
            };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) =>
            {
                if (mode == TrueKeysKeys.CurrentAutoCenter(null, _settings.TrueKeysKeys) && _settings.TrueKeysKeys.ContainsKey(TrueKeysKeys.AutoCenter)) return;
                _settings.TrueKeysKeys[TrueKeysKeys.AutoCenter] = mode;
                SaveTrueKeys(null);
                BuildTrueKeysList();
            };
            buttons.Children.Add(b);
        }
        var texts = new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
            Children =
            {
                new TextBlock { Text = T("Câmera volta para trás do veículo"), FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                new TextBlock { Text = T("Dirigindo com o mouse: a câmera se centraliza sozinha? AUTOMÁTICA é o recomendado: livre enquanto você mexe o mouse, volta 1,5 s depois."),
                                FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#8CFFFFFF")), TextWrapping = TextWrapping.Wrap },
            },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 2, 0, 6), Children = { texts, buttons } };
        Grid.SetColumn(buttons, 1);
        return row;
    }

    /// <summary>
    /// As abas: as situações do mapa do truekeys (com o truekeys ligado neste port) e, onde o mod menu funciona, MOD MENU,
    /// que mostra no mesmo teclado desenhado os atalhos do LDR Menu e as teclas fixas do port (MainWindow.LdrKeys.cs).
    /// </summary>
    private WrapPanel TkTabs()
    {
        var tabs = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        Button Tab(string text, bool on, Action click)
        {
            var b = new Button { Content = text, FontSize = 11, Padding = new Thickness(13, 5), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 6, 6) };
            b.Classes.Add("ghost");
            if (on) { b.Background = new SolidColorBrush(Color.Parse("#55FF2A6D")); b.BorderBrush = Pink; }
            b.Click += (_, _) => click();
            tabs.Children.Add(b);
            return b;
        }
        if (TrueKeysKeysHere)
            foreach (var st in TrueKeysMap.States)
            {
                var id = st.Id;
                Tab(T(st.Name), !_ldrMode && _tkTab == id, () =>
                {
                    _tkTab = id;
                    _capture = null;
                    BindingsNote.Text = "";
                    if (_ldrMode) OpenBindings(); else BuildTrueKeysList();
                });
            }
        if (ModMenu.Supported(PortKey))
        {
            var mod = Tab(T("MOD MENU"), _ldrMode, () => { if (!_ldrMode) OpenLdrKeys(); });
            ToolTip.SetTip(mod, T("Escolher as teclas do LDR Menu (o mod menu) e ver as teclas fixas do port"));
        }
        return tabs;
    }

    private Control BuildKeyboard()
    {
        var canvas = new Canvas();
        double y = 0;
        foreach (var row in KeyboardRows)
        {
            var h = row[0].Cap == "Esc" ? 34 : KeyUnit - KeyGap;
            foreach (var (key, cap, x, w) in row)
            {
                var cell = KeyCell(key, cap, w * KeyUnit - KeyGap, h);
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

    /// <summary>Uma tecla desenhada: a legenda no alto, com a cor do que ela faz, e o que ela faz embaixo.</summary>
    private Control KeyCell(string? key, string cap, double width, double height)
    {
        var on = key is null ? [] : OnKey(key);
        var waiting = _capture is { } c && on.Any(o => o.Action?.Id == c.Action);
        var main = on.FirstOrDefault();
        var mods = key is null ? null : _modKeysOnBoard.GetValueOrDefault(key);
        var color = main is null ? (mods is null ? Color.Parse("#40FFFFFF") : Color.Parse("#FF7AA2")) : KindColor(main.Entry.Kind);
        var changed = on.Any(o => o.Action is { } a && !_tkKeys[a.Id].Equals(a.Default, StringComparison.OrdinalIgnoreCase));
        var panel = new StackPanel { Spacing = 1 };
        panel.Children.Add(new TextBlock
        {
            Text = T(cap), FontSize = 9, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(main is null && mods is null ? Color.Parse("#59FFFFFF") : color),
        });
        if (on.Count > 0 || mods is not null)
        {
            var words = waiting ? T("aperte…") : on.Count > 0 ? string.Join(" / ", on.Select(o => KeyText(T(o.Entry.Label))).Distinct().Take(2))
                : string.Join(" / ", mods!.Select(m => m[..m.IndexOf(':')]).Distinct().Take(2)); // a tecla de um mod: o nome dele
            // quebra só entre as palavras (no meio da palavra fica ilegível): a caixa do texto tem a largura da palavra mais
            // longa, e o conjunto encolhe para caber na tecla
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
            BorderThickness = new Thickness(main is null && mods is null ? 1 : 1.5),
            Background = new SolidColorBrush(waiting ? Color.Parse("#66FF2A6D") : main is null && mods is null ? Color.Parse("#0AFFFFFF") : Color.FromArgb(0x26, color.R, color.G, color.B)),
            BorderBrush = new SolidColorBrush(waiting ? Color.Parse("#FF2A6D") : changed || (main is not null && mods is not null) ? Color.Parse("#FFD166")
                : main is null && mods is null ? Color.Parse("#1FFFFFFF") : color),
            IsEnabled = key is not null, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        b.Classes.Add("tkkey");
        var tips = on.Select(o => T(o.Entry.Label) + (o.Action is null ? " · " + T("fixa (troca no ARQUIVO COMPLETO)") : ""))
            .Concat((mods ?? []).Select(m => T("Mod") + " " + m)).ToList();
        if (on.Count > 0 && mods is not null) tips.Add("⚠ " + T("O truekeys e um mod usam esta tecla: os dois respondem juntos."));
        if (tips.Count > 0) ToolTip.SetTip(b, string.Join("\n", tips));
        if (key is not null) b.Click += (_, _) => KeyClicked(b, key, on);
        return b;
    }

    /// <summary>O mouse desenhado (botões e rodinha na cor do que fazem) e, embaixo, o teclado numérico.</summary>
    private Control BuildMouse()
    {
        var panel = new StackPanel { Width = 150, Spacing = 12 };
        var body = new Canvas { Width = 104, Height = 150, HorizontalAlignment = HorizontalAlignment.Center };
        body.Children.Add(new Border
        {
            Width = 104, Height = 150, CornerRadius = new CornerRadius(52, 52, 46, 46),
            Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")), BorderThickness = new Thickness(1.5),
        });
        void Part(string key, double x, double yy, double w, double h, CornerRadius r, string cap)
        {
            var on = OnKey(key);
            var main = on.FirstOrDefault();
            // os botões laterais (4 e 5) sempre à vista, mesmo livres: antes ficavam finos e quase transparentes
            var color = main is null ? Color.Parse(key is "Mouse4" or "Mouse5" ? "#A98BFF" : "#33FFFFFF") : KindColor(main.Entry.Kind);
            var waiting = _capture is { } c && on.Any(o => o.Action?.Id == c.Action);
            var b = new Button
            {
                Width = w, Height = h, CornerRadius = r, Padding = new Thickness(0), BorderThickness = new Thickness(1.5),
                Content = new TextBlock { Text = cap, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(color) },
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(waiting ? Color.Parse("#66FF2A6D") : Color.FromArgb(0x26, color.R, color.G, color.B)),
                BorderBrush = new SolidColorBrush(waiting ? Color.Parse("#FF2A6D") : color),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            };
            b.Classes.Add("tkkey");
            if (on.Count > 0) ToolTip.SetTip(b, string.Join("\n", on.Select(o => T(o.Entry.Label))));
            b.Click += (_, _) => KeyClicked(b, key, on);
            Canvas.SetLeft(b, x);
            Canvas.SetTop(b, yy);
            body.Children.Add(b);
        }
        Part("Mouse1", 4, 4, 46, 58, new CornerRadius(48, 4, 4, 4), "E");
        Part("Mouse2", 54, 4, 46, 58, new CornerRadius(4, 48, 4, 4), "D");
        Part("Wheel", 44, 14, 16, 36, new CornerRadius(8), "");
        Part("Mouse3", 44, 52, 16, 8, new CornerRadius(3), "");
        Part("Mouse4", -14, 70, 16, 26, new CornerRadius(5), "4");
        Part("Mouse5", -14, 100, 16, 26, new CornerRadius(5), "5");
        panel.Children.Add(body);

        panel.Children.Add(new TextBlock
        {
            Text = T("TECLADO NUMÉRICO"), FontSize = 9, FontWeight = FontWeight.Bold, LetterSpacing = 1.5, HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF")), Margin = new Thickness(0, 0, 0, -6),
        });
        var pad = new Canvas { Width = 3 * 40 - 4, Height = 4 * 40 - 4, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (key, cap, x, yy) in NumPad)
        {
            var cell = KeyCell(key, cap, (key == "Num0" ? 2 : 1) * 40 - 4, 36);
            Canvas.SetLeft(cell, x * 40);
            Canvas.SetTop(cell, yy * 40);
            pad.Children.Add(cell);
        }
        panel.Children.Add(pad);
        return panel;
    }

    /// <summary>Clicou numa tecla do desenho: uma ação que troca espera a tecla nova; mais de uma, pergunta qual.</summary>
    private void KeyClicked(Control from, string key, List<TkOn> on)
    {
        var editable = on.Where(o => o.Action is not null).Select(o => o.Action!).DistinctBy(a => a.Id).ToList();
        if (editable.Count == 0)
        {
            BindingsNote.Foreground = Yellow;
            BindingsNote.Text = on.Count == 0
                ? key is "Wheel" or "Move" ? T("Nada aqui nesta situação.") : F("{0} está livre nesta situação. Para pôr uma ação nela, clique na ação e aperte {0}.", TrueKeysKeys.Display(key))
                : T("Essa tecla é fixa nesta tela. Para trocar, use o ARQUIVO COMPLETO.");
            return;
        }
        if (editable.Count == 1) { StartTrueKeysCapture(editable[0].Id); return; }
        var menu = new MenuFlyout();
        foreach (var a in editable)
        {
            var item = new MenuItem { Header = F("Trocar a tecla de: {0}", T(a.Label)) };
            item.Click += (_, _) => StartTrueKeysCapture(a.Id);
            menu.Items.Add(item);
        }
        menu.ShowAt(from);
    }

    private void StartTrueKeysCapture(string id)
    {
        _capture = (id, 0);
        BindingsNote.Foreground = Yellow;
        BindingsNote.Text = F("{0}: aperte a tecla nova (ou clique com o mouse).", T(TrueKeysKeys.Actions.First(a => a.Id == id).Label));
        BuildTrueKeysList();
    }

    private static string MouseName(string key) => key switch
    {
        "Mouse1" => "Clique esquerdo", "Mouse2" => "Clique direito", "Mouse3" => "Clique do meio", "Mouse4" => "Mouse lateral 1",
        "Mouse5" => "Mouse lateral 2", "Wheel" => "Rodinha", "Move" => "Mexer o mouse", _ => "",
    };

    /// <summary>Uma linha dos quadros: o que faz e a tecla (as que trocam, clique para trocar; as fixas, só para ver).</summary>
    private Control ListRow(TkOn o)
    {
        var waiting = _capture is { } c && o.Action?.Id == c.Action;
        var name = MouseName(o.Key) is { Length: > 0 } m ? T(m) : TrueKeysKeys.Display(o.Key);
        var chip = new Button
        {
            Content = waiting ? T("aperte uma tecla…") : name, MinWidth = 44, FontSize = 10.5, Padding = new Thickness(8, 3),
            HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = o.Action is not null, VerticalAlignment = VerticalAlignment.Top,
        };
        chip.Classes.Add("ghost");
        if (waiting) { chip.Background = new SolidColorBrush(Color.Parse("#55FF2A6D")); chip.BorderBrush = Pink; }
        else if (o.Action is { } a && !_tkKeys[a.Id].Equals(a.Default, StringComparison.OrdinalIgnoreCase)) chip.BorderBrush = new SolidColorBrush(Color.Parse("#99FFD166"));
        ToolTip.SetTip(chip, o.Action is { } act ? F("Padrão: {0} · clique para trocar", TrueKeysKeys.Display(act.Default)) : T("fixa (troca no ARQUIVO COMPLETO)"));
        if (o.Action is { } x) chip.Click += (_, _) => StartTrueKeysCapture(x.Id);
        var label = new TextBlock
        {
            Text = T(o.Entry.Label), FontSize = 11, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
            Foreground = new SolidColorBrush(Color.Parse(o.Action is null ? "#B3FFFFFF" : "#FFFFFFFF")),
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(label);
        Grid.SetColumn(chip, 1);
        row.Children.Add(chip);
        return row;
    }

    private void SetTrueKeysCaptured(string key)
    {
        var id = _capture!.Value.Action;
        _capture = null;
        var action = TrueKeysKeys.Actions.First(a => a.Id == id);
        _tkKeys[id] = key;
        _settings.TrueKeysKeys[id] = key;
        var others = TrueKeysKeys.Actions.Where(a => a.Id != id && TrueKeysKeys.SameMoment(a, action)
            && _tkKeys[a.Id].Equals(key, StringComparison.OrdinalIgnoreCase)).Select(a => T(a.Label)).ToList();
        SaveTrueKeys(others.Count > 0 ? F("Salvo. Atenção: {0} também está em {1}.", TrueKeysKeys.Display(key), string.Join(", ", others)) : null);
        BuildTrueKeysList();
    }

    private void SaveTrueKeys(string? warning)
    {
        try
        {
            // trocou uma tecla com o truekeys desligado: quer o mouse e teclado do launcher, liga de novo (13/12: as
            // teclas vêm por padrão, sem precisar ativar nada); ele baixa no próximo JOGAR
            var turnedOn = false;
            if (_settings.TrueKeys.Length == 0 && !PreviewMode) { _settings.TrueKeys = TrueKeys.Auto; turnedOn = true; }
            _settings.Save();
            var inGame = !PreviewMode && HasFolder && File.Exists(TrueKeysKeys.FilePath(_settings.GamePath));
            if (inGame) TrueKeysKeys.ApplyToGame(_settings.GamePath, _settings.TrueKeysKeys);
            BindingsNote.Foreground = warning is null ? Green : Yellow;
            BindingsNote.Text = warning ?? (turnedOn ? T("✓ Salvo, e o truekeys foi ligado de novo. Vale no próximo JOGAR.")
                                 : inGame ? T("✓ Salvo. Já vale, até com o jogo aberto.") : T("✓ Salvo. Vale no próximo JOGAR."));
            if (turnedOn) { BindingsPill.Background = new SolidColorBrush(Color.Parse("#243DDC97")); BindingsPillText.Text = T("TrueKeys ligado"); BindingsPillText.Foreground = new SolidColorBrush(Color.Parse("#7CF0BE")); }
        }
        catch (Exception ex)
        {
            BindingsNote.Foreground = Red;
            BindingsNote.Text = F("Não deu para salvar: {0}", ex.Message);
        }
    }

    private void OnTrueKeysSensitivityChanged(double value)
    {
        SensitivityText.Text = value.ToString("0.00", CultureInfo.InvariantCulture);
        if (_bindsLoading || !BindingsOverlay.IsVisible) return;
        _settings.TrueKeysKeys[TrueKeysKeys.Sensitivity] = value.ToString("0.00", CultureInfo.InvariantCulture);
        SaveTrueKeys(null);
    }

    private void ResetTrueKeys()
    {
        try
        {
            // o arquivo volta ao padrão nas linhas que o launcher mexe; o resto (o que a pessoa editou à mão) fica
            var defaults = TrueKeysKeys.Actions.ToDictionary(a => a.Id, a => a.Default);
            defaults[TrueKeysKeys.Sensitivity] = TrueKeysKeys.DefaultSensitivity.ToString(CultureInfo.InvariantCulture);
            defaults[TrueKeysKeys.AutoCenter] = TrueKeysKeys.DefaultAutoCenter;
            if (!PreviewMode && HasFolder) TrueKeysKeys.ApplyToGame(_settings.GamePath, defaults);
            _settings.TrueKeysKeys.Clear();
            _settings.Save();
            OpenTrueKeysBindings();
            BindingsNote.Foreground = Green;
            BindingsNote.Text = T("Teclas de volta ao padrão do truekeys.");
        }
        catch (Exception ex)
        {
            BindingsNote.Foreground = Red;
            BindingsNote.Text = F("Não deu para restaurar: {0}", ex.Message);
        }
    }
}
