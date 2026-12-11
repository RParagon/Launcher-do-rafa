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

    private Control WhatsNewItem(string item)
    {
        var (tag, color) = WhatsNewKind(item);
        var brush = new SolidColorBrush(Color.Parse(color));
        var (title, body) = WhatsNewSplit(item);
        var col = new StackPanel { Spacing = 1 };
        if (title is not null)
            col.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        var text = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(title is null ? "#FFFFFF" : "#D5CFE2")), TextWrapping = TextWrapping.Wrap, LineHeight = 17 };
        foreach (var (part, bold) in WhatsNewRuns(body))
            text.Inlines!.Add(new Run(part) { FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal });
        col.Children.Add(text);
        var badge = new Border
        {
            Width = 76, Height = 20, CornerRadius = new CornerRadius(10), BorderBrush = brush, BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 12, 0),
            Child = new TextBlock { Text = T(tag), FontSize = 9.5, FontWeight = FontWeight.Bold, LetterSpacing = 1, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        row.Children.Add(badge);
        Grid.SetColumn(col, 1);
        row.Children.Add(col);
        return row;
    }
}
