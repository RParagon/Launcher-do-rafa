//! O co-op, a parte que não depende do jogo (os testes rodam no PC, em i18n-teste): o pacote que cada jogador manda, a
//! memória que o launcher e o mod dividem, e a conta de para onde mover o boneco do amigo.
//!
//! O pacote vem de outra pessoa pela internet: [`State::decode`] só devolve números finitos, dentro do mapa e com os
//! tetos de velocidade e de itens aplicados. Modelos, armas e roupas são conferidos no jogo antes de usar.

/// Pacote de estado, em bytes. O servidor (servidor-online/coop.py, TAMANHO) e o launcher (Coop.cs, StateSize) só o
/// repassam: mudar aqui é mudar lá, e subir [`MAGIC`].
pub const STATE_SIZE: usize = 576;
const MAGIC: u32 = 0x314F_434C; // "LCO1"
pub const MAX_ITEMS: usize = 32;
pub const MAX_PLAYERS: usize = 4;
/// Peças de visual do veículo que cabem no pacote (um carro com mais vai sem elas).
pub const MAX_PARTS: usize = 24;
/// O texto de uma mensagem, em bytes (UTF-8).
pub const MSG_LEN: usize = 64;
/// Em `car_of`: o veículo é de quem manda o pacote.
pub const OWN_CAR: u8 = 255;

pub const IN_VEHICLE: u32 = 1;
pub const DEAD: u32 = 2;
/// "Dano entre amigos" ligado: só vale entre duas pessoas que ligaram.
pub const PVP: u32 = 4;
/// `way` tem o marcador do mapa.
pub const HAS_WAY: u32 = 8;
pub const JUMPING: u32 = 16;
pub const CLIMBING: u32 = 32;

/// `race_phase`: quem chamou a corrida espera gente, ou já deu a largada; quem entrou nela.
pub const RACE_CALL: u8 = 1;
pub const RACE_GO: u8 = 2;
pub const RACE_IN: u8 = 3;

type V3 = [f32; 3];

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct State {
    pub flags: u32,
    /// O relógio de quem manda (ms), para saber quão velho é o pacote em relação ao anterior.
    pub time: u32,
    /// Posição e velocidade: as do veículo, para quem está num; senão, as da pessoa.
    pub pos: V3,
    pub vel: V3,
    pub heading: f32,
    pub model: u64,
    pub car: u64,
    /// 0 = mãos vazias.
    pub weapon: u32,
    pub tint: Option<(u8, u8, u8)>,
    /// O banco, como nos scripts do jogo: -1 = motorista.
    pub seat: i8,
    /// De quem é o veículo em que a pessoa está: o lugar (0 a 3) do amigo, ou [`OWN_CAR`].
    pub car_of: u8,
    pub hour: u8,
    pub minute: u8,
    pub weather: u32,
    pub n_items: usize,
    /// A roupa: (item, variante).
    pub items: [(u32, u32); MAX_ITEMS],
    /// Vida em porcentagem e estrelas de procurado.
    pub health: u8,
    pub wanted: u8,
    pub way: [f32; 2],
    /// Quanto dano esta pessoa já causou a cada lugar da sala (dá a volta; o que conta é a diferença).
    pub dealt: [u16; MAX_PLAYERS],
    /// A última mensagem: o número muda a cada uma. `msg_kind` 0 = a de `msg`; senão, uma das prontas.
    pub msg_seq: u8,
    pub msg_kind: u8,
    pub msg: [u8; MSG_LEN],
    /// A corrida em que está (0 = nenhuma): o número e o lugar de quem chamou, para onde, e o tempo de chegada (0 = correndo).
    pub race_id: u8,
    pub race_phase: u8,
    pub race_of: u8,
    pub race_to: [f32; 2],
    pub race_ms: u32,
    pub n_parts: usize,
    pub parts: [u32; MAX_PARTS],
    /// Quantos tiros já deu (dá a volta) e onde o último bateu.
    pub shots: u8,
    pub aim: V3,
}

impl Default for State {
    fn default() -> Self {
        State {
            flags: 0,
            time: 0,
            pos: [0.0; 3],
            vel: [0.0; 3],
            heading: 0.0,
            model: 0,
            car: 0,
            weapon: 0,
            tint: None,
            seat: -1,
            car_of: OWN_CAR,
            hour: 0,
            minute: 0,
            weather: 0,
            n_items: 0,
            items: [(0, 0); MAX_ITEMS],
            health: 100,
            wanted: 0,
            way: [0.0; 2],
            dealt: [0; MAX_PLAYERS],
            msg_seq: 0,
            msg_kind: 0,
            msg: [0; MSG_LEN],
            race_id: 0,
            race_phase: 0,
            race_of: 0,
            race_to: [0.0; 2],
            race_ms: 0,
            n_parts: 0,
            parts: [0; MAX_PARTS],
            shots: 0,
            aim: [0.0; 3],
        }
    }
}

fn put(b: &mut [u8], at: usize, v: &[u8]) {
    b[at..at + v.len()].copy_from_slice(v);
}

fn u32_at(b: &[u8], at: usize) -> u32 {
    u32::from_le_bytes([b[at], b[at + 1], b[at + 2], b[at + 3]])
}

fn u64_at(b: &[u8], at: usize) -> u64 {
    u32_at(b, at) as u64 | (u32_at(b, at + 4) as u64) << 32
}

fn f32_at(b: &[u8], at: usize) -> f32 {
    f32::from_bits(u32_at(b, at))
}

fn v3_at(b: &[u8], at: usize) -> V3 {
    [f32_at(b, at), f32_at(b, at + 4), f32_at(b, at + 8)]
}

/// O mapa cabe com folga nisto (metros).
pub const MAP_XY: f32 = 20_000.0;
const MAP_Z: f32 = 6_000.0;
/// Mais rápido que qualquer avião do jogo (m/s, em cada eixo).
const MAX_SPEED: f32 = 200.0;

impl State {
    pub fn encode(&self) -> [u8; STATE_SIZE] {
        let mut b = [0u8; STATE_SIZE];
        put(&mut b, 0, &MAGIC.to_le_bytes());
        put(&mut b, 4, &self.flags.to_le_bytes());
        put(&mut b, 8, &self.time.to_le_bytes());
        for i in 0..3 {
            put(&mut b, 12 + i * 4, &self.pos[i].to_le_bytes());
            put(&mut b, 24 + i * 4, &self.vel[i].to_le_bytes());
        }
        put(&mut b, 36, &self.heading.to_le_bytes());
        put(&mut b, 40, &self.model.to_le_bytes());
        put(&mut b, 48, &self.car.to_le_bytes());
        put(&mut b, 56, &self.weapon.to_le_bytes());
        if let Some((r, g, bl)) = self.tint {
            put(&mut b, 60, &[r, g, bl, 1]);
        }
        put(&mut b, 64, &[self.seat as u8, self.car_of, self.hour, self.minute]);
        put(&mut b, 68, &self.weather.to_le_bytes());
        let n = self.n_items.min(MAX_ITEMS);
        put(&mut b, 72, &(n as u32).to_le_bytes());
        for (i, (item, variant)) in self.items[..n].iter().enumerate() {
            put(&mut b, 80 + i * 8, &item.to_le_bytes());
            put(&mut b, 84 + i * 8, &variant.to_le_bytes());
        }
        let parts = self.n_parts.min(MAX_PARTS);
        put(&mut b, 336, &[self.health, self.wanted, self.msg_seq, self.msg_kind]);
        put(&mut b, 340, &[self.race_id, self.race_phase, self.race_of, parts as u8]);
        for i in 0..2 {
            put(&mut b, 344 + i * 4, &self.way[i].to_le_bytes());
            put(&mut b, 352 + i * 4, &self.race_to[i].to_le_bytes());
        }
        put(&mut b, 360, &self.race_ms.to_le_bytes());
        for (i, d) in self.dealt.iter().enumerate() {
            put(&mut b, 364 + i * 2, &d.to_le_bytes());
        }
        put(&mut b, 372, &self.msg);
        for (i, p) in self.parts[..parts].iter().enumerate() {
            put(&mut b, 436 + i * 4, &p.to_le_bytes());
        }
        // 533 a 535 e de 548 em diante: livres
        b[532] = self.shots;
        for i in 0..3 {
            put(&mut b, 536 + i * 4, &self.aim[i].to_le_bytes());
        }
        b
    }

    /// O estado do pacote, ou `None` se ele não é desta versão ou tem um número que não faz sentido.
    pub fn decode(b: &[u8]) -> Option<State> {
        if b.len() != STATE_SIZE || u32_at(b, 0) != MAGIC {
            return None;
        }
        let (pos, mut vel, heading) = (v3_at(b, 12), v3_at(b, 24), f32_at(b, 36));
        if !pos.iter().chain(&vel).all(|v| v.is_finite()) || !heading.is_finite() || heading.abs() > 7.0 {
            return None;
        }
        if pos[0].abs() > MAP_XY || pos[1].abs() > MAP_XY || pos[2].abs() > MAP_Z {
            return None;
        }
        for v in &mut vel {
            *v = v.clamp(-MAX_SPEED, MAX_SPEED);
        }
        let n = u32_at(b, 72) as usize;
        let (seat, car_of, hour, minute) = (b[64] as i8, b[65], b[66], b[67]);
        if n > MAX_ITEMS || !(-1..=14).contains(&seat) || (car_of != OWN_CAR && car_of as usize >= MAX_PLAYERS) || hour > 23 || minute > 59 {
            return None;
        }
        let mut items = [(0, 0); MAX_ITEMS];
        for (i, it) in items[..n].iter_mut().enumerate() {
            *it = (u32_at(b, 80 + i * 8), u32_at(b, 84 + i * 8));
        }
        let (way, race_to) = ([f32_at(b, 344), f32_at(b, 348)], [f32_at(b, 352), f32_at(b, 356)]);
        let parts_n = b[343] as usize;
        // NaN também não passa: a comparação com ele é falsa
        if !way.iter().chain(&race_to).all(|v| v.abs() <= MAP_XY) || parts_n > MAX_PARTS || b[336] > 100 || b[337] > 6 || b[341] > RACE_IN || b[342] as usize >= MAX_PLAYERS {
            return None;
        }
        let aim = v3_at(b, 536);
        if !(aim[0].abs() <= MAP_XY && aim[1].abs() <= MAP_XY && aim[2].abs() <= MAP_Z) {
            return None;
        }
        let mut parts = [0; MAX_PARTS];
        for (i, p) in parts[..parts_n].iter_mut().enumerate() {
            *p = u32_at(b, 436 + i * 4);
        }
        let mut msg = [0; MSG_LEN];
        msg.copy_from_slice(&b[372..372 + MSG_LEN]);
        Some(State {
            flags: u32_at(b, 4),
            time: u32_at(b, 8),
            pos,
            vel,
            heading,
            model: u64_at(b, 40),
            car: u64_at(b, 48),
            weapon: u32_at(b, 56),
            tint: (b[63] == 1).then_some((b[60], b[61], b[62])),
            seat,
            car_of,
            hour,
            minute,
            weather: u32_at(b, 68),
            n_items: n,
            items,
            health: b[336],
            wanted: b[337],
            way,
            dealt: core::array::from_fn(|i| u16::from_le_bytes([b[364 + i * 2], b[365 + i * 2]])),
            msg_seq: b[338],
            msg_kind: b[339],
            msg,
            race_id: b[340],
            race_phase: b[341],
            race_of: b[342],
            race_to,
            race_ms: u32_at(b, 360),
            n_parts: parts_n,
            parts,
            shots: b[532],
            aim,
        })
    }

    pub fn in_vehicle(&self) -> bool {
        self.flags & IN_VEHICLE != 0 && self.car != 0
    }

    pub fn outfit(&self) -> &[(u32, u32)] {
        &self.items[..self.n_items]
    }
}

// ---------------------------------------------------------------------------------------------------------------
// A memória dividida com o launcher (LauncherDoRafa/Coop.cs tem os mesmos números). Cada campo tem um dono só.

/// O nome do mapeamento que o launcher cria.
pub const SHARED_NAME: &str = "Local\\LauncherDoRafa-coop-1";
pub const SHARED_SIZE: usize = 4096;
pub const SHARED_MAGIC: u32 = 0x3143_444C; // "LDC1"

/// Do launcher.
pub const AT_MAGIC: usize = 0;
pub const AT_LAUNCHER_BEAT: usize = 4;
/// 0 = fora de sala; senão um número que muda a cada sala.
pub const AT_ROOM: usize = 8;
pub const AT_MY_SEAT: usize = 12;
pub const AT_HOST_SEAT: usize = 16;
pub const AT_CODE: usize = 24; // 8 bytes ASCII, zeros no fim
/// Do mod.
pub const AT_MOD_BEAT: usize = 64;
pub const AT_MINE_SEQ: usize = 68;
pub const AT_MINE: usize = 72;
/// Do launcher: um bloco por lugar da sala.
pub const AT_FRIENDS: usize = 1024;
pub const FRIEND_STRIDE: usize = 768;
/// Dentro do bloco: seq (ímpar = escrevendo), se tem alguém no lugar, quantos estados chegaram, o nome e o estado.
pub const FRIEND_SEQ: usize = 0;
pub const FRIEND_HERE: usize = 4;
pub const FRIEND_COUNT: usize = 8;
pub const FRIEND_NAME: usize = 16; // UTF-8, zeros no fim
pub const FRIEND_NAME_LEN: usize = 88;
pub const FRIEND_STATE: usize = 104;

// ---------------------------------------------------------------------------------------------------------------
// O movimento.

/// Onde o amigo deve estar agora: a última posição, mais o que ele andou desde então. Para de adivinhar em 0,4 s.
pub fn predict(pos: V3, vel: V3, age_ms: u64) -> V3 {
    let t = age_ms.min(400) as f32 / 1000.0;
    [pos[0] + vel[0] * t, pos[1] + vel[1] * t, pos[2] + vel[2] * t]
}

/// O relógio de um amigo visto daqui. A internet entrega uns pacotes mais atrasados que os outros; contar a idade a partir
/// da chegada faria o boneco ir e voltar a cada atraso. A idade sai do relógio de quem mandou, mais a menor demora vista.
#[derive(Clone, Copy, Debug, Default)]
pub struct Clock {
    /// Chegada daqui menos envio de lá, nos pacotes mais rápidos (ms, dando a volta em u32).
    lead: Option<u32>,
}

impl Clock {
    /// Chegou um pacote mandado em `sent` (relógio dele), agora em `now` (relógio daqui).
    pub fn arrived(&mut self, sent: u32, now: u64) {
        let d = (now as u32).wrapping_sub(sent);
        self.lead = Some(match self.lead {
            Some(old) => match d.wrapping_sub(old) as i32 {
                // mais rápido que todos, ou o relógio de um dos lados mudou (jogo recarregado, pausa): vale este
                diff if diff <= 0 || diff > 1_000 => d,
                // sobe devagar, para acompanhar uma conexão que ficou mais lenta
                diff => old.wrapping_add((diff as u32).div_ceil(100)),
            },
            None => d,
        });
    }

    /// Há quanto tempo (ms) o que foi mandado em `sent` era verdade.
    pub fn age(&self, sent: u32, now: u64) -> u64 {
        let d = (now as u32).wrapping_sub(sent);
        self.lead.map_or(0, |lead| (d.wrapping_sub(lead) as i32).max(0) as u64)
    }
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Fix {
    /// Perto: a velocidade que leva ao lugar certo sem pulo.
    Velocity(V3),
    /// Longe demais para corrigir andando: vai direto.
    Jump,
}

/// O veículo do amigo: até `jump` metros do lugar certo, corrige pela velocidade; mais longe, pula.
pub fn fix_vehicle(now: V3, want: V3, vel: V3, jump: f32) -> Fix {
    let e = [want[0] - now[0], want[1] - now[1], want[2] - now[2]];
    if e[0] * e[0] + e[1] * e[1] + e[2] * e[2] > jump * jump {
        return Fix::Jump;
    }
    let mut v = [0.0; 3];
    for i in 0..3 {
        v[i] = vel[i] + (e[i] * 3.0).clamp(-15.0, 15.0);
    }
    Fix::Velocity(v)
}

/// O dano a receber de um amigo: quanto o contador dele andou. Um salto grande é o jogo dele reaberto (o contador voltou a
/// zero), e não dano. Nunca passa de [`MAX_HIT`] de uma vez.
pub fn hit(before: u16, now: u16) -> u16 {
    match now.wrapping_sub(before) {
        d if d > 2_000 => 0,
        d => d.min(MAX_HIT),
    }
}
pub const MAX_HIT: u16 = 200;

/// Quantos tiros do amigo mostrar agora. Um salto grande é o jogo dele reaberto, ou pacotes que se perderam.
pub fn new_shots(before: u8, now: u8) -> u8 {
    match now.wrapping_sub(before) {
        d if d > 12 => 0,
        d => d.min(MAX_SHOTS),
    }
}
pub const MAX_SHOTS: u8 = 4;

/// Quantos tiros saíram entre duas leituras do pente da mesma arma. Cair de uma vez é recarregar, e não atirar.
pub fn fired(before: u32, now: u32) -> u8 {
    match before.saturating_sub(now) {
        d if d > MAX_SHOTS as u32 => 0,
        d => d as u8,
    }
}

/// A raiz de um número positivo (este arquivo não usa a libm, para os testes rodarem sem ela): três passos de Newton.
fn sqrt(x: f32) -> f32 {
    let mut r = f32::from_bits((x.to_bits() >> 1) + 0x1FBD_1DF5);
    for _ in 0..3 {
        r = 0.5 * (r + x / r);
    }
    r
}

/// De onde sai o tiro do boneco em `at`: `out` metros fora do corpo, na altura do peito, na direção do alvo. None = o alvo
/// está perto demais, ou longe demais para ser de um tiro de verdade.
pub fn muzzle(at: V3, aim: V3, out: f32) -> Option<V3> {
    let from = [at[0], at[1], at[2] + 0.6];
    let d = [aim[0] - from[0], aim[1] - from[1], aim[2] - from[2]];
    let len2 = d[0] * d[0] + d[1] * d[1] + d[2] * d[2];
    if len2 <= (out + 0.2) * (out + 0.2) || len2 > 400.0 * 400.0 {
        return None;
    }
    let k = out / sqrt(len2);
    Some([from[0] + d[0] * k, from[1] + d[1] * k, from[2] + d[2] * k])
}

/// Põe `text` em bytes, cortado numa letra inteira.
pub fn pack_text(text: &str) -> [u8; MSG_LEN] {
    let mut b = [0; MSG_LEN];
    let mut n = 0;
    for c in text.chars().filter(|c| !c.is_control()) {
        if n + c.len_utf8() > MSG_LEN {
            break;
        }
        n += c.encode_utf8(&mut b[n..]).len();
    }
    b
}

/// De `from` a `to` pelo lado mais curto, uma fração `k` do caminho (ângulos em radianos).
pub fn turn(from: f32, to: f32, k: f32) -> f32 {
    from + angle(to - from) * k
}

/// O ângulo entre -π e π.
pub fn angle(mut a: f32) -> f32 {
    use core::f32::consts::PI;
    // a entrada é a diferença de dois ângulos já limitados: poucas voltas
    while a > PI {
        a -= 2.0 * PI;
    }
    while a < -PI {
        a += 2.0 * PI;
    }
    a
}
