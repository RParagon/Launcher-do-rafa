using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace LauncherDoRafa;

/// <summary>
/// A biblioteca EM FILEIRAS (pedido do Rafa, ideia do layout de console): uma fileira de capas por assunto, cada uma
/// andando para o lado. Jogados recentemente, Para a sua placa, Novos no launcher, Todos os ports e os arquivados. É uma das
/// ordens da biblioteca ("Em fileiras") e a do modo TV. No controle, ←/→ anda na fileira e ↑/↓ troca de fileira.
/// </summary>
public partial class MainWindow
{
    /// <summary>A altura do título de cada fileira (com o espaço até as capas).</summary>
    private const double ShelfHead = 28;

    /// <summary>Em fileiras: a ordem escolhida, sem busca (a busca mostra a grade, com tudo que achou).</summary>
    private bool ShelvesOn => _settings.LibrarySort == "fileiras" && _libSearch.Length == 0;

    /// <summary>As fileiras: o que entra em cada uma (respeitando o filtro de cima: Todos, NVIDIA, AMD, Instalados...).</summary>
    public static List<(string Title, List<string> Ports)> ShelfPlan(
        IReadOnlyList<string> order, Func<string, bool> passes, Func<string, bool> archived, Func<string, bool> installed,
        IReadOnlyDictionary<string, DateTime> usedAt, string current, string? mine, string? recommended,
        Func<string, string> vendorOf, Func<string, (int Sessions, double Rate)> health, Func<string, int> addedIndex)
    {
        var shown = order.Where(passes).ToList();
        var main = shown.Where(p => !archived(p) || p == current).ToList();
        var shelves = new List<(string, List<string>)>();
        void Add(string title, IEnumerable<string> ports)
        {
            var list = ports.Distinct().ToList();
            if (list.Count > 0) shelves.Add((title, list));
        }
        // o port aberto agora e os jogados (ou instalados), do mais recente para o mais antigo
        Add("Jogados recentemente", shown
            .Where(p => p == current || usedAt.ContainsKey(p) || installed(p))
            .OrderByDescending(p => p == current ? DateTime.MaxValue : usedAt.TryGetValue(p, out var t) ? t : DateTime.MinValue)
            .Take(12));
        // os da marca da placa que menos caem (com dados), o recomendado na frente
        if (mine is not null)
            Add("Para a sua placa", main
                .Where(p => vendorOf(p) == mine || vendorOf(p) == "both")
                .Where(p => p == recommended || health(p).Sessions >= 20)
                .OrderBy(p => p == recommended ? 0 : 1).ThenBy(p => health(p).Rate)
                .Take(10));
        Add("Novos no launcher", main.OrderByDescending(addedIndex).Take(8));
        Add("Todos os ports", main);
        Add("Arquivados", shown.Where(p => archived(p) && p != current));
        return shelves;
    }

    private void BuildShelves(string? mine, string? recommended)
    {
        var plan = ShelfPlan(LibraryOrder().ToList(), PassesFilter, IsArchived, IsInstalledHere, _settings.PortUsedAt, PortKey, mine, recommended,
            VendorOf, p => _portHealth.TryGetValue(p, out var h) ? (h.Sessions, h.Rate) : (0, 0), AddedIndex);
        foreach (var (title, ports) in plan)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var port in ports) row.Children.Add(BuildLibraryCard(port, IsInstalledHere(port), mine, recommended == port));
            var scroll = new ScrollViewer
            {
                Classes = { "shelf" }, Content = row,
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            };
            LibraryShelves.Children.Add(new StackPanel { Children = { ShelfHeader(T(title), ports.Count, scroll), scroll } });
        }
        LibraryEmpty.IsVisible = plan.Count == 0;
        LibraryEmpty.Text = T("Nenhum port neste filtro.");
        SizeLibraryCovers();
    }

    private bool IsInstalledHere(string port) => HasFolder && _settings.InstalledFor(_settings.GamePath, port) is not null || _demoInstalled.Contains(port);

    private bool PassesFilter(string port)
    {
        var vendor = VendorOf(port);
        return _libFilter switch
        {
            "installed" => IsInstalledHere(port),
            "nvidia" or "amd" => vendor == _libFilter || vendor == "both",
            "backup" => OnlyBackup(port),
            _ => true,
        };
    }

    /// <summary>O título da fileira, quantos tem e as setinhas ‹ › (para o mouse; o controle anda pelas capas).</summary>
    private Grid ShelfHeader(string title, int count, ScrollViewer scroll)
    {
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = ShelfHead - 6, Margin = new Thickness(2, 0, 12, 6) };
        head.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#F2EEF8")), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = count.ToString(), FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#8F86A3")), VerticalAlignment = VerticalAlignment.Center },
            },
        });
        var arrows = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        Button Arrow(string glyph, int dir)
        {
            var b = new Button { Classes = { "libfilter" }, Focusable = false, Padding = new Thickness(8, 0), Height = 20, Content = new TextBlock { Text = glyph, FontSize = 12, FontWeight = FontWeight.Bold } };
            b.Click += (_, _) => ScrollShelf(scroll, dir * Math.Max(1, Math.Floor(scroll.Viewport.Width / ShelfStep(scroll)) - 1));
            return b;
        }
        var left = Arrow("‹", -1);
        var right = Arrow("›", 1);
        arrows.Children.Add(left);
        arrows.Children.Add(right);
        Grid.SetColumn(arrows, 1);
        head.Children.Add(arrows);
        void Sync()
        {
            var max = scroll.Extent.Width - scroll.Viewport.Width;
            arrows.IsVisible = max > 1;
            left.IsEnabled = scroll.Offset.X > 1;
            right.IsEnabled = scroll.Offset.X < max - 1;
        }
        scroll.ScrollChanged += (_, _) => Sync();
        scroll.SizeChanged += (_, _) => Sync();
        return head;
    }

    /// <summary>A largura de uma capa com o espaço até a próxima.</summary>
    private static double ShelfStep(ScrollViewer shelf) =>
        shelf.Content is StackPanel { Children: [Control first, ..] } ? first.Bounds.Width + first.Margin.Right : 160;

    /// <summary>Anda <paramref name="cards"/> capas para o lado, parando sempre com uma capa inteira na borda.</summary>
    private static void ScrollShelf(ScrollViewer shelf, double cards)
    {
        var step = ShelfStep(shelf);
        var max = Math.Max(0, shelf.Extent.Width - shelf.Viewport.Width);
        var to = Math.Clamp((Math.Round(shelf.Offset.X / step) + cards) * step, 0, max);
        shelf.Offset = new Vector(to, 0);
    }

    /// <summary>A roda do mouse com Shift (ou a roda de lado) em cima de uma fileira: anda nela, uma capa por vez.</summary>
    private bool ShelfWheel(PointerWheelEventArgs e)
    {
        if (!ShelvesOn || e.Source is not Visual v) return false;
        var shelf = v.GetSelfAndVisualAncestors().OfType<ScrollViewer>().FirstOrDefault(s => s.Classes.Contains("shelf"));
        if (shelf is null) return false;
        var sideways = e.Delta.X != 0 ? e.Delta.X : e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? e.Delta.Y : 0;
        if (sideways == 0) return false;
        ScrollShelf(shelf, -Math.Sign(sideways));
        return true;
    }
}
