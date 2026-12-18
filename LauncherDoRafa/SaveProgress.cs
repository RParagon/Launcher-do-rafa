using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// Um save do jogo: a missão e a porcentagem que o próprio jogo grava, e quando foi salvo.
///
/// Cada save é uma pasta "&lt;nome&gt;~&lt;hash&gt;" com versões v1, v2... (vale a maior). O "manifest" da versão são textos com o
/// tamanho na frente (u32, UTF-8): o nome do save, o nome mostrado e o nome de cada arquivo de dados; o arquivo i fica ao
/// lado, com o nome "i". Os do jogo se chamam SARC0000 a SARC0015 e têm dois arquivos:
///   "Save Game Data"    começa com "ASAV"; o título em UTF-16 está em 0x28 e a porcentagem (float) em 0x158
///   "Save Game Header"  começa com 6 (u32); a hora em que salvou (Unix) está no byte 16
/// O formato foi descrito no Ignition (github.com/zro-zro-zro-zro/Ignition, MIT; missão e porcentagem por ZeroNuxi) e
/// conferido nos saves prontos do launcher. A porcentagem é a do ASAV: no mesmo save, o número do Header é outro (55 onde o
/// ASAV traz 70,29).
/// Só leitura: nada aqui mexe no save.
/// </summary>
/// <param name="Damaged">O cabeçalho não confere com a soma que o próprio jogo grava nele: o jogo não carrega esse save.</param>
/// <param name="Ps5">Um save de PS5 (a versão 1 do cabeçalho): os ports só leem os de Xbox (versão 2).</param>
public sealed record SaveProgress(string Slot, string Mission, int Percent, DateTime When, bool Damaged = false, bool Ps5 = false)
{
    private const int HeadBytes = 0x15C;
    /// <summary>
    /// O cabeçalho inteiro do "Save Game Data" (0x170 bytes): a versão em 0x04 (1 = PS5, 2 = Xbox e ports), o tamanho do
    /// cabeçalho em 0x14 e, em 0x160, a soma do próprio cabeçalho: Jenkins one-at-a-time com os bytes com sinal e a semente
    /// 0x4BF672ED, calculada com os 4 bytes da soma zerados. Descrito no gta6-save-to-anything (Noamb15, MIT, src/asav.rs)
    /// e conferido nos 83 arquivos dos saves prontos do launcher, todos batendo. Não precisa de chave nenhuma.
    /// </summary>
    public const int HeaderBytes = 0x170;
    private const int ChecksumAt = 0x160;

    /// <summary>A soma que deveria estar em 0x160 para este cabeçalho (os 0x170 primeiros bytes do arquivo).</summary>
    public static uint HeaderChecksum(ReadOnlySpan<byte> header)
    {
        var x = 0x4BF672EDu;
        for (var i = 0; i < HeaderBytes; i++)
        {
            var c = i is >= ChecksumAt and < ChecksumAt + 4 ? (byte)0 : header[i];
            x += unchecked((uint)(sbyte)c);
            x += x << 10;
            x ^= x >> 6;
        }
        x += x << 3;
        x ^= x >> 11;
        return x + (x << 15);
    }

    /// <summary>
    /// O cabeçalho está inteiro? null = não dá para dizer (arquivo curto demais ou um cabeçalho de outro tamanho: aí não se
    /// acusa nada).
    /// </summary>
    public static bool? HeaderIntact(ReadOnlySpan<byte> b) =>
        b.Length < HeaderBytes || !b[..4].SequenceEqual("ASAV"u8) || BitConverter.ToInt32(b[0x14..]) != HeaderBytes ? null
        : BitConverter.ToUInt32(b[ChecksumAt..]) == HeaderChecksum(b);
    private static readonly Regex VersionDir = new(@"^v(\d{1,9})$", RegexOptions.IgnoreCase);
    private static readonly Regex GameSlot = new(@"^SARC\d{1,6}$", RegexOptions.IgnoreCase);

    /// <summary>"Carros da companhia  ·  70%".</summary>
    public string Text => $"{Mission}  ·  {Percent}%";

    /// <summary>A maior porcentagem da história entre os saves da pasta; null = nenhum save do jogo lido.</summary>
    public static int? MaxPercent(string? dir) => InFolder(dir) is { Count: > 0 } l ? l.Max(p => p.Percent) : null;

    /// <summary>
    /// Entre os saves dos outros ports, qual está bem mais avançado na história que o deste (pelo menos
    /// <paramref name="margin"/> pontos; sem save aqui, qualquer um com história): o índice dele, ou null.
    /// </summary>
    public static int? MoreAdvanced(int? mine, IReadOnlyList<int?> others, int margin = 5)
    {
        int? best = null;
        for (var i = 0; i < others.Count; i++)
            if (others[i] is { } p && p > 0 && p >= (mine ?? 0) + (mine is null ? 0 : margin) && (best is null || p > others[best.Value]))
                best = i;
        return best;
    }

    /// <summary>
    /// O jogo gravou algum save nesta pasta desde <paramref name="since"/>? Olha a data de todo arquivo debaixo de "saves"
    /// (vale para o save automático e para os ports que guardam arquivos soltos). null = sem pasta de saves, não dá para dizer.
    /// </summary>
    public static bool? SavedSince(string? dir, DateTime since)
    {
        if (string.IsNullOrWhiteSpace(dir)) return null;
        var saves = Path.Combine(dir, "saves");
        try
        {
            if (!Directory.Exists(saves)) return null;
            return Directory.EnumerateFiles(saves, "*", SearchOption.AllDirectories).Take(20000).Any(f => File.GetLastWriteTime(f) >= since);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Os saves da pasta do port (a que tem "saves" dentro), do mais novo para o mais velho.</summary>
    public static List<SaveProgress> InFolder(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return [];
        var saves = Path.Combine(dir, "saves");
        if (!Directory.Exists(saves)) return [];
        try
        {
            var files = Directory.EnumerateFiles(saves, "*", SearchOption.AllDirectories).Take(5000)
                .ToDictionary(f => Path.GetRelativePath(saves, f).Replace('\\', '/'), f => f, StringComparer.OrdinalIgnoreCase);
            return Read(files.Keys, (name, max) =>
            {
                if (!files.TryGetValue(name, out var path)) return null;
                // o jogo pode estar com o arquivo aberto
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return Head(f, max);
            }, name => File.GetLastWriteTime(files[name]));
        }
        catch { return []; }
    }

    private static readonly ConcurrentDictionary<string, List<SaveProgress>> ZipCache = new();

    /// <summary>Os saves de dentro de um backup. Guarda o que leu: o mesmo zip não é aberto de novo a cada clique na tela.</summary>
    public static List<SaveProgress> InZip(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return ZipCache.GetOrAdd($"{path}|{info.Length}|{info.LastWriteTimeUtc.Ticks}", _ =>
            {
                using var zip = ZipFile.OpenRead(path);
                return InArchive(zip);
            });
        }
        catch { return []; }
    }

    public static List<SaveProgress> InArchive(ZipArchive zip)
    {
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in zip.Entries) if (e.Name.Length > 0) entries[e.FullName.Replace('\\', '/')] = e;
        return Read(entries.Keys, (name, max) =>
        {
            if (!entries.TryGetValue(name, out var e)) return null;
            using var s = e.Open();
            return Head(s, max);
        }, name => entries[name].LastWriteTime.LocalDateTime);
    }

    private static List<SaveProgress> Read(IEnumerable<string> names, Func<string, int, byte[]?> head, Func<string, DateTime> written)
    {
        // a versão mais nova de cada save
        var newest = new Dictionary<string, (int Version, string Manifest)>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in names)
        {
            var parts = n.Split('/');
            if (parts.Length < 3 || !parts[^1].Equals("manifest", StringComparison.OrdinalIgnoreCase)) continue;
            if (VersionDir.Match(parts[^2]) is not { Success: true } v) continue;
            var save = string.Join('/', parts[..^2]);
            var number = int.Parse(v.Groups[1].Value);
            if (!newest.TryGetValue(save, out var have) || number > have.Version) newest[save] = (number, n);
        }
        var list = new List<SaveProgress>();
        foreach (var (_, manifest) in newest.Values)
        {
            try
            {
                if (head(manifest, 64 * 1024) is not { } bytes || Strings(bytes) is not { Count: > 2 } m || !GameSlot.IsMatch(m[0])) continue;
                var dir = manifest[..(manifest.LastIndexOf('/') + 1)];
                string? mission = null;
                var damaged = false;
                var ps5 = false;
                var percent = -1;
                DateTime? when = null;
                for (var i = 0; i < Math.Min(m.Count - 2, 8); i++)
                {
                    if (head(dir + i, HeaderBytes) is not { } b) continue;
                    if (b.Length >= HeadBytes && b.AsSpan(0, 4).SequenceEqual("ASAV"u8))
                    {
                        mission = Title(b, 0x28, 0x158);
                        var p = BitConverter.ToSingle(b, 0x158);
                        percent = p is >= 0f and <= 100f ? (int)p : -1; // para baixo, como o jogo mostra: 99,9 ainda não é 100
                        damaged = HeaderIntact(b) == false;
                        ps5 = BitConverter.ToInt32(b, 4) == 1;
                    }
                    else if (b.Length >= 24 && BitConverter.ToInt32(b, 0) == 6 && BitConverter.ToInt64(b, 16) is > 1_750_000_000 and < 4_102_444_800 and var unix)
                        when = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
                }
                if (string.IsNullOrWhiteSpace(mission) || percent < 0) continue;
                list.Add(new SaveProgress(m[0], mission, percent, when ?? written(manifest), damaged, ps5));
            }
            catch { /* um save que não dá para ler: fica de fora da lista */ }
        }
        return list.OrderByDescending(s => s.When).ToList();
    }

    private static byte[] Head(Stream s, int max)
    {
        var buffer = new byte[max];
        var got = s.ReadAtLeast(buffer, max, throwOnEndOfStream: false);
        return got == max ? buffer : buffer[..got];
    }

    private static List<string>? Strings(byte[] b)
    {
        var list = new List<string>();
        var at = 0;
        while (at + 4 <= b.Length)
        {
            var n = BitConverter.ToInt32(b, at);
            at += 4;
            if (n < 0 || n > b.Length - at) return null;
            list.Add(Encoding.UTF8.GetString(b, at, n));
            at += n;
        }
        return at == b.Length ? list : null;
    }

    /// <summary>Texto UTF-16 até o zero (o título vem no idioma do jogo, com acento), sem caracteres de controle.</summary>
    private static string Title(byte[] b, int from, int to)
    {
        var sb = new StringBuilder();
        for (var i = from; i + 1 < to; i += 2)
        {
            var ch = (char)(b[i] | (b[i + 1] << 8));
            if (ch == '\0') break;
            if (!char.IsControl(ch)) sb.Append(ch);
        }
        return sb.ToString().Trim();
    }
}
