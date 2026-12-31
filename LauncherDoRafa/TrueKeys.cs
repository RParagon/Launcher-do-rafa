using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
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
/// devolve a original nos outros. E só durante a partida: quando o jogo fecha (ou o launcher abre sem jogo rodando), a
/// DLL do jogo volta para o lugar. Antes a troca ficava para sempre, e quem olhava a pasta (ou a copiava, ou abria um
/// port por fora do launcher) achava que o launcher tinha corrompido o arquivo do jogo (Discord, 14/12/2026). Enquanto está ligado ele ignora o controle (host_pad = ignore no truekeys.ini), por isso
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
    /// <summary>O instalador do autor: na v0.6.0 (17/12) o truekeys-installer.exe do pacote passou a se chamar truekeys.exe (os mesmos comandos). Aqui fica sempre com o primeiro nome.</summary>
    private const string Installer = "truekeys-installer.exe", NewInstaller = "truekeys.exe", Dll = "truekeys.dll";
    /// <summary>O nome que só a DLL do truekeys tem dentro (o mesmo que o instalador dele procura).</summary>
    private static readonly byte[] Mark = Encoding.ASCII.GetBytes("truekeys_dll_main");
    /// <summary>O SHA-256 da DLL do jogo (os testes põem o de um arquivo de mentira).</summary>
    public static string GameLoaderSha { get; set; } = GameHashCheck.Files.Single(f => f.Name == Loader).Sha256;

    public static string Dir => Path.Combine(Settings.Dir, "truekeys");

    /// <summary>
    /// Os ports que carregam a DLL da pasta do jogo e entregam o mouse (conferido no código de cada um). ReVIve: o
    /// vx_loader::load_title_dlls mapeia as DLLs da pasta do jogo e roda o DllMain delas (apps/victory/src/run.rs).
    /// </summary>
    public static readonly string[] Ports =
        [Larp.Key, Larp.AmdKey, Larp.IceKey, Larp.DilihKey, Larp.AlphaKey, Larp.AlphaAmdKey, MiniVi.Key, Bogdy.Key, Whiplash.NvidiaKey, Whiplash.AmdKey, "nvidia", "sixmoon", Donnie.Key, Darner.Key, Turing.Key, Leila.Key,
         Larp.VodkaKey, Larp.Sixmoon3Key, "vamd", JaxeNvidia.Key, SandBar.Key, OldWolf.Key, "xmem", "foxhound", "revictory", Revive.Key,
         // 13/12: os que chegaram depois do truekeys e ficaram sem (a tela TECLAS deles abria vazia). O Sherex é o motor do
         // VODKA; o Gellhorn, o larp AMD com um patch; o Clancy, o larp do iceboerg renomeado: as mesmas variáveis deles.
         // O 4 Players Co-op fica de fora: o truekeys ignora o controle, e o co-op precisa de um controle por jogador.
         Larp.SherexKey, Larp.RadeonCityKey, Larp.WhiskeyKey, Larp.VodkaContKey, Larp.TequilaKey, Larp.VodkaRdnaKey, Larp.KovakKey, Larp.GellhornKey, Larp.ClancyKey,
         // o Yotikz (15/12): mapeia as DLLs da pasta do jogo e roda o DllMain delas (yotikz-loader load_title_dlls e o
         // LateDlls do apps/yotikz/src/run.rs), não troca as teclas na tela, e o mouse o truekeys lê na thread dele
         // (RIDEV_INPUTSINK, camera.rs do truekeys): o Yotikz só registra o mouse com o teclado e mouse dele ligado
         Larp.YotikzKey];

    /// <summary>O Whiplash só na v2 (a que o autor testou).</summary>
    public static bool Supported(string port, bool whiplashV2) => Ports.Contains(port) && (!Whiplash.IsWhiplash(port) || whiplashV2);

    /// <summary>
    /// O que cada port precisa para o mouse chegar ao truekeys e, onde dá, para não desenhar as teclas dele por cima.
    /// <paramref name="tag"/>: a versão do truekeys posta no jogo. No motor do VODKA, o modo de teclado dele só sai com um
    /// truekeys que entende o VODKA (veja <see cref="KnowsVodka"/>); sem a versão, vale a regra de agora.
    /// </summary>
    public static (string Name, string Value)[] Env(string port, string? tag = null) =>
        // o Project Kovak é o VODKA com as variáveis KOVAK_* (não lê nenhuma LARP_*): as mesmas, com o nome dele
        port == Larp.KovakKey ? [.. EnvOf(port, tag).Select(e => (e.Name.StartsWith("LARP_", StringComparison.Ordinal) ? Larp.KovakPort.Var(e.Name["LARP_".Length..]) : e.Name, e.Value))]
        : EnvOf(port, tag);

    private static (string Name, string Value)[] EnvOf(string port, string? tag) =>
        UsesVodkaEngine(port) ? (tag is null || KnowsVodka(tag) ? VodkaEnv : VodkaOldEnv) : port switch
    {
        Larp.Key or Larp.AmdKey or Larp.IceKey or Larp.DilihKey or Larp.AlphaKey or Larp.AlphaAmdKey or MiniVi.Key or Larp.GellhornKey or Larp.ClancyKey => [("LARP_CONTROLS", "mnk"), ("LARP_PROMPTS", "xbox")],
        Larp.Sixmoon3Key => [("SIXMOON_CONTROLS", "mnk"), ("SIXMOON_PROMPTS", "xbox")], // as do larp, com o nome do sixmoon
        "vamd" or JaxeNvidia.Key => [("JAXE_CONTROLS", "mnk"), ("JAXE_MNK", "1"), ("JAXE_PROMPTS", "xbox")],
        SandBar.Key or OldWolf.Key or "xmem" or "foxhound" or "revictory" => [("VICTORY_MNK", "1"), ("VICTORY_PROMPTS", "xbox")],
        // o teclado e mouse do próprio Bogdy (bindings.ini, gameinput/mnk.rs e native_actions.rs) liga sozinho e mexe na
        // mesma atualização de controles do jogo que o truekeys: com os dois, mirar e atirar no mouse não chegavam ao jogo
        // (reports #197, #217 e o do draaX no Discord, 18/12, na v2.6.0). Com o truekeys, o do Bogdy sai (BOGDY_MNK=0
        // desliga o mnk e as native actions juntos); sem o truekeys, fica o dele, como sempre
        Bogdy.Key => [("BOGDY_CONTROLS", "mnk"), ("BOGDY_PROMPTS", "xbox"), ("BOGDY_MNK", "0")],
        "nvidia" or Turing.Key => [("VICTORY_MNK", "1"), ("VICTORY_PROMPTS", "xbox")],
        "sixmoon" => [("SIXMOON_MNK", "1"), ("SIXMOON_PROMPTS", "xbox")],
        Donnie.Key => [("DONNIE_MNK", "1"), ("DONNIE_PROMPTS", "xbox")],
        Darner.Key => [("DARNER_MNK", "1"), ("DARNER_PROMPTS", "xbox")],
        Leila.Key => [("LEILA_MNK", "1"), ("LEILA_PROMPTS", "xbox"), ("VICTORY_MNK", "1")],
        // o teclado e mouse do Yotikz (o do Darner: controle de mentira, mira 1:1, cursor nos menus) mexe nos mesmos lugares
        // que o truekeys, como o do VODKA. Ele só liga com o YOTIKZ_MNK_BINDINGS (mnk.rs: sem a variável, desligado):
        // vazio aqui = a variável sai do ambiente (ApplyExtraEnv)
        Larp.YotikzKey => [("YOTIKZ_MNK_BINDINGS", "")],
        _ => [],
    };

    /// <summary>
    /// O port roda o motor do VODKA (o vodka.exe): o VODKA e o Sherex hoje, e qualquer port novo feito sobre ele. A regra
    /// vale pelo motor, não pelo nome: um port novo do VODKA já nasce com o modo de teclado dele desligado com o truekeys.
    /// </summary>
    public static bool UsesVodkaEngine(string port) => Larp.Is(port) && Larp.Of(port) is { Vodka: true } or { Sherex: true }; // o Whiskey é o VODKA com outro nome (whiskey.exe)

    /// <summary>
    /// As do motor do VODKA com o truekeys. O teclado e mouse próprio do VODKA (um controle de mentira a partir das
    /// teclas, o clique esquerdo no gatilho direito, ações nativas) mexe nos mesmos lugares do jogo que o truekeys, e os
    /// dois brigam: com o truekeys ele tem que ficar desligado (README e crates/controls/src/vodka.rs do truekeys). Era
    /// LARP_MNK=1, que forçava ligado: mirar e atirar não funcionavam (Discord, 13/12). LARP_MNK=0 desliga só nesta
    /// abertura (o VODKA lê antes do bindings.ini), sem mexer no arquivo dele. E da v0.5.3 em diante ele lê o mouse numa
    /// thread própria (RIDEV_INPUTSINK), que tira o WM_INPUT da janela do jogo, de onde o truekeys lê: a câmera não virava
    /// (report #98, 11/12); o launcher do VODKA faz o mesmo ao achar o truekeys (LARP_MOUSE_RAW_THREAD=0).
    /// Os outros ports não têm um modo assim: o do larp e o dos VIctory só fazem um controle a partir das teclas, que o
    /// truekeys ignora (host_pad = ignore), e a câmera direta do larp ele contorna sozinho (camera.rs dele).
    /// </summary>
    public static readonly (string Name, string Value)[] VodkaEnv =
        [("LARP_CONTROLS", "mnk"), ("LARP_MNK", "0"), ("LARP_PROMPTS", "xbox"), ("LARP_MOUSE_RAW_THREAD", "0")];

    /// <summary>
    /// O motor do VODKA com um truekeys antigo (antes da 0.4.2): sem o LARP_MNK=0. Esses ainda não sabiam fazer tudo
    /// sozinhos no VODKA (o teclado solto pelo jogo só volta na 0.4.4, o cursor some na 0.4.3), e com o modo do VODKA
    /// desligado a pessoa ficava sem teclado nenhum: WASD sem andar, o F10 com tudo "(off)" (Discord e report #145,
    /// 13/12, todos com o truekeys baixado dias antes). Assim o VODKA decide pelo bindings.ini dele, como antes da v4.5.3.
    /// </summary>
    public static readonly (string Name, string Value)[] VodkaOldEnv =
        [("LARP_CONTROLS", "mnk"), ("LARP_PROMPTS", "xbox"), ("LARP_MOUSE_RAW_THREAD", "0")];

    /// <summary>A primeira versão do truekeys que conta com o modo do VODKA desligado (a opção do VODKA, a leitura do LARP_MNK=0).</summary>
    public static readonly Version FirstForVodka = new(0, 4, 2);

    /// <summary>Esta versão do truekeys (ex.: "v0.4.4") já entende o VODKA? Sem dar para ler, não.</summary>
    public static bool KnowsVodka(string tag) => ParseTag(tag) is { } v && v >= FirstForVodka;

    /// <summary>"v0.4.4" -> 0.4.4 (o que vem depois de um "-", como "-rc.1", fica de fora).</summary>
    public static Version? ParseTag(string? tag)
    {
        var t = (tag ?? "").Trim().TrimStart('v', 'V').Split('-', '+')[0];
        return Version.TryParse(t.Contains('.') ? t : t + ".0", out var v) ? v : null;
    }

    /// <summary>A versão <paramref name="latest"/> é mais nova que a <paramref name="current"/>? (Sem dar para ler, só se forem diferentes.)</summary>
    public static bool IsNewer(string? latest, string? current) =>
        latest is { Length: > 0 } && (ParseTag(latest) is { } l && ParseTag(current) is { } c ? l > c : latest != current);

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

    /// <summary>
    /// Põe o truekeys no jogo (ou atualiza), pelo instalador do autor. Já em dia, não faz nada. <paramref name="verified"/>:
    /// o SHA-256 da truekeys.dll que o instalador já pôs e conferiu nesta pasta (<see cref="DllSha"/>); com ele, a mesma DLL
    /// volta sem rodar o instalador de novo (que lê o jogo inteiro).
    /// </summary>
    public static async Task PutAsync(string game, string? dir = null, Func<string, string, Task<(int Code, string Output)>>? run = null, string? verified = null)
    {
        dir ??= Dir;
        RepairLoader(game); // uma DLL estragada no lugar: a original volta antes de o truekeys entrar
        if (!Downloaded(dir))
        {
            Restore(game); // sem o instalador não dá para saber se o que está lá está inteiro
            throw new IOException(Tr.T("Faltam arquivos do truekeys (o antivírus pode ter tirado). Desligue e ligue de novo na página MODS."));
        }
        if (UpToDate(game, dir)) return;
        if (verified is { Length: 64 } && QuickPut(game, dir, verified)) return;
        var (code, output) = await (run ?? RunInstallerAsync)(Path.Combine(dir, Installer), game);
        if (code == 0 && UpToDate(game, dir)) return;
        // pela metade (o antivírus tirou a DLL logo depois, por exemplo): o jogo não abre sem ela
        Restore(game);
        throw new IOException(output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("error:", StringComparison.Ordinal))
                              ?? Tr.T("O instalador do truekeys não terminou (o antivírus pode ter bloqueado)."));
    }

    /// <summary>
    /// A DLL no lugar da do jogo não é a do jogo, nem a do truekeys, nem um programa que abre (cortada ou estragada: o larp
    /// para com "malformed image: Invalid import data dir virtual address", report #167, 14/12/2026), ou nem está lá, e a
    /// original do jogo está guardada ao lado: a original volta. A DLL de outro mod (um programa inteiro) fica. Sem a
    /// original guardada, não mexe (o aviso de arquivo estragado do jogo cuida). true = trocou.
    /// </summary>
    public static bool RepairLoader(string game)
    {
        var loader = Path.Combine(game, Loader);
        if (!OriginalKept(game)) return false;
        if (File.Exists(loader) && (IsTrueKeys(loader) || Sha(loader).Equals(GameLoaderSha, StringComparison.OrdinalIgnoreCase) || LoadableDll(loader)))
            return false;
        File.Move(Path.Combine(game, Original), loader, overwrite: true);
        return true;
    }

    /// <summary>É uma DLL que o Windows (e o port) consegue abrir: cabeçalhos certos e a tabela de imports dentro do arquivo.</summary>
    public static bool LoadableDll(string path)
    {
        try
        {
            using var s = File.OpenRead(path);
            using var pe = new PEReader(s);
            var h = pe.PEHeaders;
            if (h.PEHeader is null || !h.IsDll) return false;
            var imports = h.PEHeader.ImportTableDirectory;
            return imports.Size == 0
                || h.TryGetDirectoryOffset(imports, out var at) && at >= 0 && (long)at + imports.Size <= s.Length;
        }
        catch { return false; } // BadImageFormatException: nem é um programa
    }

    /// <summary>O SHA-256 da truekeys.dll baixada.</summary>
    public static string DllSha(string? dir = null) => Sha(Path.Combine(dir ?? Dir, Dll));

    /// <summary>
    /// A troca de cada partida, sem o instalador: a mesma truekeys.dll que ele já pôs e conferiu nesta pasta volta para o
    /// lugar. Só com a DLL do jogo inteira no lugar (o SHA-256 dela), a truekeys.ini e os ícones já lá. A original é
    /// guardada antes de qualquer troca. Não ficou em dia: false (aí roda o instalador).
    /// </summary>
    private static bool QuickPut(string game, string dir, string verified)
    {
        var loader = Path.Combine(game, Loader);
        var dll = Path.Combine(dir, Dll);
        if (!File.Exists(loader) || IsTrueKeys(loader) || !Sha(loader).Equals(GameLoaderSha, StringComparison.OrdinalIgnoreCase)) return false;
        if (!File.Exists(Path.Combine(game, Ini)) || !File.Exists(Path.Combine(game, Icons))) return false;
        if (!Sha(dll).Equals(verified, StringComparison.OrdinalIgnoreCase)) return false; // outra versão: o instalador confere
        File.Copy(loader, Path.Combine(game, Original), overwrite: true);
        var tmp = loader + ".ldr-novo";
        File.Copy(dll, tmp, overwrite: true);
        File.Move(tmp, loader, overwrite: true);
        return UpToDate(game, dir);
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
    /// de uma das duas para abrir. <paramref name="keepIcons"/>: o fim da partida (o arquivo dos ícones, que só o truekeys
    /// usa, fica para o próximo JOGAR trocar a DLL sem o instalador).
    /// </summary>
    public static void Restore(string game, bool keepIcons = false)
    {
        var loader = Path.Combine(game, Loader);
        if (File.Exists(loader) && !IsTrueKeys(loader)) return; // já é a do jogo (ou de outro mod): nada a fazer
        if (!OriginalKept(game))
        {
            if (!File.Exists(loader) && !File.Exists(Path.Combine(game, Original))) return;
            throw new IOException(Tr.F("A {0} original do jogo não está guardada: copie esse arquivo de novo do seu dump.", Loader));
        }
        File.Move(Path.Combine(game, Original), loader, overwrite: true);
        if (!keepIcons) File.Delete(Path.Combine(game, Icons));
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
            {
                ZipArchiveEntry? Entry(string name) => zip.Entries.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                foreach (var name in new[] { Installer, Dll, "LICENSE.txt" })
                    (Entry(name) ?? (name == Installer ? Entry(NewInstaller) : null))?.ExtractToFile(Path.Combine(temp, name));
            }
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
