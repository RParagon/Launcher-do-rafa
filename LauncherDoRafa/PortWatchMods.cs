using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>
/// A lista de mods do PortWatch (portwatch-vi.xyz/mods), para os detalhes da página MODS: curtidas, estrelas, a imagem do
/// mod e em quais ports os testers disseram que funciona. Vem do arquivo público data/mods.json do site (o mesmo que a
/// página deles lê); o launcher só lê. Fica guardado em cache por 1 hora, para abrir sem internet.
/// </summary>
public static class PortWatchMods
{
    public const string DataUrl = "https://portwatch-vi.xyz/data/mods.json";
    public const string PageUrl = "https://portwatch-vi.xyz/mods/";
    private static readonly TimeSpan Fresh = TimeSpan.FromHours(1);

    /// <summary>Um voto de "funciona" num port do PortWatch: quantos disseram que sim, de quantos.</summary>
    public sealed record Works(string Build, string Name, int Yes, int Of);

    /// <summary>Um mod da lista. Image: a imagem que o autor pôs no README (só https do GitHub). Url: a página dele no PortWatch.</summary>
    public sealed record Info(string Id, string Repo, string Category, int Likes, int Stars, string? Image, string? Lead, IReadOnlyList<Works> Works)
    {
        public string Url => PageUrl + "#" + Uri.EscapeDataString(Id);
    }

    /// <summary>Lê o mods.json: repo (dono/nome, minúsculo) → o mod. null = não é o formato esperado.</summary>
    public static Dictionary<string, Info>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("mods", out var mods) || mods.ValueKind != JsonValueKind.Array) return null;
            var map = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in mods.EnumerateArray())
            {
                if (m.ValueKind != JsonValueKind.Object || Str(m, "repo") is not { Length: > 2 } repo || Str(m, "id") is not { Length: > 0 } id) continue;
                var gh = m.TryGetProperty("gh", out var g) && g.ValueKind == JsonValueKind.Object ? g : (JsonElement?)null;
                var works = new List<Works>();
                if (m.TryGetProperty("works", out var w) && w.ValueKind == JsonValueKind.Array)
                    foreach (var v in w.EnumerateArray())
                        if (v.ValueKind == JsonValueKind.Object && Str(v, "build") is { Length: > 0 } b)
                            works.Add(new Works(Clean(b, 60), Clean(Str(v, "name") ?? b, 60), (int)(Num(v, "yes") ?? 0), (int)(Num(v, "n") ?? 0)));
                map[repo.Trim()] = new Info(Clean(id, 120), Clean(repo, 120), Clean(Str(m, "category") ?? "other", 30), (int)(Num(m, "likes") ?? 0),
                    (int)(Num(gh, "stars") ?? 0), SafeImage(Str(gh, "image")), Str(gh, "lead") is { } lead ? Clean(lead, 400) : null,
                    works.OrderByDescending(x => x.Of).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList());
            }
            return map.Count > 0 ? map : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Só imagens https do próprio GitHub (o README do autor): nada de endereço qualquer vindo de fora.</summary>
    public static string? SafeImage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && u.Host is "raw.githubusercontent.com" or "github.com" or "user-images.githubusercontent.com" or "private-user-images.githubusercontent.com"
        && u.AbsolutePath.Length < 400 ? u.AbsoluteUri : null;

    private static double? Num(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;

    private static string? Str(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Clean(string s, int max)
    {
        var t = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return t.Length > max ? t[..max] : t;
    }

    /// <summary>O voto do port do launcher: o build do PortWatch que é ele (o LarpCity vale para o larp NVIDIA e AMD).</summary>
    public static Works? For(Info info, string port, string? vendor) =>
        info.Works.FirstOrDefault(w => PortWatch.LauncherPort(w.Build, vendor) == port || (w.Build == "cnf" && port is Larp.Key or Larp.AmdKey));

    public static string CacheFile => Path.Combine(Settings.Dir, "cache", "portwatch-mods.json");

    private static Dictionary<string, Info>? _memory;

    /// <summary>A lista (do cache se tem menos de 1 hora; senão baixa; sem internet, a guardada). null = nada.</summary>
    public static async Task<Dictionary<string, Info>?> LoadAsync(HttpClient http, CancellationToken ct)
    {
        var file = CacheFile;
        Dictionary<string, Info>? cached = _memory;
        try
        {
            if (cached is null && File.Exists(file)) cached = _memory = Parse(await File.ReadAllTextAsync(file, ct));
            if (cached is not null && File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < Fresh) return cached;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            using var resp = await http.GetAsync(DataUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            resp.EnsureSuccessStatusCode();
            if (resp.Content.Headers.ContentLength > 16 * 1024 * 1024) return cached;
            var json = await resp.Content.ReadAsStringAsync(cts.Token);
            if (Parse(json) is not { } fresh) return cached;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllTextAsync(file, json, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return _memory = fresh;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            return cached;
        }
    }
}
