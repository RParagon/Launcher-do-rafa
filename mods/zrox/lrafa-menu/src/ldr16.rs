//! LDR Menu 1.6: o que tinha ficado para uma versão própria na análise de 13/12 (docs/ldr-menu-analise-mods-2026-12-13.md).
//!
//! - Interiores: teleporte para 1.322 interiores com nome, portas trancadas abertas perto de você e os lugares da história
//!   marcados como fechados abertos (menos quatro). Do open-all-interiors V1 (AvixWinner, GPL-3.0-or-later), refeito
//!   aqui com o SDK do Z-ROX; a lista vem do rage.tools vi-data pelo mesmo mod (interiores_table.rs).
//! - Armas em qualquer lugar (o mesmo mod e o Palmline, Raxu14/palmline, "worldsmith by worldsmithh", GPL-3.0).
//! - Trocar para o parceiro, virar a pessoa mais perto e voltar para você (Palmline, swap.rs).
//! - Fome e cansaço (larp-trainer, Yoshi-233/larp-trainer, GPL-3.0: Lab.cs).
//! - Buscar em qualquer página do menu.
//!
//! Os comandos do jogo vão pelo `call_by_hash`, com os hashes e argumentos do VISE (letilav0/VISE, MIT:
//! profiles/natives.1.0.2.1.json) e dos mods acima.

use alloc::string::String;
use alloc::vec::Vec;

use zrox::commands::{Args, Results};
use zrox::menu::{Event, Menu, Page, Row};
use zrox::{Flow, ScriptHandle, TaskId, Vec3};

use crate::interiores_table::{INTERIORS, STORY_PLACES};
use crate::*;

// Linhas novas no fim das páginas (depois das do novos.rs).
pub(crate) const PLAYER_SWAP: usize = 28;
pub(crate) const PLAYER_NEEDS: usize = 29;
pub(crate) const PLAYER_ARMED: usize = 30;
pub(crate) const WORLD_DOORS: usize = 26;
pub(crate) const WORLD_PLACES: usize = 27;

/// As páginas novas.
pub(crate) const INTERIORS_PAGE: u32 = 41;
pub(crate) const SWAP: u32 = 42;
pub(crate) const NEEDS: u32 = 43;
pub(crate) const SEARCH: u32 = 44;

const SWAP_PARTNER: usize = 0;
const SWAP_NEAREST: usize = 1;
const SWAP_BACK: usize = 2;

const NEEDS_HUNGER: usize = 0;
const NEEDS_HUNGER_0: usize = 1;
const NEEDS_HUNGER_100: usize = 2;
const NEEDS_TIRED: usize = 3;
const NEEDS_TIRED_0: usize = 4;
const NEEDS_TIRED_100: usize = 5;

// ---- comandos do jogo (VISE, profiles/natives.1.0.2.1.json)
const REQUEST_COLLISION_AT_COORD: u64 = 0x9D5F_CC36_F5C8_DF0E;
const GET_INTERIOR_AT_COORDS: u64 = 0xA3B9_6F8F_322C_9361;
const GET_INTERIOR_FROM_ENTITY: u64 = 0xA89B_909E_4BE8_9767;
const PIN_INTERIOR_IN_MEMORY: u64 = 0x4097_FE97_42C2_CC15;
const UNPIN_INTERIOR: u64 = 0x7EB0_9FAA_F802_E5F4;
const SET_INTERIOR_ACTIVE: u64 = 0x7A34_40DE_25F0_38B4;
const IS_INTERIOR_READY: u64 = 0x2BA2_4037_6BEA_9F2D;
const IS_PROP_A_DOOR: u64 = 0xB462_B7D1_CCF5_FD3E;
const GET_DOOR_FROM_ENTITY: u64 = 0x00D3_1BCE_4663_9701;
const IS_LOCKED_DOOR: u64 = 0x3ADE_A79D_DF95_AD81;
const REQUEST_SET_DOOR_FLAGS: u64 = 0x3952_69F1_9E3F_424E;
const SET_DOOR_LOCK_STATE: u64 = 0x1DE8_79FD_25AF_2169;
const SET_DOOR_ACCESS_TYPE: u64 = 0x0D3F_1ADC_72DB_F7CB;
const SET_DOOR_OPEN_RATIO: u64 = 0xD861_1357_9EC7_9365;
/// O tipo de acesso que os scripts do jogo usam para "destrancada" (open-all-interiors).
const ACCESS_UNLOCKED: u32 = 0xB2B8_414B;
const SET_UNAVAILABLE_CONTENT_LOCATION: u64 = 0x4FE6_BB85_FEA3_3ED6;
const IS_WEAPON_SELECTION_DISABLED_FOR_PED: u64 = 0x1DCC_2C16_FEAF_F6BF;
const ENABLE_WEAPON_SELECTION_FOR_PED: u64 = 0xF3EC_1BE5_8156_9450;
const DISABLE_PLAYER_FIRING: u64 = 0x2A06_0376_D68F_6D60;
const GET_PLAYER_INDEX: u64 = 0x26A8_372B_B81C_7A4F;
// troca de personagem (Palmline, swap.rs)
const GET_PARTNER_CHARACTER_HASH: u64 = 0xD619_914E_19AA_62DD;
const QUERY_PERSCHAR_INDEX_FROM_HASH: u64 = 0xCFF4_391A_EED2_20A9;
const GET_PERSCHAR_PED_INDEX: u64 = 0x9351_E011_CE38_F58E;
// fome e cansaço (larp-trainer, Lab.cs): o personagem da história, ler e mudar um atributo dele (9 fome, 10 cansaço)
const GET_CURRENT_CHARACTER: u64 = 0x726F_FB79_50D1_EB82;
const GET_CHARACTER_STAT: u64 = 0x5BEA_2E0B_9957_1F5A;
const SET_CHARACTER_STAT: u64 = 0xC944_1974_E6FA_0BD7;
const JASON: u32 = 0x257E_5BAC;
const LUCIA: u32 = 0x2FE5_AF54;
const STAT_HUNGER: i32 = 9;
const STAT_TIRED: i32 = 10;

/// Os quatro lugares que nunca são abertos: com eles abertos, alguém jogou com a Lucia enquanto a história a tinha na
/// cadeia (open-all-interiors). Por hash do lugar, e por nome para as portas perto deles.
const NEVER_OPEN: [u32; 4] = [0x9F36_76B4, 0x615D_6676, 0x4487_475F, 0x1809_C4B8];
const NEVER_OPEN_NAMES: [&str; 4] = ["Leonida State Prison", "Dept. Of Corrections", "Jason's House", "Watson Bay Safehouse"];
/// Perto disso de um desses lugares as portas ficam como estão.
const NEVER_OPEN_M: f32 = 80.0;

/// Portas: de quanto em quanto tempo olha, até onde, quantos objetos por vez.
const DOORS_MS: u64 = 600;
const DOORS_M: f32 = 25.0;
const DOORS_MAX: usize = 96;
/// Lugares da história: quantos por vez, de quanto em quanto tempo, e a pausa entre uma volta e outra.
const PLACES_STEP: usize = 40;
const PLACES_MS: u64 = 250;
const PLACES_PAUSE_MS: u64 = 20_000;
/// Teleporte para dentro: de quanto em quanto tempo confere, quantas vezes no máximo (uns 12 s).
const INSIDE_MS: u64 = 250;
const INSIDE_TRIES: u32 = 48;
/// Pessoa mais perto: até onde procura.
const NEAREST_M: f32 = 10.0;
/// Busca: o mínimo de letras e o máximo de resultados.
const SEARCH_MIN: usize = 2;
const SEARCH_MAX: usize = 60;

#[derive(Default)]
pub(crate) struct Ldr16 {
    armed: Option<TaskId>,
    doors: Option<TaskId>,
    places: Option<TaskId>,
    inside: Option<TaskId>,
    /// O interior que o último teleporte segurou na memória.
    pinned: i32,
    /// O personagem de antes de virar a pessoa mais perto.
    original: Option<ScriptHandle>,
    /// Os interiores que a página mostra agora (índices de INTERIORS).
    listed: Vec<usize>,
    /// Os resultados da busca: (página, linha).
    hits: Vec<(u32, usize)>,
    /// Quantas portas foram abertas desde que ligou (para o log).
    opened: u32,
}

pub(crate) fn unload(g: &Game<'_>, sh: &SharedRef) {
    let mut s = sh.borrow_mut();
    for id in [s.l16.armed.take(), s.l16.doors.take(), s.l16.places.take(), s.l16.inside.take()].into_iter().flatten() {
        g.cancel(id);
    }
    let pinned = core::mem::take(&mut s.l16.pinned);
    let original = s.l16.original.take();
    drop(s);
    if pinned != 0 {
        unpin(g, pinned);
    }
    // quem estava jogando com outra pessoa volta para o próprio personagem
    if let Some(h) = original {
        if let Some(p) = g.ped_from_handle(h) {
            let _ = g.switch_player_to(&p);
        }
    }
}

pub(crate) fn player_rows(sh: &SharedRef) -> Vec<Row> {
    let s = sh.borrow();
    alloc::vec![
        Row::submenu(t("Switch character"))
            .detail(if s.l16.original.is_some() { t("someone else") } else { "" })
            .description(t("Switch to your partner, become the person next to you, and back.")),
        Row::submenu(t("Hunger and tiredness")).description(t("See and change the character's hunger and tiredness.")),
        Row::toggle(t("Weapons anywhere"), s.l16.armed.is_some())
            .description(t("Weapons stay usable where the game takes them away: clubs, shops and safe places.")),
    ]
}

pub(crate) fn world_rows(sh: &SharedRef) -> Vec<Row> {
    let s = sh.borrow();
    alloc::vec![
        Row::toggle(t("Open locked doors"), s.l16.doors.is_some())
            .description(t("Locked doors near you open as you walk around (not at the prison or the safe houses).")),
        Row::toggle(t("Open the story's closed places"), s.l16.places.is_some()).description(t(
            "Places the story keeps closed for now open their doors (not the prison or the safe houses). Use another save: it changes what the story allows."
        )),
    ]
}

/// Teleporte > Interiores (com busca).
pub(crate) fn interiors_row() -> Row {
    Row::submenu(t("Interiors")).description(tf("Goes inside one of {} named buildings: shops, clubs, houses, the airport.", &[&INTERIORS.len()]))
}

// ---------------------------------------------------------------------------------------------------------------
// Comandos do jogo pelo hash.

fn cmd(g: &Game<'_>, hash: u64, a: &Args, slots: u32) -> Option<Results> {
    // SAFETY: cada chamada deste arquivo passa exatamente os argumentos que o comando lê no jogo 1.0.2.1 (os da tabela
    // do VISE e dos mods citados no começo do arquivo).
    unsafe { g.call_by_hash(hash, a, slots) }
}

fn yes(g: &Game<'_>, hash: u64, a: &Args) -> bool {
    cmd(g, hash, a, 1).is_some_and(|r| r.bool())
}

fn player_handle(g: &Game<'_>) -> Option<ScriptHandle> {
    g.player().ok()?.entity().handle().ok()
}

// ---------------------------------------------------------------------------------------------------------------
// Interiores: a lista e o teleporte para dentro.

fn interior_rows(sh: &SharedRef, query: &str) -> Vec<Row> {
    let q = query.trim().to_lowercase();
    let mut s = sh.borrow_mut();
    s.l16.listed.clear();
    let mut rows = Vec::new();
    for (i, it) in INTERIORS.iter().enumerate() {
        if !q.is_empty() && !it.0.to_lowercase().contains(&q) {
            continue;
        }
        // o mesmo nome em vários lugares (as lojas 247, os quartos de motel): o número de cada um
        // (a lista está em ordem de nome: os de mesmo nome ficam juntos)
        let same = INTERIORS[..i].iter().rev().take_while(|o| o.0 == it.0).count();
        let label = if same == 0 && INTERIORS.get(i + 1).is_none_or(|o| o.0 != it.0) {
            String::from(it.0)
        } else {
            alloc::format!("{} ({})", it.0, same + 1)
        };
        rows.push(Row::action(label).detail(alloc::format!("{:.0}, {:.0}", it.1, it.2)));
        s.l16.listed.push(i);
    }
    if rows.is_empty() {
        rows.push(Row::action(t("(nothing found)")).description(t("Type part of the name, in English.")));
    }
    rows
}

fn interior_at(g: &Game<'_>, at: Vec3) -> i32 {
    let mut a = Args::new();
    a.vec3(at);
    cmd(g, GET_INTERIOR_AT_COORDS, &a, 1).map_or(0, |r| r.i32())
}

fn interior_of_player(g: &Game<'_>) -> i32 {
    let Some(h) = player_handle(g) else { return 0 };
    let mut a = Args::new();
    a.handle(h);
    cmd(g, GET_INTERIOR_FROM_ENTITY, &a, 1).map_or(0, |r| r.i32())
}

fn unpin(g: &Game<'_>, id: i32) {
    // o interior em que o jogador está não é solto: soltar esse põe a pessoa do lado de fora
    if id == 0 || id == interior_of_player(g) {
        return;
    }
    let mut a = Args::new();
    a.i32(id);
    let _ = cmd(g, UNPIN_INTERIOR, &a, 0);
}

fn request_collision(g: &Game<'_>, at: Vec3) {
    let mut a = Args::new();
    a.vec3(at);
    let _ = cmd(g, REQUEST_COLLISION_AT_COORD, &a, 0);
}

/// Leva o jogador para dentro do interior `i`: põe no ponto da lista, pede o chão de lá, segura o interior na memória e
/// espera ele ficar pronto (até uns 12 s). Se não ficou dentro e a lista tem o meio dos cômodos, tenta lá.
fn go_inside(g: &Game<'_>, sh: &SharedRef, i: usize) -> Result<()> {
    let Some(&(name, x, y, z, bx, by)) = INTERIORS.get(i) else { return Ok(()) };
    let me = g.player()?;
    if me.vehicle()?.is_some() {
        say(g, t("Get out of the vehicle first"));
        return Ok(());
    }
    if let Some(id) = sh.borrow_mut().l16.inside.take() {
        g.cancel(id);
    }
    let from = (me.position()?, me.heading()?);
    sh.borrow_mut().back = Some(from);
    let mut spots = alloc::vec![Vec3::new(x, y, z + 1.0)];
    if bx.abs() + by.abs() > 1.5 {
        spots.push(Vec3::new(x + bx, y + by, z + 1.0));
    }
    zrox::log!("lrafa: interior {name} ({x:.1}, {y:.1}, {z:.1})");
    say(g, &tf("Going inside: {}", &[&name]));
    let sh2 = sh.clone();
    let (mut spot, mut tick, mut interior, mut ready) = (0usize, 0u32, 0i32, false);
    let id = g.every(INSIDE_MS, move |g| {
        let at = spots[spot];
        request_collision(g, at);
        if let Ok(me) = g.player() {
            let _ = me.teleport(at);
        }
        tick += 1;
        if interior == 0 {
            interior = interior_at(g, at);
            if interior != 0 {
                let mut a = Args::new();
                a.i32(interior);
                let _ = cmd(g, PIN_INTERIOR_IN_MEMORY, &a, 0);
                a.bool(true);
                let _ = cmd(g, SET_INTERIOR_ACTIVE, &a, 0);
                let old = core::mem::replace(&mut sh2.borrow_mut().l16.pinned, interior);
                if old != interior {
                    unpin(g, old);
                }
            }
        }
        if interior != 0 && !ready {
            let mut a = Args::new();
            a.i32(interior);
            ready = yes(g, IS_INTERIOR_READY, &a);
        }
        let done = (ready && tick >= 6) || (interior == 0 && tick >= 12) || tick >= INSIDE_TRIES;
        if !done {
            return Ok(Flow::Continue);
        }
        let inside = interior_of_player(g);
        zrox::log!("lrafa: interior tentativa {} -> interior la {interior}, jogador em {inside}", spot + 1);
        if inside == 0 && spot + 1 < spots.len() {
            (spot, tick, interior, ready) = (spot + 1, 0, 0, false);
            return Ok(Flow::Continue);
        }
        sh2.borrow_mut().l16.inside = None;
        if inside == 0 {
            say(g, t("You're at the place, but the game didn't open its inside here"));
        }
        Ok(Flow::Stop)
    });
    sh.borrow_mut().l16.inside = Some(id);
    Ok(())
}

// ---------------------------------------------------------------------------------------------------------------
// Portas trancadas perto de você.

fn near_never_open(at: Vec3) -> bool {
    INTERIORS
        .iter()
        .filter(|it| NEVER_OPEN_NAMES.contains(&it.0))
        .any(|it| Vec3::new(it.1, it.2, it.3).distance(at) < NEVER_OPEN_M)
}

fn door_locked(g: &Game<'_>, door: u64) -> bool {
    let mut a = Args::new();
    a.u64(door);
    yes(g, IS_LOCKED_DOOR, &a)
}

/// Destranca uma porta: os quatro jeitos do open-all-interiors, conferindo depois de cada um; a que continua trancada
/// fica aberta à força. Volta se abriu.
fn open_door(g: &Game<'_>, door: u64) -> bool {
    let steps: [fn(&mut Args, u64); 4] = [
        |a, d| {
            a.u64(d).bool(true).i32(1).i32(0).i32(0);
        },
        |a, d| {
            a.u64(d).bool(true).i32(0).i32(1).i32(0);
        },
        |a, d| {
            a.u64(d).i32(0);
        },
        |a, d| {
            a.u64(d).u32(ACCESS_UNLOCKED);
        },
    ];
    let hashes = [REQUEST_SET_DOOR_FLAGS, REQUEST_SET_DOOR_FLAGS, SET_DOOR_LOCK_STATE, SET_DOOR_ACCESS_TYPE];
    for (step, hash) in steps.iter().zip(hashes) {
        let mut a = Args::new();
        step(&mut a, door);
        let _ = cmd(g, hash, &a, 0);
        if !door_locked(g, door) {
            return true;
        }
    }
    let mut a = Args::new();
    a.u64(door).f32(1.0).bool(false).i32(1);
    let _ = cmd(g, SET_DOOR_OPEN_RATIO, &a, 0);
    false
}

fn doors_step(g: &Game<'_>, sh: &SharedRef) {
    let Ok(me) = g.player() else { return };
    let Ok(at) = me.position() else { return };
    if near_never_open(at) {
        return;
    }
    let Ok(objects) = g.nearby_objects(DOORS_M) else { return };
    for o in objects.into_iter().take(DOORS_MAX) {
        let Ok(h) = o.entity().handle() else { continue };
        let mut a = Args::new();
        a.handle(h);
        if !yes(g, IS_PROP_A_DOOR, &a) {
            continue;
        }
        let Some(door) = cmd(g, GET_DOOR_FROM_ENTITY, &a, 1).map(|r| r.u64()).filter(|&d| d != 0) else { continue };
        if !door_locked(g, door) {
            continue;
        }
        let opened = open_door(g, door);
        let n = {
            let mut s = sh.borrow_mut();
            s.l16.opened += 1;
            s.l16.opened
        };
        if n <= 20 || n % 50 == 0 {
            zrox::log!("lrafa: porta {door:#x} {} ({n} no total)", if opened { "destrancada" } else { "aberta a forca" });
        }
    }
}

// ---------------------------------------------------------------------------------------------------------------
// Lugares da história marcados como fechados.

fn places_task(g: &Game<'_>) -> TaskId {
    let mut next = 0usize;
    let mut pause_until = 0u64;
    g.every(PLACES_MS, move |g| {
        if g.now_ms() < pause_until {
            return Ok(Flow::Continue);
        }
        let end = (next + PLACES_STEP).min(STORY_PLACES.len());
        for &(hash, _) in &STORY_PLACES[next..end] {
            if NEVER_OPEN.contains(&hash) {
                continue;
            }
            let mut a = Args::new();
            a.u32(hash).bool(false);
            let _ = cmd(g, SET_UNAVAILABLE_CONTENT_LOCATION, &a, 0);
        }
        next = end;
        if next >= STORY_PLACES.len() {
            if pause_until == 0 {
                zrox::log!("lrafa: {} lugares da historia abertos (repete a cada 20 s)", STORY_PLACES.len() - NEVER_OPEN.len());
            }
            next = 0;
            pause_until = g.now_ms() + PLACES_PAUSE_MS;
        }
        Ok(Flow::Continue)
    })
}

// ---------------------------------------------------------------------------------------------------------------
// Armas em qualquer lugar.

fn armed_step(g: &Game<'_>) {
    let Some(h) = player_handle(g) else { return };
    let mut a = Args::new();
    a.handle(h).u32(0);
    if yes(g, IS_WEAPON_SELECTION_DISABLED_FOR_PED, &a) {
        let mut a = Args::new();
        a.handle(h).bool(false);
        let _ = cmd(g, ENABLE_WEAPON_SELECTION_FOR_PED, &a, 0);
    }
    let player = cmd(g, GET_PLAYER_INDEX, &Args::new(), 1).map_or(0, |r| r.u32());
    let mut a = Args::new();
    a.u32(player).bool(false);
    let _ = cmd(g, DISABLE_PLAYER_FIRING, &a, 0);
}

// ---------------------------------------------------------------------------------------------------------------
// Trocar de personagem.

fn swap_page(sh: &SharedRef) -> Page {
    let other = sh.borrow().l16.original.is_some();
    page(
        SWAP,
        "Switch character",
        alloc::vec![
            Row::action(t("Switch to your partner")).description(t("Jason becomes Lucia or Lucia becomes Jason, where the story has them both. Your partner comes next to you first.")),
            Row::action(t("Become the nearest person")).description(t("You play as the person closest to you (up to 10 m). Back to my character returns.")),
            Row::action(t("Back to my character")).detail(if other { "" } else { "—" }).description(t("Back to your own character, where you left them.")),
        ],
    )
}

/// Por que não dá para trocar agora, se não dá.
fn swap_refused(g: &Game<'_>) -> Option<&'static str> {
    let me = g.player().ok()?;
    if matches!(me.vehicle(), Ok(Some(_))) {
        return Some(t("Get out of the vehicle first"));
    }
    if g.cutscene_active() {
        return Some(t("Not during a cutscene"));
    }
    if g.player_model_changed() {
        return Some(t("Go back to your character first (Player > Character)"));
    }
    None
}

fn switch_to_partner(g: &Game<'_>, sh: &SharedRef) -> Result<()> {
    if sh.borrow().l16.original.is_some() {
        say(g, t("Go back to yourself first"));
        return Ok(());
    }
    if let Some(why) = swap_refused(g) {
        say(g, why);
        return Ok(());
    }
    let partner = cmd(g, GET_PARTNER_CHARACTER_HASH, &Args::new(), 1).map_or(0, |r| r.u32());
    let mut a = Args::new();
    a.u32(partner);
    let index = cmd(g, QUERY_PERSCHAR_INDEX_FROM_HASH, &a, 2).map(|r| r.handle()).filter(|h| !h.is_none());
    let ped = index.and_then(|i| {
        let mut a = Args::new();
        a.handle(i);
        cmd(g, GET_PERSCHAR_PED_INDEX, &a, 2).map(|r| r.handle())
    });
    let Some(p) = ped.filter(|h| !h.is_none()).and_then(|h| g.ped_from_handle(h)) else {
        say(g, t("Your partner isn't available here"));
        return Ok(());
    };
    let me = g.player()?;
    let _ = p.teleport(me.ahead(1.5)?);
    g.switch_player_to(&p)?;
    zrox::log!("lrafa: troca para o parceiro {partner:#x}");
    Ok(())
}

fn become_nearest(g: &Game<'_>, sh: &SharedRef) -> Result<()> {
    if sh.borrow().l16.original.is_some() {
        say(g, t("Go back to yourself first"));
        return Ok(());
    }
    if let Some(why) = swap_refused(g) {
        say(g, why);
        return Ok(());
    }
    let me = g.player()?;
    let own = me.entity().handle()?;
    let found = g.nearby_peds(NEAREST_M)?.into_iter().find(|p| {
        p.is_alive()
            && !p.death_state().is_ok_and(|d| d.is_dead())
            && p.model().is_ok_and(|m| g.is_human_model(m) == Some(true) && character_name(m).is_none())
    });
    let Some(p) = found else {
        say(g, t("Nobody within 10 m"));
        return Ok(());
    };
    g.switch_player_to(&p)?;
    sh.borrow_mut().l16.original = Some(own);
    say(g, t("You're them now: Back to my character returns"));
    Ok(())
}

fn back_to_yourself(g: &Game<'_>, sh: &SharedRef) -> Result<()> {
    let Some(own) = sh.borrow().l16.original else {
        say(g, t("You're already yourself"));
        return Ok(());
    };
    let Some(p) = g.ped_from_handle(own) else {
        sh.borrow_mut().l16.original = None;
        say(g, t("Your own character is gone (the game removed them)"));
        return Ok(());
    };
    if let Ok(me) = g.player() {
        if matches!(me.vehicle(), Ok(Some(_))) {
            say(g, t("Get out of the vehicle first"));
            return Ok(());
        }
    }
    g.switch_player_to(&p)?;
    sh.borrow_mut().l16.original = None;
    say(g, t("Back to yourself"));
    Ok(())
}

// ---------------------------------------------------------------------------------------------------------------
// Fome e cansaço.

/// O personagem da história que se joga agora (Jason ou Lucia), se é um deles.
fn story_character(g: &Game<'_>) -> Option<u32> {
    let who = cmd(g, GET_CURRENT_CHARACTER, &Args::new(), 1)?.u32();
    (who == JASON || who == LUCIA).then_some(who)
}

fn stat(g: &Game<'_>, who: u32, which: i32) -> Option<i32> {
    let mut a = Args::new();
    a.u32(who).i32(which);
    cmd(g, GET_CHARACTER_STAT, &a, 1).map(|r| r.i32()).filter(|v| (0..=100).contains(v))
}

fn set_stat(g: &Game<'_>, which: i32, value: i32) -> Result<()> {
    let Some(who) = story_character(g) else {
        say(g, t("Only for Jason and Lucia"));
        return Ok(());
    };
    let before = stat(g, who, which);
    let mut a = Args::new();
    a.u32(who).i32(which).i32(value);
    let _ = cmd(g, SET_CHARACTER_STAT, &a, 0);
    let after = stat(g, who, which);
    zrox::log!("lrafa: atributo {which} de {who:#x}: {before:?} -> {after:?}");
    if after == Some(value) {
        say(g, &tf("Done: {} now", &[&value]));
    } else {
        say(g, t("The game didn't take the change"));
    }
    Ok(())
}

fn needs_page(g: &Game<'_>) -> Page {
    let who = story_character(g);
    let shown = |which| match who.and_then(|w| stat(g, w, which)) {
        Some(v) => alloc::format!("{v}"),
        None => String::from("—"),
    };
    let what = t("The game counts 0 to 100. Set it and look at your character: the row above shows what the game has now.");
    page(
        NEEDS,
        "Hunger and tiredness",
        alloc::vec![
            Row::action(t("Hunger")).detail(shown(STAT_HUNGER)).description(t("What the game has now (select to read again).")),
            Row::action(t("Hunger to 0")).description(what),
            Row::action(t("Hunger to 100")).description(what),
            Row::action(t("Tiredness")).detail(shown(STAT_TIRED)).description(t("What the game has now (select to read again).")),
            Row::action(t("Tiredness to 0")).description(what),
            Row::action(t("Tiredness to 100")).description(what),
        ],
    )
}

// ---------------------------------------------------------------------------------------------------------------
// Busca em todas as páginas.

pub(crate) fn search_row() -> Row {
    Row::submenu(t("Search")).description(t("Type part of an option's name to find it in any page."))
}

fn search_hint() -> Row {
    Row::action(t("(type to search)")).description(t("Type part of an option's name to find it in any page."))
}

/// Tira acentos simples e põe em minúsculas, para "acao" achar "Ação".
fn fold(s: &str) -> String {
    s.chars()
        .flat_map(|c| c.to_lowercase())
        .map(|c| match c {
            'á' | 'à' | 'â' | 'ã' | 'ä' => 'a',
            'é' | 'ê' | 'è' | 'ë' => 'e',
            'í' | 'ì' | 'î' | 'ï' => 'i',
            'ó' | 'ò' | 'ô' | 'õ' | 'ö' => 'o',
            'ú' | 'ù' | 'û' | 'ü' => 'u',
            'ç' => 'c',
            'ñ' => 'n',
            c => c,
        })
        .collect()
}

impl LRafaMenu {
    /// As páginas que a busca olha, montadas agora (com o que está ligado).
    fn searchable(&self, g: &Game<'_>, id: u32) -> Option<Page> {
        match id {
            MAIN => Some(self.main_page()),
            PLAYER => self.player_page(g).ok(),
            VEHICLE => Some(Self::vehicle_page(g, &self.shared)),
            WORLD => Some(self.world_page(g)),
            TELEPORT => Some(self.teleport_page(g)),
            SETTINGS => Some(Self::settings_page(g)),
            _ => None,
        }
    }

    fn search_rows(&self, g: &Game<'_>, query: &str) -> Vec<Row> {
        let q = fold(query.trim());
        let mut hits = Vec::new();
        let mut rows = Vec::new();
        if q.chars().count() >= SEARCH_MIN {
            for id in [PLAYER, VEHICLE, WORLD, TELEPORT, SETTINGS, MAIN] {
                let Some(p) = self.searchable(g, id) else { continue };
                let title: String = p.title.rsplit('\u{1}').next().unwrap_or(&p.title).into();
                for (i, r) in p.rows.iter().enumerate() {
                    if rows.len() >= SEARCH_MAX {
                        break;
                    }
                    if fold(&r.label).contains(&q) || fold(&r.description).contains(&q) {
                        rows.push(Row::action(r.label.clone()).detail(title.clone()).description(r.description.clone()));
                        hits.push((id, i));
                    }
                }
            }
            if rows.is_empty() {
                rows.push(Row::action(t("(nothing found)")).description(t("Try another word.")));
            }
        } else {
            rows.push(search_hint());
        }
        self.shared.borrow_mut().l16.hits = hits;
        rows
    }

    pub(crate) fn ldr16_event(&mut self, g: &Game<'_>, menu: &mut Menu, event: &Event) -> Result<bool> {
        let sh = self.shared.clone();
        match *event {
            // ---- busca
            Event::Selected { page: MAIN, row: MAIN_SEARCH } => {
                sh.borrow_mut().l16.hits.clear();
                menu.push(page(SEARCH, "Search", alloc::vec![search_hint()]).with_search());
            }
            Event::Search { page: SEARCH, ref text } => {
                let rows = self.search_rows(g, text);
                if let Some(p) = menu.page_mut() {
                    p.set_rows(rows);
                }
            }
            Event::Selected { page: SEARCH, row } => {
                let hit = sh.borrow().l16.hits.get(row).copied();
                let Some((id, r)) = hit else { return Ok(true) };
                if id == MAIN {
                    // a página principal já está embaixo: volta para ela, na linha achada
                    menu.pop();
                    if let Some(p) = menu.page_mut() {
                        p.select(r);
                    }
                    return Ok(true);
                }
                if let Some(mut p) = self.searchable(g, id) {
                    p.select(r);
                    menu.push(p);
                }
            }

            // ---- interiores
            Event::Selected { page: TELEPORT, row: TP_INTERIORS } => {
                let rows = interior_rows(&sh, "");
                menu.push(page(INTERIORS_PAGE, "Interiors", rows).with_search());
            }
            Event::Search { page: INTERIORS_PAGE, ref text } => {
                let rows = interior_rows(&sh, text);
                if let Some(p) = menu.page_mut() {
                    p.set_rows(rows);
                }
            }
            Event::Selected { page: INTERIORS_PAGE, row } => {
                let i = sh.borrow().l16.listed.get(row).copied();
                if let Some(i) = i {
                    menu.close();
                    go_inside(g, &sh, i)?;
                }
            }

            // ---- mundo
            Event::Toggled { page: WORLD, row: WORLD_DOORS, on } => {
                if let Some(id) = sh.borrow_mut().l16.doors.take() {
                    g.cancel(id);
                }
                if on {
                    let sh2 = sh.clone();
                    let id = g.every(DOORS_MS, move |g| {
                        doors_step(g, &sh2);
                        Ok(Flow::Continue)
                    });
                    sh.borrow_mut().l16.doors = Some(id);
                }
                say(g, &alloc::format!("{}: {}", t("Open locked doors"), on_off(on)));
            }
            Event::Toggled { page: WORLD, row: WORLD_PLACES, on } => {
                if let Some(id) = sh.borrow_mut().l16.places.take() {
                    g.cancel(id);
                }
                if on {
                    sh.borrow_mut().l16.places = Some(places_task(g));
                }
                say(g, &alloc::format!("{}: {}", t("Open the story's closed places"), on_off(on)));
            }

            // ---- jogador
            Event::Toggled { page: PLAYER, row: PLAYER_ARMED, on } => {
                if let Some(id) = sh.borrow_mut().l16.armed.take() {
                    g.cancel(id);
                }
                if on {
                    let id = g.every(1, |g| {
                        armed_step(g);
                        Ok(Flow::Continue)
                    });
                    sh.borrow_mut().l16.armed = Some(id);
                }
                say(g, &alloc::format!("{}: {}", t("Weapons anywhere"), on_off(on)));
            }
            Event::Selected { page: PLAYER, row: PLAYER_SWAP } => menu.push(swap_page(&sh)),
            Event::Selected { page: SWAP, row } => {
                match row {
                    SWAP_PARTNER => switch_to_partner(g, &sh)?,
                    SWAP_NEAREST => become_nearest(g, &sh)?,
                    SWAP_BACK => back_to_yourself(g, &sh)?,
                    _ => {}
                }
                if let Some(p) = menu.page_mut() {
                    p.set_rows(swap_page(&sh).rows);
                }
            }
            Event::Selected { page: PLAYER, row: PLAYER_NEEDS } => menu.push(needs_page(g)),
            Event::Selected { page: NEEDS, row } => {
                match row {
                    NEEDS_HUNGER_0 => set_stat(g, STAT_HUNGER, 0)?,
                    NEEDS_HUNGER_100 => set_stat(g, STAT_HUNGER, 100)?,
                    NEEDS_TIRED_0 => set_stat(g, STAT_TIRED, 0)?,
                    NEEDS_TIRED_100 => set_stat(g, STAT_TIRED, 100)?,
                    NEEDS_HUNGER | NEEDS_TIRED if story_character(g).is_none() => say(g, t("Only for Jason and Lucia")),
                    _ => {}
                }
                if let Some(p) = menu.page_mut() {
                    let keep = p.selected();
                    p.set_rows(needs_page(g).rows);
                    p.select(keep);
                }
            }
            _ => return Ok(false),
        }
        Ok(true)
    }
}
