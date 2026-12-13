using System.Text.Json.Nodes;

namespace LauncherDoRafa;

/// <summary>O que o assistente precisa do launcher: rodar as ferramentas de leitura e saber dos ports.</summary>
public interface IIaHost
{
    /// <summary>Roda uma ferramenta de leitura (IaTools.ReadOnly) e devolve o texto para o modelo.</summary>
    Task<string> RunToolAsync(string name, JsonObject args, CancellationToken ct);
    /// <summary>A chave do port a partir do que o modelo escreveu (chave ou nome). null = não existe.</summary>
    string? ResolvePort(string? text);
    /// <summary>A mensagem do sistema (as regras e o que o assistente sabe). noTools = modelo sem ferramentas.</summary>
    string SystemPrompt(bool noTools);
    /// <summary>O diagnóstico pronto (para modelos sem ferramentas): PC, checagem, ports, partidas, queda, log.</summary>
    Task<string> DiagnosticoAsync(CancellationToken ct);
}

/// <summary>O que aconteceu numa rodada, para a tela mostrar (cada ferramenta lida, cada botão sugerido, os avisos).</summary>
public abstract record IaEvent;
/// <summary>Uma ferramenta que rodou: o que foi lido e exatamente o que foi mandado ao modelo.</summary>
public sealed record IaToolEvent(string Name, JsonObject Args, string Sent) : IaEvent;
public sealed record IaActionEvent(IaAction Action) : IaEvent;
/// <summary>Uma nota curta (sugestão recusada, troca para o modo sem ferramentas, espera do limite).</summary>
public sealed record IaNoteEvent(string Text) : IaEvent;

/// <summary>Uma conversa: as mensagens (sem a do sistema, que é montada a cada pergunta) e o que se sabe do modelo.</summary>
public sealed class IaSession
{
    public List<JsonObject> History { get; } = [];
    /// <summary>O modelo não aceita ferramentas: o diagnóstico vai junto da pergunta e as sugestões vêm no texto.</summary>
    public bool NoTools { get; set; }
    public string? Model { get; set; }
    public int? RestanteHora { get; set; }
    public int? RestanteDia { get; set; }
}

/// <summary>
/// O assistente: manda a pergunta, roda as ferramentas que o modelo pedir (até 8 rodadas por pergunta), devolve a
/// resposta. Nada muda no PC: as correções viram botões (IaActionEvent) que a pessoa clica.
/// </summary>
public sealed class IaAgent(IaClient client, IIaHost host, IaLimits? limits = null)
{
    public const int MaxRounds = 8;
    private readonly IaLimits _limits = limits ?? IaLimits.Server;
    /// <summary>Para os testes: esperar o tentar_em de verdade ou não.</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;

    public async Task<string> SendAsync(IaSession s, IaEndpoint ep, IaContext ctx, string userText, Action<IaEvent> onEvent, CancellationToken ct)
    {
        s.History.Add(IaMessages.User(userText));
        var tools = IaTools.Definitions();
        var toolsBytes = IaJson.Bytes(tools);
        var fakeRetry = false;
        for (var round = 0; round <= MaxRounds; round++)
        {
            var useTools = !s.NoTools && round < MaxRounds;
            var request = await BuildRequestAsync(s, useTools ? toolsBytes : 0, last: round == MaxRounds, ct);
            IaReply reply;
            try { reply = await ChatWithRetryAsync(ep, ctx, request, useTools ? tools : null, onEvent, ct); }
            catch (IaError e) when (e.Code == "sem_ferramentas" && useTools)
            {
                // o modelo não aceita ferramentas: segue com o diagnóstico pronto junto da pergunta
                s.NoTools = true;
                onEvent(new IaNoteEvent(Tr.T("Este modelo não usa ferramentas: mandei um diagnóstico pronto do PC junto da pergunta.")));
                round--;
                continue;
            }
            s.Model = reply.Model ?? s.Model;
            if (reply.RestanteHora is not null) s.RestanteHora = reply.RestanteHora;
            if (reply.RestanteDia is not null) s.RestanteDia = reply.RestanteDia;

            if (reply.ToolCalls.Count == 0 || !useTools)
            {
                var text = reply.Content ?? "";
                // escreveu a chamada no texto em vez de chamar: o modelo ignora as ferramentas. Tenta uma vez sem elas.
                if (useTools && !fakeRetry && IaTools.LooksLikeFakeToolCall(text))
                {
                    fakeRetry = true;
                    s.NoTools = true;
                    onEvent(new IaNoteEvent(Tr.T("Este modelo não usa ferramentas: mandei um diagnóstico pronto do PC junto da pergunta.")));
                    round--;
                    continue;
                }
                var (clean, actions) = IaTools.ParseInline(text, host.ResolvePort);
                foreach (var a in actions) onEvent(new IaActionEvent(a));
                if (clean.Length == 0 && actions.Count == 0) clean = Tr.T("(o modelo não respondeu nada; tente perguntar de outro jeito)");
                s.History.Add(IaMessages.Assistant(clean));
                return clean;
            }

            s.History.Add(reply.ToMessage());
            foreach (var call in reply.ToolCalls)
            {
                ct.ThrowIfCancellationRequested();
                var args = IaJson.ParseArgs(call.Arguments);
                string result;
                if (call.Name == IaTools.SuggestAction)
                {
                    if (IaTools.ValidateAction(args, host.ResolvePort, out var error) is { } action)
                    {
                        onEvent(new IaActionEvent(action));
                        result = "ok: o botão foi mostrado ao usuário; ele decide se clica. Não diga que já foi feito.";
                    }
                    else
                    {
                        onEvent(new IaNoteEvent(Tr.F("Sugestão ignorada: {0}", error)));
                        result = "erro: " + error;
                    }
                }
                else if (IaTools.ReadOnly.Contains(call.Name))
                {
                    try { result = await host.RunToolAsync(call.Name, args, ct); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { result = "erro ao ler: " + ex.Message; }
                    result = IaText.Clip(IaPrivacy.Redact(result), IaText.ToolResultBytes);
                    onEvent(new IaToolEvent(call.Name, args, result));
                }
                else result = $"erro: ferramenta desconhecida: {call.Name}. Use só: {string.Join(", ", IaTools.ReadOnly.Append(IaTools.SuggestAction))}.";
                s.History.Add(IaMessages.Tool(call.Id, call.Name, result));
            }
        }
        return ""; // não chega aqui: a última rodada é sem ferramentas
    }

    /// <summary>A mensagem do sistema, a conversa dentro dos limites e, sem ferramentas, o diagnóstico junto da última pergunta.</summary>
    private async Task<JsonArray> BuildRequestAsync(IaSession s, int toolsBytes, bool last, CancellationToken ct)
    {
        var list = new List<JsonObject> { IaMessages.System(host.SystemPrompt(s.NoTools)) };
        list.AddRange(s.History.Select(m => (JsonObject)m.DeepClone()));
        if (s.NoTools)
        {
            var i = list.FindLastIndex(m => IaMessages.Role(m) == "user");
            var diag = IaText.Clip(IaPrivacy.Redact(await host.DiagnosticoAsync(ct)), 12 * 1024);
            list[i]["content"] = "DIAGNÓSTICO DO PC (gerado pelo launcher agora, sem dados pessoais):\n" + diag + "\n\nPERGUNTA:\n" + IaMessages.Content(list[i]);
        }
        if (last) list.Add(IaMessages.User("(Responda agora com o que já tem, sem chamar ferramentas.)"));
        return new JsonArray(IaConversation.Trim(list, _limits, toolsBytes).Select(m => (JsonNode)m).ToArray());
    }

    /// <summary>O limite de quem está perguntando ao mesmo tempo (tentar_em até 15 s): espera e tenta mais uma vez.</summary>
    private async Task<IaReply> ChatWithRetryAsync(IaEndpoint ep, IaContext ctx, JsonArray msgs, JsonArray? tools, Action<IaEvent> onEvent, CancellationToken ct)
    {
        try { return await client.ChatAsync(ep, ctx, msgs, tools, ct); }
        catch (IaError e) when (e.Code == "limite" && e.RetryAfter is { } wait && wait <= TimeSpan.FromSeconds(15))
        {
            onEvent(new IaNoteEvent(Tr.F("Muita gente perguntando agora: tento de novo em {0} s.", Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)))));
            await Delay(wait, ct);
            return await client.ChatAsync(ep, ctx, msgs, tools, ct);
        }
        catch (IaError e) when (e.Code == "provedor" && ep.Provider.Proxy)
        {
            // o grátis do launcher falhou (provedor no limite ou fora): mais uma vez em instantes, já pelo próximo provedor
            onEvent(new IaNoteEvent(Tr.T("A IA não respondeu: tentando de novo…")));
            await Delay(TimeSpan.FromSeconds(3), ct);
            return await client.ChatAsync(ep, ctx, msgs, tools, ct);
        }
    }
}
