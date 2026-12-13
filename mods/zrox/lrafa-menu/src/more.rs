//! O resto do LDR Menu 1.2: veículos por marca, kits de armas, primeira pessoa (do exemplo first-person-toggle do Z-ROX,
//! GPL-3.0), velocímetro (com o filme do exemplo hud_widgets dele), visão noturna e térmica, rastreador e neon, e a troca
//! de peças do veículo que confere se funcionou.

use alloc::string::{String, ToString};
use alloc::vec::Vec;
use core::sync::atomic::{AtomicBool, Ordering};

use zrox::menu::{Event, Menu, Page, Row};
use zrox::{Camera, DeathState, Flow, Movie, MovieArg, Rotation, ScriptHandle, TaskId, Vec3, Vehicle};

use crate::*;

pub(crate) const BRANDS: u32 = 32;
pub(crate) const BRAND: u32 = 33;
pub(crate) const KITS: u32 = 34;
pub(crate) const KITS_DELETE: u32 = 35;

pub(crate) const VEHICLE_TRACKER: usize = 11;
pub(crate) const VEHICLE_NEON: usize = 12;
pub(crate) const VEHICLE_NO_NEON: usize = 13;
pub(crate) const VEHICLE_SPEEDO: usize = 14;

pub(crate) const WORLD_FIRST: usize = 22;
pub(crate) const WORLD_NIGHT: usize = 23;
pub(crate) const WORLD_THERMAL: usize = 24;

const MAX_KITS: usize = 10;
const KITS_SAVE: usize = 0;
const KITS_DEL: usize = 1;
const KITS_FIRST: usize = 2;

/// O que fica ligado enquanto o menu roda (o `on_unload` desfaz).
#[derive(Default)]
pub(crate) struct More {
    first: Option<FirstPerson>,
    speedo: Option<TaskId>,
    movie: Option<Movie>,
    night: bool,
    thermal: bool,
}

pub(crate) fn unload(g: &Game<'_>, sh: &SharedRef) {
    stop_first_person(g, sh);
    stop_speedo(g, sh);
    let mut s = sh.borrow_mut();
    if let Some(m) = s.more.movie.take() {
        m.release(g);
    }
    if core::mem::take(&mut s.more.night) {
        let _ = g.set_night_vision(false);
    }
    if core::mem::take(&mut s.more.thermal) {
        let _ = g.set_thermal_view(false);
    }
}

// ---------------------------------------------------------------------------------------------------------------
// Peças do veículo.

/// O SDK diz duas coisas sobre os comandos de pôr e de tirar uma peça (num lugar, que o de pôr é o que tira). Em vez de
/// acreditar numa delas, [`fit_parts`] olha se a troca funcionou e, se não, passa a usar os dois trocados.
static SWAPPED: AtomicBool = AtomicBool::new(false);
const FIT_CHECK_MS: u64 = 900;

/// As peças que estão diferentes de `want`: (peça, é para pôr).
fn parts_to_change(v: &Vehicle<'_>, want: &[u32]) -> Vec<(u32, bool)> {
    let items = v.custom_items().unwrap_or_default();
    items.iter().filter(|i| i.installed != want.contains(&i.hash)).map(|i| (i.hash, !i.installed)).collect()
}

/// Deixa o veículo com as peças `want` (e só elas). Volta quantas eram diferentes.
pub(crate) fn fit_parts(g: &Game<'_>, v: &Vehicle<'_>, want: &[u32]) -> usize {
    let Ok(car) = v.entity().handle() else { return 0 };
    fit(g, v, car, want.to_vec(), true)
}

fn fit(g: &Game<'_>, v: &Vehicle<'_>, car: ScriptHandle, want: Vec<u32>, first: bool) -> usize {
    let change = parts_to_change(v, &want);
    let before = change.len();
    if before == 0 {
        return 0;
    }
    let swapped = SWAPPED.load(Ordering::Relaxed);
    // primeiro as que saem, para o lugar de cada uma ficar livre
    for on in [false, true] {
        for &(hash, _) in change.iter().filter(|c| c.1 == on) {
            let _ = if on != swapped { v.add_custom_item(hash) } else { v.remove_custom_item(hash) };
        }
    }
    g.after(FIT_CHECK_MS, move |g| {
        let Some(v) = g.vehicle_from_handle(car) else { return Ok(()) };
        let left = parts_to_change(&v, &want).len();
        if left >= before {
            SWAPPED.store(!swapped, Ordering::Relaxed);
            zrox::log!("lrafa: pecas: nenhuma das {before} mudou");
            if first {
                fit(g, &v, car, want.clone(), false);
            }
        }
        Ok(())
    });
    before
}

// ---------------------------------------------------------------------------------------------------------------
// Primeira pessoa.

const FP_TICK_MS: u64 = 16;
const FP_FOV: f32 = 80.0;
const FP_NEAR: f32 = 0.28;
const FP_FAR_MIN: f32 = 1_000.0;
const FP_PITCH: f32 = 1.48;
/// Onde ficam os olhos, a partir do personagem (x direita, y frente, z cima): a pé e sentado.
const FP_FOOT: Vec3 = Vec3::new(0.0, 0.18, 0.66);
const FP_SEATED: Vec3 = Vec3::new(0.0, 0.22, 0.58);
const FP_RETRY_MS: u64 = 1_000;

pub(crate) struct FirstPerson {
    cam: Option<Camera>,
    task: TaskId,
    /// Em quem a câmera está presa, e se estava num veículo.
    on: Option<(usize, u32, bool)>,
    retry: u64,
}

pub(crate) fn toggle_first_person(g: &Game<'_>, sh: &SharedRef) -> Result<bool> {
    if sh.borrow().more.first.is_some() {
        stop_first_person(g, sh);
        return Ok(false);
    }
    g.player()?;
    if g.cameras_rendering() {
        return Err(Error::Refused("another camera is on screen"));
    }
    let shared = sh.clone();
    let task = g.every(FP_TICK_MS, move |g| {
        g.want_frequent_steps(1_000);
        let mut s = shared.borrow_mut();
        let Some(fp) = s.more.first.as_mut() else { return Ok(Flow::Stop) };
        if let Err(e) = fp.step(g) {
            // um erro aqui se repetiria 60 vezes por segundo: volta para a câmera do jogo e tenta de novo daqui a pouco
            zrox::log!("lrafa: primeira pessoa: {e}");
            fp.release(g);
            fp.retry = g.now_ms() + FP_RETRY_MS;
        }
        Ok(Flow::Continue)
    });
    sh.borrow_mut().more.first = Some(FirstPerson { cam: None, task, on: None, retry: 0 });
    zrox::log!("lrafa: primeira pessoa ligada");
    Ok(true)
}

pub(crate) fn stop_first_person(g: &Game<'_>, sh: &SharedRef) {
    let Some(mut fp) = sh.borrow_mut().more.first.take() else { return };
    g.cancel(fp.task);
    fp.release(g);
    zrox::log!("lrafa: primeira pessoa desligada");
}

impl FirstPerson {
    /// Devolve a tela à câmera do jogo.
    fn release(&mut self, g: &Game<'_>) {
        self.on = None;
        if let Some(cam) = self.cam.take() {
            let _ = g.stop_rendering_cameras(0);
            cam.destroy();
        }
    }

    fn step(&mut self, g: &Game<'_>) -> Result<()> {
        // nas cenas e com o personagem morto, a câmera é do jogo; depois volta sozinha
        let Ok(me) = g.player() else {
            self.release(g);
            return Ok(());
        };
        if g.cutscene_active() || me.death_state().is_ok_and(DeathState::is_dead) {
            self.release(g);
            return Ok(());
        }
        let look = g.gameplay_camera().rotation;
        if !look.pitch.is_finite() || !look.yaw.is_finite() {
            return Ok(());
        }
        let look = Rotation { pitch: look.pitch.clamp(-FP_PITCH, FP_PITCH), roll: 0.0, yaw: look.yaw };
        let seated = me.vehicle()?.is_some();
        let eyes = if seated { FP_SEATED } else { FP_FOOT };
        let on = Some((me.entity().address(), me.entity().slot(), seated));
        if self.cam.is_some_and(|c| !c.exists()) {
            self.cam = None;
        }
        let Some(cam) = self.cam else {
            if g.now_ms() < self.retry || g.cameras_rendering() {
                return Ok(());
            }
            let cam = g.create_camera(me.position()? + Vec3::new(0.0, 0.0, eyes.z), look, FP_FOV)?;
            self.cam = Some(cam);
            let _ = cam.set_clip(FP_NEAR, g.rendered_clip().1.max(FP_FAR_MIN));
            cam.attach_to(&me.entity(), eyes)?;
            self.on = on;
            return g.render_cameras(&cam, 0);
        };
        if self.on != on {
            cam.attach_to(&me.entity(), eyes)?;
            self.on = on;
        }
        cam.set_rotation(look)
    }
}

// ---------------------------------------------------------------------------------------------------------------
// Velocímetro: uma tecla e um rótulo do filme do hud_widgets, embaixo à direita ("128 km/h", "4/6").

static WIDGETS: &[u8] = include_bytes!("../../upstream/mods/examples/hud_widgets/movie/widgets.gfx");
const SPEEDO_MS: u64 = 150;

fn speed_text(g: &Game<'_>) -> Option<String> {
    if g.cutscene_active() {
        return None;
    }
    let me = g.player().ok()?;
    let v = me.vehicle().ok()??;
    let speed = v.entity().speed().ok()?;
    let (speed, unit) = if i18n::code() == "en" { (speed * 2.236_94, "mph") } else { (speed * 3.6, "km/h") };
    let gear = match v.engine_revs() {
        Ok(Some(r)) if r.gears > 0 => alloc::format!("{}/{}", r.gear, r.gears),
        _ => String::new(),
    };
    Some(alloc::format!("{} {unit}|{gear}", (speed + 0.5) as u32))
}

fn start_speedo(g: &Game<'_>, sh: &SharedRef) -> Result<()> {
    if sh.borrow().more.speedo.is_some() {
        return Ok(());
    }
    if sh.borrow().more.movie.is_none() {
        let m = g.load_movie(WIDGETS)?;
        sh.borrow_mut().more.movie = Some(m);
    }
    let shared = sh.clone();
    let mut last: Option<String> = None;
    let task = g.every(SPEEDO_MS, move |g| {
        let mut s = shared.borrow_mut();
        let Some(m) = s.more.movie.as_mut() else { return Ok(Flow::Stop) };
        let text = speed_text(g);
        if text == last {
            return Ok(Flow::Continue);
        }
        match &text {
            None => m.hide(g),
            Some(now) => {
                if !m.is_shown() {
                    match m.show(g) {
                        Err(Error::NotReady) => return Ok(Flow::Continue),
                        r => r?,
                    }
                }
                m.call(g, "root.buttons", &[MovieArg::Str(now)])?;
            }
        }
        last = text;
        Ok(Flow::Continue)
    });
    sh.borrow_mut().more.speedo = Some(task);
    Ok(())
}

fn stop_speedo(g: &Game<'_>, sh: &SharedRef) {
    let mut s = sh.borrow_mut();
    if let Some(id) = s.more.speedo.take() {
        g.cancel(id);
    }
    if let Some(m) = s.more.movie.as_mut() {
        m.hide(g);
    }
}

/// O velocímetro ligado na última vez volta sozinho (o filme só carrega com o jogo de pé).
pub(crate) fn start(g: &Game<'_>, sh: &SharedRef) {
    if g.store().get("velocimetro").as_deref() != Some("1") {
        return;
    }
    let sh = sh.clone();
    g.every(3_000, move |g| {
        if g.player().is_err() {
            return Ok(Flow::Continue);
        }
        if let Err(e) = start_speedo(g, &sh) {
            zrox::log!("lrafa: velocimetro: {e}");
        }
        Ok(Flow::Stop)
    });
}

// ---------------------------------------------------------------------------------------------------------------
// Kits de armas: nome|arma:munição,...

type Kit = (String, Vec<(Weapon, u32)>);

fn saved_kits(g: &Game<'_>) -> Vec<Kit> {
    let count = g.store().get_i64("kits").unwrap_or(0).max(0) as usize;
    let mut list = Vec::new();
    for n in 1..=count.min(MAX_KITS) {
        let Some(v) = g.store().get(&alloc::format!("kit.{n}")) else { continue };
        let Some((name, items)) = v.rsplit_once('|') else { continue };
        let items = items
            .split(',')
            .filter_map(|it| {
                let (w, ammo) = it.split_once(':')?;
                Some((Weapon::from_hash(u32::from_str_radix(w, 16).ok()?), ammo.parse().ok()?))
            })
            .collect();
        list.push((name.to_string(), items));
    }
    list
}

fn store_kits(g: &Game<'_>, list: &[Kit]) -> Result<()> {
    let old = g.store().get_i64("kits").unwrap_or(0).max(0) as usize;
    for (i, (name, items)) in list.iter().enumerate() {
        let clean: String = name.chars().filter(|c| *c != '|' && *c != '\n' && *c != '\r').take(40).collect();
        let items = items.iter().map(|(w, ammo)| alloc::format!("{:08x}:{ammo}", w.hash())).collect::<Vec<_>>().join(",");
        g.store().set(&alloc::format!("kit.{}", i + 1), alloc::format!("{clean}|{items}"))?;
    }
    for n in list.len() + 1..=old {
        let _ = g.store().remove(&alloc::format!("kit.{n}"));
    }
    g.store().set("kits", list.len())
}

/// As armas que o jogador leva (menos as mãos), com a munição de cada uma.
fn carried(g: &Game<'_>, me: &zrox::Player<'_>) -> Vec<(Weapon, u32)> {
    g.weapons()
        .into_iter()
        .map(|w| w.weapon)
        .filter(|&w| w != zrox::weapons::HANDS && me.has_weapon(w).unwrap_or(false))
        .map(|w| (w, me.ammo(w).unwrap_or(0)))
        .collect()
}

/// Troca as armas do jogador pelas do kit. Se nenhuma do kit entrar, devolve as que ele tinha.
fn use_kit(g: &Game<'_>, name: String, kit: Vec<(Weapon, u32)>) -> Result<()> {
    let me = g.player()?;
    let before = carried(g, &me);
    me.remove_all_weapons()?;
    let (give, check) = (kit.clone(), kit.clone());
    g.sequence("kit de armas")
        .until(3000, |g| g.player().is_ok_and(|me| carried(g, &me).is_empty()))
        .then(move |g| {
            let me = g.player()?;
            let given = give.iter().filter(|(w, _)| me.give_weapon(*w, 1).is_ok()).count();
            if given == 0 {
                for (w, ammo) in &before {
                    let _ = me.give_weapon(*w, (*ammo).max(1));
                }
                say(g, t("The game didn't accept the weapons of this kit"));
            } else {
                say(g, &tf("Weapons of {}: {} of {}", &[&name, &given, &give.len()]));
            }
            Ok(())
        })
        .until(3000, move |g| g.player().is_ok_and(|me| check.iter().all(|(w, _)| me.has_weapon(*w) == Ok(true))))
        .then(move |g| {
            // a munição fica quando a arma sai: põe a que o kit tinha
            let me = g.player()?;
            for &(w, ammo) in &kit {
                if me.has_weapon(w).unwrap_or(false) && me.ammo_type(w).is_ok_and(|t| t.is_some()) {
                    let _ = me.set_ammo(w, ammo);
                }
            }
            Ok(())
        })
        .start();
    Ok(())
}

fn kits_page(g: &Game<'_>) -> Page {
    let mut rows = alloc::vec![
        Row::action(t("Save the weapons I have")).description(t("Saves every weapon you carry, with its ammo, under a name.")),
        Row::submenu(t("Delete a weapon kit")).description(t("Pick one of the saved kits to delete it.")),
    ];
    for (name, items) in saved_kits(g) {
        rows.push(Row::action(name).detail(items.len().to_string()).description(t("Swaps the weapons you carry for the ones in this kit.")));
    }
    page(KITS, "Weapon kits", rows)
}

fn kits_delete_page(g: &Game<'_>) -> Page {
    let mut rows: Vec<Row> = saved_kits(g).into_iter().map(|(name, _)| Row::action(name).detail(t("delete"))).collect();
    if rows.is_empty() {
        rows.push(Row::action(t("(no saved kits)")));
    }
    page(KITS_DELETE, "Delete a weapon kit", rows)
}

// ---------------------------------------------------------------------------------------------------------------
// As linhas que as páginas de antes ganham.

pub(crate) fn vehicle_rows(g: &Game<'_>, sh: &SharedRef) -> Vec<Row> {
    let tracker = with_vehicle(g, |v| v.tracker()).ok().flatten().is_some();
    alloc::vec![
        Row::action(t("Remove the tracker"))
            .detail(if tracker { t("has one") } else { "" })
            .description(t("Takes out the tracker the police use to find this vehicle.")),
        Row::action(t("Neon lights on")).description(t("Only shows on vehicles that have neon lights fitted.")),
        Row::action(t("Neon lights off")).description(t("Only shows on vehicles that have neon lights fitted.")),
        Row::toggle(t("Speedometer"), sh.borrow().more.speedo.is_some())
            .description(t("Speed and gear in the corner of the screen while you drive.")),
    ]
}

pub(crate) fn world_rows(sh: &SharedRef) -> Vec<Row> {
    let s = sh.borrow();
    alloc::vec![
        Row::toggle(t("First person"), s.more.first.is_some())
            .description(t("See through the character's eyes, on foot and in vehicles. Shift+F6 too.")),
        Row::toggle(t("Night vision"), s.more.night).description(t("The game's own night vision.")),
        Row::toggle(t("Thermal vision"), s.more.thermal).description(t("The game's own thermal view.")),
    ]
}

fn car_label(v: &VehicleModel) -> String {
    if v.name.is_empty() {
        v.label()
    } else {
        v.name.clone()
    }
}

impl LRafaMenu {
    fn brands(&self) -> Vec<String> {
        let mut list: Vec<String> = self.vehicles.iter().map(|v| v.make.clone()).collect();
        list.sort_unstable();
        list.dedup();
        // os sem marca (trens, reboques, barcos...) ficam no fim
        if list.first().is_some_and(|b| b.is_empty()) {
            list.rotate_left(1);
        }
        list
    }

    /// Os eventos das linhas e páginas deste arquivo. Volta `true` se o evento era de uma delas.
    pub(crate) fn more_event(&mut self, g: &Game<'_>, menu: &mut Menu, event: &Event) -> Result<bool> {
        let sh = self.shared.clone();
        match *event {
            // ---- veículos por marca
            Event::Selected { page: SPAWN, row } if self.listed.get(row).is_some_and(|m| m.hash() == 0) => {
                let rows = self
                    .brands()
                    .into_iter()
                    .map(|b| {
                        let n = self.vehicles.iter().filter(|v| v.make == b).count();
                        Row::submenu(if b.is_empty() { String::from(t("No brand")) } else { b }).detail(n.to_string())
                    })
                    .collect();
                menu.push(page(BRANDS, "By brand", rows));
            }
            Event::Selected { page: BRANDS, row } => {
                let Some(brand) = self.brands().into_iter().nth(row) else { return Ok(true) };
                let mut cars: Vec<&VehicleModel> = self.vehicles.iter().filter(|v| v.make == brand).collect();
                cars.sort_by_key(|v| car_label(v));
                let rows = cars.iter().map(|v| Row::action(car_label(v))).collect();
                self.brand_listed = cars.iter().map(|v| v.model).collect();
                menu.push(page(BRAND, if brand.is_empty() { "No brand" } else { &brand }, rows));
            }
            Event::Selected { page: BRAND, row } => {
                if let Some(&model) = self.brand_listed.get(row) {
                    spawn_picked(g, menu, row, model);
                }
            }

            // ---- kits de armas
            Event::Selected { page: WEAPONS, row: WEAPONS_KITS } => menu.push(kits_page(g)),
            Event::Selected { page: KITS, row: KITS_SAVE } => {
                let list = saved_kits(g);
                if list.len() >= MAX_KITS {
                    say(g, &tf("You already have {} kits: delete one first", &[&MAX_KITS]));
                    return Ok(true);
                }
                let items = carried(g, &g.player()?);
                if items.is_empty() {
                    say(g, t("You have no weapons to save"));
                    return Ok(true);
                }
                let suggestion = tf("Kit {}", &[&(list.len() + 1)]);
                let initial = suggestion.clone();
                menu.close();
                g.ask_text(&i18n::title("Name of the kit"), &initial, move |g, name| {
                    let Some(name) = name else {
                        say(g, t("Kit not saved"));
                        return Ok(());
                    };
                    let name = if name.trim().is_empty() { suggestion } else { String::from(name.trim()) };
                    let mut list = saved_kits(g);
                    list.push((name.clone(), items));
                    store_kits(g, &list)?;
                    say(g, &tf("Saved: {} (F4 > Weapons > Weapon kits)", &[&name]));
                    Ok(())
                })?;
            }
            Event::Selected { page: KITS, row: KITS_DEL } => menu.push(kits_delete_page(g)),
            Event::Selected { page: KITS, row } if row >= KITS_FIRST => {
                if let Some((name, kit)) = saved_kits(g).get(row - KITS_FIRST).cloned() {
                    use_kit(g, name, kit)?;
                }
            }
            Event::Selected { page: KITS_DELETE, row } => {
                let mut list = saved_kits(g);
                if row < list.len() {
                    let (name, _) = list.remove(row);
                    store_kits(g, &list)?;
                    say(g, &tf("Deleted: {}", &[&name]));
                    if let Some(cur) = menu.page_mut() {
                        *cur = kits_delete_page(g);
                    }
                }
            }

            // ---- veículo
            Event::Selected { page: VEHICLE, row: VEHICLE_TRACKER } => {
                let had = with_vehicle(g, |v| v.remove_tracker())?;
                say(g, if had.is_some() { t("Tracker removed") } else { t("This vehicle has no tracker") });
            }
            Event::Selected { page: VEHICLE, row: row @ (VEHICLE_NEON | VEHICLE_NO_NEON) } => {
                let on = row == VEHICLE_NEON;
                with_vehicle(g, |v| v.set_neon(on, on, on, on))?;
                say(g, &alloc::format!("{}: {}", t("Neon lights"), on_off(on)));
            }
            Event::Toggled { page: VEHICLE, row: VEHICLE_SPEEDO, on } => {
                if on {
                    start_speedo(g, &sh)?;
                } else {
                    stop_speedo(g, &sh);
                }
                g.store().set("velocimetro", if on { "1" } else { "0" })?;
                say(g, &alloc::format!("{}: {}", t("Speedometer"), on_off(on)));
            }

            // ---- mundo
            Event::Toggled { page: WORLD, row: WORLD_FIRST, .. } => {
                let on = toggle_first_person(g, &sh)?;
                say(g, &alloc::format!("{}: {}", t("First person"), on_off(on)));
            }
            Event::Toggled { page: WORLD, row: WORLD_NIGHT, on } => {
                g.set_night_vision(on)?;
                sh.borrow_mut().more.night = on;
                say(g, &alloc::format!("{}: {}", t("Night vision"), on_off(on)));
            }
            Event::Toggled { page: WORLD, row: WORLD_THERMAL, on } => {
                g.set_thermal_view(on)?;
                sh.borrow_mut().more.thermal = on;
                say(g, &alloc::format!("{}: {}", t("Thermal vision"), on_off(on)));
            }
            _ => return Ok(false),
        }
        Ok(true)
    }
}
