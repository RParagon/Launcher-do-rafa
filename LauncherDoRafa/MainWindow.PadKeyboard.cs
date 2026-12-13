using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// O teclado na tela, para o controle: o A numa caixa de texto (a busca da biblioteca, a do CONFIGURAR, o "Procurar"
/// dos servidores, o apelido do ranking, a pergunta da AJUDA...) abre este teclado, que o direcional percorre como o
/// resto do launcher. Cada tecla escreve direto na caixa (a busca já filtra enquanto digita).
///   A  a tecla escolhida · X  apaga · Y  espaço · ☰ Start  pronto · B  fecha
/// </summary>
public partial class MainWindow
{
    private Border? _padKeyboard;
    private TextBox? _padKeyboardTarget;
    private TextBlock? _padKeyboardText;
    private bool _padKeyboardUpper;
    private readonly List<Button> _padKeyboardLetters = [];

    private static readonly string[] PadKeyboardRows = ["1234567890", "qwertyuiop", "asdfghjklç", "zxcvbnm,.-@"];

    /// <summary>A camada do teclado (o PadLayer acha pelo nome terminado em "Overlay").</summary>
    private Border PadKeyboard()
    {
        if (_padKeyboard is not null) return _padKeyboard;
        _padKeyboardText = new TextBlock { FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var keys = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var row in PadKeyboardRows)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var ch in row)
            {
                var b = PadKey(ch.ToString(), 38);
                var c = ch;
                b.Click += (_, _) => PadType((_padKeyboardUpper ? char.ToUpper(c, Tr.Culture) : c).ToString());
                if (char.IsLetter(ch)) _padKeyboardLetters.Add(b);
                line.Children.Add(b);
            }
            keys.Children.Add(line);
        }
        var shift = PadKey("⇧ " + T("Maiúscula"), 118);
        shift.Click += (_, _) =>
        {
            _padKeyboardUpper = !_padKeyboardUpper;
            shift.Classes.Set("selected", _padKeyboardUpper);
            foreach (var b in _padKeyboardLetters)
                b.Content = b.Content is string s ? (_padKeyboardUpper ? s.ToUpper(Tr.Culture) : s.ToLower(Tr.Culture)) : b.Content;
        };
        var space = PadKey(T("Espaço"), 170);
        space.Click += (_, _) => PadType(" ");
        var back = PadKey("⌫ " + T("Apagar"), 100);
        back.Click += (_, _) => PadBackspace();
        var done = PadKey(T("PRONTO"), 96);
        done.Classes.Add("cta");
        done.Click += (_, _) => ClosePadKeyboard();
        keys.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Children = { shift, space, back, done } });

        var panel = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F2120E1A")), BorderBrush = new SolidColorBrush(Color.Parse("#30FFFFFF")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 14), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 34),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#0B0912")), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8), MinWidth = 420,
                        BorderBrush = new SolidColorBrush(Color.Parse("#FF6A95")), BorderThickness = new Thickness(1), Child = _padKeyboardText,
                    },
                    keys,
                    new TextBlock
                    {
                        Text = T("A  tecla · X  apagar · Y  espaço · ☰  pronto · B  fechar"), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")),
                        HorizontalAlignment = HorizontalAlignment.Center,
                    },
                },
            },
        };
        _padKeyboard = new Border
        {
            Name = "PadKeyboardOverlay", IsVisible = false, ZIndex = 50, Background = new SolidColorBrush(Color.Parse("#990B0912")), Child = panel,
        };
        // um clique fora do teclado fecha (com o mouse)
        _padKeyboard.PointerPressed += (_, e) => { if (e.Source == _padKeyboard) ClosePadKeyboard(); };
        DesignRoot.Children.Add(_padKeyboard);
        return _padKeyboard;
    }

    private static Button PadKey(string text, double width) => new()
    {
        Content = text, Width = width, Height = 34, Padding = new Thickness(0), FontSize = 13, FontWeight = FontWeight.SemiBold,
        HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Classes = { "mk2" },
    };

    private bool PadKeyboardOpen => _padKeyboard is { IsVisible: true };

    /// <summary>O A numa caixa de texto: abre o teclado para ela.</summary>
    private void OpenPadKeyboard(TextBox target)
    {
        _padKeyboardTarget = target;
        var kb = PadKeyboard();
        _padKeyboardText!.Text = target.Text ?? "";
        kb.IsVisible = true;
        Dispatcher.UIThread.Post(() => PadMove(kb, PadButton.Down), DispatcherPriority.Background);
    }

    private void ClosePadKeyboard()
    {
        if (_padKeyboard is null) return;
        _padKeyboard.IsVisible = false;
        if (_padKeyboardTarget is { IsEffectivelyVisible: true } t) t.Focus(NavigationMethod.Directional);
    }

    private void PadType(string s)
    {
        if (_padKeyboardTarget is not { } t) return;
        var text = t.Text ?? "";
        if (t.MaxLength > 0 && text.Length + s.Length > t.MaxLength) return;
        t.Text = text + s;
        t.CaretIndex = t.Text.Length;
        _padKeyboardText!.Text = t.Text;
    }

    private void PadBackspace()
    {
        if (_padKeyboardTarget is not { Text: { Length: > 0 } text } t) return;
        t.Text = text[..^1];
        t.CaretIndex = t.Text.Length;
        _padKeyboardText!.Text = t.Text;
    }

    /// <summary>Os atalhos do controle com o teclado aberto. true = já tratou o botão.</summary>
    private bool PadKeyboardButton(PadButton b)
    {
        if (!PadKeyboardOpen) return false;
        switch (b)
        {
            case PadButton.X: PadBackspace(); return true;
            case PadButton.Y: PadType(" "); return true;
            case PadButton.Start: ClosePadKeyboard(); return true;
            case PadButton.B: ClosePadKeyboard(); return true;
            default: return false;
        }
    }

    /// <summary>Para a prévia: o teclado aberto na busca da biblioteca, com um pouco escrito.</summary>
    internal void DemoPadKeyboard()
    {
        OpenPadKeyboard(LibrarySearch);
        PadType("vod");
    }
}
