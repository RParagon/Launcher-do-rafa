using System.IO.Compression;
using System.Text;

namespace LauncherDoRafa;

/// <summary>
/// JOGAR COM MOD MENU (modo história): o ScriptHook VI com o menu, ligado pelo Carregador do Rafa (mods/rafa-loader).
///
/// Onde fica cada coisa (a pasta do jogo é a que tem o game_scarlett_master.exe):
///   &lt;jogo&gt;\shvi\                       o ScriptHook VI e o menu, um só para todos os ports
///   &lt;jogo&gt;\d3dcompiler_47.dll            o carregador do Victory NVIDIA (ao lado do victory.exe)
///   &lt;jogo&gt;\RAZDA4A-XEN\d3dcompiler_47.dll o carregador do RAZDA4A XEN (ao lado do RAZDA4A_XEN.exe)
///   &lt;jogo&gt;\sixmoon, donnie, darner, cool_fox, foxhound, victory-amd: o carregador ao lado do .exe de cada um (veja PortDir)
/// O carregador só age no port da pasta em que está, e só quando o port abre com LAUNCHERDORAFA_MODS=1 (o botão MOD
/// MENU) ou, sem a variável, com um shvi\mods.on (teste à mão; o launcher apaga ao instalar). O JOGAR normal abre sem
/// a variável e sem o mods.on: sem mods.
///
/// O pacote vem da release "modmenu-..." deste repositório (workflow "Mod menu"): LauncherDoRafa-ModMenu.zip.
///
/// Três mod menus no mesmo pacote, escolhidos no launcher (LAUNCHERDORAFA_MODMENU para o carregador):
///   lrafa o LDR Menu, o nosso (&lt;jogo&gt;\zrox\lrafa_menu.dll, mods/zrox/lrafa-menu): feito no SDK do Z-ROX, com
///         tudo do trainer dele e mais (Modo Deus, teleporte com lugares salvos, procurado...), no idioma do launcher
///         (o launcher grava `idioma` no zrox.toml do port a cada jogo: WriteSettings).
///   shvi  o Menu do Rafa, pelo ScriptHook VI (&lt;jogo&gt;\shvi\)
///   zrox  o Z-ROX (&lt;jogo&gt;\zrox\zrox_rafa.dll, compilada do código dele em mods/zrox): liga de dentro do port,
///         sem o Z-ROX.exe que o Windows acusa como cavalo de troia. O menu é desenhado pelo próprio jogo (Scaleform).
/// E, no mesmo pacote e pela mesma escolha, o co-op na mesma tela em qualquer port:
///   coop4 o 4 Players Co-op (vyksav, GPL-3.0-or-later): o ScriptHook VI dele, com a câmera do co-op, e o plugin, em
///         &lt;jogo&gt;\shvi-coop\shvi\ (à parte do Menu do Rafa). Sem o larp-coop.exe dele (o port "4 Players Co-op")
///         não há a escolha do controle do protagonista: o port lê o controle dele e o plugin lê os outros.
/// </summary>
public static class ModMenu
{
    public const string ReleasePrefix = "modmenu-";
    /// <summary>
    /// A release de tag fixa "modmenu" (o workflow atualiza a cada publicação): o pacote mais novo e o modmenu-atual.txt
    /// (tag datada e SHA-256). Endereço fixo do github.com, fora da API: nunca some, por mais releases de backup que
    /// saiam depois (a lista curta de releases mais novas já escondeu o mod menu e o botão sumiu do launcher).
    /// </summary>
    public const string FixedTag = "modmenu";
    private const string CurrentFile = "modmenu-atual.txt";
    public const string AssetName = "LauncherDoRafa-ModMenu.zip";
    public const string LoaderFile = "d3dcompiler_47.dll";
    public const string EnvVar = "LAUNCHERDORAFA_MODS";
    public const string EngineVar = "LAUNCHERDORAFA_MODMENU";
    public const string EngineShvi = "shvi", EngineZrox = "zrox", EngineLrafa = "lrafa", EngineCoop4 = "coop4";
    /// <summary>A variável que diz ao plugin do co-op onde fica a pasta dele (a mesma do larp-coop.exe).</summary>
    public const string CoopDirVar = "VICTORY_SCRIPTHOOK_DIR";
    /// <summary>O co-op na mesma tela: &lt;jogo&gt;\shvi-coop (com a pasta shvi dele dentro).</summary>
    public static string CoopDir(string game) => Path.Combine(game, "shvi-coop");
    /// <summary>A pasta shvi da escolha: a do co-op na mesma tela ou a do Menu do Rafa.</summary>
    public static string ShviDirOf(string game, string? engine) => NormalizeEngine(engine) == EngineCoop4 ? Path.Combine(CoopDir(game), "shvi") : ShviDir(game);
    public static string ZroxDir(string game) => Path.Combine(game, "zrox");
    public static string NormalizeEngine(string? e) => e switch { EngineZrox => EngineZrox, EngineLrafa => EngineLrafa, EngineCoop4 => EngineCoop4, _ => EngineShvi };
    /// <summary>Um mod menu do SDK do Z-ROX (o Z-ROX ou o LDR Menu): fica em &lt;jogo&gt;\zrox e loga igual.</summary>
    public static bool ZroxFamily(string? engine) => NormalizeEngine(engine) is EngineZrox or EngineLrafa;
    /// <summary>A DLL de cada mod menu do SDK do Z-ROX, em &lt;jogo&gt;\zrox.</summary>
    public static string ZroxDll(string engine) => NormalizeEngine(engine) == EngineLrafa ? "lrafa_menu.dll" : "zrox_rafa.dll";
    /// <summary>Um d3dcompiler_47.dll que já estava lá e não é o carregador: guardado com este nome (volta ao tirar).</summary>
    private const string OriginalBackup = "d3dcompiler_47.dll.antes-do-mod-menu";
    /// <summary>Texto que só o carregador tem (para não confundir com um d3dcompiler_47.dll de verdade).</summary>
    private static readonly byte[] LoaderMarker = Encoding.ASCII.GetBytes("Carregador do Rafa");

    /// <summary>
    /// Os ports com mod menu: todos. Conferido nos .exe de cada um (30/11/2026; mandy e ScarlettPort em 01/12/2026):
    /// todos importam o d3dcompiler_47.dll (o carregador entra no lugar dele, ao lado do .exe) e carregam o jogo
    /// preparado ("victory-image-...", "sixmoon-image-...", "leonida-image-...", "scarlett-image-...") pelo
    /// LoadLibraryExW, que o carregador troca. O cool_fox, o foxhound, o VIctory AMD e o mandy abrem pelo launcher ou
    /// script deles, que passa a variável LAUNCHERDORAFA_MODS para o jogo.
    /// </summary>
    /// Leila (02/12/2026): o mesmo VIctory NVIDIA por baixo (carrega o jogo como "victory-image-..." pelo LoadLibraryExW e
    /// importa o d3dcompiler_47.dll). Com o MOD MENU do launcher, o mod menu F4 do próprio Leila fica de fora.
    /// Donnie (02/12/2026): o sixmoon com outro nome (o mesmo .exe por dentro: importa o d3dcompiler_47.dll e carrega o
    /// jogo preparado pelo LoadLibraryExW). O carregador, o LDR Menu e o Z-ROX ficam ao lado do donnie.exe.
    /// Darner (02/12/2026): o VIctory NVIDIA com o nome novo. O darner.exe da v2026.12.01.02 importa o d3dcompiler_47.dll
    /// (conferido no .exe publicado) e carrega o jogo como "darner-image-..." pelo LoadLibraryExW (darner-loader). O
    /// carregador, o LDR Menu e o Z-ROX ficam ao lado do darner.exe, em &lt;jogo&gt;\darner.
    /// Whiplash AMD e NVIDIA (02/12/2026): os dois .exe compilados pelo launcher importam o d3dcompiler_47.dll e carregam
    /// o jogo como "victory-image-..." pelo LoadLibraryExW (conferido nos pacotes publicados).
    /// jaxe NVIDIA (03/12/2026): o target\diag\jaxe.exe do jaxe-nvidia-v2026.12.03.1.zip importa o d3dcompiler_47.dll (tabela
    /// de importação do .exe) e o LoadLibraryExW, e carrega o jogo como "jaxe-image-...". O carregador fica ao lado dele, em
    /// &lt;jogo&gt;\jaxe-nvidia\target\diag; o play-nvidia.ps1 só apaga as JAXE_* do ambiente, então a LAUNCHERDORAFA_MODS chega.
    /// ReVIctory e Old Wolf (04/12/2026): os victory.exe dos dois (o da nossa release do ReVIctory e o do zip do Old Wolf, do
    /// mesmo código que o build-oldwolf.yml compila) importam o d3dcompiler_47.dll e carregam o jogo como "victory-image-...".
    /// SandBar (04/12/2026): o victory.exe que o build-sandbar.yml compila vem do mesmo VIctory (o código dele importa o
    /// D3DCompile do d3dcompiler_47.dll e carrega o jogo como "victory-image-..."; conferido no código da v0.3.1). O "play"
    /// dele só apaga as VICTORY_* do ambiente, então a LAUNCHERDORAFA_MODS chega.
    /// MiniXS (08/12/2026), o antigo MiniVI: feito sobre o larp. A lista de importações do release.yml deles (v2.1.0) traz o
    /// d3dcompiler_47.dll, e o jogo é carregado pelo mesmo larp-loader ("...-image-..." pelo LoadLibraryExW).
    /// Turing (04/12/2026): o victory.exe que o build-turing.yml compila é o VIctory NVIDIA mantido em dia com o de cima (o
    /// código do commit a077160 importa o D3DCompile do d3dcompiler_47.dll e carrega o jogo como "victory-image-..."). O
    /// "play" dele só apaga as VICTORY_*.
    /// larp e larp AMD (05/12/2026): os dois Larp\bin\larp.exe da v1.1.0 importam o D3DCompile do d3dcompiler_47.dll e o
    /// LoadLibraryExW do kernel32 (tabela de importação dos .exe publicados), e o larp-loader carrega o jogo preparado como
    /// "larp-image-&lt;hash&gt;.dll" pelo LoadLibraryExW. O carregador fica ao lado do larp.exe, em Larp\bin; o launcher só
    /// apaga as LARP_* do ambiente, então a LAUNCHERDORAFA_MODS chega.
    /// larp iceboerg (08/12/2026): o bin\larp.exe da amd-4.6.1 tem as mesmas duas importações e a mesma "-image-".
    /// larp DILIH (10/12/2026): o larp da CNF, com o mesmo larp-loader (crates/larp-loader/src/prepare.rs: "larp-image-&lt;hash&gt;.dll").
    /// VODKA (10/12/2026): também sobre o larp, com o mesmo larp-loader; o vodka.exe fica na raiz do pacote.
    /// sixmoon 3 (10/12/2026): o sixmoon.exe da v3.4.0 importa o d3dcompiler_47.dll e carrega o jogo como "sixmoon-image-..."
    /// (conferido no .exe publicado); fica na raiz do pacote, como o do VODKA.
    /// VIctory Bogdy (08/12/2026): o victory-amd.exe da v1.5.0 importa o d3dcompiler_47.dll e carrega o jogo como "...-image-..."
    /// pelo LoadLibraryExW (conferido no .exe publicado). O Bogdy Menu que vem no zip dele (pasta mods) não é instalado.
    /// ReVIve (13/12/2026): o revive-runtime.exe da dev-2026.12.13-83 importa o d3dcompiler_47.dll e o LoadLibraryExW
    /// (conferido no .exe publicado; só o winmm.dll e o d3d12.dll são de carga atrasada) e mapeia o jogo como
    /// "vx-image-....dll" pelo LoadLibraryExW (crates/vx-loader). O revive.exe dele só apaga as VICTORYX_* do ambiente,
    /// então a LAUNCHERDORAFA_MODS chega.
    /// Yotikz (15/12/2026): o bin\yotikz.exe da v2.7 importa o d3dcompiler_47.dll e o LoadLibraryExW (conferido no .exe
    /// publicado; nada de carga atrasada) e carrega o jogo como "yotikz-image-&lt;hash&gt;.dll" pelo LoadLibraryExW
    /// (crates/yotikz-loader: prepare.rs e windows.rs). O Yotikz não apaga nada do ambiente, então a LAUNCHERDORAFA_MODS chega.
    public static readonly string[] Ports = ["nvidia", "amd", "sixmoon", Donnie.Key, Donnie.AmdKey, Darner.Key, "coolfox", "foxhound", "vamd", "mandy", JaxeNvidia.Key, "scarlett", Whiplash.AmdKey, Whiplash.NvidiaKey, Leila.Key, "revictory", OldWolf.Key, Belobug.Key, SandBar.Key, MiniVi.Key, Turing.Key, Larp.Key, Larp.AmdKey, Larp.IceKey, Larp.DilihKey, Larp.VodkaKey, Larp.WhiskeyKey, Larp.VodkaContKey, Larp.TequilaKey, Larp.VodkaRdnaKey, Larp.KovakKey, Larp.Sixmoon3Key, Larp.AlphaKey, Larp.AlphaAmdKey, Bogdy.Key, Revive.Key, Larp.YotikzKey];

    public static bool Supported(string port) => Ports.Contains(port);

    public static string ShviDir(string game) => Path.Combine(game, "shvi");

    /// <summary>Onde vai o carregador: ao lado do .exe do port.</summary>
    public static string? PortDir(string port, string game) => port switch
    {
        "nvidia" => game,
        "amd" => Xen.Dir(game),
        "sixmoon" => ExeDir(Path.Combine(game, "sixmoon"), "sixmoon.exe"),
        Donnie.Key => ExeDir(Path.Combine(game, Donnie.Folder), Donnie.ExeName),
        Darner.Key => ExeDir(Path.Combine(game, Darner.Folder), Darner.ExeName),
        "coolfox" => ExeDir(Path.Combine(game, CoolFox.Folder), "victory.exe"),
        "foxhound" => ExeDir(Path.Combine(game, Foxhound.Folder), "victory.exe"),
        "vamd" => VictoryAmd.Dir(game, null),
        Donnie.AmdKey => VictoryAmd.Dir(game, null, Donnie.AmdFolder),                                // o donnie.exe do Donnie AMD                                                          // jaxe.exe (ou o victory.exe das versões antigas)
        "mandy" => ExeDir(Path.Combine(Mandy.Dir(game), "d3d12", "target", "diag"), Mandy.ExeName), // o leonida.exe compilado
        JaxeNvidia.Key => ExeDir(JaxeNvidia.ExeDir(JaxeNvidia.Dir(game)), JaxeNvidia.ExeName),        // target\diag\jaxe.exe (-Build diag)
        "scarlett" => ExeDir(Path.Combine(game, Scarlett.Folder), Scarlett.RuntimeExe),              // runtime\ScarlettPort-Runtime.exe
        Whiplash.AmdKey or Whiplash.NvidiaKey => ExeDir(Path.Combine(game, Whiplash.Folder(port)), Whiplash.ExeName(port)), // o .exe do Whiplash
        Leila.Key => Leila.Exe(game, null) is { } leilaExe ? Path.GetDirectoryName(leilaExe) : Path.Combine(game, Leila.Folder), // o leila.exe (v2) ou o victory.exe (v1)
        "revictory" => ExeDir(Path.Combine(game, ReVictory.Folder), ReVictory.ExeName),                  // o victory.exe compilado pelo launcher
        OldWolf.Key => ExeDir(Path.Combine(game, OldWolf.Folder), OldWolf.ExeName),                      // o victory.exe compilado pelo launcher
        Belobug.Key => ExeDir(Path.Combine(game, Belobug.Folder), Belobug.ExeName),                      // o victory.exe compilado pelo launcher
        Bogdy.Key => ExeDir(Path.Combine(game, Bogdy.Folder), Bogdy.ExeName),                            // o victory-amd.exe do pacote
        Larp.YotikzKey => ExeDir(Path.Combine(game, Larp.YotikzPort.Folder, "bin"), Larp.YotikzExeName), // o bin\yotikz.exe (o Yotikz.exe do app deles, na raiz, tem o mesmo nome no Windows)
        _ when Larp.Is(port) => ExeDir(Path.Combine(game, Larp.Of(port).Folder), Larp.Of(port).ExeFile),       // Larp\bin\larp.exe do pacote
        SandBar.Key => ExeDir(Path.Combine(game, SandBar.Folder), SandBar.ExeName),                      // o victory.exe compilado pelo launcher
        MiniVi.Key => ExeDir(Path.Combine(game, MiniVi.Folder), MiniVi.ExeName),                         // o MiniXS.exe compilado pelo launcher
        Turing.Key => ExeDir(Path.Combine(game, Turing.Folder), Turing.ExeName),                         // o victory.exe compilado pelo launcher
        Revive.Key => ExeDir(Path.Combine(game, Revive.Folder), Revive.RuntimeExe),                      // o revive-runtime.exe do pacote
        _ => null,
    };

    /// <summary>A pasta do .exe do port dentro da pasta dele (o zip de alguns ports traz subpastas). Sem achar: a própria pasta.</summary>
    private static string ExeDir(string root, string exe)
    {
        try
        {
            if (File.Exists(Path.Combine(root, exe)) || !Directory.Exists(root)) return root;
            var found = Directory.EnumerateFiles(root, exe, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3 })
                .OrderBy(f => f.Length).FirstOrDefault();
            return found is null ? root : Path.GetDirectoryName(found)!;
        }
        catch { return root; }
    }

    public static bool IsLoader(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 4 * 1024 * 1024) return false;
            return File.ReadAllBytes(path).AsSpan().IndexOf(LoaderMarker) >= 0;
        }
        catch { return false; }
    }

    /// <summary>Tudo no lugar para esse port?</summary>
    public static bool Installed(string port, string game, string engine = EngineShvi)
    {
        var dir = PortDir(port, game);
        if (dir is null || !IsLoader(Path.Combine(dir, LoaderFile))) return false;
        if (ZroxFamily(engine)) return File.Exists(Path.Combine(ZroxDir(game), ZroxDll(engine)));
        var shvi = ShviDirOf(game, engine);
        return File.Exists(Path.Combine(shvi, "shvi_core.dll"))
            && Directory.Exists(Path.Combine(shvi, "plugins")) && Directory.EnumerateFiles(Path.Combine(shvi, "plugins"), "*.asi").Any();
    }

    /// <summary>
    /// O pacote mais novo: pelo endereço fixo (sem cota da API) e, se ainda não houver, pela lista de releases
    /// (as 100 mais novas, pela API, guardada em cache). null = não publicado (ou sem internet).
    /// </summary>
    public static async Task<(string Tag, ReleaseAsset Asset)?> LatestAsync(Config cfg, CancellationToken ct)
    {
        var baseUrl = $"https://github.com/{cfg.LauncherOwner}/{cfg.LauncherRepo}/releases/download/{FixedTag}/";
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, baseUrl + CurrentFile);
            req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            using var resp = await GitHub.Http.SendAsync(req, cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                var lines = (await resp.Content.ReadAsStringAsync(cts.Token)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var sha = lines.Length > 1 ? lines[1].ToLowerInvariant() : null;
                if (lines.Length > 0 && lines[0].StartsWith(ReleasePrefix, StringComparison.Ordinal) && lines[0].Length < 60)
                    return (lines[0], new ReleaseAsset(AssetName, baseUrl + AssetName, 0, sha is { Length: 64 } && sha.All(Uri.IsHexDigit) ? sha : null));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { /* tenta pela lista */ }
        var release = await GitHub.LatestWithPrefixAsync(cfg.LauncherOwner, cfg.LauncherRepo, ReleasePrefix, ct);
        if (release is not { } rel) return null;
        var asset = GitHub.Assets(rel).FirstOrDefault(a => a.Name.Equals(AssetName, StringComparison.OrdinalIgnoreCase));
        return asset is null ? null : (GitHub.Str(rel, "tag_name"), asset);
    }

    /// <summary>
    /// Baixa a release mais nova do mod menu e põe cada arquivo no lugar (o shvi na pasta do jogo, o carregador ao lado
    /// do .exe do port). Devolve a tag instalada.
    /// </summary>
    public static async Task<string> InstallAsync(Config cfg, string port, string game, IProgress<(long done, long total)>? progress, CancellationToken ct,
                                                  string engine = EngineShvi)
    {
        var dir = PortDir(port, game) ?? throw new InvalidOperationException("Este port não tem mod menu.");
        if (!Directory.Exists(dir)) throw new InvalidOperationException("Instale o port antes de ligar o mod menu.");
        var (tag, asset) = await LatestAsync(cfg, ct) ?? throw new InvalidOperationException("O mod menu ainda não foi publicado.");

        Directory.CreateDirectory(GitHub.PartialDir);
        var zip = Path.Combine(GitHub.PartialDir, AssetName);
        await GitHub.DownloadAsync(asset, zip, progress, ct);
        try
        {
            using var archive = ZipFile.OpenRead(zip);
            var shvi = ShviDir(game);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue; // pasta
                var rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                string? dest = null;
                if (rel.StartsWith("shvi" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    if (entry.Name.Equals("mods.on", StringComparison.OrdinalIgnoreCase)) continue; // o launcher liga pela variável
                    dest = Path.GetFullPath(Path.Combine(game, rel));
                    if (!dest.StartsWith(Path.GetFullPath(shvi) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                }
                else if (rel.StartsWith("zrox" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    // o Z-ROX e o LDR Menu: a zrox_rafa.dll, a lrafa_menu.dll, a licença e o leia-me, em <jogo>\zrox
                    dest = Path.GetFullPath(Path.Combine(game, rel));
                    if (!dest.StartsWith(Path.GetFullPath(ZroxDir(game)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                }
                else if (rel.Equals(Path.Combine("volante", Wheel.DllName), StringComparison.OrdinalIgnoreCase))
                    dest = Wheel.Dll(game); // o volante do launcher
                else if (rel.StartsWith("shvi-coop" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    // o co-op na mesma tela: o ScriptHook VI e o plugin do 4 Players Co-op, em <jogo>\shvi-coop
                    dest = Path.GetFullPath(Path.Combine(game, rel));
                    if (!dest.StartsWith(Path.GetFullPath(CoopDir(game)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    // o coop.ini (quantos jogadores) é da pessoa: não volta ao padrão a cada atualização
                    if (entry.Name.Equals("coop.ini", StringComparison.OrdinalIgnoreCase) && File.Exists(dest)) continue;
                }
                else if (entry.Name.Equals(LoaderFile, StringComparison.OrdinalIgnoreCase))
                {
                    dest = Path.Combine(dir, LoaderFile);
                    // um d3dcompiler_47.dll de verdade que já estava lá: guarda (o carregador repassa para o do Windows)
                    if (File.Exists(dest) && !IsLoader(dest) && !File.Exists(Path.Combine(dir, OriginalBackup)))
                        File.Move(dest, Path.Combine(dir, OriginalBackup));
                }
                if (dest is null) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, overwrite: true);
            }
            // um mods.on de um teste manual ligaria o carregador mesmo no JOGAR normal: quem decide é o launcher
            try { File.Delete(Path.Combine(shvi, "mods.on")); } catch { /* sem ele, tudo bem */ }
        }
        finally { try { File.Delete(zip); } catch { /* fica para a limpeza */ } }
        if (!Installed(port, game, engine))
            throw new InvalidOperationException(NormalizeEngine(engine) switch
            {
                EngineZrox => "Este pacote do mod menu ainda não tem o Z-ROX. Escolha o Menu do Rafa por enquanto.",
                EngineLrafa => "Este pacote do mod menu ainda não tem o LDR Menu. Escolha o Menu do Rafa por enquanto.",
                EngineCoop4 => "Este pacote do mod menu ainda não tem o co-op na mesma tela. Por enquanto, use o port 4 Players Co-op.",
                _ => "O pacote do mod menu veio incompleto.",
            });
        return tag;
    }

    /// <summary>Tira o carregador do port (o shvi pode ficar: sem o carregador, nada dele é usado).</summary>
    public static void Uninstall(string port, string game)
    {
        var dir = PortDir(port, game);
        if (dir is null) return;
        var loader = Path.Combine(dir, LoaderFile);
        if (IsLoader(loader)) File.Delete(loader);
        var backup = Path.Combine(dir, OriginalBackup);
        if (File.Exists(backup) && !File.Exists(loader)) File.Move(backup, loader);
    }

    /// <summary>
    /// O que aconteceu com o mod menu na partida, lido do shvi\shvi.log (o ScriptHook VI escreve um novo a cada jogo):
    /// se ligou, se abriram o menu, quantas opções usaram, o Diagnóstico e as opções que deram erro no jogo
    /// ("opção|função"). Vai junto com a partida para o painel (aba MOD MENU). Sem nome, pasta nem nada da pessoa.
    /// </summary>
    public static Dictionary<string, object?> Report(string game, string tag, DateTime gameStarted, string engine = EngineShvi)
    {
        // o co-op na mesma tela usa o ScriptHook VI dele, com o mesmo shvi.log, na pasta dele
        engine = NormalizeEngine(engine) == EngineCoop4 ? EngineCoop4 : EngineShvi;
        var report = new Dictionary<string, object?> { ["tag"] = tag, ["engine"] = engine, ["started"] = false, ["opened"] = false, ["used"] = 0 };
        // até onde chegou, para o painel saber por que o menu não ligou: o carregador e o ScriptHook VI
        report["loader"] = LoaderStage(game, gameStarted, engine);
        report["shvi"] = "nao_rodou"; // sem shvi.log novo: o ScriptHook VI não começou nesta partida
        try
        {
            var log = Path.Combine(ShviDirOf(game, engine), "shvi.log");
            var info = new FileInfo(log);
            if (!info.Exists || info.LastWriteTime < gameStarted.AddSeconds(-5) || info.Length > 8 * 1024 * 1024) return report;
            string[] lines;
            using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs, Encoding.UTF8))
                lines = reader.ReadToEnd().Split('\n');

            var faults = new List<string>();
            var waiting = new List<(string Native, TimeSpan At)>(); // falhas à espera da linha que diz qual opção foi
            string last = "";
            int used = 0, diagRan = 0, diagRefused = 0;
            void Add(string option, string native)
            {
                var entry = $"{(option.Length > 60 ? option[..60] : option)}|{native}";
                if (!faults.Contains(entry) && faults.Count < 12) faults.Add(entry);
            }
            string shvi = "comecou", note = "";
            // o desenho do menu na tela (o overlay D3D12 do ScriptHook VI), à parte das teclas: com ele falhando, o F5 a
            // F9 funcionam e o F4 "não abre" (o menu abre, mas não aparece). desenhando / falhou / outra_tela / nao_ligou
            string overlay = "nao_ligou", overlayNote = "";
            foreach (var raw in lines)
            {
                var line = raw.TrimEnd('\r');
                // preso a uma tela que parou (a do carregamento) enquanto o jogo mostra outra: até ela "tomar o lugar", não aparece
                if (line.Contains("overlay: attached") || line.Contains("takes over")) { overlay = "desenhando"; overlayNote = ""; }
                else if (line.Contains("overlay: ") && (line.Contains("overlay off") || line.Contains("not drawing") || line.Contains("no D3D12 queue found")
                                                        || line.Contains("faulted")))
                { overlay = "falhou"; overlayNote = Note(line); }
                else if (line.Contains("overlay: another swap chain") && overlay == "desenhando") overlay = "outra_tela";
                // o ScriptHook VI: parado (versão do jogo, assinaturas), recusado, pronto, ou ligado no modo história
                if (line.Contains("staying inert")) { shvi = "inerte"; note = Note(line); }
                else if (line.Contains("preflight refused")) { shvi = "recusado"; note = Note(line); }
                else if (line.Contains("ready: ") && line.Contains("plugin") && shvi == "comecou") shvi = "pronto";
                else if (line.Contains("game-ready gate open")) shvi = "ligado";
                if (line.Contains("trainer: hint shown")) report["hint"] = true;
                if (line.Contains("game-ready gate open") || line.Contains("trainer: started")) report["started"] = true;
                if (line.Contains("-> menu open")) report["opened"] = true;
                // o co-op na mesma tela: o plugin dele começou (o "menu" dele é o dos jogadores, que abre sozinho)
                if (line.Contains("story_probe: loaded")) report["started"] = true;
                else if (line.Contains("story_probe: gameplay visible")) report["opened"] = true;
                var at = TimeOf(line);
                var fault = FaultLine.Match(line);
                if (fault.Success) { waiting.Add((fault.Groups[1].Value, at)); continue; }
                // a opção usada: o trainer escreve a linha dela DEPOIS de rodar (a falha vem antes, no mesmo instante)
                string? option = null;
                var select = SelectLine.Match(line);
                if (select.Success) { option = select.Groups[1].Value; used++; }
                var step = StepLine.Match(line);
                if (step.Success)
                {
                    option = step.Groups[2].Value;
                    if (step.Groups[1].Value == "diag") { diagRan++; if (line.Contains("-> refused")) diagRefused++; }
                }
                if (option is null) continue;
                foreach (var w in waiting)
                    Add((at - w.At).Duration() <= TimeSpan.FromSeconds(1.5) ? option : last.Length > 0 ? last : option, w.Native);
                waiting.Clear();
                last = option;
            }
            foreach (var w in waiting) Add(last.Length > 0 ? last + " (ligada)" : "?", w.Native); // opção ligada que falhou depois
            report["shvi"] = shvi;
            if (note.Length > 0) report["note"] = note;
            report["overlay"] = overlay;
            if (overlayNote.Length > 0) report["overlay_note"] = overlayNote;
            report["used"] = used;
            report["faults"] = faults;
            report["diag"] = new Dictionary<string, object?> { ["ran"] = diagRan, ["refused"] = diagRefused };
        }
        catch { /* sem log, vai só o básico */ }
        return report;
    }

    /// <summary>
    /// O mod menu ligou no jogo, mas não conseguiu desenhar na tela (o overlay)? É o "F4 não abre, mas o F5 e o F7
    /// funcionam": o menu abre, só não aparece. Lido do relatório da partida (Report).
    /// </summary>
    public static bool MenuInvisible(Dictionary<string, object?>? report) =>
        report is not null && report.GetValueOrDefault("engine") is not (EngineZrox or EngineLrafa)
        && report.GetValueOrDefault("started") is true && report.GetValueOrDefault("overlay") is string o && o != "desenhando";

    /// <summary>
    /// A partida com o Z-ROX ou o LDR Menu: o que a DLL disse (zrox\zrox_rafa.log ou zrox\lrafa_menu.log: ligou, ou o
    /// motivo de não ligar) e o que o mod fez no jogo (zrox.log, ao lado do .exe do port: começou, o menu apareceu, as
    /// opções usadas, erros do menu). Mesmo formato do Report do Menu do Rafa, com "engine": "zrox" ou "lrafa", para o
    /// painel comparar os três.
    /// </summary>
    public static Dictionary<string, object?> ReportZrox(string port, string game, string tag, DateTime gameStarted, string engine = EngineZrox)
    {
        engine = ZroxFamily(engine) ? NormalizeEngine(engine) : EngineZrox;
        var lrafa = engine == EngineLrafa;
        var name = lrafa ? "LRafa Menu" : "Z-ROX";
        var report = new Dictionary<string, object?> { ["tag"] = tag, ["engine"] = engine, ["started"] = false, ["opened"] = false, ["used"] = 0 };
        report["loader"] = LoaderStage(game, gameStarted, engine);
        report["shvi"] = "nao_rodou"; // (o mesmo campo do Menu do Rafa: até onde o mod chegou)
        try
        {
            if (ReadFresh(Path.Combine(ZroxDir(game), lrafa ? "lrafa_menu.log" : "zrox_rafa.log"), gameStarted) is { } link)
            {
                var block = link.Split("---- " + name).LastOrDefault() ?? "";
                if (block.Contains(name + " ligado")) report["shvi"] = "ligado";
                else if (System.Text.RegularExpressions.Regex.Match(block, System.Text.RegularExpressions.Regex.Escape(name) + @" NÃO ligou: (.+)") is { Success: true } m)
                {
                    report["shvi"] = block.Contains("versão do jogo diferente") ? "inerte" : "recusado";
                    report["note"] = Note(m.Groups[1].Value);
                }
                else report["shvi"] = "comecou";
            }
            var dir = PortDir(port, game);
            var zpath = new[] { dir, game }.Where(d => d is not null).Select(d => Path.Combine(d!, "zrox.log"))
                                          .FirstOrDefault(p => ReadFresh(p, gameStarted) is not null);
            var zlog = zpath is null ? null : ReadFresh(zpath, gameStarted);
            // Quando o jogo chegou no mundo. O mod entra pelo tratador de códigos do jogo, que só roda com o personagem
            // no mundo (não no carregamento, nos shaders ou nos menus); é aí que o runtime cria o zrox.log, e cada linha
            // traz o tempo desde então ("[    12.345] ..."). A hora da última gravação menos o tempo da última linha dá a
            // criação. Com isso o painel separa "fechou antes de chegar no mundo" de "chegou e o menu não começou".
            if (zpath is not null && zlog is not null
                && System.Text.RegularExpressions.Regex.Matches(zlog, @"^\[\s*(\d+)\.(\d{3})\]", System.Text.RegularExpressions.RegexOptions.Multiline) is { Count: > 0 } stamps)
            {
                var last = stamps[^1];
                var since = TimeSpan.FromSeconds(int.Parse(last.Groups[1].Value)) + TimeSpan.FromMilliseconds(int.Parse(last.Groups[2].Value));
                var world = File.GetLastWriteTime(zpath) - since - gameStarted;
                if (world > TimeSpan.Zero && world < TimeSpan.FromHours(12)) report["world_min"] = Math.Round(world.TotalMinutes, 1);
            }
            if (zlog is null && report["shvi"] is "ligado")
            {
                // a DLL ligou o mod, mas o zrox.log desta partida não está ao lado do .exe do port: o mod nem começou a rodar
                // (o jogo não chegou a chamar o ponto onde ele entra) ou escreveu em outra pasta. Vai como nota no painel.
                report["note"] = Note($"{name} ligado, mas sem zrox.log desta partida em {Path.GetFileName(dir ?? game)}");
            }
            if (zlog is not null)
            {
                var faults = new List<string>();
                var used = 0;
                var tries = 0;
                var padTries = 0;
                // o que a pessoa fez por último (opção do menu ou atalho), com o tempo do log: numa queda, diz o que veio antes
                var recent = new List<(double At, string What)>();
                var stamp = 0.0;
                int coopPeds = 0, coopPartial = 0, coopDressErr = 0, coopCarErr = 0;
                foreach (var raw in zlog.Split('\n'))
                {
                    var line = raw.TrimEnd('\r');
                    if (StampLine.Match(line) is { Success: true } st) stamp = int.Parse(st.Groups[1].Value) + int.Parse(st.Groups[2].Value) / 1000.0;
                    if (ActionLine.Match(line) is { Success: true } act) recent.Add((stamp, "atalho " + act.Groups[1].Value));
                    if (line.Contains("Z-ROX ") && line.Contains(" running ")) report["started"] = true;
                    if (line.Contains("menu: on screen")) report["opened"] = true;
                    // as vezes que a pessoa abriu o menu (F4 ou RB + seta esquerda): com "opened" diz se ele aparece
                    // (o runtime novo escreve "menu: opening" em toda abertura; o antigo, só a do controle)
                    if (line.Contains("menu: opening")) tries++;
                    else if (line.Contains("RB + left: opening")) padTries++;
                    if ((line.Contains("menu: can't") || line.Contains("menu: not opened")) && faults.Count < 12)
                    {
                        var f = "menu|" + Note(line[(line.IndexOf("menu:", StringComparison.Ordinal) + 5)..].Trim());
                        if (!faults.Contains(f)) faults.Add(f);
                    }
                    if (lrafa)
                    {
                        // o LDR Menu escreve "lrafa: ..." (rodando, cada opção usada, erros já traduzidos na tela)
                        if (line.Contains("lrafa: LRafa Menu") && line.Contains(" rodando")) report["started"] = true;
                        if (line.Contains("lrafa: opcao ")) used++;
                        if (OptionLine.Match(line) is { Success: true } opt)
                        {
                            var pg = int.Parse(opt.Groups[1].Value);
                            recent.Add((stamp, (pg < LrafaPages.Length ? LrafaPages[pg] : "página " + pg) + " " + opt.Groups[2].Value));
                        }
                        // o co-op: bonecos criados, roupas que não vieram inteiras, erros de roupa e de veículo do amigo
                        if (line.Contains("lrafa: co-op: boneco do lugar")) coopPeds++;
                        else if (line.Contains("lrafa: co-op: roupa do lugar")) coopPartial += line.Contains("por cima") ? 1 : 0;
                        else if (line.Contains("lrafa: co-op: roupa")) coopDressErr++;
                        else if (line.Contains("lrafa: co-op: veiculo")) coopCarErr++;
                        // erro de um passo que roda depois (criar veículo, garagem...): "lrafa: erro: ..." sem a página
                        if (AsyncErrorLine.Match(line) is { Success: true } aerr && faults.Count < 12)
                        {
                            var f = "depois|" + Note(aerr.Groups[1].Value);
                            if (!faults.Contains(f)) faults.Add(f);
                        }
                        if (line.Contains("lrafa: veiculo nao ficou pronto") && faults.Count < 12 && !faults.Contains("Criar veículo|não ficou pronto"))
                            faults.Add("Criar veículo|não ficou pronto");
                        if (line.Contains("lrafa: dica mostrada")) report["hint"] = true; // o aviso "aperte F4" apareceu
                        if (System.Text.RegularExpressions.Regex.Match(line, @"lrafa: idioma (\w+)") is { Success: true } lang) report["idioma"] = lang.Groups[1].Value;
                        else if (System.Text.RegularExpressions.Regex.Match(line, @"rodando \(idioma (\w+)") is { Success: true } lang0) report["idioma"] = lang0.Groups[1].Value;
                        if (System.Text.RegularExpressions.Regex.Match(line, @"lrafa: erro (\d+)\.(\d+): (.+)$") is { Success: true } err && faults.Count < 12)
                        {
                            // "opção|erro", como o Menu do Rafa: a página e a linha do menu, e o que o jogo respondeu
                            var page = int.Parse(err.Groups[1].Value);
                            var f = (page < LrafaPages.Length ? LrafaPages[page] : "página " + page) + " " + err.Groups[2].Value + "|" + Note(err.Groups[3].Value);
                            if (!faults.Contains(f)) faults.Add(f);
                        }
                        continue;
                    }
                    // as opções usadas: as linhas que o trainer escreve ao rodar uma (invincible, clothes, character...)
                    if (System.Text.RegularExpressions.Regex.IsMatch(line, @"\] (invincible|never wanted|clothes|character|person \d|outfit|look|vehicle|weapon|teleport|time|weather|noclip|spawn)")) used++;
                    if ((line.Contains(" failed") || line.Contains("error")) && !line.Contains("menu:") && faults.Count < 12)
                    {
                        var f = "trainer|" + Note(line.Length > 30 ? line[(line.IndexOf(']') + 1)..].Trim() : line);
                        if (!faults.Contains(f)) faults.Add(f);
                    }
                }
                report["used"] = used;
                report["tries"] = Math.Max(tries, padTries);
                report["faults"] = faults;
                // as 3 últimas, com quantos segundos antes do fim do log ("Criar veículo 4@12s")
                report["last"] = recent.TakeLast(3).Select(r => $"{r.What}@{Math.Max(0, (int)Math.Round(stamp - r.At))}s").ToList();
                if (coopPeds + coopPartial + coopDressErr + coopCarErr > 0)
                    report["coop"] = new Dictionary<string, object?> { ["peds"] = coopPeds, ["partial"] = coopPartial, ["dress_err"] = coopDressErr, ["car_err"] = coopCarErr };
            }
        }
        catch { /* sem log, vai só o básico */ }
        return report;
    }

    private static readonly System.Text.RegularExpressions.Regex StampLine = new(@"^\[\s*(\d+)\.(\d{3})\]");
    private static readonly System.Text.RegularExpressions.Regex ActionLine = new(@"action `(\w+)` pressed");
    private static readonly System.Text.RegularExpressions.Regex OptionLine = new(@"lrafa: opcao (\d+)\.(\d+)");
    private static readonly System.Text.RegularExpressions.Regex AsyncErrorLine = new(@"lrafa: erro: (.+)$");

    /// <summary>As páginas do LDR Menu, pelo número que ele escreve no zrox.log ("lrafa: erro 2.1: ...").</summary>
    private static readonly string[] LrafaPages =
        ["Principal", "Criar veículo", "Jogador", "Veículo", "Armas", "Mundo", "Clima", "Personagem", "Relacionamento",
         "Perfil criminoso", "Roupas", "Parte", "Teleporte", "Apagar lugar", "Procurado", "Configurações", "Idioma",
         "Lugares prontos", "Trajes", "Apagar traje", "Dinheiro", "Guarda-costas", "Garagem", "Apagar veículo", "Velocidade do jogo",
         "Velocidade do relógio", "Chuva", "Neve", "Trânsito", "Marcar no mapa", "Co-op", "Amigo do co-op", "Marcas",
         "Marca", "Kits de armas", "Apagar kit", "Mensagens do co-op", "Corrida do co-op"];
    // ^ os números são os das páginas em mods/zrox/lrafa-menu/src (lib.rs 0 a 19, extras.rs 20 a 29, coop.rs 30 e 31, more.rs 32 a 35,
    //   coop_extra.rs 36 e 37)

    /// <summary>O texto de um log desta partida (escrito depois do JOGAR). null = não tem.</summary>
    private static string? ReadFresh(string path, DateTime gameStarted)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.LastWriteTime < gameStarted.AddSeconds(-5)) return null;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (fs.Length > 2 * 1024 * 1024) fs.Seek(-2 * 1024 * 1024, SeekOrigin.End);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// O que o Carregador do Rafa fez nesta partida (o rafa_loader.log ganha um bloco a cada jogo aberto com ele):
    /// "nao_rodou" (sem bloco novo: o port não carregou o d3dcompiler_47.dll dele, ou abriu sem a variável),
    /// "sem_import" (esta versão do port não serve), "esperando" (o jogo não chegou a ser mapeado: fechou antes ou
    /// mudou o jeito de carregar), "core_falhou", "ligou" (o ScriptHook VI aceitou) ou "recusou_N".
    /// </summary>
    private static string LoaderStage(string game, DateTime gameStarted, string engine = EngineShvi)
    {
        try
        {
            var log = new FileInfo(Path.Combine(ZroxFamily(engine) ? ZroxDir(game) : ShviDirOf(game, engine), "rafa_loader.log"));
            if (!log.Exists || log.LastWriteTime < gameStarted.AddSeconds(-5)) return "nao_rodou";
            string text;
            using (var fs = new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length > 256 * 1024) fs.Seek(-256 * 1024, SeekOrigin.End); // só o fim (o log só cresce)
                using var reader = new StreamReader(fs, Encoding.UTF8);
                text = reader.ReadToEnd();
            }
            // Cada processo do port que carrega o carregador escreve um bloco ("---- Carregador do Rafa"): além do jogo, os
            // auxiliares (a pré-compilação do sixmoon, o warm do VIctory AMD e do mandy) também, e esses nunca mapeiam o
            // jogo, ficam "esperando". Antes valia só o último bloco, que muitas vezes era de um auxiliar. Agora vale o
            // melhor resultado entre os blocos desta partida (o horário do bloco a partir do JOGAR).
            var blocks = text.Split("---- Carregador do Rafa").Skip(1).ToList();
            if (blocks.Count == 0) return "nao_rodou";
            var since = gameStarted.AddSeconds(-5).TimeOfDay;
            var now = DateTime.Now.TimeOfDay;
            bool InSession(string b)
            {
                // o horário vem na linha de antes do marcador (o fim do bloco anterior): pega o da primeira linha deste
                var m = System.Text.RegularExpressions.Regex.Match(b, @"(?m)^(\d{2}):(\d{2}):(\d{2})\.\d{3} ");
                if (!m.Success) return true;
                var t = new TimeSpan(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
                return since <= now ? t >= since && t <= now.Add(TimeSpan.FromMinutes(1)) : t >= since || t <= now; // virou a meia-noite
            }
            var mine = blocks.Where(InSession).ToList();
            if (mine.Count == 0) mine = [blocks[^1]];
            string Stage(string block)
            {
                var rc = System.Text.RegularExpressions.Regex.Match(block, @"victory_on_title_mapped devolveu (-?\d+)");
                if (rc.Success) return rc.Groups[1].Value == "0" ? "ligou" : "recusou_" + rc.Groups[1].Value;
                if (block.Contains("não carregou") || block.Contains("sem victory_on_title_mapped")) return "core_falhou";
                if (block.Contains("importa LoadLibraryExW")) return "sem_import";
                return "esperando";
            }
            static int Rank(string st) => st == "ligou" ? 0 : st.StartsWith("recusou_") ? 1 : st == "core_falhou" ? 2 : st == "sem_import" ? 3 : 4;
            return mine.Select(Stage).OrderBy(Rank).First();
        }
        catch { return "?"; }
    }

    /// <summary>O motivo, curto e sem caminhos de pasta (pode ter o nome da pessoa).</summary>
    private static string Note(string line)
    {
        var i = line.IndexOf("] ", StringComparison.Ordinal);
        var s = i >= 0 && i < 20 ? line[(i + 2)..] : line;
        s = System.Text.RegularExpressions.Regex.Replace(s, @"[A-Za-z]:\\[^ ;,)]*", "<pasta>");
        return s.Length > 100 ? s[..100] : s;
    }

    private static readonly System.Text.RegularExpressions.Regex FaultLine = new(@"invoker: native (0x[0-9A-Fa-f]+) faulted");
    private static readonly System.Text.RegularExpressions.Regex SelectLine = new(@"trainer: key select -> .*item \d+ of \d+ '(.*)'\s*$");
    private static readonly System.Text.RegularExpressions.Regex StepLine = new(@"trainer: (diag|atalho)\S*(?: \d+/\d+)? ([a-z]+\.[a-z0-9]+)");
    private static readonly System.Text.RegularExpressions.Regex TimeLine = new(@"^\[(\d\d):(\d\d):(\d\d)\.(\d\d\d)\]");

    private static TimeSpan TimeOf(string line)
    {
        var m = TimeLine.Match(line);
        return m.Success ? new TimeSpan(0, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value)) : TimeSpan.Zero;
    }

    /// <summary>
    /// O idioma do LDR Menu: a linha `idioma = "pt"` em [mod] do zrox.toml ao lado do .exe do port (o Z-ROX lê esse
    /// arquivo por cima das configurações que vão dentro da DLL). Muda só essa linha: o resto do arquivo (atalhos que a
    /// pessoa trocou, por exemplo) fica como está. Falhar aqui não impede o jogo: o menu fica no idioma de antes.
    /// A tecla da câmera lenta (`slow_motion` em [keys]) só é gravada se a pessoa escolheu uma no launcher.
    /// </summary>
    /// <remarks>
    /// Também solta os atalhos que batem com as teclas do port ou dos mods da página MODS instalados nele (`taken`, de
    /// <see cref="TakenKeys"/>): veja <see cref="WithFreeKeys"/>. Volta o que avisar (os atalhos desligados nesta partida).
    /// </remarks>
    public static List<string> WriteSettings(string port, string game, string lang, string slowKey, IReadOnlyList<(string Key, string Who)>? taken = null,
                                             IReadOnlyDictionary<string, string>? chosen = null, bool adapt = false)
    {
        var said = new List<string>();
        try
        {
            var dir = PortDir(port, game);
            if (dir is null || !Directory.Exists(dir)) return said;
            lang = lang is "pt" or "en" or "es" or "ru" ? lang : "pt";
            var path = Path.Combine(dir, "zrox.toml");
            var text = File.Exists(path) ? File.ReadAllText(path) : "";
            var updated = WithLanguage(text, lang);
            updated = WithChosenKeys(updated, Chosen(chosen, slowKey));
            updated = WithFreeKeys(updated, taken ?? [], said, adapt);
            if (updated != text) File.WriteAllText(path, updated, new UTF8Encoding(false));
        }
        catch { /* sem o arquivo, o menu fica no idioma de antes */ }
        return said;
    }

    /// <summary>Os atalhos do LDR Menu que o launcher pode soltar (o nome no zrox.toml e a tecla padrão, a da DLL).</summary>
    public static readonly (string Name, string Key)[] LdrShortcuts =
    [
        ("spawn_vehicle", "F5"), ("give_weapons", "F6"), ("clear_wanted", "F7"), ("never_wanted", "F8"), ("invincible", "F9"),
        ("spawn_companion", "F10"), ("spawn_prop", "F11"), ("inspect", "F12"), ("look", "Shift+F12"),
        ("teleport_waypoint", "Shift+F4"), ("free_camera", "Shift+F5"), ("first_person", "Shift+F6"), ("slow_motion", "Shift+F9"),
    ];

    /// <summary>
    /// As teclas que o port ou os mods da página MODS instalados nele já usam (a tecla, como o Z-ROX escreve, e quem usa).
    /// Com o LDR Menu ligado as duas coisas aconteciam no mesmo aperto: o F5 do Kerosene também criava um carro do LDR
    /// Menu, o F8 da câmera do larp ligava o "nunca procurado", o F10 do menu do larp criava um acompanhante, o F9 da telemetria
    /// do Whiplash NVIDIA, o invencível.
    /// </summary>
    public static List<(string Key, string Who)> TakenKeys(string port, IEnumerable<string> extraMods)
    {
        var taken = new List<(string, string)>();
        // os próprios ports (conferido nos logs e no LEIA-ME de cada um)
        // larp e os ports feitos dele (Donnie Alpha, DILIH, VODKA, MiniVi): F10 abre o menu do port, F5 liga o "a pé",
        // F6 solta/prende o mouse, F7 liga a primeira pessoa (settings/menu.rs: "F7 switches the first_person option, menu
        // open or not"), F8 é a câmera do carro e F9 o painel de desempenho (mouse.rs e overlay/perf.rs).
        // Sem isso, abrir o F10 também criava um acompanhante do LDR Menu, e o F9 do painel ligava o invencível.
        if (Larp.Is(port) || port == MiniVi.Key)
            taken.AddRange([("F10", "larp (menu do port)"), ("F5", "larp (modo a pé)"), ("F6", "larp (mouse)"),
                ("F7", "larp (primeira pessoa)"), ("F8", "larp (câmera do carro)"), ("F9", "larp (painel de desempenho)")]);
        // o sixmoon 3: F1 abre o menu dele e F4 os cheats (o launcher dele: "Os cheats ficam no F4 durante o jogo")
        if (port == Larp.Sixmoon3Key) taken.AddRange([("F1", "sixmoon 3 (menu)"), ("F4", "sixmoon 3 (cheats)")]);
        // o MiniXS também abre o menu dele com F1 e mostra o painel com F3 (LEIA-ME dele)
        if (port == MiniVi.Key) taken.AddRange([("F1", "MiniXS (menu)"), ("F3", "MiniXS (painel)")]);
        // VIctory Bogdy: F9 o painel de desempenho, F7 a primeira pessoa (LEIA-ME da v1.5.0)
        if (port == Bogdy.Key) taken.AddRange([("F9", "Bogdy (painel de desempenho)"), ("F7", "Bogdy (primeira pessoa)")]);
        // ReVIve: as mesmas do larp (gameinput/mouse.rs: F10 menu, F5 a pé, F6 mouse, F8 câmera do carro; F7 primeira pessoa;
        // F9 o painel de desempenho)
        if (port == Revive.Key)
            taken.AddRange([("F10", "ReVIve (menu do port)"), ("F5", "ReVIve (modo a pé)"), ("F6", "ReVIve (mouse)"),
                ("F7", "ReVIve (primeira pessoa)"), ("F8", "ReVIve (câmera do carro)"), ("F9", "ReVIve (painel de desempenho)")]);
        if (port == Whiplash.NvidiaKey) taken.AddRange([("F9", "Whiplash (telemetria)"), ("F10", "Whiplash (configurações)")]);
        // os mods da página MODS (as teclas da receita de cada um)
        foreach (var id in extraMods)
            switch (id)
            {
                case "kerosene": taken.Add((port == Darner.Key ? "F6" : "F5", "Kerosene")); break;
                case "protagonist-swap": taken.AddRange([("PageUp", "Protagonist Swap"), ("F5", "Protagonist Swap")]); break;
                case "vise": taken.AddRange([("F4", "VISE"), ("Insert", "VISE")]); break;
                case "menyoo": taken.Add(("F7", "Menyoo DX12")); break;
            }
        return taken;
    }

    /// <summary>A tecla que abre o LDR Menu e os atalhos, com o nome que a tela TECLAS DO MOD MENU mostra.</summary>
    public static readonly (string Name, string Key, string Label)[] LdrKeyRows =
    [
        ("menu", "F4", "Abrir o LDR Menu"),
        ("spawn_vehicle", "F5", "Criar veículo"), ("give_weapons", "F6", "Dar armas"), ("clear_wanted", "F7", "Tirar o procurado"),
        ("never_wanted", "F8", "Nunca procurado"), ("invincible", "F9", "Invencível"), ("spawn_companion", "F10", "Criar acompanhante"),
        ("spawn_prop", "F11", "Criar objeto"), ("inspect", "F12", "Ver o que tem em volta"), ("look", "Shift+F12", "O que está na minha frente"),
        ("teleport_waypoint", "Shift+F4", "Teleporte para o marcador"), ("free_camera", "Shift+F5", "Câmera livre"),
        ("first_person", "Shift+F6", "Primeira pessoa"), ("slow_motion", "Shift+F9", "Câmera lenta"),
    ];

    /// <summary>A tecla padrão (a da DLL) de um atalho do LDR Menu.</summary>
    public static string DefaultKey(string name) => LdrKeyRows.FirstOrDefault(r => r.Name == name).Key ?? "none";

    /// <summary>A marca das linhas do zrox.toml que vêm da tela TECLAS DO MOD MENU (saem quando a pessoa volta ao padrão).</summary>
    public const string ChosenMark = "# launcher-tecla";

    /// <summary>As escolhas da tela, com a tecla da câmera lenta do seletor antigo (LdrSlowKey) quando a tela não tem uma.</summary>
    public static Dictionary<string, string> Chosen(IReadOnlyDictionary<string, string>? chosen, string slowKey)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in chosen ?? new Dictionary<string, string>())
            if (LdrKeyRows.Any(r => r.Name == k) && IsChord(v) && !(k == "menu" && v == "none")) d[k] = v;
        if (!d.ContainsKey("slow_motion") && SlowKeys.Contains(slowKey)) d["slow_motion"] = slowKey;
        return d;
    }

    /// <summary>
    /// O zrox.toml com as teclas escolhidas na tela (marcadas com <see cref="ChosenMark"/>) e sem as que a pessoa voltou ao
    /// padrão. Linha que a pessoa escreveu à mão e não escolheu no launcher fica como está.
    /// </summary>
    public static string WithChosenKeys(string text, IReadOnlyDictionary<string, string> chosen)
    {
        foreach (var (name, _, _) in LdrKeyRows)
        {
            if (chosen.TryGetValue(name, out var key)) text = WithValue(text, "keys", name, key, ChosenMark);
            else if (KeyLine(text, name) is { } line && line.Contains(ChosenMark, StringComparison.Ordinal)) text = WithoutKey(text, name);
        }
        return text;
    }

    /// <summary>As teclas que a pessoa escreveu à mão no zrox.toml ao lado do port (sem as que o launcher pôs).</summary>
    public static Dictionary<string, string> HandKeys(string text)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, _, _) in LdrKeyRows)
            if (KeyLine(text, name) is { } line && !line.Contains(FreedMark, StringComparison.Ordinal) && !line.Contains(ChosenMark, StringComparison.Ordinal))
            {
                var v = System.Text.RegularExpressions.Regex.Match(line, "=\\s*[\"']?([^\"'#]*)").Groups[1].Value.Trim();
                if (IsChord(v)) d[name] = v;
            }
        return d;
    }

    public static Dictionary<string, string> HandKeys(string port, string game)
    {
        try
        {
            var dir = PortDir(port, game);
            var path = dir is null ? null : Path.Combine(dir, "zrox.toml");
            return path is not null && File.Exists(path) ? HandKeys(File.ReadAllText(path)) : new(StringComparer.OrdinalIgnoreCase);
        }
        catch { return new(StringComparer.OrdinalIgnoreCase); }
    }

    /// <summary>As teclas que o Z-ROX entende (keys.rs), sem os modificadores.</summary>
    private static readonly HashSet<string> ZroxKeys = new(
        ["Backspace", "Tab", "Enter", "Pause", "CapsLock", "Space", "PageUp", "PageDown", "End", "Home", "Left", "Up", "Right", "Down",
         "Insert", "Delete", "Comma", "Minus", "Period", "NumpadMultiply", "NumpadAdd", "NumpadSubtract", "NumpadDecimal", "NumpadDivide",
         .. Enumerable.Range(0, 10).Select(i => i.ToString()), .. Enumerable.Range(0, 10).Select(i => "Numpad" + i),
         .. Enumerable.Range('A', 26).Select(c => ((char)c).ToString()), .. Enumerable.Range(1, 12).Select(i => "F" + i)],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Um atalho que o Z-ROX lê: "none", ou Ctrl/Shift/Alt (nessa ordem, cada um uma vez) + uma tecla.</summary>
    public static bool IsChord(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        if (s == "none") return true;
        var parts = s.Split('+');
        var mods = parts[..^1];
        string[] order = ["Ctrl", "Shift", "Alt"];
        var at = mods.Select(m => Array.IndexOf(order, m)).ToArray();
        return ZroxKeys.Contains(parts[^1]) && at.All(i => i >= 0) && at.Zip(at.Skip(1)).All(p => p.First < p.Second);
    }

    /// <summary>O nome do Z-ROX de uma tecla do teclado desenhado da tela de teclas (os nomes do truekeys), ou null se ele não lê.</summary>
    public static string? ZroxKeyOf(string tkKey) =>
        tkKey.StartsWith("Num", StringComparison.Ordinal) && tkKey.Length > 3 && !tkKey.StartsWith("Numpad", StringComparison.Ordinal) ? (ZroxKeys.Contains("Numpad" + tkKey[3..]) ? "Numpad" + tkKey[3..] : null)
        : ZroxKeys.Contains(tkKey) ? ZroxKeys.First(k => k.Equals(tkKey, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>A tecla sem os modificadores ("Shift+F5" → "F5").</summary>
    public static string BaseKey(string chord) => chord.Split('+')[^1];

    /// <summary>
    /// O atalho que a tecla apertada na tela forma (o nome do Z-ROX, com Ctrl, Shift e Alt), ou null para uma tecla que ele
    /// não lê ou só um modificador (a tela espera a tecla de verdade).
    /// </summary>
    public static string? ChordOf(Avalonia.Input.Key key, Avalonia.Input.KeyModifiers mods)
    {
        string? name = key switch
        {
            >= Avalonia.Input.Key.A and <= Avalonia.Input.Key.Z => key.ToString(),
            >= Avalonia.Input.Key.D0 and <= Avalonia.Input.Key.D9 => ((char)('0' + (key - Avalonia.Input.Key.D0))).ToString(),
            >= Avalonia.Input.Key.NumPad0 and <= Avalonia.Input.Key.NumPad9 => "Numpad" + (key - Avalonia.Input.Key.NumPad0),
            >= Avalonia.Input.Key.F1 and <= Avalonia.Input.Key.F12 => "F" + (key - Avalonia.Input.Key.F1 + 1),
            Avalonia.Input.Key.Back => "Backspace", Avalonia.Input.Key.Tab => "Tab", Avalonia.Input.Key.Enter => "Enter",
            Avalonia.Input.Key.Pause => "Pause", Avalonia.Input.Key.CapsLock => "CapsLock", Avalonia.Input.Key.Space => "Space",
            Avalonia.Input.Key.PageUp => "PageUp", Avalonia.Input.Key.PageDown => "PageDown", Avalonia.Input.Key.End => "End",
            Avalonia.Input.Key.Home => "Home", Avalonia.Input.Key.Left => "Left", Avalonia.Input.Key.Up => "Up",
            Avalonia.Input.Key.Right => "Right", Avalonia.Input.Key.Down => "Down", Avalonia.Input.Key.Insert => "Insert",
            Avalonia.Input.Key.Delete => "Delete", Avalonia.Input.Key.OemComma => "Comma", Avalonia.Input.Key.OemMinus => "Minus",
            Avalonia.Input.Key.OemPeriod => "Period", Avalonia.Input.Key.Multiply => "NumpadMultiply", Avalonia.Input.Key.Add => "NumpadAdd",
            Avalonia.Input.Key.Subtract => "NumpadSubtract", Avalonia.Input.Key.Decimal => "NumpadDecimal", Avalonia.Input.Key.Divide => "NumpadDivide",
            _ => null,
        };
        if (name is null) return null;
        var pre = (mods.HasFlag(Avalonia.Input.KeyModifiers.Control) ? "Ctrl+" : "") + (mods.HasFlag(Avalonia.Input.KeyModifiers.Shift) ? "Shift+" : "")
                  + (mods.HasFlag(Avalonia.Input.KeyModifiers.Alt) ? "Alt+" : "");
        return pre + name;
    }

    /// <summary>
    /// Quem já usa a tecla deste atalho (de <see cref="TakenKeys"/>), olhando só a tecla: o larp reage ao F10 com ou sem Ctrl
    /// (mouse.rs só olha o código da tecla), então Ctrl+F10 também abriria o menu do port.
    /// </summary>
    public static string? TakenBy(string chord, IReadOnlyList<(string Key, string Who)> taken) =>
        chord == "none" ? null : taken.FirstOrDefault(t => t.Key.Equals(BaseKey(chord), StringComparison.OrdinalIgnoreCase)).Who;

    /// <summary>
    /// As teclas para onde um atalho vai sozinho quando a dele é do port, nessa ordem. Nenhum port do launcher usa estas
    /// (conferido no código do larp e nos LEIA-ME); o jogo só usa PageUp, PageDown e Delete dentro dos menus dele.
    /// </summary>
    public static readonly string[] AdaptPool = ["Home", "End", "Insert", "PageUp", "PageDown", "Delete"];

    /// <summary>Um atalho que muda de tecla num port: de onde, para onde ("none" se não sobrou tecla) e quem tem a tecla.</summary>
    public sealed record Move(string Name, string From, string To, string Who);

    /// <summary>
    /// Adapta os atalhos ao port: cada um cuja tecla é do port (com ou sem Ctrl, Shift ou Alt, porque o port olha só a
    /// tecla) vai para a primeira de <see cref="AdaptPool"/> livre, com os mesmos modificadores. `wanted` tem a tecla de
    /// cada atalho (nome → tecla, o menu junto); `movable` diz quais o launcher pode mudar (a tecla do menu nunca muda, e a
    /// que a pessoa escreveu à mão no zrox.toml também não).
    /// </summary>
    public static List<Move> Adapt(IReadOnlyDictionary<string, string> wanted, IReadOnlyList<(string Key, string Who)> taken, Func<string, bool> movable)
    {
        var moves = new List<Move>();
        bool Moves(string name) => name != "menu" && movable(name) && wanted.TryGetValue(name, out var k) && TakenBy(k, taken) is not null;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, _, _) in LdrKeyRows)
            if (wanted.TryGetValue(name, out var k) && k != "none" && !Moves(name)) used.Add(k);
        foreach (var (name, _, _) in LdrKeyRows)
        {
            if (!Moves(name)) continue;
            var from = wanted[name];
            var mods = from[..^BaseKey(from).Length];
            var to = AdaptPool.Select(p => mods + p).FirstOrDefault(c => TakenBy(c, taken) is null && !used.Contains(c)) ?? "none";
            if (to != "none") used.Add(to);
            moves.Add(new Move(name, from, to, TakenBy(from, taken)!));
        }
        return moves;
    }

    /// <summary>O nome de um port para a lista "bate com" da tela de teclas.</summary>
    public static string PortName(string port) =>
        Larp.Is(port) ? Larp.Of(port).Name : port == MiniVi.Key ? "MiniXS" : port == Whiplash.NvidiaKey ? "Whiplash NVIDIA" : port == Bogdy.Key ? Bogdy.Name : port == Revive.Key ? "ReVIve" : port;

    /// <summary>Os ports em que esta tecla é do port (sem contar os mods da página MODS, que dependem do que está instalado).</summary>
    public static List<string> PortsUsing(string chord) =>
        chord == "none" ? [] : Ports.Where(p => TakenBy(chord, TakenKeys(p, [])) is not null).ToList();

    /// <summary>A marca dos atalhos que o launcher soltou no zrox.toml (para pôr de volta quando não baterem mais).</summary>
    public const string FreedMark = "# launcher:";

    /// <summary>
    /// O zrox.toml com os atalhos do LDR Menu que batem com `taken` desligados (`"none"`, com o motivo num comentário que
    /// começa com <see cref="FreedMark"/>), e os que o launcher desligou numa partida anterior e já não batem de volta à
    /// tecla padrão (a linha sai). Um atalho que a pessoa trocou à mão fica como ela deixou. A tecla do menu (F4) nunca
    /// é solta: sem ela não há menu; o choque dela vai só como aviso. `said` recebe o que avisar.
    /// </summary>
    public static string WithFreeKeys(string text, IReadOnlyList<(string Key, string Who)> taken, List<string> said, bool adapt = false)
    {
        string? Who(string key) => taken.FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Who;
        if (adapt) return WithAdaptedKeys(text, taken, said, Who);
        var off = new List<string>();
        foreach (var (name, def) in LdrShortcuts)
        {
            var line = KeyLine(text, name);
            var mine = line is not null && line.Contains(FreedMark, StringComparison.Ordinal);
            if (line is not null && !mine)
            {
                // a pessoa (ou o seletor da câmera lenta) escolheu a tecla: só solta se ela também bate
                var value = System.Text.RegularExpressions.Regex.Match(line, "=\\s*\"([^\"]*)\"").Groups[1].Value;
                if ((name != "slow_motion" && !line.Contains(ChosenMark, StringComparison.Ordinal)) || Who(value) is not { } w0) continue;
                text = WithValue(text, "keys", name, "none");
                text = text.Replace($"{name} = \"none\"", $"{name} = \"none\" {FreedMark} {value} é do {w0}; volta sozinho");
                off.Add($"{value} ({w0})");
                continue;
            }
            if (Who(def) is { } who)
            {
                text = WithValue(text, "keys", name, "none");
                text = text.Replace($"{name} = \"none\"", $"{name} = \"none\" {FreedMark} {def} é do {who}; volta sozinho");
                off.Add($"{def} ({who})");
            }
            else if (mine) text = WithoutKey(text, name);
        }
        if (off.Count > 0) said.Add(Tr.F("LDR Menu: atalhos desligados nesta partida, porque a tecla já é de outro: {0}.", string.Join(", ", off.Distinct())));
        var menuKey = KeyLine(text, "menu") is { } ml ? System.Text.RegularExpressions.Regex.Match(ml, "=\\s*\"([^\"]*)\"").Groups[1].Value : "F4";
        if (menuKey == "F4" && Who("F4") is { } menu) said.Add(Tr.F("O {0} também abre com F4: com o LDR Menu ligado, os dois menus abrem juntos. Use um só de cada vez.", menu));
        else if (menuKey != "F4" && Who(menuKey) is { } menu2) said.Add(Tr.F("O LDR Menu abre com {0}, que também é do {1}: troque a tecla do menu em TECLAS DO MOD MENU.", menuKey, menu2));
        return text;
    }

    /// <summary>
    /// <see cref="WithFreeKeys"/> com "adaptar sozinho": o atalho que bate com o port vai para uma tecla livre (Adapt), com
    /// a mesma marca <see cref="FreedMark"/>, e volta à dele no próximo JOGAR num port onde não bate.
    /// </summary>
    private static string WithAdaptedKeys(string text, IReadOnlyList<(string Key, string Who)> taken, List<string> said, Func<string, string?> who)
    {
        var wanted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var movable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mineLines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, def, _) in LdrKeyRows)
        {
            var line = KeyLine(text, name);
            if (line is not null && line.Contains(FreedMark, StringComparison.Ordinal)) { mineLines.Add(name); line = null; }
            if (line is null) { wanted[name] = def; movable.Add(name); continue; }
            var v = System.Text.RegularExpressions.Regex.Match(line, "=\\s*[\"']?([^\"'#]*)").Groups[1].Value.Trim();
            wanted[name] = IsChord(v) ? v : def;
            // a escolhida no launcher (e a câmera lenta do seletor antigo) se adapta; a escrita à mão fica como a pessoa deixou
            if (name == "slow_motion" || line.Contains(ChosenMark, StringComparison.Ordinal)) movable.Add(name);
        }
        var moves = Adapt(wanted, taken, movable.Contains);
        var moved = new List<string>();
        var off = new List<string>();
        foreach (var (name, _, label) in LdrKeyRows)
        {
            if (moves.FirstOrDefault(m => m.Name == name) is { } m)
            {
                text = WithValue(text, "keys", name, m.To, $"{FreedMark} {BaseKey(m.From)} é do {m.Who}; volta sozinho");
                if (m.To == "none") off.Add($"{m.From} ({m.Who})");
                else moved.Add($"{Tr.T(label)} {m.From} → {m.To}");
            }
            else if (mineLines.Contains(name)) text = WithoutKey(text, name);
        }
        if (moved.Count > 0) said.Add(Tr.F("LDR Menu: atalhos trocados de tecla neste port, porque a tecla é dele: {0}.", string.Join(", ", moved)));
        if (off.Count > 0) said.Add(Tr.F("LDR Menu: atalhos desligados nesta partida, porque a tecla já é de outro: {0}.", string.Join(", ", off.Distinct())));
        var menuKey = wanted["menu"];
        if (menuKey == "F4" && who("F4") is { } menu) said.Add(Tr.F("O {0} também abre com F4: com o LDR Menu ligado, os dois menus abrem juntos. Use um só de cada vez.", menu));
        else if (menuKey != "F4" && TakenBy(menuKey, taken) is { } menu2) said.Add(Tr.F("O LDR Menu abre com {0}, que também é do {1}: troque a tecla do menu em TECLAS DO MOD MENU.", menuKey, menu2));
        return text;
    }

    /// <summary>A linha `name = ...` da seção [keys], ou null.</summary>
    private static string? KeyLine(string text, string name)
    {
        var inKeys = false;
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var l = raw.Trim();
            if (l.StartsWith('[') && l.EndsWith(']')) { inKeys = l.Equals("[keys]", StringComparison.OrdinalIgnoreCase); continue; }
            if (inKeys && l.Contains('=') && l.Split('=')[0].Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return l;
        }
        return null;
    }

    /// <summary>O texto sem a linha `name = ...` da seção [keys] (o atalho volta à tecla padrão da DLL).</summary>
    private static string WithoutKey(string text, string name)
    {
        var nl = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var inKeys = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i].Trim();
            if (l.StartsWith('[') && l.EndsWith(']')) { inKeys = l.Equals("[keys]", StringComparison.OrdinalIgnoreCase); continue; }
            if (inKeys && l.Contains('=') && l.Split('=')[0].Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) { lines.RemoveAt(i); break; }
        }
        return string.Join(nl, lines);
    }

    /// <summary>O texto de um zrox.toml com `idioma` em [mod] trocado (ou posto) para `lang`.</summary>
    public static string WithLanguage(string text, string lang) =>
        WithValue(string.IsNullOrWhiteSpace(text) ? "# Launcher do Rafa: o idioma do LDR Menu (o launcher atualiza esta linha a cada jogo).\n[mod]\n" : text, "mod", "idioma", lang);

    /// <summary>As teclas da câmera lenta que o launcher oferece, com os nomes do Z-ROX (keys.rs).</summary>
    public static readonly string[] SlowKeys = ["Shift+F9", "CapsLock", "Insert", "Delete", "Home", "End", "J", "K", "L", "O", "U", "none"];

    /// <summary>O texto de um zrox.toml com `name = "value"` trocado (ou posto) na seção.</summary>
    public static string WithValue(string text, string section, string name, string value, string? comment = null)
    {
        var line = $"{name} = \"{value}\"" + (comment is null ? "" : " " + comment);
        var nl = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        int mod = -1, end = lines.Count;
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i].Trim();
            if (l.StartsWith('[') && l.EndsWith(']'))
            {
                if (mod >= 0) { end = i; break; }
                if (l.Equals($"[{section}]", StringComparison.OrdinalIgnoreCase)) mod = i;
            }
        }
        if (mod < 0)
        {
            while (lines.Count > 0 && lines[^1].Trim() == "") lines.RemoveAt(lines.Count - 1);
            lines.AddRange(["", $"[{section}]", line, ""]);
            return string.Join(nl, lines);
        }
        for (var i = mod + 1; i < end; i++)
        {
            var key = lines[i].Split('=')[0].Trim();
            if (lines[i].Contains('=') && key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = line;
                return string.Join(nl, lines);
            }
        }
        lines.Insert(mod + 1, line);
        return string.Join(nl, lines);
    }

    /// <summary>Liga o carregador para o próximo jogo aberto (o port herda as variáveis do launcher), ou tira a variável.</summary>
    public static void SetForNextLaunch(bool on, string engine = EngineShvi, string? game = null)
    {
        Wheel.SetForNextLaunch(null); // quem abre o jogo com o volante liga de novo, depois desta
        Environment.SetEnvironmentVariable(EnvVar, on ? "1" : null);
        Environment.SetEnvironmentVariable(EngineVar, on ? NormalizeEngine(engine) : null);
        // o co-op na mesma tela: o plugin grava o estado dele em <esta pasta>\shvi (sem ela, iria para a pasta do port)
        var coop = on && game is { Length: > 0 } && NormalizeEngine(engine) == EngineCoop4;
        Environment.SetEnvironmentVariable(CoopDirVar, coop ? CoopDir(game!) : null);
        // o estado da partida passada não vale para esta (o larp-coop.exe dele apaga igual)
        if (coop) try { File.Delete(Path.Combine(ShviDirOf(game!, EngineCoop4), "probe_status.txt")); } catch { /* sem ele, tudo bem */ }
    }
}
