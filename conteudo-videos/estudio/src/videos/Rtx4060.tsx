import React from 'react';
import {AbsoluteFill, Sequence, interpolate, useCurrentFrame} from 'remotion';
import {
  Aparece, Barras, Clip, ClipCheio, Contador, Credito, Encerramento, Entrada, Flash, Fundo, Grao, Kicker, Legenda, Moldura, Painel, Pilula,
  Titulo, Trilha, Vinheta, Voz, cor, ease, fmt, fonte, grad, seguro, useMola, W,
} from '../comp/base';
import {montar} from '../linha';
import voz from '../dados/voz-rtx4060.json';
import painel from '../dados/painel.json';

export const rtx4060 = montar(voz, {respiro: [0.55, 0.5, 0.35, 0.55, 0.55, 0.7, 0.55, 0.55, 0.4], fim: 2.2});
const V = painel.videos as Record<string, {nick: string; placa: string; port: string; fps: number | null}>;
const P = painel.rtx4060.ports;
const porNome = (n: string) => P.find((p) => p.port === n)!;
const FAMILIA_LARP = ['VODKA', 'larp', 'Donnie Alpha'];
const L = seguro.lado;

// selo da placa
const SeloPlaca: React.FC<{nome: string}> = ({nome}) => {
  const f = useCurrentFrame();
  const m = useMola(2, {damping: 12});
  const brilho = interpolate(f, [10, 50], [-30, 130], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  return (
    <div style={{position: 'relative', alignSelf: 'flex-start', transform: `scale(${0.7 + 0.3 * m})`, transformOrigin: 'left center', opacity: m}}>
      <div style={{padding: '30px 52px', borderRadius: 28, background: 'linear-gradient(135deg, #1a1422, #0d0a12)', border: '2px solid rgba(118,185,0,0.8)',
        boxShadow: '0 0 80px rgba(118,185,0,0.35), inset 0 0 40px rgba(118,185,0,0.12)', overflow: 'hidden', position: 'relative'}}>
        <div style={{fontFamily: fonte.mono, fontWeight: 700, fontSize: 132, color: '#fff', letterSpacing: -2}}>{nome}</div>
        <div style={{position: 'absolute', top: 0, bottom: 0, left: `${brilho}%`, width: '25%', background: 'linear-gradient(90deg, transparent, rgba(255,255,255,0.22), transparent)', transform: 'skewX(-20deg)'}} />
      </div>
    </div>
  );
};

// pódio: 2º, 1º, 3º
const ALT = {1: 420, 2: 320, 3: 240} as const;
const Podio: React.FC<{revelados: number[]; atraso?: number}> = ({revelados, atraso = 0}) => {
  const f = useCurrentFrame();
  const ordem: (1 | 2 | 3)[] = [2, 1, 3];
  const nomes = {1: 'VODKA', 2: 'larp', 3: 'Donnie Alpha'};
  return (
    <div style={{display: 'flex', alignItems: 'flex-end', gap: 22, height: 620, width: W - 2 * L}}>
      {ordem.map((pos, i) => {
        const sobe = interpolate(f - atraso - i * 4, [0, 22], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
        const rev = revelados.includes(pos);
        const dado = porNome(nomes[pos]);
        const ouro = pos === 1;
        return (
          <div key={pos} style={{flex: 1, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'flex-end'}}>
            <div style={{height: 170, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'flex-end', marginBottom: 18, opacity: rev ? 1 : 0}}>
              <div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: pos === 3 ? 44 : 52, color: cor.texto, textAlign: 'center', lineHeight: 1, letterSpacing: -1}}>{nomes[pos]}</div>
              <div style={{fontFamily: fonte.mono, fontWeight: 700, fontSize: 46, color: ouro ? cor.amarelo : cor.texto, marginTop: 10}}>{fmt(dado.fps, 1)}</div>
              <div style={{fontFamily: fonte.texto, fontSize: 22, color: cor.suave}}>FPS de média</div>
            </div>
            <div style={{width: '100%', height: ALT[pos] * sobe, borderRadius: '26px 26px 8px 8px', position: 'relative', overflow: 'hidden',
              background: rev ? (ouro ? grad.marca : 'linear-gradient(180deg, rgba(255,122,162,0.55), rgba(255,42,109,0.25))') : 'rgba(255,255,255,0.06)',
              border: `1px solid ${rev ? 'rgba(255,255,255,0.25)' : cor.linha}`, boxShadow: rev && ouro ? `0 0 80px ${cor.rosa}77` : undefined}}>
              <div style={{position: 'absolute', top: 24, width: '100%', textAlign: 'center', fontFamily: fonte.display, fontWeight: 800, fontSize: 96,
                color: rev ? 'rgba(11,8,16,0.85)' : 'rgba(255,255,255,0.14)'}}>{rev ? `${pos}º` : '?'}</div>
            </div>
          </div>
        );
      })}
    </div>
  );
};

const CenaPodio: React.FC<{revelados: number[]; clip?: {id: number; de: number; credito?: boolean; nota?: string}; titulo?: string; atrasoPodio?: number}> = ({revelados, clip, titulo, atrasoPodio = 0}) => (
  <AbsoluteFill>
    <Fundo />
    <AbsoluteFill style={{padding: L, paddingTop: 280}}>
      {clip ? (
        <div style={{position: 'relative'}}>
          <Clip id={clip.id} de={clip.de} modo="cartao" />
          <div style={{position: 'absolute', left: 24, bottom: 24}}>
            {clip.credito ? <Credito {...V[String(clip.id)]} compacto /> : <Pilula corFundo="rgba(11,8,16,0.75)" style={{fontSize: 22, fontWeight: 600}}>{clip.nota}</Pilula>}
          </div>
        </div>
      ) : (
        <Aparece><Titulo texto={titulo ?? ''} tam={96} destaque={['pódio']} /></Aparece>
      )}
    </AbsoluteFill>
    <AbsoluteFill style={{padding: L, justifyContent: 'flex-end', paddingBottom: 470}}>
      <Podio revelados={revelados} atraso={atrasoPodio} />
    </AbsoluteFill>
  </AbsoluteFill>
);

export const Rtx4060: React.FC = () => {
  const {cenas: c, total} = rtx4060;
  const vodka = porNome('VODKA');
  const larp = porNome('larp');
  return (
    <AbsoluteFill style={{background: cor.fundo}}>
      <Sequence from={c[0].de} durationInFrames={c[0].dura}>
        <ClipCheio id={17} de={1} zoom={[1.2, 1.06]} escurece={0.3} />
        <AbsoluteFill style={{padding: L, justifyContent: 'center', gap: 40}}>
          <Kicker atraso={2} corLinha="#76B900">Guia por placa</Kicker>
          <Titulo texto="Tem uma" tam={120} atraso={4} />
          <SeloPlaca nome="RTX 4060" />
          <Titulo texto="Esse vídeo é pra você." tam={84} atraso={52} peso={700} />
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[1].de} durationInFrames={c[1].dura}>
        <Entrada><Clip id={21} de={66} modo="fundo" escurece={0.58} /><Fundo />
          <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
            <Kicker atraso={2}>Últimos 30 dias · RTX 4060</Kicker>
            <div style={{height: 24}} />
            <Contador valor={painel.rtx4060.partidas} atraso={10} tam={260} />
            <Aparece atraso={18}><div style={{fontFamily: fonte.display, fontWeight: 700, fontSize: 72, color: cor.texto, letterSpacing: -2}}>partidas pelo launcher</div></Aparece>
            <div style={{height: 30}} />
            <Aparece atraso={34}><Pilula>{P.length} ports com 15 PCs ou mais nessa placa</Pilula></Aparece>
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[2].de} durationInFrames={c[2].dura}>
        <Entrada><CenaPodio revelados={[]} titulo="Um pódio claro." /></Entrada>
      </Sequence>
      <Sequence from={c[3].de} durationInFrames={c[3].dura}>
        <CenaPodio revelados={[3]} atrasoPodio={-60} clip={{id: 21, de: 104, credito: true}} />
      </Sequence>
      <Sequence from={c[4].de} durationInFrames={c[4].dura}>
        <CenaPodio revelados={[3, 2]} atrasoPodio={-60} clip={{id: 17, de: 1, credito: true}} />
        <AbsoluteFill style={{alignItems: 'flex-end', paddingTop: 304, paddingRight: L + 24}}>
          <Aparece atraso={70}><Pilula corFundo="rgba(11,8,16,0.82)" corTexto={cor.ciano}>o mais jogado: {fmt(larp.pcs)} PCs</Pilula></Aparece>
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[5].de} durationInFrames={c[5].dura}>
        <CenaPodio revelados={[3, 2, 1]} atrasoPodio={-60} clip={{id: 25, de: 96, nota: 'Imagem: VODKA numa RTX 3080 (Teuzn)'}} />
        <AbsoluteFill style={{alignItems: 'flex-end', paddingTop: 304, paddingRight: L + 24}}>
          <Aparece atraso={60}><Pilula corFundo="rgba(11,8,16,0.82)" corTexto={cor.amarelo}>{vodka.minutos} min por partida, em média</Pilula></Aparece>
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[6].de} durationInFrames={c[6].dura}>
        <Entrada tipo="sobe"><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 260, gap: 34}}>
            <Kicker atraso={2} corLinha="#76B900">Gravado por jogadores · RTX 4060</Kicker>
            {[{id: 21, de: 112}, {id: 17, de: 10}].map((v, i) => (
              <Aparece key={v.id} atraso={6 + i * 10} y={50}>
                <div style={{position: 'relative'}}>
                  <Clip id={v.id} de={v.de} modo="cartao" />
                  <div style={{position: 'absolute', left: 22, bottom: 22}}><Credito {...V[String(v.id)]} compacto atraso={14 + i * 10} /></div>
                </div>
              </Aparece>
            ))}
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[7].de} durationInFrames={c[7].dura}>
        <Entrada><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 270}}>
            <Kicker atraso={2}>FPS médio em jogo · RTX 4060</Kicker>
            <div style={{height: 24}} />
            <Aparece atraso={6} style={{display: 'flex', gap: 16, marginBottom: 34}}>
              <Pilula corFundo={grad.marca} corTexto="#0B0810" style={{fontSize: 24}}>família larp</Pilula>
              <Pilula style={{fontSize: 24}}>outros ports</Pilula>
            </Aparece>
            <Barras atraso={10} passo={3} alturaBarra={22} casas={1} max={26}
              dados={P.slice(0, 8).map((p) => ({rotulo: p.port, valor: p.fps, destaque: FAMILIA_LARP.includes(p.port)}))} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[8].de} durationInFrames={c[8].dura}>
        <Entrada><Encerramento frase="Baixe e escolha o seu." /></Entrada>
      </Sequence>

      {[1, 2, 6, 7, 8].map((i) => <Flash key={i} em={c[i].de} />)}
      {c.slice(0, 8).map((x, i) => (
        <Sequence key={i} from={x.de} durationInFrames={x.dura}><Legenda cena={x} y={i >= 2 && i <= 6 ? 1478 : undefined} /></Sequence>
      ))}
      <Sequence from={0} durationInFrames={c[8].de}>
        <Moldura total={total} serie="Guia por placa" fonteTxt="FPS médio em jogo · RTX 4060 · 30 dias · ports com 15+ PCs" />
      </Sequence>
      <Vinheta forca={0.5} />
      <Grao />
      <Voz cenas={c} />
      <Trilha arquivo="audio/trilha-rtx4060.wav" cenas={c} total={total} />
    </AbsoluteFill>
  );
};
