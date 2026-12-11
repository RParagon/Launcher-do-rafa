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

    /// <summary>Os ports oferecidos: os da marca da placa da pessoa (ou todos, sem placa conhecida), fora os antigos.</summary>
    private List<string> PickPortsOffered()
    {
        var mine = SuggestedGpu();
        return AllPorts.Where(p => !IsTopKey(p) && !OldPorts.Contains(p))
            .Where(p => mine is null || VendorOf(p) == mine || VendorOf(p) == "both")
            .OrderByDescending(SessionsOf).ToList();
    }

    private void OpenPickPorts()
    {
        _pickChosen.Clear();
        if (RecommendedPort() is { } rec && PickPortsOffered().Contains(rec)) _pickChosen.Add(rec);
        var mine = SuggestedGpu();
        PickPortsSub.Text = mine is null
            ? T("O Donnie já vem no menu. Marque os outros que quiser por perto: eles ficam no menu lateral, prontos para instalar. O resto continua na Biblioteca.")
            : F("O Donnie já vem no menu. Estes são os ports para a sua placa ({0}): marque os que quiser por perto. O resto continua na Biblioteca.", mine == "amd" ? "AMD" : "NVIDIA");
        BuildPickPorts();
        PickPortsOverlay.IsVisible = true;
    }

    private void BuildPickPorts()
    {
        PickPortsGrid.Children.Clear();
        PickPortsGrid.Children.Add(PickTile(null));
        foreach (var port in PickPortsOffered()) PickPortsGrid.Children.Add(PickTile(port));
        var n = _pickChosen.Count;
        PickPortsNote.Text = n == 0 ? T("Nenhum marcado: só o Donnie no menu.") : n == 1 ? T("1 port marcado.") : F("{0} ports marcados.", n);
    }

    /// <summary>Um port da escolha (null = o Donnie, sempre marcado e travado).</summary>
    private Control PickTile(string? port)
    {
        var info = InfoOf(port ?? Donnie.Key);
        var on = port is null || _pickChosen.Contains(port);
        var color = port is null ? "#FF2A6D" : PortTileColor(port);
        var thumb = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.Parse(color)),
            Child = new TextBlock
            {
                Text = PortInitials(info.Name), FontSize = 12, FontWeight = FontWeight.Black, Foreground = new SolidColorBrush(Color.Parse("#0C0915")),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
        text.Children.Add(new TextBlock { Text = info.Name, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
        var health = port is not null && _portHealth.TryGetValue(port, out var h) && h.Sessions >= 50
            ? F("{0}% sem cair", Math.Round((1 - h.Rate) * 100)) : null;
        text.Children.Add(new TextBlock
        {
            Text = port is null ? T("sempre no menu") : health ?? F("por {0}", info.Owner),
            FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#99FFFFFF")), TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var mark = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.Parse(on ? "#FF2A6D" : "#00000000")),
            BorderBrush = new SolidColorBrush(Color.Parse(on ? "#FF2A6D" : "#66FFFFFF")), BorderThickness = new Thickness(1.5),
            Child = new TextBlock
            {
                Text = on ? "✓" : "", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        row.Children.Add(thumb);
        Grid.SetColumn(text, 1); row.Children.Add(text);
        Grid.SetColumn(mark, 2); row.Children.Add(mark);
        var b = new Button
        {
            Width = 262, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(10, 8), CornerRadius = new CornerRadius(10),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = row, IsEnabled = port is not null, Opacity = 1,
            Background = new SolidColorBrush(Color.Parse(on ? "#26FF2A6D" : "#0FFFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse(on ? "#99FF2A6D" : "#1FFFFFFF")), BorderThickness = new Thickness(1),
        };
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
    }

    /// <summary>Tira o port do menu lateral (ele continua na Biblioteca). Só para os marcados que não estão instalados.</summary>
    private void Unwant(string port)
    {
        if (!_settings.WantedPorts.Remove(port)) return;
        _settings.Save();
        ApplySidebarVendor();
    }
}
