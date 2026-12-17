using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Um item do O QUE MUDOU. O NOVIDADES.md marca os nomes com **negrito**, e a tela mostrava os asteriscos; agora o
/// trecho sai em negrito de verdade, e cada item ganha uma etiqueta (NOVO, CORRIGIDO ou MELHOROU) para dar para
/// passar o olho. O texto do item continua inteiro.
/// </summary>
public partial class MainWindow
{
    internal static (string Tag, string Color) WhatsNewKind(string item)
    {
        var text = item.TrimStart();
        // pula o emoji do começo ("🖱️ Corrigido: ...")
        var start = 0;
        while (start < text.Length && !char.IsLetterOrDigit(text[start]) && text[start] != '*') start++;
        var head = text[start..].TrimStart('*', ' ');
        bool Starts(params string[] words) => words.Any(w => head.StartsWith(w, StringComparison.OrdinalIgnoreCase));
        if (Starts("Corrigido", "Corrigida", "Correção")) return ("CORRIGIDO", "#FFD166");
        if (Starts("Novo", "Nova", "Página nova", "Item novo", "Tela nova") || head.Contains(" novo:", StringComparison.OrdinalIgnoreCase)
            || head.Contains(" nova:", StringComparison.OrdinalIgnoreCase)) return ("NOVO", "#3DDC97");
        return ("MELHOROU", "#B8B2C6");
    }

    /// <summary>Os trechos do item: (texto, em negrito?), cortando nos pares de **.</summary>
    internal static List<(string Text, bool Bold)> WhatsNewRuns(string item)
    {
        var runs = new List<(string, bool)>();
        var parts = item.Split("**");
        // asteriscos sem par (número par de pedaços): o último pedaço volta a ser texto comum, com os ** dele
        var paired = parts.Length % 2 == 1;
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            var bold = i % 2 == 1 && (paired || i < parts.Length - 1);
            runs.Add((!paired && i == parts.Length - 1 ? "**" + parts[i] : parts[i], bold));
        }
        return runs;
    }

    /// <summary>
    /// O item em título + frase, como no canvas: o que vem antes dos dois-pontos (ou o primeiro trecho em negrito) vira
    /// o título; o resto, a frase. O emoji do começo sai (a etiqueta já diz o que é). Sem dois-pontos nem negrito: só a frase.
    /// </summary>
    internal static (string? Title, string Body) WhatsNewSplit(string item)
    {
        var text = item.Trim();
        var start = 0;
        while (start < text.Length && !char.IsLetterOrDigit(text[start]) && text[start] != '*') start++;
        text = text[start..];
        var colon = text.IndexOf(": ", StringComparison.Ordinal);
        // dois-pontos dentro de um negrito ("**Launcher do Rafa 4: visual novo.** ..."): não corta ali, senão o negrito
        // fica sem par e a tela mostra os asteriscos
        if (colon > 0 && System.Text.RegularExpressions.Regex.Matches(text[..colon], @"\*\*").Count % 2 == 1) colon = -1;
        if (colon is > 2 and <= 48)
        {
            var title = text[..colon].Replace("**", "").Trim();
            // "Corrigido: ..." e "Página nova: **Ranking**. ..." — a etiqueta já diz isso; o título é o assunto
            var rest = text[(colon + 2)..].Trim();
            var generic = new[] { "Corrigido", "Corrigida", "Correção", "Novo", "Nova", "Página nova", "Item novo", "Tela nova", "Passo novo na primeira abertura" };
            if (!generic.Any(g => title.Equals(g, StringComparison.OrdinalIgnoreCase)))
                return (title, rest.Length > 0 ? char.ToUpper(rest[0]) + rest[1..] : rest);
            text = rest;
        }
        var open = text.IndexOf("**", StringComparison.Ordinal);
        var close = open >= 0 ? text.IndexOf("**", open + 2, StringComparison.Ordinal) : -1;
        // só quando o negrito abre a frase ("**Comunidade**. Junta o Mural..."): no meio do texto ele não é o assunto
        if (open == 0 && close > 2 && close <= 50)
        {
            var rest = text[(close + 2)..].TrimStart('.', ' ', ':');
            return (text[2..close].Trim(), rest.Length > 0 ? char.ToUpper(rest[0]) + rest[1..] : rest);
        }
        return (null, text.Length > 0 ? char.ToUpper(text[0]) + text[1..] : text);
    }

    // ícones da maquete (lucide): sparkles, wrench, trending-up
    private const string IcoSparkles = "M9.94,15.5 A2,2 0 0 0 8.5,14.06 L2.37,12.48 A0.5,0.5 0 0 1 2.37,11.52 L8.5,9.94 A2,2 0 0 0 9.94,8.5 L11.52,2.37 A0.5,0.5 0 0 1 12.48,2.37 L14.06,8.5 A2,2 0 0 0 15.5,9.94 L21.63,11.52 A0.5,0.5 0 0 1 21.63,12.48 L15.5,14.06 A2,2 0 0 0 14.06,15.5 L12.48,21.63 A0.5,0.5 0 0 1 11.52,21.63 Z M20,3 L20,7 M22,5 L18,5";
    private const string IcoWrench = "M14.7,6.3 A1,1 0 0 0 14.7,7.7 L16.3,9.3 A1,1 0 0 0 17.7,9.3 L21.47,5.53 A6,6 0 0 1 13.53,13.47 L6.62,20.38 A2.12,2.12 0 0 1 3.62,17.38 L10.53,10.47 A6,6 0 0 1 18.47,2.53 Z";
    private const string IcoTrend = "M22,7 L13.5,15.5 L8.5,10.5 L2,17 M16,7 L22,7 L22,13";

    /// <summary>O ícone quadrado da maquete (.li .o): 32×32, cantos de 10, a cor do tipo com fundo da mesma cor bem fraco.</summary>
    private static Border IconSquare(string data, string color, double size = 32)
    {
        var c = Color.Parse(color);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(0x22, c.R, c.G, c.B)),
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(data), Width = size * 0.45, Height = size * 0.45, Stretch = Stretch.Uniform,
                Stroke = new SolidColorBrush(c), StrokeThickness = 2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    /// <summary>Um item do O QUE MUDOU como na maquete: um cartão de vidro com o ícone do tipo, o título e a frase.</summary>
    private Control WhatsNewItem(string item)
    {
        var (tag, _) = WhatsNewKind(item);
        var (icon, color) = tag switch { "NOVO" => (IcoSparkles, "#3DDC97"), "CORRIGIDO" => (IcoWrench, "#FFD166"), _ => (IcoTrend, "#3DDC97") };
        // o tipo sai do texto em português; o que aparece, no idioma do launcher (report #221)
        var (title, body) = WhatsNewSplit(Tr.News(item));
        var col = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        if (title is not null)
            col.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        var text = new TextBlock { FontSize = 11, Foreground = new SolidColorBrush(Color.Parse(title is null ? "#E6DFF0" : "#A79FB7")), TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        foreach (var (part, bold) in WhatsNewRuns(body))
        {
            var run = new Run(part) { FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal };
            if (bold) run.Foreground = Brushes.White;
            text.Inlines!.Add(run);
        }
        col.Children.Add(text);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var sq = IconSquare(icon, color);
        sq.Margin = new Thickness(0, 0, 11, 0);
        sq.VerticalAlignment = VerticalAlignment.Top;
        ToolTip.SetTip(sq, T(tag));
        row.Children.Add(sq);
        Grid.SetColumn(col, 1);
        row.Children.Add(col);
        return new Border
        {
            Padding = new Thickness(12), CornerRadius = new CornerRadius(12), Child = row,
            Background = new SolidColorBrush(Color.Parse("#B80E0A14")), BorderBrush = new SolidColorBrush(Color.Parse("#17FFFFFF")), BorderThickness = new Thickness(1),
        };
    }
}
