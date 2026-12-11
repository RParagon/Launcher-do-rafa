using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// truekeys (FiveNine/truekeys, MIT): mouse e teclado de verdade, com as teclas mandando as ações do próprio jogo em vez de
/// fingir um controle, e as teclas nos avisos da tela.
///
/// É uma DLL no lugar da amd_fidelityfx_loader_xbox.dll da pasta do JOGO (a original vira ..._original.dll e continua
/// fazendo o trabalho dela), então vale para todo port que carrega as DLLs que vêm ao lado do jogo. O XEN, o Donnie AMD,
/// o OldWolf e o ReVIctory têm a própria versão dessa DLL e nunca abrem a da pasta: neles o truekeys não tem efeito.
///
/// Como a pasta do jogo é a mesma para todos os ports, o launcher acerta a DLL a cada JOGAR: põe nos ports da lista e
/// devolve a original nos outros. Enquanto está ligado ele ignora o controle (host_pad = ignore no truekeys.ini), por isso
/// no modo "auto" fica de fora quando há um controle conectado.
///
/// Quem põe é o instalador do autor (--install pasta), que confere a versão do jogo e atualiza o truekeys.ini sem perder
/// as teclas da pessoa. Quem tira é o launcher, para sempre dar para voltar, mesmo sem o instalador.
/// </summary>
public static class TrueKeys
{
    public const string Owner = "FiveNine", Repo = "truekeys";
    public const string Page = $"https://github.com/{Owner}/{Repo}";
    public const string ControlMap = "https://fivenine.github.io/truekeys/";
    public const string Auto = "auto", Always = "always";

    public const string Loader = "amd_fidelityfx_loader_xbox.dll";
    public const string Original = "amd_fidelityfx_loader_xbox_original.dll";
    public const string Icons = "input_icons_truekeys.gfx";
    public const string Ini = "truekeys.ini";
    private const string Installer = "truekeys-installer.exe", Dll = "truekeys.dll";
    /// <summary>O nome que só a DLL do truekeys tem dentro (o mesmo que o instalador dele procura).</summary>
    private static readonly byte[] Mark = Encoding.ASCII.GetBytes("truekeys_dll_main");
    /// <summary>O SHA-256 da DLL do jogo (os testes põem o de um arquivo de mentira).</summary>
    public static string GameLoaderSha { get; set; } = GameHashCheck.Files.Single(f => f.Name == Loader).Sha256;

    public static string Dir => Path.Combine(Settings.Dir, "truekeys");

    /// <summary>Os ports que carregam a DLL da pasta do jogo e entregam o mouse (conferido no código de cada um).</summary>
    public static readonly string[] Ports =
        [Larp.Key, Larp.AmdKey, Larp.IceKey, Larp.DilihKey, Larp.AlphaKey, Larp.AlphaAmdKey, MiniVi.Key, Bogdy.Key, Whiplash.NvidiaKey, Whiplash.AmdKey, "nvidia", "sixmoon", Donnie.Key, Darner.Key, Turing.Key, Leila.Key,
         Larp.VodkaKey, Larp.Sixmoon3Key, "vamd", JaxeNvidia.Key, SandBar.Key, OldWolf.Key, "xmem", "foxhound", "revictory"];

    /// <summary>O Whiplash só na v2 (a que o autor testou).</summary>
    public static bool Supported(string port, bool whiplashV2) => Ports.Contains(port) && (!Whiplash.IsWhiplash(port) || whiplashV2);

    /// <summary>O que cada port precisa para o mouse chegar ao truekeys e, onde dá, para não desenhar as teclas dele por cima.</summary>
    public static (string Name, string Value)[] Env(string port) => port switch
    {
        Larp.Key or Larp.AmdKey or Larp.IceKey or Larp.DilihKey or Larp.AlphaKey or Larp.AlphaAmdKey or MiniVi.Key => [("LARP_CONTROLS", "mnk"), ("LARP_PROMPTS", "xbox")],
        // o VODKA lê o LARP_MNK. Da v0.5.3 em diante ele lê o mouse numa thread própria (RIDEV_INPUTSINK), que tira o
        // WM_INPUT da janela do jogo, e é dali que o truekeys lê: a câmera não virava com o mouse (report #98, 11/12)
        Larp.VodkaKey => [("LARP_CONTROLS", "mnk"), ("LARP_MNK", "1"), ("LARP_PROMPTS", "xbox"), ("LARP_MOUSE_RAW_THREAD", "0")],
        Larp.Sixmoon3Key => [("SIXMOON_CONTROLS", "mnk"), ("SIXMOON_PROMPTS", "xbox")], // as do larp, com o nome do sixmoon
        "vamd" or JaxeNvidia.Key => [("JAXE_CONTROLS", "mnk"), ("JAXE_MNK", "1"), ("JAXE_PROMPTS", "xbox")],
        SandBar.Key or OldWolf.Key or "xmem" or "foxhound" or "revictory" => [("VICTORY_MNK", "1"), ("VICTORY_PROMPTS", "xbox")],
        Bogdy.Key => [("BOGDY_CONTROLS", "mnk"), ("BOGDY_PROMPTS", "xbox")],
        "nvidia" or Turing.Key => [("VICTORY_MNK", "1"), ("VICTORY_PROMPTS", "xbox")],
        "sixmoon" => [("SIXMOON_MNK", "1"), ("SIXMOON_PROMPTS", "xbox")],
        Donnie.Key => [("DONNIE_MNK", "1"), ("DONNIE_PROMPTS", "xbox")],
        Darner.Key => [("DARNER_MNK", "1"), ("DARNER_PROMPTS", "xbox")],
        Leila.Key => [("LEILA_MNK", "1"), ("LEILA_PROMPTS", "xbox"), ("VICTORY_MNK", "1")],
        _ => [],
    };

    // ------------------------------------------------------------------ a pasta do jogo

    /// <summary>A DLL do truekeys está no lugar da do jogo?</summary>
    public static bool InGame(string game) => IsTrueKeys(Path.Combine(game, Loader));

    private static bool IsTrueKeys(string path) => File.Exists(path) && File.ReadAllBytes(path).AsSpan().IndexOf(Mark) >= 0;

    /// <summary>Está no jogo e é a versão baixada.</summary>
    private static bool UpToDate(string game, string dir) =>
        InGame(game) && File.Exists(Path.Combine(game, Icons)) && File.Exists(Path.Combine(game, Ini))
        && OriginalKept(game) && Sha(Path.Combine(game, Loader)) == Sha(Path.Combine(dir, Dll));

    private static bool OriginalKept(string game) =>
        File.Exists(Path.Combine(game, Original)) && Sha(Path.Combine(game, Original)).Equals(GameLoaderSha, StringComparison.OrdinalIgnoreCase);

    public static bool Downloaded(string? dir = null) => File.Exists(Path.Combine(dir ?? Dir, Installer)) && File.Exists(Path.Combine(dir ?? Dir, Dll));

    /// <summary>Põe o truekeys no jogo (ou atualiza), pelo instalador do autor. Já em dia, não faz nada.</summary>
    public static async Task PutAsync(string game, string? dir = null, Func<string, string, Task<(int Code, string Output)>>? run = null)
    {
        dir ??= Dir;
        if (!Downloaded(dir))
        {
            Restore(game); // sem o instalador não dá para saber se o que está lá está inteiro
            throw new IOException(Tr.T("Faltam arquivos do truekeys (o antivírus pode ter tirado). Desligue e ligue de novo na página MODS."));
        }
        if (UpToDate(game, dir)) return;
        var (code, output) = await (run ?? RunInstallerAsync)(Path.Combine(dir, Installer), game);
        if (code == 0 && UpToDate(game, dir)) return;
        // pela metade (o antivírus tirou a DLL logo depois, por exemplo): o jogo não abre sem ela
        Restore(game);
        throw new IOException(output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("error:", StringComparison.Ordinal))
                              ?? Tr.T("O instalador do truekeys não terminou (o antivírus pode ter bloqueado)."));
    }

    private static async Task<(int, string)> RunInstallerAsync(string exe, string game)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        psi.ArgumentList.Add("--install");
        psi.ArgumentList.Add(Path.GetFullPath(game));
        using var p = Process.Start(psi) ?? throw new IOException(psi.FileName);
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        // lê o .exe do jogo inteiro (115 MB) para conferir a versão: num HD lento demora um pouco
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try { await p.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); await p.WaitForExitAsync(); } catch { /* já fechou */ }
            return (-1, "");
        }
        return (p.ExitCode, await output + "\n" + await error);
    }

    /// <summary>
    /// Devolve a DLL do jogo. O truekeys.ini (as teclas da pessoa) fica. Sem a original guardada, não mexe: o jogo precisa
    /// de uma das duas para abrir.
    /// </summary>
    public static void Restore(string game)
    {
        var loader = Path.Combine(game, Loader);
        if (File.Exists(loader) && !IsTrueKeys(loader)) return; // já é a do jogo (ou de outro mod): nada a fazer
        if (!OriginalKept(game))
        {
            if (!File.Exists(loader) && !File.Exists(Path.Combine(game, Original))) return;
            throw new IOException(Tr.F("A {0} original do jogo não está guardada: copie esse arquivo de novo do seu dump.", Loader));
        }
        File.Move(Path.Combine(game, Original), loader, overwrite: true);
        File.Delete(Path.Combine(game, Icons));
    }

    // ------------------------------------------------------------------ baixar

    public static async Task<(string Tag, ReleaseAsset Asset)?> LatestAsync(CancellationToken ct)
    {
        if (await GitHub.LatestFromPagesAsync(Owner, Repo, "v", ct) is not { } rel) return null;
        var asset = rel.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, @"^truekeys-.+-windows\.zip$", RegexOptions.IgnoreCase));
        return asset is null ? null : (rel.Tag, asset);
    }

    /// <summary>Baixa a versão mais nova do GitHub do autor, com o SHA-256 conferido. Devolve a versão.</summary>
    public static async Task<string> DownloadAsync(CancellationToken ct, string? dir = null)
    {
        var (tag, asset) = await LatestAsync(ct) ?? throw new IOException(Tr.F("Não deu para achar o {0} no GitHub do autor. Confira a internet e tente de novo.", "truekeys"));
        if (asset.Sha256 is not { Length: 64 }) throw new IOException(Tr.F("O GitHub não informou a assinatura (SHA-256) do {0}: não instalei. Tente mais tarde.", "truekeys"));
        Directory.CreateDirectory(GitHub.PartialDir);
        var zip = Path.Combine(GitHub.PartialDir, asset.Name);
        try
        {
            await GitHub.DownloadAsync(asset, zip, null, ct);
            await Task.Run(() => Unpack(zip, dir ?? Dir), ct);
            return tag;
        }
        finally { try { File.Delete(zip); } catch { /* fica para a limpeza */ } }
    }

    /// <summary>Só os arquivos que interessam do zip, trocados de uma vez (nunca o instalador de uma versão com a DLL de outra).</summary>
    public static void Unpack(string zipPath, string dir)
    {
        var temp = dir + ".novo";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);
        try
        {
            using (var zip = ZipFile.OpenRead(zipPath))
                foreach (var name in new[] { Installer, Dll, "LICENSE.txt" })
                    zip.Entries.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.ExtractToFile(Path.Combine(temp, name));
            foreach (var need in new[] { Installer, Dll })
                if (!File.Exists(Path.Combine(temp, need))) throw new InvalidDataException(Tr.F("O pacote do {0} mudou de formato (faltou {1}): não instalei nada.", "truekeys", need));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(temp, dir);
        }
        finally { try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { /* só temporários */ } }
    }

    private static string Sha(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }
}
