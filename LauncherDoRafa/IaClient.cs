using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// Um provedor do assistente de IA. Todos falam o formato de chat do OpenAI (chat/completions com tools); o do
/// Launcher do Rafa passa pelo servidor do launcher (/api/ia/chat), sem chave e sem configurar nada.
/// </summary>
/// <param name="DefaultModel">O modelo de partida, se a lista do provedor não vier: a pessoa pode trocar.</param>
/// <param name="KeyUrl">Onde criar uma chave grátis (vazio = não precisa).</param>
public sealed record IaProvider(string Id, string Name, string BaseUrl, bool NeedsKey, bool Local, string KeyUrl, string DefaultModel, bool Proxy = false)
{
    /// <summary>O que vai para fora do PC: o servidor do launcher, o provedor, ou nada (local).</summary>
    public bool KeepsDataOnPc => Local;
}

public static class IaProviders
{
    public const string RafaId = "rafa", OpenRouterId = "openrouter", GroqId = "groq", GeminiId = "gemini", OllamaId = "ollama", LmStudioId = "lmstudio", CustomId = "custom";

    public static readonly IaProvider Rafa = new(RafaId, "Launcher do Rafa (grátis)", "", false, false, "", "", Proxy: true);
    public static readonly IaProvider OpenRouter = new(OpenRouterId, "OpenRouter", "https://openrouter.ai/api/v1", true, false, "https://openrouter.ai/keys", "meta-llama/llama-3.3-70b-instruct:free");
    public static readonly IaProvider Groq = new(GroqId, "Groq", "https://api.groq.com/openai/v1", true, false, "https://console.groq.com/keys", "llama-3.3-70b-versatile");
    public static readonly IaProvider Gemini = new(GeminiId, "Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai/", true, false, "https://aistudio.google.com/apikey", "gemini-2.5-flash");
    public static readonly IaProvider Ollama = new(OllamaId, "Ollama (no PC)", "http://localhost:11434/v1", false, true, "", "llama3.1");
    public static readonly IaProvider LmStudio = new(LmStudioId, "LM Studio (no PC)", "http://localhost:1234/v1", false, true, "", "");
    public static readonly IaProvider Custom = new(CustomId, "Personalizado", "", false, false, "", "");

    public static readonly IaProvider[] All = [Rafa, OpenRouter, Groq, Gemini, Ollama, LmStudio, Custom];

    public static IaProvider Get(string? id) => All.FirstOrDefault(p => p.Id == id) ?? Rafa;

    /// <summary>O endereço local é deste PC (localhost, 127.x, ::1): o Personalizado num desses também guarda tudo no PC.</summary>
    public static bool IsLocalUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.IsLoopback || u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));
}

/// <summary>O provedor já resolvido: o endereço, a chave (se tiver) e o modelo.</summary>
public sealed record IaEndpoint(IaProvider Provider, string BaseUrl, string? Key, string Model)
{
    public bool Local => Provider.Local || Provider.Id == IaProviders.CustomId && IaProviders.IsLocalUrl(BaseUrl);
}

/// <summary>O que o servidor do launcher pede junto (o código sorteado do PC, a versão e o idioma).</summary>
public sealed record IaContext(string Pc, string Launcher, string Idioma, string OnlineUrl);

public sealed record IaToolCall(string Id, string Name, string Arguments);

public sealed record IaModel(string Id, bool? Tools, bool Free);

/// <summary>Uma resposta do modelo, já lida.</summary>
public sealed record IaReply(string? Content, List<IaToolCall> ToolCalls, string? FinishReason, string? Model, int? RestanteHora, int? RestanteDia)
{
    /// <summary>A mensagem do assistente para guardar na conversa (com os tool_calls normalizados).</summary>
    public JsonObject ToMessage() => IaMessages.Assistant(Content, ToolCalls);
}

/// <param name="Lancado">o assistente já foi lançado (IA_LANCADO=1 no servidor); sem o campo (servidor antigo) = não</param>
public sealed record IaProxyStatus(bool Ativo, List<string> Modelos, int LimiteHora, int LimiteDia, bool Lancado = false);

/// <summary>
/// Um erro do provedor (ou do servidor do launcher) com o que mostrar. Códigos: os do servidor (pedido_invalido,
/// grande_demais, limite, desligado, em_breve, provedor) e os daqui: chave, modelo, sem_ferramentas, rede, tempo, cancelado.
/// </summary>
public sealed class IaError(string code, string message, TimeSpan? retryAfter = null, int status = 0) : Exception(message)
{
    public string Code { get; } = code;
    public TimeSpan? RetryAfter { get; } = retryAfter;
    public int Status { get; } = status;

    /// <summary>Lê a resposta de erro: a do servidor do launcher ({"erro","codigo","tentar_em"}) ou a do provedor.</summary>
    public static IaError FromHttp(int status, string body, TimeSpan? retryAfterHeader, bool proxy)
    {
        string? text = null, code = null;
        TimeSpan? retry = retryAfterHeader;
        try
        {
            var root = JsonNode.Parse(body);
            if (root is JsonArray arr && arr.Count > 0) root = arr[0]; // o Gemini às vezes manda uma lista
            if (root is JsonObject o)
            {
                if (o["erro"] is JsonValue erro) text = erro.ToString();
                if (o["codigo"] is JsonValue codigo) code = codigo.ToString();
                if (o["tentar_em"] is JsonValue t && double.TryParse(t.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sec) && sec > 0)
                    retry = TimeSpan.FromSeconds(sec);
                if (text is null && o["error"] is JsonObject e) text = e["message"]?.ToString() ?? e["msg"]?.ToString();
                else if (text is null && o["error"] is JsonValue ev) text = ev.ToString();
                if (text is null && o["message"] is JsonValue m) text = m.ToString();
            }
        }
        catch { /* não é JSON: fica o corpo */ }
        text ??= body.Length > 300 ? body[..300] : body;
        text = IaPrivacy.StripSecrets(text.Trim());

        // ainda não lançado (IA_LANCADO): o texto daqui, no idioma do launcher (o do servidor vem em português)
        if (proxy && code == "em_breve")
            return new IaError(code, Tr.T("O assistente de IA chega em breve."), retry, status);
        // o servidor do launcher nem respondeu (o proxy da frente devolveu 502/503/504 sem o JSON dele)
        if (proxy && code is null && status >= 500)
            return new IaError("provedor", Tr.T("O assistente grátis não respondeu agora: muita gente usando ao mesmo tempo."), retry, status);
        if (proxy && code is { Length: > 0 })
            return new IaError(code, text.Length > 0 ? text : Tr.T("O assistente não respondeu agora. Tente de novo em instantes."), retry, status);

        if (IsNoToolsError(status, body)) return new IaError("sem_ferramentas", text, retry, status);
        return status switch
        {
            401 or 403 => new IaError("chave", Tr.T("O provedor recusou a chave. Confira a chave em Configurações > Assistente de IA (ou crie uma nova)."), retry, status),
            404 when Regex.IsMatch(body, "model", RegexOptions.IgnoreCase) => new IaError("modelo", Tr.F("O provedor não achou esse modelo: {0}", text), retry, status),
            413 => new IaError("grande_demais", Tr.T("A conversa ficou grande demais para o provedor. Comece uma nova conversa."), retry, status),
            429 => new IaError("limite", Tr.T("O limite de uso do provedor acabou por agora."), retry, status),
            >= 500 => new IaError("provedor", Tr.F("O provedor está com problema agora ({0}). Tente de novo em instantes.", status), retry, status),
            _ => new IaError("provedor", text.Length > 0 ? text : Tr.F("O provedor respondeu {0}.", status), retry, status),
        };
    }

    /// <summary>
    /// O modelo não aceita ferramentas (tools): 400 (ou 404/422) falando de tools, function calling ou tool_choice.
    /// O OpenRouter responde 404 "No endpoints found that support tool use"; o Groq e o Ollama, 400 "does not support tools".
    /// </summary>
    public static bool IsNoToolsError(int status, string body) =>
        status is 400 or 404 or 422
        && Regex.IsMatch(body, @"tool[ _]?use|\btools?\b|function[ _]?call|tool_choice|function calling", RegexOptions.IgnoreCase)
        && Regex.IsMatch(body, @"not support|unsupported|does not|doesn't|no endpoints|not available|invalid|not enabled|não suporta", RegexOptions.IgnoreCase);
}

/// <summary>As mensagens do chat no formato do OpenAI (JsonObject, para não perder nada dos tool_calls).</summary>
public static class IaMessages
{
    public static JsonObject System(string text) => new() { ["role"] = "system", ["content"] = text };
    public static JsonObject User(string text) => new() { ["role"] = "user", ["content"] = text };

    public static JsonObject Assistant(string? content, IReadOnlyList<IaToolCall>? calls = null)
    {
        var o = new JsonObject { ["role"] = "assistant", ["content"] = content };
        if (calls is { Count: > 0 })
            o["tool_calls"] = new JsonArray(calls.Select(c => (JsonNode)new JsonObject
            {
                ["id"] = c.Id,
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = c.Name, ["arguments"] = c.Arguments },
            }).ToArray());
        return o;
    }

    public static JsonObject Tool(string id, string name, string content) =>
        new() { ["role"] = "tool", ["tool_call_id"] = id, ["name"] = name, ["content"] = content };

    public static string Role(JsonObject m) => m["role"]?.ToString() ?? "";
    public static string Content(JsonObject m) => m["content"] is JsonValue v ? v.ToString() : "";
    public static bool HasToolCalls(JsonObject m) => m["tool_calls"] is JsonArray { Count: > 0 };
}

public static class IaJson
{
    /// <summary>Sem trocar acentos por \uXXXX: o tamanho medido é o tamanho que vai.</summary>
    public static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Serialize(JsonNode node) => node.ToJsonString(Options);

    public static int Bytes(JsonNode node) => Encoding.UTF8.GetByteCount(Serialize(node));

    /// <summary>Os argumentos de uma ferramenta: o texto JSON do modelo, tolerante (vazio, cercas de código, lixo).</summary>
    public static JsonObject ParseArgs(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new JsonObject();
        var s = json.Trim();
        if (s.StartsWith("```", StringComparison.Ordinal)) s = Regex.Replace(s, @"^```\w*\s*|\s*```$", "");
        try { if (JsonNode.Parse(s) is JsonObject o) return o; }
        catch { /* tenta o primeiro {...} do texto */ }
        var a = s.IndexOf('{'); var b = s.LastIndexOf('}');
        if (a >= 0 && b > a)
            try { if (JsonNode.Parse(s[a..(b + 1)]) is JsonObject o2) return o2; } catch { }
        return new JsonObject();
    }

    public static string? Str(JsonObject o, string key) =>
        o[key] switch { JsonValue v => v.ToString().Trim() is { Length: > 0 } s ? s : null, null => null, var n => n.ToJsonString() };

    public static int? Int(JsonObject o, string key) =>
        o[key] is JsonValue v && double.TryParse(v.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? (int)d : null;
}

/// <summary>
/// O cliente de chat (formato OpenAI) para todos os provedores. Os testes passam um HttpMessageHandler falso. A chave
/// só vai no cabeçalho do pedido ao próprio provedor; o Log guarda o que foi feito sem ela.
/// </summary>
public sealed class IaClient
{
    private readonly HttpClient _http;
    /// <summary>O que o cliente fez (para depurar), sem chave nenhuma.</summary>
    public List<string> Log { get; } = [];
    public const int MaxTokens = 1200;
    public static readonly string Referer = "https://github.com/RParagon/Launcher-do-rafa";

    public IaClient(HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = Timeout.InfiniteTimeSpan; // o tempo é de cada pedido (CancelAfter), para o Cancelar e o tempo esgotado serem diferentes
    }

    private static string Join(string baseUrl, string path) => baseUrl.TrimEnd('/') + "/" + path.TrimStart('/');

    /// <summary>O pedido de chat para o provedor (ou para o servidor do launcher), com os cabeçalhos certos.</summary>
    public static HttpRequestMessage BuildChatRequest(IaEndpoint ep, IaContext ctx, JsonArray messages, JsonArray? tools, int maxTokens = MaxTokens)
    {
        JsonObject body;
        string url;
        if (ep.Provider.Proxy)
        {
            url = Join(ctx.OnlineUrl, "/api/ia/chat");
            body = new JsonObject
            {
                ["pc"] = ctx.Pc,
                ["launcher"] = ctx.Launcher,
                ["idioma"] = ctx.Idioma,
                ["messages"] = messages.DeepClone(),
            };
            if (tools is { Count: > 0 }) body["tools"] = tools.DeepClone();
        }
        else
        {
            url = Join(ep.BaseUrl, "chat/completions");
            body = new JsonObject
            {
                ["model"] = ep.Model,
                ["messages"] = messages.DeepClone(),
                ["max_tokens"] = maxTokens,
                ["temperature"] = 0.3,
                ["stream"] = false,
            };
            if (tools is { Count: > 0 }) { body["tools"] = tools.DeepClone(); body["tool_choice"] = "auto"; }
        }
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(IaJson.Serialize(body), Encoding.UTF8, "application/json") };
        AddHeaders(req, ep);
        return req;
    }

    private static void AddHeaders(HttpRequestMessage req, IaEndpoint ep)
    {
        req.Headers.UserAgent.ParseAdd($"LauncherDoRafa/{AppInfo.Version.ToString(3)}");
        if (!ep.Provider.Proxy && ep.Key is { Length: > 0 } key)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (ep.Provider.Id == IaProviders.OpenRouterId)
        {
            req.Headers.TryAddWithoutValidation("HTTP-Referer", Referer);
            req.Headers.TryAddWithoutValidation("X-Title", "Launcher do Rafa");
        }
    }

    /// <summary>O pedido em texto, sem a chave (Authorization vira "Bearer ***").</summary>
    public static string Describe(HttpRequestMessage req)
    {
        var sb = new StringBuilder($"{req.Method} {req.RequestUri}");
        foreach (var h in req.Headers)
            sb.Append($" | {h.Key}: {(h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ? "***" : string.Join(",", h.Value))}");
        return IaPrivacy.StripSecrets(sb.ToString());
    }

    /// <summary>
    /// Quanto esperar a resposta: o servidor do launcher dá até 60 s a cada modelo e 100 s ao pedido inteiro (115 s
    /// aqui); um modelo no PC pode ser lento.
    /// </summary>
    public static TimeSpan TimeoutFor(IaEndpoint ep) => ep.Provider.Proxy ? TimeSpan.FromSeconds(115) : ep.Local ? TimeSpan.FromSeconds(180) : TimeSpan.FromSeconds(75);

    public async Task<IaReply> ChatAsync(IaEndpoint ep, IaContext ctx, JsonArray messages, JsonArray? tools, CancellationToken ct, int maxTokens = MaxTokens)
    {
        using var req = BuildChatRequest(ep, ctx, messages, tools, maxTokens);
        var (status, body, retry) = await SendAsync(req, TimeoutFor(ep), ep, ct);
        if (status is < 200 or >= 300) throw IaError.FromHttp(status, body, retry, ep.Provider.Proxy);
        return ParseReply(body);
    }

    private async Task<(int Status, string Body, TimeSpan? Retry)> SendAsync(HttpRequestMessage req, TimeSpan timeout, IaEndpoint ep, CancellationToken ct)
    {
        lock (Log) { Log.Add(Describe(req)); if (Log.Count > 50) Log.RemoveAt(0); }
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var resp = await _http.SendAsync(req, cts.Token);
            var body = await resp.Content.ReadAsStringAsync(cts.Token);
            TimeSpan? retry = resp.Headers.RetryAfter?.Delta
                ?? (resp.Headers.RetryAfter?.Date is { } d ? d - DateTimeOffset.UtcNow : null);
            lock (Log) Log.Add($"→ {(int)resp.StatusCode}");
            return ((int)resp.StatusCode, body, retry);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw new IaError("cancelado", Tr.T("Cancelado.")); }
        catch (OperationCanceledException) { throw new IaError("tempo", Tr.T("O provedor demorou demais para responder. Tente de novo (ou um modelo menor).")); }
        catch (HttpRequestException ex)
        {
            throw ep.Local
                ? new IaError("rede", Tr.F("Não achei o modelo local em {0}. Confira se o programa (Ollama ou LM Studio) está aberto e com um modelo baixado.", ep.BaseUrl))
                : new IaError("rede", Tr.F("Sem conexão com o provedor: {0}", IaPrivacy.StripSecrets(ex.Message)));
        }
    }

    /// <summary>Lê a resposta do chat (choices[0].message, com os tool_calls; content pode ser null).</summary>
    public static IaReply ParseReply(string body)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(body); }
        catch { throw new IaError("provedor", Tr.T("O provedor mandou uma resposta que não deu para ler.")); }
        if (root is not JsonObject o) throw new IaError("provedor", Tr.T("O provedor mandou uma resposta que não deu para ler."));
        if (o["error"] is not null && o["choices"] is null) throw IaError.FromHttp(400, body, null, false);
        var choice = (o["choices"] as JsonArray)?.FirstOrDefault() as JsonObject;
        var msg = choice?["message"] as JsonObject;
        if (msg is null) throw new IaError("provedor", Tr.T("O provedor respondeu sem mensagem."));
        string? content = msg["content"] switch
        {
            JsonValue v => v.ToString(),
            // alguns mandam o conteúdo em partes: [{"type":"text","text":"..."}]
            JsonArray parts => string.Concat(parts.OfType<JsonObject>().Select(p => p["text"]?.ToString() ?? "")),
            _ => null,
        };
        var calls = new List<IaToolCall>();
        if (msg["tool_calls"] is JsonArray tc)
        {
            var n = 0;
            foreach (var c in tc.OfType<JsonObject>())
            {
                n++;
                var fn = c["function"] as JsonObject;
                var name = fn?["name"]?.ToString();
                if (string.IsNullOrWhiteSpace(name)) continue;
                var args = fn!["arguments"] switch
                {
                    JsonValue av => av.ToString(),
                    JsonObject ao => IaJson.Serialize(ao), // o Ollama às vezes manda o objeto, não o texto
                    _ => "{}",
                };
                var id = c["id"]?.ToString();
                calls.Add(new IaToolCall(string.IsNullOrWhiteSpace(id) ? $"call_{n}_{Guid.NewGuid():N}"[..20] : id!, name!.Trim(), string.IsNullOrWhiteSpace(args) ? "{}" : args));
            }
        }
        // o function_call antigo (um só)
        else if (msg["function_call"] is JsonObject fc && fc["name"]?.ToString() is { Length: > 0 } fname)
            calls.Add(new IaToolCall("call_1", fname, fc["arguments"]?.ToString() ?? "{}"));
        return new IaReply(
            content is { Length: > 0 } ? content : null, calls,
            choice?["finish_reason"]?.ToString(), o["model"]?.ToString(),
            IaJson.Int(o, "restante_hora"), IaJson.Int(o, "restante_dia"));
    }

    // ------------------------------------------------------------------ modelos e teste

    private static readonly Dictionary<string, (DateTime When, List<IaModel> List)> ModelCache = new();

    /// <summary>
    /// Os modelos do provedor (GET /models), guardados por 6 horas. No OpenRouter, só os grátis (":free"), os que
    /// aceitam ferramentas primeiro.
    /// </summary>
    public async Task<List<IaModel>> ListModelsAsync(IaEndpoint ep, CancellationToken ct, bool refresh = false)
    {
        if (ep.Provider.Proxy) return [];
        var cacheKey = ep.Provider.Id + "|" + ep.BaseUrl;
        lock (ModelCache)
            if (!refresh && ModelCache.TryGetValue(cacheKey, out var c) && DateTime.UtcNow - c.When < TimeSpan.FromHours(6)) return c.List;
        using var req = new HttpRequestMessage(HttpMethod.Get, Join(ep.BaseUrl, "models"));
        AddHeaders(req, ep);
        var (status, body, retry) = await SendAsync(req, TimeSpan.FromSeconds(ep.Local ? 8 : 20), ep, ct);
        if (status is < 200 or >= 300) throw IaError.FromHttp(status, body, retry, false);
        var list = ParseModels(ep.Provider.Id, body);
        lock (ModelCache) ModelCache[cacheKey] = (DateTime.UtcNow, list);
        return list;
    }

    public static List<IaModel> ParseModels(string providerId, string body)
    {
        var list = new List<IaModel>();
        try
        {
            var root = JsonNode.Parse(body);
            var data = root is JsonObject o ? (o["data"] ?? o["models"]) as JsonArray : root as JsonArray;
            foreach (var m in data?.OfType<JsonObject>() ?? [])
            {
                var id = (m["id"] ?? m["name"])?.ToString();
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (id.StartsWith("models/", StringComparison.Ordinal)) id = id[7..]; // o Gemini
                bool? tools = m["supported_parameters"] is JsonArray sp ? sp.Any(x => x?.ToString() == "tools") : null;
                var free = id.EndsWith(":free", StringComparison.Ordinal);
                list.Add(new IaModel(id, tools, free));
            }
        }
        catch { /* lista que não deu para ler: vazia */ }
        if (providerId == IaProviders.OpenRouterId)
            list = list.Where(m => m.Free).OrderByDescending(m => m.Tools == true).ThenBy(m => m.Id, StringComparer.Ordinal).ToList();
        else if (providerId == IaProviders.GeminiId)
            list = list.Where(m => m.Id.StartsWith("gemini", StringComparison.OrdinalIgnoreCase) && !m.Id.Contains("embedding", StringComparison.OrdinalIgnoreCase)).ToList();
        else if (providerId == IaProviders.GroqId)
            list = list.Where(m => !Regex.IsMatch(m.Id, "whisper|tts|guard|distil", RegexOptions.IgnoreCase)).ToList();
        return list;
    }

    /// <summary>O modelo a usar: o escolhido; senão o primeiro da lista (no OpenRouter, um grátis com ferramentas); senão o padrão.</summary>
    public static string PickModel(IaProvider p, string? chosen, IReadOnlyList<IaModel>? list) =>
        chosen is { Length: > 0 } ? chosen
        : list is { Count: > 0 } ? (list.FirstOrDefault(m => m.Tools == true) ?? list[0]).Id
        : p.DefaultModel;

    public async Task<IaProxyStatus?> ProxyStatusAsync(string onlineUrl, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Join(onlineUrl, "/api/ia/status"));
        var (status, body, _) = await SendAsync(req, TimeSpan.FromSeconds(15), new IaEndpoint(IaProviders.Rafa, onlineUrl, null, ""), ct);
        if (status is < 200 or >= 300) return null;
        return ParseStatus(body);
    }

    public static IaProxyStatus? ParseStatus(string body)
    {
        try
        {
            if (JsonNode.Parse(body) is not JsonObject o) return null;
            return new IaProxyStatus(Bool(o["ativo"]),
                (o["modelos"] as JsonArray)?.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0).ToList() ?? [],
                IaJson.Int(o, "limite_hora") ?? 0, IaJson.Int(o, "limite_dia") ?? 0, Bool(o["lancado"]));
        }
        catch { return null; }
        static bool Bool(JsonNode? n) => n is JsonValue v && v.TryGetValue<bool>(out var b) && b;
    }

    /// <summary>
    /// TESTAR CONEXÃO: no servidor do launcher, o /api/ia/status; nos outros, a lista de modelos e uma pergunta
    /// curtinha ao modelo escolhido (confere a chave e o modelo de verdade). Devolve o que mostrar.
    /// </summary>
    public async Task<(bool Ok, string Message)> TestAsync(IaEndpoint ep, IaContext ctx, CancellationToken ct)
    {
        try
        {
            if (ep.Provider.Proxy)
            {
                var st = await ProxyStatusAsync(ctx.OnlineUrl, ct);
                return st is null ? (false, Tr.T("O servidor do launcher não respondeu."))
                    : !st.Lancado ? (false, Tr.T("O assistente de IA chega em breve."))
                    : st.Ativo ? (true, Tr.F("Funcionando. Limite: {0} perguntas por hora, {1} por dia.", st.LimiteHora, st.LimiteDia))
                    : (false, Tr.T("O assistente grátis está desligado agora. Use a sua chave grátis ou um modelo no PC."));
            }
            if (ep.Provider.NeedsKey && string.IsNullOrWhiteSpace(ep.Key)) return (false, Tr.T("Falta a chave."));
            if (string.IsNullOrWhiteSpace(ep.BaseUrl)) return (false, Tr.T("Falta o endereço."));
            var models = new List<IaModel>();
            try { models = await ListModelsAsync(ep, ct, refresh: true); }
            catch (IaError e) when (e.Code is not "rede" and not "chave") { /* nem todo servidor tem /models */ }
            var model = PickModel(ep.Provider, ep.Model, models);
            if (model.Length == 0) return (false, Tr.T("Escolha um modelo."));
            var test = ep with { Model = model };
            var reply = await ChatAsync(test, ctx, new JsonArray(IaMessages.User("Responda só: ok")), null, ct, maxTokens: 8);
            return (true, Tr.F("Funcionando com {0}.", reply.Model ?? model));
        }
        catch (IaError e) { return (false, e.Message); }
    }
}
