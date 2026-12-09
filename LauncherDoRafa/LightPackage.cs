using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>
/// A atualização pequena dos larp (NVIDIA, AMD e iceboerg). O backup de cada versão leva, além do pacote completo (uns
/// 126 MB), o larp-leve.zip (uns 10 a 16 MB: tudo menos as DLLs grandes do DLSS, do FSR, do D3D12 e do SDL) e o
/// larp-leve.json, com o SHA-256 de cada arquivo do pacote completo (.github/scripts/pacote_leve.py).
/// O leve só vale quando cada DLL que ficou de fora já está no PC com o mesmo SHA-256: o resultado é igual, arquivo por
/// arquivo, ao do pacote completo. Qualquer diferença: baixa o completo.
/// </summary>
public static class LightPackage
{
    public const string ZipName = "larp-leve.zip";
    public const string ManifestName = "larp-leve.json";

    public sealed record Entry(string Path, long Size, string Sha256, bool InLight);

    /// <summary>A lista do larp-leve.json; null se não der para confiar nela (formato novo, caminho para fora da pasta, vazia).</summary>
    public static List<Entry>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.GetProperty("formato").GetInt32() != 1) return null;
            var list = new List<Entry>();
            foreach (var f in doc.RootElement.GetProperty("arquivos").EnumerateArray())
            {
                var path = f.GetProperty("caminho").GetString() ?? "";
                var sha = (f.GetProperty("sha256").GetString() ?? "").ToLowerInvariant();
                if (path.Length == 0 || path.Contains('\\') || path.Contains(':') || path.Split('/').Any(p => p is "" or "." or "..") || sha.Length != 64) return null;
                list.Add(new Entry(path, f.GetProperty("tamanho").GetInt64(), sha, f.GetProperty("leve").GetBoolean()));
            }
            return list.Any(e => e.InLight) ? list : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>Tudo que não vem no leve já está em <paramref name="into"/>, igual (tamanho e SHA-256)?</summary>
    public static async Task<bool> FitsAsync(List<Entry> entries, string into, CancellationToken ct)
    {
        var missing = entries.Where(e => !e.InLight).ToList();
        // primeiro só os tamanhos: numa instalação nova não lê nada
        if (missing.Any(e => new FileInfo(Path.Combine(into, e.Path)) is var f && (!f.Exists || f.Length != e.Size))) return false;
        foreach (var e in missing)
        {
            await using var f = File.OpenRead(Path.Combine(into, e.Path));
            if (Convert.ToHexString(await SHA256.HashDataAsync(f, ct)).ToLowerInvariant() != e.Sha256) return false;
        }
        return true;
    }

    /// <summary>O zip tem exatamente os arquivos que a lista diz que vêm no leve?</summary>
    public static bool Matches(ZipArchive zip, List<Entry> entries)
    {
        var inside = zip.Entries.Where(e => e.Name.Length > 0).ToDictionary(e => e.FullName, e => e.Length, StringComparer.OrdinalIgnoreCase);
        var wanted = entries.Where(e => e.InLight).ToList();
        return inside.Count == wanted.Count && wanted.All(e => inside.TryGetValue(e.Path, out var size) && size == e.Size);
    }

    /// <summary>
    /// Tira da pasta shader-replace (ao lado do larp.exe) os shaders que não são da versão instalada. O zip é extraído por
    /// cima da instalação, e os que a versão nova deixou de ter continuavam lá: o larp carrega tudo que acha na pasta, e o
    /// autor do larp-amd avisa que o larp.exe e essa pasta têm que ser do mesmo pacote. Um pacote sem a pasta não mexe em nada.
    /// </summary>
    public static int RemoveOldShaders(string into, IEnumerable<string> packageFiles)
    {
        const string folder = "/shader-replace/";
        var byDir = packageFiles.Select(p => "/" + p.Replace('\\', '/'))
            .Where(p => p.LastIndexOf('/') is var i && i >= 0 && p[..(i + 1)].EndsWith(folder, StringComparison.OrdinalIgnoreCase) && i + 1 < p.Length)
            .GroupBy(p => p[1..p.LastIndexOf('/')], StringComparer.OrdinalIgnoreCase);
        var removed = 0;
        foreach (var g in byDir)
        {
            var dir = Path.Combine(into, g.Key);
            if (!Directory.Exists(dir)) continue;
            var keep = g.Select(p => Path.GetFileName(p)!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(dir))
            {
                if (keep.Contains(Path.GetFileName(f))) continue;
                File.Delete(f);
                removed++;
            }
        }
        return removed;
    }
}
