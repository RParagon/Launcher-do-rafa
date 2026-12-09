//! Teleporte > Lugares prontos > um bairro: os lugares de places_table.rs.

use alloc::string::ToString;
use alloc::vec::Vec;

use zrox::menu::{Event, Menu, Row};
use zrox::{Flow, Vec3};

use crate::places_table::{DISTRICTS, KINDS};
use crate::*;

const DISTRICT: u32 = 38;
/// O marcador novo leva um instante para valer: olha de novo de tanto em tanto, até desistir.
const MARK_CHECK_MS: u64 = 100;
const MARK_TRIES: u32 = 10;

/// As linhas dos bairros, no fim de Lugares prontos.
pub(crate) fn rows() -> Vec<Row> {
    DISTRICTS
        .iter()
        .map(|(name, list)| Row::submenu(t(name)).detail(list.len().to_string()).description(t("Places of the community map (map.gtadb.org, CC BY 4.0). The positions are approximate.")))
        .collect()
}

impl LRafaMenu {
    pub(crate) fn places_event(&mut self, g: &Game<'_>, menu: &mut Menu, event: &Event) -> Result<bool> {
        match *event {
            Event::Selected { page: TELEPORT_KNOWN, row } if row >= KNOWN_PLACES.len() => {
                let Some(&(name, list)) = DISTRICTS.get(row - KNOWN_PLACES.len()) else { return Ok(true) };
                self.district = row - KNOWN_PLACES.len();
                let rows = list
                    .iter()
                    .map(|&(place, kind, ..)| Row::action(place).detail(t(KINDS[kind as usize])).description(t("Marks it on your map and takes you there.")))
                    .collect();
                menu.push(page(DISTRICT, name, rows));
            }
            Event::Selected { page: DISTRICT, row } => {
                let Some(&(_, _, x, y)) = DISTRICTS.get(self.district).and_then(|(_, list)| list.get(row)) else { return Ok(true) };
                // a lista não tem a altura: vai pelo marcador, que espera o chão carregar
                g.set_waypoint(Vec3::new(x, y, 0.0))?;
                let sh = self.shared.clone();
                let mut tries = 0;
                g.every(MARK_CHECK_MS, move |g| {
                    tries += 1;
                    if g.waypoint().is_some_and(|(a, b)| (a - x).abs() < 2.0 && (b - y).abs() < 2.0) {
                        if let Err(e) = teleport_waypoint(g, &sh) {
                            say(g, &error_text(&e));
                        }
                        return Ok(Flow::Stop);
                    }
                    Ok(if tries < MARK_TRIES { Flow::Continue } else { Flow::Stop })
                });
            }
            _ => return Ok(false),
        }
        Ok(true)
    }
}
