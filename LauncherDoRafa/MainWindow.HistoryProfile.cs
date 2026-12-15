using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// HISTÓRICO > o perfil no ranking de jogadores: as horas do histórico são as mesmas que o ranking conta, então em cima
/// das partidas fica o cartão da pessoa (o apelido, a posição, as horas dos últimos 7 dias e o port mais jogado) e o
/// botão VER NO RANKING, que abre COMUNIDADE > RANKING > JOGADORES. Sem servidor configurado, o cartão não aparece.
/// </summary>
public partial class MainWindow
{
    private PlayerRankBoard? _historyRank;
    private bool _historyRankFailed;
    private int _historyRankLoad;

    private async Task LoadHistoryProfileAsync()
    {
        if (PreviewMode || !Online.Enabled(_cfg)) return;
        var load = ++_historyRankLoad;
        try
        {
            var board = await PlayersRank.LoadAsync(_cfg, 7, _settings.InstallId, _cts.Token);
            if (load != _historyRankLoad) return;
            _historyRankFailed = board is null;
            if (board is not null)
            {
                _historyRank = board;
                if (_playersDays == 7) _playersBoard = board; // a página do ranking abre já com ela
            }
            if (HistoryOverlay.IsVisible) RenderHistoryProfile();
        }
        catch (OperationCanceledException) { }
    }

    private void RenderHistoryProfile()
    {
        var board = _historyRank ?? (_playersBoard is { Days: 7 } pb ? pb : null);
        HistoryProfile.IsVisible = (PreviewMode || Online.Enabled(_cfg)) && PlayersRankUnlocked && (board is not null || _historyRankFailed || _settings.Sessions.Count > 0);
        if (!HistoryProfile.IsVisible) return;
        var me = board?.Me;
        var (title, line) = PlayersRank.Profile(me, board?.Players ?? 0, board is null && !_historyRankFailed, board is null && _historyRankFailed);

        var initial = new TextBlock
        {
            Text = PlayersRank.Initial(me?.Name), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 26, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 0, 0),
        };
        var avatar = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(23), Background = (IBrush)this.FindResource("PlayGradient")!, Child = initial,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0),
        };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        if (me is { Hidden: true }) head.Children.Add(VersionPill(T("TIRADO PELA MODERAÇÃO"), "#FF9AA5"));
        else if (me is { Shown: true, Place: { } place }) head.Children.Add(VersionPill(F("VOCÊ É O #{0}", place), "#3DDC97"));
        var info = new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = T("SEU PERFIL NO RANKING"), FontSize = 9.5, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.2, Foreground = IaMuted },
                head,
                new TextBlock { Text = line, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#B8B2C6")), TextWrapping = TextWrapping.Wrap },
            },
        };
        var open = new Button
        {
            Classes = { "ghost" }, Content = me is { Shown: true } || me is { Hidden: true } ? T("VER NO RANKING") : T("ESCOLHER APELIDO"), Height = 34, Padding = new Thickness(16, 0), FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
        };
        ToolTip.SetTip(open, T("Abre COMUNIDADE > RANKING > JOGADORES: quem mais joga, em horas, com a sua posição."));
        open.Click += (_, _) => OpenPlayersRankFromHistory();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        grid.Children.Add(avatar);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);
        Grid.SetColumn(open, 2);
        grid.Children.Add(open);
        HistoryProfile.Child = new Border
        {
            Classes = { "pagecard" }, Padding = new Thickness(14, 10), Child = grid,
            BorderBrush = new SolidColorBrush(Color.Parse(me is { Shown: true } ? "#73FF6A95" : "#337C5CFF")), BorderThickness = new Thickness(1),
        };
    }

    /// <summary>VER NO RANKING: COMUNIDADE > RANKING > JOGADORES, nos 7 dias (o período do cartão).</summary>
    private void OpenPlayersRankFromHistory()
    {
        _rankMode = "jogadores";
        if (_playersDays != 7) { _playersDays = 7; if (_historyRank is not null) _playersBoard = _historyRank; }
        MarkSeen(NewRankPlayers);
        OpenCommunity(RankingOverlay);
    }
}
