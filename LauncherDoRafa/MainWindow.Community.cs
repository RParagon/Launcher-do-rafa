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
            var dock = page.Child as DockPanel ?? (page.Child as Border)?.Child as DockPanel;
            if (dock is null) continue;
            var head = CommunityHeader(page);
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Insert(0, head);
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

    /// <summary>
    /// O cabeçalho das páginas da Comunidade: o título (o mesmo nome do menu), a frase da aba, a ação da aba à direita
    /// e a faixa de abas, com a da própria página acesa.
    /// </summary>
    private Control CommunityHeader(Border owner)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Button Tab(string text, Border? page, Action click)
        {
            var b = new Button { Classes = { "pagetab" }, Content = text };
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

        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        title.Children.Add(new TextBlock { Classes = { "h1" }, Text = T("Comunidade") });
        title.Children.Add(new TextBlock
        {
            Classes = { "sub" },
            Text = owner == RankingOverlay ? T("Ranking do PortWatch, relatórios, recados e vídeos de quem joga.")
                 : owner == ReportsOverlay ? T("Reporte um problema, acompanhe os seus e veja os mais comuns de cada port.")
                 : T("Recados de quem apoia o projeto, vídeos, ranking e relatórios de quem joga."),
        });
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 6) };
        top.Children.Add(title);
        if (owner == RankingOverlay)
        {
            var site = new Button
            {
                Classes = { "ghost" }, Content = T("ABRIR O PORTWATCH"), Height = 32, Padding = new Thickness(14, 0), VerticalAlignment = VerticalAlignment.Bottom,
            };
            site.Click += (_, _) => OpenUrl(PortWatch.SiteUrl);
            Grid.SetColumn(site, 1);
            top.Children.Add(site);
        }
        var box = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        box.Children.Add(top);
        box.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF")), BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
        return box;
    }

    /// <summary>A aba Vídeos: a galeria do port escolhido, na página dele.</summary>
    private void OpenCommunityVideos()
    {
        ClosePages();
        ShowPortView();
        Avalonia.Threading.Dispatcher.UIThread.Post(ScrollToVideos, Avalonia.Threading.DispatcherPriority.Background);
    }
}
