using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using LauncherDoRafa;

/// <summary>
/// O assistente de IA (AJUDA): o que sai do PC (sem nome, e-mail, IP, chave), as ferramentas e as sugestões, os
/// limites do servidor, as respostas dos provedores e o modo sem ferramentas. Sem rede: um HttpMessageHandler falso.
/// </summary>
static class IaTests
{
    /// <summary>O provedor falso: guarda cada pedido (com o corpo) e responde o que o teste mandar.</summary>
    sealed class FakeHandler(Func<HttpRequestMessage, string, (int Status, string Body)> answer) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Req, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Requests.Add((request, body));
            var (status, text) = answer(request, body);
            return new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>O launcher falso: as ferramentas devolvem um texto com dados pessoais (para conferir que saem).</summary>
    sealed class FakeHost : IIaHost
    {
        public List<string> Ran { get; } = [];
        public int Diagnostics;
        public Task<string> RunToolAsync(string name, JsonObject args, CancellationToken ct)
        {
            Ran.Add(name);
            return Task.FromResult(name == "ler_log"
                ? @"carregando C:\Users\Joao Silva\AppData\Local\larp\cache" + "\n" + string.Join("\n", Enumerable.Range(1, 2000).Select(i => $"linha {i} do log")) + "\nERRO FINAL 0x887A0005"
                : "{\"ok\":true}");
        }
        public string? ResolvePort(string? text) => text is null ? null : text.Trim().ToLowerInvariant() is "larp" or "nvidia" or "donnie" ? text.Trim().ToLowerInvariant() : null;
        public string SystemPrompt(bool noTools) => noTools ? "sistema sem ferramentas" : "sistema";
        public Task<string> DiagnosticoAsync(CancellationToken ct) { Diagnostics++; return Task.FromResult("## PC\nRTX 4070, 32 GB, e-mail joao@exemplo.com"); }
    }

    static string Reply(string? content, string? toolCalls = null, string extra = "") =>
        $$"""{"choices":[{"message":{"role":"assistant","content":{{(content is null ? "null" : System.Text.Json.JsonSerializer.Serialize(content))}}{{(toolCalls is null ? "" : ",\"tool_calls\":" + toolCalls)}}},"finish_reason":"{{(toolCalls is null ? "stop" : "tool_calls")}}"}],"model":"modelo-teste"{{extra}}}""";

    static readonly IaContext Ctx = new("pc-123", "1.2.3", "pt", "https://servidor.exemplo");

    public static async Task Run(Action<bool, string> check)
    {
        Redaction(check);
        ToolsAndActions(check);
        Truncation(check);
        Trimming(check);
        Parsing(check);
        Requests(check);
        Errors(check);
        Knowledge(check);
        Launch(check);
        await LaunchOverHttp(check);
        await Agent(check);
    }

    /// <summary>O lançamento (IaLaunch): o "lancado" do servidor, a liberação local, o cache e o sem internet.</summary>
    static void Launch(Action<bool, string> check)
    {
        check(IaClient.ParseStatus("""{"ativo":true,"lancado":true,"modelos":[],"limite_hora":20,"limite_dia":60}""") is { Lancado: true, Ativo: true }, "launch: status with lancado true");
        check(IaClient.ParseStatus("""{"ativo":true,"lancado":false,"modelos":[]}""") is { Lancado: false, Ativo: true }, "launch: status with lancado false");
        check(IaClient.ParseStatus("""{"ativo":true,"modelos":["a"],"limite_hora":20,"limite_dia":60}""") is { Lancado: false, Ativo: true }, "launch: old server without lancado = not launched");
        check(IaClient.ParseStatus("""{"ativo":true,"lancado":"sim"}""") is { Lancado: false }, "launch: lancado that is not a bool = not launched");
        check(IaClient.ParseStatus("<html>") is null, "launch: unreadable status = null");

        var e = IaError.FromHttp(503, """{"erro":"O assistente de IA chega em breve.","codigo":"em_breve"}""", null, proxy: true);
        check(e.Code == "em_breve" && e.Status == 503 && e.Message == Tr.T("O assistente de IA chega em breve."), "launch: em_breve error from the proxy");
        e = IaError.FromHttp(503, """{"codigo":"em_breve"}""", null, proxy: true);
        check(e.Code == "em_breve" && e.Message.Length > 0, "launch: em_breve without text still has a message");
        check(IaError.FromHttp(503, """{"codigo":"em_breve"}""", null, proxy: false).Code == "provedor", "launch: em_breve only counts from the launcher's server");

        check(!IaLaunch.Unlocked(false, false), "gate: not launched, no override = teaser");
        check(IaLaunch.Unlocked(true, false), "gate: server launched = assistant");
        check(IaLaunch.Unlocked(false, true), "gate: local override = assistant");
        check(IaLaunch.Unlocked(false, false, ownProvider: true) == !IaLaunch.OwnProvidersWaitForLaunch, "gate: own key / local AI follow OwnProvidersWaitForLaunch");
        check(IaLaunch.ConfigTabVisible(false, false) == !IaLaunch.OwnProvidersWaitForLaunch && IaLaunch.ConfigTabVisible(true, false) && IaLaunch.ConfigTabVisible(false, true), "gate: settings tab");
        check(IaLaunch.OwnProvidersWaitForLaunch, "gate: own providers wait for the launch (the whole feature lands together)");
        check(!IaLaunch.Override(false, false, null) && !IaLaunch.Override(false, false, "0") && !IaLaunch.Override(false, false, ""), "override: off by default");
        check(IaLaunch.Override(false, false, "1") && IaLaunch.Override(true, false, null) && IaLaunch.Override(false, true, null), "override: env, settings.json or launcher.json");
        check(!new Settings().IaPreviewUnlocked && !new Config().IaPreviewUnlocked, "override: false in new settings and config");
        check(!System.Text.Json.JsonSerializer.Serialize(new Settings()).Contains("IaPreviewUnlocked"), "override: hidden from settings.json while false");

        var t0 = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var st = new IaLaunchState();
        check(!st.Launched && st.Stale(t0), "cache: never asked = not launched, ask");
        st.Set(new IaProxyStatus(true, [], 20, 60, Lancado: true), t0);
        check(st.Launched && !st.Stale(t0.AddMinutes(4)) && st.Stale(t0.AddMinutes(5)), "cache: launched, valid for 5 minutes");
        st.Set(new IaProxyStatus(true, [], 20, 60), t0);
        check(!st.Launched, "cache: ativo but not lancado = not launched");
        st.Set(null, t0);
        check(!st.Launched && !st.Stale(t0.AddSeconds(30)) && st.Stale(t0.AddMinutes(1)), "cache: offline = not launched, asks again after 1 minute");
        st.Set(new IaProxyStatus(true, [], 20, 60, Lancado: true), t0);
        st.MarkNotLaunched(t0);
        check(!st.Launched, "cache: an em_breve answer turns it off");
    }

    /// <summary>O status e o chat pelo HTTP (falso): lancado lido do servidor e o 503 em_breve virando IaError.</summary>
    static async Task LaunchOverHttp(Action<bool, string> check)
    {
        var lancado = false;
        var handler = new FakeHandler((req, _) => req.RequestUri!.AbsolutePath.EndsWith("/status")
            ? (200, $$"""{"ativo":true,"lancado":{{(lancado ? "true" : "false")}},"modelos":["a"],"limite_hora":20,"limite_dia":60}""")
            : lancado ? (200, Reply("Oi!")) : (503, """{"erro":"O assistente de IA chega em breve.","codigo":"em_breve"}"""));
        var client = new IaClient(handler);
        var st = await client.ProxyStatusAsync(Ctx.OnlineUrl, CancellationToken.None);
        check(st is { Ativo: true, Lancado: false }, "launch http: status says not launched");
        var rafa = new IaEndpoint(IaProviders.Rafa, "", null, "");
        string? code = null;
        try { await client.ChatAsync(rafa, Ctx, new JsonArray(IaMessages.User("oi")), null, CancellationToken.None); }
        catch (IaError e) { code = e.Code; }
        check(code == "em_breve", "launch http: chat before the launch = em_breve");
        var test = await client.TestAsync(rafa, Ctx, CancellationToken.None);
        check(!test.Ok && test.Message == Tr.T("O assistente de IA chega em breve."), "launch http: TEST CONNECTION says coming soon");
        lancado = true;
        check((await client.ProxyStatusAsync(Ctx.OnlineUrl, CancellationToken.None))?.Lancado == true, "launch http: status says launched");
        var reply = await client.ChatAsync(rafa, Ctx, new JsonArray(IaMessages.User("oi")), null, CancellationToken.None);
        check(reply.Content == "Oi!", "launch http: chat works after the launch");
    }

    static void Redaction(Action<bool, string> check)
    {
        var ctx = new IaRedactContext(@"C:\Users\Joao Silva", "Joao Silva", "DESKTOP-JOAO1");
        var r = IaPrivacy.Redact(@"log em C:\Users\Joao Silva\AppData\Local\larp e C:/Users/Joao Silva/Desktop", ctx);
        check(!r.Contains("Joao") && r.Contains(@"%USERPROFILE%\AppData\Local\larp") && r.Contains("%USERPROFILE%/Desktop"), "redact: the user's profile path becomes %USERPROFILE% (both slashes): " + r);
        r = IaPrivacy.Redact(@"outro D:\x e C:\Users\Maria\Documents\GTA e /home/bob/jogos", ctx);
        check(r.Contains(@"C:\Users\<usuario>\Documents\GTA") && r.Contains("/home/<usuario>/jogos") && !r.Contains("Maria") && !r.Contains("bob"), "redact: any other user folder loses the name: " + r);
        r = IaPrivacy.Redact("fale com joao.silva+gta@gmail.com ou no PC DESKTOP-JOAO1, oi Joao Silva", ctx);
        check(r.Contains("<email>") && !r.Contains("gmail") && !r.Contains("DESKTOP-JOAO1") && !r.Contains("Joao"), "redact: e-mail, machine name and user name: " + r);
        r = IaPrivacy.Redact("servidor 192.168.0.12, local 127.0.0.1, ipv6 2001:0db8:85a3:0000:0000:8a2e:0370:7334, versão v1.0.2.1 e 2026.11.30.02, driver 591.44", ctx);
        check(r.Contains("<ip>,") && r.Contains("127.0.0.1") && !r.Contains("192.168") && !r.Contains("2001:0db8") && r.Contains("v1.0.2.1") && r.Contains("2026.11.30.02") && r.Contains("591.44"), "redact: IPs go, versions and localhost stay: " + r);
        r = IaPrivacy.Redact("chave do Windows ABCDE-12345-FGHIJ-67890-KLMNO", ctx);
        check(r.Contains("<chave>") && !r.Contains("ABCDE"), "redact: Windows product key");
        r = IaPrivacy.Redact("k sk-or-v1-EXAMPLEnotARealKeyForTests e gsk_ABCDEFGHIJKLMNOPQRSTUVWX e AIzaSyA1234567890abcdefghijklmnopqrstu e Authorization: Bearer abcdefghijklmnop123 e senha=hunter22 e ghp_0123456789abcdefghijklmnopqrstuvwxyz", ctx);
        check(!r.Contains("sk-or-v1-0") && !r.Contains("gsk_A") && !r.Contains("AIzaSy") && !r.Contains("abcdefghijklmnop123") && !r.Contains("hunter22") && !r.Contains("ghp_0") && r.Contains("Bearer <token>") && r.Contains("senha=<oculto>"), "redact: API keys and tokens: " + r);
        IaPrivacy.RegisterSecret("minha-chave-local-XYZ");
        check(IaPrivacy.StripSecrets("usei minha-chave-local-XYZ aqui") == "usei <chave> aqui", "redact: a key saved in the launcher never leaves, whatever its format");
        check(!ErrorReports.Redact("x minha-chave-local-XYZ").Contains("minha-chave-local-XYZ"), "redact: crash reports strip the saved keys too");
        IaPrivacy.ForgetSecret("minha-chave-local-XYZ");
        check(IaPrivacy.Redact("", ctx) == "" && IaPrivacy.Redact(null, ctx) == "", "redact: empty text");

        // as chaves: cifradas (aqui, o protetor que só embaralha), lidas de volta, apagadas
        var stored = new Dictionary<string, string>();
        var keys = new IaKeyStore(stored, new PlainProtector());
        keys.Set("groq", "gsk_segredo_de_teste_123456789");
        check(keys.Has("groq") && keys.Get("groq") == "gsk_segredo_de_teste_123456789" && !stored["groq"].Contains("segredo"), "keys: saved scrambled, read back");
        check(!IaPrivacy.StripSecrets("x gsk_segredo_de_teste_123456789 y").Contains("segredo"), "keys: a saved key is stripped from any text");
        keys.Set("groq", null);
        check(!keys.Has("groq") && keys.Get("groq") is null, "keys: deleting removes it");
        check(new PlainProtector().Unprotect("dpapi:AAAA") is null, "keys: a key from another protector (another PC) is not read as text");
    }

    static void ToolsAndActions(Action<bool, string> check)
    {
        Func<string?, string?> resolve = t => t?.ToLowerInvariant() is "larp" or "nvidia" ? t.ToLowerInvariant() : null;
        check(IaJson.ParseArgs("{\"port\":\"larp\"}")["port"]?.ToString() == "larp", "args: plain JSON");
        check(IaJson.ParseArgs("```json\n{\"qual\":\"jogo\"}\n```")["qual"]?.ToString() == "jogo", "args: JSON inside a code fence");
        check(IaJson.ParseArgs("aqui: {\"linhas\": 50} pronto")["linhas"]?.ToString() == "50", "args: JSON with text around it");
        check(IaJson.ParseArgs("lixo").Count == 0 && IaJson.ParseArgs(null).Count == 0 && IaJson.ParseArgs("[1,2]").Count == 0, "args: garbage, empty or not an object = no args");
        check(IaJson.Int(IaJson.ParseArgs("{\"linhas\":\"120\"}"), "linhas") == 120, "args: a number written as text");

        var defs = IaTools.Definitions();
        var names = defs.Select(d => d!["function"]!["name"]!.ToString()).ToList();
        check(names.Count <= 24 && IaTools.ReadOnly.All(names.Contains) && names.Contains(IaTools.SuggestAction), "tools: every read tool and sugerir_acao are defined, within the server's 24");
        check(IaJson.Bytes(defs) < 12 * 1024, "tools: the definitions stay small (" + IaJson.Bytes(defs) + " bytes)");

        IaAction? V(string json, out string error) => IaTools.ValidateAction(IaJson.ParseArgs(json), resolve, out error);
        check(V("""{"tipo":"formatar_disco","motivo":"x"}""", out var e) is null && e.Contains("desconhecido"), "action: unknown type refused");
        check(V("""{"motivo":"x"}""", out _) is null, "action: no type refused");
        check(V("""{"tipo":"limpar_cache","motivo":"x"}""", out e) is null && e.Contains("port"), "action: clear cache needs the port");
        check(V("""{"tipo":"limpar_cache","port":"inexistente","motivo":"x"}""", out e) is null && e.Contains("desconhecido"), "action: an unknown port is refused");
        var a = V("""{"tipo":"LIMPAR_CACHE","port":"LARP","motivo":"o cache estragou"}""", out _);
        check(a is { Tipo: "limpar_cache", Port: "larp", Motivo: "o cache estragou" }, "action: valid clear cache, type and port normalized");
        check(V("""{"tipo":"escolher_pasta","motivo":"x"}""", out _) is { Port: null }, "action: choosing the folder needs no port");
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP_CONSOLE","motivo":"x"}""", out _) is null, "action: change option needs a value");
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP CONSOLE; rm","valor":"s","motivo":"x"}""", out _) is null, "action: an option key with odd characters is refused");
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP_CONSOLE","valor":"s","motivo":"x"}""", out _) is { Chave: "LP_CONSOLE", Valor: "s" }, "action: valid change option");
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP_CONSOLE","valor":"","motivo":"x"}""", out _) is { Valor: "" }, "action: change option back to the default (empty value)");
        check(V("""{"tipo":"trocar_versao","port":"larp","detalhe":"v1.2.6","motivo":"x"}""", out _) is { Detalhe: "v1.2.6" }, "action: switch version with a tag");
        check(V("""{"tipo":"trocar_versao","port":"larp","detalhe":"v1; del C:\\","motivo":"x"}""", out _) is null, "action: a version with odd characters is refused");
        check(V("""{"tipo":"abrir_link","detalhe":"https://evil.example/x","motivo":"x"}""", out _) is null, "action: a link outside the list is refused");
        check(V("""{"tipo":"abrir_link","detalhe":"https://www.nvidia.com/drivers","motivo":"x"}""", out _) is not null, "action: a driver link is allowed");
        check(IaTools.SafeLink("https://openrouter.ai/keys") && IaTools.SafeLink("https://github.com/RParagon/Launcher-do-rafa/issues"), "link: provider keys page and the launcher's GitHub");
        check(!IaTools.SafeLink("http://www.nvidia.com") && !IaTools.SafeLink("https://github.com/alguem/malware") && !IaTools.SafeLink("https://user@nvidia.com/") && !IaTools.SafeLink("https://nvidia.com.evil.example/") && !IaTools.SafeLink("javascript:alert(1)") && !IaTools.SafeLink(null),
            "link: http, other GitHub repos, user info, look-alike hosts and scripts are refused");
        // a geração de quadros do DLSS só nas RTX 40 e 50 (report #161: "DLSS 2×" sugerido numa RTX 2080 Ti)
        var gpuBefore = FrameGenCard.Gpu;
        FrameGenCard.Gpu = () => "NVIDIA GeForce RTX 2080 Ti 32.0.16.2140";
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP_FRAMEGEN","valor":"dlss 2x","motivo":"x"}""", out e) is null && e.Contains("fsr 2x"), "action: DLSS frame generation refused on an RTX 20, FSR offered");
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP_FRAMEGEN","valor":"mvfg 2x","motivo":"x"}""", out _) is not null, "action: MVFG frame generation is fine on an RTX 20");
        FrameGenCard.Gpu = () => "NVIDIA GeForce RTX 4070";
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP_FRAMEGEN","valor":"dlss 2x","motivo":"x"}""", out _) is not null, "action: DLSS 2x is fine on an RTX 40");
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP_FRAMEGEN","valor":"dlss 4x","motivo":"x"}""", out _) is null, "action: DLSS 4x refused on an RTX 40");
        FrameGenCard.Gpu = () => "NVIDIA GeForce RTX 5080";
        check(V("""{"tipo":"mudar_opcao","port":"larp","chave":"LP_FRAMEGEN","valor":"dlss 4x","motivo":"x"}""", out _) is not null, "action: DLSS 4x is fine on an RTX 50");
        FrameGenCard.Gpu = gpuBefore;
        check(FrameGenCard.LarpFrameGen("dlss 3x", "AMD Radeon RX 7600") == "fsr 2x" && FrameGenCard.LarpFrameGen("dlss 3x", "NVIDIA GeForce RTX 4060 Laptop GPU") == "dlss 2x"
              && FrameGenCard.LarpFrameGen("dlss 2x", "") == "dlss 2x" && FrameGenCard.LarpFrameGen("mvfg 4x", "NVIDIA GeForce GTX 1660") == "mvfg 4x" && FrameGenCard.LarpFrameGen("", "x") == "",
            "larp frame generation: DLSS on a card without it becomes FSR 2x, 3x on an RTX 40 becomes 2x, unknown card and other kinds untouched");
        var longMotivo = V("{\"tipo\":\"abrir_conferir_pc\",\"motivo\":\"" + new string('a', 500) + "\"}", out _);
        check(longMotivo!.Motivo.Length <= 240, "action: a long reason is cut");

        // sem ferramentas: as sugestões no texto
        var (clean, acts) = IaTools.ParseInline("Faça assim.\n[[acao: limpar_cache | larp | - | o cache estragou]]\n[[ação: mudar_opcao | larp | LP_CONSOLE=s | placa de 8 GB]]\n[[acao: apagar_tudo | larp | - | x]]\nFim.", resolve);
        check(acts.Count == 2 && acts[0].Tipo == "limpar_cache" && acts[1] is { Chave: "LP_CONSOLE", Valor: "s" } && clean is "Faça assim.\n\nFim." or "Faça assim.\nFim.", "inline: valid suggestions read, invalid dropped, lines removed: " + clean);
        check(IaTools.LooksLikeFakeToolCall("{\"name\": \"ler_log\", \"arguments\": {}}") && IaTools.LooksLikeFakeToolCall("<tool_call>x") && IaTools.LooksLikeFakeToolCall("vou chamar ler_log(port=\"larp\")"), "fake tool call: JSON, tags and calls written as text");
        check(!IaTools.LooksLikeFakeToolCall("Abra o log do jogo e veja o erro.") && !IaTools.LooksLikeFakeToolCall(null), "fake tool call: normal text is not one");
    }

    static void Truncation(Action<bool, string> check)
    {
        var log = "INICIO\n" + string.Join("\n", Enumerable.Range(1, 3000).Select(i => $"linha {i} com acentuação"))+ "\nERRO NO FIM";
        var c = IaText.Clip(log, IaText.ToolResultBytes);
        check(Encoding.UTF8.GetByteCount(c) <= IaText.ToolResultBytes && c.EndsWith("ERRO NO FIM") && c.StartsWith("INICIO") && c.Contains("cortados"), "clip: a log keeps its end (and a bit of the start) within 6 KB");
        var h = IaText.Clip(log, 2000, keepTail: false);
        check(Encoding.UTF8.GetByteCount(h) <= 2000 && h.StartsWith("INICIO") && !h.Contains("ERRO NO FIM"), "clip: keeping the start");
        check(IaText.Clip("curto", 100) == "curto", "clip: short text unchanged");
        var emoji = string.Concat(Enumerable.Repeat("😀", 3000));
        var ce = IaText.Clip(emoji, 1000);
        check(Encoding.UTF8.GetByteCount(ce) <= 1000 && ce.Count(char.IsHighSurrogate) == ce.Count(char.IsLowSurrogate) && !char.IsLowSurrogate(ce.TrimStart()[0]), "clip: never splits a surrogate pair");
        check(IaText.LastLines("a\nb\nc\nd\n", 2) == "c\nd" && IaText.LastLines("a", 5) == "a", "last lines");
    }

    static void Trimming(Action<bool, string> check)
    {
        var limits = IaLimits.Server;
        var big = new string('x', 5000);
        var msgs = new List<JsonObject> { IaMessages.System("sistema") };
        for (var i = 0; i < 12; i++)
        {
            msgs.Add(IaMessages.User($"pergunta {i}"));
            msgs.Add(IaMessages.Assistant(null, [new IaToolCall($"c{i}a", "ler_log", "{}"), new IaToolCall($"c{i}b", "info_pc", "{}")]));
            msgs.Add(IaMessages.Tool($"c{i}a", "ler_log", big));
            msgs.Add(IaMessages.Tool($"c{i}b", "info_pc", big));
            msgs.Add(IaMessages.Assistant($"resposta {i}"));
        }
        msgs.Add(IaMessages.User("a última pergunta"));
        var t = IaConversation.Trim(msgs, limits, extraBytes: 8000);
        var size = t.Sum(m => IaJson.Bytes(m) + 1);
        check(t.Count <= limits.MaxMessages, "trim: at most 40 messages (" + t.Count + ")");
        check(size <= limits.MaxBodyBytes - 8000, "trim: within the body limit (" + size + ")");
        check(IaMessages.Role(t[0]) == "system" && IaMessages.Role(t[1]) == "user" && IaMessages.Content(t[^1]) == "a última pergunta", "trim: keeps the system message, starts on a question and keeps the last question");
        // nenhum resultado sem a chamada dele
        var ids = new HashSet<string>(t.Where(IaMessages.HasToolCalls).SelectMany(m => m["tool_calls"]!.AsArray().Select(c => c!["id"]!.ToString())));
        check(t.Where(m => IaMessages.Role(m) == "tool").All(m => ids.Contains(m["tool_call_id"]!.ToString())), "trim: no tool result is left without its call");

        // uma pergunta só com muitas ferramentas: os resultados antigos dela são resumidos, as chamadas mais antigas saem
        var one = new List<JsonObject> { IaMessages.System("s"), IaMessages.User("q") };
        for (var i = 0; i < 30; i++)
        {
            one.Add(IaMessages.Assistant(null, [new IaToolCall($"k{i}", "ler_log", "{}")]));
            one.Add(IaMessages.Tool($"k{i}", "ler_log", new string('y', 6000)));
        }
        var t2 = IaConversation.Trim(one, limits, 8000);
        check(t2.Count <= limits.MaxMessages && t2.Sum(m => IaJson.Bytes(m) + 1) <= limits.MaxBodyBytes - 8000 && IaMessages.Content(t2[^1]).Length == 6000, "trim: one long round fits, the newest result stays whole");
        check(IaMessages.Role(t2[1]) == "user", "trim: the question of the round stays");

        // conteúdo grande demais (uma colagem enorme) é cortado; a do sistema até 16 KB
        var huge = IaConversation.Trim([IaMessages.System(new string('s', 40000)), IaMessages.User(new string('u', 60000))], limits);
        check(Encoding.UTF8.GetByteCount(IaMessages.Content(huge[0])) <= limits.MaxSystemBytes && Encoding.UTF8.GetByteCount(IaMessages.Content(huge[1])) <= limits.MaxContentBytes, "trim: each content within 24 KB, the system within 16 KB");
    }

    static void Parsing(Action<bool, string> check)
    {
        var r = IaClient.ParseReply("""{"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"a1","type":"function","function":{"name":"ler_log","arguments":"{\"qual\":\"jogo\"}"}},{"type":"function","function":{"name":"info_pc","arguments":{"x":1}}},{"id":"a3","function":{"name":"","arguments":"{}"}}]},"finish_reason":"tool_calls"}],"model":"m1","restante_hora":19,"restante_dia":54}""");
        check(r.Content is null && r.ToolCalls.Count == 2 && r.ToolCalls[0] is { Id: "a1", Name: "ler_log" } && r.ToolCalls[1].Id.Length > 0 && r.ToolCalls[1].Arguments.Contains("\"x\""), "reply: several tool calls, null content, missing id made up, object arguments, nameless call dropped");
        check(r.RestanteHora == 19 && r.RestanteDia == 54 && r.Model == "m1" && r.FinishReason == "tool_calls", "reply: proxy remaining questions and model");
        var msg = r.ToMessage();
        check(msg["content"] is null && msg["tool_calls"]!.AsArray().Count == 2, "reply: stored with the tool calls and null content");
        check(IaMessages.Assistant("oi")["tool_calls"] is null, "message: no tool_calls key when there are none (the server rejects an empty list)");
        var parts = IaClient.ParseReply("""{"choices":[{"message":{"role":"assistant","content":[{"type":"text","text":"Olá "},{"type":"text","text":"mundo"}]}}]}""");
        check(parts.Content == "Olá mundo" && parts.ToolCalls.Count == 0, "reply: content in parts");
        var legacy = IaClient.ParseReply("""{"choices":[{"message":{"role":"assistant","content":"","function_call":{"name":"info_pc","arguments":"{}"}}}]}""");
        check(legacy.Content is null && legacy.ToolCalls.Single().Name == "info_pc", "reply: the old function_call");
        var threw = false;
        try { IaClient.ParseReply("<html>erro</html>"); } catch (IaError e) { threw = e.Code == "provedor"; }
        check(threw, "reply: an unreadable answer is a provider error");
        threw = false;
        try { IaClient.ParseReply("""{"error":{"message":"model does not support tools"}}"""); } catch (IaError e) { threw = e.Code == "sem_ferramentas"; }
        check(threw, "reply: an error inside a 200 is still read");

        var models = IaClient.ParseModels(IaProviders.OpenRouterId, """{"data":[{"id":"z/pago"},{"id":"b/sem-tools:free","supported_parameters":["temperature"]},{"id":"c/com-tools:free","supported_parameters":["tools","temperature"]},{"id":"a/x:free"}]}""");
        check(models.Select(m => m.Id).SequenceEqual(["c/com-tools:free", "a/x:free", "b/sem-tools:free"]), "models: OpenRouter only free ones, tool-capable first: " + string.Join(",", models.Select(m => m.Id)));
        check(IaClient.PickModel(IaProviders.Get(IaProviders.OpenRouterId), null, models) == "c/com-tools:free", "models: picks the free one with tools");
        check(IaClient.PickModel(IaProviders.Get(IaProviders.OpenRouterId), "meu/modelo", models) == "meu/modelo", "models: the chosen one wins");
        var gem = IaClient.ParseModels(IaProviders.GeminiId, """{"data":[{"id":"models/gemini-2.5-flash"},{"id":"models/text-embedding-004"},{"id":"models/gemini-embedding-001"}]}""");
        check(gem.Count == 1 && gem[0].Id == "gemini-2.5-flash", "models: Gemini strips models/ and drops embeddings");
        check(IaClient.ParseModels(IaProviders.GroqId, "nada").Count == 0, "models: unreadable list = empty");
        var st = IaClient.ParseStatus("""{"ativo":true,"modelos":["a","b"],"limite_hora":20,"limite_dia":60}""");
        check(st is { Ativo: true, LimiteHora: 20, LimiteDia: 60 } && st.Modelos.Count == 2, "status: the proxy status");
    }

    static void Requests(Action<bool, string> check)
    {
        var msgs = new JsonArray(IaMessages.System("s"), IaMessages.User("oi"));
        var tools = IaTools.Definitions();

        var rafa = new IaEndpoint(IaProviders.Rafa, "", null, "");
        using (var req = IaClient.BuildChatRequest(rafa, Ctx, msgs, tools))
        {
            var body = JsonNode.Parse(req.Content!.ReadAsStringAsync().Result)!.AsObject();
            check(req.RequestUri!.ToString() == "https://servidor.exemplo/api/ia/chat" && req.Method == HttpMethod.Post, "request: proxy goes to the launcher's server /api/ia/chat");
            check(body["pc"]!.ToString() == "pc-123" && body["launcher"]!.ToString() == "1.2.3" && body["idioma"]!.ToString() == "pt" && body["messages"]!.AsArray().Count == 2 && body["tools"]!.AsArray().Count == tools.Count, "request: proxy body has pc, launcher, idioma, messages, tools");
            check(body["model"] is null && body["max_tokens"] is null && req.Headers.Authorization is null, "request: proxy sends no model and no key");
        }
        using (var req = IaClient.BuildChatRequest(rafa, Ctx, msgs, null))
            check(JsonNode.Parse(req.Content!.ReadAsStringAsync().Result)!["tools"] is null, "request: no tools key without tools");

        var key = "sk-or-v1-" + new string('a', 64);
        var or = new IaEndpoint(IaProviders.Get(IaProviders.OpenRouterId), IaProviders.Get(IaProviders.OpenRouterId).BaseUrl, key, "x/y:free");
        using (var req = IaClient.BuildChatRequest(or, Ctx, msgs, tools))
        {
            var body = JsonNode.Parse(req.Content!.ReadAsStringAsync().Result)!.AsObject();
            check(req.RequestUri!.ToString() == "https://openrouter.ai/api/v1/chat/completions", "request: OpenRouter URL");
            check(req.Headers.Authorization?.Scheme == "Bearer" && req.Headers.Authorization.Parameter == key, "request: OpenRouter key in the Authorization header");
            check(req.Headers.GetValues("HTTP-Referer").Single().Contains("github.com") && req.Headers.GetValues("X-Title").Single() == "Launcher do Rafa", "request: OpenRouter attribution headers");
            check(body["model"]!.ToString() == "x/y:free" && body["max_tokens"]!.GetValue<int>() == 1200 && body["tool_choice"]!.ToString() == "auto" && body["stream"]!.GetValue<bool>() == false, "request: model, max_tokens 1200, tool_choice, no stream");
            check(body["pc"] is null && !req.Content!.ReadAsStringAsync().Result.Contains(key), "request: own provider gets no launcher id, and the key is not in the body");
            var described = IaClient.Describe(req);
            check(!described.Contains(key) && described.Contains("Authorization: ***"), "request: the description (log) hides the key");
        }
        var groq = IaProviders.Get(IaProviders.GroqId);
        using (var req = IaClient.BuildChatRequest(new IaEndpoint(groq, groq.BaseUrl, "gsk_" + new string('b', 40), "llama"), Ctx, msgs, tools))
            check(req.RequestUri!.ToString() == "https://api.groq.com/openai/v1/chat/completions" && !req.Headers.Contains("HTTP-Referer"), "request: Groq URL, no OpenRouter headers");
        var gem = IaProviders.Get(IaProviders.GeminiId);
        using (var req = IaClient.BuildChatRequest(new IaEndpoint(gem, gem.BaseUrl, "AIza" + new string('c', 35), "gemini-2.5-flash"), Ctx, msgs, tools))
            check(req.RequestUri!.ToString() == "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", "request: Gemini's OpenAI-compatible URL");
        var ollama = IaProviders.Get(IaProviders.OllamaId);
        var olEp = new IaEndpoint(ollama, ollama.BaseUrl, null, "llama3.1");
        using (var req = IaClient.BuildChatRequest(olEp, Ctx, msgs, tools))
            check(req.RequestUri!.ToString() == "http://localhost:11434/v1/chat/completions" && req.Headers.Authorization is null && olEp.Local, "request: Ollama local, no key");
        var lm = IaProviders.Get(IaProviders.LmStudioId);
        check(lm.BaseUrl == "http://localhost:1234/v1" && lm.Local && !lm.NeedsKey, "providers: LM Studio local");
        var custom = new IaEndpoint(IaProviders.Get(IaProviders.CustomId), "http://192.168.0.5:8080/v1/", null, "m");
        using (var req = IaClient.BuildChatRequest(custom, Ctx, msgs, null))
            check(req.RequestUri!.ToString() == "http://192.168.0.5:8080/v1/chat/completions", "request: custom base URL with a trailing slash");
        check(IaClient.TimeoutFor(rafa) >= TimeSpan.FromSeconds(110), "timeout: proxy waits longer than the server's 100 s");
        check(IaProviders.All.Select(p => p.Id).Distinct().Count() == IaProviders.All.Length && IaProviders.Get("nao-existe") == IaProviders.Rafa, "providers: unique ids, unknown = the free one");
        check(IaProviders.All.Where(p => p.NeedsKey).All(p => p.KeyUrl.StartsWith("https://") && IaTools.SafeLink(p.KeyUrl)), "providers: every key page is an allowed https link");
    }

    static void Errors(Action<bool, string> check)
    {
        var e = IaError.FromHttp(429, """{"erro":"Você usou as 20 perguntas desta hora.","codigo":"limite","tentar_em":1380}""", null, proxy: true);
        check(e.Code == "limite" && e.RetryAfter == TimeSpan.FromSeconds(1380) && e.Message.Contains("20 perguntas"), "error: proxy limit with tentar_em");
        e = IaError.FromHttp(503, """{"erro":"O assistente está desligado.","codigo":"desligado"}""", null, true);
        check(e.Code == "desligado" && e.Message == "O assistente está desligado.", "error: proxy off");
        e = IaError.FromHttp(413, """{"erro":"grande","codigo":"grande_demais"}""", null, true);
        check(e.Code == "grande_demais", "error: proxy too big");
        e = IaError.FromHttp(502, """{"erro":"","codigo":"provedor"}""", null, true);
        check(e.Code == "provedor" && e.Message.Length > 0, "error: proxy provider error with no text still has a message");
        e = IaError.FromHttp(401, """{"error":{"message":"Invalid API key sk-or-v1-EXAMPLEnotARealKeyForTests"}}""", null, false);
        check(e.Code == "chave" && !e.Message.Contains("sk-or"), "error: 401 = key, without echoing it");
        e = IaError.FromHttp(429, """{"error":{"message":"Rate limit"}}""", TimeSpan.FromSeconds(30), false);
        check(e.Code == "limite" && e.RetryAfter == TimeSpan.FromSeconds(30), "error: 429 with Retry-After");
        e = IaError.FromHttp(404, """{"error":{"message":"The model `x` does not exist"}}""", null, false);
        check(e.Code == "modelo", "error: unknown model");
        e = IaError.FromHttp(500, "Internal Server Error", null, false);
        check(e.Code == "provedor" && e.Status == 500, "error: 5xx");
        e = IaError.FromHttp(400, """[{"error":{"code":400,"message":"Function calling is not enabled for this model"}}]""", null, false);
        check(e.Code == "sem_ferramentas", "error: Gemini list body, function calling not enabled");

        check(IaError.IsNoToolsError(400, """{"error":{"message":"llama2 does not support tools"}}"""), "no tools: Ollama");
        check(IaError.IsNoToolsError(404, """{"error":{"message":"No endpoints found that support tool use."}}"""), "no tools: OpenRouter");
        check(IaError.IsNoToolsError(400, """{"error":{"message":"tool calling is not supported for this model","type":"invalid_request_error"}}"""), "no tools: Groq-style");
        check(!IaError.IsNoToolsError(400, """{"error":{"message":"messages: content is required"}}"""), "no tools: other 400 is not");
        check(!IaError.IsNoToolsError(500, """{"error":{"message":"tools do not support"}}"""), "no tools: only 4xx");
    }

    static void Knowledge(Action<bool, string> check)
    {
        var ports = new List<IaKnowledge.PortLine> { new("larp", "larp", "NVIDIA, AMD"), new("nvidia", "VIctory NVIDIA", "NVIDIA"), new("donnie", "Donnie", "NVIDIA") };
        foreach (var lang in new[] { "pt", "en", "fa" })
            foreach (var noTools in new[] { false, true })
            {
                var p = IaKnowledge.Build(lang, ports, "larp (larp)", noTools);
                var bytes = Encoding.UTF8.GetByteCount(p);
                check(bytes <= IaLimits.Server.MaxSystemBytes, $"knowledge: the system prompt fits the server's 16 KB ({lang}, sem ferramentas={noTools}: {bytes} bytes)");
                check(p.Contains("sugerir_acao") || noTools, "knowledge: explains sugerir_acao");
                check(!noTools || p.Contains("[[acao:"), "knowledge: without tools, explains the inline suggestions");
                check(p.Contains("donnie") && p.Contains("larp"), "knowledge: lists the ports");
            }
        check(ErrorReports.Catalogue().Count >= 15 && ErrorReports.Catalogue().All(c => c.Problem.Advice.Length > 0), "knowledge: the known-problem catalogue comes from the launcher's own classifier");
    }

    static async Task Agent(Action<bool, string> check)
    {
        var groq = IaProviders.Get(IaProviders.GroqId);
        var key = "gsk_" + new string('k', 40);
        var ep = new IaEndpoint(groq, groq.BaseUrl, key, "llama");

        // 1) ferramentas: lê o log, sugere uma ação válida, uma inválida, chama uma ferramenta que não existe; depois responde
        var round = 0;
        var handler = new FakeHandler((_, _) => ++round == 1
            ? (200, Reply(null, """[{"id":"t1","type":"function","function":{"name":"ler_log","arguments":"{\"port\":\"larp\",\"qual\":\"jogo\"}"}},{"id":"t2","type":"function","function":{"name":"sugerir_acao","arguments":"{\"tipo\":\"limpar_cache\",\"port\":\"larp\",\"motivo\":\"cache estragado\"}"}},{"id":"t3","type":"function","function":{"name":"sugerir_acao","arguments":"{\"tipo\":\"apagar_windows\",\"motivo\":\"x\"}"}},{"id":"t4","type":"function","function":{"name":"rodar_comando","arguments":"{}"}}]"""))
            : (200, Reply("O cache do larp estragou. Clique no botão.")));
        var client = new IaClient(handler);
        var host = new FakeHost();
        var events = new List<IaEvent>();
        var session = new IaSession();
        var answer = await new IaAgent(client, host).SendAsync(session, ep, Ctx, "o jogo fecha", events.Add, CancellationToken.None);
        check(answer == "O cache do larp estragou. Clique no botão.", "agent: final answer");
        check(host.Ran.SequenceEqual(["ler_log"]), "agent: only the read tool ran (unknown tools and actions never run anything)");
        var toolEv = events.OfType<IaToolEvent>().Single();
        check(toolEv.Name == "ler_log" && !toolEv.Sent.Contains("Joao") && Encoding.UTF8.GetByteCount(toolEv.Sent) <= IaText.ToolResultBytes && toolEv.Sent.Contains("ERRO FINAL"), "agent: the tool result is redacted, cut to 6 KB, keeping the log's end");
        check(events.OfType<IaActionEvent>().Single().Action is { Tipo: "limpar_cache", Port: "larp" }, "agent: the valid suggestion becomes a button");
        check(events.OfType<IaNoteEvent>().Any(n => n.Text.Contains("apagar_windows")), "agent: the invalid suggestion is ignored with a note");
        var second = JsonNode.Parse(handler.Requests[1].Body)!["messages"]!.AsArray();
        var toolMsgs = second.Where(m => m!["role"]!.ToString() == "tool").ToList();
        check(toolMsgs.Count == 4 && toolMsgs.Any(m => m!["content"]!.ToString().Contains("ferramenta desconhecida")) && toolMsgs.Any(m => m!["content"]!.ToString().StartsWith("ok:")), "agent: every call gets a result (unknown tool explained, suggestion acknowledged)");
        check(second[0]!["role"]!.ToString() == "system" && second[0]!["content"]!.ToString() == "sistema", "agent: system message first");
        check(handler.Requests.All(r => r.Req.Headers.Authorization?.Parameter == key) && !client.Log.Any(l => l.Contains(key)) && client.Log.Count > 0, "agent: the key only in the provider's header, never in the log");
        check(session.History.Count == 7 && session.Model == "modelo-teste", "agent: history keeps the question, the calls, the results and the answer");

        // 2) o modelo não aceita ferramentas: passa para o diagnóstico pronto e lê as sugestões do texto
        round = 0;
        handler = new FakeHandler((_, body) => ++round == 1
            ? (400, """{"error":{"message":"model does not support tools"}}""")
            : (200, Reply("Atualize o driver.\n[[acao: abrir_conferir_pc | - | - | conferir o PC]]")));
        host = new FakeHost();
        events.Clear();
        session = new IaSession();
        answer = await new IaAgent(new IaClient(handler), host).SendAsync(session, ep, Ctx, "trava", events.Add, CancellationToken.None);
        var retryBody = JsonNode.Parse(handler.Requests[1].Body)!.AsObject();
        var lastUser = retryBody["messages"]!.AsArray().Last(m => m!["role"]!.ToString() == "user")!["content"]!.ToString();
        check(session.NoTools && retryBody["tools"] is null && host.Diagnostics == 1, "no tools: retried without tools, with the diagnosis");
        check(lastUser.Contains("DIAGNÓSTICO") && lastUser.Contains("RTX 4070") && lastUser.EndsWith("trava") && !lastUser.Contains("joao@exemplo.com"), "no tools: the diagnosis goes (redacted) with the question");
        check(retryBody["messages"]![0]!["content"]!.ToString() == "sistema sem ferramentas", "no tools: the system prompt for models without tools");
        check(answer == "Atualize o driver." && events.OfType<IaActionEvent>().Single().Action.Tipo == "abrir_conferir_pc", "no tools: the inline suggestion becomes a button and leaves the text");
        check(events.OfType<IaNoteEvent>().Any(), "no tools: a note says so");

        // 3) o modelo escreve a chamada no texto: também vira o modo sem ferramentas (uma vez)
        round = 0;
        handler = new FakeHandler((_, _) => ++round == 1 ? (200, Reply("{\"name\": \"ler_log\", \"arguments\": {\"qual\": \"jogo\"}}")) : (200, Reply("Resposta com o diagnóstico.")));
        session = new IaSession();
        answer = await new IaAgent(new IaClient(handler), new FakeHost()).SendAsync(session, ep, Ctx, "oi", _ => { }, CancellationToken.None);
        check(session.NoTools && answer == "Resposta com o diagnóstico." && handler.Requests.Count == 2, "fake tool call: retried once in no-tools mode");

        // 4) servidor do launcher: o limite de quem pergunta ao mesmo tempo (tentar_em 15) espera e tenta mais uma vez
        round = 0;
        handler = new FakeHandler((_, _) => ++round == 1
            ? (429, """{"erro":"Muita gente agora.","codigo":"limite","tentar_em":15}""")
            : (200, Reply("Pronto.", extra: ",\"restante_hora\":19,\"restante_dia\":54")));
        var waited = TimeSpan.Zero;
        session = new IaSession();
        var rafa = new IaEndpoint(IaProviders.Rafa, "", null, "");
        answer = await new IaAgent(new IaClient(handler), new FakeHost()) { Delay = (t, _) => { waited = t; return Task.CompletedTask; } }
            .SendAsync(session, rafa, Ctx, "oi", _ => { }, CancellationToken.None);
        check(answer == "Pronto." && waited == TimeSpan.FromSeconds(15) && session.RestanteHora == 19 && session.RestanteDia == 54, "proxy: waits tentar_em (15 s) once and keeps the remaining questions");
        check(handler.Requests.All(r => r.Req.RequestUri!.AbsolutePath == "/api/ia/chat" && r.Req.Headers.Authorization is null), "proxy: no key goes to the launcher's server");

        // 5) o limite longo (por hora) não espera: o erro vai para a tela com o tentar_em
        handler = new FakeHandler((_, _) => (429, """{"erro":"Você usou as perguntas desta hora.","codigo":"limite","tentar_em":1380}"""));
        IaError? err = null;
        try { await new IaAgent(new IaClient(handler), new FakeHost()) { Delay = (_, _) => throw new Exception("não devia esperar") }.SendAsync(new IaSession(), rafa, Ctx, "oi", _ => { }, CancellationToken.None); }
        catch (IaError x) { err = x; }
        check(err is { Code: "limite" } && err.RetryAfter == TimeSpan.FromSeconds(1380) && handler.Requests.Count == 1, "proxy: the hourly limit is shown, not retried");

        // 5b) o grátis do launcher falhou (502 do servidor ou do proxy da frente, sem JSON): tenta mais uma vez sozinho
        round = 0;
        handler = new FakeHandler((_, _) => ++round == 1 ? (502, "<html>Bad Gateway</html>") : (200, Reply("Agora foi.")));
        waited = TimeSpan.Zero;
        var notes = new List<string>();
        answer = await new IaAgent(new IaClient(handler), new FakeHost()) { Delay = (t, _) => { waited = t; return Task.CompletedTask; } }
            .SendAsync(new IaSession(), rafa, Ctx, "oi", ev => { if (ev is IaNoteEvent n) notes.Add(n.Text); }, CancellationToken.None);
        check(answer == "Agora foi." && waited == TimeSpan.FromSeconds(3) && handler.Requests.Count == 2 && notes.Count == 1, "proxy: a failed provider is retried once by itself");
        err = null;
        handler = new FakeHandler((_, _) => (502, "<html>Bad Gateway</html>"));
        try { await new IaAgent(new IaClient(handler), new FakeHost()) { Delay = (_, _) => Task.CompletedTask }.SendAsync(new IaSession(), rafa, Ctx, "oi", _ => { }, CancellationToken.None); }
        catch (IaError x) { err = x; }
        check(err is { Code: "provedor" } && !err.Message.Contains("html", StringComparison.OrdinalIgnoreCase) && handler.Requests.Count == 2, "proxy: a gateway 502 shows a friendly message after the retry");

        // 5c) a IA no PC: o modelo pela placa, o "já tem o modelo" e o progresso do download do Ollama
        check(IaLocal.RecommendModel(8UL << 30) == "qwen3:8b" && IaLocal.RecommendModel(6UL << 30) == "qwen3:4b" && IaLocal.RecommendModel(0) == "qwen3:4b", "local AI: model picked by video memory");
        check(IaLocal.HasModel(["qwen3:8b", "llama3.1:latest"], "llama3.1") && IaLocal.HasModel(["qwen3:8b"], "QWEN3:8b") && !IaLocal.HasModel(["qwen3:4b"], "qwen3:8b"), "local AI: installed model match");
        check(IaLocal.ParseTags("""{"models":[{"name":"qwen3:8b","model":"qwen3:8b"},{"model":"x:1"}]}""").SequenceEqual(["qwen3:8b", "x:1"]) && IaLocal.ParseTags("lixo").Count == 0, "local AI: /api/tags read");
        var pl = IaLocal.ParsePullLine("""{"status":"pulling abc","digest":"abc","total":200,"completed":50}""");
        check(pl is { Fraction: 0.25, Error: null } && IaLocal.ParsePullLine("""{"error":"pull model manifest: file does not exist"}""") is { Error.Length: > 0 } && IaLocal.ParsePullLine("") is null, "local AI: pull progress and errors");

        // 6) o modelo que chama ferramentas sem parar: na 9ª rodada vai sem ferramentas e tem de responder
        round = 0;
        handler = new FakeHandler((_, body) =>
        {
            round++;
            return JsonNode.Parse(body)!["tools"] is null ? (200, Reply("Chega de ler: a resposta.")) : (200, Reply(null, "[{\"id\":\"r" + round + "\",\"type\":\"function\",\"function\":{\"name\":\"info_pc\",\"arguments\":\"{}\"}}]"));
        });
        answer = await new IaAgent(new IaClient(handler), new FakeHost()).SendAsync(new IaSession(), ep, Ctx, "oi", _ => { }, CancellationToken.None);
        check(answer == "Chega de ler: a resposta." && handler.Requests.Count == IaAgent.MaxRounds + 1, "agent: at most 8 tool rounds, then answers without tools");
        check(handler.Requests.All(r => Encoding.UTF8.GetByteCount(r.Body) <= IaLimits.Server.MaxBodyBytes), "agent: every request within the server's 96 KB");

        // 7) cancelar
        var cts = new CancellationTokenSource();
        handler = new FakeHandler((_, _) => { cts.Cancel(); return (200, Reply("tarde")); });
        err = null;
        try { await new IaAgent(new IaClient(handler), new FakeHost()).SendAsync(new IaSession(), ep, Ctx, "oi", _ => { }, cts.Token); }
        catch (IaError x) { err = x; }
        catch (OperationCanceledException) { err = new IaError("cancelado", ""); }
        check(err?.Code == "cancelado", "agent: cancel stops the request");
    }
}
