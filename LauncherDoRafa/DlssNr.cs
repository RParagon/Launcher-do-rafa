using System.IO.Compression;
using System.Security.Cryptography;

namespace LauncherDoRafa;

/// <summary>
/// DLSS 5 (Neural Rendering) no VODKA: o motor dele tem desde a v0.7.2 (crates/larp-gpu/src/dlss/nr.rs, experimental e
/// desligado por padrão). Liga pela linha "neural_rendering = on" do settings.ini do jogo (o F10 > Imagem ou o launcher
/// deles; não tem variável) e precisa do modelo, o nvngx_dlssnr.dll, que o "Get Runtimes" do launcher deles baixa:
///   - RTX 50: o assinado pela NVIDIA, na pasta dlss ao lado do vodka.exe (o NGX só aceita o assinado ali);
///   - RTX 20/30/40: o openNR (sem assinatura, conferido pelo SHA-256), na pasta dlss-nr-compat. Nunca na pasta dlss:
///     uma cópia sem assinatura onde o NGX procura faz o VODKA recusar o DLSS 5 nas duas placas.
/// Os dois saem do mesmo pacote (launcher/src-tauri/src/runtimes.rs do VODKA: o dlss-unlocked NR-v0.10.11, ~745 MB),
/// com os mesmos SHA-256 que o VODKA confere. O launcher baixa uma vez, tira só o da placa e guarda em
/// %APPDATA%\LauncherDoRafa\dlss-nr\&lt;versão&gt;; o pacote vai embora. No JOGAR, copia para a pasta do port (as
/// atualizações do port apagam a pasta dele).
/// </summary>
public static class DlssNr
{
    public const string Release = "NR-v0.10.11";
    public const string ArchiveUrl = "https://github.com/ShyVortex/dlss-unlocked/releases/download/NR-v0.10.11/dlss-unlocked-standalone-NR-v0.10.11.zip";
    public const string ArchiveSha256 = "ccdaeed76f8a1cf4247909b11635b79aa23a727012a7baf867c8b4796f7488e4";
    public const long ArchiveSize = 745_405_590;
    public const string DllName = "nvngx_dlssnr.dll";

    /// <param name="Kind">A pasta dele no cache do launcher.</param>
    /// <param name="InArchive">O caminho dentro do pacote.</param>
    /// <param name="Folder">A pasta ao lado do vodka.exe onde o VODKA procura.</param>
    public sealed record Model(string Kind, string InArchive, string Sha256, string Folder);

    /// <summary>RTX 50: o assinado pela NVIDIA.</summary>
    public static readonly Model Signed = new("assinado", "OptiScaler/streamline/nvngx_dlssnr.dll", "2bc19bc09a7b89dd44f73e2ac0108fcc586e2154bdd0830f242f4f040e28789f", "dlss");

    /// <summary>RTX 20/30/40: o openNR (precisa do driver 610.88 ou mais novo: o próprio VODKA avisa).</summary>
    public static readonly Model Compat = new("opennr", "nvngx_dlssnr.dll", "cdfa6c1ec784867182164c7836f324f087b5c9f374d0c9fe46f54999feabf3ed", "dlss-nr-compat");

    /// <summary>O modelo da placa (a série da RTX: 20, 30, 40, 50...), ou null numa placa sem DLSS 5.</summary>
    public static Model? For(int rtxSeries) => rtxSeries switch { >= 50 => Signed, >= 20 => Compat, _ => null };

    public static string CacheDir => Path.Combine(Settings.Dir, "dlss-nr", Release);

    public static string CachedPath(Model m, string? cacheDir = null) => Path.Combine(cacheDir ?? CacheDir, m.Kind, DllName);

    /// <summary>O modelo já está no cache (conferido pelo SHA-256 quando foi guardado: a marca ao lado diz o tamanho).</summary>
    public static bool Cached(Model m, string? cacheDir = null)
    {
        var path = CachedPath(m, cacheDir);
        try
        {
            var fi = new FileInfo(path);
            return fi.Exists && File.Exists(path + ".ok") && File.ReadAllText(path + ".ok").Trim() == $"{m.Sha256} {fi.Length}";
        }
        catch { return false; }
    }

    /// <summary>
    /// Baixa o pacote (com o progresso), confere o tamanho e o SHA-256, tira o modelo da placa, confere o SHA-256 dele e
    /// guarda no cache. O pacote é apagado no fim (dá certo ou não).
    /// </summary>
    public static async Task DownloadAsync(Model m, IProgress<(long done, long total)>? progress, CancellationToken ct, string? cacheDir = null, string? url = null, string? archiveSha = null, long? archiveSize = null)
    {
        var dest = CachedPath(m, cacheDir);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var zip = Path.Combine(Path.GetDirectoryName(dest)!, "pacote.zip.download");
        var tmp = dest + ".download";
        var size = archiveSize ?? ArchiveSize;
        try
        {
            using (var resp = await GitHub.Http.GetAsync(url ?? ArchiveUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                if (resp.Content.Headers.ContentLength is { } len && len != size)
                    throw new InvalidDataException($"O pacote do DLSS 5 tem {len} bytes, e não {size}.");
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(zip);
                var buf = new byte[1 << 20];
                long done = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    done += n;
                    if (done > size) throw new InvalidDataException($"O pacote do DLSS 5 passou de {size} bytes.");
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    progress?.Report((done, size));
                }
            }
            if (new FileInfo(zip).Length != size) throw new InvalidDataException($"O pacote do DLSS 5 veio com {new FileInfo(zip).Length} bytes, e não {size}.");
            if (!Sha256Of(zip).Equals(archiveSha ?? ArchiveSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("O pacote do DLSS 5 não confere (SHA-256).");
            await Task.Run(() =>
            {
                using var archive = ZipFile.OpenRead(zip);
                var entry = archive.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/') == m.InArchive)
                    ?? throw new InvalidDataException($"O pacote do DLSS 5 não tem o {m.InArchive}.");
                entry.ExtractToFile(tmp, overwrite: true);
            }, ct);
            if (!Sha256Of(tmp).Equals(m.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"O {DllName} do pacote não confere (SHA-256).");
            File.Move(tmp, dest, overwrite: true);
            File.WriteAllText(dest + ".ok", $"{m.Sha256} {new FileInfo(dest).Length}");
        }
        finally
        {
            foreach (var f in new[] { zip, tmp })
                try { if (File.Exists(f)) File.Delete(f); } catch { /* fica para a próxima */ }
        }
    }

    /// <summary>
    /// Põe o modelo do cache na pasta do port (bin = a pasta do vodka.exe). Já está igual (mesmo tamanho e mesma data):
    /// não copia de novo. Devolve se copiou.
    /// </summary>
    public static bool Install(string bin, Model m, string? cacheDir = null)
    {
        var src = new FileInfo(CachedPath(m, cacheDir));
        var dir = Path.Combine(bin, m.Folder);
        var dest = new FileInfo(Path.Combine(dir, DllName));
        if (dest.Exists && dest.Length == src.Length && dest.LastWriteTimeUtc == src.LastWriteTimeUtc) return false;
        Directory.CreateDirectory(dir);
        var tmp = dest.FullName + ".ldr-new";
        File.Copy(src.FullName, tmp, overwrite: true);
        File.SetLastWriteTimeUtc(tmp, src.LastWriteTimeUtc);
        File.Move(tmp, dest.FullName, overwrite: true);
        return true;
    }

    public static string Sha256Of(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    /// <summary>
    /// O settings.ini do VODKA com o DLSS 5 como a pessoa escolheu (LP_NR: "on" ou "off"; LP_NRSCALE: 100%, 75%, 50% ou
    /// 25%). Vazio = não mexe (vale o F10). A linha que já existe é trocada onde está; a que falta entra no fim da seção
    /// [picture] (ou numa [picture] nova), como o VODKA grava. Devolve o texto novo (igual, se nada mudou).
    /// </summary>
    public static string VodkaIni(string current, IReadOnlyDictionary<string, string> o)
    {
        var wanted = new List<(string Key, string Value)>();
        if (o.GetValueOrDefault("LP_NR", "") is "on" or "off") wanted.Add(("neural_rendering", o["LP_NR"]));
        if (o.GetValueOrDefault("LP_NRSCALE", "") is "100%" or "75%" or "50%" or "25%") wanted.Add(("neural_rendering_scale", o["LP_NRSCALE"]));
        // da v0.9.0 (uma versão mais velha ignora as linhas)
        if (o.GetValueOrDefault("LP_NRSTYLE", "") is "natural" or "standard" or "cinematic") wanted.Add(("neural_rendering_style", o["LP_NRSTYLE"]));
        if (o.GetValueOrDefault("LP_NRSTRENGTH", "") is "100%" or "80%" or "60%" or "40%" or "20%") wanted.Add(("neural_rendering_strength", o["LP_NRSTRENGTH"]));
        if (o.GetValueOrDefault("LP_NRPASSES", "") is "1x" or "2x" or "3x") wanted.Add(("neural_rendering_passes", o["LP_NRPASSES"]));
        if (wanted.Count == 0) return current;
        var bom = current.StartsWith('\uFEFF') ? "\uFEFF" : "";
        var nl = current.Contains("\r\n") || current.Length == 0 ? "\r\n" : "\n";
        var lines = current.TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        static string? KeyOf(string line)
        {
            var t = line.Trim();
            if (t.Length == 0 || t[0] is ';' or '#' or '[') return null;
            var eq = t.IndexOf('=');
            return eq > 0 ? t[..eq].Trim() : null;
        }
        var changed = false;
        foreach (var (key, value) in wanted)
        {
            var line = $"{key} = {value}";
            var at = lines.FindLastIndex(l => string.Equals(KeyOf(l), key, StringComparison.OrdinalIgnoreCase));
            if (at >= 0)
            {
                var old = lines[at].Trim();
                var oldValue = old[(old.IndexOf('=') + 1)..].Split(';', '#')[0].Trim();
                if (!oldValue.Equals(value, StringComparison.OrdinalIgnoreCase)) { lines[at] = line; changed = true; }
                continue;
            }
            var head = lines.FindIndex(l => l.Trim().Equals("[picture]", StringComparison.OrdinalIgnoreCase));
            if (head < 0)
            {
                if (lines.Count > 0) lines.Add("");
                lines.Add("[picture]");
                lines.Add(line);
            }
            else
            {
                var end = head + 1;
                while (end < lines.Count && !lines[end].TrimStart().StartsWith('[')) end++;
                var last = end - 1;
                while (last > head && KeyOf(lines[last]) is null) last--;
                lines.Insert(last + 1, line);
            }
            changed = true;
        }
        return changed ? bom + string.Join(nl, lines) + nl : current;
    }
}
