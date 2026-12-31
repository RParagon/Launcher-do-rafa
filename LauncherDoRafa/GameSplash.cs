using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// "LRafa" por alguns segundos no canto do jogo, quando a janela dele aparece (qualquer port).
/// É uma janelinha à parte, por cima do jogo: não mexe no port, não pega o foco e o clique passa por ela.
/// Aparece com o jogo em janela ou em tela cheia sem borda; em tela cheia exclusiva o Windows pode não mostrar.
/// Cores do próprio jogo (o roxo e o rosa dos menus dele).
/// </summary>
public static class GameSplash
{
    /// <summary>Os programas que abrem a janela do jogo: Victory, jaxe (o VIctory AMD), sixmoon, Donnie, Darner, XEN, MiniVI, larp (o jogo roda dentro do larp.exe), ou o próprio jogo.</summary>
    public static readonly string[] GameProcesses = ["victory", "jaxe", "sixmoon", "sixmoon-amd", "sixmoon-intel", "donnie", "darner", "RAZDA4A_XEN", "game_scarlett_master", "leonida", "leonida_sm", "ScarlettPort-Runtime", "scarlett", "MiniVI", "MiniXS", "larp", "vodka", "whiskey", "vodka-continued", "vodka-native", "tequila", "kovak", "yotikz", "palmline", "kelvaroq-engine", "clancy", "larp-coop", "donnie-alpha", "victory-amd", "revive-runtime"];

    /// <summary>Janela menor que isso é outra coisa (console, pergunta, barra de progresso), não o jogo.</summary>
    private const int MinWidth = 960, MinHeight = 540;

    private static readonly Color Pink = Color.FromRgb(255, 106, 149);       // o rosa dos títulos do launcher

    /// <summary>
    /// Espera a janela do jogo aparecer (até <paramref name="timeout"/>). null = não apareceu: o jogo fechou,
    /// nem chegou a abrir, ou passou do tempo (a primeira pré-tradução de shaders pode demorar).
    /// </summary>
    public static async Task<PixelRect?> WaitForGameWindowAsync(TimeSpan timeout, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var clock = Stopwatch.StartNew();
        var seenProcess = false;
        PixelRect? last = null;
        while (clock.Elapsed < timeout)
        {
            await Task.Delay(1000, ct);
            var pids = GameProcesses.SelectMany(SafeProcesses).Select(p => (uint)p.Id).ToHashSet();
            if (pids.Count == 0)
            {
                // nunca abriu (20 s) ou abriu e já fechou: desiste
                if (seenProcess || clock.Elapsed > TimeSpan.FromSeconds(20)) return null;
                continue;
            }
            seenProcess = true;
            var rect = FindWindow(pids);
            // a mesma janela grande em duas olhadas seguidas: é o jogo, não algo que piscou
            if (rect is { } r && last is { } l && r == l) return r;
            last = rect;
        }
        return null;
    }

    /// <summary>Mostra o cartão do launcher no canto de cima do jogo por alguns segundos, aparecendo e sumindo devagar.</summary>
    public static async Task ShowAsync(string title, string subtitle, Avalonia.Media.Imaging.Bitmap? art, PixelRect game)
    {
        var (content, bar) = Build(title, subtitle, art);
        var window = new Window
        {
            SystemDecorations = SystemDecorations.None,
            Background = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Topmost = true,
            ShowActivated = false,
            ShowInTaskbar = false,
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Position = new PixelPoint(game.X + 32, game.Y + 32),
            Opacity = 0,
            Title = "LRafa",
            Content = content
        };
        window.Opened += (_, _) => MakeClickThrough(window);
        window.Show();

        await Fade(window, 0, 1, TimeSpan.FromMilliseconds(350));
        // a barrinha rosa esvazia enquanto o cartão fica na tela (como na maquete)
        var clock = Stopwatch.StartNew();
        var stay = TimeSpan.FromSeconds(6);
        while (clock.Elapsed < stay)
        {
            bar.Width = BarWidth * (1 - clock.Elapsed.TotalMilliseconds / stay.TotalMilliseconds);
            await Task.Delay(33);
        }
        await Fade(window, 1, 0, TimeSpan.FromMilliseconds(600));
        window.Close();
    }

    private const double CardWidth = 440, BarWidth = CardWidth - 40;

    /// <summary>O cartão (público para a prévia em PNG).</summary>
    public static Control BuildContent(string title, string subtitle, Avalonia.Media.Imaging.Bitmap? art) => Build(title, subtitle, art).Card;

    /// <summary>
    /// Maquete: a arte do port ao fundo, escurecendo para baixo; o ícone do launcher com "LAUNCHER DO RAFA · BOM JOGO!" em
    /// rosa, o nome do port grande em Bebas, o port e a versão embaixo e a barrinha do tempo que o cartão fica.
    /// </summary>
    private static (Control Card, Border Bar) Build(string title, string subtitle, Avalonia.Media.Imaging.Bitmap? art)
    {
        var bebas = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue");
        var g = new Grid { Width = CardWidth, Height = 190 };
        if (art is not null) g.Children.Add(new Image { Source = art, Stretch = Stretch.UniformToFill, Opacity = 0.85 });
        g.Children.Add(new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#100B0912"), 0), new GradientStop(Color.Parse("#800B0912"), 0.45), new GradientStop(Color.Parse("#F50B0912"), 1) },
            },
        });
        // e da esquerda (onde fica o texto) para a direita, para a arte com letreiro (o Donnie) não brigar com o nome
        g.Children.Add(new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#E60B0912"), 0), new GradientStop(Color.Parse("#990B0912"), 0.5), new GradientStop(Color.Parse("#000B0912"), 1) },
            },
        });
        Avalonia.Media.Imaging.Bitmap? icon = null;
        try { icon = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://LauncherDoRafa/Assets/icon.png"))); } catch { }
        var bar = new Border { Height = 3, Width = BarWidth, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#FF2A6D"), 0), new GradientStop(Color.Parse("#FF7A45"), 1) },
            } };
        g.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(20, 0, 20, 16), Spacing = 2,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    Children =
                    {
                        new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), ClipToBounds = true, Child = new Image { Source = icon, Stretch = Stretch.UniformToFill } },
                        new TextBlock { Text = Tr.T("Launcher do Rafa · bom jogo!").ToUpper(Tr.Culture), FontSize = 10, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = new SolidColorBrush(Pink), VerticalAlignment = VerticalAlignment.Center },
                    },
                },
                new TextBlock { Text = title.ToUpper(Tr.Culture), FontFamily = bebas, FontSize = 58, Foreground = Brushes.White, Margin = new Thickness(-2, 2, 0, -10), TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = subtitle, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#E3DCEC")), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 8) },
                new Border { Height = 3, Width = BarWidth, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.Parse("#26FFFFFF")), HorizontalAlignment = HorizontalAlignment.Left, Child = bar },
            },
        });
        var card = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = g,
            BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#0B0912")),
        };
        return (card, bar);
    }

    private static async Task Fade(Window w, double from, double to, TimeSpan time)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < time)
        {
            w.Opacity = from + (to - from) * (clock.Elapsed.TotalMilliseconds / time.TotalMilliseconds);
            await Task.Delay(16);
        }
        w.Opacity = to;
    }

    /// <summary>
    /// O FPS que o port escreve no título da janela do jogo ("... | VIctory 45 fps 22.1 ms/frame": host.rs dos ports
    /// da família do Victory, a cada segundo). null = sem janela do jogo, ou o port não escreve (aí não tem média).
    /// </summary>
    /// <param name="gamePids">Os processos do jogo que o launcher já acompanha (sem listar todos os do PC de novo).</param>
    public static double? ReadFps(IEnumerable<int> gamePids) => ReadCaption(gamePids)?.Fps;

    /// <summary>
    /// Algum programa do jogo tem uma janela visível de tamanho de jogo (minimizada também conta)? Sem janela nenhuma, o
    /// port está rodando escondido: travou ao abrir, ou a janela nunca apareceu. Só lê a lista de janelas do Windows.
    /// </summary>
    public static bool HasGameWindow(IEnumerable<int> gamePids)
    {
        if (!OperatingSystem.IsWindows()) return true;
        try
        {
            var pids = gamePids.Select(p => (uint)p).ToHashSet();
            if (pids.Count == 0) return true; // sem os processos (o launcher abriu depois do jogo): não dá para saber
            var found = false;
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var pid);
                if (!pids.Contains(pid) || !IsWindowVisible(hwnd)) return true;
                var cls = new StringBuilder(64);
                GetClassName(hwnd, cls, cls.Capacity);
                if (cls.ToString() is "ConsoleWindowClass" or "PseudoConsoleWindow") return true; // a janela preta do port não é o jogo
                found = true;
                return false;
            }, IntPtr.Zero);
            return found;
        }
        catch { return true; }
    }

    /// <summary>
    /// O FPS e quantos desenhos por quadro ("... 45 fps 22.1 ms/frame 1830 draws/frame") do título da janela do jogo.
    /// Os desenhos dizem se o mundo está na tela: menu e tela de carregamento desenham bem menos. Com a geração de
    /// quadros ligada o port escreve as duas: "13 fps (frame gen 39 fps)". Fps é sempre o do jogo (o primeiro número);
    /// FrameGen, o que aparece na tela com a geração de quadros. null = sem título.
    /// </summary>
    public static (double Fps, double? Draws, double? FrameGen)? ReadCaption(IEnumerable<int> gamePids)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            // GetWindowText numa janela de outro programa lê o texto guardado no Windows: não manda mensagem para o
            // jogo nem espera por ele (não atrapalha a thread da janela do jogo)
            var pids = gamePids.Select(p => (uint)p).ToHashSet();
            if (pids.Count == 0) return null;
            (double, double?, double?)? found = null;
            var text = new StringBuilder(1024);
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var pid);
                if (!pids.Contains(pid) || !IsWindowVisible(hwnd)) return true;
                text.Clear();
                GetWindowText(hwnd, text, text.Capacity);
                var m = FpsInTitle.Match(text.ToString());
                if (m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var v) && v is > 0 and < 1000)
                {
                    var d = DrawsInTitle.Match(text.ToString());
                    var g = FrameGenInTitle.Match(text.ToString());
                    found = (v, d.Success && double.TryParse(d.Groups[1].Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var dv) ? dv : null,
                        g.Success && double.TryParse((g.Groups[1].Success ? g.Groups[1] : g.Groups[2]).Value.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var gv) && gv > v && gv < 1000 ? gv : null);
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }
        catch { return null; }
    }

    // "13 fps (frame gen 39 fps)" (Victory, sixmoon, Donnie) ou "13 native / 26 FG" (jaxe, Donnie AMD)
    private static readonly System.Text.RegularExpressions.Regex FrameGenInTitle =
        new(@"frame\s*gen\w*\s*(\d+(?:[.,]\d+)?)\s*fps|native\s*/\s*(\d+(?:[.,]\d+)?)\s*FG\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static readonly System.Text.RegularExpressions.Regex DrawsInTitle =
        new(@"(\d+(?:\.\d+)?)\s*draws", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>A janela da frente é do jogo? (com Alt+Tab ou minimizado, o FPS não vale como "jogando")</summary>
    public static bool GameInFront(IEnumerable<int> gamePids)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            GetWindowThreadProcessId(fg, out var pid);
            return gamePids.Any(p => (uint)p == pid);
        }
        catch { return false; }
    }

    /// <summary>
    /// A pessoa mexeu no teclado ou no mouse nos últimos <paramref name="within"/>? (GetLastInputInfo: só a hora da
    /// última entrada no Windows, não quais teclas.)
    /// </summary>
    public static bool InputRecently(TimeSpan within)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
            if (!GetLastInputInfo(ref info)) return false;
            var idle = (uint)Environment.TickCount - info.Time;
            return idle <= within.TotalMilliseconds;
        }
        catch { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);

    // "45 fps" na maioria dos ports; a família do jaxe (VIctory AMD, Donnie AMD, jaxe NVIDIA) escreve "| donnie 45 native"
    // (painel de 04/12: o Donnie AMD ficava sem FPS nenhum, e o VIctory AMD quase sem)
    private static readonly System.Text.RegularExpressions.Regex FpsInTitle =
        new(@"(\d+(?:[.,]\d+)?)\s*(?:fps|native)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static Process[] SafeProcesses(string name)
    {
        try { return SaveBackups.ProcessesNamed(name); }
        catch { return []; }
    }

    // ------------------------------------------------------------------ Windows

    /// <summary>A maior janela visível (fora console) dos programas do jogo, se for do tamanho de um jogo.</summary>
    /// <summary>
    /// Deixa qualquer programa pegar a frente da tela (AllowSetForegroundWindow ASFW_ANY). O launcher chama logo antes
    /// de abrir o port: aberto por um cmd escondido (sem janela preta), o jogo é "neto" do launcher, e o Windows não
    /// deixava a janela dele ficar na frente: ela aparecia sem o foco e o controle e o teclado não respondiam ("não
    /// dá para apertar A para começar").
    /// </summary>
    public static void AllowGameToTakeFocus()
    {
        if (!OperatingSystem.IsWindows()) return;
        try { AllowSetForegroundWindow(unchecked((int)0xFFFFFFFF)); } catch { /* Windows antigo */ }
    }

    /// <summary>
    /// Quando a janela do jogo aparece, põe ela na frente (com o foco), uma vez. Só nos primeiros segundos depois de ela
    /// aparecer, e só se a pessoa não estiver em outro programa: Alt+Tab depois disso é escolha dela.
    /// </summary>
    public static async Task FocusGameWindowAsync(TimeSpan timeout, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return;
        var clock = Stopwatch.StartNew();
        var self = (uint)Environment.ProcessId;
        TimeSpan? seenAt = null;
        while (clock.Elapsed < timeout)
        {
            await Task.Delay(700, ct);
            var pids = GameProcesses.SelectMany(SafeProcesses).Select(p => (uint)p.Id).ToHashSet();
            if (pids.Count == 0) { if (clock.Elapsed > TimeSpan.FromSeconds(30)) return; continue; }
            var hwnd = FindWindowHandle(pids);
            if (hwnd == IntPtr.Zero) continue;
            seenAt ??= clock.Elapsed;
            var fg = GetForegroundWindow();
            uint fgPid = 0;
            if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid);
            if (pids.Contains(fgPid)) return;                       // já está na frente
            if (clock.Elapsed - seenAt > TimeSpan.FromSeconds(15)) return; // a pessoa foi para outro lugar: não insiste
            // só tira da frente o launcher, a área de trabalho ou a barra de tarefas (o launcher às vezes vai para perto
            // do relógio), uma janela escondida, ou nada: um programa que a pessoa abriu continua na frente
            var fgClass = new StringBuilder(64);
            if (fg != IntPtr.Zero) GetClassName(fg, fgClass, fgClass.Capacity);
            var shell = fgClass.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW";
            if (fg != IntPtr.Zero && fgPid != self && !shell && IsWindowVisible(fg)) continue;
            try { ForceForeground(hwnd, fg); }
            catch { /* tenta de novo na próxima olhada (o laço confere se ficou na frente) */ }
        }
    }

    /// <summary>A janela principal do jogo (a maior visível dos processos), para pôr na frente. Zero = ainda não tem.</summary>
    private static IntPtr FindWindowHandle(HashSet<uint> pids)
    {
        var best = IntPtr.Zero;
        long bestArea = 0;
        var cls = new StringBuilder(256);
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (!pids.Contains(pid) || !IsWindowVisible(hwnd)) return true;
            cls.Clear();
            GetClassName(hwnd, cls, cls.Capacity);
            if (cls.ToString() is "ConsoleWindowClass" or "PseudoConsoleWindow") return true;
            if (!GetWindowRect(hwnd, out var r)) return true;
            long w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < MinWidth || h < MinHeight) return true;
            if (w * h > bestArea) { bestArea = w * h; best = hwnd; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    /// <summary>
    /// Põe a janela na frente com o foco, do jeito que o Windows aceita: liga a fila de entrada do launcher à da janela
    /// da frente (AttachThreadInput), traz a janela e pede o foco; se ainda assim o Windows segurar, um toque de Alt
    /// solta a trava de primeiro plano (o mesmo que o Alt+Tab faz) e pede de novo. Quem chama confere e repete.
    /// </summary>
    private static void ForceForeground(IntPtr hwnd, IntPtr currentFg)
    {
        if (IsIconic(hwnd)) ShowWindow(hwnd, 9 /* SW_RESTORE */);
        var me = GetCurrentThreadId();
        var fgThread = currentFg != IntPtr.Zero ? GetWindowThreadProcessId(currentFg, out _) : 0;
        var attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
        try
        {
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally { if (attached) AttachThreadInput(me, fgThread, false); }
        if (GetForegroundWindow() == hwnd) return;
        const byte VK_MENU = 0x12; const uint KEYUP = 0x2;
        keybd_event(VK_MENU, 0, 0, UIntPtr.Zero);
        SetForegroundWindow(hwnd);
        keybd_event(VK_MENU, 0, KEYUP, UIntPtr.Zero);
    }

    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool on);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    /// <summary>Tem uma janela à vista desta classe? (a de preparo do Darner)</summary>
    public static bool HasWindowOfClass(string name) =>
        OperatingSystem.IsWindows() && FindWindowW(name, null) is var hwnd && hwnd != IntPtr.Zero && IsWindowVisible(hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(string? cls, string? title);

    /// <summary>O retângulo da janela do jogo agora (a maior visível dos processos); null = não tem.</summary>
    public static PixelRect? GameRect(IEnumerable<int> pids) => OperatingSystem.IsWindows() ? FindWindow(pids.Select(p => (uint)p).ToHashSet()) : null;

    private static PixelRect? FindWindow(HashSet<uint> pids)
    {
        PixelRect? best = null;
        var cls = new StringBuilder(256);
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (!pids.Contains(pid) || !IsWindowVisible(hwnd)) return true;
            cls.Clear();
            GetClassName(hwnd, cls, cls.Capacity);
            if (cls.ToString() is "ConsoleWindowClass" or "PseudoConsoleWindow") return true;
            if (!GetWindowRect(hwnd, out var r)) return true;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < MinWidth || h < MinHeight) return true;
            if (best is null || w * h > best.Value.Width * best.Value.Height) best = new PixelRect(r.Left, r.Top, w, h);
            return true;
        }, IntPtr.Zero);
        return best;
    }

    /// <summary>Não pega o foco do jogo, não aparece no Alt+Tab e o clique passa para o jogo.</summary>
    internal static void MakeClickThrough(Window w)
    {
        if (!OperatingSystem.IsWindows() || w.TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == IntPtr.Zero) return;
        try
        {
            const int GWL_EXSTYLE = -20;
            const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
            var style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
        }
        catch { /* sem isso continua aparecendo; só não deixa o clique passar */ }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
