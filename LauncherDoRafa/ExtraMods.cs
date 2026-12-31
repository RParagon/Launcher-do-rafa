using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherDoRafa;

/// <summary>
/// Mods de outros autores, instalados com um clique (a página MODS), nos ports que têm carregador de mods próprio (conferido
/// no código de cada um: 10/12/2026 e, os da segunda leva, 12/12/2026). Os ports sem carregador ficam de fora, e a página
/// diz isso com todas as letras e sugere um que carrega (ExtraMods.Suggest).
///
/// O launcher não guarda nem redistribui nenhum: baixa a versão mais nova do GitHub do próprio autor, confere o SHA-256 que
/// o GitHub publica e põe os arquivos onde as instruções do autor mandam. Tudo que escreve fica anotado em ldr-mods.json; o
/// que já estava no lugar é guardado e volta ao remover.
///
/// Estes mods são DLLs que o port carrega sozinho ao abrir: com um instalado, ele liga em qualquer JOGAR (o LDR Menu é
/// outra coisa: só liga com a chavinha do mod menu, pelo carregador d3dcompiler_47.dll, que aqui ninguém toca).
///
/// Onde fica cada coisa (Bin = a pasta do .exe; os proxies, como o xinput1_4.dll do VISE e o dxgi.dll do Menyoo, vão nela):
///   larp, larp AMD, iceboerg, DILIH        Mods = "mods" ao lado da "bin"       ldr-mods.json ao lado da "bin"
///   Donnie Alpha (e AMD)                    idem (o larp v1.3.1-rc.4: a série alpha/patches não mexe no mods.rs; o
///                                           current_exe() acha a pasta pelo donnie-alpha.exe do mesmo jeito)
///   Clancy                                  idem (apps/clancy/src/mods.rs: &lt;clancy-root&gt;\mods primeiro; CLANCY_NO_MODS)
///   4 Players Co-op                         idem (larp v1.2.4 + o patch dele, que não mexe no mods.rs)
///   VODKA, Sherex AMD, sixmoon 3            Mods = "mods" ao lado do .exe       ldr-mods.json ao lado do .exe
///   Port Gellhorn                           idem: o larp.exe fica na raiz do pacote (larp v1.2.3-amd.2, mods.rs intacto)
///   MiniXS                                  idem (apps/larp/src/mods.rs da v2.1.2: &lt;exe-dir&gt;\mods)
///   jaxe (AMD e NVIDIA)                     idem
///   Darner   Mods = &lt;DARNER_HOME&gt;\mods       ldr-mods.json em &lt;DARNER_HOME&gt;
///   Donnie   Mods = &lt;DONNIE_HOME&gt;\mods       ldr-mods.json em &lt;DONNIE_HOME&gt;      (play.rs load_mods: só .dll)
///   sixmoon  Mods = &lt;SIXMOON_HOME&gt;\mods      ldr-mods.json em &lt;SIXMOON_HOME&gt;     (play.rs load_mods da v1.3.9: só .dll)
///   SandBar, Turing  Mods = &lt;VICTORY_HOME&gt;\mods (%LOCALAPPDATA%\victory-sandbar, -turing)   ldr-mods.json ao lado do .exe
///                                           (play.rs load_mods: só .dll)
///   ReVIc.   Mods = %LOCALAPPDATA%\revictory\mods          ldr-mods.json ao lado do victory.exe
///            (o ReVIctory só carrega com VICTORY_MODS=1: o launcher passa, com um mod instalado)
///   ReVIve   Mods = "mods" ao lado do revive-runtime.exe   ldr-mods.json ao lado do .exe
///            (runtime/apps/victory/src/mods.rs: toda .dll e .asi solta dessa pasta, sem subpastas; VICTORYX_NO_MODS desliga,
///            e o launcher dele nunca passa)
/// O Sherex, o Gellhorn e o 4 Players Co-op abrem com LARP_NO_MODS=1 (o .cmd, o preset e o script deles): com um mod daqui
/// ligado, o launcher tira essa variável (LarpPort.PlayInfo), como o VICTORY_MODS=1 do ReVIctory.
/// Os do larp usam a receita do larp; os do VIctory (Darner, jaxe, ReVIctory, SandBar, Turing, ReVIve) e os do sixmoon (sixmoon,
/// Donnie), a do Darner. Nos que só carregam .dll da pasta mods (DllOnly), os mods de .asi solto ficam de fora. O Kerosene
/// e os addons dele só no larp e no Darner: ele procura as pastas desses dois.
/// Sem carregador conferido (nada no código, ou o código não está à mão): Victory NVIDIA, RAZDA4A XEN, cool_fox, foxhound, Donnie AMD,
/// mandy, ScarlettPort, Whiplash, Leila, Old Wolf, Belobug, Bogdy, xmem e larp-xmem. O Yotikz também: o núcleo novo dele
/// ("Yotikz layer: new core") não tem o mods.rs do larp (conferido na v2.7); o LDR Menu vai pelo carregador do mod menu.
/// </summary>
public static partial class ExtraMods
{
    public const string RecordFile = "ldr-mods.json";
    private const string BackupSuffix = ".antes-do-mod";

    public enum Place { Bin, Mods }

    /// <summary>Um passo da instalação: um arquivo do zip, ou uma pasta (terminada em "/"), e para onde vai.</summary>
    public sealed record Step(string From, Place To, string Into = "");

    /// <summary>
    /// Como instalar num tipo de port: qual arquivo da release, os passos, os arquivos sem os quais não funciona e as teclas.
    /// Source: o mod só publica o código (o zip do código da release, sem SHA-256 do GitHub; ver GitHub.SourceFromPagesAsync).
    /// </summary>
    public sealed record Recipe(string Asset, Step[] Steps, (Place Place, string Path)[] Needs, string Keys, bool Source = false);

    /// <summary>
    /// Um mod da lista. Summary, Warning e Keys são textos do Tr. Darner null = só no larp. Requires: os mods que precisam estar
    /// instalados antes (os plugins do VISE, os addons do Kerosene). Vodka: uma receita só para os ports do motor do VODKA
    /// (VODKA, VODKA RDNA, Sherex AMD, Whiskey, Vodka Continued, Tequila), quando o autor manda outro arquivo para eles; null = a do larp. Only: o mod só
    /// serve nestes ports (o que mexe no programa de um port só); null = em todos os que a receita alcança.
    /// </summary>
    public sealed record Mod(string Id, string Name, string Author, string Owner, string Repo, string TagPrefix, string Summary, string Warning,
                             Recipe Larp, Recipe? Darner, string[] Conflicts, string[]? Requires = null, Recipe? Vodka = null, Func<string, bool>? Only = null,
                             Func<string, bool>? Gone = null)
    {
        public string Page => Id == Sixm.ModId ? Sixm.Page : $"https://github.com/{Owner}/{Repo}";
        public bool On(string port) => (Only is null || Only(port)) && (!VictoryLike(port) || Darner is not null)
                                       && (!NewPort(port) || (Id != "kerosene" && !Needs.Contains("kerosene")))
                                       && LoadsIn(For(port), port);
        public Recipe For(string port) => VictoryLike(port) ? Darner ?? throw new InvalidOperationException(Name)
            : Vodka is not null && TrueKeys.UsesVodkaEngine(port) ? Vodka : Larp;
        public string[] Needs => Requires ?? [];
        /// <summary>O autor tirou do ar (ou parou de fazer para este port): só aparece para quem já tem, para poder remover.</summary>
        public bool IsGone(string port) => Gone?.Invoke(port) == true;
    }

    private static readonly Step[] ViseSteps =
    [
        // o plugins/vise-mnk.asi (teclado e mouse) fica de fora: o larp e o Darner já têm o deles. O hello.asi é só um exemplo.
        // o ViceHook.dll (a ponte do VISE 0.8 em diante) é o que parte dos plugins novos chama; os textos do menu têm português
        new("*/xinput1_4.dll", Place.Bin), new("*/vise_core.dll", Place.Bin), new("*/ViceHook.dll", Place.Bin), new("*/vise.ini", Place.Bin),
        new("*/plugins/locales/", Place.Bin, "plugins/locales"),
        new("*/profiles/", Place.Bin, "profiles"),
        new("*/plugins/vise-menu.asi", Place.Bin, "plugins"), new("*/plugins/vise-luau.asi", Place.Bin, "plugins"), new("*/plugins/vise-vfs.asi", Place.Bin, "plugins"),
        new("*/scripts/", Place.Bin, "scripts"),
    ];
    private static readonly Recipe Vise = new(@"^VISE-Runner-Bundle-.+-windows-x64\.zip$", ViseSteps,
        [(Place.Bin, "xinput1_4.dll"), (Place.Bin, "vise_core.dll"), (Place.Bin, "plugins/vise-menu.asi")],
        "No jogo: F4 ou Insert (controle: RB + seta esquerda).");

    // Só o dxgi.dll e a pasta dele, como no INSTALL.md do autor: o larp e o Darner carregam o dxgi.dll da própria pasta. A licença
    // deixa usar as releases oficiais, e não redistribuir: por isso nunca vai para as nossas releases.
    private static readonly Recipe Menyoo = new(@"^Menyoo-DX12-.+-Windows-x64\.zip$", [new("*/dxgi.dll", Place.Bin), new("*/menyooStuff/", Place.Bin, "menyooStuff")],
        // a 4.3.1 (15/12) passou a trazer só o menyooConfig.example.ini (o .ini a pessoa já tem, ou o Menyoo cria ao abrir:
        // assim atualizar nunca apaga as configurações). Report #199: "menyooStuff/menyooConfig.ini is missing"
        [(Place.Bin, "dxgi.dll"), (Place.Bin, "menyooStuff/menyooConfig.ini|menyooStuff/menyooConfig.example.ini")],
        "No jogo: F7 (controle: RB + seta para baixo). O co-op fica em Online.");

    /// <summary>Um arquivo só, na pasta "mods" do port (o larp e o Darner carregam os .asi e .dll de lá).</summary>
    private static Recipe InMods(string asset, string from, string keys) =>
        new(asset, [new(from, Place.Mods)], [(Place.Mods, from[(from.LastIndexOf('/') + 1)..])], keys);

    /// <summary>Um plugin do VISE: na pasta plugins ao lado do vise_core.dll.</summary>
    private static Recipe VisePlugin(string asset, string from, string keys) =>
        new(asset, [new(from, Place.Bin, "plugins")], [(Place.Bin, "plugins/" + from[(from.LastIndexOf('/') + 1)..])], keys);

    private static readonly Recipe ViceCam = InMods(@"^ViceCam-.+-win64\.zip$", "ViceCam.asi", "No jogo: F3.");
    private static readonly Recipe ViceMon = InMods(@"^ViceMon-.+-win64\.zip$", "ViceMon.asi", "No jogo: Ctrl+F1 troca o modo; Ctrl+F2 grava um teste de desempenho.");
    private static readonly Recipe VImenu = InMods(@"^VImenu-.+-win64\.zip$", "VImenu.asi", "No jogo: F8.");
    private static readonly Recipe DriveCam = InMods(@"^fp_drivecam\.dll$", "fp_drivecam.dll", "No carro, em primeira pessoa: o botão de trocar a câmera alterna entre a normal e a DriveCam.");
    private static readonly Recipe FlyingCars = new(@"^FlyingCars-.+\.zip$",
        [new("bin/plugins/FlyingCars.asi", Place.Bin, "plugins"), new("bin/plugins/FlyingCars/", Place.Bin, "plugins/FlyingCars"), new("bin/scripts/FlyingCars.luau", Place.Bin, "scripts")],
        [(Place.Bin, "plugins/FlyingCars.asi"), (Place.Bin, "scripts/FlyingCars.luau")],
        "No jogo: ligue no celular, ligando para \"Carl Johnson\", ou com Ctrl+Shift+U. Acelere e levante o nariz do carro.");
    private static readonly Recipe Quicksilver = new(@"^QuicksilverVI-.+\.zip$",
        [new("plugins/quicksilver.asi", Place.Bin, "plugins"), new("quicksilver.ini", Place.Bin)], [(Place.Bin, "plugins/quicksilver.asi")],
        "No jogo: E liga e desliga; T e G mudam a velocidade.");
    private static readonly Recipe Prone = VisePlugin(@"^prone-firing-vise-.+\.zip$", "prone-firing.asi", "No jogo: F3 (controle: segure A e aperte L3).");
    private static readonly Recipe OpenInteriors = new(@"^open-all-interiors-.+\.zip$", [new("*/scripts/", Place.Bin, "scripts")],
        [(Place.Bin, "scripts/open_access.luau")], "No menu do VISE: Extensions > Open Access.");
    private static readonly Recipe Lightbar = new(@"^lightbar\.luau$", [new("lightbar.luau", Place.Bin, "scripts")], [(Place.Bin, "scripts/lightbar.luau")],
        "No jogo: o botão da sirene, num carro de polícia.");

    // Os três da lista do PortWatch de 13/12/2026 (lidos no código e no README de cada um). O zip pode vir com uma pasta por
    // fora ou não: os dois passos de cada um cobrem os dois jeitos (só um deles acha arquivos).
    private static readonly Recipe ViRadio = InMods(@"^vi_radio\.zip$", "vi_radio.asi",
        "No carro: a estação \"Spotify\" aparece na roda de rádios. O Spotify precisa estar aberto no PC.");
    // a 6.0.0 mudou de nome (Local Achievements -> Local-Interactive), no repositório e no zip; o "-linux-test" fica de fora.
    // As fotos dos lugares (local_achievements.pak, 380 MB) são um arquivo à parte, que a pessoa põe se quiser
    private static readonly Recipe Achievements = new(@"^local-(achievements|interactive)-(?!.*linux).+\.zip$",
        [new("mods/local_achievements.dll", Place.Mods), new("*/mods/local_achievements.dll", Place.Mods)],
        [(Place.Mods, "local_achievements.dll")], "No jogo: F7 abre a lista e o mapa (controle: botão Xbox).");
    private static readonly Recipe Modmee = new(@"^ModmeeCharacterEditor-.+\.zip$",
        // desde a 0.37 o zip é o "Universal" do instalador deles: os arquivos do editor em payload\editor\plugins (o resto da
        // payload é a atualização opcional do VISE, que o launcher instala à parte); antes, a pasta plugins na raiz (report #235)
        [new("plugins/", Place.Bin, "plugins"), new("*/plugins/", Place.Bin, "plugins"),
         new("payload/editor/plugins/", Place.Bin, "plugins"), new("*/payload/editor/plugins/", Place.Bin, "plugins")],
        [(Place.Bin, "plugins/modmee.asi"), (Place.Bin, "plugins/modmee_core/modmee_core.dll")],
        "No jogo: F5 (controle: segure RB e aperte a seta para a direita).");

    // Só o código na release (sem zip anexado): a pasta scripts dele, com o zip de fora ("NicxHVTContracts-<commit>/") ou não.
    // As bibliotecas que ele usa (phone_app, game_ui, world_nav, mission_flow, npc_director, ui_kit_draw) vêm no VISE 0.5.x,
    // e o enable_overlay que ele pede já é o padrão do vise.ini.
    private static readonly Recipe HvtContracts = new(@"^NicxHVTContracts-.+\.zip$",
        [new("scripts/", Place.Bin, "scripts"), new("*/scripts/", Place.Bin, "scripts")], [(Place.Bin, "scripts/hitman_contracts.luau")],
        "No jogo: o app Contracts no celular (ou F10, com um save carregado).", Source: true);

    // A leva de 18/12/2026 (docs/portwatch-analise-mods-2026-12-18.md): treze mods da lista do PortWatch, lidos no código de
    // cada um. O nome do arquivo de cada release foi conferido na página do GitHub; o formato de cada zip, no script de
    // release do autor.
    private static readonly Recipe X3Gps = InMods(@"^x3GPS-v.+\.zip$", "x3GPS.dll", "No jogo: Home abre o menu do GPS.");
    private static readonly Recipe ViPresence = InMods(@"^VI-Presence\.dll$", "VI-Presence.dll", "Sem tecla: com o Discord aberto, aparece no seu perfil.");
    private static readonly Recipe BetterSettings = VisePlugin(@"^BetterSettings\.asi$", "BetterSettings.asi",
        "No celular do jogo: o app BSVI, ou Ajustes > Third-party plugins.");
    private static readonly Recipe NoFilter = new(@"^nofilter\.luau$", [new("nofilter.luau", Place.Bin, "scripts")], [(Place.Bin, "scripts/nofilter.luau")],
        "No jogo: U compara a imagem com e sem os filtros.");
    private static readonly Recipe SorryOfficer = new(@"^sorryofficer\.luau$", [new("sorryofficer.luau", Place.Bin, "scripts")], [(Place.Bin, "scripts/sorryofficer.luau")],
        "Sem tecla: dirija acima da velocidade ou passe no sinal vermelho perto de uma viatura.");
    private static readonly Recipe GpsHud = VisePlugin(@"^GpsArrows-.+\.zip$", "plugins/GpsArrows.asi", "No jogo: F7 liga e desliga as setas. Marque um destino no mapa.");
    // o zip traz o .asi e o .ini soltos; o .ini que a pessoa já mexeu fica (IsConfig)
    private static readonly Recipe NativeFirstPerson = new(@"^NativeFirstPerson-v.+\.zip$",
        [new("NativeFirstPerson.asi", Place.Bin, "plugins"), new("NativeFirstPerson.ini", Place.Bin, "plugins")], [(Place.Bin, "plugins/NativeFirstPerson.asi")],
        "No controle: abra o menu de câmera do jogo e aperte Y. O campo de visão fica no menu de pausa, em Native First Person.");
    private static readonly Recipe NativeQuit = new(@"^NativeQuit-v.+\.zip$",
        [new("NativeQuit.asi", Place.Bin, "plugins"), new("NativeQuit.ini", Place.Bin, "plugins")], [(Place.Bin, "plugins/NativeQuit.asi")],
        "No menu de pausa: Quit Game.");
    // só a pasta plugins do zip (ele vem dentro de "GTA6-Custom-Radio/"): o Install-GTA6-Custom-Radio.cmd do autor instala
    // também o VISE e o Kerosene, e aqui quem cuida deles é a página
    private static readonly Recipe CustomRadio = new(@"^GTA6-Custom-Radio\.zip$", [new("*/plugins/", Place.Bin, "plugins")],
        [(Place.Bin, "plugins/gta6-custom-radio.asi")],
        "No carro: a estação \"Custom\" na roda de rádios. End e Home trocam a música, Pause pausa, - e = mudam o volume.");
    private static readonly Recipe NativeEls = InMods(@"^ViceNativeELS\.asi$", "ViceNativeELS.asi",
        "Num veículo de emergência: J luzes, K sirene, L padrão das luzes, U tom da sirene (controle: LB + setas).");
    private static readonly Recipe ViceUnbound = InMods(@"^ViceUnbound\.asi$", "ViceUnbound.asi", "Sem tecla: vale assim que o jogo carrega.");
    private static readonly Recipe SafeExit = InMods(@"^SafeExit\.dll$", "SafeExit.dll", "No jogo: Alt+F4 (ou o X da janela) abre o menu de saída.");
    // o mesmo formato do LarpFPV, de onde ele saiu: tudo dentro de "Larp/mods/"
    private static readonly Recipe LeonidaFpv = new(@"^LeonidaFPV-v.+\.zip$",
        [new("Larp/mods/LeonidaFPV.dll", Place.Mods), new("Larp/mods/LeonidaFPV/", Place.Mods, "LeonidaFPV")],
        [(Place.Mods, "LeonidaFPV.dll"), (Place.Mods, "LeonidaFPV/libfpv.dll")], "No jogo: F2 decola e volta ao personagem; F12 abre o menu do drone.");

    // A segunda leva de 18/12/2026. Onde o formato do zip não está num script do autor, os passos cobrem o zip com os
    // arquivos soltos, dentro de "scripts/" e com uma pasta por fora (só um dos jeitos acha arquivos).
    private static readonly Recipe Meritline = InMods(@"^Achievements\.dll$", "Achievements.dll", "No jogo: Ctrl+Shift+F8 (controle: botão Xbox).");
    private static readonly Recipe SumoNoir = InMods(@"^Achievements\.dll$", "Achievements.dll", "No jogo: F11 (controle: LB + RB + seta para baixo).");
    private static readonly Recipe Completionist = new(@"^CompletionistVI-v.+\.zip$", [new("scripts/", Place.Bin, "scripts"), new("*/scripts/", Place.Bin, "scripts")],
        [(Place.Bin, "scripts/completionist.luau")], "No jogo: F3 (controle: segure R3 e aperte a seta para baixo).");
    private static Step[] InScripts(string[] files, string[] folders) =>
        [.. new[] { "", "scripts/", "*/scripts/" }.SelectMany(pre => files.Select(x => new Step(pre + x, Place.Bin, "scripts"))
            .Concat(folders.Select(d => new Step(pre + d + "/", Place.Bin, "scripts/" + d))))];
    private static readonly Recipe Taxi = new(@"^Taxi-Leonida-v.+\.zip$", InScripts(["taxi-leonida-service.luau"], [".data", "taxi_us", "taxi_fonts"]),
        [(Place.Bin, "scripts/taxi-leonida-service.luau")], "No jogo: T começa e encerra o turno, no banco do motorista de um táxi.");
    private static readonly Recipe StreetScene = new(@"^VISE-Street-Scene-v.+\.zip$", InScripts(["street_scene.luau", "street_scene_settings.luau"], ["street_race"]),
        [(Place.Bin, "scripts/street_scene.luau")], "No carro: segure a buzina por 1 segundo perto de outro carro para desafiar.");
    // o zip win64 traz também a pasta "source" inteira e os documentos: só os três arquivos que o mod usa
    private static readonly Recipe Quicksave = new(@"^rotating-quicksave-v.+-win64\.zip$",
        [new("quicksave_ring.dll", Place.Mods), new("quicksave_ring.ini", Place.Mods), new("quicksave_ring.wav", Place.Mods)],
        [(Place.Mods, "quicksave_ring.dll")], "No jogo: F6 salva.");
    private static readonly Recipe Wheel = InMods(@"^gta6_wheel\.dll$", "gta6_wheel.dll", "No jogo: Home abre o menu do volante (controle: View + Menu).");
    private static readonly Recipe NoHonor = new(@"^NoHonor-\d[\d.]*\.zip$", [new("scripts/no_honor.luau", Place.Bin, "scripts")], [(Place.Bin, "scripts/no_honor.luau")],
        "No menu do VISE: Extensions & Custom Menus > No Honor.");
    private static readonly Recipe HeavyWeight = new(@"^HeavyWeight-.+\.zip$", [new("mods/", Place.Mods), new("*/mods/", Place.Mods)], [(Place.Mods, "HeavyWeight.asi")],
        "No menu do Kerosene: Addons > Heavy Weight.");
    private static readonly Recipe Logos = VisePlugin(@"^show-me-the-logos\.asi$", "show-me-the-logos.asi", "Sem tecla: entre num bairro.");

    // A leva de 24/12/2026: o Homem-Aranha (pedido do Rafa; os arquivos do jogo ficam com o WebShooters.cs) e onze plugins e
    // scripts do VISE, lidos no README e no zip de cada um. Darner null = o autor só testou na família do larp e do VODKA.
    private static readonly Recipe Webs = new(@"^WebShooters-GTA6\.zip$",
        [new("*/Webs/web_swing.luau", Place.Bin, "scripts"), new("*/Webs/webswing/", Place.Bin, "scripts/webswing")], [(Place.Bin, "scripts/web_swing.luau")],
        "No jogo: F8 põe e tira os lançadores (controle: LB + seta direita). Segure o botão esquerdo do mouse (RT) olhando para um prédio.");
    private static readonly Recipe HelpMe = new(@"^HelpMe-\d.*\.zip$", InScripts(["helpme.luau"], ["helpme"]), [(Place.Bin, "scripts/helpme.luau")],
        "No celular do jogo: o app 911. O guincho fica nos contatos (Tow Truck).");
    private static readonly Recipe BankHeist = new(@"^BankHeistMod-.+\.zip$",
        [new("*/bin/plugins/", Place.Bin, "plugins"), new("*/bin/scripts/", Place.Bin, "scripts")], [(Place.Bin, "scripts/bhm.luau"), (Place.Bin, "plugins/bhm-alarm-guard.asi")],
        "Jogue com a Lucia. Pegue o kit na loja do Yasmani (depois da missão VCIA Takedown).");
    private static readonly Recipe Rent = new(@"^gta6-rent-mod-v.+\.zip$", [new("scripts/", Place.Bin, "scripts")], [(Place.Bin, "scripts/rent_mod.luau")],
        "No celular do jogo: o app Properties, perto de uma loja ou casa.");
    private static readonly Recipe Overkill = new(@"^OverkillVI-.+\.zip$", [new("overkill.asi", Place.Bin, "plugins"), new("overkill.ini", Place.Bin, "plugins")],
        [(Place.Bin, "plugins/overkill.asi")], "No menu do VISE: Extensions & Custom Menus > Overkill.");
    private static readonly Recipe SavedOutfits = new(@"^More-Saved-Outfits-and-Rename-.+\.zip$", [new("*/plugins/", Place.Bin, "plugins")],
        [(Place.Bin, "plugins/saved_outfits.asi")], "No guarda-roupa do jogo: Saved Outfits.");
    private static readonly Recipe MirrorStyles = new(@"^Mirror-Styles-.+\.zip$", [new("*/plugins/", Place.Bin, "plugins"), new("*/scripts/", Place.Bin, "scripts")],
        [(Place.Bin, "plugins/mirror.asi"), (Place.Bin, "scripts/mirror_tracker.luau")], "No espelho da sua casa no jogo.");
    private static readonly Recipe TrunkOutfits = new(@"^Extended-Trunk-Outfits-.+\.zip$", [new("*/plugins/", Place.Bin, "plugins")],
        [(Place.Bin, "plugins/trunk_outfits.asi")], "No porta-malas do carro.");
    private static readonly Recipe Makeup = new(@"^Persistent-Makeup-.+\.zip$", [new("*/plugins/", Place.Bin, "plugins")],
        [(Place.Bin, "plugins/persistent_makeup.asi")], "Sem tecla: vale assim que o jogo carrega.");
    private static readonly Recipe ClerkShop = new(@"^Clerk-Shop-.+\.zip$", [new("plugins/", Place.Bin, "plugins"), new("scripts/", Place.Bin, "scripts")],
        [(Place.Bin, "plugins/clerk_shop.asi"), (Place.Bin, "scripts/clerk_shop.luau")], "Numa loja de roupas: fale com o vendedor.");
    private static readonly Recipe LoadWhereSaved = new(@"^load-where-saved-v.+\.zip$", [new("plugins/", Place.Bin, "plugins")],
        [(Place.Bin, "plugins/load-where-saved.asi")], "Sem tecla: faça um save novo depois de instalar.");
    private static readonly Recipe ManualGears = new(@"^NativeTransmission-v.+\.zip$",
        [new("NativeTransmission.asi", Place.Bin, "plugins"), new("NativeTransmission.ini", Place.Bin, "plugins")], [(Place.Bin, "plugins/NativeTransmission.asi")],
        "No carro: X + B liga o câmbio manual; X sobe e B desce a marcha (teclado: =, [ e ]).");

    // A leva de 31/12/2026 (docs/portwatch-analise-mods-2026-12-31.md): lidos no README e no script de release de cada autor.
    private static readonly Recipe DriveHud = InMods(@"^evail-drivehud-.+\.zip$", "*/files/drivehud.dll", "No carro: F3 abre o menu (controle: segure R3 e aperte a seta para baixo).");
    private static readonly Recipe VicePatch = InMods(@"^VicePatch\.zip$", "VicePatch.dll", "No menu de pausa: Mods e Sair do jogo.");
    // com o VISE instalado, o autor pede o .asi dele (o .dll na "mods" é para quem não tem o VISE; nunca os dois)
    private static readonly Recipe CopBlips = VisePlugin(@"^VI-CopBlips\.asi$", "VI-CopBlips.asi", "Sem tecla: os pontos aparecem no minimapa.");
    private static readonly Recipe RealDeath = VisePlugin(@"^RealDeath-.+-windows-x64\.zip$", "RealDeath.asi", "Ao morrer: segure Backspace para pular (controle: B).");
    // só o "bin" do zip: o Setup.exe que vem junto instala também o VISE, e aqui quem cuida dele é a página
    private static readonly Recipe ExtendedShops = new(@"^ExtendedShops-\d.*\.zip$",
        [new("*/bin/plugins/", Place.Bin, "plugins"), new("*/bin/scripts/", Place.Bin, "scripts")], [(Place.Bin, "plugins/ExtendedShops.asi")],
        "No jogo: Ctrl+M abre o menu (controle: segure R3 e aperte a seta direita).");
    // sem um ViceHook na "mods" (aqui ele vem no VISE), o autor manda pôr a parte da "mods" dele na plugins. O que a pessoa
    // compra (homes.ini e os outros) o mod cria nessa pasta: não está no zip, então fica ao atualizar e ao remover
    private static readonly Recipe ViceLiving = new(@"^ViceLiving\.zip$",
        [new("mods/ViceLiving.asi", Place.Bin, "plugins"), new("mods/ViceLiving/", Place.Bin, "plugins/ViceLiving"),
         new("plugins/", Place.Bin, "plugins"), new("scripts/", Place.Bin, "scripts")],
        [(Place.Bin, "plugins/ViceLiving.asi"), (Place.Bin, "plugins/ViceLivingLink.asi"), (Place.Bin, "scripts/vice_living_phone.luau")],
        "No celular do jogo: os apps ficam na última página (aperte para baixo depois da última linha). Comece pelo Real Estate.");

    /// <summary>A leva mais nova: na página MODS, cada um fica com o selo NOVO até a pessoa abrir os detalhes dele.</summary>
    public static readonly string[] NewBatch = ["vice-living", "extended-shops", "drivehud", "vice-patch", "vi-copblips", "real-death"];

    /// <summary>Os que chamam o ViceHook.dll do VISE: um VISE instalado antes de o launcher trazer esse arquivo precisa ser atualizado.</summary>
    private static readonly string[] ViceHookPlugins = ["saved-outfits", "persistent-makeup", "vice-living"];

    public static readonly Mod[] All =
    [
        new("kerosene", "Kerosene", "ACDevkit", "ACDevkit", "Kerosene", "v",
            "Mod menu do modo história: carros, pedestres, armas, teleportes, clima e hora, noclip, câmera livre e primeira pessoa.", "",
            new(@"^Kerosene-.+-larp\.zip$", [new("bin/xinput1_4.dll", Place.Bin), new("mods/", Place.Mods)],
                [(Place.Bin, "xinput1_4.dll"), (Place.Mods, "ViceHook.dll"), (Place.Mods, "Kerosene.asi")],
                "No jogo: F5 (controle: RB + seta esquerda)."),
            new(@"^Kerosene-.+-victory-darner\.zip$", [new("mods/", Place.Mods)],
                [(Place.Mods, "ViceHook.dll"), (Place.Mods, "Kerosene.asi")],
                "No jogo: F6 (controle: RB + seta esquerda)."),
            ["vise"]),
        // a 3.x é um arquivo só, para o VODKA e os do larp; o autor parou de fazer o do Darner (a receita dele fica só para
        // quem ainda tem o antigo poder conferir e remover)
        new("protagonist-swap", "Protagonist Swap", "Sweet Victory", "Sweet-Victory", "protagonist-swap-mod", "v",
            "Jogue a história com outro personagem no lugar da Lucia ou do Jason, com o rosto, o corpo e as roupas dele.",
            "O download tem uns 800 MB, por causa da voz da Vicki. O save fica com as roupas do personagem escolhido. Antes de remover: no menu dele, volte a Lucia e o Jason para eles mesmos, salve, carregue esse save e salve de novo.",
            InMods(@"^protagonist-swap\.dll$", "protagonist-swap.dll", "No jogo: Page Up (controle: RB + seta direita)."),
            new(@"^ProtagonistSwapMod-.+\.zip$", [new("for-Darner/protagonist-swap.dll", Place.Mods)], [(Place.Mods, "protagonist-swap.dll")],
                "No jogo: F5 (controle: RB + seta direita)."),
            [], Gone: VictoryLike),
        new("vise", "VISE", "Letilav", "letilav0", "VISE", "v",
            "Mod menu e carregador de scripts: carros, objetos, roupas, trocar de personagem, armas diferentes, teleportes e câmera livre.", "",
            Vise, Vise, ["kerosene"]),
        // da leva de 24/12, aqui em cima: o Homem-Aranha é o que o pessoal mais procura (Rafa)
        new(WebShooters.ModId, "WebShooters", "dreddsy", "dreddsy", "GTA-6-Webshooters", "",
            "Vire o Homem-Aranha: lance teias, balance entre os prédios de Vice City e faça acrobacias no ar.",
            "Muda dois arquivos do jogo (anim.rpf e levels.rpf) e guarda os originais, que voltam ao REMOVER. Precisa de 5 GB livres, e a instalação demora alguns minutos. Com ele instalado, a conferência dos arquivos do jogo aponta esses dois como diferentes.",
            Webs, Webs, [], ["vise"]),
        // ---- a leva de 31/12/2026 (aqui em cima enquanto é novidade)
        new("vice-living", "Vice Living", "pictoe", "pictoe", "vice-living", "v",
            "Compre e mobilie casas, monte garagem e negócios e tenha bichos de estimação, tudo pelo celular do jogo.",
            "É um mod grande, com milhares de fotos: a instalação demora. O dinheiro gasto fica no save. O que você compra fica na pasta do mod, com uma cópia por dia em Documentos\\Vice Living\\backup.",
            ViceLiving, null, [], ["vise"]),
        new("extended-shops", "ExtendedShops", "iMex6K", "iMex6K", "ExtendedShops", "v",
            "As lojas do jogo passam a vender as roupas, cabelos, tatuagens e maquiagens das pessoas da rua, e dá para jogar como outra pessoa.",
            "Antes de remover: no menu dele, em Styles, use Remove all styles of the mod com o Jason e com a Lucia, e salve. Guarde uma cópia do save antes de usar.",
            ExtendedShops, null, [], ["vise"]),
        new("drivehud", "DriveHUD", "evaildev", "evaildev", "DriveHUD", "v",
            "Velocímetro em quatro estilos, com a rota do GPS ao lado e setas no mundo.", "", DriveHud, null, []),
        new("vice-patch", "Vice Patch", "HexAbyss", "HexAbyss", "vice-patch", "v",
            "Põe Sair do jogo no menu de pausa, tira os filtros da imagem e esconde o ponteiro do mouse para quem joga no controle.",
            "Ele procura versão nova no GitHub do autor quando o jogo abre, e pergunta antes de instalar.", VicePatch, VicePatch, ["native-quit"]),
        new("vi-copblips", "VI-CopBlips", "IkBrian", "IkBrian", "VI-CopBlips", "v",
            "Mostra os policiais como pontos no minimapa. O ponto fica vermelho quando aquele policial está vendo você.", "", CopBlips, CopBlips, [], ["vise"]),
        new("real-death", "RealDeath", "itzdaimy", "itzdaimy", "RealDeath", "v",
            "Morreu? A ambulância ou o helicóptero vem buscar você e leva para o hospital mais perto.",
            "Precisa do VISE atualizado.", RealDeath, RealDeath, [], ["vise"]),
        new("menyoo", "Menyoo DX12", "joeplenty", "joeplenty", "menyoo-dx12", "v",
            "Mod menu com co-op próprio, o plano B se o Co-op do launcher falhar com vocês. Também tem carros, dinheiro, primeira pessoa e editor de objetos.",
            "Código fechado, do autor: se algo falhar nele, fale com ele na página do mod. Jogue com o MOD MENU do launcher desligado. No co-op, todos precisam do Menyoo, na mesma versão.",
            Menyoo, Menyoo, []),
        new("vimenu", "VImenu", "PEVsufferer", "PEVsufferer", "VImenu", "v",
            "Mod menu: invencível, super pulo, carros, armas, clima, hora e teleportes.", "", VImenu, VImenu, []),
        new("vicecam", "ViceCam", "PEVsufferer", "PEVsufferer", "ViceCam", "v",
            "Câmera livre para fotos e vídeos, e teleporte para onde a câmera está.", "", ViceCam, ViceCam, []),
        new("vicemon", "ViceMon", "PEVsufferer", "PEVsufferer", "ViceMon", "v",
            "Mostra o FPS, o tempo de cada quadro e a memória de vídeo num canto da tela, e grava testes de desempenho.", "", ViceMon, ViceMon, []),
        new("larpfpv", "LarpFPV", "Printathan", "Printathan", "LarpFPV", "v",
            "Pilote um drone FPV pela cidade, com a física e a tela do Betaflight. Dá para usar um rádio de drone de verdade.", "",
            new(@"^LarpFPV-(?!source)(?!.*linux).+\.zip$", [new("Larp/mods/LarpFPV.dll", Place.Mods), new("Larp/mods/LarpFPV/", Place.Mods, "LarpFPV")],
                [(Place.Mods, "LarpFPV.dll"), (Place.Mods, "LarpFPV/libfpv.dll")], "No jogo: F2 decola e volta ao personagem; F4 abre os ajustes do drone."),
            null, ["leonida-fpv"]),
        new("fp-drivecam", "FP DriveCam", "reqlay", "reqlay", "fp-drivecam", "v",
            "Uma câmera de primeira pessoa nova dentro do carro, a DriveCam.", "", DriveCam, DriveCam, []),
        new("spotify-radio", "ViceWave (Spotify Radio)", "Yannam-Builds", "Yannam-Builds", "spotify-radio-kerosene", "v",
            "A música do seu PC toca no rádio do carro, com a capa e o nome da faixa na tela.", "",
            new(@"^ViceWave-.+-Kerosene-Workshop\.zip$", [new("SpotifyRadio.asi", Place.Mods), new("Kerosene/addons/", Place.Mods, "Kerosene/addons")], [(Place.Mods, "SpotifyRadio.asi")],
                "No Kerosene: Addons > ViceWave > Enabled. Depois escolha a Vice Spotify na roda de rádios do carro."),
            null, ["vi-radio"], ["kerosene"]),
        new("flying-cars", "Flying Cars", "iMex6K", "iMex6K", "FlyingCarsGTAVI", "v",
            "Carros que voam como no truque do San Andreas.", "", FlyingCars, FlyingCars, [], ["vise"]),
        new("hvt-contracts", "Nicx HVT Contracts", "ngray1369", "ngray1369", "NicxHVTContracts", "",
            "Contratos de assassino de aluguel no celular: alvos importantes por Leonida, bônus por matar em silêncio ou de longe, reputação e pagamento no banco.",
            "Ele usa os scripts do VISE: depois de atualizar, feche e abra o jogo de novo.", HvtContracts, HvtContracts, [], ["vise"]),
        new("quicksilver", "QuicksilverVI", "ApolloVulpez", "ApolloVulpez", "QuicksilverVI", "v",
            "A supervelocidade do Quicksilver para o Jason e a Lucia: o mundo fica 20 vezes mais lento, e você não.", "", Quicksilver, Quicksilver, [], ["vise"]),
        new("prone-firing", "Prone Firing", "Zyder99", "Zyder99", "worldsmith-prone-firing", "vise-",
            "Deitar no chão e atirar deitado.", "", Prone, Prone, [], ["vise"], Gone: _ => true),
        new("open-all-interiors", "Open All Interiors", "AvixWinner", "AvixWinner", "open-all-interiors", "v",
            "Abre as portas quando você chega perto, libera 733 interiores da história e deixa usar armas dentro deles.",
            "Use um save separado: ele muda o que a história permite.", OpenInteriors, OpenInteriors, [], ["vise"]),
        new("lightbar", "Lightbar", "keiranross", "keiranross", "lightbar", "v",
            "Luzes e sirene de emergência em etapas, no botão da sirene do próprio jogo.", "", Lightbar, Lightbar, ["native-els"], ["vise"]),
        new("vi-radio", "GTA VI Spotify Radio", "c4k3ss", "c4k3ss", "GTA-VI-Spotify-Radio", "v",
            "O seu Spotify vira uma estação de verdade na roda de rádios do carro, com o nome da música e a capa, no volume do jogo.",
            "Ele se atualiza sozinho pelo GitHub do autor quando o jogo abre.",
            ViRadio, ViRadio, ["spotify-radio"]),
        new("local-achievements", "Local-Interactive", "Kindeeer", "Kindeeer", "Local-Interactive", "v",
            "A lista dos 100%, um mapa com GPS até o que falta e as conquistas do jogo, em português. Tudo fica no seu PC.",
            "As fotos dos lugares são um arquivo à parte, de uns 380 MB: baixe o local_achievements.pak na página do mod e ponha na pasta mods.",
            Achievements, Achievements, ["meritline", "sumonoir"]),
        new("modmee", "Modmee Character Editor", "Modmee", "Modmee", "modmee-character-editor", "v",
            "Editor de personagem: corpo, rosto, altura e cabelo do Jason, da Lucia ou de outra pessoa, com personagens salvos.", "",
            Modmee, Modmee, [], ["vise"]),
        // ---- a leva de 18/12/2026
        new("x3gps", "x3GPS", "Alexr03", "Alexr03", "x3GPS", "v",
            "GPS melhor: a rota pode ir pela contramão ou pelo caminho mais curto, e o minimapa ganha zoom.", "",
            X3Gps, null, []),
        new("vi-presence", "VI-Presence", "IkBrian", "IkBrian", "VI-Presence", "v",
            "Mostra no seu Discord a missão, se você está a pé, de carro, de barco ou voando, e as estrelas de procurado.", "",
            ViPresence, ViPresence, []),
        new("bsvi", "BetterSettings VI", "Nagatito", "Nagatito", "bsvi", "v",
            "Papel de parede e toque próprios no celular do jogo, com as suas imagens e músicas.",
            "Ele tem um atualizador próprio dentro do app: se você atualizar por lá, a versão sai da que o launcher conferiu.",
            BetterSettings, null, [], ["vise"]), // a 0.5 virou plugin do VISE; ele mesmo traz as imagens e músicas da mods/BSVI
        new("nofilter", "NoFilter", "keiranross", "keiranross", "nofilter", "v",
            "Tira a vinheta escura e o tom amarelo-esverdeado da imagem do jogo.", "", NoFilter, NoFilter, [], ["vise"]),
        new("sorry-officer", "Sorry Officer", "keiranross", "keiranross", "SorryOfficer", "v",
            "A polícia manda você encostar por excesso de velocidade e por furar o sinal vermelho: pague a multa ou fuja.",
            "A multa sai do dinheiro do jogo (da carteira e depois do banco).", SorryOfficer, SorryOfficer, [], ["vise"]),
        new("gps-hud", "GPS HUD", "garuspl", "garuspl", "gta6-gps-hud", "v",
            "Desenha a rota do GPS em setas brilhantes no asfalto, com placas nas curvas.", "", GpsHud, GpsHud, [], ["vise"]),
        new("native-first-person", "Native First Person", "0xAuro", "0xAuro", "NativeFirstPerson", "v",
            "Liga a câmera de primeira pessoa do próprio jogo, com campo de visão de 70 a 120.",
            "No larp original ele não faz nada (o larp já tem essa câmera). Ao abrir o jogo, ele consulta o GitHub do autor para avisar de versão nova.",
            NativeFirstPerson, NativeFirstPerson, [], ["vise"]),
        new("native-quit", "Native Quit", "0xAuro", "0xAuro", "NativeQuit", "v",
            "Põe \"Sair do jogo\" no menu de pausa, com confirmação.",
            "Ao abrir o jogo, ele consulta o GitHub do autor para avisar de versão nova.", NativeQuit, NativeQuit, [], ["vise"]),
        new("custom-radio", "Custom Radio", "kunaiss", "kunaiss", "GTA-6-Custom-Radio-Station", "v",
            "Uma estação nova na roda de rádios com a sua música: arquivos do PC, YouTube, SoundCloud, Spotify, Plex ou Subsonic.",
            "Na primeira vez que você usa o YouTube, ele baixa o yt-dlp, o Deno e o FFmpeg direto dos sites deles. A senha do Plex ou do Subsonic fica num arquivo de texto na pasta do mod.",
            CustomRadio, CustomRadio, [], ["vise"]),
        new("native-els", "ViceNativeELS", "paulohenriquekavasouza", "paulohenriquekavasouza", "vicenativeels", "v",
            "Controle completo das luzes e da sirene em viaturas, ambulâncias e caminhões de bombeiro, no teclado e no controle.", "",
            NativeEls, NativeEls, ["lightbar"], ["kerosene"]),
        new("vice-unbound", "ViceUnbound", "paulohenriquekavasouza", "paulohenriquekavasouza", "viceunbound", "v",
            "Tira o teto de altitude dos aviões e o limite do mapa.",
            "Muito longe do mapa o jogo pode fechar.", ViceUnbound, ViceUnbound, [], ["kerosene"]),
        new("safe-exit", "SafeExit", "hamzahadu", "hamzahadu", "SafeExit", "v",
            "O Alt+F4 e o X da janela passam a perguntar: salvar e sair, sair sem salvar ou voltar ao jogo.", "",
            SafeExit, null, [], ["kerosene"]),
        new("leonida-fpv", "LeonidaFPV", "0x-denzel", "0x-denzel", "LeonidaFPV", "v",
            "Drone FPV com a física de um controlador de voo de verdade, pontuação de manobras e interface em português.", "",
            LeonidaFpv, LeonidaFpv, ["larpfpv"]),
        // ---- a segunda leva de 18/12/2026
        new("meritline", "Meritline", "iamdopamine", "iamdopamine", "Meritline", "v",
            "Conquistas com avisos no estilo do Xbox ou do PlayStation e uma central de conquistas no menu de pausa.",
            "Ele se atualiza sozinho pelo GitHub do autor depois que o jogo fecha. Mexe fundo no jogo: num port recém-atualizado pode parar de funcionar. Os avisos no estilo de console precisam do WebView2 do Windows.",
            Meritline, null, ["sumonoir", "local-achievements"]),
        new("sumonoir", "SumoNoir Achievements", "Sumo1433", "Sumo1433", "SumoNoir-Achievements", "v",
            "Conquistas com aviso e som, a lista do progresso e a lista dos 100% do jogo, em três visuais.", "",
            SumoNoir, null, ["meritline", "local-achievements"]),
        new("completionist", "CompletionistVI", "bigFloofster", "bigFloofster", "completionistVI", "v",
            "O que falta para os 100%: mais de 4.000 itens em 52 listas, com rota no GPS até o mais perto.", "",
            Completionist, Completionist, [], ["vise"]),
        new("taxi", "Taxi Leonida", "v3ry", "v3ry", "taxi-leonida", "v",
            "Carreira de taxista: pegue passageiros, leve até o destino e suba de nível.",
            "As corridas pagam em dinheiro do jogo, que fica no save.", Taxi, Taxi, [], ["vise"]),
        new("street-scene", "VISE Street Scene", "null-pointer-it", "null-pointer-it", "vise-street-scene", "v",
            "Rachas de rua: desafie outros carros na buzina, aposte, suba de reputação e enfrente o chefe.",
            "As apostas mexem no dinheiro do jogo, e um racha pode deixar você procurado.", StreetScene, StreetScene, [], ["vise"], Gone: _ => true),
        new("quicksave", "Rotating Quicksave", "JiggsNephron", "JiggsNephron", "rotating-quicksave", "v",
            "F6 salva na hora, num rodízio de espaços de save, e dá para ligar um salvamento automático a cada 5 minutos.",
            "Ele grava nos espaços de save da história. Os saves que você já tinha ficam protegidos enquanto protect_existing_saves estiver ligado no quicksave_ring.ini.",
            Quicksave, null, [], Only: port => port == LauncherDoRafa.Larp.VodkaKey),
        new("wheel", "GTA6 Wheel", "kipavy", "kipavy", "gta6-wheel", "v",
            "Volante de verdade no jogo: force feedback, três pedais, câmbio em H e embreagem.",
            "Pouco testado com volantes de verdade: a força do volante pode precisar de ajuste no menu dele.",
            Wheel, null, [], Only: port => port == LauncherDoRafa.Larp.VodkaKey),
        new("no-honor", "No Honor", "noburuboer", "noburuboer", "gta6-no-honor", "v",
            "Trava o perfil criminal do Jason e da Lucia em \"Profissional\", faça o que fizer.",
            "Muda o save para sempre: o perfil continua \"Profissional\" mesmo depois de remover o mod. Use um save separado.",
            NoHonor, NoHonor, [], ["vise"]),
        new("heavy-weight", "Heavy Weight", "sweetbellly", "sweetbellly", "heavy-weight-kerosene", "",
            "Mais dez estágios de peso para o Jason e a Lucia, além dos quatro do jogo, com editor de corpo.", "",
            HeavyWeight, HeavyWeight, [], ["kerosene"]),
        new("district-logos", "Show Me The Logos", "rubidadium", "rubidadium", "show-me-the-logos", "",
            "O logo do bairro aparece toda vez que você entra nele, e não só na primeira.", "", Logos, Logos, [], ["vise"]),
        // ---- a leva de 24/12/2026
        new("helpme", "HelpMe", "keiranross", "keiranross", "HelpMe", "v",
            "Ligue para o 911 pelo celular: polícia, bombeiros, ambulância ou guincho vêm até você e resolvem.", "", HelpMe, HelpMe, [], ["vise"]),
        new("bank-heist", "Bank Heist Mod", "SIEMIPIER", "SIEMIPIER", "Bank-Heist-Mod", "v",
            "Assalte os 8 cofres de banco de Leonida: corte o alarme, apague as câmeras e fure a porta do cofre.",
            "Só a Lucia usa a furadeira. O dinheiro fica no save.", BankHeist, BankHeist, [], ["vise"]),
        new("rent-mod", "Rent Mod", "extralifemike", "extralifemike", "gta6-rent-mod", "v",
            "Compre mais de 500 lojas e casas pelo celular e receba aluguel todo dia do jogo.",
            "As compras mexem no dinheiro do jogo, que fica no save.", Rent, null, [], ["vise"], Only: port => port == LauncherDoRafa.Larp.VodkaKey),
        new("overkill", "Overkill VI", "WinterMeat", "WinterMeat", "OverkillVI", "v",
            "Combate com desmembramento e câmera lenta nos melhores tiros, com ajuste por arma.",
            "Violência gráfica bem forte.", Overkill, Overkill, [], ["vise"]),
        new("saved-outfits", "More Saved Outfits", "Vausito", "Vausito", "more-saved-outfits-and-rename", "v",
            "Até 31 roupas salvas por personagem, em vez de 10, com o nome que você quiser.",
            "As roupas acima da décima só existem com o mod: ao remover, o jogo apaga elas no próximo save.", SavedOutfits, null, [], ["vise"]),
        new("mirror-styles", "Mirror Styles", "Vausito", "Vausito", "mirror-styles", "v",
            "Os cabelos, barbas e maquiagens que você já comprou ficam no espelho de casa, de graça.", "", MirrorStyles, null, [], ["vise"]),
        new("trunk-outfits", "Extended Trunk Outfits", "Vausito", "Vausito", "extended-trunk-outfits", "v",
            "Mais roupas, chapéus, máscaras e óculos no porta-malas do carro.", "", TrunkOutfits, null, [], ["vise"]),
        new("persistent-makeup", "Persistent Makeup", "Vausito", "Vausito", "persistent-makeup", "v",
            "A maquiagem da Lucia não sai mais com água, suor, banho ou sono.", "", Makeup, null, [], ["vise"]),
        new("clerk-shop", "Clerk Shop", "majiclama97531-creator", "majiclama97531-creator", "clerk-shop", "v",
            "Compre tudo da loja de roupas direto com o vendedor, numa lista só.", "", ClerkShop, null, [], ["vise"]),
        new("load-where-saved", "Load Where Saved", "utachiwana", "utachiwana", "gta6-load-where-saved", "v",
            "Carregue o save no mesmo lugar onde salvou, com o carro, as armas, a roupa e o clima.",
            "Volta completo só nos saves feitos depois de instalar o mod.", LoadWhereSaved, null, [], ["vise"], Only: port => port == LauncherDoRafa.Larp.VodkaKey),
        new("manual-gears", "NativeTransmission", "0xAuro", "0xAuro", "NativeTransmission", "v",
            "Câmbio manual de verdade: marchas, embreagem e conta-giros, no controle e no teclado.",
            "Precisa do VISE atualizado. Ao abrir o jogo, ele consulta o GitHub do autor para avisar de versão nova.", ManualGears, ManualGears, [], ["vise"]),
        // o multiplayer do sixm (a página SERVIDORES, Sixm.cs): as duas DLLs do zip dele, soltas na "mods". O sixm_host.dll faz o
        // papel da API de mods que o larp comum não tem; só nos ports do larp (a ponte acha o jogo do jeito do larp: os do VIctory
        // e o Donnie ficam de fora até alguém conferir). Ele mesmo se atualiza pelas releases assinadas do autor (docs/UPDATES.md
        // deles): assim fica no mesmo protocolo dos servidores.
        new(Sixm.ModId, "sixm", Sixm.Author, Sixm.Owner, Sixm.Repo, "p",
            "Multiplayer com servidores: entre nos servidores da página SERVIDORES e jogue com outras pessoas, de carro, a pé e no tiro.",
            "Do autor, ainda em testes: pode fechar o jogo em lugar cheio. Ele se atualiza sozinho pelo site do autor e, depois de uma queda, conta ao próximo servidor onde no código foi (sem nome nem arquivos; \"mod sixm reports off\" no console F9 desliga).",
            new(@"^sixm-mod-p\d+\.zip$", [new("sixm.dll", Place.Mods), new("sixm_host.dll", Place.Mods)],
                [(Place.Mods, "sixm.dll"), (Place.Mods, "sixm_host.dll")],
                "No jogo: F8 abre os servidores e F9 o console. Ou entre pela página SERVIDORES do launcher, com o jogo aberto."),
            null, []),
    ];

    public static readonly string[] Ports =
    [
        Donnie.Key, Larp.AlphaKey, Larp.AlphaAmdKey, Larp.Key, Larp.AmdKey, Larp.IceKey, Larp.DilihKey, Larp.ClancyKey, Larp.VodkaKey, Larp.SherexKey, Larp.RadeonCityKey, Larp.WhiskeyKey, Larp.VodkaContKey, Larp.TequilaKey, Larp.VodkaRdnaKey, Larp.KovakKey,
        Larp.GellhornKey, Larp.Coop4Key, Larp.Sixmoon3Key, MiniVi.Key, Darner.Key, "vamd", JaxeNvidia.Key, "revictory", SandBar.Key, Turing.Key, "sixmoon", Revive.Key,
    ];
    public static bool Supported(string port) => Ports.Contains(port);

    /// <summary>Os ports do VIctory e do sixmoon: a receita do Darner.</summary>
    public static bool VictoryLike(string port) => port is Darner.Key or "vamd" or JaxeNvidia.Key or "revictory" or SandBar.Key or Turing.Key or Donnie.Key or "sixmoon" or Revive.Key;

    /// <summary>Os que entraram depois (sem o Kerosene).</summary>
    private static bool NewPort(string port) => port is not (Larp.Key or Larp.AmdKey or Larp.IceKey or Larp.DilihKey or Darner.Key);

    /// <summary>Os que só carregam as .dll soltas da pasta mods (o load_mods do VIctory NVIDIA e do sixmoon): nada de .asi nem subpasta lá.</summary>
    public static bool DllOnly(string port) => port is Donnie.Key or "sixmoon" or SandBar.Key or Turing.Key;

    /// <summary>O que vai para a pasta mods, o port carrega? Nos DllOnly, só uma .dll solta.</summary>
    private static bool LoadsIn(Recipe recipe, string port)
    {
        var mods = recipe.Steps.Where(s => s.To == Place.Mods);
        if (DllOnly(port)) return mods.All(s => s.Into.Length == 0 && s.From.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        // o ReVIve carrega .dll e .asi, mas só as soltas na pasta mods (nada de subpasta nem pasta inteira do zip)
        if (port == Revive.Key)
            return mods.All(s => s.Into.Length == 0 && (s.From.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || s.From.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)));
        return true;
    }

    /// <summary>
    /// O port para sugerir a quem está num port sem carregador de mods: um com carregador que já está instalado, ou o Donnie
    /// Alpha (o nosso, sobre o larp) da placa da pessoa.
    /// </summary>
    public static string Suggest(IEnumerable<string> installed, bool amd) =>
        installed.FirstOrDefault(Supported) ?? (amd ? Larp.AlphaAmdKey : Larp.AlphaKey);

    /// <summary>Este mod está instalado e ligado neste port?</summary>
    public static bool IsOn(string port, string game, string id)
    {
        try { return FoldersOf(port, game) is { } f && EnabledIds(f).Contains(id); }
        catch { return false; }
    }

    /// <summary>Tem um mod da página ligado neste port? (para os que abrem sem mods: aí a pasta mods volta a valer)</summary>
    public static bool AnyOn(string port, string game)
    {
        try { return FoldersOf(port, game) is { } f && EnabledIds(f).Count > 0; }
        catch { return false; }
    }

    // ------------------------------------------------------------------ as pastas

    /// <summary>As pastas de um port instalado (veja acima).</summary>
    public sealed record Folders(string Bin, string Mods, string Root)
    {
        /// <summary>A pasta do jogo (o WebShooters mexe em arquivos dele).</summary>
        public string? Game { get; init; }
        public string Of(Place p) => p == Place.Bin ? Bin : Mods;
        public string Record => Path.Combine(Root, RecordFile);
    }

    /// <summary>null = o port não está instalado (ou é de um formato em que os mods não entram).</summary>
    public static Folders? FoldersOf(string port, string game) => FindFolders(port, game) is { } f ? f with { Game = game } : null;

    private static Folders? FindFolders(string port, string game)
    {
        if (!Supported(port) || ModMenu.PortDir(port, game) is not { } bin) return null;
        bool Has(string exe) => File.Exists(Path.Combine(bin, exe));
        Folders? InHome(string exe, string home, string root) => Has(exe) ? new Folders(bin, Path.Combine(home, "mods"), root) : null;
        switch (port)
        {
            // os que leem a "mods" da pasta deles (DARNER_HOME, DONNIE_HOME, SIXMOON_HOME, VICTORY_HOME)
            case Darner.Key: return InHome(Darner.ExeName, Darner.Home, Darner.Home);
            case Donnie.Key: return InHome(Donnie.ExeName, Donnie.Home, Donnie.Home);
            case "sixmoon": return InHome("sixmoon.exe", Sixmoon.Home, Sixmoon.Home);
            case SandBar.Key: return InHome(SandBar.ExeName, SandBar.Home, bin);
            case Turing.Key: return InHome(Turing.ExeName, Turing.Home, bin);
            case "revictory": return InHome(ReVictory.ExeName, ReVictory.Home, bin);
            // ReVIve: a "mods" ao lado do revive-runtime.exe
            case Revive.Key: return Has(Revive.RuntimeExe) ? new Folders(bin, Path.Combine(bin, "mods"), bin) : null;
            // jaxe e MiniXS: a "mods" ao lado do .exe
            case "vamd" or JaxeNvidia.Key: return Has("jaxe.exe") ? new Folders(bin, Path.Combine(bin, "mods"), bin) : null;
            case MiniVi.Key: return Has(MiniVi.ExeName) ? new Folders(bin, Path.Combine(bin, "mods"), bin) : null;
        }
        if (!Larp.Is(port) || !Has(Larp.Of(port).ExeFile)) return null;
        // VODKA, Sherex, sixmoon 3 e Gellhorn: o .exe na raiz do pacote, e a "mods" ao lado dele (o sixmoon 3 também lê a de
        // cima e a dele: a loja de mods dele põe em %LOCALAPPDATA%\sixmoon2\mods)
        if (port is Larp.VodkaKey or Larp.SherexKey or Larp.RadeonCityKey or Larp.WhiskeyKey or Larp.VodkaContKey or Larp.TequilaKey or Larp.VodkaRdnaKey or Larp.KovakKey or Larp.Sixmoon3Key or Larp.GellhornKey) return new Folders(bin, Path.Combine(bin, "mods"), bin);
        // larp, Donnie Alpha, Clancy e 4 Players Co-op: a "mods" ao lado da "bin" (a primeira que eles leem; o carregador do
        // Kerosene procura essa)
        if (!Path.GetFileName(bin).Equals("bin", StringComparison.OrdinalIgnoreCase)) return null;
        var root = Path.GetDirectoryName(bin)!;
        return new Folders(bin, Path.Combine(root, "mods"), root);
    }

    // ------------------------------------------------------------------ o que está instalado

    public sealed class FileRecord
    {
        public Place Place { get; set; }
        public string Path { get; set; } = "";
        public string Sha256 { get; set; } = "";
        /// <summary>Já tinha um arquivo com este nome: está ao lado, com o BackupSuffix, e volta ao remover.</summary>
        public bool Replaced { get; set; }
    }

    public sealed class ModRecord
    {
        public string Version { get; set; } = "";
        /// <summary>O nome de um mod importado (os da lista têm o nome no All).</summary>
        public string? Name { get; set; }
        public List<FileRecord> Files { get; set; } = [];
        /// <summary>
        /// Desligado sem remover (SetEnabled): os arquivos dele estão guardados em OffDir, fora de onde o port carrega, e o
        /// que ele tinha trocado voltou para o lugar. LIGAR põe tudo de volta.
        /// </summary>
        public bool Off { get; set; }
    }

    public static Dictionary<string, ModRecord> Installed(Folders f)
    {
        try
        {
            return File.Exists(f.Record) ? JsonSerializer.Deserialize<Dictionary<string, ModRecord>>(File.ReadAllText(f.Record)) ?? [] : [];
        }
        catch (JsonException) { return []; }
    }

    /// <summary>
    /// A lista a cada arquivo mexido, para saber desfazer se parar no meio. Num mod de milhares de arquivos (as fotos do Vice
    /// Living) ela tem megabytes, e gravar a cada um levaria minutos: aí vai de 200 em 200.
    /// </summary>
    private static void SaveStep(Folders f, Dictionary<string, ModRecord> all, int count)
    {
        if (count < 200 || count % 200 == 0) Save(f, all);
    }

    private static void Save(Folders f, Dictionary<string, ModRecord> all)
    {
        if (all.Count == 0) { File.Delete(f.Record); return; }
        Directory.CreateDirectory(f.Root);
        File.WriteAllText(f.Record + ".tmp", JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(f.Record + ".tmp", f.Record, overwrite: true);
    }

    /// <summary>Os mods instalados e ligados (os desligados ficam de fora): o que o port carrega no próximo JOGAR.</summary>
    public static List<string> EnabledIds(Folders f) => Installed(f).Where(m => !m.Value.Off).Select(m => m.Key).ToList();

    /// <summary>Os arquivos principais estão no lugar? Um antivírus pode ter tirado, ou o port foi reinstalado.</summary>
    public static bool Complete(Mod mod, string port, Folders f) =>
        mod.For(port).Needs.All(n => Alternatives(n.Path).Any(p => File.Exists(Path.Combine(f.Of(n.Place), p))));

    /// <summary>Um arquivo que precisa estar lá pode ter mais de um nome, separados por "|" (vale qualquer um).</summary>
    public static string[] Alternatives(string path) => path.Split('|');

    /// <summary>Os mods que ligam com este port agora (para dizer, quando o jogo cai, que pode ser um deles).</summary>
    public static List<Mod> Active(string port, string? game)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(game) || FoldersOf(port, game) is not { } f) return [];
            var have = Installed(f);
            return All.Where(m => m.On(port) && have.TryGetValue(m.Id, out var r) && !r.Off && Complete(m, port, f))
                .Concat(have.Where(h => IsImported(h.Key) && !h.Value.Off).Select(h => Imported(h.Key, h.Value))).ToList();
        }
        catch { return []; }
    }

    // ------------------------------------------------------------------ baixar e instalar

    /// <summary>A versão mais nova do mod para este port, pela página do GitHub (sem gastar a cota da API). null = sem internet, ou a release veio sem o arquivo.</summary>
    public static async Task<(string Tag, ReleaseAsset Asset)?> LatestAsync(Mod mod, string port, CancellationToken ct)
    {
        if (mod.Id == Sixm.ModId) return await Sixm.LatestAsync(ct); // saiu do GitHub: o site do autor
        var recipe = mod.For(port);
        if (await (recipe.Source ? GitHub.SourceFromPagesAsync(mod.Owner, mod.Repo, mod.TagPrefix, ct) : GitHub.LatestFromPagesAsync(mod.Owner, mod.Repo, mod.TagPrefix, ct)) is not { } rel) return null;
        var asset = rel.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, recipe.Asset, RegexOptions.IgnoreCase));
        return asset is null ? null : (rel.Tag, asset);
    }

    public static async Task<string> DownloadAndInstallAsync(Mod mod, string port, Folders f, IProgress<(long done, long total)>? progress, CancellationToken ct, Action<string>? status = null)
    {
        var (tag, asset) = await LatestAsync(mod, port, ct) ?? throw new IOException(mod.Id == Sixm.ModId ? Tr.F("Não deu para baixar o {0} do site do autor agora. Tente de novo daqui a pouco.", mod.Name) : Tr.F("Não deu para achar o {0} no GitHub do autor. Confira a internet e tente de novo.", mod.Name));
        // sem o SHA-256 do GitHub não há como saber se o arquivo chegou como o autor publicou
        if (asset.Sha256 is not { Length: 64 } && !mod.For(port).Source) throw new IOException(Tr.F("O GitHub não informou a assinatura (SHA-256) do {0}: não instalei. Tente mais tarde.", mod.Name));
        var webs = mod.Id == WebShooters.ModId;
        if (webs && !WebShooters.Applied(f.Game ?? "", asset.Sha256!) && WebShooters.Refusal(f.Game ?? "") is { } why) throw new IOException(why);
        Directory.CreateDirectory(GitHub.PartialDir);
        var zip = Path.Combine(GitHub.PartialDir, asset.Name);
        try
        {
            await GitHub.DownloadAsync(asset, zip, progress, ct);
            await Task.Run(() => Install(mod, port, f, zip, tag), ct);
            if (webs)
            {
                status?.Invoke(Tr.T("Pondo as animações e as teias nos arquivos do jogo. Demora alguns minutos: não feche o launcher."));
                try { await WebShooters.ApplyAsync(zip, f.Game!, asset.Sha256!, ct); }
                catch { Remove(mod, f, updating: true); throw; } // o ApplyAsync já devolveu os arquivos do jogo
            }
            return tag;
        }
        finally { try { File.Delete(zip); } catch { /* fica para a limpeza */ } }
    }

    /// <summary>
    /// Instala (ou atualiza) a partir do zip. Primeiro extrai tudo numa pasta ao lado e confere; só então troca os arquivos.
    /// Se algo falhar no meio da troca, tira o que pôs e devolve o que havia: nunca fica um mod pela metade.
    /// </summary>
    public static void Install(Mod mod, string port, Folders f, string zipPath, string version)
    {
        var recipe = mod.For(port);
        var all = Installed(f);
        foreach (var other in All.Where(m => mod.Conflicts.Contains(m.Id) && all.TryGetValue(m.Id, out var o) && !o.Off)) // desligado não atrapalha
            throw new InvalidOperationException(Tr.F("O {0} e o {1} não funcionam juntos. Remova o {1} antes.", mod.Name, other.Name));
        foreach (var need in All.Where(m => mod.Needs.Contains(m.Id) && !(all.TryGetValue(m.Id, out var n) && !n.Off && Complete(m, port, f))))
            throw new InvalidOperationException(Tr.F("O {0} precisa do {1}: instale o {1} antes.", mod.Name, need.Name));

        if (ViceHookPlugins.Contains(mod.Id) && !File.Exists(Path.Combine(f.Bin, "ViceHook.dll")))
            throw new InvalidOperationException(Tr.F("O {0} precisa do VISE mais novo: clique em ATUALIZAR (ou INSTALAR DE NOVO) no VISE antes.", mod.Name));

        Directory.CreateDirectory(f.Root);
        var staging = Path.Combine(f.Root, ".ldr-mods-" + Guid.NewGuid().ToString("N"));
        try
        {
            var plan = new List<(Place Place, string Path, string Temp)>();
            using (var zip = OpenPackage(zipPath))
                foreach (var (place, path, entry) in Plan(zip, recipe.Steps))
                {
                    var temp = Path.Combine(staging, plan.Count.ToString());
                    Directory.CreateDirectory(staging);
                    entry.ExtractToFile(temp);
                    plan.Add((place, path, temp));
                }
            // o instalador do VISE cria este .ini: sem ele, o Insert (que abre o menu do VISE) também recarregaria os plugins
            if (mod.Id == "vise" && plan.Any(p => p.Path == "ViceHook.dll"))
            {
                var ini = Path.Combine(staging, plan.Count.ToString());
                File.WriteAllText(ini, "[keys]\r\nreload_key=145\r\n");
                plan.Add((Place.Bin, "ViceHook.ini", ini));
            }
            foreach (var need in recipe.Needs)
                if (!plan.Any(p => p.Place == need.Place && Alternatives(need.Path).Any(a => p.Path.Equals(a, StringComparison.OrdinalIgnoreCase))))
                    throw new InvalidDataException(Tr.F("O pacote do {0} mudou de formato (faltou {1}): não instalei nada.", mod.Name, Alternatives(need.Path)[0]));

            if (all.ContainsKey(mod.Id)) Remove(mod, f, updating: true); // atualização: sai a versão velha (as configurações mexidas ficam)
            all = Installed(f);
            var record = new ModRecord { Version = version, Name = IsImported(mod.Id) ? mod.Name : null };
            all[mod.Id] = record;
            try
            {
                foreach (var (place, path, temp) in plan)
                {
                    var dest = Path.Combine(f.Of(place), path);
                    var sha = Sha(temp);
                    var replaced = false;
                    if (File.Exists(dest))
                    {
                        if (IsConfig(path)) continue; // a configuração da pessoa fica
                        // um arquivo de outro mod desta lista: só um pode ter esse nome
                        if (all.Any(m => m.Key != mod.Id && !m.Value.Off && m.Value.Files.Any(x => x.Place == place && x.Path.Equals(path, StringComparison.OrdinalIgnoreCase))))
                            throw new InvalidOperationException(Tr.F("Outro mod instalado já usa o arquivo {0}. Remova ele antes.", path));
                        if (Sha(dest) != sha)
                        {
                            if (File.Exists(dest + BackupSuffix)) File.Delete(dest);
                            else File.Move(dest, dest + BackupSuffix);
                        }
                        replaced = File.Exists(dest + BackupSuffix);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    // anota antes de escrever: se falhar no meio, o Remove sabe desfazer
                    record.Files.Add(new FileRecord { Place = place, Path = path, Sha256 = sha, Replaced = replaced });
                    SaveStep(f, all, record.Files.Count);
                    File.Move(temp, dest, overwrite: true);
                }
                Save(f, all);
                if (!Complete(mod, port, f))
                    throw new IOException(Tr.F("Os arquivos do {0} sumiram logo depois de instalar: o antivírus deve ter tirado. O mod não foi instalado.", mod.Name));
            }
            catch
            {
                Save(f, all); // o Remove lê a lista do disco
                Remove(mod, f, updating: true); // tira o que entrou pela metade, mesmo com mods que usam este instalados
                throw;
            }
        }
        finally { try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { /* só temporários */ } }
    }

    /// <summary>Tira todos os mods do port: os importados e os que dependem de outro primeiro.</summary>
    public static void RemoveAll(Folders f)
    {
        foreach (var (id, record) in Installed(f).Where(h => IsImported(h.Key)).ToList())
            try { Remove(Imported(id, record), f); } catch { /* o resto sai com a pasta */ }
        foreach (var mod in All.OrderBy(m => m.Needs.Length == 0))
            try { Remove(mod, f); } catch { /* o resto sai com a pasta */ }
    }

    /// <summary>Tira os arquivos do mod e devolve os que ele tinha trocado. O que o mod criou jogando (as configurações dele) fica.</summary>
    public static void Remove(Mod mod, Folders f) => Remove(mod, f, updating: false);

    /// <summary>
    /// <paramref name="updating"/>: a versão velha saindo para a nova entrar (Install). Aí os mods que usam este (os do VISE)
    /// não impedem: antes, atualizar o VISE com um deles instalado parava em "remova o ... antes".
    /// </summary>
    private static void Remove(Mod mod, Folders f, bool updating)
    {
        var all = Installed(f);
        if (!all.TryGetValue(mod.Id, out var record)) return;
        if (!updating && All.FirstOrDefault(m => m.Needs.Contains(mod.Id) && all.ContainsKey(m.Id)) is { } user)
            throw new InvalidOperationException(Tr.F("O {0} usa o {1}: remova o {0} antes.", user.Name, mod.Name));
        // os arquivos do jogo primeiro: se estiverem em uso, o mod continua anotado e dá para tentar de novo
        if (!updating && mod.Id == WebShooters.ModId && f.Game is { } game && !Ports.Any(p => FoldersOf(p, game) is { } o && o.Record != f.Record && Installed(o).ContainsKey(mod.Id)))
            WebShooters.Restore(game);
        var roots = new[] { f.Bin, f.Mods, f.Root }.Select(d => Path.GetFullPath(d).TrimEnd('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // da frente para trás, gravando a cada um: se um arquivo estiver preso, o que falta continua anotado
        foreach (var file in record.Files.ToList())
        {
            SaveStep(f, all, record.Files.Count);
            var dest = Inside(f.Of(file.Place), file.Path);
            // desligado: os arquivos dele estão guardados, e o que está no lugar é o que havia antes (não é do mod)
            if (record.Off)
            {
                if (StashOf(f, mod.Id, file) is { } stash && File.Exists(stash)) File.Delete(stash);
            }
            else if (dest is not null)
            {
                var exists = File.Exists(dest);
                var changed = exists && IsConfig(file.Path) && Sha(dest) != file.Sha256;
                if (exists && !changed) File.Delete(dest);
                if (file.Replaced && File.Exists(dest + BackupSuffix) && !File.Exists(dest)) File.Move(dest + BackupSuffix, dest);
                // as pastas que ficaram vazias, sem passar das do port
                for (var d = Path.GetDirectoryName(dest); d is not null && !roots.Contains(d.TrimEnd('\\', '/')) && Directory.Exists(d)
                     && !Directory.EnumerateFileSystemEntries(d).Any(); d = Path.GetDirectoryName(d)) Directory.Delete(d);
            }
            record.Files.Remove(file);
        }
        all.Remove(mod.Id);
        Save(f, all);
        try { if (Directory.Exists(StashDir(f, mod.Id))) Directory.Delete(StashDir(f, mod.Id), true); } catch (IOException) { /* sobra uma pasta vazia */ }
    }

    // ------------------------------------------------------------------ desligar sem remover

    /// <summary>Onde ficam os arquivos dos mods desligados: dentro da pasta do port, fora de onde ele procura mods.</summary>
    public const string OffDir = ".ldr-mods-desligados";

    private static string StashDir(Folders f, string id) =>
        Path.Combine(f.Root, OffDir, string.Concat(id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_')));

    private static string? StashOf(Folders f, string id, FileRecord file) => Inside(Path.Combine(StashDir(f, id), file.Place.ToString()), file.Path);

    /// <summary>
    /// Liga ou desliga um mod instalado sem baixar nem apagar nada. Desligar guarda os arquivos dele em OffDir e devolve o
    /// que ele tinha trocado; os mods que precisam dele são desligados junto. Ligar põe de volta (ligando antes os de que
    /// ele precisa) e recusa se um mod que não funciona junto está ligado. As configurações (.ini) ficam onde estão.
    /// Pode repetir: se parar no meio (um arquivo preso), chamar de novo termina.
    /// </summary>
    public static void SetEnabled(string id, Folders f, bool on)
    {
        var all = Installed(f);
        if (!all.TryGetValue(id, out var record)) return;
        var mod = All.FirstOrDefault(m => m.Id == id);
        var name = mod?.Name ?? record.Name ?? id;
        if (!on)
        {
            foreach (var user in All.Where(m => m.Needs.Contains(id) && all.TryGetValue(m.Id, out var u) && !u.Off)) SetEnabled(user.Id, f, false);
            all = Installed(f);
            record = all[id];
            record.Off = true; // anota antes de mexer: se parar no meio, o estado é "desligado" e o LIGAR devolve o que saiu
            Save(f, all);
            foreach (var file in record.Files)
            {
                if (IsConfig(file.Path) || Inside(f.Of(file.Place), file.Path) is not { } dest || StashOf(f, id, file) is not { } stash) continue;
                if (File.Exists(stash)) continue; // já guardado numa vez anterior
                if (File.Exists(dest))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(stash)!);
                    File.Move(dest, stash);
                }
                if (file.Replaced && File.Exists(dest + BackupSuffix) && !File.Exists(dest)) File.Move(dest + BackupSuffix, dest);
            }
            return;
        }
        foreach (var other in All.Where(m => m.Id != id && ((mod?.Conflicts.Contains(m.Id) ?? false) || m.Conflicts.Contains(id)) && all.TryGetValue(m.Id, out var o) && !o.Off))
            throw new InvalidOperationException(Tr.F("O {0} e o {1} não funcionam juntos. Desligue o {1} antes.", name, other.Name));
        foreach (var need in All.Where(m => mod is not null && mod.Needs.Contains(m.Id)))
        {
            if (!all.ContainsKey(need.Id)) throw new InvalidOperationException(Tr.F("O {0} precisa do {1}: instale o {1} antes.", name, need.Name));
            SetEnabled(need.Id, f, true);
        }
        all = Installed(f);
        record = all[id];
        foreach (var file in record.Files)
            if (all.Any(m => m.Key != id && !m.Value.Off && m.Value.Files.Any(x => x.Place == file.Place && x.Path.Equals(file.Path, StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException(Tr.F("Outro mod ligado já usa o arquivo {0}. Desligue ele antes.", file.Path));
        foreach (var file in record.Files)
        {
            if (Inside(f.Of(file.Place), file.Path) is not { } dest || StashOf(f, id, file) is not { } stash || !File.Exists(stash)) continue;
            if (File.Exists(dest) && Sha(dest) != Sha(stash))
            {
                if (File.Exists(dest + BackupSuffix)) File.Delete(dest);
                else File.Move(dest, dest + BackupSuffix);
            }
            var replaced = File.Exists(dest + BackupSuffix);
            if (replaced != file.Replaced) { file.Replaced = replaced; Save(f, all); }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Move(stash, dest, overwrite: true);
        }
        record.Off = false;
        Save(f, all);
        try { if (Directory.Exists(StashDir(f, id))) Directory.Delete(StashDir(f, id), true); } catch (IOException) { /* sobra uma pasta vazia */ }
    }

    /// <summary>
    /// Deixa ligados só os mods da lista (um perfil): primeiro desliga os que estão fora dela, depois liga os dela. Um mod
    /// da lista que não está mais instalado é ignorado. Devolve os que ficaram ligados.
    /// </summary>
    public static List<string> ApplySet(Folders f, IEnumerable<string> onIds)
    {
        var want = onIds.ToHashSet(StringComparer.Ordinal);
        foreach (var id in Installed(f).Where(m => !m.Value.Off && !want.Contains(m.Key)).Select(m => m.Key).ToList()) SetEnabled(id, f, false);
        foreach (var id in Installed(f).Where(m => m.Value.Off && want.Contains(m.Key)).Select(m => m.Key).ToList()) SetEnabled(id, f, true);
        return EnabledIds(f);
    }

    // ------------------------------------------------------------------ importar um mod de um arquivo

    public const string ImportPrefix = "import:";
    public static bool IsImported(string id) => id.StartsWith(ImportPrefix, StringComparison.Ordinal);

    /// <summary>O mod importado, para remover (ele não está no All).</summary>
    public static Mod Imported(string id, ModRecord record)
    {
        var none = new Recipe("", [], [], "");
        return new Mod(id, record.Name ?? id[ImportPrefix.Length..], "", "", "", "", "", "", none, none, []);
    }

    /// <summary>Os arquivos que o launcher aceita importar: um zip, ou o mod solto.</summary>
    public static readonly string[] ImportTypes = ["*.zip", "*.dll", "*.asi", "*.luau"];

    /// <summary>As DLLs que o port carrega da pasta dele (de um carregador de mods, como as do VISE e do Kerosene): vão ao lado do .exe.</summary>
    private static readonly string[] ProxyNames = ["xinput1_4.dll", "dxgi.dll", "winmm.dll", "version.dll", "dinput8.dll", "d3d11.dll"];

    /// <summary>
    /// Para onde vai cada arquivo de um mod importado, pelos formatos de sempre (os mesmos que os autores mandam copiar à mão):
    /// bin\... ao lado do .exe; mods\... e Larp\mods\... na pasta mods; plugins\ e scripts\ na pasta do VISE (bin); um .asi ou .dll
    /// solto na pasta mods (ou ao lado do .exe, se for o nome de uma DLL do Windows que os carregadores usam); um .luau solto em
    /// scripts. Leia-me, licenças, código-fonte e programas (.exe, .cmd, .ps1) ficam de fora: o launcher não roda nada do mod.
    /// </summary>
    public static Recipe ImportRecipe(string file)
    {
        using var zip = OpenPackage(file);
        var names = zip.Entries.Where(e => !e.FullName.EndsWith('/') && !e.FullName.EndsWith('\\')).Select(e => e.FullName.Replace('\\', '/')).ToList();
        // uma pasta de fora com tudo dentro ("Mod-1.0/..."): sai do caminho
        var outer = names.Select(n => n.Split('/')).All(p => p.Length > 1) && names.Select(n => n.Split('/')[0]).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
            ? names[0].Split('/')[0] + "/" : "";
        var steps = new List<Step>();
        foreach (var name in names)
        {
            var rel = name[outer.Length..];
            var low = rel.ToLowerInvariant();
            var ext = Path.GetExtension(low);
            if (ext is ".exe" or ".cmd" or ".bat" or ".ps1" or ".md" or ".pdf" or ".png" or ".jpg" || low.StartsWith("source/") || low.StartsWith("src/")
                || low.StartsWith("licenses/") || (!rel.Contains('/') && ext is ".txt" && !low.Contains("ini"))) continue;
            (Place, string)? to = low switch
            {
                _ when low.StartsWith("larp/mods/") => (Place.Mods, rel["larp/mods/".Length..]),
                _ when low.StartsWith("mods/") => (Place.Mods, rel["mods/".Length..]),
                _ when low.StartsWith("bin/") => (Place.Bin, rel["bin/".Length..]),
                _ when low.StartsWith("plugins/") || low.StartsWith("scripts/") || low.StartsWith("profiles/") => (Place.Bin, rel),
                _ when !rel.Contains('/') && ext == ".luau" => (Place.Bin, "scripts/" + rel),
                _ when !rel.Contains('/') && ProxyNames.Contains(low) => (Place.Bin, rel),
                _ when !rel.Contains('/') && ext is ".asi" or ".dll" or ".ini" or ".toml" or ".json" => (Place.Mods, rel),
                _ => null,
            };
            if (to is not var (place, path)) continue;
            var dir = path.Contains('/') ? path[..path.LastIndexOf('/')] : "";
            steps.Add(new Step(name, place, dir));
        }
        var needs = steps.Where(s => Path.GetExtension(s.From).ToLowerInvariant() is ".asi" or ".dll" or ".luau")
            .Select(s => (s.To, (s.Into.Length > 0 ? s.Into + "/" : "") + s.From[(s.From.LastIndexOf('/') + 1)..])).ToArray();
        if (needs.Length == 0)
            throw new InvalidDataException(Tr.T("Não achei nenhum mod nesse arquivo (um .asi, .dll ou .luau). Se o mod tem um instalador, siga as instruções do autor."));
        return new Recipe("", steps.ToArray(), needs, "");
    }

    /// <summary>Importa um mod de um arquivo do PC. Devolve o nome com que ficou anotado.</summary>
    public static string Import(string port, Folders f, string file)
    {
        var recipe = ImportRecipe(file);
        var name = Path.GetFileNameWithoutExtension(file);
        // nos que só carregam .dll soltas da pasta mods, um .asi (ou uma DLL numa subpasta) lá não ligaria
        if (DllOnly(port) && recipe.Needs.Any(n => n.Place == Place.Mods && (n.Path.Contains('/') || !n.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException(Tr.T("Este port só carrega as .dll soltas da pasta mods: um .asi não liga nele. Instale este mod num port do larp (Donnie Alpha, larp, Clancy...)."));
        var id = ImportPrefix + name.ToLowerInvariant();
        var mod = new Mod(id, name, "", "", "", "", "", "", recipe, recipe, []);
        Install(mod, port, f, file, Tr.T("importado"));
        return name;
    }

    /// <summary>Um zip, ou um arquivo solto (um .luau, uma .dll) como se fosse um zip com ele só.</summary>
    private static ZipArchive OpenPackage(string path)
    {
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return ZipFile.OpenRead(path);
        var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true)) zip.CreateEntryFromFile(path, Path.GetFileName(path));
        memory.Position = 0;
        return new ZipArchive(memory, ZipArchiveMode.Read);
    }

    /// <summary>Um arquivo de configuração, que a pessoa pode ter mexido.</summary>
    /// <summary>O que a pessoa mexe e fica ao atualizar e ao remover: os .ini, a lista de links do Custom Radio e os ajustes do Taxi Leonida.</summary>
    private static bool IsConfig(string path) => path.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)
        || path.Equals("plugins/ViceLiving/models-own.txt", StringComparison.OrdinalIgnoreCase)
        || path.Equals("plugins/gta6-custom-radio/youtube.txt", StringComparison.OrdinalIgnoreCase)
        || path.Equals("plugins/saved_outfits.txt", StringComparison.OrdinalIgnoreCase)
        || path.Equals("plugins/trunk_outfits.txt", StringComparison.OrdinalIgnoreCase)
        || path.Equals("plugins/clerk_shop_racks.txt", StringComparison.OrdinalIgnoreCase) // as lojas que ele já aprendeu
        || path.Equals("scripts/.data/taxi-leonida-service.json", StringComparison.OrdinalIgnoreCase);

    /// <summary>O caminho dentro da pasta; null se sair dela.</summary>
    private static string? Inside(string dir, string path)
    {
        var root = Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, path));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    /// <summary>Os arquivos do zip que cada passo leva, e para onde. "*/" no começo é a pasta de fora do zip, com qualquer nome.</summary>
    private static IEnumerable<(Place Place, string Path, ZipArchiveEntry Entry)> Plan(ZipArchive zip, Step[] steps)
    {
        foreach (var step in steps)
            foreach (var e in zip.Entries)
            {
                if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) continue;
                var name = e.FullName.Replace('\\', '/'); // o zip do Protagonist Swap vem com barras do Windows
                var from = step.From;
                if (from.StartsWith("*/", StringComparison.Ordinal))
                {
                    var slash = name.IndexOf('/');
                    if (slash < 0) continue;
                    name = name[(slash + 1)..];
                    from = from[2..];
                }
                string rel;
                if (from.EndsWith('/'))
                {
                    if (!name.StartsWith(from, StringComparison.OrdinalIgnoreCase)) continue;
                    rel = name[from.Length..];
                }
                else
                {
                    if (!name.Equals(from, StringComparison.OrdinalIgnoreCase)) continue;
                    rel = name[(name.LastIndexOf('/') + 1)..];
                }
                if (rel.Split('/').Any(p => p is "" or "." or "..") || rel.Contains(':')) throw new InvalidDataException(e.FullName);
                yield return (step.To, step.Into.Length > 0 ? step.Into + "/" + rel : rel, e);
            }
    }

    private static string Sha(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }
}
