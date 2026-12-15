// Linha do tempo: cada frase narrada é uma cena; a cena dura a frase + um respiro.
import {FPS} from './tema';

export type Palavra = {w: string; t: number; d: number};
export type Frase = {texto: string; arquivo: string; dur: number; palavras: Palavra[]};
export type Cena = Frase & {de: number; dura: number; falaDe: number; falaAte: number};

export const montar = (frases: Frase[], opts: {inicio?: number; respiro?: number | number[]; fim?: number} = {}) => {
  const inicio = opts.inicio ?? 0.35;
  let t = inicio;
  const cenas: Cena[] = frases.map((f, i) => {
    const resp = Array.isArray(opts.respiro) ? opts.respiro[i] ?? 0.45 : opts.respiro ?? 0.45;
    const de = Math.round((i === 0 ? 0 : t) * FPS);
    const falaDe = Math.round(t * FPS);
    const falaAte = Math.round((t + f.dur) * FPS);
    t += f.dur + resp;
    const fimCena = Math.round(t * FPS);
    return {...f, de, dura: fimCena - de, falaDe, falaAte};
  });
  const total = Math.round((t + (opts.fim ?? 1.2)) * FPS);
  // a última cena vai até o fim do vídeo
  const ult = cenas[cenas.length - 1];
  ult.dura = total - ult.de;
  return {cenas, total};
};
