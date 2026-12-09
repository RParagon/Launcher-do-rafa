//! Testes das traduções do LDR Menu (o i18n.rs do mod, compilado no PC):
//! cargo test --target x86_64-unknown-linux-gnu (ou o alvo do seu PC).
#![no_std]
extern crate alloc;

#[path = "../../src/i18n.rs"]
pub mod i18n;

#[path = "../../src/coop_proto.rs"]
pub mod coop_proto;

#[cfg(test)]
mod coop_testes {
    use super::coop_proto::*;

    fn cheio() -> State {
        let mut s = State {
            flags: IN_VEHICLE,
            time: 123_456,
            pos: [-2352.5, -5522.25, 7.125],
            vel: [12.0, -3.5, 0.25],
            heading: 1.5,
            model: 0x0123_4567_89AB_CDEF,
            car: 0xFEDC_BA98_7654_3210,
            weapon: 0xDEAD_BEEF,
            tint: Some((255, 0, 7)),
            seat: 2,
            car_of: 3,
            hour: 23,
            minute: 59,
            weather: 42,
            n_items: MAX_ITEMS,
            health: 73,
            wanted: 6,
            way: [100.5, -200.25],
            dealt: [1, 65_535, 300, 0],
            msg_seq: 9,
            msg_kind: 3,
            msg: pack_text("olá, é aqui"),
            race_id: 7,
            race_phase: RACE_IN,
            race_of: 3,
            race_to: [-5_000.0, 5_000.0],
            race_ms: 61_234,
            n_parts: MAX_PARTS,
            parts: core::array::from_fn(|i| i as u32 * 13 + 1),
            shots: 250,
            aim: [-2300.5, -5500.0, 9.25],
            ..State::default()
        };
        for (i, it) in s.items.iter_mut().enumerate() {
            *it = (i as u32 + 1, i as u32 * 7);
        }
        s
    }

    #[test]
    fn o_pacote_vai_e_volta() {
        for s in [cheio(), State::default(), State { tint: None, seat: -1, n_items: 3, items: State::default().items, ..cheio() }] {
            assert_eq!(State::decode(&s.encode()), Some(s));
        }
    }

    #[test]
    fn pacote_ruim_nao_passa() {
        let bom = cheio().encode();
        assert!(State::decode(&bom[..STATE_SIZE - 1]).is_none());
        assert!(State::decode(&[]).is_none());
        let com = |at: usize, v: &[u8]| {
            let mut b = bom;
            b[at..at + v.len()].copy_from_slice(v);
            State::decode(&b)
        };
        assert!(com(0, &[0]).is_none()); // outra versão
        for at in [12, 16, 20, 24, 28, 32, 36] {
            assert!(com(at, &f32::NAN.to_le_bytes()).is_none());
            assert!(com(at, &f32::INFINITY.to_le_bytes()).is_none());
        }
        assert!(com(12, &1e6f32.to_le_bytes()).is_none()); // fora do mapa
        assert!(com(36, &1e30f32.to_le_bytes()).is_none()); // uma direção que faria `angle` rodar para sempre
        assert!(com(72, &33u32.to_le_bytes()).is_none()); // itens demais
        assert!(com(72, &u32::MAX.to_le_bytes()).is_none());
        assert!(com(64, &[100]).is_none()); // banco
        assert!(com(65, &[4]).is_none()); // lugar que não existe
        assert!(com(66, &[24]).is_none());
        for (at, v) in [(336, 101), (337, 7), (341, 4), (342, 4), (343, 25)] {
            assert!(com(at, &[v]).is_none(), "{at}");
        }
        for at in [344, 348, 352, 356, 536, 540, 544] {
            assert!(com(at, &f32::NAN.to_le_bytes()).is_none());
        }
        assert!(com(67, &[60]).is_none());
        assert_eq!(com(24, &5000f32.to_le_bytes()).unwrap().vel[0], 200.0); // a velocidade tem teto
    }

    #[test]
    fn qualquer_lixo_so_da_none_ou_um_estado_valido() {
        let mut x = 0x9E37_79B9u32;
        for _ in 0..20_000 {
            let mut b = cheio().encode();
            for _ in 0..4 {
                x = x.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
                b[4 + (x >> 8) as usize % (STATE_SIZE - 4)] = (x >> 24) as u8;
            }
            if let Some(s) = State::decode(&b) {
                assert!(s.pos.iter().chain(&s.vel).all(|v| v.is_finite()));
                assert!(s.outfit().len() <= MAX_ITEMS);
                assert!(s.aim.iter().all(|v| v.is_finite()));
            }
        }
    }

    #[test]
    fn a_memoria_dividida_nao_se_sobrepoe() {
        assert!(AT_CODE + 8 <= AT_MOD_BEAT);
        assert!(AT_MINE + STATE_SIZE <= AT_FRIENDS);
        assert!(FRIEND_NAME + FRIEND_NAME_LEN <= FRIEND_STATE);
        assert!(FRIEND_STATE + STATE_SIZE <= FRIEND_STRIDE);
        assert!(AT_FRIENDS + MAX_PLAYERS * FRIEND_STRIDE <= SHARED_SIZE);
    }

    #[test]
    fn tiros() {
        assert_eq!(new_shots(5, 5), 0);
        assert_eq!(new_shots(255, 1), 2); // o contador deu a volta
        assert_eq!(new_shots(0, 9), MAX_SHOTS);
        assert_eq!(new_shots(200, 0), 0); // o jogo dele reabriu
        assert_eq!(fired(12, 11), 1);
        assert_eq!(fired(3, 30), 0); // recarregou
        assert_eq!(fired(30, 0), 0);
        let m = muzzle([0.0; 3], [10.0, 0.0, 0.6], 0.8).unwrap();
        assert!((m[0] - 0.8).abs() < 1e-4 && m[1] == 0.0 && (m[2] - 0.6).abs() < 1e-4, "{m:?}");
        assert!(muzzle([0.0; 3], [0.0, 0.0, 0.6], 0.8).is_none());
        assert!(muzzle([0.0; 3], [5_000.0, 0.0, 0.0], 0.8).is_none());
    }

    #[test]
    fn movimento() {
        assert_eq!(predict([1.0, 0.0, 0.0], [10.0, 0.0, 0.0], 100), [2.0, 0.0, 0.0]);
        assert_eq!(predict([0.0; 3], [10.0, 0.0, 0.0], 60_000), [4.0, 0.0, 0.0]); // a conexão parou: não sai voando
        assert_eq!(fix_vehicle([0.0; 3], [50.0, 0.0, 0.0], [0.0; 3], 10.0), Fix::Jump);
        assert_eq!(fix_vehicle([0.0; 3], [1.0, 0.0, 0.0], [20.0, 0.0, 0.0], 10.0), Fix::Velocity([23.0, 0.0, 0.0]));
        let meio = turn(3.0, -3.0, 0.5); // pelo lado curto, passando por π
        assert!((meio - core::f32::consts::PI).abs() < 0.01, "{meio}");
        // um veículo que segue as correções chega e fica no lugar
        let (mut p, mut alvo) = ([0.0f32; 3], [5.0f32, 2.0, 0.0]);
        for _ in 0..90 {
            alvo[0] += 20.0 / 30.0;
            if let Fix::Velocity(v) = fix_vehicle(p, alvo, [20.0, 0.0, 0.0], 10.0) {
                for i in 0..3 {
                    p[i] += v[i] / 30.0;
                }
            } else {
                panic!("não era para pular");
            }
        }
        assert!((p[0] - alvo[0]).abs() < 0.8 && (p[1] - alvo[1]).abs() < 0.1, "{p:?} {alvo:?}");
    }

    /// Um carro a 20 m/s por uma internet que atrasa cada pacote de 40 a 160 ms: o lugar calculado não pode ir e voltar.
    #[test]
    fn atraso_irregular_nao_faz_o_amigo_tremer() {
        let mut c = Clock::default();
        let inicio = u32::MAX - 2_000; // o relógio dele dá a volta no meio
        let (mut ultimo, mut erro) = (None::<(u32, f32)>, 0f32);
        let mut fila: alloc::vec::Vec<(u64, u32, f32)> = (0..200u64)
            .map(|n| (5_000 + n * 80 + 40 + (n * 73) % 120, inicio.wrapping_add((n * 80) as u32), n as f32 * 1.6))
            .collect();
        for n in 1..fila.len() {
            fila[n].0 = fila[n].0.max(fila[n - 1].0); // TCP: em ordem
        }
        let mut fila = fila.into_iter().peekable();
        let (mut antes, mut volta) = (0f32, 0f32);
        for agora in (5_200..20_000u64).step_by(33) {
            while let Some(&(chega, mandou, x)) = fila.peek() {
                if chega > agora {
                    break;
                }
                c.arrived(mandou, agora);
                ultimo = Some((mandou, x));
                fila.next();
            }
            let Some((mandou, x)) = ultimo else { continue };
            let lugar = predict([x, 0.0, 0.0], [20.0, 0.0, 0.0], c.age(mandou, agora))[0];
            if agora > 8_000 {
                volta = volta.max(antes - lugar);
                erro = erro.max(((agora - 5_000) as f32 * 0.02 - lugar).abs());
            }
            antes = lugar;
        }
        assert!(volta < 0.1, "andou {volta} m para trás");
        assert!(erro < 2.5, "a {erro} m do lugar de verdade");
    }

    #[test]
    fn dano_e_texto() {
        assert_eq!(hit(10, 10), 0);
        assert_eq!(hit(10, 45), 35);
        assert_eq!(hit(65_530, 4), 10); // o contador deu a volta
        assert_eq!(hit(500, 0), 0); // o amigo abriu o jogo de novo
        assert_eq!(hit(0, 1_900), MAX_HIT);
        let longo = pack_text("ção".repeat(40).as_str());
        let fim = longo.iter().position(|&c| c == 0).unwrap_or(MSG_LEN);
        assert!(core::str::from_utf8(&longo[..fim]).is_ok()); // não corta uma letra no meio
        assert_eq!(&pack_text("a\nb")[..3], b"ab\0");
    }

    #[test]
    fn relogio_que_recomeca_vale_o_novo() {
        let mut c = Clock::default();
        c.arrived(500_000, 10_000);
        assert_eq!(c.age(500_000, 10_050), 50);
        c.arrived(100, 20_000); // ele abriu o jogo de novo
        assert_eq!(c.age(100, 20_000), 0);
        c.arrived(9_000_000, 20_100);
        assert_eq!(c.age(9_000_000, 20_130), 30);
    }
}

#[cfg(test)]
mod tests {
    use super::i18n::*;

    #[test]
    fn tabela_em_ordem_para_a_busca_binaria() {
        for w in TABLE.windows(2) {
            assert!(w[0].0.as_bytes() < w[1].0.as_bytes(), "{} / {}", w[0].0, w[1].0);
        }
        for (k, ..) in TABLE {
            assert!(known(k), "{k}");
        }
    }

    // Um teste só: o idioma é global (estático), testes em paralelo se atrapalhariam.
    #[test]
    fn idiomas() {
        set_launcher("pt-BR");
        apply_override(None);
        assert_eq!(code(), "pt");
        assert!(is_auto());
        assert_eq!(t("Heal"), "Curar");
        assert_eq!(t("frase que não está na tabela"), "frase que não está na tabela");
        assert_eq!(tf("Cleared {} vehicles and {} people", &[&3, &4]), "Tirados 3 veículos e 4 pessoas");
        assert_eq!(title("Player"), "\u{1}pt\u{1}Jogador");

        // escolhido no jogo vale por cima do launcher
        apply_override(Some("ru"));
        assert_eq!(code(), "ru");
        assert!(!is_auto());
        assert_eq!(t("God mode"), "Режим бога");
        assert_eq!(tf("{} stars", &[&5]), "Звёзд: 5");
        assert_eq!(title("Player"), "\u{1}ru\u{1}Игрок");

        apply_override(Some("EN"));
        assert_eq!(t("God mode"), "God mode");
        assert_eq!(t("vehicle creation"), "the game wouldn't create the vehicle right now");

        // "Automático": volta ao do launcher
        apply_override(None);
        set_launcher("es");
        assert_eq!(t("Weapons"), "Armas");
        assert_eq!(name(), "Español");
        assert_eq!(launcher_name(), "Español");

        // códigos estranhos não quebram nada
        set_launcher("xx");
        assert_eq!(code(), "pt");
        set_launcher("\"ru\"");
        assert_eq!(code(), "ru");
        set_launcher("");
        assert_eq!(code(), "pt");
        apply_override(Some("??"));
        assert!(is_auto());

        // um {} a mais ou a menos nos argumentos não derruba
        assert_eq!(tf("Place {}", &[]), "Lugar ");
        assert_eq!(tf("Heal", &[&1]), "Curar");
    }
}
