//! O co-op: os amigos da sala aparecem no seu jogo, cada um com o personagem, a roupa, a arma e o veículo dele, e você no
//! deles. Cada PC roda o próprio jogo: missões, pedestres e trânsito não passam de um para o outro.
//!
//! Por cima disso (coop_extra.rs): mensagens, corridas, o marcador do amigo, estrelas divididas e dano entre amigos.
//!
//! O mod não fala com a internet. O Launcher do Rafa (Coop.cs) cuida da sala e deixa o estado de cada amigo numa memória
//! dividida; o mod põe ali o estado do jogador. O formato dos dois está em coop_proto.rs.
//!
//! O que chega é de outra pessoa: só cria modelo que o jogo tem e que é gente (ou veículo), nunca mexe no inventário nem na
//! posição do jogador. A hora e o clima do anfitrião, as estrelas e o dano só entram com a opção de cada um ligada (as duas
//! últimas vêm desligadas, e o dano precisa estar ligado nos dois).

use alloc::rc::Rc;
use alloc::string::{String, ToString};
use alloc::vec::Vec;
use core::cell::RefCell;
use core::ffi::c_void;
use core::sync::atomic::{fence, Ordering};

use zrox::appearance::{Item, Outfit};
use zrox::commands::Args;
use zrox::menu::{Event, Menu, Page, Row};
use zrox::{Blip, BlipType, DamageType, DeathState, Flow, Gait, Ped, RelationshipGroup, ScriptHandle, Seat, Vec3, Vehicle};

use crate::coop_proto::*;
use crate::*;

pub(crate) const COOP: u32 = 30;
pub(crate) const COOP_FRIEND: u32 = 31;

const TICK_MS: u64 = 33;
/// De quanto em quanto tempo o estado do jogador vai para o launcher, e a roupa é lida de novo.
const SEND_MS: u64 = 66;
const OUTFIT_MS: u64 = 3_000;
/// Sem launcher ou sem sala: de quanto em quanto tempo olha de novo.
const IDLE_MS: u64 = 1_000;
/// O launcher parou de dar sinal (fechou): sai da sala.
const LAUNCHER_LOST_MS: u64 = 10_000;
/// Nada novo do amigo (o jogo dele está carregando ou pausado): o boneco some.
const FRIEND_LOST_MS: u64 = 10_000;
/// O boneco só existe perto: longe, o chão de lá nem está carregado e ele cairia do mapa.
const NEAR_M: f32 = 150.0;
const FAR_M: f32 = 220.0;
/// Erro a partir do qual o boneco pula para o lugar certo, a pé e de veículo.
const PED_JUMP_M: f32 = 8.0;
const PED_SLIDE_M: f32 = 1.5;
const CAR_JUMP_M: f32 = 12.0;
/// Longe assim do lugar certo, o pulo é largado e o boneco é corrigido.
const LEAP_M: f32 = 3.5;
/// Entrar e sair pela porta: a distância do carro, a velocidade dele (m/s) e quanto espera.
const DOOR_M: f32 = 6.0;
const DOOR_SPEED: f32 = 2.0;
const DOOR_MS: u64 = 2_500;
const RETRY_MS: u64 = 5_000;
const PARTS_MS: u64 = 2_000;
const TRASH_MS: u64 = 15_000;
const RIDE_MS: u64 = 15_000;
const WORLD_MS: u64 = 2_000;
const AMMO: u32 = 250;
/// Um veículo igual, vazio e a esta distância do lugar do veículo do amigo é o mesmo: usa ele em vez de criar outro em cima.
const SAME_CAR_M: f32 = 6.0;
/// Depois de uma cena da história, quanto espera para os amigos voltarem a aparecer.
const SCENE_MS: u64 = 2_000;
/// O nome em cima do boneco do amigo: até que distância aparece, e quanto acima do meio do boneco fica (a pé e sentado
/// num veículo; os mesmos valores do 4PlayersCoop, do vyksav, de onde veio a ideia).
const TAG_M: f32 = 60.0;
const TAG_UP: f32 = 1.05;
const TAG_UP_SEATED: f32 = 0.95;
const TAG_ID: u32 = 0x4C44_5200;
/// Uma cor por lugar na sala (a faixa da etiqueta).
const TAG_COLORS: [u32; 4] = [0xFF4F7B, 0x5CEBFF, 0xFFD45C, 0x7CFFB2];
/// Sem o relógio do jogo andar por este tempo, o jogo está pausado: as etiquetas saem da tela.
const TAG_PAUSE_MS: u64 = 250;
/// GET_SCREEN_COORD_FROM_WORLD_COORD(Vec3, *x, *y) -> bool: o ponto do mundo na tela, de 0 a 1.
const SCREEN_COORD: u64 = 0x3374_F139_34AF_2850;

#[derive(Default)]
pub(crate) struct Friend {
    pub(crate) here: bool,
    pub(crate) name: String,
    /// Quantos estados o launcher já pôs aqui (mudou = chegou um novo) e quando o último chegou.
    count: u32,
    pub(crate) state: Option<State>,
    got_ms: u64,
    clock: Clock,

    pub(crate) ped: Option<ScriptHandle>,
    /// O modelo que o amigo mandou quando o boneco foi criado (o do boneco pode ser outro, se aquele não serve).
    ped_for: u64,
    /// O modelo que o mod pediu ao jogo para manter carregado com a roupa.
    held: Option<Model>,
    ped_retry: u64,
    weapon: u32,
    worn: Vec<(u32, u32)>,

    car: Option<ScriptHandle>,
    car_for: u64,
    /// O veículo já existia neste jogo (o do jogador, um da rua): nunca é apagado. O valor é se ele já não levava dano.
    car_found: Option<bool>,
    car_tint: Option<(u8, u8, u8)>,
    car_retry: u64,
    /// As peças já postas no veículo, e quando tenta de novo se o desenho dele ainda não carregou.
    car_parts: Vec<u32>,
    parts_at: u64,

    /// O boneco está levando dano agora (o jogador atacando, com o dano entre amigos ligado nos dois), e a vida dele.
    pub(crate) open: bool,
    pub(crate) hp: i32,
    pub(crate) msg_at: u64,

    seat_retry: u64,
    /// A última ordem de andar: quando, para onde e em que passo (None = mandado ficar parado).
    walk: Option<(u64, Vec3, u8)>,
    standing: bool,
    /// Pulando ou escalando: até quando o jogo leva o boneco, e o que o amigo fazia no último passo.
    leap_until: u64,
    leap: u32,
    /// Entrando ou saindo de um veículo com a animação: até quando espera (0 = não começou).
    door_until: u64,
    blip: Option<Blip>,
}

pub(crate) struct Coop {
    view: usize,
    next: u64,
    beat: (u32, u64),
    room: u32,
    code: String,
    pub(crate) seat: usize,
    host: usize,
    mod_beat: u32,
    sent: u64,
    outfit_at: u64,
    outfit: Vec<Item>,
    my_car: Option<ScriptHandle>,
    pub(crate) gun: coop_extra::Gun,
    pub(crate) friends: [Friend; MAX_PLAYERS],
    pub(crate) parts: Vec<u32>,
    pub(crate) plus: coop_extra::Plus,
    /// Veículos para apagar: o jogo recusa enquanto tem alguém dentro, então tenta por um tempo.
    trash: Vec<(ScriptHandle, u64)>,
    /// "Ir de carona": o lugar do amigo e até quando espera o carro dele aparecer.
    ride: Option<(usize, u64)>,
    /// Até quando uma cena da história deixa o co-op parado.
    pub(crate) scene_until: u64,
    /// O amigo da página aberta.
    chosen: usize,
    world: bool,
    world_at: u64,
    weather_set: Option<u32>,
    /// O nome em cima do boneco de cada amigo (ligado por padrão), e o relógio do jogo visto por último, com a hora.
    tags: bool,
    tag_clock: (u32, u64),
}

impl Default for Coop {
    fn default() -> Self {
        Coop {
            view: 0,
            next: 0,
            beat: (0, 0),
            room: 0,
            code: String::new(),
            seat: 0,
            host: 0,
            mod_beat: 0,
            sent: 0,
            outfit_at: 0,
            outfit: Vec::new(),
            my_car: None,
            gun: Default::default(),
            friends: Default::default(),
            parts: Vec::new(),
            plus: Default::default(),
            trash: Vec::new(),
            ride: None,
            scene_until: 0,
            chosen: 0,
            world: true,
            world_at: 0,
            weather_set: None,
            tags: true,
            tag_clock: (0, 0),
        }
    }
}

pub(crate) type CoopRef = Rc<RefCell<Coop>>;

fn v3(a: [f32; 3]) -> Vec3 {
    Vec3::new(a[0], a[1], a[2])
}

fn arr(v: Vec3) -> [f32; 3] {
    [v.x, v.y, v.z]
}

// ---------------------------------------------------------------------------------------------------------------
// A memória dividida.

/// Abre a memória que o launcher criou. 0 se ele não criou (co-op fechado, ou o jogo aberto sem o launcher).
fn open_shared() -> usize {
    type OpenMapping = unsafe extern "system" fn(u32, i32, *const u16) -> *mut c_void;
    type MapView = unsafe extern "system" fn(*mut c_void, u32, u32, u32, usize) -> *mut c_void;
    type Close = unsafe extern "system" fn(*mut c_void) -> i32;
    const READ_WRITE: u32 = 0x2 | 0x4;
    let name: Vec<u16> = SHARED_NAME.encode_utf16().chain(Some(0)).collect();
    // SAFETY: as três funções são do kernel32 com estas assinaturas; `name` termina em zero e vive até o fim da chamada.
    unsafe {
        let find = |n| zrox::host::resolve_proc("kernel32.dll", n);
        let (Some(open), Some(map), Some(close)) = (find("OpenFileMappingW"), find("MapViewOfFile"), find("CloseHandle")) else { return 0 };
        let open: OpenMapping = core::mem::transmute(open);
        let map: MapView = core::mem::transmute(map);
        let close: Close = core::mem::transmute(close);
        let h = open(READ_WRITE, 0, name.as_ptr());
        if h.is_null() {
            return 0;
        }
        // a vista mantém a memória viva; o handle não precisa ficar aberto
        let view = map(h, READ_WRITE, 0, 0, SHARED_SIZE) as usize;
        close(h);
        view
    }
}

impl Coop {
    fn rd(&self, at: usize) -> u32 {
        // SAFETY: `view` é a vista de SHARED_SIZE bytes, que ninguém desfaz; `at` é uma posição de coop_proto dentro dela.
        unsafe { core::ptr::read_volatile((self.view + at) as *const u32) }
    }

    fn wr(&self, at: usize, v: u32) {
        // SAFETY: como em `rd`; só os campos do mod são escritos.
        unsafe { core::ptr::write_volatile((self.view + at) as *mut u32, v) }
    }

    fn bytes<const N: usize>(&self, at: usize) -> [u8; N] {
        let mut b = [0u8; N];
        for (i, x) in b.iter_mut().enumerate() {
            // SAFETY: como em `rd`.
            *x = unsafe { core::ptr::read_volatile((self.view + at + i) as *const u8) };
        }
        b
    }

    /// O bloco do lugar `i`: (tem alguém, quantos estados chegaram, nome, estado). None = o launcher está escrevendo.
    fn read_friend(&self, i: usize) -> Option<(bool, u32, [u8; FRIEND_NAME_LEN], [u8; STATE_SIZE])> {
        let at = AT_FRIENDS + i * FRIEND_STRIDE;
        let seq = self.rd(at + FRIEND_SEQ);
        if seq & 1 != 0 {
            return None;
        }
        fence(Ordering::Acquire);
        let r = (self.rd(at + FRIEND_HERE) != 0, self.rd(at + FRIEND_COUNT), self.bytes(at + FRIEND_NAME), self.bytes(at + FRIEND_STATE));
        fence(Ordering::Acquire);
        (self.rd(at + FRIEND_SEQ) == seq).then_some(r)
    }

    fn write_mine(&self, s: &State) {
        let seq = self.rd(AT_MINE_SEQ) & !1;
        self.wr(AT_MINE_SEQ, seq.wrapping_add(1));
        fence(Ordering::SeqCst);
        for (i, x) in s.encode().iter().enumerate() {
            // SAFETY: como em `wr`: o bloco AT_MINE tem STATE_SIZE bytes.
            unsafe { core::ptr::write_volatile((self.view + AT_MINE + i) as *mut u8, *x) };
        }
        fence(Ordering::SeqCst);
        self.wr(AT_MINE_SEQ, seq.wrapping_add(2));
    }
}

/// O nome ou o código: até 20 letras.
fn clean(b: &[u8]) -> String {
    clean_text(b, 20)
}

/// O texto até o primeiro zero, sem o que o jogo leria como código de formatação.
pub(crate) fn clean_text(b: &[u8], max: usize) -> String {
    let end = b.iter().position(|&c| c == 0).unwrap_or(b.len());
    let s = core::str::from_utf8(&b[..end]).unwrap_or("");
    s.chars().filter(|c| !c.is_control() && !matches!(c, '~' | '<' | '>')).take(max).collect()
}

// ---------------------------------------------------------------------------------------------------------------
// O passo.

/// Começa a olhar a sala (uma vez, no on_start).
pub(crate) fn start(g: &Game<'_>, coop: &CoopRef) {
    {
        let mut c = coop.borrow_mut();
        c.world = g.store().get("coop_mundo").as_deref() != Some("0");
        c.plus.police = g.store().get("coop_policia").as_deref() == Some("1");
        c.tags = g.store().get("coop_nomes").as_deref() != Some("0");
    }
    let c = coop.clone();
    g.every(TICK_MS, move |g| {
        c.borrow_mut().step(g);
        Ok(Flow::Continue)
    });
}

pub(crate) fn unload(g: &Game<'_>, coop: &CoopRef) {
    let mut c = coop.borrow_mut();
    c.leave(g);
    // a última chance: os bonecos já saíram dos carros
    for (h, _) in core::mem::take(&mut c.trash) {
        if let Some(v) = g.vehicle_from_handle(h) {
            let _ = v.entity().delete();
        }
    }
}

impl Coop {
    pub(crate) fn connected(&self) -> bool {
        self.room != 0
    }

    fn step(&mut self, g: &Game<'_>) {
        let now = g.now_ms();
        self.empty_trash(g, now);
        if now < self.next {
            return;
        }
        if self.view == 0 {
            self.view = open_shared();
            if self.view == 0 {
                self.next = now + IDLE_MS;
                return;
            }
            zrox::log!("lrafa: co-op: ligado ao launcher");
        }
        self.mod_beat = self.mod_beat.wrapping_add(1);
        self.wr(AT_MOD_BEAT, self.mod_beat);
        let beat = self.rd(AT_LAUNCHER_BEAT);
        if beat != self.beat.0 || self.beat.1 == 0 {
            self.beat = (beat, now);
        }
        let alive = self.rd(AT_MAGIC) == SHARED_MAGIC && now - self.beat.1 < LAUNCHER_LOST_MS;
        let room = if alive { self.rd(AT_ROOM) } else { 0 };
        if room != self.room {
            if self.room != 0 {
                self.leave(g);
                say(g, t("Co-op: you left the room"));
            }
            self.room = room;
            if room != 0 {
                self.code = clean(&self.bytes::<8>(AT_CODE));
                zrox::log!("lrafa: co-op: entrou numa sala");
                say(g, &tf("Co-op: you're in room {}. F4 > Co-op", &[&self.code]));
            }
        }
        if room == 0 {
            self.next = now + IDLE_MS;
            return;
        }
        g.want_frequent_steps(1_000);
        self.seat = (self.rd(AT_MY_SEAT) as usize).min(MAX_PLAYERS - 1);
        self.host = (self.rd(AT_HOST_SEAT) as usize).min(MAX_PLAYERS - 1);
        for i in 0..MAX_PLAYERS {
            self.receive(g, i, now);
        }
        // sem personagem (carregando, trocando de jogo): nada a mostrar nem a mandar
        let Some((me, here)) = g.player().ok().and_then(|me| me.position().ok().map(|at| (me, at))) else {
            self.hide_tags(g);
            return;
        };
        self.take_over(g, &me, now);
        self.plus_step(g, &me, here, now);
        self.watch_shots(g, &me, now);
        if now >= self.sent + SEND_MS {
            self.sent = now;
            if let Ok(mut s) = self.mine(g, &me, now) {
                self.plus_mine(g, &me, &mut s);
                self.write_mine(&s);
            }
        }
        // nas cenas da história, nada do co-op fica no cenário nem mexe na hora: a missão conta com o mundo do jeito dela
        if g.cutscene_active() {
            if now >= self.scene_until {
                zrox::log!("lrafa: co-op: parado durante a cena");
            }
            self.scene_until = now + SCENE_MS;
        }
        if now < self.scene_until {
            self.hide_tags(g);
            self.ride = None;
            let mine = me.vehicle().ok().flatten().and_then(|v| v.entity().handle().ok());
            for i in 0..MAX_PLAYERS {
                self.drop_ped(g, i);
                if self.friends[i].car.is_some() && self.friends[i].car != mine {
                    self.drop_car(g, i, now);
                }
            }
            return;
        }
        // primeiro os veículos de todos, depois quem senta neles
        for i in 0..MAX_PLAYERS {
            self.update_car(g, i, here, now);
        }
        for i in 0..MAX_PLAYERS {
            self.update_ped(g, i, here, now);
            self.update_blip(g, i, now);
        }
        self.update_tags(g, here, now);
        self.update_ride(g, &me, now);
        if now >= self.world_at {
            self.world_at = now + WORLD_MS;
            self.update_world(g, now);
        }
    }

    /// O estado do jogador, para os amigos.
    fn mine(&mut self, g: &Game<'_>, me: &Ped<'_>, now: u64) -> Result<State> {
        let (hour, minute) = g.clock();
        let mut s = State {
            time: now as u32,
            pos: arr(me.position()?),
            vel: arr(me.entity().velocity().unwrap_or(Vec3::new(0.0, 0.0, 0.0))),
            heading: me.heading()?,
            model: me.model()?.hash(),
            weapon: me.weapon_in_hand().ok().flatten().map_or(0, |w| w.hash()),
            hour: hour.min(23) as u8,
            minute: minute.min(59) as u8,
            weather: g.weather_state().to,
            ..State::default()
        };
        if me.death_state().is_ok_and(DeathState::is_dead) {
            s.flags |= DEAD;
        }
        s.shots = self.gun.shots;
        s.aim = self.gun.aim;
        let vehicle = me.vehicle()?;
        if vehicle.is_none() {
            for (hash, flag) in [(coop_extra::IS_PED_JUMPING, JUMPING), (coop_extra::IS_PED_CLIMBING, CLIMBING)] {
                if coop_extra::ask(g, hash, me) {
                    s.flags |= flag;
                }
            }
        }
        if let Some(v) = vehicle {
            let h = v.entity().handle()?;
            s.flags |= IN_VEHICLE;
            s.pos = arr(v.position()?);
            s.vel = arr(v.entity().velocity()?);
            s.heading = v.heading()?;
            s.car = v.model()?.hash();
            s.tint = v.tint().ok();
            s.seat = v.occupants()?.iter().find(|(_, p)| p.entity() == me.entity()).map_or(-1, |(seat, _)| seat.script_index() as i8);
            match self.friends.iter().position(|f| f.car == Some(h)) {
                Some(i) => s.car_of = i as u8,
                None => {
                    if now >= self.outfit_at || self.my_car != Some(h) {
                        self.parts = v.custom_items().unwrap_or_default().iter().filter(|p| p.installed).map(|p| p.hash).collect();
                    }
                    self.my_car = Some(h);
                    // um carro com peças demais para o pacote vai sem nenhuma: metade delas daria outro carro
                    if self.parts.len() <= MAX_PARTS {
                        s.n_parts = self.parts.len();
                        s.parts[..s.n_parts].copy_from_slice(&self.parts);
                    }
                }
            }
        }
        if now >= self.outfit_at {
            self.outfit_at = now + OUTFIT_MS;
            if let Ok(o) = Outfit::of(g, me) {
                self.outfit = o.items(g);
                o.release(g);
            }
        }
        s.n_items = self.outfit.len().min(MAX_ITEMS);
        for (to, it) in s.items.iter_mut().zip(&self.outfit) {
            *to = (it.hash, it.variant);
        }
        Ok(s)
    }

    /// O que o launcher deixou do amigo `i`.
    fn receive(&mut self, g: &Game<'_>, i: usize, now: u64) {
        let Some((here, count, name, state)) = self.read_friend(i) else { return };
        let here = here && i != self.seat;
        if here != self.friends[i].here {
            if here {
                let name = clean(&name);
                self.friends[i].name = if name.is_empty() { String::from(t("Friend")) } else { name };
                self.friends[i].count = count;
                say(g, &tf("{} joined the room", &[&self.friends[i].name]));
            } else {
                say(g, &tf("{} left the room", &[&self.friends[i].name]));
                self.forget_friend(g, i, now);
            }
            self.friends[i].here = here;
        }
        if here && count != self.friends[i].count {
            self.friends[i].count = count;
            if let Some(s) = State::decode(&state) {
                let f = &mut self.friends[i];
                let old = f.state.replace(s);
                let quiet = now - core::mem::replace(&mut f.got_ms, now);
                f.clock.arrived(s.time, now);
                // o primeiro estado é só o ponto de partida: o que já tinha acontecido não é novidade
                if let Some(old) = old {
                    self.news(g, i, &old, &s, now);
                    if quiet < 1_000 {
                        self.play_shots(g, i, &old, &s, now);
                    }
                }
            }
        }
    }

    /// O jogador pegou o volante do carro de um amigo: o carro passa a ser dele aqui.
    fn take_over(&mut self, g: &Game<'_>, me: &Ped<'_>, now: u64) {
        let Ok(Some(v)) = me.vehicle() else { return };
        let Ok(h) = v.entity().handle() else { return };
        let Some(i) = self.friends.iter().position(|f| f.car == Some(h)) else { return };
        if v.driver().ok().flatten().is_some_and(|d| d.entity() == me.entity()) {
            self.friends[i].car = None;
            self.friends[i].car_retry = now + RETRY_MS;
            self.drop_ped(g, i);
            let _ = v.set_invincible(self.friends[i].car_found.take().unwrap_or(false));
        }
    }

    pub(crate) fn fresh(&self, i: usize, now: u64) -> Option<State> {
        let f = &self.friends[i];
        f.state.filter(|_| f.here && now - f.got_ms < FRIEND_LOST_MS)
    }

    /// Onde o amigo está agora.
    pub(crate) fn place(&self, i: usize, now: u64) -> Option<Vec3> {
        let f = &self.friends[i];
        f.state.filter(|_| f.here).map(|s| v3(predict(s.pos, s.vel, f.clock.age(s.time, now))))
    }

    // ---- o veículo do amigo

    fn update_car(&mut self, g: &Game<'_>, i: usize, here: Vec3, now: u64) {
        let car = self.friends[i].car.and_then(|h| g.vehicle_from_handle(h));
        if car.is_none() {
            self.friends[i].car = None; // nunca teve, ou o jogo o tirou
            self.friends[i].car_found = None;
        }
        let (Some(s), Some(want)) = (self.fresh(i, now), self.place(i, now)) else {
            self.drop_car(g, i, now);
            return;
        };
        let driving = s.in_vehicle() && s.car_of == OWN_CAR;
        if let Some(v) = &car {
            let far = v.position().map_or(true, |p| p.distance(here) > FAR_M);
            if far || (driving && s.car != self.friends[i].car_for) {
                self.drop_car(g, i, now);
                return;
            }
        }
        if !driving {
            return; // o carro que ele largou fica onde está
        }
        if car.is_none() && now >= self.friends[i].car_retry && want.distance(here) <= NEAR_M && self.find_car(g, i, &s, want, now) {
            return;
        }
        let f = &mut self.friends[i];
        let Some(v) = car else {
            if now < f.car_retry || want.distance(here) > NEAR_M {
                return;
            }
            match g.spawn_vehicle(Model::from_hash(s.car), want, s.heading) {
                Ok(v) => {
                    f.car = v.entity().handle().ok();
                    f.car_for = s.car;
                    f.car_tint = None;
                    f.car_parts.clear();
                    let _ = v.set_invincible(true);
                    let _ = v.set_engine_on(true, true, false);
                }
                Err(Error::ModelStreaming) => {}
                Err(e) => {
                    zrox::log!("lrafa: co-op: veiculo {:016x}: {e}", s.car);
                    f.car_retry = now + RETRY_MS;
                }
            }
            return;
        };
        // recém-criado: o jogo ainda não pôs o carro no mundo (sem física). Mexer na posição, na velocidade ou nas peças
        // antes disso, ou sentar o amigo nele, é o que derrubava o jogo; espera ficar pronto.
        if !v.is_ready() {
            return;
        }
        if s.tint != f.car_tint {
            f.car_tint = s.tint;
            if let Some((r, gr, b)) = s.tint {
                let _ = v.set_tint(r, gr, b);
            }
        }
        // só no carro que o co-op criou: o que já era deste jogo fica com as peças dele
        if f.car_found.is_none() && s.n_parts > 0 && f.car_parts != s.parts[..s.n_parts] && now >= f.parts_at {
            f.parts_at = now + PARTS_MS;
            if !v.custom_items().unwrap_or_default().is_empty() {
                f.car_parts = s.parts[..s.n_parts].to_vec();
                more::fit_parts(g, &v, &f.car_parts);
            }
        }
        let (Ok(at), Ok(heading)) = (v.position(), v.heading()) else { return };
        match fix_vehicle(arr(at), arr(want), s.vel, CAR_JUMP_M) {
            Fix::Jump => {
                let _ = v.entity().set_position(want);
                let _ = v.entity().set_heading(s.heading);
                let _ = v.entity().set_velocity(v3(s.vel));
            }
            Fix::Velocity(vel) => {
                // parado e no lugar: deixa a física do jogo assentar o carro
                if v3(s.vel).length() > 0.3 || at.distance(want) > 0.5 {
                    let _ = v.entity().set_velocity(v3(vel));
                }
                // virar endireita o carro (o jogo só recebe a direção): só quando faz diferença
                if angle(s.heading - heading).abs() > 0.06 {
                    let _ = v.entity().set_heading(turn(heading, s.heading, 0.35));
                }
            }
        }
    }

    /// O amigo pegou um veículo que já está aqui (o que o jogador largou, o de outro amigo, um igual parado na rua): passa a
    /// ser esse. Criar outro no mesmo lugar poria um dentro do outro.
    ///
    /// `true` = não é para criar: achou, ou tem ali um igual que é de uma missão (nesse o co-op não mexe, e espera).
    fn find_car(&mut self, g: &Game<'_>, i: usize, s: &State, want: Vec3, now: u64) -> bool {
        let Ok(near) = g.entities_near(zrox::EntityKind::Vehicle, want, SAME_CAR_M) else { return false };
        for v in near.iter().filter_map(|e| e.as_vehicle()) {
            if v.model().map_or(true, |m| m.hash() != s.car) || !v.occupants().is_ok_and(|o| o.is_empty()) {
                continue;
            }
            let Ok(h) = v.entity().handle() else { continue };
            if self.trash.iter().any(|(t, _)| *t == h) {
                continue; // este está de saída
            }
            let known = self.my_car == Some(h) || self.friends.iter().any(|f| f.car == Some(h));
            if !known && !v.entity().is_ambient().unwrap_or(false) {
                self.friends[i].car_retry = now + RETRY_MS;
                return true;
            }
            // era de outro amigo: muda de dono, e continua sendo do co-op (ou do jogo, se já era)
            let found = match self.friends.iter().position(|f| f.car == Some(h)) {
                Some(k) => {
                    self.friends[k].car = None;
                    self.friends[k].car_found.take()
                }
                None => Some(v.is_invincible().unwrap_or(false)),
            };
            if self.my_car == Some(h) {
                self.my_car = None;
            }
            let f = &mut self.friends[i];
            f.car = Some(h);
            f.car_for = s.car;
            f.car_found = found;
            f.car_tint = None;
            f.car_parts.clear();
            let _ = v.set_invincible(true);
            let _ = v.set_engine_on(true, true, false);
            return true;
        }
        false
    }

    /// Tira o veículo do amigo: some quando ninguém estiver dentro. Um que já era deste jogo só volta a ser como era.
    fn drop_car(&mut self, g: &Game<'_>, i: usize, now: u64) {
        let found = self.friends[i].car_found.take();
        let Some(h) = self.friends[i].car.take() else { return };
        match found {
            Some(invincible) => {
                if let Some(v) = g.vehicle_from_handle(h) {
                    let _ = v.set_invincible(invincible);
                }
            }
            None => self.trash.push((h, now + TRASH_MS)),
        }
    }

    fn empty_trash(&mut self, g: &Game<'_>, now: u64) {
        self.trash.retain(|&(h, until)| {
            let Some(v) = g.vehicle_from_handle(h) else { return false };
            if v.entity().delete().is_ok() {
                return false;
            }
            if now >= until {
                // o jogador ficou dentro: o carro é dele agora, e volta a levar dano
                let _ = v.set_invincible(false);
                return false;
            }
            true
        });
    }

    // ---- o boneco do amigo

    fn update_ped(&mut self, g: &Game<'_>, i: usize, here: Vec3, now: u64) {
        let (Some(s), Some(want)) = (self.fresh(i, now), self.place(i, now)) else {
            self.drop_ped(g, i);
            return;
        };
        if s.flags & DEAD != 0 {
            self.drop_ped(g, i); // volta quando ele voltar
            return;
        }
        // o veículo em que ele está, aqui neste jogo: o dele, o do jogador ou o de outro amigo
        let car = match s.car_of {
            _ if !s.in_vehicle() => None,
            OWN_CAR => self.friends[i].car,
            k if k as usize == self.seat => self.my_car,
            k => self.friends[k as usize].car,
        }
        .and_then(|h| g.vehicle_from_handle(h))
        .filter(|v| v.is_ready()); // um carro que acabou de ser criado só serve quando o jogo o pôs no mundo
        let f = &self.friends[i];
        let ped = f.ped.and_then(|h| g.ped_from_handle(h));
        let gone = ped.as_ref().is_some_and(|p| {
            f.ped_for != s.model || p.death_state().is_ok_and(DeathState::is_dead) || p.position().map_or(true, |at| at.distance(here) > FAR_M)
        });
        if gone || (f.ped.is_some() && ped.is_none()) {
            if ped.as_ref().is_some_and(|p| p.death_state().is_ok_and(DeathState::is_dead)) {
                self.killed(i);
            }
            self.drop_ped(g, i);
            return;
        }
        let Some(p) = ped else {
            if now >= self.friends[i].ped_retry && want.distance(here) < NEAR_M && (!s.in_vehicle() || car.is_some()) {
                self.create_ped(g, i, &s, want, now);
            }
            return;
        };
        self.dress(g, i, &p, &s);
        self.arm(g, i, &p, &s);
        self.take_hits(i, &p, &s, now);
        let f = &mut self.friends[i];
        if let Some(v) = car {
            f.walk = None;
            f.standing = false;
            sit(f, &p, &v, s.seat, now);
        } else if s.in_vehicle() {
            // o veículo ainda não apareceu aqui
        } else if matches!(p.vehicle(), Ok(Some(_))) {
            f.walk = None;
            f.standing = false;
            if now >= f.seat_retry {
                // pela porta, com o carro parado; se não sair a tempo, direto
                let slow = p.vehicle().ok().flatten().is_some_and(|v| v.entity().speed().is_ok_and(|x| x < DOOR_SPEED));
                let door = f.door_until == 0 && slow && p.leave_any_vehicle(0, false).is_ok();
                if door {
                    f.door_until = now + DOOR_MS;
                } else {
                    let _ = p.leave_any_vehicle(0, true);
                }
                f.seat_retry = now + if door { DOOR_MS } else { 700 };
            }
        } else {
            f.door_until = 0;
            if !leap(g, f, &p, &s, want, now) {
                walk(f, &p, &s, want, now);
            }
        }
    }

    fn create_ped(&mut self, g: &Game<'_>, i: usize, s: &State, at: Vec3, now: u64) {
        // um modelo que este jogo não tem, ou que não é gente: aparece como o personagem do jogador
        let sent = Model::from_hash(s.model);
        let model = match g.is_human_model(sent) {
            Some(true) => sent,
            _ => match g.player().and_then(|me| me.model()) {
                Ok(m) => m,
                Err(_) => return,
            },
        };
        // segura o modelo com as roupas dele: sem isto, a roupa do amigo sumiria do boneco segundos depois
        match g.request_model_dressed(model, None) {
            Ok(_) => self.hold(g, i, Some(model)),
            Err(e) => zrox::log!("lrafa: co-op: roupas de {:016x}: {e}", model.hash()),
        }
        let f = &mut self.friends[i];
        match g.spawn_ped_dressed(model, at, s.heading, None) {
            Ok(p) => {
                f.ped = p.entity().handle().ok();
                f.ped_for = s.model;
                f.weapon = 0;
                f.worn.clear();
                f.walk = None;
                f.standing = false;
                f.leap_until = 0;
                f.door_until = 0;
                f.open = false;
                let _ = p.set_relationship_group(RelationshipGroup::PLAYER);
                let _ = p.set_can_ragdoll(false);
                for k in DamageType::all() {
                    let _ = p.set_proof(k, true);
                }
                zrox::log!("lrafa: co-op: boneco do lugar {i}");
            }
            Err(Error::ModelStreaming) => {}
            Err(e) => {
                zrox::log!("lrafa: co-op: boneco {:016x}: {e}", model.hash());
                f.ped_retry = now + RETRY_MS;
            }
        }
    }

    /// Troca o modelo que o amigo `i` mantém carregado (o mesmo pode servir a outro amigo: aí não solta).
    fn hold(&mut self, g: &Game<'_>, i: usize, model: Option<Model>) {
        let old = core::mem::replace(&mut self.friends[i].held, model);
        if let Some(m) = old {
            if !self.friends.iter().any(|f| f.held == Some(m)) {
                g.release_model(m);
            }
        }
    }

    fn drop_ped(&mut self, g: &Game<'_>, i: usize) {
        if let Some(p) = self.friends[i].ped.take().and_then(|h| g.ped_from_handle(h)) {
            let _ = p.entity().delete();
        }
        self.hold(g, i, None);
    }

    /// A roupa do amigo.
    ///
    /// Com todas as peças aceitas por este jogo, o boneco veste exatamente a roupa do amigo. Quando alguma não é aceita
    /// (uma roupa comprada que este jogo não tem carregada, a pele e a cabeça do personagem dele), antes ia só o que
    /// passou, e aplicar uma roupa troca a roupa inteira: o que faltava sumia do boneco, e ele aparecia pelado
    /// (relatos de 08/12). Agora as peças aceitas vão por cima do que o boneco já veste (o traje do próprio modelo, com
    /// corpo e cabeça), e o jogo tira sozinho o que bate com uma peça nova; o que não passou fica com a peça do boneco.
    fn dress(&mut self, g: &Game<'_>, i: usize, p: &Ped<'_>, s: &State) {
        let f = &mut self.friends[i];
        if s.n_items == 0 || f.worn == s.outfit() || f.held != Some(Model::from_hash(f.ped_for)) {
            return;
        }
        f.worn = s.outfit().to_vec();
        let items: Vec<Item> = f.worn.iter().map(|&(hash, variant)| Item { hash, variant }).collect();
        // primeiro: a roupa inteira do amigo cabe neste jogo?
        let Ok(exact) = Outfit::new(g) else { return };
        let accepted: Vec<Item> = items.iter().copied().filter(|&it| exact.add(g, it).is_ok()).collect();
        let (o, must, how) = if accepted.len() == items.len() {
            (exact, None, "inteira")
        } else {
            exact.release(g);
            // por cima do que o boneco veste agora
            let Ok(base) = Outfit::of(g, p) else {
                zrox::log!("lrafa: co-op: roupa: o boneco do lugar {i} nao deu a roupa dele; {} de {} pecas", accepted.len(), items.len());
                return;
            };
            if base.items(g).is_empty() {
                base.release(g);
                zrox::log!("lrafa: co-op: roupa: o boneco do lugar {i} nao veste nada; {} de {} pecas", accepted.len(), items.len());
                return;
            }
            let mut on = Vec::new();
            for &it in &accepted {
                if base.add(g, it).is_ok() || base.set_variant(g, it).is_ok() {
                    on.push(it);
                }
            }
            (base, Some(on), "por cima")
        };
        zrox::log!("lrafa: co-op: roupa do lugar {i}: {how}, {} de {} pecas", accepted.len(), items.len());
        if accepted.is_empty() {
            o.release(g); // nada da roupa dele passou: o boneco fica com o traje do modelo
            return;
        }
        if let Err(e) = o.apply_tagged_until(g, p, &[], must, move |_, r| {
            if let Err(e) = r {
                zrox::log!("lrafa: co-op: roupa: {e}");
            }
            Ok(())
        }) {
            zrox::log!("lrafa: co-op: roupa: {e}");
        }
        o.release(g);
    }

    /// A arma que o amigo tem na mão (os tiros: `play_shots`).
    fn arm(&mut self, g: &Game<'_>, i: usize, p: &Ped<'_>, s: &State) {
        let f = &mut self.friends[i];
        if f.weapon == s.weapon {
            return;
        }
        f.weapon = s.weapon;
        let w = Weapon::from_hash(s.weapon);
        let r = if s.weapon == 0 {
            p.holster_weapon()
        } else if p.has_weapon(w).unwrap_or(false) {
            p.select_weapon(w)
        } else {
            g.give_weapon(p, w, AMMO)
        };
        if let Err(e) = r {
            zrox::log!("lrafa: co-op: arma {:08x}: {e}", s.weapon);
        }
    }

    // ---- mapa, carona, hora e clima

    fn update_blip(&mut self, g: &Game<'_>, i: usize, now: u64) {
        let place = self.place(i, now);
        let f = &mut self.friends[i];
        let Some(at) = place else {
            if let Some(b) = f.blip.take() {
                let _ = g.remove_blip(b);
            }
            return;
        };
        if f.blip.is_some_and(|b| g.move_blip(b, at).is_err()) {
            f.blip = None;
        }
        if f.blip.is_none() {
            if let Ok(b) = g.add_blip(BlipType::LOCATION, at) {
                let _ = g.set_blip_style(b, BlipType::FRIENDLY, true);
                let _ = g.set_blip_name(b, &f.name);
                f.blip = Some(b);
            }
        }
    }

    /// O nome de cada amigo em cima do boneco dele, enquanto o boneco está perto e na tela.
    fn update_tags(&mut self, g: &Game<'_>, here: Vec3, now: u64) {
        let clock = zrox::commands::game_timer(g);
        if clock != self.tag_clock.0 || self.tag_clock.1 == 0 {
            self.tag_clock = (clock, now);
        }
        let on = self.tags && now - self.tag_clock.1 < TAG_PAUSE_MS;
        for i in 0..MAX_PLAYERS {
            let f = &self.friends[i];
            let at = f.ped.filter(|_| on && !f.name.is_empty()).and_then(|h| g.ped_from_handle(h)).and_then(|p| {
                let at = p.position().ok()?;
                let up = if matches!(p.vehicle(), Ok(Some(_))) { TAG_UP_SEATED } else { TAG_UP };
                (at.distance(here) < TAG_M).then(|| Vec3::new(at.x, at.y, at.z + up))
            });
            let id = TAG_ID + i as u32;
            match at.and_then(|at| on_screen(g, at)) {
                // em pixels da interface (1920 x 1080): o meio da etiqueta e a base dela
                Some((x, y)) if g.show_label(id, &f.name, x * 1920.0, y * 1080.0, TAG_COLORS[i % TAG_COLORS.len()]).is_ok() => {}
                _ => g.hide_label(id),
            }
        }
    }

    fn hide_tags(&self, g: &Game<'_>) {
        for i in 0..MAX_PLAYERS {
            g.hide_label(TAG_ID + i as u32);
        }
    }

    fn update_ride(&mut self, g: &Game<'_>, me: &Ped<'_>, now: u64) {
        let Some((i, until)) = self.ride else { return };
        if now > until || !self.friends[i].here {
            self.ride = None;
            say(g, t("The friend's vehicle didn't show up: try again"));
            return;
        }
        // espera o carro e o amigo ao volante: um carro sem motorista não vai a lugar nenhum
        let Some(v) = self.friends[i].car.and_then(|h| g.vehicle_from_handle(h)) else { return };
        if !matches!(v.driver(), Ok(Some(_))) {
            return;
        }
        // e o carro montado no mundo: sentar alguém num veículo ainda sem física travava o jogo
        if !v.is_ready() {
            return;
        }
        self.ride = None;
        let seats = v.passenger_seats().unwrap_or(0).min(14) as u8;
        let free = (0..seats).map(Seat::Passenger).find(|&s| v.is_seat_free(s).unwrap_or(false));
        match free.map(|s| me.put_in_vehicle(&v, s)) {
            Some(Ok(())) => say(g, &tf("Riding with {}", &[&self.friends[i].name])),
            Some(Err(e)) => say(g, &error_text(&e)),
            None => say(g, t("No free seat in the friend's vehicle")),
        }
    }

    /// A hora e o clima do anfitrião.
    fn update_world(&mut self, g: &Game<'_>, now: u64) {
        let state = if self.world && self.host != self.seat { self.fresh(self.host, now) } else { None };
        let Some(s) = state else {
            self.free_weather(g);
            return;
        };
        let (h, m) = g.clock();
        let diff = (h as i32 * 60 + m as i32 - s.hour as i32 * 60 - s.minute as i32).rem_euclid(1440);
        if (3..=1437).contains(&diff) {
            let _ = g.set_clock(s.hour as u32, s.minute as u32);
        }
        if self.weather_set != Some(s.weather) && g.weather_types().iter().any(|(w, _)| *w == s.weather) && g.set_weather(s.weather).is_ok() {
            self.weather_set = Some(s.weather);
        }
    }

    fn free_weather(&mut self, g: &Game<'_>) {
        if self.weather_set.take().is_some() {
            g.clear_weather();
        }
    }

    fn forget_friend(&mut self, g: &Game<'_>, i: usize, now: u64) {
        g.hide_label(TAG_ID + i as u32);
        self.drop_ped(g, i);
        self.drop_car(g, i, now);
        if let Some(b) = self.friends[i].blip.take() {
            let _ = g.remove_blip(b);
        }
        self.friends[i] = Friend::default();
    }

    /// Saiu da sala: some tudo o que o co-op pôs no jogo.
    fn leave(&mut self, g: &Game<'_>) {
        let now = g.now_ms();
        for i in 0..MAX_PLAYERS {
            self.forget_friend(g, i, now);
        }
        self.free_weather(g);
        self.ride = None;
        self.my_car = None;
        self.plus.race = None;
        // ligado numa sala, o dano não vai junto para a próxima
        self.plus.pvp = false;
        self.room = 0;
    }
}

/// Onde um ponto do mundo cai na tela, de 0 a 1 (None fora dela, atrás da câmera ou colado na borda).
fn on_screen(g: &Game<'_>, at: Vec3) -> Option<(f32, f32)> {
    // o jogo escreve um f32 em cada um; as células são de 8 bytes, como as de um script
    let (mut x, mut y) = (0u64, 0u64);
    let mut a = Args::new();
    a.vec3(at).ptr(&mut x as *mut u64).ptr(&mut y as *mut u64);
    // SAFETY: (Vec3, *mut f32, *mut f32) com um resultado (bool); os dois ponteiros valem durante a chamada.
    let ok = unsafe { g.call_by_hash(SCREEN_COORD, &a, 1) }.is_some_and(|r| r.bool());
    let (x, y) = (f32::from_bits(x as u32), f32::from_bits(y as u32));
    (ok && (0.02..=0.98).contains(&x) && (0.05..=0.96).contains(&y)).then_some((x, y))
}

/// Senta o boneco no banco certo, se estiver livre (num ocupado, o jogo tiraria quem está lá: o próprio jogador, até).
/// Com o carro parado e perto, entra pela porta; se demorar ou o carro sair andando, vai direto para o banco.
fn sit(f: &mut Friend, p: &Ped<'_>, v: &Vehicle<'_>, seat: i8, now: u64) {
    let Some(seat) = Seat::from_script_index(seat as i32) else { return };
    if !matches!(v.occupant(seat), Ok(None)) {
        f.door_until = 0;
        return;
    }
    let speed = v.entity().speed().unwrap_or(f32::MAX);
    if f.door_until == 0 {
        f.door_until = now; // uma tentativa só por entrada
        let near = p.position().is_ok_and(|a| v.position().is_ok_and(|b| a.distance(b) < DOOR_M));
        if near && speed < DOOR_SPEED && matches!(p.vehicle(), Ok(None)) && p.enter_vehicle(v, seat, Gait::Run, Some(DOOR_MS as u32)).is_ok() {
            f.door_until = now + DOOR_MS;
        }
    }
    if (now < f.door_until && speed < DOOR_SPEED * 2.0) || now < f.seat_retry {
        return;
    }
    f.seat_retry = now + 700;
    // só num veículo já montado no mundo (sentar alguém num veículo sem física travava o jogo)
    if v.is_ready() {
        let _ = p.put_in_vehicle(v, seat);
    }
}

/// O pulo e a escalada do amigo. `true` = o jogo está levando o boneco: não é hora de mandar andar.
fn leap(g: &Game<'_>, f: &mut Friend, p: &Ped<'_>, s: &State, want: Vec3, now: u64) -> bool {
    let doing = s.flags & (JUMPING | CLIMBING);
    let started = doing & !core::mem::replace(&mut f.leap, doing);
    let off = p.position().map_or(f32::MAX, |at| at.distance(want));
    if started != 0 && off < LEAP_M {
        let (task, ms) = if started & CLIMBING != 0 { (coop_extra::TASK_CLIMB, 1_500) } else { (coop_extra::TASK_JUMP, 900) };
        let _ = p.set_heading(s.heading);
        if coop_extra::order(g, task, p) {
            f.leap_until = now + ms;
            f.walk = None;
            f.standing = false;
        }
    }
    now < f.leap_until && off < LEAP_M
}

/// O boneco a pé: anda pelas tarefas do jogo (com a animação certa) e é corrigido quando se afasta.
fn walk(f: &mut Friend, p: &Ped<'_>, s: &State, want: Vec3, now: u64) {
    let Ok(at) = p.position() else { return };
    let vel = v3(s.vel);
    let speed = Vec3::new(vel.x, vel.y, 0.0).length();
    let off = at.distance(want);
    if off > PED_JUMP_M {
        let _ = p.teleport(want);
        let _ = p.set_heading(s.heading);
        f.walk = None;
        f.standing = false;
        return;
    }
    // caindo, pulando, nadando para baixo ou atrás de algo que o caminho do jogo não atravessa: desliza até lá
    if off > PED_SLIDE_M || vel.z.abs() > 3.0 {
        let _ = p.entity().move_to(at + (want - at) * 0.2);
    }
    if speed < 0.4 && off < 0.8 {
        if !f.standing {
            f.standing = true;
            f.walk = None;
            let _ = p.stand_still(None);
        }
        if let Ok(h) = p.heading() {
            if angle(s.heading - h).abs() > 0.15 {
                let _ = p.set_heading(turn(h, s.heading, 0.3));
            }
        }
        return;
    }
    let (gait, pace) = match speed {
        v if v < 2.2 => (Gait::Walk, 0),
        v if v < 5.0 => (Gait::Run, 1),
        _ => (Gait::Sprint, 2),
    };
    // um ponto adiante, para o boneco não frear a cada ordem; ordem nova quando o rumo ou o passo mudam
    let goal = want + vel * 1.2;
    let again = f.walk.map_or(true, |(when, old, old_pace)| {
        now - when > 900 || (now - when > 200 && (old_pace != pace || old.distance(goal) > 1.5 + speed * 0.5))
    });
    if again {
        f.standing = false;
        f.walk = Some((now, goal, pace));
        let _ = p.go_to(goal, gait);
    }
}

// ---------------------------------------------------------------------------------------------------------------
// O menu.

const ROOM_WORLD: usize = 1;
const ROOM_MESSAGES: usize = 2;
const ROOM_RACE: usize = 3;
const ROOM_POLICE: usize = 4;
const ROOM_PVP: usize = 5;
const ROOM_NAMES: usize = 6;
const ROOM_FIRST_FRIEND: usize = 7;
const FRIEND_GO: usize = 0;
const FRIEND_RIDE: usize = 1;
const FRIEND_MARK: usize = 2;
const FRIEND_WAY: usize = 3;

impl Coop {
    pub(crate) fn summary(&self) -> String {
        if !self.connected() {
            return String::new();
        }
        alloc::format!("{}/{}", 1 + self.friends.iter().filter(|f| f.here).count(), MAX_PLAYERS)
    }

    pub(crate) fn list(&self) -> Vec<usize> {
        (0..MAX_PLAYERS).filter(|&i| self.friends[i].here).collect()
    }

    fn page(&self, g: &Game<'_>) -> Page {
        let now = g.now_ms();
        if !self.connected() {
            return page(
                COOP,
                "Co-op",
                alloc::vec![Row::action(t("You're not in a room"))
                    .description(t("In the Launcher do Rafa, open Co-op, create a room and send the link to your friend."))],
            );
        }
        let mut rows = alloc::vec![
            Row::action(tf("Room {}", &[&self.code]))
                .detail(self.summary())
                .description(t("Your friends join with this code or with the link from the launcher.")),
            Row::toggle(t("Host's time and weather"), self.world)
                .description(t("Your game follows the clock and the weather of whoever created the room.")),
            Row::submenu(t("Messages")).description(t("Send a ready-made message or write one: it shows on your friends' screens.")),
            Row::submenu(t("Race"))
                .detail(self.race_detail())
                .description(t("Race your friends to the place marked on the map, with a countdown and times.")),
            Row::toggle(t("Share wanted stars"), self.plus.police)
                .description(t("When a friend near you gets stars, you get them too. Each one turns it on in their own game.")),
            Row::toggle(t("Friendly fire"), self.plus.pvp)
                .description(t("Your shots and punches hurt friends who turned this on too, and theirs hurt you. Dying can fail a mission.")),
            Row::toggle(t("Names above friends"), self.tags)
                .description(t("Shows each friend's name above their character while they are near you.")),
        ];
        let here = g.player().and_then(|me| me.position()).ok();
        for i in self.list() {
            let detail = match (self.fresh(i, now), self.place(i, now), here) {
                (Some(s), Some(at), Some(h)) => {
                    let stars = if s.wanted > 0 { alloc::format!(" · ★{}", s.wanted) } else { String::new() };
                    alloc::format!("{} m · {}%{stars}", at.distance(h) as u32, s.health)
                }
                _ => String::from(t("not in the game yet")),
            };
            rows.push(
                Row::submenu(self.friends[i].name.clone())
                    .detail(detail)
                    .description(t("Go to your friend, ride along or mark the place on the map.")),
            );
        }
        if self.list().is_empty() {
            rows.push(
                Row::action(t("(nobody else here yet)"))
                    .description(t("Your friends join with this code or with the link from the launcher.")),
            );
        }
        page(COOP, "Co-op", rows)
    }
}

fn friend_page() -> Page {
    page(
        COOP_FRIEND,
        "Friend",
        alloc::vec![
            Row::action(t("Go to friend")).description(t("Takes you (and your vehicle) next to your friend.")),
            Row::action(t("Ride along")).description(t("Puts you in a free seat of the vehicle your friend is driving.")),
            Row::action(t("Mark on the map")).description(t("Marks it on your map, with the route.")),
            Row::action(t("Use the friend's waypoint")).description(t("Marks on your map the same place your friend marked.")),
        ],
    )
}

impl LRafaMenu {
    /// As páginas do co-op. Volta `true` se o evento era delas.
    pub(crate) fn coop_event(&mut self, g: &Game<'_>, menu: &mut Menu, event: &Event) -> Result<bool> {
        let coop = self.coop.clone();
        let mut c = coop.borrow_mut();
        match *event {
            Event::Selected { page: MAIN, row: MAIN_COOP } => menu.push(c.page(g)),
            Event::Toggled { page: COOP, row: ROOM_WORLD, on } => {
                c.world = on;
                c.world_at = 0;
                g.store().set("coop_mundo", if on { "1" } else { "0" })?;
                say(g, &alloc::format!("{}: {}", t("Host's time and weather"), on_off(on)));
            }
            Event::Toggled { page: COOP, row: ROOM_POLICE, on } => {
                c.plus.police = on;
                g.store().set("coop_policia", if on { "1" } else { "0" })?;
                say(g, &alloc::format!("{}: {}", t("Share wanted stars"), on_off(on)));
            }
            Event::Toggled { page: COOP, row: ROOM_PVP, on } => {
                c.plus.pvp = on;
                say(g, &alloc::format!("{}: {}", t("Friendly fire"), on_off(on)));
            }
            Event::Toggled { page: COOP, row: ROOM_NAMES, on } => {
                c.tags = on;
                g.store().set("coop_nomes", if on { "1" } else { "0" })?;
                say(g, &alloc::format!("{}: {}", t("Names above friends"), on_off(on)));
            }
            Event::Selected { page: COOP, row: ROOM_MESSAGES } if c.connected() => menu.push(coop_extra::messages_page()),
            Event::Selected { page: COOP, row: ROOM_RACE } if c.connected() => menu.push(c.race_page(g)),
            Event::Selected { page: coop_extra::COOP_MSG, row } => {
                drop(c);
                coop_extra::message_event(g, menu, &coop, row)?;
            }
            Event::Selected { page: coop_extra::COOP_RACE, row } => c.race_event(g, menu, row)?,
            Event::Selected { page: COOP, row } => {
                // a sala pode ter mudado com a página aberta (alguém saiu): vale o nome que está na tela
                let label = menu.page().and_then(|p| p.rows.get(row)).map(|r| r.label.to_string());
                let friend = c.list().into_iter().find(|&i| row >= ROOM_FIRST_FRIEND && Some(&c.friends[i].name) == label.as_ref());
                if let Some(i) = friend {
                    c.chosen = i;
                    menu.push(friend_page());
                } else if let Some(cur) = menu.page_mut() {
                    *cur = c.page(g);
                }
            }
            Event::Selected { page: COOP_FRIEND, row } => {
                let (i, now) = (c.chosen, g.now_ms());
                let (Some(s), Some(at)) = (c.fresh(i, now), c.place(i, now)) else {
                    say(g, t("Your friend isn't in the game yet"));
                    return Ok(true);
                };
                if (row == FRIEND_GO || row == FRIEND_RIDE) && now < c.scene_until {
                    say(g, t("Wait for the scene to end"));
                    return Ok(true);
                }
                let name = c.friends[i].name.clone();
                // ao lado, não em cima: 2 m de uma pessoa, 4 m de um veículo
                let left = zrox::look_direction(zrox::Rotation { pitch: 0.0, roll: 0.0, yaw: s.heading + core::f32::consts::FRAC_PI_2 });
                let beside = at + left * if s.in_vehicle() { 4.0 } else { 2.0 } + Vec3::new(0.0, 0.0, 0.3);
                match row {
                    FRIEND_GO => {
                        teleport_to(g, &mut self.shared.borrow_mut().back, beside, Some(s.heading))?;
                        say(g, &tf("Going to {}", &[&name]));
                    }
                    FRIEND_RIDE => {
                        if !s.in_vehicle() || s.car_of != OWN_CAR || s.seat != -1 {
                            say(g, t("Your friend isn't driving"));
                            return Ok(true);
                        }
                        let me = g.player()?;
                        if me.vehicle()?.is_some() {
                            return Err(Error::Refused("get out of the vehicle first"));
                        }
                        if me.position()?.distance(at) > 60.0 {
                            teleport_to(g, &mut self.shared.borrow_mut().back, beside, Some(s.heading))?;
                        }
                        c.ride = Some((i, now + RIDE_MS));
                    }
                    FRIEND_MARK => {
                        g.set_waypoint(at)?;
                        say(g, &tf("{} is on your map", &[&name]));
                    }
                    FRIEND_WAY => {
                        if s.flags & HAS_WAY == 0 {
                            say(g, t("Your friend has no place marked on the map"));
                            return Ok(true);
                        }
                        g.set_waypoint(Vec3::new(s.way[0], s.way[1], 0.0))?;
                        say(g, &tf("Marked on the map: {}", &[&name]));
                    }
                    _ => {}
                }
            }
            _ => return Ok(false),
        }
        Ok(true)
    }
}
