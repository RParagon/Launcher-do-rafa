using System.Diagnostics;

namespace LauncherDoRafa;

/// <summary>
/// Darner (github.com/tyr0nsur/Darner, GPL-3.0; a origem é codeberg.org/TrustNo1-Coder/Darner): o VIctory NVIDIA (o port
/// "nvidia" do launcher, do trustno1-coder) com o nome novo e o trabalho mais recente. A release traz um darner.exe só
/// (aceita também um zip com ele), que o launcher põe em &lt;pasta do jogo&gt;\darner e abre com
/// "darner.exe play &lt;game_scarlett_master.exe&gt;": o jogo roda dentro do darner.exe (janela da classe "Darner").
///
/// Tudo o que era VICTORY_ virou DARNER_. O "play" apaga todas as DARNER_* do ambiente, menos as de pasta, placa, log e
/// mouse (KEPT no play.rs): as opções vão pelo darner-settings.txt (o mesmo do F1) ou pelo --set, nunca pelo ambiente.
/// O launcher só grava no darner-settings.txt as escolhas do jogador (players_own no play.rs: MENU_*, DLSS_PRESET,
/// texturas, memória de vídeo, mouse, painel...): na troca de versão do arquivo o Darner tira as outras linhas DARNER_
/// (as chaves do motor) depois de uma pergunta numa janela do Windows.
///
/// A PASTA DELE NÃO É A %LOCALAPPDATA%\darner. Na primeira abertura, sem DARNER_HOME, o Darner MOVE a
/// %LOCALAPPDATA%\victory inteira para %LOCALAPPDATA%\darner e deixa um link no nome antigo (renamed::carry_over em
/// crates\darner-core\src\renamed.rs): os saves, o cache e as configurações do Victory NVIDIA, que o launcher continua
/// tendo como outro port, passariam a ser do Darner. Com DARNER_HOME (config::home_override) ele não mexe em nada: só
/// copia um victory-settings.txt que esteja na pasta DELE. Por isso o launcher sempre abre o Darner com DARNER_HOME
/// apontando para a pasta que ele cuida: %LOCALAPPDATA%\darner-ldr, ou a escolhida em PASTAS (PortData). As VICTORY_*
/// também saem do ambiente (PortEnv): o Darner copiaria a VICTORY_HOME do Victory para a DARNER_HOME que faltasse.
///
/// Sem um terminal na entrada, o Darner pula calado o download do DLSS e do FSR 3 (offer_dlss/offer_fsr): o launcher
/// roda "darner.exe get-dlss" (e "get-fsr" quando o FSR 3 vai ser usado) antes do JOGAR, uma vez.
///
/// A BASE NOVA (v2026.12.10.01 em diante; NewBaseFirst): o Darner foi refeito e o "play" (play.rs) sumiu. O jogo abre
/// com "darner.exe run &lt;game_scarlett_master.exe&gt; --execute" (apps\darner\src\main.rs, Command::Run), e o
/// "darner.exe play ..." dá "error: unrecognized subcommand 'play'" e sai na hora (report #109, 12/12). Nela:
///   - as opções ficam só no menu F1, dentro do jogo: data\7952987A\settings.ini e o menu_style.ini ao lado (as
///     escolhas do F1). O darner-settings.txt não existe mais (nenhum .rs da base nova lê ele): o CONFIGURAR do
///     launcher não grava nada para ela, só diz que as opções estão no F1;
///   - nada apaga as DARNER_* do ambiente: uma variável ganha da escolha do F1 (run.rs, menu_choices), então as do
///     AVANÇADO vão pelo ambiente, sem --set;
///   - a DARNER_HOME continua valendo (crates\darner-core\src\folders.rs): posta por fora, ela ganha do folders.txt do
///     F1, nada é movido, e os dados ficam em &lt;home&gt;\data e o cache em &lt;home&gt;\cache-next. Não existe mais o
///     renamed.rs: a base nova não leva a %LOCALAPPDATA%\victory embora;
///   - o "preload" recebe o .exe do jogo (não a pasta), e o get-dlss/get-fsr continuam iguais;
///   - as teclas do mouse e teclado ficam no controls.ini (o bindings.ini não vale mais): o launcher abre com
///     DARNER_CONTROLS_INI = &lt;home&gt;\controls.ini, o mesmo arquivo do F1 &gt; Controls (DarnerControls);
///   - o cache de shaders é o &lt;home&gt;\cache-next; o &lt;home&gt;\cache das versões antigas fica sem uso.
/// Versões antigas (até a v2026.12.08.01) continuam com o "play", que aplica as opções e os padrões do fork; o "run"
/// nelas pularia isso.
///
/// A VERSÃO NATIVA (v2026.12.23.01 em diante; NativeFirst): o darner.exe também faz do jogo um programa do Windows, na
/// pasta "native" ao lado dele (apps\darner\src\native.rs). Só o darner.exe aberto SEM NADA depois do nome faz isso
/// (main.rs, starts_bare); o "run ... --execute" continua sendo o jeito clássico. Sem argumentos ele procura o jogo ao lado
/// dele e na DARNER_GAME_DIR (bare_start.rs): o launcher abre assim, com a DARNER_GAME_DIR na pasta do jogo.
///   - a primeira vez prepara tudo antes de abrir (11 minutos num processador de 16 threads, uns 10 GB), numa janela dele
///     (classe "DarnerPreload"); parar no meio não perde nada. Driver novo: prepara os pipelines de novo;
///   - o jogo é o native\darner.exe, e o darner.exe que o abriu sai uns 10 s depois de ele começar;
///   - depois de um "Play now", um "darner.exe native-later" espera o jogo fechar e termina o preparo com prioridade ociosa:
///     tem o nome do jogo, mas não é ele (IsBackground), e segura o darner.exe (StopBackgroundAsync antes de instalar);
///   - os saves, as configurações, os logs e o get-dlss/get-fsr são os mesmos (DARNER_HOME). O log do jogo é o
///     darner-play-...-native.log, e o do preparo, o ...-native-pipelines.log;
///   - onde não dá, ele mesmo abre do jeito clássico e diz por quê no log. F1 &gt; Tools &gt; "Start the game as" ("engine" no
///     menu_style.ini) ou DARNER_ENGINE escolhem;
///   - o carregador do launcher (mod menu e volante), o truekeys e a pasta mods da DARNER_HOME não chegam nela: não há mais
///     "darner-image-..." nem DLLs da pasta do jogo, e a mods.rs dela não olha a DARNER_HOME. Com um deles, abre com o "run".
/// </summary>
public static class Darner
{
    public const string Key = "darner";
    public const string Folder = "darner";
    public const string ExeName = "darner.exe";

    /// <summary>A pasta padrão do Darner pelo launcher: não a %LOCALAPPDATA%\darner (veja acima).</summary>
    public const string DefaultFolder = "darner-ldr";

    public static string DefaultHome =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DefaultFolder);

    /// <summary>A pasta do Darner: a DARNER_HOME (a escolhida em PASTAS) ou %LOCALAPPDATA%\darner-ldr.</summary>
    public static string Home
    {
        get
        {
            var home = Environment.GetEnvironmentVariable("DARNER_HOME");
            return !string.IsNullOrWhiteSpace(home) ? home : DefaultHome;
        }
    }

    /// <summary>Onde ficam os saves (data\&lt;id do jogo&gt;\saves) e o crashes.log.</summary>
    public static string DataDir => Path.Combine(Home, "data");
    /// <summary>O cache de shaders das versões antigas (base antiga). Na base nova ele fica para trás, sem uso.</summary>
    public static string CacheDir => Path.Combine(Home, "cache");

    /// <summary>A pasta do cache de shaders da base nova (CACHE_IN_HOME no crates\darner-core\src\folders.rs).</summary>
    public const string NewCacheFolder = "cache-next";

    /// <summary>
    /// As pastas de cache que o Darner pode ter deixado na pasta dele: a da base nova (&lt;home&gt;\cache-next) e a das
    /// antigas (&lt;home&gt;\cache). Medir e limpar as duas não faz mal com qualquer versão instalada: o cache se refaz.
    /// </summary>
    public static string[] CacheDirsIn(string home) => [Path.Combine(home, NewCacheFolder), Path.Combine(home, "cache")];

    /// <summary>
    /// O cache que vale: o cache-next na base nova, o cache na antiga; sem saber a base (newBase null), o primeiro que
    /// existe (o cache-next antes), senão o cache-next.
    /// </summary>
    public static string CacheDirIn(string home, bool? newBase = null)
    {
        var (next, old) = (Path.Combine(home, NewCacheFolder), Path.Combine(home, "cache"));
        return newBase switch
        {
            true => next,
            false => old,
            null => Directory.Exists(next) || !Directory.Exists(old) ? next : old,
        };
    }
    /// <summary>darner-play-&lt;data&gt;-&lt;hora&gt;-&lt;pid&gt;.log (os dez mais novos).</summary>
    public static string LogDir => Path.Combine(Home, "logs");

    /// <summary>Onde o "get-dlss" põe os arquivos da NVIDIA (nvidia_home no play.rs) e onde o "play" procura.</summary>
    public static string StreamlineDir => Path.Combine(Home, "nvidia-sdk", "Streamline", "bin", "x64");
    /// <summary>Onde o "get-fsr" põe o FSR 3 da AMD (amd_home no play.rs).</summary>
    public static string FidelityFxDir => Path.Combine(Home, "amd-fidelityfx");

    public static bool HasDlss => File.Exists(Path.Combine(StreamlineDir, "sl.interposer.dll"));
    public static bool HasFsr =>
        File.Exists(Path.Combine(FidelityFxDir, "amd_fidelityfx_loader_dx12.dll"))
        && File.Exists(Path.Combine(FidelityFxDir, "amd_fidelityfx_framegeneration_dx12.dll"));

    /// <summary>O darner.exe instalado (o que o launcher guardou ao instalar, ou procurado na pasta dele).</summary>
    public static string? Exe(string game, string? installedExe)
    {
        if (installedExe is { Length: > 0 } && File.Exists(Path.Combine(game, installedExe))) return Path.Combine(game, installedExe);
        var root = Path.Combine(game, Folder);
        try
        {
            if (!Directory.Exists(root)) return null;
            return Directory.EnumerateFiles(root, ExeName, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3 })
                // o native\darner.exe é o jogo que o próprio Darner monta, não o port
                .Where(f => !Path.GetFileName(Path.GetDirectoryName(f)!).Equals(NativeFolder, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Length).FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>
    /// As variáveis de sempre: nada das VICTORY_*, SIXMOON_*... dos outros ports e sempre a DARNER_HOME (a pasta do
    /// launcher), para o Darner nunca levar a %LOCALAPPDATA%\victory do Victory NVIDIA. Sem as marcas *_PICKED: na base
    /// nova elas dizem "fui eu (o folders.txt do F1) que pus esta pasta", e aí a DARNER_HOME do launcher perderia para a
    /// pasta escolhida no F1 de um Darner aberto fora do launcher (folders.rs, outside/put).
    /// </summary>
    public static ProcessStartInfo With(ProcessStartInfo psi)
    {
        PortEnv.Clean(psi, Key);
        foreach (var marker in (string[])["DARNER_HOME_PICKED", "DARNER_CACHE_DIR_PICKED", "DARNER_DATA_DIR_PICKED"])
            psi.Environment.Remove(marker);
        var home = Home;
        Directory.CreateDirectory(home);
        psi.Environment["DARNER_HOME"] = home;
        return psi;
    }

    /// <summary>A primeira versão da base nova (sem o "play"): v2026.12.10.01.</summary>
    public static readonly (int, int, int, int) NewBaseFirst = (2026, 12, 10, 1);

    /// <summary>A data da etiqueta (v2026.12.11.02, darner-v2026.12.11.02...), ou null se não for uma etiqueta do Darner.</summary>
    public static (int, int, int, int)? TagDate(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(tag, @"(?<!\d)(\d{4})\.(\d{1,2})\.(\d{1,2})\.(\d{1,3})(?!\d)");
        return m.Success ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value)) : null;
    }

    /// <summary>A versão é da base nova (true), antiga (false) ou não dá para saber pela etiqueta (null).</summary>
    public static bool? NewBaseTag(string? tag) => TagDate(tag) is { } d ? d.CompareTo(NewBaseFirst) >= 0 : null;

    /// <summary>
    /// O darner.exe instalado já recusou o "play" uma vez (PlayRefused): o launcher guarda o tamanho e a data dele aqui
    /// e abre esse mesmo arquivo com o "run" daí em diante. Outro darner.exe (versão trocada) volta a decidir pela etiqueta.
    /// </summary>
    public static string RunMarkFile => Path.Combine(Home, "launcher-darner-run.txt");

    private static string Stamp(string exe)
    {
        var fi = new FileInfo(exe);
        return $"{fi.Length} {fi.LastWriteTimeUtc.Ticks}";
    }

    public static bool RememberedRun(string? exe)
    {
        try { return exe is not null && File.Exists(exe) && File.Exists(RunMarkFile) && File.ReadAllText(RunMarkFile).Trim() == Stamp(exe); }
        catch { return false; }
    }

    public static void RememberRun(string exe)
    {
        try
        {
            Directory.CreateDirectory(Home);
            File.WriteAllText(RunMarkFile, Stamp(exe));
        }
        catch { /* sem gravar: a próxima abertura tenta o "play" e cai no "run" de novo */ }
    }

    /// <summary>
    /// Abre com o "run" (base nova)? A etiqueta instalada decide (v2026.12.10.01 em diante); este darner.exe já ter
    /// recusado o "play" também. Etiqueta desconhecida: o "play", e o JOGAR troca sozinho se ele recusar.
    /// </summary>
    public static bool IsNewBase(string? tag, string? exe) => RememberedRun(exe) || NewBaseTag(tag) == true;

    /// <summary>
    /// JOGAR. Base antiga: "darner.exe play &lt;game_scarlett_master.exe&gt;" (as escolhas vêm do darner-settings.txt).
    /// Base nova: "darner.exe run &lt;game_scarlett_master.exe&gt; --execute", sem --console: o console é o do F1 (sem
    /// escolha lá, o Darner decide pela placa: Series S com 8 GB ou menos). Um --console na linha de comando passaria por
    /// cima do F1 (run.rs: console_from_command_line), e o launcher não tem mais essa opção para a base nova.
    /// </summary>
    public static ProcessStartInfo PlayInfo(string exe, string gameExe, bool newBase)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        if (newBase)
        {
            psi.ArgumentList.Add("run");
            psi.ArgumentList.Add(gameExe);
            psi.ArgumentList.Add("--execute");
        }
        else
        {
            psi.ArgumentList.Add("play");
            psi.ArgumentList.Add(gameExe);
        }
        With(psi);
        // base nova: as teclas no controls.ini da pasta do Darner, o mesmo do F1 (DarnerControls)
        return newBase ? DarnerControls.ApplyEnv(psi, exe) : psi;
    }

    // ------------------------------------------------------------------ a versão nativa

    /// <summary>A primeira versão que roda o jogo como programa do Windows: v2026.12.23.01.</summary>
    public static readonly (int, int, int, int) NativeFirst = (2026, 12, 23, 1);

    /// <summary>A pasta, ao lado do darner.exe, com o que ele monta do jogo (o programa e os shaders).</summary>
    public const string NativeFolder = "native";

    /// <summary>O único nome de executável do jogo que o darner.exe procura sozinho (bare_start.rs).</summary>
    public const string GameExe = "game_scarlett_master.exe";

    /// <summary>A classe da janela em que ele prepara os shaders (preload_ui.rs).</summary>
    public const string PrepareWindowClass = "DarnerPreload";

    public static bool HasNative(string? tag) => TagDate(tag) is { } d && d.CompareTo(NativeFirst) >= 0;

    /// <summary>A pessoa escolheu o clássico: a DARNER_ENGINE (do AVANÇADO) ganha da escolha do F1, como no is_native dele.</summary>
    public static bool PickedClassic(string? env, string? menu)
    {
        static bool? Native(string? v) => v?.Trim().ToLowerInvariant() switch { "native" => true, "classic" => false, _ => null };
        return (Native(env) ?? Native(menu)) == false;
    }

    /// <summary>A partida abre do jeito nativo? Só na versão que tem, com o jogo no nome que ele procura e sem nada que só o clássico faz.</summary>
    public static bool UseNative(string? tag, bool gameExeThere, bool modMenu, bool mods, bool wheel, bool trueKeysAlways, bool pickedClassic) =>
        HasNative(tag) && gameExeThere && !modMenu && !mods && !wheel && !trueKeysAlways && !pickedClassic;

    /// <summary>
    /// Tem um mod (.dll ou .asi) na pasta mods da DARNER_HOME? É onde a página MODS põe, e só o clássico olha essa pasta.
    /// </summary>
    public static bool HasMods(string? home = null)
    {
        try
        {
            var dir = Path.Combine(home ?? Home, "mods");
            return Directory.Exists(dir) && Directory.EnumerateFiles(dir)
                .Any(f => Path.GetExtension(f).ToLowerInvariant() is ".dll" or ".asi");
        }
        catch { return false; }
    }

    /// <summary>JOGAR na versão nativa: o darner.exe sem nenhum argumento, com o jogo na DARNER_GAME_DIR.</summary>
    /// <param name="keyboard">Liga o teclado e mouse do próprio Darner (o truekeys não entra na versão nativa).</param>
    public static ProcessStartInfo NativeInfo(string exe, string gameExe, bool keyboard)
    {
        var psi = With(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! });
        psi.Environment["DARNER_GAME_DIR"] = Path.GetDirectoryName(gameExe)!;
        if (keyboard) psi.Environment["DARNER_MNK"] = "1";
        return DarnerControls.ApplyEnv(psi, exe);
    }

    /// <summary>
    /// Um darner.exe que só termina os shaders por trás (native-later e os que ele abre, sempre com prioridade ociosa:
    /// native\prepare.rs). Tem o nome do jogo e segue aberto vários minutos depois de o jogo fechar.
    /// </summary>
    public static bool IsBackground(Process p)
    {
        try { return p.ProcessName.Equals(Key, StringComparison.OrdinalIgnoreCase) && p.PriorityClass == ProcessPriorityClass.Idle; }
        catch { return false; } // sem permissão para ver: conta como o jogo
    }

    /// <summary>
    /// Pede para o preparo por trás parar, como o próprio Darner faz ao abrir (stop_later no prepare.rs): ele segura o
    /// native\preparing.lock e olha o native\preparing.stop. O que já ficou pronto continua valendo. false = não parou.
    /// </summary>
    public static async Task<bool> StopBackgroundAsync(string game, CancellationToken ct, TimeSpan? wait = null)
    {
        var folder = Path.Combine(game, Folder, NativeFolder);
        var (held, stop) = (Path.Combine(folder, "preparing.lock"), Path.Combine(folder, "preparing.stop"));
        bool Working()
        {
            if (!File.Exists(held)) return false;
            try { using var f = new FileStream(held, FileMode.Open, FileAccess.Write, FileShare.None); return false; }
            catch (FileNotFoundException) { return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return false; }
        }
        if (!Working()) return true;
        try
        {
            File.WriteAllText(stop, "");
            var clock = Stopwatch.StartNew();
            while (Working())
            {
                if (clock.Elapsed > (wait ?? TimeSpan.FromSeconds(20))) return false;
                await Task.Delay(200, ct);
            }
            await Task.Delay(700, ct); // soltou a trava: o programa ainda está saindo e segura o darner.exe
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        finally { try { File.Delete(stop); } catch { /* o próximo preparo apaga */ } }
    }

    /// <summary>
    /// O "play" foi recusado: o darner.exe é da base nova (sem o "play") e saiu logo, com o erro do clap
    /// ("error: unrecognized subcommand 'play'"). Sem a saída (a janela preta à vista, nada no arquivo), vale o código de
    /// saída 2, que é o do clap para linha de comando errada.
    /// </summary>
    public static bool PlayRefused(string? output, int? exitCode) =>
        !string.IsNullOrWhiteSpace(output)
            ? System.Text.RegularExpressions.Regex.IsMatch(output, @"unrecognized subcommand\s+['""‘’`]?play\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            : exitCode == 2;

    /// <summary>
    /// PRÉ-COMPILAR: "darner.exe preload &lt;jogo&gt; --all --jobs N", o mesmo que o PRELOAD SHADERS do F1 dele roda por
    /// baixo da janela dele (preload_ui.rs): traduz os shaders, monta todos os pipelines que as partidas anteriores
    /// criaram e guarda na biblioteca. Sozinho ele lê o darner-settings.txt (apply_defaults), então a chave do cache é a
    /// mesma do JOGAR. Parado, continua de onde estava.
    /// </summary>
    /// <remarks>
    /// Base nova: "darner.exe preload &lt;game_scarlett_master.exe&gt; --all --jobs N" (Command::Preload: o .exe do jogo,
    /// para usar a pasta dos pipelines e as opções de pré-compilação dele; a pasta do jogo não serve).
    /// </remarks>
    public static ProcessStartInfo[] PreloadSteps(string exe, string game, string? gameExe = null, bool newBase = false)
    {
        var jobs = PreloadGuard.Jobs().ToString(); // pela RAM do PC
        var psi = ShaderPreload.Embedded(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)! });
        psi.ArgumentList.Add("preload");
        psi.ArgumentList.Add(newBase && gameExe is { Length: > 0 } ? gameExe : game.TrimEnd('\\', '/'));
        psi.ArgumentList.Add("--all");
        psi.ArgumentList.Add("--jobs");
        psi.ArgumentList.Add(jobs);
        return [With(psi)];
    }

    /// <summary>"darner.exe get-dlss" ou "get-fsr": baixa da NVIDIA / da AMD para a pasta dele (o PowerShell dele, sem janela).</summary>
    public static ProcessStartInfo FetchInfo(string exe, string command)
    {
        var psi = ShaderPreload.Embedded(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)! });
        psi.ArgumentList.Add(command);
        return With(psi);
    }

    /// <summary>
    /// Precisa do DLSS da NVIDIA: o DLSS ou a geração de quadros do DLSS ligados (o padrão do Darner é o DLSS em Quality).
    /// Sem nenhum arquivo, o Darner roda com o upscaling do próprio jogo.
    /// </summary>
    public static bool NeedsDlss(IReadOnlyDictionary<string, string> c) =>
        c.GetValueOrDefault("DARNER_MENU_DLSS") != "off"
        || (c.GetValueOrDefault("DARNER_MENU_FRAMEGEN", "0") != "0" && c.GetValueOrDefault("DARNER_MENU_FG_TYPE") is not ("fsr" or "fsr4"));

    /// <summary>
    /// Precisa do FSR 3 da AMD: geração de quadros ligada e o FSR escolhido, ou uma placa sem a geração de quadros do DLSS
    /// (ela precisa de RTX 40 ou mais nova; nas outras o Darner usa a do FSR 3, como offer_fsr pergunta).
    /// </summary>
    public static bool NeedsFsr(IReadOnlyDictionary<string, string> c, string gpu)
    {
        if (c.GetValueOrDefault("DARNER_MENU_FRAMEGEN", "0") == "0") return false;
        if (c.GetValueOrDefault("DARNER_MENU_FG_TYPE") is "fsr" or "fsr4") return true;
        return !System.Text.RegularExpressions.Regex.IsMatch(gpu, @"RTX\s*(PRO\s*)?[4-9]\d{2,3}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    // ---- base nova: as escolhas do F1 ficam em data\7952987A\menu_style.ini (crates\darner-hle\src\settings.rs,
    // menu_path/menu_values), e o que ela baixa segue o sdk_offer.rs (plan)

    /// <summary>O id do jogo: a pasta dele em data (data\7952987A\settings.ini).</summary>
    public const string TitleId = "7952987A";

    /// <summary>As opções do jogo na base nova (o F1 grava aqui).</summary>
    public static string TitleSettingsFile => Path.Combine(DataDir, TitleId, "settings.ini");

    /// <summary>As escolhas do menu F1 na base nova (CHAVE=valor, ao lado do settings.ini).</summary>
    public static string MenuFile => Path.Combine(DataDir, TitleId, "menu_style.ini");

    /// <summary>As escolhas do F1 da base nova (a última de cada chave; sem as vazias, como o menu_values dele).</summary>
    public static Dictionary<string, string> MenuValues(string? file = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var line in File.ReadAllLines(file ?? MenuFile))
            {
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var (k, v) = (line[..eq].Trim().TrimStart('\uFEFF'), line[(eq + 1)..].Trim());
                if (k.Length > 0 && v.Length > 0) values[k] = v;
            }
        }
        catch { /* sem o arquivo: os padrões dele */ }
        return values;
    }

    /// <summary>A geração da RTX (20, 30, 40, 50...), ou null sem uma RTX.</summary>
    public static int? RtxGeneration(string gpu)
    {
        var m = System.Text.RegularExpressions.Regex.Match(gpu ?? "", @"RTX\s*(?:PRO\s*)?([2-9])0\d{1,2}\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? int.Parse(m.Groups[1].Value) * 10 : null;
    }

    private enum Pick { Default, Off, Dlss, Fsr, Other }

    private static Pick Upscaler(string? v) => v?.Trim().ToLowerInvariant() switch
    {
        "off" or "0" => Pick.Off, "dlss" or "1" => Pick.Dlss, "fsr" or "2" => Pick.Fsr, "dittosr" or "3" => Pick.Other, _ => Pick.Default,
    };

    private static Pick Generator(string? v) => v?.Trim().ToLowerInvariant() switch
    {
        "dlss" or "1" => Pick.Dlss, "fsr" or "2" => Pick.Fsr, "mvfg" or "3" or "ditto" or "4" => Pick.Other, _ => Pick.Default,
    };

    private static bool GenerationOn(string? v) =>
        v?.Trim().ToLowerInvariant() is "1" or "2" or "3" or "4" or "5" or "6" or "2x" or "3x" or "4x" or "5x" or "6x";

    /// <summary>
    /// Base nova (sdk_offer.rs, plan): o DLSS da NVIDIA é usado numa RTX com o upscaler no padrão ou em DLSS, ou com a
    /// geração de quadros do DLSS (escolhida, ou o padrão numa RTX 40 ou mais nova).
    /// </summary>
    public static bool NeedsDlssNew(IReadOnlyDictionary<string, string> menu, string gpu)
    {
        var rtx = RtxGeneration(gpu);
        if (rtx is null) return false;
        var up = Upscaler(menu.GetValueOrDefault("upscaler"));
        var gen = Generator(menu.GetValueOrDefault("frame_generator"));
        return up is Pick.Dlss or Pick.Default
               || GenerationOn(menu.GetValueOrDefault("frame_generation")) && (gen == Pick.Dlss || gen == Pick.Default && rtx >= 40);
    }

    /// <summary>
    /// Base nova: o FSR da AMD é usado com o upscaler em FSR (ou no padrão sem RTX), ou com a geração de quadros do FSR
    /// (escolhida, ou o padrão numa placa sem a do DLSS: antes da RTX 40).
    /// </summary>
    public static bool NeedsFsrNew(IReadOnlyDictionary<string, string> menu, string gpu)
    {
        var rtx = RtxGeneration(gpu);
        var up = Upscaler(menu.GetValueOrDefault("upscaler"));
        var gen = Generator(menu.GetValueOrDefault("frame_generator"));
        return up == Pick.Fsr || up == Pick.Default && rtx is null
               || GenerationOn(menu.GetValueOrDefault("frame_generation")) && (gen == Pick.Fsr || gen == Pick.Default && !(rtx >= 40));
    }

    /// <summary>Base nova: os três arquivos da AMD que o get-fsr dela baixa (fetched.rs, AMD_FILES).</summary>
    public static bool HasFsrNew =>
        new[] { "amd_fidelityfx_loader_dx12.dll", "amd_fidelityfx_upscaler_dx12.dll", "amd_fidelityfx_framegeneration_dx12.dll" }
            .All(f => File.Exists(Path.Combine(FidelityFxDir, f)));
}

/// <summary>
/// Lê e grava o mesmo arquivo que o menu F1 do Darner usa: darner-settings.txt na pasta do Darner. Só as escolhas do
/// jogador (as que a pergunta de versão do Darner nunca tira); as opções e os valores são os do F1 dele
/// (ITEMS em crates\darner-gpu\src\host\menu.rs), e o primeiro valor de cada uma é o padrão dele. As outras (luz,
/// painel por partes, teclas, as chaves avançadas) continuam só no F1, dentro do jogo.
/// </summary>
public static class DarnerSettings
{
    private static readonly (string, string)[] OffOn = [("", "Desligado"), ("1", "Ligado")];

    public static string FilePath => Path.Combine(Darner.Home, "darner-settings.txt");

    private static readonly SettingsFile File = new(() => FilePath, "DARNER_");

    public static readonly VictoryOption[] Options =
    [
        new("DARNER_MENU_CONSOLE", "Perfil de console", "Series S é mais leve e mais suave na imagem.",
            [("series-x", "Series X"), ("series-s", "Series S (mais rápido)")], Section: "IMAGEM"),
        new("DARNER_MENU_RES", "Resolução (Series X)", "Tamanho da imagem no perfil Series X.",
            [("1440", "2560x1440"), ("1080to1440", "1080p → 1440p"), ("4k", "3840x2160")],
            OnlyWhenVar: "DARNER_MENU_CONSOLE", OnlyWhenValue: "series-x"),
        // sem 1080 no Series S: com a cena em 1920x1080 o jogo fecha nas telas de abertura (S_MODES no menu.rs)
        new("DARNER_MENU_S_RES", "Resolução (Series S)", "Fora de 720 precisa de DLSS ligado.",
            [("720", "1280x720 (do jogo)"), ("626", "1113x626"), ("540", "960x540"), ("360", "640x360 (mais rápido)")],
            OnlyWhenVar: "DARNER_MENU_CONSOLE", OnlyWhenValue: "series-s"),
        new("DARNER_MENU_DLSS", "DLSS", "Qualidade do upscaling da NVIDIA. Desligado usa o do próprio jogo. No Series S, o DLAA fecha o jogo: use outro modo.",
            [("quality", "Quality"), ("balanced", "Balanced"), ("performance", "Performance"), ("ultraperformance", "Ultra Performance"),
             ("dlaa", "DLAA (nativo)"), ("off", "Desligado")]),
        new("DARNER_DLSS_PRESET", "Modelo do DLSS", "Padrão: o que vem com o jogo. Automático: o que a NVIDIA recomenda para cada modo (M no Performance, L no Ultra Performance, K nos outros). Imagem estranha? Volte ao Padrão.",
            [("", "Padrão"), ("auto", "Automático (pelo modo)"), ("k", "K"), ("j", "J"), ("m", "M"), ("l", "L")]),
        new("DARNER_MENU_RT", "Ray tracing", "Desligado é o padrão e o mais rápido. Software: o do próprio jogo, nos shaders. Hardware: os núcleos de ray tracing da placa (em teste).",
            [("off", "Desligado"), ("software", "Software"), ("hardware", "Hardware (em teste)")]),
        new("DARNER_MENU_FRAMEGEN", "Geração de quadros", "Acima de 2x precisa de RTX 50. RTX 20/30 e outras: no máximo 2x (FSR 3).",
            [("0", "Desligada"), ("2", "2x"), ("3", "3x"), ("4", "4x"), ("5", "5x"), ("6", "6x (máximo)")], Section: "DESEMPENHO"),
        new("DARNER_MENU_FG_TYPE", "Tipo de geração de quadros", "AUTO: DLSS se a placa tiver, senão FSR 3.",
            [("auto", "Automático"), ("dlss", "DLSS"), ("fsr", "FSR 3 (placas antigas)"), ("fsr4", "FSR 4 (experimental)")]),
        new("DARNER_MFG_UNLOCKER", "MFG Unlocker (mod, RTX 20/30)", "Mod de terceiros, não suportado pela NVIDIA. Se o jogo falhar, desligue.", OffOn),
        new("DARNER_MENU_FPS", "Limite de FPS", "30 é o limite original do jogo.",
            [("1000", "Sem limite"), ("120", "120"), ("60", "60"), ("30", "30 (do jogo)")]),
        new("DARNER_TEXTURE_QUALITY", "Qualidade das texturas", "Abaixo de Completa, as texturas grandes perdem o maior nível: usam menos memória de vídeo.",
            [("", "Completa"), ("high", "Alta"), ("medium", "Média"), ("half", "Metade"), ("low", "Baixa (um quarto)")]),
        new("DARNER_VRAM_BUDGET_MB", "Limite de memória de vídeo", "Automático serve para quase todos. Um limite menor ajuda placas com pouca memória de vídeo a não travar.",
            [("", "Automático"), ("4096", "4 GB"), ("6144", "6 GB"), ("8192", "8 GB"), ("10240", "10 GB"), ("12288", "12 GB")]),
        new("DARNER_CONTROLS", "Controles", "Automático: controle e teclado juntos. Teclado: só mouse e teclado. Controle: só o controle. DualSense: o controle do PS5 direto.",
            [("", "Automático"), ("keyboard", "Teclado"), ("gamepad", "Controle"), ("dualsense", "DualSense (nativo)")], Section: "CONTROLES"),
        new("DARNER_MNK", "Mouse e teclado", "Teclas e sensibilidade no bindings.ini (na mesma pasta das configurações).", OffOn),
        new("DARNER_MOUSE_CAPTURE", "Prender o mouse na janela", "", OffOn),
        new("DARNER_IME_ENGLISH", "Teclado em inglês", "", OffOn),
        new("DARNER_FULLSCREEN", "Tela cheia (sem borda)", "", OffOn, Section: "SISTEMA"),
        new("DARNER_FPS_LINE", "FPS no topo da tela", "", [("1", "Ligado"), ("0", "Desligado")]),
        new("DARNER_PANEL", "Painel de estatísticas (F3)", "Também abre e fecha com F3 no jogo.", [("0", "Desligado"), ("1", "Ligado")]),
    ];

    /// <summary>
    /// As opções do CONFIGURAR: nenhuma para a base nova (ela não lê o darner-settings.txt; as opções ficam no F1 do
    /// jogo, e a tela diz isso), as de sempre para as versões antigas.
    /// </summary>
    public static VictoryOption[] OptionsFor(bool newBase) => newBase ? [] : Options;

    /// <summary>Valor atual de cada opção, como o Darner vai usar ao iniciar: o do arquivo ou o padrão dele.</summary>
    public static Dictionary<string, string> Current()
    {
        var file = File.Read().ToDictionary(p => p.Key, p => p.Value);
        return Options.ToDictionary(o => o.Var,
            o => file.TryGetValue(o.Var, out var v) && o.Values.Any(x => x.Value == v) ? v : o.Values[0].Value);
    }

    /// <summary>Grava só o que mudou, mantendo as opções avançadas do F1 (e a linha da versão do arquivo).</summary>
    public static void Save(IReadOnlyDictionary<string, string> changed) => File.Save(changed);

    /// <summary>Volta tudo ao padrão do Darner (apaga o arquivo, como diz o README dele).</summary>
    public static void Reset() => File.Reset();
}
