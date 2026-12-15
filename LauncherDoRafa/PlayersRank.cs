using System.Net.Http.Json;
using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>Uma linha do ranking de jogadores: a posição entre quem escolheu aparecer, o apelido e as horas.</summary>
public sealed record PlayerRankRow(int Place, string Name, double Hours, string PortName, bool Me);

/// <summary>A linha da própria pessoa: as horas, a posição entre todos os PCs e a do ranking (se aparece), e o apelido.</summary>
public sealed record PlayerRankMe(double Hours, int? PlaceAll, int? Place, string PortName, string Name, bool Shown, bool Hidden);

public sealed record PlayerRankBoard(int Days, List<PlayerRankRow> Top, int Players, PlayerRankMe? Me);

/// <summary>
/// RANKING > JOGADORES: quem mais jogou, em horas, pelas partidas que o launcher já manda ao servidor (servidor-online,
/// jogadores.py). Ninguém aparece com nome sem escolher: o apelido e o "aparecer no ranking" saem daqui. O servidor
/// recebe o InstallId (o mesmo código anônimo das partidas) e nunca o devolve.
/// </summary>
public static class PlayersRank
{
    public const int MaxName = 20;
    public static readonly int[] Periods = [7, 30, 0];

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"LauncherDoRafa/{AppInfo.Version.ToString(3)}");
        return http;
    }

    /// <summary>O apelido como o servidor vai guardar (mesma regra do jogadores.py): letras visíveis, espaços juntos, até 20.</summary>
    public static string Clean(string? name)
    {
        var s = new string((name ?? "").Where(c => !char.IsControl(c) && "~<>|`*_\\".IndexOf(c) < 0).ToArray());
        s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return (s.Length > MaxName ? s[..MaxName] : s).Trim();
    }

    /// <summary>O ranking do período (7, 30 ou 0 = sempre). null = sem internet ou o servidor não respondeu.</summary>
    public static async Task<PlayerRankBoard?> LoadAsync(Config cfg, int days, string installId, CancellationToken ct)
    {
        try
        {
            var url = $"{cfg.OnlineUrl.TrimEnd('/')}/ranking/jogadores?dias={days}&pc={Uri.EscapeDataString(installId)}";
            return Parse(await Http.GetStringAsync(url, ct));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    public static PlayerRankBoard? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            var top = new List<PlayerRankRow>();
            if (r.TryGetProperty("top", out var t) && t.ValueKind == JsonValueKind.Array)
                foreach (var x in t.EnumerateArray())
                    top.Add(new PlayerRankRow(Int(x, "posicao") ?? top.Count + 1, Str(x, "apelido"), Num(x, "horas") ?? 0, Str(x, "port_nome"), Bool(x, "eu")));
            PlayerRankMe? me = null;
            if (r.TryGetProperty("eu", out var e) && e.ValueKind == JsonValueKind.Object)
                me = new PlayerRankMe(Num(e, "horas") ?? 0, Int(e, "posicao_geral"), Int(e, "posicao"), Str(e, "port_nome"), Str(e, "apelido"), Bool(e, "mostrar"), Bool(e, "oculto"));
            return new PlayerRankBoard(Int(r, "dias") ?? 7, top, Int(r, "jogadores") ?? 0, me);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Guarda o apelido e se aparece. (ok, mensagem de erro para mostrar).</summary>
    public static async Task<(bool Ok, string Error)> SaveAsync(Config cfg, string installId, string name, bool show, CancellationToken ct)
    {
        try
        {
            using var resp = await Http.PostAsJsonAsync($"{cfg.OnlineUrl.TrimEnd('/')}/ranking/apelido",
                new Dictionary<string, object> { ["pc"] = installId, ["apelido"] = Clean(name), ["mostrar"] = show }, ct);
            if (resp.IsSuccessStatusCode) return (true, "");
            var body = await resp.Content.ReadAsStringAsync(ct);
            string code = "";
            try { code = JsonDocument.Parse(body).RootElement.GetProperty("erro").GetString() ?? ""; } catch (Exception) { /* sem corpo */ }
            return (false, code switch
            {
                "apelido" => Tr.T("Use de 2 a 20 letras, sem links."),
                "sem_partidas" => Tr.T("Jogue uma partida pelo launcher primeiro: o ranking conta as horas das partidas."),
                "limite" => Tr.T("Muitas trocas seguidas. Tente de novo daqui a pouco."),
                _ => Tr.T("Não deu para salvar agora. Tente de novo."),
            });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return (false, Tr.T("Sem internet: não deu para salvar.")); }
    }

    /// <summary>
    /// O cartão do perfil no HISTÓRICO (7 dias): o título (o apelido) e a linha de baixo (as horas, a posição entre todos
    /// os PCs, o port mais jogado e, para quem não aparece, como entrar na lista).
    /// </summary>
    public static (string Title, string Line) Profile(PlayerRankMe? me, int players, bool loading, bool failed)
    {
        if (loading) return (Tr.T("Seu perfil"), Tr.T("Carregando…"));
        if (failed) return (Tr.T("Seu perfil"), Tr.T("Não deu para carregar o ranking agora. Confira a internet."));
        var title = me is { Name.Length: > 0 } ? me.Name : Tr.T("Sem apelido");
        var parts = new List<string>();
        if (me is { Hours: > 0 })
        {
            parts.Add(Tr.F("{0} nos últimos 7 dias", Hours(me.Hours)));
            if (me.PlaceAll is { } all) parts.Add(players > 0 ? Tr.F("#{0} de {1} PCs", all, players.ToString("N0", Tr.Culture)) : "#" + all);
            if (me.PortName.Length > 0) parts.Add(Tr.F("mais jogado: {0}", me.PortName));
        }
        else parts.Add(Tr.T("Nenhuma partida nos últimos 7 dias"));
        var line = string.Join(" · ", parts);
        if (me is not { Shown: true } && me is not { Hidden: true })
            line += ". " + Tr.T("Você não aparece na lista: escolha um apelido e marque \"Aparecer no ranking\".");
        return (title, line);
    }

    /// <summary>A letra do círculo do perfil: a primeira do apelido, ou "?" sem apelido.</summary>
    public static string Initial(string? name) =>
        Clean(name) is { Length: > 0 } n ? char.ToUpper(n[0], Tr.Culture).ToString() : "?";

    /// <summary>"12,5 h", "45 min".</summary>
    public static string Hours(double h) =>
        h < 1 ? Tr.F("{0} min", Math.Round(h * 60)) : Tr.F("{0} h", h.ToString(h >= 100 ? "N0" : "0.#", Tr.Culture));

    private static string Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static double? Num(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    private static int? Int(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
    private static bool Bool(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
}
