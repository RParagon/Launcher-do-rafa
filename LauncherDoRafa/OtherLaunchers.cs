using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// O que a pessoa já tem em outros launchers do jogo neste PC, para trazer sem perder nada: os saves (para a lista
/// "trazer para cá" da página SAVES, com o save deste port guardado antes, como sempre) e o cache de shaders da
/// família larp (o mesmo formato: aproveitado por hardlink, ver CacheSeed). Só leitura: nada lá é mudado.
/// Hoje: o ItsNotPasttelito (%LOCALAPPDATA%\ItsNotPasttelito, com os perfis em profiles\&lt;n&gt;\data). O Ember usa as
/// mesmas pastas do larp e do victory que nós (já aparece), e o Six Apples é portátil (fica onde a pessoa pôs).
/// Ideia do Six Apples, que já importa do Launcher do Rafa.
/// </summary>
public static class OtherLaunchers
{
    public sealed record Found(string Label, string Path);

    private static readonly Regex TitleDir = new("^[0-9A-Fa-f]{8}$");
    private static readonly Regex CacheName = new("^cache(-[A-Za-z0-9-]{1,20})?$", RegexOptions.IgnoreCase);

    /// <summary>As pastas de cada launcher conhecido (nome, pasta), as que existem.</summary>
    public static IEnumerable<(string Name, string Root)> Roots()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var list = new List<(string, string)>();
        if (local.Length > 0) list.Add(("ItsNotPasttelito", Path.Combine(local, "ItsNotPasttelito")));
        return list.Where(x => Directory.Exists(x.Item2));
    }

    /// <summary>
    /// As pastas de save (data\&lt;id do jogo&gt; com saves\ dentro) até 5 níveis abaixo de root. O rótulo diz de onde
    /// vem: "ItsNotPasttelito" ou "ItsNotPasttelito (perfil 2)".
    /// </summary>
    public static List<Found> SaveFolders(string name, string root)
    {
        var found = new List<Found>();
        foreach (var dir in Walk(root, 5))
        {
            if (!TitleDir.IsMatch(Path.GetFileName(dir)) || !string.Equals(Path.GetFileName(Path.GetDirectoryName(dir)), "data", StringComparison.OrdinalIgnoreCase)) continue;
            if (!Directory.Exists(Path.Combine(dir, "saves"))) continue;
            var rel = Path.GetRelativePath(root, dir).Replace('\\', '/').Split('/');
            var profile = rel.Length >= 2 && rel[0].Equals("profiles", StringComparison.OrdinalIgnoreCase) ? rel[1] : null;
            found.Add(new Found(profile is null ? name : Tr.F("{0} (perfil {1})", name, profile), dir));
        }
        return found;
    }

    /// <summary>
    /// Os caches no formato do larp (uma pasta "cache" ou "cache-&lt;versão&gt;", como o cache-v06 do Pasttelito, com
    /// shaders\ dentro) até 4 níveis abaixo de root.
    /// </summary>
    public static List<Found> LarpCaches(string name, string root) =>
        Walk(root, 4).Where(d => CacheName.IsMatch(Path.GetFileName(d)) && Directory.Exists(Path.Combine(d, "shaders")))
            .Select(d => new Found(name, d)).ToList();

    private static IEnumerable<string> Walk(string root, int depth)
    {
        var level = new List<string> { root };
        for (var i = 0; i < depth && level.Count > 0; i++)
        {
            var next = new List<string>();
            foreach (var d in level)
            {
                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(d))
                    {
                        if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue; // nada por link
                        next.Add(sub);
                    }
                }
                catch { /* sem acesso: pula */ }
            }
            foreach (var d in next) yield return d;
            level = next.Count > 2000 ? next.Take(2000).ToList() : next;
        }
    }
}
