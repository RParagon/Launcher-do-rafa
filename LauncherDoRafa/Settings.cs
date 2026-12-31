using System.Text.Json;

namespace LauncherDoRafa;

public sealed class InstallRecord
{
    public string Tag { get; set; } = "";
    /// <summary>Executável instalado, relativo à pasta do jogo.</summary>
    public string Exe { get; set; } = "";
    /// <summary>Tamanho do arquivo baixado (para detectar se foi trocado/corrompido).</summary>
    public long Size { get; set; }
    /// <summary>A versão que estava antes desta (para o VOLTAR PARA A ANTERIOR). Vazio = primeira instalação.</summary>
    public string Previous { get; set; } = "";
    /// <summary>Quando esta versão foi instalada (a queda logo depois de trocar oferece voltar).</summary>
    public DateTime? When { get; set; }
    /// <summary>Nome e SHA-256 do arquivo baixado, e se veio do backup: para notar quando o autor troca o arquivo sem mudar a versão.</summary>
    public string Asset { get; set; } = "";
    public string Sha { get; set; } = "";
    public bool Mirror { get; set; }

    /// <summary>
    /// O autor publicou outro arquivo com o mesmo número de versão? Só compara com o que foi baixado do mesmo lugar
    /// (origem ou backup) e com o mesmo nome; instalações de antes de o launcher guardar o nome não avisam.
    /// </summary>
    public bool SwappedBy(ReleaseInfo latest)
    {
        if (Tag != latest.Tag || Asset.Length == 0 || Asset != latest.Asset.Name || Mirror != latest.FromMirror) return false;
        if (Sha.Length > 0 && latest.Asset.Sha256 is { Length: > 0 } sha) return !Sha.Equals(sha, StringComparison.OrdinalIgnoreCase);
        return Size > 0 && latest.Asset.Size > 0 && Size != latest.Asset.Size;
    }
}

/// <summary>Uma partida, guardada só no PC (SUA ÚLTIMA PARTIDA e a comparação entre versões).</summary>
public sealed class SessionLog
{
    public string Port { get; set; } = "";
    public string Version { get; set; } = "";
    public DateTime When { get; set; }
    public double Minutes { get; set; }
    /// <summary>FPS médio e o mínimo típico (os 10% piores) em jogo; null = não deu para medir.</summary>
    public double? Avg { get; set; }
    public double? Low { get; set; }
    /// <summary>"ok", "caiu" ou "nao_abriu".</summary>
    public string Result { get; set; } = "ok";
    /// <summary>O jogo gravou algum save durante a partida? null = partida antiga, ou não deu para saber (sem pasta de saves).</summary>
    public bool? Saved { get; set; }
    public string? Known { get; set; }
    /// <summary>
    /// A mediana, o 1% das piores leituras e o menor FPS mantido por ~8 s, sem os 2 minutos de aquecimento
    /// (SessionMeasure); null = partida antiga ou curta demais.
    /// </summary>
    public double? Median { get; set; }
    public double? P1 { get; set; }
    public double? Hold { get; set; }
    /// <summary>A chave das configurações da partida (SessionMeasure.ConfigKey); "" = tudo no padrão, null = partida antiga.</summary>
    public string? CfgKey { get; set; }
    /// <summary>O pico de RAM e de memória de vídeo do jogo (GB); null = não medido.</summary>
    public double? RamGb { get; set; }
    public double? VramGb { get; set; }
    /// <summary>Quanto a placa trabalhou (0 a 100) e o que limitou o FPS (FpsLimit: "gpu", "cpu", "vram"...); null = nada.</summary>
    public double? GpuBusy { get; set; }
    public string? Limit { get; set; }
}

/// <summary>Um perfil de mods: quais ficam ligados (os outros instalados ficam desligados, sem remover).</summary>
public sealed class ModProfile
{
    public string Name { get; set; } = "";
    public List<string> On { get; set; } = [];
}

public sealed class TorrentFileRecord
{
    /// <summary>Relativo à pasta do jogo.</summary>
    public string Path { get; set; } = "";
    public long Size { get; set; }
}

/// <summary>Um torrent da pasta Extras que começou (ou terminou) de baixar.</summary>
public sealed class TorrentRecord
{
    public string Name { get; set; } = "";
    /// <summary>Pasta escolhida para salvar.</summary>
    public string SavePath { get; set; } = "";
    public bool Complete { get; set; }
    /// <summary>Relativos à SavePath (preenchido quando termina).</summary>
    public List<TorrentFileRecord> Files { get; set; } = [];
}

public sealed class PreloadRecord
{
    /// <summary>Versão do Victory (tag) com que os shaders foram pré-compilados.</summary>
    public string Tag { get; set; } = "";
    public DateTimeOffset When { get; set; }
    public long Shaders { get; set; }
    /// <summary>Placa e driver de vídeo da pré-compilação (GpuInfo.Current). Vazio nas feitas antes deste campo.</summary>
    public string Gpu { get; set; } = "";
    /// <summary>
    /// Os shaders foram feitos, mas ainda não tinha pipelines anotados para montar (nunca jogou por este port, ou por esta
    /// versão): os pipelines vêm depois de jogar. Não força o preparar antes de cada JOGAR por isso.
    /// </summary>
    public bool PipelinesPending { get; set; }
}

/// <summary>Preferências de cada usuário, salvas em %APPDATA%\LauncherDoRafa\settings.json (migra do VictoryLauncher antigo).</summary>
public sealed class Settings
{
    /// <summary>Headless previews use disposable preferences and never read/write the user's settings.</summary>
    public static bool PreviewMode { get; set; }
    public string GamePath { get; set; } = "";
    public Dictionary<string, InstallRecord> Installed { get; set; } = new();
    /// <summary>"nvidia" (Victory NVIDIA), "amd" (RAZDA4A XEN) ou "sixmoon". Vazio = ainda não escolheu (o launcher sugere pela placa).</summary>
    public string Gpu { get; set; } = "";
    /// <summary>RAZDA4A XEN instalado em cada pasta do jogo (separado do Victory: os dois podem estar na mesma pasta).</summary>
    public Dictionary<string, InstallRecord> InstalledAmd { get; set; } = new();
    /// <summary>sixmoon instalado em cada pasta do jogo (fica em &lt;pasta do jogo&gt;\sixmoon).</summary>
    public Dictionary<string, InstallRecord> InstalledSixmoon { get; set; } = new();
    /// <summary>Donnie instalado em cada pasta do jogo (fica em &lt;pasta do jogo&gt;\donnie).</summary>
    public Dictionary<string, InstallRecord> InstalledDonnie { get; set; } = new();
    /// <summary>O Donnie AMD (Donnie.AmdKey) instalado em cada pasta do jogo.</summary>
    public Dictionary<string, InstallRecord> InstalledDonnieAmd { get; set; } = new();
    /// <summary>Darner instalado em cada pasta do jogo (fica em &lt;pasta do jogo&gt;\darner).</summary>
    public Dictionary<string, InstallRecord> InstalledDarner { get; set; } = new();
    /// <summary>cool_fox instalado em cada pasta do jogo (fica em &lt;pasta do jogo&gt;\cool_fox).</summary>
    public Dictionary<string, InstallRecord> InstalledCoolFox { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledFoxhound { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledVamd { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledMandy { get; set; } = new();
    /// <summary>jaxe NVIDIA (JaxeNvidia.Key) instalado em cada pasta do jogo (fica em &lt;pasta do jogo&gt;\jaxe-nvidia).</summary>
    public Dictionary<string, InstallRecord> InstalledJaxeNv { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledScarlett { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledReVictory { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledOldWolf { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledBelobug { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledRevive { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledBogdy { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledLarp { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledLarpAmd { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledLarpIce { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledLarpDilih { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledVodka { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledClancy { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledGellhorn { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledSherex { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledWhiskey { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledVodkaCont { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledTequila { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledVodkaRdna { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledKovak { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledPalmline { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledLarpMb { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledKelvaroq { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledRadeonCity { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledYotikz { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledCoop4 { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledSixmoon3 { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledDonnieAlpha { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledDonnieAlphaAmd { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledSandBar { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledMiniVi { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledTuring { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledLeila { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledXmem { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledLarpXmem { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledPengVin { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledWhipAmd { get; set; } = new();
    public Dictionary<string, InstallRecord> InstalledWhipNv { get; set; } = new();
    /// <summary>Opções do Whiplash AMD escolhidas na ⚙ (WA_*, viram as VICTORY_* e o --console da partida; vazio = o padrão da equipe).</summary>
    public Dictionary<string, string> WhipAmdOptions { get; set; } = new();
    public Dictionary<string, string> WhipAmdV2Options { get; set; } = new();
    public Dictionary<string, string> WhipNvV2Options { get; set; } = new();
    /// <summary>Os extras do painel que o launcher pôs na pasta do jogo (caminho completo em minúsculas → SHA-256): só esses ele troca.</summary>
    public Dictionary<string, string> ServerExtrasInstalled { get; set; } = new();
    /// <summary>Opções do VIctory xmem escolhidas na ⚙ (viram VAR=valor no run.sh dele; vazio = o padrão dele).</summary>
    public Dictionary<string, string> XmemOptions { get; set; } = new();
    /// <summary>Opções do larp-xmem escolhidas na ⚙ (viram LARP_*=valor no run.sh dele; vazio = o padrão dele).</summary>
    public Dictionary<string, string> LarpXmemOptions { get; set; } = new();
    /// <summary>Opções do PengVIn escolhidas na ⚙ (chaves do config.toml dele, passadas por --set; vazio = o padrão dele).</summary>
    public Dictionary<string, string> PengVinOptions { get; set; } = new();
    /// <summary>Opções do ReVIctory escolhidas na ⚙ (REV_*, viram as VICTORY_* da partida; vazio = o padrão dele).</summary>
    public Dictionary<string, string> ReVictoryOptions { get; set; } = new();

    /// <summary>Opções do Old Wolf escolhidas na ⚙ (OW_*, viram as VICTORY_* da partida; vazio = o padrão dele).</summary>
    public Dictionary<string, string> OldWolfOptions { get; set; } = new();
    public Dictionary<string, string> BelobugOptions { get; set; } = new();
    public Dictionary<string, string> BogdyOptions { get; set; } = new();
    public Dictionary<string, string> LarpOptions { get; set; } = new();
    public Dictionary<string, string> LarpAmdOptions { get; set; } = new();
    public Dictionary<string, string> LarpIceOptions { get; set; } = new();
    public Dictionary<string, string> LarpDilihOptions { get; set; } = new();
    public Dictionary<string, string> VodkaOptions { get; set; } = new();
    public Dictionary<string, string> ClancyOptions { get; set; } = new();
    public Dictionary<string, string> GellhornOptions { get; set; } = new();
    public Dictionary<string, string> SherexOptions { get; set; } = new();
    public Dictionary<string, string> WhiskeyOptions { get; set; } = new();
    public Dictionary<string, string> VodkaContOptions { get; set; } = new();
    public Dictionary<string, string> TequilaOptions { get; set; } = new();
    public Dictionary<string, string> VodkaRdnaOptions { get; set; } = new();
    public Dictionary<string, string> KovakOptions { get; set; } = new();
    public Dictionary<string, string> PalmlineOptions { get; set; } = new();
    public Dictionary<string, string> LarpMbOptions { get; set; } = new();
    public Dictionary<string, string> KelvaroqOptions { get; set; } = new();
    public Dictionary<string, string> RadeonCityOptions { get; set; } = new();
    /// <summary>O shader heap que o "palmline.exe nv-profile" já gravou (o perfil "Palmline (shader heap)", à parte do larp).</summary>
    public int PalmlineHeapApplied { get; set; }
    public int PalmlineHeapDeclined { get; set; }
    /// <summary>As escolhas do Yotikz (port "yotikz"): viram as YOTIKZ_* e a linha de comando do JOGAR (LarpPort.YotikzInfo).</summary>
    public Dictionary<string, string> YotikzOptions { get; set; } = new();
    /// <summary>As opções do 4 Players Co-op (o co-op na mesma tela).</summary>
    public Dictionary<string, string> Coop4Options { get; set; } = new();
    /// <summary>O shader heap que o "clancy.exe nv-profile" já gravou (ou que a pessoa recusou no pedido do Windows).</summary>
    public int ClancyHeapApplied { get; set; }
    public int ClancyHeapDeclined { get; set; }
    public Dictionary<string, string> Sixmoon3Options { get; set; } = new();
    /// <summary>O shader heap gravado (e o recusado) para o sixmoon.exe do sixmoon 3: o perfil do driver é por programa.</summary>
    public int Sixmoon3HeapApplied { get; set; }
    public int Sixmoon3HeapDeclined { get; set; }
    /// <summary>O pedido de administrador do "vodka.exe nvprofile" foi recusado: não pergunta de novo a cada JOGAR.</summary>
    public bool VodkaProfileDeclined { get; set; }
    /// <summary>O mesmo do VODKA, para o "yotikz.exe nvprofile": recusou o pedido de administrador uma vez, não pede de novo.</summary>
    public bool YotikzProfileDeclined { get; set; }
    /// <summary>As opções do Donnie Alpha (as do larp), de cada um: NVIDIA e AMD.</summary>
    public Dictionary<string, string> DonnieAlphaOptions { get; set; } = new();
    public Dictionary<string, string> DonnieAlphaAmdOptions { get; set; } = new();
    /// <summary>As escolhas do MiniXS (o antigo MiniVI, port "minivi"): vão na linha de comando.</summary>
    public Dictionary<string, string> MiniXsOptions { get; set; } = new();
    /// <summary>O shader heap (MB) que o larp já gravou no driver da NVIDIA com a permissão do usuário. 0 = nenhum.</summary>
    public int LarpHeapApplied { get; set; }
    /// <summary>O shader heap que o usuário recusou no pedido do Windows: não pergunta de novo até a opção mudar.</summary>
    public int LarpHeapDeclined { get; set; }
    /// <summary>
    /// O mesmo para o Donnie Alpha: o nv-profile grava o perfil para o próprio exe (donnie-alpha.exe), e o que o larp gravou
    /// valia só para o larp.exe.
    /// </summary>
    public int DonnieAlphaHeapApplied { get; set; }
    public int DonnieAlphaHeapDeclined { get; set; }
    /// <summary>O mesmo do larp, para o perfil do MiniXS.exe.</summary>
    public int MiniXsHeapApplied { get; set; }
    public int MiniXsHeapDeclined { get; set; }
    /// <summary>Uma partida do larp NVIDIA caiu sem memória: o automático passa a abrir sem o shader de sombra pesado.</summary>
    public bool LarpShadowOom { get; set; }
    /// <summary>As duas opções do Turing que são só do launcher (TURING_*: os ajustes de 6 GB e os gráficos do jogo; vazio = automático).</summary>
    public Dictionary<string, string> TuringOptions { get; set; } = new();
    /// <summary>Opções do Leila escolhidas na ⚙ (LEILA_*, viram as VICTORY_* e o settings.xml da partida; vazio = o padrão dele).</summary>
    public Dictionary<string, string> LeilaOptions { get; set; } = new();
    /// <summary>Opções do ScarlettPort escolhidas na ⚙ (SCARLETT_*, viram parâmetros do "play" da engine; vazio = o padrão).</summary>
    public Dictionary<string, string> ScarlettOptions { get; set; } = new();
    /// <summary>Opções do mandy escolhidas na ⚙ (MANDY_*, viram parâmetros do script dele; vazio = o padrão).</summary>
    public Dictionary<string, string> MandyOptions { get; set; } = new();
    /// <summary>Opções do jaxe NVIDIA escolhidas na ⚙ (JNV_*, viram parâmetros e variáveis do play-nvidia.ps1; vazio = o padrão).</summary>
    public Dictionary<string, string> JaxeNvOptions { get; set; } = new();
    /// <summary>Perfil do cool_fox: "auto" (pela placa), "default", "amd", "4gb" ou "16gb" (o "rtx5070ti" antigo vale como "16gb").</summary>
    public string CoolFoxProfile { get; set; } = "auto";
    /// <summary>Opções do cool_fox escolhidas na ⚙ (VICTORY_*; vazio = a do perfil).</summary>
    public Dictionary<string, string> CoolFoxOptions { get; set; } = new();
    /// <summary>
    /// Versão fixada na tela VERSÕES, por port ("nvidia", "sixmoon", "coolfox"): o launcher instala essa e não troca
    /// sozinho pela mais nova. Sem entrada = sempre a mais recente.
    /// </summary>
    public Dictionary<string, string> PinnedVersion { get; set; } = new();
    /// <summary>Escolhas do CONFIGURAR do AMD (XEN_* e VICTORY_*). Ficam aqui e são escritas na pasta do XEN.</summary>
    public Dictionary<string, string> XenOptions { get; set; } = new();
    /// <summary>Já perguntamos sobre os atalhos (área de trabalho / Menu Iniciar)? Pergunta uma vez só.</summary>
    public bool ShortcutsAsked { get; set; }
    /// <summary>A escolha "quais ports você quer testar?" da primeira abertura já foi feita (ou pulada).</summary>
    public bool PortsPicked { get; set; }
    /// <summary>O port do momento (o mais jogado agora para a placa da pessoa), para a abertura de quem ainda não instalou nada.</summary>
    public string MomentPort { get; set; } = "";
    /// <summary>Modo TV: tela cheia, tudo maior e a legenda do controle sempre embaixo (segurar ☰ no controle troca).</summary>
    public bool TvMode { get; set; }
    /// <summary>Os sonzinhos ao navegar com o controle (andar, confirmar, voltar).</summary>
    public bool NavSounds { get; set; } = true;
    /// <summary>A neve e as luzes do Natal no fundo (Natal.cs).</summary>
    public bool NatalLook { get; set; } = true;
    /// <summary>O aviso BOAS FESTAS EM VICE CITY (2026) já apareceu.</summary>
    public bool NatalSeen { get; set; }
    /// <summary>A pergunta "Como você vai jogar?" da primeira abertura já foi respondida.</summary>
    public bool PlayStyleAsked { get; set; }
    /// <summary>Os símbolos da legenda do controle: "" automático, "xbox" ou "ps".</summary>
    public string PadGlyphs { get; set; } = "";
    /// <summary>Quando o launcher fechou pela última vez (reaberto logo depois, ele não mostra a abertura de novo).</summary>
    public DateTime LastClosedAt { get; set; }
    /// <summary>Os ports marcados nessa escolha: ficam no menu lateral mesmo sem instalar.</summary>
    public List<string> WantedPorts { get; set; } = new();
    /// <summary>VIctory AMD: a v3.1.10/v3.1.11 já pôs uma vez Qualidade e detalhe Alto (a "imagem de antes", desfeita).</summary>
    public bool VamdLookRestored { get; set; }
    /// <summary>VIctory AMD: já desfez uma vez o Qualidade/Alto da v3.1.10 (VamdSettings.UndoRestoredLook).</summary>
    public bool VamdLookUndone { get; set; }
    /// <summary>
    /// Vídeos dos ports: o id do último Pix de R$ 1 gerado em cada port, até o vídeo chegar no servidor. Se a pessoa paga
    /// e o envio falha (ou o launcher fecha antes), o próximo envio confere esse Pix e usa ele, sem cobrar outro.
    /// </summary>
    public Dictionary<string, string> VideoPix { get; set; } = new();
    /// <summary>Mostra a introdução animada ao abrir.</summary>
    public bool IntroEnabled { get; set; } = true;
    /// <summary>A ajuda do Co-op já foi vista: nas próximas vezes ela abre recolhida.</summary>
    public bool CoopHelpSeen { get; set; }
    /// <summary>Última versão do launcher aberta (para mostrar "O QUE MUDOU" uma vez a cada versão nova).</summary>
    public string LastVersionSeen { get; set; } = "";
    /// <summary>A sirene na introdução ao abrir.</summary>
    public bool IntroSound { get; set; } = true;
    /// <summary>Já viu o aviso da primeira abertura (versão de teste, sem garantia, jogo próprio)?</summary>
    public bool NoticeSeen { get; set; }
    /// <summary>Já viu o pedido de desculpas pela queda do servidor (dez/2026), ou instalou depois dela.</summary>
    public bool OutageNoticeSeen { get; set; }
    /// <summary>Já viu as boas-vindas em persa (aparecem uma vez, para quem usa o launcher em فارسی).</summary>
    public bool PersianWelcomeSeen { get; set; }
    /// <summary>
    /// Antigo: a pasta dos saves escolhida à mão valia para todos os ports (trocar de port continuava usando a do
    /// outro). Ao abrir, vai para SaveSourceDirs, no port a que a pasta pertence, e fica vazio.
    /// </summary>
    public string SaveSourceDir { get; set; } = "";
    /// <summary>Pasta dos saves escolhida à mão, por port ("nvidia", "amd", "sixmoon"). Sem valor = a que o launcher acha.</summary>
    public Dictionary<string, string> SaveSourceDirs { get; set; } = new();

    public string CustomSaveDir(string port) => SaveSourceDirs.GetValueOrDefault(port, "");

    public void SetCustomSaveDir(string port, string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) SaveSourceDirs.Remove(port);
        else SaveSourceDirs[port] = dir;
    }

    /// <summary>Passa a escolha antiga (de todos os ports) para o port dono da pasta.</summary>
    public void MigrateSaveSourceDir(string sixmoonHome)
    {
        if (SaveSourceDir.Length == 0) return;
        var dir = SaveSourceDir;
        var port = dir.Contains("RAZDA4A-XEN", StringComparison.OrdinalIgnoreCase) ? "amd"
            : sixmoonHome.Length > 0 && dir.StartsWith(sixmoonHome, StringComparison.OrdinalIgnoreCase) ? "sixmoon"
            : "nvidia";
        SaveSourceDirs.TryAdd(port, dir);
        SaveSourceDir = "";
        Save();
    }
    /// <summary>Onde guardar os backups dos saves ("" = Documentos\Launcher do Rafa\Backups de saves).</summary>
    public string SaveBackupDir { get; set; } = "";
    /// <summary>Backup automático dos saves ao clicar em JOGAR (guarda os 10 últimos).</summary>
    public bool AutoSaveBackup { get; set; } = true;
    /// <summary>Idioma do launcher: "" = automático (o do Windows), ou pt, en, es, ru.</summary>
    public string Language { get; set; } = "";
    /// <summary>O launcher desligou o mouse e teclado (VICTORY_MNK) porque tinha controle de Xbox: liga de volta sem controle.</summary>
    public bool MnkSuspended { get; set; }
    /// <summary>
    /// O mesmo para o sixmoon (SIXMOON_MNK no sixmoon-settings.txt): no 1.x, com o mouse e teclado ligado, o controle de
    /// Xbox só mexe no F1 e o jogo não recebe nada dele. Liga de volta quando não tiver controle.
    /// </summary>
    public bool SixmoonMnkSuspended { get; set; }
    /// <summary>O mesmo para o Donnie (DONNIE_MNK no donnie-settings.txt), separado do sixmoon.</summary>
    public bool DonnieMnkSuspended { get; set; }

    /// <summary>
    /// O Donnie escolhido na troca NVIDIA / AMD da página dele: "nvidia", "amd", ou "" (pela placa do PC). O botão do
    /// Donnie na lista abre este.
    /// </summary>
    public string DonnieFlavor { get; set; } = "";
    /// <summary>O mesmo para o Donnie Alpha: "nvidia", "amd", ou "" (pela placa do PC). O botão DONNIE ALPHA abre este.</summary>
    public string DonnieAlphaFlavor { get; set; } = "";
    /// <summary>Pré-compilação de shaders: pasta do jogo -> com qual versão do Victory foi feita.</summary>
    public Dictionary<string, PreloadRecord> Preloads { get; set; } = new();
    /// <summary>A lista de ports da esquerda: "" todos, "nvidia" ou "amd" (só os dessa placa e os que valem para as duas).</summary>
    public string SidebarVendor { get; set; } = "";

    /// <summary>A ordem da grade da biblioteca: "" (os últimos jogados primeiro), "recentes", "antigos" ou "estaveis".</summary>
    public string LibrarySort { get; set; } = "";

    /// <summary>ARQUIVADOS aberto na lista lateral e na biblioteca (começa recolhido).</summary>
    public bool SidebarMoreOpen { get; set; }

    /// <summary>
    /// Ports que a pessoa arquivou (botão direito > Arquivar): ficam em ARQUIVADOS; todos os outros, em PRINCIPAIS. O
    /// nome é o de antes (os mandados para MAIS PORTS), para quem já tinha mandado algum continuar com ele arquivado.
    /// </summary>
    public List<string> SidebarUnpinned { get; set; } = new();

    /// <summary>Ports que o launcher põe em ANTIGOS (MainWindow.OldPorts) e que a pessoa trouxe de volta para PRINCIPAIS.</summary>
    public List<string> SidebarKept { get; set; } = new();

    /// <summary>A ordem dos ports de INSTALADOS que a pessoa arrastou na barra lateral (vazia = a do ranking).</summary>
    public List<string> SidebarOrder { get; set; } = new();

    /// <summary>As novidades que a pessoa já abriu (a bolinha rosa some): "rank-jogadores", "dlss-novo".</summary>
    public List<string> SeenNew { get; set; } = new();
    /// <summary>O cartão do sixm (pronto, a versão e o aviso do autor) em SERVIDORES já apareceu uma vez: depois a página abre direto na lista.</summary>
    public bool SixmIntroSeen { get; set; }

    /// <summary>
    /// O launcher já fixou o foxhound na v0.8.2 por falta do perfil do título (uma vez só: se a pessoa voltar a atualizar
    /// sozinho em VERSÕES ou escolher outra versão, fica a escolha dela).
    /// </summary>
    public bool FoxhoundNoProfilePinned { get; set; }

    /// <summary>O BLAKE3 do executável do jogo (o perfil do foxhound nomeia o executável por ele) e o tamanho|data do
    /// arquivo quando foi calculado: só recalcula se o arquivo mudar.</summary>
    public string? FoxhoundExeBlake3 { get; set; }
    public string? FoxhoundExeStamp { get; set; }
    /// <summary>
    /// O "preparar antes de jogar" já foi pedido para esta pasta e port ("versão|placas e drivers"): uma vez só por
    /// versão e driver, mesmo que tenha dado erro ou sido parado (sem isso, voltava a cada JOGAR).
    /// </summary>
    public Dictionary<string, string> PreloadAsked { get; set; } = new();
    /// <summary>Torrents da pasta Extras: infohash -> onde salvou e o que baixou.</summary>
    public Dictionary<string, TorrentRecord> Torrents { get; set; } = new();
    /// <summary>Torrents que a pessoa marcou "não perguntar de novo" (continua dando para baixar pelo botão lá em cima).</summary>
    public HashSet<string> TorrentsDismissed { get; set; } = new();
    /// <summary>Onde o Launcher do Rafa foi instalado (o .exe, os dados dos ports e os backups). "" = não instalado.</summary>
    public string InstallDir { get; set; } = "";
    /// <summary>Já mostramos a tela "onde instalar"? Mostra uma vez só (depois, pelo PASTAS).</summary>
    public bool InstallAsked { get; set; }
    /// <summary>Pasta de dados escolhida para o Victory ("nvidia") e o sixmoon ("sixmoon"); sem valor = %LOCALAPPDATA%.</summary>
    public Dictionary<string, string> PortHomes { get; set; } = new();
    /// <summary>
    /// Para onde foi o cache de shaders do Windows e do driver (MOVER PARA OUTRO DISCO, SystemCacheMove). Só para mostrar
    /// e para o MOVER AS NOVAS: o que vale é a junção no AppData. "" = no lugar de sempre.
    /// </summary>
    public string SystemCacheDest { get; set; } = "";
    /// <summary>Depois do JOGAR: o launcher fica perto do relógio e volta quando o jogo fecha (false = fecha de vez).</summary>
    public bool ReturnAfterGame { get; set; } = true;
    /// <summary>A pessoa fechou o atalho do save pronto perto do JOGAR (o save continua no Backup dos saves).</summary>
    public bool ReadySaveTipHidden { get; set; }
    /// <summary>Mandar os erros e quedas (com o fim do log) para o canal de erros no Discord (ErrorReports). Desliga em PASTAS.</summary>
    public bool SendErrorReports { get; set; } = true;
    /// <summary>"beta": o visual novo (a versão beta do launcher); vazio: o clássico (a estável). Escolhido em PASTAS.</summary>
    public string LauncherChannel { get; set; } = "";
    /// <summary>Assistente de IA: o provedor escolhido (IaProviders; "" = o do Launcher do Rafa, grátis).</summary>
    public string IaProvider { get; set; } = "";
    /// <summary>As chaves de API de cada provedor, cifradas (DPAPI do usuário no Windows): IaKeyStore. Nunca vão em relatório.</summary>
    public Dictionary<string, string> IaKeys { get; set; } = new();
    /// <summary>O modelo escolhido em cada provedor ("" = o primeiro da lista dele).</summary>
    public Dictionary<string, string> IaModels { get; set; } = new();
    /// <summary>O endereço do provedor Personalizado (formato OpenAI, ex.: http://localhost:8080/v1).</summary>
    public string IaCustomUrl { get; set; } = "";
    /// <summary>Os provedores para os quais a pessoa já aceitou mandar os dados (o cartão de consentimento do assistente).</summary>
    public HashSet<string> IaConsent { get; set; } = new();
    /// <summary>
    /// Escondido (só para testar): true abre o assistente de IA antes do lançamento (IaLaunch). Só vai para o arquivo
    /// quando true: ponha "IaPreviewUnlocked": true no settings.json à mão (ou no launcher.json, ou LAUNCHERDORAFA_IA=1).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool IaPreviewUnlocked { get; set; }
    /// <summary>Código anônimo desta instalação para o contador de online (sorteado; não diz nada sobre a pessoa ou o PC).</summary>
    public string InstallId { get; set; } = "";
    /// <summary>O nome da pessoa nas salas do co-op (Coop). Vazio = "Amigo".</summary>
    public string CoopName { get; set; } = "";
    /// <summary>O que fazer sobre o problema da última partida (um erro conhecido), para mostrar ao abrir. Vazio = nada.</summary>
    public string PendingTip { get; set; } = "";
    /// <summary>A release do mod menu instalada (ModMenu): uma mais nova é baixada no próximo JOGAR COM MOD MENU.</summary>
    public string ModMenuTag { get; set; } = "";
    /// <summary>O volante nativo (Wheel): a configuração descoberta no passo a passo, se está ligado, a sensibilidade e a força (%).</summary>
    public string WheelConfig { get; set; } = "";
    public bool WheelOn { get; set; }
    public int WheelSens { get; set; } = 100;
    public int WheelForce { get; set; } = 60;
    /// <summary>A chavinha do MOD MENU (visual novo): ligada, o JOGAR abre com o mod menu.</summary>
    public bool ModMenuOn { get; set; }
    /// <summary>Qual mod menu o JOGAR COM MOD MENU liga: "lrafa" (o LDR Menu), "shvi" (o Menu do Rafa, pelo ScriptHook VI)
    /// ou "zrox" (o Z-ROX). Só vale com ModMenuEngineChosen: sem a pessoa ter escolhido, é o LDR Menu.</summary>
    public string ModMenuEngine { get; set; } = ModMenu.EngineLrafa;
    /// <summary>A pessoa escolheu o mod menu no seletor. Antes do LDR Menu o padrão gravado era o Menu do Rafa: quem nunca
    /// escolheu passa para o LDR Menu, quem escolheu fica com o que escolheu.</summary>
    public bool ModMenuEngineChosen { get; set; }
    /// <summary>A tecla da câmera lenta do LDR Menu ("CapsLock", "Shift+F9", "none"). Vazio: nunca escolhida aqui, vale a do menu.</summary>
    public string LdrSlowKey { get; set; } = "";
    /// <summary>As teclas do LDR Menu escolhidas na tela TECLAS DO MOD MENU (nome do atalho no zrox.toml → tecla, "none" = sem
    /// atalho). Valem em todos os ports; o que bater com a tecla de um port fica desligado só nele. Ver ModMenu.WithChosenKeys.</summary>
    public Dictionary<string, string> LdrKeys { get; set; } = new();
    /// <summary>O atalho do LDR Menu que bate com uma tecla do port vai sozinho para uma tecla livre (Home, End, Insert...)
    /// nesse port (ModMenu.Adapt). Desligado, fica sem atalho nesse port, como antes.</summary>
    public bool LdrKeysAdapt { get; set; } = true;
    /// <summary>O truekeys (TrueKeys): vazio = desligado, "auto" = ligado, menos com um controle conectado, "always" = sempre.</summary>
    public string TrueKeys { get; set; } = "";

    /// <summary>As teclas do truekeys trocadas na tela TECLAS E MOUSE (id da ação → tecla; "mouse.sensitivity"). Ver TrueKeysKeys.</summary>
    public Dictionary<string, string> TrueKeysKeys { get; set; } = new();
    /// <summary>O truekeys já foi ligado como padrão uma vez (ApplyTrueKeysDefault): quem desligar depois continua desligado.</summary>
    public bool TrueKeysDefaultApplied { get; set; }

    /// <summary>
    /// O truekeys é o padrão de teclado e mouse: liga uma vez para todo mundo ("auto", que fica de fora com um controle
    /// conectado). Quem desligar na página MODS não volta a ter ele ligado.
    /// </summary>
    public bool ApplyTrueKeysDefault()
    {
        if (TrueKeysDefaultApplied) return false;
        TrueKeysDefaultApplied = true;
        if (TrueKeys.Length == 0) TrueKeys = LauncherDoRafa.TrueKeys.Auto;
        return true;
    }
    /// <summary>A versão do truekeys baixada.</summary>
    public string TrueKeysTag { get; set; } = "";
    /// <summary>A pasta do jogo em que o launcher pôs o truekeys (só nela ele devolve a DLL do jogo).</summary>
    public string TrueKeysGame { get; set; } = "";
    /// <summary>"sha|pasta": a truekeys.dll que o instalador pôs e conferiu nessa pasta do jogo (a troca de cada partida sem ele).</summary>
    public string TrueKeysVerified { get; set; } = "";
    /// <summary>O botão que acompanha o PendingTip (FixAction) e o texto dele.</summary>
    public FixAction PendingTipFix { get; set; }
    public string PendingTipFixLabel { get; set; } = "";
    /// <summary>Se a placa tem mesh shaders (D3D12), por placa e driver (GpuInfo.Current): conferido uma vez.</summary>
    public Dictionary<string, bool> MeshShaderChecks { get; set; } = new();
    /// <summary>Avisos vermelhos da checagem que a pessoa mandou ignorar ("JOGAR MESMO ASSIM"): "placa|port|código".</summary>
    public HashSet<string> PcCheckIgnored { get; set; } = new();
    /// <summary>Avisos de "versão caindo muito" que a pessoa dispensou: "port|versão".</summary>
    public HashSet<string> AdviceDismissed { get; set; } = new();
    /// <summary>
    /// O launcher subiu o TDR (Tdr.cs): os valores de antes, para o DESFAZER ("" = não existia). null = não mexeu.
    /// </summary>
    public string? TdrBefore { get; set; }
    /// <summary>CONFIGURAR → AVANÇADO: as variáveis extras de cada port (NOME=valor por linha). O foxhound fica no launcher.ini dele.</summary>
    public Dictionary<string, string> ExtraEnv { get; set; } = new();
    /// <summary>Abrir os ports sem janela preta (a saída vai para o TERMINAL do banner). Desligado: do jeito antigo.</summary>
    public bool HideConsoleWindows { get; set; } = true;
    /// <summary>Mostrar no perfil do Discord que está jogando (port e versão). Desligado até a pessoa ligar em PASTAS.</summary>
    public bool DiscordPresence { get; set; }
    /// <summary>O terminal do banner expandido (sem os cartões de baixo).</summary>
    public bool TerminalExpanded { get; set; } = true; // por padrão o terminal ganha a tela toda (RECOLHER volta os cartões)
    /// <summary>
    /// PRÉ-COMPILAR antes do JOGAR, sozinho, quando a versão do port ou o driver de vídeo mudar (ou nunca foi feito).
    /// Ligado por padrão (01/12/2026): metade das partidas fechava em menos de 3 minutos, muito provavelmente na tela
    /// preta de montar shaders. O nome novo faz quem já tinha a opção desligada (o padrão antigo) começar ligado.
    /// </summary>
    public bool PreloadBeforePlayOn { get; set; } = true;
    /// <summary>DLSS MAIS NOVO (DlssUpdate.cs): troca o DLSS dos ports NVIDIA pelo mais novo da NVIDIA antes do JOGAR. Desligado por padrão.</summary>
    public bool DlssNovoOn { get; set; }
    /// <summary>Já trocou alguma vez: com a opção desligada, o JOGAR procura os originais para pôr de volta (sem isso, nem procura).</summary>
    public bool DlssNovoTouched { get; set; }
    /// <summary>PRESET PARA TODOS OS PORTS: 0 Qualidade, 1 Equilíbrio, 2 Desempenho (o mais leve); -1 = cada port com o seu.</summary>
    public int DefaultPreset { get; set; } = -1;
    /// <summary>Ajuste automático entre partidas (AutoTune): troca o preset sozinho. Desligado = só sugere.</summary>
    public bool AutoTune { get; set; }
    /// <summary>O mostrador de FPS, memória de vídeo e uso da placa por cima do jogo (FpsOverlay).</summary>
    public bool FpsOverlay { get; set; }
    /// <summary>Que preset padrão cada port já recebeu (recebe uma vez; depois a pessoa muda à vontade).</summary>
    public Dictionary<string, int> PresetApplied { get; set; } = new();
    /// <summary>As últimas partidas (de todos os ports), só neste PC.</summary>
    public List<SessionLog> Sessions { get; set; } = new();
    /// <summary>Os testes de FPS (Benchmark), os últimos 40.</summary>
    public List<BenchResult> Benchmarks { get; set; } = new();
    /// <summary>Campanha das estrelas: a pessoa disse que já deu estrela (não mostra mais) e quando a tela apareceu por último.</summary>
    public bool StarsNagDone { get; set; }
    /// <summary>A barra lateral recolhida (só os ícones).</summary>
    public bool SidebarCollapsed { get; set; }
    /// <summary>Redesign: a barra lateral aberta (com os nomes). Começa fechada, só os ícones, como na maquete.</summary>
    public bool SidebarOpen { get; set; }
    public DateTime? StarsNagLast { get; set; }

    /// <summary>O aviso da caixinha (MainWindow.DonateNudge): quando apareceu por último e quantas vezes o launcher abriu.</summary>
    public DateTime? DonateNudgeLast { get; set; }
    public int DonateNudgeOpens { get; set; }
    /// <summary>O aviso do PortWatch já foi mostrado e fechado (ou clicado): não aparece mais.</summary>
    public bool PortWatchNudgeDone { get; set; }
    /// <summary>Os perfis de mods de cada port (a página MODS): um nome e os mods que ficam ligados nele.</summary>
    public Dictionary<string, List<ModProfile>> ModProfiles { get; set; } = new();
    /// <summary>JOGADORES (página dos saves): quem está jogando em cada port. Sem entrada = ninguém marcado.</summary>
    public Dictionary<string, string> SavePlayer { get; set; } = new();
    /// <summary>Quantas vezes o alerta já apareceu depois do "JÁ DEI ESTRELA" (os lembretes de agradecimento).</summary>
    public int StarsNagAfterDone { get; set; }
    /// <summary>Depois do "JÁ DEI ESTRELA": quantas vezes o launcher abriu desde o último alerta (volta a cada 5).</summary>
    public int StarsNagStarts { get; set; }
    /// <summary>MURAL: o horário (unix) do recado mais novo que a pessoa já viu; os mais novos que ele contam como novos.</summary>
    public double MuralSeenTs { get; set; }
    /// <summary>Como a janela estava ao fechar: "normal", "maximized" ou "fullscreen" (abre do mesmo jeito).</summary>
    public string WindowMode { get; set; } = "normal";
    /// <summary>Tamanho da janela normal (0 = o padrão, 980x580).</summary>
    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    /// <summary>Onde estava a janela normal (pixels da área de trabalho; null = no meio da tela principal): abre no mesmo monitor.</summary>
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    /// <summary>Erros já mandados nas últimas 24 h (assinatura → quando): o mesmo erro vai uma vez por dia.</summary>
    public Dictionary<string, DateTimeOffset> ErrorReportsSent { get; set; } = new();
    /// <summary>Até quando o log de cada port já foi conferido atrás de queda (para não mandar a mesma queda de novo).</summary>
    public Dictionary<string, DateTime> LogCheckedUntil { get; set; } = new();
    /// <summary>Quando cada port foi usado por último (escolhido ou jogado): a biblioteca põe o mais recente primeiro.</summary>
    public Dictionary<string, DateTime> PortUsedAt { get; set; } = new();
    /// <summary>A resposta mais nova dos MEUS REPORTS que a pessoa já viu (unix): as mais novas que isso acendem o aviso.</summary>
    public double ReportsSeenAt { get; set; }
    /// <summary>Mostrar "LRafa" por alguns segundos no canto do jogo quando ele abre.</summary>
    public bool GameSplash { get; set; } = true;
    /// <summary>Última pasta escolhida para os downloads.</summary>
    public string TorrentSavePath { get; set; } = "";

    // ---- Ajudar a distribuir (TorrentShare): só com a pessoa ligando, e só com o launcher aberto
    /// <summary>Enviar para outros jogadores os arquivos que já estão aqui e o launcher conferiu. Desligado de início.</summary>
    public bool ShareEnabled { get; set; }
    /// <summary>O máximo que sai da internet (KB/s); 0 = sem limite.</summary>
    public int ShareLimitKB { get; set; } = 1024;
    /// <summary>Para de enviar (e solta os arquivos) enquanto o jogo está aberto.</summary>
    public bool SharePauseInGame { get; set; } = true;
    /// <summary>A pasta do jogo inteira, não só os arquivos pequenos (lê o disco todo uma vez para conferir).</summary>
    public bool ShareWholeGame { get; set; }
    /// <summary>O convite do fim do download já apareceu (não aparece de novo).</summary>
    public bool ShareOffered { get; set; }
    /// <summary>O dia (yyyy-MM-dd) do <see cref="ShareSentToday"/>.</summary>
    public string ShareDay { get; set; } = "";
    /// <summary>Quanto foi enviado hoje (bytes).</summary>
    public long ShareSentToday { get; set; }

    public TorrentRecord? TorrentFor(string key) => Torrents.GetValueOrDefault(key);
    public void SetTorrent(string key, TorrentRecord rec) => Torrents[key] = rec;

    private static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    /// <summary>Pasta das preferências do launcher: %APPDATA%\LauncherDoRafa.</summary>
    public static string Dir => Path.Combine(AppData, "LauncherDoRafa");
    private static string OldFilePath => Path.Combine(AppData, "VictoryLauncher", "settings.json");
    private static string FilePath => Path.Combine(Dir, "settings.json");

    private static string Key(string path) =>
        Path.GetFullPath(path).TrimEnd('\\', '/').ToLowerInvariant();

    /// <summary>Os instalados de cada port: "amd", "sixmoon" ou o Victory (qualquer outro).</summary>
    private Dictionary<string, InstallRecord> InstalledOf(string port) =>
        port switch { "amd" => InstalledAmd, "sixmoon" => InstalledSixmoon, Donnie.Key => InstalledDonnie, Donnie.AmdKey => InstalledDonnieAmd, Darner.Key => InstalledDarner, "coolfox" => InstalledCoolFox, "foxhound" => InstalledFoxhound, "vamd" => InstalledVamd, "mandy" => InstalledMandy, JaxeNvidia.Key => InstalledJaxeNv, "scarlett" => InstalledScarlett, "revictory" => InstalledReVictory, OldWolf.Key => InstalledOldWolf, Belobug.Key => InstalledBelobug, Revive.Key => InstalledRevive, Bogdy.Key => InstalledBogdy, Larp.Key => InstalledLarp, Larp.AmdKey => InstalledLarpAmd, Larp.IceKey => InstalledLarpIce, Larp.DilihKey => InstalledLarpDilih, Larp.VodkaKey => InstalledVodka, Larp.ClancyKey => InstalledClancy, Larp.GellhornKey => InstalledGellhorn, Larp.SherexKey => InstalledSherex, Larp.WhiskeyKey => InstalledWhiskey, Larp.VodkaContKey => InstalledVodkaCont, Larp.TequilaKey => InstalledTequila, Larp.VodkaRdnaKey => InstalledVodkaRdna, Larp.KovakKey => InstalledKovak, Larp.PalmlineKey => InstalledPalmline, Larp.LarpMbKey => InstalledLarpMb, Larp.KelvaroqKey => InstalledKelvaroq, Larp.RadeonCityKey => InstalledRadeonCity, Larp.YotikzKey => InstalledYotikz, Larp.Coop4Key => InstalledCoop4, Larp.Sixmoon3Key => InstalledSixmoon3, Larp.AlphaKey => InstalledDonnieAlpha, Larp.AlphaAmdKey => InstalledDonnieAlphaAmd, SandBar.Key => InstalledSandBar, MiniVi.Key => InstalledMiniVi, Turing.Key => InstalledTuring, Leila.Key => InstalledLeila, "xmem" => InstalledXmem, LarpXmem.Key => InstalledLarpXmem, PengVin.Key => InstalledPengVin, Whiplash.AmdKey => InstalledWhipAmd, Whiplash.NvidiaKey => InstalledWhipNv, _ => Installed };

    public InstallRecord? InstalledFor(string path, string port) =>
        string.IsNullOrWhiteSpace(path) ? null
        : InstalledOf(port).GetValueOrDefault(Key(path)) is { } r && !(port == "vamd" && VictoryAmd.WrongProgram(r.Exe)) ? r : null;

    public void SetInstalled(string path, InstallRecord rec, string port) => InstalledOf(port)[Key(path)] = rec;

    /// <summary>Esquece a instalação do port nessa pasta (depois de desinstalar).</summary>
    public void RemoveInstalled(string path, string port) => InstalledOf(port).Remove(Key(path));

    /// <summary>"Não perguntar mais" do aviso de port parado (Manter): os ports que a pessoa quer manter instalados.</summary>
    public HashSet<string> UnusedNudgeKept { get; set; } = new();
    /// <summary>"Agora não" do aviso de port parado: até quando não perguntar de novo, por port.</summary>
    public Dictionary<string, DateTime> UnusedNudgeSnoozed { get; set; } = new();

    public static Settings Load()
    {
        if (PreviewMode) return new Settings();
        try
        {
            var path = File.Exists(FilePath) ? FilePath : OldFilePath;
            if (File.Exists(path))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings();
        }
        catch { /* arquivo corrompido: começa do zero */ }
        return new Settings();
    }

    private static readonly object SaveLock = new();

    /// <summary>Grava (um por vez: os relatórios de erro também salvam, de outra thread) por um arquivo temporário.</summary>
    /// <summary>
    /// Depois do "Recomeçar do zero": o arquivo novo (de primeira vez) já está gravado e o launcher vai reabrir. Nada
    /// mais grava por cima (o fechamento da janela e os relatórios de erro gravariam as configurações antigas de volta).
    /// </summary>
    public static bool Frozen { get; private set; }

    public void Save()
    {
        if (PreviewMode || Frozen) return;
        SaveCore();
    }

    /// <summary>Grava este como o arquivo de configurações e trava o arquivo (<see cref="Frozen"/>) até o launcher reabrir.</summary>
    public void SaveAndFreeze()
    {
        Frozen = true;
        if (PreviewMode) return;
        SaveCore();
    }

    private void SaveCore()
    {
        lock (SaveLock)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(FilePath + ".tmp", FilePath, overwrite: true);
            }
            catch { /* não é fatal */ }
        }
    }
}
