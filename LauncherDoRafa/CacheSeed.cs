using System.Runtime.InteropServices;

namespace LauncherDoRafa;

/// <summary>
/// Aproveita num port da família larp os shaders que outro dela já montou neste PC (era só o Donnie Alpha; agora
/// todos os que guardam o cache no formato do larp, pelo LARP_CACHE_DIR). Ideia do XUMA, Pasttelito e Six Apples.
/// O texto abaixo explica no caso do Alpha, que foi o primeiro:
/// Aproveita no Donnie Alpha os shaders que o larp já montou: o Alpha é o larp com patches que não mexem no
/// tradutor de shaders, mas guarda o cache em %LOCALAPPDATA%\donnie-alpha (ou donnie-alpha-amd), e quem vinha do larp
/// montava tudo de novo na primeira partida.
///
/// É seguro porque o cache do larp se endereça pelo conteúdo:
/// - cache\shaders: o nome de cada tradução é o hash do código do tradutor, da placa, das opções e do shader do jogo
///   (larp-gpu/src/shader_cache.rs). Um tradutor diferente (outra versão do larp) só não acha a entrada e traduz de novo.
/// - cache\pipelines: o nome de cada pipeline compilado é o hash da descrição dele (com o código traduzido), numa pasta
///   por placa, driver e modo PIX (larp-gpu/src/pipeline/blobs.rs), e o próprio driver recusa um que não seja dele.
/// Nos dois, uma entrada é escrita uma vez só (num nome temporário, depois renomeada) e nunca reescrita. Por isso as
/// entradas viram hardlinks: não ocupam espaço a mais, e quando um dos dois troca uma entrada, a troca é um arquivo novo
/// e não mexe no do outro. Os outros arquivos (as listas created-pipelines.bin, quad-pipelines.txt etc., que recebem
/// acréscimos) são copiados, nunca linkados.
/// </summary>
public static class CacheSeed
{
    /// <summary>As pastas do cache do larp que valem para o Alpha (as de texturas e do DirectStorage ficam de fora).</summary>
    public static readonly string[] Folders = ["shaders", "pipelines"];

    /// <summary>O arquivo que diz que a pasta já recebeu o cache do larp (apagou o cache do Alpha: aproveita de novo).</summary>
    public const string Marker = ".aproveitado-do-larp";

    /// <summary>Os arquivos que o larp acrescenta ou reescreve, e por isso são copiados, maiores que isso ficam de fora.</summary>
    private const long MaxCopy = 64L << 20;

    public sealed record Result(int Linked, int Copied, int Skipped, bool NoLinks);

    /// <summary>
    /// O port guarda o cache no formato do larp (o LARP_CACHE_DIR)? O sixmoon 3, o Yotikz e o Kelvaroq têm a pasta e o
    /// formato deles: ficam de fora, nos dois sentidos.
    /// </summary>
    public static bool SharesCache(LarpPort p) => !p.Sixmoon3 && !p.Yotikz && !p.Kelvaroq;

    /// <summary>
    /// De onde aproveitar para <paramref name="to"/>: primeiro o larp da mesma base (NVIDIA ou AMD), depois o outro, depois
    /// os outros ports da família, o primeiro que já tem shaders montados. null = nenhum (ou o port não divide o formato).
    /// </summary>
    public static LarpPort? SourceFor(LarpPort to, IEnumerable<LarpPort> all, Func<LarpPort, string> cacheOf)
    {
        if (!SharesCache(to)) return null;
        var order = all.Where(p => p.Key != to.Key && SharesCache(p))
            .OrderBy(p => p.Key == Larp.Key || p.Key == Larp.AmdKey ? (p.Nvidia == to.Nvidia ? 0 : 1) : 2);
        foreach (var p in order)
            if (!SameDir(cacheOf(p), cacheOf(to)) && HasFiles(Path.Combine(cacheOf(p), "shaders"))) return p;
        return null;
    }

    private static bool SameDir(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Precisa aproveitar? O cache do larp tem shaders e o do Alpha ainda não recebeu.</summary>
    public static bool Wanted(string fromCache, string toCache) =>
        !File.Exists(Path.Combine(toCache, Marker)) && HasFiles(Path.Combine(fromCache, "shaders"));

    /// <summary>
    /// Traz para toCache o que fromCache tem em <see cref="Folders"/> e toCache ainda não tem (o que já existe fica).
    /// Sem hardlink (outro disco, sistema de arquivos sem eles), não copia as entradas, que podem ter gigas: o Alpha
    /// monta o que faltar, como antes. Grava o <see cref="Marker"/> no fim, para não repetir a cada JOGAR.
    /// </summary>
    public static Result Seed(string fromCache, string toCache, CancellationToken cancel = default)
    {
        int linked = 0, copied = 0, skipped = 0;
        var noLinks = false;
        foreach (var folder in Folders)
        {
            var src = Path.Combine(fromCache, folder);
            if (!Directory.Exists(src)) continue;
            foreach (var file in Directory.EnumerateFiles(src, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                cancel.ThrowIfCancellationRequested();
                var name = Path.GetFileName(file);
                if (name.StartsWith(".tmp", StringComparison.Ordinal)) { skipped++; continue; } // escrita pela metade
                var dst = Path.Combine(toCache, folder, Path.GetRelativePath(src, file));
                if (File.Exists(dst)) { skipped++; continue; }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    if (IsEntry(file))
                    {
                        if (noLinks || !TryLink(file, dst)) { noLinks = true; skipped++; }
                        else linked++;
                    }
                    else if (new FileInfo(file).Length <= MaxCopy) { File.Copy(file, dst); copied++; }
                    else skipped++;
                }
                catch (IOException) { skipped++; }
                catch (UnauthorizedAccessException) { skipped++; }
            }
        }
        try
        {
            Directory.CreateDirectory(toCache);
            File.WriteAllText(Path.Combine(toCache, Marker), $"{DateTimeOffset.Now:O} {fromCache} links={linked} copias={copied}\n");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return new Result(linked, copied, skipped, noLinks);
    }

    /// <summary>Uma entrada escrita uma vez só: um arquivo numa pasta de dois dígitos hexadecimais (o começo do hash).</summary>
    public static bool IsEntry(string file) =>
        Path.GetFileName(Path.GetDirectoryName(file)) is { Length: 2 } d && d.All(Uri.IsHexDigit);

    private static bool HasFiles(string dir)
    {
        try { return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(); }
        catch (Exception) { return false; }
    }

    private static bool TryLink(string existing, string link)
    {
        try
        {
            return OperatingSystem.IsWindows() ? CreateHardLinkW(link, existing, IntPtr.Zero) : LinkUnix(existing, link) == 0;
        }
        catch (Exception) { return false; } // sem a função (EntryPointNotFound, DllNotFound)
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int LinkUnix(string oldpath, string newpath);
}
