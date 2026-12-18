using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LauncherDoRafa;

/// <summary>
/// "Sincronizar com o Xbox", na página SAVES: a ponte para o Xbox Save Sync, do lukemarshburn (GPL-3.0,
/// github.com/lukemarshburn/xbox-save-sync). É um programa à parte, de bandeja: puxa o save da nuvem do Xbox para a pasta do
/// port, espera o jogo fechar e manda o progresso de volta. Ele entra na conta pelo app Xbox do Windows (não pede senha) e
/// vem com o "modo de teste" ligado, em que nada é escrito no Xbox.
///
/// O launcher não leva nem redistribui o programa (a licença dele é outra): baixa o XboxSaveSync.exe da release do autor,
/// confere o SHA-256 que o GitHub publica, aponta a pasta de saves do port escolhido no settings.json dele e abre. Daí em
/// diante o programa se atualiza sozinho pelo GitHub do autor.
///
/// O settings.json dele (%LOCALAPPDATA%\XboxSaveSync\settings.json, src/SaveSync/Support.cs da v1.5.0): DataDir = a pasta que
/// tem a 7952987A dentro; GameProcess = um nome de programa a mais que conta como o jogo; TestingMode = só um false explícito
/// desliga. Aqui só o DataDir e o GameProcess são escritos: o modo de teste é escolha da pessoa, na janela dele.
/// </summary>
public static class XboxSaveSync
{
    public const string Owner = "lukemarshburn";
    public const string Repo = "xbox-save-sync";
    public const string ExeName = "XboxSaveSync.exe";
    public const string Page = "https://github.com/lukemarshburn/xbox-save-sync";

    public static string Dir => Path.Combine(Settings.Dir, "tools", "XboxSaveSync");
    public static string Exe => Path.Combine(Dir, ExeName);
    public static string SettingsFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XboxSaveSync", "settings.json");

    /// <summary>
    /// A pasta que o programa quer (a que tem a 7952987A dentro), a partir da pasta de saves do port no launcher (a 7952987A,
    /// com a "saves" dentro). null = a pasta não tem esse nome (uma pasta escolhida à mão, de outro formato): não serve.
    /// </summary>
    public static string? DataDirOf(string? saveFolder)
    {
        if (string.IsNullOrWhiteSpace(saveFolder)) return null;
        var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(saveFolder));
        return Path.GetFileName(p).Equals(Darner.TitleId, StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(p) : null;
    }

    /// <summary>
    /// O settings.json com a pasta (e o nome do programa do port) trocados e todo o resto como estava. Um arquivo que não dá
    /// para ler vira um novo, e aí o modo de teste do programa volta a valer (o padrão dele).
    /// </summary>
    public static string MergeSettings(string? existing, string dataDir, string? gameProcess)
    {
        JsonObject? o = null;
        try { o = existing is { Length: > 0 } ? JsonNode.Parse(existing) as JsonObject : null; }
        catch (JsonException) { /* arquivo estragado: começa de novo */ }
        o ??= new JsonObject();
        o["DataDir"] = dataDir;
        if (GameName(gameProcess) is { } name) o["GameProcess"] = name;
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>O nome do programa do port, sem pasta nem .exe, se o programa já não reconhece sozinho. null = não precisa.</summary>
    private static string? GameName(string? exe)
    {
        if (string.IsNullOrWhiteSpace(exe)) return null;
        var name = Path.GetFileNameWithoutExtension(exe.Replace('\\', '/').Split('/')[^1]);
        // os que ele já conhece (Core/GameDetect.cs), e os que ele nunca conta como jogo
        string[] known = ["larp", "vodka", "darner", "victory", "revictory", "leila", "foxhound"];
        return name.Length == 0 || known.Contains(name, StringComparer.OrdinalIgnoreCase) || name.Contains("launcher", StringComparison.OrdinalIgnoreCase) ? null : name;
    }

    /// <summary>A pasta que está no settings.json dele agora ("" = nenhuma, ou não deu para ler).</summary>
    public static string CurrentDataDir()
    {
        try
        {
            return File.Exists(SettingsFile) && JsonNode.Parse(File.ReadAllText(SettingsFile)) is JsonObject o ? o["DataDir"]?.GetValue<string>() ?? "" : "";
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException) { return ""; }
    }

    public static void Configure(string dataDir, string? gameProcess)
    {
        string? existing = null;
        try { if (File.Exists(SettingsFile)) existing = File.ReadAllText(SettingsFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* escreve um novo */ }
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        var tmp = SettingsFile + ".tmp";
        File.WriteAllText(tmp, MergeSettings(existing, dataDir, gameProcess));
        File.Move(tmp, SettingsFile, overwrite: true);
    }

    /// <summary>O programa já está aberto (ele fica na bandeja)? Aberto, ele só lê a pasta nova depois de fechar e abrir.</summary>
    public static bool Running()
    {
        try
        {
            var ps = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName));
            foreach (var p in ps) p.Dispose();
            return ps.Length > 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Baixa o programa, se ainda não está aqui. Sem o SHA-256 do GitHub não baixa: não há como saber se chegou como o autor publicou.</summary>
    public static async Task EnsureAsync(IProgress<(long done, long total)>? progress, CancellationToken ct)
    {
        if (File.Exists(Exe)) return;
        var rel = await GitHub.LatestFromPagesAsync(Owner, Repo, "v", ct) ?? throw new IOException(Tr.T("Não deu para achar o Xbox Save Sync no GitHub do autor. Confira a internet e tente de novo."));
        var asset = rel.Assets.FirstOrDefault(a => a.Name.Equals(ExeName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new IOException(Tr.T("A release do Xbox Save Sync veio sem o programa. Tente mais tarde."));
        if (asset.Sha256 is not { Length: 64 }) throw new IOException(Tr.T("O GitHub não informou a assinatura (SHA-256) do Xbox Save Sync: não baixei. Tente mais tarde."));
        Directory.CreateDirectory(Dir);
        await GitHub.DownloadAsync(asset, Exe, progress, ct);
    }

    public static void Open()
    {
        using var p = Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = true, WorkingDirectory = Dir });
    }
}
