//! As funções auxiliares do trainer de exemplo do Z-ROX (GPL-3.0), que o LDR Menu reaproveita: inspecionar,
//! olhar, criar veículo, roupas e personagens, noclip. Os textos que aparecem na tela passam pela tradução.

use super::*;

/// "What am I looking at": what lies straight ahead of the player, up to 60 m, shown on screen.
pub(crate) fn look(g: &Game<'_>) -> Result<()> {
    let me = g.player()?;
    let eye = me.position()? + zrox::Vec3::new(0.0, 0.0, 0.6);
    let ahead = me.ahead(60.0)? + zrox::Vec3::new(0.0, 0.0, 0.6);
    let text = match g.raycast(eye, ahead, zrox::query::Hits::EVERYTHING, Some(&me.entity()))? {
        None => String::from(t("Nothing ahead")),
        Some(hit) => {
            let d = hit.position.distance(eye);
            match hit.entity {
                Some(e) => tf("{} {} at {} m", &[&alloc::format!("{:?}", e.kind()), &e.model()?, &alloc::format!("{d:.1}")]),
                None => tf("The world (ground or a building) at {} m", &[&alloc::format!("{d:.1}")]),
            }
        }
    };
    zrox::log!("look: {text}");
    g.notify(&text)
}

/// Logs what is around the player: pool use, and the nearest people, vehicles and objects with
/// their model, distance, speed and health. Shows the nearest vehicle on screen.
pub(crate) fn inspect(g: &Game<'_>) -> Result<()> {
    for s in g.pool_stats() {
        zrox::log!("inspect: {:?} pool {}/{}", s.kind, s.count, s.capacity);
    }
    let here = g.player()?.position()?;
    let line = |e: &Entity<'_>| -> Result<alloc::string::String> {
        let (hp, max) = e.health().unwrap_or((0.0, 0.0));
        Ok(alloc::format!(
            "{:?} {} at {:.1} m, {:.1} m/s, health {hp:.0}/{max:.0}",
            e.kind(),
            e.model()?,
            e.position()?.distance(here),
            e.speed().unwrap_or(0.0),
        ))
    };
    for p in g.nearby_peds(INSPECT_RADIUS_M)?.iter().take(INSPECT_EACH) {
        zrox::log!("inspect: {}", line(p)?);
    }
    for v in g.nearby_vehicles(INSPECT_RADIUS_M)?.iter().take(INSPECT_EACH) {
        zrox::log!("inspect: {}", line(v)?);
    }
    for o in g.nearby_objects(INSPECT_RADIUS_M)?.iter().take(INSPECT_EACH) {
        zrox::log!("inspect: {}{}", line(o)?, if o.is_pickup()? { " (pickup)" } else { "" });
    }
    match g.closest_vehicle(INSPECT_RADIUS_M) {
        Ok(v) => g.notify(&line(&v)?),
        Err(Error::NotFound) => g.notify(t("No vehicle nearby")),
        Err(e) => Err(e),
    }
}

/// Quando o último veículo foi criado (`Game::now_ms`), para não criar vários com a tecla segurada.
static LAST_SPAWN_MS: core::sync::atomic::AtomicU64 = core::sync::atomic::AtomicU64::new(0);

/// Spawns `model` ahead of the player and seats them in it. A model that isn't in memory yet makes
/// `spawn_vehicle` request it and return `ModelStreaming`, which makes Z-ROX run the action (or
/// timer step) again until the model is in.
/// Cria o veículo e põe o jogador nele. Volta o veículo criado (None se o pedido foi ignorado por vir repetido).
pub(crate) fn spawn(g: &Game<'_>, model: Model) -> Result<Option<zrox::ScriptHandle>> {
    let me = g.player()?;
    // Dentro de um veículo o jogo recusava ("already in a vehicle"): o novo aparece mais à frente, longe do atual,
    // e o jogador passa para ele (o de antes fica parado onde estava).
    let inside = me.vehicle()?.is_some();
    // Um veículo por vez: com a tecla segurada (F5 ou Enter repetem sozinhos) ou cliques seguidos, o pedido chegava
    // várias vezes antes de o jogo marcar o jogador dentro do primeiro, e saíam vários carros um dentro do outro
    // (relato do Discord, 02/12). Um segundo pedido em menos de 1,5 s é ignorado.
    let now = g.now_ms();
    let last = LAST_SPAWN_MS.load(core::sync::atomic::Ordering::Relaxed);
    if last != 0 && now.saturating_sub(last) < 1500 {
        return Ok(None);
    }
    // Pool de veículos quase cheio: criar mais um ali era o que mais derrubava o jogo depois de muitos carros
    // criados ("Criar veículo" é a última opção antes de 25 quedas no painel). Recusa com aviso, sem tentar.
    if let Some(p) = g.pool_stats().into_iter().find(|p| p.kind == zrox::EntityKind::Vehicle) {
        if p.capacity > 0 && p.count + POOL_SPARE >= p.capacity {
            zrox::log!("lrafa: veiculo recusado: pool {}/{}", p.count, p.capacity);
            say(g, t("Too many vehicles around: drive away a little and try again"));
            return Ok(None);
        }
    }
    let Some(at) = spawn_spot(g, &me, inside)? else {
        say(g, t("No room ahead for a vehicle: turn to an open space"));
        return Ok(None);
    };
    // o chão de onde o carro vai nascer precisa estar carregado, senão ele cai pelo mapa
    let _ = g.request_collision_at(at);
    // um modelo que já derrubou o jogo ao ser criado não é criado de novo (novos.rs)
    if crate::novos::is_bad_model(g, model) {
        zrox::log!("lrafa: veiculo recusado: derrubou o jogo antes {:016x}", model.hash());
        say(g, t("This vehicle crashed the game last time: it's blocked (Settings to allow it again)"));
        return Ok(None);
    }
    crate::novos::trying_model(g, model);
    let car = g.spawn_vehicle(model, at, me.heading()?);
    crate::novos::tried_model(g, model, car.is_ok());
    let car = car?;
    // Só conta depois de criado: com o modelo ainda carregando, o spawn_vehicle volta ModelStreaming e o Z-ROX chama
    // de novo daqui a pouco; marcado antes, essa nova chamada caía no "pedido repetido" e o carro não saía.
    LAST_SPAWN_MS.store(now, core::sync::atomic::Ordering::Relaxed);
    let h = car.handle()?;
    zrox::log!("lrafa: veiculo criado {:016x}", model.hash());
    // sem chave e destrancado daqui a 1 s e 4 s (novos.rs). Não na hora: o VISE viu o jogo cair com comandos num veículo
    // recém-criado, antes de o objeto de script dele existir.
    crate::novos::unlock_later(g, h);
    forget_old_cars(g, h);
    seat_when_ready(g, h);
    Ok(Some(h))
}

/// Vagas que ficam livres no pool de veículos: com menos que isso, o menu não cria outro.
const POOL_SPARE: usize = 8;
/// Quantos veículos criados pelo menu ficam no mundo; o mais antigo sai quando passa disso.
const KEEP_SPAWNED: usize = 3;
/// Os últimos veículos criados (handle de script, [u64; 2] cada); zero é vaga vazia.
static SPAWNED: [core::sync::atomic::AtomicU64; KEEP_SPAWNED * 2] = [const { core::sync::atomic::AtomicU64::new(0) }; KEEP_SPAWNED * 2];
static SPAWNED_NEXT: core::sync::atomic::AtomicUsize = core::sync::atomic::AtomicUsize::new(0);

/// Onde o veículo novo nasce: à frente do jogador (mais longe se ele está num veículo), mas antes da parede ou do
/// carro que estiver no caminho. Antes ele nascia dentro do que estivesse ali, e o jogo travava ao montar a física.
/// `None` quando não há espaço (parede colada na frente).
fn spawn_spot(g: &Game<'_>, me: &zrox::Player<'_>, inside: bool) -> Result<Option<Vec3>> {
    let want = if inside { SPAWN_DISTANCE_M * 2.0 } else { SPAWN_DISTANCE_M };
    let up = Vec3::new(0.0, 0.0, 0.8);
    let from = me.position()? + up;
    // um pouco além de onde o carro fica, para caber o comprimento dele
    let to = me.ahead(want + 2.5)? + up;
    let ignore = match me.vehicle()? {
        Some(v) => v.entity(),
        None => me.entity(),
    };
    let free = match g.raycast(from, to, zrox::query::Hits::MAP | zrox::query::Hits::VEHICLES | zrox::query::Hits::OBJECTS, Some(&ignore)) {
        Ok(Some(hit)) => hit.position.distance(from) - 2.5,
        // sem resultado (colisão ainda não carregada ou nenhuma probe livre): segue como antes
        _ => want,
    };
    if free < MIN_SPAWN_M {
        zrox::log!("lrafa: veiculo recusado: obstaculo a {:.1} m", free + 2.5);
        return Ok(None);
    }
    me.ahead(free.min(want)).map(Some)
}

/// Mais perto que isso do jogador o carro novo encostaria nele.
const MIN_SPAWN_M: f32 = 3.0;

/// Guarda `h` entre os veículos criados e tira do mundo o mais antigo, quando já são mais de [`KEEP_SPAWNED`].
/// Um veículo com o jogador dentro, ou que o jogo não deixa remover, fica onde está.
fn forget_old_cars(g: &Game<'_>, h: zrox::ScriptHandle) {
    use core::sync::atomic::Ordering::Relaxed;
    let i = SPAWNED_NEXT.fetch_add(1, Relaxed) % KEEP_SPAWNED;
    let old = zrox::ScriptHandle([SPAWNED[i * 2].load(Relaxed), SPAWNED[i * 2 + 1].load(Relaxed)]);
    SPAWNED[i * 2].store(h.0[0], Relaxed);
    SPAWNED[i * 2 + 1].store(h.0[1], Relaxed);
    if old.0 == [0, 0] || old == h {
        return;
    }
    let Some(car) = g.vehicle_from_handle(old) else { return };
    let mine = match g.player() {
        Ok(me) => matches!(me.vehicle(), Ok(Some(v)) if v.entity() == car.entity()),
        Err(_) => false,
    };
    if mine {
        return;
    }
    match car.entity().delete() {
        Ok(()) => zrox::log!("lrafa: veiculo antigo criado pelo menu removido"),
        Err(e) => zrox::log!("lrafa: veiculo antigo fica: {e}"),
    }
}

/// Até quanto tempo esperar o jogo montar o veículo novo no mundo, antes de desistir de sentar o jogador nele.
const SEAT_WAIT_MS: u64 = 6000;
/// Depois de pronto, mais este tempo, para o Z-ROX pôr o veículo no mundo e acordar a física dele.
const SEAT_SETTLE_MS: u64 = 250;

/// Põe o jogador no veículo recém-criado, mas só quando o jogo terminou de montá-lo no mundo.
///
/// Antes o jogador era sentado no mesmo instante em que o veículo era criado. Nesse momento o veículo ainda não tem a
/// física ligada nem está no mundo (o Z-ROX só o põe lá alguns quadros depois); sentar alguém nele, ou trocar de um
/// carro para ele, era o "criar carro crasha ou trava o jogo" (relatos de 08/12). Agora espera o veículo ficar pronto;
/// dentro de outro veículo, o jogador sai dele primeiro e entra no novo um instante depois.
fn seat_when_ready(g: &Game<'_>, h: zrox::ScriptHandle) {
    let mut ready_at = 0u64;
    g.when(
        SEAT_WAIT_MS,
        move |g| {
            let Some(v) = g.vehicle_from_handle(h) else { return true };
            if !v.is_ready() {
                return false;
            }
            let now = g.now_ms();
            if ready_at == 0 {
                ready_at = now;
            }
            now.saturating_sub(ready_at) >= SEAT_SETTLE_MS
        },
        move |g, ok| {
            let Some(car) = g.vehicle_from_handle(h) else {
                zrox::log!("lrafa: veiculo sumiu antes de o jogador entrar");
                return Ok(());
            };
            if !ok {
                zrox::log!("lrafa: veiculo nao ficou pronto em {} ms: jogador fica fora", SEAT_WAIT_MS);
                say(g, t("The vehicle is next to you: get in"));
                return Ok(());
            }
            let me = g.player()?;
            if me.vehicle()?.is_some() {
                // de um veículo direto para outro, o jogo deixava o personagem preso entre os dois: sai primeiro
                let _ = me.leave_any_vehicle(0, true);
                g.after(SEAT_SETTLE_MS, move |g| {
                    if let Some(car) = g.vehicle_from_handle(h) {
                        seat_player(g, &car);
                    }
                    Ok(())
                });
                return Ok(());
            }
            seat_player(g, &car);
            Ok(())
        },
    );
}

/// Senta o jogador no veículo (moto e bicicleta pela animação do jogo); um erro aparece na tela.
fn seat_player(g: &Game<'_>, car: &zrox::Vehicle<'_>) {
    let r = (|| -> Result<()> {
        let me = g.player()?;
        // Moto ou bicicleta: sentar direto no banco deixava o personagem preso em pé ao lado dela, sem
        // conseguir fazer mais nada (relato do Discord, 02/12: a moto Alvino). Nelas ele monta pela animação
        // do próprio jogo; os outros veículos continuam com o jogador sentado na hora.
        if car.wheel_count().unwrap_or(4) <= 2 {
            let _ = me.clear_tasks();
            me.enter_vehicle(car, zrox::Seat::Driver, zrox::Gait::Run, Some(8000))?;
            zrox::log!("lrafa: moto criada, montando pela animação");
            return Ok(());
        }
        me.enter(car)?;
        zrox::log!("lrafa: jogador no veiculo novo");
        Ok(())
    })();
    if let Err(e) = r {
        zrox::log!("lrafa: erro: entrar no veiculo novo: {e}");
        say(g, &error_text(&e));
    }
}


pub(crate) fn outfit_key(model: Model) -> String {
    alloc::format!("outfit.{:016x}", model.hash())
}

pub(crate) fn item_list(items: &[zrox::appearance::Item]) -> String {
    items.iter().map(|i| alloc::format!("{:08x}:{}", i.hash, i.variant)).collect::<Vec<_>>().join(",")
}

/// Saves what `ped` wears as `model`'s outfit, when it wears something and that is new.
pub(crate) fn remember_outfit(g: &Game<'_>, name: &str, model: Model, ped: &zrox::Ped<'_>) -> Result<()> {
    let o = zrox::appearance::Outfit::of(g, ped)?;
    let items = o.items(g);
    o.release(g);
    if items.is_empty() {
        return Ok(());
    }
    let list = item_list(&items);
    let key = outfit_key(model);
    if g.store().get(&key).as_deref() != Some(list.as_str()) {
        g.store().set(&key, &list)?;
        zrox::log!("outfit: remembered {name} ({} items)", items.len());
    }
    Ok(())
}

/// Looks at the player (unless playing as someone else) and the peds around for the story
/// characters, and remembers their outfits.
pub(crate) fn learn_outfits(g: &Game<'_>) -> Result<()> {
    if !g.player_model_changed() {
        let me = g.player()?;
        if let Ok(model) = me.model() {
            if let Some(&(name, _)) = CHARACTERS.iter().find(|(_, m)| *m == model) {
                let _ = remember_outfit(g, name, model, &me);
            }
        }
    }
    for ped in g.nearby_peds(150.0)? {
        let Ok(model) = ped.model() else { continue };
        if let Some(&(name, _)) = CHARACTERS.iter().find(|(_, m)| *m == model) {
            let _ = remember_outfit(g, name, model, &ped);
        }
    }
    Ok(())
}

/// An outfit list as saved (`hash:variant,...`), as a new outfit.
pub(crate) fn outfit_from_list(g: &Game<'_>, list: &str) -> Option<zrox::appearance::Outfit> {
    if list.is_empty() {
        return None;
    }
    let o = zrox::appearance::Outfit::new(g).ok()?;
    for part in list.split(',') {
        let (h, v) = part.split_once(':')?;
        let item = zrox::appearance::Item { hash: u32::from_str_radix(h, 16).ok()?, variant: v.parse().ok()? };
        if o.add(g, item).is_err() {
            o.release(g);
            return None;
        }
    }
    Some(o)
}

/// Dresses a character the player just switched to, when it wears nothing of its own, in the
/// outfit remembered for it.
pub(crate) fn dress_switched(g: &Game<'_>, name: &'static str, model: Model) -> Result<()> {
    let list = g.store().get(&outfit_key(model));
    if list.is_none() {
        say(g, &tf("{} has no outfit yet: get near {} once and the menu remembers it", &[&name, &name]));
        return Ok(());
    }
    dress(g, name, list, false)
}


/// Saves the closest person: model and everything they wear. Returns the new entry's name and how
/// many items it holds.
pub(crate) fn save_nearest_person(g: &Game<'_>) -> Result<(String, usize)> {
    let peds = g.nearby_peds(15.0)?;
    let Some(ped) = peds.first() else {
        say(g, t("Nobody within 15 m"));
        return Err(Error::NotFound);
    };
    let model = ped.model()?;
    let o = zrox::appearance::Outfit::of(g, ped)?;
    let items = o.items(g);
    o.release(g);
    let n = g.store().get("people").and_then(|v| v.parse::<usize>().ok()).unwrap_or(0) + 1;
    g.store().set(&alloc::format!("person.{n}"), alloc::format!("{:016x}|{}", model.hash(), item_list(&items)))?;
    g.store().set("people", n)?;
    zrox::log!("person {n}: saved model {:016x} with {} items", model.hash(), items.len());
    Ok((tf("Person {}", &[&n]), items.len()))
}

/// Saved person `n`: model and outfit list.
pub(crate) fn saved_person(g: &Game<'_>, n: usize) -> Option<(Model, String)> {
    let v = g.store().get(&alloc::format!("person.{n}"))?;
    let (m, list) = v.split_once('|')?;
    Some((Model::from_hash(u64::from_str_radix(m, 16).ok()?), list.into()))
}

/// Dresses the player in `list` (an outfit as saved): when they wear nothing of their own, or
/// always with `force` (a saved person's exact look).
pub(crate) fn dress(g: &Game<'_>, name: &str, list: Option<String>, force: bool) -> Result<()> {
    let name: String = name.into();
    let me = g.player()?;
    let own = match zrox::appearance::Outfit::of(g, &*me) {
        Ok(o) => {
            let items = o.items(g);
            o.release(g);
            items.len()
        }
        Err(_) => 0,
    };
    zrox::log!("character {name}: wears {own} item(s) of its own");
    if own > 0 && !force {
        return Ok(());
    }
    let Some(outfit) = list.as_deref().and_then(|l| outfit_from_list(g, l)) else {
        return Ok(());
    };
    let who = name.clone();
    let r = outfit.apply(g, &*me, move |g, r| {
        let name = who;
        match &r {
            Ok(()) => zrox::log!("character {name}: dressed in {name}'s outfit"),
            Err(e) => zrox::log!("character {name}: dressing failed: {e}"),
        }
        outfit.release(g);
        Ok(())
    });
    if let Err(e) = r {
        zrox::log!("character {name}: dressing failed: {e}");
        outfit.release(g);
    }
    Ok(())
}

/// One noclip move: the player flies where the gameplay camera looks, by the left stick, through
/// anything, with gravity cancelled.
pub(crate) fn noclip_step(g: &Game<'_>, last: &mut u64) -> Result<()> {
    use zrox::controls;
    let now = g.now_ms();
    let dt = (now.saturating_sub(*last) as f32 / 1000.0).min(0.25);
    *last = now;
    let me = g.player()?;
    let fwd = zrox::look_direction(g.gameplay_camera().rotation);
    let flat = Vec3::new(fwd.x, fwd.y, 0.0).length().max(1e-3);
    let right = Vec3::new(fwd.y / flat, -fwd.x / flat, 0.0);
    let ahead = -controls::value(g, controls::MOVE_UD);
    let side = controls::value(g, controls::MOVE_LR);
    let mut dir = fwd * ahead + right * side;
    if controls::pressed(g, controls::JUMP) {
        dir = dir + Vec3::new(0.0, 0.0, 1.0);
    }
    if controls::pressed(g, controls::DUCK) {
        dir = dir + Vec3::new(0.0, 0.0, -1.0);
    }
    let speed = if controls::pressed(g, controls::SPRINT) { NOCLIP_FAST } else { NOCLIP_SPEED };
    let pos = me.position()?;
    me.set_position(pos + dir * (speed * dt))?;
    let _ = me.set_velocity(Vec3::new(0.0, 0.0, 0.0));
    let _ = me.set_heading(zrox::heading_of(fwd));
    Ok(())
}

/// Unnamed parts the player marked as clothing ("Remember as clothing").
pub(crate) fn learned_clothing(g: &Game<'_>) -> Vec<u32> {
    g.store()
        .get("clothing")
        .map(|v| v.split(',').filter_map(|h| u32::from_str_radix(h.trim(), 16).ok()).collect())
        .unwrap_or_default()
}

/// The item kind of hairstyles (and the like): an item definition with a name, but not clothing.
pub(crate) const ITEM_KIND_HAIR: u32 = 0xB9B4_0A57;

/// The clothing the ped wears: the worn items the game defines as items (with a name), except
/// hair. Head and body are worn items too but aren't item definitions, so they're left out.
pub(crate) fn worn_clothes(g: &Game<'_>, ped: &zrox::Ped<'_>) -> Result<Vec<(u32, String)>> {
    let o = zrox::appearance::Outfit::of(g, ped)?;
    let items = o.items(g);
    o.release(g);
    let learned = learned_clothing(g);
    Ok(items
        .into_iter()
        .filter_map(|i| {
            if let Some(&(_, name)) = KNOWN_CLOTHING.iter().find(|(h, _)| *h == i.hash) {
                return Some((i.hash, t(name).into()));
            }
            if learned.contains(&i.hash) {
                return Some((i.hash, tf("Clothing {}", &[&alloc::format!("{:08x}", i.hash)])));
            }
            let info = g.item_info(zrox::Item::from_hash(i.hash))?;
            if info.is_weapon || info.kind == ITEM_KIND_HAIR {
                return None;
            }
            Some((i.hash, info.name.unwrap_or_else(|| tf("Item {}", &[&alloc::format!("{:08x}", i.hash)]))))
        })
        .collect())
}


/// The `vehicle` setting.
pub(crate) enum Choice {
    Hash(Model),
    Name(String),
}

/// The model of the nearest vehicle, or the first vehicle-cheat model this build knows when none
/// is near.
/// A 64-bit model hash, as `0x...` or decimal.
pub(crate) fn parse_hash(v: &str) -> Option<Model> {
    let v = v.trim();
    match v.strip_prefix("0x").or_else(|| v.strip_prefix("0X")) {
        Some(hex) => u64::from_str_radix(&hex.replace('_', ""), 16).ok(),
        None => v.parse::<u64>().ok(),
    }
    .map(Model::from_hash)
}

pub(crate) fn nearest_vehicle_model(g: &Game<'_>) -> Result<Model> {
    match g.nearest_vehicle(COPY_RADIUS_M) {
        Ok(v) => v.model(),
        Err(Error::NotFound) => vehicle::CHEAT_TABLE
            .into_iter()
            .find(|&m| g.request_model(m).is_ok())
            .ok_or(Error::NotFound),
        Err(e) => Err(e),
    }
}
