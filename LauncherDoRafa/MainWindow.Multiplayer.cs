using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Multiplayer: os SERVIDORES (os do sixm, abertos a todos), o CO-OP (a sala com os amigos, pelo link) e o AMERICASM num item só do
/// menu, com abas em cima, como a Comunidade. As páginas são as mesmas de antes; a aba só troca de uma para a outra.
/// Sem o co-op (online desligado ou o PC sem suporte), a aba CO-OP some e o Multiplayer abre nos SERVIDORES.
/// </summary>
public partial class MainWindow
{
    private Border? _multiplayerLast;

    /// <summary>O co-op pode ser usado aqui (era a regra do item CO-OP do menu).</summary>
    private bool CoopAvailable => PreviewMode || (Coop.Supported && Online.Enabled(_cfg));

    private void InitMultiplayer()
    {
        foreach (var page in new[] { CoopOverlay, ServersOverlay, AmericasMOverlay })
        {
            var dock = page.Child as DockPanel ?? (page.Child as Panel)?.Children.OfType<DockPanel>().FirstOrDefault();
            if (dock is null) continue;
            var head = MultiplayerHeader(page);
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Insert(0, head);
        }
        NavCoopBtn.IsVisible = false; // o co-op agora é uma aba do Multiplayer
        NavServersBtn.Click += (_, _) => OpenMultiplayer(_multiplayerLast);
    }

    /// <summary>Abre o Multiplayer na aba pedida (sem pedir: a última usada; na primeira vez, os SERVIDORES).</summary>
    private void OpenMultiplayer(Border? page = null)
    {
        page ??= ServersOverlay;
        if (page == CoopOverlay && !CoopAvailable) page = ServersOverlay;
        _multiplayerLast = page;
        if (page == CoopOverlay) OpenPage(CoopOverlay, OpenCoop);
        else if (page == AmericasMOverlay) OpenPage(AmericasMOverlay, OpenAmericasM);
        else OpenPage(ServersOverlay, OpenServers);
    }

    /// <summary>A faixa de abas (SERVIDORES | CO-OP | AMERICASM) e a frase que diz a diferença entre elas.</summary>
    private Control MultiplayerHeader(Border owner)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 6, 0, 0) };
        Button Tab(Control content, Border page)
        {
            var b = new Button { Classes = { "commtab" }, Content = content };
            if (page == owner) b.Classes.Add("selected");
            b.Click += (_, _) => OpenMultiplayer(page);
            row.Children.Add(b);
            return b;
        }

        var soon = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#26FF2A6D")), BorderBrush = new SolidColorBrush(Color.Parse("#73FF6A95")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(5, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = T("EM BREVE"), FontSize = 8.5, FontWeight = FontWeight.Black, FontFamily = FontFamily.Default, LetterSpacing = 0.6, Foreground = new SolidColorBrush(Color.Parse("#FF8AAE")) },
        };
        var servers = Tab(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { new TextBlock { Text = T("Servidores").ToUpper(Tr.Culture), VerticalAlignment = VerticalAlignment.Center }, soon },
        }, ServersOverlay);
        ToolTip.SetTip(servers, T("Servidores: entre nos servidores de outros jogadores pelo sixm"));
        // o CO-OP em segundo (pedido do Rafa, 14/12): os servidores são a aba principal do Multiplayer
        var coop = Tab(new TextBlock { Text = T("Co-op").ToUpper(Tr.Culture) }, CoopOverlay);
        ToolTip.SetTip(coop, T("Jogar com amigos: crie uma sala e mande o link"));
        ToolTip.SetTip(Tab(new TextBlock { Text = "AMERICASM" }, AmericasMOverlay), T("Os servidores do AmericasM, um multiplayer com programa próprio"));

        var note = new TextBlock
        {
            Text = owner == CoopOverlay ? T("Sala privada: só entra quem você chamar pelo link.")
                 : owner == AmericasMOverlay ? T("Servidores abertos do AmericasM: qualquer um entra, menos nos que têm whitelist.")
                                        : T("Servidores abertos, estilo RP: qualquer um entra. Nos ports do larp."),
            FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#B8B2C6")), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 6, 0, 0),
        };
        // a aba e o selo acompanham o lançamento e o co-op, a cada vez que a página aparece
        void Sync() { coop.IsVisible = CoopAvailable; soon.IsVisible = !ServersUnlocked; }
        owner.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && owner.IsVisible) Sync(); };
        Sync();
        return new StackPanel { Margin = new Thickness(0, 0, 0, 8), Children = { row, note } };
    }
}
