import React from 'react';
import {AbsoluteFill, Sequence, interpolate, useCurrentFrame} from 'remotion';
import {
  Aparece, Barras, Clip, Contador, Encerramento, Entrada, Flash, Fundo, Grao, Kicker, Legenda, Moldura, Pilula,
  Titulo, Trilha, Vinheta, Voz, cor, ease, fmt, fonte, grad, seguro, useMola, W,
} from '../comp/base';
import {montar} from '../linha';
import voz from '../dados/voz-rtx3060.json';
import painel from '../dados/painel.json';

export const rtx3060 = montar(voz, {respiro: [0.5, 0.6, 0.6, 0.6, 0.8, 0.7, 0.6, 0.4], fim: 2.2});
const V = painel.videos as Record<string, {nick: string; placa: string; port: string; fps: number | null}>;
const P = painel.rtx3060.ports;
const porNome = (n: string) => P.find((p) => p.port === n)!;
const L = seguro.lado;

const FAIXAS = [
  {id: 16, de: 12, nome: 'Victory NVIDIA', cor: cor.ciano},
  {id: 12, de: 76, nome: 'larp', cor: cor.rosa},
  {id: 27, de: 34, nome: 'VODKA', cor: cor.laranja},
];
const ALT = 440, GAP = 14, TOPO = 228;

// as três gravações empilhadas; "ativa" acende uma e apaga as outras
const Pilha: React.FC<{ativa?: number; entrada?: boolean; inicio: number}> = ({ativa, entrada, inicio}) => {
  const f = useCurrentFrame();
  return (
    <AbsoluteFill>
      {FAIXAS.map((x, i) => {
        const e = entrada ? interpolate(f - i * 8, [0, 16], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease}) : 1;
        const on = ativa === undefined || ativa === i;
        const v = V[String(x.id)];
        return (
          <div key={x.id} style={{position: 'absolute', left: 0, right: 0, top: TOPO + i * (ALT + GAP), height: ALT, overflow: 'hidden',
            opacity: e, transform: `translateX(${(1 - e) * (i % 2 ? 120 : -120)}px)`}}>
            <Sequence from={-inicio} layout="none">
              <Clip id={x.id} de={x.de} zoom={[1.02, 1.02]} style={{filter: on ? undefined : 'grayscale(0.85) brightness(0.35)'}} />
            </Sequence>
            <div style={{position: 'absolute', inset: 0, background: 'linear-gradient(90deg, rgba(8,5,12,0.75) 0%, rgba(8,5,12,0) 45%)'}} />
            {ativa === i && <div style={{position: 'absolute', inset: 0, boxShadow: `inset 0 0 0 5px ${x.cor}`}} />}
            <div style={{position: 'absolute', left: L, top: 30, opacity: on ? 1 : 0.5}}>
              <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 64, color: cor.texto, letterSpacing: -1.5, textShadow: '0 4px 20px rgba(0,0,0,0.8)'}}>{x.nome}</div>
              <div style={{display: 'inline-block', marginTop: 6, padding: '6px 12px', borderRadius: 10, background: 'rgba(11,8,16,0.8)', fontFamily: fonte.mono, fontSize: 22, color: cor.suave}}>{v.nick} · {v.placa} · {v.port.replace(x.nome, '').trim()}</div>
            </div>
            <FpsSelo valor={v.fps ?? 0} c={x.cor} on={on} grande={ativa === i} />
          </div>
        );
      })}
    </AbsoluteFill>
  );
};

const FpsSelo: React.FC<{valor: number; c: string; on: boolean; grande: boolean}> = ({valor, c, on, grande}) => {
  const m = useMola(0);
  const s = grande ? 1.25 : 1;
  return (
    <div style={{position: 'absolute', right: L, bottom: 30, padding: '16px 26px', borderRadius: 22, background: 'rgba(11,8,16,0.82)', border: `2px solid ${on ? c : cor.linha}`,
      transform: `scale(${s * (grande ? 0.85 + 0.15 * m : 1)})`, transformOrigin: 'right bottom', textAlign: 'right', opacity: on ? 1 : 0.6}}>
      <div style={{fontFamily: fonte.mono, fontWeight: 700, fontSize: 64, color: on ? c : cor.suave, lineHeight: 1}}>{fmt(valor, 1)}</div>
      <div style={{fontFamily: fonte.texto, fontSize: 20, color: cor.suave, marginTop: 4}}>FPS nesta gravação</div>
    </div>
  );
};

const Dobro: React.FC = () => {
  const f = useCurrentFrame();
  const vn = porNome('Victory NVIDIA').fps, vk = porNome('VODKA').fps;
  const p = interpolate(f, [10, 40], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  return (
    <AbsoluteFill style={{padding: L, justifyContent: 'center', alignItems: 'center'}}>
      <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 380, letterSpacing: -16, lineHeight: 0.9, backgroundImage: grad.marca, WebkitBackgroundClip: 'text', color: 'transparent',
        transform: `scale(${0.7 + 0.3 * p})`, opacity: p}}>{fmt(vk / vn, 1)}×</div>
      <Aparece atraso={20}><div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 64, color: cor.texto, textAlign: 'center', letterSpacing: -1.5}}>mais quadros, mesma placa</div></Aparece>
      <div style={{height: 50}} />
      <Aparece atraso={34} style={{display: 'flex', gap: 20, alignItems: 'center'}}>
        <Pilula style={{fontSize: 30}}>Victory NVIDIA <b style={{fontFamily: fonte.mono, color: cor.ciano}}>{fmt(vn, 1)}</b></Pilula>
        <span style={{fontSize: 40, color: cor.suave}}>→</span>
        <Pilula style={{fontSize: 30}}>VODKA <b style={{fontFamily: fonte.mono, color: cor.laranja}}>{fmt(vk, 1)}</b></Pilula>
      </Aparece>
    </AbsoluteFill>
  );
};

export const Rtx3060: React.FC = () => {
  const {cenas: c, total} = rtx3060;
  const ordem = ['VODKA', 'larp', 'Victory NVIDIA'];
  return (
    <AbsoluteFill style={{background: cor.fundo}}>
      <Sequence from={c[0].de} durationInFrames={c[0].dura}>
        <Pilha entrada inicio={c[0].de} />
        <AbsoluteFill style={{background: 'rgba(8,5,12,0.55)'}} />
        <AbsoluteFill style={{padding: L, justifyContent: 'center', alignItems: 'center'}}>
          <Kicker atraso={6} corLinha="#76B900">RTX 3060</Kicker>
          <div style={{height: 22}} />
          <Titulo texto="Mesma placa." tam={140} atraso={8} alinhar="center" />
          <Titulo texto="Três ports." tam={140} atraso={34} alinhar="center" destaque={['ports.']} />
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[1].de} durationInFrames={c[1].dura}><Pilha inicio={c[1].de} /></Sequence>
      <Sequence from={c[2].de} durationInFrames={c[2].dura}><Pilha ativa={0} inicio={c[2].de} /></Sequence>
      <Sequence from={c[3].de} durationInFrames={c[3].dura}><Pilha ativa={1} inicio={c[3].de} /></Sequence>
      <Sequence from={c[4].de} durationInFrames={c[4].dura}><Pilha ativa={2} inicio={c[4].de} /></Sequence>
      <Sequence from={c[5].de} durationInFrames={c[5].dura}>
        <Entrada><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 330}}>
            <Kicker atraso={2} corLinha="#76B900">Todos com RTX 3060 · 30 dias</Kicker>
            <div style={{height: 30}} />
            <Titulo texto="Média de FPS em jogo" tam={88} atraso={4} />
            <div style={{height: 60}} />
            <Barras atraso={70} passo={10} alturaBarra={84} casas={1} max={26}
              dados={ordem.map((n) => { const p = porNome(n); return {rotulo: n, valor: p.fps, sub: `${fmt(p.pcs)} PCs`, destaque: n === 'VODKA'}; })} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[6].de} durationInFrames={c[6].dura}>
        <Entrada><Fundo /><Dobro /></Entrada>
      </Sequence>
      <Sequence from={c[7].de} durationInFrames={c[7].dura}>
        <Entrada><Encerramento frase="Teste todos. Fique com o melhor." /></Entrada>
      </Sequence>

      {[2, 3, 4, 5, 6, 7].map((i) => <Flash key={i} em={c[i].de} />)}
      {[5, 6].map((i) => (
        <Sequence key={i} from={c[i].de} durationInFrames={c[i].dura}><Legenda cena={c[i]} y={1478} /></Sequence>
      ))}
      <Sequence from={0} durationInFrames={c[7].de}>
        <Moldura total={total} serie="Lado a lado" fonteTxt="Gravações reais de 3 jogadores · média: dados anônimos do launcher, 30 dias" />
      </Sequence>
      <Vinheta forca={0.45} />
      <Grao />
      <Voz cenas={c} />
      <Trilha arquivo="audio/trilha-rtx3060.wav" cenas={c} total={total} />
    </AbsoluteFill>
  );
};
