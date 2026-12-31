using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System.Net.Http.Json;

namespace LauncherDoRafa;

/// <summary>
/// Os cartões dos ports (com capa) e a página do port escolhido (no lugar do cartão de novidades): nome, autor,
/// saúde pelos dados de quem joga pelo launcher, etiquetas, números da placa da pessoa e as abas NOVIDADES / SOBRE.
/// A capa de cada port fica em Assets/covers/&lt;port&gt;.jpg (ou .png); sem ela, um recorte do banner na cor do port.
/// </summary>
public partial class MainWindow
{
    /// <summary>O que a página mostra de cada port (o que não muda; a saúde e os números vêm do servidor).</summary>
    private sealed record PortInfo(string Key, string Name, string Owner, string Repo, string? License, string[] Tags, string About, string Color);

    private PortInfo InfoOf(string port) => port switch
    {
        "amd" => new("amd", "RAZDA4A XEN", _cfg.AmdOwner, _cfg.AmdRepo, "GPL-3.0", ["AMD RX 6000+", "FSR", "Frame Gen"],
            T("Para placas AMD Radeon RX 6000, 7000 e 9000 (RDNA2 ou mais nova), com FSR, geração de quadros e as opções do launcher do XEN."), "#E76624"),
        "sixmoon" => new("sixmoon", "sixmoon", _cfg.SixmoonOwner, _cfg.SixmoonRepo, "GPL-3.0-or-later", ["NVIDIA RTX", T("Menu F1")],
            T("Outro port para placas NVIDIA RTX, com menu F1 próprio e a pré-tradução dos shaders no launcher."), "#00A888"),
        Donnie.Key => new(Donnie.Key, "Donnie", _cfg.DonnieOwner, _cfg.DonnieRepo, "GPL-3.0", ["NVIDIA RTX", T("Menu F1"), "BETA"],
            T("O port do próprio Launcher do Rafa (em beta): nasceu do sixmoon 1.1.7, para placas NVIDIA RTX, com menu F1 próprio e a pré-tradução dos shaders no launcher."), "#FF2F93"), // o rosa da marca do Donnie
        Donnie.AmdKey => new(Donnie.AmdKey, "Donnie AMD", _cfg.DonnieOwner, _cfg.DonnieRepo, "GPL-3.0", ["AMD RX 6000+", "FSR 4", "BETA"],
            T("O Donnie para placas AMD Radeon RX 6000 ou mais nova (em beta): a base é o jaxe AMD, o port que mais funciona nas AMD pelos dados do launcher, com a marca do Donnie, FSR 4 e ajuste automático pela placa."), "#FF2F93"),
        Larp.AlphaKey => new(Larp.AlphaKey, "Donnie Alpha", _cfg.DonnieOwner, _cfg.DonnieRepo, "GPL-3.0-or-later", ["NVIDIA", "DLSS", "Frame Gen", "ALPHA"],
            T("O Donnie na base do larp, para placas NVIDIA: as correções das quedas mais comuns que o painel do launcher mostrou (memória em streaming, compilador do driver, jogo incompleto), com o visual do Donnie no menu F10. Pasta, saves e cache só dele: não mexe no Donnie beta nem no larp."), "#7A3FFF"), // o violeta da marca do Donnie
        Larp.AlphaAmdKey => new(Larp.AlphaAmdKey, "Donnie Alpha AMD", _cfg.DonnieOwner, _cfg.DonnieRepo, "GPL-3.0-or-later", ["AMD RX 6000+", "FSR", "Frame Gen", "ALPHA"],
            T("O Donnie Alpha para placas Radeon: a base AMD do larp, com as mesmas correções do painel e a proteção em volta do compilador do driver AMD. Visual do Donnie no menu F10. Pasta, saves e cache só dele."), "#24D6C5"), // o verde-água da marca do Donnie
        Darner.Key => new(Darner.Key, "Darner", _cfg.DarnerOwner, _cfg.DarnerRepo, "GPL-3.0", ["NVIDIA RTX", "DLSS", "Frame Gen", T("Menu F1"), T("NOVO")],
            T("O VIctory NVIDIA com o nome novo (do mesmo autor), com o trabalho mais recente: para placas NVIDIA RTX, com DLSS, geração de quadros, ray tracing e o menu F1 completo. Fica numa pasta só dele: não mexe nos saves nem no cache do Victory NVIDIA."), "#5CEBFF"), // o ciano da marca do Darner (theme::CYAN no menu dele)
        "coolfox" => new("coolfox", "cool_fox", _cfg.CoolFoxOwner, _cfg.CoolFoxRepo, "GPL-3.0-or-later", ["NVIDIA", "AMD", T("Perfis")],
            T("Da família do Victory, para NVIDIA e AMD, com perfis prontos para placas de 4 GB, 8 GB e AMD."), "#D28E05"),
        "foxhound" => new("foxhound", "foxhound", _cfg.FoxhoundOwner, _cfg.FoxhoundRepo, null, ["NVIDIA RTX", "DLSS", "Frame Gen", T("EM TESTE")],
            T("Port novo para placas NVIDIA RTX, com DLSS e geração de quadros."), "#C05AD6"),
        "mandy" => new("mandy", "mandy", _cfg.MandyOwner, _cfg.MandyRepo, "GPL-3.0", ["NVIDIA", "AMD", "Frame Gen", T("EM TESTE")],
            T("A continuação do Leonida, da família do Victory, para NVIDIA e AMD, com menu F1, trainer no F4 e Frame Generation. Compilado pelo launcher a partir do código deles."), "#E236AA"),
        "scarlett" => new("scarlett", "ScarlettPort", _cfg.ScarlettOwner, _cfg.ScarlettRepo, "GPL", ["NVIDIA", "AMD", "DLSS", "Frame Gen"],
            T("Runtime próprio com a engine baseada no Victory NVIDIA, para NVIDIA e AMD, com DLSS, geração de quadros e importação de save do PS5."), "#FF2D95"),
        "xmem" => new("xmem", "VIctory xmem", "lobomfz", "VIctory-xmem", "GPL-3.0", ["Linux", "AMD", "FSR 4", T("EM TESTE")],
            T("O VIctory no Linux com placa AMD: um driver Mesa modificado põe a memória do jogo direto na placa, como o console. Roda pelo Wine ou pelo Proton. O launcher baixa e prepara tudo pelo setup.sh dele."), "#2EC4B6"),
        LarpXmem.Key => new(LarpXmem.Key, LarpXmem.Name, "DekompileDisDih", "larp-xmem", "GPL-3.0", ["Linux", "AMD", "FSR 4", "Frame Gen", T("EM TESTE")],
            T("O larp no Linux com placa AMD (RX 6000 ou mais nova), no driver e no Proton comuns, sem nada modificado. Pede o umu-launcher e um Proton (o do Steam serve). O projeto saiu do GitHub e parou na 1.6.1: o launcher compila essa versão a partir da cópia do código."), "#F25F5C"),
        PengVin.Key => new(PengVin.Key, PengVin.Name, "PengVIn", "PengVIn", "GPL-3.0", ["Linux", "AMD", "FSR 4", "Frame Gen", "Ray tracing", T("EM TESTE")],
            T("O jogo direto no Linux, sem Wine nem Proton: um programa nativo, para placa AMD (RX 6000 ou mais nova; o mais afinado é para a RX 9000). Na instalação ele compila o driver RADV dele no seu PC, o que demora e pede alguns pacotes do sistema. A origem é o Radicle; o launcher compila o canal estável a partir do código. Ainda em alpha, e só para Linux."), "#4FB3FF"),
        "revictory" => new("revictory", "ReVIctory", _cfg.ReVictoryOwner, _cfg.ReVictoryRepo, "GPL-3.0", ["AMD RX 9000", "FSR 4", "Frame Gen"],
            T("Fork do VIctory feito para placas AMD RX 9000 (RDNA 4), mirando 30 fps firmes, com FSR 4, geração de quadros e ray tracing. Pede 32 GB de RAM ou mais. Compilado pelo launcher a partir do código dele."), "#9B5CFF"),
        OldWolf.Key => new(OldWolf.Key, "Old Wolf", _cfg.OldWolfOwner, _cfg.OldWolfRepo, "GPL-3.0", ["RX 580", "Sem mesh shaders", T("EM TESTE")],
            T("Fork do VIctory feito para placas antigas sem mesh shaders, como a AMD RX 580 8 GB: 10 a 18 fps, com cortes de qualidade e sombras ajustáveis. Pede 32 GB de RAM. Compilado pelo launcher a partir do código dele."), "#C0C8D8"),
        Belobug.Key => new(Belobug.Key, "Belobug", _cfg.BelobugOwner, _cfg.BelobugRepo, "GPL-3.0", ["AMD RX 7000+", "FSR 4K", "Ray tracing", T("EM TESTE")],
            T("Fork do VIctory feito numa RX 7900 XTX, que muda o renderizador do jogo para funcionar como um jogo de PC: uns 22 fps na rua. Pede 64 GB de RAM por enquanto. Saiu do GitHub: o launcher compila a partir da cópia guardada do código dele."), "#E5484D"),
        Revive.Key => new(Revive.Key, "ReVIve", _cfg.ReviveOwner, _cfg.ReviveRepo, "GPL-3.0", ["AMD RX 7000+", "FSR 4", "Frame Gen", "Ray tracing", T("EM TESTE")],
            T("O Project ReVIve (antes VictoryX), da família do VIctory, feito e medido numa RX 9070 XT: uns 38 fps em 4K com FSR 4 e ray tracing. Tem o launcher dele, com o melhor preset para o seu PC, e compila tudo na primeira partida para não travar depois. Pede placa com mesh shaders e 16 GB de RAM (32 recomendados). O launcher instala do backup guardado aqui de cada versão dele."), "#FF1A27"),
        Bogdy.Key => new(Bogdy.Key, Bogdy.Name, _cfg.BogdyOwner, _cfg.BogdyRepo, "GPL-3.0-or-later", ["AMD RX 6000+", "FSR 4", "Frame Gen", T("EM TESTE")],
            T("Port do ByBogdy para placas Radeon RX 6000 ou mais novas, com FSR 4, geração de quadros, ray tracing e o menu F1 em português. O autor mediu 22 a 25 fps numa RX 9060 XT, em 1440p na qualidade máxima. O launcher instala do backup guardado aqui de cada versão dele."), "#E0B341"),
        Larp.Key => new(Larp.Key, "larp", _cfg.LarpOwner, _cfg.LarpRepo, "GPL-3.0-or-later", ["NVIDIA", "DLSS", "Frame Gen"], // fora de teste (08/12)
            T("O larp da CNF na versão da comunidade (Community Enhanced Fork): roda o jogo no D3D12 do PC, com DLSS, geração de quadros, Reflex e o menu F10 dele. Placas de 6 a 12 GB vão melhor no Series S. O launcher instala do backup guardado aqui de cada versão deles."), "#4FB0FF"),
        Larp.AmdKey => new(Larp.AmdKey, "larp AMD", _cfg.LarpOwner, _cfg.LarpRepo, "GPL-3.0-or-later", ["AMD", "FSR", "Frame Gen", T("EM TESTE")],
            T("O mesmo larp da comunidade, compilado para placas Radeon, com FSR e geração de quadros no menu F10 (os próprios autores ainda marcam como teste). Com 16 GB de vídeo ou mais, Series X; com 8 a 12, Series S. O launcher instala do backup guardado aqui."), "#FF8A3D"),
        Larp.IceKey => new(Larp.IceKey, "larp iceboerg", _cfg.LarpIceOwner, _cfg.LarpIceRepo, "GPL-3.0-or-later", ["AMD", "FSR", "Frame Gen", T("EM TESTE")],
            T("Outro fork do larp, do iceboerg00, feito para placas Radeon RX 6000, 7000 e 9000, com correções próprias para as quedas dessas placas. FSR e geração de quadros no menu F10. Com 12 GB de vídeo ou mais, Series X; com 8 a 10, Series S. O launcher instala do backup guardado aqui."), "#8AD8FF"),
        Larp.DilihKey => new(Larp.DilihKey, "larp DILIH", _cfg.LarpDilihOwner, _cfg.LarpDilihRepo, "GPL-3.0-or-later", ["NVIDIA", "DLSS", "Frame Gen", "HDR", T("NOVO")],
            T("O larp da CNF com o trabalho do DropItLikeItsHot e correções da comunidade: geração de quadros (DLSS FG nas RTX 40 e 50, FSR FG nas RTX 20 e 30 e nas GTX), HDR e controle. Feito para NVIDIA; nas AMD funciona só em parte. Pede 32 GB de RAM. O launcher instala do backup guardado aqui de cada versão estável dele."), "#FF5A36"),
        Larp.Sixmoon3Key => new(Larp.Sixmoon3Key, "sixmoon 3", _cfg.Sixmoon3Owner, _cfg.Sixmoon3Repo, "GPL-3.0-or-later", ["NVIDIA", "AMD", "Intel", "10 GB+", "DLSS", "Frame Gen", T("BRASILEIRO")],
            T("A terceira geração do sixmoon, do srmoon, refeita sobre o motor do larp: bem mais leve que o sixmoon 1 (o autor mediu de 34 para 51 a 55 fps e de 27 para 10 GB de RAM). Port brasileiro, para NVIDIA, AMD e Intel com 10 GB de vídeo ou mais (o launcher abre a versão da sua placa). O JOGAR abre a janela do sixmoon, onde ficam o coop online por código, os saves na nuvem, as conquistas e o ranking, a loja de mods, os cheats e as configurações; o JOGAR DIRETO abre o jogo sem ela. O launcher instala e atualiza do backup guardado aqui; o DLSS e o D3D12 o próprio sixmoon baixa da fonte."), "#C9B8FF"),
        Larp.VodkaKey => new(Larp.VodkaKey, "VODKA", _cfg.VodkaOwner, _cfg.VodkaRepo, "GPL-3.0-or-later", ["NVIDIA RTX", "AMD " + T("EM TESTE"), "DLSS", "Frame Gen", "Ultrawide"],
            T("Fork do larp do skuza, feito para tirar mais quadros e segurar a memória de vídeo: DLSS, geração de quadros, ultrawide e o painel F9. Feito para NVIDIA RTX; nas Radeon (RX 6000 ou mais nova) roda em teste desde a v0.7.7, e é melhor começar com o FSR e a geração de quadros desligada. Sai versão nova quase todo dia. O launcher instala do backup guardado aqui, já com os runtimes (D3D12, DLSS, FSR, Streamline e SDL3)."), "#7FD4FF"),
        Larp.ClancyKey => new(Larp.ClancyKey, "Clancy", _cfg.ClancyOwner, _cfg.ClancyRepo, "GPL-3.0-or-later", ["AMD", "NVIDIA", "Intel Arc", "FSR 4", "DLSS", T("NOVO")],
            T("O Clancy, do ka1qux: feito sobre o larp AMD do iceboerg, para qualquer placa moderna com 8 GB ou mais (Radeon RX 6000 em diante, GeForce GTX 16 / RTX 20 em diante, Intel Arc). Imagem no tamanho do seu monitor, FSR 3.1 e 4, DLSS, geração de quadros e HDR. Pede 32 GB de RAM (ou RAM e arquivo de paginação somando 40 GB). O launcher instala do backup guardado aqui, já com o D3D12, o FSR e o DLSS."), "#F2C14E"),
        Larp.SherexKey => new(Larp.SherexKey, "Sherex AMD", _cfg.SherexOwner, _cfg.SherexRepo, "GPL-3.0", ["AMD", "RX 6000+", "FSR 4", "Frame Gen", T("NOVO")],
            T("O Sherex AMD, do lyrio4148: o motor do VODKA rodando em placa AMD (no VODKA original, a Radeon cai). Junta o motor do VODKA com o tradutor de shaders do canal AMD do larp e acompanha cada versão nova do VODKA. Feito numa RX 6600 de 8 GB, com FSR 4 e geração de quadros. Para Radeon RX 6000 ou mais nova (a edição RDNA, para as mais antigas, ainda está em teste e fica de fora). O launcher instala do backup guardado aqui, já com o D3D12 e o FSR."), "#FF7A59"),
        Larp.WhiskeyKey => new(Larp.WhiskeyKey, "Whiskey", _cfg.WhiskeyOwner, _cfg.WhiskeyRepo, "GPL-3.0", ["NVIDIA RTX", "4K", "DLSS", "Ray tracing", T("NOVO")],
            T("O Whiskey, do nerofrizzy: o VODKA (base v0.7.0) com shaders e ajustes para jogar em 4K nativo com ray tracing nas NVIDIA RTX (o autor mediu 34 fps numa RTX 4080, contra 22 do VODKA antigo). Tudo o mais é o VODKA: DLSS, geração de quadros, o menu F10 e o painel F9. Só para NVIDIA RTX. O launcher instala do backup guardado aqui, já com os runtimes (D3D12, DLSS, FSR, Streamline e SDL3)."), "#D9A441"),
        Larp.VodkaContKey => new(Larp.VodkaContKey, "Vodka Continued", _cfg.VodkaContOwner, _cfg.VodkaContRepo, "GPL-3.0-or-later", ["NVIDIA RTX", "AMD " + T("EM TESTE"), "DLSS", "Frame Gen", T("NOVO")],
            T("A continuação do VODKA, mantida pelo ClemEsBot1 e pela comunidade depois que o skuza parou na v0.9.2: menos memória de vídeo e do PC, menos travadas e correções de imagem, com o mesmo motor e o mesmo menu F10. O autor testa numa RTX 4070 SUPER; nas Radeon (RX 6000 ou mais nova) ainda é experimental. O launcher usa o renderizador Legacy, o mais estável. Atenção: vodkacontinued.com é um site falso com vírus. O launcher instala do backup guardado aqui, já com os runtimes (D3D12, DLSS, FSR, XeSS, Streamline e SDL3)."), "#FF8E6E"),
        Larp.TequilaKey => new(Larp.TequilaKey, "Tequila", _cfg.TequilaOwner, _cfg.TequilaRepo, "GPL-3.0-or-later", ["NVIDIA RTX", "AMD " + T("EM TESTE"), "DLSS", "Ray tracing", T("NOVO")],
            T("Outro port feito sobre o VODKA, do recompdev, só para Windows: ray tracing no máximo, DLSS com Ray Reconstruction, sombras e cintilação corrigidas e ritmo de quadros mais liso. Feito para NVIDIA RTX de 8 GB ou mais; nas Radeon e Intel Arc ainda é teste. O launcher usa a versão clássica, que é o padrão do autor; a nativa (experimental) só abre pelo launcher do próprio Tequila. O launcher instala do backup guardado aqui, já com os runtimes (D3D12, DLSS, FSR, XeSS, Streamline e SDL3)."), "#A8D948"),
        Larp.VodkaRdnaKey => new(Larp.VodkaRdnaKey, "VODKA RDNA", _cfg.VodkaRdnaOwner, _cfg.VodkaRdnaRepo, "GPL-3.0-or-later", ["AMD", "RDNA", "FSR", "Ray tracing", T("EM TESTE")],
            T("O VODKA RDNA, do VGLALALA: o VODKA feito para rodar nas placas Radeon (no VODKA original, a Radeon cai montando os shaders), com FSR e ray tracing em hardware. Ainda no começo: o autor testou numa RX 7900 XTX; nas RX 6000 e 9000 pode precisar de mais trabalho. A primeira partida demora (10 a 25 minutos montando os shaders), e se o driver reiniciar a placa nela, é só abrir de novo. O launcher instala do backup guardado aqui, já com os shaders do VODKA e os runtimes (D3D12, FSR e SDL3)."), "#E0457B"),
        Larp.KovakKey => new(Larp.KovakKey, "Project Kovak", _cfg.KovakOwner, _cfg.KovakRepo, "GPL-3.0-or-later", ["NVIDIA RTX", "DLSS", "Ray tracing", "Ultrawide", T("NOVO")],
            T("O Project Kovak, do wagnur: o VODKA reorganizado e renomeado (kovak.exe), com teclado e mouse próprio (mira 1:1 e teclas no F10 > Controles), o VI-Ultrawide embutido, câmera em primeira pessoa (F7) e uma pasta de mods ao lado dele. DLSS, geração de quadros, o menu F10 e o painel F9 como no VODKA. Testado nas NVIDIA RTX; nas Radeon (RX 6000 ou mais nova) ainda é experimental. Pede processador com AVX2. O launcher instala do backup guardado aqui, já com os runtimes (D3D12, DLSS, FSR, Streamline e SDL3)."), "#8CFF00"),
        Larp.PalmlineKey => new(Larp.PalmlineKey, "Palmline", _cfg.PalmlineOwner, _cfg.PalmlineRepo, "GPL-3.0-or-later", ["NVIDIA", "AMD", "Intel Arc", "DLSS", "FSR", "XeSS", T("NOVO")],
            T("O Palmline, do DismalWraps: um fork do larp com tudo renomeado (palmline.exe), que traduz todos os shaders e monta os pipelines antes de o jogo abrir, e não na janela do jogo. Menu de ajustes no F1 (imagem, DLSS, FSR, XeSS, controles, idioma), o mod menu do Raxu no F2, painel de desempenho no F9, conquistas no F10, rádio do carro com as suas músicas e a linha do GPS. A textura se ajusta sozinha pela memória da placa. Feito para NVIDIA RTX; roda também nas Radeon RX 6000 ou mais nova e nas Intel Arc. Antes da primeira partida de cada versão, o launcher roda a preparação dele (na primeira vez, de 20 a 60 minutos montando os pipelines na sua placa; nas versões seguintes, só o que faltar). O launcher instala do backup guardado aqui, com o D3D12 (Agility SDK) ao lado."), "#2EC4B6"),
        Larp.LarpMbKey => new(Larp.LarpMbKey, "Larp More Better", _cfg.LarpMbOwner, _cfg.LarpMbRepo, "GPL-3.0-or-later", ["NVIDIA RTX", "AMD", "DLSS", "FSR", "XeSS", "Frame Gen", T("NOVO")],
            T("O Larp More Better: o larp-frontier (o \"Epoch-3 Frontier\" do larp) com os ajustes da equipe deles, num pacote só para NVIDIA e AMD. DLSS com o Streamline (e a geração de quadros de 3x a 6x nas RTX 40), FSR, XeSS, ray tracing, HDR nativo, DualSense com gatilhos e vibração, o menu F10 e o painel F9. A primeira partida demora: ele monta os shaders. O launcher instala do backup guardado aqui, já conferido."), "#7BD389"),
        Larp.KelvaroqKey => new(Larp.KelvaroqKey, "Kelvaroq", _cfg.KelvaroqOwner, _cfg.KelvaroqRepo, "GPL-3.0-or-later", ["NVIDIA RTX 20+", "AMD RX 6000+", "Intel Arc", "DLSS", "FSR", "XeSS", T("EM TESTE")],
            T("O Kelvaroq, do fablinoo: um motor feito sobre o larp, com tudo renomeado e muito trabalho próprio em desempenho e em imagem (o autor publica os benchmarks dos testadores). DLSS, FSR, XeSS e geração de quadros no menu F10, painel de desempenho no F9. Para NVIDIA RTX 20 ou mais nova, Radeon RX 6000 ou mais nova e Intel Arc, com processador AVX2 e 16 GB de RAM. Nas Radeon, o launcher desliga a \"indirect guard\" do motor, como o amd-fps-fix do autor (ela custava muitos fps). As versões ainda são de teste. O autor não publica releases: o launcher instala do backup guardado aqui da pasta bin do repositório deles."), "#B983FF"),
        Larp.RadeonCityKey => new(Larp.RadeonCityKey, "Radeon City", _cfg.RadeonCityOwner, _cfg.RadeonCityRepo, "GPL-3.0", ["AMD", "RX 7600", "8 GB", "FSR", "30 FPS", T("EM TESTE")],
            T("O Radeon City, do Motatech2009: o Sherex AMD 2.4.28 com um motor próprio (feito sobre o do Sherex) e perfis medidos numa Radeon RX 7600 de 8 GB para segurar 30 fps na cidade: detalhe, pedestres e tráfego a 75%, texturas um nível abaixo, FSR 3 a 58% (ou FSR 4 a 67% no perfil Texturas próximas) e as texturas perto da câmera com prioridade quando sobra memória de vídeo. O perfil fica em CONFIGURAR; o resto, no menu F10. Para Radeon RX 6000 ou mais nova. O launcher instala do backup guardado aqui: o Sherex 2.4.28 com o motor dele, conferido pelo SHA-256 que o autor publica."), "#E8432E"),
        Larp.YotikzKey => new(Larp.YotikzKey, "Yotikz", _cfg.YotikzOwner, _cfg.YotikzRepo, "GPL-3.0-or-later", ["NVIDIA", "AMD", "8 GB", "DLSS", "FSR", T("NOVO")],
            T("O Yotikz, do yotikz_0: um fork do larp feito para placas de 8 GB e PCs de 16 GB, com o teclado e mouse do Darner (mira 1:1 e o cursor nos menus e no mapa). Roda nas NVIDIA e nas AMD (as Radeon com um ajuste de compatibilidade já ligado). Na primeira vez, o launcher faz como o app deles: com até 9 GB de memória de vídeo ou 16 GB de RAM, abre no Series S, em 1080p e 30 FPS, com sombras, reflexos e texturas no baixo (tudo muda em CONFIGURAR e no F10). A primeira partida demora (15 a 30 minutos montando os shaders). Tem o truekeys e o mod menu (LDR Menu); a página MODS não, porque o Yotikz não carrega mods. O launcher instala do backup guardado aqui, já com o DLSS, o Streamline e o FSR."), "#4FD1FF"),
        Larp.GellhornKey => new(Larp.GellhornKey, "Port Gellhorn", _cfg.GellhornOwner, _cfg.GellhornRepo, "GPL-3.0", ["AMD", "8 GB", "FSR", T("PC FRACO"), T("NOVO")],
            T("O Port Gellhorn, do luannzin: o larp AMD (v1.2.3-amd.2) com um patch próprio e um preset medido num PC fraco (Radeon RX 7600 de 8 GB, Xeon antigo, 16 GB de RAM). Junta correções de outros forks do larp para processadores Intel e para o envio de quadros, abre no Series S com FSR e guarda o resto no menu F10. Para placas AMD de 8 GB; numa RX 7600, entram também os ajustes só dela. O launcher instala do backup guardado aqui, já com o D3D12 da Microsoft."), "#5FB3A1"),
        Larp.Coop4Key => new(Larp.Coop4Key, "4 Players Co-op", _cfg.Coop4Owner, _cfg.Coop4Repo, "GPL-3.0-or-later", [T("MESMA TELA"), T("2 A 4 JOGADORES"), "Parsec", T("NOVO")],
            T("O co-op do modo história na mesma tela, do vyksav: de 2 a 4 pessoas no mesmo PC, cada uma com o seu controle (ou uma no teclado e mouse). Os amigos entram como clones do personagem, com câmera que enquadra todo mundo, mira automática, armas, veículos e reviver. De longe, dá para jogar pelo Parsec: só quem abre o jogo precisa ter ele. Roda sobre o larp v1.2.4, com o ScriptHook VI do próprio mod; o launcher instala o pacote pronto do backup guardado aqui."), "#F58C1A"),
        SandBar.Key => new(SandBar.Key, "SandBar", _cfg.SandBarOwner, _cfg.SandBarRepo, "GPL-3.0-or-later", ["NVIDIA RTX 30+", "Resizable BAR", "DLSS", T("EM TESTE")],
            T("Fork do VIctory NVIDIA que põe a memória do jogo direto na placa pela Resizable BAR, em vez de copiar a cada quadro: para RTX 30 ou mais nova, com Windows 11 24H2 e a Resizable BAR ligada (sem isso roda igual, um pouco mais lento). DLSS, geração de quadros e o menu F1. Pede 32 GB de RAM. Compilado pelo launcher a partir do código dele."), "#E2B866"),
        MiniVi.Key => new(MiniVi.Key, "MiniXS", _cfg.MiniViOwner, _cfg.MiniViRepo, "GPL-3.0-or-later", ["NVIDIA", "AMD", "8 GB", "DLSS", "FSR", T("EM TESTE")],
            T("O antigo MiniVI, refeito sobre o larp: gasta pouca memória de vídeo e de RAM e se ajusta sozinho às placas de 8 a 16 GB. Para NVIDIA e AMD, com DLSS, FSR e geração de quadros. Menu F10 (ou F1) e painel F3. Compilado pelo launcher a partir do código dele."), "#FFB4A2"),
        Turing.Key => new(Turing.Key, "Turing", _cfg.TuringOwner, _cfg.TuringRepo, "GPL-3.0-or-later", ["NVIDIA RTX 20", "6 GB", "DLSS", "FSR 3", T("EM TESTE")],
            T("O VIctory NVIDIA ajustado para os PCs mais comuns: RTX 20, placa de 6 GB e 16 GB de RAM (feito numa RTX 2060: uns 14 fps no mundo aberto, 26 a 29 na tela com a geração de quadros do FSR 3). Pede a memória virtual num SSD, de 32 GB ou mais. Compilado pelo launcher a partir do código dele."), "#7FE0C2"),
        Leila.Key => new(Leila.Key, "Leila", _cfg.LeilaOwner, _cfg.LeilaRepo, "GPL-3.0", ["NVIDIA", "AMD", "DLSS", "Frame Gen", T("NOVO")],
            T("O VIctory NVIDIA com os 32 patches do Leila (de tshado): mais leve no processador, sem cenas pretas nem manchas na água, mod menu F4 dele, saves em JSON, mouse e teclado e DLSS. Compilado pelo launcher a partir do código dele."), "#E8A33D"),
        Whiplash.AmdKey => new(Whiplash.AmdKey, "Whiplash AMD", _cfg.LauncherOwner, _cfg.LauncherRepo, "GPL-3.0", ["AMD RX 7000+", "Ray tracing", "FSR 4K", T("EM TESTE")],
            T("Fork do VIctory do time Whiplash para placas AMD Radeon (RDNA 3 e mais novas), com o ray tracing do Series X e o FSR 4K. Pede muita RAM (64 GB recomendados). Compilado pelo launcher a partir do código deles."), "#F0532D"),
        Whiplash.NvidiaKey => new(Whiplash.NvidiaKey, "Whiplash NVIDIA", _cfg.LauncherOwner, _cfg.LauncherRepo, "GPL-3.0", ["NVIDIA RTX", "DLSS", "Frame Gen", T("EM TESTE")],
            T("Fork do VIctory do time Whiplash para placas NVIDIA RTX, com DLSS, geração de quadros até 6x (RTX 50) e o menu F1. 32 GB de RAM com memória virtual ligada. Compilado pelo launcher a partir do código deles."), "#5BC236"),
        JaxeNvidia.Key => new(JaxeNvidia.Key, "jaxe NVIDIA", _cfg.VamdOwner, _cfg.VamdRepo, "GPL-3.0", ["NVIDIA RTX", "DLSS", "Frame Gen", T("EM TESTE")],
            T("O jaxe com DLSS e geração de quadros para placas NVIDIA RTX (versão nova, em teste). Sai na mesma release do VIctory AMD (o trabalho NVIDIA é do toto) e fica numa pasta só dele, com os saves separados."), "#76B900"), // o verde do jaxe.ps1 NVIDIA
        "vamd" => new("vamd", "VIctory AMD", _cfg.VamdOwner, _cfg.VamdRepo, "GPL-3.0", ["AMD RX 6000+", "FSR 4"],
            T("Uma versão do RAZDA4A XEN com FSR 4 também nas RX 6000/7000, ajuste automático para a placa e mouse e teclado no carro. Desde 01/12/2026 se chama jaxe."), "#D8434F"),
        _ => new("nvidia", "Victory NVIDIA", _cfg.Owner, _cfg.Repo, "GPL-3.0", ["NVIDIA RTX", "GTX 16", "DLSS", "Frame Gen"],
            T("O port mais usado: feito para placas NVIDIA RTX e GTX 16, com DLSS, geração de quadros e o menu F1 completo."), "#338CED"),
    };

    /// <summary>Todos os ports do launcher (o mod menu não vale para o mandy, que tem o trainer dele no F4).</summary>
    /// <summary>Os ports de Windows (no Linux não abrem: são programas de Windows).</summary>
    private static readonly string[] WindowsPorts = ["nvidia", "amd", "sixmoon", Donnie.Key, Donnie.AmdKey, Darner.Key, "coolfox", "foxhound", "vamd", "mandy", "scarlett", "revictory", Revive.Key, OldWolf.Key, Larp.Key, Larp.AmdKey, Larp.IceKey, Larp.DilihKey, Larp.VodkaKey, Larp.VodkaContKey, Larp.TequilaKey, Larp.ClancyKey, Larp.SherexKey, Larp.WhiskeyKey, Larp.VodkaRdnaKey, Larp.KovakKey, Larp.YotikzKey, Larp.PalmlineKey, Larp.LarpMbKey, Larp.KelvaroqKey, Larp.RadeonCityKey, Larp.GellhornKey, Larp.Coop4Key, Larp.Sixmoon3Key, Larp.AlphaKey, Larp.AlphaAmdKey, Bogdy.Key, MiniVi.Key, Turing.Key, Leila.Key, Whiplash.AmdKey, Whiplash.NvidiaKey];

    /// <summary>
    /// Ports que saíram do launcher (pedido do Rafa, 08/12: quase ninguém jogava; partidas em 14 dias, abertos agora):
    /// SandBar 175/0, jaxe NVIDIA 91/0, Belobug 47/0. Não aparecem mais; quem estava num deles vai para o port do lado
    /// (o valor), uma vez, com um aviso. O código deles ainda está no launcher, parado, e as versões continuam nos backups.
    /// </summary>
    internal static readonly Dictionary<string, string> RemovedPorts = new()
    {
        [SandBar.Key] = Larp.Key,
        [JaxeNvidia.Key] = Larp.Key,
        [Belobug.Key] = Larp.AmdKey,
    };

    /// <summary>
    /// Os ports deste sistema. No Linux: o VIctory xmem, o larp-xmem e o PengVIn (feitos para ele) e os da família do larp, que rodam
    /// pelo Proton da Steam (<see cref="Proton"/>); os outros abrem por janelas e scripts de Windows. No Windows, todos
    /// menos os de Linux.
    /// </summary>
    internal static string[] AllPorts => Xmem.Available && !PreviewMode ? LinuxPorts : WindowsPorts;

    public static readonly string[] LinuxPorts = ["xmem", LarpXmem.Key, PengVin.Key, .. WindowsPorts.Where(Larp.Is)];

    private static Bitmap? _mandyLogo;
    /// <summary>A logo do mandy (do README deles): no banner e na miniatura da barra lateral.</summary>
    private static Bitmap? MandyLogo()
    {
        if (_mandyLogo is not null) return _mandyLogo;
        try { _mandyLogo = new Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://LauncherDoRafa/Assets/mandy-logo.png"))); } catch { }
        return _mandyLogo;
    }

    private static readonly Dictionary<string, Bitmap?> Brand = [];
    /// <summary>Uma imagem de Assets (a marca do Donnie: banner, ícone, logo), carregada uma vez.</summary>
    private static Bitmap? Asset(string file)
    {
        if (file.StartsWith("art/")) return LoadArt(file, 0);
        if (Brand.TryGetValue(file, out var b)) return b;
        try { b = new Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://LauncherDoRafa/Assets/" + file))); } catch { b = null; }
        return Brand[file] = b;
    }
    /// <summary>Redesign (beta): a arte de cada port, que ocupa a janela inteira. Artes de GTA VI do projeto do Luigi Brescacin no
    /// Behance, usadas com autorização do autor. O Donnie fica com a marca dele (null aqui).</summary>
    /// <summary>As artes do redesign (beta): p01..p79, do projeto "Grand Theft Auto VI" de Luigi Brescacin (Behance),
    /// usadas com a permissão do autor. As 36 primeiras são dos ports; as outras, das telas e dos atalhos.</summary>
    private static readonly string[] PortArtFiles = Enumerable.Range(1, 79).Select(i => "p" + i.ToString("00")).ToArray();
    private const int PortArtCount = 44; // uma a mais a cada port novo no fim da PortArtOrder (o 44º: o Tequila, com a p44)
    /// <summary>A arte de um port pela chave dele: o Victory NVIDIA fica com a primeira; os outros, cada um com a sua,
    /// sem repetir (a mesma chave dá sempre a mesma arte, na página, na lista e na biblioteca).</summary>
    /// <summary>
    /// RAM: as artes ficam num cache fraco (some da memória quando nenhuma tela usa mais) e os cartões pequenos usam
    /// a miniatura (DecodeToWidth): antes cada arte ficava inteira (1280x720, 3,7 MB) para sempre, até nos ícones.
    /// </summary>
    private static readonly Dictionary<string, WeakReference<Bitmap>> ArtCache = [];
    private static Bitmap? LoadArt(string file, int width)
    {
        var k = width + ":" + file;
        if (ArtCache.TryGetValue(k, out var w) && w.TryGetTarget(out var hit)) return hit;
        Bitmap b;
        try
        {
            using var s = Avalonia.Platform.AssetLoader.Open(new Uri("avares://LauncherDoRafa/Assets/" + file));
            b = width > 0 ? Bitmap.DecodeToWidth(s, width, Avalonia.Media.Imaging.BitmapInterpolationMode.MediumQuality) : new Bitmap(s);
        }
        catch { return null; }
        ArtCache[k] = new WeakReference<Bitmap>(b);
        return b;
    }
    /// <summary>A miniatura da arte do port (cartões da biblioteca, ícones, listas).</summary>
    private static Bitmap? PortThumbFor(string key, int width = 480) => PortArtFor(key) is null ? null : LoadArt(PortCardArtFile(key), width);
    /// <summary>A arte do cartão (biblioteca, listas): o Donnie com o banner; o Donnie Alpha com a capa dele.</summary>
    private static string PortCardArtFile(string key) => key is Larp.AlphaKey or Larp.AlphaAmdKey ? "donnie-capa.jpg" : PortArtFile(key);
    private static Bitmap? ArtThumbAt(int i, int width = 480) =>
        LoadArt("art/" + PortArtFiles[((i % PortArtFiles.Length) + PortArtFiles.Length) % PortArtFiles.Length] + ".jpg", width);

    private static Bitmap? PortArtFor(string key) => Asset(PortArtFile(key));
    private static string PortArtFile(string key)
    {
        // o Donnie com as artes dele (pedido do Rafa): o banner na página, na abertura e no "continuar jogando"
        if (key is Donnie.Key or Donnie.AmdKey or Larp.AlphaKey or Larp.AlphaAmdKey) return "donnie-banner.jpg";
        var order = PortArtOrder.Where(k => k is not (Donnie.Key or Donnie.AmdKey or Larp.AlphaKey or Larp.AlphaAmdKey) && k != "nvidia").ToList();
        var i = key == "nvidia" ? 0 : order.IndexOf(key) is var o and >= 0 ? o + 1 : -1;
        if (i < 0) { var h = 0; foreach (var c in key) h = (h * 31 + c) & 0x7FFFFFFF; i = 1 + h % (PortArtCount - 1); }
        return "art/" + PortArtFiles[i % PortArtCount] + ".jpg";
    }

    /// <summary>A arte do Donnie (a marca dele): o banner da página, o ícone da lista e a logo da biblioteca.</summary>
    private static Bitmap? DonnieBanner() => Asset("donnie-banner.jpg");
    private static Bitmap? DonnieIcon() => Asset("donnie-icon.png");
    private static Bitmap? DonnieLogo() => Asset("donnie-logo.png");
    /// <summary>A capa da biblioteca: a arte de capa do Donnie (já traz o nome).</summary>
    private static Bitmap? DonnieCover() => Asset("donnie-capa.jpg");

    private sealed record PortCard(Button Button, Image Cover, Ellipse Dot, Border Thumb);
    private readonly Dictionary<string, PortCard> _cards = [];

    /// <summary>A saúde de cada port (todas as placas, 14 dias): partidas e a parte que caiu ou não abriu.</summary>
    private readonly Dictionary<string, (double Rate, int Sessions, string? Best)> _portHealth = [];
    /// <summary>Quantos PCs jogaram cada port nos últimos 14 dias (de quem joga pelo launcher).</summary>
    private readonly Dictionary<string, int> _portPlayers = [];
    /// <summary>Da placa da pessoa no port escolhido (o /compat): PCs que jogaram e o FPS médio.</summary>
    private (string Port, int Pcs, double? Fps)? _myCompat;

    private static Bitmap? _banner;
    private static readonly Dictionary<string, Bitmap?> Covers = [];

    /// <summary>A capa do jogo (Assets/cover.jpg): a mesma para todos os ports, com o nome do port por cima.</summary>
    private static Bitmap? Cover()
    {
        if (_banner is not null) return _banner;
        try { _banner = new Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://LauncherDoRafa/Assets/cover.jpg"))); } catch { }
        return _banner;
    }

    private static readonly string[] PortColors = ["#FF2A6D", "#2E9BFF", "#FF8F3D", "#18B8A6", "#E0457B", "#C9A227", "#7C5CFF", "#3DDC97"];

    /// <summary>A cor do port na lista (pela posição dele na ordem de sempre: vizinhos nunca repetem a cor).</summary>
    internal static string PortTileColor(string port)
    {
        var i = StableArtIndex(port);
        if (i < 0) i = port.Aggregate(0, (a, c) => a + c);
        return PortColors[i % PortColors.Length];
    }

    /// <summary>As iniciais do port: "Victory NVIDIA" → VN, "sixmoon 3" → S3, "larp" → LA.</summary>
    internal static string PortInitials(string name)
    {
        var words = name.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "?";
        var text = words.Length == 1 ? (words[0].Length > 1 ? words[0][..2] : words[0]) : $"{words[0][0]}{words[1][0]}";
        return text.ToUpperInvariant();
    }

    /// <summary>A lista dos ports na barra lateral (os botões continuam os mesmos: clique, controle e "selected").</summary>
    private void BuildPortCards()
    {
        var buttons = new (Button B, string Port)[]
        {
            (VendorNvidiaBtn, "nvidia"), (VendorSixmoonBtn, "sixmoon"), (VendorDonnieBtn, Donnie.Key), (VendorDarnerBtn, Darner.Key), (VendorFoxhoundBtn, "foxhound"),
            (VendorAmdBtn, "amd"), (VendorVamdBtn, "vamd"), (VendorCoolFoxBtn, "coolfox"), (VendorMandyBtn, "mandy"), (VendorJaxeNvBtn, JaxeNvidia.Key), (VendorScarlettBtn, "scarlett"), (VendorReVictoryBtn, "revictory"), (VendorOldWolfBtn, OldWolf.Key), (VendorBelobugBtn, Belobug.Key), (VendorReviveBtn, Revive.Key), (VendorBogdyBtn, Bogdy.Key), (VendorLarpBtn, Larp.Key), (VendorLarpAmdBtn, Larp.AmdKey), (VendorLarpIceBtn, Larp.IceKey), (VendorLarpDilihBtn, Larp.DilihKey), (VendorVodkaBtn, Larp.VodkaKey), (VendorClancyBtn, Larp.ClancyKey), (VendorGellhornBtn, Larp.GellhornKey), (VendorSherexBtn, Larp.SherexKey), (VendorWhiskeyBtn, Larp.WhiskeyKey), (VendorVodkaContBtn, Larp.VodkaContKey), (VendorTequilaBtn, Larp.TequilaKey), (VendorVodkaRdnaBtn, Larp.VodkaRdnaKey), (VendorKovakBtn, Larp.KovakKey), (VendorYotikzBtn, Larp.YotikzKey), (VendorPalmlineBtn, Larp.PalmlineKey), (VendorLarpMbBtn, Larp.LarpMbKey), (VendorKelvaroqBtn, Larp.KelvaroqKey), (VendorRadeonCityBtn, Larp.RadeonCityKey), (VendorCoop4Btn, Larp.Coop4Key), (VendorSixmoon3Btn, Larp.Sixmoon3Key), (VendorAlphaBtn, Larp.AlphaKey), (VendorSandBarBtn, SandBar.Key), (VendorMiniViBtn, MiniVi.Key), (VendorTuringBtn, Turing.Key), (VendorLeilaBtn, Leila.Key), (VendorWhipAmdBtn, Whiplash.AmdKey), (VendorWhipNvBtn, Whiplash.NvidiaKey), (VendorXmemBtn, "xmem"), (VendorLarpXmemBtn, LarpXmem.Key), (VendorPengVinBtn, PengVin.Key),
        };
        foreach (var (b, port) in buttons)
        {
            b.IsVisible = AllPorts.Contains(port); // no Linux só o xmem; no Windows, todos menos ele
            var info = InfoOf(port);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var thumb = new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(11), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center,
                BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")), BorderThickness = new Thickness(1),
            };
            var cover = new Image { Source = PortThumbFor(port, 160) ?? Cover(), Stretch = Stretch.UniformToFill, Opacity = 0.75 }; // redesign: a arte do port (Luigi Brescacin)
            RenderOptions.SetBitmapInterpolationMode(cover, BitmapInterpolationMode.HighQuality);
            if (port == "mandy" && MandyLogo() is { } logo)
            {
                // a capa com a logo do mandy por cima
                var logoImg = new Image { Source = logo, Stretch = Stretch.Uniform, Margin = new Thickness(2) };
                RenderOptions.SetBitmapInterpolationMode(logoImg, BitmapInterpolationMode.HighQuality);
                thumb.Child = new Grid { Children = { cover, new Border { Background = new SolidColorBrush(Color.Parse("#8C0B0912")) }, logoImg } };
            }
            else if (port is Donnie.Key or Larp.AlphaKey && DonnieIcon() is { } icon)
            {
                // o Donnie com o ícone dele (a marca), no lugar da capa do jogo
                cover.Source = icon;
                cover.Opacity = 1;
                thumb.Child = cover;
            }
            else
            {
                // a capa do jogo de novo (pedido do Rafa, 11/12: imagem no lugar das iniciais), com a cor do port por
                // cima para diferenciar um do outro na lista. O Donnie fica com a arte dele.
                thumb.Width = 38; thumb.Height = 38;
                cover.Opacity = 1;
                thumb.Child = new Grid { Children = { cover, new Border { Background = new SolidColorBrush(Color.Parse(PortTileColor(port))) { Opacity = 0.12 } } } };
            }
            // uma sombra embaixo do ícone (fora do recorte dele), para ele descolar do fundo
            grid.Children.Add(new Border
            {
                CornerRadius = thumb.CornerRadius, VerticalAlignment = VerticalAlignment.Center,
                BoxShadow = BoxShadows.Parse("0 4 10 0 #A6000000"), Child = thumb,
            });
            var name = new TextBlock
            {
                Text = info.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#D9FFFFFF")),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 6, 0), TextTrimming = TextTrimming.CharacterEllipsis,
                Classes = { "navlabel" }, // some com a barra recolhida
            };
            Control label = name;
            if (port is Donnie.Key or Larp.AlphaKey)
            {
                // o Donnie em beta (verde-água da marca) e o Donnie Alpha (rosa do Donnie; um botão para NVIDIA e AMD): a
                // marca ao lado do nome. Em dois TextBlocks, e não em Inlines: o Avalonia 11 perde os Inlines quando o botão
                // muda de lista (SEUS PORTS / PRINCIPAIS) e o nome sumia.
                var alpha = port == Larp.AlphaKey;
                if (alpha) name.Text = "Donnie";
                name.Margin = new Thickness(0);
                var badge = new TextBlock
                {
                    Text = alpha ? "ALPHA" : "BETA", FontSize = 9, FontWeight = FontWeight.Black, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.Parse(alpha ? "#FF2F93" : "#24D6C5")), Margin = new Thickness(6, 1, 0, 0),
                };
                label = new StackPanel
                {
                    Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 6, 0),
                    Classes = { "navlabel" }, Children = { name, badge },
                };
            }
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);
            var dot = new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Color.Parse("#40FFFFFF")), VerticalAlignment = VerticalAlignment.Center, Classes = { "navlabel" } };
            ToolTip.SetTip(b, info.Name);
            Grid.SetColumn(dot, 2);
            grid.Children.Add(dot);
            b.Content = grid;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            // botão direito: as mesmas opções do "⋯" da biblioteca (atualizar sozinho, versão, pasta, desinstalar)
            var menuPort = port;
            b.ContextRequested += (_, e) =>
            {
                e.Handled = true;
                var target = menuPort == Donnie.Key && IsDonnieAmd ? Donnie.AmdKey : menuPort == Larp.AlphaKey && IsAlphaAmd ? Larp.AlphaAmdKey : menuPort; // o AMD (beta e Alpha) divide o botão
                OpenCardMenu(b, target, Avalonia.Controls.PlacementMode.RightEdgeAlignedTop);
            };
            _cards[port] = new PortCard(b, cover, dot, thumb);
        }
        // A estrutura e o filtro são locais; não precisam esperar a saúde dos ports chegar pela rede.
        SortSidebarPorts();
    }

    /// <summary>
    /// A saúde de um port, igual em todo lugar (a bolinha da lista de ports, a da capa na biblioteca, a linha embaixo da
    /// capa e a da página do port), com as mesmas faixas do painel (rateClass no painel.js): verde com 75% ou mais das
    /// partidas sem cair, amarelo de 50% a 75%, vermelho abaixo de 50%. Antes o verde ia só até 15% de quedas, e o larp
    /// aparecia verde no painel (85%) e amarelo aqui (11/12).
    /// </summary>
    private static (string Color, string Label) HealthLook(double rate, int sessions) =>
        sessions < 20 ? ("#99FFFFFF", T("Poucos dados ainda"))
        : !HealthWarn(rate) ? ("#3DDC97", F("Estável · {0}% sem cair", Math.Round(100 * (1 - rate))))
        : !HealthBad(rate) ? ("#FFC857", F("Com problemas · cai em {0}%", Math.Round(100 * rate)))
        : ("#FF5A6A", F("Instável · cai em {0}%", Math.Round(100 * rate)));

    /// <summary>Menos de 75% das partidas sem cair (o amarelo do painel).</summary>
    internal static bool HealthWarn(double rate) => Math.Round(100 * (1 - rate)) < 75;
    /// <summary>Menos de 50% das partidas sem cair (o vermelho do painel).</summary>
    internal static bool HealthBad(double rate) => Math.Round(100 * (1 - rate)) < 50;

    /// <summary>Atualiza a lista dos ports (o escolhido acende, as bolinhas de saúde) e o banner do port.</summary>
    private void ShowPortPage()
    {
        if (_cards.Count == 0) return;
        ApplySidebarVendor(); // o port aberto agora fica sempre à vista
        foreach (var (port, card) in _cards)
        {
            card.Cover.Opacity = port == PortKey ? 1 : 0.75;
            card.Thumb.BorderBrush = new SolidColorBrush(Color.Parse(port == PortKey ? "#FF2A6D" : "#22FFFFFF"));
            card.Thumb.BorderThickness = new Thickness(port == PortKey ? 2 : 1);
            if (_portHealth.TryGetValue(port, out var h) && h.Sessions >= 20)
            {
                card.Dot.Fill = new SolidColorBrush(Color.Parse(HealthLook(h.Rate, h.Sessions).Color));
                ToolTip.SetTip(card.Button, InfoOf(port).Name + " · " + HealthLook(h.Rate, h.Sessions).Label);
            }
        }
        var info = InfoOf(PortKey);
        var backup = OnlyBackup(PortKey);
        var newName = NewNameOf(PortKey);
        // redesign (maquete): só quem fez e de onde vem; o nome já está no título e a versão no cartão de jogar
        PortPageBy.Text = F("por {0}", info.Owner) + (backup ? "  ·  " + T("pelo backup do launcher") : "");
        ToolTip.SetTip(PortPageBy, info.Name + "  ·  " + PortPageBy.Text + (Installed?.Tag is { Length: > 0 } tag ? "  ·  " + tag : ""));
        PortPageTags.Children.Clear();
        // os avisos da origem vêm antes, na paleta do jogo (rosa e laranja do título), para quem passa o olho na capa
        var notices = new List<(string Text, string? Tip)>();
        // (o SÓ BACKUP virou o "pelo backup do launcher" do texto ao lado; a explicação fica na dica)
        if (backup) ToolTip.SetTip(PortPageBy, OnlyBackupTip(PortKey));
        if (newName is not null) notices.Add((F("AGORA: {0}", newName.ToUpperInvariant()), F("O port mudou de nome para {0}. O launcher já usa o nome novo e continua abrindo as versões antigas.", newName)));
        foreach (var (text, tip) in notices)
        {
            var chip = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#B307020F")), BorderBrush = new SolidColorBrush(Color.Parse("#FF6FA6")), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 6, 2),
                Child = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeight.Black, Foreground = new SolidColorBrush(Color.Parse("#FFA45C")) },
            };
            if (tip is not null) ToolTip.SetTip(chip, tip);
            PortPageTags.Children.Add(chip);
        }
        // redesign: as etiquetas viram a linha rosa em cima do nome (NVIDIA · DLSS · FRAME GEN), como na maquete
        // no máximo três, como na maquete: a marca da placa (sem a família) e o que o port tem; a lista inteira fica na dica
        var kick = new List<string>();
        foreach (var t in info.Tags.Select(t => t.ToUpperInvariant()))
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^(GTX|RTX|RX|ARC)\b")) continue; // GTX 16, RX 6000...: a família da placa
            var tt = kick.Count == 0 ? System.Text.RegularExpressions.Regex.Replace(t, @"\s+(RTX|GTX|RX)\b.*$", "") : t; // NVIDIA RTX → NVIDIA
            if (!kick.Contains(tt)) kick.Add(tt);
        }
        HeroKicker.Text = string.Join("  ·  ", kick.Take(3));
        ToolTip.SetTip(HeroKicker, string.Join("  ·  ", info.Tags));
        HeroKicker.IsVisible = HeroKicker.Text.Length > 0;
        foreach (var t in Array.Empty<string>())
        {
            var test = t == T("EM TESTE") || t == "BETA";
            PortPageTags.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse(test ? "#40FFC857" : "#2EFFFFFF")),
                CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 6, 2),
                Child = new TextBlock { Text = t, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(test ? "#FFD166" : "White")) },
            });
        }
        // o Donnie tem a caixa PLACA DE VÍDEO ao lado do MOD MENU, e a estabilidade não cabe mais ao lado dos botões:
        // vai para a linha das etiquetas, com a mesma cor e o mesmo texto (no Donnie AMD sem partidas ainda, "NOVO").
        // O Donnie Alpha tem a mesma caixa NVIDIA/AMD, então vale o mesmo para ele (09/12)
        if (IsDonnieAny || IsAlpha)
        {
            PortPageHealthBox.IsVisible = false;
            var known = _portHealth.TryGetValue(PortKey, out var dh) && dh.Sessions > 0;
            var (dcolor, dlabel) = known ? HealthLook(dh.Rate, dh.Sessions) : ("#24D6C5", T("NOVO · juntando dados"));
            if (known && dlabel.Contains(" · ")) dlabel = dlabel[(dlabel.IndexOf(" · ") + 3)..]; // redesign: "97% sem cair"
            var pill = new Border
            {
                Background = new SolidColorBrush(Color.Parse(dcolor)) { Opacity = 0.18 }, CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 2), Margin = new Thickness(4, 0, 6, 2),
                Child = new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6,
                    Children =
                    {
                        new Avalonia.Controls.Shapes.Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Color.Parse(dcolor)), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
                        new TextBlock { Text = dlabel, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
                    },
                },
            };
            ToolTip.SetTip(pill, known
                ? F("Nos últimos 14 dias, de quem joga pelo launcher: {0} partidas, {1}% caíram ou não abriram (fechar o jogo cedo não conta).",
                    dh.Sessions.ToString("N0", Tr.Culture), Math.Round(100 * dh.Rate))
                : T("Ainda não há partidas suficientes deste pacote no painel do launcher: a estabilidade aparece aqui assim que chegarem."));
            pill.Margin = new Thickness(0, 0, 6, 2);
            PortPageTags.Children.Insert(0, pill);
        }
        else if (_portHealth.TryGetValue(PortKey, out var health))
        {
            var (color, label) = HealthLook(health.Rate, health.Sessions);
            PortPageHealth.Text = label.Contains(" · ") ? label[(label.IndexOf(" · ") + 3)..] : label; // "94% sem cair"
            PortPageHealthDot.Fill = new SolidColorBrush(Color.Parse(color));
            PortPageHealthBox.Background = new SolidColorBrush(Color.Parse(color)) { Opacity = 0.16 };
            PortPageHealthBox.IsVisible = true;
            SetHeroStars(health.Rate, health.Sessions);
            ToolTip.SetTip(PortPageHealthBox, F("Nos últimos 14 dias, de quem joga pelo launcher: {0} partidas, {1}% caíram ou não abriram (fechar o jogo cedo não conta).",
                health.Sessions.ToString("N0", Tr.Culture), Math.Round(100 * health.Rate)));
        }
        else { PortPageHealthBox.IsVisible = false; SetHeroStars(0, 0); }
        // no Donnie não: a versão nova precisa de quem teste, e as antigas "caem" menos só por não contarem a queda
        // (ver LoadRecommendAsync)
        PortPageStats.Text = !IsDonnieAny && !IsAlpha && _portHealth.TryGetValue(PortKey, out var hb) && hb.Best is { Length: > 0 } best ? F("Mais estável: {0}", best) : "";
        PortPageStats.IsVisible = PortPageStats.Text.Length > 0;
        PortVideosChanged();
        UpdatePlayCard();
        if (LibraryShown) RefreshContinue(); // a saúde chegou com a biblioteca aberta (a grade se refaz quando chegar tudo)
    }

    /// <summary>A ordem de sempre (quando ainda não tem dados).</summary>
    /// <summary>
    /// A ordem que dá a arte, a cor e as imagens dos atalhos de cada port. NUNCA reordenar nem inserir no meio: port novo
    /// entra só no FIM. Antes era a DefaultPortOrder, e cada port novo no meio dela empurrava a arte de todos os de depois
    /// (na 4.5.1 o ReVIve deu ao VODKA a arte do larp DILIH). Até o xmem/LarpXmem é a ordem da 4.5.0, a das capas de sempre.
    /// </summary>
    public static readonly string[] PortArtOrder = [Donnie.Key, Donnie.AmdKey, Larp.AlphaKey, Larp.AlphaAmdKey, "nvidia", Darner.Key, "sixmoon", "foxhound", "amd", "vamd", "coolfox", "mandy", JaxeNvidia.Key, "scarlett", "revictory", OldWolf.Key, Belobug.Key, Larp.Key, Larp.AmdKey, Larp.IceKey, Larp.DilihKey, Larp.VodkaKey, Larp.ClancyKey, Larp.SherexKey, Larp.GellhornKey, Larp.Coop4Key, Larp.Sixmoon3Key, Bogdy.Key, SandBar.Key, MiniVi.Key, Turing.Key, Leila.Key, Whiplash.AmdKey, Whiplash.NvidiaKey, "xmem", LarpXmem.Key,
        Revive.Key, Larp.WhiskeyKey, Larp.VodkaRdnaKey, Larp.KovakKey, Larp.YotikzKey, Larp.PalmlineKey, Larp.LarpMbKey, Larp.KelvaroqKey, Larp.RadeonCityKey, PengVin.Key, Larp.VodkaContKey, Larp.TequilaKey];
    /// <summary>A posição fixa do port na PortArtOrder (-1 se não está nela).</summary>
    public static int StableArtIndex(string port) => Array.IndexOf(PortArtOrder, port);
    public static string PortArtFileFor(string key) => PortArtFile(key);
    public static bool IsWindowsPort(string key) => WindowsPorts.Contains(key);

    private static readonly string[] DefaultPortOrder = [Donnie.Key, Donnie.AmdKey, Larp.AlphaKey, Larp.AlphaAmdKey, "nvidia", Darner.Key, "sixmoon", "foxhound", "amd", "vamd", "coolfox", "mandy", JaxeNvidia.Key, "scarlett", "revictory", Revive.Key, OldWolf.Key, Belobug.Key, Larp.Key, Larp.AmdKey, Larp.IceKey, Larp.DilihKey, Larp.VodkaKey, Larp.VodkaContKey, Larp.TequilaKey, Larp.ClancyKey, Larp.SherexKey, Larp.WhiskeyKey, Larp.VodkaRdnaKey, Larp.KovakKey, Larp.YotikzKey, Larp.PalmlineKey, Larp.LarpMbKey, Larp.KelvaroqKey, Larp.RadeonCityKey, Larp.GellhornKey, Larp.Coop4Key, Larp.Sixmoon3Key, Bogdy.Key, SandBar.Key, MiniVi.Key, Turing.Key, Leila.Key, Whiplash.AmdKey, Whiplash.NvidiaKey, "xmem", LarpXmem.Key, PengVin.Key];

    /// <summary>
    /// Os ports do mais estável para o menos (a parte das partidas que caiu ou não abriu, 14 dias, de quem joga pelo
    /// launcher). Os com poucos dados (menos de 20 partidas) vão para o fim, na ordem de sempre. O Donnie, o port do
    /// próprio launcher, fica sempre em primeiro.
    /// </summary>
    private string[] RankedPorts() =>
        DefaultPortOrder.Where(AllPorts.Contains)
            .Select((p, i) => (p, i, h: _portHealth.TryGetValue(p, out var h) && h.Sessions >= 20 ? h.Rate : double.MaxValue))
            .OrderBy(x => !IsTopKey(x.p)) // o Donnie (beta, AMD e Alpha) fixo no topo
            .ThenBy(x => OnlyBackup(x.p)) // os que perderam o repositório oficial (só pelo backup) depois dos que continuam
            .ThenBy(x => x.h).ThenBy(x => x.i).Select(x => x.p).ToArray();

    /// <summary>O launcher conferiu que a placa principal não tem mesh shaders (RX 580, GTX 10...).</summary>
    private bool NoMeshShaders => !PreviewMode && _settings.MeshShaderChecks.TryGetValue(GpuInfo.Current, out var hasMesh) && !hasMesh;

    private static bool IsDonnieKey(string p) => p is Donnie.Key or Donnie.AmdKey;

    /// <summary>
    /// Os ports fixos no topo da lista, nunca arquivados: o Donnie beta (com o Donnie AMD no mesmo botão) e, logo abaixo,
    /// o Donnie Alpha (NVIDIA e AMD).
    /// </summary>
    private static bool IsTopKey(string p) => IsDonnieKey(p) || Larp.IsAlpha(p);

    private int PlayersOf(string p) => _portPlayers.TryGetValue(p, out var n) ? n : 0;
    private int SessionsOf(string p) => _portHealth.TryGetValue(p, out var h) ? h.Sessions : 0;

    /// <summary>
    /// Quem entra em PRINCIPAIS: os ports do mais jogado para o menos (PCs que jogaram nos últimos 14 dias; no empate,
    /// partidas). Sem dados do painel ainda: a ordem de sempre.
    /// </summary>
    private List<string> PopularPorts()
    {
        var order = DefaultPortOrder.ToList();
        return AllPorts.Where(p => !IsTopKey(p))
            .OrderByDescending(PlayersOf).ThenByDescending(SessionsOf).ThenBy(p => order.IndexOf(p)).ToList();
    }

    /// <summary>
    /// A ordem dentro de PRINCIPAIS: a média da posição em jogadores e da posição em estabilidade (a parte das
    /// partidas que caiu ou não abriu; com menos de 20 partidas, depois dos outros). No empate, o mais jogado.
    /// </summary>
    private List<string> MainOrder(IEnumerable<string> ports)
    {
        var list = ports.ToList();
        var byPlayers = PopularPorts().Where(list.Contains).ToList();
        var byStability = list.OrderBy(p => _portHealth.TryGetValue(p, out var h) && h.Sessions >= 20 ? h.Rate : double.MaxValue)
            .ThenBy(p => byPlayers.IndexOf(p)).ToList();
        var ranked = list.OrderBy(p => byPlayers.IndexOf(p) + byStability.IndexOf(p)).ThenBy(p => byPlayers.IndexOf(p)).ToList();
        // a ordem que a pessoa arrastou vale primeiro; um port instalado depois entra no fim, na ordem do ranking
        return SidebarDrag.Apply(ranked, _settings.SidebarOrder);
    }

    /// <summary>
    /// PRINCIPAIS: todos os ports, menos os que a pessoa arquivou (botão direito > Arquivar). Antes o ranking escolhia
    /// 5, e fixar um port puxava outro junto (fixar o Victory NVIDIA trazia o Whiplash NVIDIA, 04/12): agora a pessoa
    /// decide com um botão só (pedido do Rafa, 04/12). O Donnie (NVIDIA e AMD) nunca é arquivado.
    /// </summary>
    private HashSet<string> MainPorts()
    {
        return [Donnie.Key, Donnie.AmdKey, Larp.AlphaKey, Larp.AlphaAmdKey, .. AllPorts.Where(p => !IsTopKey(p) && !IsArchived(p))];
    }

    /// <summary>
    /// Os ports quase sem ninguém jogando: começam em ANTIGOS (recolhido), e não em PRINCIPAIS. Continuam instaláveis
    /// e jogáveis; quem quiser traz de volta (botão direito > Desarquivar). Pedido do Rafa, 08/12, pelos números do
    /// servidor: partidas nos últimos 14 dias / com o port aberto agora (de 731 online). Os que ficaram em PRINCIPAIS:
    /// larp 16298/395, Victory NVIDIA 16332/37, sixmoon 13871/32, VIctory AMD 12843/34, Donnie 11025/30, larp AMD
    /// 6552/138, XEN 4979/15, Donnie AMD 4815/17, Darner 4385/5, Old Wolf 1542/23.
    /// </summary>
    internal static readonly HashSet<string> OldPorts =
    [
        "foxhound",          // 3341 / 1
        "coolfox",           // 2032 / 0
        Whiplash.NvidiaKey,  // 1797 / 1
        "mandy",             // 1444 / 0 (saiu do GitHub; compilado da cópia do GTA HUB)
        Leila.Key,           // 1397 / 0
        Whiplash.AmdKey,     // 1097 / 0
        "scarlett",          //  872 / 1
        "revictory",         //  547 / 0
        Turing.Key,          //  496 / 0
        MiniVi.Key,          //  416 / 0
    ];

    /// <summary>O port está em ANTIGOS: a pessoa arquivou, ou o launcher pôs lá e ela não trouxe de volta (o Donnie nunca).</summary>
    private bool IsArchived(string port) => !IsTopKey(port)
        && (_settings.SidebarUnpinned.Contains(port) || (OldPorts.Contains(port) && !_settings.SidebarKept.Contains(port)));

    /// <summary>Arquiva o port (vai para ANTIGOS, recolhido) ou o devolve para PRINCIPAIS.</summary>
    private void SetArchived(string port, bool archived)
    {
        _settings.SidebarUnpinned.Remove(port);
        _settings.SidebarKept.Remove(port);
        if (archived) _settings.SidebarUnpinned.Add(port);
        else if (OldPorts.Contains(port)) _settings.SidebarKept.Add(port); // um dos ANTIGOS do launcher: fica em PRINCIPAIS
        _settings.Save();
        RefreshSidebarPlaces();
    }

    private void RefreshSidebarPlaces()
    {
        SortSidebarPorts();
        if (LibraryShown) BuildLibrary();
    }

    /// <summary>
    /// A opção do botão direito (e do "⋯" da biblioteca): Arquivar, ou Desarquivar quem já está em ARQUIVADOS. O Donnie
    /// não tem: ele fica sempre no topo.
    /// </summary>
    private void AddSidebarPlaceItems(StackPanel box, string port, Flyout fly)
    {
        if (IsTopKey(port)) return;
        var archived = IsArchived(port);
        if (IsWanted(port) && !IsPortInstalled(port))
            box.Children.Add(MenuItem(T("➖ Tirar do menu (continua na Biblioteca)"), () => { fly.Hide(); Unwant(port); }, icon: IcoRemove));
        box.Children.Add(archived
            ? MenuItem(T("📤 Desarquivar (voltar para INSTALADOS)"), () => { fly.Hide(); SetArchived(port, false); }, icon: IcoUnarchive)
            : MenuItem(T("🗄️ Arquivar"), () => { fly.Hide(); SetArchived(port, true); }, icon: IcoArchive));
        box.Children.Add(MenuLine());
    }

    private Border? _mainHeader;
    private Border? _moreHeader;
    private TextBlock? _moreHeaderText;
    private Panel? _emptyHint;
    private Button? _addPortsBtn;

    /// <summary>Os títulos PRINCIPAIS e ARQUIVADOS da lista (feitos uma vez).</summary>
    private void MakeSidebarHeaders()
    {
        if (_mainHeader is not null) return;
        TextBlock Label(string text) => new()
        {
            Text = text, FontSize = 10, FontWeight = FontWeight.Black, LetterSpacing = 1.6, Foreground = new SolidColorBrush(Color.Parse("#9A93AB")),
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        _mainHeader = new Border { Classes = { "navlabel" }, Margin = new Thickness(8, 8, 4, 2), Child = Label(T("INSTALADOS")) };
        // dentro de um painel: quem liga e desliga é o painel, e o texto continua sumindo com a barra recolhida (a
        // classe navlabel), o que um IsVisible posto direto nele impediria
        _emptyHint = new Panel
        {
            Children =
            {
                new TextBlock
                {
                    Text = T("Os ports que você instalar pela Biblioteca aparecem aqui."), FontSize = 11, LineHeight = 15, TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.Parse("#B8B2C6")), Margin = new Thickness(8, 8, 4, 2), Classes = { "navlabel" },
                },
            },
        };
        var pink = new SolidColorBrush(Color.Parse("#FF7AA2"));
        _addPortsBtn = new Button
        {
            Classes = { "nav" }, Margin = new Thickness(0, 2, 0, 0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Children =
                {
                    new Avalonia.Controls.Shapes.Path { Width = 14, Height = 14, Stretch = Stretch.Uniform, Stroke = pink, StrokeThickness = 1.8, Data = Geometry.Parse("M7,1 L7,13 M1,7 L13,7") },
                    new TextBlock { Text = T("Adicionar ports"), FontSize = 12, FontWeight = FontWeight.Bold, Foreground = pink, VerticalAlignment = VerticalAlignment.Center, Classes = { "navlabel" } },
                },
            },
        };
        ToolTip.SetTip(_addPortsBtn, T("Os outros ports ficam na Biblioteca: instale um e ele aparece aqui."));
        _addPortsBtn.Click += (_, _) => { _libFilter = "all"; ShowLibrary(); };
        _moreHeaderText = Label("");
        _moreHeaderText.Foreground = new SolidColorBrush(Color.Parse("#B3FF7AA2"));
        var more = new Button
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0, 2), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Content = _moreHeaderText,
        };
        ToolTip.SetTip(more, T("Os ports pouco jogados e os que você arquivou (botão direito > Arquivar). Clique para mostrar ou esconder."));
        more.Click += (_, _) => ToggleMorePorts();
        _moreHeader = new Border { Classes = { "navlabel" }, Margin = new Thickness(8, 10, 4, 2), Child = more };
    }

    /// <summary>Abre ou fecha ARQUIVADOS (na lista e na biblioteca) e guarda a escolha.</summary>
    private void ToggleMorePorts()
    {
        _settings.SidebarMoreOpen = !_settings.SidebarMoreOpen;
        _settings.Save();
        ApplySidebarVendor();
        if (LibraryShown) BuildLibrary();
    }

    /// <summary>
    /// A barra lateral: o Donnie, INSTALADOS e ARQUIVADOS, cada parte do mais estável para o menos
    /// (os mesmos botões, só mudam de lugar).
    /// </summary>
    private void SortSidebarPorts()
    {
        if (_cards.Count == 0 || _cards.Values.First().Button.Parent is not StackPanel list) return;
        MakeSidebarHeaders();
        var main = MainPorts();
        var ranked = RankedPorts().Where(_cards.ContainsKey).ToList();
        var wanted = new List<Control>();
        // o Donnie beta primeiro e o Donnie Alpha logo abaixo, sempre nessa ordem
        wanted.AddRange(ranked.Where(IsTopKey).OrderBy(p => Array.IndexOf(DefaultPortOrder, p)).Select(p => _cards[p].Button));
        wanted.Add(_mainHeader!);
        // PRINCIPAIS na ordem do ranking (jogadores e estabilidade), os fixados junto, cada um no lugar dele
        wanted.AddRange(MainOrder(main.Where(p => !IsTopKey(p) && _cards.ContainsKey(p))).Select(p => _cards[p].Button));
        wanted.Add(_emptyHint!);
        wanted.Add(_addPortsBtn!);
        wanted.Add(_moreHeader!);
        wanted.AddRange(ranked.Where(IsArchived).Select(p => _cards[p].Button));
        // os botões fora da ordem (o xmem no Windows, escondido) ficam no fim, como estavam
        wanted.AddRange(list.Children.OfType<Button>().Where(b => !wanted.Contains(b)).ToList());
        ApplySidebarVendor();
        if (list.Children.SequenceEqual(wanted)) return;
        list.Children.Clear();
        list.Children.AddRange(wanted);
    }

    /// <summary>
    /// O filtro da lista da esquerda (report #30, 04/12: "minha placa é NVIDIA e não quero ver os ports da AMD"). Só
    /// esconde os botões: o port aberto agora fica sempre à vista, e a biblioteca continua com todos. O Donnie (NVIDIA e
    /// AMD), o port principal do launcher, fica sempre no topo, seja qual for o filtro (pedido do Rafa, 04/12).
    /// </summary>
    /// <summary>O port tem uma versão instalada na pasta do jogo escolhida.</summary>
    private bool IsPortInstalled(string port) => HasFolder && _settings.InstalledFor(_settings.GamePath, port) is not null;

    private void ApplySidebarVendor()
    {
        // a lista só tem o Donnie e os instalados: o filtro por placa (TODOS / NVIDIA / AMD) saiu do menu e fica na Biblioteca
        var want = "";
        var installedShown = 0;
        var wantedShown = 0;
        bool ByCard(string port) => want is not ("nvidia" or "amd") || IsTopKey(port) || port == PortKey || VendorOf(port) is "both" || VendorOf(port) == want;
        var open = _settings.SidebarMoreOpen;
        var more = 0;
        foreach (var (port, card) in _cards)
        {
            // só os ports deste sistema (no Windows, o xmem, que é de Linux, voltou a aparecer com o filtro novo da 3.0.98)
            // Fora o Donnie (fixo no topo), a lista só tem os ports instalados: com 29 ports ela ficava cheia de port que
            // a pessoa nunca abriu (pedido do Rafa, 11/12). Os outros ficam na Biblioteca; o port aberto agora continua
            // à vista enquanto a página dele está aberta, mesmo sem instalar.
            var here = IsTopKey(port) || IsPortInstalled(port) || IsWanted(port) || (port == PortKey && !LibraryShown);
            var shown = AllPorts.Contains(port) && ByCard(port) && here;
            var inMore = IsArchived(port);
            if (shown && !inMore && !IsTopKey(port)) installedShown++;
            if (shown && inMore) more++;
            if (shown && !inMore && IsWanted(port) && !IsPortInstalled(port)) wantedShown++;
            // em ARQUIVADOS recolhido, só o port aberto agora continua à vista
            card.Button.IsVisible = shown && (!inMore || open || port == PortKey);
        }
        if (_moreHeaderText is not null && _moreHeader is not null)
        {
            _moreHeaderText.Text = (open ? "▾ " : "▸ ") + T("ANTIGOS") + $" · {more}";
            _moreHeader.IsVisible = more > 0;
        }
        if (_mainHeader?.Child is { } mainLabel)
        {
            mainLabel.IsVisible = installedShown > 0;
            // com algum port marcado na escolha e ainda não instalado, "INSTALADOS" seria mentira
            if (mainLabel is TextBlock label) label.Text = wantedShown > 0 ? T("NA SUA LISTA") : T("INSTALADOS");
        }
        if (_emptyHint is not null) _emptyHint.IsVisible = installedShown == 0 && more == 0;
        SidebarVendorText.Text = want switch { "nvidia" => "NVIDIA ▾", "amd" => "AMD ▾", _ => T("TODOS ▾") };
        ToolTip.SetTip(SidebarVendorBtn, want switch
        {
            "nvidia" => T("Mostrando só os ports para NVIDIA. Clique para trocar."),
            "amd" => T("Mostrando só os ports para AMD. Clique para trocar."),
            _ => T("Mostrando todos os ports. Clique para ver só os da sua placa."),
        });
    }

    /// <summary>Todos → a marca da placa do PC (ou NVIDIA) → a outra → todos.</summary>
    private void CycleSidebarVendor()
    {
        var first = SuggestedGpu() == "amd" ? "amd" : "nvidia";
        var second = first == "amd" ? "nvidia" : "amd";
        _settings.SidebarVendor = _settings.SidebarVendor == "" ? first : _settings.SidebarVendor == first ? second : "";
        _settings.Save();
        ApplySidebarVendor();
    }

    // ------------------------------------------------------------------ a origem de cada port

    /// <summary>O que aconteceu com o repositório oficial de cada port (pela página do GitHub, sem a cota da API).</summary>
    private readonly Dictionary<string, (GitHub.RepoState State, string? NewName)> _origins = [];

    /// <summary>O repositório oficial do port saiu do ar (apagado, privado ou bloqueado): ele só vem do backup do launcher.</summary>
    private bool OnlyBackup(string port) => _origins.TryGetValue(port, out var o) && o.State is GitHub.RepoState.Gone or GitHub.RepoState.Blocked;

    /// <summary>
    /// O nome novo de um port que mudou de nome (o VIctory AMD virou jaxe), para a etiqueta. null = o mesmo. Só o dono
    /// mudou (o repositório foi para outra conta com o mesmo nome): não é nome novo (o larp aparecia "AGORA: LARP", 08/12).
    /// </summary>
    private string? NewNameOf(string port)
    {
        if (port == "vamd") return "jaxe";
        if (!_origins.TryGetValue(port, out var o) || o is not { State: GitHub.RepoState.Renamed, NewName: { } n }) return null;
        var name = n[(n.IndexOf('/') + 1)..];
        return name.Equals(InfoOf(port).Repo, StringComparison.OrdinalIgnoreCase) || name.Equals(InfoOf(port).Name, StringComparison.OrdinalIgnoreCase) ? null : name;
    }

    /// <summary>A explicação do "SÓ BACKUP" (dica da etiqueta e do cartão).</summary>
    private string OnlyBackupTip(string port) =>
        (_origins.TryGetValue(port, out var o) && o.State == GitHub.RepoState.Blocked
            ? F("O repositório oficial do {0} foi bloqueado no GitHub.", InfoOf(port).Name)
            : F("O repositório oficial do {0} saiu do GitHub (apagado ou fechado).", InfoOf(port).Name))
        + " " + T("O launcher instala e atualiza pelas versões guardadas no backup dele (em VERSÕES dá para escolher qualquer uma). Versão nova só se o autor voltar a publicar.");

    /// <summary>Confere a origem de cada port (uma vez por abertura) e reorganiza a lista: os que só têm backup vão para o fim.</summary>
    private async Task LoadPortOriginsAsync()
    {
        var changed = false;
        foreach (var port in AllPorts)
        {
            if (port == Larp.VodkaContKey) continue; // mora no GTA HUB, nunca esteve no GitHub: o 404 de lá viraria "saiu do GitHub"
            var info = InfoOf(port);
            try
            {
                var state = await GitHub.RepoStateAsync(info.Owner, info.Repo, _cts.Token);
                if (state.State == GitHub.RepoState.Unknown) continue; // sem resposta: não marca nada
                if (_origins.TryGetValue(port, out var had) && had == state) continue;
                _origins[port] = state;
                changed = true;
            }
            catch (OperationCanceledException) { return; }
            catch { /* segue */ }
        }
        if (!changed) return;
        ShowPortPage();
        SortSidebarPorts();
        BuildLibraryFilters(); // o filtro "Só backup" aparece mesmo com a biblioteca fechada
        if (LibraryShown) BuildLibrary();
    }

    /// <summary>A saúde dos 6 ports (o /recomenda de cada um: todas as placas, 14 dias). Sem servidor: os cartões ficam sem bolinha.</summary>
    private async Task LoadPortHealthAsync()
    {
        if (!Online.Enabled(_cfg)) return;
        var gpu = Uri.EscapeDataString(GpuName());
        foreach (var port in AllPorts)
        {
            try
            {
                using var doc = await GitHub.Http.GetFromJsonAsync<System.Text.Json.JsonDocument>(
                    $"{_cfg.OnlineUrl.TrimEnd('/')}/recomenda?gpu={gpu}&port={port}", _cts.Token);
                if (doc is null) continue;
                int sessions = 0, failed = 0;
                foreach (var v in doc.RootElement.GetProperty("versions").EnumerateArray())
                {
                    sessions += v.GetProperty("sessions").GetInt32();
                    failed += v.TryGetProperty("failed", out var f) && f.ValueKind == System.Text.Json.JsonValueKind.Number ? f.GetInt32() : 0;
                }
                var best = doc.RootElement.TryGetProperty("best_version", out var b) ? b.GetString() : null;
                _portHealth[port] = (sessions > 0 ? (double)failed / sessions : 0, sessions, best);
                // jogadores: o total do servidor ("pcs"); servidor antigo: o da versão com mais PCs (o mínimo certo)
                _portPlayers[port] = doc.RootElement.TryGetProperty("pcs", out var pcsTotal) && pcsTotal.ValueKind == System.Text.Json.JsonValueKind.Number
                    ? pcsTotal.GetInt32()
                    : doc.RootElement.GetProperty("versions").EnumerateArray()
                        .Select(v => v.TryGetProperty("pcs", out var vp) && vp.ValueKind == System.Text.Json.JsonValueKind.Number ? vp.GetInt32() : 0)
                        .DefaultIfEmpty(0).Max();
                ShowPortPage();
            }
            catch (OperationCanceledException) { return; }
            catch { /* sem dados desse port: segue */ }
        }
        // com todos os dados: a lista do mais estável (uma vez só, para não pular enquanto chegam)
        SortSidebarPorts();
        if (LibraryShown) BuildLibrary();
    }
}
