//! LDR Menu 1.3: super pulo, freio instantâneo e carro voador (ideias da lista de mods do portwatch, feitas aqui do zero
//! com o SDK do Z-ROX). Cada um é um timer que lê os controles do próprio jogo, como o noclip.

use alloc::vec::Vec;

use zrox::controls::{self, Control};
use zrox::menu::{Event, Menu, Row};
use zrox::{Flow, TaskId, Vec3};

use crate::*;

pub(crate) const PLAYER_SUPER_JUMP: usize = 21;
pub(crate) const VEHICLE_BRAKE: usize = 15;
pub(crate) const VEHICLE_FLY: usize = 16;

/// A velocidade para cima que o super pulo dá, em m/s (uns 10 m de altura).
const JUMP_UP: f32 = 14.0;
/// Carro voador: a velocidade máxima (m/s, uns 250 km/h), quanto ganha e perde por segundo, e a de subir e descer.
const FLY_TOP: f32 = 70.0;
const FLY_GAIN: f32 = 18.0;
const FLY_LOSE: f32 = 30.0;
const FLY_CLIMB: f32 = 9.0;

const HANDBRAKE: Control = zrox::control!("INPUT_VEH_HANDBRAKE");
const BRAKE: Control = zrox::control!("INPUT_VEH_BRAKE");
const HORN: Control = zrox::control!("INPUT_VEH_HORN");

/// O que fica ligado enquanto o menu roda (o `on_unload` desfaz).
#[derive(Default)]
pub(crate) struct Fun {
    jump: Option<TaskId>,
    /// Sem dano de queda antes do super pulo (volta como estava ao desligar).
    jump_fall: Option<bool>,
    brake: Option<TaskId>,
    fly: Option<TaskId>,
}

pub(crate) fn unload(g: &Game<'_>, sh: &SharedRef) {
    stop_jump(g, sh);
    let mut s = sh.borrow_mut();
    if let Some(id) = s.fun.brake.take() {
        g.cancel(id);
    }
    if let Some(id) = s.fun.fly.take() {
        g.cancel(id);
    }
}

pub(crate) fn player_rows(sh: &SharedRef) -> Vec<Row> {
    alloc::vec![Row::toggle(t("Super jump"), sh.borrow().fun.jump.is_some())
        .description(t("Jump about ten metres high. Falls don't hurt you while it's on."))]
}

pub(crate) fn vehicle_rows(sh: &SharedRef) -> Vec<Row> {
    let s = sh.borrow();
    alloc::vec![
        Row::toggle(t("Instant brake"), s.fun.brake.is_some()).description(t("The handbrake stops the vehicle at once.")),
        Row::toggle(t("Flying car"), s.fun.fly.is_some())
            .description(t("Flies where the camera looks: accelerate and brake for speed, horn to climb, handbrake to go down.")),
    ]
}

fn stop_jump(g: &Game<'_>, sh: &SharedRef) {
    let mut s = sh.borrow_mut();
    if let Some(id) = s.fun.jump.take() {
        g.cancel(id);
    }
    if let Some(fall) = s.fun.jump_fall.take() {
        if let Ok(me) = g.player() {
            let _ = me.set_proof(DamageType::FALL, fall);
        }
    }
}

/// Um passo do super pulo: no instante em que o pulo é apertado a pé, empurra para cima.
fn jump_step(g: &Game<'_>, held: &mut bool) -> Result<()> {
    let now = controls::pressed(g, controls::JUMP);
    let went_down = now && !*held;
    *held = now;
    if !went_down {
        return Ok(());
    }
    let me = g.player()?;
    if me.vehicle()?.is_some() {
        return Ok(());
    }
    let v = me.entity().velocity()?;
    me.set_velocity(Vec3::new(v.x, v.y, JUMP_UP))
}

/// Um passo do freio instantâneo: no instante em que o freio de mão é apertado, o veículo para.
fn brake_step(g: &Game<'_>, held: &mut bool) -> Result<()> {
    let now = controls::pressed(g, HANDBRAKE);
    let went_down = now && !*held;
    *held = now;
    if !went_down {
        return Ok(());
    }
    if let Some(v) = g.player()?.vehicle()? {
        if v.entity().speed()? > 1.0 {
            v.boost(0.0)?;
        }
    }
    Ok(())
}

/// Um passo do carro voador: o veículo vai para onde a câmera olha, sem cair.
fn fly_step(g: &Game<'_>, last: &mut u64, speed: &mut f32) -> Result<()> {
    let now = g.now_ms();
    let dt = (now.saturating_sub(*last) as f32 / 1000.0).min(0.25);
    *last = now;
    let me = g.player()?;
    let Some(v) = me.vehicle()? else {
        *speed = 0.0;
        return Ok(());
    };
    let gas = controls::value(g, controls::VEH_ACCELERATE);
    let brake = controls::value(g, BRAKE);
    *speed = (*speed + (gas * FLY_GAIN - brake * FLY_LOSE) * dt).clamp(0.0, FLY_TOP);
    let fwd = zrox::look_direction(g.gameplay_camera().rotation);
    let mut up = 0.0;
    if controls::pressed(g, HORN) {
        up += FLY_CLIMB;
    }
    if controls::pressed(g, HANDBRAKE) {
        up -= FLY_CLIMB;
    }
    let e = v.entity();
    e.set_velocity(fwd * *speed + Vec3::new(0.0, 0.0, up))?;
    if *speed > 1.0 {
        let _ = e.set_heading(zrox::heading_of(fwd));
    }
    Ok(())
}

impl LRafaMenu {
    /// Os eventos das linhas deste arquivo. Volta `true` se o evento era de uma delas.
    pub(crate) fn fun_event(&mut self, g: &Game<'_>, _menu: &mut Menu, event: &Event) -> Result<bool> {
        let sh = self.shared.clone();
        match *event {
            Event::Toggled { page: PLAYER, row: PLAYER_SUPER_JUMP, on } => {
                stop_jump(g, &sh);
                if on {
                    let me = g.player()?;
                    let fall = me.is_proof(DamageType::FALL)?;
                    me.set_proof(DamageType::FALL, true)?;
                    let mut held = false;
                    let id = g.every(1, move |g| {
                        g.want_frequent_steps(1_000);
                        let _ = jump_step(g, &mut held);
                        Ok(Flow::Continue)
                    });
                    let mut s = sh.borrow_mut();
                    s.fun.jump = Some(id);
                    s.fun.jump_fall = Some(fall);
                }
                say(g, &alloc::format!("{}: {}", t("Super jump"), on_off(on)));
            }
            Event::Toggled { page: VEHICLE, row: VEHICLE_BRAKE, on } => {
                if let Some(id) = sh.borrow_mut().fun.brake.take() {
                    g.cancel(id);
                }
                if on {
                    let mut held = false;
                    let id = g.every(1, move |g| {
                        g.want_frequent_steps(1_000);
                        let _ = brake_step(g, &mut held);
                        Ok(Flow::Continue)
                    });
                    sh.borrow_mut().fun.brake = Some(id);
                }
                say(g, &alloc::format!("{}: {}", t("Instant brake"), on_off(on)));
            }
            Event::Toggled { page: VEHICLE, row: VEHICLE_FLY, on } => {
                if let Some(id) = sh.borrow_mut().fun.fly.take() {
                    g.cancel(id);
                }
                if on {
                    let mut last = g.now_ms();
                    // começa com a velocidade que o veículo já tinha
                    let mut speed = g.player()?.vehicle()?.and_then(|v| v.entity().speed().ok()).unwrap_or(0.0).min(FLY_TOP);
                    let id = g.every(1, move |g| {
                        g.want_frequent_steps(1_000);
                        let _ = fly_step(g, &mut last, &mut speed);
                        Ok(Flow::Continue)
                    });
                    sh.borrow_mut().fun.fly = Some(id);
                }
                say(g, &alloc::format!("{}: {}", t("Flying car"), on_off(on)));
            }
            _ => return Ok(false),
        }
        Ok(true)
    }
}
