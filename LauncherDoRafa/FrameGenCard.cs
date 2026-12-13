using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// A geração de quadros do DLSS só existe nas NVIDIA RTX 40 e 50 (3x em diante, só nas RTX 50). Com "DLSS" escolhido
/// numa RTX 20 ou 30 (ou numa placa sem DLSS), o port deixa a geração de quadros desligada sem dizer nada: "eu ativo,
/// o launcher fala que aplica, mas dentro do jogo o FPS fica nativo" (Discord, 04/12). No painel, o Victory NVIDIA nas
/// RTX 20/30 com o tipo DLSS ficava sem geração de quadros em 31% das partidas (com Automático, 6%).
///
/// Antes de abrir o jogo, o launcher acerta o arquivo de opções do port (o mesmo do F1): numa placa que não é RTX 40
/// ou 50, o tipo "DLSS" vira "Automático" (que usa o FSR 3 nessas placas) e mais de 2x vira 2x (o máximo do FSR 3).
/// Numa RTX 40, mais de 2x com o tipo DLSS vira 2x. Nada muda com a geração de quadros desligada.
/// </summary>
public static class FrameGenCard
{
    /// <summary>A série da RTX (20, 30, 40, 50...), ou 0 se não for uma RTX (GTX, AMD, Intel, nome desconhecido).</summary>
    public static int RtxSeries(string gpu)
    {
        var m = Regex.Match(gpu ?? "", @"RTX\s*(?:PRO\s*)?(\d{2})\d{2}", RegexOptions.IgnoreCase);
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    /// <summary>O que trocar no arquivo de opções do port (prefixo VICTORY_, SIXMOON_, DONNIE_, DARNER_). Vazio: nada.</summary>
    public static Dictionary<string, string> Changes(IReadOnlyList<KeyValuePair<string, string>> current, string prefix, string gpu)
    {
        var changes = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(gpu)) return changes; // sem saber a placa, não mexe
        string Get(string k) => current.LastOrDefault(p => p.Key == prefix + k).Value?.Trim() ?? "";
        var fg = Get("MENU_FRAMEGEN");
        if (fg is "" or "0") return changes;
        var type = Get("MENU_FG_TYPE");
        var series = RtxSeries(gpu);
        var many = int.TryParse(fg, out var n) && n > 2; // 3x a 6x e o Dinâmico (7)
        if (series < 40)
        {
            if (type == "dlss") changes[prefix + "MENU_FG_TYPE"] = "auto";
            if (many) changes[prefix + "MENU_FRAMEGEN"] = "2";
        }
        else if (series < 50 && many && type == "dlss")
            changes[prefix + "MENU_FRAMEGEN"] = "2";
        return changes;
    }

    /// <summary>A placa do PC (GpuInfo.Current); nos testes, a que eles escolhem (a do CI no Windows não é uma RTX).</summary>
    public static Func<string> Gpu = () => GpuInfo.Current;

    /// <summary>
    /// A geração de quadros dos ports do larp (LP_FRAMEGEN "dlss 2x", "mvfg 3x"...) com o mesmo cuidado: "dlss" numa placa
    /// que não é RTX 40 ou 50 vira "fsr 2x" (o FSR 3 roda em qualquer placa), e 3x ou 4x numa RTX 40 vira 2x. Report #161
    /// (13/12): numa RTX 2080 Ti a IA do launcher sugeriu "DLSS 2×", que nessa placa não liga. Sem saber a placa: igual.
    /// </summary>
    public static string LarpFrameGen(string value, string gpu)
    {
        if (string.IsNullOrWhiteSpace(gpu) || (value ?? "").Split(' ') is not ["dlss", var times]) return value ?? "";
        var series = RtxSeries(gpu);
        if (series < 40) return "fsr 2x";
        if (series < 50 && times != "2x") return "dlss 2x";
        return value!;
    }

    /// <summary>Acerta o arquivo de opções antes do JOGAR. Devolve o que trocou (para o terminal do launcher), ou null.</summary>
    public static string? Apply(string filePath, string prefix, string gpu)
    {
        try
        {
            var file = new SettingsFile(() => filePath, prefix);
            var changes = Changes(file.Read(), prefix, gpu);
            if (changes.Count == 0) return null;
            file.Save(changes);
            return string.Join(", ", changes.Select(p => $"{p.Key}={p.Value}"));
        }
        catch { return null; }
    }
}
