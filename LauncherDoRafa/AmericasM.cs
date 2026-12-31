using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>Um servidor da lista pública do AmericasM. Muitos não mostram o endereço: entra-se pelo Id.</summary>
public sealed record AmericasMServer(string Id, string Name, string Description, string[] Tags, int Players, int MaxPlayers, string Version, bool Whitelist)
{
    public bool Full => MaxPlayers > 0 && Players >= MaxPlayers;
}

/// <summary>
/// A aba AMERICASM do Multiplayer: os servidores do AmericasM (https://americasm.tech, AGPL-3.0), um multiplayer com
/// programa próprio. O launcher não baixa nem leva nada dele: mostra a lista pública e entrega o servidor escolhido ao
/// programa que o instalador do AmericasM registrou para os links americasm://. O jogo e o port são os escolhidos lá.
/// </summary>
public static partial class AmericasM
{
    public const string Page = "https://americasm.tech", DownloadPage = Page + "/download", ListUrl = Page + "/v1/directory";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"LauncherDoRafa/{AppInfo.Version.ToString(3)}");
        return http;
    }

    /// <summary>A lista agora. null = sem internet ou a lista fora do ar.</summary>
    public static async Task<List<AmericasMServer>?> ListAsync(CancellationToken ct)
    {
        try { return Parse(await Http.GetStringAsync(ListUrl, ct)); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    /// <summary>
    /// Lê a resposta da lista. Tudo que um servidor manda é só texto. Fica de fora quem não tem nome ou um id válido (não
    /// tem como entrar). Mais jogadores primeiro.
    /// </summary>
    public static List<AmericasMServer> Parse(string json)
    {
        var list = new List<AmericasMServer>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var s in doc.RootElement.EnumerateArray())
        {
            if (s.ValueKind != JsonValueKind.Object) continue;
            string Str(string k, int max) => s.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? Clean(v.GetString()!, max) : "";
            int Int(string k) => s.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? Math.Max(0, i) : 0;
            var (id, name) = (Str("server_id", 64), Str("name", 80));
            if (!ValidId(id) || name.Length == 0) continue;
            var tags = s.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array
                ? t.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => Clean(x.GetString()!, 24)).Where(x => x.Length > 0).Take(5).ToArray()
                : [];
            list.Add(new AmericasMServer(id, name, Str("description", 300), tags, Int("players"), Int("max_players"), Str("server_version", 24),
                                         s.TryGetProperty("whitelisted", out var w) && w.ValueKind == JsonValueKind.True));
        }
        return list.OrderByDescending(s => s.Players).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string Clean(string text, int max)
    {
        var line = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return line.Length > max ? line[..max] : line;
    }

    [GeneratedRegex(@"^cta:[0-9a-f]{32}\z")]
    private static partial Regex Id();

    public static bool ValidId(string id) => Id().IsMatch(id);

    /// <summary>O link que abre o AmericasM no servidor.</summary>
    public static string JoinLink(string id) =>
        ValidId(id) ? "americasm://connect/" + id : throw new ArgumentException("servidor sem id válido", nameof(id));

    /// <summary>O programa num comando registrado, como "C:\AmericasM\AmericasM.exe" --connect-uri "%1".</summary>
    public static string? ProgramOf(string? command) => command?.Split('"') is ["", { Length: > 0 } exe, _, ..] ? exe : null;

    /// <summary>O programa dos links americasm:// está neste PC? (só no Windows)</summary>
    public static bool Installed()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\americasm\shell\open\command");
            return ProgramOf(key?.GetValue(null) as string) is { } exe && File.Exists(exe);
        }
        catch { return false; }
    }

    public static void Join(string id) => Process.Start(new ProcessStartInfo(JoinLink(id)) { UseShellExecute = true })?.Dispose();
}
