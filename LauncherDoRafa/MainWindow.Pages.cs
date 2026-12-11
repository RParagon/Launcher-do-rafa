using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Saves, Mods, Pastas, Presente de Natal, Relatórios e Mural como páginas: aparecem no lugar da biblioteca (a área de conteúdo),
/// com a barra lateral e a de cima ainda à vista e clicáveis, em vez de janelas por cima de tudo. O item do menu acende
/// com a página aberta. São as mesmas telas de antes, só que encaixadas nessa área.
/// </summary>
public partial class MainWindow
{
    private (Border Page, Button? Nav)[] Pages => [(SavesOverlay, NavSavesBtn), (ExtraModsOverlay, NavExtraModsBtn), (FoldersOverlay, NavFoldersBtn), (RankingOverlay, NavMuralBtn), (HistoryOverlay, NavHistoryBtn), (ModsOverlay, ModsBtn), (CoopOverlay, NavCoopBtn), (ReportsOverlay, NavMuralBtn), (MuralOverlay, NavMuralBtn)];

    private void InitPages()
    {
        foreach (var (page, _) in Pages)
        {
            page.Background = new SolidColorBrush(Color.Parse("#0B0912"));
            page.BoxShadow = BoxShadows.Parse("inset 14 0 24 -14 #8C000000"); // a sombra do menu lateral por cima da página
            if (page.Child is Border card)
            {
                card.Width = double.NaN;
                card.HorizontalAlignment = HorizontalAlignment.Stretch;
                card.VerticalAlignment = VerticalAlignment.Stretch;
                // página, não janela: sem moldura em volta (o conteúdo tem os cartões dele), sem X nem PRONTO
                card.Margin = new Thickness(16, 4, 16, 14);
                card.Padding = new Thickness(0);
                card.Background = Brushes.Transparent;
                card.BorderThickness = new Thickness(0);
                card.CornerRadius = new CornerRadius(0);
            }
            // as páginas já redesenhadas não têm mais o cartão em volta: o conteúdo fica direto na página
            page.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) RefreshNav(); };
        }
        PlacePages();
        // a faixa de aviso (versão nova...) tem lugar reservado em cima do conteúdo: as páginas descem junto
        UpdateBanner.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) PlacePages(); };
        InitCommunity();
    }

    /// <summary>As páginas ocupam só a área de conteúdo (à direita da barra lateral e abaixo da barra de cima).</summary>
    private double? _pagesLeft;
    private void PlacePages(double? width = null)
    {
        var left = width ?? _pagesLeft ?? ShellGrid.ColumnDefinitions[0].Width.Value;
        _pagesLeft = left;
        var top = 44 + (UpdateBanner.IsVisible ? UpdateBanner.Bounds.Height + 8 : 0);
        foreach (var (page, _) in Pages) page.Margin = new Thickness(left, top, 0, 0);
    }

    /// <summary>Abre uma página do menu (fecha a que estiver aberta e as configurações).</summary>
    private void OpenPage(Border page, Action open)
    {
        if (SettingsOverlay.IsVisible) CloseSettings();
        foreach (var (p, _) in Pages) if (p != page) p.IsVisible = false;
        open();
        RefreshNav();
    }

    private void ClosePages()
    {
        foreach (var (p, _) in Pages) p.IsVisible = false;
    }

    /// <summary>O item do menu aceso: o da página aberta; sem página, a Biblioteca (se ela estiver à vista).</summary>
    private void RefreshNav()
    {
        var open = Pages.FirstOrDefault(p => p.Page.IsVisible);
        // Mural, Ranking e Reports dividem o item Comunidade: ele acende com qualquer um dos três aberto
        foreach (var group in Pages.Where(p => p.Nav is not null && p.Nav != ModsBtn).GroupBy(p => p.Nav!))
            group.Key.Classes.Set("selected", group.Any(p => p.Page.IsVisible));
        NavHomeBtn.Classes.Set("selected", open.Page is null && LibraryShown);
    }
}
