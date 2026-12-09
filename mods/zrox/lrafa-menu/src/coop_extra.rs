//! O que os amigos do co-op fazem juntos além de se verem: tiros, mensagens, corridas, estrelas divididas e dano entre amigos.
//!
//! Vai tudo no estado que cada um já manda (coop_proto.rs), sem pedido nem resposta: um número que muda diz "aconteceu de
//! novo", e quem recebe compara com o estado anterior do amigo ([`Coop::news`]).

use alloc::string::{String, ToString};
use alloc::vec::Vec;

use zrox::commands::Args;
use zrox::controls;
use zrox::menu::{Menu, Page, Row};
use zrox::query::Hits;
use zrox::{look_direction, Ped, Player, ScriptHandle, Vec3};

use crate::coop::{clean_text, Coop, CoopRef};
use crate::coop_proto::*;
use crate::*;

pub(crate) const COOP_MSG: u32 = 36;
pub(crate) const COOP_RACE: u32 = 37;

/// De quanto em quanto tempo aparece uma mensagem do mesmo amigo, no máximo.
const MSG_MS: u64 = 400;
/// Estrelas e dano só de quem está perto.
const CLOSE_M: f32 = 300.0;
/// Depois de o jogador atacar ou mirar, por quanto tempo os bonecos dos amigos levam dano. Fora disso não levam: senão, o
/// tiro da polícia no boneco contaria como do jogador.
const ATTACK_MS: u64 = 1_500;
/// A vida do boneco enquanto leva dano: bastante, para um tiro só não o matar antes da conta.
const TARGET_HP: i32 = 1_000;
/// As estrelas que o jogador tinha há menos tempo que isto não voltam pelo amigo (que as recebeu dele mesmo).
const PEAK_MS: u64 = 5_000;
const COUNTDOWN_MS: u64 = 3_000;
const ARRIVE_M: f32 = 25.0;

// Comandos do jogo que o SDK não tem. Os argumentos de cada um são os que o código do jogo 1.0.2.1 lê (github.com/letilav0/VISE,
// docs/re-shards, MIT).
pub(crate) const IS_PED_JUMPING: u64 = 0xFF5F_4068_3125_43A6;
pub(crate) const IS_PED_CLIMBING: u64 = 0xB740_19DC_AC17_34B0;
const IS_PED_SHOOTING: u64 = 0x32F8_0E5E_CB9E_97D7;
pub(crate) const TASK_JUMP: u64 = 0xFB1F_984E_F51B_F79E;
pub(crate) const TASK_CLIMB: u64 = 0xBCAE_ED0E_7626_033D;
const SHOOT_SINGLE_BULLET: u64 = 0x389F_90D3_7989_AB34;

/// As armas que dão tiro de bala. As de explosivo e as de jogar ficam de fora: o estouro delas machucaria quem está perto.
const GUNS: [&str; 7] = ["Pistol", "Revolver", "SMG", "Assault rifle", "Shotgun", "Sniper rifle", "Machine gun"];
const SHOT_GAP_MS: u64 = 90;
const SHOT_M: f32 = 150.0;

/// Uma pergunta de sim ou não sobre `p` (só os comandos IS_PED_* daqui).
pub(crate) fn ask(g: &Game<'_>, hash: u64, p: &Ped<'_>) -> bool {
    let Ok(h) = p.entity().handle() else { return false };
    let mut a = Args::new();
    a.handle(h);
    // SAFETY: os três IS_PED_* recebem (Handle) e devolvem bool.
    unsafe { g.call_by_hash(hash, &a, 1) }.is_some_and(|r| r.bool())
}

/// Manda `p` pular ou escalar ([`TASK_JUMP`], [`TASK_CLIMB`]). `false` = este jogo não tem o comando.
pub(crate) fn order(g: &Game<'_>, hash: u64, p: &Ped<'_>) -> bool {
    let Ok(h) = p.entity().handle() else { return false };
    let mut a = Args::new();
    a.handle(h).bool(false);
    // SAFETY: os dois TASK_* recebem (Handle, um valor que o jogo não lê) e não devolvem nada.
    unsafe { g.call_by_hash(hash, &a, 0) }.is_some()
}

/// Os tiros do jogador, para os amigos, e as armas de bala deste jogo.
#[derive(Default)]
pub(crate) struct Gun {
    pub shots: u8,
    pub aim: [f32; 3],
    /// A arma na mão e as balas no pente, na última olhada.
    clip: Option<(u32, u32)>,
    at: u64,
    guns: Vec<u32>,
}

#[derive(Clone, Copy)]
pub(crate) struct Race {
    id: u8,
    /// O lugar de quem chamou.
    of: usize,
    to: [f32; 2],
    /// A hora da largada (0 = ainda esperando gente) e o número da contagem que já apareceu.
    start: u64,
    shown: u64,
    /// O tempo do jogador (0 = não chegou).
    ms: u32,
}

#[derive(Default)]
pub(crate) struct Plus {
    pub police: bool,
    pub pvp: bool,
    pub race: Option<Race>,
    race_n: u8,
    msg_seq: u8,
    msg_kind: u8,
    msg: String,
    dealt: [u16; MAX_PLAYERS],
    attack_until: u64,
    /// O maior número de estrelas do jogador há pouco, e quando.
    peak: (u32, u64),
}

/// As mensagens prontas: cada um lê no idioma do próprio menu.
fn ready_messages() -> [&'static str; 8] {
    [
        t("Come to me! (F4 > Co-op)"),
        t("Wait for me"),
        t("Let's go!"),
        t("I marked a place on the map"),
        t("Police!"),
        t("Get in the car"),
        t("Nice!"),
        t("I'll be right back"),
    ]
}

/// O marcador do mapa, se cabe no pacote (um fora do mapa faria o amigo recusar o estado inteiro).
fn waypoint(g: &Game<'_>) -> Option<(f32, f32)> {
    g.waypoint().filter(|(x, y)| x.abs() <= MAP_XY && y.abs() <= MAP_XY)
}

/// 1:02.3
fn time_text(ms: u32) -> String {
    alloc::format!("{}:{:02}.{}", ms / 60_000, ms / 1_000 % 60, ms / 100 % 10)
}

impl Coop {
    /// O que é do jogador neste passo: se está atacando, as estrelas de há pouco e a corrida.
    pub(crate) fn plus_step(&mut self, g: &Game<'_>, me: &Player<'_>, here: Vec3, now: u64) {
        if self.plus.pvp && (g.is_aiming() || controls::pressed(g, controls::ATTACK)) && !g.menu_is_open() {
            self.plus.attack_until = now + ATTACK_MS;
        }
        let stars = me.wanted_level().unwrap_or(0);
        if stars >= self.plus.peak.0 || now > self.plus.peak.1 + PEAK_MS {
            self.plus.peak = (stars, now);
        }
        self.run_race(g, here, now);
    }

    /// Completa o estado do jogador.
    pub(crate) fn plus_mine(&mut self, g: &Game<'_>, me: &Player<'_>, s: &mut State) {
        if let Ok((h, max)) = me.entity().health() {
            s.health = if max > 0.0 { (h * 100.0 / max).clamp(0.0, 100.0) as u8 } else { 0 };
        }
        s.wanted = me.wanted_level().unwrap_or(0).min(6) as u8;
        if let Some((x, y)) = waypoint(g) {
            s.way = [x, y];
            s.flags |= HAS_WAY;
        }
        let p = &self.plus;
        if p.pvp {
            s.flags |= PVP;
        }
        s.dealt = p.dealt;
        s.msg_seq = p.msg_seq;
        s.msg_kind = p.msg_kind;
        s.msg = pack_text(&p.msg);
        if let Some(r) = p.race {
            s.race_id = r.id;
            s.race_of = r.of as u8;
            s.race_to = r.to;
            s.race_ms = r.ms;
            s.race_phase = match (r.of == self.seat, r.start) {
                (false, _) => RACE_IN,
                (true, 0) => RACE_CALL,
                (true, _) => RACE_GO,
            };
        }
    }

    /// O que mudou no amigo `i` entre dois estados dele.
    pub(crate) fn news(&mut self, g: &Game<'_>, i: usize, old: &State, s: &State, now: u64) {
        let name = self.friends[i].name.clone();
        if s.msg_seq != old.msg_seq {
            let text = match s.msg_kind {
                0 => clean_text(&s.msg, 40),
                k => ready_messages().get(k as usize - 1).map_or_else(String::new, |m| String::from(*m)),
            };
            if !text.trim().is_empty() && now >= self.friends[i].msg_at + MSG_MS {
                self.friends[i].msg_at = now;
                // sem `say`: a conversa não vai para o zrox.log, que pode ir num relatório
                let _ = g.notify(&alloc::format!("{name}: {text}"));
            }
        }
        if s.race_phase == RACE_CALL && s.race_of as usize == i && s.race_id != 0 && (old.race_phase != RACE_CALL || old.race_id != s.race_id) {
            say(g, &tf("{} called a race: F4 > Co-op > Race", &[&name]));
        }
        if let Some(r) = self.plus.race {
            if r.has(s) && s.race_ms != 0 && !(r.has(old) && old.race_ms != 0) {
                say(g, &tf("{} arrived: {}", &[&name, &time_text(s.race_ms)]));
            }
        }
        // daqui para baixo mexe no jogador: só com a opção ligada, com ele em jogo, fora das cenas e com o amigo perto
        if now < self.scene_until || g.cutscene_active() {
            return;
        }
        let Ok(me) = g.player() else { return };
        if !me.position().is_ok_and(|p| p.distance(Vec3::new(s.pos[0], s.pos[1], s.pos[2])) <= CLOSE_M) {
            return;
        }
        let stars = s.wanted as u32;
        if self.plus.police && s.wanted > old.wanted && stars > self.plus.peak.0 && stars <= g.max_wanted_level() && !me.ignored_by_police().unwrap_or(false) {
            // o `peak` novo já conta: com dois amigos subindo juntos, vale o maior
            self.plus.peak = (stars, now);
            if me.set_wanted_level(stars).is_ok() {
                say(g, &tf("The police are after {}, and after you too", &[&name]));
            }
        }
        let damage = hit(old.dealt[self.seat], s.dealt[self.seat]);
        if damage > 0 && self.plus.pvp && s.flags & PVP != 0 {
            let _ = me.damage(damage as i32);
        }
    }

    // ---- tiros

    /// O jogador atirou? Pelo pente (nenhum tiro se perde entre duas olhadas) ou, com munição infinita, pelo aviso do jogo.
    pub(crate) fn watch_shots(&mut self, g: &Game<'_>, me: &Player<'_>, now: u64) {
        let Ok(Some(w)) = me.weapon_in_hand() else {
            self.gun.clip = None;
            return;
        };
        let clip = me.clip_in_hand().unwrap_or(0);
        let before = self.gun.clip.replace((w.hash(), clip));
        let shooting = ask(g, IS_PED_SHOOTING, me);
        let mut n = match before {
            Some((old, had)) if old == w.hash() && (shooting || controls::pressed(g, controls::ATTACK)) => fired(had, clip),
            _ => 0,
        };
        if n == 0 && shooting && now >= self.gun.at + SHOT_GAP_MS {
            n = 1;
        }
        if n == 0 {
            return;
        }
        // onde a mira bate: da câmera para a frente, a partir da altura do jogador (o que está entre os dois não conta)
        let (cam, Ok(here)) = (g.rendered_camera(), me.position()) else { return };
        let dir = look_direction(cam.rotation);
        let from = cam.position + dir * cam.position.distance(here);
        let to = from + dir * SHOT_M;
        let vehicle = me.vehicle().ok().flatten();
        let skip = vehicle.as_ref().map_or(me.entity(), |v| v.entity());
        let hit = g.raycast(from, to, Hits::EVERYTHING, Some(&skip)).ok().flatten().map_or(to, |h| h.position);
        // um número fora do mapa faria o amigo recusar o estado inteiro
        if !hit.is_finite() || hit.x.abs() > MAP_XY || hit.y.abs() > MAP_XY || hit.z.abs() > 5_000.0 {
            return;
        }
        self.gun.at = now;
        self.gun.aim = [hit.x, hit.y, hit.z];
        self.gun.shots = self.gun.shots.wrapping_add(n);
    }

    /// Os tiros novos do amigo `i`: só o som, o clarão e a marca. Não causam dano (esse é o "dano entre amigos").
    pub(crate) fn play_shots(&mut self, g: &Game<'_>, i: usize, old: &State, s: &State, now: u64) {
        let n = new_shots(old.shots, s.shots);
        if n == 0 || s.weapon == 0 || now < self.scene_until || g.cutscene_active() {
            return;
        }
        let Some(p) = self.friends[i].ped.and_then(|h| g.ped_from_handle(h)) else { return };
        // a arma na mão do boneco: o jogo já a carregou
        if !p.weapon_in_hand().ok().flatten().is_some_and(|w| w.hash() == s.weapon) {
            return;
        }
        if self.gun.guns.is_empty() {
            self.gun.guns = g.weapons().iter().filter(|w| GUNS.contains(&w.group.as_str())).map(|w| w.weapon.hash()).collect();
        }
        if !self.gun.guns.contains(&s.weapon) {
            return;
        }
        let Ok(at) = p.position() else { return };
        // de dentro do carro, sai já fora dele
        let out = if s.in_vehicle() { 2.0 } else { 0.8 };
        let Some(from) = muzzle([at.x, at.y, at.z], s.aim, out) else { return };
        let mut a = Args::new();
        a.vec3(Vec3::new(from[0], from[1], from[2])).vec3(Vec3::new(s.aim[0], s.aim[1], s.aim[2]));
        // dano 0 e sem dono: o jogo não dispara a bala que tem o boneco como dono
        a.i32(0).bool(true).u32(s.weapon).handle(ScriptHandle::NONE).bool(true).f32(-1.0).bool(false);
        for _ in 0..n {
            // SAFETY: (Vec3, Vec3, i32, bool, u32, Handle, bool, f32, bool), sem resultado; a arma existe e está carregada.
            let _ = unsafe { g.call_by_hash(SHOOT_SINGLE_BULLET, &a, 0) };
        }
    }

    // ---- dano entre amigos

    /// Conta o dano que o jogador causou ao boneco do amigo `i`, e devolve a vida do boneco (a de verdade é a do amigo).
    pub(crate) fn take_hits(&mut self, i: usize, p: &Ped<'_>, s: &State, now: u64) {
        let open = self.plus.pvp && s.flags & PVP != 0 && now < self.plus.attack_until;
        let f = &mut self.friends[i];
        if open != f.open {
            f.open = open;
            if open {
                let _ = p.set_max_health(TARGET_HP);
                let _ = p.set_health(TARGET_HP);
                f.hp = p.health().unwrap_or(0);
            }
            for k in [DamageType::BULLET, DamageType::MELEE] {
                let _ = p.set_proof(k, !open);
            }
        }
        if !open {
            return;
        }
        let Ok(hp) = p.health() else { return };
        if hp < f.hp {
            let lost = (f.hp - hp).min(MAX_HIT as i32) as u16;
            self.plus.dealt[i] = self.plus.dealt[i].wrapping_add(lost);
            let _ = p.set_health(f.hp);
        }
    }

    /// O boneco morreu com o jogador atacando: um golpe dos grandes.
    pub(crate) fn killed(&mut self, i: usize) {
        if core::mem::take(&mut self.friends[i].open) {
            self.plus.dealt[i] = self.plus.dealt[i].wrapping_add(MAX_HIT);
        }
    }

    // ---- corrida

    fn run_race(&mut self, g: &Game<'_>, here: Vec3, now: u64) {
        let Some(mut r) = self.plus.race else { return };
        if r.start == 0 {
            if r.of == self.seat {
                return;
            }
            // espera a largada de quem chamou
            let caller = self.friends[r.of].state.filter(|_| self.friends[r.of].here);
            match caller {
                Some(s) if r.has(&s) && s.race_phase == RACE_GO => r.start = now + COUNTDOWN_MS,
                Some(s) if r.has(&s) => return,
                _ => {
                    self.plus.race = None;
                    say(g, t("The race was called off"));
                    return;
                }
            }
        }
        if now < r.start {
            let n = (r.start - now).div_ceil(1_000);
            if n != r.shown {
                r.shown = n;
                let _ = g.subtitle(&n.to_string(), 900);
            }
        } else if r.shown != u64::MAX {
            r.shown = u64::MAX;
            let _ = g.subtitle(t("GO!"), 1_500);
        } else if r.ms == 0 && Vec3::new(here.x - r.to[0], here.y - r.to[1], 0.0).length() < ARRIVE_M {
            r.ms = (now - r.start).clamp(1, u32::MAX as u64) as u32;
            let ahead = self.friends.iter().filter(|f| f.here).filter_map(|f| f.state).filter(|s| r.has(s) && s.race_ms != 0 && s.race_ms < r.ms).count();
            say(g, &tf("You arrived: {} (place {})", &[&time_text(r.ms), &(ahead + 1)]));
        }
        self.plus.race = Some(r);
    }

    pub(crate) fn race_detail(&self) -> String {
        match self.plus.race {
            Some(r) if r.ms != 0 => time_text(r.ms),
            Some(r) if r.start == 0 => String::from(t("waiting")),
            Some(_) => String::from(t("racing")),
            None if !self.calls().is_empty() => String::from(t("a friend is calling")),
            None => String::new(),
        }
    }

    /// Os amigos que estão chamando para uma corrida.
    fn calls(&self) -> Vec<(usize, State)> {
        self.list()
            .into_iter()
            .filter_map(|i| self.friends[i].state.map(|s| (i, s)))
            .filter(|(i, s)| s.race_phase == RACE_CALL && s.race_of as usize == *i && s.race_id != 0)
            .collect()
    }

    /// As linhas da página da corrida e o que cada uma faz.
    fn race_rows(&self) -> Vec<(Do, Row)> {
        let mut rows = Vec::new();
        let Some(r) = self.plus.race else {
            for (i, _) in self.calls() {
                rows.push((Do::Join(i), Row::action(tf("Join {}'s race", &[&self.friends[i].name])).description(t("The finish line goes to your map. The countdown starts when whoever called it says so."))));
            }
            rows.push((Do::Call, Row::action(t("Call a race to my waypoint")).description(t("Mark the finish line on your map first. Your friends get a notice to join."))));
            return rows;
        };
        let racing: Vec<(&str, u32)> = self
            .list()
            .into_iter()
            .filter_map(|i| self.friends[i].state.filter(|s| r.has(s)).map(|s| (self.friends[i].name.as_str(), s.race_ms)))
            .collect();
        if r.of == self.seat && r.start == 0 {
            rows.push((Do::Start, Row::action(t("Start!")).detail(racing.len().to_string()).description(t("3, 2, 1 for everyone who joined."))));
        }
        rows.push((Do::Leave, Row::action(t("Leave the race"))));
        let mut all = racing;
        all.push((t("You"), r.ms));
        all.sort_by_key(|&(_, ms)| if ms == 0 { u32::MAX } else { ms });
        for (name, ms) in all {
            rows.push((Do::Nothing, Row::action(name).detail(if ms == 0 { String::from("—") } else { time_text(ms) })));
        }
        rows
    }

    pub(crate) fn race_page(&self, _g: &Game<'_>) -> Page {
        page(COOP_RACE, "Race", self.race_rows().into_iter().map(|(_, row)| row).collect())
    }

    pub(crate) fn race_event(&mut self, g: &Game<'_>, menu: &mut Menu, row: usize) -> Result<()> {
        // a sala muda com a página aberta: vale o que está escrito na linha, e não a posição dela
        let label = menu.page().and_then(|p| p.rows.get(row)).map(|r| r.label.clone()).unwrap_or_default();
        let act = self.race_rows().into_iter().find(|(_, r)| r.label == label).map_or(Do::Nothing, |(a, _)| a);
        match act {
            Do::Call => match waypoint(g) {
                Some((x, y)) => {
                    self.plus.race_n = self.plus.race_n.wrapping_add(1).max(1);
                    self.plus.race = Some(Race { id: self.plus.race_n, of: self.seat, to: [x, y], start: 0, shown: 0, ms: 0 });
                    say(g, t("Race called: when everyone is in, choose Start!"));
                }
                None => say(g, t("Mark a waypoint on the map first")),
            },
            Do::Join(i) => {
                if let Some((_, s)) = self.calls().into_iter().find(|(k, _)| *k == i) {
                    g.set_waypoint(Vec3::new(s.race_to[0], s.race_to[1], 0.0))?;
                    self.plus.race = Some(Race { id: s.race_id, of: i, to: s.race_to, start: 0, shown: 0, ms: 0 });
                    say(g, t("You're in the race: wait for the countdown"));
                }
            }
            Do::Start => {
                if let Some(r) = self.plus.race.as_mut() {
                    r.start = g.now_ms() + COUNTDOWN_MS;
                }
                menu.close();
                return Ok(());
            }
            Do::Leave => {
                self.plus.race = None;
                say(g, t("You left the race"));
            }
            Do::Nothing => {}
        }
        if let Some(cur) = menu.page_mut() {
            *cur = self.race_page(g);
        }
        Ok(())
    }

    fn send(&mut self, kind: u8, text: &str) {
        let p = &mut self.plus;
        p.msg_seq = p.msg_seq.wrapping_add(1);
        p.msg_kind = kind;
        p.msg = text.to_string();
    }
}

#[derive(Clone, Copy)]
enum Do {
    Call,
    Join(usize),
    Start,
    Leave,
    Nothing,
}

impl Race {
    /// Se o dono do estado está nesta corrida.
    fn has(&self, s: &State) -> bool {
        s.race_phase != 0 && s.race_id == self.id && s.race_of as usize == self.of
    }
}

// ---- mensagens

pub(crate) fn messages_page() -> Page {
    let mut rows = alloc::vec![Row::action(t("Write a message")).description(t("Up to 40 letters. Enter sends it."))];
    rows.extend(ready_messages().iter().map(|m| Row::action(*m)));
    page(COOP_MSG, "Messages", rows)
}

pub(crate) fn message_event(g: &Game<'_>, menu: &mut Menu, coop: &CoopRef, row: usize) -> Result<()> {
    if row > 0 {
        coop.borrow_mut().send(row as u8, "");
        say(g, t("Message sent"));
        return Ok(());
    }
    menu.close();
    let coop = coop.clone();
    g.ask_text(&i18n::title("Write a message"), "", move |g, text| {
        if let Some(text) = text.filter(|x| !x.trim().is_empty()) {
            coop.borrow_mut().send(0, text.trim());
            say(g, t("Message sent"));
        }
        Ok(())
    })
}
