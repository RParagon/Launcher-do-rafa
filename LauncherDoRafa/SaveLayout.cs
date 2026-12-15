using System.Text;

namespace LauncherDoRafa;

/// <summary>
/// O formato exato em que os ports guardam os saves do jogo (o XGameSave deles: xgamesave.rs do larp, do Victory e de
/// todos os forks), e o conserto de um save que chegou fora dele.
///
///   saves\&lt;usuário&gt;\&lt;configuração&gt;\&lt;nome&gt;~&lt;hash&gt;\v&lt;N&gt;\{0,1,2,...,manifest}
///
/// usuário = o XUID do único jogador ("0009000000000001"); configuração = file_name(o id de configuração de serviço que
/// o jogo passa: "00000000-0000-0000-0000-00007952987a", em minúsculas, como aparece nos saves de verdade e no que o
/// próprio jogo manda para as conquistas); a pasta do save = file_name(nome) cortado em 100 + "~" + FNV-1a de 64 bits do
/// nome; o manifest = nome, nome de exibição e nome de cada blob (u32 LE de tamanho + UTF-8), e o blob i é o arquivo "i".
/// Só a versão v&lt;N&gt; mais alta e completa vale.
///
/// O port ignora, sem dizer nada, um save fora disso: debaixo de outro usuário ou de outra configuração (outra caixa de
/// letra conta como outra pasta), numa pasta cujo nome não bate com o manifest, ou no formato antigo (um arquivo por
/// blob, com .display), que ele só converte quando já está na pasta certa. Foi o relato #127 (Sherex AMD): "escolho um
/// save, ele vem, mas quando jogo não aparece nada". O launcher copiava os saves de um port para o outro como estavam.
/// Agora, depois de trazer, restaurar ou importar, <see cref="Normalize"/> reescreve cada save no formato exato (como o
/// saves.rs do launcher do Sherex AMD faz), o mais novo de cada nome, sem perder nada.
/// </summary>
public static class SaveLayout
{
    /// <summary>O único jogador (xuser::XUID, "{:016X}").</summary>
    public const string User = "0009000000000001";
    /// <summary>O id de configuração de serviço do jogo, como ele passa (minúsculas).</summary>
    public const string Scid = "00000000-0000-0000-0000-00007952987a";
    public const string ManifestFile = "manifest";
    /// <summary>XGameSaveFiles (sixmoon, SandBar, Turing, Donnie): arquivos soltos do jogo em saves\files, fora dos saves. Fica como está.</summary>
    public const string FilesFolder = "files";
    /// <summary>Saves da história (os do Carregar jogo).</summary>
    public const string StoryPrefix = "SARC";
    private const int Readable = 100;

    /// <summary>O nome do save como nome de arquivo: letras, números, - e _ ficam; qualquer outro byte vira %XX.</summary>
    public static string FileName(string name)
    {
        var sb = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(name))
        {
            if (b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9' or (byte)'-' or (byte)'_')
                sb.Append((char)b);
            else sb.Append('%').Append(b.ToString("X2"));
        }
        return sb.ToString();
    }

    private static readonly UTF8Encoding Strict = new(false, true);

    /// <summary>O nome por trás de um nome de <see cref="FileName"/>; null para outros arquivos (com ponto, % quebrado).</summary>
    public static string? Decode(string file)
    {
        if (file.Contains('.')) return null;
        var src = Encoding.UTF8.GetBytes(file);
        var bytes = new List<byte>(src.Length);
        for (var i = 0; i < src.Length; i++)
        {
            if (src[i] != (byte)'%') { bytes.Add(src[i]); continue; }
            if (i + 2 >= src.Length || !IsHex(src[i + 1]) || !IsHex(src[i + 2])) return null;
            bytes.Add(Convert.ToByte(Encoding.ASCII.GetString(src, i + 1, 2), 16));
            i += 2;
        }
        try { return Strict.GetString(bytes.ToArray()); } catch (ArgumentException) { return null; }
    }

    private static bool IsHex(byte b) => b is >= (byte)'0' and <= (byte)'9' or >= (byte)'a' and <= (byte)'f' or >= (byte)'A' and <= (byte)'F';

    /// <summary>FNV-1a de 64 bits (o hash da pasta do save).</summary>
    public static ulong Fnv(byte[] bytes)
    {
        var h = 0xcbf29ce484222325UL;
        foreach (var b in bytes) h = unchecked((h ^ b) * 0x100000001b3UL);
        return h;
    }

    /// <summary>A pasta do save de nome <paramref name="name"/>: o nome seguro (até 100), "~" e o hash do nome exato.</summary>
    public static string ContainerFolder(string name)
    {
        var readable = FileName(name);
        if (readable.Length > Readable) readable = readable[..Readable];
        return readable + "~" + Fnv(Encoding.UTF8.GetBytes(name)).ToString("x16");
    }

    /// <summary>A pasta de configuração de sempre: file_name do SCID em minúsculas.</summary>
    public static string DefaultConfig => FileName(Scid);

    public static byte[] Manifest(string name, string display, IEnumerable<string> blobs)
    {
        using var ms = new MemoryStream();
        foreach (var s in new[] { name, display }.Concat(blobs))
        {
            var b = Encoding.UTF8.GetBytes(s);
            ms.Write(BitConverter.GetBytes((uint)b.Length).AsSpan(0, 4)); // little-endian em todo PC que roda o launcher
            ms.Write(b);
        }
        return ms.ToArray();
    }

    public static List<string>? ParseManifest(byte[] bytes)
    {
        var out_ = new List<string>();
        var at = 0;
        while (at < bytes.Length)
        {
            if (bytes.Length - at < 4) return null;
            var len = BitConverter.ToUInt32(bytes, at);
            at += 4;
            if (len > (uint)(bytes.Length - at)) return null;
            try { out_.Add(Strict.GetString(bytes, at, (int)len)); } catch (ArgumentException) { return null; }
            at += (int)len;
        }
        return out_.Count >= 2 ? out_ : null;
    }

    /// <summary>O número de uma pasta de versão como o port escreve ("v1", "v2"...); null para "v01", "v0", "v1.new"...</summary>
    public static ulong? VersionNumber(string name)
    {
        if (name.Length < 2 || name[0] != 'v' || name[1] == '0') return null;
        for (var i = 1; i < name.Length; i++) if (name[i] is < '0' or > '9') return null;
        return ulong.TryParse(name.AsSpan(1), out var n) ? n : null;
    }

    /// <summary>Um save como foi achado: o nome exato, os blobs (nome e arquivo) e quando foi gravado por último.</summary>
    public sealed record Container(string Name, string Display, IReadOnlyList<(string Name, string Path)> Blobs, DateTime Modified, string Dir, ulong Version)
    {
        public bool Flat => Version == 0;
        public bool Story => Name.StartsWith(StoryPrefix, StringComparison.Ordinal);
    }

    private static DateTime Mtime(string path) { try { return File.GetLastWriteTimeUtc(path); } catch { return DateTime.MinValue; } }

    private static bool HasVersions(string dir)
    {
        try { return Directory.EnumerateDirectories(dir).Any(d => VersionNumber(Path.GetFileName(d)) is not null); }
        catch { return false; }
    }

    /// <summary>
    /// A versão completa mais nova de uma pasta de save, seja qual for o nome da pasta (<paramref name="matchFolder"/>:
    /// só a que o port leria, com o nome da pasta batendo com o manifest).
    /// </summary>
    public static Container? Versioned(string dir, bool matchFolder = false)
    {
        List<ulong> numbers;
        try { numbers = Directory.EnumerateDirectories(dir).Select(d => VersionNumber(Path.GetFileName(d))).OfType<ulong>().OrderDescending().ToList(); }
        catch { return null; }
        foreach (var n in numbers)
        {
            var version = Path.Combine(dir, "v" + n);
            byte[] bytes;
            try { bytes = File.ReadAllBytes(Path.Combine(version, ManifestFile)); } catch { continue; }
            if (ParseManifest(bytes) is not { } names || names[0].Length == 0) continue;
            // o port (Sherex 2.x, larp #528) grava a quantidade de blobs antes do manifest: se o arquivo "blobs" existe e
            // não bate, o manifest foi cortado e a versão não vale (vale a anterior)
            if (!BlobCountMatches(version, names.Count - 2)) continue;
            if (matchFolder && !string.Equals(Path.GetFileName(dir), ContainerFolder(names[0]), StringComparison.OrdinalIgnoreCase)) continue;
            var blobs = names.Skip(2).Select((b, i) => (b, Path.Combine(version, i.ToString()))).ToList();
            if (!blobs.All(b => File.Exists(b.Item2))) continue; // versão rasgada: vale a anterior
            var newest = blobs.Select(b => Mtime(b.Item2)).Append(Mtime(Path.Combine(version, ManifestFile))).Max();
            return new Container(names[0], names[1], blobs, newest, dir, n);
        }
        return null;
    }

    /// <summary>O arquivo da quantidade de blobs ("blobs", u32 LE): sem ele, vale (as versões antigas não têm).</summary>
    public const string BlobCountFile = "blobs";

    private static bool BlobCountMatches(string version, int count)
    {
        var path = Path.Combine(version, BlobCountFile);
        if (!File.Exists(path)) return true;
        try { return File.ReadAllBytes(path).AsSpan().SequenceEqual(BitConverter.GetBytes((uint)count)); }
        catch { return false; }
    }

    /// <summary>Um link ou ponto de nova análise (atalho, arquivo só na nuvem do OneDrive): o port não lê save assim.</summary>
    private static bool Linked(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; } catch { return false; }
    }

    /// <summary>Um save no formato antigo: arquivos com o nome do blob codificado e um .display, na pasta com o nome do save.</summary>
    private static Container? FlatContainer(string dir)
    {
        if (Decode(Path.GetFileName(dir)) is not { Length: > 0 } name) return null;
        List<(string Name, string Path)> blobs;
        try
        {
            blobs = Directory.EnumerateFiles(dir).Select(f => (Name: Decode(Path.GetFileName(f)), Path: f))
                .Where(b => b.Name is not null).Select(b => (b.Name!, b.Path)).OrderBy(b => b.Item1, StringComparer.Ordinal).ToList();
        }
        catch { return null; }
        if (blobs.Count == 0) return null;
        string display;
        try { display = File.Exists(Path.Combine(dir, ".display")) ? File.ReadAllText(Path.Combine(dir, ".display")) : ""; } catch { display = ""; }
        return new Container(name, display, blobs, blobs.Max(b => Mtime(b.Path)), dir, 0);
    }

    /// <summary>
    /// Todos os saves dentro de uma pasta "saves", debaixo de qualquer usuário ou configuração (até 4 níveis), no formato
    /// de versões ou no antigo. Pode ter o mesmo nome mais de uma vez (veja <see cref="Containers"/>).
    /// </summary>
    public static List<Container> Scan(string saves)
    {
        var found = new List<Container>();
        void Visit(string dir, int depth)
        {
            IEnumerable<string> subs;
            try { subs = Directory.EnumerateDirectories(dir).ToList(); } catch { return; }
            foreach (var path in subs)
            {
                var name = Path.GetFileName(path);
                if (name.EndsWith(".gone", StringComparison.Ordinal) || name.EndsWith(".new", StringComparison.Ordinal) || name.StartsWith('.')) continue;
                if (depth == 1 && name.Equals(FilesFolder, StringComparison.OrdinalIgnoreCase)) continue; // XGameSaveFiles
                if (HasVersions(path))
                {
                    // uma pasta de save (mesmo com todas as versões rasgadas): nunca é olhada por dentro como formato antigo
                    if (Versioned(path) is { } c) found.Add(c);
                }
                else if (depth >= 3 && !name.Contains('~') && FlatContainer(path) is { } flat) found.Add(flat);
                else if (depth < 4) Visit(path, depth + 1);
            }
        }
        if (Directory.Exists(saves)) Visit(saves, 1);
        return found;
    }

    /// <summary>Os saves de uma pasta "saves", o mais novo de cada nome (no empate, o que já está no lugar certo).</summary>
    public static List<Container> Containers(string saves) => Newest(Scan(saves), saves, null);

    private static List<Container> Newest(List<Container> all, string saves, string? config) =>
        all.GroupBy(c => c.Name, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(c => c.Modified)
                .ThenByDescending(c => config is not null && IsCanonical(c, saves, config))
                .ThenByDescending(c => c.Version).First())
            .OrderBy(c => c.Name, StringComparer.Ordinal).ToList();

    private static bool IsCanonical(Container c, string saves, string config) =>
        !c.Flat
        && string.Equals(Path.GetFileName(c.Dir), ContainerFolder(c.Name), StringComparison.Ordinal)
        && SamePath(Path.GetDirectoryName(c.Dir), Path.Combine(saves, User, config))
        && !Linked(c.Dir) && !c.Blobs.Any(b => Linked(b.Path)) && !Linked(Path.Combine(c.Dir, "v" + c.Version, ManifestFile));

    private static bool SamePath(string? a, string? b) =>
        a is not null && b is not null && string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.Ordinal);

    /// <summary>Os saves que o port lê de verdade: na pasta do usuário, cada um na pasta com o nome que bate com o manifest.</summary>
    public static List<(string Config, Container Container)> ReadableByPort(string saves)
    {
        var list = new List<(string, Container)>();
        var user = Path.Combine(saves, User);
        if (!Directory.Exists(user)) return list;
        try
        {
            foreach (var cfg in Directory.EnumerateDirectories(user))
                foreach (var dir in Directory.EnumerateDirectories(cfg))
                    if (Path.GetFileName(dir).Contains('~') && Versioned(dir, matchFolder: true) is { } c)
                        list.Add((Path.GetFileName(cfg), c));
        }
        catch { /* sem acesso */ }
        return list;
    }

    /// <summary>A pasta de configuração que o port já usa aqui: a única com saves que ele mesmo escreveu. null = nenhuma ou mais de uma.</summary>
    public static string? ConfigFolderOf(string saves)
    {
        var configs = ReadableByPort(saves).Select(r => r.Config).Distinct(StringComparer.Ordinal).ToList();
        return configs.Count == 1 ? configs[0] : null;
    }

    /// <summary>A pasta já tem pelo menos um save no formato exato? (para os ports cujo código não deu para conferir)</summary>
    public static bool UsesLayout(string saves) => ReadableByPort(saves).Count > 0;

    /// <summary>Quando a pessoa salvou por último (o save mais novo de qualquer nome); null = nenhum save de verdade.</summary>
    public static DateTime? LastSaved(string saves)
    {
        var all = Scan(saves);
        return all.Count == 0 ? null : all.Max(c => c.Modified).ToLocalTime();
    }

    /// <summary>
    /// Como cada port guarda os saves. Always: o código dele foi conferido e usa este formato. IfAlreadyUsed: não deu para
    /// conferir (sem o código aqui): só mexe se os saves que ele já tem estão neste formato. Never: não mexe.
    /// </summary>
    public enum Policy { Never, IfAlreadyUsed, Always }

    /// <summary>
    /// Conferidos no código (xgamesave.rs igual em todos): a família do larp (larp, larp AMD, iceboerg, DILIH, VODKA,
    /// Clancy, Sherex AMD, Port Gellhorn, 4 Players Co-op, sixmoon 3, Donnie Alpha), MiniXS (refeito sobre o larp),
    /// larp-xmem, e a do Victory: Victory NVIDIA, Donnie (NVIDIA e AMD), sixmoon, ReVIctory, Old Wolf (victory-rx580),
    /// Bogdy, SandBar, Turing e Leila (o share.rs dele lê e escreve este formato). Os outros (XEN, VIctory AMD/jaxe,
    /// jaxe NVIDIA, cool_fox, foxhound, mandy, ScarlettPort, Darner, Belobug, Whiplash, VIctory xmem) são da família do
    /// Victory também, mas sem o código à mão: só quando os saves deles já estão no formato.
    /// </summary>
    public static Policy PolicyFor(string port) => port switch
    {
        _ when Larp.Is(port) => Policy.Always,
        MiniVi.Key or LarpXmem.Key or Donnie.Key or Donnie.AmdKey or "sixmoon" or "revictory" or OldWolf.Key or Bogdy.Key
            or SandBar.Key or Turing.Key or Leila.Key or "nvidia" => Policy.Always,
        _ => Policy.IfAlreadyUsed,
    };

    /// <summary>
    /// No JOGAR (com o jogo fechado): os saves da pasta que o jogo vai ler, no formato exato dele. Um save copiado à mão
    /// ou trazido por fora do launcher aparecia em SAVES (que lê qualquer formato) e não no "Carregar jogo" (Discord,
    /// 15/12, Port Gellhorn). Só nos ports conferidos (<see cref="Policy.Always"/>); a configuração que o port já usa fica.
    ///
    /// <paramref name="others"/>: outras pastas onde o save da pessoa pode ter ido parar e que o jogo NÃO lê (cada uma com
    /// "saves" dentro): a do outro id do jogo (data\7952987A x data\00000000: o programa de saves do Sherex grava sempre
    /// em 7952987A, e o jogo sem o MicrosoftGame.config lê 00000000), a escolhida em ALTERAR, a pasta padrão do port
    /// quando a pessoa mudou a pasta dele em PASTAS. Discord, 16/12 (Sherex): "fiz o backup tudo certinho, mas o save não
    /// abre". Uma delas só entra se tem save mais novo que o último da pasta do jogo (alguém pôs ali depois da última
    /// partida); aí o mais novo de cada nome vem para a pasta do jogo, e a outra fica como está.
    /// null = não mexeu (sem saves, outro port, ou não deu).
    /// </summary>
    public static Result? FixForPlay(string port, string? folder, IEnumerable<string?>? others = null)
    {
        if (PolicyFor(port) != Policy.Always || string.IsNullOrWhiteSpace(folder)) return null;
        var saves = Path.Combine(folder, "saves");
        var mine = Scan(saves);
        var newest = mine.Count == 0 ? DateTime.MinValue : mine.Max(c => c.Modified);
        var pulled = new List<string>();
        foreach (var other in (others ?? []).OfType<string>().Select(o => Path.Combine(o, "saves")).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (SamePathIgnoreCase(other, saves) || pulled.Any(p => SamePathIgnoreCase(p, other))) continue;
            var theirs = Scan(other);
            if (theirs.Count > 0 && theirs.Max(c => c.Modified) > newest) pulled.Add(other);
        }
        if (mine.Count == 0 && pulled.Count == 0) return null;
        try
        {
            var config = ConfigFolderOf(saves);
            var result = Normalize(saves, config, pulled);
            return result with { From = pulled.Count > 0 && result.Changed ? pulled : [] };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool SamePathIgnoreCase(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    /// <summary>O resultado de <see cref="Normalize"/>: quantos saves o port lê agora, quantos da história, e se mudou algo.</summary>
    public sealed record Result(string Config, int Containers, int Story, bool Changed)
    {
        /// <summary>As pastas de fora de onde veio save (no <see cref="FixForPlay"/>); vazio = nenhuma.</summary>
        public IReadOnlyList<string> From { get; init; } = [];
    }

    /// <summary>Os saves que o port lê numa configuração.</summary>
    public static Result Summary(string saves, string config, bool changed = false)
    {
        var mine = ReadableByPort(saves).Where(r => r.Config == config).Select(r => r.Container).ToList();
        return new Result(config, mine.Count, mine.Count(c => c.Story), changed);
    }

    /// <summary>
    /// Reescreve a pasta "saves" no formato exato: cada save (o mais novo de cada nome, achado em qualquer usuário,
    /// configuração ou formato) como v1 em saves\&lt;usuário&gt;\&lt;configuração&gt;\&lt;nome&gt;~&lt;hash&gt;. saves\files fica igual.
    /// A pasta nova é montada ao lado, conferida byte a byte e só então trocada pela velha; se algo falha, a velha fica
    /// como estava. Já estando tudo no formato, não mexe em nada.
    /// </summary>
    /// <param name="config">A pasta de configuração que o port já usa (<see cref="ConfigFolderOf"/> de antes); null = a de sempre.</param>
    /// <param name="extra">Outras pastas "saves" de onde também vem save (o mais novo de cada nome ganha); elas não mudam.</param>
    public static Result Normalize(string saves, string? config = null, IEnumerable<string>? extra = null)
    {
        config ??= DefaultConfig;
        var full = Path.GetFullPath(saves).TrimEnd('\\', '/');
        var staged = full + ".ldr-novo";
        var old = full + ".ldr-antigo";
        // uma troca que parou no meio (o PC desligou entre as duas mudanças de nome): a pasta velha volta antes de tudo
        if (!Directory.Exists(full) && Directory.Exists(old)) Directory.Move(old, full);
        var all = Scan(saves);
        foreach (var more in extra ?? []) all.AddRange(Scan(more));
        if (all.Count > 0) Directory.CreateDirectory(full);
        if (all.Count == 0) return Summary(saves, config);
        var best = Newest(all, saves, config);
        if (all.Count == best.Count && best.All(c => IsCanonical(c, saves, config))) return Summary(saves, config);

        // sobras de uma vez anterior: a "antigo" só fica depois de a nova estar no lugar (o conteúdo dela já está lá)
        foreach (var leftover in new[] { staged, old })
            if (Directory.Exists(leftover)) Directory.Delete(leftover, recursive: true);
        try
        {
            Directory.CreateDirectory(staged);
            var files = Path.Combine(full, FilesFolder);
            if (Directory.Exists(files)) CopyDir(files, Path.Combine(staged, FilesFolder));
            var root = Path.Combine(staged, User, config);
            foreach (var c in best)
            {
                var version = Path.Combine(root, ContainerFolder(c.Name), "v1");
                Directory.CreateDirectory(version);
                for (var i = 0; i < c.Blobs.Count; i++)
                {
                    var to = Path.Combine(version, i.ToString());
                    File.Copy(c.Blobs[i].Path, to);
                    File.SetLastWriteTimeUtc(to, Mtime(c.Blobs[i].Path));
                }
                var manifest = Path.Combine(version, ManifestFile);
                File.WriteAllBytes(manifest, Manifest(c.Name, c.Display, c.Blobs.Select(b => b.Name)));
                File.SetLastWriteTimeUtc(manifest, c.Modified);
            }
            Verify(best, staged, config);
        }
        catch
        {
            try { Directory.Delete(staged, recursive: true); } catch { /* fica para a próxima */ }
            throw;
        }

        try { Directory.Move(full, old); }
        catch
        {
            // a pasta está em uso (o jogo, o Explorer): nada mudou
            try { Directory.Delete(staged, recursive: true); } catch { /* fica para a próxima */ }
            throw;
        }
        try { Directory.Move(staged, full); }
        catch
        {
            Directory.Move(old, full);
            try { Directory.Delete(staged, recursive: true); } catch { /* fica para a próxima */ }
            throw;
        }
        try { Directory.Delete(old, recursive: true); } catch { /* o conteúdo já está na pasta nova */ }
        return Summary(saves, config, changed: true);
    }

    /// <summary>A pasta nova tem cada save, com os mesmos bytes, lido como o port leria.</summary>
    private static void Verify(List<Container> want, string staged, string config)
    {
        var got = ReadableByPort(staged).Where(r => r.Config == config).ToDictionary(r => r.Container.Name, r => r.Container, StringComparer.Ordinal);
        if (got.Count != want.Count || Scan(staged).Count != want.Count) throw new IOException("save layout: the new folder does not have every save");
        foreach (var c in want)
        {
            if (!got.TryGetValue(c.Name, out var n) || n.Display != c.Display || n.Blobs.Count != c.Blobs.Count)
                throw new IOException("save layout: " + c.Name + " did not come over whole");
            for (var i = 0; i < c.Blobs.Count; i++)
                if (n.Blobs[i].Name != c.Blobs[i].Name || !File.ReadAllBytes(n.Blobs[i].Path).AsSpan().SequenceEqual(File.ReadAllBytes(c.Blobs[i].Path)))
                    throw new IOException("save layout: " + c.Name + " did not come over whole");
        }
    }

    private static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, d)));
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(to, Path.GetRelativePath(from, f));
            File.Copy(f, dest, overwrite: true);
            File.SetLastWriteTimeUtc(dest, Mtime(f));
        }
    }
}
