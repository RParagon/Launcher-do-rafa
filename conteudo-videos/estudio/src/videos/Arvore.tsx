import React from 'react';
import {AbsoluteFill, Sequence, interpolate, useCurrentFrame} from 'remotion';
import {
  Aparece, Clip, ClipCheio, Contador, Encerramento, Entrada, Flash, Fundo, Grao, Kicker, Legenda, Moldura, Pilula,
  Titulo, Trilha, Vinheta, Voz, cor, ease, fonte, grad, seguro, useMola,
} from '../comp/base';
import {montar} from '../linha';
import voz from '../dados/voz-arvore.json';
import painel from '../dados/painel.json';

export const arvore = montar(voz, {respiro: [0.5, 0.6, 0.7, 0.5, 0.7, 0.8, 0.6, 0.4], fim: 2.2});
const L = seguro.lado;

type No = {nome: string; tag?: string; filhos?: No[]};
// linhagem segundo os repositórios / READMEs de cada port (ver README do launcher e a lista "VIctory forks")
const VICTORY: No = {nome: 'VIctory', filhos: [
  {nome: 'VIctory AMD', tag: 'AMD · base jaxe'}, {nome: 'Old Wolf', tag: 'RX 580 · GTX 10'}, {nome: 'Turing', tag: 'RTX 20'},
  {nome: 'VIctory Bogdy', tag: 'RX 6000+'}, {nome: 'ReVIctory', tag: 'RX 9000'}, {nome: 'Darner'},
]};
const VODKA: No = {nome: 'VODKA', tag: 'NVIDIA RTX', filhos: [
  {nome: 'Whiskey'}, {nome: 'Project Kovak'}, {nome: 'Sherex AMD', tag: 'AMD'}, {nome: 'VODKA RDNA', tag: 'AMD RDNA'},
]};
const LARP: No = {nome: 'larp', filhos: [
  {nome: 'larp AMD', tag: 'AMD'}, {nome: 'MiniXS', tag: '8 a 16 GB'}, {nome: 'Yotikz', tag: '8 GB'}, {nome: 'larp DILIH'},
  {nome: 'Donnie Alpha', tag: 'NVIDIA e AMD'}, {nome: 'VODKA', tag: 'NVIDIA RTX'},
]};

const LINHA = 122; // altura de cada linha da árvore

// árvore em lista com conectores em "L" desenhados aos poucos
const Ramo: React.FC<{no: No; atraso: number; passo: number; nivel?: number; corR?: string; filhosAtraso?: number; destaque?: string}> = ({no, atraso, passo, nivel = 0, corR = cor.rosa, filhosAtraso, destaque}) => {
  const f = useCurrentFrame();
  const fs = no.filhos ?? [];
  const inicioFilhos = filhosAtraso ?? atraso + 10;
  // altura de cada filho (com netos)
  const alt = (n: No): number => 1 + (n.filhos ? n.filhos.length : 0);
  let acum = 1;
  const pos = fs.map((x) => { const y = acum; acum += alt(x); return y; });
  const ultimoY = pos.length ? pos[pos.length - 1] : 0;
  const tronco = interpolate(f - inicioFilhos, [0, fs.length * passo + 10], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  const m = interpolate(f - atraso, [0, 14], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  const raiz = nivel === 0;
  return (
    <div style={{position: 'relative'}}>
      <div style={{height: LINHA, display: 'flex', alignItems: 'center', gap: 18, opacity: m, transform: `translateX(${(1 - m) * -30}px)`}}>
        <div style={{width: raiz ? 34 : 24, height: raiz ? 34 : 24, borderRadius: 20, background: corR, boxShadow: `0 0 24px ${corR}`}} />
        <span style={{fontFamily: fonte.display, fontWeight: 800, fontSize: raiz ? 96 : 62, letterSpacing: -1.5, color: destaque && destaque !== no.nome ? 'rgba(245,241,250,0.4)' : cor.texto}}>{no.nome}</span>
        {no.tag && <span style={{fontFamily: fonte.mono, fontSize: 26, color: cor.suave, padding: '6px 14px', borderRadius: 10, border: `1px solid ${cor.linha}`}}>{no.tag}</span>}
      </div>
      {fs.length > 0 && (
        <svg style={{position: 'absolute', left: (raiz ? 15 : 11) - 2, top: LINHA / 2 + (raiz ? 15 : 11), overflow: 'visible'}} width={4} height={1}>
          {tronco > 0 && <line x1={2} y1={0} x2={2} y2={(ultimoY * LINHA - (raiz ? 15 : 11)) * tronco} stroke={corR} strokeWidth={4} strokeLinecap="round" opacity={0.7} />}
        </svg>
      )}
      {fs.map((filho, i) => {
        const a = inicioFilhos + i * passo;
        const p = interpolate(f - a, [0, 12], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
        const x0 = raiz ? 15 : 11;
        return (
          <div key={filho.nome} style={{position: 'absolute', top: pos[i] * LINHA, left: raiz ? 70 : 60}}>
            <svg style={{position: 'absolute', left: x0 - (raiz ? 70 : 60), top: LINHA / 2, overflow: 'visible'}} width={1} height={1}>
              {p > 0 && <line x1={0} y1={0} x2={((raiz ? 70 : 60) - x0) * p} y2={0} stroke={corR} strokeWidth={4} strokeLinecap="round" opacity={0.7} />}
            </svg>
            <Ramo no={filho} atraso={a + 4} passo={passo} nivel={nivel + 1} corR={filho.filhos ? cor.laranja : corR} filhosAtraso={filho.filhos ? (filhosAtraso ?? 0) + 10000 : undefined} destaque={destaque} />
          </div>
        );
      })}
      <div style={{height: (acum - 1) * LINHA}} />
    </div>
  );
};

// o VODKA com os filhos aparecendo (cena própria)
const RamoVodka: React.FC = () => <Ramo no={VODKA} atraso={0} passo={9} corR={cor.laranja} filhosAtraso={24} />;

const Tronco: React.FC<{nome: string; sub: string; c1: string; c2: string; atraso: number}> = ({nome, sub, c1, c2, atraso}) => {
  const m = useMola(atraso, {damping: 14});
  return (
    <div style={{flex: 1, borderRadius: 34, padding: 3, background: `linear-gradient(160deg, ${c1}, ${c2})`, transform: `translateY(${(1 - m) * 80}px)`, opacity: m}}>
      <div style={{borderRadius: 31, background: 'rgba(14,10,20,0.92)', padding: '48px 36px', height: '100%', boxSizing: 'border-box'}}>
        <div style={{fontFamily: fonte.texto, fontSize: 24, letterSpacing: 5, color: cor.suave, fontWeight: 700}}>TRONCO</div>
        <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 92, letterSpacing: -3, color: cor.texto, marginTop: 10}}>{nome}</div>
        <div style={{fontFamily: fonte.texto, fontSize: 28, color: cor.suave, marginTop: 10}}>{sub}</div>
      </div>
    </div>
  );
};

const Nuvem: React.FC<{nomes: string[]; atraso: number}> = ({nomes, atraso}) => {
  const f = useCurrentFrame();
  return (
    <div style={{display: 'flex', flexWrap: 'wrap', gap: 12, justifyContent: 'center'}}>
      {nomes.map((n, i) => {
        const p = interpolate(f - atraso - i * 1.2, [0, 10], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
        return <span key={n} style={{opacity: p, transform: `scale(${0.8 + 0.2 * p})`, fontFamily: fonte.texto, fontWeight: 600, fontSize: 25, color: cor.texto,
          padding: '9px 16px', borderRadius: 999, background: 'rgba(255,255,255,0.07)', border: `1px solid ${cor.linha}`}}>{n}</span>;
      })}
    </div>
  );
};

export const Arvore: React.FC = () => {
  const {cenas: c, total} = arvore;
  return (
    <AbsoluteFill style={{background: cor.fundo}}>
      <Sequence from={c[0].de} durationInFrames={c[0].dura}>
        <ClipCheio id={10} de={150} zoom={[1.15, 1.04]} escurece={0.55} />
        <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
          <Kicker atraso={2}>Árvore genealógica</Kicker>
          <div style={{height: 26}} />
          <Titulo texto="De onde vêm os ports?" tam={140} atraso={4} destaque={['ports?']} />
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[1].de} durationInFrames={c[1].dura}>
        <Entrada><Clip id={19} de={300} modo="fundo" escurece={0.6} /><Fundo />
          <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
            <Titulo texto="Dois troncos." tam={120} atraso={2} />
            <div style={{height: 50}} />
            <div style={{display: 'flex', gap: 26, height: 360}}>
              <Tronco nome="VIctory" sub="o primeiro port" c1={cor.ciano} c2="#6D5CFF" atraso={10} />
              <Tronco nome="larp" sub="a família que mais cresce" c1={cor.rosa} c2={cor.laranja} atraso={22} />
            </div>
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[2].de} durationInFrames={c[2].dura}>
        <Entrada><Fundo tom="frio" />
          <AbsoluteFill style={{padding: L, paddingTop: 330}}>
            <Kicker atraso={2} corLinha={cor.ciano}>Tronco 1</Kicker>
            <div style={{height: 24}} />
            <Ramo no={VICTORY} atraso={4} passo={Math.round((c[2].dur * 30 - 60) / 6)} corR={cor.ciano} filhosAtraso={40} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[3].de} durationInFrames={c[3].dura + c[4].dura}>
        <Entrada><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 330}}>
            <Kicker atraso={2}>Tronco 2</Kicker>
            <div style={{height: 24}} />
            <Ramo no={LARP} atraso={4} passo={Math.round((c[4].dur * 30 - 30) / 6)} filhosAtraso={c[4].de - c[3].de + 6} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[5].de} durationInFrames={c[5].dura}>
        <Entrada><Clip id={23} de={2} modo="fundo" escurece={0.65} /><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 420}}>
            <Kicker atraso={2} corLinha={cor.laranja}>A terceira geração</Kicker>
            <div style={{height: 24}} />
            <div style={{opacity: 0.45, fontFamily: fonte.display, fontWeight: 800, fontSize: 44, color: cor.suave, marginBottom: 8}}>larp ↓</div>
            <RamoVodka />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[6].de} durationInFrames={c[6].dura}>
        <Entrada><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 290, alignItems: 'center'}}>
            <Contador valor={painel.nPorts} atraso={2} tam={260} dur={30} />
            <Aparece atraso={8}><div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 64, color: cor.texto, marginBottom: 40}}>ports no launcher</div></Aparece>
            <Nuvem nomes={painel.portNomes} atraso={14} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[7].de} durationInFrames={c[7].dura}>
        <Entrada><Encerramento frase="A árvore inteira, num lugar só." /></Entrada>
      </Sequence>

      {[1, 2, 3, 5, 6, 7].map((i) => <Flash key={i} em={c[i].de} />)}
      {c.slice(0, 7).map((x, i) => (
        <Sequence key={i} from={x.de} durationInFrames={x.dura}><Legenda cena={x} y={1490} /></Sequence>
      ))}
      <Sequence from={0} durationInFrames={c[7].de}>
        <Moldura total={total} serie="Árvore" fonteTxt="Linhagem segundo os repositórios de cada port · nem todo port está na árvore" />
      </Sequence>
      <Vinheta forca={0.5} />
      <Grao />
      <Voz cenas={c} />
      <Trilha arquivo="audio/trilha-arvore.wav" cenas={c} total={total} />
    </AbsoluteFill>
  );
};
