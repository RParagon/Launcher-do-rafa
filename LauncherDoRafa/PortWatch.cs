using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>
/// O ranking do PortWatch (portwatch-vi.xyz), para a página RANKING: a nota de cada port pelos relatos dos testers do
/// PortWatch Lab, o FPS por marca de placa, de quantos relatos saiu, quanto cai e quanto pede de memória.
///
/// Vem do arquivo público data/community.json do site (o mesmo que a página deles lê). O launcher só lê: não manda nada
/// para lá. A última resposta fica guardada em %APPDATA%\LauncherDoRafa\cache, para a página abrir sem internet e para
/// não pedir de novo antes de 15 minutos.
/// </summary>
public static class PortWatch
{
    public const string SiteUrl = "https://portwatch-vi.xyz/";
    public const string DataUrl = "https://portwatch-vi.xyz/data/community.json";
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);

    /// <summary>Um port na lista do PortWatch. Os números vêm dos relatos (null = ainda sem relato que dê para contar).</summary>
    public sealed record Build(
        string Id, string Name, string Repo, bool Retired, double? Score, double? Fps, double? FpsNvidia, double? FpsAmd,
        int ReportsNvidia, int ReportsAmd, double? Works, double? CrashesPerHour, double? VramGb, double? RamGb, int Testers, bool Playable)
    {
        /// <summary>O FPS nas placas da marca ("nvidia" ou "amd"), se tiver relato dela; senão o geral.</summary>
        public double? FpsFor(string? vendor) => vendor switch
        {
            "nvidia" when FpsNvidia is not null => FpsNvidia,
            "amd" when FpsAmd is not null => FpsAmd,
            _ => Fps,
        };

        public int ReportsFor(string? vendor) => vendor switch { "nvidia" => ReportsNvidia, "amd" => ReportsAmd, _ => ReportsNvidia + ReportsAmd };

        public string Url => SiteUrl + "#" + Uri.EscapeDataString(Id);
    }

    public sealed record Ranking(DateTime? Updated, int Testers, int Reports, List<Build> Builds);

    /// <summary>
    /// Por que o port não serve neste PC ("" = serve, ou não dá para saber). vendor: "nvidia", "amd" ou null (não deu para
    /// saber a placa: nada é cortado por marca). A memória de vídeo tem 1 GB de folga: uma placa de 8 GB mostra 7,x.
    /// </summary>
    public static string WhyNot(Build b, string? vendor, double? vramGb, double? ramGb)
    {
        if (!b.Playable) return "nao-joga";
        if (vendor is not null && b.ReportsFor(vendor) == 0 && b.ReportsNvidia + b.ReportsAmd > 0) return "marca";
        if (vramGb is > 0 && b.VramGb is { } needV && needV > vramGb.Value + 1) return "vram";
        if (ramGb is > 0 && b.RamGb is { } needR && needR > ramGb.Value + 1) return "ram";
        return "";
    }

    /// <summary>
    /// O port do launcher que é este do PortWatch (null = o launcher não tem). O LarpCity sai em pacote NVIDIA e AMD: vale
    /// o da placa do PC.
    /// </summary>
    public static string? LauncherPort(string id, string? vendor) => id switch
    {
        "cnf" => vendor == "amd" ? Larp.AmdKey : Larp.Key,
        "vodka" => Larp.VodkaKey,
        "larp-amd" => Larp.IceKey,
        "minixs" => MiniVi.Key,
        "victory-bogdy" => Bogdy.Key,
        "victory-xmem" => "xmem",
        "revictory" => "revictory",
        "darner" => Darner.Key,
        "victory-rx580" => OldWolf.Key,
        "eikkapine-s-amd-victory-build" => "vamd",
        "mandy" => "mandy",
        "leila" => Leila.Key,
        "foxhound" => "foxhound",
        "whiplash-nvidia" => Whiplash.NvidiaKey,
        "whiplash-amd" => Whiplash.AmdKey,
        "sixmoon" => "sixmoon",
        "victory-nvidia" => "nvidia",
        "razda4a-xen" => "amd",
        "project-kovak" => Larp.KovakKey,
        "yotikz" => Larp.YotikzKey,
        "palmline" => Larp.PalmlineKey,
        "larp-more-better" => Larp.LarpMbKey,
        "kelvaroq" => Larp.KelvaroqKey,
        "radeoncity" or "radeon-city" => Larp.RadeonCityKey,
        "vodka-continued" => Larp.VodkaContKey,
        "recompdev-tequila" => Larp.TequilaKey, // o id "tequila" de lá é outro port, o Merlin (neon-agi)
        "vodka-rdna" => Larp.VodkaRdnaKey,
        "clancy-larp" => Larp.ClancyKey,
        "port-gellhorn" => Larp.GellhornKey,
        "victory-sandbar" => SandBar.Key,
        "victoryx" => Revive.Key,
        "larp-xmem" => LarpXmem.Key,
        "pengvin" => PengVin.Key,
        "whiplash" => vendor == "amd" ? Whiplash.AmdKey : Whiplash.NvidiaKey,
        _ => null,
    };

    /// <summary>Lê o community.json. null = não é o formato esperado. Do melhor para o pior (os sem nota no fim).</summary>
    public static Ranking? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("builds", out var builds) || builds.ValueKind != JsonValueKind.Object) return null;
            var list = new List<Build>();
            foreach (var p in builds.EnumerateObject())
            {
                var b = p.Value;
                if (b.ValueKind != JsonValueKind.Object) continue;
                var gta = Obj(b, "gta");
                var lab = Obj(b, "lab");
                var vendors = Obj(b, "byVendor");
                var nv = Obj(vendors, "NVIDIA");
                var amd = Obj(vendors, "AMD");
                list.Add(new Build(
                    p.Name, Clean(Str(b, "name") ?? p.Name, 60), Clean(Str(b, "repo") ?? "", 120), Str(b, "status") == "retired",
                    Num(lab, "score"), Num(gta, "fps"), Num(nv, "fps"), Num(amd, "fps"),
                    (int)(Num(nv, "reports") ?? 0), (int)(Num(amd, "reports") ?? 0),
                    Num(b, "worksShare"), Num(b, "crashesPerHour"), Num(gta, "vramGb"), Num(gta, "ramGb"),
                    (int)(Num(b, "testers") ?? 0),
                    lab is { } l && l.TryGetProperty("playable", out var pl) && pl.ValueKind == JsonValueKind.True));
            }
            if (list.Count == 0) return null;
            var totals = Obj(root, "totals");
            DateTime? updated = Str(root, "updated") is { } u && DateTime.TryParse(u, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;
            return new Ranking(updated, (int)(Num(totals, "testers") ?? 0), (int)(Num(totals, "reports") ?? 0),
                list.OrderByDescending(x => x.Score ?? -1).ThenByDescending(x => x.Testers).ToList());
        }
        catch (JsonException) { return null; }
    }

    private static JsonElement? Obj(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static double? Num(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)
            && double.IsFinite(d) ? d : null;

    private static string? Str(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>O nome vem de fora: uma linha só, sem caracteres de controle, com tamanho máximo.</summary>
    private static string Clean(string s, int max)
    {
        var t = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return t.Length > max ? t[..max] : t;
    }

    public static string CacheFile => Path.Combine(Settings.Dir, "cache", "portwatch-community.json");

    /// <summary>
    /// O ranking: do arquivo guardado, se tem menos de 15 minutos (ou force = false e sem internet); senão baixa. Stale =
    /// veio do arquivo guardado porque não deu para baixar. null = sem internet e sem nada guardado.
    /// </summary>
    public static async Task<(Ranking? Data, bool Stale)> LoadAsync(HttpClient http, bool force, CancellationToken ct)
    {
        var file = CacheFile;
        Ranking? cached = null;
        try
        {
            if (File.Exists(file))
            {
                cached = Parse(await File.ReadAllTextAsync(file, ct));
                if (cached is not null && !force && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < Fresh) return (cached, false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* sem o arquivo guardado: baixa */ }
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            using var resp = await http.GetAsync(DataUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            resp.EnsureSuccessStatusCode();
            if (resp.Content.Headers.ContentLength > 8 * 1024 * 1024) return (cached, cached is not null);
            var json = await resp.Content.ReadAsStringAsync(cts.Token);
            if (Parse(json) is not { } fresh) return (cached, cached is not null);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllTextAsync(file, json, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* só não guarda */ }
            return (fresh, false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            return (cached, cached is not null);
        }
    }
}
