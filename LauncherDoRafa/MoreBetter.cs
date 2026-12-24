using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// O formato novo do Larp More Better (da v0.7 em diante; conferido na 0.8.1). Até a v0.6.3 o pacote trazia o
/// bin\launch.ps1 e o F10 gravava no settings.ini do jogo. Agora o pacote traz o larp-launcher.exe deles, e as escolhas do
/// F10 ficam num arquivo só, o lmb.toml, que o larp.exe recebe por "--config". As LARP_* continuam valendo e ganham do
/// arquivo (a linha fica travada no F10 naquela partida): por isso o CONFIGURAR do launcher continua por variável.
///
/// O que diz qual é o formato é o bin\version.json: o novo traz "config_schema"; o da v0.6.3, só a versão.
/// </summary>
public static class MoreBetterPackage
{
    public const string ConfigName = "lmb.toml";

    /// <summary>O que o version.json do pacote diz: o formato (0 = o antigo) e a pasta do cache ("" = não diz).</summary>
    public sealed record Info(int Schema, string CacheEpoch)
    {
        public bool HasToml => Schema >= 1;
    }

    private static readonly Info Old = new(0, "");

    /// <summary>O formato do pacote desta bin. Sem o version.json, ou sem o "config_schema": o antigo. Nunca joga erro.</summary>
    public static Info Of(string bin)
    {
        try
        {
            var path = Path.Combine(bin, "version.json");
            if (!File.Exists(path)) return Old;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("config_schema", out var schema) || !schema.TryGetInt32(out var n) || n < 1) return Old;
            var epoch = doc.RootElement.TryGetProperty("cache_epoch", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()!.Trim() : "";
            return new(n, ValidEpoch(epoch) ? epoch : "");
        }
        catch { return Old; }
    }

    /// <summary>O nome vira pasta: a mesma regra do launcher deles (letras, números, "-", "_" e ".", até 32).</summary>
    private static bool ValidEpoch(string s) => Regex.IsMatch(s, @"\A[A-Za-z0-9](?:[A-Za-z0-9._-]{0,30}[A-Za-z0-9_-])?\z");

    /// <summary>
    /// A pasta do cache: a de sempre no formato antigo; no novo, uma por "cache_epoch", como o launcher deles (os shaders
    /// de um formato não servem no outro).
    /// </summary>
    public static string CacheDir(string cacheDir, Info info) => info.HasToml && info.CacheEpoch.Length > 0 ? Path.Combine(cacheDir, info.CacheEpoch) : cacheDir;

    /// <summary>A DLL do DLSS do pacote: na dlss\ (v0.6.3) ou na streamline\ (0.8, que não repete o arquivo).</summary>
    public static bool HasDlss(string bin) =>
        File.Exists(Path.Combine(bin, "dlss", "nvngx_dlss.dll")) || File.Exists(Path.Combine(bin, "streamline", "nvngx_dlss.dll"));

    /// <summary>
    /// O lmb.toml da primeira partida no formato novo, com o que a pessoa tinha escolhido no F10 da v0.6.3 (o settings.ini).
    /// O próprio motor põe cada linha do [graphics.game] no lugar e no formato dele ao abrir. Sem limite de quadros
    /// escolhido: 60, como o launcher sempre abriu o port (o padrão deles é sem limite), e o F10 muda.
    /// </summary>
    public static string Seed(string? ini)
    {
        var display = new List<string>();
        var game = new List<string>();
        var rate = "60";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rawKey, value) in Lines(ini ?? "").Reverse()) // a última linha de uma chave é a que vale
        {
            var key = rawKey.ToLowerInvariant();
            if (!Regex.IsMatch(key, @"\A[a-z0-9_]{1,64}\z") || !seen.Add(key)) continue;
            // o jogo sem escolha, e os dois que o motor novo não aceita mais (o migrador deles também tira)
            if (value.Length is 0 or > 200 || value.Equals("default", StringComparison.OrdinalIgnoreCase) || key is "sync_interval" or "desired_fps") continue;
            switch (key)
            {
                case "frame_rate":
                    if (value.Equals("unlimited", StringComparison.OrdinalIgnoreCase)) rate = "0";
                    else if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var fps)) rate = fps.ToString(CultureInfo.InvariantCulture);
                    break;
                case "borderless":
                    display.Add($"window_mode = {Quote(value is "0" || value.Equals("off", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase) ? "windowed" : "borderless")}");
                    break;
                default:
                    game.Add($"{key} = {Quote(value)}");
                    break;
            }
        }
        game.Reverse();
        var text = new StringBuilder("[display]\n").Append("frame_rate = ").Append(rate).Append('\n');
        foreach (var line in display) text.Append(line).Append('\n');
        if (game.Count > 0) text.Append("\n[graphics.game]\n").AppendJoin('\n', game).Append('\n');
        return text.ToString();
    }

    /// <summary>Grava o lmb.toml da primeira partida, se ele ainda não existe. O settings.ini fica (quem voltar à v0.6.3 usa).</summary>
    public static void SeedFile(string toml, string settingsIni)
    {
        try
        {
            if (File.Exists(toml)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(toml)!);
            var tmp = toml + ".novo";
            File.WriteAllText(tmp, Seed(File.Exists(settingsIni) ? File.ReadAllText(settingsIni) : null), new UTF8Encoding(false));
            File.Move(tmp, toml, overwrite: false);
        }
        catch { /* sem o arquivo, o larp abre com os padrões dele e o F10 cria */ }
    }

    /// <summary>
    /// As linhas "chave = valor" do settings.ini ou do lmb.toml, na ordem, sem as aspas, os comentários e as seções (os
    /// nomes que o launcher lê não se repetem de uma seção para a outra).
    /// </summary>
    public static IEnumerable<(string Key, string Value)> Lines(string text)
    {
        foreach (var raw in text.TrimStart('\uFEFF').Split('\n'))
        {
            var line = raw.Trim();
            var eq = line.IndexOf('=');
            if (eq <= 0 || line[0] is '#' or ';' or '[') continue;
            var value = line[(eq + 1)..].Trim();
            if (value.Length > 1 && value[0] is '"' or '\'' && value.IndexOf(value[0], 1) is > 0 and var end) value = value[1..end];
            else if (value.IndexOfAny(['#', ';']) is >= 0 and var comment) value = value[..comment].Trim();
            yield return (line[..eq].Trim(), value);
        }
    }

    private static string Quote(string s) => "\"" + new string([.. s.Where(c => !char.IsControl(c))]).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
