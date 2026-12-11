using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Comunidade: Mural, Vídeos, Ranking e Reports num item só do menu, com abas em cima de cada página (eram três itens
/// separados, e o menu tinha 9). A ordem é a que o Rafa pediu (11/12): Mural e Vídeos primeiro. As páginas são as
/// mesmas de antes; a aba só troca de uma para a outra. Os vídeos são de cada port e moram na página do port: a aba
/// leva até a galeria do port escolhido.
/// </summary>
public partial class MainWindow
{
    private Border? _communityLast;

    /// <summary>O mural só existe com o servidor do launcher ou a caixinha ligados (ou com recados já carregados).</summary>
    private bool MuralAvailable => Online.Enabled(_cfg) || DonateOn || _mural.Count > 0;

    private void InitCommunity()
    {
        foreach (var page in new[] { MuralOverlay, RankingOverlay, ReportsOverlay })
        {
            if (page.Child is not Border { Child: DockPanel dock }) continue;
            var strip = CommunityStrip(page);
            DockPanel.SetDock(strip, Dock.Top);
            dock.Children.Insert(0, strip);
        }
        NavMuralBtn.Click += (_, _) => OpenCommunity(_communityLast);
        NavRankingBtn.IsVisible = NavReportsBtn.IsVisible = false;
    }

    /// <summary>Abre a Comunidade na aba pedida (sem pedir: a última usada; na primeira vez, o Mural).</summary>
    private void OpenCommunity(Border? page = null)
    {
        page ??= MuralOverlay;
        if (page == MuralOverlay && !MuralAvailable) page = RankingOverlay;
        _communityLast = page;
        OpenPage(page, page == RankingOverlay ? OpenRanking : page == ReportsOverlay ? OpenReports : OpenMural);
    }

    /// <summary>A faixa de abas de uma das páginas (a aba da própria página fica acesa).</summary>
    private Control CommunityStrip(Border owner)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        Button Tab(string text, Border? page, Action click)
        {
            var b = new Button { Classes = { "porttab" }, Content = text, FontSize = 13, Padding = new Thickness(10, 5), Margin = new Thickness(0, 0, 4, 0) };
            if (page == owner) b.Classes.Add("selected");
            b.Click += (_, _) => click();
            row.Children.Add(b);
            return b;
        }
        var mural = Tab(T("Mural"), MuralOverlay, () => OpenCommunity(MuralOverlay));
        owner.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && owner.IsVisible) mural.IsVisible = MuralAvailable; };
        var videos = Tab(T("Vídeos"), null, OpenCommunityVideos);
        ToolTip.SetTip(videos, T("Os vídeos de quem joga ficam na página de cada port: abre a galeria do port escolhido."));
        Tab(T("Ranking"), RankingOverlay, () => OpenCommunity(RankingOverlay));
        Tab(T("Reports"), ReportsOverlay, () => OpenCommunity(ReportsOverlay));
        return new Border
        {
            BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF")), BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 0, 0, 12), Child = row,
        };
    }

    /// <summary>A aba Vídeos: a galeria do port escolhido, na página dele.</summary>
    private void OpenCommunityVideos()
    {
        ClosePages();
        ShowPortView();
        Avalonia.Threading.Dispatcher.UIThread.Post(ScrollToVideos, Avalonia.Threading.DispatcherPriority.Background);
    }
}
