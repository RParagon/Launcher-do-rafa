import React from 'react';
import {interpolate, useCurrentFrame} from 'remotion';
import {cor, fonte, grad, useMola} from './base';

const CORES = [cor.rosa, cor.ciano, cor.laranja, '#8B5CF6', cor.verde, cor.amarelo];
const corDe = (nick: string) => CORES[[...nick].reduce((a, ch) => a + ch.charCodeAt(0), 0) % CORES.length];

export const Coracao: React.FC<{tam?: number; c?: string}> = ({tam = 26, c = cor.rosa}) => (
  <svg width={tam} height={tam} viewBox="0 0 24 24"><path fill={c} d="M12 21s-7.5-4.6-10-9.3C.4 8.4 2.3 4.5 6 4.1c2.1-.2 3.9.9 6 3 2.1-2.1 3.9-3.2 6-3 3.7.4 5.6 4.3 4 7.6C19.5 16.4 12 21 12 21z" /></svg>
);

// recado do mural, com o texto aparecendo como se estivesse sendo digitado
export const Recado: React.FC<{nick: string; msg: string; data: string; reacoes?: number; atraso?: number; digitar?: boolean; tam?: number; largura?: number}> = ({nick, msg, data, reacoes, atraso = 0, digitar = true, tam = 52, largura = 936}) => {
  const f = useCurrentFrame();
  const m = useMola(atraso, {damping: 15});
  const chars = digitar ? Math.floor(interpolate(f - atraso - 8, [0, msg.length * 0.9], [0, msg.length], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'})) : msg.length;
  const cursor = digitar && chars < msg.length && Math.floor(f / 8) % 2 === 0;
  const c = corDe(nick);
  return (
    <div style={{width: largura, transform: `translateY(${(1 - m) * 60}px) scale(${0.94 + 0.06 * m})`, opacity: m}}>
      <div style={{display: 'flex', alignItems: 'center', gap: 20, marginBottom: 18}}>
        <div style={{width: 72, height: 72, borderRadius: 36, background: `linear-gradient(135deg, ${c}, ${c}66)`, display: 'flex', alignItems: 'center', justifyContent: 'center',
          fontFamily: fonte.display, fontWeight: 800, fontSize: 36, color: '#0B0810'}}>{nick.replace(/[^A-Za-zÀ-ú0-9]/g, '').slice(0, 1).toUpperCase()}</div>
        <div>
          <div style={{fontFamily: fonte.texto, fontWeight: 800, fontSize: 36, color: cor.texto}}>{nick}</div>
          <div style={{fontFamily: fonte.texto, fontSize: 24, color: cor.suave}}>no mural do launcher · {data}</div>
        </div>
      </div>
      <div style={{position: 'relative', padding: '38px 44px', borderRadius: '10px 40px 40px 40px', background: 'rgba(26,19,36,0.92)', border: `1px solid ${cor.linha}`,
        boxShadow: '0 30px 80px rgba(0,0,0,0.5)'}}>
        <div style={{position: 'absolute', left: 0, top: 0, bottom: 0, width: 6, borderRadius: 3, background: grad.marca}} />
        <div style={{fontFamily: fonte.display, fontWeight: 600, fontSize: tam, lineHeight: 1.25, color: cor.texto, letterSpacing: -0.5}}>
          “{msg.slice(0, chars)}<span style={{opacity: 0}}>{msg.slice(chars)}</span>”
          {cursor && <span style={{display: 'inline-block', width: 4, height: tam, background: cor.rosa, marginLeft: 4, verticalAlign: 'middle'}} />}
        </div>
        {reacoes ? (
          <div style={{display: 'flex', alignItems: 'center', gap: 10, marginTop: 24, opacity: chars >= msg.length ? 1 : 0}}>
            <Coracao /><span style={{fontFamily: fonte.mono, fontSize: 26, color: cor.suave}}>{reacoes} reações</span>
          </div>
        ) : null}
      </div>
    </div>
  );
};

// parede de recados rolando (fundo de cena)
export const Parede: React.FC<{itens: {nick: string; msg: string}[]; velocidade?: number; opacidade?: number}> = ({itens, velocidade = 1.4, opacidade = 0.5}) => {
  const f = useCurrentFrame();
  const cols = [0, 1, 2].map((k) => itens.filter((_, i) => i % 3 === k));
  return (
    <div style={{position: 'absolute', inset: -40, display: 'flex', gap: 22, opacity: opacidade, transform: 'rotate(-6deg) scale(1.15)'}}>
      {cols.map((col, k) => (
        <div key={k} style={{flex: 1, display: 'flex', flexDirection: 'column', gap: 22, transform: `translateY(${(k % 2 ? -1 : 1) * (f * velocidade) - 400 - k * 120}px)`}}>
          {[...col, ...col].map((m, i) => (
            <div key={i} style={{padding: '22px 24px', borderRadius: 24, background: 'rgba(30,22,40,0.85)', border: `1px solid ${cor.linha}`}}>
              <div style={{fontFamily: fonte.texto, fontWeight: 800, fontSize: 22, color: corDe(m.nick), marginBottom: 6}}>{m.nick}</div>
              <div style={{fontFamily: fonte.texto, fontSize: 24, lineHeight: 1.3, color: cor.texto}}>{m.msg.length > 110 ? m.msg.slice(0, 107) + '…' : m.msg}</div>
            </div>
          ))}
        </div>
      ))}
    </div>
  );
};
