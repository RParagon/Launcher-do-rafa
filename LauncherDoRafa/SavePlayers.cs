using System.IO;

namespace LauncherDoRafa;

/// <summary>
/// JOGADORES, na página dos saves: mais de uma pessoa no mesmo PC (ou mais de uma campanha), cada uma com o save dela.
/// O save de cada jogador fica num zip, em &lt;pasta dos backups&gt;\jogadores\&lt;port&gt;\&lt;nome&gt;.zip, no formato dos
/// backups. Trocar guarda o save de quem estava jogando no zip dele (e confere a cópia) antes de pôr o do outro.
/// </summary>
public static class SavePlayers
{
    public const string Folder = "jogadores";
    public const int MaxName = 24;
    public const int MaxPlayers = 8;

    public static string DirOf(string backupDir, string port) => Path.Combine(backupDir, Folder, Clean(port));

    /// <summary>O nome como nome de arquivo: sem os caracteres que o Windows não aceita. "" = não serve.</summary>
    public static string Clean(string? name)
    {
        var bad = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToHashSet();
        var s = new string((name ?? "").Where(c => !bad.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimEnd('.').Trim();
        if (s.Length > MaxName) s = s[..MaxName].Trim();
        string[] reserved = ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "LPT1", "LPT2", "LPT3"];
        return reserved.Contains(s, StringComparer.OrdinalIgnoreCase) ? "" : s;
    }

    public static string ZipOf(string backupDir, string port, string name) => Path.Combine(DirOf(backupDir, port), Clean(name) + ".zip");

    /// <summary>Os jogadores deste port, por nome.</summary>
    public static List<SaveBackup> List(string? backupDir, string port)
    {
        if (string.IsNullOrWhiteSpace(backupDir)) return [];
        var dir = DirOf(backupDir, port);
        if (!Directory.Exists(dir)) return [];
        try
        {
            return Directory.GetFiles(dir, "*.zip").Select(f => new FileInfo(f))
                .Select(f => new SaveBackup(f.FullName, Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTime, f.Length, false))
                .OrderBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch { return []; }
    }

    /// <summary>Guarda o save atual como o save deste jogador (troca o que ele tinha) e confere a cópia.</summary>
    public static string Store(string name, string source, string backupDir, string port)
    {
        if (Clean(name).Length == 0) throw new InvalidOperationException(Tr.T("Esse nome não serve. Use letras e números."));
        var dir = DirOf(backupDir, port);
        var work = Path.Combine(dir, ".novo");
        try
        {
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
            var zip = SaveBackups.Create(source, work, auto: false, label: "jogador ");
            if (!SaveBackups.Verify(zip, source)) throw new IOException(Tr.T("A cópia do save não conferiu. Nada foi trocado."));
            var to = ZipOf(backupDir, port, name);
            File.Move(zip, to, overwrite: true);
            return to;
        }
        finally { try { if (Directory.Exists(work)) Directory.Delete(work, recursive: true); } catch { /* fica para a próxima */ } }
    }

    /// <summary>
    /// Troca de jogador com o jogo fechado. O save de quem estava (<paramref name="current"/>) vai para o zip dele; sem
    /// ninguém marcado, o save atual vira um backup comum ("antes de trocar de jogador"). <paramref name="to"/> sem
    /// zip ainda = jogador novo, que começa do zero (as configurações do jogo ficam).
    /// </summary>
    public static void Switch(string to, string? current, string source, string backupDir, string port)
    {
        if (SaveBackups.GameRunning()) throw new InvalidOperationException("game running");
        if (Clean(to).Length == 0) throw new InvalidOperationException(Tr.T("Esse nome não serve. Use letras e números."));
        if (SaveBackups.HasSomething(source))
        {
            if (current is { Length: > 0 } && Clean(current).Length > 0) Store(current, source, backupDir, port);
            else SaveBackups.Create(source, backupDir, auto: false, label: "antes de trocar de jogador ");
        }
        var zip = ZipOf(backupDir, port, to);
        if (File.Exists(zip) && !Empty(zip)) { SaveBackups.Restore(zip, source, backupDir, safety: false); return; }
        // jogador novo (ou que ainda não salvou): começa do zero, e o zip vazio guarda o lugar dele na lista
        SaveBackups.Clear(source);
        if (!File.Exists(zip))
        {
            Directory.CreateDirectory(DirOf(backupDir, port));
            using var _ = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create);
        }
    }

    private static bool Empty(string zip)
    {
        using var z = System.IO.Compression.ZipFile.OpenRead(zip);
        return !z.Entries.Any(e => !e.FullName.EndsWith('/'));
    }

    /// <summary>Tira o jogador da lista. O save dele não é apagado: vira um backup comum ("jogador &lt;nome&gt; ...").</summary>
    public static string? Remove(string name, string backupDir, string port)
    {
        var zip = ZipOf(backupDir, port, name);
        if (!File.Exists(zip)) return null;
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture);
        var to = Path.Combine(backupDir, $"jogador {Clean(name)} {stamp}.zip");
        for (var n = 2; File.Exists(to); n++) to = Path.Combine(backupDir, $"jogador {Clean(name)} {stamp} ({n}).zip");
        File.Move(zip, to);
        return to;
    }
}
