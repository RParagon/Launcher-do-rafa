using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// "Desinstalar e apagar tudo…" (no ⋯ de cada port), "Recomeçar do zero" (ESPAÇO USADO) e o aviso de port parado.
/// Pedido no Discord (12/12/2026): apagar tudo o que o launcher criou para os ports, sem sobrar nenhum mega, e voltar
/// como na primeira vez. O que pode e o que não pode sair está em <see cref="FullWipe"/> (com teste).
/// </summary>
public partial class MainWindow
{
    private const string ArmReset = "<recomeçar do zero>";
    private bool _resetBackup = true;
    private bool _wiping;

    /// <summary>O que sai de um port: os caminhos, onde pode apagar, o que nunca sai e a pasta do save (para o backup).</summary>
    private sealed record WipePlan(string Port, List<string> Paths, List<string> Roots, List<string> Keep, string? SaveDir);

    /// <summary>O que nunca sai: o launcher, as configurações (o Recomeçar regrava), os backups e as pastas do Windows.</summary>
    private List<string> BaseKeep()
    {
        static string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var list = new List<string>
        {
            Settings.Dir, SaveDest, SaveBackups.DefaultBackupDir, FullWipe.BackupFolder, System.IO.Path.GetTempPath(),
            F(Environment.SpecialFolder.UserProfile), F(Environment.SpecialFolder.LocalApplicationData), F(Environment.SpecialFolder.ApplicationData),
            F(Environment.SpecialFolder.MyDocuments), F(Environment.SpecialFolder.DesktopDirectory), F(Environment.SpecialFolder.ProgramFiles),
            F(Environment.SpecialFolder.ProgramFilesX86), F(Environment.SpecialFolder.Windows), F(Environment.SpecialFolder.CommonApplicationData),
        };
        if (Environment.ProcessPath is { } me) list.Add(me);
        return list.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
    }

    private string? GameDir => HasFolder ? FullWipe.Norm(_settings.GamePath) : null;

    private WipePlan PlanWipe(string port, bool allPorts)
    {
        var game = GameDir;
        var rec = game is null ? null : _settings.InstalledFor(game, port);
        var programDir = PortProgramDir(port);
        // o Victory NVIDIA (e quem fica solto na pasta do jogo): só o victory*.exe instalado
        string? rootExe = programDir is null && game is not null && rec?.Exe is { Length: > 0 } exe ? System.IO.Path.Combine(game, exe) : null;
        var home = SpaceParts().FirstOrDefault(p => p.Port == port)?.Dir;
        var extra = new List<string>();
        var roots = new List<string> { LauncherLogDir, GitHub.PartialDir };
        if (home is not null) roots.Add(home);
        extra.AddRange(FullWipe.LogsOf(LauncherLogDir, port));
        extra.AddRange(FullWipe.PartialsOf(GitHub.PartialDir, programDir, game));
        if (port is Whiplash.AmdKey or Whiplash.NvidiaKey && Whiplash.Home(port) is { } legacy && Directory.Exists(legacy))
        {
            extra.Add(legacy); // a pasta de antes da v2
            roots.Add(legacy);
        }
        var paths = FullWipe.PathsFor(programDir, rootExe, home, extra);
        var keep = BaseKeep();
        if (!allPorts) // sozinho: a pasta de outro port nunca sai junto
            foreach (var other in SpaceParts().Where(p => p.Port.Length > 0 && p.Port != port))
            {
                if (other.Dir is { } d && !paths.Any(p => FullWipe.Same(p, d))) keep.Add(d);
                if (PortProgramDir(other.Port) is { } od && !paths.Any(p => FullWipe.Same(p, od))) keep.Add(od);
            }
        var save = SaveFolderOf(port);
        if (save is not null && !paths.Any(p => FullWipe.Same(save, p) || FullWipe.Inside(save, p))) save = null; // fica: não precisa de backup
        return new WipePlan(port, paths, roots, keep, save);
    }

    /// <summary>Os ports com alguma coisa no PC: instalados nesta pasta do jogo ou com a pasta de dados/programa.</summary>
    private List<string> PortsWithStuff() => SpaceParts().Select(p => p.Port).Where(p => p.Length > 0).Distinct()
        .Where(p => (HasFolder && _settings.InstalledFor(_settings.GamePath, p) is not null)
                    || PortProgramDir(p) is { } d && Directory.Exists(d)
                    || SpaceParts().First(sp => sp.Port == p).Dir is { } h && Directory.Exists(h))
        .ToList();

    /// <summary>Por que não dá para apagar agora (jogo aberto, algo rodando). null = pode.</summary>
    private string? WipeBlocked() =>
        _wiping ? T("Já está apagando.")
        : SaveBackups.GameRunning() ? T("Feche o jogo antes.")
        : UpdateBusy || _installs > 0 ? T("Espere terminar o que está rodando.")
        : null;

    // ------------------------------------------------------------------ o confirmar do ⋯

    private Control WipeConfirm(string port, Flyout fly)
    {
        var name = InfoOf(port).Name;
        var box = new StackPanel { Width = 280, Spacing = 10, Margin = new Thickness(6) };
        box.Children.Add(new TextBlock
        {
            Text = F("APAGAR TUDO DO {0}?", name.ToUpperInvariant()), FontSize = 13, FontWeight = FontWeight.Black,
            Foreground = new SolidColorBrush(Color.Parse("#FF5A6E")), TextWrapping = TextWrapping.Wrap,
        });
        var text = new TextBlock
        {
            Text = F("Sai o programa, os mods, o cache, as configurações, os logs e os saves do {0}: {1}. O jogo fica. Não dá para desfazer.", name, "…"),
            FontSize = 12, LineHeight = 17, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
        };
        box.Children.Add(text);
        var backup = new CheckBox { Content = T("Guardar um backup dos saves antes"), IsChecked = true, FontSize = 12, Foreground = Brushes.White };
        box.Children.Add(backup);
        box.Children.Add(new TextBlock
        {
            Text = T("O zip dos saves vai para Documentos\\Launcher do Rafa: é a única coisa que fica."),
            FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#B8B2C6")), TextWrapping = TextWrapping.Wrap,
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Classes = { "ghost" }, Content = T("CANCELAR"), Padding = new Thickness(12, 5) };
        cancel.Click += (_, _) => fly.Hide();
        var ok = new Button { Classes = { "ghost" }, Content = T("APAGAR TUDO"), Padding = new Thickness(12, 5), FontWeight = FontWeight.Bold,
                              Background = new SolidColorBrush(Color.Parse("#E5484D")), BorderBrush = new SolidColorBrush(Color.Parse("#FF2A6D")), Foreground = Brushes.White };
        ok.Click += async (_, _) => { fly.Hide(); await WipePortAsync(port, backup.IsChecked == true); };
        row.Children.Add(cancel);
        row.Children.Add(ok);
        box.Children.Add(row);
        if (_demoMenu || PreviewMode) text.Text = F("Sai o programa, os mods, o cache, as configurações, os logs e os saves do {0}: {1}. O jogo fica. Não dá para desfazer.", name, "12.40 GB");
        else
        {
            var plan = PlanWipe(port, allPorts: false);
            _ = Task.Run(() => plan.Paths.Sum(FullWipe.SizeOf)).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => text.Text = F("Sai o programa, os mods, o cache, as configurações, os logs e os saves do {0}: {1}. O jogo fica. Não dá para desfazer.", name, Size(t.Result)));
            }, TaskScheduler.Default);
        }
        return box;
    }

    /// <summary>Feature 1: tudo do port sai (com o backup dos saves antes, se marcado). O launcher e o jogo ficam.</summary>
    private async Task WipePortAsync(string port, bool backup)
    {
        if (WipeBlocked() is { } why) { SetStatus(why, Yellow); return; }
        var name = InfoOf(port).Name;
        _wiping = true;
        try
        {
            var plan = PlanWipe(port, allPorts: false);
            SetStatus(F("Apagando tudo do {0}…", name), Yellow);
            string? zip = null;
            if (backup && plan.SaveDir is { } save)
            {
                SetStatus(T("Guardando um backup dos saves…"), Yellow);
                try { zip = await Task.Run(() => FullWipe.BackupSaves([(port, save)], port, FullWipe.BackupFolder, DateTime.Now)); }
                catch (Exception ex) { SetStatus(F("Não deu para fazer o backup dos saves, então nada foi apagado: {0}", ex.Message), Red); return; }
            }
            var game = GameDir;
            if (game is not null)
            {
                try { ModMenu.Uninstall(port, game); } catch { /* sem mod menu */ }
                try { if (ExtraMods.FoldersOf(port, game) is { } mods) ExtraMods.RemoveAll(mods); } catch { /* sai com a pasta */ }
            }
            var refused = await FullWipe.DeleteAsync(plan.Paths, game, plan.Roots, plan.Keep, TimeSpan.FromSeconds(1.5));
            var left = await Task.Run(() => FullWipe.Leftovers(plan.Paths.Where(p => !refused.Any(r => FullWipe.Same(r.Path, p)))));
            FullWipe.ForgetPort(_settings, port, game);
            _settings.Save();
            ApplySidebarVendor();
            ShowWipeResult(F("{0} apagado", name), zip, left, refused, restart: false);
            SetStatus(left.Count == 0 && refused.Count == 0 ? F("{0}: tudo apagado, 0 MB sobrando.", name) : F("{0}: apagado, mas sobrou alguma coisa (veja o aviso).", name),
                      left.Count == 0 && refused.Count == 0 ? Green : Yellow);
            if (port == PortKey) { RefreshPath(); await CheckAndUpdateAsync(); }
            if (LibraryShown) { BuildLibrary(); RefreshContinue(); }
        }
        catch (Exception ex) { SetStatus(F("Não deu para apagar: {0}", ex.Message), Red); }
        finally { _wiping = false; }
    }

    // ------------------------------------------------------------------ o resultado (um cartão no canto)

    private Border? _wipeCard;

    /// <summary>Um cartão no canto de baixo, por cima da tela (como os avisos), que não trava nada.</summary>
    private void ShowCornerCard(Border card)
    {
        if (Content is not Border { Child: Grid root }) return;
        if (_wipeCard is not null) root.Children.Remove(_wipeCard);
        _wipeCard = card;
        card.ZIndex = 26;
        card.HorizontalAlignment = HorizontalAlignment.Right;
        card.VerticalAlignment = VerticalAlignment.Bottom;
        card.Margin = new Thickness(0, 0, 22, 80);
        root.Children.Add(card);
    }

    private void CloseCornerCard()
    {
        if (_wipeCard is not null && Content is Border { Child: Grid root }) root.Children.Remove(_wipeCard);
        _wipeCard = null;
    }

    private static Border CardShell(string title, string color, Control body, Action close)
    {
        var x = new Button { Classes = { "mkx" }, VerticalAlignment = VerticalAlignment.Center,
                             Content = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M0,0 L10,10 M10,0 L0,10"), Stroke = Brushes.White, StrokeThickness = 1.6, Width = 10, Height = 10 } };
        ToolTip.SetTip(x, Tr.T("Fechar"));
        x.Click += (_, _) => close();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        head.Children.Add(new TextBlock { Text = title, FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 23,
                                          Foreground = new SolidColorBrush(Color.Parse(color)), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(x, 1);
        head.Children.Add(x);
        return new Border
        {
            Width = 360, Padding = new Thickness(16, 14), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.Parse("#66" + color.TrimStart('#'))), BoxShadow = BoxShadows.Parse("0 18 40 0 #88000000"),
            Background = new SolidColorBrush(Color.Parse("#F5120D19")),
            Child = new StackPanel { Spacing = 8, Children = { head, body } },
        };
    }

    private static TextBlock CardText(string text, string color = "#E6DFF0", double size = 12) =>
        new() { Text = text, FontSize = size, LineHeight = size + 5, Foreground = new SolidColorBrush(Color.Parse(color)), TextWrapping = TextWrapping.Wrap };

    /// <summary>
    /// O fim do apagar: quanto sobrou (medido de novo, depois da segunda tentativa), o zip dos saves e, se sobrou algo em
    /// uso, a lista dos arquivos e o que fechar. restart: o Recomeçar do zero reabre o launcher.
    /// </summary>
    private void ShowWipeResult(string title, string? zip, List<(string File, long Size)> left, List<(string Path, string Why)> refused, bool restart)
    {
        var body = new StackPanel { Spacing = 6 };
        var clean = left.Count == 0 && refused.Count == 0;
        body.Children.Add(CardText(clean ? T("Tudo apagado: 0 MB sobrando.")
            : left.Count > 0 ? F("Sobrou {0} em {1} arquivo(s), em uso por outro programa.", Size(left.Sum(l => l.Size)), left.Count)
            : T("Tudo o que podia sair saiu."), clean ? "#7CE38B" : "#FFD166", 12.5));
        foreach (var (file, size) in left.OrderByDescending(l => l.Size).Take(5))
            body.Children.Add(CardText($"• {file}  ({Size(size)})", "#CFC8DA", 10.5));
        if (left.Count > 5) body.Children.Add(CardText(F("… e mais {0}.", left.Count - 5), "#CFC8DA", 10.5));
        if (left.Count > 0)
            body.Children.Add(CardText(T("Feche o jogo, o Steam, o antivírus ou uma janela do Explorer aberta nessas pastas e apague de novo (o mesmo botão termina o serviço)."), "#B8B2C6", 11));
        foreach (var (path, why) in refused.Take(4))
            body.Children.Add(CardText(F("Não apagado, por segurança: {0} ({1})", path, why), "#B8B2C6", 10.5));
        body.Children.Add(CardText(zip is null ? T("Não havia saves para guardar.") : F("Backup dos saves: {0}", zip), "#B8B2C6", 11));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        if (zip is not null)
        {
            var open = new Button { Classes = { "mk2", "sm" }, Content = T("Abrir o backup") };
            open.Click += (_, _) => RevealPath(zip, true);
            buttons.Children.Add(open);
        }
        if (restart)
        {
            var again = new Button { Classes = { "mk1" }, Content = T("Reabrir o launcher") };
            again.Click += (_, _) => RestartLauncher();
            buttons.Children.Add(again);
        }
        else
        {
            var ok = new Button { Classes = { "mk1" }, Content = T("OK") };
            ok.Click += (_, _) => CloseCornerCard();
            buttons.Children.Add(ok);
        }
        body.Children.Add(buttons);
        ShowCornerCard(CardShell(title.ToUpperInvariant(), clean ? "#7CE38B" : "#FFD166", body, restart ? RestartLauncher : CloseCornerCard));
    }

    /// <summary>Abre o launcher de novo (a trava de uma instância passa para o novo) e sai sem gravar nada.</summary>
    private void RestartLauncher()
    {
        if (PreviewMode) return;
        var exe = Environment.ProcessPath;
        if (exe is null || !System.IO.Path.GetFileName(exe).StartsWith("LauncherDoRafa", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus(T("Feche e abra o launcher de novo para começar do zero."), Yellow);
            return;
        }
        try
        {
            Program.HandOverToNewVersion();
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(exe)! });
        }
        catch { /* abre na mão */ }
        Environment.Exit(0); // sem o fechamento normal: ele gravaria as configurações antigas
    }

    // ------------------------------------------------------------------ recomeçar do zero (ESPAÇO USADO)

    private Control ResetFromScratchBlock(List<SpacePart> parts, CancellationToken ct)
    {
        var armed = _clearArmed == ArmReset;
        var title = new TextBlock { Text = armed ? T("Confirme: isto apaga tudo abaixo") : T("Recomeçar do zero"), FontSize = 13, FontWeight = FontWeight.Bold,
                                    Foreground = armed ? new SolidColorBrush(Color.Parse("#FF8A95")) : Brushes.White };
        var note = new TextBlock
        {
            Text = T("Apaga tudo o que o launcher criou para os ports (programas, mods, saves, caches, configurações e logs) e o cache de shaders do Windows e da placa, e reabre como na primeira vez. O launcher e o jogo ficam, e o id anônimo do PC também."),
            FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#B8B2C6")), TextWrapping = TextWrapping.Wrap,
        };
        var backup = new CheckBox { Content = T("Guardar um backup dos saves antes"), IsChecked = _resetBackup, FontSize = 12, Foreground = Brushes.White };
        backup.IsCheckedChanged += (_, _) => _resetBackup = backup.IsChecked == true;
        var keepNote = new TextBlock { Text = T("O zip dos saves vai para Documentos\\Launcher do Rafa: é a única coisa que fica."), FontSize = 11,
                                       Foreground = new SolidColorBrush(Color.Parse("#8F88A0")), TextWrapping = TextWrapping.Wrap };
        var btn = new Button { Content = armed ? T("CONFIRMAR: APAGAR TUDO") : T("RECOMEÇAR DO ZERO"), Padding = new Thickness(14, 8), FontSize = 11, VerticalAlignment = VerticalAlignment.Top };
        btn.Classes.Add("ghost");
        if (armed) { btn.Background = new SolidColorBrush(Color.Parse("#E5484D")); btn.Foreground = Brushes.White; btn.FontWeight = FontWeight.Bold; }
        btn.Click += async (_, _) => await ResetFromScratchAsync();
        var texts = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 0), Children = { title, note } };
        if (armed)
        {
            var list = new StackPanel { Spacing = 1, Margin = new Thickness(0, 4, 0, 0) };
            texts.Children.Add(list);
            var total = new TextBlock { FontSize = 12, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FF8A95")), Margin = new Thickness(0, 2, 0, 0) };
            texts.Children.Add(total);
            void Fill((string Name, long Size)[] items)
            {
                list.Children.Clear();
                foreach (var (n, s) in items.Where(i => i.Size > 0).OrderByDescending(i => i.Size))
                {
                    var r = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    r.Children.Add(new TextBlock { Text = "• " + n, FontSize = 11.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
                    var sz = new TextBlock { Text = Size(s), FontSize = 11.5, Margin = new Thickness(10, 0, 0, 0), Foreground = new SolidColorBrush(Color.Parse("#CCFFFFFF")) };
                    Grid.SetColumn(sz, 1);
                    r.Children.Add(sz);
                    list.Children.Add(r);
                }
                total.Text = F("{0} no total vão ser apagados.", Size(items.Sum(i => i.Size)));
            }
            if (PreviewMode)
                Fill([("larp", 9_663_676_416), ("VODKA", 7_301_444_403), ("Victory NVIDIA", 3_328_599_654), ("sixmoon", 1_181_116_006),
                      (T("Cache do Windows e da placa de vídeo"), 2_254_857_830), (T("Configurações, logs e downloads do launcher"), 84_934_656)]);
            else
            {
                list.Children.Add(new TextBlock { Text = T("Somando o espaço..."), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#B8B2C6")) });
                var plans = PortsWithStuff().Select(p => PlanWipe(p, allPorts: true)).ToList();
                var system = SystemCaches.Dirs();
                _ = Task.Run(() =>
                {
                    var items = plans.Select(p => (InfoOf(p.Port).Name, p.Paths.Sum(FullWipe.SizeOf))).ToList();
                    items.Add((T("Cache do Windows e da placa de vídeo"), system.Sum(d => FolderSize(d, ct))));
                    items.Add((T("Configurações, logs e downloads do launcher"), FolderSize(Settings.Dir, ct) + FullWipe.SizeOf(LauncherTempDir)));
                    return items.ToArray();
                }, ct).ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully && !ct.IsCancellationRequested) Avalonia.Threading.Dispatcher.UIThread.Post(() => Fill(t.Result));
                }, TaskScheduler.Default);
            }
        }
        texts.Children.Add(backup);
        texts.Children.Add(keepNote);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { texts, btn } };
        Grid.SetColumn(btn, 1);
        var block = new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10), Margin = new Thickness(0, 10, 0, 4),
            Background = new SolidColorBrush(Color.Parse(armed ? "#26E5484D" : "#10E5484D")), BorderBrush = new SolidColorBrush(Color.Parse(armed ? "#AAE5484D" : "#40E5484D")),
            BorderThickness = new Thickness(1), Child = grid,
        };
        // armado: a lista aparece na tela (o bloco fica no fim do ESPAÇO USADO)
        if (armed) block.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => block.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background);
        return block;
    }

    private static string LauncherTempDir => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LauncherDoRafa");

    /// <summary>
    /// Feature 2: o primeiro clique mostra a lista (quanto de cada port); o segundo apaga tudo de todos os ports, os caches
    /// do Windows e da placa, os logs e downloads do launcher, grava as configurações de primeira vez (com o mesmo id do PC)
    /// e reabre o launcher.
    /// </summary>
    private async Task ResetFromScratchAsync()
    {
        if (_foldersBusy) return;
        if ((WipeBlocked() ?? FoldersBlockedReason()) is { } why) { FoldersNote.Foreground = Yellow; FoldersNote.Text = why; return; }
        if (_clearArmed != ArmReset)
        {
            _clearArmed = ArmReset;
            _foldersTab = "space";
            OpenFolders();
            FoldersNote.Foreground = Yellow;
            FoldersNote.Text = T("Confira a lista e clique em CONFIRMAR: APAGAR TUDO. Não dá para desfazer.");
            return;
        }
        _clearArmed = null;
        _foldersBusy = _wiping = true;
        FoldersList.IsEnabled = FoldersSummary.IsEnabled = false;
        FoldersNote.Foreground = Yellow;
        try
        {
            var game = GameDir;
            var plans = PortsWithStuff().Select(p => PlanWipe(p, allPorts: true)).ToList();
            string? zip = null;
            if (_resetBackup)
            {
                FoldersNote.Text = T("Guardando um backup dos saves…");
                var saves = plans.Where(p => p.SaveDir is not null).Select(p => (p.Port, p.SaveDir!)).ToList();
                try { zip = await Task.Run(() => FullWipe.BackupSaves(saves, "todos", FullWipe.BackupFolder, DateTime.Now)); }
                catch (Exception ex) { FoldersNote.Foreground = Red; FoldersNote.Text = F("Não deu para fazer o backup dos saves, então nada foi apagado: {0}", ex.Message); return; }
            }
            // o truekeys trocou uma DLL do jogo: a do jogo volta antes (a original fica guardada na pasta do jogo)
            if (game is not null)
                try { TrueKeys.Restore(game); }
                catch (Exception ex) { FoldersNote.Foreground = Red; FoldersNote.Text = F("Não deu para devolver a DLL do jogo que o truekeys trocou, então nada foi apagado: {0}", ex.Message); return; }
            var refused = new List<(string Path, string Why)>();
            var targets = new List<string>();
            foreach (var plan in plans)
            {
                FoldersNote.Text = F("Apagando tudo do {0}…", InfoOf(plan.Port).Name);
                if (game is not null)
                {
                    try { ModMenu.Uninstall(plan.Port, game); } catch { /* sem mod menu */ }
                    try { if (ExtraMods.FoldersOf(plan.Port, game) is { } mods) ExtraMods.RemoveAll(mods); } catch { /* sai com a pasta */ }
                }
                refused.AddRange(await FullWipe.DeleteAsync(plan.Paths, game, plan.Roots, plan.Keep, TimeSpan.FromSeconds(1.5)));
                targets.AddRange(plan.Paths);
            }
            if (game is not null) // o mod menu e o co-op na mesma tela: de todos os ports, saem só aqui
            {
                List<string> shared = [ModMenu.ShviDir(game), ModMenu.ZroxDir(game), ModMenu.CoopDir(game)];
                refused.AddRange(await FullWipe.DeleteAsync(shared, game, [], BaseKeep(), TimeSpan.FromSeconds(1.5)));
                targets.AddRange(shared);
            }
            FoldersNote.Text = T("Apagando os caches do Windows e da placa de vídeo…");
            foreach (var dir in SystemCaches.Dirs()) await PortData.ClearAsync(dir); // de todos os jogos: o que estiver em uso fica (não conta como sobra)
            FoldersNote.Text = T("Apagando as configurações, os logs e os downloads do launcher…");
            var mine = Directory.Exists(Settings.Dir)
                ? Directory.EnumerateFileSystemEntries(Settings.Dir).Where(e => !System.IO.Path.GetFileName(e).Equals("settings.json", StringComparison.OrdinalIgnoreCase)).ToList()
                : [];
            mine.Add(LauncherTempDir);
            var keep = new List<string> { SaveDest, SaveBackups.DefaultBackupDir, FullWipe.BackupFolder };
            if (Environment.ProcessPath is { } me) keep.Add(me);
            refused.AddRange(await FullWipe.DeleteAsync(mine, game, [Settings.Dir, LauncherTempDir], keep, TimeSpan.FromSeconds(1.5)));
            targets.AddRange(mine);
            var left = await Task.Run(() => FullWipe.Leftovers(targets.Where(p => !refused.Any(r => FullWipe.Same(r.Path, p)))));
            FullWipe.Fresh(_settings).SaveAndFreeze(); // daqui em diante nada grava as configurações antigas de volta
            FoldersNote.Foreground = left.Count == 0 ? Green : Yellow;
            FoldersNote.Text = left.Count == 0 ? T("Tudo apagado: 0 MB sobrando. Reabrindo…") : T("Apagado, mas sobrou alguma coisa em uso (veja o aviso).");
            ShowWipeResult(T("Recomeçar do zero"), zip, left, refused, restart: true);
            if (left.Count == 0 && refused.Count == 0) { await Task.Delay(4000); RestartLauncher(); }
        }
        catch (Exception ex)
        {
            FoldersNote.Foreground = Red;
            FoldersNote.Text = F("Não deu para apagar: {0}", ex.Message);
        }
        finally
        {
            _foldersBusy = _wiping = false;
            FoldersList.IsEnabled = FoldersSummary.IsEnabled = true;
        }
    }

    // ------------------------------------------------------------------ aviso de port parado

    /// <summary>Na abertura (depois dos outros avisos): o port instalado que mais ocupa e está há 14 dias sem jogar.</summary>
    private async Task MaybeShowUnusedNudgeAsync()
    {
        if (PreviewMode || !HasFolder) return;
        await Task.Delay(TimeSpan.FromSeconds(40));
        if (WipeBlocked() is not null || _wipeCard is not null || DonateNudge.IsVisible || PortWatchNudge.IsVisible) return;
        var game = _settings.GamePath;
        var installed = AllPorts.Select(p => (p, rec: _settings.InstalledFor(game, p))).Where(x => x.rec is not null).ToList();
        if (installed.Count == 0) return;
        var plans = installed.Select(x => (x.p, x.rec, plan: PlanWipe(x.p, allPorts: false))).ToList();
        var candidates = await Task.Run(() => plans.Select(x => new UnusedPorts.Candidate(x.p, x.rec!.When, x.plan.Paths.Sum(FullWipe.SizeOf))).ToList());
        if (UnusedPorts.Pick(candidates, _settings, PortKey, DateTime.Now) is not { } pick || pick.Size <= 0) return;
        if (WipeBlocked() is not null || _wipeCard is not null) return;
        ShowUnusedNudge(pick.Port, UnusedPorts.IdleDays(pick, _settings, DateTime.Now) ?? UnusedPorts.Days, pick.Size);
    }

    private void ShowUnusedNudge(string port, int days, long size)
    {
        var name = InfoOf(port).Name;
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(CardText(F("Você não joga o {0} há {1} dias. Desinstalar e liberar {2}? Os saves vão para um backup antes.", name, days, Size(size))));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        var later = new Button { Classes = { "mk2", "sm" }, Content = T("Agora não") };
        ToolTip.SetTip(later, F("Pergunta de novo daqui a {0} dias", UnusedPorts.SnoozeDays));
        later.Click += (_, _) => { CloseCornerCard(); if (PreviewMode) return; UnusedPorts.Snooze(_settings, port, DateTime.Now); _settings.Save(); };
        var keep = new Button { Classes = { "mk2", "sm" }, Content = T("Manter") };
        ToolTip.SetTip(keep, T("Não pergunta mais deste port"));
        keep.Click += (_, _) => { CloseCornerCard(); if (PreviewMode) return; UnusedPorts.Keep(_settings, port); _settings.Save(); };
        var go = new Button { Classes = { "mk1" }, Content = T("Desinstalar") };
        go.Background = new SolidColorBrush(Color.Parse("#E5484D"));
        go.Click += async (_, _) => { CloseCornerCard(); if (!PreviewMode) await WipePortAsync(port, backup: true); };
        buttons.Children.Add(later);
        buttons.Children.Add(keep);
        buttons.Children.Add(go);
        body.Children.Add(buttons);
        ShowCornerCard(CardShell(T("PORT PARADO"), "#FFD166", body, () =>
        {
            CloseCornerCard();
            if (!PreviewMode) { UnusedPorts.Snooze(_settings, port, DateTime.Now); _settings.Save(); }
        }));
    }

    // ------------------------------------------------------------------ prévias

    internal void DemoWipe(string state)
    {
        SetStatus(T("Tudo certo! Você já está na versão mais recente."), Green);
        Progress.IsVisible = false;
        SetPrimary(T("JOGAR"), PlayIcon, null);
        switch (state)
        {
            case "cardmenuapagar":
                DemoLibrary(true);
                {
                    _demoMenu = true;
                    var menu = MenuShell(WipeConfirm(Larp.Key, new Flyout()));
                    menu.HorizontalAlignment = HorizontalAlignment.Left;
                    menu.VerticalAlignment = VerticalAlignment.Top;
                    menu.Margin = new Thickness(430, 150, 0, 0);
                    ((Grid)((Border)Content!).Child!).Children.Add(menu);
                }
                break;
            case "recomecar":
                _clearArmed = ArmReset;
                _foldersTab = "space";
                OpenFolders();
                FoldersNote.Foreground = Yellow;
                FoldersNote.Text = T("Confira a lista e clique em CONFIRMAR: APAGAR TUDO. Não dá para desfazer.");
                break;
            case "apagadook":
                DemoLibrary(true);
                ShowWipeResult(F("{0} apagado", "VODKA"), "C:\\Users\\Rafa\\Documents\\Launcher do Rafa\\saves-backup-vodka-20261212-2140.zip", [], [], restart: false);
                break;
            case "apagadosobrou":
                DemoLibrary(true);
                ShowWipeResult(F("{0} apagado", "larp"), "C:\\Users\\Rafa\\Documents\\Launcher do Rafa\\saves-backup-larp-20261212-2140.zip",
                    [("C:\\Users\\Rafa\\AppData\\Local\\larp\\cache\\pipeline.bin", 412_090_368), ("C:\\Jogos\\GTA VI\\larp\\Larp\\bin\\nvngx_dlss.dll", 52_428_800)], [], restart: false);
                break;
            case "portparado":
                DemoLibrary(true);
                ShowUnusedNudge(Larp.DilihKey, 23, 8_912_896_000);
                break;
        }
    }
}
