import React from 'react';
import {AbsoluteFill, Freeze, Sequence, interpolate, random, useCurrentFrame} from 'remotion';
import {
  Aparece, Barras, Clip, ClipCheio, Contador, Encerramento, Entrada, Flash, Fundo, Grao, Kicker, Legenda, Moldura, Painel, Pilula,
  Titulo, Trilha, Vinheta, Voz, cor, ease, fmt, fonte, grad, seguro, useMola, W,
} from '../comp/base';
import {montar} from '../linha';
import voz from '../dados/voz-autopsia.json';
import painel from '../dados/painel.json';

export const autopsia = montar(voz, {respiro: [0.6, 0.5, 0.6, 0.6, 0.9, 0.6, 0.7, 0.4], fim: 2.2});
const E = painel.erros;
const L = seguro.lado;
const VERMELHO = '#FF4D5E';
// texto do launcher para esse erro (LauncherDoRafa/ErrorReports.cs)
const CONSELHO = 'O Windows ficou sem memória (RAM + memória virtual). Deixe a memória virtual em "Gerenciado pelo sistema" num SSD com uns 30 GB livres e feche o que pesa (navegador, gravação de tela) antes de jogar.';

// o jogo "travando": congela o quadro com falha digital
const Queda: React.FC = () => {
  const f = useCurrentFrame();
  const congela = 16;
  const g = f >= congela ? interpolate(f, [congela, congela + 10], [1, 0.25], {extrapolateRight: 'clamp'}) : 0;
  const desloc = f >= congela && f < congela + 14 ? (random(`g${f}`) - 0.5) * 60 : 0;
  const escuro = interpolate(f, [congela + 6, congela + 30], [0, 0.72], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  const clip = <Clip id={24} de={100} zoom={[1.08, 1.08]} />;
  return (
    <AbsoluteFill>
      <AbsoluteFill style={{transform: `translateX(${desloc}px)`, filter: f >= congela ? `saturate(${1 - g * 0.8}) contrast(1.2)` : undefined}}>
        {f < congela ? clip : <Freeze frame={congela}>{clip}</Freeze>}
      </AbsoluteFill>
      {f >= congela && f < congela + 14 && [0, 1, 2, 3].map((k) => (
        <div key={k} style={{position: 'absolute', left: 0, right: 0, top: random(`y${f}${k}`) * 1920, height: 20 + random(`h${f}${k}`) * 80,
          background: k % 2 ? 'rgba(255,42,109,0.35)' : 'rgba(36,214,197,0.3)', transform: `translateX(${(random(`x${f}${k}`) - 0.5) * 200}px)`, mixBlendMode: 'screen'}} />
      ))}
      <AbsoluteFill style={{background: `rgba(8,5,12,${escuro})`}} />
      <AbsoluteFill style={{backgroundImage: 'repeating-linear-gradient(0deg, rgba(0,0,0,0.25) 0 2px, transparent 2px 5px)', opacity: f >= congela ? 0.6 : 0}} />
    </AbsoluteFill>
  );
};

// janela de log: linhas "esqueleto" (o resto do log) e a linha real destacada
const Terminal: React.FC<{atraso?: number; destacar?: number}> = ({atraso = 0, destacar = 9999}) => {
  const f = useCurrentFrame();
  const n = 13;
  const real = 9;
  const linha = E.oom.linha;
  const vis = Math.floor(interpolate(f - atraso, [0, 40], [0, n], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}));
  const chars = Math.floor(interpolate(f - atraso - 28, [0, 30], [0, linha.length], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}));
  const hl = interpolate(f - destacar, [0, 10], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  const varre = interpolate(f - atraso, [10, 70], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  return (
    <div style={{width: W - 2 * L, borderRadius: 26, overflow: 'hidden', background: '#0E0B13', border: `1px solid ${cor.linha}`, boxShadow: '0 40px 100px rgba(0,0,0,0.6)'}}>
      <div style={{display: 'flex', alignItems: 'center', gap: 12, padding: '20px 26px', borderBottom: `1px solid ${cor.linha}`, background: '#16111D'}}>
        {['#FF5F57', '#FEBC2E', '#28C840'].map((c) => <div key={c} style={{width: 18, height: 18, borderRadius: 9, background: c}} />)}
        <div style={{marginLeft: 16, fontFamily: fonte.mono, fontSize: 24, color: cor.suave}}>log da partida · Old Wolf</div>
      </div>
      <div style={{position: 'relative', padding: '26px 26px 30px'}}>
        {Array.from({length: n}).map((_, i) => {
          const eh = i === real;
          return (
            <div key={i} style={{display: 'flex', alignItems: 'center', gap: 22, height: 50, opacity: i < vis ? 1 : 0}}>
              <span style={{fontFamily: fonte.mono, fontSize: 22, color: cor.apagado, width: 40, textAlign: 'right'}}>{1200 + i * 7}</span>
              {eh ? (
                <span style={{fontFamily: fonte.mono, fontSize: 29, fontWeight: 700, color: hl > 0 ? '#fff' : '#FF8A95', padding: '4px 10px', borderRadius: 8,
                  background: `rgba(255,77,94,${0.35 * hl})`, boxShadow: hl > 0 ? `0 0 0 2px rgba(255,77,94,${hl})` : undefined}}>{linha.slice(0, chars)}</span>
              ) : (
                <span style={{height: 14, borderRadius: 7, width: `${30 + random(`w${i}`) * 60}%`, background: 'rgba(184,178,198,0.16)'}} />
              )}
            </div>
          );
        })}
        <div style={{position: 'absolute', left: 0, right: 0, top: 26 + varre * n * 50, height: 3, background: cor.ciano, boxShadow: `0 0 24px ${cor.ciano}`, opacity: varre < 1 ? 0.9 : 0}} />
      </div>
    </div>
  );
};

// o aviso do launcher depois da queda, com o botão de conserto
const AvisoLauncher: React.FC = () => {
  const f = useCurrentFrame();
  const m = useMola(4);
  const clique = 96;
  const cx = interpolate(f, [40, clique - 6], [820, 420], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  const cy = interpolate(f, [40, clique - 6], [1260, 930], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  const aperta = f >= clique && f < clique + 6;
  const ok = f >= clique + 6;
  return (
    <AbsoluteFill>
      <AbsoluteFill style={{padding: L, paddingTop: 500}}>
        <div style={{transform: `translateY(${(1 - m) * 60}px)`, opacity: m}}>
          <Painel style={{padding: 0, overflow: 'hidden', borderRadius: 30}}>
            <div style={{padding: '40px 44px 44px'}}>
              <div style={{display: 'flex', alignItems: 'center', gap: 16}}>
                <div style={{width: 16, height: 16, borderRadius: 8, background: cor.amarelo}} />
                <div style={{fontFamily: fonte.texto, fontWeight: 800, fontSize: 40, color: cor.amarelo}}>O jogo caiu.</div>
              </div>
              <div style={{fontFamily: fonte.texto, fontSize: 33, lineHeight: 1.42, color: cor.texto, marginTop: 22}}>{CONSELHO}</div>
              <div style={{marginTop: 36, display: 'inline-flex', alignItems: 'center', gap: 14, padding: '24px 36px', borderRadius: 18,
                background: ok ? cor.verde : grad.marca, transform: `scale(${aperta ? 0.95 : 1})`, boxShadow: `0 16px 40px ${ok ? cor.verde : cor.rosa}55`,
                fontFamily: fonte.texto, fontWeight: 800, fontSize: 32, color: '#0B0810', letterSpacing: 1}}>
                {ok ? '✓  AJUSTAR A MEMÓRIA VIRTUAL' : 'AJUSTAR A MEMÓRIA VIRTUAL'}
              </div>
            </div>
          </Painel>
        </div>
        <Aparece atraso={20} style={{marginTop: 26}}>
          <div style={{fontFamily: fonte.texto, fontSize: 24, color: cor.apagado}}>Texto e botão do launcher para esse erro (ErrorReports.cs)</div>
        </Aparece>
      </AbsoluteFill>
      <svg width={60} height={60} viewBox="0 0 24 24" style={{position: 'absolute', left: cx, top: cy, opacity: interpolate(f, [34, 42], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}), filter: 'drop-shadow(0 6px 12px rgba(0,0,0,0.6))'}}>
        <path d="M4 2l16 9.5-7 1.8 4.2 7.4-2.8 1.5-4.2-7.3L5 20z" fill="#fff" stroke="#0B0810" strokeWidth={1.2} />
      </svg>
    </AbsoluteFill>
  );
};

const Rosca: React.FC<{pct: number; atraso: number}> = ({pct, atraso}) => {
  const f = useCurrentFrame();
  const p = interpolate(f - atraso, [0, 40], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  const r = 150, c = 2 * Math.PI * r;
  return (
    <div style={{position: 'relative', width: 380, height: 380}}>
      <svg width={380} height={380} style={{transform: 'rotate(-90deg)'}}>
        <defs><linearGradient id="rg" x1="0" x2="1"><stop offset="0" stopColor={cor.rosa} /><stop offset="1" stopColor={cor.laranja} /></linearGradient></defs>
        <circle cx={190} cy={190} r={r} fill="none" stroke="rgba(255,255,255,0.08)" strokeWidth={36} />
        <circle cx={190} cy={190} r={r} fill="none" stroke="url(#rg)" strokeWidth={36} strokeLinecap="round" strokeDasharray={`${c * pct / 100 * p} ${c}`} />
      </svg>
      <div style={{position: 'absolute', inset: 0, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center'}}>
        <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 104, color: cor.texto, letterSpacing: -4}}>{Math.round(pct * p)}%</div>
        <div style={{fontFamily: fonte.texto, fontSize: 22, color: cor.suave, marginTop: -4, textAlign: 'center', lineHeight: 1.2}}>com causa<br />conhecida</div>
      </div>
    </div>
  );
};

const Pergunta: React.FC = () => {
  const m = useMola(2);
  const tot = E.fechouCedo.reduce((a, b) => a + b.n, 0);
  return (
    <div style={{transform: `translateY(${(1 - m) * 60}px)`, opacity: m}}>
      <Painel style={{padding: '44px 44px 48px'}}>
        <div style={{fontFamily: fonte.texto, fontWeight: 800, fontSize: 44, color: cor.texto}}>Fechou cedo. O que houve?</div>
        <div style={{fontFamily: fonte.texto, fontSize: 28, color: cor.suave, marginTop: 8, marginBottom: 36}}>{fmt(tot)} respostas em 30 dias</div>
        <Barras atraso={40} passo={18} alturaBarra={26}
          dados={E.fechouCedo.map((x) => ({rotulo: x.motivo[0].toUpperCase() + x.motivo.slice(1), valor: x.n, destaque: x.motivo !== 'só testando'}))} />
      </Painel>
    </div>
  );
};

export const Autopsia: React.FC = () => {
  const {cenas: c, total} = autopsia;
  const mes = painel.mes;
  return (
    <AbsoluteFill style={{background: cor.fundo}}>
      <Sequence from={c[0].de} durationInFrames={c[0].dura}>
        <Queda />
        <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
          <Sequence from={22} layout="none">
            <Kicker corLinha={VERMELHO}>Autópsia de um crash</Kicker>
            <div style={{height: 26}} />
            <Titulo texto="O jogo caiu." tam={150} />
            <Titulo texto="E agora?" tam={150} atraso={20} destaque={['agora?']} />
          </Sequence>
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[1].de} durationInFrames={c[1].dura}>
        <Entrada><Clip id={14} de={10} modo="fundo" escurece={0.62} /><Fundo />
          <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
            <Kicker atraso={2}>Acompanhadas em 30 dias</Kicker>
            <div style={{height: 24}} />
            <Contador valor={mes.partidas} atraso={8} tam={220} />
            <Aparece atraso={16}><div style={{fontFamily: fonte.display, fontWeight: 700, fontSize: 68, color: cor.texto, letterSpacing: -2}}>partidas, uma a uma</div></Aparece>
            <div style={{height: 40}} />
            <Aparece atraso={60}><Pilula>{mes.semCair}% terminaram sem cair</Pilula></Aparece>
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[2].de} durationInFrames={c[2].dura}>
        <Entrada><Fundo tom="alerta" />
          <AbsoluteFill style={{padding: L, paddingTop: 320, gap: 40}}>
            <Kicker atraso={2} corLinha={VERMELHO}>Lendo o log</Kicker>
            <Terminal atraso={6} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[3].de} durationInFrames={c[3].dura}>
        <Fundo tom="alerta" />
        <AbsoluteFill style={{padding: L, paddingTop: 320, gap: 40}}>
          <Kicker corLinha={VERMELHO}>Assinatura encontrada</Kicker>
          <Terminal atraso={-200} destacar={4} />
          <div style={{display: 'flex', gap: 24, alignItems: 'stretch'}}>
            <Aparece atraso={20} style={{flex: 1}}><Painel style={{padding: '32px 36px'}}>
              <Contador valor={E.oom.n} atraso={20} tam={110} sufixo="×" />
              <div style={{fontFamily: fonte.texto, fontSize: 26, color: cor.suave}}>no Old Wolf, em {E.oom.pcs} PCs</div>
            </Painel></Aparece>
            <Aparece atraso={70} style={{flex: 1.3}}><Painel style={{padding: '32px 36px', height: '100%', boxSizing: 'border-box', border: `1px solid ${cor.amarelo}66`}}>
              <div style={{fontFamily: fonte.texto, fontSize: 24, color: cor.amarelo, fontWeight: 800, letterSpacing: 3}}>TRADUÇÃO</div>
              <div style={{fontFamily: fonte.display, fontSize: 52, fontWeight: 800, color: cor.texto, marginTop: 8, lineHeight: 1.05}}>O PC ficou sem memória</div>
            </Painel></Aparece>
          </div>
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[4].de} durationInFrames={c[4].dura}>
        <Entrada><Fundo /><AvisoLauncher /></Entrada>
      </Sequence>
      <Sequence from={c[5].de} durationInFrames={c[5].dura}>
        <Entrada><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 290, alignItems: 'center'}}>
            <Kicker atraso={2} style={{alignSelf: 'flex-start'}}>Erros mais comuns do mês</Kicker>
            <div style={{height: 30}} />
            <Rosca pct={E.pctConhecido} atraso={6} />
            <div style={{height: 40}} />
            <Barras atraso={30} passo={4} alturaBarra={18} dados={E.conhecidos.map((k, i) => ({rotulo: k.nome, valor: k.n, destaque: i < 3}))} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[6].de} durationInFrames={c[6].dura}>
        <Entrada><Clip id={13} de={6} modo="fundo" escurece={0.6} /><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 340}}><Pergunta /></AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[7].de} durationInFrames={c[7].dura}>
        <Entrada><Encerramento frase="Cada dado vira correção." /></Entrada>
      </Sequence>

      {[1, 2, 4, 5, 6, 7].map((i) => <Flash key={i} em={c[i].de} />)}
      {c.slice(0, 7).map((x, i) => (
        <Sequence key={i} from={x.de} durationInFrames={x.dura}><Legenda cena={x} y={1478} /></Sequence>
      ))}
      <Sequence from={0} durationInFrames={c[7].de}>
        <Moldura total={total} serie="Bastidores" fonteTxt="Erros reais do painel · 30 dias · dados anônimos do Launcher do Rafa" />
      </Sequence>
      <Vinheta forca={0.55} />
      <Grao />
      <Voz cenas={c} />
      <Trilha arquivo="audio/trilha-autopsia.wav" cenas={c} total={total} alto={0.5} />
    </AbsoluteFill>
  );
};
