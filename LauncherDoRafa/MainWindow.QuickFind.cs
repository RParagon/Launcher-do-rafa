using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Ctrl+K: achar qualquer port ou tela digitando (com ~40 ports, rolar a biblioteca cansa). Enter abre o primeiro, as
/// setas andam pela lista, Esc fecha. Ideia do TZ-VI, Ember e Bielpixel (pente fino nos launchers do PortWatch).
/// </summary>
public partial class MainWindow
{
    private sealed record FindItem(string Label, string Hint, string Keywords, Action Go, string? Icon = null);

    private Flyout? _quickFind;

    private void InitQuickFind()
    {
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.K && e.KeyModifiers.HasFlag(KeyModifiers.Control) && !PreviewMode)
            {
                e.Handled = true;
                OpenQuickFind();
            }
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>Sem acento e em minúsculas: "configuracoes" acha "Configurações".</summary>
    public static string FoldText(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    /// <summary>Os que têm todas as palavras digitadas (no nome, na dica ou nas palavras-chave), os que começam pelo nome primeiro.</summary>
    public static List<T> QuickFilter<T>(IEnumerable<T> items, Func<T, string> label, Func<T, string> haystack, string query, int max = 8)
    {
        var words = FoldText(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return items.Take(max).ToList();
        return items
            .Select(i => (i, l: FoldText(label(i)), h: FoldText(label(i) + " " + haystack(i))))
            .Where(x => words.All(x.h.Contains))
            .OrderBy(x => x.l.StartsWith(words[0], StringComparison.Ordinal) ? 0 : x.l.Contains(words[0]) ? 1 : 2)
            .Take(max).Select(x => x.i).ToList();
    }

    private List<FindItem> QuickFindItems()
    {
        var list = new List<FindItem>();
        void Nav(Button btn, string label, string keywords, string icon)
        {
            if (btn.IsVisible) list.Add(new(label, T("tela"), keywords, () => btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), icon));
        }
        Nav(NavHomeBtn, T("Biblioteca"), "ports inicio home library todos", IcoOpen);
        Nav(NavSettingsBtn, T("Configurações do port"), "configurar f1 grafico preset settings", IcoOpen);
        Nav(NavFoldersBtn, T("Opções do launcher, pastas e espaço"), "pastas espaco disco cache opcoes options folders", IcoFolder);
        Nav(NavSavesBtn, T("Saves"), "backup save progresso", IcoFolder);
        Nav(NavHistoryBtn, T("Histórico de partidas"), "historico fps quedas tempo history", IcoOpen);
        Nav(NavExtraModsBtn, T("Mods e mouse e teclado"), "mods teclado mouse truekeys", IcoOpen);
        Nav(NavRankingBtn, T("Ranking dos ports"), "ranking portwatch nota", IcoOpen);
        Nav(NavCoopBtn, T("Co-op com amigos"), "coop amigos sala multiplayer", IcoOpen);
        Nav(NavServersBtn, T("Servidores"), "servidores multiplayer sixm online", IcoOpen);
        Nav(NavReportsBtn, T("Reportar um problema"), "report reportar bug erro ajuda", IcoOpen);
        Nav(NavMuralBtn, T("Comunidade: mural e vídeos"), "mural videos comunidade doacao", IcoOpen);
        Nav(NavIaBtn, T("Assistente de IA"), "ia ajuda assistente ai", IcoOpen);
        list.Add(new(T("SEU PC ESTÁ PRONTO?"), T("tela"), "pc checagem driver memoria ram placa check", () => OpenPcCheck(beforePlay: false), IcoOpen));
        foreach (var port in AllPorts)
        {
            var info = InfoOf(port);
            var installed = HasFolder && _settings.InstalledFor(_settings.GamePath, port) is not null;
            list.Add(new(info.Name, installed ? T("port · instalado") : T("port"), $"{port} {info.Owner} {string.Join(' ', info.Tags)}", async () =>
            {
                ShowPortView();
                await SwitchVendorAsync(port);
            }));
        }
        return list;
    }

    private void OpenQuickFind()
    {
        if (_quickFind is { IsOpen: true }) { _quickFind.Hide(); return; }
        var fly = new Flyout { Placement = PlacementMode.Center, FlyoutPresenterClasses = { "bare" } };
        var (panel, box) = QuickFindPanel(fly, "");
        fly.Content = panel;
        _quickFind = fly;
        fly.Opened += (_, _) => box.Focus();
        fly.Closed += (_, _) => { if (ReferenceEquals(_quickFind, fly)) _quickFind = null; };
        if (Content is Control root) fly.ShowAt(root);
    }

    private (Control Panel, TextBox Box) QuickFindPanel(Flyout fly, string query)
    {
        var all = QuickFindItems();
        var box = new TextBox { Watermark = T("Procurar port ou tela…"), Width = 380, Text = query };
        var results = new StackPanel { Spacing = 1 };
        var shell = new StackPanel { Spacing = 8, Margin = new Thickness(4) };
        shell.Children.Add(box);
        shell.Children.Add(results);
        shell.Children.Add(new TextBlock { Text = T("Enter abre · ↑ ↓ escolhe · Esc fecha"), FontSize = 11, Opacity = 0.55, Foreground = Brushes.White, Margin = new Thickness(6, 2) });
        var shown = new List<FindItem>();
        var selected = 0;
        void Go(FindItem item) { fly.Hide(); item.Go(); }
        void Draw()
        {
            shown = QuickFilter(all, i => i.Label, i => i.Hint + " " + i.Keywords, box.Text ?? "");
            selected = Math.Clamp(selected, 0, Math.Max(0, shown.Count - 1));
            results.Children.Clear();
            if (shown.Count == 0)
                results.Children.Add(new TextBlock { Text = T("Nada com esse nome."), FontSize = 12, Opacity = 0.6, Foreground = Brushes.White, Margin = new Thickness(8, 6) });
            for (var i = 0; i < shown.Count; i++)
            {
                var item = shown[i];
                var row = MenuItem(item.Label, () => Go(item), icon: item.Icon ?? IcoOpen);
                if (row.Content is Grid g)
                {
                    var hint = new TextBlock { Text = item.Hint, FontSize = 11, Opacity = 0.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
                    Grid.SetColumn(hint, 1);
                    g.Children.Add(hint);
                }
                if (i == selected) row.Background = new SolidColorBrush(Color.Parse("#2EFF2A6D"));
                results.Children.Add(row);
            }
        }
        box.TextChanged += (_, _) => { selected = 0; Draw(); };
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Down) { selected = Math.Min(selected + 1, shown.Count - 1); Draw(); e.Handled = true; }
            else if (e.Key == Key.Up) { selected = Math.Max(selected - 1, 0); Draw(); e.Handled = true; }
            else if (e.Key == Key.Enter && shown.Count > 0) { e.Handled = true; Go(shown[selected]); }
        }, RoutingStrategies.Tunnel);
        Draw();
        return (MenuShell(shell), box);
    }
}
