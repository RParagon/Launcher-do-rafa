using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// O "⋯" de cada card da biblioteca: parar ou voltar a atualizar sozinho (fixa a versão instalada, como na tela
/// VERSÕES), escolher a versão, abrir a pasta do port e desinstalar (com confirmação; saves e configurações ficam).
/// </summary>
public partial class MainWindow
{
    private Button BuildCardMenuButton(string port)
    {
        var dots = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M2,0 A2,2 0 1 0 2,4 A2,2 0 1 0 2,0 Z M9,0 A2,2 0 1 0 9,4 A2,2 0 1 0 9,0 Z M16,0 A2,2 0 1 0 16,4 A2,2 0 1 0 16,0 Z"),
            Width = 14, Height = 4, Stretch = Stretch.Uniform, Fill = new SolidColorBrush(Color.Parse("#B3FFFFFF")),
        };
        var b = new Button { Classes = { "win" }, Width = 26, Height = 20, Padding = new Thickness(0), Content = dots, VerticalAlignment = VerticalAlignment.Top };
        ToolTip.SetTip(b, T("Mais opções"));
        b.Click += (_, e) =>
        {
            e.Handled = true; // não deixa o clique chegar no card (que abriria o port)
            OpenCardMenu(b, port, PlacementMode.BottomEdgeAlignedRight);
        };
        return b;
    }

    /// <summary>O menu de opções aberto agora (o "⋯", o botão direito ou o LT do controle) e de onde ele abriu.</summary>
    private Flyout? _cardMenu;
    private Control? _cardMenuAnchor;

    /// <summary>
    /// Abre o menu de opções de um port ao lado de <paramref name="anchor"/>. Um só por vez. O controle anda nele como
    /// numa janela de cima (PadLayer): o direcional escolhe, A confirma, B fecha e a seleção volta para onde estava.
    /// </summary>
    private void OpenCardMenu(Control anchor, string port, PlacementMode place)
    {
        _cardMenu?.Hide();
        var fly = new Flyout { Placement = place, FlyoutPresenterClasses = { "bare" } };
        fly.Content = MenuShell(CardMenu(port, fly));
        fly.Closed += (_, _) => { if (ReferenceEquals(_cardMenu, fly)) _cardMenu = null; };
        _cardMenu = fly;
        _cardMenuAnchor = anchor;
        fly.ShowAt(anchor);
    }

    /// <summary>A moldura do menu: o mesmo fundo escuro, a borda e a sombra das janelas de cima.</summary>
    private static Border MenuShell(Control content) => new()
    {
        Classes = { "menushell" },
        Child = content,
    };

    // ícones de traço (24x24), no lugar dos emojis: a mesma cor do texto de cada linha
    private const string IcoArchive = "M3,4 H21 V8 H3 Z M5,8 V20 H19 V8 M10,12 H14";
    private const string IcoUnarchive = "M5,20 H19 M12,16 V4 M7,9 L12,4 L17,9";
    private const string IcoRemove = "M5,12 H19";
    private const string IcoInstall = "M12,15 L12,3 M7,10 L12,15 L17,10 M21,15 L21,19 A2,2 0 0 1 19,21 L5,21 A2,2 0 0 1 3,19 L3,15";
    private const string IcoOpen = "M5,12 H19 M13,6 L19,12 L13,18";
    private const string IcoPin = "M7,11 V8 A5,5 0 0 1 17,8 V11 M5,11 H19 V21 H5 Z";
    private const string IcoAuto = "M20,12 A8,8 0 1 1 17.5,6.2 M20,4 V9 H15";
    private const string IcoBack = "M9,7 L4,12 L9,17 M4,12 H14 A6,6 0 0 1 14,24";
    private const string IcoVersions = "M12,3 L21,8 L12,13 L3,8 Z M3,12 L12,17 L21,12 M3,16 L12,21 L21,16";
    private const string IcoFolder = "M3,6 H10 L12,8 H21 V19 H3 Z";
    private const string IcoTrash = "M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,21 H17 L18,7 M10,11 V17 M14,11 V17";

    /// <summary>Uma linha do menu: ícone e texto. Os emojis do começo dos textos antigos saem (o ícone fica no lugar).</summary>
    private static Button MenuItem(string text, Action click, string? color = null, string? icon = null)
    {
        var start = 0;
        while (start < text.Length && !char.IsLetterOrDigit(text[start])) start++;
        var fg = new SolidColorBrush(Color.Parse(color ?? "#E6FFFFFF"));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("26,*") };
        if (icon is not null)
            row.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(icon), Width = 14, Height = 14, Stretch = Stretch.Uniform, Stroke = fg, StrokeThickness = 1.6,
                StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Opacity = 0.85,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            });
        var label = new TextBlock { Text = start < text.Length ? text[start..] : text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = fg, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(label, 1);
        row.Children.Add(label);
        var b = new Button { Classes = { "menurow" }, Content = row };
        if (color is not null) b.Classes.Add("danger");
        b.Click += (_, e) => { e.Handled = true; click(); };
        return b;
    }

    private static Border MenuLine() => new() { Height = 1, Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")), Margin = new Thickness(8, 5) };

    /// <summary>O cabeçalho do menu: a capa do port, o nome e o estado dele com a bolinha.</summary>
    private Control MenuHeader(string port, string status, string dotColor)
    {
        var donnie = port is Donnie.Key or Donnie.AmdKey or Larp.AlphaKey or Larp.AlphaAmdKey;
        var thumb = new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(9), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top,
            Child = new Grid
            {
                Children =
                {
                    new Image { Source = donnie ? DonnieCover() ?? Cover() : Cover(), Stretch = Stretch.UniformToFill },
                    new Border { Background = new SolidColorBrush(Color.Parse(PortTileColor(port))) { Opacity = donnie ? 0 : 0.35 } },
                },
            },
        };
        var name = new TextBlock { Text = InfoOf(port).Name, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
        var dot = new Avalonia.Controls.Shapes.Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(Color.Parse(dotColor)), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 6, 0) };
        var line = new TextBlock { Text = status, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A8FFFFFF")), TextWrapping = TextWrapping.Wrap };
        var statusRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { dot, line } };
        Grid.SetColumn(line, 1);
        var texts = new StackPanel { Spacing = 2, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { name, statusRow } };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(8, 6, 8, 8), Children = { thumb, texts } };
        Grid.SetColumn(texts, 1);
        return head;
    }

    private Control CardMenu(string port, Flyout fly)
    {
        var info = InfoOf(port);
        var rec = _demoMenu ? new InstallRecord { Tag = "v3.5" } : HasFolder ? _settings.InstalledFor(_settings.GamePath, port) : null;
        var pinned = _settings.PinnedVersion.GetValueOrDefault(port) is { Length: > 0 } p ? p : null;
        // maquete: o menu direto, sem cabeçalho (Instalar, Página do port, e o lugar na barra); o estado vai na dica
        var box = new StackPanel { Width = 230, Spacing = 1 };
        ToolTip.SetTip(box, rec?.Tag is { Length: > 0 } tag ? (pinned is null ? F("Instalado: {0} · atualiza sozinho", tag) : F("Fixo na {0} · não atualiza sozinho", pinned)) : T("Não instalado nesta pasta do jogo"));
        if (rec is null)
            box.Children.Add(MenuItem(T("Instalar"), async () =>
            {
                fly.Hide(); ShowPortView(); await SwitchVendorAsync(port);
                if (_primaryAction is { } go && PrimaryBtn.IsEnabled) await go(); // o botão do port já é o de instalar
            }, icon: IcoInstall));
        box.Children.Add(MenuItem(T("Página do port"), async () => { fly.Hide(); ShowPortView(); await SwitchVendorAsync(port); }, icon: IcoOpen));
        AddSidebarPlaceItems(box, port, fly);
        var home = PortHomeOf(port);
        if (rec is null)
        {
            // não instalado, mas com dados de antes (saves, cache, configurações): dá para abrir e para apagar
            if (home is null) return box;
            box.Children.Add(MenuLine());
            box.Children.Add(MenuItem(T("Abrir a pasta dos saves e configurações"), () => { fly.Hide(); OpenFolder(home); }, icon: IcoFolder));
            box.Children.Add(MenuItem(T("Apagar tudo do port…"), () => ShowWipeConfirm(port, fly), "#FF5A6E", IcoTrash));
            return box;
        }
        box.Children.Add(MenuLine());
        if (port != "amd" && rec.Tag is { Length: > 0 } installed) // o XEN segue as waves pela tela VERSÕES
            box.Children.Add(pinned is null
                ? MenuItem(F("Parar de atualizar sozinho (ficar na {0})", installed), () => { fly.Hide(); SetPortPin(port, installed); }, icon: IcoPin)
                : MenuItem(T("Voltar a atualizar sozinho"), () => { fly.Hide(); SetPortPin(port, null); }, icon: IcoAuto));
        if (PreviousOf(port) is { Length: > 0 } prev)
            box.Children.Add(MenuItem(F("Voltar para a {0} (a de antes)", prev), async () => { fly.Hide(); await RollbackAsync(port); }, icon: IcoBack));
        box.Children.Add(MenuItem(T("Escolher a versão…"), async () =>
        {
            fly.Hide(); ShowPortView(); await SwitchVendorAsync(port); await OpenVersionsAsync();
        }, icon: IcoVersions));
        if (PortFolderToOpen(port, rec) is { } dir)
            box.Children.Add(MenuItem(T("Abrir a pasta do port"), () => { fly.Hide(); OpenFolder(dir); }, icon: IcoFolder));
        if (home is not null)
            box.Children.Add(MenuItem(T("Abrir a pasta dos saves e configurações"), () => { fly.Hide(); OpenFolder(home); }, icon: IcoFolder));
        if (OperatingSystem.IsWindows() || _demoMenu)
        {
            box.Children.Add(MenuItem(T("Criar atalho na área de trabalho"), () => { fly.Hide(); MakeDesktopShortcut(port); }, icon: IcoOpen));
            box.Children.Add(MenuItem(T("Adicionar à Steam"), async () => { fly.Hide(); await AddPortToSteamAsync(port); }, icon: IcoOpen));
        }
        if (SpaceParts().FirstOrDefault(sp => sp.Port == port) is { CacheDir: { } } part && (_demoMenu || CachesOf(part).Count > 0))
            box.Children.Add(MenuItem(T("Limpar o cache…"), () => { fly.Hide(); OpenClearCacheOf(port); }, icon: IcoTrash));
        box.Children.Add(MenuLine());
        box.Children.Add(MenuItem(T("Desinstalar…"), () =>
        {
            fly.Content = MenuShell(UninstallConfirm(port, fly));
            // pelo controle (ou teclado): a seleção vai para o CANCELAR, e não some com as linhas que saíram
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (fly.Content is Control c && PadTargets(c).FirstOrDefault() is { } first) PadFocus(first); }, Avalonia.Threading.DispatcherPriority.Background);
        }, "#FF9AA5", IcoTrash));
        box.Children.Add(MenuItem(T("Desinstalar e apagar tudo…"), () => ShowWipeConfirm(port, fly), "#FF5A6E", IcoTrash));
        return box;
    }

    /// <summary>Na prévia: o menu como o de um port instalado, com as pastas (que não existem no PC da prévia).</summary>
    private bool _demoMenu;

    /// <summary>
    /// A pasta que o "Abrir a pasta do port" abre: a do programa do port; no Victory NVIDIA (e nos que ficam soltos na
    /// pasta do jogo), a pasta do .exe instalado; sem nenhuma das duas, a pasta do jogo.
    /// </summary>
    private string? PortFolderToOpen(string port, InstallRecord rec)
    {
        if (_demoMenu) return "C:\\Jogos\\GTA VI\\" + port;
        if (!HasFolder) return null;
        if (PortProgramDir(port) is { } dir && Directory.Exists(dir)) return dir;
        if (rec.Exe is { Length: > 0 } exe && System.IO.Path.GetDirectoryName(System.IO.Path.Combine(_settings.GamePath, exe)) is { } exeDir && Directory.Exists(exeDir))
            return exeDir;
        return _settings.GamePath;
    }

    /// <summary>
    /// A pasta de dados do port (saves, configurações, cache), a da PASTAS se a pessoa escolheu outra; null se não existe
    /// ou se é a mesma pasta do programa (o XEN e o VIctory AMD guardam tudo na pasta deles).
    /// </summary>
    private string? PortHomeOf(string port)
    {
        if (_demoMenu) return "C:\\Users\\Rafa\\AppData\\Local\\" + port;
        if (port.Length == 0 || SpaceParts().FirstOrDefault(sp => sp.Port == port)?.Dir is not { } home || !Directory.Exists(home)) return null;
        if (PortProgramDir(port) is { } dir && FullWipe.Same(dir, home)) return null;
        return home;
    }

    private void ShowWipeConfirm(string port, Flyout fly)
    {
        fly.Content = MenuShell(WipeConfirm(port, fly));
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (fly.Content is Control c && PadTargets(c).FirstOrDefault() is { } first) PadFocus(first); }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private Control UninstallConfirm(string port, Flyout fly)
    {
        var box = new StackPanel { Width = 252, Spacing = 10, Margin = new Thickness(6) };
        box.Children.Add(new TextBlock
        {
            Text = F("Desinstalar o {0}? Os saves, o cache e as configurações ficam: se instalar de novo, está tudo lá.", InfoOf(port).Name),
            FontSize = 12, LineHeight = 17, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Classes = { "ghost" }, Content = T("CANCELAR"), Padding = new Thickness(12, 5) };
        cancel.Click += (_, _) => fly.Hide();
        var ok = new Button { Classes = { "ghost" }, Content = T("DESINSTALAR"), Padding = new Thickness(12, 5), Background = new SolidColorBrush(Color.Parse("#55FF2A6D")), BorderBrush = new SolidColorBrush(Color.Parse("#FF2A6D")), Foreground = Brushes.White };
        ok.Click += async (_, _) => { fly.Hide(); await UninstallPortAsync(port); };
        row.Children.Add(cancel);
        row.Children.Add(ok);
        box.Children.Add(row);
        return box;
    }

    private void SetPortPin(string port, string? tag)
    {
        if (tag is null) _settings.PinnedVersion.Remove(port); else _settings.PinnedVersion[port] = tag;
        _settings.Save();
        SetStatus(tag is null ? F("O {0} volta a atualizar sozinho.", InfoOf(port).Name) : F("O {0} fica na {1} e não atualiza sozinho (dá para mudar no ⋯ ou em VERSÕES).", InfoOf(port).Name, tag), Green);
        if (port == PortKey) UpdateVersionRow();
        if (LibraryShown) BuildLibrary();
    }

    /// <summary>A pasta do programa do port dentro da pasta do jogo (null no Victory NVIDIA, que fica solto na pasta do jogo).</summary>
    private string? PortProgramDir(string port)
    {
        if (!HasFolder) return null;
        var game = _settings.GamePath;
        return port switch
        {
            "amd" => Xen.Dir(game),
            "sixmoon" => System.IO.Path.Combine(game, "sixmoon"),
            Donnie.Key => System.IO.Path.Combine(game, Donnie.Folder),
            Darner.Key => System.IO.Path.Combine(game, Darner.Folder),
            "coolfox" => System.IO.Path.Combine(game, CoolFox.Folder),
            "foxhound" => Foxhound.InstallDir(game),
            "vamd" => System.IO.Path.Combine(game, VictoryAmd.Folder),
            Donnie.AmdKey => System.IO.Path.Combine(game, Donnie.AmdFolder),
            "mandy" => System.IO.Path.Combine(game, Mandy.Folder),
            JaxeNvidia.Key => System.IO.Path.Combine(game, JaxeNvidia.Folder),
            "scarlett" => System.IO.Path.Combine(game, Scarlett.Folder),
            "revictory" => System.IO.Path.Combine(game, ReVictory.Folder),
            OldWolf.Key => System.IO.Path.Combine(game, OldWolf.Folder),
            Belobug.Key => System.IO.Path.Combine(game, Belobug.Folder),
            Revive.Key => System.IO.Path.Combine(game, Revive.Folder),
            Bogdy.Key => System.IO.Path.Combine(game, Bogdy.Folder),
            _ when Larp.Is(port) => System.IO.Path.Combine(game, Larp.Of(port).Folder),
            SandBar.Key => System.IO.Path.Combine(game, SandBar.Folder),
            MiniVi.Key => System.IO.Path.Combine(game, MiniVi.Folder),
            Turing.Key => System.IO.Path.Combine(game, Turing.Folder),
            Leila.Key => System.IO.Path.Combine(game, Leila.Folder),
            Whiplash.AmdKey or Whiplash.NvidiaKey => System.IO.Path.Combine(game, Whiplash.Folder(port)),
            _ => null,
        };
    }

    /// <summary>
    /// Tira o programa do port da pasta do jogo: a pasta dele (ou, no Victory NVIDIA, só o .exe instalado) e o
    /// carregador do mod menu. Saves, cache e configurações ficam (estão nas pastas de dados de cada port).
    /// </summary>
    private async Task UninstallPortAsync(string port)
    {
        if (!HasFolder) return;
        if (SaveBackups.GameRunning()) { SetStatus(T("Feche o jogo antes."), Yellow); return; }
        if (UpdateBusy) { WarnWhileBusy(T("Espere terminar o que está rodando.")); return; }
        var game = System.IO.Path.GetFullPath(_settings.GamePath).TrimEnd('\\', '/');
        var rec = _settings.InstalledFor(game, port);
        try
        {
            try { ModMenu.Uninstall(port, game); } catch { /* sem mod menu */ }
            // os mods da página MODS: os do Darner ficam na pasta de dados dele, que não é apagada aqui
            if (ExtraMods.FoldersOf(port, game) is { } modFolders)
                ExtraMods.RemoveAll(modFolders);
            await Task.Run(() =>
            {
                if (PortProgramDir(port) is { } dir)
                {
                    var full = System.IO.Path.GetFullPath(dir).TrimEnd('\\', '/');
                    // só uma pasta de dentro da pasta do jogo, nunca a própria
                    if (!full.StartsWith(game + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(T("A pasta do port não está dentro da pasta do jogo."));
                    if (!Directory.Exists(full)) { }
                    else if (port is "amd" or "vamd" or Donnie.AmdKey or JaxeNvidia.Key)
                    {
                        // o XEN e o VIctory AMD guardam saves, cache, logs e opções dentro da própria pasta: só o programa sai
                        // (o jaxe NVIDIA, os saves e o arquivo do F1)
                        Func<string, bool> keep = port == "amd" ? Xen.KeepOnUpdate : port == JaxeNvidia.Key ? JaxeNvidia.KeepOnUninstall : VictoryAmd.KeepOnUninstall;
                        foreach (var entry in Directory.EnumerateFileSystemEntries(full).ToList())
                        {
                            if (keep(System.IO.Path.GetFileName(entry))) continue;
                            if (Directory.Exists(entry)) Directory.Delete(entry, true); else File.Delete(entry);
                        }
                    }
                    else Directory.Delete(full, true);
                }
                else if (rec?.Exe is { Length: > 0 } exe)
                {
                    var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(game, exe));
                    if (file.StartsWith(game, StringComparison.OrdinalIgnoreCase) && File.Exists(file)
                        && System.IO.Path.GetFileName(file).StartsWith("victory", StringComparison.OrdinalIgnoreCase))
                        File.Delete(file);
                }
            });
            _settings.RemoveInstalled(game, port);
            _settings.PinnedVersion.Remove(port);
            _settings.WantedPorts.Remove(port); // desinstalou: não fica no menu por ter sido marcado na escolha
            _settings.Save();
            ApplySidebarVendor(); // desinstalado: sai da lista da barra lateral
            SetStatus(F("{0} desinstalado. Os saves e as configurações ficaram.", InfoOf(port).Name), Green);
            if (port == PortKey) { RefreshPath(); await CheckAndUpdateAsync(); }
            if (LibraryShown) { BuildLibrary(); RefreshContinue(); }
        }
        catch (Exception ex) { SetStatus(F("Não deu para desinstalar: {0}", ex.Message), Red); }
    }
}
