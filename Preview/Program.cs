using Avalonia.Controls;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;

AppBuilder.Configure<LauncherDoRafa.App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .SetupWithoutStarting();
LauncherDoRafa.MainWindow.PreviewMode = true;
LauncherDoRafa.Settings.PreviewMode = true;

var states = new[] { "novosixmoon", "novosixmoonpronto", "natal", "natalneve", "natalfim", "anonovo", "anonovofim", "ranking", "rankingtodos", "rankingjogadores", "rankingjogadoresembreve", "historico", "historicoport", "erro", "librarypasta", "leila", "leilasettings", "ready", "intro", "stars", "download", "folder", "nogame", "pastaport", "settings", "bindings", "preload", "update", "updatevictory", "language", "shadersstale", "notice", "saves", "extramods", "shortcuts", "mods", "modsdl", "amd", "amdsettings", "amdpreload", "amdkeys", "amdversions", "sixmoon", "sixmoonsettings", "sixmoonpreload", "donnie", "donnieamd", "donnieamdsettings", "donnielibrary", "donniesettings", "donniepreload", "darner", "darnersettings", "darnerpreload", "darnerbindings", "donniebindings", "darnerfolders", "larpfolders", "folders", "install", "pickports", "readytip", "whatsnew", "versions", "pccheck", "pccheckpasta", "antesdejogar", "aviso", "recomendado", "easteregg", "coolfox", "coolfoxsettings", "coolfoxkeys", "foxhound", "vamd", "modversion", "portsave", "streamline", "reports", "reportar", "meusreports", "mandy", "mandysettings", "mandyfolders", "starsnag", "library", "librarymelhor", "librarymelhorabre", "librarymin", "donate", "donatelink", "desculpas", "donatenudge", "portwatch", "foxhoundsettings", "vamdsettings", "vamdkeys", "mandykeys", "foxhoundkeys", "scarlett", "scarlettsettings", "scarlettkeys", "lastsession", "aftercrash", "rollback", "saveguard", "foxhoundprep", "scarlettpreload", "mandypreload", "vamdpreload", "terminal", "precompilando", "terminalexpandido", "starsamigo", "mural", "muralmenu", "muralmenumin", "videos", "videosmuitos", "videosgrade", "videosenviar", "videosvazio", "videoplayer", "videoplayermeio", "revictory", "revictorysettings", "oldwolf", "oldwolfsettings", "oldwolfpccheck", "larp", "larpsettings", "larplibrary", "larpextramods", "alphaextramods", "oldwolfextramods", "smtres", "larpamd", "larpice", "larpicesettings", "larpdilih", "larpdilihsettings", "vodka", "vodkasettings", "vodkasettingsultrawide", "vodkasettingsdlss", "clancysettingsdlss", "clancy", "clancysettings", "gellhorn", "gellhornsettings", "sherex", "sherexsettings", "mesmopc", "mesmopcsettings", "cardmenu", "cardmenuconfirm", "cardmenuapagar", "recomecar", "cachedisco", "cachemovido", "apagadook", "apagadosobrou", "portparado", "minivi", "minivisettings", "minivipccheck", "turing", "turingsettings", "turingpccheck", "whipamdv2", "whipamdv2settings", "whipnvv2", "whipnvv2settings", "whipamd", "whipamdsettings", "whipamdkeys", "whipnv", "whipnvsettings", "xmem", "xmemsettings", "persa", "coop", "coopsala", "bogdy", "bogdysettings", "alpha", "alphasettings", "alphaamd", "truekeysbindings", "truekeysbindingswait", "truekeysair", "truekeysmenu", "truekeyscards", "alphaldrkeys", "alphaldrkeyswait", "alphaldrkeysfim", "darnerldrkeys", "darnernovo", "darnernovosettings", "darnernativosettings", "darnernovobindings", "ia", "iaconsentimento", "iaconfig", "iaacao", "iaembreve", "iaerro", "servidores", "americasm", "americasmfalta", "servidoreslista", "metafds", "metafdsinfo", "metafdsbatida", "savesmenu", "muralmeta", "librarymeta", "menulongo", "menuarrastado", "menunovidades", "confignovo", "menuembreve", "configatalhos", "truekeysbindingslivre", "servidoresdireto", "revive", "revivesettings", "revivepccheck", "reviveextramods", "sherexkeys", "sherexextramods", "vodkakeys", "sherexmodssempasta", "whiskey", "whiskeysettings", "contvodka", "contvodkasettings", "tequila", "tequilasettings", "rdnavodka", "rdnavodkasettings", "kovak", "kovaksettings", "palmline", "palmlinesettings", "larpmb", "larpmbsettings", "kelvaroq", "kelvaroqsettings", "radeoncity", "radeoncitysettings", "yotikz", "yotikzsettings", "settingskeys", "settingskeysvolta", "librarydestaque", "libraryrolada", "libraryrecentes", "libraryestaveis", "padteclado", "servidoresrolada", "configsobre", "configcompartilhar", "compartilharpergunta", "compartilharconvite", "vodkamodscategoria", "larpmodsdetalhe", "ctrlk", "passoinstalar", "comojogar", "tudopronto", "modotv", "fileiras", "fileirastv", "controleps" };

if (args.Length > 0 && args[0] == "--check-whiplash") { WhiplashChecks.Run(); return; }
if (args.Length > 0 && args[0] == "--check-startup") { StartupChecks.Run(); return; }

var only = Environment.GetEnvironmentVariable("LAUNCHERDORAFA_STATES")?.Split(',', StringSplitOptions.RemoveEmptyEntries);

// --check [largura altura]: verificador de layout (textos que vazam ou ficam por cima de botões), sem gerar imagens
if (args.Length > 0 && args[0] == "--check")
{
    var size = args.Length >= 3 ? new Size(double.Parse(args[1]), double.Parse(args[2])) : (Size?)null;
    var found = 0;
    foreach (var state in states.Where(s => s is not "intro" and not "easteregg" && (only is null || only.Contains(s))))
    {
        var w = new LauncherDoRafa.MainWindow(autoStart: false);
        if (size is { } sz) { w.Width = sz.Width; w.Height = sz.Height; }
        w.Show();
        w.DemoState(state);
        if (Environment.GetEnvironmentVariable("LAUNCHERDORAFA_SIDEBAR") == "1") w.DemoSidebarOpen(); // a barra lateral aberta
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        foreach (var p in LayoutCheck.Run(w, state))
        {
            found++;
            Console.WriteLine($"[{state}] {p.Kind}: \"{(p.Text.Length > 60 ? p.Text[..60] + "…" : p.Text)}\"  — {p.Where}");
        }
        w.Close();
    }
    Console.WriteLine(found == 0 ? "layout ok" : $"{found} problema(s)");
    return;
}

// --check-pad [largura altura]: em cada tela, o que o controle (direcional + A/B) não alcança
if (args.Length > 0 && args[0] == "--check-pad")
{
    var size = args.Length >= 3 ? new Size(double.Parse(args[1]), double.Parse(args[2])) : (Size?)null;
    var bad = 0;
    foreach (var state in states.Where(s => s is not "intro" and not "easteregg" && (only is null || only.Contains(s))))
    {
        var w = new LauncherDoRafa.MainWindow(autoStart: false);
        if (size is { } sz) { w.Width = sz.Width; w.Height = sz.Height; }
        w.Show();
        w.DemoState(state);
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var (total, missing, texts, back) = w.PadAudit();
        if (missing.Count > 0 || !back) bad++;
        Console.WriteLine($"[{state}] {total - missing.Count}/{total}" + (back ? "" : "  B NÃO FECHA")
            + (missing.Count > 0 ? "  fora: " + string.Join(", ", missing) : "") + (texts.Count > 0 ? "  texto: " + string.Join(", ", texts) : ""));
        w.Close();
    }
    Console.WriteLine(bad == 0 ? "controle ok" : $"{bad} tela(s) com problema");
    return;
}

// --padseq pasta A,Left,Up...: aperta os botões do controle um por um e salva a tela depois de cada um
if (args.Length > 2 && args[0] == "--padseq")
{
    var w = new LauncherDoRafa.MainWindow(autoStart: false);
    w.Show(); w.DemoState("ready");
    var i = 0;
    foreach (var name in args[2].Split(','))
    {
        var b = Enum.Parse<LauncherDoRafa.PadButton>(name);
        var got = w.DemoPad(b);
        for (var k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        w.CaptureRenderedFrame()!.Save(Path.Combine(args[1], $"p{i:D2}-{name}.png"));
        Console.WriteLine($"{i:D2} {name} -> {got}");
        i++;
    }
    return;
}

// --streamline pasta-do-jogo-de-teste: baixa o Streamline da NVIDIA como o launcher faz (para conferir)
if (args.Length > 1 && args[0] == "--streamline")
{
    var sw = System.Diagnostics.Stopwatch.StartNew();
    // fora do dispatcher do Avalonia (bloquear a thread dele aqui travaria os "await")
    Task.Run(() => LauncherDoRafa.Streamline.InstallAsync(args[1], null, CancellationToken.None)).GetAwaiter().GetResult();
    Console.WriteLine($"ok em {sw.Elapsed.TotalSeconds:0}s · instalado: {LauncherDoRafa.Streamline.Installed(args[1])}");
    return;
}

// --film pasta [fps]: a abertura inteira (abertura + entrada da cena e dos botões), um PNG por quadro
if (args.Length > 1 && args[0] == "--film")
{
    var fps = args.Length > 2 ? int.Parse(args[2]) : 30;
    var w = new LauncherDoRafa.MainWindow(autoStart: false);
    w.Show();
    var n = (int)(5.0 * fps);
    for (var i = 0; i <= n; i++)
    {
        w.DemoOpening(i / (double)fps);
        for (var k = 0; k < 3; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        w.CaptureRenderedFrame()!.Save(Path.Combine(args[1], $"f{i:D4}.png"));
    }
    return;
}

// --modengine pasta: os cartões do seletor de mod menu (o flyout do MOD MENU) e o botão dele na tela
if (args.Length > 1 && args[0] == "--modengine")
{
    var mw = new LauncherDoRafa.MainWindow(autoStart: false);
    mw.Show();
    mw.DemoState("ready");
    var w = new Avalonia.Controls.Window
    {
        Width = 400, Height = 620, Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#1B1230")),
        Content = new Avalonia.Controls.Border { Padding = new Thickness(16), Child = mw.ModEngineCards(() => { }) },
    };
    w.Show();
    for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    w.CaptureRenderedFrame()!.Save(Path.Combine(args[1], "modengine-cards.png"));
    w.Close();
    for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    mw.CaptureRenderedFrame()!.Save(Path.Combine(args[1], "modengine-tela.png"));
    mw.Close();
    return;
}

// --wheel <pasta>: a roda do mouse nos banners da biblioteca e dos servidores (em cima da lista e fora dela)
if (args.Length > 1 && args[0] == "--wheel")
{
    var w = new LauncherDoRafa.MainWindow(autoStart: false) { Width = 980, Height = 580 };
    Avalonia.Controls.ToolTip.SetServiceEnabled(w, false); // o tooltip do cartão abre durante a espera e engole a roda na janela sem tela
    w.Show();
    void Pump() { for (var k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } }
    void Settle() { var t = DateTime.Now; while ((DateTime.Now - t).TotalMilliseconds < 1200) Pump(); }
    void Run(string state, string hero, string scroll, Point list, Point outside)
    {
        w.DemoState(state);
        Settle();
        var h = w.FindControl<Avalonia.Controls.Control>(hero)!;
        var sv = w.FindControl<Avalonia.Controls.ScrollViewer>(scroll)!;
        void Say(string what) { Settle(); var f = typeof(LauncherDoRafa.MainWindow).GetField(hero == "ServersHero" ? "_serversHeroBig" : "_continueBig", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!; Console.WriteLine($"{state} {what}: banner {h.Bounds.Height:0} ({((bool)f.GetValue(w)! ? "grande" : "pequeno")}), lista {sv.Offset.Y:0}"); }
        Say("ao abrir");
        w.MouseWheel(outside, new Vector(0, -1)); Say("roda p/ baixo fora da lista");
        w.CaptureRenderedFrame()!.Save(Path.Combine(args[1], state + "-encolhido.png"));
        w.MouseWheel(outside, new Vector(0, 1)); Say("roda p/ cima fora da lista");
        w.MouseWheel(list, new Vector(0, -1)); Say("roda p/ baixo na lista");
        w.MouseWheel(list, new Vector(0, -1)); Say("roda p/ baixo na lista de novo");
        w.MouseWheel(list, new Vector(0, 1)); Say("roda p/ cima na lista");
        w.MouseWheel(list, new Vector(0, 1)); Say("roda p/ cima de novo (no topo)");
    }
    Run("library", "ContinueCard", "LibraryScroll", new Point(400, 480), new Point(120, 300));
    Run("servidoreslista", "ServersHero", "ServersScroll", new Point(500, 520), new Point(500, 120));
    return;
}

// --dots: clicar no ⋯ de um card não pode abrir o port (tem que continuar na biblioteca)
if (args.Length > 0 && args[0] == "--dots")
{
    var w = new LauncherDoRafa.MainWindow(autoStart: false) { Width = 980, Height = 580 };
    w.Show();
    w.DemoState("library");
    for (var k = 0; k < 3; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    var grid = w.FindControl<Avalonia.Controls.StackPanel>("LibraryRow")!;
    var lib = w.FindControl<Avalonia.Controls.Grid>("LibraryView")!;
    var dots = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(grid).OfType<Avalonia.Controls.Button>().First(b => b.Classes.Contains("win"));
    dots.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    for (var k = 0; k < 3; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    Console.WriteLine("depois do ⋯, ainda na biblioteca: " + lib.IsVisible);
    var card = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(grid).OfType<Avalonia.Controls.Button>().First(b => b.Classes.Contains("libcard"));
    card.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    for (var k = 0; k < 3; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    Console.WriteLine("depois do card, na biblioteca: " + lib.IsVisible + " (tem que ser False)");
    return;
}

// --sidebar <pasta>: quadros da transição da barra lateral (recolher e abrir de novo)
if (args.Length > 1 && args[0] == "--sidebar")
{
    LauncherDoRafa.MainWindow.SidebarAnimSeconds = 3; // câmera lenta: a janela sem tela é lenta para desenhar
    var w = new LauncherDoRafa.MainWindow(autoStart: false) { Width = 980, Height = 580 };
    w.Show();
    w.DemoState("library");
    void Pump() { for (var k = 0; k < 3; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } }
    Pump();
    var i = 0;
    foreach (var _ in new[] { 1, 2 })
    {
        w.DemoToggleSidebar();
        var start = DateTime.Now;
        var widths = new List<string>();
        var marks = new List<int> { 80, 110, 140, 170 };
        while ((DateTime.Now - start).TotalSeconds < 3.6)
        {
            Pump();
            var sb = w.FindControl<Avalonia.Controls.Border>("Sidebar")!;
            widths.Add(sb.Bounds.Width.ToString("0") + "@" + (DateTime.Now - start).TotalSeconds.ToString("0.0"));
            // um quadro no meio da transição
            var hit = marks.FirstOrDefault(m => Math.Abs(sb.Bounds.Width - m) < 8);
            if (hit > 0) { w.CaptureRenderedFrame()!.Save(Path.Combine(args[1], $"anim{i++}-{(int)sb.Bounds.Width}.png")); marks.Remove(hit); }
            Thread.Sleep(15);
        }
        Console.WriteLine(string.Join(" ", widths));
    }
    Console.WriteLine($"{i} quadros");
    return;
}

// --pad: a navegação pelo controle (sem controle de verdade: aperta os botões pelo DemoPad) e as imagens dela
if (args.Length > 1 && args[0] == "--pad")
{

    void Shot(LauncherDoRafa.MainWindow w, string name)
    {
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        w.CaptureRenderedFrame()!.Save(Path.Combine(args[1], $"pad-{name}.png"));
    }
    var w1 = new LauncherDoRafa.MainWindow(autoStart: false);
    w1.Show(); w1.DemoState("ready");
    Console.WriteLine("começo (A): " + w1.DemoPad(LauncherDoRafa.PadButton.A));
    Console.WriteLine("cima: " + w1.DemoPad(LauncherDoRafa.PadButton.Up));
    Console.WriteLine("cima: " + w1.DemoPad(LauncherDoRafa.PadButton.Up));
    Console.WriteLine("cima: " + w1.DemoPad(LauncherDoRafa.PadButton.Up));
    Shot(w1, "main");
    Console.WriteLine("cima: " + w1.DemoPad(LauncherDoRafa.PadButton.Up));
    Console.WriteLine("cima: " + w1.DemoPad(LauncherDoRafa.PadButton.Up));
    Console.WriteLine("cima: " + w1.DemoPad(LauncherDoRafa.PadButton.Up));
    Console.WriteLine("direita: " + w1.DemoPad(LauncherDoRafa.PadButton.Right));
    Console.WriteLine("RB (port): " + w1.DemoPad(LauncherDoRafa.PadButton.RB));
    Console.WriteLine("Y (configurar): " + w1.DemoPad(LauncherDoRafa.PadButton.Y) + " · aberta: " + w1.FindControl<Avalonia.Controls.Border>("SettingsOverlay")!.IsVisible);
    Console.WriteLine("baixo: " + w1.DemoPad(LauncherDoRafa.PadButton.Down));
    Console.WriteLine("baixo: " + w1.DemoPad(LauncherDoRafa.PadButton.Down));
    Console.WriteLine("baixo: " + w1.DemoPad(LauncherDoRafa.PadButton.Down));
    Shot(w1, "settings");
    Console.WriteLine("B (voltar): " + w1.DemoPad(LauncherDoRafa.PadButton.B) + " · aberta: " + w1.FindControl<Avalonia.Controls.Border>("SettingsOverlay")!.IsVisible);
    Console.WriteLine("X (versões): " + w1.DemoPad(LauncherDoRafa.PadButton.X));
    w1.Close();
    return;
}

// [pasta] [largura altura]: as imagens num tamanho de janela (padrão 980x580)
var shotSize = args.Length >= 3 ? new Size(double.Parse(args[1]), double.Parse(args[2])) : (Size?)null;
// LAUNCHERDORAFA_STATES=ready,settings: só esses
foreach (var state in states.Where(s => only is null || only.Contains(s)))
{
    var w = new LauncherDoRafa.MainWindow(autoStart: false);
    if (shotSize is { } ss) { w.Width = ss.Width; w.Height = ss.Height; }
    w.Show();
    w.DemoState(state);
    if (Environment.GetEnvironmentVariable("LAUNCHERDORAFA_SIDEBAR") == "1") w.DemoSidebarOpen(); // a barra lateral aberta
    for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    // LAUNCHERDORAFA_DUMP=TopBar,CloseBtn: onde ficam (para achar o que vaza da janela)
    foreach (var name in (Environment.GetEnvironmentVariable("LAUNCHERDORAFA_DUMP") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        if (w.FindControl<Control>(name) is { } c)
            Console.WriteLine($"[{state}] {name}: {c.TranslatePoint(default, w)} {c.Bounds.Size} desired {c.DesiredSize}");
    var frame = w.CaptureRenderedFrame();
    frame!.Save(Path.Combine(args[0], $"preview-{state}.png"));
    if (Environment.GetEnvironmentVariable("LAUNCHERDORAFA_MEM") == "1")
    {
        // quanto a tela pesa sem a placa de vídeo: o heap .NET e a memória do processo
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var me = System.Diagnostics.Process.GetCurrentProcess();
        Console.WriteLine($"[mem] {state}: heap {GC.GetTotalMemory(false) / 1048576} MB, privada {me.PrivateMemorySize64 / 1048576} MB, ws {me.WorkingSet64 / 1048576} MB");
    }
    w.Close();
}
// o "LRafa" que aparece por cima do jogo, num fundo escuro no lugar do jogo
{
    var w = new Avalonia.Controls.Window
    {
        Width = 520, Height = 260,
        Background = new Avalonia.Media.LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new(Avalonia.Media.Color.Parse("#3B1E4F"), 0), new(Avalonia.Media.Color.Parse("#C2456E"), 1) }
        },
        Content = new Avalonia.Controls.Border { Padding = new Thickness(32), Child = LauncherDoRafa.GameSplash.BuildContent("Donnie", "Donnie Alpha AMD  ·  v1.1.0  ·  F10: configurações", new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://LauncherDoRafa/Assets/donnie-banner.jpg")))) }
    };
    w.Show();
    for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    w.CaptureRenderedFrame()!.Save(Path.Combine(args[0], "preview-splash.png"));
    w.Close();
}
Console.WriteLine("ok");
