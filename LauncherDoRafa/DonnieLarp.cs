namespace LauncherDoRafa;

/// <summary>Donnie branding with the larp engine. Each GPU/base owns its installation and user data.</summary>
public static class DonnieLarp
{
    public const string Key = "donnie-larp";
    public const string AmdKey = "donnie-larp-amd";
    public static readonly LarpPort NvidiaPort = new() { Key = Key, Folder = Key, Name = "Donnie · larp", Nvidia = true };
    public static readonly LarpPort AmdPort = new() { Key = AmdKey, Folder = AmdKey, Name = "Donnie AMD · larp", Nvidia = false };
    public static bool Is(string? key) => key is Key or AmdKey;
    public static LarpPort Of(string key) => key == AmdKey ? AmdPort : NvidiaPort;
    public static string Target(string? flavor, string? basis, string? suggestedGpu)
    {
        var amd = (flavor is "amd" or "nvidia" ? flavor : suggestedGpu) == "amd";
        return basis == "larp" ? (amd ? AmdKey : Key) : (amd ? Donnie.AmdKey : Donnie.Key);
    }

    /// <summary>Only import progress into an absent title folder; leave both bases' existing progress intact.</summary>
    public static void ImportSaves(string sourceHome, string targetHome, string titleId) =>
        WhiplashV2.CopySaves(sourceHome, targetHome, titleId);
}
