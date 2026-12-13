using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>
/// A barra de cima sem espaço (janela pequena com a barra lateral aberta: as abas do port, as estrelas, o online, as
/// ferramentas e os botões da janela passavam da largura, e o X de fechar saía da janela). Compacta por etapas, só o
/// necessário, e volta ao normal quando a janela cresce:
///   1  o online só com o número ("730"; a frase inteira continua na dica)
///   2  as abas do port mais justas
///   3  o idioma só com o globo
///   4  sem o online
/// </summary>
public partial class MainWindow
{
    private int _topBarLevel;
    private string _onlineLong = "";
    private string _onlineShort = "";
    private bool _fittingTopBar;

    private void InitTopBarFit()
    {
        TopBar.SizeChanged += (_, _) => Dispatcher.UIThread.Post(FitTopBar);
        foreach (var c in new Control[] { PortTabs, BarTitle, UpdatePill, StarsCount, PadBtn, DonateBtn, SavesBtn, FoldersBtn, SettingsBtn, OnlineBox })
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Dispatcher.UIThread.Post(FitTopBar); };
        UpdatePillText.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) Dispatcher.UIThread.Post(FitTopBar); };
        InitSideColumns();
    }

    private void FitTopBar()
    {
        if (_fittingTopBar || TopBar.Bounds.Width <= 0) return;
        _fittingTopBar = true;
        try
        {
            for (var level = 0; level <= 4; level++)
            {
                ApplyTopBarLevel(level);
                var inf = Avalonia.Size.Infinity;
                TopLeft.Measure(inf); TopTools.Measure(inf); WinButtons.Measure(inf);
                var need = TopLeft.DesiredSize.Width + TopTools.DesiredSize.Width + WinButtons.DesiredSize.Width;
                if (need <= TopBar.Bounds.Width + 0.5) break;
            }
            TopBar.InvalidateMeasure();
        }
        finally { _fittingTopBar = false; }
    }

    private void ApplyTopBarLevel(int level)
    {
        _topBarLevel = level;
        if (_onlineLong.Length > 0) OnlineText.Text = level >= 1 ? _onlineShort : _onlineLong;
        foreach (var tab in PortTabs.Children.OfType<Button>())
        {
            tab.Padding = level >= 2 ? new Thickness(6, 6, 6, 3) : new Thickness(10, 6, 10, 3);
            if (tab.Content is TextBlock t) { t.FontSize = level >= 2 ? 14.5 : 16; t.LetterSpacing = level >= 2 ? 0.7 : 1.3; }
        }
        PortTabs.Spacing = level >= 2 ? 0 : 2;
        LanguageText.IsVisible = level < 3;
        OnlineBox.MaxWidth = level >= 4 ? 0 : double.PositiveInfinity;
        OnlineBox.Opacity = level >= 4 ? 0 : 1;
        OnlineBox.Margin = new Thickness(level >= 4 ? 0 : 6, 0, 0, 0);
    }
}

/// <summary>
/// CONFIGURAR e Configurações têm três colunas: as seções, o conteúdo e uma dica à direita (fixa). Com pouco espaço
/// (janela pequena com a barra lateral aberta), o conteúdo do meio ficava espremido e cortava os nomes das opções: a dica
/// da direita sai até a janela crescer de novo.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<Grid, (GridLength Gap, GridLength Side)> _sideColumns = [];

    private void InitSideColumns()
    {
        foreach (var page in new Control[] { SettingsOverlay, FoldersOverlay })
            foreach (var g in page.GetLogicalDescendants().OfType<Grid>())
            {
                var cols = g.ColumnDefinitions;
                if (cols.Count != 5 || !cols[2].Width.IsStar || !cols[4].Width.IsAbsolute || cols[4].Width.Value < 150) continue;
                _sideColumns[g] = (cols[3].Width, cols[4].Width);
                g.SizeChanged += (_, _) => FitSideColumns(g);
            }
    }

    private void FitSideColumns(Grid g)
    {
        if (!_sideColumns.TryGetValue(g, out var orig) || g.Bounds.Width <= 0) return;
        var cols = g.ColumnDefinitions;
        var fixedLeft = cols[0].Width.IsAbsolute ? cols[0].Width.Value : 0;
        var center = g.Bounds.Width - fixedLeft - cols[1].Width.Value - orig.Gap.Value - orig.Side.Value;
        var squeeze = center < 430; // o conteúdo do meio precisa disso para os nomes das opções caberem ao lado da escolha
        if (squeeze == (cols[4].Width.Value == 0)) return;
        cols[3].Width = squeeze ? new GridLength(0) : orig.Gap;
        cols[4].Width = squeeze ? new GridLength(0) : orig.Side;
        foreach (var side in g.Children.OfType<Control>().Where(c => Grid.GetColumn(c) == 4))
        {
            side.ClipToBounds = true;
            side.IsHitTestVisible = !squeeze;
            side.Opacity = squeeze ? 0 : 1;
        }
    }
}
