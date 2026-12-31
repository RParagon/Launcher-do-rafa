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
/// As imagens vão por link (o Discord baixa, não o launcher): a arte do port, de docs/discord-imagens/ no repositório,
/// com o logo pequeno no canto. Só os ports de <see cref="WithImage"/> pedem a sua; os outros ficam com o logo
/// (imagem pedida e inexistente vira "?" no Discord). Nada precisa ser enviado ao portal do Discord.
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

    /// <summary>Onde ficam as imagens (docs/discord-imagens/ no main do repositório, público).</summary>
    public const string ImageBase = "https://raw.githubusercontent.com/RParagon/Launcher-do-rafa/main/docs/discord-imagens/";
    public const string LogoUrl = ImageBase + "logo.png";

    /// <summary>
    /// Os ports com imagem em docs/discord-imagens/ (o .jpg com a chave do port). Port novo: gerar a imagem com
    /// tools/discord-imagens.py e pôr a chave aqui (o teste confere que a lista e as imagens batem).
    /// </summary>
    public static readonly string[] WithImage = ["amd", "belobug", "bogdy", "clancy", "coolfox", "coop4", "darner", "donnie", "donniealpha", "donniealphaamd", "donnieamd", "foxhound", "gellhorn", "jaxenv", "kelvaroq", "kovak", "larp", "larpamd", "larpdilih", "larpice", "larpmb", "larpxmem", "leila", "mandy", "minivi", "nvidia", "oldwolf", "palmline", "pengvin", "radeoncity", "revictory", "revive", "sandbar", "scarlett", "sherex", "sixmoon", "sixmoon3", "turing", "vamd", "vodka", "tequila", "vodkacont", "vodkardna", "whipamd", "whipnv", "whiskey", "xmem", "yotikz"];

    /// <summary>O link da imagem do port, ou null se ele não tem imagem.</summary>
    public static string? ImageOf(string port) => WithImage.Contains(port) ? ImageBase + port + ".jpg" : null;

    /// <summary>As imagens da presença: a do port, com o logo pequeno no canto; port sem imagem: só o logo.</summary>
    public static Dictionary<string, object> Assets(string port, string portName)
    {
        if (ImageOf(port) is not { } url) return new() { ["large_image"] = LogoUrl, ["large_text"] = "Launcher do Rafa" };
        return new() { ["large_image"] = url, ["large_text"] = Fit(portName), ["small_image"] = LogoUrl, ["small_text"] = "Launcher do Rafa" };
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
                    ["assets"] = images ?? Assets("", ""),
                },
            },
        });

    /// <summary>Mostra (ou atualiza) a presença. false = sem Discord aberto, ou ele recusou.</summary>
    public async Task<bool> ShowAsync(string appId, string details, string state, DateTimeOffset start, string port = "", string portName = "")
    {
        if (appId.Length == 0 || !OperatingSystem.IsWindows()) return false;
        var images = Assets(port, portName);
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
