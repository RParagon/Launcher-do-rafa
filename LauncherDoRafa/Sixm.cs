using System.Text;
using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>Um servidor da lista pública do sixm (o GET /api/servers deles).</summary>
/// <param name="Join">O endereço para entrar (host:porta), já como a lista entrega.</param>
/// <param name="Fingerprint">O certificado do servidor (64 hex): o jogo confere a cada conexão.</param>
public sealed record SixmServer(string Name, string Description, string[] Tags, string[] Players, int MaxPlayers, string Join,
                                string Fingerprint, int Version)
{
    public bool Official => Tags.Any(t => t.Equals("official", StringComparison.OrdinalIgnoreCase));
    public bool Story => Tags.Any(t => t.Equals("story", StringComparison.OrdinalIgnoreCase));
    public bool Rp => Tags.Any(t => t.ToLowerInvariant() is "rp" or "roleplay" or "role-play" or "role_play");
    public bool Full => MaxPlayers > 0 && Players.Length >= MaxPlayers;
}

/// <summary>
/// SERVIDORES (a página do launcher): o multiplayer do sixm, de traidy2222 (https://github.com/traidy2222/sixm,
/// GPL-3.0-or-later). O mod é dele, do jeito que ele publica: o launcher só baixa a release dele pela página MODS
/// (ExtraMods, id "sixm", só nos ports do larp), mostra a lista pública de servidores dele e pede ao jogo aberto para
/// entrar num servidor. Nada do sixm vai para as releases deste repositório.
///
/// Como o "entrar" chega ao jogo (o mesmo jeito do botão Join do site deles, apps/sixm-server/src/links.rs): uma linha
/// "&lt;id&gt; mod sixm join &lt;host:porta&gt; &lt;fingerprint&gt;" no fim do arquivo de controle (LARP_CONTROL). O sixm_host.dll
/// (crates/solo-hle control::follow) lê as linhas que chegam depois que o jogo abriu; o launcher passa LARP_CONTROL no
/// JOGAR de um port com o sixm ligado (LarpPort.PlayInfo). O jogo precisa estar aberto, no modo livre.
///
/// Chega junto com o assistente de IA (IaLaunch): até lá, a página é o "em breve".
/// </summary>
public static class Sixm
{
    public const string ModId = "sixm";
    public const string Owner = "traidy2222", Repo = "sixm", Author = "traidy2222";
    /// <summary>
    /// A casa do mod desde 22/12/2026: o GitHub bloqueou o repositório do autor (HTTP 451, pedido da Take-Two), e ele
    /// passou a publicar no site próprio, com o nome FasterMP. As mesmas duas DLLs, o mesmo protocolo e o mesmo comando
    /// de entrar; o endereço antigo da lista dele já mostra esse site.
    /// </summary>
    public const string Page = "https://fastermp.app";
    public const string Downloads = Page + "/downloads/";
    public const string License = "GPL-3.0-or-later";
    /// <summary>A lista pública (Vercel do autor). A mesma que o jogo usa por padrão (apps/sixm-list).</summary>
    public const string ListUrl = "https://sixm-servers.vercel.app/api/servers";
    /// <summary>A mesma lista no site novo, para quando o endereço antigo sair do ar.</summary>
    public const string ListUrlNew = Page + "/api/servers";
    /// <summary>O protocolo do mod que o launcher instala: o jogo e o servidor precisam do mesmo (o "p11" das releases).</summary>
    public const int Protocol = 11;

    /// <summary>
    /// O sixm roda neste port? Os da página MODS com a receita do larp (os do VIctory, o Donnie e o sixmoon ficam de fora: a
    /// ponte acha o jogo do jeito do larp, e ninguém conferiu neles).
    /// </summary>
    public static bool Runs(string port) => ExtraMods.Supported(port) && ExtraMods.All.Any(m => m.Id == ModId && m.On(port));

    /// <summary>O arquivo de controle que o launcher passa como LARP_CONTROL (um para todos os ports).</summary>
    public static string ControlFile => Path.Combine(Settings.Dir, "sixm-control.txt");

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"LauncherDoRafa/{AppInfo.Version.ToString(3)}");
        return http;
    }

    /// <summary>A lista agora. null = sem internet ou a lista fora do ar.</summary>
    public static async Task<List<SixmServer>?> ListAsync(CancellationToken ct)
    {
        try
        {
            string json;
            try { json = await Http.GetStringAsync(ListUrlNew, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { json = await Http.GetStringAsync(ListUrl, ct); }
            return Parse(json);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    /// <summary>
    /// A versão publicada no site do autor: o zip do jogador com o SHA-256 do SHA256SUMS.txt de lá. null = sem internet, o
    /// site fora do ar ou a lista sem o zip.
    /// </summary>
    public static async Task<(string Tag, ReleaseAsset Asset)?> LatestAsync(CancellationToken ct)
    {
        try
        {
            var sums = await Http.GetStringAsync(Downloads + "SHA256SUMS.txt", ct);
            var build = "";
            try { build = await Http.GetStringAsync(Downloads + "update.json", ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { /* só o número da versão */ }
            return ParseSums(sums, build);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    /// <summary>
    /// O sixm-mod-p&lt;protocolo&gt;.zip do SHA256SUMS.txt. O site não dá um nome de versão a cada zip: a versão é o número
    /// do update.json com o começo do SHA-256, então um zip novo é sempre uma versão nova ("p11.199-a69724fa").
    /// </summary>
    public static (string Tag, ReleaseAsset Asset)? ParseSums(string sums, string updateJson)
    {
        foreach (var line in sums.Split('\n'))
        {
            var m = System.Text.RegularExpressions.Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64})\s+\*?(sixm-mod-(p\d+)\.zip)$");
            if (!m.Success) continue;
            var sha = m.Groups[1].Value.ToLowerInvariant();
            var build = "";
            try
            {
                using var doc = JsonDocument.Parse(updateJson);
                if (doc.RootElement.TryGetProperty("build", out var b) && b.TryGetInt32(out var n)) build = "." + n;
            }
            catch { /* sem o número: só o protocolo e o SHA-256 */ }
            return ($"{m.Groups[3].Value}{build}-{sha[..8]}", new ReleaseAsset(m.Groups[2].Value, Downloads + m.Groups[2].Value, 0, sha));
        }
        return null;
    }

    /// <summary>
    /// Lê a resposta da lista. Tudo que um servidor manda é só texto (nome, descrição, tags, jogadores): sem marcação. Fica
    /// de fora quem não tem endereço ou certificado válidos (não tem como entrar). Mais jogadores primeiro, como no site.
    /// </summary>
    public static List<SixmServer> Parse(string json)
    {
        var list = new List<SixmServer>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("servers", out var servers) || servers.ValueKind != JsonValueKind.Array) return list;
        foreach (var s in servers.EnumerateArray())
        {
            if (s.ValueKind != JsonValueKind.Object) continue;
            string Str(string k, int max) => s.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? Clean(v.GetString()!, max) : "";
            int Int(string k) => s.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
            string[] Strs(string k, int count, int max) => s.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => Clean(x.GetString()!, max)).Where(x => x.Length > 0).Take(count).ToArray()
                : [];
            var join = Str("join", 300);
            if (join.Length == 0 && Str("address", 260) is { Length: > 0 } host && Int("port") is > 0 and < 65536 and var port) join = $"{host}:{port}";
            var fp = Str("fingerprint", 64).ToLowerInvariant();
            if (!ValidAddress(join) || !ValidFingerprint(fp)) continue;
            var name = Str("name", 48);
            list.Add(new SixmServer(name.Length > 0 ? name : join, Str("description", 300), Strs("tags", 8, 24), Strs("players", 256, 48),
                                    Int("max_players"), join, fp, Int("version")));
        }
        return list.OrderByDescending(s => s.Players.Length).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Uma linha só, sem caracteres de controle, e no máximo max letras.</summary>
    private static string Clean(string text, int max)
    {
        var sb = new StringBuilder(Math.Min(text.Length, max));
        foreach (var c in text)
        {
            if (sb.Length >= max) break;
            sb.Append(char.IsControl(c) ? ' ' : c);
        }
        return sb.ToString().Trim();
    }

    /// <summary>host:porta como o sixm aceita (links.rs parse): letras, números, ".-:[]" e uma porta de 1 a 65535.</summary>
    public static bool ValidAddress(string addr) =>
        addr.Length is > 0 and <= 260 && addr.All(c => char.IsAsciiLetterOrDigit(c) || ".-:[]".Contains(c))
        && addr.LastIndexOf(':') is > 0 and var i && ushort.TryParse(addr[(i + 1)..], out var port) && port > 0;

    public static bool ValidFingerprint(string fp) => fp.Length == 64 && fp.All(char.IsAsciiHexDigit);

    /// <summary>A linha que pede ao jogo para entrar (o mesmo formato do links.rs deles).</summary>
    public static string JoinLine(SixmServer server, long id) =>
        !ValidAddress(server.Join) || !ValidFingerprint(server.Fingerprint)
            ? throw new ArgumentException("servidor sem endereço ou certificado válidos")
            : $"ldr{id} mod sixm join {server.Join} {server.Fingerprint.ToLowerInvariant()}";

    /// <summary>Pede ao jogo aberto (com o sixm) para entrar no servidor.</summary>
    public static void RequestJoin(SixmServer server, string? controlFile = null)
    {
        var path = controlFile ?? ControlFile;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, JoinLine(server, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) + "\n");
    }

    /// <summary>
    /// O arquivo em que o sixm guarda o servidor em que acabou de entrar ("host:porta [certificado]", net.rs keep_joined),
    /// escrito a cada entrada aceita no modo livre, seja pelo ENTRAR do launcher, pelo F8 no jogo ou pela volta sozinha ao
    /// último servidor. Fica na pasta de dados do mod: %LOCALAPPDATA%\larp\mods-data\sixm (a ponte sixm_host) e, por
    /// garantia, na pasta do port (portHome\mods-data\sixm).
    /// </summary>
    public static IEnumerable<string> LastServerFiles(string? portHome)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var a = Path.Combine(local, "larp", "mods-data", ModId, "last-server.txt");
        yield return a;
        if (portHome is { Length: > 0 })
        {
            var b = Path.Combine(portHome, "mods-data", ModId, "last-server.txt");
            if (!string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase)) yield return b;
        }
    }

    /// <summary>
    /// O modo em que o jogo abre com o sixm (o start-mode.txt dele, story.rs chosen_file: "story" ou "free"). Sem o
    /// arquivo, o sixm abre no ONLINE, com o save que ele traz (a história em 100%), e a pessoa achava que tinha perdido
    /// a história (report #168, 14/12/2026). O save dela nunca é tocado (free_save.rs: o online grava no SIXM0015).
    /// Sem escolha feita, o launcher deixa "story": o JOGAR abre a história, e o ENTRAR troca de modo só até o jogo
    /// fechar (o próprio sixm faz isso). A escolha da pessoa nas configurações do sixm fica como está.
    /// Devolve quantos arquivos escreveu.
    /// </summary>
    public static int StartInStoryUnlessChosen(string? portHome, string? localAppData = null)
    {
        var local = localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dirs = new List<string> { Path.Combine(local, "larp", "mods-data", ModId) };
        if (portHome is { Length: > 0 } && Path.Combine(portHome, "mods-data", ModId) is var b && Directory.Exists(b)
            && !string.Equals(Path.GetFullPath(dirs[0]), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase))
            dirs.Add(b);
        var wrote = 0;
        foreach (var dir in dirs)
        {
            try
            {
                var file = Path.Combine(dir, StartModeFile);
                if (File.Exists(file) && File.ReadAllText(file).Trim() is "story" or "free") continue;
                Directory.CreateDirectory(dir);
                File.WriteAllText(file, "story");
                wrote++;
            }
            catch { /* sem a pasta: o sixm abre como ele quiser */ }
        }
        return wrote;
    }

    public const string StartModeFile = "start-mode.txt";

    /// <summary>
    /// O certificado do servidor numa linha do last-server.txt: o que veio junto (entrou pela lista) ou, só com o endereço,
    /// o do servidor da lista com esse endereço. null = não deu para saber.
    /// </summary>
    public static string? ParseLastServer(string text, IEnumerable<SixmServer>? list)
    {
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        if (parts.Length > 1 && ValidFingerprint(parts[1])) return parts[1].ToLowerInvariant();
        var addr = parts[0];
        var hit = list?.FirstOrDefault(s => string.Equals(s.Join, addr, StringComparison.OrdinalIgnoreCase) && ValidFingerprint(s.Fingerprint));
        return hit?.Fingerprint.ToLowerInvariant();
    }

    /// <summary>
    /// O servidor em que o sixm entrou desde que o jogo abriu (o last-server.txt escrito depois de since), ou null. Quem
    /// sai do servidor sem fechar o jogo continua contado nele até fechar: o sixm não apaga o arquivo ao sair.
    /// </summary>
    public static string? JoinedSince(DateTime since, string? portHome, IEnumerable<SixmServer>? list)
    {
        string? best = null;
        var bestAt = DateTime.MinValue;
        foreach (var f in LastServerFiles(portHome))
        {
            try
            {
                var info = new FileInfo(f);
                if (!info.Exists || info.Length > 4096 || info.LastWriteTime < since || info.LastWriteTime <= bestAt) continue;
                if (ParseLastServer(File.ReadAllText(f), list) is { } fp) { best = fp; bestAt = info.LastWriteTime; }
            }
            catch { /* sem o arquivo, fica o do ENTRAR */ }
        }
        return best;
    }

    /// <summary>
    /// Ao abrir o jogo: o arquivo recomeça vazio, para não crescer para sempre (o sixm só lê o que chega depois de abrir,
    /// então nada de antes entraria de qualquer jeito).
    /// </summary>
    public static void ResetControl(string? controlFile = null)
    {
        var path = controlFile ?? ControlFile;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
        catch { /* sem o arquivo, o "entrar" do launcher não chega; o F8 do jogo continua */ }
    }

    /// <summary>Os filtros da página: todos, os de RP, os do modo livre e os da história.</summary>
    public static IEnumerable<SixmServer> Filter(IEnumerable<SixmServer> all, string filter, string search)
    {
        var q = search.Trim();
        return all.Where(s => filter switch
            {
                "rp" => s.Rp,
                "livre" => !s.Story,
                "historia" => s.Story,
                _ => true,
            })
            .Where(s => q.Length == 0 || s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || s.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Servidores que falam outro protocolo não aceitam o nosso mod (o jogo recusa): ficam marcados.</summary>
    public static bool SameProtocol(SixmServer s) => s.Version == 0 || s.Version == Protocol;
}
