using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace LauncherDoRafa;

/// <summary>Donnie branding with the larp engine. Each GPU/base owns its installation and user data.</summary>
public static class DonnieLarp
{
    public const string Key = "donnie-larp";
    public const string AmdKey = "donnie-larp-amd";
    public static readonly LarpPort NvidiaPort = new() { Key = Key, Folder = Key, Name = "Donnie", Nvidia = true };
    public static readonly LarpPort AmdPort = new() { Key = AmdKey, Folder = AmdKey, Name = "Donnie AMD", Nvidia = false };
    public static bool Is(string? key) => key is Key or AmdKey;
    public static LarpPort Of(string key) => key == AmdKey ? AmdPort : NvidiaPort;
    public static string Target(string? flavor, string? basis, string? suggestedGpu)
    {
        var amd = (flavor is "amd" or "nvidia" ? flavor : suggestedGpu) == "amd";
        return basis == "larp" ? (amd ? AmdKey : Key) : (amd ? Donnie.AmdKey : Donnie.Key);
    }

    public static VictoryOption[] Options(bool nvidia) => (nvidia ? Larp.NvidiaOptions : Larp.AmdOptions)
        .Select(o => o.Var switch
        {
            "LP_HEAP" => o with { Help = "Um perfil compartilhado do driver da NVIDIA que evita o travamento 0x887A0005. O Windows pede permissão para gravar. No automático: 2048 MB nas placas de 12 GB ou mais e 1024 nas outras." },
            "LP_SOMBRA" => o with { Label = "Shader de sombra", Help = "Em alguns drivers da NVIDIA, montar o shader substituto enche a memória do PC. No automático, usa a tradução original das sombras nos drivers antes do 621 ou depois de uma partida que caiu sem memória." },
            _ => o
        }).ToArray();

    /// <summary>Reject partial or cross-GPU/version packages before changing any installed files.</summary>
    public static void ValidatePackage(ZipArchive zip, bool amd, string version)
    {
        var exe = zip.GetEntry("bin/larp.exe") ?? throw new InvalidDataException("Missing bin/larp.exe");
        var provenance = zip.GetEntry("DONNIE-PROVENANCE.json") ?? throw new InvalidDataException("Missing Donnie provenance");
        using var stream = provenance.Open();
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        string Value(string name) => root.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";
        if (Value("brand") != "Donnie" || Value("gpu") != (amd ? "amd" : "nvidia") || Value("version") != version)
            throw new InvalidDataException("Donnie package GPU/version does not match the selected release");
        using var binary = exe.Open();
        var hash = Convert.ToHexString(SHA256.HashData(binary));
        if (!hash.Equals(Value("executable_sha256"), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Donnie executable does not match provenance");
        if (zip.GetEntry("source/larp/LICENSE") is null
            || !zip.Entries.Any(e => e.FullName.StartsWith("bin/D3D12/", StringComparison.Ordinal) && e.Length > 0)
            || !zip.Entries.Any(e => e.FullName.StartsWith("bin/shader-replace/", StringComparison.Ordinal) && e.Length > 0))
            throw new InvalidDataException("Incomplete Donnie package");
    }

    /// <summary>Replace only this base's binaries after a complete staged extraction. Keep user controls.</summary>
    public static string InstallPackage(string package, string game, string folder, string version, CancellationToken ct)
    {
        if (!Is(folder)) throw new ArgumentException("Unknown Donnie base", nameof(folder));
        using (var zip = ZipFile.OpenRead(package)) ValidatePackage(zip, folder == AmdKey, version);
        var root = Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string Inside(string name)
        {
            var path = Path.GetFullPath(Path.Combine(root, name));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Donnie installation must stay inside the game folder");
            return path;
        }
        var into = Inside(folder);
        var stage = Inside("." + folder + "-stage-" + Guid.NewGuid().ToString("N"));
        var previous = Inside("." + folder + "-previous-" + Guid.NewGuid().ToString("N"));
        var swapped = false;
        try
        {
            ZipFile.ExtractToDirectory(package, stage);
            foreach (var controls in new[] { "controls.ini", Path.Combine("bin", "controls.ini") })
            {
                var from = Path.Combine(into, controls);
                if (File.Exists(from)) File.Copy(from, Path.Combine(stage, controls), overwrite: true);
            }
            ModMenu.PreserveLoaderForUpdate(Path.Combine(into, "bin"), Path.Combine(stage, "bin"));
            ct.ThrowIfCancellationRequested();
            if (SaveBackups.GameRunning()) throw new InvalidOperationException("Close the game before installing Donnie");
            if (Directory.Exists(into)) Directory.Move(into, previous);
            try { Directory.Move(stage, into); swapped = true; }
            catch { if (Directory.Exists(previous)) Directory.Move(previous, into); throw; }
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            if (swapped && Directory.Exists(previous))
                try { Directory.Delete(previous, recursive: true); } catch { /* obsolete binaries can be cleaned later */ }
        }
        return Path.Combine(folder, "bin", "larp.exe");
    }

    /// <summary>Only import progress into an absent title folder; leave both bases' existing progress intact.</summary>
    public static void ImportSaves(string sourceHome, string targetHome, string titleId) =>
        WhiplashV2.CopySaves(sourceHome, targetHome, titleId);
}
