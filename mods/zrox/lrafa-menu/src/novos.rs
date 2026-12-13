//! LDR Menu 1.5: a segunda rodada de ideias dos outros mods (docs/ldr-menu-analise-mods-2026-12-13.md), feitas aqui do
//! zero com o SDK do Z-ROX: destravar o personagem, invisível, ninguém te nota, vida em dobro, efeitos de tiro, reparo
//! automático, piloto automático até o marcador, revelar o mapa, ir para onde a câmera olha e entrar em carro trancado.
//!
//! Os comandos do jogo que o SDK não embrulha vão pelo `call_by_hash`, com os argumentos que o código do jogo 1.0.2.1 lê
//! (conferidos pelo VISE, github.com/letilav0/VISE, docs/natives-verified-1.0.2.1.md, MIT).

use alloc::vec::Vec;

use zrox::commands::Args;
use zrox::menu::{Event, Menu, Page, Row};
use zrox::query::{Force, Hits};
use zrox::{look_direction, Flow, Ped, TaskId, Vec3, Vehicle};

use crate::*;

// Linhas novas no fim de cada página (depois das do fun.rs e do more.rs).
pub(crate) const PLAYER_UNSTUCK: usize = 22;
pub(crate) const PLAYER_INVISIBLE: usize = 23;
pub(crate) const PLAYER_UNNOTICED: usize = 24;
pub(crate) const PLAYER_DOUBLE_HEALTH: usize = 25;
pub(crate) const PLAYER_SHOTS: usize = 26;
pub(crate) const PLAYER_HEAT: usize = 27;
pub(crate) const VEHICLE_AUTO_REPAIR: usize = 17;
pub(crate) const VEHICLE_AUTOPILOT: usize = 18;
pub(crate) const VEHICLE_NITRO: usize = 19;
pub(crate) const VEHICLE_FUEL: usize = 20;
pub(crate) const VEHICLE_LIGHTS: usize = 21;
pub(crate) const WORLD_REVEAL_MAP: usize = 25;

/// A página dos efeitos de tiro.
pub(crate) const SHOTS: u32 = 40;

/// Comandos do jogo que o SDK não tem.
const SET_VEHICLE_DOORS_LOCKED: u64 = 0xF8A2_AA26_6908_7595;
/// As duas travas de ignição (bits 13 e 12 do motor): FALSE as tira (Kerosene, MIT, src/nokey.cpp; VISE e gta6master).
const SET_VEHICLE_NEEDS_KEYS: u64 = 0xE0EF_4FFB_6A7C_23C7;
const SET_VEHICLE_IMMOBILIZED: u64 = 0xEF71_85CF_3B34_C7C6;
/// O mapa sem névoa: o jogo tem um só mapa de névoa, 0x36548962, achado no jogo rodando pelo Kyuhl para o Kerosene
/// (MIT, src/world.cpp, 0.10.1); o comando de revelar não faz nada com outro. O SET_MINIMAP_HIDE_FOW não faz nada
/// (o SunBurn o tirou por isso).
const SET_MINIMAP_FOW_REVEAL_COORDINATE: u64 = 0xA991_3491_8CCB_7BFD;
const SET_MINIMAP_FOW_SHOULD_UPDATE: u64 = 0x0815_AC2C_9CD5_5EF4;
const FOG_MAP: u32 = 0x3654_8962;
const FOW_STEP: f32 = 25.0;
const MAP_X: (f32, f32) = (-10_500.0, 3_800.0);
const MAP_Y: (f32, f32) = (-8_700.0, 9_600.0);
/// Quanto tempo por quadro o revelar usa (para não travar a imagem), e o prazo do segundo clique.
const FOW_BUDGET_MS: u64 = 4;
const CONFIRM_MS: u64 = 4_000;
const IS_PED_SHOOTING: u64 = 0x32F8_0E5E_CB9E_97D7;
/// Nitro e gasolina (do Palmline, Raxu14/palmline, GPL-3.0; "worldsmith by worldsmithh": toggles.rs). O "pôr nitro" é
/// o comando de pôr peça (ADD_VEHICLE_CUSTOM_ITEM) com a peça do kit de nitro.
const HAS_NITROUS: u64 = 0xCAC4_3A3D_F623_52DD;
const FIT_CUSTOM_ITEM: u64 = 0xF8D9_720A_B963_3C40;
const NITROUS_KIT: u32 = 0x587B_20F4;
const SET_NITROUS_LEVEL: u64 = 0xF860_8BD9_6BB7_A1E7;
const SET_PETROL_LEVEL_FRACTION: u64 = 0x27AF_2B2C_B362_AC7B;
/// Luzes de emergência sem a sirene (do vicenativeels, MIT, e do lightbar, GPL-3.0).
const SET_VEHICLE_HAS_MUTED_SIRENS: u64 = 0xA8F2_1F3C_1960_BF50;
const SET_VEHICLE_SPECIAL_LIGHTS: u64 = 0x1B91_07B9_A2DD_FF65;
const KEEP_MS: u64 = 1_000;
/// Portas destrancadas (o 1 do SET_VEHICLE_DOORS_LOCKED).
const DOORS_UNLOCKED: i32 = 1;

/// Até onde a mira e o "para onde olho" alcançam.
const LOOK_M: f32 = 400.0;
const SHOT_M: f32 = 200.0;
/// Um tiro por vez: o efeito não se repete antes disso (a arma automática atira muitas vezes por segundo).
const SHOT_GAP_MS: u64 = 220;
/// A explosão dos tiros explosivos: a de granada (índice 0 da tabela do jogo), dano normal, tremor pequeno.
const EXPLOSION_KIND: u32 = 0;
const EXPLOSION_SHAKE: f32 = 0.3;
/// O empurrão dos tiros que empurram, em m/s de mudança na velocidade (vezes a massa, pelo jogo).
const PUSH: f32 = 25.0;
/// De quanto em quanto tempo o reparo automático olha o veículo, e abaixo de quanto da vida ele conserta.
const REPAIR_MS: u64 = 1_000;
const REPAIR_BELOW: f32 = 0.97;
/// Piloto automático: a velocidade (m/s, uns 90 km/h), onde para e de quanto em quanto tempo confere.
const AUTOPILOT_SPEED: f32 = 25.0;
const AUTOPILOT_STOP_M: f32 = 12.0;
const AUTOPILOT_CHECK_MS: u64 = 1_000;
/// O invisível é refeito de tempos em tempos (trocar de roupa ou de personagem desfaz).
const INVISIBLE_MS: u64 = 2_000;

/// Os efeitos de tiro, na ordem da página.
#[derive(Clone, Copy, PartialEq, Eq, Default)]
pub(crate) enum Shot {
    #[default]
    Normal,
    Explosive,
    Fire,
    Teleport,
    Push,
}

const SHOT_KINDS: [(Shot, &str, &str); 5] = [
    (Shot::Normal, "Normal", "Shots do what they always do."),
    (Shot::Explosive, "Explosive", "Where the shot hits, it explodes. Careful up close."),
    (Shot::Fire, "Fire", "Where the shot hits, it catches fire."),
    (Shot::Teleport, "Teleport", "You go where the shot hits."),
    (Shot::Push, "Push", "Whatever the shot hits is thrown away."),
];

fn shot_name(s: Shot) -> &'static str {
    SHOT_KINDS.iter().find(|k| k.0 == s).map_or("Normal", |k| k.1)
}

/// O que fica ligado enquanto o menu roda (o `on_unload` desfaz).
#[derive(Default)]
pub(crate) struct Novos {
    invisible: Option<TaskId>,
    unnoticed: bool,
    /// A vida máxima de antes da vida em dobro.
    health_before: Option<i32>,
    shot: Shot,
    shot_task: Option<TaskId>,
    repair: Option<TaskId>,
    autopilot: Option<TaskId>,
    /// Quando o "Revelar o mapa" foi apertado a primeira vez (pede confirmação) e se está revelando agora.
    reveal_asked: u64,
    nitro: bool,
    fuel: bool,
    lights: bool,
    keep: Option<TaskId>,
    revealing: bool,
}

pub(crate) fn unload(g: &Game<'_>, sh: &SharedRef) {
    stop_invisible(g, sh);
    stop_shots(g, sh);
    stop_autopilot(g, sh, false);
    let mut s = sh.borrow_mut();
    if let Some(id) = s.novos.repair.take() {
        g.cancel(id);
    }
    if let Some(id) = s.novos.keep.take() {
        g.cancel(id);
    }
    if core::mem::take(&mut s.novos.unnoticed) {
        if let Ok(me) = g.player() {
            let _ = me.set_ignored_by_everyone(false);
        }
    }
    if let Some(max) = s.novos.health_before.take() {
        if let Ok(me) = g.player() {
            let _ = me.set_max_health(max);
        }
    }
}

pub(crate) fn player_rows(sh: &SharedRef) -> Vec<Row> {
    let s = sh.borrow();
    alloc::vec![
        Row::action(t("Get unstuck"))
            .description(t("Stops whatever your character is stuck doing and gives back the game's camera (frozen, no collision, a camera left by a mod).")),
        Row::toggle(t("Invisible"), s.novos.invisible.is_some())
            .description(t("Nobody sees your character, you included. People can still bump into you.")),
        Row::toggle(t("Nobody notices you"), s.novos.unnoticed)
            .description(t("People and gangs ignore you: no fights, no running away, no calling the police.")),
        Row::toggle(t("Double health"), s.novos.health_before.is_some()).description(t("Twice the health, and full.")),
        Row::submenu(t("Shot effect")).detail(t(shot_name(s.novos.shot))).description(t("Explosive, fire, teleport or push shots.")),
        Row::action(t("Clear wanted and heat"))
            .description(t("Takes the stars and also what the police still remember: crimes on record, witnesses and calls.")),
    ]
}

pub(crate) fn vehicle_rows(sh: &SharedRef) -> Vec<Row> {
    let s = sh.borrow();
    alloc::vec![
        Row::toggle(t("Auto-repair"), s.novos.repair.is_some()).description(t("The vehicle you're in fixes itself as soon as it gets damaged.")),
        Row::toggle(t("Drive me to the waypoint"), s.novos.autopilot.is_some())
            .description(t("Your character drives to the waypoint on their own. Turn it off to take the wheel back.")),
        Row::toggle(t("Unlimited nitro"), s.novos.nitro).description(t("Fits nitro to the vehicle you're in and keeps it full.")),
        Row::toggle(t("Never runs out of fuel"), s.novos.fuel).description(t("The tank of the vehicle you're in stays full.")),
        Row::action(t("Emergency lights")).description(t("Police, ambulance or fire truck: turns the lights on or off without the siren.")),
    ]
}

pub(crate) fn world_rows(sh: &SharedRef) -> Vec<Row> {
    let _ = sh;
    alloc::vec![Row::action(t("Reveal the map"))
        .description(t("Clears the fog from the whole pause map in a few seconds. Press twice: it's saved with your game and can't be undone."))]
}

fn shots_page(sh: &SharedRef) -> Page {
    let now = sh.borrow().novos.shot;
    let rows = SHOT_KINDS
        .iter()
        .map(|(k, name, what)| Row::action(t(name)).detail(if *k == now { t("active") } else { "" }).description(t(what)))
        .collect();
    page(SHOTS, "Shot effect", rows)
}

// ---------------------------------------------------------------------------------------------------------------
// Comandos do jogo pelo hash.

/// Destranca o veículo e tira a chave (para o jogador entrar sem quebrar o vidro nem ficar preso na porta).
pub(crate) fn unlock(g: &Game<'_>, v: &Vehicle<'_>) {
    let Ok(h) = v.entity().handle() else { return };
    let mut a = Args::new();
    a.handle(h).i32(DOORS_UNLOCKED);
    // SAFETY: SET_VEHICLE_DOORS_LOCKED recebe (Vehicle, i32) e não devolve nada.
    let _ = unsafe { g.call_by_hash(SET_VEHICLE_DOORS_LOCKED, &a, 0) };
    let mut a = Args::new();
    a.handle(h).bool(false);
    // SAFETY: _SET_VEHICLE_NEEDS_KEYS recebe (Vehicle, bool) e não devolve nada.
    let _ = unsafe { g.call_by_hash(SET_VEHICLE_NEEDS_KEYS, &a, 0) };
    // SAFETY: o mesmo (Vehicle, bool), sem resultado.
    let _ = unsafe { g.call_by_hash(SET_VEHICLE_IMMOBILIZED, &a, 0) };
}

/// Destranca de novo 1 s e 4 s depois: o jogo pode trancar o veículo nos primeiros quadros (como o Kerosene faz).
pub(crate) fn unlock_later(g: &Game<'_>, h: zrox::ScriptHandle) {
    // um handle ainda todo em uns é de um veículo que o jogo não terminou de criar (VISE, trainer.hpp:660)
    if h.0.iter().all(|&x| x == u64::MAX) {
        return;
    }
    for ms in [1_000, 4_000] {
        g.after(ms, move |g| {
            if let Some(v) = g.vehicle_from_handle(h) {
                unlock(g, &v);
            }
            Ok(())
        });
    }
}

/// Revela o mapa inteiro: um ponto a cada 25 m, alguns milissegundos por quadro.
fn reveal_map(g: &Game<'_>, sh: &SharedRef) {
    let now = g.now_ms();
    {
        let mut s = sh.borrow_mut();
        if s.novos.revealing {
            say(g, t("Already revealing the map: a few seconds"));
            return;
        }
        if s.novos.reveal_asked == 0 || now > s.novos.reveal_asked + CONFIRM_MS {
            s.novos.reveal_asked = now;
            drop(s);
            say(g, t("Press Reveal the map again to clear the fog from the whole map. It can't be undone"));
            return;
        }
        s.novos.reveal_asked = 0;
        s.novos.revealing = true;
    }
    zrox::log!("lrafa: revelar mapa");
    say(g, t("Revealing the map..."));
    let shared = sh.clone();
    let mut y = MAP_Y.0;
    let mut x = MAP_X.0;
    let mut sent = 0u32;
    g.every(1, move |g| {
        g.want_frequent_steps(1_000);
        let until = g.now_ms() + FOW_BUDGET_MS;
        let mut n = 0u32;
        while y <= MAP_Y.1 {
            let mut a = Args::new();
            a.vec3(Vec3::new(x, y, 0.0)).u32(FOG_MAP);
            // SAFETY: SET_MINIMAP_FOW_REVEAL_COORDINATE recebe (Vector3, u32) e não devolve nada.
            let _ = unsafe { g.call_by_hash(SET_MINIMAP_FOW_REVEAL_COORDINATE, &a, 0) };
            sent += 1;
            n += 1;
            x += FOW_STEP;
            if x > MAP_X.1 {
                x = MAP_X.0;
                y += FOW_STEP;
            }
            if n % 64 == 0 && g.now_ms() >= until {
                return Ok(Flow::Continue);
            }
        }
        let mut a = Args::new();
        a.bool(true).u32(FOG_MAP);
        // SAFETY: _SET_MINIMAP_FOW_SHOULD_UPDATE recebe (bool, u32) e não devolve nada.
        let _ = unsafe { g.call_by_hash(SET_MINIMAP_FOW_SHOULD_UPDATE, &a, 0) };
        shared.borrow_mut().novos.revealing = false;
        zrox::log!("lrafa: mapa revelado ({sent} pontos)");
        say(g, t("Map revealed: open the pause map"));
        Ok(Flow::Stop)
    });
}

/// Um comando que recebe (veículo, valor).
fn on_vehicle(g: &Game<'_>, hash: u64, v: &Vehicle<'_>, f: impl FnOnce(&mut Args)) -> Option<zrox::commands::Results> {
    let h = v.entity().handle().ok()?;
    let mut a = Args::new();
    a.handle(h);
    f(&mut a);
    // SAFETY: os comandos de veículo daqui recebem (Vehicle, um valor) como no Palmline e no vicenativeels.
    unsafe { g.call_by_hash(hash, &a, 1) }
}

/// Nitro cheio e tanque cheio no veículo do jogador, de segundo em segundo, enquanto um dos dois estiver ligado.
fn keep_step(g: &Game<'_>, nitro: bool, fuel: bool) {
    let Ok(me) = g.player() else { return };
    let Ok(Some(v)) = me.vehicle() else { return };
    if !v.is_ready() {
        return;
    }
    if nitro {
        let has = on_vehicle(g, HAS_NITROUS, &v, |_| {}).is_some_and(|r| r.bool());
        if !has {
            on_vehicle(g, FIT_CUSTOM_ITEM, &v, |a| {
                a.u32(NITROUS_KIT);
            });
        }
        on_vehicle(g, SET_NITROUS_LEVEL, &v, |a| {
            a.f32(1.0);
        });
    }
    if fuel {
        on_vehicle(g, SET_PETROL_LEVEL_FRACTION, &v, |a| {
            a.f32(1.0);
        });
    }
}

fn restart_keep(g: &Game<'_>, sh: &SharedRef) {
    let mut s = sh.borrow_mut();
    if let Some(id) = s.novos.keep.take() {
        g.cancel(id);
    }
    let (nitro, fuel) = (s.novos.nitro, s.novos.fuel);
    if nitro || fuel {
        s.novos.keep = Some(g.every(KEEP_MS, move |g| {
            keep_step(g, nitro, fuel);
            Ok(Flow::Continue)
        }));
    }
}

fn is_shooting(g: &Game<'_>, p: &Ped<'_>) -> bool {
    let Ok(h) = p.entity().handle() else { return false };
    let mut a = Args::new();
    a.handle(h);
    // SAFETY: IS_PED_SHOOTING recebe (Ped) e devolve bool.
    unsafe { g.call_by_hash(IS_PED_SHOOTING, &a, 1) }.is_some_and(|r| r.bool())
}

// ---------------------------------------------------------------------------------------------------------------
// Para onde a câmera olha.

/// O primeiro ponto em que a linha da câmera bate (a partir da altura do jogador, para não contar o que está entre a
/// câmera e ele), até `range` metros. Volta o ponto e o que foi atingido.
fn aimed<'g>(g: &'g Game<'_>, range: f32) -> Option<zrox::query::RayHit<'g>> {
    let me = g.player().ok()?;
    let here = me.position().ok()?;
    let cam = g.rendered_camera();
    let dir = look_direction(cam.rotation);
    let from = cam.position + dir * cam.position.distance(here);
    let skip = match me.vehicle().ok().flatten() {
        Some(v) => v.entity(),
        None => me.entity(),
    };
    g.raycast(from, from + dir * range, Hits::EVERYTHING, Some(&skip)).ok().flatten()
}

/// Leva o jogador (ou o veículo dele) para onde a câmera olha.
pub(crate) fn go_where_looking(g: &Game<'_>, sh: &SharedRef) -> Result<()> {
    let Some(hit) = aimed(g, LOOK_M) else {
        say(g, t("Look at the ground or a wall a little closer"));
        return Ok(());
    };
    // um pouco antes do ponto e para cima, para não ficar dentro da parede
    let me = g.player()?;
    let from = (me.position()?, me.heading()?);
    let to = hit.position + hit.normal * 1.0 + Vec3::new(0.0, 0.0, 0.5);
    match me.vehicle()? {
        Some(v) => car_teleport(g, &v, Some(to))?,
        None => me.teleport(to)?,
    }
    sh.borrow_mut().back = Some(from);
    zrox::log!("lrafa: para onde olho {:.0},{:.0},{:.0}", to.x, to.y, to.z);
    Ok(())
}

// ---------------------------------------------------------------------------------------------------------------
// Efeitos de tiro.

fn stop_shots(g: &Game<'_>, sh: &SharedRef) {
    if let Some(id) = sh.borrow_mut().novos.shot_task.take() {
        g.cancel(id);
    }
}

fn shot_step(g: &Game<'_>, kind: Shot, last: &mut u64) -> Result<()> {
    if g.menu_is_open() {
        return Ok(());
    }
    let me = g.player()?;
    if !is_shooting(g, &me) {
        return Ok(());
    }
    let now = g.now_ms();
    if now < *last + SHOT_GAP_MS {
        return Ok(());
    }
    *last = now;
    let Some(hit) = aimed(g, SHOT_M) else { return Ok(()) };
    let at = hit.position;
    // perto demais, a explosão e o fogo pegariam o próprio jogador
    let close = me.position().map(|p| p.distance(at) < 6.0).unwrap_or(true);
    match kind {
        Shot::Normal => {}
        Shot::Explosive if !close => g.add_explosion(at, EXPLOSION_KIND, 1.0, true, false, EXPLOSION_SHAKE)?,
        Shot::Fire if !close => g.start_fire(at)?,
        Shot::Explosive | Shot::Fire => {}
        Shot::Teleport => {
            if me.vehicle()?.is_none() {
                me.teleport(at + hit.normal * 1.0 + Vec3::new(0.0, 0.0, 0.5))?;
            }
        }
        Shot::Push => {
            if let Some(e) = hit.entity {
                let dir = look_direction(g.rendered_camera().rotation);
                let _ = e.activate_physics();
                e.apply_force(Force::Impulse, (dir + Vec3::new(0.0, 0.0, 0.3)) * PUSH, Vec3::new(0.0, 0.0, 0.0), false)?;
            }
        }
    }
    Ok(())
}

// ---------------------------------------------------------------------------------------------------------------
// Invisível.

fn stop_invisible(g: &Game<'_>, sh: &SharedRef) {
    if let Some(id) = sh.borrow_mut().novos.invisible.take() {
        g.cancel(id);
        if let Ok(me) = g.player() {
            let _ = me.entity().reset_alpha();
        }
    }
}

// ---------------------------------------------------------------------------------------------------------------
// Piloto automático.

fn stop_autopilot(g: &Game<'_>, sh: &SharedRef, clear: bool) {
    if let Some(id) = sh.borrow_mut().novos.autopilot.take() {
        g.cancel(id);
        if clear {
            if let Ok(me) = g.player() {
                let _ = me.clear_tasks();
            }
        }
    }
}

/// Onde fica o marcador, com a altura do chão (ou a do jogador, se o chão de lá ainda não carregou).
fn waypoint_spot(g: &Game<'_>, z: f32) -> Option<Vec3> {
    let (x, y) = g.waypoint()?;
    let probe = Vec3::new(x, y, z);
    Some(Vec3::new(x, y, g.ground_height(probe).unwrap_or(z)))
}

fn start_autopilot(g: &Game<'_>, sh: &SharedRef) -> Result<bool> {
    let me = g.player()?;
    let Some(v) = me.vehicle()? else {
        say(g, t("Get in a vehicle first"));
        return Ok(false);
    };
    if !v.driver()?.is_some_and(|d| d.entity() == me.entity()) {
        say(g, t("You need to be the driver"));
        return Ok(false);
    }
    let Some(to) = waypoint_spot(g, me.position()?.z) else {
        say(g, t("Mark a waypoint on the map first"));
        return Ok(false);
    };
    me.drive_to(&v, to, AUTOPILOT_SPEED, zrox::DrivingStyle::NORMAL, AUTOPILOT_STOP_M)?;
    let shared = sh.clone();
    let id = g.every(AUTOPILOT_CHECK_MS, move |g| {
        let Ok(me) = g.player() else { return Ok(Flow::Continue) };
        let (Ok(Some(_)), Ok(here)) = (me.vehicle(), me.position()) else {
            // saiu do veículo: acabou
            shared.borrow_mut().novos.autopilot = None;
            return Ok(Flow::Stop);
        };
        let arrived = g.waypoint().is_none_or(|(x, y)| Vec3::new(x, y, here.z).distance(here) <= AUTOPILOT_STOP_M * 2.0);
        if arrived {
            shared.borrow_mut().novos.autopilot = None;
            let _ = me.clear_tasks();
            say(g, t("You've arrived"));
            return Ok(Flow::Stop);
        }
        Ok(Flow::Continue)
    });
    sh.borrow_mut().novos.autopilot = Some(id);
    Ok(true)
}

impl LRafaMenu {
    /// Os eventos das linhas deste arquivo. Volta `true` se o evento era de uma delas.
    pub(crate) fn novos_event(&mut self, g: &Game<'_>, menu: &mut Menu, event: &Event) -> Result<bool> {
        let sh = self.shared.clone();
        match *event {
            Event::Selected { page: PLAYER, row: PLAYER_UNSTUCK } => {
                // as câmeras do próprio menu primeiro; depois a do jogo volta, mesmo que outro mod tenha deixado a dele
                crate::extras::stop_cameras(g, &sh);
                let _ = unstick_camera(g);
                let me = g.player()?;
                me.clear_tasks()?;
                if me.vehicle()?.is_none() {
                    // um pouco para cima, caso esteja preso no chão ou num objeto
                    let p = me.position()?;
                    let _ = me.teleport(p + Vec3::new(0.0, 0.0, 0.4));
                }
                say(g, t("Unstuck"));
            }
            Event::Toggled { page: PLAYER, row: PLAYER_INVISIBLE, on } => {
                stop_invisible(g, &sh);
                if on {
                    g.player()?.entity().set_alpha(0)?;
                    let id = g.every(INVISIBLE_MS, |g| {
                        if let Ok(me) = g.player() {
                            if me.entity().alpha().unwrap_or(0) != 0 {
                                let _ = me.entity().set_alpha(0);
                            }
                        }
                        Ok(Flow::Continue)
                    });
                    sh.borrow_mut().novos.invisible = Some(id);
                }
                say(g, &alloc::format!("{}: {}", t("Invisible"), on_off(on)));
            }
            Event::Toggled { page: PLAYER, row: PLAYER_UNNOTICED, on } => {
                g.player()?.set_ignored_by_everyone(on)?;
                sh.borrow_mut().novos.unnoticed = on;
                say(g, &alloc::format!("{}: {}", t("Nobody notices you"), on_off(on)));
            }
            Event::Toggled { page: PLAYER, row: PLAYER_DOUBLE_HEALTH, on } => {
                let me = g.player()?;
                let before = sh.borrow_mut().novos.health_before.take();
                if let Some(max) = before {
                    me.set_max_health(max)?;
                    let _ = me.set_health(me.health()?.min(max));
                }
                if on {
                    let max = me.max_health()?;
                    let got = me.set_max_health(max.saturating_mul(2))?;
                    let _ = me.set_health(got);
                    sh.borrow_mut().novos.health_before = Some(max);
                }
                say(g, &alloc::format!("{}: {}", t("Double health"), on_off(on)));
            }
            Event::Selected { page: PLAYER, row: PLAYER_SHOTS } => menu.push(shots_page(&sh)),
            Event::Selected { page: PLAYER, row: PLAYER_HEAT } => {
                clear_heat(g)?;
                say(g, t("Wanted level and police heat cleared"));
            }
            Event::Selected { page: SHOTS, row } => {
                let Some(&(kind, name, _)) = SHOT_KINDS.get(row) else { return Ok(true) };
                stop_shots(g, &sh);
                sh.borrow_mut().novos.shot = kind;
                if kind != Shot::Normal {
                    let mut last = 0u64;
                    let id = g.every(1, move |g| {
                        g.want_frequent_steps(1_000);
                        let _ = shot_step(g, kind, &mut last);
                        Ok(Flow::Continue)
                    });
                    sh.borrow_mut().novos.shot_task = Some(id);
                }
                zrox::log!("lrafa: tiro {name}");
                if let Some(p) = menu.page_mut() {
                    p.set_rows(shots_page(&sh).rows);
                }
                say(g, &alloc::format!("{}: {}", t("Shot effect"), t(name)));
            }
            Event::Toggled { page: VEHICLE, row: VEHICLE_AUTO_REPAIR, on } => {
                if let Some(id) = sh.borrow_mut().novos.repair.take() {
                    g.cancel(id);
                }
                if on {
                    let id = g.every(REPAIR_MS, |g| {
                        let Ok(me) = g.player() else { return Ok(Flow::Continue) };
                        if let Ok(Some(v)) = me.vehicle() {
                            if let Ok((hp, max)) = v.entity().health() {
                                if max > 0.0 && hp < max * REPAIR_BELOW {
                                    let _ = v.repair();
                                }
                            }
                        }
                        Ok(Flow::Continue)
                    });
                    sh.borrow_mut().novos.repair = Some(id);
                }
                say(g, &alloc::format!("{}: {}", t("Auto-repair"), on_off(on)));
            }
            Event::Toggled { page: VEHICLE, row: VEHICLE_AUTOPILOT, on } => {
                stop_autopilot(g, &sh, true);
                let on = on && start_autopilot(g, &sh)?;
                if let Some(p) = menu.page_mut() {
                    if let Some(r) = p.rows.get_mut(VEHICLE_AUTOPILOT) {
                        r.kind = zrox::menu::RowKind::Toggle(on);
                    }
                }
                say(g, &alloc::format!("{}: {}", t("Drive me to the waypoint"), on_off(on)));
            }
            Event::Selected { page: WORLD, row: WORLD_REVEAL_MAP } => reveal_map(g, &sh),
            Event::Toggled { page: VEHICLE, row: VEHICLE_NITRO, on } => {
                sh.borrow_mut().novos.nitro = on;
                restart_keep(g, &sh);
                keep_step(g, on, false);
                say(g, &alloc::format!("{}: {}", t("Unlimited nitro"), on_off(on)));
            }
            Event::Toggled { page: VEHICLE, row: VEHICLE_FUEL, on } => {
                sh.borrow_mut().novos.fuel = on;
                restart_keep(g, &sh);
                say(g, &alloc::format!("{}: {}", t("Never runs out of fuel"), on_off(on)));
            }
            Event::Selected { page: VEHICLE, row: VEHICLE_LIGHTS } => {
                let me = g.player()?;
                let Some(v) = me.vehicle()? else {
                    say(g, t("Get in a vehicle first"));
                    return Ok(true);
                };
                let on = !sh.borrow().novos.lights;
                on_vehicle(g, SET_VEHICLE_HAS_MUTED_SIRENS, &v, |a| {
                    a.bool(true);
                });
                on_vehicle(g, SET_VEHICLE_SPECIAL_LIGHTS, &v, |a| {
                    a.bool(on);
                });
                sh.borrow_mut().novos.lights = on;
                zrox::log!("lrafa: luzes de emergencia {on}");
                say(g, &alloc::format!("{}: {}", t("Emergency lights"), on_off(on)));
            }
            _ => return Ok(false),
        }
        Ok(true)
    }
}

// ---------------------------------------------------------------------------------------------------------------
// Modelos que derrubaram o jogo (ideia do diário de modelos do WorldSmith Trainer VI, "worldsmith by worldsmithh",
// GPL-3.0-or-later: spawn.rs). Antes de criar um veículo o menu grava o modelo num arquivo; se o jogo cair logo
// depois, o arquivo fica lá, e na próxima vez que o jogo abrir o modelo entra na lista dos que não se criam mais.

const TRYING_FILE: &str = "criando-veiculo.txt";
const BAD_KEY: &str = "modelos_que_derrubaram";
/// Quanto tempo depois de criado o veículo ainda pode derrubar o jogo (o jogo monta a física nos quadros seguintes).
const TRY_WINDOW_MS: u64 = 4_000;
const MAX_BAD: usize = 40;

fn bad_models(g: &Game<'_>) -> Vec<u64> {
    g.store()
        .get(BAD_KEY)
        .unwrap_or_default()
        .split(',')
        .filter_map(|x| u64::from_str_radix(x.trim(), 16).ok())
        .collect()
}

/// `true` se este modelo já derrubou o jogo ao ser criado.
pub(crate) fn is_bad_model(g: &Game<'_>, model: Model) -> bool {
    bad_models(g).contains(&model.hash())
}

/// Grava que `model` vai ser criado agora.
pub(crate) fn trying_model(g: &Game<'_>, model: Model) {
    let _ = g.write_mod_file(TRYING_FILE, alloc::format!("{:016x}", model.hash()).as_bytes());
}

/// O modelo foi criado (ou recusado) sem derrubar o jogo: apaga o arquivo daqui a pouco.
pub(crate) fn tried_model(g: &Game<'_>, model: Model, created: bool) {
    if !created {
        let _ = g.delete_mod_file(TRYING_FILE);
        return;
    }
    let want = alloc::format!("{:016x}", model.hash());
    g.after(TRY_WINDOW_MS, move |g| {
        // só apaga se ainda for o mesmo modelo (outro pode ter começado nesse meio tempo)
        if g.read_mod_file(TRYING_FILE).is_ok_and(|b| b == want.as_bytes()) {
            let _ = g.delete_mod_file(TRYING_FILE);
        }
        Ok(())
    });
}

/// Ao abrir o jogo: um arquivo que ficou é o modelo que derrubou o jogo da última vez.
pub(crate) fn check_last_crash(g: &Game<'_>) {
    let Ok(b) = g.read_mod_file(TRYING_FILE) else { return };
    let _ = g.delete_mod_file(TRYING_FILE);
    let Some(hash) = core::str::from_utf8(&b).ok().and_then(|s| u64::from_str_radix(s.trim(), 16).ok()) else { return };
    let mut list = bad_models(g);
    if list.contains(&hash) {
        return;
    }
    list.push(hash);
    if list.len() > MAX_BAD {
        list.remove(0);
    }
    let text: Vec<alloc::string::String> = list.iter().map(|h| alloc::format!("{h:016x}")).collect();
    let _ = g.store().set(BAD_KEY, text.join(","));
    zrox::log!("lrafa: o jogo caiu criando o veiculo {hash:016x}: ele nao sera mais criado");
}

/// Esquece a lista (Configurações).
pub(crate) fn forget_bad_models(g: &Game<'_>) -> usize {
    let n = bad_models(g).len();
    let _ = g.store().remove(BAD_KEY);
    n
}

pub(crate) fn bad_model_count(g: &Game<'_>) -> usize {
    bad_models(g).len()
}

// ---------------------------------------------------------------------------------------------------------------
// Tirar a polícia de vez: além das estrelas, o "calor" (crimes anotados, testemunhas, chamados). A sequência é a do
// WorldSmith Trainer VI ("worldsmith by worldsmithh", GPL-3.0-or-later: wanted.rs); os hashes, do VISE (MIT).

const DISCARD_CRIMES_OF_PED: u64 = 0x26C0_FED0_9E46_7C98;
const ABSOLVE_PED_CRIMES: u64 = 0x86C2_F731_EA52_8E4D;
const CLEAR_CRIME_RECORD_FOR_PED: u64 = 0xDE5E_897C_7604_1647;
const CLEAR_PED_LAW_RECORDS_FOR_FACTION: u64 = 0xA69A_47FF_7FAC_E4E7;
const CLEAR_PED_CRIMES_FOR_FACTION: u64 = 0xD2E3_70F7_8B14_A944;
const ABSOLVE_PED_FROM_WITNESSES: u64 = 0x18C6_0475_1D80_CE34;
const CANCEL_ALL_POLICE_REPORTS: u64 = 0x898F_4E90_4B06_F050;
/// A facção da polícia.
const LAW: u32 = 0x11CA_4541;

fn call(g: &Game<'_>, name: &str, hash: u64, a: &Args) {
    zrox::log!("lrafa: calor {name}");
    // SAFETY: cada chamada abaixo passa os argumentos que o código do jogo lê (os do wanted.rs do WorldSmith).
    let _ = unsafe { g.call_by_hash(hash, a, 1) };
}

pub(crate) fn clear_heat(g: &Game<'_>) -> Result<()> {
    let me = g.player()?;
    let _ = me.set_wanted_level(0);
    let h = me.entity().handle()?;
    let mut a = Args::new();
    a.handle(h).u32(LAW).i32(0).i32(1);
    call(g, "registros", CLEAR_PED_LAW_RECORDS_FOR_FACTION, &a);
    let mut a = Args::new();
    a.handle(h);
    call(g, "descartar", DISCARD_CRIMES_OF_PED, &a);
    let mut a = Args::new();
    a.handle(h).u32(LAW).i32(0).i32(0);
    call(g, "crimes", CLEAR_PED_CRIMES_FOR_FACTION, &a);
    for c in 0..5 {
        let mut a = Args::new();
        a.handle(h).i32(c).i32(0).i32(0);
        call(g, "absolver", ABSOLVE_PED_CRIMES, &a);
    }
    for c in [1, 0] {
        let mut a = Args::new();
        a.handle(h).i32(c);
        call(g, "ficha", CLEAR_CRIME_RECORD_FOR_PED, &a);
    }
    let mut a = Args::new();
    a.handle(h).i32(0).i32(0);
    call(g, "testemunhas", ABSOLVE_PED_FROM_WITNESSES, &a);
    call(g, "chamados", CANCEL_ALL_POLICE_REPORTS, &Args::new());
    zrox::log!("lrafa: calor limpo");
    Ok(())
}

// ---------------------------------------------------------------------------------------------------------------
// Destravar a câmera (do "Unstick me" do WorldSmith, "worldsmith by worldsmithh", GPL-3.0-or-later: unstick.rs).

const RENDER_SCRIPT_CAMS: u64 = 0x1B6B_D1B0_CCD7_EE98;
const CLEAR_FOCUS: u64 = 0x1B6C_1041_7933_5083;
const FREEZE_ENTITY_POSITION: u64 = 0x294E_68AB_8261_0485;
const SET_ENTITY_COLLISION: u64 = 0xF6BA_C473_0990_7DF6;

/// Devolve a câmera do jogo e solta o personagem (congelado ou sem colisão por outro mod ou por uma missão).
pub(crate) fn unstick_camera(g: &Game<'_>) -> Result<()> {
    let mut a = Args::new();
    a.i32(0).i32(0).i32(0).i32(1).i32(0).i32(0);
    call(g, "cameras", RENDER_SCRIPT_CAMS, &a);
    call(g, "foco", CLEAR_FOCUS, &Args::new());
    let h = g.player()?.entity().handle()?;
    let mut a = Args::new();
    a.handle(h).bool(false);
    call(g, "descongelar", FREEZE_ENTITY_POSITION, &a);
    let mut a = Args::new();
    a.handle(h).bool(true).bool(false).bool(false);
    call(g, "colisao", SET_ENTITY_COLLISION, &a);
    Ok(())
}
