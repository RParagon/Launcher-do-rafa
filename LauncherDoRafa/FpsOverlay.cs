using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// O mostrador por cima do jogo, igual em todos os ports: o FPS (o que o port mostra no título da janela), a memória de
/// vídeo e o uso da placa (o que o launcher mede, GameUsage). Uma janelinha à parte no canto de cima à direita do jogo,
/// como o "LRafa": não mexe no port, não pega o foco e o clique passa. Some quando o jogo sai da frente. Ligado em
/// CONFIGURAR. Ideia do LarpX e do Ember.
/// </summary>
public static class FpsOverlay
{
    private static Window? _window;
    private static TextBlock? _text;

    /// <summary>"61 FPS · 6,1 GB · placa 92%" (o que tiver).</summary>
    public static string Text(double? fps, double? vramGb, double? gpuBusy)
    {
        var parts = new List<string>();
        if (fps is { } f) parts.Add(Tr.F("{0} FPS", Math.Round(f)));
        if (vramGb is { } v) parts.Add(Tr.F("{0} GB de vídeo", v.ToString("0.0", Tr.Culture)));
        if (gpuBusy is { } g) parts.Add(Tr.F("placa {0}%", Math.Round(g)));
        return string.Join("  ·  ", parts);
    }

    /// <summary>Mostra ou atualiza no canto do jogo; texto vazio ou sem o jogo na frente: esconde.</summary>
    public static void Update(string text, PixelRect? game)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (text.Length == 0 || game is not { } r) { Hide(); return; }
        if (_window is null)
        {
            _text = new TextBlock { FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White };
            _window = new Window
            {
                SystemDecorations = SystemDecorations.None, Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
                Topmost = true, ShowActivated = false, ShowInTaskbar = false, CanResize = false, SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.Manual, Title = "LRafa FPS",
                Content = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#B30B0810")), BorderBrush = new SolidColorBrush(Color.Parse("#66FF6A95")), BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4), Child = _text,
                },
            };
            _window.Opened += (_, _) => GameSplash.MakeClickThrough(_window);
        }
        _text!.Text = text;
        var width = (int)Math.Max(_window.Bounds.Width * (_window.RenderScaling > 0 ? _window.RenderScaling : 1), 180);
        _window.Position = new PixelPoint(r.X + r.Width - width - 16, r.Y + 16);
        if (!_window.IsVisible) _window.Show();
    }

    public static void Hide()
    {
        try { _window?.Hide(); } catch { /* já fechou */ }
    }
}
