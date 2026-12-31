using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace LauncherDoRafa;

/// <summary>A página MODS: os mods de outros autores para os ports com carregador de mods, com um clique (veja ExtraMods).</summary>
public partial class MainWindow
{
    private string? _extraModsPort;
    private bool _extraModsBusy;
    /// <summary>A versão mais nova de cada mod, vista nesta vez que o launcher abriu ("mod|port" → tag).</summary>
    private readonly Dictionary<string, string> _extraModsLatest = [];

    private void InitExtraMods()
    {
        NavExtraModsBtn.Click += (_, _) => OpenPage(ExtraModsOverlay, OpenExtraMods);
        CoopMenyooBtn.Click += (_, _) => OpenPage(ExtraModsOverlay, OpenExtraMods);
        ExtraModsPortBox.SelectionChanged += (_, _) =>
        {
            if (_extraModsFilling || ExtraModsPortBox.SelectedItem is not ComboBoxItem { Tag: string p } || p == _extraModsPort) return;
            _extraModsPort = p; ExtraModsNote.Text = "";
            // depois do clique, e não dentro dele (como no seletor de Saves): o RefreshExtraMods refaz a lista desta
            // ComboBox, e limpar a lista no meio da própria seleção derrubava o launcher (ArgumentOutOfRangeException
            // em SelectedItems, 131 PCs no painel em 3 dias, na 3.1.35 a 4.0.0)
            Avalonia.Threading.Dispatcher.UIThread.Post(RefreshExtraMods);
            _ = CheckExtraModsAsync(p);
        };
        ExtraModsNoneBtn.Click += (_, _) => { if (_extraModsPort is { } p) _ = ApplyModSetAsync(p, [], T("SEM MODS")); };
        ExtraModsImportBtn.Click += (_, _) => { if (_extraModsPort is { } p) _ = ImportExtraModAsync(p); };
        InitModDetail();
    }

    private ExtraMods.Folders? ExtraModsFolders(string port) =>
        PreviewMode ? (_demoModsNoFolder ? null : new ExtraMods.Folders("", "", "")) : HasFolder ? ExtraMods.FoldersOf(port, _settings.GamePath) : null;

    /// <summary>O mod aparece na página MODS deste port? O sixm só depois do lançamento dos SERVIDORES (chega com a IA).</summary>
    private bool ExtraModShown(ExtraMods.Mod mod, string port, Dictionary<string, ExtraMods.ModRecord>? have = null) => mod.On(port)
        && (!mod.IsGone(port) || have?.ContainsKey(mod.Id) == true) && (mod.Id != Sixm.ModId || ServersUnlocked);

    private bool _extraModsFilling;
    /// <summary>Prévia: a página MODS sem nenhum port com carregador de mods instalado.</summary>
    private bool _demoModsNoFolder;
    /// <summary>O aviso com o botão do catálogo (sem pasta), em cima da grade: sai a cada RefreshExtraMods.</summary>
    private Control? _modsCatalogBar;
    private bool _trueKeysPortsOpen;

    private void OpenExtraMods()
    {
        if (!_extraModsBusy) ExtraModsNote.Text = "";
        var ports = ExtraMods.Ports.Where(p => ExtraModsFolders(p) is not null).ToList();
        if (!_extraModsBusy) _extraModsPort = ports.Contains(PortKey) ? PortKey : _extraModsPort is { } p && ports.Contains(p) ? p : ports.FirstOrDefault();
        RefreshExtraMods();
        ExtraModsOverlay.IsVisible = true;
        _ = CheckTrueKeysAsync();
        if (_extraModsPort is { } port) _ = CheckExtraModsAsync(port);
    }

    /// <summary>Quando o JOGAR conferiu os mods de cada port pela última vez (no máximo uma vez a cada 3 horas).</summary>
    private readonly Dictionary<string, DateTime> _modsCheckedAt = [];

    /// <summary>
    /// O JOGAR atualiza sozinho os mods da página MODS instalados e ligados neste port (pedido do Rafa: o sixm e os outros
    /// sempre na versão nova), antes de o jogo abrir: com ele aberto, os arquivos ficam presos. Os que outros precisam (o
    /// VISE) vão primeiro. Sem internet, ou com erro num mod, fica a versão que estava e o jogo abre do mesmo jeito; a troca
    /// em si é a do ATUALIZAR (ExtraMods.Install: baixa, confere o SHA-256 e extrai o pacote inteiro antes de mexer no que está
    /// instalado; o jogo fechado garante que nenhum arquivo esteja preso na troca).
    /// </summary>
    private async Task AutoUpdateModsAsync()
    {
        if (PreviewMode) return;
        var port = PortKey;
        if (!ExtraMods.Supported(port) || ExtraModsFolders(port) is not { } f) return;
        if (_modsCheckedAt.TryGetValue(port, out var at) && DateTime.UtcNow - at < TimeSpan.FromHours(3)) return;
        Dictionary<string, ExtraMods.ModRecord> have;
        try { have = ExtraMods.Installed(f); }
        catch { return; }
        var mods = ExtraMods.All.Where(m => m.On(port) && have.TryGetValue(m.Id, out var r) && !r.Off
            && m.Id != WebShooters.ModId).OrderBy(m => m.Needs.Length > 0).ToList(); // ele remonta 4,4 GB: só pelo ATUALIZAR
        if (mods.Count == 0) return;
        _modsCheckedAt[port] = DateTime.UtcNow;
        var updated = new List<string>();
        foreach (var mod in mods)
        {
            try
            {
                // procurar a versão nova não segura o JOGAR mais que uns segundos por mod (o GitHub fora do ar, internet lenta)
                using var look = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                look.CancelAfter(TimeSpan.FromSeconds(8));
                if (await ExtraMods.LatestAsync(mod, port, look.Token) is not { } latest) continue;
                _extraModsLatest[mod.Id + "|" + port] = latest.Tag;
                if (latest.Tag == have[mod.Id].Version) continue;
                SetBusy(F("Atualizando o mod {0} para a {1}...", mod.Name, latest.Tag), true);
                using var get = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                get.CancelAfter(TimeSpan.FromMinutes(3));
                await ExtraMods.DownloadAndInstallAsync(mod, port, f, null, get.Token);
                updated.Add($"{mod.Name} {latest.Tag}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !_cts.IsCancellationRequested)
            {
                System.Diagnostics.Debug.WriteLine($"mods: o {mod.Name} ficou na versão de antes: {ex.Message}");
            }
        }
        if (updated.Count > 0) SetBusy(F("Mods atualizados: {0}. Abrindo o jogo...", string.Join(", ", updated)), true);
    }

    /// <summary>Procura a versão mais nova de cada mod (uma vez por abertura do launcher), para oferecer ATUALIZAR.</summary>
    private async Task CheckExtraModsAsync(string port)
    {
        if (PreviewMode) return;
        var found = false;
        foreach (var mod in ExtraMods.All.Where(m => ExtraModShown(m, port) && !_extraModsLatest.ContainsKey(m.Id + "|" + port)))
        {
            try
            {
                if (await ExtraMods.LatestAsync(mod, port, _cts.Token) is not { } latest) continue;
                _extraModsLatest[mod.Id + "|" + port] = latest.Tag;
                found = true;
            }
            catch { /* sem internet: o INSTALAR tenta de novo e diz o erro */ }
        }
        if (found && ExtraModsOverlay.IsVisible && !_extraModsBusy) RefreshExtraMods();
    }

    private void RefreshExtraMods()
    {
        if (_modsCatalogBar is { Parent: Panel old }) old.Children.Remove(_modsCatalogBar);
        _modsCatalogBar = null;
        ExtraModsPortBox.IsVisible = true;
        _extraModsFilling = true;
        ExtraModsPortBox.Items.Clear();
        _extraModsFilling = false;
        ExtraModsNoneBtn.IsVisible = false;
        ExtraModsList.Children.Clear();
        ExtraModsGrid.Children.Clear();
        _modsTiles.Clear();
        ExtraModsCats.Children.Clear();
        ExtraModsTabs.Children.Clear();
        ExtraModsImportBtn.IsEnabled = false;
        if (PreviewMode || OperatingSystem.IsWindows()) AddModTile(TrueKeysTile(), "truekeys"); // vale para quase todos os ports
        if (CoopHereTile() is { } coopTile) AddModTile(coopTile, "coop"); // o co-op na mesma tela, pelo Carregador do Rafa
        var ports = ExtraMods.Ports.Where(p => ExtraModsFolders(p) is not null).ToList();
        // o port aberto não carrega mods de fora: dizer com todas as letras (antes a página só mostrava outro port, sem explicar)
        ExtraModsPortNote.Text = ExtraMods.Supported(PortKey) ? ""
            : F("O {0} não carrega mods de outros autores: ele não tem carregador de mods. Estes funcionam em outro port, como o {1}.",
                PortName(PortKey), PortName(ExtraMods.Suggest(ports, PortVendor == "amd")));
        if (_extraModsPort is not { } port || ExtraModsFolders(port) is not { } folders)
        {
            ShowModsCatalog(ports);
            FillModsGrid();
            return;
        }
        // o seletor de port (eram dez botões em duas linhas)
        _extraModsFilling = true;
        ExtraModsPortBox.IsEnabled = !_extraModsBusy;
        foreach (var p in ports)
        {
            var item = new ComboBoxItem { Content = PortName(p), Tag = p, FontSize = 12 };
            ExtraModsPortBox.Items.Add(item);
            if (p == port) ExtraModsPortBox.SelectedItem = item;
        }
        _extraModsFilling = false;
        Dictionary<string, ExtraMods.ModRecord> have;
        if (PreviewMode)
            have = new Dictionary<string, ExtraMods.ModRecord> { ["kerosene"] = new() { Version = "v0.9.2-alpha" }, ["vise"] = new() { Version = "v0.5.0", Off = true } }
                .Where(h => ExtraMods.All.Any(m => m.Id == h.Key && m.On(port))).ToDictionary(); // a prévia só com o que cabe no port
        else
            try { have = ExtraMods.Installed(folders); }
            catch (Exception ex) { ExtraModsNote.Foreground = Red; ExtraModsNote.Text = ex.Message; return; }
        ExtraModsImportBtn.IsEnabled = !_extraModsBusy;
        if (have.Count > 0) ModProfileTabs(port, have);
        foreach (var mod in ExtraMods.All.Where(m => ExtraModShown(m, port, have))) AddModTile(ExtraModTile(mod, port, folders, have), mod.Id);
        var imported = PreviewMode ? new() { ["import:meu-mod"] = new() { Version = "v1.0", Name = "Meu-Mod" } }
            : have.Where(h => ExtraMods.IsImported(h.Key)).ToDictionary();
        foreach (var (id, record) in imported) AddModTile(ImportedTile(id, record, port), id);
        FillModsGrid();
        RefreshModDetail(port, folders, have);
    }

    // ------------------------------------------------------------------ as categorias (abas como as do PortWatch)

    /// <summary>A categoria aberta ("" = Todos). Fica a mesma ao trocar de port e ao voltar à página.</summary>
    private string _extraModsCat = "";
    /// <summary>Os cartões desta vez, com as categorias de cada um (a grade mostra só os da categoria aberta).</summary>
    private readonly List<(Control Tile, string[] Cats)> _modsTiles = [];

    private void AddModTile(Control tile, string id) => _modsTiles.Add((tile, ExtraMods.CategoriesOf(id)));

    /// <summary>As abas (Todos e as categorias que têm algum mod, cada uma com quantos tem) e a grade da aberta.</summary>
    private void FillModsGrid()
    {
        ExtraModsCats.Children.Clear();
        ExtraModsGrid.Children.Clear();
        var shown = ExtraMods.Categories.Where(c => _modsTiles.Any(t => t.Cats.Contains(c.Key))).ToList();
        if (_extraModsCat.Length > 0 && shown.All(c => c.Key != _extraModsCat)) _extraModsCat = "";
        void Tab(string key, string label, int count, string tip)
        {
            var b = new Button
            {
                Classes = { "libfilter" }, Margin = new Thickness(0, 0, 6, 6),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = count.ToString(CultureInfo.InvariantCulture), FontWeight = FontWeight.Bold, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            };
            b.Classes.Set("selected", _extraModsCat == key);
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => { _extraModsCat = key; FillModsGrid(); };
            ExtraModsCats.Children.Add(b);
        }
        if (shown.Count > 1)
        {
            Tab("", T("Todos"), _modsTiles.Count, T("Todos os mods deste port"));
            foreach (var (key, label, blurb) in shown) Tab(key, T(label), _modsTiles.Count(t => t.Cats.Contains(key)), T(blurb));
        }
        foreach (var (tile, cats) in _modsTiles)
            if (_extraModsCat.Length == 0 || cats.Contains(_extraModsCat))
            {
                if (tile.Parent is Panel old) old.Children.Remove(tile);
                ExtraModsGrid.Children.Add(tile);
            }
    }

    /// <summary>
    /// Sem a pasta do jogo (ou sem nenhum port com carregador de mods instalado): os mods aparecem do mesmo jeito, para
    /// conhecer, com um aviso e o botão do que falta (pedido do Rafa, 13/12: "os mods não aparecem sem selecionar a pasta
    /// do jogo"). Antes a página mostrava só uma frase. Ligar um cartão aqui diz o que falta, sem instalar nada.
    /// </summary>
    private void ShowModsCatalog(List<string> withFolder)
    {
        // o port aberto, se ele carrega mods; senão um que carregue, da marca da placa
        var port = ExtraMods.Supported(PortKey) ? PortKey : ExtraMods.Suggest(withFolder, PortVendor == "amd");
        var name = PortName(port);
        var need = !HasFolder
            ? T("Escolha a pasta do jogo para instalar os mods. Dá para conhecer todos aqui antes.")
            : F("Instale o {0} para instalar os mods dele. Dá para conhecer todos aqui antes.", name);
        var go = new Button { Content = !HasFolder ? T("ESCOLHER A PASTA") : F("INSTALAR O {0}", name.ToUpper(Tr.Culture)), VerticalAlignment = VerticalAlignment.Center };
        go.Classes.Add("mk1");
        go.Click += async (_, _) =>
        {
            if (!HasFolder) { await PickFolderAsync(); if (ExtraModsOverlay.IsVisible) OpenExtraMods(); return; }
            ExtraModsOverlay.IsVisible = false;
            ShowPortView();
            await SwitchVendorAsync(port);
        };
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 4, 0, 0) };
        bar.Children.Add(new TextBlock { Text = need, FontSize = 11.5, Foreground = Yellow, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        Grid.SetColumn(go, 1);
        bar.Children.Add(go);
        // em cima da grade, no lugar do seletor de port (que fica vazio sem port com carregador)
        if (ExtraModsGrid.Parent is Panel host) { host.Children.Insert(host.Children.IndexOf(ExtraModsGrid), bar); _modsCatalogBar = bar; }
        else ExtraModsList.Children.Add(bar);
        bar.Margin = new Thickness(2, 0, 10, 12);
        ExtraModsPortBox.IsVisible = false;
        foreach (var mod in ExtraMods.All.Where(m => ExtraModShown(m, port)))
        {
            var latest = _extraModsLatest.GetValueOrDefault(mod.Id + "|" + port);
            AddModTile(ModTile(mod.Name, FirstClause(T(mod.Summary)), mod.Author + (latest is { Length: > 0 } ? " · " + latest : ""),
                T("não instalado"), "n", false,
                _ => { ExtraModsNote.Foreground = Yellow; ExtraModsNote.Text = F("Para ligar o {0}: {1}", mod.Name, need); RefreshExtraMods(); },
                null, PortArtCount + 8 + _modsTiles.Count * 3, open: () => OpenModDetail(mod, port, null, []), fresh: IsNewMod(mod.Id)), mod.Id);
        }
    }

    // ------------------------------------------------------------------ os cartões da grade (maquete)

    private static string FirstClause(string text)
    {
        var cut = text.IndexOfAny(['.', ':']);
        return cut > 0 ? text[..cut] : text;
    }

    /// <summary>
    /// Um cartão de mod da maquete: a faixa de arte com o nome em Bebas, a frase curta, o autor e a versão, e embaixo a
    /// pílula (ligado / desligado) com a chave. Clicar na arte abre os detalhes (o cartão antigo, com tudo).
    /// </summary>
    private Control ModTile(string title, string summary, string sub, string pill, string pillKind, bool? on, Action<bool>? toggle, Control? details, int art, string? tip = null, Action? open = null, bool fresh = false)
    {
        var banner = new Grid { Height = 76 };
        banner.Children.Add(new Image { Source = ArtThumbAt(art, 360), Stretch = Stretch.UniformToFill }); // faixa de 76 px: a arte inteira (1280) pesava ~4 MB por cartão
        banner.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#66000000")) });
        banner.Children.Add(new TextBlock
        {
            Text = title.ToUpper(Tr.Culture), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 28, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 4, 8, 0),
            Effect = new DropShadowEffect { BlurRadius = 10, OffsetX = 0, OffsetY = 2, Color = Colors.Black, Opacity = 0.8 },
        });
        if (fresh)
            banner.Children.Add(new Border
            {
                Background = Pink, CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2), Margin = new Thickness(8, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = T("NOVO"), FontSize = 9, FontWeight = FontWeight.ExtraBold, LetterSpacing = 0.6, Foreground = Brushes.White },
            });
        var texts = new StackPanel
        {
            Margin = new Thickness(10, 8, 10, 0), Spacing = 1,
            Children =
            {
                new TextBlock { Text = summary, FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = sub, FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        // o porquê de não dar para ligar fica no próprio cartão (antes só dizia "não combina")
        if (tip is not null)
            texts.Children.Add(new TextBlock { Text = "⚠ " + tip, FontSize = 10, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#FFD166")), TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) });
        var top = new Button
        {
            Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Content = new StackPanel { Children = { banner, texts } },
        };
        top.Classes.Add("plain");
        if (open is not null) top.Click += (_, _) => open();
        else if (details is not null)
            top.Flyout = new Flyout { Placement = PlacementMode.RightEdgeAlignedTop, Content = new Border { Width = 360, Child = details } };
        ToolTip.SetTip(top, tip ?? T("Clique para ver os detalhes"));
        var (bg, fg) = pillKind switch { "ok" => ("#243DDC97", "#7CF0BE"), "y" => ("#24FFD166", "#FFD166"), "r" => ("#2BFF2A6D", "#FF8AB0"), _ => ("#14FFFFFF", "#D7D0E3") };
        var foot = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(10, 8, 10, 10) };
        foot.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse(bg)), CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = pill, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(fg)) },
        });
        if (on is { } isOn)
        {
            var sw = new ToggleSwitch { Classes = { "modtoggle" }, OnContent = "", OffContent = "", MinWidth = 0, IsChecked = isOn, IsEnabled = toggle is not null && !_extraModsBusy, VerticalAlignment = VerticalAlignment.Center };
            sw.IsCheckedChanged += (_, _) => { if (sw.IsChecked != isOn) toggle?.Invoke(sw.IsChecked == true); };
            Grid.SetColumn(sw, 1);
            foot.Children.Add(sw);
        }
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#B80E0A14")), BorderBrush = new SolidColorBrush(Color.Parse(on == true ? "#4D3DDC97" : "#17FFFFFF")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), ClipToBounds = true, Margin = new Thickness(0, 0, 10, 10), VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel { Children = { top, foot } },
        };
    }

    /// <summary>
    /// O co-op na mesma tela (4 Players Co-op, do vyksav) no port aberto, também aqui: liga pelo Carregador do Rafa, no lugar
    /// do mod menu (ModMenu.EngineCoop4). Ligar escolhe o co-op no MOD MENU e liga a chavinha; desligar só desliga a chavinha.
    /// null = o port não tem o carregador (ou é o próprio 4 Players Co-op).
    /// </summary>
    private Control? CoopHereTile()
    {
        if (!PreviewMode && (!ModMenu.Supported(PortKey) || PortKey == Larp.Coop4Key)) return null;
        var on = !PreviewMode && ModMenuEngine == ModMenu.EngineCoop4 && _settings.ModMenuOn;
        return ModTile(T("Co-op na mesma tela"), F("2 a 4 controles no {0}", PortName(PortKey)), "vyksav · 4 Players Co-op",
            on ? T("ligado") : T("desligado"), on ? "ok" : "n", on, v =>
            {
                if (v) SetModEngine(ModMenu.EngineCoop4);
                ModToggle.IsChecked = v;
                ExtraModsNote.Foreground = Green;
                ExtraModsNote.Text = v ? T("Co-op na mesma tela escolhido. Ligue os controles e a chavinha e clique em JOGAR: cada controle a mais vira um personagem.")
                                       : T("Co-op na mesma tela desligado: o JOGAR abre sem ele.");
                RefreshExtraMods();
            }, null, PortArtCount + 5);
    }

    private Control TrueKeysTile()
    {
        var on = PreviewMode || _settings.TrueKeys.Length > 0;
        var version = PreviewMode ? "v0.1.8" : on ? _settings.TrueKeysTag : _trueKeysLatest;
        return ModTile("TrueKeys", T("Mouse e teclado de verdade"), TrueKeys.Owner + (version is { Length: > 0 } ? " · " + version : ""),
            on ? T("ligado") : T("desligado"), on ? "ok" : "n", on, v => _ = ChangeTrueKeysAsync(v), TrueKeysCard(), PortArtCount + 2);
    }

    /// <summary>O selo NOVO: um mod da leva mais nova que a pessoa ainda não abriu nem instalou.</summary>
    private bool IsNewMod(string id) => ExtraMods.NewBatch.Contains(id) && !_settings.SeenNew.Contains("mod:" + id);

    /// <summary>Abriu os detalhes ou ligou: o selo sai.</summary>
    private void SawMod(string id)
    {
        if (PreviewMode || !IsNewMod(id)) return;
        _settings.SeenNew.Add("mod:" + id);
        _settings.Save();
        Avalonia.Threading.Dispatcher.UIThread.Post(RefreshExtraMods, Avalonia.Threading.DispatcherPriority.Background);
    }

    private Control ExtraModTile(ExtraMods.Mod mod, string port, ExtraMods.Folders folders, Dictionary<string, ExtraMods.ModRecord> have)
    {
        have.TryGetValue(mod.Id, out var record);
        var latest = PreviewMode ? "v0.10.0-alpha" : _extraModsLatest.GetValueOrDefault(mod.Id + "|" + port);
        var off = record is { Off: true };
        var broken = record is not null && !off && !PreviewMode && !ExtraMods.Complete(mod, port, folders);
        var newer = record is not null && latest is not null && latest != record.Version;
        var blocker = ExtraMods.All.FirstOrDefault(m => mod.Conflicts.Contains(m.Id) && have.TryGetValue(m.Id, out var other) && !other.Off);
        var missing = ExtraMods.All.FirstOrDefault(m => mod.Needs.Contains(m.Id) && !have.ContainsKey(m.Id));
        var (pill, kind) = broken ? (T("faltam arquivos"), "r")
            : record is null ? (blocker is not null || missing is not null ? T("não combina") : T("não instalado"), blocker is not null || missing is not null ? "y" : "n")
            : off ? (T("desligado"), "n")
            : newer ? (T("atualizar"), "y")
            : (T("ligado"), "ok");
        var why = blocker is not null ? F("Não funciona junto com o {0}: remova ele antes.", blocker.Name)
            : missing is not null ? F("Precisa do {0}: instale ele antes, nesta mesma página.", missing.Name) : null;
        Action<bool>? toggle = record is null
            ? (why is null ? v => { if (v) _ = ChangeExtraModAsync(mod, port, install: true); }
                : _ => { ExtraModsNote.Foreground = Yellow; ExtraModsNote.Text = F("Não deu para ligar o {0}. {1}", mod.Name, why); RefreshExtraMods(); })
            : v => _ = ToggleExtraModAsync(mod.Id, mod.Name, port, v);
        var version = record?.Version ?? latest;
        return ModTile(mod.Name, FirstClause(T(mod.Summary)), mod.Author + (version is { Length: > 0 } ? " · " + version : ""), pill, kind,
            record is not null && !off, toggle, null, PortArtCount + 8 + _modsTiles.Count * 3,
            why, open: () => OpenModDetail(mod, port, folders, have), fresh: IsNewMod(mod.Id));
    }

    private Control ImportedTile(string id, ExtraMods.ModRecord record, string port)
    {
        var name = record.Name ?? id;
        var remove = new Button { Content = T("Remover"), IsEnabled = !_extraModsBusy, Margin = new Thickness(10) };
        remove.Classes.Add("mk2"); remove.Classes.Add("sm");
        remove.Click += (_, _) => _ = ChangeExtraModAsync(ExtraMods.Imported(id, record), port, install: false);
        return ModTile(name, T("Importado por você"), T("importado") + (record.Version is { Length: > 0 } v && v != "importado" ? " · " + v : ""),
            record.Off ? T("desligado") : T("ligado"), record.Off ? "n" : "ok", !record.Off, v => _ = ToggleExtraModAsync(id, name, port, v), remove,
            PortArtCount + 30 + _modsTiles.Count * 2);
    }

    /// <summary>
    /// Os perfis viram as abas do cabeçalho (maquete: Sem mods, Todos, História, Zoeira); o "+" salva os ligados agora
    /// como um perfil novo, e o botão direito numa aba apaga o perfil.
    /// </summary>
    private void ModProfileTabs(string port, Dictionary<string, ExtraMods.ModRecord> have)
    {
        var onNow = have.Where(h => !h.Value.Off).Select(h => h.Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
        bool Same(IEnumerable<string> ids) => ids.Where(have.ContainsKey).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(onNow);
        var profiles = PreviewMode ? [new ModProfile { Name = "História", On = ["kerosene"] }, new ModProfile { Name = "Zoeira", On = ["vise"] }]
            : _settings.ModProfiles.GetValueOrDefault(port) ?? [];
        Button Tab(string label, bool selected, Action click)
        {
            var b = new Button { Classes = { "libfilter" }, Content = label, IsEnabled = !_extraModsBusy };
            b.Classes.Set("selected", selected);
            b.Click += (_, _) => click();
            ExtraModsTabs.Children.Add(b);
            return b;
        }
        ToolTip.SetTip(Tab(T("Sem mods"), onNow.Count == 0, () => _ = ApplyModSetAsync(port, [], T("SEM MODS"))),
            T("Desliga todos os mods deste port com um clique, sem remover. Caiu? Jogue uma vez assim para saber se era um mod."));
        Tab(T("Todos"), onNow.Count == have.Count && onNow.Count > 0, () => _ = ApplyModSetAsync(port, have.Keys.ToList(), T("TODOS LIGADOS")));
        foreach (var profile in profiles)
        {
            var tab = Tab(profile.Name, Same(profile.On) && onNow.Count > 0 && onNow.Count < have.Count, () => _ = ApplyModSetAsync(port, profile.On, profile.Name));
            ToolTip.SetTip(tab, string.Join(", ", profile.On.Where(have.ContainsKey).Select(id => ExtraMods.All.FirstOrDefault(m => m.Id == id)?.Name ?? have[id].Name ?? id))
                                + "\n" + T("Botão direito: apagar o perfil"));
            var del = new MenuItem { Header = F("Apagar o perfil {0} (os mods continuam como estão)", profile.Name) };
            del.Click += (_, _) =>
            {
                if (PreviewMode) return;
                _settings.ModProfiles.GetValueOrDefault(port)?.Remove(profile);
                _settings.Save();
                RefreshExtraMods();
            };
            tab.ContextMenu = new ContextMenu { Items = { del } };
        }
        // o "+": salvar os ligados agora como perfil
        var name = new TextBox { Watermark = T("Nome do perfil (ex.: História)"), FontSize = 11.5, MaxLength = 24, Width = 220 };
        var save = new Button { Content = T("Salvar os ligados"), Margin = new Thickness(8, 0, 0, 0) };
        save.Classes.Add("mk1");
        var add = Tab("+", false, () => { });
        ToolTip.SetTip(add, F("{0} de {1} mods ligados. Um perfil guarda quais ficam ligados: troque com um clique, sem reinstalar.", onNow.Count, have.Count));
        var fly = new Flyout { Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4), Children = { name, save } } };
        add.Flyout = fly;
        save.Click += (_, _) =>
        {
            if (PreviewMode) return;
            var text = (name.Text ?? "").Trim();
            if (text.Length == 0) { ExtraModsNote.Foreground = Yellow; ExtraModsNote.Text = T("Escreva um nome para o perfil."); return; }
            if (!_settings.ModProfiles.TryGetValue(port, out var list)) _settings.ModProfiles[port] = list = [];
            list.RemoveAll(p => p.Name.Equals(text, StringComparison.OrdinalIgnoreCase)); // mesmo nome: troca
            if (list.Count >= 8) { ExtraModsNote.Foreground = Yellow; ExtraModsNote.Text = T("Já são 8 perfis neste port. Apague um antes."); return; }
            list.Add(new ModProfile { Name = text, On = onNow });
            _settings.Save();
            fly.Hide();
            ExtraModsNote.Foreground = Green;
            ExtraModsNote.Text = F("✓ Perfil {0} salvo com {1} mods ligados.", text, onNow.Count);
            RefreshExtraMods();
        };
    }

    /// <summary>IMPORTAR MOD: um mod que não está na lista, de um arquivo do PC; e os já importados, com REMOVER.</summary>
    private Border ImportCard(string port, ExtraMods.Folders folders, Dictionary<string, ExtraMods.ModRecord> have)
    {
        var soft = new SolidColorBrush(Color.Parse("#A6FFFFFF"));
        TextBlock Line(string text, IBrush brush, double size = 11) => new() { Text = text, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap };
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = T("Importar um mod"), FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        var how = Line(T("Escolha o arquivo do mod que você baixou. O launcher guarda o seu save antes de instalar."), new SolidColorBrush(Color.Parse("#D5CFE2")), 12);
        ToolTip.SetTip(how, F("Escolha o .zip que você baixou (ou o .asi, .dll ou .luau): o launcher põe cada arquivo na pasta certa do {0} e anota tudo para o REMOVER.", PortName(port)) + "\n\n"
            + T("Só importe mods de quem você confia: eles rodam dentro do jogo. Programas e instaladores do mod (.exe, .cmd) ficam de fora."));
        text.Children.Add(how);
        var imported = PreviewMode ? new() { ["import:meu-mod"] = new() { Version = "importado", Name = "Meu-Mod-1.0" } }
            : have.Where(h => ExtraMods.IsImported(h.Key)).ToDictionary();
        var buttons = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), MinWidth = 110 };
        var import = new Button { Content = T("ESCOLHER ARQUIVO"), Padding = new Thickness(14, 0), Height = 30, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Stretch,
                                  HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = !_extraModsBusy };
        import.Classes.Add("ghost");
        import.Click += (_, _) => _ = ImportExtraModAsync(port);
        buttons.Children.Add(import);
        foreach (var (id, record) in imported)
        {
            var name = record.Name ?? id;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 2, 0, 0) };
            var label = record.Off ? Line("⏸ " + name + "  ·  " + T("desligado"), soft, 11.5) : Line("✓ " + name, Green, 11.5);
            label.VerticalAlignment = VerticalAlignment.Center;
            var toggle = new Button { Content = record.Off ? T("LIGAR") : T("DESLIGAR"), Padding = new Thickness(10, 4), FontSize = 10, IsEnabled = !_extraModsBusy, Margin = new Thickness(0, 0, 6, 0) };
            toggle.Classes.Add("ghost");
            toggle.Click += (_, _) => _ = ToggleExtraModAsync(id, name, port, !record.Off ? false : true);
            var remove = new Button { Content = T("REMOVER"), Padding = new Thickness(10, 4), FontSize = 10, IsEnabled = !_extraModsBusy };
            remove.Classes.Add("ghost");
            remove.Click += (_, _) => _ = ChangeExtraModAsync(ExtraMods.Imported(id, record), port, install: false);
            var rowButtons = new StackPanel { Orientation = Orientation.Horizontal, Children = { toggle, remove } };
            Grid.SetColumn(rowButtons, 1);
            row.Children.Add(label);
            row.Children.Add(rowButtons);
            text.Children.Add(row);
        }
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text, buttons } };
        Grid.SetColumn(buttons, 1);
        return new Border
        {
            Child = grid, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse(imported.Count > 0 ? "#553DDC97" : "#1FFFFFFF")),
        };
    }

    private async Task ImportExtraModAsync(string port)
    {
        if (_extraModsBusy || PreviewMode) return;
        void Say(string text, IBrush brush) { ExtraModsNote.Foreground = brush; ExtraModsNote.Text = text; }
        if (SaveBackups.GameRunning()) { Say(T("Feche o jogo antes."), Yellow); return; }
        if (UpdateBusy) { Say(T("Espere terminar o que está rodando."), Yellow); return; }
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("Escolha o mod (o .zip que você baixou, ou o .asi, .dll ou .luau)"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(T("Mods")) { Patterns = ExtraMods.ImportTypes }],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } file) return;
        if (ExtraModsFolders(port) is not { } folders) { RefreshExtraMods(); return; }
        _extraModsBusy = true;
        RefreshExtraMods();
        try
        {
            if (SaveFolderOf(port) is { } save && await Task.Run(() => SaveBackups.HasSomething(save)))
            {
                Say(T("Guardando uma cópia do seu save..."), Yellow);
                var dest = SaveDest;
                var label = $"antes do {System.IO.Path.GetFileNameWithoutExtension(file)} ";
                await Task.Run(() => SaveBackups.Create(save, dest, auto: false, label: label));
            }
            var name = await Task.Run(() => ExtraMods.Import(port, folders, file));
            Say(F("✓ {0} importado no {1}: liga no próximo JOGAR. Se o jogo cair, remova aqui.", name, PortName(port)), Green);
        }
        catch (Exception ex) { Say(F("Não deu certo: {0}", ex.Message), Red); }
        finally
        {
            _extraModsBusy = false;
            RefreshExtraMods();
        }
    }

    /// <summary>A pessoa já viu o aviso do WebShooters nesta abertura do launcher.</summary>
    private bool _webShootersAsked;

    private async Task ChangeExtraModAsync(ExtraMods.Mod mod, string port, bool install)
    {
        if (_extraModsBusy || PreviewMode) return;
        void Say(string text, IBrush brush) { ExtraModsNote.Foreground = brush; ExtraModsNote.Text = text; }
        if (SaveBackups.GameRunning()) { Say(T("Feche o jogo antes."), Yellow); return; }
        if (UpdateBusy) { Say(T("Espere terminar o que está rodando."), Yellow); return; }
        if (ExtraModsFolders(port) is not { } folders) { RefreshExtraMods(); return; }
        // ele muda arquivos do jogo: pede um segundo clique, com o que vai acontecer
        if (install && mod.Id == WebShooters.ModId && !_webShootersAsked)
        {
            _webShootersAsked = true;
            Say(T("O WebShooters muda dois arquivos do jogo e guarda os originais (4,4 GB a mais no disco). REMOVER devolve tudo. Para continuar, clique de novo."), Yellow);
            return;
        }
        _extraModsBusy = true;
        RefreshExtraMods();
        try
        {
            // um mod mexe no jogo por dentro: guarda o save antes, instalando ou tirando. Sem o backup, não segue.
            if (SaveFolderOf(port) is { } save && await Task.Run(() => SaveBackups.HasSomething(save)))
            {
                Say(T("Guardando uma cópia do seu save..."), Yellow);
                var dest = SaveDest;
                await Task.Run(() => SaveBackups.Create(save, dest, auto: false, label: $"antes do {mod.Name} "));
            }
            if (install)
            {
                Say(F("Baixando o {0}...", mod.Name), Yellow);
                var progress = Throttle(new Progress<(long done, long total)>(p =>
                {
                    if (_extraModsBusy && p.total > 0 && p.done < p.total) Say(F("Baixando o {0}...", mod.Name) + $" {p.done * 100 / p.total}%", Yellow);
                }));
                var tag = await ExtraMods.DownloadAndInstallAsync(mod, port, folders, progress, _cts.Token, s => Say(s, Yellow));
                _extraModsLatest[mod.Id + "|" + port] = tag;
                Say(F("✓ {0} instalado no {1}.", mod.Name, PortName(port)) + " " + T(mod.For(port).Keys), Green);
            }
            else
            {
                await Task.Run(() => ExtraMods.Remove(mod, folders));
                Say(F("✓ {0} removido do {1}.", mod.Name, PortName(port)), Green);
            }
        }
        catch (Exception ex) { Say(F("Não deu certo: {0}", ex.Message), Red); }
        finally
        {
            _extraModsBusy = false;
            RefreshExtraMods();
        }
    }

    // ------------------------------------------------------------------ ligar, desligar e perfis

    /// <summary>O que roda antes de mexer nos mods instalados: jogo fechado, nada instalando, port no lugar.</summary>
    private ExtraMods.Folders? ExtraModsReady(string port)
    {
        void Say(string text, IBrush brush) { ExtraModsNote.Foreground = brush; ExtraModsNote.Text = text; }
        if (_extraModsBusy || PreviewMode) return null;
        if (SaveBackups.GameRunning()) { Say(T("Feche o jogo antes."), Yellow); return null; }
        if (UpdateBusy) { Say(T("Espere terminar o que está rodando."), Yellow); return null; }
        if (ExtraModsFolders(port) is not { } folders) { RefreshExtraMods(); return null; }
        return folders;
    }

    private async Task RunExtraModsAsync(Func<string> work)
    {
        _extraModsBusy = true;
        RefreshExtraMods();
        try
        {
            var done = await Task.Run(work);
            ExtraModsNote.Foreground = Green;
            ExtraModsNote.Text = done;
        }
        catch (Exception ex) { ExtraModsNote.Foreground = Red; ExtraModsNote.Text = F("Não deu certo: {0}", ex.Message); }
        finally
        {
            _extraModsBusy = false;
            RefreshExtraMods();
        }
    }

    /// <summary>LIGAR ou DESLIGAR um mod instalado, sem baixar nem apagar (ExtraMods.SetEnabled).</summary>
    private async Task ToggleExtraModAsync(string id, string name, string port, bool on)
    {
        if (ExtraModsReady(port) is not { } folders) return;
        var portName = PortName(port);
        await RunExtraModsAsync(() =>
        {
            ExtraMods.SetEnabled(id, folders, on);
            return on ? F("✓ {0} ligado no {1}: liga no próximo JOGAR.", name, portName) : F("✓ {0} desligado no {1}. Continua instalado: LIGAR põe de volta.", name, portName);
        });
    }

    /// <summary>Deixa ligados só os mods da lista (SEM MODS = lista vazia).</summary>
    private async Task ApplyModSetAsync(string port, List<string> on, string label)
    {
        if (ExtraModsReady(port) is not { } folders) return;
        var portName = PortName(port);
        await RunExtraModsAsync(() =>
        {
            var now = ExtraMods.ApplySet(folders, on);
            return now.Count == 0 ? F("✓ {0}: todos os mods desligados no {1}. Continuam instalados.", label, portName)
                : F("✓ {0}: {1} ligados no {2}.", label, now.Count, portName);
        });
    }

    /// <summary>
    /// PERFIS: SEM MODS e TODOS LIGADOS num clique, e os perfis da pessoa (um nome e os mods ligados nele), por port. Para
    /// testar se uma queda é de um mod, ou trocar entre dois conjuntos que não funcionam juntos, sem reinstalar nada.
    /// </summary>
    private Border ModProfilesCard(string port, Dictionary<string, ExtraMods.ModRecord> have)
    {
        var soft = new SolidColorBrush(Color.Parse("#A6FFFFFF"));
        var onNow = have.Where(h => !h.Value.Off).Select(h => h.Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
        bool Same(IEnumerable<string> ids) => ids.Where(have.ContainsKey).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(onNow);
        var profiles = PreviewMode ? [new ModProfile { Name = "História", On = ["kerosene"] }, new ModProfile { Name = "Zoeira", On = ["vise"] }]
            : _settings.ModProfiles.GetValueOrDefault(port) ?? [];

        var box = new StackPanel { Spacing = 8 };
        box.Children.Add(new TextBlock { Text = T("Perfis de mods"), FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        box.Children.Add(new TextBlock
        {
            Text = F("{0} de {1} mods ligados. Um perfil guarda quais ficam ligados: troque com um clique, sem reinstalar. Caiu? Jogue uma vez em SEM MODS para saber se era um mod.", onNow.Count, have.Count),
            FontSize = 11, Foreground = soft, TextWrapping = TextWrapping.Wrap,
        });
        var chips = new WrapPanel();
        Button Chip(string label, bool selected, Action click)
        {
            var b = new Button { Classes = { "libfilter" }, Content = label, Margin = new Thickness(0, 0, 6, 6), IsEnabled = !_extraModsBusy };
            b.Classes.Set("selected", selected);
            b.Click += (_, _) => click();
            chips.Children.Add(b);
            return b;
        }
        Chip(T("SEM MODS"), onNow.Count == 0, () => _ = ApplyModSetAsync(port, [], T("SEM MODS")));
        Chip(T("TODOS LIGADOS"), onNow.Count == have.Count, () => _ = ApplyModSetAsync(port, have.Keys.ToList(), T("TODOS LIGADOS")));
        foreach (var profile in profiles)
        {
            var chip = Chip(profile.Name, Same(profile.On) && onNow.Count > 0 && onNow.Count < have.Count, () => _ = ApplyModSetAsync(port, profile.On, profile.Name));
            ToolTip.SetTip(chip, string.Join(", ", profile.On.Where(have.ContainsKey).Select(id => ExtraMods.All.FirstOrDefault(m => m.Id == id)?.Name ?? have[id].Name ?? id)));
            var del = new Button { Classes = { "ghost" }, Content = "✕", FontSize = 9, Padding = new Thickness(6, 2), Margin = new Thickness(-4, 0, 8, 6), IsEnabled = !_extraModsBusy };
            ToolTip.SetTip(del, F("Apagar o perfil {0} (os mods continuam como estão)", profile.Name));
            del.Click += (_, _) =>
            {
                if (PreviewMode) return;
                _settings.ModProfiles.GetValueOrDefault(port)?.Remove(profile);
                _settings.Save();
                RefreshExtraMods();
            };
            chips.Children.Add(del);
        }
        box.Children.Add(chips);

        var name = new TextBox { Watermark = T("Nome do perfil (ex.: História)"), FontSize = 11.5, MaxLength = 24, MinWidth = 220, IsEnabled = !_extraModsBusy };
        var save = new Button { Classes = { "ghost" }, Content = T("SALVAR OS LIGADOS COMO PERFIL"), FontSize = 10.5, Padding = new Thickness(12, 6), Margin = new Thickness(8, 0, 0, 0), IsEnabled = !_extraModsBusy };
        save.Click += (_, _) =>
        {
            if (PreviewMode) return;
            var text = (name.Text ?? "").Trim();
            if (text.Length == 0) { ExtraModsNote.Foreground = Yellow; ExtraModsNote.Text = T("Escreva um nome para o perfil."); return; }
            if (!_settings.ModProfiles.TryGetValue(port, out var list)) _settings.ModProfiles[port] = list = [];
            list.RemoveAll(p => p.Name.Equals(text, StringComparison.OrdinalIgnoreCase)); // mesmo nome: troca
            if (list.Count >= 8) { ExtraModsNote.Foreground = Yellow; ExtraModsNote.Text = T("Já são 8 perfis neste port. Apague um antes."); return; }
            list.Add(new ModProfile { Name = text, On = onNow });
            _settings.Save();
            ExtraModsNote.Foreground = Green;
            ExtraModsNote.Text = F("✓ Perfil {0} salvo com {1} mods ligados.", text, onNow.Count);
            RefreshExtraMods();
        };
        box.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { name, save } });
        return new Border
        {
            Child = box, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#337C5CFF")),
        };
    }

    /// <summary>O jogo caiu com um destes mods ligado: a primeira coisa a tentar é jogar sem ele.</summary>
    private string ExtraModsCrashTip(string port)
    {
        var names = ExtraMods.Active(port, _settings.GamePath).Select(m => m.Name).ToList();
        try
        {
            if (_settings.TrueKeys.Length > 0 && HasFolder && TrueKeys.Supported(port, IsWhiplashV2For(port)) && TrueKeys.InGame(_settings.GamePath)) names.Add("truekeys");
        }
        catch (IOException) { /* a DLL ainda presa pelo jogo: fica sem essa dica */ }
        return names.Count > 0
            ? F("Este port está com mod ({0}). Antes de tudo, clique em SEM MODS na página MODS e jogue uma vez: se parar de cair, era o mod.", string.Join(", ", names))
            : "";
    }
}
