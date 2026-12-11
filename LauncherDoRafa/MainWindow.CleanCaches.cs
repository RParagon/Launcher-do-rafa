using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// LIBERAR ESPAÇO, no topo do ESPAÇO USADO (Configurações): o pessoal não achava onde limpar o cache (Discord, 11/12/2026).
/// Um botão que apaga de uma vez o cache de shaders de todos os ports e o do Windows e do driver da placa de vídeo
/// (SystemCaches: o D3DSCache e as pastas da NVIDIA, AMD e Intel em AppData, que é onde o disco enche sem ninguém ver),
/// e uma linha só para o do Windows e do driver. Nunca saves nem configurações. O ⋯ de cada port na Biblioteca também
/// leva para cá ("Limpar o cache…"), já com o cache dele esperando o CONFIRMAR.
/// </summary>
public partial class MainWindow
{
    /// <summary>As marcas do "clique de novo para confirmar" (o mesmo _clearArmed das linhas de cada port).</summary>
    private const string ArmAll = "<todos os caches>", ArmSystem = "<cache do windows>";

    /// <summary>O bloco LIBERAR ESPAÇO: quanto dá para liberar e o botão que limpa tudo.</summary>
    private Control SpaceCleanupHeader(List<SpacePart> parts, CancellationToken ct)
    {
        var caches = parts.Where(p => p.CacheDir is { } c && Directory.Exists(c)).Select(p => p.CacheDir!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var system = PreviewMode ? [] : SystemCaches.Dirs();
        var title = new TextBlock { Text = T("Disco cheio? Limpe os caches"), FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White };
        var note = new TextBlock
        {
            Text = T("Apaga o cache de shaders de todos os ports e o do Windows e da placa de vídeo. Saves e configurações ficam. O jogo monta os shaders de novo (engasga no começo; pré-compilar resolve)."),
            FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#B8B2C6")), TextWrapping = TextWrapping.Wrap,
        };
        var btn = new Button { Content = _clearArmed == ArmAll ? T("CONFIRMAR") : T("LIMPAR TODOS OS CACHES"), Padding = new Thickness(14, 8), FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                               IsEnabled = caches.Count + system.Count > 0 || PreviewMode };
        btn.Classes.Add(_clearArmed == ArmAll ? "primary" : "ghost");
        ToolTip.SetTip(btn, T("Apaga o cache de shaders de todos os ports e o do Windows e da placa de vídeo (o jogo monta de novo)"));
        btn.Click += async (_, _) => await ClearAllCachesAsync();
        var texts = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Children = { title, note } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { texts, btn } };
        Grid.SetColumn(btn, 1);
        _ = Task.Run(() => caches.Concat(system).Sum(d => FolderSize(d, ct)), ct).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully || ct.IsCancellationRequested) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                title.Text = t.Result > 0 ? F("Disco cheio? Dá para liberar {0}", Size(t.Result)) : T("Os caches já estão vazios"));
        }, TaskScheduler.Default);
        return new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10), Margin = new Thickness(0, 2, 0, 4),
            Background = new SolidColorBrush(Color.Parse("#14FF7AA2")), BorderBrush = new SolidColorBrush(Color.Parse("#40FF7AA2")), BorderThickness = new Thickness(1),
            Child = grid,
        };
    }

    /// <summary>A linha do cache do Windows e do driver (fora do launcher: não entra no total), com o LIMPAR dela. null = não há.</summary>
    private Control? SystemCacheRow(CancellationToken ct)
    {
        var dirs = PreviewMode ? [] : SystemCaches.Dirs();
        if (dirs.Count == 0 && !PreviewMode) return null;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(0, 2, 0, 0) };
        row.Children.Add(new Avalonia.Controls.Shapes.Ellipse { Width = 9, Height = 9, Stroke = new SolidColorBrush(Color.Parse("#CCFFFFFF")), StrokeThickness = 1.5,
                                                               VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        var name = new TextBlock { Text = T("Cache do Windows e da placa de vídeo"), FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
                                   VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(name, T("Fora do launcher, no AppData do Windows: o cache de shaders do DirectX (D3DSCache) e o do driver (NVIDIA, AMD, Intel). É de todos os jogos do PC.")
                             + (dirs.Count > 0 ? "\n" + string.Join("\n", dirs) : ""));
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        var size = new TextBlock { Text = PreviewMode ? "15,9 GB" : "…", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#CCFFFFFF")), VerticalAlignment = VerticalAlignment.Center,
                                   Margin = new Thickness(10, 0), MinWidth = 70, TextAlignment = TextAlignment.Right };
        Grid.SetColumn(size, 2);
        row.Children.Add(size);
        var clear = new Button { Content = _clearArmed == ArmSystem ? T("CONFIRMAR") : T("LIMPAR CACHE"), Padding = new Thickness(10, 5), FontSize = 10 };
        clear.Classes.Add("ghost");
        ToolTip.SetTip(clear, T("Apaga o cache de shaders do Windows e do driver (todos os jogos montam de novo)"));
        clear.Click += async (_, _) => await ClearAllCachesAsync(systemOnly: true);
        Grid.SetColumn(clear, 3);
        row.Children.Add(clear);
        if (!PreviewMode)
            _ = Task.Run(() => dirs.Sum(d => FolderSize(d, ct)), ct).ContinueWith(t =>
            {
                if (!t.IsCompletedSuccessfully || ct.IsCancellationRequested) return;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => size.Text = Size(t.Result));
            }, TaskScheduler.Default);
        return row;
    }

    /// <summary>
    /// Apaga os caches de shaders: os de todos os ports e os do Windows e do driver (ou só estes). Dois cliques (o segundo
    /// confirma). O que estiver em uso por outro programa fica. Com o cache dos ports apagado, a pré-compilação feita não
    /// vale mais.
    /// </summary>
    private async Task ClearAllCachesAsync(bool systemOnly = false)
    {
        if (_foldersBusy) return;
        if (FoldersBlockedReason() is { } why) { FoldersNote.Foreground = Yellow; FoldersNote.Text = why; return; }
        var arm = systemOnly ? ArmSystem : ArmAll;
        if (_clearArmed != arm)
        {
            _clearArmed = arm;
            OpenFolders();
            FoldersNote.Foreground = Yellow;
            FoldersNote.Text = systemOnly
                ? T("Clique em CONFIRMAR para apagar o cache de shaders do Windows e da placa de vídeo. É de todos os jogos do PC: cada um monta o dele de novo.")
                : T("Clique em CONFIRMAR para apagar o cache de shaders de todos os ports e o do Windows e da placa de vídeo. Os saves ficam. O jogo vai montar tudo de novo.");
            return;
        }
        _clearArmed = null;
        _foldersBusy = true;
        FoldersList.IsEnabled = FoldersSummary.IsEnabled = false;
        FoldersNote.Foreground = Yellow;
        FoldersNote.Text = T("Apagando...");
        try
        {
            var dirs = SystemCaches.Dirs();
            if (!systemOnly)
                dirs.AddRange(SpaceParts().Where(p => p.CacheDir is { } c && Directory.Exists(c)).Select(p => p.CacheDir!).Distinct(StringComparer.OrdinalIgnoreCase));
            long freed = 0;
            foreach (var dir in dirs) freed += await PortData.ClearAsync(dir);
            if (!systemOnly)
            {
                _settings.Preloads.Clear(); // sem cache, nenhuma pré-compilação feita vale mais
                _settings.Save();
                RefreshPreloadStatus();
            }
            OpenFolders();
            FoldersNote.Foreground = Green;
            FoldersNote.Text = F("✓ {0} liberados.", Size(freed));
        }
        catch (Exception ex)
        {
            FoldersNote.Foreground = Red;
            FoldersNote.Text = F("Não deu para apagar: {0}", ex.Message);
        }
        finally
        {
            _foldersBusy = false;
            FoldersList.IsEnabled = FoldersSummary.IsEnabled = true;
        }
    }

    /// <summary>"Limpar o cache…" no ⋯ do port: abre o ESPAÇO USADO com o cache dele já esperando o CONFIRMAR.</summary>
    private void OpenClearCacheOf(string port)
    {
        if (SpaceParts().FirstOrDefault(p => p.Port == port)?.CacheDir is not { } cache || !Directory.Exists(cache)) { OpenFolders(); return; }
        _clearArmed = cache;
        OpenFolders();
        FoldersNote.Foreground = Yellow;
        FoldersNote.Text = F("Clique em CONFIRMAR, na linha do {0}, para apagar o cache de shaders dele. O jogo vai montar tudo de novo.", InfoOf(port).Name);
    }
}
