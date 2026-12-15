using System.Net.Http.Json;
using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>Os votos que o servidor tem: quantos PCs pediram cada port do PortWatch e os que este PC marcou.</summary>
public sealed record PortVoteBoard(Dictionary<string, int> Votes, HashSet<string> Mine, int Max);

/// <summary>
/// RANKING > PORTS: o "QUERO NO LAUNCHER" dos ports do PortWatch que o launcher ainda não tem (servidor-online,
/// votos.py). O port é o id do PortWatch; o PC vai pelo InstallId (o mesmo código anônimo das partidas), que o servidor
/// nunca devolve. Cada PC vota em até Max ports e pode tirar o voto.
/// </summary>
public static class PortVotes
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"LauncherDoRafa/{AppInfo.Version.ToString(3)}");
        return http;
    }

    /// <summary>null = sem internet, ou um servidor que ainda não tem os votos (aí o botão nem aparece).</summary>
    public static async Task<PortVoteBoard?> LoadAsync(Config cfg, string installId, CancellationToken ct)
    {
        try { return Parse(await Http.GetStringAsync($"{cfg.OnlineUrl.TrimEnd('/')}/ranking/votos?pc={Uri.EscapeDataString(installId)}", ct)); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
    }

    public static PortVoteBoard? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("votos", out var v) || v.ValueKind != JsonValueKind.Object) return null;
            var votes = new Dictionary<string, int>();
            foreach (var p in v.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var n)) votes[p.Name] = n;
            return new PortVoteBoard(votes, Mine(r), r.TryGetProperty("max", out var m) && m.TryGetInt32(out var max) ? max : 5);
        }
        catch (JsonException) { return null; }
    }

    private static HashSet<string> Mine(JsonElement r)
    {
        var mine = new HashSet<string>();
        if (r.TryGetProperty("meus", out var a) && a.ValueKind == JsonValueKind.Array)
            foreach (var x in a.EnumerateArray())
                if (x.GetString() is { Length: > 0 } s) mine.Add(s);
        return mine;
    }

    /// <summary>Marca (want) ou tira o voto. (ok, votos do port agora, os do PC agora, mensagem de erro para mostrar).</summary>
    public static async Task<(bool Ok, int Votes, HashSet<string>? Mine, string Error)> VoteAsync(Config cfg, string installId, string port, bool want, CancellationToken ct)
    {
        try
        {
            using var resp = await Http.PostAsJsonAsync($"{cfg.OnlineUrl.TrimEnd('/')}/ranking/voto",
                new Dictionary<string, object> { ["pc"] = installId, ["port"] = port, ["voto"] = want }, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            JsonElement root = default;
            try { root = JsonDocument.Parse(body).RootElement.Clone(); } catch (JsonException) { /* sem corpo */ }
            if (resp.IsSuccessStatusCode && root.ValueKind == JsonValueKind.Object)
                return (true, root.TryGetProperty("votos", out var n) && n.TryGetInt32(out var c) ? c : 0, Mine(root), "");
            var code = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("erro", out var e) ? e.GetString() ?? "" : "";
            var max = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("max", out var mx) && mx.TryGetInt32(out var m) ? m : 5;
            return (false, 0, null, code switch
            {
                "max_votos" => Tr.F("Você já votou em {0} ports. Tire o voto de um para votar neste.", max),
                "sem_partidas" => Tr.T("Jogue uma partida pelo launcher primeiro para poder votar."),
                "limite" => Tr.T("Muitas trocas seguidas. Tente de novo daqui a pouco."),
                _ => Tr.T("Não deu para salvar agora. Tente de novo."),
            });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return (false, 0, null, Tr.T("Sem internet: não deu para salvar.")); }
    }
}
