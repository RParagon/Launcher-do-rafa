import React from 'react';
import {
  AbsoluteFill, Audio, Img, OffthreadVideo, Sequence, interpolate, spring, staticFile, useCurrentFrame, useVideoConfig, Easing,
} from 'remotion';
import {cor, fonte, grad, seguro, W, H, FPS, fmt} from '../tema';
import type {Cena} from '../linha';

export const ease = Easing.bezier(0.22, 1, 0.36, 1); // saída suave (easeOutQuint-ish)
export const easeIn = Easing.bezier(0.64, 0, 0.78, 0);

export const useEntra = (atraso = 0, dur = 18) => {
  const f = useCurrentFrame();
  return interpolate(f - atraso, [0, dur], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
};

export const useMola = (atraso = 0, cfg: {damping?: number; mass?: number; stiffness?: number} = {}) => {
  const f = useCurrentFrame();
  const {fps} = useVideoConfig();
  return spring({frame: f - atraso, fps, config: {damping: 16, mass: 0.7, stiffness: 140, ...cfg}});
};

/* ---------------- fundo ---------------- */
export const Grao: React.FC<{forca?: number}> = ({forca = 0.07}) => {
  const f = useCurrentFrame();
  const seed = f % 7;
  return (
    <AbsoluteFill style={{opacity: forca, mixBlendMode: 'overlay', pointerEvents: 'none'}}>
      <svg width={W} height={H}>
        <filter id={`g${seed}`}>
          <feTurbulence type="fractalNoise" baseFrequency="0.9" numOctaves="2" seed={seed} stitchTiles="stitch" />
          <feColorMatrix type="saturate" values="0" />
        </filter>
        <rect width="100%" height="100%" filter={`url(#g${seed})`} />
      </svg>
    </AbsoluteFill>
  );
};

export const Vinheta: React.FC<{forca?: number}> = ({forca = 0.75}) => (
  <AbsoluteFill style={{background: `radial-gradient(ellipse 120% 85% at 50% 45%, transparent 45%, rgba(5,3,8,${forca}) 100%)`, pointerEvents: 'none'}} />
);

export const Fundo: React.FC<{tom?: 'marca' | 'frio' | 'alerta'}> = ({tom = 'marca'}) => {
  const f = useCurrentFrame();
  const a = Math.sin(f / 90) * 60;
  const b = Math.cos(f / 110) * 80;
  const c1 = tom === 'frio' ? cor.ciano : tom === 'alerta' ? '#FF3B3B' : cor.rosa;
  const c2 = tom === 'frio' ? '#6D5CFF' : tom === 'alerta' ? cor.laranja : cor.ciano;
  return (
    <AbsoluteFill style={{background: cor.fundo}}>
      <AbsoluteFill style={{background: `radial-gradient(circle 760px at ${280 + a}px ${380 + b}px, ${c1}33, transparent 70%)`}} />
      <AbsoluteFill style={{background: `radial-gradient(circle 820px at ${860 - b}px ${1500 + a}px, ${c2}2b, transparent 70%)`}} />
      <AbsoluteFill style={{
        backgroundImage: 'linear-gradient(rgba(255,255,255,0.035) 1px, transparent 1px), linear-gradient(90deg, rgba(255,255,255,0.035) 1px, transparent 1px)',
        backgroundSize: '72px 72px', backgroundPosition: `0 ${(f * 0.6) % 72}px`,
        maskImage: 'radial-gradient(ellipse 80% 60% at 50% 50%, black 30%, transparent 85%)',
      }} />
    </AbsoluteFill>
  );
};

/* ---------------- gameplay ---------------- */
type ClipProps = {
  id: number | string; de?: number; modo?: 'cheio' | 'cartao' | 'fundo'; zoom?: [number, number];
  foco?: [number, number]; style?: React.CSSProperties; raio?: number; largura?: number; escurece?: number; velocidade?: number;
};
export const Clip: React.FC<ClipProps> = ({id, de = 0, modo = 'cheio', zoom = [1.06, 1.16], foco = [50, 50], style, raio = 28, largura = W - 2 * seguro.lado, escurece = 0, velocidade = 1}) => {
  const f = useCurrentFrame();
  const {durationInFrames} = useVideoConfig();
  const z = interpolate(f, [0, durationInFrames], zoom, {extrapolateRight: 'clamp'});
  const video = (
    <OffthreadVideo
      src={staticFile(`clips/${id}.mp4`)} startFrom={Math.round(de * FPS)} muted playbackRate={velocidade}
      style={{width: '100%', height: '100%', objectFit: 'cover', objectPosition: `${foco[0]}% ${foco[1]}%`, transform: `scale(${z})`}}
    />
  );
  if (modo === 'cartao') {
    const h = Math.round(largura * 9 / 16);
    return (
      <div style={{width: largura, height: h, borderRadius: raio, overflow: 'hidden', position: 'relative',
        boxShadow: '0 40px 90px rgba(0,0,0,0.55), 0 0 0 1px rgba(255,255,255,0.12)', ...style}}>
        {video}
        {escurece > 0 && <AbsoluteFill style={{background: `rgba(8,5,12,${escurece})`}} />}
      </div>
    );
  }
  return (
    <AbsoluteFill style={{overflow: 'hidden', ...(modo === 'fundo' ? {filter: 'blur(26px) saturate(1.2)', transform: 'scale(1.15)'} : {}), ...style}}>
      {video}
      {escurece > 0 && <AbsoluteFill style={{background: `rgba(8,5,12,${escurece})`}} />}
    </AbsoluteFill>
  );
};

// gameplay em tela cheia com degradê para o texto ler bem em cima e embaixo
export const ClipCheio: React.FC<ClipProps & {degradeTopo?: number; degradeBase?: number}> = ({degradeTopo = 0.75, degradeBase = 0.92, ...p}) => (
  <AbsoluteFill>
    <Clip {...p} modo="cheio" />
    <AbsoluteFill style={{background: `linear-gradient(180deg, rgba(8,5,12,${degradeTopo}) 0%, rgba(8,5,12,${degradeTopo * 0.35}) 34%, rgba(8,5,12,0) 52%, rgba(8,5,12,${degradeBase}) 82%)`}} />
  </AbsoluteFill>
);

/* ---------------- texto ---------------- */
export const Kicker: React.FC<{children: React.ReactNode; atraso?: number; corLinha?: string; style?: React.CSSProperties}> = ({children, atraso = 0, corLinha = cor.rosa, style}) => {
  const p = useEntra(atraso, 16);
  return (
    <div style={{display: 'flex', alignItems: 'center', gap: 18, opacity: p, transform: `translateY(${(1 - p) * 14}px)`, ...style}}>
      <div style={{width: 56 * p, height: 4, borderRadius: 2, background: corLinha}} />
      <div style={{fontFamily: fonte.texto, fontWeight: 700, fontSize: 30, letterSpacing: 6, textTransform: 'uppercase', color: cor.suave, textShadow: '0 2px 12px rgba(0,0,0,0.8)'}}>{children}</div>
    </div>
  );
};

// título com revelação palavra a palavra (máscara de baixo para cima)
export const Titulo: React.FC<{texto: string; tam?: number; atraso?: number; passo?: number; destaque?: string[]; style?: React.CSSProperties; peso?: number; alinhar?: 'left' | 'center'}> = ({texto, tam = 112, atraso = 0, passo = 3, destaque = [], style, peso = 800, alinhar = 'left'}) => {
  const f = useCurrentFrame();
  const palavras = texto.split(' ');
  return (
    <div style={{fontFamily: fonte.display, fontWeight: peso, fontSize: tam, lineHeight: 1.02, letterSpacing: -tam * 0.03, color: cor.texto,
      display: 'flex', flexWrap: 'wrap', justifyContent: alinhar === 'center' ? 'center' : 'flex-start', columnGap: tam * 0.26,
      textShadow: '0 6px 40px rgba(0,0,0,0.55)', ...style}}>
      {palavras.map((w, i) => {
        const p = interpolate(f - atraso - i * passo, [0, 16], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
        const ehDestaque = destaque.includes(w.replace(/[.,:?!]/g, ''));
        return (
          <span key={i} style={{display: 'inline-block', overflow: 'hidden', paddingBottom: tam * 0.12, marginBottom: -tam * 0.12}}>
            <span style={{display: 'inline-block', transform: `translateY(${(1 - p) * 105}%)`,
              ...(ehDestaque ? {backgroundImage: grad.marca, WebkitBackgroundClip: 'text', color: 'transparent'} : {})}}>{w}</span>
          </span>
        );
      })}
    </div>
  );
};

export const Contador: React.FC<{valor: number; casas?: number; atraso?: number; dur?: number; tam?: number; sufixo?: string; prefixo?: string; corTexto?: string; gradiente?: boolean; style?: React.CSSProperties}> = ({valor, casas = 0, atraso = 0, dur = 40, tam = 220, sufixo = '', prefixo = '', corTexto = cor.texto, gradiente = true, style}) => {
  const f = useCurrentFrame();
  const p = interpolate(f - atraso, [0, dur], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: Easing.bezier(0.16, 1, 0.3, 1)});
  const ent = interpolate(f - atraso, [0, 12], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  return (
    <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: tam, lineHeight: 0.95, letterSpacing: -tam * 0.04,
      fontVariantNumeric: 'tabular-nums', opacity: ent, transform: `translateY(${(1 - ent) * 30}px)`,
      ...(gradiente ? {backgroundImage: grad.marca, WebkitBackgroundClip: 'text', color: 'transparent'} : {color: corTexto}), ...style}}>
      {prefixo}{fmt(valor * p, casas)}{sufixo}
    </div>
  );
};

/* ---------------- legenda (karaokê) ---------------- */
const blocos = (cena: Cena) => {
  const out: {de: number; ate: number; palavras: Cena['palavras']}[] = [];
  let atual: Cena['palavras'] = [];
  let chars = 0;
  const fecha = () => {
    if (!atual.length) return;
    const ult = atual[atual.length - 1];
    out.push({de: atual[0].t, ate: ult.t + ult.d, palavras: atual});
    atual = []; chars = 0;
  };
  const txt = cena.texto;
  let pos = 0;
  cena.palavras.forEach((p) => {
    const idx = txt.indexOf(p.w, pos);
    const depois = idx >= 0 ? txt.slice(idx + p.w.length, idx + p.w.length + 1) : '';
    if (idx >= 0) pos = idx + p.w.length;
    atual.push(p);
    chars += p.w.length + 1;
    if (chars > 20 || /[.,:?!]/.test(depois) || atual.length >= 4) fecha();
  });
  fecha();
  // cada bloco fica até o próximo começar
  out.forEach((b, i) => { b.ate = i < out.length - 1 ? out[i + 1].de : b.ate + 0.5; });
  return out;
};

export const Legenda: React.FC<{cena: Cena; y?: number; tam?: number}> = ({cena, y = H - seguro.base - 150, tam = 62}) => {
  const f = useCurrentFrame(); // relativo ao início da cena
  const t = (f - (cena.falaDe - cena.de)) / FPS;
  const bs = blocos(cena);
  const b = bs.find((x) => t >= x.de - 0.05 && t < x.ate);
  if (!b) return null;
  const entra = interpolate(t - b.de, [-0.05, 0.12], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  return (
    <div style={{position: 'absolute', left: seguro.lado, right: seguro.lado, top: y, display: 'flex', justifyContent: 'center'}}>
      <div style={{display: 'flex', flexWrap: 'wrap', justifyContent: 'center', columnGap: 16, rowGap: 6, transform: `scale(${0.92 + 0.08 * entra}) translateY(${(1 - entra) * 16}px)`, opacity: entra}}>
        {b.palavras.map((p, i) => {
          const ativa = t >= p.t - 0.03;
          const agora = t >= p.t - 0.03 && t < p.t + p.d + 0.08;
          return (
            <span key={i} style={{fontFamily: fonte.display, fontWeight: 800, fontSize: tam, letterSpacing: -1, lineHeight: 1.1,
              color: agora ? '#fff' : ativa ? cor.texto : 'rgba(245,241,250,0.42)',
              textShadow: '0 4px 24px rgba(0,0,0,0.85), 0 2px 4px rgba(0,0,0,0.9)',
              position: 'relative', padding: '2px 10px'}}>
              {agora && <span style={{position: 'absolute', inset: '6px 0 4px 0', borderRadius: 14, background: grad.marca, zIndex: -1, opacity: 0.95}} />}
              {p.w}
            </span>
          );
        })}
      </div>
    </div>
  );
};

/* ---------------- moldura (marca, progresso, fonte) ---------------- */
export const Moldura: React.FC<{total: number; fonteTxt?: string; serie?: string}> = ({total, fonteTxt, serie}) => {
  const f = useCurrentFrame();
  const p = f / total;
  const ent = interpolate(f, [6, 24], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  return (
    <AbsoluteFill style={{pointerEvents: 'none'}}>
      <div style={{position: 'absolute', top: 120, left: seguro.lado, right: seguro.lado, height: 5, borderRadius: 3, background: 'rgba(255,255,255,0.14)'}}>
        <div style={{width: `${p * 100}%`, height: '100%', borderRadius: 3, background: grad.marca}} />
      </div>
      <div style={{position: 'absolute', top: 146, left: seguro.lado, right: seguro.lado, display: 'flex', justifyContent: 'space-between', alignItems: 'center', opacity: ent}}>
        <Img src={staticFile('marca/logo-horizontal.png')} style={{height: 54}} />
        {serie && <div style={{fontFamily: fonte.texto, fontWeight: 700, fontSize: 24, letterSpacing: 4, color: cor.suave, textTransform: 'uppercase',
          padding: '10px 18px', borderRadius: 999, border: `1px solid ${cor.linha}`, background: 'rgba(11,8,16,0.55)'}}>{serie}</div>}
      </div>
      {fonteTxt && <div style={{position: 'absolute', bottom: 150, left: seguro.lado, right: seguro.lado, textAlign: 'center',
        fontFamily: fonte.texto, fontSize: 22, color: 'rgba(184,178,198,0.75)', opacity: ent, letterSpacing: 0.3}}>{fonteTxt}</div>}
    </AbsoluteFill>
  );
};

/* ---------------- crédito de quem gravou ---------------- */
export const Credito: React.FC<{nick: string; placa: string; port: string; fps?: number | null; atraso?: number; style?: React.CSSProperties; compacto?: boolean}> = ({nick, placa, port, fps, atraso = 6, style, compacto}) => {
  const p = useMola(atraso);
  return (
    <div style={{display: 'inline-flex', alignItems: 'center', gap: 16, padding: compacto ? '12px 18px' : '16px 24px', borderRadius: 20,
      background: 'rgba(11,8,16,0.72)', border: `1px solid ${cor.linha}`, backdropFilter: 'blur(12px)',
      transform: `translateX(${(1 - p) * -40}px)`, opacity: p, ...style}}>
      <div style={{width: 12, height: 12, borderRadius: 6, background: cor.rosa, boxShadow: `0 0 16px ${cor.rosa}`}} />
      <div style={{fontFamily: fonte.texto, color: cor.texto, fontSize: compacto ? 24 : 28, lineHeight: 1.25}}>
        <div style={{fontWeight: 700}}>{nick}<span style={{color: cor.suave, fontWeight: 500}}> · {placa}</span></div>
        <div style={{color: cor.suave, fontSize: compacto ? 20 : 23, fontFamily: fonte.mono}}>
          {port}{fps ? <span style={{color: cor.amarelo}}>{`  ${fmt(fps, 1)} FPS`}</span> : null}
        </div>
      </div>
    </div>
  );
};

/* ---------------- áudio ---------------- */
export const Voz: React.FC<{cenas: Cena[]}> = ({cenas}) => (
  <>
    {cenas.map((c, i) => (
      <Sequence key={i} from={c.falaDe} durationInFrames={c.falaAte - c.falaDe + 15}>
        <Audio src={staticFile(c.arquivo)} volume={1} />
      </Sequence>
    ))}
  </>
);

// trilha com "ducking": abaixa enquanto a voz fala
export const Trilha: React.FC<{arquivo: string; cenas: Cena[]; total: number; alto?: number; baixo?: number}> = ({arquivo, cenas, total, alto = 0.55, baixo = 0.17}) => (
  <Audio src={staticFile(arquivo)} volume={(f) => {
    let v = alto;
    for (const c of cenas) {
      const a = interpolate(f, [c.falaDe - 8, c.falaDe, c.falaAte, c.falaAte + 12], [0, 1, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
      v = Math.min(v, alto - (alto - baixo) * a);
    }
    const fim = interpolate(f, [total - 45, total], [1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
    return v * fim;
  }} />
);

/* ---------------- transição entre cenas ---------------- */
export const Entrada: React.FC<{children: React.ReactNode; tipo?: 'sobe' | 'zoom' | 'nada'; dur?: number}> = ({children, tipo = 'zoom', dur = 10}) => {
  const f = useCurrentFrame();
  const p = interpolate(f, [0, dur], [0, 1], {extrapolateRight: 'clamp', easing: ease});
  if (tipo === 'nada') return <AbsoluteFill>{children}</AbsoluteFill>;
  const tr = tipo === 'zoom' ? `scale(${1.06 - 0.06 * p})` : `translateY(${(1 - p) * 80}px)`;
  return <AbsoluteFill style={{opacity: p, transform: tr, filter: p < 1 ? `blur(${(1 - p) * 10}px)` : undefined}}>{children}</AbsoluteFill>;
};

// brilho rápido no corte (light leak)
export const Flash: React.FC<{em: number}> = ({em}) => {
  const f = useCurrentFrame();
  const o = interpolate(f - em, [-3, 0, 8], [0, 0.55, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  if (o <= 0) return null;
  return <AbsoluteFill style={{background: `radial-gradient(circle at 70% 30%, ${cor.laranja}, ${cor.rosa}88 40%, transparent 75%)`, opacity: o, mixBlendMode: 'screen'}} />;
};

/* ---------------- cartão / pílula ---------------- */
export const Painel: React.FC<{children: React.ReactNode; style?: React.CSSProperties}> = ({children, style}) => (
  <div style={{background: cor.painel, border: `1px solid ${cor.linha}`, borderRadius: 32, padding: 40, backdropFilter: 'blur(18px)',
    boxShadow: '0 30px 80px rgba(0,0,0,0.45)', ...style}}>{children}</div>
);

export const Pilula: React.FC<{children: React.ReactNode; corFundo?: string; corTexto?: string; style?: React.CSSProperties}> = ({children, corFundo = 'rgba(255,255,255,0.08)', corTexto = cor.texto, style}) => (
  <span style={{display: 'inline-flex', alignItems: 'center', gap: 10, padding: '10px 20px', borderRadius: 999, background: corFundo, color: corTexto,
    fontFamily: fonte.texto, fontWeight: 700, fontSize: 26, ...style}}>{children}</span>
);

/* ---------------- barras horizontais ---------------- */
export type Barra = {rotulo: string; valor: number; sub?: string; destaque?: boolean};
export const Barras: React.FC<{dados: Barra[]; max?: number; casas?: number; unidade?: string; atraso?: number; passo?: number; largura?: number; alturaBarra?: number}> = ({dados, max, casas = 0, unidade = '', atraso = 0, passo = 5, largura = W - 2 * seguro.lado, alturaBarra = 64}) => {
  const f = useCurrentFrame();
  const m = max ?? Math.max(...dados.map((d) => d.valor));
  return (
    <div style={{display: 'flex', flexDirection: 'column', gap: 26, width: largura}}>
      {dados.map((d, i) => {
        const p = interpolate(f - atraso - i * passo, [0, 30], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
        const ent = interpolate(f - atraso - i * passo, [0, 10], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
        return (
          <div key={i} style={{opacity: ent}}>
            <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'baseline', marginBottom: 10, fontFamily: fonte.texto}}>
              <span style={{fontSize: 34, fontWeight: 700, color: d.destaque ? cor.texto : cor.suave}}>{d.rotulo}
                {d.sub && <span style={{fontSize: 24, fontWeight: 500, color: cor.apagado}}>{'  ' + d.sub}</span>}</span>
              <span style={{fontFamily: fonte.mono, fontSize: 36, fontWeight: 700, color: d.destaque ? cor.amarelo : cor.texto}}>{fmt(d.valor * p, casas)}{unidade}</span>
            </div>
            <div style={{height: alturaBarra, borderRadius: alturaBarra / 2, background: 'rgba(255,255,255,0.07)', overflow: 'hidden'}}>
              <div style={{height: '100%', width: `${(d.valor / m) * 100 * p}%`, borderRadius: alturaBarra / 2,
                background: d.destaque ? grad.marca : 'linear-gradient(90deg, rgba(184,178,198,0.55), rgba(184,178,198,0.3))',
                boxShadow: d.destaque ? `0 0 40px ${cor.rosa}66` : undefined}} />
            </div>
          </div>
        );
      })}
    </div>
  );
};

/* ---------------- encerramento ---------------- */
export const Encerramento: React.FC<{frase: string; sub?: string}> = ({frase, sub = 'grátis e open-source · Windows e Linux'}) => {
  const f = useCurrentFrame();
  const logo = useMola(4, {damping: 14});
  const brilho = interpolate(f, [0, 60], [-40, 140], {extrapolateRight: 'clamp'});
  return (
    <AbsoluteFill style={{alignItems: 'center', justifyContent: 'center'}}>
      <Fundo />
      <div style={{position: 'relative', transform: `scale(${0.85 + 0.15 * logo})`, opacity: logo}}>
        <Img src={staticFile('marca/icon.png')} style={{width: 300, height: 300, borderRadius: 64, boxShadow: `0 40px 120px ${cor.rosa}55`}} />
        <div style={{position: 'absolute', inset: 0, borderRadius: 64, overflow: 'hidden', mixBlendMode: 'screen'}}>
          <div style={{position: 'absolute', top: 0, bottom: 0, left: `${brilho}%`, width: '30%', background: 'linear-gradient(90deg, transparent, rgba(255,255,255,0.35), transparent)', transform: 'skewX(-20deg)'}} />
        </div>
      </div>
      <div style={{height: 60}} />
      <Aparece atraso={14}><Img src={staticFile('marca/logo-wordmark.png')} style={{width: 760, display: 'block'}} /></Aparece>
      <div style={{height: 54}} />
      <Titulo texto={frase} tam={64} atraso={22} alinhar="center" peso={700} style={{maxWidth: 900}} />
      <div style={{height: 46}} />
      <Aparece atraso={40} style={{display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 18}}>
        <Pilula corFundo={grad.marca} style={{fontSize: 32, padding: '18px 36px'}}>launcherdorafa.netlify.app</Pilula>
        <div style={{fontFamily: fonte.texto, fontSize: 26, color: cor.suave}}>{sub}</div>
      </Aparece>
    </AbsoluteFill>
  );
};

export {cor, fonte, grad, seguro, W, H, FPS, fmt};

// aparece suave (use dentro de uma Sequence: o tempo é relativo a ela)
export const Aparece: React.FC<{atraso?: number; children: React.ReactNode; style?: React.CSSProperties; y?: number}> = ({atraso = 0, children, style, y = 24}) => {
  const p = useEntra(atraso);
  return <div style={{opacity: p, transform: `translateY(${(1 - p) * y}px)`, ...style}}>{children}</div>;
};
