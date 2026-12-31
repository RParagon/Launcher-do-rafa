// Os nomes, as notas e a divisão por situação vêm do mapa de teclas do truekeys (docs/index.html de FiveNine/truekeys),
// traduzidos e adaptados. A licença dele:
//
// MIT License
//
// Copyright (c) 2026 the truekeys contributors
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using System.Collections.Generic;
using static LauncherDoRafa.TrueKeysKeys;

namespace LauncherDoRafa;

/// <summary>
/// O mapa de teclas do truekeys, situação por situação (a pé, mirando, roda de armas, carro, rádio, bicicleta, barco,
/// aéreos, paraquedas, arrombar, menus), traduzido do mapa do autor (https://fivenine.github.io/truekeys/, licença MIT,
/// FiveNine). Cada linha: a tecla padrão, o que ela faz, a cor, e a ação do launcher que a move (null: fixa nesta tela).
/// A tecla desenhada é a da ação ligada (TrueKeysKeys.Actions ou .Info), então uma troca aparece em todas as abas.
/// Teclas de mouse: Mouse1 a Mouse5, "Wheel" (a rodinha) e "Move" (mexer o mouse).
/// </summary>
public static class TrueKeysMap
{
    public sealed record Entry(string Key, string Label, Kind Kind, string? Link = null);

    public sealed record State(string Id, string Name, string Note, Entry[] Entries);

    private static Entry E(string key, string label, Kind kind, string? link = null) => new(key, label, kind, link);

    private const Kind Mv = Kind.Movement, Ac = Kind.Action, Cb = Kind.Combat, Vh = Kind.Vehicle, Cm = Kind.Camera, Mn = Kind.Menu;

    public static readonly State[] States =
    [
        new("foot", "A pé", "A base de todas as outras situações. Alt (um toque) e depois mouse para cima ou para baixo: a força do gatilho (academia, minijogos).",
        [
            E("W", "Andar", Mv, "forward"), E("A", "Andar", Mv, "left"), E("S", "Andar", Mv, "back"), E("D", "Andar", Mv, "right"),
            E("LShift", "Correr", Mv, "sprint"), E("Space", "Pular / escalar", Mv, "jump"), E("LCtrl", "Agachar", Mv, "duck"),
            E("Backspace", "Descansar", Ac, "rest"), E("LAlt", "Força do gatilho (toque)", Ac),
            E("E", "Interagir / conversar / saquear", Ac, "context"), E("F", "Entrar no veículo", Ac, "enter"), E("Q", "Se proteger", Ac, "cover"),
            E("R", "Recarregar / agarrar (desarmado) / portas", Cb, "reload"), E("G", "Arremesso rápido", Cb, "throw"), E("T", "Detonar", Cb, "detonate"),
            E("Tab", "Roda de armas (segurar)", Cb, "wheel"), E("X", "Guardar a arma", Cb, "holster"), E("CapsLock", "Modo foco", Cb, "focus"),
            E("C", "Olhar para trás", Cm, "lookback"), E("V", "Trocar a câmera", Cm, "camera"), E("Z", "Minimapa (segurar: lugares perto)", Cm, "radar"),
            E("B", "Marcar", Cm, "ping"), E("N", "Celular (segurar: app Waink)", Mn, "phone"), E("M", "Mapa", Mn, "map"),
            E("Esc", "Pausar", Mn), E("P", "Pausar", Mn, "pause"),
            E("Up", "Atender o celular / mira", Ac), E("Left", "Trocar o ombro", Cm), E("Right", "Usar item rápido", Ac), E("Down", "Largar a arma", Cb),
            E("1", "Desarmado", Cb, "slot1"), E("2", "Corpo a corpo", Cb, "slot2"), E("3", "Pistola", Cb, "slot3"),
            E("4", "Binóculo / lanterna / vara", Cb, "slot4"), E("5", "Arma longa", Cb, "slot5"), E("6", "Outra arma / arremessável", Cb, "slot6"),
            E("Mouse1", "Atacar / socar", Cb, "attack"), E("Mouse2", "Mirar (segurar)", Cb, "aim"), E("Mouse3", "Olhar para trás", Cm, "lookback2"),
            E("Wheel", "Arma anterior / próxima (sem equipamentos)", Cb, "prevweapon"), E("Move", "Olhar em volta", Cm),
        ]),
        new("aim", "Mirando", "Segurando o botão direito, a pé. As teclas que não aparecem fazem o mesmo que a pé.",
        [
            E("W", "Andar", Mv, "forward"), E("A", "Andar", Mv, "left"), E("S", "Andar", Mv, "back"), E("D", "Andar", Mv, "right"),
            E("LShift", "Firmar a mira", Cb, "sprint"), E("X", "Trocar o ombro", Cm), E("R", "Recarregar", Cb, "reload"),
            E("G", "Cumprimentar (travado) / arremesso rápido", Ac, "greet"), E("H", "Vestir (guarda-roupa) / provocar (travado)", Ac, "taunt"),
            E("CapsLock", "Modo foco", Cb, "focus"), E("Space", "Pular", Mv, "jump"), E("LCtrl", "Agachar", Mv, "duck"), E("Q", "Se proteger", Ac, "cover"),
            E("Mouse1", "Atirar", Cb, "attack"), E("Mouse2", "Mirar (segurando)", Cb, "aim"), E("Mouse3", "Olhar para trás", Cm, "lookback2"),
            E("Wheel", "Zoom da mira / binóculo", Cm), E("Move", "Mirar", Cm),
        ]),
        new("wheel", "Roda de armas", "Com o Tab segurado. O mouse aponta para um espaço da roda.",
        [
            E("Tab", "Segurar para manter aberta", Cb, "wheel"), E("Q", "Item anterior do espaço", Cb), E("E", "Próximo item do espaço", Cb),
            E("R", "Remédios / silenciador", Ac), E("F", "Adrenalina", Ac), E("LCtrl", "Largar", Ac), E("LShift", "Estatísticas", Mn),
            E("Left", "Bandeja para a esquerda", Mn), E("Right", "Bandeja para a direita", Mn), E("Up", "Lanterna / volume +", Ac), E("Down", "Volume -", Ac),
            E("Mouse1", "Equipar o item apontado", Cb), E("Mouse2", "Ver armas / itens", Mn), E("Wheel", "Jeito de usar o item vestido", Ac),
            E("Move", "Apontar para um espaço", Mn),
        ]),
        new("car", "Carro e moto", "Qualquer veículo de terra. Q: menu do rádio. Alt (um toque) e depois mouse para cima ou para baixo: a força do W (acelerar no talo).",
        [
            E("W", "Acelerar", Vh, "accelerate"), E("S", "Frear / ré", Vh, "brake"), E("A", "Virar para a esquerda", Vh, "steerleft"),
            E("D", "Virar para a direita", Vh, "steerright"), E("LAlt", "Força do gatilho (toque)", Ac), E("Space", "Freio de mão", Vh, "handbrake"),
            E("Num8", "Inclinar para a frente (moto)", Vh, "leanfwd"), E("Num5", "Inclinar para trás (moto)", Vh, "leanback"),
            E("F", "Sair do veículo", Ac, "exit"), E("E", "Travar numa pessoa (segurar)", Ac, "talk"), E("G", "Buzina", Vh, "horn"),
            E("H", "Farol", Vh, "lights"), E("X", "Abaixar", Vh, "vehduck"), E("B", "Turbo", Vh, "boost"),
            E("Comma", "Estação anterior", Mn, "radioprev"), E("Period", "Próxima estação", Mn, "radionext"),
            E("R", "Ataque do veículo / recarregar", Cb), E("Tab", "Roda de armas (segurar)", Cb), E("Q", "Menu do rádio (abrir / fechar)", Mn, "radio"),
            E("Left", "Seta para a esquerda", Vh), E("Right", "Seta para a direita", Vh), E("C", "Olhar para trás", Cm, "lookback"),
            E("V", "Trocar a câmera", Cm, "camera"), E("N", "Celular (segurar: app Waink)", Mn, "phone"), E("M", "Mapa", Mn, "map"), E("Esc", "Pausar", Mn),
            E("Mouse1", "Atirar / E segurado: cumprimentar / menu do rádio: liga e desliga", Cb, "vehattack"),
            E("Mouse2", "Mirar / E segurado: provocar / menu do rádio: segurar + rodinha = abas", Cb, "vehaim"),
            E("Mouse3", "Olhar para trás", Cm), E("Wheel", "Arma do veículo / rádio: estação", Cb, "vehprev"), E("Move", "Olhar em volta", Cm),
        ]),
        new("radio", "Menu do rádio", "No carro: o Q abre, e ele fica aberto enquanto você dirige (o WASD continua dirigindo); o Q de novo, ou sair do carro, fecha. O mouse mexe nele, sem atirar nem mirar.",
        [
            E("Q", "Fechar o menu do rádio", Mn, "radio"), E("W", "Acelerar", Vh, "accelerate"), E("S", "Frear / ré", Vh, "brake"),
            E("A", "Virar para a esquerda", Vh, "steerleft"), E("D", "Virar para a direita", Vh, "steerright"), E("Space", "Freio de mão", Vh, "handbrake"),
            E("Mouse1", "Ligar / desligar o rádio", Mn), E("Mouse2", "Segurar + rodinha: Veículo / Rádio / On Demand", Mn),
            E("Wheel", "Estação anterior / próxima", Mn), E("Move", "Olhar em volta", Cm),
        ]),
        new("bicycle", "Bicicleta", "Por cima do jeito do carro.",
        [
            E("W", "Pedalar", Vh, "accelerate"), E("S", "Frear / ré", Vh, "brake"), E("A", "Virar para a esquerda", Vh, "steerleft"),
            E("D", "Virar para a direita", Vh, "steerright"), E("Q", "Freio traseiro", Vh), E("LShift", "Pedalar forte", Vh, "sprint"),
            E("H", "Campainha", Vh, "lights"), E("Space", "Pular", Vh, "handbrake"), E("Num8", "Inclinar para a frente", Vh, "leanfwd"),
            E("Num5", "Inclinar para trás", Vh, "leanback"), E("F", "Descer", Ac, "exit"),
            E("Mouse1", "Atirar", Cb, "vehattack"), E("Mouse2", "Mirar", Cb, "vehaim"), E("Mouse3", "Olhar para trás", Cm),
            E("Wheel", "Arma", Cb, "vehprev"), E("Move", "Olhar em volta", Cm),
        ]),
        new("boat", "Barco", "Pilotando um barco.",
        [
            E("W", "Acelerar", Vh, "accelerate"), E("S", "Ré", Vh, "brake"), E("A", "Virar para a esquerda", Vh, "steerleft"),
            E("D", "Virar para a direita", Vh, "steerright"), E("F", "Sair", Ac, "exit"), E("E", "Travar numa pessoa (segurar)", Ac, "talk"),
            E("G", "Buzina", Vh, "horn"), E("R", "Ir de lado", Vh), E("X", "Ir de lado para a direita", Vh),
            E("C", "Olhar para trás", Cm, "lookback"), E("V", "Trocar a câmera", Cm, "camera"),
            E("Mouse1", "Atirar", Cb, "vehattack"), E("Mouse2", "Mirar", Cb, "vehaim"), E("Mouse3", "Olhar para trás", Cm),
            E("Wheel", "Arma", Cb, "vehprev"), E("Move", "Olhar em volta", Cm),
        ]),
        new("air", "Helicóptero e avião", "Voando. Inclinar e girar ficam no Num 8 / 5 / 4 / 6 (com o NumLock ligado); as setas continuam com o que fazem no direcional.",
        [
            E("W", "Mais potência", Vh, "accelerate"), E("S", "Menos potência", Vh, "brake"), E("A", "Leme para a esquerda", Vh), E("D", "Leme para a direita", Vh),
            E("Num8", "Bico para baixo", Vh, "pitchdown"), E("Num5", "Bico para cima", Vh, "pitchup"),
            E("Num4", "Girar para a esquerda", Vh, "rollleft"), E("Num6", "Girar para a direita", Vh, "rollright"),
            E("Num7", "Alvo à esquerda", Cb, "targetleft"), E("Num9", "Alvo à direita", Cb, "targetright"), E("E", "Modo de voo vertical", Vh),
            E("F", "Sair / saltar", Ac, "exit"), E("C", "Olhar para trás", Cm, "lookback"), E("V", "Trocar a câmera", Cm, "camera"),
            E("Mouse1", "Atirar", Cb, "vehattack"), E("Mouse2", "Mirar", Cb, "vehaim"), E("Mouse3", "Olhar para trás", Cm),
            E("Wheel", "Arma da aeronave", Cb), E("Move", "Olhar em volta", Cm),
        ]),
        new("parachute", "Paraquedas", "Queda livre e planando.",
        [
            E("W", "Inclinar para a frente", Mv, "forward"), E("S", "Inclinar para trás", Mv, "back"), E("A", "Virar para a esquerda", Mv, "left"),
            E("D", "Virar para a direita", Mv, "right"), E("Space", "Abrir / fumaça", Ac), E("F", "Soltar", Ac, "enter"), E("Tab", "Guardar a arma", Cb),
            E("Q", "Freio esquerdo", Mv), E("E", "Freio direito", Mv), E("Mouse3", "Olhar para trás", Cm), E("Move", "Olhar em volta", Cm),
        ]),
        new("lockpick", "Arrombar", "Os minijogos de abrir a porta e de ligação direta: W A S D é o analógico esquerdo e o mouse, o direito.",
        [
            E("W", "Analógico esquerdo para cima", Mv, "accelerate"), E("A", "Analógico esquerdo para a esquerda", Mv, "steerleft"),
            E("S", "Analógico esquerdo para baixo", Mv, "brake"), E("D", "Analógico esquerdo para a direita", Mv, "steerright"),
            E("LShift", "Apertar o analógico esquerdo", Ac), E("C", "Apertar o analógico direito", Ac), E("X", "Desistir", Mn),
            E("Move", "Analógico direito", Mv),
        ]),
        new("menu", "Menus e mapa", "Pausa, configurações, mapa, lojas e celular. Nos menus, o item embaixo do mouse ganha o foco e o clique escolhe. No mapa, o mouse move o cursor; um clique marca o destino, e segurar o botão esquerdo e arrastar move o mapa; os botões laterais trocam de aba.",
        [
            E("W", "Navegar / mover o mapa", Mn), E("A", "Navegar / mover o mapa", Mn), E("S", "Navegar / mover o mapa", Mn), E("D", "Navegar / mover o mapa", Mn),
            E("Up", "Navegar", Mn), E("Down", "Navegar", Mn), E("Left", "Navegar / diminuir", Mn), E("Right", "Navegar / aumentar", Mn),
            E("Enter", "Confirmar", Mn), E("Space", "Confirmar", Mn), E("LCtrl", "Voltar", Mn), E("Esc", "Voltar / pausar", Mn), E("Backspace", "Voltar", Mn),
            E("Q", "Aba anterior", Mn), E("E", "Próxima aba", Mn), E("PageUp", "Subaba anterior", Mn), E("PageDown", "Próxima subaba", Mn),
            E("R", "Opção / pôr marcador", Mn), E("Y", "Opção extra", Mn), E("Tab", "Opção extra", Mn), E("Delete", "Apagar", Mn),
            E("C", "Centralizar o mapa", Cm), E("V", "Mapa em 2D", Cm), E("M", "Escolher / fechar o mapa", Mn),
            E("Mouse1", "Escolher o item / configurações: < > e barras / mapa: destino, arrastar", Mn), E("Mouse2", "Voltar", Mn),
            E("Mouse3", "Mapa: pôr marcador", Mn), E("Wheel", "Menus: subir / descer; mapa: zoom no cursor", Cm), E("Move", "Ponteiro do menu / cursor do mapa", Mn),
        ]),
    ];
}
