using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace LauncherDoRafa;

/// <summary>
/// Os detalhes de um mod da página MODS (clique no cartão): a imagem do mod, o texto completo, as teclas (avisando as que
/// batem com as do port e as dos outros mods ligados), o que ele precisa, e o que o PortWatch diz dele (curtidas e em
/// quais ports os testers disseram que funciona). Antes era um balão pequeno ao lado do cartão.
/// </summary>
public partial class MainWindow
{
    /// <summary>O mod aberto nos detalhes (para refazer depois de INSTALAR, LIGAR, REMOVER...).</summary>
    private (ExtraMods.Mod Mod, string Port)? _modDetail;
    private Dictionary<string, PortWatchMods.Info>? _portWatchMods;
    private static readonly Dictionary<string, Bitmap?> ModImages = [];

    private void InitModDetail()
    {
        // o Esc (e o B do controle) fecha os detalhes antes da página: no KeyDown da janela, junto com as outras
        ExtraModsOverlay.GetObservable(IsVisibleProperty).Subscribe(new Avalonia.Reactive.AnonymousObserver<bool>(v => { if (!v) CloseModDetail(); }));
    }

    private void CloseModDetail()
    {
        _modDetail = null;
        ModDetailOverlay.IsVisible = false;
        ModDetailOverlay.Child = null;
    }

    /// <summary>Depois de RefreshExtraMods: os detalhes abertos mostram o estado novo (instalado, desligado...).</summary>
    private void RefreshModDetail(string port, ExtraMods.Folders? folders, Dictionary<string, ExtraMods.ModRecord> have)
    {
        if (_modDetail is { } d && ModDetailOverlay.IsVisible && d.Port == port) OpenModDetail(d.Mod, port, folders, have);
    }

    private void OpenModDetail(ExtraMods.Mod mod, string port, ExtraMods.Folders? folders, Dictionary<string, ExtraMods.ModRecord> have)
    {
        _modDetail = (mod, port);
        SawMod(mod.Id);
        ModDetailOverlay.Child = ModDetail(mod, port, folders, have);
        ModDetailOverlay.IsVisible = true;
        if (_portWatchMods is null && !PreviewMode) _ = LoadPortWatchModsAsync(mod, port, folders, have);
    }

    private async Task LoadPortWatchModsAsync(ExtraMods.Mod mod, string port, ExtraMods.Folders? folders, Dictionary<string, ExtraMods.ModRecord> have)
    {
        try { _portWatchMods = await PortWatchMods.LoadAsync(GitHub.Http, _cts.Token); }
        catch { return; }
        if (_portWatchMods is not null && _modDetail is { } d && d.Mod.Id == mod.Id && ModDetailOverlay.IsVisible) OpenModDetail(mod, port, folders, have);
    }

    private PortWatchMods.Info? PortWatchOf(ExtraMods.Mod mod) =>
        _portWatchMods?.GetValueOrDefault(mod.Owner + "/" + mod.Repo);

    private static readonly IBrush Soft = new SolidColorBrush(Color.Parse("#A6FFFFFF"));
    private static readonly IBrush Faint = new SolidColorBrush(Color.Parse("#14FFFFFF"));

    private static TextBlock DetailHead(string text) => new()
    {
        Text = text.ToUpper(Tr.Culture), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2,
        Foreground = new SolidColorBrush(Color.Parse("#FF7AA2")), Margin = new Thickness(0, 14, 0, 6),
    };

    private static TextBlock DetailText(string text, IBrush brush, double size = 12) =>
        new() { Text = text, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.45 };

    private static Border KeyChip(string key) => new()
    {
        Background = Faint, BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 4), Margin = new Thickness(4, 0, 0, 0), MinWidth = 36,
        Child = new TextBlock { Text = Bindings.Display(key), FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
    };

    /// <summary>As linhas de teclas (o que faz, a dica embaixo, as teclas à direita), com o aviso das que outros também usam.</summary>
    private static Control KeyRows(ExtraMods.KeyRow[] rows, Dictionary<string, List<string>> clashes, string self)
    {
        var list = new StackPanel { Spacing = 8 };
        foreach (var row in rows)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = T(row.Label), FontSize = 12.5, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            if (row.Hint.Length > 0) text.Children.Add(new TextBlock { Text = T(row.Hint), FontSize = 10.5, Foreground = Soft, TextWrapping = TextWrapping.Wrap });
            foreach (var key in row.Keys)
                if (clashes.TryGetValue(key, out var who) && who.Where(w => w != self).ToList() is { Count: > 0 } others)
                    text.Children.Add(new TextBlock
                    {
                        Text = "⚠ " + F("{0} também é de: {1}", Bindings.Display(key), string.Join(", ", others)),
                        FontSize = 10.5, FontWeight = FontWeight.SemiBold, Foreground = Yellow, TextWrapping = TextWrapping.Wrap,
                    });
            var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            foreach (var key in row.Keys) chips.Children.Add(KeyChip(key));
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            line.Children.Add(text);
            Grid.SetColumn(chips, 1);
            line.Children.Add(chips);
            list.Children.Add(line);
        }
        return list;
    }

    /// <summary>As teclas de quem está ligado neste port: o port e os mods ligados (para avisar quem usa a mesma tecla).</summary>
    private Dictionary<string, List<string>> KeyClashesIn(string port, Dictionary<string, ExtraMods.ModRecord> have, ExtraMods.Mod? also = null)
    {
        var users = new List<(string, ExtraMods.KeyRow[])> { (PortName(port), ExtraMods.PortHotkeys(port)) };
        foreach (var m in ExtraMods.All.Where(m => m.On(port) && (have.TryGetValue(m.Id, out var r) && !r.Off || m.Id == also?.Id)))
            users.Add((m.Name, ExtraMods.KeysOf(m.Id, port)));
        return ExtraMods.KeyClashes(users);
    }

    private Control ModDetail(ExtraMods.Mod mod, string port, ExtraMods.Folders? folders, Dictionary<string, ExtraMods.ModRecord> have)
    {
        have.TryGetValue(mod.Id, out var record);
        var latest = PreviewMode ? "v0.10.0-alpha" : _extraModsLatest.GetValueOrDefault(mod.Id + "|" + port);
        var off = record is { Off: true };
        var broken = folders is not null && record is not null && !off && !PreviewMode && !ExtraMods.Complete(mod, port, folders);
        var newer = record is not null && latest is not null && latest != record.Version;
        var blocker = ExtraMods.All.FirstOrDefault(m => mod.Conflicts.Contains(m.Id) && have.TryGetValue(m.Id, out var other) && !other.Off);
        var missing = ExtraMods.All.FirstOrDefault(m => mod.Needs.Contains(m.Id) && !have.ContainsKey(m.Id));
        var pw = PortWatchOf(mod);

        // ---- a faixa de cima: a imagem do mod (a do README dele, pelo PortWatch) ou a arte do launcher, e o nome
        var picture = new Image { Source = ArtThumbAt(PortArtCount + 8 + Array.IndexOf(ExtraMods.All, mod) * 3, 820), Stretch = Stretch.UniformToFill };
        if (pw?.Image is { } url)
        {
            if (ModImages.TryGetValue(url, out var cachedImg)) { if (cachedImg is not null) picture.Source = cachedImg; }
            else _ = LoadModImageAsync(url, picture);
        }
        var banner = new Grid { Height = 170, ClipToBounds = true };
        banner.Children.Add(picture);
        banner.Children.Add(new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#1A0E0A14"), 0), new GradientStop(Color.Parse("#F20E0A14"), 1) },
            },
        });
        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(22, 0, 22, 12) };
        title.Children.Add(new TextBlock
        {
            Text = mod.Name.ToUpper(Tr.Culture), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 44, Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, -8), TextTrimming = TextTrimming.CharacterEllipsis,
            Effect = new DropShadowEffect { BlurRadius = 12, OffsetX = 0, OffsetY = 2, Color = Colors.Black, Opacity = 0.8 },
        });
        var byLine = F("por {0}", mod.Author) + ((record?.Version ?? latest) is { } version ? "  ·  " + version : "");
        if (pw is not null) byLine += "  ·  ♥ " + pw.Likes + "  ·  ★ " + pw.Stars;
        title.Children.Add(new TextBlock { Text = byLine, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#D5CFE2")) });
        banner.Children.Add(title);
        var close = new Button { Content = "✕", Width = 38, Height = 38, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 12, 0) };
        close.Classes.Add("mk2");
        ToolTip.SetTip(close, T("Fechar (Esc)"));
        close.Click += (_, _) => CloseModDetail();
        banner.Children.Add(close);

        // ---- à esquerda: as categorias, o texto todo, as teclas e o que precisa
        var left = new StackPanel { Margin = new Thickness(22, 4, 14, 18) };
        var cats = new WrapPanel();
        foreach (var c in ExtraMods.CategoriesOf(mod.Id))
            cats.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#24FF7AA2")), CornerRadius = new CornerRadius(999), Padding = new Thickness(9, 3), Margin = new Thickness(0, 0, 6, 0),
                Child = new TextBlock { Text = T(ExtraMods.CategoryLabel(c)), FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FF8AB0")) },
            });
        left.Children.Add(cats);
        left.Children.Add(DetailHead(T("Sobre")));
        var about = ExtraMods.About(mod.Id);
        left.Children.Add(DetailText(T(about.Length > 0 ? about : mod.Summary), Brushes.White, 12.5));
        if (mod.Warning.Length > 0)
            left.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#14FFD166")), BorderBrush = new SolidColorBrush(Color.Parse("#4DFFD166")), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8), Margin = new Thickness(0, 10, 0, 0),
                Child = DetailText("⚠ " + T(mod.Warning), Yellow, 11.5),
            });

        var keys = ExtraMods.KeysOf(mod.Id, port);
        left.Children.Add(DetailHead(F("Teclas no {0}", PortName(port))));
        if (keys.Length == 0) left.Children.Add(DetailText(T(mod.For(port).Keys), Soft, 11.5));
        else left.Children.Add(KeyRows(keys, KeyClashesIn(port, have, mod), mod.Name));
        var also = DetailText(T("Elas aparecem também em TECLAS, na página do port, junto com as do port, enquanto o mod estiver ligado."), Soft, 10.5);
        also.Margin = new Thickness(0, 8, 0, 0);
        left.Children.Add(also);

        var needs = mod.Needs.Select(id => ExtraMods.All.FirstOrDefault(m => m.Id == id)?.Name ?? id).ToList();
        var conflicts = mod.Conflicts.Select(id => ExtraMods.All.FirstOrDefault(m => m.Id == id)?.Name ?? id).ToList();
        if (needs.Count > 0 || conflicts.Count > 0)
        {
            left.Children.Add(DetailHead(T("Junto com outros mods")));
            if (needs.Count > 0) left.Children.Add(DetailText(F("Precisa do {0} (instale antes, nesta página).", string.Join(", ", needs)), Brushes.White, 12));
            if (conflicts.Count > 0) left.Children.Add(DetailText(F("Não funciona junto com: {0}.", string.Join(", ", conflicts)), Brushes.White, 12));
        }

        // ---- à direita: o estado, os botões e o PortWatch
        var right = new StackPanel { Margin = new Thickness(0, 4, 22, 18), Spacing = 6 };
        right.Children.Add(DetailHead(PortName(port)));
        string status; IBrush statusBrush;
        if (folders is null) { status = !HasFolder ? T("Escolha a pasta do jogo para instalar.") : F("Instale o {0} para instalar os mods dele.", PortName(port)); statusBrush = Yellow; }
        else if (broken) { status = T("⚠ Faltam arquivos deste mod (o antivírus pode ter tirado). Instale de novo ou remova."); statusBrush = Yellow; }
        else if (off) { status = T("⏸ Desligado: os arquivos ficam guardados e o mod não liga com o jogo. LIGAR põe de volta."); statusBrush = Soft; }
        else if (record is not null) { status = newer ? F("✓ Instalado. Saiu a {0}.", latest!) : T("✓ Instalado: liga junto com o jogo."); statusBrush = Green; }
        else if (blocker is not null) { status = F("Não funciona junto com o {0}: remova ele antes.", blocker.Name); statusBrush = Yellow; }
        else if (missing is not null) { status = F("Precisa do {0}: instale ele antes, nesta mesma página.", missing.Name); statusBrush = Yellow; }
        else { status = T("Não instalado."); statusBrush = Soft; }
        right.Children.Add(DetailText(status, statusBrush, 11.5));
        Button Action(string label, bool main, Action click, bool enabled = true)
        {
            var b = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = enabled && !_extraModsBusy };
            b.Classes.Add(main ? "mk1" : "mk2");
            b.Click += (_, _) => click();
            right.Children.Add(b);
            return b;
        }
        if (folders is not null)
        {
            if (record is null) Action(T("INSTALAR"), true, () => _ = ChangeExtraModAsync(mod, port, install: true), blocker is null && missing is null);
            else
            {
                if (broken || newer) Action(broken ? T("INSTALAR DE NOVO") : T("ATUALIZAR"), true, () => _ = ChangeExtraModAsync(mod, port, install: true));
                Action(off ? T("LIGAR") : T("DESLIGAR"), off, () => _ = ToggleExtraModAsync(mod.Id, mod.Name, port, off));
                Action(T("REMOVER"), false, () => _ = ChangeExtraModAsync(mod, port, install: false));
            }
        }
        Action(T("PÁGINA DO MOD"), false, () => OpenUrl(mod.Page));

        right.Children.Add(DetailHead("PortWatch"));
        if (pw is null)
            right.Children.Add(DetailText(_portWatchMods is null && !PreviewMode ? T("Buscando no PortWatch...") : T("Este mod ainda não tem votos no PortWatch."), Soft, 11));
        else
        {
            right.Children.Add(DetailText(F("♥ {0} curtidas  ·  ★ {1} estrelas no GitHub", pw.Likes, pw.Stars), Brushes.White, 11.5));
            if (pw.Works.Count == 0) right.Children.Add(DetailText(T("Ninguém votou ainda em qual port funciona."), Soft, 11));
            else
            {
                right.Children.Add(DetailText(T("Os testers dizem que funciona em:"), Soft, 11));
                var mine = PortWatchMods.For(pw, port, PortVendor);
                foreach (var w in pw.Works.Take(8))
                {
                    var ours = w == mine;
                    var name = PortWatch.LauncherPort(w.Build, PortVendor) is { } p ? PortName(p) : w.Name;
                    var good = w.Of > 0 && w.Yes * 2 > w.Of;
                    var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    line.Children.Add(new TextBlock { Text = (ours ? "▶ " : "") + name, FontSize = 11.5, FontWeight = ours ? FontWeight.Bold : FontWeight.Normal, Foreground = ours ? Brushes.White : Soft, TextTrimming = TextTrimming.CharacterEllipsis });
                    var score = new TextBlock { Text = F("{0} de {1}", w.Yes, w.Of), FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = good ? Green : Yellow };
                    Grid.SetColumn(score, 1);
                    line.Children.Add(score);
                    right.Children.Add(line);
                }
                if (mine is null) right.Children.Add(DetailText(F("Ninguém votou no {0} ainda.", PortName(port)), Soft, 10.5));
            }
            Action(T("VER NO PORTWATCH"), false, () => OpenUrl(pw.Url));
        }

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,250") };
        body.Children.Add(left);
        Grid.SetColumn(right, 1);
        body.Children.Add(right);
        var layout = new DockPanel();
        DockPanel.SetDock(banner, Dock.Top);
        layout.Children.Add(banner);
        layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        var card = new Border
        {
            MaxWidth = 860, Margin = new Thickness(28, 18), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.Parse("#F20E0A14")),
            BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), ClipToBounds = true,
            Child = layout,
        };
        // clicar fora do cartão fecha
        var dim = new Grid { Background = Brushes.Transparent };
        dim.PointerPressed += (_, e) => { if (e.Source == dim) CloseModDetail(); };
        dim.Children.Add(card);
        return dim;
    }

    /// <summary>A imagem do mod (do README do autor), uma vez por abertura do launcher; até 8 MB, reduzida para a largura da faixa.</summary>
    private async Task LoadModImageAsync(string url, Image target)
    {
        Bitmap? bmp = null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            using var resp = await GitHub.Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (resp.IsSuccessStatusCode && resp.Content.Headers.ContentLength is null or <= 8 * 1024 * 1024
                && resp.Content.Headers.ContentType?.MediaType is { } type && type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && !type.Contains("svg"))
            {
                var bytes = await resp.Content.ReadAsByteArrayAsync(cts.Token);
                if (bytes.Length <= 8 * 1024 * 1024)
                {
                    using var ms = new MemoryStream(bytes);
                    bmp = await Task.Run(() => Bitmap.DecodeToWidth(ms, 860));
                }
            }
        }
        catch { /* sem a imagem: fica a arte do launcher */ }
        ModImages[url] = bmp;
        if (bmp is not null) target.Source = bmp;
    }

    /// <summary>
    /// Na tela TECLAS do port: as teclas dos mods da página MODS ligados nele, embaixo das do port (pedido do Rafa, 15/12:
    /// "se tiver configurações de teclado ele também aparecesse nas teclas na hora que está no port"), com o aviso das que
    /// batem com as do port ou de outro mod. Nos ports sem lista de teclas (os do larp), também as teclas do próprio port.
    /// </summary>
    private void AppendModKeys()
    {
        if (ModsOnWithKeys(out var have) is not { Count: > 0 } on) return;
        var port = PortKey;
        var clashes = KeyClashesIn(port, have);
        void Head(string text) => BindingsList.Children.Add(new TextBlock
        {
            Text = text.ToUpper(Tr.Culture), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2,
            Foreground = new SolidColorBrush(Color.Parse("#FF7AA2")), Margin = new Thickness(0, 12, 0, 4),
        });
        if (BindingsList.Children.Count == 0 && ExtraMods.PortHotkeys(port) is { Length: > 0 } own)
        {
            Head(F("Do {0}", PortName(port)));
            BindingsList.Children.Add(KeyRows(own, clashes, PortName(port)));
        }
        foreach (var mod in on)
        {
            Head(F("Mod: {0}", mod.Name));
            BindingsList.Children.Add(KeyRows(ExtraMods.KeysOf(mod.Id, port), clashes, mod.Name));
        }
        BindingsList.Children.Add(new TextBlock
        {
            Text = ModKeysNote, FontSize = 10.5, Foreground = Soft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
        });
    }

    private static string ModKeysNote => T("As teclas dos mods são as que o autor de cada um escolheu: para trocar, veja o menu do mod ou a PÁGINA DO MOD, em MODS.");

    /// <summary>Os mods da página MODS ligados no port aberto que têm teclas (e o que está instalado nele). null = nenhum.</summary>
    private List<ExtraMods.Mod>? ModsOnWithKeys(out Dictionary<string, ExtraMods.ModRecord> have)
    {
        have = [];
        var port = PortKey;
        if (!ExtraMods.Supported(port)) return null;
        if (PreviewMode) have = new() { ["vise"] = new() { Version = "v0.6.0" }, ["vicecam"] = new() { Version = "v1.2" }, ["quicksilver"] = new() { Version = "v1.0" } };
        else
        {
            if (ExtraModsFolders(port) is not { } folders) return null;
            try { have = ExtraMods.Installed(folders); }
            catch { return null; }
        }
        var h = have;
        return ExtraMods.All.Where(m => m.On(port) && h.TryGetValue(m.Id, out var r) && !r.Off && ExtraMods.KeysOf(m.Id, port).Length > 0).ToList();
    }

    /// <summary>
    /// No teclado desenhado do truekeys: tecla → os mods ligados que usam ela (só as teclas simples, como F5). A tecla aparece
    /// na cor dos mods, com o nome dele; se o truekeys também usa, ela fica com a borda amarela e o aviso na dica.
    /// </summary>
    private Dictionary<string, List<string>> ModHotkeysOnKeyboard()
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (ModsOnWithKeys(out _) is not { } on) return map;
        foreach (var mod in on)
            foreach (var row in ExtraMods.KeysOf(mod.Id, PortKey))
                foreach (var key in row.Keys.Where(k => !k.Contains('+')))
                {
                    if (!map.TryGetValue(key, out var list)) map[key] = list = [];
                    list.Add(mod.Name + ": " + T(row.Label));
                }
        return map;
    }

    /// <summary>O quadro "Mods ligados" embaixo do teclado do truekeys, como os quadros de cada tipo de ação.</summary>
    private Control? ModKeysCard()
    {
        if (ModsOnWithKeys(out var have) is not { Count: > 0 } on) return null;
        var color = Color.Parse("#FF7AA2");
        var list = new StackPanel { Spacing = 6 };
        list.Children.Add(new TextBlock
        {
            Text = T("Mods ligados").ToUpper(Tr.Culture), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2, Foreground = new SolidColorBrush(color), Margin = new Thickness(0, 0, 0, 2),
        });
        var clashes = KeyClashesIn(PortKey, have);
        foreach (var mod in on)
        {
            list.Children.Add(new TextBlock { Text = mod.Name, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 0) });
            list.Children.Add(KeyRows(ExtraMods.KeysOf(mod.Id, PortKey), clashes, mod.Name));
        }
        list.Children.Add(new TextBlock { Text = ModKeysNote, FontSize = 10, Foreground = Soft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        return new Border
        {
            Width = 556, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 10), CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.Parse("#0DFFFFFF")), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, color.R, color.G, color.B)),
            BorderThickness = new Thickness(1), Child = list,
        };
    }

    /// <summary>Prévia: os detalhes do Kerosene, com números do PortWatch de exemplo.</summary>
    private void DemoModDetail()
    {
        var kerosene = ExtraMods.All.First(m => m.Id == "kerosene");
        _portWatchMods = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ACDevkit/Kerosene"] = new("kerosene", "ACDevkit/Kerosene", "menus", 41, 639, null, null,
                [new("cnf", "LarpCity", 17, 18), new("vodka", "VODKA", 13, 13), new("larp-amd", "larp-amd", 7, 8), new("minixs", "MiniXS", 4, 4), new("gimmzy", "GIMZZY", 4, 4)]),
        };
        var port = _extraModsPort ?? PortKey;
        var have = new Dictionary<string, ExtraMods.ModRecord> { ["kerosene"] = new() { Version = "v0.12.1-alpha" }, ["hvt-contracts"] = new() { Version = "v1.0" } };
        OpenModDetail(kerosene, port, new ExtraMods.Folders("", "", ""), have);
    }
}
