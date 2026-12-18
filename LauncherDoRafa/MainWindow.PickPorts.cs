using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// O passo "quais ports você quer testar?" da primeira abertura (pedido do Rafa, 11/12): com quase 30 ports, o menu
/// lateral começa só com o Donnie, e a pessoa marca aqui os que quer por perto. Os marcados ficam no menu lateral
/// mesmo antes de instalar; os outros continuam na Biblioteca. Quem já tem algum port instalado não vê esta tela.
/// </summary>
public partial class MainWindow
{
    private readonly HashSet<string> _pickChosen = [];

    /// <summary>O port foi marcado na escolha (ou trazido pelo "Deixar no menu") e ainda aparece no menu sem instalar.</summary>
    private bool IsWanted(string port) => _settings.WantedPorts.Contains(port);

    private void InitPickPorts()
    {
        PickPortsSkipBtn.Click += (_, _) => ClosePickPorts(save: false);
        PickPortsDoneBtn.Click += (_, _) => ClosePickPorts(save: true);
    }

    /// <summary>Abre a escolha se ela ainda não foi feita. true = abriu (quem chamou não abre mais nada por cima).</summary>
    private bool OfferPickPorts()
    {
        if (_settings.PortsPicked) return false;
        // quem já usa o launcher (tem port instalado) já tem a lista dele: não pergunta
        if (AllPorts.Any(p => !IsTopKey(p) && IsPortInstalled(p)) || AllPorts.Length < 4)
        {
            _settings.PortsPicked = true;
            _settings.Save();
            return false;
        }
        OpenPickPorts();
        return true;
    }

    private bool _pickAll;

    /// <summary>Os ports oferecidos: os da marca da placa da pessoa (ou todos), fora os antigos.</summary>
    private List<string> PickPortsOffered(bool all)
    {
        var mine = SuggestedGpu();
        return AllPorts.Where(p => !IsTopKey(p) && !OldPorts.Contains(p))
            .Where(p => all || mine is null || VendorOf(p) == mine || VendorOf(p) == "both")
            .OrderByDescending(SessionsOf).ToList();
    }

    private void OpenPickPorts()
    {
        _pickChosen.Clear();
        _pickAll = SuggestedGpu() is null;
        if (RecommendedPort() is { } rec && PickPortsOffered(false).Contains(rec)) _pickChosen.Add(rec);
        var gpu = GpuName();
        PickPortsSub.Text = (gpu.Length > 0 ? F("Sua placa: {0}.", gpu) + " " : "")
            + T("Só os escolhidos vão para o menu. Os outros continuam na Biblioteca.");
        BuildPickPorts();
        WizardStrip(PickPortsWizard, "ports");
        PickPortsOverlay.IsVisible = true;
    }

    private void BuildPickPorts()
    {
        PickPortsFilters.Children.Clear();
        var mineCount = PickPortsOffered(false).Count;
        var allCount = PickPortsOffered(true).Count;
        if (SuggestedGpu() is not null && mineCount != allCount)
            foreach (var (all, label) in new[] { (false, F("Para a sua placa · {0}", mineCount)), (true, F("Todos · {0}", allCount)) })
            {
                var f = new Button { Classes = { "libfilter" }, Content = new TextBlock { Text = label } };
                f.Classes.Set("selected", all == _pickAll);
                f.Click += (_, _) => { _pickAll = all; BuildPickPorts(); };
                PickPortsFilters.Children.Add(f);
            }
        PickPortsGrid.Children.Clear();
        PickPortsGrid.Children.Add(PickTile(null));
        foreach (var port in PickPortsOffered(_pickAll)) PickPortsGrid.Children.Add(PickTile(port));
        var n = _pickChosen.Count;
        PickPortsNote.Text = (n == 0 ? T("Nenhum escolhido: só o Donnie no menu.") : n == 1 ? T("1 escolhido, mais o Donnie.") : F("{0} escolhidos, mais o Donnie.", n))
            + " " + T("Nada é baixado agora: você instala quando quiser.");
    }

    /// <summary>Um port da escolha, com a capa (null = o Donnie, sempre no menu e travado).</summary>
    private Control PickTile(string? port)
    {
        var info = InfoOf(port ?? Donnie.Key);
        var on = port is not null && _pickChosen.Contains(port);
        var layers = new Grid();
        var img = new Image { Source = port is null ? DonnieCover() ?? Cover() : PortThumbFor(port, 240) ?? Cover(), Stretch = Stretch.UniformToFill }; // v4: a arte nova de cada port, como na Biblioteca
        RenderOptions.SetBitmapInterpolationMode(img, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        layers.Children.Add(img);
        if (port is not null)
        {
            layers.Children.Add(new Border
            {
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Color.Parse("#F507020F"), 0), new GradientStop(Color.Parse("#9907020F"), 0.24), new GradientStop(Color.Parse("#0007020F"), 0.5) },
                },
            });
            layers.Children.Add(new TextBlock
            {
                // o nome em Bebas, branco, como nos cartões da Biblioteca
                Text = info.Name.ToUpper(Tr.Culture), FontFamily = new FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"),
                FontSize = info.Name.Length > 12 ? 17 : 21, TextWrapping = TextWrapping.Wrap, LineHeight = info.Name.Length > 12 ? 16 : 20,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 6, 5), Foreground = Brushes.White,
                Effect = new DropShadowEffect { BlurRadius = 6, OffsetX = 0, OffsetY = 2, Color = Colors.Black, Opacity = 0.9 },
            });
        }
        // a marca no canto: o cadeado do Donnie, o ✓ dos escolhidos, o círculo vazio dos outros
        layers.Children.Add(new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 6, 6, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(Color.Parse(port is null ? "#FFD166" : on ? "#FF2A6D" : "#9907020F")),
            BorderBrush = new SolidColorBrush(Color.Parse(port is null ? "#FFD166" : on ? "#FF2A6D" : "#B3FFFFFF")), BorderThickness = new Thickness(1.5),
            Child = port is null
                ? new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse("M3,5 L3,3.5 A3,3 0 0 1 9,3.5 L9,5 L10,5 L10,11 L2,11 L2,5 Z M4.5,5 L7.5,5 L7.5,3.5 A1.5,1.5 0 0 0 4.5,3.5 Z"),
                    Width = 9, Height = 10, Stretch = Stretch.Uniform, Fill = new SolidColorBrush(Color.Parse("#0C0915")),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                }
                : new TextBlock
                {
                    Text = on ? "✓" : "", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
        });
        var cover = new Border
        {
            Height = 104, CornerRadius = new CornerRadius(12), ClipToBounds = true, BorderThickness = new Thickness(2), Child = layers,
            BorderBrush = new SolidColorBrush(Color.Parse(port is null ? "#FFD166" : on ? "#FF2A6D" : "#1FFFFFFF")),
        };
        var known = port is not null && _portHealth.TryGetValue(port, out var h) && h.Sessions >= 20;
        var status = port is null ? T("Sempre no menu")
            : known && _portHealth.TryGetValue(port, out var hh) ? F("{0}% sem cair", Math.Round((1 - hh.Rate) * 100)) : T("Poucos dados");
        var text = new StackPanel
        {
            Margin = new Thickness(2, 6, 0, 0),
            Children =
            {
                new TextBlock { Text = status, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse(port is null ? "#FFD166" : "#A39DB0")), TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        var b = new Button
        {
            Classes = { "libcard" }, Width = 102, Margin = new Thickness(0, 0, 12, 12),
            Content = new StackPanel { Children = { cover, text } },
        };
        ToolTip.SetTip(b, port is null ? T("O Donnie fica sempre no menu.") : info.About);
        if (port is not null)
            b.Click += (_, _) =>
            {
                if (!_pickChosen.Remove(port)) _pickChosen.Add(port);
                BuildPickPorts();
            };
        return b;
    }

    private void ClosePickPorts(bool save)
    {
        PickPortsOverlay.IsVisible = false;
        _settings.PortsPicked = true;
        if (save)
            foreach (var port in _pickChosen)
                if (!_settings.WantedPorts.Contains(port)) _settings.WantedPorts.Add(port);
        _settings.Save();
        ApplySidebarVendor();
        // primeira abertura, nada instalado: a tela já abre no port que funciona para a placa (não no da abertura)
        if (!AnyPortInstalled && FirstRunTarget(save ? PickPortsOffered(true).Where(_pickChosen.Contains).ToList() : [], RecommendedPort()) is { } target
            && target != _settings.Gpu)
            _ = SwitchVendorAsync(target);
        // o "Tudo pronto" (primeira abertura), já com o port para onde foi
        Avalonia.Threading.Dispatcher.UIThread.Post(NextOnboardingStep, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>
    /// Para onde a primeira abertura vai depois da escolha: o recomendado para a placa (o que menos cai, com dados), se a
    /// pessoa marcou ele ou não marcou nenhum; senão, o primeiro que ela marcou. null = fica onde está (o Donnie).
    /// </summary>
    public static string? FirstRunTarget(IReadOnlyList<string> chosen, string? recommended) =>
        recommended is not null && (chosen.Count == 0 || chosen.Contains(recommended)) ? recommended : chosen.FirstOrDefault();

    /// <summary>Tira o port do menu lateral (ele continua na Biblioteca). Só para os marcados que não estão instalados.</summary>
    private void Unwant(string port)
    {
        if (!_settings.WantedPorts.Remove(port)) return;
        _settings.Save();
        ApplySidebarVendor();
    }
}
