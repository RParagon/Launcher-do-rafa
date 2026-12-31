using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Multiplayer, aba AMERICASM: a lista pública de servidores do AmericasM (AmericasM.cs). O ENTRAR abre o programa dele no
/// servidor escolhido; sem ele no PC, a página leva para o site.
/// </summary>
public partial class MainWindow
{
    private List<AmericasMServer>? _amServers;
    private DateTime _amAt;
    private bool _amOffline, _amInstalled;
    private Task? _amLoad;
    private string _amNote = "";
    private IBrush _amNoteBrush = Brushes.White;

    private void OpenAmericasM()
    {
        _amNote = "";
        AmericasMScroll.Offset = default;
        AmericasMOverlay.IsVisible = true;
        RenderAmericasM();
        _ = LoadAmericasMAsync(force: false);
    }

    private Task LoadAmericasMAsync(bool force)
    {
        if (PreviewMode) return Task.CompletedTask;
        if (!force && _amServers is not null && DateTime.UtcNow - _amAt < TimeSpan.FromSeconds(15)) return Task.CompletedTask;
        if (_amLoad is { IsCompleted: false } running) return running;
        return _amLoad = Load();

        async Task Load()
        {
            var list = await AmericasM.ListAsync(_cts.Token);
            _amInstalled = AmericasM.Installed();
            _amOffline = list is null;
            if (list is not null) { _amServers = list; _amAt = DateTime.UtcNow; }
            if (AmericasMOverlay.IsVisible) RenderAmericasM();
        }
    }

    private void RenderAmericasM()
    {
        AmericasMTop.Children.Clear();
        AmericasMPanel.Children.Clear();

        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        bar.Children.Add(new TextBlock
        {
            Text = _amServers is { } all ? F("{0} servidores abertos agora · {1} jogando", all.Count, all.Sum(s => s.Players)) : "",
            FontSize = 11, FontWeight = FontWeight.Bold, Foreground = IaMuted, VerticalAlignment = VerticalAlignment.Center,
        });
        var refresh = ServersButton(T("ATUALIZAR"), primary: false);
        refresh.Click += async (_, _) => await LoadAmericasMAsync(force: true);
        Grid.SetColumn(refresh, 1);
        bar.Children.Add(refresh);
        AmericasMTop.Children.Add(bar);
        if (_amNote.Length > 0)
            AmericasMTop.Children.Add(new TextBlock { Text = _amNote, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = _amNoteBrush, TextWrapping = TextWrapping.Wrap });

        if (_amServers is null)
        {
            AmericasMPanel.Children.Add(ServersInfo(_amOffline ? T("Não deu para ler a lista do AmericasM agora. Veja a internet e tente ATUALIZAR daqui a pouco.")
                                                              : T("Carregando os servidores..."), _amOffline ? Yellow : IaMuted));
            return;
        }
        if (!_amInstalled) AmericasMPanel.Children.Add(AmericasMMissing());
        foreach (var s in _amServers) AmericasMPanel.Children.Add(AmericasMRow(s));
        if (_amServers.Count == 0) AmericasMPanel.Children.Add(ServersInfo(T("Nenhum servidor aberto agora."), IaMuted));
    }

    private Border AmericasMMissing()
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(new TextBlock
        {
            Text = OperatingSystem.IsWindows() ? T("O AmericasM não está neste PC. Ele é um programa separado: instale pelo site dele e volte aqui para entrar.")
                                               : T("Entrar nos servidores do AmericasM pelo launcher funciona só no Windows por enquanto."),
            FontSize = 12.5, Foreground = IaText2, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, LineHeight = 18,
        });
        var get = ServersButton(T("ABRIR O SITE"), primary: true);
        get.Margin = new Thickness(12, 0, 0, 0);
        get.Click += (_, _) => OpenUrl(AmericasM.DownloadPage);
        Grid.SetColumn(get, 1);
        row.Children.Add(get);
        return new Border { Background = ServersCard, BorderBrush = ServersCardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12), Child = row };
    }

    private Border AmericasMRow(AmericasMServer s)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var info = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock { Text = s.Name, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
        if (s.Description.Length > 0)
            info.Children.Add(new TextBlock { Text = s.Description, FontSize = 11.5, Foreground = IaMuted, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis });
        string[] facts = [s.Version.Length > 0 ? F("versão {0}", s.Version) : "", s.Whitelist ? T("whitelist") : "", .. s.Tags];
        var line = string.Join(" · ", facts.Where(f => f.Length > 0));
        if (line.Length > 0)
            info.Children.Add(new TextBlock { Text = line, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#8C85A0")), TextTrimming = TextTrimming.CharacterEllipsis });
        grid.Children.Add(info);

        var count = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0), MinWidth = 64 };
        count.Children.Add(new TextBlock
        {
            Text = s.MaxPlayers > 0 ? $"{s.Players}/{s.MaxPlayers}" : s.Players.ToString(), FontSize = 17, FontWeight = FontWeight.Black,
            Foreground = s.Full ? Yellow : s.Players > 0 ? Green : Brushes.White, HorizontalAlignment = HorizontalAlignment.Right,
        });
        count.Children.Add(new TextBlock { Text = s.Full ? T("cheio") : T("jogando"), FontSize = 10, Foreground = IaMuted, HorizontalAlignment = HorizontalAlignment.Right });
        Grid.SetColumn(count, 1);
        grid.Children.Add(count);

        var join = ServersButton(T("ENTRAR"), primary: true);
        join.IsEnabled = _amInstalled && !s.Full;
        join.Click += (_, _) => JoinAmericasM(s);
        Grid.SetColumn(join, 2);
        grid.Children.Add(join);
        return new Border
        {
            Background = ServersCard, BorderBrush = ServersCardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 11), Child = grid,
        };
    }

    private void JoinAmericasM(AmericasMServer server)
    {
        if (SaveBackups.GameRunning())
            (_amNote, _amNoteBrush) = (T("Feche o jogo antes de entrar num servidor do AmericasM."), Yellow);
        else
        {
            try
            {
                AmericasM.Join(server.Id);
                (_amNote, _amNoteBrush) = (F("Abrindo o AmericasM em {0}...", server.Name), Green);
            }
            catch { (_amNote, _amNoteBrush) = (T("Não deu para abrir o AmericasM. Abra ele uma vez pelo atalho e tente de novo."), Yellow); }
        }
        RenderAmericasM();
    }

    /// <summary>Prévia: "americasm" (instalado) e "americasmfalta" (sem o programa no PC).</summary>
    private void DemoAmericasM(string state)
    {
        _amInstalled = state == "americasm";
        _amServers = AmericasM.Parse("""
            [
             {"server_id":"cta:00000000000000000000000000000001","name":"Cidade Exemplo RP","description":"Polícia, gangues e empregos.","tags":["rp","br"],"players":12,"max_players":64,"server_version":"6.5.2","whitelisted":true},
             {"server_id":"cta:00000000000000000000000000000002","name":"Freeroam Example EU","description":"","tags":["freeroam"],"players":32,"max_players":32,"server_version":"6.5.1"},
             {"server_id":"cta:00000000000000000000000000000003","name":"Servidor com um nome bem comprido para ver onde o texto corta na lista","description":"Uma descrição comprida, para conferir se ela quebra em duas linhas sem passar por cima do número de jogadores nem do botão de entrar.","tags":[],"players":0,"max_players":128}
            ]
            """);
        _amAt = DateTime.UtcNow;
        DemoLibrary(collapsed: false);
        OpenPage(AmericasMOverlay, OpenAmericasM);
    }
}
