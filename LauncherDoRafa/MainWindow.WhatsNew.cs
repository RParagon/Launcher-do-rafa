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

    private Control WhatsNewItem(string item)
    {
        var (tag, color) = WhatsNewKind(item);
        var brush = new SolidColorBrush(Color.Parse(color));
        var text = new TextBlock { FontSize = 12.5, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
        foreach (var (part, bold) in WhatsNewRuns(item))
            text.Inlines!.Add(new Run(part) { FontWeight = bold ? FontWeight.Bold : FontWeight.Normal });
        var badge = new Border
        {
            Width = 76, Height = 19, CornerRadius = new CornerRadius(9.5), BorderBrush = brush, BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 12, 0),
            Child = new TextBlock { Text = T(tag), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 0.8, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        row.Children.Add(badge);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }
}
