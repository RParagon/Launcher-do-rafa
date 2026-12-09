using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>A página MODS: os mods de outros autores para o larp e o Darner, com um clique (veja ExtraMods).</summary>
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
        ExtraModsCloseBtn.Click += (_, _) => ExtraModsOverlay.IsVisible = false;
    }

    private ExtraMods.Folders? ExtraModsFolders(string port) =>
        PreviewMode ? new ExtraMods.Folders("", "", "") : HasFolder ? ExtraMods.FoldersOf(port, _settings.GamePath) : null;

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
        foreach (var mod in ExtraMods.All.Where(m => !_extraModsLatest.ContainsKey(m.Id + "|" + port)))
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
        ExtraModsPorts.Children.Clear();
        ExtraModsList.Children.Clear();
        if (PreviewMode || OperatingSystem.IsWindows()) ExtraModsList.Children.Add(TrueKeysCard()); // vale para quase todos os ports
        var ports = ExtraMods.Ports.Where(p => ExtraModsFolders(p) is not null).ToList();
        if (_extraModsPort is not { } port || ExtraModsFolders(port) is not { } folders)
        {
            ExtraModsList.Children.Add(new TextBlock
            {
                Text = T("Os outros mods funcionam no larp e no Darner. Instale um dos dois na Biblioteca e volte aqui."),
                FontSize = 12.5, Foreground = Yellow, TextWrapping = TextWrapping.Wrap,
            });
            return;
        }
        foreach (var p in ports)
        {
            var b = new Button { Content = PortName(p), Padding = new Thickness(12, 6), FontSize = 11, IsEnabled = !_extraModsBusy, Margin = new Thickness(0, 0, 6, 4) };
            b.Classes.Add("ghost");
            if (p == port) { b.Background = new SolidColorBrush(Color.Parse("#55FF2A6D")); b.BorderBrush = Pink; }
            b.Click += (_, _) => { _extraModsPort = p; ExtraModsNote.Text = ""; RefreshExtraMods(); _ = CheckExtraModsAsync(p); };
            ExtraModsPorts.Children.Add(b);
        }
        Dictionary<string, ExtraMods.ModRecord> have;
        if (PreviewMode) have = new() { ["kerosene"] = new() { Version = "v0.9.2-alpha" } };
        else
            try { have = ExtraMods.Installed(folders); }
            catch (Exception ex) { ExtraModsNote.Foreground = Red; ExtraModsNote.Text = ex.Message; return; }
        foreach (var mod in ExtraMods.All) ExtraModsList.Children.Add(ExtraModCard(mod, port, folders, have));
    }

    private Border ExtraModCard(ExtraMods.Mod mod, string port, ExtraMods.Folders folders, Dictionary<string, ExtraMods.ModRecord> have)
    {
        have.TryGetValue(mod.Id, out var record);
        var latest = PreviewMode ? "v0.10.0-alpha" : _extraModsLatest.GetValueOrDefault(mod.Id + "|" + port);
        var broken = record is not null && !PreviewMode && !ExtraMods.Complete(mod, port, folders);
        var newer = record is not null && latest is not null && latest != record.Version;
        var blocker = ExtraMods.All.FirstOrDefault(m => mod.Conflicts.Contains(m.Id) && have.ContainsKey(m.Id));

        var soft = new SolidColorBrush(Color.Parse("#A6FFFFFF"));
        TextBlock Line(string text, IBrush brush, double size = 11) => new() { Text = text, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap };
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = mod.Name, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        text.Children.Add(Line(F("por {0}", mod.Author) + ((record?.Version ?? latest) is { } version ? "  ·  " + version : ""), soft, 10.5));
        text.Children.Add(Line(T(mod.Summary), Brushes.White, 12));
        text.Children.Add(Line(T(mod.For(port).Keys), soft));
        if (mod.Warning.Length > 0) text.Children.Add(Line(T(mod.Warning), Yellow));
        if (broken) text.Children.Add(Line(T("⚠ Faltam arquivos deste mod (o antivírus pode ter tirado). Instale de novo ou remova."), Yellow));
        else if (record is not null) text.Children.Add(Line(newer ? F("✓ Instalado. Saiu a {0}.", latest!) : T("✓ Instalado: liga junto com o jogo."), Green));
        else if (blocker is not null) text.Children.Add(Line(F("Não funciona junto com o {0}: remova ele antes.", blocker.Name), Yellow));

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
        if (record is null) Add(T("INSTALAR"), true, () => _ = ChangeExtraModAsync(mod, port, install: true)).IsEnabled = !_extraModsBusy && blocker is null;
        else
        {
            if (broken || newer) Add(broken ? T("INSTALAR DE NOVO") : T("ATUALIZAR"), true, () => _ = ChangeExtraModAsync(mod, port, install: true));
            Add(T("REMOVER"), false, () => _ = ChangeExtraModAsync(mod, port, install: false));
        }
        Add(T("PÁGINA DO MOD"), false, () => OpenUrl(mod.Page));

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text, buttons } };
        Grid.SetColumn(buttons, 1);
        return new Border
        {
            Child = row, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse(record is not null ? "#553DDC97" : "#1FFFFFFF")),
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
            ? F("Este port está com mod ({0}). Antes de tudo, remova na página MODS e jogue sem: se parar de cair, era o mod.", string.Join(", ", names))
            : "";
    }
}
