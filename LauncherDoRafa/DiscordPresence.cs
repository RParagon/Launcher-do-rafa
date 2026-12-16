using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>
/// "Jogando ..." no perfil do Discord da pessoa (Rich Presence), só com a opção ligada em PASTAS e com o id do
/// aplicativo do Discord no Config. Fala com o Discord aberto no próprio PC, pelo pipe \\.\pipe\discord-ipc-N:
/// cada mensagem é o código (4 bytes), o tamanho (4 bytes) e o JSON. A presença em si não passa pela internet a partir do launcher.
/// Sem o Discord aberto, não faz nada. A presença some quando o pipe fecha (jogo fechado ou launcher fechado).
/// A imagem grande é a do port (asset com o nome da chave do port, ex.: "sherex") quando o aplicativo do Discord tem
/// essa imagem; senão, o "logo". Para saber quais existem, <see cref="LoadAssetsAsync"/> lê a lista pública de imagens do
/// aplicativo no próprio Discord (sem nada da pessoa), uma vez por sessão: imagem pedida e inexistente vira "?".
/// </summary>
public sealed class DiscordPresence : IDisposable
{
    private NamedPipeClientStream? _pipe;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool Shown => _pipe is { IsConnected: true };

    public static byte[] Frame(int op, string json)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var frame = new byte[8 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, op);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), body.Length);
        body.CopyTo(frame, 8);
        return frame;
    }

    public static string Handshake(string appId) => JsonSerializer.Serialize(new Dictionary<string, object> { ["v"] = 1, ["client_id"] = appId });

    /// <summary>O Discord corta textos fora de 2 a 128 letras.</summary>
    private static string Fit(string s) => s.Length > 128 ? s[..128] : s.Length < 2 ? s.PadRight(2) : s;

    /// <summary>O nome da imagem do port no Discord: a chave do port (minúsculas, letras e números).</summary>
    public static string AssetOf(string port) => new(port.ToLowerInvariant().Where(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_').ToArray());

    /// <summary>
    /// As imagens da presença: a do port, com o logo pequeno no canto, quando o aplicativo tem as duas; só a do port,
    /// sem o logo; senão o logo (que é o que já ia antes). `assets` null = lista desconhecida: só o logo, como antes.
    /// </summary>
    public static Dictionary<string, object> Assets(string port, string portName, IReadOnlyCollection<string>? assets)
    {
        var a = AssetOf(port);
        var hasPort = a.Length > 0 && a != "logo" && assets is not null && assets.Contains(a);
        if (!hasPort) return new() { ["large_image"] = "logo", ["large_text"] = "Launcher do Rafa" };
        var d = new Dictionary<string, object> { ["large_image"] = a, ["large_text"] = Fit(portName) };
        if (assets!.Contains("logo")) { d["small_image"] = "logo"; d["small_text"] = "Launcher do Rafa"; }
        return d;
    }

    /// <summary>Os nomes da lista pública de imagens do aplicativo (o JSON de /oauth2/applications/{id}/assets).</summary>
    public static HashSet<string> ParseAssets(string json)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return set;
        foreach (var e in doc.RootElement.EnumerateArray())
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                set.Add(n.GetString()!);
        return set;
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static HashSet<string>? _assets;
    private static string _assetsApp = "";

    /// <summary>
    /// Quais imagens o aplicativo tem (uma vez por sessão; imagem nova no portal aparece na próxima vez que abrir o
    /// launcher). Falhou: null, e a presença fica só com o logo.
    /// </summary>
    public static async Task<HashSet<string>?> LoadAssetsAsync(string appId)
    {
        if (_assets is not null && _assetsApp == appId) return _assets;
        if (appId.Length == 0 || !appId.All(char.IsAsciiDigit)) return null;
        try
        {
            var json = await Http.GetStringAsync($"https://discord.com/api/v10/oauth2/applications/{appId}/assets");
            _assets = ParseAssets(json);
            _assetsApp = appId;
            return _assets;
        }
        catch { return null; }
    }

    public static string Activity(int pid, string details, string state, DateTimeOffset start, string nonce, Dictionary<string, object>? images = null) =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["cmd"] = "SET_ACTIVITY",
            ["nonce"] = nonce,
            ["args"] = new Dictionary<string, object>
            {
                ["pid"] = pid,
                ["activity"] = new Dictionary<string, object>
                {
                    ["details"] = Fit(details),
                    ["state"] = Fit(state),
                    ["timestamps"] = new Dictionary<string, object> { ["start"] = start.ToUnixTimeSeconds() },
                    ["assets"] = images ?? Assets("", "", null),
                },
            },
        });

    /// <summary>Mostra (ou atualiza) a presença. false = sem Discord aberto, ou ele recusou.</summary>
    public async Task<bool> ShowAsync(string appId, string details, string state, DateTimeOffset start, string port = "", string portName = "")
    {
        if (appId.Length == 0 || !OperatingSystem.IsWindows()) return false;
        var images = Assets(port, portName, port.Length == 0 ? null : await LoadAssetsAsync(appId));
        await _gate.WaitAsync();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            if (_pipe is not { IsConnected: true })
            {
                Close();
                for (var i = 0; i < 10 && _pipe is null; i++)
                {
                    var p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
                    try { await p.ConnectAsync(150, cts.Token); _pipe = p; }
                    catch { p.Dispose(); }
                }
                if (_pipe is null) return false;
                await _pipe.WriteAsync(Frame(0, Handshake(appId)), cts.Token);
                await ReadFrameAsync(_pipe, cts.Token); // o READY (ou o erro, e aí o pipe fecha)
            }
            await _pipe.WriteAsync(Frame(1, Activity(Environment.ProcessId, details, state, start, Guid.NewGuid().ToString(), images)), cts.Token);
            await ReadFrameAsync(_pipe, cts.Token);
            return _pipe.IsConnected;
        }
        catch { Close(); return false; }
        finally { _gate.Release(); }
    }

    private static async Task ReadFrameAsync(Stream s, CancellationToken ct)
    {
        var head = new byte[8];
        await s.ReadExactlyAsync(head, ct);
        var len = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
        if (len is < 0 or > 1 << 20) throw new InvalidDataException();
        await s.ReadExactlyAsync(new byte[len], ct);
    }

    /// <summary>Tira a presença (fecha o pipe).</summary>
    public void Hide()
    {
        if (!_gate.Wait(2000)) return;
        try { Close(); } finally { _gate.Release(); }
    }

    private void Close()
    {
        try { _pipe?.Dispose(); } catch { /* já fechado */ }
        _pipe = null;
    }

    public void Dispose() => Hide();
}
