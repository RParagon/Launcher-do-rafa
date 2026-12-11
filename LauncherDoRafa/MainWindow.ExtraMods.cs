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
            _extraModsPort = p; ExtraModsNote.Text = ""; RefreshExtraMods(); _ = CheckExtraModsAsync(p);
        };
        ExtraModsNoneBtn.Click += (_, _) => { if (_extraModsPort is { } p) _ = ApplyModSetAsync(p, [], T("SEM MODS")); };
    }

    private ExtraMods.Folders? ExtraModsFolders(string port) =>
        PreviewMode ? new ExtraMods.Folders("", "", "") : HasFolder ? ExtraMods.FoldersOf(port, _settings.GamePath) : null;

    private bool _extraModsFilling;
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

    /// <summary>Procura a versão mais nova de cada mod (uma vez por abertura do launcher), para oferecer ATUALIZAR.</summary>
    private async Task CheckExtraModsAsync(string port)
    {
        if (PreviewMode) return;
        var found = false;
        foreach (var mod in ExtraMods.All.Where(m => m.On(port) && !_extraModsLatest.ContainsKey(m.Id + "|" + port)))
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
        _extraModsFilling = true;
        ExtraModsPortBox.Items.Clear();
        _extraModsFilling = false;
        ExtraModsNoneBtn.IsVisible = false;
        ExtraModsList.Children.Clear();
        if (PreviewMode || OperatingSystem.IsWindows()) ExtraModsList.Children.Add(TrueKeysCard()); // vale para quase todos os ports
        var ports = ExtraMods.Ports.Where(p => ExtraModsFolders(p) is not null).ToList();
        if (_extraModsPort is not { } port || ExtraModsFolders(port) is not { } folders)
        {
            ExtraModsList.Children.Add(new TextBlock
            {
                Text = T("Os outros mods funcionam no larp, no VODKA, no Darner, no jaxe e no ReVIctory. Instale um deles na Biblioteca e volte aqui."),
                FontSize = 12.5, Foreground = Yellow, TextWrapping = TextWrapping.Wrap,
            });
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
        if (PreviewMode) have = new() { ["kerosene"] = new() { Version = "v0.9.2-alpha" }, ["vise"] = new() { Version = "v0.5.0", Off = true } };
        else
            try { have = ExtraMods.Installed(folders); }
            catch (Exception ex) { ExtraModsNote.Foreground = Red; ExtraModsNote.Text = ex.Message; return; }
        // SEM MODS fica no cabeçalho: desliga todos com um clique (só aparece com algum mod ligado)
        ExtraModsNoneBtn.IsVisible = have.Any(h => !h.Value.Off);
        ExtraModsNoneBtn.IsEnabled = !_extraModsBusy;
        ExtraModsList.Children.Add(ImportCard(port, folders, have));
        if (have.Count > 0) ExtraModsList.Children.Add(ModProfilesCard(port, have));
        foreach (var mod in ExtraMods.All.Where(m => m.On(port))) ExtraModsList.Children.Add(ExtraModCard(mod, port, folders, have));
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

    private Border ExtraModCard(ExtraMods.Mod mod, string port, ExtraMods.Folders folders, Dictionary<string, ExtraMods.ModRecord> have)
    {
        have.TryGetValue(mod.Id, out var record);
        var latest = PreviewMode ? "v0.10.0-alpha" : _extraModsLatest.GetValueOrDefault(mod.Id + "|" + port);
        var off = record is { Off: true };
        var broken = record is not null && !off && !PreviewMode && !ExtraMods.Complete(mod, port, folders);
        var newer = record is not null && latest is not null && latest != record.Version;
        var blocker = ExtraMods.All.FirstOrDefault(m => mod.Conflicts.Contains(m.Id) && have.TryGetValue(m.Id, out var other) && !other.Off);
        var missing = ExtraMods.All.FirstOrDefault(m => mod.Needs.Contains(m.Id) && !have.ContainsKey(m.Id));

        var soft = new SolidColorBrush(Color.Parse("#A6FFFFFF"));
        TextBlock Line(string text, IBrush brush, double size = 11) => new() { Text = text, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap };
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = mod.Name, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        text.Children.Add(Line(F("por {0}", mod.Author) + ((record?.Version ?? latest) is { } version ? "  ·  " + version : ""), soft, 10.5));
        text.Children.Add(Line(T(mod.Summary), Brushes.White, 12));
        text.Children.Add(Line(T(mod.For(port).Keys), soft));
        if (mod.Warning.Length > 0) text.Children.Add(Line(T(mod.Warning), Yellow));
        if (broken) text.Children.Add(Line(T("⚠ Faltam arquivos deste mod (o antivírus pode ter tirado). Instale de novo ou remova."), Yellow));
        else if (off) text.Children.Add(Line(T("⏸ Desligado: os arquivos ficam guardados e o mod não liga com o jogo. LIGAR põe de volta."), soft));
        else if (record is not null) text.Children.Add(Line(newer ? F("✓ Instalado. Saiu a {0}.", latest!) : T("✓ Instalado: liga junto com o jogo."), Green));
        else if (blocker is not null) text.Children.Add(Line(F("Não funciona junto com o {0}: remova ele antes.", blocker.Name), Yellow));
        else if (missing is not null) text.Children.Add(Line(F("Precisa do {0}: instale ele antes, nesta mesma página.", missing.Name), Yellow));

        var buttons = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), MinWidth = 110 };
        Button Add(string label, bool main, Action click)
        {
            var b = new Button { Content = label, Padding = new Thickness(12, 7), FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Stretch,
                                 HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = !_extraModsBusy };
            b.Classes.Add("ghost");
            if (main) { b.Background = new SolidColorBrush(Color.Parse("#55FF2A6D")); b.BorderBrush = Pink; }
            b.Click += (_, _) => click();
            buttons.Children.Add(b);
            return b;
        }
        if (record is null) Add(T("INSTALAR"), true, () => _ = ChangeExtraModAsync(mod, port, install: true)).IsEnabled = !_extraModsBusy && blocker is null && missing is null;
        else
        {
            if (broken || newer) Add(broken ? T("INSTALAR DE NOVO") : T("ATUALIZAR"), true, () => _ = ChangeExtraModAsync(mod, port, install: true));
            Add(off ? T("LIGAR") : T("DESLIGAR"), off, () => _ = ToggleExtraModAsync(mod.Id, mod.Name, port, off));
            Add(T("REMOVER"), false, () => _ = ChangeExtraModAsync(mod, port, install: false));
        }
        Add(T("PÁGINA DO MOD"), false, () => OpenUrl(mod.Page));

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text, buttons } };
        Grid.SetColumn(buttons, 1);
        return new Border
        {
            Child = row, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse(record is null || off ? "#1FFFFFFF" : "#553DDC97")),
        };
    }

    private async Task ChangeExtraModAsync(ExtraMods.Mod mod, string port, bool install)
    {
        if (_extraModsBusy || PreviewMode) return;
        void Say(string text, IBrush brush) { ExtraModsNote.Foreground = brush; ExtraModsNote.Text = text; }
        if (SaveBackups.GameRunning()) { Say(T("Feche o jogo antes."), Yellow); return; }
        if (UpdateBusy) { Say(T("Espere terminar o que está rodando."), Yellow); return; }
        if (ExtraModsFolders(port) is not { } folders) { RefreshExtraMods(); return; }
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
                var progress = new Progress<(long done, long total)>(p =>
                {
                    if (_extraModsBusy && p.total > 0 && p.done < p.total) Say(F("Baixando o {0}...", mod.Name) + $" {p.done * 100 / p.total}%", Yellow);
                });
                var tag = await ExtraMods.DownloadAndInstallAsync(mod, port, folders, progress, _cts.Token);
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
