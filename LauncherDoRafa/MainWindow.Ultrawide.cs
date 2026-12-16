using Avalonia.Controls;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// O aviso do Ultrawide num monitor 16:9 (report #205, 16/12): o VI-Ultrawide ligado num monitor 4K 16:9 não muda a
/// imagem, mas mexe no jogo na memória (26 alterações) e monta a tela no tamanho do monitor, à toa. O launcher não
/// desliga sozinho: avisa no CONFIGURAR, embaixo da opção, e no JOGAR (a nota fica na barra de status com o jogo aberto).
/// </summary>
public partial class MainWindow
{
    /// <summary>As opções de Ultrawide do CONFIGURAR que ganham o aviso (o valor "1" é o ligado).</summary>
    private static bool IsUltrawideVar(string var) => var is "LP_ULTRAWIDE" or "VICTORY_ULTRAWIDE";

    /// <summary>Daqui para cima (largura / altura) é ultrawide: 21:9 dá 2,33 e 32:9 dá 3,56; o 16:9 dá 1,78 e o 16:10, 1,6.</summary>
    public const double UltrawideMinRatio = 2.0;

    /// <summary>Todos os tamanhos de tela são até 16:10 / 16:9 (nenhum mais largo que 2:1)?</summary>
    public static bool NoWideScreen(IEnumerable<(int Width, int Height)> screens) =>
        screens.Any() && screens.All(s => s.Height > 0 && (double)s.Width / s.Height < UltrawideMinRatio);

    /// <summary>Nenhum monitor deste PC é ultrawide; size é o do principal ("3840x2160"). Na prévia, um 4K 16:9.</summary>
    private bool NoWideMonitor(out string size)
    {
        if (PreviewMode) { size = "3840x2160"; return true; }
        size = "";
        try
        {
            var all = Screens.All.Select(s => (s.Bounds.Width, s.Bounds.Height)).ToList();
            if (Screens.Primary is { } p) size = $"{p.Bounds.Width}x{p.Bounds.Height}";
            return NoWideScreen(all);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Ultrawide: não deu para ler os monitores: {ex.Message}");
            return false; // sem saber, nada de aviso
        }
    }

    private string UltrawideWarning(string size) =>
        F("O Ultrawide está ligado, mas o seu monitor não é ultrawide ({0}). Ele só serve para monitor 21:9 ou 32:9: aqui não muda a imagem e só mexe no jogo à toa, o que pode causar quedas. Desligue em CONFIGURAR.", size);

    /// <summary>A linha amarela embaixo da opção de Ultrawide no CONFIGURAR: aparece com ela ligada num monitor 16:9.</summary>
    private TextBlock? UltrawideNote(VictoryOption opt, ComboBox combo)
    {
        if (!IsUltrawideVar(opt.Var) || !NoWideMonitor(out var size)) return null;
        var note = new TextBlock
        {
            Text = "⚠ " + F("Seu monitor não é ultrawide ({0}): o Ultrawide não muda nada nele e pode causar quedas. Deixe desligado.", size),
            FontSize = 11, Foreground = Yellow, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Avalonia.Thickness(0, 2, 0, 0),
        };
        void Sync() => note.IsVisible = combo.SelectedIndex >= 0 && combo.SelectedIndex < opt.Values.Length && opt.Values[combo.SelectedIndex].Value == "1";
        combo.SelectionChanged += (_, _) => Sync();
        Sync();
        return note;
    }

    /// <summary>No JOGAR dos ports da família do larp: o Ultrawide pedido num PC sem monitor ultrawide vira a nota da partida.</summary>
    private void WarnUltrawide(System.Diagnostics.ProcessStartInfo psi, LarpPort lp)
    {
        if (psi.Environment.TryGetValue(lp.Var("ULTRAWIDE"), out var uw) && uw == "1" && NoWideMonitor(out var size))
        {
            var warning = UltrawideWarning(size);
            _launchNote = _launchNote is null ? warning : _launchNote + " " + warning;
        }
    }
}
