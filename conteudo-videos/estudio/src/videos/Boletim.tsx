import React from 'react';
import {AbsoluteFill, Sequence, interpolate, useCurrentFrame} from 'remotion';
import {
  Aparece, Barras, Clip, ClipCheio, Contador, Credito, Encerramento, Entrada, Flash, Fundo, Grao, Kicker, Legenda, Moldura, Painel, Pilula,
  Titulo, Trilha, Vinheta, Voz, cor, ease, fmt, fonte, grad, seguro, useEntra, useMola, W,
} from '../comp/base';
import {montar} from '../linha';
import voz from '../dados/voz-boletim.json';
import painel from '../dados/painel.json';

export const boletim = montar(voz, {respiro: [0.5, 0.45, 0.5, 0.5, 0.5, 0.55, 0.5, 0.5, 0.6, 0.4], fim: 2.2});
const V = painel.videos as Record<string, {nick: string; placa: string; port: string; fps: number | null}>;
const dataBR = painel.geradoEm.split('-').reverse().join('/');

const Stat: React.FC<{valor: number; rotulo: string; atraso: number; sufixo?: string}> = ({valor, rotulo, atraso, sufixo}) => (
  <Painel style={{padding: '44px 48px', opacity: useEntra(atraso), transform: `translateY(${(1 - useEntra(atraso)) * 40}px)`}}>
    <Contador valor={valor} atraso={atraso} tam={150} sufixo={sufixo} />
    <div style={{fontFamily: fonte.texto, fontSize: 36, color: cor.suave, marginTop: 12, fontWeight: 600}}>{rotulo}</div>
  </Painel>
);

const Grafico: React.FC<{atraso: number}> = ({atraso}) => {
  const f = useCurrentFrame();
  const d = painel.mes.diario;
  const w = W - 2 * seguro.lado, h = 420;
  const max = Math.max(...d.map((x) => x.pcs)) * 1.1;
  const pts = d.map((x, i) => [(i / (d.length - 1)) * w, h - (x.pcs / max) * h] as const);
  const p = interpolate(f - atraso, [0, 50], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  const linha = pts.map((q, i) => `${i ? 'L' : 'M'}${q[0].toFixed(1)},${q[1].toFixed(1)}`).join(' ');
  const area = `${linha} L${w},${h} L0,${h} Z`;
  const ult = pts[pts.length - 1];
  return (
    <svg width={w} height={h + 60} style={{overflow: 'visible'}}>
      <defs>
        <linearGradient id="ar" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor={cor.rosa} stopOpacity="0.45" /><stop offset="1" stopColor={cor.rosa} stopOpacity="0" /></linearGradient>
        <linearGradient id="ln" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stopColor={cor.rosa} /><stop offset="1" stopColor={cor.laranja} /></linearGradient>
        <clipPath id="rev"><rect x="0" y="-20" width={w * p + 4} height={h + 40} /></clipPath>
      </defs>
      {[0.25, 0.5, 0.75].map((g) => <line key={g} x1={0} x2={w} y1={h * g} y2={h * g} stroke="rgba(255,255,255,0.07)" strokeWidth={2} />)}
      <g clipPath="url(#rev)">
        <path d={area} fill="url(#ar)" />
        <path d={linha} fill="none" stroke="url(#ln)" strokeWidth={7} strokeLinejoin="round" strokeLinecap="round" />
      </g>
      {p > 0.98 && <circle cx={ult[0]} cy={ult[1]} r={14} fill={cor.laranja} stroke="#fff" strokeWidth={4} />}
      <text x={0} y={h + 48} fill={cor.apagado} fontFamily="Inter" fontSize={26}>{d[0].dia.slice(8)}/{d[0].dia.slice(5, 7)}</text>
      <text x={w} y={h + 48} fill={cor.apagado} fontFamily="Inter" fontSize={26} textAnchor="end">{d[d.length - 1].dia.slice(8)}/{d[d.length - 1].dia.slice(5, 7)}</text>
    </svg>
  );
};

const AoVivo: React.FC = () => {
  const f = useCurrentFrame();
  const pulso = (f % 30) / 30;
  return (
    <div style={{display: 'inline-flex', alignItems: 'center', gap: 16}}>
      <div style={{position: 'relative', width: 22, height: 22}}>
        <div style={{position: 'absolute', inset: 0, borderRadius: 11, background: cor.verde}} />
        <div style={{position: 'absolute', inset: -pulso * 22, borderRadius: 40, border: `3px solid ${cor.verde}`, opacity: 1 - pulso}} />
      </div>
      <span style={{fontFamily: fonte.texto, fontWeight: 800, fontSize: 30, letterSpacing: 6, color: cor.verde}}>PICO DO DIA</span>
    </div>
  );
};

const PlacaCard: React.FC<{gpu: string; pcs: number; fps: number; i: number; atraso: number}> = ({gpu, pcs, fps, i, atraso}) => {
  const m = useMola(atraso + i * 6);
  return (
    <Painel style={{display: 'flex', alignItems: 'center', justifyContent: 'space-between', padding: '34px 40px', transform: `translateX(${(1 - m) * 120}px)`, opacity: m}}>
      <div style={{display: 'flex', alignItems: 'center', gap: 28}}>
        <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 64, width: 70, backgroundImage: grad.marca, WebkitBackgroundClip: 'text', color: 'transparent'}}>{i + 1}</div>
        <div>
          <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 56, color: cor.texto, letterSpacing: -1}}>{gpu}</div>
          <div style={{fontFamily: fonte.texto, fontSize: 28, color: cor.suave}}>{fmt(pcs)} PCs em 24 h</div>
        </div>
      </div>
      <div style={{textAlign: 'right'}}>
        <div style={{fontFamily: fonte.mono, fontWeight: 700, fontSize: 54, color: cor.amarelo}}>~{fps}</div>
        <div style={{fontFamily: fonte.texto, fontSize: 24, color: cor.suave}}>FPS</div>
      </div>
    </Painel>
  );
};

const NovoPort: React.FC<{nome: string; desc: string; atraso: number; c1: string; c2: string}> = ({nome, desc, atraso, c1, c2}) => {
  const m = useMola(atraso, {damping: 13});
  return (
    <div style={{position: 'relative', borderRadius: 36, padding: 3, background: `linear-gradient(135deg, ${c1}, ${c2})`, transform: `scale(${0.8 + 0.2 * m}) rotate(${(1 - m) * -4}deg)`, opacity: m}}>
      <div style={{borderRadius: 33, background: 'rgba(14,10,20,0.92)', padding: '48px 52px'}}>
        <Pilula corFundo={`linear-gradient(90deg, ${c1}, ${c2})`} corTexto="#0B0810" style={{fontSize: 24, letterSpacing: 4, fontWeight: 800}}>NOVO</Pilula>
        <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 104, color: cor.texto, letterSpacing: -3, marginTop: 22}}>{nome}</div>
        <div style={{fontFamily: fonte.texto, fontSize: 32, color: cor.suave, marginTop: 6}}>{desc}</div>
      </div>
    </div>
  );
};

export const Boletim: React.FC = () => {
  const {cenas, total} = boletim;
  const c = cenas;
  const b = painel.boletim;
  const L = seguro.lado;
  return (
    <AbsoluteFill style={{background: cor.fundo}}>
      {/* 0 abertura */}
      <Sequence from={c[0].de} durationInFrames={c[0].dura}>
        <ClipCheio id={25} de={2} zoom={[1.18, 1.05]} escurece={0.35} />
        <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
          <Kicker atraso={4}>Edição de {dataBR}</Kicker>
          <div style={{height: 34}} />
          <Titulo texto="Boletim dos Ports" tam={168} atraso={6} passo={5} destaque={['Ports']} />
        </AbsoluteFill>
      </Sequence>
      {/* 1 números reais */}
      <Sequence from={c[1].de} durationInFrames={c[1].dura}>
        <Entrada><ClipCheio id={23} de={1} degradeTopo={0.95} />
          <AbsoluteFill style={{padding: L, paddingTop: 330}}>
            <Kicker atraso={4} corLinha={cor.ciano}>Painel do launcher</Kicker>
            <div style={{height: 26}} />
            <Titulo texto="Os números reais de quem joga." tam={104} atraso={6} destaque={['reais']} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      {/* 2 PCs 24h */}
      <Sequence from={c[2].de} durationInFrames={c[2].dura}>
        <Entrada><Clip id={26} de={140} modo="fundo" escurece={0.55} /><Fundo />
          <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
            <Kicker atraso={2}>Últimas 24 horas</Kicker>
            <div style={{height: 20}} />
            <Contador valor={b.pcs} atraso={18} tam={300} dur={45} />
            <Aparece atraso={24}><div style={{fontFamily: fonte.display, fontWeight: 700, fontSize: 76, color: cor.texto, letterSpacing: -2}}>PCs jogaram</div></Aparece>
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      {/* 3 partidas e horas */}
      <Sequence from={c[3].de} durationInFrames={c[3].dura}>
        <Entrada tipo="sobe"><Clip id={18} de={20} modo="fundo" escurece={0.6} /><Fundo />
          <AbsoluteFill style={{padding: L, justifyContent: 'center', gap: 36}}>
            <Stat valor={b.partidas} rotulo="partidas" atraso={4} />
            <Stat valor={b.horas} rotulo="horas de jogo, somando todo mundo" atraso={44} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      {/* 4 pico online */}
      <Sequence from={c[4].de} durationInFrames={c[4].dura}>
        <Entrada><ClipCheio id={20} de={8} escurece={0.45} degradeBase={0.95} />
          <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
            <AoVivo />
            <div style={{height: 24}} />
            <Contador valor={b.picoOnline} atraso={8} tam={340} />
            <Aparece atraso={14}><div style={{fontFamily: fonte.display, fontWeight: 700, fontSize: 70, color: cor.texto, letterSpacing: -2}}>online ao mesmo tempo</div></Aparece>
            <div style={{height: 26}} />
            <Aparece atraso={40}><Pilula>{fmt(b.picoJogando)} jogando naquele momento</Pilula></Aparece>
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      {/* 5 port do dia */}
      <Sequence from={c[5].de} durationInFrames={c[5].dura}>
        <Entrada><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 290}}>
            <Kicker atraso={2}>Port do dia</Kicker>
            <div style={{height: 26}} />
            <div style={{position: 'relative'}}>
              <Clip id={25} de={60} modo="cartao" />
              <div style={{position: 'absolute', left: 26, bottom: 26}}><Credito {...V['25']} compacto atraso={14} /></div>
            </div>
            <div style={{height: 48}} />
            <Barras atraso={18} passo={4} alturaBarra={30} unidade=" PCs"
              dados={b.ports.slice(0, 4).map((p, i) => ({rotulo: p.port, valor: p.pcs, sub: p.fps ? `~${p.fps} FPS` : undefined, destaque: i === 0}))} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      {/* 6 placas */}
      <Sequence from={c[6].de} durationInFrames={c[6].dura}>
        <Entrada tipo="sobe"><Clip id={12} de={70} modo="fundo" escurece={0.62} /><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 330, gap: 30}}>
            <Kicker atraso={2} corLinha={cor.amarelo}>Placas que mais jogaram</Kicker>
            <div style={{height: 10}} />
            {b.placas.map((p, i) => <PlacaCard key={p.gpu} {...p} i={i} atraso={8} />)}
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      {/* 7 mês */}
      <Sequence from={c[7].de} durationInFrames={c[7].dura}>
        <Entrada><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 300}}>
            <Kicker atraso={2}>Últimos 30 dias</Kicker>
            <div style={{height: 30}} />
            <div style={{display: 'flex', gap: 60}}>
              <div><Contador valor={painel.mes.pcs} atraso={6} tam={128} /><div style={{fontFamily: fonte.texto, fontSize: 32, color: cor.suave, fontWeight: 600}}>PCs</div></div>
              <div><Contador valor={painel.mes.partidas} atraso={14} tam={128} /><div style={{fontFamily: fonte.texto, fontSize: 32, color: cor.suave, fontWeight: 600}}>partidas medidas</div></div>
            </div>
            <div style={{height: 70}} />
            <div style={{fontFamily: fonte.texto, fontSize: 28, color: cor.suave, marginBottom: 20, fontWeight: 600}}>PCs por dia</div>
            <Grafico atraso={20} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      {/* 8 ports novos */}
      <Sequence from={c[8].de} durationInFrames={c[8].dura}>
        <Entrada><Clip id={21} de={95} modo="fundo" escurece={0.55} /><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 320, gap: 40}}>
            <Kicker atraso={2} corLinha={cor.ciano}>Chegaram esta semana</Kicker>
            <NovoPort nome="Yotikz" desc="fork do larp para placas de 8 GB" atraso={30} c1={cor.ciano} c2="#6D5CFF" />
            <NovoPort nome="Project Kovak" desc="fork do VODKA" atraso={60} c1={cor.rosa} c2={cor.laranja} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      {/* 9 encerramento */}
      <Sequence from={c[9].de} durationInFrames={c[9].dura}>
        <Entrada><Encerramento frase="Seu port, sempre atualizado." /></Entrada>
      </Sequence>

      {c.slice(1, 9).map((x, i) => <Flash key={i} em={x.de} />)}
      {c.slice(0, 9).map((x, i) => (
        <Sequence key={i} from={x.de} durationInFrames={x.dura}><Legenda cena={x} /></Sequence>
      ))}
      <Sequence from={0} durationInFrames={c[9].de}>
        <Moldura total={total} serie="Boletim" fonteTxt="Dados anônimos do painel do Launcher do Rafa · gravações enviadas pelos jogadores" />
      </Sequence>
      <Vinheta forca={0.55} />
      <Grao />
      <Voz cenas={c} />
      <Trilha arquivo="audio/trilha-boletim.wav" cenas={c} total={total} />
    </AbsoluteFill>
  );
};
