using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// A escolha do mod menu, no botão MOD MENU ao lado do JOGAR: o LDR Menu (o nosso, no SDK do Z-ROX), o Menu do Rafa
/// (ScriptHook VI) ou o Z-ROX (mods/zrox), os dois do Z-ROX ligados de dentro do port pelo Carregador do Rafa. Os três
/// vêm no mesmo pacote; a escolha fica nas preferências e cada partida vai para o painel com o mod menu usado
/// ("engine"), para comparar os três com o tempo. O quarto cartão não é um mod menu: é o co-op na mesma tela (o 4 Players
/// Co-op, do vyksav) ligado no port escolhido, no lugar do mod menu (ModMenu.EngineCoop4).
/// </summary>
public partial class MainWindow
{
    private void InitModEngine()
    {
        ModEngineBtn.Click += (_, _) => ShowModEngineMenu();
        RefreshModEngine();
    }

    private void RefreshModEngine()
    {
        var engine = ModMenuEngine;
        ModEngineText.Text = engine switch
        {
            ModMenu.EngineLrafa => "LDR Menu",
            ModMenu.EngineZrox => "Z-ROX",
            ModMenu.EngineCoop4 => T("Co-op na mesma tela"),
            _ => T("Menu do Rafa"),
        };
        ToolTip.SetTip(ModPlayBtn, engine switch
        {
            ModMenu.EngineLrafa => T("Ligado, o JOGAR abre com o LDR Menu (NOVO, modo história), no idioma do launcher: no jogo, F4 ou RB + seta esquerda no controle abre o menu. Atalhos: F5 veículo, F6 armas, F7 tira o procurado, F8 nunca procurado, F9 invencível."),
            ModMenu.EngineZrox => T("Ligado, o JOGAR abre com o Z-ROX (EM TESTE, modo história): no jogo, F4 ou RB + seta esquerda no controle abre o menu. Atalhos: F5 veículo, F6 armas, F7 tira o procurado, F8 nunca procurado, F9 invencível, F10 companheiro, F11 objeto."),
            ModMenu.EngineCoop4 => T("Ligado, o JOGAR abre este port com o co-op na mesma tela (4 Players Co-op, EM TESTE, modo história): ligue de 2 a 4 controles antes de abrir; cada controle a mais vira um personagem. Ctrl + 6 liga a câmera que acompanha todo mundo. Sem mod menu nessa partida."),
            _ => T("Ligado, o JOGAR abre com o Menu do Rafa (EM TESTE, modo história): no jogo, F4 ou RB + seta esquerda no controle abre o menu. Pode travar o jogo: se acontecer, conte no Discord."),
        });
    }

    private void ShowModEngineMenu()
    {
        // Cartões grandes, um por mod menu, com o escolhido em destaque (antes eram linhas de menu miúdas).
        var flyout = new Flyout { Placement = PlacementMode.TopEdgeAlignedLeft, ShowMode = FlyoutShowMode.Standard };
        flyout.Content = ModEngineCards(() => flyout.Hide());
        flyout.ShowAt(ModEngineBtn);
    }

    /// <summary>Os cartões do seletor de mod menu (público para a prévia desenhar sem abrir o flyout).</summary>
    public Control ModEngineCards(Action close)
    {
        var list = new StackPanel { Spacing = 8, Width = 360, Margin = new Avalonia.Thickness(4) };
        list.Children.Add(new TextBlock { Text = T("ESCOLHA O MOD MENU"), FontSize = 11, FontWeight = FontWeight.Black, LetterSpacing = 1.5,
                                          Foreground = new SolidColorBrush(Color.Parse("#FF7AA2")), Margin = new Avalonia.Thickness(2, 0, 0, 2) });
        foreach (var (engine, title, badge, badgeColor, about) in new[]
        {
            (ModMenu.EngineLrafa, "LDR MENU", T("RECOMENDADO"), "#3DDC97", T("O nosso mod menu completo, no idioma do launcher: Modo Deus, teleporte com lugares salvos, veículos, armas, procurado, personagens, roupas, clima, noclip.")),
            (ModMenu.EngineShvi, T("MENU DO RAFA"), "SCRIPTHOOK VI", "#9AA0FF", T("Pelo ScriptHook VI: em português, com controle e atalhos F5 a F9.")),
            (ModMenu.EngineZrox, "Z-ROX", T("EM TESTE"), "#FFD166", T("Trocar de personagem, roupas, companheiro, objetos, sem NPCs, noclip, pular missão. O menu é desenhado pelo próprio jogo.")),
            (ModMenu.EngineCoop4, T("CO-OP NA MESMA TELA"), T("NOVO"), "#F58C1A", T("De 2 a 4 pessoas no mesmo PC, neste port: cada controle a mais vira um personagem (4 Players Co-op, do vyksav). Entra no lugar do mod menu. Para escolher o controle do protagonista, use o port 4 Players Co-op.")),
        })
        {
            var on = ModMenuEngine == engine;
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            // a bolinha de escolha
            head.Children.Add(new Border
            {
                Width = 16, Height = 16, CornerRadius = new Avalonia.CornerRadius(8), VerticalAlignment = VerticalAlignment.Center,
                BorderThickness = new Avalonia.Thickness(2), BorderBrush = new SolidColorBrush(Color.Parse(on ? "#FF7AA2" : "#66FFFFFF")),
                Child = on ? new Border { Width = 8, Height = 8, CornerRadius = new Avalonia.CornerRadius(4), Background = new SolidColorBrush(Color.Parse("#FF7AA2")),
                                          HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null,
            });
            head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Black, FontSize = 14, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(new Border
            {
                CornerRadius = new Avalonia.CornerRadius(5), Padding = new Avalonia.Thickness(6, 1), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.Parse(badgeColor)) { Opacity = 0.2 },
                Child = new TextBlock { Text = badge, FontSize = 9, FontWeight = FontWeight.Black, LetterSpacing = 0.5, Foreground = new SolidColorBrush(Color.Parse(badgeColor)) },
            });
            var card = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = new Cursor(StandardCursorType.Hand),
                Padding = new Avalonia.Thickness(12, 10), CornerRadius = new Avalonia.CornerRadius(10), BorderThickness = new Avalonia.Thickness(on ? 2 : 1),
                Background = new SolidColorBrush(Color.Parse(on ? "#2EFF2A6D" : "#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(on ? "#FF7AA2" : "#26FFFFFF")),
                Content = new StackPanel
                {
                    Spacing = 5,
                    Children =
                    {
                        head,
                        new TextBlock { Text = about, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Avalonia.Thickness(24, 0, 0, 0),
                                        Foreground = new SolidColorBrush(Color.Parse("#C8FFFFFF")) },
                    },
                },
            };
            ToolTip.SetTip(card, on ? T("Este é o mod menu escolhido.") : T("Clique para usar este mod menu."));
            card.Click += (_, _) => { close(); SetModEngine(engine); };
            list.Children.Add(card);
        }
        if (ModMenuEngine == ModMenu.EngineLrafa) list.Children.Add(LdrKeysRow(close));
        return list;
    }

    /// <summary>
    /// TECLAS DO MOD MENU: abre a tela das teclas do LDR Menu (a tecla do menu e cada atalho, com a câmera lenta que antes
    /// tinha um seletor só dela aqui) e as teclas fixas do port.
    /// </summary>
    private Control LdrKeysRow(Action close)
    {
        var btn = new Button { Content = T("TECLAS DO MOD MENU"), FontSize = 11, Padding = new Avalonia.Thickness(12, 5), VerticalAlignment = VerticalAlignment.Center };
        btn.Classes.Add("ghost");
        ToolTip.SetTip(btn, T("Escolher as teclas do LDR Menu (o mod menu) e ver as teclas fixas do port"));
        btn.Click += (_, _) => { close(); OpenLdrKeys(); };
        var label = new TextBlock { Text = T("LDR Menu: escolha a tecla do menu e de cada atalho"), FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
                                    VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(2, 0, 10, 0) };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { label, btn }, Margin = new Avalonia.Thickness(0, 4, 0, 0) };
        Grid.SetColumn(btn, 1);
        return row;
    }

    private void SetModEngine(string engine)
    {
        if (ModMenuEngine == engine && _settings.ModMenuEngineChosen) return;
        _settings.ModMenuEngine = engine;
        _settings.ModMenuEngineChosen = true;
        _settings.Save();
        RefreshModEngine();
        SetStatus(engine switch
        {
            ModMenu.EngineLrafa => T("Mod menu: LDR Menu. Ligue a chavinha e clique em JOGAR; no jogo, F4 abre o menu."),
            ModMenu.EngineZrox => T("Mod menu: Z-ROX (em teste). Ligue a chavinha e clique em JOGAR; no jogo, F4 abre o menu."),
            ModMenu.EngineCoop4 => T("Co-op na mesma tela escolhido. Ligue os controles e a chavinha e clique em JOGAR: cada controle a mais vira um personagem."),
            _ => T("Mod menu: Menu do Rafa. Ligue a chavinha e clique em JOGAR; no jogo, F4 abre o menu."),
        }, Green);
    }
}
