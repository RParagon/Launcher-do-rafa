using System.IO;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// O sixmoon 8 (github.com/srmooon/sixmoon7, "Motor Sixmoon"). Ele saiu da GPL, então o launcher não guarda nem redistribui
/// cópia: a pedido do srmoon, baixa o sixmoon-setup.exe da release dele no GitHub (com o SHA-256 conferido) e abre. O
/// instalador mostra os termos, baixa o sixmoon do servidor do autor e se atualiza sozinho dali em diante. A 7.9.1 e as de
/// antes (GPL-3.0) continuam no backup e em VERSÕES.
/// </summary>
public static class Sixmoon8
{
    public const string Owner = "srmooon", Repo = "sixmoon7", SetupName = "sixmoon-setup.exe";
    public const string ReleasePage = $"https://github.com/{Owner}/{Repo}/releases/latest";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>
    /// O sixmoon 8 (ou mais novo) instalado neste PC, pela lista de aplicativos do Windows: o instalador dele escreve lá a
    /// pasta (InstallLocation, com o programa em bin\) e a versão. A 7 usa a mesma lista: não conta. null = não tem.
    /// </summary>
    public static (string Exe, string Version)? Installed()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var list = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallKey);
            foreach (var name in list?.GetSubKeyNames() ?? [])
            {
                using var app = list!.OpenSubKey(name);
                if (app is null) continue;
                if (Entry(app.GetValue("DisplayName") as string, app.GetValue("DisplayVersion") as string, app.GetValue("InstallLocation") as string) is { } found) return found;
            }
        }
        catch { /* sem acesso à lista: como se não tivesse */ }
        return null;
    }

    /// <summary>Uma linha da lista do Windows é o sixmoon 8 ou mais novo, com o programa no lugar?</summary>
    public static (string Exe, string Version)? Entry(string? name, string? version, string? folder)
    {
        if (name is null || !name.StartsWith("sixmoon", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(folder)) return null;
        if (!Regex.IsMatch(version ?? "", @"^\d+") || int.Parse(Regex.Match(version!, @"^\d{1,6}").Value) < 8) return null;
        return new[] { Path.Combine(folder, "bin", "sixmoon.exe"), Path.Combine(folder, "sixmoon.exe") }.FirstOrDefault(File.Exists) is { } exe ? (exe, version!) : null;
    }

    /// <summary>O instalador na release mais nova. null = sem internet, ou o autor mudou o nome do arquivo.</summary>
    public static async Task<(string Tag, ReleaseAsset Asset)?> LatestSetupAsync(CancellationToken ct) =>
        await GitHub.LatestFromPagesAsync(Owner, Repo, "v", ct) is { } rel
        && rel.Assets.FirstOrDefault(a => a.Name.Equals(SetupName, StringComparison.OrdinalIgnoreCase)) is { } asset ? (rel.Tag, asset) : null;
}
