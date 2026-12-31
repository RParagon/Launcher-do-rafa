namespace LauncherDoRafa;

/// <summary>
/// O que a página MODS mostra de cada mod além da receita: a categoria (as abas, como as do PortWatch), o texto completo dos
/// detalhes e as teclas (para os detalhes e para a tela TECLAS do port, junto com as do port). Os textos saem do README de
/// cada autor (conferidos em 15/12/2026).
/// </summary>
public static partial class ExtraMods
{
    /// <summary>Uma linha das teclas: o que faz, as teclas (os nomes da tela TECLAS) e uma dica (o controle, onde fica).</summary>
    public sealed record KeyRow(string Label, string[] Keys, string Hint = "");

    /// <summary>As categorias, na ordem das abas (as do PortWatch, sem a de launchers).</summary>
    public static readonly (string Key, string Label, string Blurb)[] Categories =
    [
        ("menus", "Mod menus", "Menus e trainers do modo história"),
        ("diversao", "Diversão", "Poderes, carreiras, personagens e coisas malucas"),
        ("visual", "Visual e câmera", "Câmeras, luzes e o jeito que o jogo aparece"),
        ("correcoes", "Correções", "Desempenho, controles e consertos"),
        ("base", "Base para mods", "O que outros mods precisam para rodar"),
        ("multiplayer", "Multiplayer", "Co-op e servidores"),
        ("outros", "Outros", "Rádio, conquistas e o resto"),
    ];

    /// <summary>As categorias do mod, a principal primeiro (um mod de menu com co-op fica nas duas abas, como no PortWatch).</summary>
    public static string[] CategoriesOf(string id) => id switch
    {
        "kerosene" or "vimenu" => ["menus"],
        "menyoo" => ["menus", "multiplayer"],
        "vise" => ["base", "menus"],
        "protagonist-swap" or "larpfpv" or "flying-cars" or "hvt-contracts" or "quicksilver" or "prone-firing"
            or "open-all-interiors" or "modmee" or "sorry-officer" or "leonida-fpv" or "vice-unbound"
            or "taxi" or "street-scene" or "no-honor" or "heavy-weight"
            or WebShooters.ModId or "helpme" or "bank-heist" or "rent-mod" or "overkill" or "saved-outfits" or "mirror-styles" or "trunk-outfits" or "persistent-makeup"
            or "vice-living" or "extended-shops" or "real-death" => ["diversao"],
        "vicecam" or "fp-drivecam" or "nofilter" or "native-first-person" or "gps-hud" or "district-logos" or "drivehud" or "vi-copblips" => ["visual"],
        "lightbar" or "native-els" => ["visual", "diversao"],
        "vicemon" or "x3gps" or "native-quit" or "safe-exit" or "quicksave" or "wheel" or "clerk-shop" or "load-where-saved" or "manual-gears" or "vice-patch" => ["correcoes"],
        "truekeys" => ["correcoes"],
        "coop" or Sixm.ModId => ["multiplayer"],
        _ => ["outros"], // os rádios, as conquistas e os importados
    };

    public static string CategoryLabel(string key) => Categories.FirstOrDefault(c => c.Key == key).Label ?? key;

    /// <summary>O texto completo dos detalhes (o Summary é a frase do cartão).</summary>
    public static string About(string id) => id switch
    {
        "kerosene" => "O mod menu mais usado do modo história. Tem carros (criar, consertar, mudar a cor), pedestres e guarda-costas, armas e munição infinita, teleporte para o marcador e para lugares salvos, clima e hora, câmera livre, noclip, primeira pessoa e addons de outros autores. Ele traz o ViceHook, a base que vários mods usam.",
        "protagonist-swap" => "Troca a Lucia ou o Jason por outro personagem do jogo durante a história inteira: rosto, corpo, cabelo e roupas. As cenas e as missões seguem normais, só com o personagem escolhido.",
        "vise" => "O VI Script Extender: um mod menu (F4) com carros, objetos, roupas, troca de personagem, armas e teleportes, e o carregador de scripts .asi e Luau que muitos mods novos usam (Flying Cars, Modmee, Open All Interiors, Lightbar...). Se um mod desta página pede o VISE, instale ele primeiro.",
        "menyoo" => "Mod menu com co-op próprio pela internet, além de carros, dinheiro, primeira pessoa, editor de objetos e câmera de 6 eixos. A interface é grande e fica bonita até em 4K.",
        "vimenu" => "Mod menu simples e leve: invencível, super pulo, criar carros, armas, clima, hora e teleportes. Bom para quem quer só o básico.",
        "vicecam" => "Câmera livre para tirar fotos e gravar vídeos: solta a câmera do personagem, anda pelo mapa com ela e teleporta o personagem para onde a câmera está. Tem também um teste de desempenho.",
        "vicemon" => "Um painel pequeno num canto da tela com o FPS, o tempo de cada quadro e a memória de vídeo usada. Grava testes de desempenho num arquivo CSV, como o FrameView, para comparar ports e ajustes.",
        "larpfpv" => "Um drone FPV de corrida pela cidade, com a física e a tela do Betaflight. Dá para pilotar no controle ou com um rádio de drone de verdade ligado no PC.",
        "fp-drivecam" => "Uma câmera de primeira pessoa nova dentro do carro, que balança com as curvas e as freadas e olha para onde o carro vai.",
        "spotify-radio" => "Um addon do Kerosene: a música que toca no seu PC (Spotify, YouTube, qualquer player) sai no rádio do carro, com a capa e o nome da faixa na tela. Precisa do Kerosene.",
        "flying-cars" => "O truque dos carros voadores do San Andreas no GTA VI: ligue pelo celular, ligando para \"Carl Johnson\", acelere e levante o nariz do carro para decolar.",
        "hvt-contracts" => "Contratos de assassino de aluguel pelo celular: alvos importantes espalhados por Leonida, bônus por matar em silêncio ou de longe, reputação que sobe a cada contrato e pagamento no banco do jogo.",
        "quicksilver" => "A supervelocidade do Quicksilver: o mundo fica até 20 vezes mais lento e você continua na velocidade normal. Dá para correr, lutar e atirar enquanto tudo em volta quase para.",
        "prone-firing" => "Deitar no chão e atirar deitado, como num jogo de tiro tático. Bom para se esconder atrás de muretas e acertar de longe.",
        "open-all-interiors" => "Abre as portas quando você chega perto e libera 733 interiores que a história deixa trancados. Também deixa usar armas dentro deles.",
        "lightbar" => "Luzes e sirene de emergência em etapas, no botão da sirene do próprio jogo: um toque liga só as luzes, outro liga a sirene e o terceiro desliga.",
        "vi-radio" => "O seu Spotify vira uma estação de verdade na roda de rádios do carro, no volume do jogo, com o nome da música e a capa. Precisa do Spotify aberto no PC.",
        "local-achievements" => "Tudo que dá para fazer em Leonida numa tela só: a lista dos 100%, que se marca sozinha, um mapa com a rota no GPS até o que falta e as conquistas do jogo com aviso e som. É o antigo Local Achievements: o seu progresso continua.",
        "modmee" => "Editor de personagem completo: corpo (com os nomes do próprio jogo), rosto, altura, cabelo e roupas do Jason, da Lucia ou de qualquer pessoa, com personagens salvos para usar de novo.",
        "x3gps" => "Melhora o GPS do jogo: a rota pode ir pela contramão, mirar o lado certo do marcador ou escolher o caminho mais curto. Também muda o zoom do minimapa, um a pé e outro dirigindo. Tem um menu próprio dentro do jogo.",
        "vi-presence" => "Mostra no seu perfil do Discord o que você está fazendo no jogo: o nome da missão, se está a pé, dirigindo, voando ou de barco, as estrelas de procurado e se é o Jason ou a Lucia. Só conversa com o Discord aberto no seu PC.",
        "bsvi" => "Um app novo no celular do jogo para pôr as suas imagens de papel de parede (até GIF animado) e as suas músicas de toque, em MP3 ou WAV, separadas para o Jason e para a Lucia. Tem interface em português.",
        "nofilter" => "Tira os filtros que o jogo põe por cima da imagem: a vinheta escura nos cantos e o tom amarelo-esverdeado. Dá também para tirar o granulado, os efeitos de lente e a névoa de calor, mexendo no começo do script.",
        "sorry-officer" => "A polícia passa a parar você no trânsito: acima da velocidade ou furando o sinal vermelho perto de uma viatura, ela manda encostar. Dá para aceitar a multa ou fugir e ficar procurado. Também põe mais viaturas patrulhando.",
        "gps-hud" => "Desenha a rota do GPS no próprio asfalto, numa trilha de setas brilhantes, com placas flutuando nas curvas. Assim não precisa ficar olhando o minimapa para saber onde virar.",
        "native-first-person" => "Liga a câmera de primeira pessoa que o próprio jogo tem, a pé e no veículo, com campo de visão de 70 a 120. Os ajustes ficam numa página nova do menu de pausa. No larp original não é preciso: ele já traz essa câmera.",
        "native-quit" => "Põe a opção de sair do jogo no menu de pausa, com uma janela de confirmação no estilo do jogo. Funciona no controle, no mouse e no teclado.",
        "custom-radio" => "Uma estação nova, a \"Custom\", na roda de rádios do carro, tocando o que você quiser: arquivos de música do PC, links do YouTube e do SoundCloud, Spotify, Plex ou Subsonic. O som sai pelo rádio do carro, e os ajustes ficam numa página do menu de pausa.",
        "native-els" => "Controle de luzes e sirene como nos mods de polícia: só as luzes, sirene com ou sem som, troca do padrão das luzes, tons diferentes de sirene, toque curto e buzina. Funciona em viaturas, ambulâncias e caminhões de bombeiro, com um painel pequeno na tela. Precisa do Kerosene, que traz o ViceHook.",
        "vice-unbound" => "Tira o teto de altitude dos aviões e helicópteros e o limite do mapa: dá para subir e ir tão longe quanto quiser. Precisa do Kerosene, que traz o ViceHook.",
        "safe-exit" => "Protege de fechar o jogo sem querer: com o Alt+F4 ou o X da janela, aparece um menu para salvar e sair, sair sem salvar ou voltar ao jogo. Precisa do Kerosene, que traz o ViceHook.",
        "leonida-fpv" => "Um drone FPV com a física de um controlador de voo de verdade: pilote com um rádio de drone ou com o controle, faça manobras valendo pontos e salve lugares para voltar. A interface tem português.",
        "meritline" => "Conquistas com avisos no estilo do Xbox, do PS5 ou do PS4, e uma central de conquistas em tela cheia que entra no menu de pausa. São 54 conquistas, com interface em português. É o mod de conquistas mais votado no PortWatch. Só um mod de conquistas por vez.",
        "sumonoir" => "Conquistas com aviso e som na hora de desbloquear, uma lista com o progresso de cada uma e uma aba com a lista dos 100% do jogo. Tem três visuais (o dele, estilo Xbox e estilo PlayStation) e interface em português. Não usa a internet. Só um mod de conquistas por vez.",
        "completionist" => "Um menu dentro do jogo com tudo que conta para os 100%: mais de 4.000 itens em 52 listas, lidos do seu jogo na hora. Ele traça a rota no GPS até o item mais perto que falta, monta um roteiro e mostra os colecionáveis próximos no minimapa.",
        "taxi" => "Uma carreira de taxista no modo história: entre num táxi, comece o turno, pegue passageiros e leve cada um até o destino. São cinco categorias, com corridas mais longas, tempo mais apertado e várias paradas. As corridas pagam em dinheiro do jogo.",
        "street-scene" => "Rachas de rua no modo livre: buzine para desafiar outro carro, vá aos pontos de corrida e aos encontros de carros, aposte dinheiro, suba de reputação e enfrente o chefe das ruas. Tudo aparece num app do celular do jogo.",
        "quicksave" => "Salvamento rápido no F6, num rodízio de espaços de save (5 de fábrica, de 1 a 15), com um nome próprio no menu de carregar. Dá para ligar também um salvamento automático a cada 5 minutos de jogo. Só no VODKA.",
        "wheel" => "Suporte a volante: force feedback com a sensação da pista, três pedais, câmbio em H e embreagem, assistências de direção e um painel na tela. Tem menu próprio dentro do jogo. Só no VODKA e só no modo história.",
        "no-honor" => "Trava o perfil criminal (a honra) do Jason e da Lucia em \"Profissional\", não importa o que você faça. A chave fica no menu do VISE. Atenção: o jogo grava esse valor no save.",
        "heavy-weight" => "Um addon do Kerosene que soma dez estágios de peso aos quatro que o jogo tem, para o Jason e para a Lucia, com editor de corpo e roupas que acompanham. O peso do próprio jogo nunca passa do normal, então o save continua valendo sem o mod. Precisa do Kerosene.",
        "district-logos" => "O logo com o nome do bairro passa a aparecer toda vez que você entra num bairro, e não só na primeira vez.",
        "helpme" => "Um app 911 no celular do jogo: escolha polícia, bombeiros ou ambulância, e uma equipe dirige até você, com sirene, e resolve o que estiver acontecendo. A polícia ajuda contra quem ataca você e pede reforço, os bombeiros apagam o fogo e a ambulância cura. Nos contatos, o Tow Truck guincha o seu carro.",
        "bank-heist" => "Assaltos aos 8 bancos de Leonida com a Lucia: pegue o kit com o Yasmani, corte o alarme no computador do banco, apague as câmeras e fure o cofre num minijogo como o da história. Quem já passou da missão VCIA Takedown pode liberar o kit no menu do VISE.",
        "rent-mod" => "Mais de 500 lojas, bares, postos e algumas casas à venda. O preço depende do bairro, e o aluguel cai na conta a cada dia do jogo. De vez em quando uma gangue toma um dos seus negócios, e você precisa recuperar. Só no VODKA, onde o autor testou.",
        "overkill" => "Tiros, carros e explosões fortes arrancam partes do corpo, usando os efeitos do próprio jogo, e os melhores tiros ganham uma câmera lenta. Dá para ajustar arma por arma. Os personagens da história ficam protegidos.",
        "saved-outfits" => "O guarda-roupa passa a guardar de 10 a 31 roupas por personagem (20 de fábrica), e dá para digitar qualquer nome. Funciona com o seu save atual. O limite fica no plugins\\saved_outfits.txt.",
        "mirror-styles" => "No espelho da casa, troque à vontade entre os cortes de cabelo, barbas e maquiagens que você já comprou no salão, sem pagar de novo. Nada que você não comprou é liberado.",
        "trunk-outfits" => "O porta-malas passa a guardar 10 roupas, 10 chapéus, 10 máscaras e 10 óculos, e dá para subir até 200 roupas no plugins\\trunk_outfits.txt. O que já está lá continua.",
        "persistent-makeup" => "A maquiagem da Lucia fica sempre nova: nadar, suar, lutar, tomar banho e dormir não estragam mais. Você ainda troca ou tira no espelho e no salão.",
        "vice-living" => "Uma vida em Leonida: 125 casas para comprar e mobiliar, garagens, mais de 600 negócios que rendem todo dia do jogo, bichos de estimação, roupas, empréstimos e uma carreira. Tudo pelos apps no celular do jogo, em português. Os apps usam o WebView2, que já vem no Windows 10 e 11.",
        "extended-shops" => "Barbearias, estúdios de tatuagem, salões e lojas de roupa passam a vender o que as pessoas da rua usam: milhares de roupas, cabelos, barbas, tatuagens, piercings e maquiagens. No menu, o Play as deixa você jogar como outros personagens, com as suas roupas, o seu dinheiro e o seu save.",
        "drivehud" => "Um velocímetro em quatro estilos, em km/h ou mph, com a rota do GPS ao lado e setas no mundo. Um painel mostra as funções do carro (farol alto, pisca-alerta, janelas, porta-malas, capô, trava e motor), cada uma com a sua tecla. Ele some sozinho nas cenas e no menu de pausa.",
        "vice-patch" => "Um conjunto de pequenos consertos: Sair do jogo no menu de pausa, uma página Mods para diminuir ou tirar os filtros da imagem (vinheta, tom amarelo-esverdeado, granulado), pular a tela de título e esconder o ponteiro do mouse quando você joga no controle.",
        "vi-copblips" => "Cada policial vira um ponto no minimapa. Com estrelas, os que procuram você piscam em vermelho e azul, e o ponto fica vermelho quando aquele policial está vendo você. O VI-CopBlips.ini, na pasta plugins, muda a distância e quando mostrar.",
        "real-death" => "Em vez de só reaparecer, você espera o socorro: a ambulância chega com sirene (ou o helicóptero, longe das ruas), os médicos põem você na maca e você acorda no hospital mais perto, com as estrelas zeradas. Nas missões vale o jeito normal do jogo.",
        "clerk-shop" => "Nas lojas de roupas e de sapatos, fale com o vendedor e veja tudo que a loja tem numa lista só, com fotos, preços e prova. As araras continuam funcionando.",
        "load-where-saved" => "Ao carregar, você volta exatamente para onde salvou: mesmo lugar, mesmo carro, armas, vida, roupa, hora e clima. Sem a cena de acordar na casa. Seus saves continuam normais, mesmo sem o mod. Só no VODKA.",
        "manual-gears" => "Câmbio manual com marcha à ré, embreagem, freio e acelerador separados e um conta-giros na tela. Funciona no controle e no teclado, e os ajustes ficam no menu de pausa, em Native Transmission.",
        WebShooters.ModId => "Os lançadores de teia do Homem-Aranha: mire em algo sólido a até 50 metros, segure e balance; solte para voar. Um toque rápido puxa você para cima, e acertar um carro faz ele arrastar você. Traz 18 acrobacias e uma câmera própria. As animações entram no lugar de danças de figurantes, e as teias levam uns 20 segundos para ficar prontas depois de carregar o save.",
        Sixm.ModId => "Multiplayer com servidores de verdade: entre nos servidores da página SERVIDORES e jogue com outras pessoas, de carro, a pé e no tiro.",
        _ => "",
    };

    /// <summary>As teclas do mod neste port (a receita do Darner às vezes usa outra tecla). Vazio = sem tecla própria.</summary>
    public static KeyRow[] KeysOf(string id, string port) => id switch
    {
        "kerosene" => [new("Abrir o menu", [VictoryLike(port) ? "F6" : "F5"], "Controle: RB + seta esquerda")],
        "protagonist-swap" => [new("Abrir o menu do personagem", ["F5"], "Controle: RB + seta direita")],
        "vise" => [new("Abrir o menu do VISE", ["F4", "Insert"], "Controle: RB + seta esquerda")],
        "menyoo" => [new("Abrir o menu", ["F7"], "Controle: RB + seta para baixo. O co-op fica em Online.")],
        "vimenu" => [new("Abrir o menu", ["F8"])],
        "vicecam" => [new("Câmera livre", ["F3"])],
        "vicemon" => [new("Trocar o modo do painel", ["Ctrl+F1"]), new("Gravar um teste de desempenho", ["Ctrl+F2"])],
        "larpfpv" => [new("Decolar o drone / voltar ao personagem", ["F2"]), new("Ajustes do drone", ["F4"])],
        "fp-drivecam" => [new("Alternar a câmera normal e a DriveCam", [], "No carro, em primeira pessoa: o botão de trocar a câmera do jogo")],
        "spotify-radio" => [new("Ligar a rádio", [], "No menu do Kerosene: Addons > Spotify Radio > Enabled")],
        "flying-cars" => [new("Ligar os carros voadores", ["Ctrl+Shift+U"], "Ou ligue para \"Carl Johnson\" no celular")],
        "hvt-contracts" => [new("Abrir os contratos", ["F10"], "Ou o app Contracts no celular, com um save carregado")],
        "quicksilver" => [new("Ligar e desligar a supervelocidade", ["E"]), new("Mais rápido / mais lento", ["T", "G"])],
        "prone-firing" => [new("Deitar e levantar", ["F3"], "Controle: segure A e aperte L3")],
        "open-all-interiors" => [new("Ajustes", [], "No menu do VISE: Extensions > Open Access")],
        "lightbar" => [new("Luzes e sirene", [], "Num carro de polícia, o botão da sirene do jogo: luzes, sirene, desliga")],
        "vi-radio" => [new("Estação Spotify", [], "Na roda de rádios do carro, com o Spotify aberto no PC")],
        "local-achievements" => [new("Lista de conquistas", ["F7"], "Controle: botão Xbox")],
        "modmee" => [new("Abrir o editor", ["F5"], "Controle: segure RB e aperte a seta para a direita")],
        "x3gps" => [new("Abrir o menu do GPS", ["Home"])],
        "vi-presence" => [new("Discord", [], "Sem tecla: aparece no seu perfil, com o Discord aberto")],
        "bsvi" => [new("Papel de parede e toque", [], "No celular do jogo: o app BSVI, ou Ajustes > Third-party plugins")],
        "nofilter" => [new("Comparar com e sem os filtros", ["U"])],
        "sorry-officer" => [new("Abordagem da polícia", [], "Sem tecla: acima da velocidade ou no sinal vermelho, perto de uma viatura")],
        "gps-hud" => [new("Ligar e desligar as setas", ["F7"])],
        "native-first-person" => [new("Primeira pessoa", [], "No controle: abra o menu de câmera do jogo e aperte Y"),
                                  new("Campo de visão", [], "No menu de pausa: Native First Person")],
        "native-quit" => [new("Sair do jogo", [], "No menu de pausa: Quit Game")],
        "custom-radio" => [new("Próxima música / anterior", ["End", "Home"]), new("Pausar", ["Pause"]), new("Voltar / avançar na música", ["U", "O"]),
                           new("Volume", ["-", "="]), new("Trocar a fonte da música", ["PageDown", "PageUp"])],
        "native-els" => [new("Só as luzes", ["J"], "Controle: LB + seta para cima"), new("Sirene (liga, ou tira o som)", ["K"], "Controle: LB + seta para baixo"),
                         new("Padrão das luzes", ["L"], "Controle: LB + seta direita"), new("Toque curto da sirene", ["I"], "Controle: LB + seta esquerda"),
                         new("Tom da sirene", ["U"], "Controle: LB + A"), new("Sirene manual / buzina (segure)", ["O", "Y"], "Controle: analógico esquerdo para cima / para baixo")],
        "vice-unbound" => [new("Sem limite de altitude e de mapa", [], "Sem tecla: vale assim que o jogo carrega")],
        "safe-exit" => [new("Menu de saída", ["Alt+F4"], "Ou o X da janela")],
        "leonida-fpv" => [new("Decolar o drone / voltar ao personagem", ["F2"]), new("Menu do drone", ["F12"]), new("Trocar a câmera", ["F1"])],
        "meritline" => [new("Central de conquistas", ["Ctrl+Shift+F8"], "Controle: botão Xbox")],
        "sumonoir" => [new("Lista de conquistas", ["F11"], "Controle: LB + RB + seta para baixo")],
        "completionist" => [new("Menu dos 100%", ["F3"], "Controle: segure R3 e aperte a seta para baixo")],
        "taxi" => [new("Começar e encerrar o turno", ["T"], "No banco do motorista de um táxi")],
        "street-scene" => [new("Desafiar para um racha", [], "No carro: segure a buzina por 1 segundo perto de outro carro")],
        "quicksave" => [new("Salvar agora", ["F6"])],
        "wheel" => [new("Menu do volante", ["Home"], "Controle: View + Menu")],
        "no-honor" => [new("Ligar e desligar", [], "No menu do VISE: Extensions & Custom Menus > No Honor")],
        "heavy-weight" => [new("Peso e corpo", [], "No menu do Kerosene: Addons > Heavy Weight")],
        "district-logos" => [new("Logo do bairro", [], "Sem tecla: entre num bairro")],
        WebShooters.ModId => [new("Pôr e tirar os lançadores", ["F8"], "Controle: LB + seta direita"), new("Câmera do balanço", ["F9"]), new("Lançar a teia (segure)", [], "Botão esquerdo do mouse, ou RT no controle")],
        "helpme" => [new("Chamar ajuda", [], "No celular do jogo: o app 911")],
        "bank-heist" => [new("Furar o cofre", ["F"], "Controle: Y. Use Q e E (LT e RT) para controlar a furadeira")],
        "rent-mod" => [new("Comprar e ver os imóveis", [], "No celular do jogo: o app Properties")],
        "overkill" => [new("Ajustes", [], "No menu do VISE: Extensions & Custom Menus > Overkill")],
        "saved-outfits" => [new("Roupas salvas", [], "No guarda-roupa do jogo: Saved Outfits")],
        "mirror-styles" => [new("Cabelo, barba e maquiagem", [], "No espelho da sua casa no jogo")],
        "trunk-outfits" => [new("Roupas do porta-malas", [], "No porta-malas do carro")],
        "persistent-makeup" => [new("Maquiagem que não sai", [], "Sem tecla: vale assim que o jogo carrega")],
        "vice-living" => [new("Casas, garagem e negócios", [], "No celular do jogo: aperte para baixo depois da última linha e abra o Real Estate"), new("Usar as coisas da casa", ["E", "R"], "Controle: seta direita e X")],
        "extended-shops" => [new("Menu do ExtendedShops", ["Ctrl+M"], "Controle: segure R3 e aperte a seta direita")],
        "drivehud" => [new("Menu do velocímetro", ["F3"], "Controle: segure R3 e aperte a seta para baixo")],
        "vice-patch" => [new("Ajustes e sair do jogo", [], "No menu de pausa: Mods e Sair do jogo")],
        "vi-copblips" => [new("Policiais no minimapa", [], "Sem tecla: vale assim que o jogo carrega")],
        "real-death" => [new("Pular o resgate (segure)", ["Backspace"], "Controle: B")],
        "clerk-shop" => [new("Comprar com o vendedor", ["\\"], "Na loja: fale com o vendedor, ou use a tecla")],
        "load-where-saved" => [new("Voltar onde salvou", [], "Sem tecla: vale ao carregar um save")],
        "manual-gears" => [new("Ligar o câmbio manual", ["="], "Controle: X + B"), new("Subir / descer a marcha", ["[", "]"], "Controle: X / B"), new("Embreagem (segure)", ["-"], "Controle: LB")],
        Sixm.ModId => [new("Servidores", ["F8"]), new("Console", ["F9"])],
        _ => [],
    };

    /// <summary>
    /// As teclas de função que o próprio port usa (o menu e o painel dele), para avisar quando um mod usa a mesma. Só as dos
    /// ports com carregador de mods.
    /// </summary>
    public static KeyRow[] PortHotkeys(string port)
    {
        if (Larp.Is(port))
        {
            var rows = new List<KeyRow> { new("Menu do port", ["F10"]), new("Painel de desempenho", ["F9"]) };
            if (port is Larp.Key or Larp.AmdKey or Larp.AlphaKey or Larp.AlphaAmdKey) rows.Add(new("Primeira pessoa", ["F7"]));
            return [.. rows];
        }
        return port switch
        {
            Darner.Key or "vamd" or JaxeNvidia.Key or "revictory" or SandBar.Key or Turing.Key or Donnie.Key or "sixmoon" => [new("Menu do port", ["F1"])],
            MiniVi.Key => [new("Menu do port", ["F10", "F1"]), new("Painel de desempenho", ["F3"])],
            Revive.Key => [new("Menu do port", ["F10"]), new("Painel de desempenho", ["F9"])],
            _ => [],
        };
    }

    /// <summary>
    /// As teclas que mais de um usa (mods ligados e o port): tecla → quem usa. Duas coisas na mesma tecla abrem juntas
    /// (ou uma some), e é a primeira coisa a conferir quando "o menu não abre".
    /// </summary>
    public static Dictionary<string, List<string>> KeyClashes(IEnumerable<(string Who, KeyRow[] Rows)> users)
    {
        var by = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (who, rows) in users)
            foreach (var key in rows.SelectMany(r => r.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!by.TryGetValue(key, out var list)) by[key] = list = [];
                if (!list.Contains(who)) list.Add(who);
            }
        return by.Where(kv => kv.Value.Count > 1).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
    }
}
