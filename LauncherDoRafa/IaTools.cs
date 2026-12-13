using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>Uma sugestão da IA que vira um botão no chat: só roda quando a pessoa clica, pelo fluxo normal do launcher.</summary>
public sealed record IaAction(string Tipo, string? Port, string? Detalhe, string? Chave, string? Valor, string Motivo);

/// <summary>
/// As ferramentas do assistente (o formato "tools" do OpenAI). Todas só leem, menos a sugerir_acao, que só sugere: o
/// launcher mostra um botão e nada acontece sem o clique.
/// </summary>
public static class IaTools
{
    public const string SuggestAction = "sugerir_acao";

    public static readonly string[] ReadOnly =
        ["info_pc", "conferir_pc", "ports_instalados", "configuracoes_port", "partidas_recentes", "ler_log", "pasta_jogo", "classificar_erro", "versoes_port", "novidades"];

    public static readonly string[] ActionTypes =
        ["limpar_cache", "escolher_pasta", "usar_pasta_jogo", "trocar_versao", "abrir_versoes", "reinstalar_port", "abrir_pasta_port",
         "abrir_pasta_saves", "abrir_conferir_pc", "abrir_configurar", "abrir_teclas", "trocar_port", "mudar_opcao", "abrir_link"];

    /// <summary>Os tipos que precisam dizer de qual port.</summary>
    private static readonly string[] NeedPort =
        ["limpar_cache", "trocar_versao", "abrir_versoes", "reinstalar_port", "abrir_pasta_port", "abrir_pasta_saves", "trocar_port", "mudar_opcao"];

    /// <summary>Os sites que o abrir_link pode abrir: drivers, o launcher, o Discord, as chaves grátis e os modelos locais.</summary>
    public static readonly string[] LinkHosts =
        ["nvidia.com", "www.nvidia.com", "amd.com", "www.amd.com", "intel.com", "www.intel.com", "discord.gg", "discord.com",
         "github.com", "support.microsoft.com", "learn.microsoft.com", "openrouter.ai", "console.groq.com", "aistudio.google.com",
         "ollama.com", "lmstudio.ai"];

    private static JsonObject Fn(string name, string description, JsonObject? props = null, params string[] required)
    {
        var parameters = new JsonObject { ["type"] = "object", ["properties"] = props ?? new JsonObject() };
        if (required.Length > 0) parameters["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray());
        return new JsonObject
        {
            ["type"] = "function",
            ["function"] = new JsonObject { ["name"] = name, ["description"] = description, ["parameters"] = parameters },
        };
    }

    private static JsonObject S(string description, params string[] values)
    {
        var o = new JsonObject { ["type"] = "string", ["description"] = description };
        if (values.Length > 0) o["enum"] = new JsonArray(values.Select(v => (JsonNode)v).ToArray());
        return o;
    }

    /// <summary>As definições que vão para o modelo.</summary>
    public static JsonArray Definitions() => new(
        Fn("info_pc", "Placa de vídeo (com o driver), memória da placa, RAM, processador, Windows e agendamento de GPU deste PC."),
        Fn("conferir_pc", "Roda a checagem 'SEU PC ESTÁ PRONTO?' para o port escolhido: cada item com nível (ok, atencao, problema) e o que fazer."),
        Fn("ports_instalados", "Os ports do launcher: chave, nome, versão instalada, se é o escolhido agora e quando foi usado por último."),
        Fn("configuracoes_port", "As opções do port no CONFIGURAR (chave, valor atual e valores possíveis). Só o port escolhido agora tem a lista completa.",
            new JsonObject { ["port"] = S("A chave do port (ex.: larp, nvidia, donnie). Vazio = o escolhido.") }),
        Fn("partidas_recentes", "As últimas partidas: port, versão, quando, minutos, FPS, resultado (ok, caiu, nao_abriu) e o erro conhecido.",
            new JsonObject { ["port"] = S("Filtrar por um port (opcional).") }),
        Fn("ler_log", "O fim de um log, sem dados pessoais. jogo = o que o port escreveu na última partida; precompilar = a pré-compilação de shaders; launcher = os erros do próprio launcher.",
            new JsonObject
            {
                ["port"] = S("A chave do port. Vazio = o escolhido."),
                ["qual"] = S("Qual log.", "jogo", "precompilar", "launcher"),
                ["linhas"] = new JsonObject { ["type"] = "integer", ["description"] = "Quantas linhas do fim (até 400; padrão 120)." },
            }, "qual"),
        Fn("pasta_jogo", "A pasta do jogo: se tem o game_scarlett_master.exe, os .rpf com tamanho, os arquivos com defeito, se está no OneDrive ou é a pasta de um port, e o espaço livre no disco. Nunca o conteúdo dos arquivos."),
        Fn("classificar_erro", "Passa um erro ou uma linha de log pelo catálogo de problemas conhecidos do launcher e devolve a causa e o conserto.",
            new JsonObject { ["texto"] = S("O erro ou a linha do log.") }, "texto"),
        Fn("versoes_port", "As versões de um port: a instalada, a anterior, a fixada e (no port escolhido) a lista disponível.",
            new JsonObject { ["port"] = S("A chave do port. Vazio = o escolhido.") }),
        Fn("novidades", "As últimas mudanças do launcher (o O QUE MUDOU)."),
        Fn(SuggestAction, "Sugere uma correção que o usuário confirma clicando num botão. Você nunca executa nada: use isto em vez de mandar a pessoa procurar a opção.",
            new JsonObject
            {
                ["tipo"] = S("O que fazer.", ActionTypes),
                ["port"] = S("A chave do port (obrigatório em limpar_cache, trocar_versao, abrir_versoes, reinstalar_port, abrir_pasta_port, abrir_pasta_saves, trocar_port, mudar_opcao)."),
                ["detalhe"] = S("trocar_versao: a versão (tag); abrir_link: o endereço https."),
                ["chave"] = S("mudar_opcao: a chave da opção (de configuracoes_port)."),
                ["valor"] = S("mudar_opcao: o valor novo (um dos valores possíveis)."),
                ["motivo"] = S("Por que, numa frase curta, para o usuário."),
            }, "tipo", "motivo"));

    /// <summary>
    /// Confere uma sugestão: tipo da lista, port conhecido onde precisa, link só para os sites da lista. erro = por que
    /// foi recusada (volta para o modelo e aparece como nota).
    /// </summary>
    /// <summary>A placa do PC (GpuInfo.Current); nos testes, a que eles escolhem.</summary>
    public static Func<string> Gpu = () => GpuInfo.Current;

    public static IaAction? ValidateAction(JsonObject args, Func<string?, string?> resolvePort, out string error)
    {
        error = "";
        var tipo = IaJson.Str(args, "tipo")?.ToLowerInvariant();
        if (tipo is null || !ActionTypes.Contains(tipo)) { error = $"tipo desconhecido: {tipo ?? "(vazio)"}. Use um de: {string.Join(", ", ActionTypes)}"; return null; }
        var motivo = IaJson.Str(args, "motivo") ?? "";
        if (motivo.Length > 240) motivo = motivo[..239] + "…";
        var portText = IaJson.Str(args, "port");
        var port = resolvePort(portText);
        if (portText is not null && port is null) { error = $"port desconhecido: {portText}. Use a chave de ports_instalados."; return null; }
        if (NeedPort.Contains(tipo) && port is null) { error = $"{tipo} precisa do port."; return null; }
        var detalhe = IaJson.Str(args, "detalhe");
        string? chave = null, valor = null;
        switch (tipo)
        {
            case "mudar_opcao":
                chave = IaJson.Str(args, "chave");
                valor = IaJson.Str(args, "valor") ?? (args["valor"] is JsonValue ? "" : null);
                if (chave is null || valor is null) { error = "mudar_opcao precisa de chave e valor."; return null; }
                if (!Regex.IsMatch(chave, @"^[A-Za-z0-9_.\-]{1,64}$")) { error = "chave inválida."; return null; }
                if (valor.Length > 80) { error = "valor grande demais."; return null; }
                // a geração de quadros do DLSS que a placa não faz (report #161: "DLSS 2×" numa RTX 2080 Ti)
                if (chave.Equals("LP_FRAMEGEN", StringComparison.OrdinalIgnoreCase) && FrameGenCard.LarpFrameGen(valor.ToLowerInvariant(), Gpu()) is var ok && ok != valor.ToLowerInvariant())
                { error = $"a geração de quadros do DLSS só existe nas RTX 40 e 50 (3x e 4x só nas RTX 50); nesta placa use {ok} ou mvfg 2x."; return null; }
                break;
            case "abrir_link":
                if (!SafeLink(detalhe)) { error = "link fora da lista permitida (drivers, site do launcher, Discord, chaves grátis)."; return null; }
                break;
            case "trocar_versao":
                if (detalhe is not null && !Regex.IsMatch(detalhe, @"^[\w.\-+ ·]{1,60}$")) { error = "versão inválida."; return null; }
                break;
            default:
                if (detalhe is { Length: > 120 }) detalhe = detalhe[..120];
                break;
        }
        return new IaAction(tipo, port, detalhe, chave, valor, motivo);
    }

    /// <summary>Só https e só os sites da lista (o github.com, só o do launcher).</summary>
    public static bool SafeLink(string? url)
    {
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || u.UserInfo.Length > 0) return false;
        var host = u.Host.ToLowerInvariant();
        if (!LinkHosts.Contains(host)) return false;
        if (host == "github.com") return u.AbsolutePath.StartsWith("/RParagon/Launcher-do-rafa", StringComparison.OrdinalIgnoreCase);
        return true;
    }

    private static readonly Regex InlineAction = new(@"^[ \t>*\-]*\[\[\s*a[cç][aã]o\s*:\s*(?<body>[^\]]+?)\s*\]\][ \t]*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    /// <summary>
    /// Sem ferramentas (modelo que não aceita tools), as sugestões vêm no texto, uma por linha:
    /// [[acao: tipo | port | detalhe | motivo]] (mudar_opcao: [[acao: mudar_opcao | port | chave=valor | motivo]]).
    /// Tira essas linhas do texto e devolve as válidas.
    /// </summary>
    public static (string Text, List<IaAction> Actions) ParseInline(string text, Func<string?, string?> resolvePort)
    {
        var actions = new List<IaAction>();
        var clean = InlineAction.Replace(text, m =>
        {
            var parts = m.Groups["body"].Value.Split('|').Select(p => p.Trim()).ToArray();
            string? At(int i) => i < parts.Length && parts[i].Length > 0 && parts[i] != "-" ? parts[i] : null;
            var args = new JsonObject { ["tipo"] = At(0), ["port"] = At(1), ["motivo"] = At(3) ?? "" };
            if (At(2) is { } d)
            {
                var eq = d.IndexOf('=');
                if (At(0)?.Equals("mudar_opcao", StringComparison.OrdinalIgnoreCase) == true && eq > 0) { args["chave"] = d[..eq].Trim(); args["valor"] = d[(eq + 1)..].Trim(); }
                else args["detalhe"] = d;
            }
            if (ValidateAction(args, resolvePort, out _) is { } a) actions.Add(a);
            return "";
        });
        return (Regex.Replace(clean, @"\n{3,}", "\n\n").Trim(), actions);
    }

    /// <summary>
    /// O modelo escreveu uma chamada de ferramenta no texto em vez de chamar (modelos sem suporte a tools): JSON com
    /// "name"/"arguments", &lt;tool_call&gt;, ou "ferramenta(...)" de uma das nossas.
    /// </summary>
    public static bool LooksLikeFakeToolCall(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (Regex.IsMatch(text, @"<\|?tool_call|<function=|\[TOOL_CALLS\]", RegexOptions.IgnoreCase)) return true;
        if (Regex.IsMatch(text, @"""name""\s*:\s*""(" + string.Join("|", ReadOnly.Append(SuggestAction)) + @")""")) return true;
        return Regex.IsMatch(text, @"\b(" + string.Join("|", ReadOnly.Append(SuggestAction)) + @")\s*\(\s*(\{|\)|[a-z_]+\s*=)");
    }
}

/// <summary>Cortar texto sem estourar os limites do servidor (em bytes UTF-8).</summary>
public static class IaText
{
    public const int ToolResultBytes = 6 * 1024;

    /// <summary>
    /// Corta no tamanho, com um aviso do que saiu. keepTail = fica o fim (logs: o erro fica no fim), com um pedacinho
    /// do começo; senão, fica o começo.
    /// </summary>
    public static string Clip(string text, int maxBytes, bool keepTail = true)
    {
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes) return text;
        const string mark = "\n[... {0} caracteres cortados ...]\n";
        var budget = Math.Max(64, maxBytes - 64);
        if (!keepTail) return TakeBytes(text, budget, fromEnd: false) + string.Format(mark, text.Length - TakeBytes(text, budget, false).Length).TrimEnd();
        var head = TakeBytes(text, budget / 6, fromEnd: false);
        var tail = TakeBytes(text, budget - Encoding.UTF8.GetByteCount(head), fromEnd: true);
        // começa o fim numa linha inteira
        if (tail.IndexOf('\n') is var nl and >= 0 and < 200) tail = tail[(nl + 1)..];
        return head + string.Format(mark, text.Length - head.Length - tail.Length) + tail;
    }

    private static string TakeBytes(string s, int bytes, bool fromEnd)
    {
        if (bytes <= 0) return "";
        int lo = 0, hi = s.Length;
        // a maior quantidade de caracteres que cabe (busca binária, sem cortar um par substituto)
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            var part = fromEnd ? s[^mid..] : s[..mid];
            if (Encoding.UTF8.GetByteCount(part) <= bytes) lo = mid; else hi = mid - 1;
        }
        var r = fromEnd ? s[^lo..] : s[..lo];
        if (r.Length > 0 && (fromEnd ? char.IsLowSurrogate(r[0]) : char.IsHighSurrogate(r[^1]))) r = fromEnd ? r[1..] : r[..^1];
        return r;
    }

    /// <summary>As últimas N linhas de um texto.</summary>
    public static string LastLines(string text, int lines)
    {
        var all = text.Replace("\r", "").TrimEnd('\n').Split('\n');
        return string.Join('\n', all.Length <= lines ? all : all[^lines..]);
    }
}

/// <summary>Os limites do servidor do launcher (os outros provedores aceitam mais; vale para todos).</summary>
public sealed record IaLimits(int MaxBodyBytes = 96 * 1024, int MaxMessages = 40, int MaxContentBytes = 24 * 1024, int MaxSystemBytes = 16 * 1024)
{
    public static readonly IaLimits Server = new();
}

public static class IaConversation
{
    /// <summary>
    /// A conversa dentro dos limites: cada conteúdo até 24 KB; passando do tamanho ou de 40 mensagens, primeiro os
    /// resultados de ferramenta antigos viram um resumo, depois as rodadas mais antigas saem inteiras (a pergunta, as
    /// chamadas e os resultados juntos, para não sobrar resultado sem chamada). A mensagem do sistema (a primeira) e a
    /// última pergunta com o que veio depois ficam sempre.
    /// </summary>
    public static List<JsonObject> Trim(IReadOnlyList<JsonObject> input, IaLimits limits, int extraBytes = 0)
    {
        var msgs = input.Select(m => (JsonObject)m.DeepClone()).ToList();
        foreach (var m in msgs)
        {
            if (m["content"] is not JsonValue) continue;
            var c = IaMessages.Content(m);
            var max = IaMessages.Role(m) == "system" ? limits.MaxSystemBytes : limits.MaxContentBytes - 512;
            if (Encoding.UTF8.GetByteCount(c) > max) m["content"] = IaText.Clip(c, max, keepTail: IaMessages.Role(m) == "tool");
        }
        var budget = limits.MaxBodyBytes - extraBytes - 2048; // o resto do corpo: pc, idioma, as ferramentas
        int Size() => msgs.Sum(m => IaJson.Bytes(m) + 1);
        var hasSystem = msgs.Count > 0 && IaMessages.Role(msgs[0]) == "system";
        var first = hasSystem ? 1 : 0;
        int LastUser() => msgs.FindLastIndex(m => IaMessages.Role(m) == "user");

        // 1) os resultados de ferramenta antes da última pergunta viram um resumo
        if (Size() > budget || msgs.Count > limits.MaxMessages)
        {
            var lastUser = LastUser();
            for (var i = first; i < lastUser && Size() > budget; i++)
                if (IaMessages.Role(msgs[i]) == "tool" && IaMessages.Content(msgs[i]) is var c && c.Length > 300)
                    msgs[i]["content"] = "[resultado antigo resumido] " + c[..240].Replace('\n', ' ') + "…";
        }
        // 2) as rodadas mais antigas saem inteiras
        while ((Size() > budget || msgs.Count > limits.MaxMessages) && first < LastUser())
        {
            // a rodada mais antiga: da primeira mensagem até a próxima pergunta do usuário (sem passar da última)
            var next = msgs.FindIndex(first + 1, m => IaMessages.Role(m) == "user");
            if (next < 0 || next > LastUser()) next = LastUser();
            if (next <= first) break;
            msgs.RemoveRange(first, next - first);
        }
        // 3) ainda grande (uma rodada só com muitas ferramentas): resume os resultados mais antigos dela também
        for (var i = first; i < msgs.Count - 1 && (Size() > budget || msgs.Count > limits.MaxMessages); i++)
            if (IaMessages.Role(msgs[i]) == "tool" && IaMessages.Content(msgs[i]).Length > 300)
                msgs[i]["content"] = "[resultado resumido] " + IaMessages.Content(msgs[i])[..240].Replace('\n', ' ') + "…";
        // 4) mensagens demais numa rodada só (muitas chamadas): sai a chamada mais antiga dela, com os resultados dela
        while (msgs.Count > limits.MaxMessages)
        {
            var a = msgs.FindIndex(Math.Max(first, LastUser()), IaMessages.HasToolCalls);
            if (a < 0) break;
            var end = a + 1;
            while (end < msgs.Count && IaMessages.Role(msgs[end]) == "tool") end++;
            if (end >= msgs.Count) break; // é a última: o modelo ainda vai ler esses resultados
            msgs.RemoveRange(a, end - a);
        }
        // nunca começa com resultado de ferramenta ou resposta solta (sem a pergunta)
        while (msgs.Count > first + 1 && IaMessages.Role(msgs[first]) is "tool" or "assistant") msgs.RemoveAt(first);
        return msgs;
    }
}
