using System.Globalization;
using System.ComponentModel;
using System.Diagnostics;

namespace LauncherDoRafa;

/// <summary>
/// larp (git.larpcity.xyz/larpcity/larp, antes github.com/gamingwithhomie/larp; o "Community Enhanced Fork" do larp da CNF): camada de compatibilidade que
/// roda o jogo de Xbox Series no D3D12 do PC, com DLSS, FSR, geração de quadros e o menu F10 deles. Código aberto
/// (GPL-3.0-or-later). Dois pacotes, dois ports: "larp" (o de NVIDIA) e "larpamd" (o de AMD, o mesmo programa compilado
/// para Radeon, ainda marcado como pré-lançamento por eles). O backup-larp.yml guarda cada pacote completo aqui como
/// "larp-&lt;tag&gt;" e "larpamd-&lt;versão&gt;". Ficam em &lt;pasta do jogo&gt;\larp e &lt;pasta do jogo&gt;\larp-amd (o zip traz Larp\bin\larp.exe).
///
/// O launcher abre o larp.exe direto, como o bin\launch.ps1 deles (o series-x.cmd e o series-s.cmd):
///   run "&lt;jogo&gt;\game_scarlett_master.exe" --execute [--console series-s] [--stream-budget N] -- [-skipToIIS]
/// Não tem pré-compilação separada: o larp monta os shaders na primeira vez que o jogo abre (e guarda no cache).
/// Saves, ajustes do F10 e cache ficam em %LOCALAPPDATA%\larp (ou larp-amd), e não na pasta do pacote como no script
/// deles: assim uma versão nova (que entra numa pasta limpa) não leva os saves junto.
///
/// O "shader heap" do driver da NVIDIA (larp.exe nv-profile --mb 1024|2048, o perfil "Larp (shader heap)", que evita o
/// travamento 0x887A0005) só muda com a permissão de administrador que o Windows pede na hora, nunca escondido.
/// </summary>
public sealed class LarpPort
{
    public required string Key { get; init; }
    public required string Folder { get; init; }
    public required string Name { get; init; }
    public required bool Nvidia { get; init; }
    /// <summary>O fork do iceboerg00 (larp-amd): os mesmos comandos, com os padrões do launch.ps1 dele.</summary>
    public bool Ice { get; init; }
    /// <summary>
    /// O Donnie Alpha (github.com/RParagon/Donnie, pasta alpha/): o larp (v1.3.1-rc.4 desde o Alpha 1.1.0) com as correções do
    /// painel, o melhor do Clancy e a marca do Donnie. Os mesmos comandos do larp e as opções dele mais as do Alpha
    /// (Larp.AlphaNvidiaOptions); o programa é o donnie-alpha.exe, e só abre com LAUNCHERDORAFA_DONNIE=1.
    /// </summary>
    public bool Alpha { get; init; }
    /// <summary>
    /// O larp DILIH (github.com/RicerBoy/DropItLikeItsHot): o larp da CNF com o trabalho do DropItLikeItsHot. Os mesmos
    /// comandos do bin\launch.ps1 da CNF; o larp.exe dele não tem o "nv-profile" (nem o shader de sombra do larp), então
    /// fica sem as opções de DRIVER. O MFG Unlocker (LARP_MFG_UNLOCKER) é de terceiros e fica desligado, como no padrão dele.
    /// </summary>
    public bool Dilih { get; init; }
    /// <summary>
    /// O VODKA (github.com/skuza-oss/vodka): outro fork do larp, feito para NVIDIA RTX (nas Radeon RX 6000 ou mais nova, em teste desde a v0.7.7). O programa é o vodka.exe, na raiz do
    /// pacote (com shader-replace, D3D12, dlss, fsr e streamline ao lado: o backup-vodka.yml junta os runtimes que o
    /// get-runtimes.ps1 deles baixa). Os mesmos comandos do larp; o shader heap do driver é o "vodka.exe nvprofile", como
    /// o launcher deles faz a cada JOGAR. O MFG Unlocker (de terceiros) fica de fora.
    /// </summary>
    public bool Vodka { get; init; }
    /// <summary>
    /// O sixmoon 3 (git.sixmoon.org/SrMoon/sixmoon, vitrine em github.com/srmooon/sixmoon3): a terceira geração do sixmoon,
    /// refeita sobre o motor do larp, GPL-3.0-or-later. Os mesmos comandos, com SIXMOON_* no lugar das LARP_* e o "play"
    /// (o que os launchers dele chamam: prepara os shaders antes) no lugar do "run --execute". O sixmoon.exe fica na raiz
    /// do pacote; o DLSS e o D3D12 (Agility SDK) não vêm no zip: o próprio sixmoon.exe baixa da NVIDIA e do nuget.org
    /// ("get-dlss" e "get-d3d12"), e o launcher pede isso antes da primeira partida. Um programa para cada marca de placa no
    /// mesmo pacote (<see cref="Sixmoon3ExeFor"/>); 10 GB de vídeo no mínimo.
    /// </summary>
    public bool Sixmoon3 { get; init; }
    /// <summary>
    /// O Clancy (github.com/ka1qux/clancy-larp): feito sobre o larp-amd do iceboerg, com tudo renomeado (clancy.exe em
    /// bin\, CLANCY_* no lugar das LARP_*), para qualquer placa moderna (AMD, NVIDIA, Intel Arc). Os mesmos comandos:
    /// "run &lt;jogo&gt; --execute --console series-x|series-s [--stream-budget N]". O zip deles não traz os runtimes (o
    /// launcher deles baixa): o backup-clancy.yml junta o D3D12, o FSR e o DLSS com o SHA-256 que o código deles fixa.
    /// O shader heap do driver da NVIDIA é o "clancy.exe nv-profile --mb 2048" (o README deles pede 2048 em toda NVIDIA).
    /// </summary>
    public bool Clancy { get; init; }
    /// <summary>
    /// O 4 Players Co-op (github.com/vyksav/4PlayersCoop, GPL-3.0-or-later): o co-op do modo história na mesma tela, de 2
    /// a 4 pessoas num PC só (os amigos são clones do personagem, cada um com o seu controle). É o larp v1.2.4 com o
    /// larp-coop.exe dele em bin\ (o larp com a página dos 4 controles e a câmera dividida) e o ScriptHook VI dele em
    /// runtime\shvi, com o plugin story_probe.asi. Abre como o scripts\launch-coop.ps1 deles. O backup-coop4.yml junta
    /// o pacote do larp v1.2.4 guardado aqui com a release deles (conferida pelo SHA-256 que o BUILD.md deles publica).
    /// </summary>
    public bool Coop4 { get; init; }
    /// <summary>
    /// O Sherex AMD (github.com/lyrio4148-code/Sherex-AMD, GPL-3.0): o motor do VODKA (vodka.exe) com o tradutor de shaders
    /// do canal AMD do larp e a correção da trava que o VODKA tem nas Radeon. Segue cada versão do VODKA sozinho (as tags
    /// terminam em .28). O pacote já traz tudo ao lado do vodka.exe (shader-replace-amd-wide, D3D12, fsr): o backup daqui
    /// só tira a pasta de cima. Abre como o JOGAR-sem-launcher.cmd deles, com as mesmas LARP_* e a mesma pasta
    /// (%LOCALAPPDATA%\sherex-amd), e nada da NVIDIA do VODKA (o nvprofile e o DLSS ficam de fora).
    /// </summary>
    public bool Sherex { get; init; }
    /// <summary>
    /// O Radeon City (github.com/Motatech2009/RadeonCity, o motor GPL-3.0): o Sherex AMD 2.4.28 com o motor dele
    /// (vodka-radeoncity-&lt;versão&gt;.exe, feito sobre o vodka.exe do Sherex) e perfis medidos numa RX 7600 de 8 GB para 30
    /// fps. O launcher deles copia o motor para a pasta do Sherex 2.4.28 e abre como o Sherex, com mais LARP_* (as
    /// LARP_RC_* do motor, a cidade a 75%, o FSR do perfil). O backup-radeoncity.yml junta o Sherex 2.4.28 guardado aqui
    /// com o motor da release deles (conferido pelo RUNTIME\SHA256.txt) e põe o motor no lugar do vodka.exe. Também é
    /// Sherex (as mesmas LARP_* de base, o mesmo F10); o que muda está em <see cref="Larp.RadeonCityEnv"/>.
    /// </summary>
    public bool RadeonCity { get; init; }
    /// <summary>
    /// O Port Gellhorn (github.com/luannzin/port-gellhorn, GPL-3.0): o larp AMD v1.2.3-amd.2 com o larp-rx7600.patch dele,
    /// feito e medido num PC fraco (RX 7600 de 8 GB, Xeon antigo, 16 GB). O pacote do motor (engine-v&lt;versão&gt;) é
    /// o larp.exe na raiz com fsr\, shader-replace\ e presets\larp-rx7600.txt; o D3D12 o launcher deles baixa da
    /// Microsoft, e o backup-gellhorn.yml junta com o SHA-256 que o engine.rs deles fixa. Abre como o play.rs deles: as
    /// LARP_* do preset (lido do pacote, então cada versão traz as suas), sempre --console (Series S por padrão), o
    /// Series S em 1920x1080, teclado e mouse e sem o "-- -skipToIIS" (a abertura sai pela LARP_SKIP_INTRO).
    /// </summary>
    public bool Gellhorn { get; init; }
    /// <summary>
    /// O Whiskey (github.com/nerofrizzy/Whiskey, GPL-3.0): o VODKA (base v0.7.0) com shaders e ajustes para 4K nativo nas
    /// NVIDIA RTX, renomeado: o programa é o whiskey.exe, na raiz do pacote (whiskey-win64.zip, com a shader-replace e o
    /// scripts\get-runtimes.ps1 do VODKA). Tudo o mais é o VODKA (Vodka = true): as mesmas LARP_*, o mesmo "nvprofile",
    /// as mesmas opções. O código só sai no whiskey-source.zip de cada release (o repositório tem só o README): o
    /// backup-whiskey.yml guarda esse zip junto.
    /// </summary>
    public bool Whiskey { get; init; }
    /// <summary>
    /// O Vodka Continued (git.gtahub.st/ClemEsBot1/vodka-continued, GPL-3.0-or-later): a continuação do VODKA depois que o
    /// skuza parou (v0.9.2), renomeada: o programa é o vodka-continued.exe, na raiz do pacote. Tudo o mais é o VODKA
    /// (Vodka = true): as mesmas LARP_*, o mesmo "nvprofile", o mesmo settings.ini. O launcher abre o renderizador
    /// "Legacy" (o de sempre); o "Native" (native\vodka-native.exe) é outro programa, tem a preparação dele e, segundo o
    /// próprio autor, ainda para depois de 20 a 50 minutos em algumas NVIDIA: esse fica no launcher deles.
    /// </summary>
    public bool Continued { get; init; }
    /// <summary>
    /// O Tequila (recompdev/tequila, GPL-3.0-or-later): outro fork do VODKA para NVIDIA RTX, com o tequila.exe na raiz do
    /// pacote. Os mesmos comandos, as mesmas LARP_* e o mesmo "nvprofile" (Vodka = true), menos algumas linhas do F10 do
    /// VODKA que ele não tem (Larp.NotInTequila). O tequila.exe também sabe abrir a "versão nativa", que prepara o jogo
    /// por até 40 minutos na primeira vez e ainda é experimental: o launcher pede sempre a clássica (LARP_ENGINE), que é
    /// o padrão do autor; a nativa fica no launcher deles.
    /// </summary>
    public bool Tequila { get; init; }
    /// <summary>
    /// O VODKA RDNA (github.com/VGLALALA/vodka-rdna, GPL-3.0-or-later): o VODKA feito para rodar nas Radeon (no VODKA elas
    /// caem montando os shaders). O mesmo vodka.exe e as mesmas LARP_* (Vodka = true, Nvidia = false): sem o nvprofile e
    /// sem DLSS, com o ray tracing em hardware (LARP_RT=hardware), como o launcher deles. O zip deles (vodka-rdna-win64.zip)
    /// não traz os shaders nem os runtimes: o backup-vodkardna.yml roda o get-runtimes.ps1 do pacote (os shaders do VODKA
    /// v0.6.1, D3D12, FSR, SDL3), como o play.ps1 deles faz na primeira vez.
    /// </summary>
    public bool VodkaRdna => Vodka && !Nvidia;
    /// <summary>
    /// O Project Kovak (github.com/wagnur/Project-Kovak, GPL-3.0-or-later): o VODKA com tudo renomeado para Kovak (o
    /// kovak.exe, os comandos iguais: "run ... --execute --console", "nvprofile", "prepare-shaders") e as variáveis
    /// KOVAK_* no lugar das LARP_*. Tudo o mais é o VODKA (Vodka = true): as LARP_* que o launcher põe viram KOVAK_* no
    /// fim do PlayInfo (RenameLarpVars), e o que vem depois dele usa o Var. O pacote (kovak-win64.zip) traz o kovak.exe
    /// na raiz com a shader-replace; os runtimes o backup-kovak.yml junta pelo scripts\get-runtimes.ps1 do pacote. Abre
    /// como o launcher deles (process.rs): Series S a não ser o Series X escolhido, a pasta do jogo (KOVAK_GAME_DIR) e o
    /// ray tracing em hardware (KOVAK_RT=hardware). Feito para NVIDIA RTX; nas Radeon (RDNA 2 em diante) é experimental.
    /// </summary>
    public bool Kovak { get; init; }

    /// <summary>
    /// O Yotikz (github.com/Kosko4578/yotikz, do yotikz_0, GPL-3.0-or-later): um fork do larp (o yotikz.exe tem os mesmos
    /// comandos: "run ... --execute --console --stream-budget", "nvprofile") com o teclado e mouse do Darner e feito para
    /// placas de 8 GB e PCs de 16 GB; NVIDIA e AMD. Lê só YOTIKZ_*, com outros nomes que o larp (não é um larp renomeado):
    /// o JOGAR monta tudo à parte, no <see cref="YotikzInfo"/>, como o Yotikz.exe deles (apps\launcher\src\play.rs). O
    /// pacote do backup-yotikz.yml traz bin\yotikz.exe com o DLSS, o Streamline e o FSR em bin\ (o zip deles não traz,
    /// o app deles baixa) e sem o Yotikz.exe deles (o app: mesmo nome que o yotikz.exe no Windows). Sem a página MODS
    /// (o núcleo novo dele não carrega mods), mas com o truekeys e o mod menu (o LDR Menu, pelo d3dcompiler_47.dll).
    /// </summary>
    public bool Yotikz { get; init; }

    /// <summary>
    /// O Palmline (github.com/DismalWraps/Palmline, GPL-3.0-or-later): um fork do larp com tudo renomeado (o palmline.exe
    /// com os mesmos comandos: "run ... --execute --console --stream-budget", "nv-profile --mb", "shaders", "warm") e as
    /// variáveis PALMLINE_* no lugar das LARP_*: as LARP_* que o launcher põe viram PALMLINE_* no fim do PlayInfo
    /// (RenameLarpVars), e o que vem depois dele usa o Var. Menu de ajustes no F1, o mod menu do Raxu no F2 e o painel de
    /// desempenho no F9. O pacote do backup-palmline.yml traz o palmline.exe com a shader-replace, a builtin e o D3D12
    /// ao lado. Antes da primeira partida de cada versão, o JOGAR roda o "shaders" e o "warm --used" (como o launcher
    /// deles: prepara uma vez). Sem a página MODS (ele só carrega mod com o código-fonte junto) e sem o mod menu do
    /// launcher (já tem o dele no F2).
    /// </summary>
    public bool Palmline { get; init; }

    /// <summary>
    /// O Larp More Better (git.gtahub.st/larp-more-better/larp-more-better, com cópia no GitHub; GPL-3.0-or-later): o
    /// larp-frontier ("Epoch-3 Frontier") com os ajustes deles, para NVIDIA e AMD (o pacote "universal"). O mesmo larp.exe
    /// em bin\, os mesmos comandos e as mesmas LARP_*. São dois formatos de pacote, e o launcher abre os dois: até a
    /// v0.6.3, como o bin\launch.ps1 deles, com os padrões que ele põe sempre (<see cref="MoreBetterEnvironment"/>); da
    /// v0.7 em diante, como o larp-launcher.exe deles, com o F10 no lmb.toml (<see cref="MoreBetterPackage"/>). O
    /// backup-larpmb.yml confere pelo SHA256SUMS da release e guarda o zip inteiro (a v0.6.3 vem em partes no GTA HUB).
    /// </summary>
    public bool MoreBetter { get; init; }

    /// <summary>
    /// O Kelvaroq (github.com/fablinoo/kelvaroq, GPL-3.0-or-later): um motor feito sobre o larp, com tudo renomeado (o
    /// kelvaroq-engine.exe em native\, os mesmos comandos "run ... --console ... --execute") e as variáveis KELVAROQ_*.
    /// Para NVIDIA RTX 20 ou mais nova, Radeon RX 6000 ou mais nova e Intel Arc. O autor não publica releases: o pacote
    /// pronto fica na pasta bin\ do repositório, e o backup-kelvaroq.yml guarda essa pasta a cada versão nova. O JOGAR
    /// monta tudo à parte, no <see cref="KelvaroqInfo"/>, como o native.rs e o App.cs do launcher deles. Configurações no
    /// F10. Sem a página MODS e sem o mod menu do launcher (o carregador dele é outro).
    /// </summary>
    public bool Kelvaroq { get; init; }

    /// <summary>O nome do programa no pacote: larp.exe, ou donnie-alpha.exe no Donnie Alpha.</summary>
    public string ExeFile => Kelvaroq ? Larp.KelvaroqExeName : Palmline ? Larp.PalmlineExeName : Yotikz ? Larp.YotikzExeName : Alpha ? Larp.AlphaExeName : Coop4 ? Larp.Coop4ExeName : Clancy ? Larp.ClancyExeName : Kovak ? Larp.KovakExeName : Whiskey ? Larp.WhiskeyExeName : Tequila ? Larp.TequilaExeName : Continued ? Larp.VodkaContExeName : Vodka || Sherex ? Larp.VodkaExeName : Sixmoon3 ? Larp.Sixmoon3ExeName : Larp.ExeName;

    /// <summary>A pasta dele: a escolhida em PASTAS, ou %LOCALAPPDATA%\larp, \larp-amd... (só deste port).</summary>
    public string Home => PortData.ChosenOr(Key, DefaultHome);
    // o sixmoon 3 usa a pasta da janela dele (%LOCALAPPDATA%\sixmoon2): os saves, o login da nuvem e as conquistas são os
    // mesmos pelo JOGAR (a janela) e pelo JOGAR DIRETO
    public string DefaultHome => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Sixmoon3 ? "sixmoon2" : Folder);
    public string DataDir => Path.Combine(Home, "data");
    public string CacheDir => Path.Combine(Home, "cache");

    /// <summary>O larp.exe instalado (o que o launcher guardou ao instalar, ou procurado na pasta).</summary>
    public string? Exe(string game, string? installedExe)
    {
        if (installedExe is { Length: > 0 } && File.Exists(Path.Combine(game, installedExe))
            && (!Yotikz || string.Equals(Path.GetFileName(Path.GetDirectoryName(Path.Combine(game, installedExe))), "bin", StringComparison.OrdinalIgnoreCase)))
            return Path.Combine(game, installedExe);
        var root = Path.Combine(game, Folder);
        try
        {
            if (!Directory.Exists(root)) return null;
            // o Yotikz: só o bin\yotikz.exe (no Windows o Yotikz.exe do app deles, na raiz, tem o mesmo nome)
            return Directory.EnumerateFiles(root, ExeFile, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3 })
                .Where(f => !Yotikz || string.Equals(Path.GetFileName(Path.GetDirectoryName(f)), "bin", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Length).FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>A pasta do pacote (a "Larp", acima da bin): é onde o script deles roda e onde fica o controls.ini.</summary>
    public static string PackageDir(string exe)
    {
        var bin = Path.GetDirectoryName(exe)!;
        return string.Equals(Path.GetFileName(bin), "bin", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(bin)! : bin;
    }

    public VictoryOption[] Options => Kelvaroq ? Larp.KelvaroqOptions : MoreBetter ? Larp.MoreBetterOptions : Palmline ? Larp.PalmlineOptions : Yotikz ? Larp.YotikzOptions : Alpha ? (Nvidia ? Larp.AlphaNvidiaOptions : Larp.AlphaAmdOptions) : Coop4 ? Larp.Coop4Options : Clancy ? Larp.ClancyOptions : RadeonCity ? Larp.RadeonCityOptions : Sherex ? Larp.SherexOptions : Gellhorn ? Larp.GellhornOptions : Ice ? Larp.IceOptions : Dilih ? Larp.DilihOptions : Vodka ? (Kovak ? Larp.KovakOptions : Tequila ? Larp.TequilaOptions : Whiskey ? Larp.WhiskeyOptions : Nvidia ? Larp.VodkaOptions : Larp.VodkaRdnaOptions) : Sixmoon3 ? Larp.Sixmoon3Options : Nvidia ? Larp.NvidiaOptions : Larp.AmdOptions;

    public Dictionary<string, string> Store(Settings s) =>
        Kelvaroq ? s.KelvaroqOptions : MoreBetter ? s.LarpMbOptions : Palmline ? s.PalmlineOptions : Yotikz ? s.YotikzOptions : Alpha ? (Nvidia ? s.DonnieAlphaOptions : s.DonnieAlphaAmdOptions) : Coop4 ? s.Coop4Options : Clancy ? s.ClancyOptions : RadeonCity ? s.RadeonCityOptions : Sherex ? s.SherexOptions : Gellhorn ? s.GellhornOptions : Ice ? s.LarpIceOptions : Dilih ? s.LarpDilihOptions : Vodka ? (Tequila ? s.TequilaOptions : Continued ? s.VodkaContOptions : Whiskey ? s.WhiskeyOptions : Kovak ? s.KovakOptions : Nvidia ? s.VodkaOptions : s.VodkaRdnaOptions) : Sixmoon3 ? s.Sixmoon3Options : Nvidia ? s.LarpOptions : s.LarpAmdOptions;

    public Dictionary<string, string> Current(Settings s) =>
        Options.ToDictionary(o => o.Var, o => Store(s).GetValueOrDefault(o.Var, ""));

    /// <summary>
    /// O game_scarlett_master.exe é de 64 bits (PE32+)? O larp só carrega esse; um de 32 bits (o instalador ou o atalho de
    /// um repack no lugar do jogo) fecha na hora com "unsupported image: expected PE32+, found Pe32". false = 32 bits,
    /// null = não deu para ler (falta o arquivo ou está preso): aí o larp diz o motivo.
    /// </summary>
    public static bool? GameIs64Bit(string game) => Is64BitExe(Path.Combine(game.TrimEnd('\\', '/'), GameExe));

    private const string GameExe = "game_scarlett_master.exe";

    /// <summary>O jogo de verdade tem uns 115 MB; o instalador ou o atalho de um repack, bem menos.</summary>
    private const long MinGameBytes = 50L << 20;

    /// <summary>
    /// A pasta do jogo tem um game_scarlett_master.exe de 32 bits: procura o de 64 bits de verdade perto dela (o repack
    /// que deixa o jogo numa subpasta, ou a pasta escolhida um nível abaixo do jogo). Primeiro dentro da pasta (até 3
    /// níveis), depois nas vizinhas (a pasta de cima, até 2 níveis). Só aceita um com o tamanho do jogo e com as DLLs
    /// dele ao lado. null = não achou.
    /// </summary>
    public static string? FindRealGame(string game)
    {
        var root = game.TrimEnd('\\', '/');
        var tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parent = Path.GetDirectoryName(root);
        foreach (var (dir, depth) in parent is null ? [(root, 3)] : new[] { (root, 3), (parent, 2) })
        {
            IEnumerable<string> found;
            try
            {
                found = Directory.EnumerateFiles(dir, GameExe, new EnumerationOptions
                    { RecurseSubdirectories = true, MaxRecursionDepth = depth, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive });
            }
            catch { continue; }
            string? best = null;
            try
            {
                foreach (var exe in found)
                {
                    if (!tried.Add(exe)) continue;
                    var folder = Path.GetDirectoryName(exe)!;
                    if (new FileInfo(exe).Length < MinGameBytes || Is64BitExe(exe) != true) continue;
                    if (!Directory.EnumerateFiles(folder, "*.dll").Any()) continue; // só o exe solto: não roda
                    // o da versão que os ports rodam (1.0.2.1) primeiro
                    if (new FileInfo(exe).Length == 120181760) return folder;
                    best ??= folder;
                }
            }
            catch { /* pasta sumiu no meio: fica com o que achou */ }
            if (best is not null) return best;
        }
        return null;
    }

    private static bool? Is64BitExe(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            using var r = new BinaryReader(f);
            if (f.Length < 0x40 || r.ReadUInt16() != 0x5A4D) return null; // "MZ"
            f.Position = 0x3C;
            var pe = r.ReadInt32();
            if (pe <= 0 || pe + 26 > f.Length) return null;
            f.Position = pe;
            if (r.ReadUInt32() != 0x00004550) return null; // "PE\0\0"
            f.Position = pe + 24;
            return r.ReadUInt16() switch { 0x20B => true, 0x10B => false, _ => null };
        }
        catch { return null; }
    }

    /// <summary>JOGAR: "run --execute", como o launch.ps1 deles.</summary>
    public ProcessStartInfo PlayInfo(string exe, string game, IReadOnlyDictionary<string, string> o)
    {
        if (Sixmoon3) return Sixmoon3Info(exe, game, play: true);
        if (Kelvaroq) return KelvaroqInfo(exe, game, o);
        if (Yotikz) return YotikzInfo(exe, game, o, GpuInfo.VideoMemory, PcCheck.RamGb(), GpuInfo.Current.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ? false
            : GpuInfo.Current.Contains("AMD", StringComparison.OrdinalIgnoreCase) || GpuInfo.Current.Contains("Radeon", StringComparison.OrdinalIgnoreCase));
        string V(string k) => o.GetValueOrDefault(k, "");
        var bin = Path.GetDirectoryName(exe)!;
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = PackageDir(exe), UseShellExecute = false, CreateNoWindow = true };
        PortEnv.Clean(psi, Key); // como o script deles: nenhuma LARP_* de fora
        try { Directory.CreateDirectory(CacheDir); Directory.CreateDirectory(DataDir); } catch { /* o larp diz por quê */ }
        psi.Environment["LARP_CACHE_DIR"] = CacheDir;
        psi.Environment["LARP_DATA_DIR"] = DataDir;
        // o Larp More Better da v0.7 em diante: sem os padrões do launch.ps1 e sem os caminhos das DLLs (o larp.exe acha as
        // pastas do pacote ao lado dele, e a DLL do DLSS mudou para a streamline\), com o F10 no lmb.toml
        var lmb = MoreBetter ? MoreBetterPackage.Of(bin) : null;
        var toml = lmb is { HasToml: true };
        if (toml) psi.Environment["LARP_CACHE_DIR"] = MoreBetterPackage.CacheDir(CacheDir, lmb!);
        if (Alpha)
        {
            psi.Environment[Larp.AlphaLauncherVar] = "1"; // o Donnie Alpha só abre pelo launcher (como o Donnie)
            // as duas chaves do Alpha 1.1.0 que vêm desligadas (um Alpha mais antigo não lê nenhuma das duas)
            if (V("LP_ZERO") == "1") psi.Environment["DONNIE_ALPHA_ZERO_LOOPS"] = "1";
            if (V("LP_GUARD") == "1") psi.Environment["DONNIE_ALPHA_COMPILE_GUARD"] = "1";
        }
        // o Project Kovak: a pasta do jogo, como o launcher deles passa sempre (vira KOVAK_GAME_DIR); o Palmline também
        // (o "shaders" e o mod menu dele leem a PALMLINE_GAME_DIR)
        if (Kovak || Palmline) psi.Environment["LARP_GAME_DIR"] = game.TrimEnd('\\', '/');
        if (Clancy)
        {
            // como o launcher deles: a pasta do jogo e a imagem no tamanho do monitor (sem isso ela sai em 4K esticado)
            psi.Environment["LARP_GAME_DIR"] = game.TrimEnd('\\', '/');
            psi.Environment["LARP_DISPLAY_SIZE"] = "host";
        }
        if (Sherex) SherexEnvironment(psi, exe, game);
        if (RadeonCity)
            foreach (var (name, value) in Larp.RadeonCityEnv(V("LP_RCPROFILE"), GpuInfo.VideoMemory, Environment.ProcessorCount, GellhornThisCard(GpuInfo.Current, "")))
                psi.Environment[name] = value;
        if (Gellhorn) GellhornEnvironment(psi, exe, game, o);
        if (MoreBetter && !toml) MoreBetterEnvironment(psi, bin);
        if (Ice) IceEnvironment(psi, o);
        // o Gellhorn deixa o limite no settings.ini (o F10 muda e vale): a variável só quando a pessoa escolhe aqui
        // (o More Better com o lmb.toml também: o 60 entra no arquivo, na primeira partida)
        else if (!(Gellhorn || toml) || V("LP_FPS") != "") psi.Environment["LARP_FRAME_RATE"] = V("LP_FPS") is "30" or "40" ? V("LP_FPS") : RadeonCity && V("LP_FPS") == "" ? "30" : "60"; // o Radeon City busca 30 (o launcher deles)
        // o Clancy (e o Gellhorn, só de AMD) só recebe o caminho do DLSS quando a DLL está lá (numa AMD ele nem procura)
        // (o Palmline também: sem as variáveis ele procura a dlss\ e a fsr\ ao lado do palmline.exe, e o zip deles pode não trazer)
        if (!toml && (!(Clancy || Gellhorn || VodkaRdna || Palmline) || File.Exists(Path.Combine(bin, "dlss", "nvngx_dlss.dll")))) psi.Environment["LARP_DLSS_PATH"] = Path.Combine(bin, "dlss");
        if (!Sixmoon3 && !toml && (!Palmline || File.Exists(Path.Combine(bin, "fsr", "amd_fidelityfx_loader_dx12.dll")))) psi.Environment["LARP_FSR_PATH"] = Path.Combine(bin, "fsr"); // o sixmoon 3 traz o FSR dentro do exe
        // o More Better com o lmb.toml: os gatilhos e os ícones são linhas do F10, e a variável travaria as duas
        if (!Ice && !toml)
        {
            // no VODKA, sem dizer nada os gatilhos do DualSense ligam só com um controle de PlayStation (=1 força a
            // vibração do PS5 também nos controles de Xbox)
            // (o Clancy também: sem a variável, só com um controle de PlayStation ligado)
            if (!Vodka && !Clancy && !Sherex && !Gellhorn) psi.Environment["LARP_DS_TRIGGERS"] = "1";
            // como o launcher do VODKA: o log sai sem as cores do terminal (com elas, o motivo de um erro chegava ao
            // painel cheio de códigos ESC e o arquivo do JOGAR ficava ilegível)
            else psi.Environment["NO_COLOR"] = "1";
            psi.Environment["LARP_PROMPTS"] = "auto";
        }
        if (Coop4)
        {
            // como o launch-coop.ps1 deles: sem os mods do larp, tudo pelo controle (o teclado e o mouse cada jogador
            // escolhe no menu F8), e o ScriptHook VI do pacote (runtime\shvi) ligado pelo próprio larp-coop.exe
            var runtime = Path.Combine(PackageDir(exe), "runtime");
            psi.Environment["LARP_NO_MODS"] = "1";
            psi.Environment["LARP_CONTROLS"] = "pad";
            psi.Environment["VICTORY_SCRIPTHOOK"] = "1";
            psi.Environment["VICTORY_SCRIPTHOOK_DIR"] = runtime;
            try { File.Delete(Path.Combine(runtime, "shvi", "probe_status.txt")); } catch { /* sem ele, tudo bem */ }
        }
        // a página do controle que os mod menus usam para segurar os botões (o Sherex e o Gellhorn abrem sem mods, como
        // o .cmd e o preset deles)
        else if (!Sherex && !Gellhorn) psi.Environment["LARP_TRAINER"] = "1";
        if (V("LP_HDR") == "1") psi.Environment["LARP_HDR"] = "1";
        // o VODKA RDNA: o ray tracing em hardware, como o launcher deles abre sempre (process.rs: LARP_RT=hardware)
        // (o Project Kovak também: process.rs, KOVAK_RT=hardware)
        if (VodkaRdna || Kovak) psi.Environment["LARP_RT"] = "hardware";
        // a versão clássica do Tequila, mesmo com a nativa escolhida no menu dele (a preparação dela é no launcher deles)
        if (Tequila) psi.Environment["LARP_ENGINE"] = "classic";
        if (Vodka || Sherex)
        {
            // o que o launcher do VODKA passa só na abertura (o F10 não tem): só valores da lista, nunca texto solto
            if (Larp.VodkaResolutions.Contains(V("LP_RES"))) psi.Environment["LARP_RESOLUTION"] = V("LP_RES");
            if (V("LP_VSYNC") == "1") psi.Environment["LARP_VSYNC"] = "1";
            if (V("LP_OVERLAY") == "1") psi.Environment["LARP_PERF_OVERLAY"] = "1";
            if (V("LP_BANNER") == "hide") psi.Environment["LARP_HIDE_PIPELINE_BANNER"] = "1";
            if (V("LP_LANG") is { Length: > 0 } lang && Larp.VodkaLanguages.Any(l => l.Value == lang)) psi.Environment["LARP_GAME_LANGUAGE"] = lang;
        }
        if (Ice && V("LP_MOUSE") == "direct") psi.Environment["LARP_MNK"] = "1"; // o "darner_mouse" do options.ini dele
        else if (V("LP_MOUSE") == "direct") psi.Environment["LARP_MOUSE_CAMERA"] = "direct";
        // o Clancy e o Gellhorn pulam o vídeo de abertura por variável (o "-skipToIIS" é do jogo; os launchers deles usam esta)
        if ((Clancy || Gellhorn || Palmline) && V("LP_INTRO") != "1") psi.Environment["LARP_SKIP_INTRO"] = "1";

        // o sixmoon 3: "play" (prepara os shaders e pipelines antes, quando a versão, o jogo, a placa ou o driver mudam)
        psi.ArgumentList.Add(Sixmoon3 ? "play" : "run");
        psi.ArgumentList.Add(Path.Combine(game.TrimEnd('\\', '/'), "game_scarlett_master.exe"));
        if (!Sixmoon3) psi.ArgumentList.Add("--execute");
        if (toml)
        {
            // como o launcher deles: "--config <lmb.toml>". Fica nos dados do port (a pasta do pacote some a cada versão)
            MoreBetterPackage.SeedFile(MoreBetterToml, SettingsIniPath());
            psi.ArgumentList.Add("--config");
            psi.ArgumentList.Add(MoreBetterToml);
        }
        if (Clancy || Sherex || Gellhorn || Kovak)
        {
            // o launcher deles diz sempre o console (sem dizer, vale o do F10); o Sherex: Series S, como o .cmd deles (o
            // Series X só se a pessoa escolher); o Gellhorn também (o settings.rs dele: series-s, a não ser o escolhido); o
            // Project Kovak também (o config.rs do launcher dele: series-s; o process.rs passa sempre o --console)
            psi.ArgumentList.Add("--console");
            psi.ArgumentList.Add((Clancy ? IceSeriesS(o) : V("LP_CONSOLE") != "x") ? "series-s" : "series-x");
        }
        // o 4 Players Co-op e o VODKA RDNA: Series S, a não ser o Series X escolhido (o Play-Coop.cmd e o config.rs do
        // launcher do VODKA RDNA). No automático, uma Radeon de 16 GB ia no Series X, bem mais pesado: 10 fps contra o
        // "roda suave" do launcher deles (Discord, 14/12)
        else if (Coop4 || VodkaRdna ? V("LP_CONSOLE") != "x" : Ice ? IceSeriesS(o) : SeriesS(o))
        {
            psi.ArgumentList.Add("--console");
            psi.ArgumentList.Add("series-s");
        }
        // o Clancy não aceita menos de 2000 MB: abaixo disso o próprio jogo para no carregamento (+0x2279daa). No Donnie
        // Alpha vale o mesmo: no painel, quem joga o larp com 1500 MB cai em 21% das partidas, contra 12% com a do jogo
        // o Sherex abre sempre com 2500 MB (o .cmd deles), a não ser que a pessoa escolha outro; o Gellhorn, com a linha
        // "--stream-budget" do preset, que é só da RX 7600 (GellhornThisCard)
        // o Radeon City: pela memória da placa, como o launcher deles (2000 MB abaixo de 7 GB, 2800 abaixo de 10 GB; acima,
        // a do jogo), e o "--card-budget 6500" nas placas de 8 GB
        if ((V("LP_BUDGET") is { Length: > 0 } chosen ? chosen : RadeonCity ? Larp.RadeonCityBudget(GpuInfo.VideoMemory) : Sherex ? "2500" : Gellhorn ? GellhornBudget(exe, o) : "") is { Length: > 0 } mb && mb.All(char.IsAsciiDigit) && (!(Clancy || Alpha) || int.Parse(mb) >= 2000))
        {
            psi.ArgumentList.Add("--stream-budget");
            psi.ArgumentList.Add(mb);
        }
        if (RadeonCity && Larp.EightGiBClass(GpuInfo.VideoMemory))
        {
            psi.ArgumentList.Add("--card-budget");
            psi.ArgumentList.Add("6500");
        }
        if (!Clancy && !Gellhorn)
        {
            psi.ArgumentList.Add("--");
            if (V("LP_INTRO") != "1") psi.ArgumentList.Add("-skipToIIS");
        }
        if (Sixmoon3) ToSixmoonNames(psi);
        if (!Alpha && !Coop4) OpenEnvironment(psi, o, exe); // o Donnie Alpha e o 4 Players Co-op ficam como estão
        if (Clancy) RenameLarpVars(psi, "CLANCY_");
        if (Kovak) RenameLarpVars(psi, "KOVAK_"); // o Kovak não lê nenhuma LARP_* (o 0.8.0 trocou todas por KOVAK_*)
        if (Palmline) RenameLarpVars(psi, "PALMLINE_"); // o Palmline também não (só PALMLINE_*)
        // o Sherex, o Gellhorn e o 4 Players Co-op abrem sem mods (o .cmd, o preset e o script deles), mas o carregador do
        // larp continua no .exe: com um mod da página MODS ligado neles, a pasta mods volta a valer (como o VICTORY_MODS=1
        // que o ReVIctory recebe). Sem mod, fica como eles abrem.
        if ((Sherex || Gellhorn || Coop4) && ExtraMods.AnyOn(Key, game)) psi.Environment.Remove("LARP_NO_MODS");
        // o sixm (página SERVIDORES): o "entrar" do launcher chega ao jogo por este arquivo (Sixm.cs). Depois do RenameLarpVars:
        // quem lê é o sixm_host.dll, que procura LARP_CONTROL com esse nome em qualquer port. Começa vazio a cada partida.
        if (ExtraMods.IsOn(Key, game, Sixm.ModId))
        {
            Sixm.ResetControl();
            Sixm.StartInStoryUnlessChosen(Home); // sem escolha feita no sixm, o jogo abre na história, não no online
            psi.Environment["LARP_CONTROL"] = Sixm.ControlFile;
        }
        // o log vai para a saída do processo: o launcher guarda em jogo-larp.log
        return psi;
    }

    /// <summary>Os arquivos da geração de quadros da Intel XeSS na pasta xess ao lado do .exe do port.</summary>
    public static bool XessFgFiles(string bin) =>
        File.Exists(Path.Combine(bin, "xess", "libxess_fg.dll")) && File.Exists(Path.Combine(bin, "xess", "libxell.dll"));

    /// <summary>O settings.ini do motor do VODKA pede a geração de quadros da XeSS (frame_generator = xess, com 2x a 4x)?</summary>
    public static bool AsksXessFg(string? ini)
    {
        if (string.IsNullOrEmpty(ini)) return false;
        string? Last(string key) => ini.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim())
            .Where(l => l.Length > 0 && l[0] is not (';' or '#' or '[') && l.Contains('='))
            .Select(l => (Key: l[..l.IndexOf('=')].Trim(), Value: l[(l.IndexOf('=') + 1)..].Split(';', '#')[0].Trim()))
            .LastOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        return string.Equals(Last("frame_generator"), "xess", StringComparison.OrdinalIgnoreCase)
            && Last("frame_generation")?.ToLowerInvariant() is "2x" or "3x" or "4x";
    }

    /// <summary>O lmb.toml do Larp More Better (o F10 dele, da v0.7 em diante).</summary>
    public string MoreBetterToml => Path.Combine(Home, MoreBetterPackage.ConfigName);

    /// <summary>O settings.ini do jogo (o F10): o mais novo das pastas de título em data, ou o 7952987A.</summary>
    public string SettingsIniPath()
    {
        try
        {
            if (Directory.Exists(DataDir)
                && Directory.GetDirectories(DataDir).Select(d => Path.Combine(d, "settings.ini")).Where(File.Exists)
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() is { } found)
                return found;
        }
        catch { /* sem ler a pasta: a do launcher do VODKA */ }
        return Path.Combine(DataDir, "7952987A", "settings.ini");
    }

    private string? SettingsText()
    {
        try { return File.Exists(SettingsIniPath()) ? File.ReadAllText(SettingsIniPath()) : null; }
        catch { return null; }
    }

    /// <summary>
    /// As opções do launcher do Clancy, como ele passa ao abrir o jogo (play.rs environment): só o que a pessoa escolheu
    /// (vazio = nada, e vale o F10). Os nomes saem LARP_* e viram CLANCY_* no RenameLarpVars. Também grava no
    /// settings.ini o que não tem variável (ClancyIni).
    /// </summary>
    private void OpenEnvironment(ProcessStartInfo psi, IReadOnlyDictionary<string, string> o, string exe)
    {
        // só o que este port tem na lista dele, e só um valor da lista (nunca texto solto, nem a opção de outro port)
        string V(string k) => o.GetValueOrDefault(k, "") is { Length: > 0 } v && Options.FirstOrDefault(x => x.Var == k) is { } opt && opt.Values.Any(x => x.Value == v) ? v : "";
        var bin = Path.GetDirectoryName(exe)!;
        var e = psi.Environment;
        if (V("LP_RES") != "" && !Gellhorn) e["LARP_RESOLUTION"] = V("LP_RES"); // o do Gellhorn é só do Series S (GellhornEnvironment)
        if (V("LP_WINDOW") is "borderless" or "windowed") e["LARP_DISPLAY_MODE"] = V("LP_WINDOW");
        if (V("LP_MONITOR") is "1" or "2" or "3" or "4") e["LARP_MONITOR"] = V("LP_MONITOR");
        if (V("LP_EXPOSURE") is "-1.0" or "-0.5" or "-0.25" or "0.25" or "0.5" or "1.0") e["LARP_EXPOSURE"] = V("LP_EXPOSURE");
        if (V("LP_VSYNC") is "on" or "off") e["LARP_VSYNC"] = V("LP_VSYNC");
        // os limites acima de 60 (o PlayInfo já pôs 30, 40 ou 60; o do iceboerg vem do IceEnvironment)
        if (!Ice && V("LP_FPS") is { Length: > 0 } fps and not ("30" or "40" or "60")) e["LARP_FRAME_RATE"] = fps;
        if (V("LP_TEAR") == "1") e["LARP_NO_TEARING"] = "1";
        if (V("LP_ULTRAWIDE") == "1") e["LARP_ULTRAWIDE"] = "1";
        // no VODKA (desde a v0.7.7) os dois são linhas do F10, com outro nome de variável
        if (V("LP_VIGNETTE") == "off") { if (Vodka) e["LARP_VIGNETTE"] = "off"; else e["LARP_NO_VIGNETTE"] = "1"; }
        if (V("LP_FLARE") == "off") e["LARP_NO_LENS_FLARE"] = "1";
        if (V("LP_DOF") == "off") { if (Vodka) e["LARP_DEPTH_OF_FIELD"] = "off"; else e["LARP_NO_DOF"] = "1"; }
        // as linhas novas do F10 do VODKA (v0.7.7 a v0.9.2); só ele as tem na lista
        if (V("LP_SMOOTH") == "0") e["LARP_FRAME_PACING"] = "0";
        if (V("LP_TEXSHARP") is "soft" or "off") e["LARP_SECONDARY_MIP_BIAS"] = V("LP_TEXSHARP");
        if (V("LP_ANISO") == "0") e["LARP_ANISO_16"] = "0";
        if (V("LP_FULLREFL") == "1") e["LARP_FULL_REFLECTIONS"] = "1";
        // o detalhe dos reflexos direto para o Ray Reconstruction (v0.9.1): sem ele ligado, a variável não faz nada
        if (V("LP_RAWREFL") == "1") { e["LARP_RR"] = "1"; e["LARP_RR_RAW"] = "1"; }
        if (V("LP_STREAMSPEED") is "soft" or "off") e["LARP_STREAM_SPEED_RULE"] = V("LP_STREAMSPEED");
        if (V("LP_DSSPEAKER") is "both" or "0") e["LARP_DS_SPEAKER"] = V("LP_DSSPEAKER");
        if (V("LP_YELLOW") is "25" or "50" or "75" or "100") e["LARP_COLOR_FILTER"] = V("LP_YELLOW");
        if (V("LP_BARS") == "1") e["LARP_NO_LETTERBOX"] = "1";
        if (V("LP_REFLEX") is "off" or "on" or "boost") e["LARP_REFLEX"] = V("LP_REFLEX");
        if (V("LP_AUTOCENTER") is "auto" or "off") e["LARP_VEHICLE_AUTO_CENTER"] = V("LP_AUTOCENTER");
        // o mouse como analógico: no DILIH a variável tem outro nome; no iceboerg o LP_MOUSE é o darner_mouse dele
        if (!Ice && V("LP_MOUSE") == "stick") e[Dilih ? "LARP_MOUSE_MODE" : "LARP_MOUSE_CAMERA"] = "stick";
        var up = V("LP_UPSCALER");
        var seriesS = Clancy && IceSeriesS(o);
        if (up == "game taa") e["LARP_UPSCALER"] = "off";
        else if (up.Split(' ', 2) is [("dlss" or "fsr") and var by, var mode] && Larp.ClancyScale(mode) is not null)
        {
            // sem a DLL do DLSS (outra placa, pacote sem ela): o mesmo modo pelo FSR, como o launcher dele
            if (by == "dlss" && !(MoreBetter ? MoreBetterPackage.HasDlss(bin) : File.Exists(Path.Combine(bin, "dlss", "nvngx_dlss.dll")))) by = "fsr";
            if (mode == "native" && seriesS) mode = "quality"; // o Series S não tem memória para o nativo
            e["LARP_UPSCALER"] = by;
            e["LARP_UPSCALER_SCALE"] = Larp.ClancyScale(mode)!;
        }
        if (V("LP_FSRVER") == "3.1") e["LARP_FSR_VERSION"] = "3";
        else if (V("LP_FSRVER") == "4") e["LARP_FSR_VERSION"] = "4"; // só o Gellhorn tem (o preset dele abre no 3)
        if (V("LP_SHARP") is "off" or "0.2" or "0.4" or "0.6" or "0.8" or "1") e["LARP_SHARPENING"] = V("LP_SHARP");
        // o modelo do DLSS (M e L = DLSS 4.5): o VODKA, o Kovak e o Whiskey ficam no K sem ela; o larp, o Clancy e o DILIH
        // escolhem o M sozinhos nas RTX 40 e 50. Vira CLANCY_, KOVAK_ e PALMLINE_DLSS_PRESET no RenameLarpVars.
        if (V("LP_DLSSPRESET") is "M" or "L" or "K") e["LARP_DLSS_PRESET"] = V("LP_DLSSPRESET");
        // a do DLSS só nas RTX 40 e 50 (FrameGenCard.LarpFrameGen): noutra placa, a do FSR, se este port tiver
        var fg = V("LP_FRAMEGEN");
        if (FrameGenCard.LarpFrameGen(fg, FrameGenCard.Gpu()) is var fgOk && fgOk != fg
            && Options.FirstOrDefault(x => x.Var == "LP_FRAMEGEN") is { } fgOpt && fgOpt.Values.Any(x => x.Value == fgOk)) fg = fgOk;
        switch (fg.Split(' ', 2))
        {
            case ["off"]: e["LARP_FRAME_GENERATION"] = "off"; break;
            case [("dlss" or "fsr" or "mvfg") and var gen, ("2x" or "3x" or "4x") and var times] when gen != "fsr" || times == "2x":
                e["LARP_FRAME_GENERATOR"] = gen;
                e["LARP_FRAME_GENERATION"] = times;
                break;
            // o da Intel é uma swap chain própria, pedida por variável: a do jogo fica desligada com ela
            case ["xess", ("2x" or "3x" or "4x") and var times]
                when File.Exists(Path.Combine(bin, "xess", "libxess_fg.dll")) && File.Exists(Path.Combine(bin, "xess", "libxell.dll")):
                e["LARP_XESS_FG"] = times[..1];
                e["LARP_XESS_PATH"] = Path.Combine(bin, "xess");
                e["LARP_FRAME_GENERATION"] = "off";
                break;
        }
        // report #218: a geração de quadros da Intel XeSS escolhida no F10 num port sem os arquivos dela (o Sherex AMD não
        // traz a pasta xess): o jogo passou a cair na abertura. Sem escolha aqui, a do FSR 2× no lugar, só nesta partida.
        if ((Vodka || Sherex) && V("LP_FRAMEGEN") == "" && !XessFgFiles(bin) && AsksXessFg(SettingsText()))
        {
            e["LARP_FRAME_GENERATOR"] = "fsr";
            e["LARP_FRAME_GENERATION"] = "2x";
        }
        if (V("LP_FGBACKEND") == "streamline" && fg.StartsWith("dlss ", StringComparison.Ordinal)
            && (File.Exists(Path.Combine(bin, "streamline", "sl.interposer.dll")) || !Clancy && File.Exists(Path.Combine(bin, "dlss", "sl.interposer.dll")))) e["LARP_FG_BACKEND"] = "streamline";
        if (V("LP_TEXDETAIL") is "full" or "1 level down" or "2 levels down") e["LARP_TEXTURE_DETAIL"] = V("LP_TEXDETAIL");
        if (V("LP_OMM") == "off") e["LARP_RT_OMM"] = "0";
        if (V("LP_PACING") == "1") e["LARP_EVEN_PACING"] = "1";
        if (V("LP_PIPEALL") == "1") e["LARP_PIPELINES_ALL"] = "1";
        if (V("LP_PIPEWAIT") is "4" or "8" or "16") e["LARP_PIPELINE_WAIT_MS"] = V("LP_PIPEWAIT");
        if (V("LP_INPUT") is "mnk" or "pad") e["LARP_CONTROLS"] = V("LP_INPUT");
        if (V("LP_SENS") is "0.5" or "0.75" or "1.25" or "1.5" or "2.0") e["LARP_MOUSE_SENS"] = V("LP_SENS");
        if (V("LP_INVERTY") == "1") e["LARP_MOUSE_INVERT_Y"] = "1";
        if (V("LP_PROMPTS") is "xbox" or "playstation" or "keys") e["LARP_PROMPTS"] = V("LP_PROMPTS");
        if (V("LP_DSTRIG") is "0" or "1") e["LARP_DS_TRIGGERS"] = V("LP_DSTRIG");
        // report #171: no automático o VODKA deixa o controle de PlayStation só para o leitor dele; se esse leitor não abre
        // o controle (outro programa com ele, um DualSense que não responde), o controle some. Pelo SDL, ele entra.
        if (V("LP_DSSDL") == "1") e["LARP_DS_SDL"] = "1";
        // no Kovak o leitor próprio dele ganha do SDL: o launcher deles pede o SDL com KOVAK_DUALSENSE=auto junto (process.rs)
        if (Kovak && V("LP_DSSDL") == "1") e["LARP_DUALSENSE"] = "auto";
        if (V("LP_PADCURSOR") == "1") e["LARP_HIDE_PAD_CURSOR"] = "1"; // só o Kovak tem (vira KOVAK_HIDE_PAD_CURSOR)
        if (V("LP_SDL") == "1" && File.Exists(Path.Combine(bin, "sdl", "SDL3.dll"))) e["LARP_SDL_PATH"] = Path.Combine(bin, "sdl");
        if (V("LP_FP") == "1") e["LARP_FIRST_PERSON"] = "1";
        // o modo de teclado e mouse do próprio motor do VODKA (o truekeys fica de fora: OwnKeyboardMouse); ganha do LARP_MNK=0 do Sherex
        if ((Vodka || Sherex) && V("LP_KBM") == "own") e["LARP_MNK"] = "1";
        if ((Vodka || Sherex) && Larp.OwnedIds(V("LP_OWNED")) is { Length: > 0 } owned) e["LARP_OWNED"] = owned; // a Ultimate Edition e o Vice City Pack de quem comprou
        if (!Vodka && !Sherex && V("LP_LANG") != "") e["LARP_LANGUAGE"] = V("LP_LANG"); // no VODKA (e no Sherex) o LP_LANG é o idioma do jogo (LARP_GAME_LANGUAGE)
        if (V("LP_OVERLAY") is "mini" or "1") e["LARP_PERF_OVERLAY"] = V("LP_OVERLAY");
        if (V("LP_AUDIO") is "on" or "off") e["LARP_AUDIO_LOCK"] = V("LP_AUDIO") == "on" ? "1" : "0";
        if (V("LP_WEATHER") == "1") e["LARP_WEATHER_FIX"] = "1";
        if (V("LP_MODS") == "off") e["LARP_NO_MODS"] = "1";
        if (V("LP_METRICS") == "1")
        {
            var logs = Path.Combine(PackageDir(exe), "logs");
            try { Directory.CreateDirectory(logs); } catch { /* sem a pasta, o Clancy só não grava */ }
            e["LARP_METRICS"] = Path.Combine(logs, $"metrics-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        }
        if (!Clancy) return;
        // o que só existe no settings.ini do jogo (data\<título>): sem a pasta do título ainda, fica para a próxima abertura
        try
        {
            var ini = Directory.Exists(DataDir)
                ? Directory.GetFiles(DataDir, "settings.ini", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                : null;
            ini ??= Directory.Exists(DataDir) && Directory.GetDirectories(DataDir).FirstOrDefault(d => Path.GetFileName(d).Length == 8) is { } title
                ? Path.Combine(title, "settings.ini") : null;
            if (ini is not null)
            {
                var now = File.Exists(ini) ? File.ReadAllText(ini) : "";
                var next = Larp.ClancyIni(now, o);
                if (next.TrimEnd() != now.Replace("\r\n", "\n").TrimEnd().Replace("\n", "\r\n")) File.WriteAllText(ini, next, new System.Text.UTF8Encoding(false));
            }
        }
        catch { /* arquivo aberto pelo jogo ou sem permissão: vale o que está lá */ }
    }

    /// <summary>
    /// O programa do sixmoon 3 para a placa do PC: sixmoon.exe (NVIDIA), sixmoon-amd.exe ou sixmoon-intel.exe, lado a lado
    /// no pacote (VARIANTS do launcher.rs dele). O de NVIDIA não abre o jogo nas outras. Com uma NVIDIA no PC é o dela;
    /// sem o da marca no pacote (versão antiga) ou sem saber a placa, o sixmoon.exe.
    /// </summary>
    public static string Sixmoon3ExeFor(string exe, string gpu)
    {
        bool Has(string s) => gpu.Contains(s, StringComparison.OrdinalIgnoreCase);
        var name = Has("NVIDIA") || Has("GeForce") ? null : Has("AMD") || Has("Radeon") ? Larp.Sixmoon3AmdExeName : Has("Intel") ? Larp.Sixmoon3IntelExeName : null;
        if (name is null) return exe;
        var other = Path.Combine(Path.GetDirectoryName(exe)!, name);
        return File.Exists(other) ? other : exe;
    }

    /// <summary>
    /// O sixmoon 3, como a janela dele abre: play = "sixmoon.exe play &lt;jogo&gt;" (o JOGAR DIRETO), com as configurações
    /// que a pessoa escolheu na janela ou no F1; sem play = a janela dele (o sixmoon.exe sozinho), onde ficam o login da
    /// nuvem, as conquistas e o ranking, a loja de mods, os cheats e as configurações. As duas com as pastas deste port
    /// (a da janela, se a pessoa não escolheu outra em PASTAS) e o jogo da pasta escolhida aqui (a janela usa o que a
    /// pessoa escolheu nela, se escolheu).
    /// </summary>
    public ProcessStartInfo Sixmoon3Info(string exe, string game, bool play)
    {
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = PackageDir(exe), UseShellExecute = false, CreateNoWindow = true };
        PortEnv.Clean(psi, Key);
        var gameExe = Path.Combine(game.TrimEnd('\\', '/'), "game_scarlett_master.exe");
        psi.Environment["SIXMOON_DATA_DIR"] = DataDir;
        psi.Environment["SIXMOON_CACHE_DIR"] = CacheDir;
        psi.Environment["SIXMOON_GAME_EXE"] = gameExe;
        if (play)
        {
            psi.ArgumentList.Add("play");
            psi.ArgumentList.Add(gameExe);
        }
        return psi;
    }

    /// <summary>O sixmoon 3 lê as mesmas variáveis do larp com outro nome: SIXMOON_FRAME_RATE no lugar de LARP_FRAME_RATE...</summary>
    private static void ToSixmoonNames(ProcessStartInfo psi) => RenameLarpVars(psi, "SIXMOON_");

    /// <summary>As LARP_* com o prefixo do port (SIXMOON_ no sixmoon 3, CLANCY_ no Clancy): os nomes depois dele são os mesmos.</summary>
    private static void RenameLarpVars(ProcessStartInfo psi, string prefix)
    {
        foreach (var name in psi.Environment.Keys.Where(k => k.StartsWith("LARP_", StringComparison.Ordinal)).ToList())
        {
            psi.Environment[prefix + name["LARP_".Length..]] = psi.Environment[name];
            psi.Environment.Remove(name);
        }
    }

    /// <summary>
    /// O Yotikz como o Yotikz.exe deles abre (play.rs): "yotikz.exe run &lt;jogo&gt; --execute [--console series-s]
    /// [--stream-budget MB] -- [-skipToIIS]", da pasta do pacote, com só estas YOTIKZ_*. No automático, o preset do app
    /// deles (system.rs): com até 9 GB de memória de vídeo ou até 20 GB de RAM (ou sem saber), o MEDIUM: Series S,
    /// 1920x1080, 30 FPS e as sombras, os reflexos e as texturas no baixo (o settings.ini do F10, só se ainda não
    /// existe); com mais, o HIGH: Series X no tamanho e no ritmo do próprio jogo. A memória para texturas, no automático,
    /// é a deles: 3000 MB numa placa de menos de 10 GB (2500 com a geração de quadros do F10 ligada). O resto do F10
    /// (DLSS, FSR, geração de quadros) fica no menu do jogo, como no app deles.
    /// </summary>
    public ProcessStartInfo YotikzInfo(string exe, string game, IReadOnlyDictionary<string, string> o, ulong videoMemory, ulong? ramGb, bool amd)
    {
        string V(string k) => o.GetValueOrDefault(k, "");
        var bin = Path.GetDirectoryName(exe)!;
        var here = PackageDir(exe);
        game = game.TrimEnd('\\', '/');
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = here, UseShellExecute = false, CreateNoWindow = true };
        PortEnv.Clean(psi, Key); // como o app deles: nenhuma YOTIKZ_* de fora
        try { Directory.CreateDirectory(CacheDir); Directory.CreateDirectory(DataDir); } catch { /* o yotikz diz por quê */ }
        // o preset MEDIUM só no automático: quem escolheu o console fica com o resto como escolheu (ou o do jogo)
        var medium = V("LP_CONSOLE") == "" && Larp.YotikzMedium(videoMemory, ramGb);
        var seriesS = V("LP_CONSOLE") == "s" || medium;
        var fps = V("LP_FPS") is "30" or "40" or "50" or "60" ? int.Parse(V("LP_FPS")) : medium ? 30 : 60;
        var step = fps <= 30 ? 30 : fps <= 40 ? 40 : 60; // o ritmo do jogo: 30, 40 ou 60 (o 50 é o relógio do yotikz)
        var res = Larp.YotikzResolutions.Contains(V("LP_RES")) ? V("LP_RES") : V("LP_RES") == "" && medium ? "1920x1080" : null;

        psi.Environment["YOTIKZ_CACHE_DIR"] = CacheDir;
        psi.Environment["YOTIKZ_DATA_DIR"] = DataDir;
        psi.Environment["YOTIKZ_FRAME_RATE"] = step.ToString(CultureInfo.InvariantCulture);
        if (step != fps) psi.Environment["YOTIKZ_FRAME_CAP"] = fps.ToString(CultureInfo.InvariantCulture);
        if (res is not null) psi.Environment["YOTIKZ_RESOLUTION"] = res;
        psi.Environment["YOTIKZ_DLSS_PATH"] = Path.Combine(bin, "dlss");
        psi.Environment["YOTIKZ_FSR_PATH"] = Path.Combine(bin, "fsr");
        if (V("LP_MNK") != "off")
        {
            var bindings = Path.Combine(Home, "bindings.ini"); // fora da pasta do pacote: as teclas ficam numa atualização
            try { if (!File.Exists(bindings)) { Directory.CreateDirectory(Home); File.WriteAllText(bindings, Larp.YotikzBindings); } }
            catch { /* sem o arquivo, ele fica só no controle */ }
            if (File.Exists(bindings)) psi.Environment["YOTIKZ_MNK_BINDINGS"] = bindings;
        }
        if (V("LP_FASTMATH") is "1" or "2") psi.Environment["YOTIKZ_FAST_MATH"] = V("LP_FASTMATH");
        if (V("LP_WINDOW") != "window") psi.Environment["YOTIKZ_FULLSCREEN"] = "1";
        if (V("LP_RT") == "0") psi.Environment["YOTIKZ_RAY_TRACING"] = "0";
        if (amd && V("LP_AMDCOMPAT") != "off") psi.Environment["YOTIKZ_HOST_MAX_WAVE"] = "32";
        if (amd) psi.Environment["YOTIKZ_D3D12_DRED"] = "1"; // numa AMD, o log diz onde a placa parou
        if (V("LP_SHADERWAIT") == "needed") psi.Environment["YOTIKZ_SHADER_WAIT"] = "needed";
        if (V("LP_OVERLAY") == "1") psi.Environment["YOTIKZ_PERF_OVERLAY"] = "1";

        // o MEDIUM do app deles: as sombras, os reflexos e as texturas no baixo, só num settings.ini que ainda não existe
        if (medium)
        {
            try
            {
                var title = Path.Combine(DataDir, SaveBackups.TitleFolderFor(game));
                var ini = Path.Combine(title, "settings.ini");
                if (!File.Exists(ini)) { Directory.CreateDirectory(title); File.WriteAllText(ini, Larp.YotikzMediumSettings); }
            }
            catch { /* o jogo abre com o padrão dele */ }
        }

        psi.ArgumentList.Add("run");
        psi.ArgumentList.Add(Path.Combine(game, "game_scarlett_master.exe"));
        psi.ArgumentList.Add("--execute");
        if (seriesS)
        {
            psi.ArgumentList.Add("--console");
            psi.ArgumentList.Add("series-s");
        }
        var budget = V("LP_BUDGET") is { Length: > 0 } chosen && chosen.All(char.IsAsciiDigit) ? chosen
            : videoMemory > 0 && videoMemory < 10UL << 30 ? (FrameGenOn(DataDir) ? "2500" : "3000") : "";
        if (budget.Length > 0)
        {
            psi.ArgumentList.Add("--stream-budget");
            psi.ArgumentList.Add(budget);
        }
        psi.ArgumentList.Add("--");
        if (V("LP_INTRO") != "1") psi.ArgumentList.Add("-skipToIIS");
        return psi;
    }

    /// <summary>
    /// Só até a v0.6.3 (da v0.7 em diante estes são linhas do F10, no lmb.toml, e a variável as travaria).
    /// O que o bin\launch.ps1 do Larp More Better (v0.6.3) põe a cada partida, fora das escolhas do options.ini: o SDL e o
    /// Streamline do pacote e os padrões de motor que ele fixa ("Runtime defaults" e "Frontier visual stack defaults").
    /// Vem antes do OpenEnvironment: o que a pessoa escolhe em CONFIGURAR (o clima, por exemplo) ganha destes.
    /// </summary>
    public static void MoreBetterEnvironment(ProcessStartInfo psi, string bin)
    {
        psi.Environment["LARP_SDL_PATH"] = bin;
        var sl = Path.Combine(bin, "streamline");
        if (File.Exists(Path.Combine(sl, "sl.interposer.dll"))) psi.Environment["LARP_STREAMLINE_DIR"] = sl;
        foreach (var (name, value) in Larp.MoreBetterDefaults) psi.Environment[name] = value;
    }

    /// <summary>
    /// O Kelvaroq como o launcher deles abre (native.rs e App.cs): "kelvaroq-engine.exe run &lt;jogo&gt; --console
    /// series-x|series-s [--stream-budget MB] --execute -- -skipToIIS", da pasta native\ do pacote, com só estas
    /// KELVAROQ_*: a pasta do jogo, o cache (um por console, como o deles), os saves, o DLSS (a streamline\) e o FSR, e os
    /// padrões que o App.cs deles põe. O console padrão é o Series X, como nas preferências deles. As linhas
    /// "KELVAROQ_X=0" do native\engine-switches.txt do pacote valem como lá (o que o autor desliga naquela versão). A
    /// "indirect guard" fica desligada (KELVAROQ_INDIRECT_GUARD=0), como o amd-fps-fix.bat deles e o código novo do autor:
    /// o motor pronto da test.46 ainda liga nas Radeon, e custa muitos fps. Dá para ligar em CONFIGURAR.
    /// </summary>
    public ProcessStartInfo KelvaroqInfo(string exe, string game, IReadOnlyDictionary<string, string> o)
    {
        string V(string k) => o.GetValueOrDefault(k, "");
        var folder = Path.GetDirectoryName(exe)!;
        game = game.TrimEnd('\\', '/');
        var console = V("LP_CONSOLE") == "s" ? "series-s" : "series-x";
        var cache = Path.Combine(CacheDir, console);
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true };
        PortEnv.Clean(psi, Key); // como o launcher deles: nenhuma KELVAROQ_* de fora
        try { Directory.CreateDirectory(cache); Directory.CreateDirectory(DataDir); } catch { /* o kelvaroq diz por quê */ }
        psi.Environment["KELVAROQ_GAME_DIR"] = game;
        psi.Environment["KELVAROQ_CACHE_DIR"] = cache;
        psi.Environment["KELVAROQ_DATA_DIR"] = DataDir;
        psi.Environment["KELVAROQ_PIPELINE_SHARE"] = "0";
        psi.Environment["KELVAROQ_ALLOCATOR"] = "system";
        psi.Environment["KELVAROQ_AUTO_SEND"] = "0"; // nenhum relatório de queda vai para eles sozinho
        psi.Environment["KELVAROQ_PIPELINE_PRECOMPILE"] = "1";
        psi.Environment["KELVAROQ_FORCE_BOTTOMUP_ASLR"] = "0";
        if (Directory.Exists(Path.Combine(folder, "streamline"))) psi.Environment["KELVAROQ_DLSS_PATH"] = Path.Combine(folder, "streamline");
        if (Directory.Exists(Path.Combine(folder, "fsr"))) psi.Environment["KELVAROQ_FSR_PATH"] = Path.Combine(folder, "fsr");
        psi.Environment["KELVAROQ_INDIRECT_GUARD"] = V("LP_GUARD") == "1" ? "1" : "0";
        foreach (var name in KelvaroqSwitchesOff(folder))
            psi.Environment.TryAdd(name, "0");

        psi.ArgumentList.Add("run");
        psi.ArgumentList.Add(Path.Combine(game, "game_scarlett_master.exe"));
        psi.ArgumentList.Add("--console");
        psi.ArgumentList.Add(console);
        if (V("LP_BUDGET") is { Length: > 0 } mb && mb.All(char.IsAsciiDigit))
        {
            psi.ArgumentList.Add("--stream-budget");
            psi.ArgumentList.Add(mb);
        }
        psi.ArgumentList.Add("--execute");
        psi.ArgumentList.Add("--");
        if (V("LP_INTRO") != "1") psi.ArgumentList.Add("-skipToIIS");
        return psi;
    }

    /// <summary>As linhas "KELVAROQ_X=0" do native\engine-switches.txt (o EngineSwitches.cs deles: só essas valem).</summary>
    public static List<string> KelvaroqSwitchesOff(string folder)
    {
        var names = new List<string>();
        try
        {
            var file = Path.Combine(folder, "engine-switches.txt");
            if (!File.Exists(file)) return names;
            foreach (var raw in File.ReadAllLines(file))
            {
                var line = raw.Trim();
                if (System.Text.RegularExpressions.Regex.IsMatch(line, @"^KELVAROQ_[A-Z0-9_]+=0$") && !names.Contains(line[..^2])) names.Add(line[..^2]);
            }
        }
        catch { /* sem o arquivo: o padrão do motor */ }
        return names;
    }

    /// <summary>O nome da variável neste port: LARP_X, CLANCY_X no Clancy ou KOVAK_X no Project Kovak (para o que o launcher põe depois do PlayInfo).</summary>
    public string Var(string name) => (Clancy ? "CLANCY_" : Kovak ? "KOVAK_" : Yotikz ? "YOTIKZ_" : Palmline ? "PALMLINE_" : Kelvaroq ? "KELVAROQ_" : "LARP_") + name;

    /// <summary>
    /// O que falta baixar antes da primeira partida do sixmoon 3: "dlss" (os modelos da NVIDIA, nvngx_dlss.dll e
    /// nvngx_dlssg.dll em dlss\) e "d3d12" (o Agility SDK, D3D12\D3D12Core.dll), os dois ao lado do sixmoon.exe.
    /// </summary>
    public static string[] Sixmoon3Missing(string exe)
    {
        var bin = Path.GetDirectoryName(exe)!;
        var missing = new List<string>();
        if (!File.Exists(Path.Combine(bin, "dlss", "nvngx_dlss.dll")) || !File.Exists(Path.Combine(bin, "dlss", "nvngx_dlssg.dll"))) missing.Add("dlss");
        if (!File.Exists(Path.Combine(bin, "D3D12", "D3D12Core.dll"))) missing.Add("d3d12");
        return missing.ToArray();
    }

    /// <summary>
    /// "sixmoon.exe get-dlss" ou "get-d3d12": o próprio sixmoon baixa da fonte (o GitHub da NVIDIA, o nuget.org da
    /// Microsoft), confere a assinatura e põe ao lado dele. true = terminou bem. Sem janela; até 10 minutos.
    /// </summary>
    public static async Task<bool> Sixmoon3DownloadAsync(string exe, string which, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe, "get-" + which)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        PortEnv.Clean(psi, Larp.Sixmoon3Key);
        using var p = Process.Start(psi);
        if (p is null) return false;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMinutes(10));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { /* já saiu */ }
            throw;
        }
        return p.ExitCode == 0;
    }

    /// <summary>
    /// O arquivo que diz para qual palmline.exe (tamanho e data) o "shaders" e o "warm" já rodaram até o fim, na pasta
    /// cache do Palmline: outra versão instalada prepara de novo (os shaders traduzidos dependem do programa).
    /// </summary>
    public string PalmlinePreparedFile => Path.Combine(CacheDir, "launcher-preparado.txt");

    /// <summary>A marca do palmline.exe instalado para o <see cref="PalmlinePreparedFile"/> ("" = não deu para ler).</summary>
    public static string PalmlineStamp(string exe)
    {
        try
        {
            var f = new FileInfo(exe);
            return f.Exists ? $"{f.Length}:{f.LastWriteTimeUtc.Ticks}" : "";
        }
        catch { return ""; }
    }

    /// <summary>O Palmline já preparou os shaders e os pipelines para este palmline.exe?</summary>
    public bool PalmlinePrepared(string exe)
    {
        try { return File.Exists(PalmlinePreparedFile) && File.ReadAllText(PalmlinePreparedFile).Trim() == PalmlineStamp(exe); }
        catch { return false; }
    }

    /// <summary>
    /// Os dois passos que o Palmline pede antes da primeira partida (o README deles: "palmline.exe shaders" e
    /// "palmline.exe warm"): traduz os shaders do jogo e monta os pipelines nesta placa, com as mesmas variáveis do JOGAR
    /// (a pasta cache e a do jogo). Cada passo roda abaixo da prioridade normal; <paramref name="line"/> recebe as linhas
    /// de andamento ("N shaders in the cache", "i of n"). true = os dois terminaram bem (fica anotado); false = um
    /// falhou (o "run" monta o que faltar sozinho, só mais devagar). No Linux, pelo Proton, como o JOGAR.
    /// </summary>
    public async Task<bool> PalmlinePrepareAsync(string exe, string game, IReadOnlyDictionary<string, string> o, Action<string, string> line, CancellationToken ct)
    {
        var play = PlayInfo(exe, game, o);
        var jobs = Math.Min(Math.Max(1, Environment.ProcessorCount - 1), PreloadGuard.Jobs()).ToString(CultureInfo.InvariantCulture);
        try { Directory.CreateDirectory(Path.Combine(CacheDir, "pipelines")); } catch { /* sem a pasta, o warm diz por quê */ }
        foreach (var (step, args) in new (string, string[])[] { ("shaders", ["shaders", game.TrimEnd('\\', '/'), "--jobs", jobs]), ("warm", ["warm", "--used"]) })
        {
            var psi = ShaderPreload.Embedded(new ProcessStartInfo(exe) { WorkingDirectory = play.WorkingDirectory });
            psi.Environment.Clear();
            foreach (var (k, v) in play.Environment) psi.Environment[k] = v;
            foreach (var a in args) psi.ArgumentList.Add(a);
            // no Linux, pelo Proton da Steam, como o JOGAR (o mesmo prefixo do port)
            if (OperatingSystem.IsLinux() && Proton.IsWindowsProgram(exe))
            {
                if (Proton.Pick() is not { } proton) return false;
                psi = ShaderPreload.Embedded(Proton.Wrap(psi, Key, proton));
            }
            using var p = Process.Start(psi);
            if (p is null) return false;
            p.StandardInput.Close();
            void Read(string? text) { if (!string.IsNullOrWhiteSpace(text)) line(step, text.Trim()); }
            p.OutputDataReceived += (_, e) => Read(e.Data);
            p.ErrorDataReceived += (_, e) => Read(e.Data);
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            try { await p.WaitForExitAsync(ct); }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); } catch { /* já saiu */ }
                throw;
            }
            if (p.ExitCode != 0) return false;
        }
        try { File.WriteAllText(PalmlinePreparedFile, PalmlineStamp(exe)); } catch { /* prepara de novo na próxima */ }
        return true;
    }

    /// <summary>
    /// O que o JOGAR-sem-launcher.cmd do Sherex AMD põe antes de abrir o vodka.exe: os shaders AMD do pacote, a pasta do
    /// jogo e os ajustes dele para Radeon (Larp.SherexDefaults). O CONFIGURAR vem depois (OpenEnvironment) e ganha destes.
    /// </summary>
    private static void SherexEnvironment(ProcessStartInfo psi, string exe, string game)
    {
        var pkg = PackageDir(exe);
        psi.Environment["LARP_GAME_DIR"] = game.TrimEnd('\\', '/');
        psi.Environment["LARP_SHADER_REPLACE"] = Path.Combine(pkg, "shader-replace-amd-wide");
        psi.Environment["LARP_XESS_PATH"] = Path.Combine(pkg, "xess");
        foreach (var (name, value) in Larp.SherexDefaults) psi.Environment[name] = value;
    }

    /// <summary>
    /// O que o play.rs do Port Gellhorn põe antes de abrir o larp.exe: as LARP_* do preset do pacote (sem as quatro que
    /// o F10 guarda no settings.ini, sem os argumentos "--", e as "This card only" só na RX 7600), a pasta do jogo, o
    /// Series S em 1920x1080 (outro tamanho para em +0x247af2d) e teclado e mouse com o W e o S dirigindo. O CONFIGURAR
    /// vem depois (OpenEnvironment) e ganha destes.
    /// </summary>
    private static void GellhornEnvironment(ProcessStartInfo psi, string exe, string game, IReadOnlyDictionary<string, string> o)
    {
        string V(string k) => o.GetValueOrDefault(k, "");
        psi.Environment["LARP_GAME_DIR"] = game.TrimEnd('\\', '/');
        var thisCard = GellhornThisCard(GpuInfo.Current, V("LP_CARD"));
        foreach (var line in Larp.GellhornPreset(GellhornPresetFile(exe)))
            if (!line.Name.StartsWith("--", StringComparison.Ordinal) && !Larp.GellhornShared.ContainsKey(line.Name) && (thisCard || !line.ThisCardOnly))
                psi.Environment[line.Name] = line.Value;
        if (V("LP_CONSOLE") != "x") psi.Environment["LARP_RESOLUTION"] = V("LP_RES") == "2560x1440" ? "2560x1440" : "1920x1080";
        // o padrão deles: a câmera no mouse desde o primeiro clique, os ícones de teclado e o W e o S dirigindo ("auto" =
        // o jeito do próprio larp, teclado e mouse até um controle ser usado; "pad" o OpenEnvironment põe)
        if (V("LP_INPUT") == "")
        {
            psi.Environment["LARP_CONTROLS"] = "mnk";
            psi.Environment["LARP_KEYBOARD_DRIVING"] = "1";
        }
    }

    /// <summary>O presets\larp-rx7600.txt do pacote do Gellhorn, ao lado do larp.exe.</summary>
    public static string GellhornPresetFile(string exe) => Path.Combine(PackageDir(exe), "presets", "larp-rx7600.txt");

    /// <summary>
    /// As linhas "This card only" do preset do Gellhorn (512 MB de mips guardados e 2500 MB de texturas): o launcher
    /// deles só põe no perfil "RX 7600, as measured", que escolhe quando a placa é uma RX 7600 (sem XT, S ou M depois).
    /// "1" = sempre (outra placa de 8 GB), "0" = nunca, vazio = pela placa.
    /// </summary>
    public static bool GellhornThisCard(string gpu, string choice) => choice switch
    {
        "1" => true,
        "0" => false,
        _ => gpu.Split(" | ").Any(c => System.Text.RegularExpressions.Regex.IsMatch(c, @"\bRX 7600(?=\s+\d|\s*$)")),
    };

    /// <summary>O "--stream-budget" do preset do Gellhorn, quando vale nesta placa (GellhornThisCard); vazio = o do jogo.</summary>
    private static string GellhornBudget(string exe, IReadOnlyDictionary<string, string> o) =>
        GellhornThisCard(GpuInfo.Current, o.GetValueOrDefault("LP_CARD", ""))
            ? Larp.GellhornPreset(GellhornPresetFile(exe)).FirstOrDefault(l => l.Name == "--stream-budget")?.Value ?? ""
            : "";

    /// <summary>
    /// O que o Gellhorn deixa no settings.ini do jogo (data\&lt;título&gt;) em vez de variável, para o F10 mudar e valer: o
    /// FSR em "performance", a geração de quadros desligada e 60 fps, do preset, só nas chaves que ainda não têm nada.
    /// No Series S, sem a escala 1 (nativo): esse console não abre com ela (+0x2219650), volta para "performance".
    /// Como o with_shared e o safe do settings.rs deles.
    /// </summary>
    public static void GellhornIni(string dataDir, string titleId, string presetFile, bool seriesS)
    {
        var path = Path.Combine(dataDir, titleId, "settings.ini");
        var now = File.Exists(path) ? File.ReadAllText(path) : "";
        var next = Larp.GellhornIni(now, Larp.GellhornPreset(presetFile), seriesS);
        if (next == now) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, next, new System.Text.UTF8Encoding(false));
    }

    /// <summary>
    /// Os padrões do launch.ps1 do iceboerg (amd-4.6.1): sem limite de fps fixo (vale o do F10), os dados de queda da placa
    /// ligados (é com eles que a partida seguinte evita o shader que travou) e todos os núcleos montando os shaders.
    /// </summary>
    private static void IceEnvironment(ProcessStartInfo psi, IReadOnlyDictionary<string, string> o)
    {
        string V(string k) => o.GetValueOrDefault(k, "");
        if (V("LP_FPS") is "30" or "40" or "60") psi.Environment["LARP_FRAME_RATE"] = V("LP_FPS");
        psi.Environment["LARP_D3D12_DRED"] = "1";
        // "Poucos" = não dizer nada: o padrão do programa, no máximo 8 nas AMD
        if (V("LP_THREADS") != "low") psi.Environment["LARP_PRELOAD_THREADS"] = "max";
        if (V("LP_WAVE") is "32" or "64") psi.Environment["LARP_HOST_MAX_WAVE"] = V("LP_WAVE");
        if (V("LP_WAIT") == "8") psi.Environment["LARP_PIPELINE_WAIT_MS"] = "8";
        if (V("LP_FGVER") == "3.1") psi.Environment["LARP_FSR_FG_VERSION"] = "3.1";
        if (V("LP_FGPROXY") == "1") psi.Environment["LARP_FSR_FG_PROXY"] = "1";
    }

    /// <summary>O README do iceboerg: Series X com 12 GB ou mais, Series S com 8 a 10 (11: uma folga para o que o Windows informa).</summary>
    public static bool IceSeriesS(IReadOnlyDictionary<string, string> o) => o.GetValueOrDefault("LP_CONSOLE", "") switch
    {
        "x" => false,
        "s" => true,
        _ => GpuInfo.VideoMemory < 11UL << 30,
    };

    /// <summary>
    /// No Series S a iluminação global do jogo fica em "low", que pisca em manchas escuras (issue 414 do larp-amd). Como o
    /// launch.ps1 deles: põe "medium" uma vez, só quando o settings.ini ainda não diz nada (a escolha do F10 fica).
    /// </summary>
    public static void IceSeriesSLight(string dataDir, string titleId)
    {
        var path = Path.Combine(dataDir, titleId, "settings.ini");
        var text = File.Exists(path) ? File.ReadAllText(path) : "[picture]\r\n";
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?m)^\s*global_illumination_quality\s*=")) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.TrimEnd() + "\r\nglobal_illumination_quality = medium\r\n", new System.Text.UTF8Encoding(false));
    }

    /// <summary>Series S ou X: o escolhido, ou pela memória da placa (o README deles: Series S para placas de 6 a 12 GB).</summary>
    public static bool SeriesS(IReadOnlyDictionary<string, string> o) => o.GetValueOrDefault("LP_CONSOLE", "") switch
    {
        "x" => false,
        "s" => true,
        _ => GpuInfo.VideoMemory < 14UL << 30,
    };

    /// <summary>
    /// O shader heap que o JOGAR deve deixar no driver da NVIDIA: 2048 MB nas placas de 12 GB ou mais e 1024 nas outras
    /// (o docs/nv-profile.md deles), o escolhido, ou null (não mexer, ou o port de AMD, ou uma placa que não é NVIDIA).
    /// </summary>
    /// <summary>O shader substituto que enche a memória no compilador de alguns drivers da NVIDIA (issues #230 e #249 do larp).</summary>
    public const string HeavyShadowShader = "191ecaed66eea3b1";

    /// <summary>
    /// Abrir sem o shader de sombra substituto? Só no larp NVIDIA. "on" = sempre com ele, "off" = sem; no automático,
    /// sem ele nos drivers da NVIDIA antes do 621 (o 616 enche a memória; o 621.47 monta tudo) ou depois de uma partida
    /// que caiu sem memória (<paramref name="crashedOom"/>).
    /// </summary>
    public bool SkipHeavyShadow(IReadOnlyDictionary<string, string> o, bool crashedOom) =>
        Nvidia && !Dilih && !Vodka && !Sixmoon3 && !Clancy && !Yotikz && !Palmline && !MoreBetter && !Kelvaroq && o.GetValueOrDefault("LP_SOMBRA", "") switch
        {
            "on" => false,
            "off" => true,
            _ => crashedOom || NvidiaDriver() is { } v && v < 621.00,
        };

    /// <summary>
    /// A versão do driver da NVIDIA como a NVIDIA escreve (621.47), das 5 últimas casas da do Windows (32.0.16.2147).
    /// null = sem NVIDIA ou não deu para ler.
    /// </summary>
    public static double? NvidiaDriver()
    {
        foreach (var card in GpuInfo.Current.Split(" | "))
        {
            if (!card.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) continue;
            var m = System.Text.RegularExpressions.Regex.Match(card, @"\b\d+\.\d+\.(\d+)\.(\d+)\s*$");
            if (!m.Success) continue;
            var digits = m.Groups[1].Value + m.Groups[2].Value.PadLeft(4, '0');
            if (digits.Length < 5) continue;
            digits = digits[^5..];
            return int.Parse(digits[..3]) + int.Parse(digits[3..]) / 100.0;
        }
        return null;
    }

    /// <summary>
    /// Uma cópia da pasta shader-replace do pacote sem o shader de sombra pesado, em %LOCALAPPDATA%\larp (fora do
    /// pacote: o pacote fica igual ao deles). O larp lê dela pelo LARP_SHADER_REPLACE. Atualiza a cópia quando o
    /// pacote muda. null = o pacote não tem a pasta (aí não há o que tirar).
    /// </summary>
    public string? ShadowlessReplaceDir(string exe)
    {
        var src = Path.Combine(Path.GetDirectoryName(exe)!, "shader-replace");
        if (!Directory.Exists(src)) return null;
        var dst = Path.Combine(Home, "shader-replace-sem-sombra");
        Directory.CreateDirectory(dst);
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.EnumerateFiles(src))
        {
            var name = Path.GetFileName(f);
            if (name.StartsWith(HeavyShadowShader, StringComparison.OrdinalIgnoreCase)) continue;
            wanted.Add(name);
            var to = Path.Combine(dst, name);
            var a = new FileInfo(f);
            var b = new FileInfo(to);
            if (!b.Exists || b.Length != a.Length || b.LastWriteTimeUtc != a.LastWriteTimeUtc)
            {
                File.Copy(f, to, overwrite: true);
                File.SetLastWriteTimeUtc(to, a.LastWriteTimeUtc);
            }
        }
        foreach (var f in Directory.EnumerateFiles(dst))
            if (!wanted.Contains(Path.GetFileName(f))) File.Delete(f); // de uma versão anterior do pacote
        return dst;
    }

    /// <summary>
    /// O log do larp diz, no começo, o shader heap que o driver deu: "shader heap: 512 MiB, the driver's default" quando o
    /// perfil não está gravado (nunca gravou, a pessoa recusou o pedido do Windows, ou uma atualização do driver o apagou).
    /// </summary>
    public static bool HeapAtDriverDefault(string? log)
    {
        if (log is null) return false;
        try
        {
            using var f = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buf = new byte[64 * 1024];
            var n = f.Read(buf, 0, buf.Length);
            return HeapAtDriverDefaultText(System.Text.Encoding.UTF8.GetString(buf, 0, n));
        }
        catch { return false; }
    }

    public static bool HeapAtDriverDefaultText(string head) =>
        head.Split('\n').Any(l => l.StartsWith("nvidia", StringComparison.Ordinal) && l.Contains("shader heap: 512 MiB", StringComparison.Ordinal)
                                  && l.Contains("the driver's default", StringComparison.Ordinal));

    public int? HeapWanted(IReadOnlyDictionary<string, string> o) =>
        Clancy ? ClancyHeap(o.GetValueOrDefault("LP_HEAP", "")) : Nvidia && !Dilih && !Vodka && !Yotikz && !Kelvaroq ? NvidiaHeap(o.GetValueOrDefault("LP_HEAP", "")) : null;

    /// <summary>O README do Clancy: 2048 MB em toda placa NVIDIA (o padrão do driver, 512, dá "Device Lost"). null = outra placa ou "não mexer".</summary>
    public static int? ClancyHeap(string choice)
    {
        if (!GpuInfo.Current.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return null;
        return choice switch { "off" => null, "1024" => 1024, _ => 2048 };
    }

    /// <summary>O mesmo para o MiniXS, que é feito sobre o larp: o valor para a escolha ("" = automático), ou null.</summary>
    public static int? NvidiaHeap(string choice)
    {
        if (!GpuInfo.Current.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return null;
        return choice switch
        {
            "off" => null,
            "2048" => 2048,
            "1024" => 1024,
            _ => GpuInfo.VideoMemory >= 12UL << 30 ? 2048 : 1024,
        };
    }

    /// <summary>
    /// "vodka.exe nvprofile": põe o shader heap no perfil do driver da NVIDIA para o vodka.exe. O código de saída dele: 0
    /// gravado, 1 falhou, 2 precisa de administrador, 3 nada a fazer. Com <paramref name="elevated"/>, o Windows pede a
    /// permissão (UAC); null = recusou no UAC ou não abriu.
    /// </summary>
    public static async Task<int?> VodkaProfileAsync(string exe, bool elevated, string port = Larp.VodkaKey)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = elevated,
            CreateNoWindow = !elevated,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = PackageDir(exe),
            Arguments = "nvprofile",
        };
        if (elevated) psi.Verb = "runas";
        else PortEnv.Clean(psi, port);
        Process? p;
        try { p = await Task.Run(() => Process.Start(psi)); }
        catch (Win32Exception) { return null; } // recusou no UAC (1223) ou o Windows não abriu
        if (p is null) return null;
        using (p)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await p.WaitForExitAsync(cts.Token);
            return p.ExitCode;
        }
    }

    /// <summary>
    /// "larp.exe nv-profile --mb N" como administrador: o Windows mostra o pedido de permissão (UAC). true = feito;
    /// false = o usuário recusou; exceção = o larp não conseguiu (a mensagem diz o código).
    /// </summary>
    public static async Task<bool> ApplyHeapAsync(string exe, int mb, string? forExe = null)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = PackageDir(exe),
            Arguments = $"nv-profile --mb {mb}" + (forExe is null ? "" : $" --exe {forExe}"),
        };
        Process? p;
        try { p = await Task.Run(() => Process.Start(psi)); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; } // recusou no UAC
        if (p is null) return false;
        using (p)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await p.WaitForExitAsync(cts.Token);
            if (p.ExitCode != 0) throw new InvalidOperationException(Tr.F("o nv-profile do larp terminou com o código {0}", p.ExitCode));
        }
        return true;
    }

    /// <summary>
    /// As opções principais (para o painel ligar FPS e configuração), com as escolhas do menu do próprio jogo que pesam
    /// (GameMenuChoices): a geração de quadros do larp e do Donnie Alpha fica só no settings.ini, e o painel não sabia
    /// quem jogava com ela (Discord, 10/12: "o Donnie Alpha fecha toda hora por causa do frame gen").
    /// </summary>
    public Dictionary<string, string> MainSettings(Settings s)
    {
        var all = Current(s).ToDictionary(p => p.Key, p => p.Value.Length > 0 ? p.Value : "padrão");
        foreach (var (k, v) in GameMenuChoices(DataDir)) all[k] = v;
        return all;
    }

    /// <summary>O CONFIGURAR pediu a geração de quadros por variável nesta abertura (as opções do Clancy)?</summary>
    public static bool FrameGenAsked(ProcessStartInfo psi, LarpPort lp) =>
        psi.Environment.ContainsKey(lp.Var("XESS_FG"))
        || psi.Environment.TryGetValue(lp.Var("FRAME_GENERATION"), out var fg) && fg is not (null or "" or "off" or "0");

    /// <summary>
    /// A geração de quadros está ligada no F10 (o settings.ini mais novo diz 2x a 6x)? O "default" é desligada: o motor
    /// abre com ela desligada ("frame generation off at the start" no log). Report #239: contado como ligado, o launcher
    /// dizia que tinha desligado a geração de quadros e escondia o conselho da queda do driver.
    /// </summary>
    public static bool FrameGenOn(string dataDir) =>
        GameMenuChoices(dataDir).GetValueOrDefault("LP_GAME_FG", "padrão") is not ("padrão" or "off" or "0" or "default");

    /// <summary>
    /// Placa de até 10 GB: a geração de quadros ocupa 1,5 a 2 GB dela, fixos, sem nada reservado antes (o larp já corta
    /// as texturas para um terço da placa abaixo de 10 GB). Com o mod menu ou uma queda por memória, é ela que sobra.
    /// </summary>
    public static bool SmallCardForFrameGen(ulong videoMemory) => videoMemory > 0 && videoMemory < 11UL << 30;

    /// <summary>
    /// Desliga a geração de quadros no F10 (frame_generation = off no settings.ini mais novo), para a pessoa ver e poder
    /// ligar de novo lá. true = estava ligada e foi desligada. Nunca joga erro.
    /// </summary>
    public static bool TurnOffFrameGen(string dataDir)
    {
        try
        {
            if (!FrameGenOn(dataDir)) return false;
            var ini = MenuFile(dataDir)!;
            var text = File.ReadAllText(ini);
            // no lmb.toml os textos vão entre aspas, e a linha muda de nome quando o motor arruma o arquivo
            var word = ini.EndsWith(".toml", StringComparison.OrdinalIgnoreCase) ? "\"off\"" : "off";
            var off = System.Text.RegularExpressions.Regex.Replace(text, @"(?m)^(\s*(?:frame_generation|fg_multiplier)\s*=\s*)[^\r\n]*", "${1}" + word);
            if (off == text) return false;
            File.WriteAllText(ini, off, new System.Text.UTF8Encoding(false));
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// O arquivo em que o F10 grava: o settings.ini mais novo em data\&lt;título&gt; ou, no Larp More Better da v0.7 em
    /// diante, o lmb.toml ao lado da data (o mais novo dos dois, para quem volta à v0.6.3). null = nenhum ainda.
    /// </summary>
    private static string? MenuFile(string dataDir)
    {
        var files = Directory.Exists(dataDir) ? Directory.GetFiles(dataDir, "settings.ini", SearchOption.AllDirectories) : [];
        if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(dataDir)) is { } home && Path.Combine(home, MoreBetterPackage.ConfigName) is var toml && File.Exists(toml))
            files = [toml, .. files];
        return files.OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    /// <summary>As chaves do settings.ini do larp que vão para o painel, com o nome que elas têm lá.</summary>
    internal static readonly (string Ini, string Key)[] GameMenuKeys =
    [
        ("frame_generation", "LP_GAME_FG"), ("frame_generator", "LP_GAME_FG_TYPE"),
        ("upscaler", "LP_GAME_UPSCALER"), ("upscaler_mode", "LP_GAME_UPSCALER_MODE"), ("resolution", "LP_GAME_RES"),
    ];

    /// <summary>
    /// O que a pessoa escolheu no menu do jogo (o arquivo do F10, <see cref="MenuFile"/>): geração de quadros, quem
    /// gera, upscaler, modo e resolução. Sem a linha: "padrão" (o do larp, geração de quadros desligada). Nunca joga erro.
    /// </summary>
    public static Dictionary<string, string> GameMenuChoices(string dataDir)
    {
        var o = new Dictionary<string, string>();
        try
        {
            var ini = MenuFile(dataDir);
            if (ini is null) return o;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in MoreBetterPackage.Lines(File.ReadAllText(ini))) values[key] = value;
            // o lmb.toml depois que o motor arruma: as duas da geração de quadros com os nomes novos
            foreach (var (now, old) in new[] { ("fg_multiplier", "frame_generation"), ("fg_backend", "frame_generator") })
                if (values.TryGetValue(now, out var v)) values.TryAdd(old, v);
            foreach (var (name, key) in GameMenuKeys)
                o[key] = values.TryGetValue(name, out var v) && v.Length is > 0 and <= 40 ? v : "padrão";
        }
        catch { /* sem o arquivo ou aberto pelo jogo: vai sem essas */ }
        return o;
    }
}

public static class Larp
{
    public const string Key = "larp";
    public const string AmdKey = "larpamd";
    /// <summary>O fork do iceboerg00 (github.com/iceboerg00/larp-amd), guardado pelo backup-larp-ice.yml.</summary>
    public const string IceKey = "larpice";
    /// <summary>O larp-dilih (github.com/RicerBoy/DropItLikeItsHot), guardado pelo backup-larp-dilih.yml.</summary>
    public const string DilihKey = "larpdilih";
    public const string ExeName = "larp.exe";
    /// <summary>O Donnie Alpha (releases "donniealpha-v&lt;versão&gt;" no repositório do Donnie): NVIDIA e AMD.</summary>
    public const string AlphaKey = "donniealpha";
    public const string AlphaAmdKey = "donniealphaamd";
    public const string AlphaExeName = "donnie-alpha.exe";
    /// <summary>O VODKA (skuza-oss/vodka), guardado pelo backup-vodka.yml com os runtimes.</summary>
    public const string VodkaKey = "vodka";
    public const string VodkaExeName = "vodka.exe";
    public const string WhiskeyExeName = "whiskey.exe";
    /// <summary>O Vodka Continued (git.gtahub.st/ClemEsBot1/vodka-continued), guardado pelo backup-vodkacont.yml com os runtimes.</summary>
    public const string VodkaContKey = "vodkacont";
    public const string VodkaContExeName = "vodka-continued.exe";
    /// <summary>O Tequila (recompdev/tequila), guardado pelo backup-tequila.yml com os runtimes.</summary>
    public const string TequilaKey = "tequila";
    public const string TequilaExeName = "tequila.exe";
    /// <summary>O Project Kovak (github.com/wagnur/Project-Kovak), guardado pelo backup-kovak.yml com os runtimes.</summary>
    public const string KovakKey = "kovak";
    public const string KovakExeName = "kovak.exe";
    /// <summary>O Yotikz (github.com/Kosko4578/yotikz), guardado pelo backup-yotikz.yml com o DLSS, o Streamline e o FSR.</summary>
    public const string YotikzKey = "yotikz";
    /// <summary>A camada (bin\yotikz.exe), não o app deles (Yotikz.exe na raiz do zip, que o backup tira).</summary>
    public const string YotikzExeName = "yotikz.exe";
    /// <summary>O Palmline (github.com/DismalWraps/Palmline), guardado pelo backup-palmline.yml (com o D3D12 do Agility SDK).</summary>
    public const string PalmlineKey = "palmline";
    public const string PalmlineExeName = "palmline.exe";

    /// <summary>O Larp More Better (larp-more-better/larp-more-better), guardado pelo backup-larpmb.yml (o zip inteiro, das partes).</summary>
    public const string LarpMbKey = "larpmb";

    /// <summary>O Kelvaroq (fablinoo/kelvaroq), guardado pelo backup-kelvaroq.yml (a pasta bin\ do repositório).</summary>
    public const string KelvaroqKey = "kelvaroq";
    public const string KelvaroqExeName = "kelvaroq-engine.exe";
    /// <summary>O Clancy (github.com/ka1qux/clancy-larp), guardado pelo backup-clancy.yml com os runtimes.</summary>
    public const string ClancyKey = "clancy";
    public const string ClancyExeName = "clancy.exe";
    /// <summary>O 4 Players Co-op (github.com/vyksav/4PlayersCoop), guardado pelo backup-coop4.yml sobre o larp v1.2.4.</summary>
    public const string Coop4Key = "coop4";
    public const string Coop4ExeName = "larp-coop.exe";
    /// <summary>O Sherex AMD (github.com/lyrio4148-code/Sherex-AMD), guardado pelo backup-sherex.yml. O programa é o vodka.exe dele.</summary>
    public const string SherexKey = "sherex";
    /// <summary>O Radeon City (github.com/Motatech2009/RadeonCity), guardado pelo backup-radeoncity.yml sobre o Sherex AMD 2.4.28.</summary>
    public const string RadeonCityKey = "radeoncity";
    public const string WhiskeyKey = "whiskey";
    public const string VodkaRdnaKey = "vodkardna";
    /// <summary>O Port Gellhorn (github.com/luannzin/port-gellhorn), guardado pelo backup-gellhorn.yml com o D3D12.</summary>
    public const string GellhornKey = "gellhorn";
    /// <summary>O sixmoon 3 (git.sixmoon.org/SrMoon/sixmoon), guardado pelo backup-sixmoon3.yml.</summary>
    public const string Sixmoon3Key = "sixmoon3";
    public const string Sixmoon3ExeName = "sixmoon.exe", Sixmoon3AmdExeName = "sixmoon-amd.exe", Sixmoon3IntelExeName = "sixmoon-intel.exe";
    /// <summary>A variável com que o Donnie (e o Donnie Alpha) sabem que foram abertos pelo launcher.</summary>
    public const string AlphaLauncherVar = "LAUNCHERDORAFA_DONNIE";

    public static readonly LarpPort NvidiaPort = new() { Key = Key, Folder = "larp", Name = "larp", Nvidia = true };
    public static readonly LarpPort AmdPort = new() { Key = AmdKey, Folder = "larp-amd", Name = "larp AMD", Nvidia = false };
    public static readonly LarpPort IcePort = new() { Key = IceKey, Folder = "larp-iceboerg", Name = "larp iceboerg", Nvidia = false, Ice = true };
    public static readonly LarpPort DilihPort = new() { Key = DilihKey, Folder = "larp-dilih", Name = "larp DILIH", Nvidia = true, Dilih = true };
    public static readonly LarpPort VodkaPort = new() { Key = VodkaKey, Folder = "vodka", Name = "VODKA", Nvidia = true, Vodka = true };
    public static readonly LarpPort Sixmoon3Port = new() { Key = Sixmoon3Key, Folder = "sixmoon3", Name = "sixmoon 8", Nvidia = true, Sixmoon3 = true };
    // Nvidia = true só para as contas do shader heap (que conferem a placa): o Clancy roda em AMD, NVIDIA e Intel
    public static readonly LarpPort ClancyPort = new() { Key = ClancyKey, Folder = "clancy", Name = "Clancy", Nvidia = true, Clancy = true };
    public static readonly LarpPort SherexPort = new() { Key = SherexKey, Folder = "sherex-amd", Name = "Sherex AMD", Nvidia = false, Sherex = true };
    public static readonly LarpPort RadeonCityPort = new() { Key = RadeonCityKey, Folder = "radeon-city", Name = "Radeon City", Nvidia = false, Sherex = true, RadeonCity = true };
    public static readonly LarpPort WhiskeyPort = new() { Key = WhiskeyKey, Folder = "whiskey", Name = "Whiskey", Nvidia = true, Vodka = true, Whiskey = true };
    public static readonly LarpPort VodkaContPort = new() { Key = VodkaContKey, Folder = "vodka-continued", Name = "Vodka Continued", Nvidia = true, Vodka = true, Continued = true };
    public static readonly LarpPort TequilaPort = new() { Key = TequilaKey, Folder = "tequila", Name = "Tequila", Nvidia = true, Vodka = true, Tequila = true };
    public static readonly LarpPort KovakPort = new() { Key = KovakKey, Folder = "kovak", Name = "Project Kovak", Nvidia = true, Vodka = true, Kovak = true };
    public static readonly LarpPort VodkaRdnaPort = new() { Key = VodkaRdnaKey, Folder = "vodka-rdna", Name = "VODKA RDNA", Nvidia = false, Vodka = true };
    public static readonly LarpPort GellhornPort = new() { Key = GellhornKey, Folder = "port-gellhorn", Name = "Port Gellhorn", Nvidia = false, Gellhorn = true };
    public static readonly LarpPort Coop4Port = new() { Key = Coop4Key, Folder = "coop4", Name = "4 Players Co-op", Nvidia = false, Coop4 = true };
    public static readonly LarpPort YotikzPort = new() { Key = YotikzKey, Folder = "yotikz", Name = "Yotikz", Nvidia = true, Yotikz = true };
    // Nvidia = true para o shader heap (o nv-profile confere a placa) e o DLSS; ele roda também em AMD e Intel
    public static readonly LarpPort PalmlinePort = new() { Key = PalmlineKey, Folder = "palmline", Name = "Palmline", Nvidia = true, Palmline = true };
    // Nvidia = true para o shader heap (o larp.exe deles tem o nv-profile) e o DLSS; o pacote "universal" roda também em AMD
    public static readonly LarpPort LarpMbPort = new() { Key = LarpMbKey, Folder = "larp-more-better", Name = "Larp More Better", Nvidia = true, MoreBetter = true };
    // Nvidia = true para o DLSS (o Streamline vem no pacote); roda também em AMD e Intel Arc. O shader heap fica com eles.
    public static readonly LarpPort KelvaroqPort = new() { Key = KelvaroqKey, Folder = "kelvaroq", Name = "Kelvaroq", Nvidia = true, Kelvaroq = true };
    public static readonly LarpPort AlphaPort = new() { Key = AlphaKey, Folder = "donnie-alpha", Name = "Donnie Alpha", Nvidia = true, Alpha = true };
    public static readonly LarpPort AlphaAmdPort = new() { Key = AlphaAmdKey, Folder = "donnie-alpha-amd", Name = "Donnie Alpha AMD", Nvidia = false, Alpha = true };

    /// <summary>Todos os ports da família larp (o teste confere que o .exe de cada um é visto como o jogo aberto).</summary>
    public static readonly LarpPort[] All = [NvidiaPort, AmdPort, IcePort, DilihPort, VodkaPort, Sixmoon3Port, ClancyPort, SherexPort, WhiskeyPort, VodkaContPort, TequilaPort,
                                             VodkaRdnaPort, KovakPort, YotikzPort, PalmlinePort, LarpMbPort, KelvaroqPort, RadeonCityPort, GellhornPort, Coop4Port, AlphaPort, AlphaAmdPort];

    /// <summary>Um dos ports feitos sobre o larp (os mesmos comandos): larp, larp AMD, larp iceboerg, larp DILIH, VODKA e Donnie Alpha.</summary>
    public static bool Is(string? key) => key is Key or AmdKey or IceKey or DilihKey or VodkaKey or ClancyKey or SherexKey or WhiskeyKey or VodkaContKey or TequilaKey or VodkaRdnaKey or KovakKey or YotikzKey or PalmlineKey or LarpMbKey or KelvaroqKey or RadeonCityKey or GellhornKey or Coop4Key or Sixmoon3Key or AlphaKey or AlphaAmdKey;
    public static bool IsAlpha(string? key) => key is AlphaKey or AlphaAmdKey;
    public static LarpPort Of(string key) => key switch
    {
        IceKey => IcePort,
        DilihKey => DilihPort,
        VodkaKey => VodkaPort,
        ClancyKey => ClancyPort,
        SherexKey => SherexPort,
        WhiskeyKey => WhiskeyPort,
        VodkaContKey => VodkaContPort,
        TequilaKey => TequilaPort,
        VodkaRdnaKey => VodkaRdnaPort,
        KovakKey => KovakPort,
        YotikzKey => YotikzPort,
        PalmlineKey => PalmlinePort,
        LarpMbKey => LarpMbPort,
        KelvaroqKey => KelvaroqPort,
        RadeonCityKey => RadeonCityPort,
        GellhornKey => GellhornPort,
        Coop4Key => Coop4Port,
        Sixmoon3Key => Sixmoon3Port,
        AmdKey => AmdPort,
        AlphaKey => AlphaPort,
        AlphaAmdKey => AlphaAmdPort,
        _ => NvidiaPort,
    };

    private static readonly (string, string)[] OffDefault = [("", "Desligado (padrão)"), ("1", "Ligado")];

    private static VictoryOption[] Common(string autoConsole) =>
    [
        new("LP_CONSOLE", "Console que o jogo vê", "O Series S pede menos da placa (1080p, menos memória de vídeo); o Series X é mais nítido e mais pesado. No automático, o launcher escolhe pela memória da sua placa.",
            [("", autoConsole), ("x", "Series X"), ("s", "Series S")], Section: "IMAGEM"),
        new("LP_HDR", "HDR", "Saída em HDR10, quando o HDR do Windows está ligado.", OffDefault),
        new("LP_FPS", "Limite de fps", "Quantos quadros por segundo o jogo busca (o do próprio jogo é 30). O DLSS, o FSR, a geração de quadros e o Reflex ficam no menu do jogo (F10).",
            [("", "60 (padrão)"), ("40", "40"), ("30", "30")], Section: "DESEMPENHO"),
        new("LP_BUDGET", "Memória para texturas", "Quanto da memória da placa o jogo usa para texturas e geometria. Se a linha VRAM do painel (F9) enche e o jogo trava, baixe: ele tira detalhe das texturas para caber.",
            // degraus mais finos (report #149, 13/12: na 3070 Ti, 3000 travava e 2000 tirava detalhe à toa; 2700 era o certo)
            [("", "A do jogo (padrão)"), ("3500", "3500 MB"), ("3000", "3000 MB"), ("2800", "2800 MB"), ("2500", "2500 MB"), ("2200", "2200 MB"), ("2000", "2000 MB"), ("1500", "1500 MB")]),
        new("LP_FG_MODS", "Geração de quadros com o mod menu", "A geração de quadros (ligada no F10) ocupa 1,5 a 2 GB da placa, e o mod menu e o co-op carregam muito de uma vez (carros, amigos, teleporte). Juntos, nas placas de até 10 GB, a memória acaba e o jogo fecha. No automático, com o mod menu ligado nessas placas, ela fica desligada só naquela partida; sem o mod menu, vale a do F10.",
            [("", "Automático (desligar nas placas de até 10 GB)"), ("keep", "Deixar como está no F10")]),
        new("LP_INTRO", "Vídeo de abertura", "Mostra o vídeo de abertura do jogo em vez de pular direto para o menu.",
            [("", "Pular (padrão)"), ("1", "Mostrar")]),
        new("LP_MOUSE", "Câmera no mouse 1:1", "A câmera segue o mouse direto, sem a zona morta e a suavização do analógico.",
            [("", "Desligado (padrão)"), ("direct", "Ligado")], Section: "CONTROLES"),
    ];

    public static readonly VictoryOption[] NvidiaBaseOptions =
    [
        .. Common("Automático (pela placa)"),
        new("LP_HEAP", "Shader heap do driver", "Um ajuste do driver da NVIDIA (o perfil \"Larp (shader heap)\") que evita o travamento 0x887A0005 (device lost). Ao clicar em JOGAR, o Windows pede permissão de administrador uma vez para o larp gravar. No automático: 2048 MB nas placas de 12 GB ou mais e 1024 nas outras.",
            [("", "Automático"), ("2048", "2048 MB"), ("1024", "1024 MB"), ("off", "Não mexer no driver")], Section: "DRIVER"),
        new("LP_SOMBRA", "Shader de sombra do larp", "O larp troca o shader das sombras do jogo por um feito à mão. Em alguns drivers da NVIDIA (os 616, e algumas RTX 5060), montar esse shader enche a memória do PC e o jogo cai (\"O Windows ficou sem memória\"; issues #230 e #249 do larp). Sem ele, o jogo usa a tradução automática das sombras. No automático: sem ele nos drivers antes do 621, ou depois de uma partida que caiu assim.",
            [("", "Automático"), ("on", "Sempre usar"), ("off", "Não usar")], Section: "DRIVER"),
    ];

    public static readonly VictoryOption[] AmdBaseOptions = Common("Automático (pela placa)");

    /// <summary>
    /// As do larp, com a memória para texturas a partir de 2000 MB (abaixo disso o jogo para no carregamento) e as duas
    /// chaves do Donnie Alpha 1.1.0 que vêm desligadas: ficam aqui para o painel medir quem liga contra quem não liga
    /// (/api/opcoes) antes de virarem padrão. Um Alpha mais antigo não lê nenhuma das duas.
    /// </summary>
    private static VictoryOption[] AlphaOf(VictoryOption[] larp) =>
    [
        .. larp.Select(x => x.Var == "LP_BUDGET" ? x with
        {
            Help = "Quanto da memória da placa o jogo usa para texturas e geometria. No padrão, o Donnie Alpha escolhe pelo tamanho da placa. Se a linha VRAM do painel (F9) enche e o jogo trava, baixe: ele tira detalhe das texturas para caber. Abaixo de 2000 MB o jogo para no carregamento, por isso não há valor menor.",
            Values = [("", "Pela placa (padrão)"), ("3000", "3000 MB"), ("2500", "2500 MB"), ("2000", "2000 MB")],
        } : x),
        new("LP_ZERO", "Zerar memória sem engasgo (em teste)", "A partir do Donnie Alpha 1.1.0. Nos processadores Intel, o jogo usa uma instrução que só os AMD têm para zerar memória, e cada uso custa um tropeço (uns 30 mil por segundo no mundo aberto). Ligado, o Alpha troca isso por escritas comuns: o Clancy mediu 9% mais FPS num Intel. Num processador AMD não muda nada. Em teste: se o jogo passar a fechar, desligue.",
            OffDefault, Section: "EM TESTE"),
        new("LP_GUARD", "Segurar os shaders com pouca memória (em teste)", "A partir do Donnie Alpha 1.1.0. Enquanto o jogo faz os shaders parado no menu e a memória do Windows está acabando, só dois compiladores seguem e os outros esperam ela voltar. Para quem vê \"O Windows ficou sem memória\" ou o jogo fechar durante os shaders. Fazer os shaders pode demorar mais.",
            OffDefault),
    ];

    public static readonly VictoryOption[] AlphaNvidiaOptions = AlphaOf(NvidiaBaseOptions);
    public static readonly VictoryOption[] AlphaAmdOptions = AlphaOf(AmdBaseOptions);

    /// <summary>
    /// As do 4 Players Co-op: as do larp sem a câmera no mouse (cada jogador escolhe o aparelho no menu F8) e sem a da
    /// geração de quadros com o mod menu (aqui não há mod menu). O console padrão é o Series S, como o Play-Coop.cmd deles.
    /// </summary>
    public static readonly VictoryOption[] Coop4Options = Common("Series S (como o mod pede)").Where(o => o.Var is not ("LP_MOUSE" or "LP_FG_MODS")).ToArray();

    /// <summary>
    /// As do larp, sem as de DRIVER (o larp.exe do DILIH não grava o shader heap) e sem a câmera no mouse 1:1 (o
    /// LARP_MOUSE_CAMERA não existe nele nem no VODKA).
    /// </summary>
    private static readonly VictoryOption[] DilihBase = Common("Automático (pela placa)").Where(o => o.Var != "LP_MOUSE").ToArray();

    /// <summary>As resoluções que o VODKA aceita no LARP_RESOLUTION (a lista do próprio jogo, com as 16:10 da v0.5.5).</summary>
    public static readonly string[] VodkaResolutions =
        ["3840x2400", "3840x2160", "2560x1600", "2560x1440", "1920x1200", "1920x1080", "1680x1050", "1664x936", "1280x800", "1280x720"];

    /// <summary>Os idiomas que o VODKA aceita no LARP_GAME_LANGUAGE (v0.5.5).</summary>
    public static readonly (string Value, string Label)[] VodkaLanguages =
    [
        ("", "O do Windows (padrão)"), ("pt-BR", "Português (Brasil)"), ("pt-PT", "Português (Portugal)"), ("en-US", "English"),
        ("es-ES", "Español (España)"), ("es-MX", "Español (México)"), ("fr-FR", "Français"), ("de-DE", "Deutsch"), ("it-IT", "Italiano"),
        ("ru-RU", "Русский"), ("pl-PL", "Polski"), ("ko-KR", "한국어"), ("zh-CN", "简体中文"), ("zh-TW", "繁體中文"),
    ];

    /// <summary>
    /// As do DILIH (o shader heap do VODKA é gravado sozinho no JOGAR, pelo vodka.exe nvprofile) e as que o launcher do
    /// VODKA passa só na abertura do jogo, que não existem no menu F10: a resolução, o V-Sync, o idioma do jogo, a faixa
    /// "Compiling pipelines" e o painel de desempenho (report 104, 11/12: "não dá para trocar a resolução aqui").
    /// </summary>
    private static readonly VictoryOption[] VodkaBase =
    [
        .. DilihBase.TakeWhile(o => o.Var != "LP_FPS"),
        new("LP_RES", "Resolução", "O tamanho em que o jogo desenha a tela. Só vale ao abrir o jogo (no F10 não tem). Menor = mais fps. No padrão, é a do console: 1080p no Series S e 4K no Series X. As 16:10 (1920x1200, 2560x1600...) precisam do VODKA v0.5.5 ou mais novo.",
            [("", "A do console (padrão)"), .. VodkaResolutions.Select(r => (r, r))]),
        new("LP_VSYNC", "V-Sync", "Trava os quadros na frequência do monitor, para a imagem não rasgar. Pode aumentar o atraso do controle.", OffDefault),
        .. DilihBase.SkipWhile(o => o.Var != "LP_FPS"),
        new("LP_OVERLAY", "Painel de desempenho", "Mostra o fps e o tempo de cada quadro num canto, desde o começo do jogo.", OffDefault),
        new("LP_BANNER", "Faixa \"Compiling pipelines\"", "A faixa no alto da tela enquanto o jogo monta os pipelines. Escondida, ele continua montando do mesmo jeito. Precisa do VODKA v0.5.5 ou mais novo.",
            [("", "Mostrar (padrão)"), ("hide", "Esconder")]),
        new("LP_LANG", "Idioma do jogo", "O idioma dos textos e legendas do jogo. No padrão, o jogo usa o idioma do Windows. Precisa do VODKA v0.5.5 ou mais novo.", VodkaLanguages, Section: "JOGO"),
    ];

    /// <summary>As resoluções do launcher do Clancy (a lista do jogo e as ultrawide; desde a 1.7.2 ele aceita qualquer tamanho par).</summary>
    public static readonly string[] ClancyResolutions =
        ["3840x2160", "2560x1440", "1920x1080", "1664x936", "1600x900", "1280x720", "5120x2160", "3840x1600", "3440x1440", "2560x1080", "5120x1440", "3840x1080"];

    private static readonly string[] ClancyModes = ["native", "ultra quality", "quality", "balanced", "performance", "ultra performance"];

    /// <summary>O tamanho de desenho de cada modo do upscaler, como o launcher do Clancy passa no CLANCY_UPSCALER_SCALE.</summary>
    public static string? ClancyScale(string mode) => mode switch
    {
        "native" => "1", "ultra quality" => "0.77", "quality" => "0.667", "balanced" => "0.58", "performance" => "0.5", "ultra performance" => "0.333", _ => null,
    };

    private static readonly (string, string)[] AsInGame = [("", "Como está no jogo (F10)"), ("on", "Ligado"), ("off", "Desligado")];

    /// <summary>
    /// Tudo o que o launcher do Clancy oferece (as páginas Jogo, Qualidade, Entrada e Avançado dele), passado como ele
    /// passa: pelas variáveis CLANCY_* (que valem mais que o settings.ini) e, no que só existe no arquivo, pelo
    /// settings.ini do jogo. Vazio = o launcher não diz nada e vale o que está no F10. Ficam de fora só as ferramentas
    /// dele (OptiScaler, MFG Unlocker) e a caixa de variáveis à mão.
    /// </summary>
    /// <summary>
    /// As do larp sem a câmera no mouse 1:1 (no Clancy ela já é o padrão com teclado e mouse), com a memória para texturas
    /// a partir de 2000 MB (abaixo disso o Clancy não passa o valor) e o shader heap do README dele (2048 MB).
    /// </summary>
    public static readonly VictoryOption[] ClancyOptions = BuildClancyOptions();

    private static VictoryOption[] BuildClancyOptions()
    {
        static string ModeName(string m) => m switch
        {
            "native" => "nativo", "ultra quality" => "ultra qualidade", "quality" => "qualidade", "balanced" => "equilibrado",
            "performance" => "desempenho", _ => "ultra desempenho",
        };
        var common = Common("Automático (pela placa)").Where(o => o.Var != "LP_MOUSE").ToDictionary(o => o.Var);
        return
        [
            common["LP_CONSOLE"],
            new("LP_RES", "Resolução", "O tamanho em que o jogo desenha a tela. Menor = mais fps e menos memória da placa. As 21:9 e 32:9 são para monitor ultrawide. Só vale ao abrir o jogo.",
                [("", "A do jogo (padrão)"), .. ClancyResolutions.Select(r => (r, r.Replace("x", " × ") + (r == "3840x2160" ? " (4K)" : r is "5120x2160" or "3840x1600" or "3440x1440" or "2560x1080" ? " (21:9)" : r is "5120x1440" or "3840x1080" ? " (32:9)" : "")))]),
            new("LP_WINDOW", "Modo da janela", "Tela cheia sem borda cobre o monitor inteiro; janela deixa o jogo numa janela comum.",
                [("", "Como está no jogo (F10)"), ("borderless", "Tela cheia sem borda"), ("windowed", "Janela")]),
            new("LP_MONITOR", "Monitor", "Em qual monitor o jogo abre, num PC com dois ou mais (o número é o da lista do Windows, em Configurações > Tela).",
                [("", "O principal (padrão)"), ("1", "Monitor 1"), ("2", "Monitor 2"), ("3", "Monitor 3"), ("4", "Monitor 4")]),
            common["LP_HDR"],
            new("LP_EXPOSURE", "Exposição (brilho)", "Deixa a imagem mais clara ou mais escura. Também muda no F10 durante o jogo.",
                [("", "Como está no jogo (F10)"), ("-1.0", "-1,0 (mais escuro)"), ("-0.5", "-0,5"), ("-0.25", "-0,25"), ("0.25", "+0,25"), ("0.5", "+0,5"), ("1.0", "+1,0 (mais claro)")]),
            new("LP_VSYNC", "V-Sync", "Cada quadro espera a atualização do monitor: a imagem não rasga, com um pouco mais de atraso no controle. Com G-SYNC ou FreeSync, desligado é melhor.", AsInGame),

            new("LP_UPSCALER", "Antialiasing e upscaling", "DLSS (placas NVIDIA RTX) ou FSR (qualquer placa) desenham o jogo menor e aumentam: quanto mais para o lado do desempenho, mais fps e menos nitidez. Nativo é o mais nítido e o mais pesado (no Series S ele roda como Qualidade).",
                [("", "Como está no jogo (F10)"), .. ClancyModes.Select(m => ("dlss " + m, "DLSS " + ModeName(m))), .. ClancyModes.Select(m => ("fsr " + m, "FSR " + ModeName(m))), ("game taa", "O do próprio jogo (TAA)")], Section: "QUALIDADE"),
            DlssPresetOption with { Help = "Qual modelo da NVIDIA o DLSS usa. M e L são os do DLSS 4.5: o M é mais nítido e foi feito para o modo desempenho; o L, para o ultra desempenho. São mais pesados nas RTX 20 e 30. O K é o do DLSS 4. No padrão, o Clancy escolhe: o M nas RTX 40 e 50, o K nas 20 e 30. Só vale com o DLSS ligado. Imagem estranha? Volte ao padrão." },
            new("LP_FSRVER", "Versão do FSR", "A mais nova usa o FSR 4 onde a placa tem. O FSR 3.1 é para quando o mais novo dá problema.", [("", "A mais nova (padrão)"), ("3.1", "FSR 3.1")]),
            new("LP_SHARP", "Nitidez", "Quanto a imagem aumentada pelo DLSS ou FSR é realçada.",
                [("", "Como está no jogo (F10)"), ("off", "Desligada"), ("0.2", "0,2"), ("0.4", "0,4"), ("0.6", "0,6"), ("0.8", "0,8"), ("1", "1 (máxima)")]),
            new("LP_FRAMEGEN", "Geração de quadros", "Mais fluido, com um pouco mais de atraso. Precisa do DLSS ou do FSR ligado. MVFG: o do Clancy, em qualquer placa. DLSS: RTX 40 e 50 (3x e 4x só nas RTX 50). Intel XeSS: qualquer placa, se os arquivos do XeSS estiverem no pacote. Ocupa 1,5 a 2 GB da placa.",
                [("", "Como está no jogo (F10)"), ("off", "Desligada"), ("fsr 2x", "FSR 2×"), ("mvfg 2x", "MVFG 2×"), ("mvfg 3x", "MVFG 3×"), ("mvfg 4x", "MVFG 4×"),
                 ("dlss 2x", "DLSS 2×"), ("dlss 3x", "DLSS 3×"), ("dlss 4x", "DLSS 4×"), ("xess 2x", "Intel XeSS 2×"), ("xess 3x", "Intel XeSS 3×"), ("xess 4x", "Intel XeSS 4×")]),
            new("LP_FGBACKEND", "Geração de quadros DLSS por", "O caminho do Clancy ou o NVIDIA Streamline (se os arquivos dele estiverem no pacote), que acerta o ritmo dos quadros do DLSS.",
                [("", "O do Clancy (padrão)"), ("streamline", "NVIDIA Streamline")]),
            common["LP_FG_MODS"],
            new("LP_TEXDETAIL", "Detalhe das texturas", "Texturas um ou dois níveis mais simples, em qualquer distância: para a placa cuja memória enche.",
                [("", "Como está no jogo (F10)"), ("full", "Completo"), ("1 level down", "1 nível abaixo"), ("2 levels down", "2 níveis abaixo")]),
            new("LP_TEXUP", "Melhorias de textura por quadro", "Quantas texturas o jogo melhora por quadro, no máximo. Mais = as texturas ficam nítidas mais rápido, com mais engasgo.",
                [("", "Como está no jogo (F10)"), ("10", "10"), ("20", "20"), ("40", "40")]),
            new("LP_ULTRA", "Qualidade ultra (em teste)", "Põe no nível ultra todas as opções de qualidade do jogo que têm esse nível (sombras, reflexos, água, vegetação...). Bem mais pesado. Desligando, o que estava em ultra volta para o padrão do jogo.",
                [("", "Desligada (padrão)"), ("on", "Ligada")]),
            new("LP_OMM", "Micromapas de opacidade (ray tracing)", "Acelera o ray tracing em folhagem e grades nas placas que têm (o Clancy confere a placa). Desligue se aparecer defeito na vegetação.",
                [("", "Ligados (padrão)"), ("off", "Desligados")]),

            common["LP_FPS"] with { Values = [("", "60 (padrão)"), ("30", "30"), ("40", "40"), ("45", "45"), ("50", "50"), ("75", "75"), ("90", "90"), ("120", "120"), ("144", "144"), ("165", "165"), ("240", "240")] },
            new("LP_PACING", "Ritmo uniforme de quadros", "Cada quadro começa pelo menos um intervalo depois do anterior, nunca antes para compensar um quadro lento. Suaviza os piores quadros.", OffDefault),
            common["LP_BUDGET"] with { Values = [("", "A do jogo (padrão)"), ("3977", "3977 MB"), ("3500", "3500 MB"), ("3000", "3000 MB"), ("2800", "2800 MB"), ("2500", "2500 MB"), ("2200", "2200 MB"), ("2000", "2000 MB")] },
            new("LP_PIPEALL", "Criar todos os pipelines na abertura", "Menos engasgos quando uma cena nova aparece; o jogo abre cerca de 1 minuto mais devagar e usa cerca de 1 GB a mais de memória.", OffDefault),
            new("LP_PIPEWAIT", "Esperar os pipelines a cada quadro", "Quanto cada quadro pode esperar um pipeline que ainda está sendo montado, para tirar o engasgo ao dirigir.",
                [("", "Não esperar (padrão)"), ("4", "4 ms"), ("8", "8 ms"), ("16", "16 ms")]),

            new("LP_INPUT", "Entrada", "No automático, o jogo usa mouse e teclado até um controle ser usado.",
                [("", "Automático (padrão)"), ("mnk", "Só mouse e teclado"), ("pad", "Só controle")], Section: "CONTROLES"),
            new("LP_SENS", "Sensibilidade do mouse", "Quanto a câmera gira por movimento do mouse.",
                [("", "1,0 (padrão)"), ("0.5", "0,5"), ("0.75", "0,75"), ("1.25", "1,25"), ("1.5", "1,5"), ("2.0", "2,0")]),
            new("LP_INVERTY", "Inverter o eixo vertical do mouse", "Mover o mouse para cima olha para baixo.", OffDefault),
            new("LP_PROMPTS", "Ícones dos botões", "Os botões que o jogo mostra na tela. No automático, troca para o último aparelho usado (teclado e mouse ou controle).",
                [("", "Automático (padrão)"), ("xbox", "Xbox"), ("playstation", "PlayStation"), ("keys", "Teclado")]),
            new("LP_DSTRIG", "Gatilhos adaptáveis do DualSense", "Os gatilhos, a luz e a vibração do PS5. No automático, ligam sozinhos quando um controle de PlayStation está conectado. Feche o Steam e o DS4Windows para eles não pegarem o controle.",
                [("", "Automático (padrão)"), ("1", "Sempre ligados"), ("0", "Desligados")]),
            new("LP_SDL", "Controles de Nintendo e outros (SDL)", "Lê outros controles pelo SDL3, se os arquivos dele estiverem no pacote. Com ele, os gatilhos e a luz do DualSense não funcionam.", OffDefault),
            new("LP_FP", "Primeira pessoa ao abrir", "Abre o jogo na visão em primeira pessoa (F7 alterna durante o jogo).", OffDefault),

            new("LP_LANG", "Idioma dos menus do Clancy", "O idioma do menu F10 e dos avisos do Clancy. No padrão, é o do Windows.",
                [("", "O do Windows (padrão)"), ("pt-BR", "Português (Brasil)"), ("en", "English"), ("es", "Español"), ("de", "Deutsch"), ("fr", "Français"), ("it", "Italiano"),
                 ("pl", "Polski"), ("ru", "Русский"), ("tr", "Türkçe"), ("zh-CN", "中文 (简体)"), ("zh-TW", "中文 (繁體)")], Section: "JOGO"),
            common["LP_INTRO"],
            new("LP_OVERLAY", "Painel de desempenho", "Mostra o fps e o tempo de cada quadro desde o começo do jogo (F9 alterna durante o jogo).",
                [("", "Desligado (padrão)"), ("mini", "Pequeno"), ("1", "Médio")]),
            new("LP_AUDIO", "Manter o áudio do jogo na memória", "Para som que picota ou engasga em sessões longas; reserva até 1 GB de RAM para ele. No automático: ligado com 24 GB de RAM ou mais.",
                [("", "Automático (padrão)"), ("on", "Ligado"), ("off", "Desligado")]),
            new("LP_WEATHER", "Correção do clima (em teste)", "Conserta o clima que fica preso (sempre chuva, sempre sol) e acerta a estação do capítulo da história.", OffDefault),
            new("LP_MODS", "Mods da pasta mods do Clancy", "O Clancy carrega todo .dll e .asi da pasta mods dele ao abrir o jogo. Desligado, não carrega nenhum (bom para saber se uma queda é de um mod).",
                [("", "Carregar (padrão)"), ("off", "Não carregar")]),
            new("LP_METRICS", "Gravar tempos de quadro e memória", "Grava um arquivo metrics-<hora>.csv na pasta logs do Clancy, para investigar engasgos.", OffDefault),

            new("LP_HEAP", "Shader heap do driver", "Só nas placas NVIDIA: o ajuste do driver (o perfil \"Clancy (shader heap)\") que evita o travamento 0x887A0005 (device lost). Ao clicar em JOGAR, o Windows pede permissão de administrador uma vez para o Clancy gravar. No automático: 2048 MB, como o Clancy recomenda.",
                [("", "Automático (2048 MB)"), ("1024", "1024 MB"), ("off", "Não mexer no driver")], Section: "DRIVER"),
        ];
    }

    /// <summary>As opções de qualidade do jogo que têm o nível ultra (a lista do launcher do Clancy, play.rs ULTRA_KEYS).</summary>
    public static readonly string[] ClancyUltraKeys =
    [
        "directional_shadow_quality", "global_illumination_quality", "lighting_quality", "local_shadow_quality", "mirror_quality", "particle_quality",
        "reflection_quality", "subsurface_scatter_quality", "tessellation", "volumetrics_quality", "water_quality", "alpha_transmission", "bvh_quality",
        "decal_quality", "deepsurface_quality", "fur_display_quality", "hair_gpu_memory_budget", "hair_simulation_quality", "texture_streaming_quality",
        "people_texture_limit", "people_props_texture_limit", "pom_quality", "rt_directional_shadows", "rt_local_shadows", "shadow_alpha_shadow_quality",
        "shadow_grass_shadows", "shadow_soft_shadows", "tree_quality", "imposter_quality", "vehicle_texture_limit", "volumetrics_lighting_quality",
        "water_lighting_quality", "water_simulation_quality", "water_surface_wave_sim_quality", "water_tessellation_quality", "weapon_texture_limit",
        "timecycle_quality",
    ];

    /// <summary>
    /// O que os larp leem ao abrir (as mesmas variáveis LARP_* dos scripts e dos launchers deles, conferidas no código de
    /// cada um): vazio = nada passado, e vale o que está no F10. Cada port leva só as que o programa dele lê.
    /// </summary>
    private static VictoryOption[] OpenPool(bool dlss)
    {
        static string ModeName(string m) => m switch
        {
            "native" => "nativo", "ultra quality" => "ultra qualidade", "quality" => "qualidade", "balanced" => "equilibrado",
            "performance" => "desempenho", _ => "ultra desempenho",
        };
        var c = ClancyOptions.ToDictionary(o => o.Var);
        return
        [
            c["LP_RES"] with { Values = [("", "A do jogo (padrão)"), ("3840x2160", "3840 × 2160 (4K)"), ("2560x1440", "2560 × 1440"), ("1920x1080", "1920 × 1080"), ("1664x936", "1664 × 936"), ("1280x720", "1280 × 720"), ("3440x1440", "3440 × 1440 (21:9)"), ("5120x1440", "5120 × 1440 (32:9)")] },
            c["LP_WINDOW"], c["LP_MONITOR"], c["LP_EXPOSURE"], c["LP_SHARP"], c["LP_FSRVER"], c["LP_TEXDETAIL"], c["LP_PACING"],
            c["LP_INPUT"], c["LP_SENS"], c["LP_INVERTY"], c["LP_PROMPTS"], c["LP_FP"], c["LP_OVERLAY"], c["LP_WEATHER"],
            new("LP_TEAR", "Imagem rasgando", "Se aparece uma faixa rasgada na tela cheia sem borda, tire o tearing. Com G-SYNC ou FreeSync, deixe no padrão.",
                [("", "Padrão"), ("1", "Tirar o tearing")]),
            new("LP_UPSCALER", "Antialiasing e upscaling", dlss
                    ? "DLSS (placas NVIDIA RTX) ou FSR (qualquer placa) desenham o jogo menor e aumentam: quanto mais para o lado do desempenho, mais fps e menos nitidez. Nativo é o mais nítido e o mais pesado."
                    : "O FSR desenha o jogo menor e aumenta: quanto mais para o lado do desempenho, mais fps e menos nitidez. Nativo é o mais nítido e o mais pesado.",
                [("", "Como está no jogo (F10)"), .. dlss ? ClancyModes.Select(m => ("dlss " + m, "DLSS " + ModeName(m))) : [], .. ClancyModes.Select(m => ("fsr " + m, "FSR " + ModeName(m))), ("game taa", "O do próprio jogo (TAA)")]),
            new("LP_FRAMEGEN", "Geração de quadros", dlss
                    ? "Mais fluido, com um pouco mais de atraso. Precisa do DLSS ou do FSR ligado. MVFG: o do próprio larp, em qualquer placa. DLSS: RTX 40 e 50 (3x e 4x só nas RTX 50). Ocupa 1,5 a 2 GB da placa."
                    : "Mais fluido, com um pouco mais de atraso. Precisa do FSR ligado. MVFG: o do próprio larp, em qualquer placa. Ocupa 1,5 a 2 GB da placa.",
                [("", "Como está no jogo (F10)"), ("off", "Desligada"), ("fsr 2x", "FSR 2×"), ("mvfg 2x", "MVFG 2×"), ("mvfg 3x", "MVFG 3×"), ("mvfg 4x", "MVFG 4×"),
                 .. dlss ? new (string, string)[] { ("dlss 2x", "DLSS 2×"), ("dlss 3x", "DLSS 3×"), ("dlss 4x", "DLSS 4×") } : []]),
            new("LP_FGBACKEND", "Geração de quadros DLSS por", "O caminho do próprio larp ou o NVIDIA Streamline (se os arquivos dele estiverem no pacote), que acerta o ritmo dos quadros do DLSS.",
                [("", "O do larp (padrão)"), ("streamline", "NVIDIA Streamline")]),
            new("LP_REFLEX", "NVIDIA Reflex", "Diminui o atraso entre o controle e a tela. Com reforço, a placa também fica no clock mais alto. Só nas placas NVIDIA.",
                [("", "Como está no jogo (F10)"), ("off", "Desligado"), ("on", "Ligado"), ("boost", "Ligado com reforço")]),
            new("LP_MOUSE", "Câmera no mouse", "Direta: a câmera segue o mouse 1:1, sem a zona morta e a suavização do analógico. Como analógico: o mouse faz o papel do analógico direito, como era antes.",
                [("", "Direta 1:1 (padrão)"), ("stick", "Como analógico")]),
            new("LP_AUTOCENTER", "Câmera do carro", "Se a câmera volta sozinha para trás do carro enquanto você dirige.",
                [("", "A do jogo (padrão)"), ("auto", "Voltar depois de 1,5 s com o mouse parado"), ("off", "Nunca voltar sozinha")]),
            new("LP_DSTRIG", "Gatilhos adaptáveis do DualSense", "Os gatilhos, a luz e a vibração do PS5. Feche o Steam e o DS4Windows para eles não pegarem o controle.",
                [("", "Ligados (padrão)"), ("0", "Desligados")]),
            new("LP_LANG", "Idioma dos menus do larp", "O idioma do menu F10 e dos avisos do larp. No padrão, é o do Windows.", c["LP_LANG"].Values),
            new("LP_VIGNETTE", "Vinheta", "O escurecimento das bordas da tela que o jogo traz.", [("", "Como no jogo (padrão)"), ("off", "Tirar")]),
            new("LP_FLARE", "Reflexos de lente", "Os halos e as estrelas das luzes fortes.", [("", "Como no jogo (padrão)"), ("off", "Tirar")]),
            new("LP_DOF", "Profundidade de campo", "O desfoque do que está mais perto ou mais longe do foco. Sem ela, tudo fica em foco.", [("", "Como no jogo (padrão)"), ("off", "Tirar")]),
            new("LP_ULTRAWIDE", "Ultrawide", "O jogo na resolução do seu monitor (21:9, 32:9 ou outra), com os menus e o HUD no lugar certo.", OffDefault),
            DlssPresetOption,
            .. NeuralRenderingOptions,
        ];
    }

    /// <summary>
    /// O modelo do DLSS (LARP_DLSS_PRESET, nos ports NVIDIA da família larp). O DLSS 4.5 é o modelo, não o arquivo: o
    /// nvngx_dlss.dll 310.9.16 (que o VODKA já traz) tem o K (DLSS 4) e o M e o L (DLSS 4.5), e o port escolhe qual pede.
    /// O Kovak e o Whiskey pedem sempre o K; o larp, o Clancy e o DILIH, o M nas RTX 40 e 50; o VODKA, desde a v0.9.0,
    /// escolhe pelo modo nas RTX 40 e 50 (M no desempenho, L no ultra desempenho) e fica no K no resto.
    /// </summary>
    public static VictoryOption DlssPresetOption => new("LP_DLSSPRESET", "Modelo do DLSS",
        "Qual modelo da NVIDIA o DLSS usa. M e L são os do DLSS 4.5: o M é mais nítido e foi feito para o modo desempenho; o L, para o ultra desempenho. São mais pesados nas RTX 20 e 30. O K é o do DLSS 4. No padrão, o port escolhe (no Kovak e no Whiskey é o K; no VODKA v0.9.0, nas RTX 40 e 50, o M no desempenho e o L no ultra desempenho). Só vale com o DLSS ligado. Imagem estranha? Volte ao padrão.",
        [("", "O do port (padrão)"), ("M", "M · DLSS 4.5 (mais nítido)"), ("L", "L · DLSS 4.5 (ultra desempenho)"), ("K", "K · DLSS 4")]);

    /// <summary>O DLSS 5 do VODKA (DlssNr): no settings.ini do jogo, como o F10 grava; o modelo o launcher baixa no JOGAR.</summary>
    public static VictoryOption[] NeuralRenderingOptions =>
    [
        new("LP_NR", "DLSS 5 (Neural Rendering)",
            "Em teste, do próprio VODKA: a IA da NVIDIA refaz a luz e os detalhes da imagem pronta. Só nas NVIDIA RTX 20 a 50, no Windows, com o DLSS ou o FSR ligado. Pesa bastante: menos fps e mais memória da placa. Na primeira vez, o JOGAR baixa o modelo (uns 745 MB, uma vez). Nas RTX 20, 30 e 40 precisa do driver da NVIDIA 610.88 ou mais novo. Também liga e desliga no F10 > Imagem.",
            [("", "Como está no jogo (F10)"), ("on", "Ligado"), ("off", "Desligado")]),
        new("LP_NRSCALE", "Resolução do DLSS 5", "Em que tamanho a IA trabalha. Menor = mais fps e menos detalhe fino; a resolução da tela continua a mesma.",
            [("", "Como está no jogo (F10)"), ("100%", "100%"), ("75%", "75%"), ("50%", "50%"), ("25%", "25%")]),
        new("LP_NRSTYLE", "Estilo do DLSS 5", "Natural mantém a luz e as cores do jogo. Padrão e cinematográfico aumentam o contraste e escurecem as sombras. Precisa do VODKA v0.9.0.",
            [("", "Como está no jogo (F10)"), ("natural", "Natural"), ("standard", "Padrão da NVIDIA"), ("cinematic", "Cinematográfico")]),
        new("LP_NRSTRENGTH", "Força do DLSS 5", "Quanto da imagem da IA entra na do jogo. Menor = mais perto da imagem original. Precisa do VODKA v0.9.0.",
            [("", "Como está no jogo (F10)"), ("100%", "100%"), ("80%", "80%"), ("60%", "60%"), ("40%", "40%"), ("20%", "20%")]),
        new("LP_NRPASSES", "Passadas do DLSS 5", "Mais passadas = efeito mais forte, bem mais pesado e com mais memória da placa. Placas de 8 GB ficam em 1x. Precisa do VODKA v0.9.0.",
            [("", "Como está no jogo (F10)"), ("1x", "1x"), ("2x", "2x"), ("3x", "3x")]),
    ];

    /// <summary>
    /// As linhas do F10 do VODKA que ganharam variável entre a v0.7.7 e a v0.9.2 (settings.rs dele). Numa versão mais velha
    /// a variável não é lida e nada muda.
    /// </summary>
    private static VictoryOption[] VodkaNewOptions =>
    [
        new("LP_SMOOTH", "Ritmo dos quadros", "O VODKA v0.9.0 espaça os quadros por igual quando o fps fica abaixo do limite: menos engasgo, com um pouco mais de atraso no controle. Desligue se sentir o controle pesado.",
            [("", "Suave (padrão)"), ("0", "Sem suavizar (menos atraso)")]),
        new("LP_TEXSHARP", "Nitidez das texturas", "Suave tira o brilho que treme em grades e tecidos com o DLSS ou o FSR ligado. Desligada fica borrada.",
            [("", "Nítida (padrão)"), ("soft", "Suave"), ("off", "Desligada")]),
        new("LP_ANISO", "Filtro anisotrópico 16x", "Deixa ruas, pisos e paredes nítidos vistos de lado. O do jogo é mais baixo e pesa um pouco menos. Trocar monta alguns shaders de novo. Precisa do VODKA v0.9.0.",
            [("", "16x (padrão)"), ("0", "O do jogo")]),
        new("LP_FULLREFL", "Reflexos com todo o detalhe", "Os reflexos do ray tracing no detalhe do Ultra em qualquer qualidade. Custa fps. Precisa do VODKA v0.9.0.", OffDefault),
        new("LP_YELLOW", "Tirar o tom amarelado", "Diminui o amarelo da imagem do jogo. 100% é a correção mais forte. Precisa do VODKA v0.9.0.",
            [("", "Como no jogo (padrão)"), ("25", "25%"), ("50", "50%"), ("75", "75%"), ("100", "100%")]),
        new("LP_BARS", "Faixas pretas das cenas", "Tira as faixas pretas de cima e de baixo nas cenas de história e na câmera parada. Precisa do VODKA v0.9.0.",
            [("", "Como no jogo (padrão)"), ("1", "Tirar")]),
        new("LP_RAWREFL", "Reflexos mais nítidos (Ray Reconstruction)", "O DLSS recebe os reflexos sem filtro e limpa a imagem ele mesmo: mais detalhe no chão molhado e nos vidros. Só em placas RTX com o DLSS ligado; custa alguns fps e memória da placa. Precisa do VODKA v0.9.1.", OffDefault),
        new("LP_STREAMSPEED", "Texturas ao dirigir rápido", "Em alta velocidade o jogo carrega as texturas com menos detalhe. Suave diminui esse corte, e Sem corte pede sempre o detalhe inteiro: pode engasgar em placa com pouca memória ou disco lento. Experimental. Precisa do VODKA v0.9.1.",
            [("", "Como no jogo (padrão)"), ("soft", "Corte suave"), ("off", "Sem corte")]),
        new("LP_DSSPEAKER", "Alto-falante do DualSense", "Os sons que o jogo manda para o controle de PS5 (celular, rádio da polícia). Precisa do VODKA v0.9.2.",
            [("", "Só no controle (padrão)"), ("both", "No controle e na TV ou no fone"), ("0", "Só na TV ou no fone")]),
    ];

    /// <summary>As opções que só o VODKA tem na família dele (o Whiskey parou na v0.7.0 e o Kovak tem lista própria).</summary>
    public static readonly string[] VodkaOnlyVars =
        ["LP_NR", "LP_NRSCALE", "LP_NRSTYLE", "LP_NRSTRENGTH", "LP_NRPASSES", "LP_SMOOTH", "LP_TEXSHARP", "LP_ANISO", "LP_FULLREFL", "LP_YELLOW", "LP_BARS", "LP_VIGNETTE", "LP_DOF", "LP_RAWREFL", "LP_STREAMSPEED", "LP_DSSPEAKER"];

    /// <summary>
    /// A queda do tamanho de imagem (+0x2219650) com nada escolhido no launcher: quem manda é o que ficou salvo no F10 do
    /// jogo (o DLAA em 1080p no Series S), e voltar ao padrão não mudava nada: caía de novo, para sempre (report #281). Um
    /// upscaler em Qualidade e a tela em 1920x1080 fazem o jogo desenhar em 1280x720, que o Series S aguenta. false = o
    /// port não tem essas opções.
    /// </summary>
    public static bool ForceSafeImage(LarpPort port, Dictionary<string, string> store, string gpu)
    {
        bool Has(string k, string v) => port.Options.Any(o => o.Var == k && o.Values.Any(x => x.Value == v));
        var up = FrameGenCard.RtxSeries(gpu) > 0 && Has("LP_UPSCALER", "dlss quality") ? "dlss quality" : "fsr quality";
        if (!Has("LP_UPSCALER", up) || !Has("LP_RES", "1920x1080")) return false;
        store["LP_RES"] = "1920x1080";
        store["LP_UPSCALER"] = up;
        return true;
    }

    /// <summary>As opções na ordem das abas: a primeira de cada grupo abre a seção, as outras ficam nela (a última definição de uma opção vale).</summary>
    private static VictoryOption[] Assemble(IEnumerable<VictoryOption> pool, (string Section, string[] Vars)[] groups)
    {
        var by = pool.GroupBy(o => o.Var).ToDictionary(g => g.Key, g => g.Last());
        return [.. groups.SelectMany(g => g.Vars.Select((v, i) => by[v] with { Section = i == 0 ? g.Section : null }))];
    }

    private static readonly (string, string)[] MoreFps = [("", "60 (padrão)"), ("30", "30"), ("40", "40"), ("90", "90"), ("120", "120"), ("144", "144"), ("165", "165"), ("240", "240")];
    private const string FpsHelp = "Quantos quadros por segundo o jogo busca (o do próprio jogo é 30).";

    private static VictoryOption[] LarpOpen(VictoryOption[] basis, bool dlss) => Assemble(
        [.. basis, .. OpenPool(dlss), basis.First(o => o.Var == "LP_FPS") with { Help = FpsHelp, Values = MoreFps }],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_WINDOW", "LP_HDR", "LP_EXPOSURE", "LP_TEAR"]),
        ("QUALIDADE", ["LP_UPSCALER", .. dlss ? new[] { "LP_DLSSPRESET" } : [], "LP_SHARP", "LP_FRAMEGEN", .. dlss ? new[] { "LP_FGBACKEND", "LP_REFLEX" } : [], "LP_FG_MODS", "LP_TEXDETAIL"]),
        ("DESEMPENHO", ["LP_FPS", "LP_BUDGET"]),
        ("CONTROLES", ["LP_INPUT", "LP_MOUSE", "LP_SENS", "LP_INVERTY", "LP_AUTOCENTER", "LP_PROMPTS", "LP_DSTRIG", "LP_FP"]),
        ("JOGO", ["LP_LANG", "LP_INTRO", "LP_OVERLAY", "LP_WEATHER"]),
        .. dlss ? new (string, string[])[] { ("DRIVER", ["LP_HEAP", "LP_SOMBRA"]) } : []]);

    /// <summary>As do larp (v1.3.1): as de abertura de sempre e as variáveis que os scripts e os atalhos deles usam.</summary>
    public static readonly VictoryOption[] NvidiaOptions = LarpOpen(NvidiaBaseOptions, dlss: true);
    public static readonly VictoryOption[] AmdOptions = LarpOpen(AmdBaseOptions, dlss: false);

    /// <summary>
    /// As do Palmline: as do larp NVIDIA (ele lê as mesmas variáveis, com PALMLINE_ no nome), sem o shader de sombra do
    /// larp (o pacote dele tem a shader-replace própria) e sem a da geração de quadros com o mod menu (o mod menu do
    /// launcher não entra nele: o Palmline tem o dele no F2). O menu dele é o F1 (o F10 abre as conquistas), e o shader heap
    /// é o perfil "Palmline (shader heap)" do "palmline.exe nv-profile".
    /// </summary>
    public static readonly VictoryOption[] PalmlineOptions = [.. NvidiaOptions.Where(o => o.Var is not ("LP_SOMBRA" or "LP_FG_MODS")).Select(o => o with
    {
        Label = o.Label.Replace("do larp", "do Palmline"),
        Help = o.Help.Replace("(F10)", "(F1)").Replace("no F10 durante o jogo", "no F1 durante o jogo").Replace("menu F10", "menu F1").Replace("próprio larp", "próprio Palmline").Replace("\"Larp (shader heap)\"", "\"Palmline (shader heap)\"")
            .Replace("para o larp gravar", "para o Palmline gravar").Replace("avisos do larp", "avisos do Palmline"),
        Values = [.. o.Values.Select(v => (v.Value, v.Label.Replace("(F10)", "(F1)").Replace("O do larp", "O do Palmline")))],
    })];

    /// <summary>
    /// As do Larp More Better: as do larp NVIDIA (o mesmo larp.exe e as mesmas variáveis), sem o shader de sombra do larp
    /// (o pacote deles traz os shaders deles).
    /// </summary>
    public static readonly VictoryOption[] MoreBetterOptions = [.. NvidiaOptions.Where(o => o.Var != "LP_SOMBRA")];

    /// <summary>Os padrões fixos do bin\launch.ps1 do Larp More Better v0.6.3 (ver LarpPort.MoreBetterEnvironment).</summary>
    public static readonly (string Name, string Value)[] MoreBetterDefaults =
    [
        ("LARP_DXCACHE_WS_TRIM", "once"), ("LARP_DXCACHE_MAX_AGE_S", "95"), ("LARP_REPLACE_SIG_GUARD", "1"), ("LARP_CS_S23_SINGLE_BANK", "1"),
        ("LARP_CS_SINGLE_ROOT", "1"), ("LARP_PROMO_FAST_USE_AT", "1"), ("LARP_DESC_READ_YIELD", "1"), ("LARP_TTAS_SPIN_CAP", "1024"),
        ("LARP_FLM3", "1"), ("LARP_SHADER_D2", "1"), ("LARP_W32_PRESSURE_HOIST", "1"), ("LARP_SWAPCHAIN_BUFFERS", "3"),
        ("LARP_HELD_LATELY_64", "1"), ("LARP_SINGLE_READ_STAND", "1"), ("LARP_XMA_SIMD", "1"), ("LARP_INPLACE", "0"), ("LARP_HEAP_AHEAD", "0"),
        ("LARP_RECOMP", "0"), ("LARP_DLSS_REACTIVE", "0"), ("LARP_ANISO_16", "1"), ("LARP_WEATHER_FIX", "1"), ("LARP_HAIR_TILE_SHADOWS", "1"),
        ("LARP_TEXTURE_BIAS", "auto"),
    ];

    /// <summary>
    /// As do Kelvaroq: o que o launcher deles passa na abertura (o console, a memória para texturas) e o que o autor deixa
    /// ligar por variável. O resto (DLSS, FSR, XeSS, geração de quadros, imagem, controles) fica no F10 do jogo, como lá.
    /// </summary>
    public static readonly VictoryOption[] KelvaroqOptions =
    [
        new("LP_CONSOLE", "Console que o jogo vê", "O Series X é mais nítido e mais pesado; o Series S pede menos da placa (1080p, menos memória de vídeo). O Kelvaroq abre no Series X, como o launcher dele. Cada console guarda os shaders numa pasta própria.",
            [("", "Series X (padrão)"), ("s", "Series S")], Section: "IMAGEM"),
        new("LP_BUDGET", "Memória para texturas", "Quanto da memória da placa o jogo usa para texturas e geometria. Se a memória enche e o jogo trava, baixe: ele tira detalhe das texturas para caber.",
            [("", "A do jogo (padrão)"), ("3500", "3500 MB"), ("3000", "3000 MB"), ("2500", "2500 MB"), ("2000", "2000 MB"), ("1500", "1500 MB")], Section: "DESEMPENHO"),
        new("LP_GUARD", "Trava contra queda da placa", "A \"indirect guard\" do Kelvaroq: evita algumas quedas da placa de vídeo, mas custa muitos fps nas Radeon. O motor pronto da test.46 ainda liga nas Radeon; o launcher desliga, como o amd-fps-fix.bat deles e o código novo do autor. Ligue só se o jogo fechar com a placa caindo.",
            [("", "Desligada (padrão)"), ("1", "Ligada")]),
        new("LP_INTRO", "Vídeo de abertura", "Mostra o vídeo de abertura do jogo em vez de pular direto para o menu.",
            [("", "Pular (padrão)"), ("1", "Mostrar")], Section: "JOGO"),
    ];

    /// <summary>
    /// As do DILIH: as do larp sem as de DRIVER e sem o idioma (não tem a variável), com as linhas que o launcher dele
    /// passa por variável (monitor, versão do FSR, ritmo, vinheta, reflexos de lente, profundidade de campo).
    /// </summary>
    public static readonly VictoryOption[] DilihOptions = Assemble(
        [.. DilihBase, .. OpenPool(dlss: true), DilihBase.First(o => o.Var == "LP_FPS") with { Help = FpsHelp + " Um limite escolhido no F10 ou no launcher do DILIH ganha deste.", Values = MoreFps }],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_WINDOW", "LP_MONITOR", "LP_HDR", "LP_EXPOSURE", "LP_TEAR", "LP_VIGNETTE", "LP_FLARE", "LP_DOF"]),
        ("QUALIDADE", ["LP_UPSCALER", "LP_DLSSPRESET", "LP_FSRVER", "LP_SHARP", "LP_FRAMEGEN", "LP_FGBACKEND", "LP_REFLEX", "LP_FG_MODS", "LP_TEXDETAIL"]),
        ("DESEMPENHO", ["LP_FPS", "LP_PACING", "LP_BUDGET"]),
        ("CONTROLES", ["LP_INPUT", "LP_MOUSE", "LP_SENS", "LP_INVERTY", "LP_AUTOCENTER", "LP_PROMPTS", "LP_DSTRIG", "LP_FP"]),
        ("JOGO", ["LP_INTRO", "LP_OVERLAY", "LP_WEATHER"])]);

    /// <summary>
    /// Teclado e mouse no motor do VODKA (VODKA e Sherex AMD): pelo truekeys (padrão, as teclas da tela TECLAS) ou pelo modo
    /// do próprio motor (LARP_MNK=1, as teclas no F10 > Controles, como a opção "teclado e mouse" do launcher do Sherex).
    /// Discord, 13/12: no Sherex com o truekeys o mouse não virava a câmera, e no launcher do Sherex (o modo próprio)
    /// funcionava. Com o modo próprio o truekeys fica de fora da partida; o truekeys.ini (as teclas trocadas) fica guardado.
    /// </summary>
    public static readonly VictoryOption KeyboardMouseOption =
        new("LP_KBM", "Teclado e mouse", "Quem cuida do teclado e do mouse no jogo. truekeys: as teclas da tela TECLAS. Do próprio jogo: o modo de teclado e mouse do motor do VODKA, com as teclas no F10 > Controles (o mesmo do launcher do Sherex). Se o mouse não virar a câmera ou o clique não atirar com o truekeys, use o do próprio jogo. Com um controle conectado, o controle vale nos dois.",
            [("", "truekeys (padrão)"), ("own", "Do próprio jogo (F10 > Controles)")]);

    /// <summary>
    /// Os conteúdos que a pessoa comprou no console (LARP_OWNED, os ids da loja separados por vírgula): o motor do VODKA
    /// só dá a licença do que estiver ali (xstore.rs do larp). Discord, 18/12: com LARP_OWNED nas variáveis extras, os itens
    /// da Ultimate Edition e do Vice City Pack apareceram no jogo; a opção poupa o tutorial.
    /// </summary>
    public static readonly VictoryOption OwnedContentOption =
        new("LP_OWNED", "Conteúdos que você comprou", "Para quem tem a Ultimate Edition ou o Vice City Pack na conta do console e não vê os itens no jogo. Escolha o que você tem; os itens aparecem ao carregar o save. Feche o jogo antes de trocar.",
            [("", "Nenhum (padrão)"), ("all", "Ultimate Edition e Vice City Pack"), ("ultimate", "Só a Ultimate Edition"), ("vicecity", "Só o Vice City Pack")]);

    /// <summary>Os ids da loja de cada escolha do <see cref="OwnedContentOption"/> (vazio = nenhum).</summary>
    public static string OwnedIds(string choice) => choice switch
    {
        "all" => "9PN4LLBR8RCH,9PLVSSH8849X",
        "ultimate" => "9PN4LLBR8RCH",
        "vicecity" => "9PLVSSH8849X",
        _ => "",
    };

    /// <summary>
    /// Report #171: com o controle de PlayStation que o VODKA não reconhece (ele fica só com o leitor próprio dele, e esse
    /// leitor não abre o controle), o SDL lê o controle. Os gatilhos adaptáveis e a luz podem não funcionar assim.
    /// </summary>
    public static readonly VictoryOption PlayStationSdlOption =
        new("LP_DSSDL", "Controle de PlayStation pelo SDL", "Se o controle de PS4 ou PS5 não funciona no jogo (e em outro port funcionava), ligue: o jogo lê o controle pelo SDL, como faz com os outros. Os gatilhos adaptáveis e a luz podem parar de funcionar com ele.", OffDefault);

    /// <summary>
    /// As do VODKA: as que o launcher dele passa só na abertura (resolução, V-Sync, idioma do jogo, faixa dos pipelines,
    /// painel; report 104) e as linhas do F10 que também têm variável (janela, upscaling, geração de quadros, Reflex...).
    /// O shader heap do VODKA é gravado sozinho no JOGAR, pelo vodka.exe nvprofile.
    /// </summary>
    public static readonly VictoryOption[] VodkaOptions = Assemble(
        [.. OpenPool(dlss: true), .. VodkaBase, .. VodkaNewOptions,
         new("LP_DSTRIG", "Gatilhos adaptáveis do DualSense", "Os gatilhos, a luz e a vibração do PS5. No automático, ligam sozinhos quando um controle de PlayStation está conectado. Feche o Steam e o DS4Windows para eles não pegarem o controle.",
             [("", "Automático (padrão)"), ("1", "Sempre ligados"), ("0", "Desligados")]),
         PlayStationSdlOption,
         new("LP_FRAMEGEN", "Geração de quadros", "Mais fluido, com um pouco mais de atraso. Precisa do DLSS ou do FSR ligado. DLSS: RTX 40 e 50 (3x e 4x só nas RTX 50). Ocupa 1,5 a 2 GB da placa.",
             [("", "Como está no jogo (F10)"), ("off", "Desligada"), ("fsr 2x", "FSR 2×"), ("dlss 2x", "DLSS 2×"), ("dlss 3x", "DLSS 3×"), ("dlss 4x", "DLSS 4×")]), KeyboardMouseOption, OwnedContentOption],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_ULTRAWIDE", "LP_WINDOW", "LP_VSYNC", "LP_TEAR", "LP_HDR", "LP_YELLOW", "LP_BARS", "LP_VIGNETTE", "LP_DOF"]),
        ("QUALIDADE", ["LP_UPSCALER", "LP_DLSSPRESET", "LP_NR", "LP_NRSCALE", "LP_NRSTYLE", "LP_NRSTRENGTH", "LP_NRPASSES", "LP_SHARP", "LP_FRAMEGEN", "LP_REFLEX", "LP_FG_MODS", "LP_TEXDETAIL",
            "LP_TEXSHARP", "LP_ANISO", "LP_FULLREFL", "LP_RAWREFL"]),
        ("DESEMPENHO", ["LP_FPS", "LP_SMOOTH", "LP_BUDGET", "LP_STREAMSPEED"]),
        ("CONTROLES", ["LP_KBM", "LP_PROMPTS", "LP_DSTRIG", "LP_DSSPEAKER", "LP_DSSDL", "LP_FP"]),
        ("JOGO", ["LP_LANG", "LP_INTRO", "LP_OVERLAY", "LP_BANNER", "LP_WEATHER", "LP_OWNED"])]);

    /// <summary>
    /// As LARP_* fixas do JOGAR-sem-launcher.cmd do Sherex AMD (1.15.28), na ordem dele: o FSR 4, o ray tracing em
    /// hardware (sem ele a Radeon parava com 0x887A0006 uns 10 s depois de entrar no mundo), a fila de cópias e as
    /// esperas que ele acertou para AMD, e o jogo sem mods. As pastas (shaders, FSR, XeSS, DLSS, dados) o launcher põe à
    /// parte. O LARP_MNK=0 do .cmd (feito para controle) ficou de fora: forçado sempre, o Sherex ficava sem teclado e
    /// mouse nenhum quando o truekeys não entrava ou era antigo (Discord, 13/12). Ele vem do truekeys (TrueKeys.VodkaEnv),
    /// só com um truekeys novo na partida, como no VODKA; sem ele, vale o bindings.ini do Sherex.
    /// </summary>
    public static readonly (string Name, string Value)[] SherexDefaults =
    [
        ("LARP_FSR_VERSION", "4"), ("LARP_NO_MODS", "1"), ("LARP_LOG", "info"), ("LARP_BORDERLESS_STRETCH", "1"),
        ("LARP_KEPT_MIPS_MB", "256"), ("LARP_MEM_LOG", "1"), ("LARP_RT", "hardware"), ("LARP_LAZY_PIPELINES", "0"),
        ("LARP_ULTRAWIDE", "0"), ("LARP_SUBRENDER_WORKERS", "8"), ("LARP_SEND_AS_PREPARED", "1"), ("LARP_SEND_AS_PREPARED_MIN_WEIGHT", "256"),
        ("LARP_RT_FAST_TRACE", "0"), ("LARP_ALIAS_DIRECT", "0"), ("LARP_PLACE_MOVE", "0"), ("LARP_ASYNC_COMPUTE", "0"),
        ("LARP_DEFER_LISTS", "1"), ("LARP_RT_HOLD_FRAMES", "300"), ("LARP_RESIDENCY_ALIAS_POOL", "0"), ("LARP_ANTILAG", "1"),
    ];

    /// <summary>
    /// As do Sherex AMD: as de abertura do VODKA (o motor é o mesmo, base 0.5.5: resolução, V-Sync, idioma do jogo, faixa
    /// dos pipelines, painel) e as linhas do F10 com variável, só com FSR (sem DLSS nem Reflex, que são da NVIDIA). O
    /// console e a memória para texturas começam como o .cmd deles: Series S e 2500 MB. Sem a da geração de quadros com
    /// o mod menu: o Sherex abre sem mods.
    /// </summary>
    public static readonly VictoryOption[] SherexOptions = Assemble(
        [.. OpenPool(dlss: false), .. VodkaBase, OwnedContentOption,
         VodkaBase.First(o => o.Var == "LP_CONSOLE") with { Values = [("", "Series S (padrão do Sherex)"), ("x", "Series X")] },
         VodkaBase.First(o => o.Var == "LP_BUDGET") with
         {
             Help = "Quanto da memória da placa o jogo usa para texturas e geometria. O Sherex abre com 2500 MB, o conselho do larp para placas de 8 GB. Se a linha VRAM do painel (F9) enche e o jogo trava, baixe; numa placa de 12 GB ou mais, dá para subir.",
             Values = [("", "2500 MB (padrão do Sherex)"), ("4000", "4000 MB"), ("3000", "3000 MB"), ("2000", "2000 MB"), ("1500", "1500 MB")],
         },
         new("LP_FSRVER", "Versão do FSR", "O Sherex usa o FSR 4. O FSR 3.1 é para quando o 4 dá problema (ou numa placa sem ele, como as RX 6000 e mais antigas).", [("", "FSR 4 (padrão do Sherex)"), ("3.1", "FSR 3.1")]),
         new("LP_FRAMEGEN", "Geração de quadros", "Mais fluido, com um pouco mais de atraso. Precisa do FSR ligado. Ocupa 1,5 a 2 GB da placa.",
             [("", "Como está no jogo (F10)"), ("off", "Desligada"), ("fsr 2x", "FSR 2×")]), KeyboardMouseOption],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_WINDOW", "LP_VSYNC", "LP_TEAR", "LP_HDR"]),
        ("QUALIDADE", ["LP_UPSCALER", "LP_FSRVER", "LP_SHARP", "LP_FRAMEGEN", "LP_TEXDETAIL"]),
        ("DESEMPENHO", ["LP_FPS", "LP_BUDGET"]),
        ("CONTROLES", ["LP_KBM", "LP_PROMPTS", "LP_FP"]),
        ("JOGO", ["LP_LANG", "LP_INTRO", "LP_OVERLAY", "LP_BANNER", "LP_OWNED"])]);

    /// <summary>
    /// As do Radeon City: as do Sherex (o mesmo motor de base e o mesmo F10), com o perfil dele, o limite de 30 fps e a
    /// memória para texturas pela placa, como o launcher deles. A versão do FSR começa na do perfil.
    /// </summary>
    public static readonly VictoryOption[] RadeonCityOptions = Assemble(
        [.. SherexOptions,
         new("LP_RCPROFILE", "Perfil do Radeon City", "Os perfis que o autor mediu numa RX 7600 de 8 GB, os dois com a cidade a 75% (detalhe, pedestres e tráfego), texturas um nível abaixo, sem geração de quadros e com a prioridade às texturas perto da câmera quando sobra memória de vídeo. Meta de 30 FPS: FSR 3 a 58%. Texturas próximas: FSR 4 a 67%, mais nítido e mais pesado. Sem perfil: só o motor dele, com o que estiver no F10. O que você escolher aqui em CONFIGURAR (upscaling, texturas, FSR) ganha do perfil.",
             [("", "Cidade · Meta de 30 FPS (padrão)"), ("near", "Cidade · Texturas próximas"), ("off", "Sem perfil (o do F10)")]),
         SherexOptions.First(o => o.Var == "LP_FSRVER") with
         {
             Help = "O perfil escolhe: FSR 3 na Meta de 30 FPS e FSR 4 nas Texturas próximas. O FSR 4 é das Radeon RX 7000 e 9000; numa RX 6000 ou mais antiga, use o 3.1.",
             Values = [("", "A do perfil (padrão)"), ("4", "FSR 4"), ("3.1", "FSR 3.1")],
         },
         SherexOptions.First(o => o.Var == "LP_FPS") with
         {
             Help = "Quantos quadros por segundo o jogo busca. O Radeon City busca 30, a meta dos perfis dele; com 60 a placa trabalha mais e o fps varia mais.",
             Values = [("", "30 (padrão do Radeon City)"), ("40", "40"), ("60", "60")],
         },
         SherexOptions.First(o => o.Var == "LP_BUDGET") with
         {
             Help = "Quanto da memória da placa o jogo usa para texturas e geometria. O Radeon City escolhe pela placa: 2000 MB abaixo de 7 GB, 2800 MB abaixo de 10 GB e a do próprio jogo acima disso. Se a linha VRAM do painel (F9) enche e o jogo trava, baixe.",
             Values = [("", "Pela placa (padrão do Radeon City)"), ("4000", "4000 MB"), ("3000", "3000 MB"), ("2800", "2800 MB"), ("2500", "2500 MB"), ("2000", "2000 MB"), ("1500", "1500 MB")],
         }],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_WINDOW", "LP_VSYNC", "LP_TEAR", "LP_HDR"]),
        ("QUALIDADE", ["LP_RCPROFILE", "LP_UPSCALER", "LP_FSRVER", "LP_SHARP", "LP_FRAMEGEN", "LP_TEXDETAIL"]),
        ("DESEMPENHO", ["LP_FPS", "LP_BUDGET"]),
        ("CONTROLES", ["LP_KBM", "LP_PROMPTS", "LP_FP"]),
        ("JOGO", ["LP_LANG", "LP_INTRO", "LP_OVERLAY", "LP_BANNER", "LP_OWNED"])]);

    private const ulong GiB = 1UL << 30;

    /// <summary>A placa de 8 GB (de 7 a 9 GB, como o RadeonHardware.EightGiBClass deles).</summary>
    public static bool EightGiBClass(ulong vram) => vram >= 7 * GiB && vram < 9 * GiB;

    /// <summary>O "--stream-budget" do launcher do Radeon City: 2000 MB abaixo de 7 GB, 2800 abaixo de 10 GB; acima, o do jogo.</summary>
    public static string RadeonCityBudget(ulong vram) =>
        vram == 0 ? "2800" : vram < 7 * GiB ? "2000" : vram < 10 * GiB ? "2800" : "";

    /// <summary>
    /// As LARP_* que o launcher do Radeon City 0.6.0 põe além das do Sherex (Runtime.cs: Create e ApplySherexOptions),
    /// para o perfil escolhido ("" = Cidade · Meta de 30 FPS, "near" = Cidade · Texturas próximas, "off" = sem perfil) e
    /// esta placa: a proteção da memória de vídeo, o detalhe que se ajusta abaixo de 9 GB, as filas do DirectStorage e,
    /// nos perfis (a cidade a 75% com o FSR, a "cidade densa" deles), o streaming da cidade e as LARP_RC_* do motor. O
    /// CONFIGURAR vem depois (OpenEnvironment) e ganha destas.
    /// </summary>
    public static List<(string Name, string Value)> RadeonCityEnv(string profile, ulong vram, int cores, bool rx7600)
    {
        bool small = vram == 0 || vram < 10 * GiB, tiny = vram > 0 && vram < 6 * GiB, low = vram > 0 && vram < 7 * GiB;
        bool autoProtect = vram < 9 * GiB, dense = profile != "off";
        var e = new List<(string, string)>();
        if (dense)
        {
            bool near = profile == "near";
            e.AddRange([("LARP_UPSCALER", "fsr"), ("LARP_UPSCALER_SCALE", near ? "0.6666667" : "0.58"), ("LARP_FSR_VERSION", near ? "4" : "3"),
                ("LARP_TEXTURE_DETAIL", "1"), ("LARP_DRAW_SCALE", "0.75"), ("LARP_CROWD_DENSITY", "0.75"), ("LARP_TRAFFIC_DENSITY", "0.75"),
                ("LARP_FRAME_GENERATION", "0"), ("LARP_POOL_LIMIT", "1")]);
        }
        else
        {
            e.Add(("LARP_FSR_VERSION", tiny ? "3" : "4"));
            if (autoProtect) e.Add(("LARP_POOL_LIMIT", "1"));
        }
        if (autoProtect) e.Add(("LARP_DETAIL_GOVERNOR", "1"));
        e.Add(("LARP_ALIAS_OVERLAP_LIMIT", small ? "0" : "1"));
        if (small)
        {
            e.Add(("LARP_VRAM_RESERVE_PCT", "85"));
            e.Add(("LARP_RESIDENCY_ALIAS_POOL", "0"));
            if (!tiny) e.Add(("LARP_AUTO_TEXTURES", "0"));
        }
        e.Add(("LARP_KEPT_MIPS_MB", low ? "128" : "256"));
        e.Add(("LARP_DSTORAGE_WORKERS", Math.Max(2, Math.Min(8, cores / 2)).ToString(CultureInfo.InvariantCulture)));
        e.Add(("LARP_DSTORAGE_RAM_MB", "0"));
        e.Add(("LARP_SUBRENDER_WORKERS", dense && EightGiBClass(vram) && cores <= 12 ? "6" : "8"));
        e.Add(("LARP_RC_SESSION_METRICS", "1"));
        e.Add(("LARP_RC_FAST_START", "1"));
        if (dense)
        {
            e.Add(("LARP_RC_NEAR_TEXTURES", "1"));
            e.Add(("LARP_RC_CITY_STREAMING", "1"));
            e.Add(("LARP_RC_DENSE_DETAIL", "1"));
            if (rx7600 && EightGiBClass(vram)) e.Add(("LARP_RC_RDNA3", "0")); // o "caminho AMD padrão" dos perfis, só na RX 7600
        }
        return e;
    }

    /// <summary>
    /// As do VODKA RDNA: as de abertura do VODKA e as linhas do F10 com variável, só com FSR (sem DLSS nem Reflex, que são
    /// da NVIDIA), e a versão do FSR (o ffx.rs deles lê a LARP_FSR_VERSION). O console começa no Series S, como no
    /// launcher deles (antes ia pela memória da placa, e uma de 16 GB abria no Series X).
    /// </summary>
    public static readonly VictoryOption[] VodkaRdnaOptions = Assemble(
        [.. OpenPool(dlss: false), .. VodkaBase, OwnedContentOption,
         VodkaBase.First(o => o.Var == "LP_CONSOLE") with { Values = [("", "Series S (padrão do VODKA RDNA)"), ("x", "Series X")] },
         new("LP_FSRVER", "Versão do FSR", "A mais nova usa o FSR 4 onde a placa tem (Radeon RX 9000). O FSR 3.1 é para quando o mais novo dá problema.", [("", "A mais nova (padrão)"), ("3.1", "FSR 3.1")]),
         new("LP_FRAMEGEN", "Geração de quadros", "Mais fluido, com um pouco mais de atraso. Precisa do FSR ligado. Ocupa 1,5 a 2 GB da placa. Se o driver reiniciar a placa (0x887A0006), deixe desligada.",
             [("", "Como está no jogo (F10)"), ("off", "Desligada"), ("fsr 2x", "FSR 2×")]), KeyboardMouseOption, VodkaOptions.First(o => o.Var == "LP_DSTRIG"), PlayStationSdlOption],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_WINDOW", "LP_VSYNC", "LP_TEAR", "LP_HDR"]),
        ("QUALIDADE", ["LP_UPSCALER", "LP_FSRVER", "LP_SHARP", "LP_FRAMEGEN", "LP_TEXDETAIL"]),
        ("DESEMPENHO", ["LP_FPS", "LP_BUDGET"]),
        ("CONTROLES", ["LP_KBM", "LP_PROMPTS", "LP_DSTRIG", "LP_DSSDL", "LP_FP"]),
        ("JOGO", ["LP_LANG", "LP_INTRO", "LP_OVERLAY", "LP_BANNER", "LP_WEATHER", "LP_OWNED"])]);

    /// <summary>
    /// As do Project Kovak: as do VODKA (o motor é o mesmo, com os nomes KOVAK_*), com o console no Series S como o launcher
    /// deles abre, o controle de PlayStation pelo SDL como a opção "PlayStation input: SDL" deles (KOVAK_DUALSENSE=auto e
    /// KOVAK_DS_SDL=1) e o cursor do mouse escondido enquanto se joga no controle (KOVAK_HIDE_PAD_CURSOR, do runtime.md deles).
    /// </summary>
    /// <summary>
    /// O preset MEDIUM do app do Yotikz (system.rs, Preset::for_pc): até 9 GB de memória de vídeo ou até 20 GB de RAM, ou
    /// sem saber (o PC não lido conta como o menor). Uma placa vendida como 8 GB mostra uns 8.000 MB; 16 GB de RAM, uns 15,5.
    /// </summary>
    /// <summary>Quantas vezes um JOGAR reabre o Yotikz depois de o compilador do driver cair num shader (o app deles: 10).</summary>
    public const int YotikzDriverRestarts = 10;

    /// <summary>
    /// A última partida do Yotikz terminou no compilador do driver da placa (visto nas Radeon: amdxc64.dll, reports #178 e
    /// #179)? O Yotikz marca o shader que está montando em cache\pipelines\compiling.slots (64 vagas de 128 bytes, o
    /// primeiro byte 2 = caiu nele: pipeline/crashed.rs) e, na próxima abertura, pula esse shader. O app deles reabre o jogo
    /// sozinho (play.rs driver_crashed, até 10 vezes); o launcher faz o mesmo.
    /// </summary>
    public static bool YotikzDriverCrashed(string cacheDir)
    {
        try
        {
            var bytes = File.ReadAllBytes(Path.Combine(cacheDir, "pipelines", "compiling.slots"));
            for (var i = 0; i + 128 <= bytes.Length; i += 128) if (bytes[i] == 2) return true;
        }
        catch { /* sem o arquivo: não caiu num shader */ }
        return false;
    }

    public static bool YotikzMedium(ulong videoMemory, ulong? ramGb) => videoMemory <= 9UL << 30 || ramGb is not > 20;

    /// <summary>Os tamanhos de saída que o Yotikz aceita (options.rs, RESOLUTIONS), com os ultrawide.</summary>
    public static readonly string[] YotikzResolutions = ["3840x2160", "2560x1440", "1920x1080", "1664x936", "1280x720", "5120x1440", "3840x1600", "3440x1440", "2560x1080"];

    /// <summary>O settings.ini do MEDIUM (system.rs, MEDIUM_SETTINGS): o que segurou 30 FPS numa RTX 4060 de 8 GB com 15 GB de RAM.</summary>
    public const string YotikzMediumSettings = "; Written by the launcher for a PC with 8 GB of video memory or 16 GB of RAM. The menu in the\n"
        + "; game (F10) changes any of it and adds the other options here.\n[untested]\ndirectional_shadow_quality = low\nmirror_quality = low\ntexture_quality = low\n";

    /// <summary>O bindings.ini do pacote do Yotikz (play.rs, DEFAULT_BINDINGS): o teclado e mouse do Darner. O F10 muda.</summary>
    public const string YotikzBindings = """
        # Edit while the game is closed, or save for your next launch.
        # Multiple keys for one button are separated by commas. Mouse1 = left, Mouse2 = right.
        # A-Z, 0-9, named keys below, or Windows virtual key codes such as 0xA2.
        # WheelUp and WheelDown are the mouse wheel: each notch is one short press (about 70 ms,
        # 40 ms apart when queued), e.g. "DpadUp = Up, WheelUp". Bound to nothing by default.
        # Sensitivity is stick deflection per cursor pixel over an 8 ms polling interval.
        # LookUp, LookDown, LookLeft and LookRight push the right stick from keys (the mouse still
        # looks), e.g. "LookUp = I". Bound to nothing by default.
        Sensitivity = 0.135
        # NativeAim = 1 aims 1:1 through the game's own camera (raw mouse, no stick acceleration);
        # 0 uses the right stick as above. AimSensitivity is radians per mouse count (0.00005 to 0.05).
        # InvertY = 1 swaps up and down for the 1:1 aim.
        NativeAim = 1
        AimSensitivity = 0.0015
        InvertY = 0
        # MenuMouse = 1 shows the cursor on the game's menus and map: hover selects, left click = A,
        # right click = B, wheel = up/down; on the map drag to pan, wheel zooms, click sets a waypoint.
        MenuMouse = 1
        MoveUp = W
        MoveDown = S
        MoveLeft = A
        MoveRight = D
        # Sprint: held while moving, sprints as SprintMode says: click (LS clicked once as you start
        # moving), hold (LS held in), tap (A tapped over and over) or holda (A held).
        Sprint = Shift
        SprintMode = click
        RT = Mouse1
        LT = Mouse2
        A = Enter
        B = R, Backspace
        X = Space
        Y = F
        LB = Tab
        RB = Q
        LS = Ctrl
        RS = Mouse3
        Menu = Esc
        View = V
        DpadUp = Up
        DpadDown = Down
        DpadLeft = Left
        DpadRight = Right

        """;

    /// <summary>
    /// As do Yotikz: as do options.ini do app deles (options.rs), menos as que o F10 do jogo já tem (DLSS, FSR, geração
    /// de quadros) e as compras do jogo (YOTIKZ_OWNED). Vazio = o que o app deles faz.
    /// </summary>
    public static readonly VictoryOption[] YotikzOptions =
    [
        new("LP_CONSOLE", "Perfil do console", "O Series S pede menos da placa (menos memória de vídeo); o Series X tem mais detalhe. No automático, como o app do Yotikz: Series S, 1080p e 30 FPS com até 9 GB de memória de vídeo ou até 20 GB de RAM, e as sombras, os reflexos e as texturas no baixo na primeira vez; Series X com mais.",
            [("", "Automático (pela placa e pela RAM)"), ("s", "Series S (mais leve)"), ("x", "Series X")], Section: "IMAGEM"),
        new("LP_RES", "Tamanho da imagem", "O tamanho em que o jogo desenha a tela. No automático: 1920x1080 no Series S do automático e o do próprio jogo nos outros. Tem os ultrawide.",
            [("", "Automático"), ("3840x2160", "3840x2160 (4K)"), ("2560x1440", "2560x1440"), ("1920x1080", "1920x1080"), ("1664x936", "1664x936"), ("1280x720", "1280x720"),
             ("5120x1440", "5120x1440 (32:9)"), ("3840x1600", "3840x1600 (21:9)"), ("3440x1440", "3440x1440 (21:9)"), ("2560x1080", "2560x1080 (21:9)")]),
        new("LP_WINDOW", "Tela cheia", "Tela cheia sem borda desde o começo. Alt+Enter troca dentro do jogo, nos dois.", [("", "Tela cheia (padrão)"), ("window", "Janela")]),
        new("LP_RT", "Ray tracing", "A luz, as sombras e os reflexos do próprio jogo, pela placa. Desligue numa placa em que o ray tracing trava: esses efeitos deixam de ser desenhados.",
            [("", "Ligado (padrão)"), ("0", "Desligado")]),
        new("LP_FPS", "Limite de FPS", "Um limite que o PC sempre alcança deixa o ritmo mais estável. O 50 fica entre os do jogo (o Yotikz segura no relógio dele). No automático: 30 no Series S do automático e 60 nos outros.",
            [("", "Automático"), ("60", "60"), ("50", "50"), ("40", "40"), ("30", "30")], Section: "DESEMPENHO"),
        new("LP_BUDGET", "Memória para texturas", "Quanto da memória da placa o jogo usa para texturas e geometria. No automático, como o app do Yotikz: 3000 MB numa placa de menos de 10 GB (2500 com a geração de quadros ligada no F10) e o do jogo nas maiores. Se a memória enche e o jogo trava, baixe.",
            [("", "Automático"), ("1500", "1500 MB"), ("2000", "2000 MB"), ("2500", "2500 MB"), ("3000", "3000 MB"), ("3500", "3500 MB"), ("4000", "4000 MB"), ("5000", "5000 MB"), ("6000", "6000 MB")]),
        new("LP_FASTMATH", "Contas rápidas nos shaders", "Os shaders traduzidos usam a conta da própria placa em vez da do console: mais rápido a cada passo, com um ou outro detalhe diferente.",
            [("", "Desligado (padrão)"), ("1", "Um pouco"), ("2", "Tudo")]),
        new("LP_SHADERWAIT", "Espera dos shaders no começo", "No padrão, o jogo espera todos os shaders que pede antes de começar (o começo demora, mas nada é montado jogando). \"Só os da tela\" começa antes e monta o resto enquanto você joga (pode engasgar no começo).",
            [("", "Todos (padrão)"), ("needed", "Só os da tela")]),
        new("LP_MNK", "Teclado e mouse", "Quem cuida do teclado e do mouse no Yotikz. truekeys: as teclas da tela TECLAS (com o truekeys ligado no launcher; sem ele, vale o do Yotikz). Do Yotikz: o do Darner, com mira 1:1 e o cursor nos menus e no mapa, e as teclas no bindings.ini da pasta do Yotikz (PASTAS). Se o mouse não virar a câmera ou o clique não atirar com o truekeys, use o do Yotikz.",
            [("", "truekeys (padrão)"), ("own", "Do Yotikz (mira 1:1)"), ("off", "Desligado (só controle)")], Section: "CONTROLES"),
        new("LP_INTRO", "Vídeo de abertura", "O vídeo do começo do jogo. Pular economiza uns segundos.", [("", "Pular (padrão)"), ("1", "Mostrar")], Section: "JOGO"),
        new("LP_OVERLAY", "Painel de desempenho", "O painel do Yotikz (F9) aberto desde o começo, com o FPS e o tempo de cada quadro.", OffDefault),
        new("LP_AMDCOMPAT", "Compatibilidade AMD", "Só nas Radeon: os shaders montados como para a NVIDIA (ondas de 32), com que o compilador da AMD não trava. Desligado, usa as ondas de 64 da AMD.",
            [("", "Ligado (padrão)"), ("off", "Desligado")], Section: "PLACA AMD"),
    ];

    /// <summary>As do VODKA sem o que veio depois da v0.7.0, que é a do Whiskey (o DLSS 5 e as linhas novas do F10).</summary>
    public static readonly VictoryOption[] WhiskeyOptions = [.. VodkaOptions.Where(o => !VodkaOnlyVars.Contains(o.Var))];

    /// <summary>
    /// As linhas do VODKA que o Tequila v1.1.0 não lê (settings.rs dele): ou não existem, ou têm outro nome no
    /// settings.ini, ou outro padrão (o alto-falante do DualSense dele começa desligado).
    /// </summary>
    public static readonly string[] NotInTequila =
        ["LP_NRSTYLE", "LP_NRSTRENGTH", "LP_NRPASSES", "LP_SMOOTH", "LP_TEXSHARP", "LP_YELLOW", "LP_BARS", "LP_RAWREFL", "LP_STREAMSPEED", "LP_DSSPEAKER"];
    public static readonly VictoryOption[] TequilaOptions = [.. VodkaOptions.Where(o => !NotInTequila.Contains(o.Var))];

    public static readonly VictoryOption[] KovakOptions = Assemble(
        [.. VodkaOptions,
         VodkaBase.First(o => o.Var == "LP_CONSOLE") with
         {
             Help = "O Series S pede menos da placa (1080p, menos memória de vídeo); o Series X é mais nítido e mais pesado. O Project Kovak abre no Series S, como o launcher dele.",
             Values = [("", "Series S (padrão)"), ("x", "Series X")],
         },
         PlayStationSdlOption with { Help = "Se o controle de PS4 ou PS5 não funciona no jogo, ligue: o jogo lê o controle pelo SDL (como a opção SDL do launcher do Project Kovak). Os gatilhos adaptáveis e a luz podem parar de funcionar com ele." },
         new("LP_PADCURSOR", "Esconder o cursor no controle", "Se a seta do mouse fica no meio da tela enquanto você joga no controle, ligue.", OffDefault)],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_ULTRAWIDE", "LP_WINDOW", "LP_VSYNC", "LP_TEAR", "LP_HDR"]),
        ("QUALIDADE", ["LP_UPSCALER", "LP_DLSSPRESET", "LP_SHARP", "LP_FRAMEGEN", "LP_REFLEX", "LP_FG_MODS", "LP_TEXDETAIL"]),
        ("DESEMPENHO", ["LP_FPS", "LP_BUDGET"]),
        ("CONTROLES", ["LP_KBM", "LP_PROMPTS", "LP_DSTRIG", "LP_DSSDL", "LP_PADCURSOR", "LP_FP"]),
        ("JOGO", ["LP_LANG", "LP_INTRO", "LP_OVERLAY", "LP_BANNER", "LP_WEATHER", "LP_OWNED"])]);

    /// <summary>
    /// As opções do Port Gellhorn: as que o launcher dele tem (o console, o tamanho no Series S, a janela, a versão do FSR,
    /// teclado e mouse, a abertura) e a memória para texturas. O resto o F10 guarda no settings.ini, como lá.
    /// </summary>
    public static readonly VictoryOption[] GellhornOptions = Assemble(
        [.. OpenPool(dlss: false), .. VodkaBase,
         VodkaBase.First(o => o.Var == "LP_CONSOLE") with { Values = [("", "Series S (padrão do Gellhorn)"), ("x", "Series X")] },
         new("LP_RES", "Resolução no Series S", "O tamanho da imagem no Series S. Só estes dois: com outro, o jogo para no primeiro quadro (o Gellhorn mediu). No Series X, vale a do jogo.",
             [("", "1920 × 1080 (padrão)"), ("2560x1440", "2560 × 1440")]),
         new("LP_FSRVER", "Versão do FSR", "O preset do Gellhorn usa o FSR 3.1. O FSR 4 só nas Radeon RX 9000.", [("", "FSR 3.1 (padrão do Gellhorn)"), ("4", "FSR 4")]),
         new("LP_FPS", "Limite de fps", "No padrão, vale o do menu do jogo (F10), que o Gellhorn começa em 60.",
             [("", "Como está no jogo (F10)"), ("30", "30"), ("40", "40"), ("60", "60"), ("90", "90"), ("120", "120"), ("144", "144")]),
         new("LP_BUDGET", "Memória para texturas", "Quanto da memória da placa o jogo usa para texturas e geometria. No automático, 2500 MB numa RX 7600 (o conselho do larp para placas de 8 GB) e a do jogo nas outras. Se a linha VRAM do painel (F9) enche e o jogo trava, baixe.",
             [("", "Automático"), ("4000", "4000 MB"), ("3000", "3000 MB"), ("2500", "2500 MB"), ("2000", "2000 MB"), ("1500", "1500 MB")]),
         new("LP_CARD", "Ajustes da RX 7600", "O preset do Gellhorn tem duas linhas só para a placa em que foi medido (RX 7600 de 8 GB): 512 MB de mips guardados e 2500 MB para texturas. No automático, só nessa placa.",
             [("", "Automático (só numa RX 7600)"), ("1", "Sempre (outra placa de 8 GB)"), ("0", "Nunca")]),
         new("LP_INPUT", "Entrada", "O padrão do Gellhorn: a câmera no mouse desde o primeiro clique, os ícones de teclado e o W e o S dirigindo. No automático, o do larp: teclado e mouse até um controle ser usado.",
             [("", "Teclado e mouse (padrão do Gellhorn)"), ("auto", "Automático"), ("pad", "Só controle")])],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_WINDOW"]),
        ("QUALIDADE", ["LP_FSRVER"]),
        ("DESEMPENHO", ["LP_FPS", "LP_BUDGET", "LP_CARD"]),
        ("CONTROLES", ["LP_INPUT", "LP_PROMPTS"]),
        ("JOGO", ["LP_INTRO"])]);

    /// <summary>Uma linha do preset do Gellhorn: NAME=value, e se o comentário de cima começa com "This card only".</summary>
    public sealed record GellhornLine(string Name, string Value, bool ThisCardOnly);

    /// <summary>
    /// As quatro LARP_* que o F10 também muda: o Gellhorn guarda no settings.ini (com estes nomes) e nunca passa como
    /// variável, que ganharia do que a pessoa escolheu no jogo (o SHARED do settings.rs deles).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> GellhornShared = new Dictionary<string, string>
    {
        ["LARP_UPSCALER"] = "upscaler",
        ["LARP_UPSCALER_SCALE"] = "upscaler_mode",
        ["LARP_FRAME_GENERATION"] = "frame_generation",
        ["LARP_FRAME_RATE"] = "frame_rate",
    };

    /// <summary>
    /// O presets\larp-rx7600.txt lido como o preset() do settings.rs deles: cada NAME=value com os comentários logo acima
    /// (uma linha sem nada separa). Só nomes LARP_* ou argumentos "--" e valores de uma palavra, que vão para o
    /// ambiente e para a linha de comando. Sem o arquivo (pacote antigo ou mexido), nada.
    /// </summary>
    public static List<GellhornLine> GellhornPreset(string file)
    {
        var lines = new List<GellhornLine>();
        string text;
        try { text = File.ReadAllText(file); }
        catch { return lines; }
        var why = "";
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#')) why += line[1..].Trim();
            else if (line.Split('=', 2) is [var name, var value]
                && System.Text.RegularExpressions.Regex.IsMatch(name, "^(LARP_[A-Z0-9_]+|--[a-z][a-z-]*)$")
                && System.Text.RegularExpressions.Regex.IsMatch(value, "^[A-Za-z0-9._-]+$"))
            {
                lines.Add(new(name, value, why.StartsWith("This card only", StringComparison.Ordinal)));
                why = "";
            }
            else why = "";
        }
        return lines;
    }

    /// <summary>
    /// O settings.ini com o que o preset do Gellhorn tem para as quatro chaves do F10 (GellhornShared), só onde ainda não
    /// tem valor (vazio e "default" contam como nada: o with_shared deles), e sem escala 1 no Series S (o safe deles).
    /// Uma chave nova entra no fim da seção [picture], como o menu do larp grava. Devolve o texto novo.
    /// </summary>
    public static string GellhornIni(string current, IEnumerable<GellhornLine> preset, bool seriesS)
    {
        var lines = current.TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n').ToList();
        if (lines is [""]) lines.Clear();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        static (string Key, string Value)? Entry(string l)
        {
            var t = l.Trim();
            if (t.Length == 0 || t[0] is ';' or '#' or '[' || t.Split('=', 2) is not [var k, var v]) return null;
            return (k.Trim(), v.Split(';', '#')[0].Trim());
        }
        string? Get(string key) => lines.Select(Entry).LastOrDefault(e => e?.Key == key)?.Value is { Length: > 0 } v && v != "default" ? v : null;
        void Set(string key, string value)
        {
            var line = $"{key} = {value}";
            var at = lines.FindLastIndex(l => Entry(l)?.Key == key);
            if (at >= 0) { lines[at] = line; return; }
            var start = lines.FindIndex(l => l.Trim() == "[picture]");
            if (start < 0)
            {
                if (lines.Count > 0) lines.Add("");
                lines.Add("[picture]");
                lines.Add(line);
                return;
            }
            var end = lines.FindIndex(start + 1, l => l.Trim().StartsWith('['));
            if (end < 0) end = lines.Count;
            var after = Enumerable.Range(start + 1, end - start - 1).Reverse().FirstOrDefault(i => Entry(lines[i]) is not null, start);
            lines.Insert(after + 1, line);
        }
        var changed = false;
        foreach (var l in preset)
            if (GellhornShared.TryGetValue(l.Name, out var key) && Get(key) is null) { Set(key, l.Value); changed = true; }
        // o Series S não abre com a escala 1 (+0x2219650): o modo do preset no lugar
        if (seriesS && Get("upscaler_mode") is { } mode && (mode.Equals("native", StringComparison.OrdinalIgnoreCase)
            || double.TryParse(mode, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var scale) && scale >= 1))
        {
            Set("upscaler_mode", preset.FirstOrDefault(l => l.Name == "LARP_UPSCALER_SCALE")?.Value ?? "performance");
            changed = true;
        }
        return changed ? string.Join("\n", lines) + "\n" : current;
    }

    /// <summary>
    /// O que do Clancy só existe no settings.ini (sem variável): as melhorias de textura por quadro e a qualidade ultra,
    /// como o launcher dele grava. Ligada: cada chave da lista em "ultra". Desligada: volta para "default" só as que
    /// estão em "ultra" (uma opção posta à mão no F10 em outro nível fica como está). Devolve o texto novo.
    /// </summary>
    public static string ClancyIni(string current, IReadOnlyDictionary<string, string> o)
    {
        var lines = current.Replace("\r\n", "\n").Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        int At(string key) => lines.FindLastIndex(l =>
        {
            var t = l.TrimStart();
            return t.Length > key.Length && t.StartsWith(key, StringComparison.OrdinalIgnoreCase) && t[key.Length..].TrimStart().StartsWith('=');
        });
        void Set(string key, string value)
        {
            var i = At(key);
            if (i >= 0) lines[i] = $"{key} = {value}"; else lines.Add($"{key} = {value}");
        }
        bool AtUltra(string key) => At(key) is >= 0 and var i && lines[i][(lines[i].IndexOf('=') + 1)..].Trim().Equals("ultra", StringComparison.OrdinalIgnoreCase);
        if (o.GetValueOrDefault("LP_TEXUP", "") is "10" or "20" or "40") Set("texture_upgrades_a_frame", o["LP_TEXUP"]);
        var ultra = o.GetValueOrDefault("LP_ULTRA", "") == "on";
        foreach (var k in ClancyUltraKeys)
            if (ultra) Set(k, "ultra");
            else if (AtUltra(k)) Set(k, "default");
        return lines.Count == 0 ? "" : string.Join("\r\n", lines) + "\r\n";
    }

    /// <summary>
    /// As do larp NVIDIA sem o shader de sombra (é do pacote do larp). O shader heap é gravado pelo nv-profile do próprio
    /// sixmoon.exe (o perfil "sixmoon (shader heap)").
    /// </summary>
    // as configurações do sixmoon 3 ficam na janela dele (e no F1): o CONFIGURAR daqui abre a janela
    public static readonly VictoryOption[] Sixmoon3Options = [];

    /// <summary>As do larp, com o limite de fps do F10 como padrão e os ajustes do options.ini dele que resolvem um problema.</summary>
    private static readonly VictoryOption[] IceBase =
    [
        .. Common("Automático (pela placa)").Select(x => x.Var == "LP_FPS"
            ? x with { Values = [("", "O do F10 (padrão)"), ("60", "60"), ("40", "40"), ("30", "30")] } : x),
        new("LP_WAIT", "Engasgos ao dirigir", "Com \"Esperar no máximo 8 ms\", o que ainda não foi montado aparece um instante depois, em vez de travar a imagem.",
            [("", "Esperar montar (padrão)"), ("8", "Esperar no máximo 8 ms")], Section: "PROBLEMAS"),
        new("LP_THREADS", "Núcleos para montar os shaders", "Todos é o mais rápido. Se o jogo cai enquanto monta os shaders, use Poucos.",
            [("", "Todos (padrão)"), ("low", "Poucos")]),
        new("LP_WAVE", "Largura dos shaders", "Se a imagem fica preta numa RX 9000, tente 32. Trocar monta todos os shaders de novo (20 a 30 minutos).",
            [("", "Automático"), ("32", "32"), ("64", "64")]),
        new("LP_FGVER", "Versão da geração de quadros do FSR", "Se a imagem fica preta com a geração de quadros ligada numa RX 9000, tente a 3.1.",
            [("", "A mais nova (padrão)"), ("3.1", "3.1")]),
        new("LP_FGPROXY", "Ritmo da geração de quadros pela AMD", "Deixa a própria AMD cuidar do ritmo dos quadros gerados: fica mais uniforme em alguns PCs.", OffDefault),
    ];

    /// <summary>As do iceboerg (amd-4.6.1): as do options.ini dele e as variáveis de abertura que o larp.exe dele lê.</summary>
    public static readonly VictoryOption[] IceOptions = Assemble(
        [.. OpenPool(dlss: false), .. IceBase,
         new("LP_FRAMEGEN", "Geração de quadros", "Mais fluido, com um pouco mais de atraso. Precisa do FSR ligado. Ocupa 1,5 a 2 GB da placa.",
             [("", "Como está no jogo (F10)"), ("off", "Desligada"), ("fsr 2x", "FSR 2×")])],
        [("IMAGEM", ["LP_CONSOLE", "LP_RES", "LP_WINDOW", "LP_HDR", "LP_EXPOSURE", "LP_TEAR"]),
        ("QUALIDADE", ["LP_UPSCALER", "LP_FSRVER", "LP_SHARP", "LP_FRAMEGEN", "LP_FG_MODS", "LP_TEXDETAIL"]),
        ("DESEMPENHO", ["LP_FPS", "LP_PACING", "LP_BUDGET"]),
        ("CONTROLES", ["LP_INPUT", "LP_MOUSE", "LP_SENS", "LP_INVERTY", "LP_AUTOCENTER", "LP_PROMPTS", "LP_FP"]),
        ("JOGO", ["LP_LANG", "LP_INTRO", "LP_OVERLAY"]),
        ("PROBLEMAS", ["LP_WAIT", "LP_THREADS", "LP_WAVE", "LP_FGVER", "LP_FGPROXY"])]);
}
