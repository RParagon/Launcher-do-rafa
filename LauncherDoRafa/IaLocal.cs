using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LauncherDoRafa;

/// <summary>
/// A IA no PC sem complicação: acha o Ollama, diz se está aberto, qual modelo serve para a placa e baixa o modelo
/// pelo próprio Ollama (POST /api/pull), com o progresso. Grátis, sem limite e nada sai do PC.
/// </summary>
public static class IaLocal
{
    public const string OllamaDownload = "https://ollama.com/download";
    public const string LmStudioDownload = "https://lmstudio.ai";
    public const string OllamaApi = "http://localhost:11434";

    /// <summary>O modelo para a placa: com 8 GB de vídeo ou mais, o qwen3:8b (uns 5 GB); abaixo, o qwen3:4b (uns 2,5 GB).
    /// Os dois usam as ferramentas do launcher (ler os logs, a pasta do jogo, sugerir botões).</summary>
    public static string RecommendModel(ulong videoMemory) => videoMemory >= 7_500_000_000UL ? "qwen3:8b" : "qwen3:4b";

    /// <summary>O tamanho aproximado do download, para avisar antes.</summary>
    public static string ModelSize(string model) => model switch { "qwen3:8b" => "5,2 GB", "qwen3:4b" => "2,5 GB", _ => "" };

    /// <summary>O Ollama já tem o modelo? ("qwen3:8b" bate com "qwen3:8b"; "llama3.1" bate com "llama3.1:latest").</summary>
    public static bool HasModel(IEnumerable<string> installed, string model)
    {
        var want = model.Contains(':') ? model : model + ":latest";
        return installed.Any(m => m.Equals(want, StringComparison.OrdinalIgnoreCase) || m.Equals(model, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Onde o Ollama fica instalado (o instalador do Windows põe em %LOCALAPPDATA%\Programs\Ollama). null = não achei.</summary>
    public static string? OllamaExe()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama");
                foreach (var name in new[] { "ollama app.exe", "ollama.exe" })
                    if (File.Exists(Path.Combine(dir, name))) return Path.Combine(dir, name);
            }
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var exe = Path.Combine(d, OperatingSystem.IsWindows() ? "ollama.exe" : "ollama");
                if (File.Exists(exe)) return exe;
            }
        }
        catch { /* sem acesso: como se não tivesse */ }
        return null;
    }

    /// <summary>Abre o Ollama (no Windows, o "ollama app", que fica na bandeja; fora dele, o "ollama serve").</summary>
    public static bool StartOllama(string exe)
    {
        try
        {
            var app = Path.GetFileName(exe).StartsWith("ollama app", StringComparison.OrdinalIgnoreCase);
            Process.Start(new ProcessStartInfo(exe, app ? "" : "serve") { UseShellExecute = app, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            return true;
        }
        catch { return false; }
    }

    /// <summary>Os modelos que o Ollama tem (GET /api/tags). null = o Ollama não está aberto (ou não está instalado).</summary>
    public static async Task<List<string>?> OllamaModelsAsync(HttpClient http, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            var json = await http.GetStringAsync(OllamaApi + "/api/tags", cts.Token);
            return ParseTags(json);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    public static List<string> ParseTags(string json)
    {
        var list = new List<string>();
        try
        {
            if (JsonNode.Parse(json)?["models"] is JsonArray arr)
                foreach (var m in arr)
                    if ((m?["name"] ?? m?["model"])?.GetValue<string>() is { Length: > 0 } n) list.Add(n);
        }
        catch { /* resposta estranha: lista vazia */ }
        return list;
    }

    /// <summary>O LM Studio está com o servidor ligado (Developer → Start Server)?</summary>
    public static async Task<bool> LmStudioRunningAsync(HttpClient http, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            using var r = await http.GetAsync("http://localhost:1234/v1/models", cts.Token);
            return r.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return false; }
    }

    /// <summary>Uma linha do progresso do /api/pull: o status e, quando tem, a fração baixada (0..1). error = falhou.</summary>
    public sealed record PullLine(string Status, double? Fraction, string? Error);

    public static PullLine? ParsePullLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        try
        {
            if (JsonNode.Parse(line) is not JsonObject o) return null;
            if (o["error"]?.ToString() is { Length: > 0 } err) return new PullLine("", null, err);
            var status = o["status"]?.ToString() ?? "";
            double? frac = null;
            if (o["total"] is JsonValue t && o["completed"] is JsonValue c && t.TryGetValue<double>(out var total) && c.TryGetValue<double>(out var done) && total > 0)
                frac = Math.Clamp(done / total, 0, 1);
            return new PullLine(status, frac, null);
        }
        catch { return null; }
    }

    /// <summary>Baixa o modelo pelo Ollama, contando o progresso. Devolve null quando terminou; senão o erro.</summary>
    public static async Task<string?> PullAsync(HttpClient http, string model, IProgress<PullLine> progress, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, OllamaApi + "/api/pull")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { model, stream = true }), Encoding.UTF8, "application/json"),
            };
            using var r = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!r.IsSuccessStatusCode) return Tr.F("O Ollama respondeu {0}.", (int)r.StatusCode);
            using var s = await r.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(s);
            string? last = null;
            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (ParsePullLine(line) is not { } p) continue;
                if (p.Error is { } e) return e;
                last = p.Status;
                progress.Report(p);
            }
            return last == "success" ? null : Tr.T("O download parou no meio. Tente de novo.");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { return Tr.F("Não deu para falar com o Ollama: {0}", e.Message); }
    }
}
