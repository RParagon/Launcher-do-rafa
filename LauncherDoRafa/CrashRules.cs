using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>
/// As regras de queda do painel (servidor-online/regras.py, GET /regras-queda): uma causa nova descoberta nos reports
/// chega a todos sem lançar versão. Ideia do Ember (pente fino nos launchers do PortWatch, 18/12/2026).
///
/// O ErrorReports confere estas antes das de dentro dele. A última lista que chegou fica guardada (regras-queda.json),
/// então sem servidor valem as de antes; sem nenhuma, só as de dentro. Uma regra: todas as frases no texto do erro (sem
/// diferença de maiúsculas, sem expressão regular) e o port na lista (ou lista vazia).
/// </summary>
public static class CrashRules
{
    public sealed record Rule(string Code, string[] Phrases, string[] Ports, string AdvicePt, string AdviceEn, FixAction Fix,
        string LabelPt, string LabelEn, string PortTarget);

    private static string File_ => Path.Combine(Settings.Dir, "regras-queda.json");
    private static List<Rule>? _rules;
    private static readonly object Gate = new();

    /// <summary>O port da tela (o MainWindow põe): as regras de um port só valem nele.</summary>
    public static Func<string> PortOf { get; set; } = () => "";

    public static IReadOnlyList<Rule> Rules
    {
        get
        {
            lock (Gate)
            {
                if (_rules is null)
                {
                    try { _rules = File.Exists(File_) ? Parse(File.ReadAllText(File_)) ?? [] : []; }
                    catch { _rules = []; }
                }
                return _rules;
            }
        }
    }

    /// <summary>Troca as regras (testes, e o download abaixo).</summary>
    public static void Set(List<Rule> rules) { lock (Gate) _rules = rules; }

    /// <summary>A lista do servidor. null = formato que não conheço (fica a de antes).</summary>
    public static List<Rule>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("regras", out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
            var list = new List<Rule>();
            foreach (var r in arr.EnumerateArray().Take(100))
            {
                string S(string k, int max) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() is var s && s.Length > max ? s[..max] : s : "";
                string[] A(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
                    ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => (x.GetString() ?? "").Trim().ToLowerInvariant()).Where(x => x.Length > 0).Take(6).ToArray()
                    : [];
                var phrases = A("frases").Where(p => p.Length >= 4).ToArray();
                var advice = S("conselho_pt", 600);
                if (phrases.Length == 0 || advice.Length < 10) continue; // regra sem frase pegaria tudo: fora
                var fix = Enum.TryParse<FixAction>(S("correcao", 40), out var f) && Allowed.Contains(f) ? f : FixAction.None;
                list.Add(new Rule(S("codigo", 40), phrases, A("ports"), advice, S("conselho_en", 600), fix, S("botao_pt", 40), S("botao_en", 40), S("port_alvo", 40).ToLowerInvariant()));
            }
            return list;
        }
        catch { return null; }
    }

    /// <summary>As correções que o painel pode pôr no botão (as que o aviso de queda sabe fazer).</summary>
    private static readonly HashSet<FixAction> Allowed =
    [
        FixAction.None, FixAction.VirtualMemory, FixAction.Antivirus, FixAction.Driver, FixAction.Versions, FixAction.ChangePort,
        FixAction.SmartAppControl, FixAction.Hags, FixAction.Rollback, FixAction.PresetPerformance, FixAction.Reinstall,
        FixAction.CheckGameFiles, FixAction.RepairGameFiles, FixAction.GameDvr, FixAction.PowerPlan,
    ];

    /// <summary>A regra que pega este texto no port de agora; null = nenhuma (valem as de dentro).</summary>
    public static KnownProblem? Match(string? text, string? port = null)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var rules = Rules;
        if (rules.Count == 0) return null;
        var t = text.ToLowerInvariant();
        port ??= PortOf();
        foreach (var r in rules)
        {
            if (r.Ports.Length > 0 && !r.Ports.Contains(port)) continue;
            if (!r.Phrases.All(t.Contains)) continue;
            var pt = Tr.Lang == "pt";
            var advice = pt || r.AdviceEn.Length == 0 ? r.AdvicePt : r.AdviceEn;
            var label = r.Fix == FixAction.None ? "" : (pt ? r.LabelPt : r.LabelEn) is { Length: > 0 } own ? own : DefaultLabel(r.Fix);
            return new KnownProblem("painel_" + r.Code, advice, r.Fix, label)
            {
                PortTarget = r.Fix == FixAction.ChangePort && r.PortTarget.Length > 0 ? r.PortTarget : null,
            };
        }
        return null;
    }

    public static string DefaultLabel(FixAction fix) => fix switch
    {
        FixAction.VirtualMemory => Tr.T("AJUSTAR A MEMÓRIA VIRTUAL"),
        FixAction.Antivirus => Tr.T("ABRIR O ANTIVÍRUS"),
        FixAction.Driver => Tr.T("ATUALIZAR O DRIVER"),
        FixAction.Versions => Tr.T("TENTAR OUTRA VERSÃO"),
        FixAction.ChangePort => Tr.T("TROCAR DE PORT"),
        FixAction.SmartAppControl => Tr.T("ABRIR A SEGURANÇA DO WINDOWS"),
        FixAction.Hags => Tr.T("ABRIR NO WINDOWS"),
        FixAction.Rollback => Tr.T("VOLTAR PARA A VERSÃO DE ANTES"),
        FixAction.PresetPerformance => Tr.T("USAR O PRESET MAIS LEVE"),
        FixAction.Reinstall => Tr.T("REINSTALAR EM VERSÕES"),
        FixAction.CheckGameFiles => Tr.T("CONFERIR OS ARQUIVOS DO JOGO"),
        FixAction.RepairGameFiles => Tr.T("CORRIGIR OS ARQUIVOS"),
        FixAction.GameDvr => Tr.T("DESLIGAR A GRAVAÇÃO"),
        FixAction.PowerPlan => Tr.T("USAR O EQUILIBRADO"),
        _ => "",
    };

    /// <summary>Baixa a lista do painel (ao abrir o launcher, em segundo plano) e guarda para as próximas aberturas.</summary>
    public static async Task RefreshAsync(Config cfg, CancellationToken ct)
    {
        if (!Online.Enabled(cfg)) return;
        try
        {
            using var quick = CancellationTokenSource.CreateLinkedTokenSource(ct);
            quick.CancelAfter(TimeSpan.FromSeconds(15));
            var json = await GitHub.Http.GetStringAsync($"{cfg.OnlineUrl.TrimEnd('/')}/regras-queda", quick.Token);
            if (json.Length > 512_000 || Parse(json) is not { } rules) return;
            Set(rules);
            Directory.CreateDirectory(Settings.Dir);
            var tmp = File_ + ".tmp";
            await File.WriteAllTextAsync(tmp, json, ct);
            File.Move(tmp, File_, overwrite: true);
        }
        catch { /* sem servidor: ficam as de antes */ }
    }
}
