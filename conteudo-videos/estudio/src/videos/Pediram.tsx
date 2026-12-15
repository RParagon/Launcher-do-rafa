import React from 'react';
import {AbsoluteFill, Sequence, interpolate, useCurrentFrame} from 'remotion';
import {
  Aparece, Clip, ClipCheio, Contador, Credito, Encerramento, Entrada, Flash, Fundo, Grao, Kicker, Legenda, Moldura, Pilula,
  Titulo, Trilha, Vinheta, Voz, cor, ease, fmt, fonte, grad, seguro,
} from '../comp/base';
import {Parede, Recado} from '../comp/mural';
import {montar} from '../linha';
import voz from '../dados/voz-pediram.json';
import painel from '../dados/painel.json';

export const pediram = montar(voz, {respiro: [0.6, 1.6, 0.6, 1.8, 0.7, 1.8, 0.6, 0.6, 0.4], fim: 2.2});
const V = painel.videos as Record<string, {nick: string; placa: string; port: string; fps: number | null}>;
const M = painel.mural;
const L = seguro.lado;
const limpa = (s: string) => s.replace(/K{6,}/g, 'KKKKKK');

const CenaRecado: React.FC<{r: {nick: string; msg: string; data: string; reacoes: number}; fundo: number; de: number; rotulo: string}> = ({r, fundo, de, rotulo}) => (
  <AbsoluteFill>
    <Clip id={fundo} de={de} modo="fundo" escurece={0.62} />
    <Fundo />
    <AbsoluteFill style={{padding: L, justifyContent: 'center', gap: 40}}>
      <Kicker atraso={2}>{rotulo}</Kicker>
      <Recado nick={r.nick} msg={limpa(r.msg)} data={r.data} reacoes={r.reacoes} atraso={10} />
    </AbsoluteFill>
  </AbsoluteFill>
);

// medidor: meta de 30 FPS x onde estamos
const Medidor: React.FC<{valor: number; meta: number; atraso: number}> = ({valor, meta, atraso}) => {
  const f = useCurrentFrame();
  const p = interpolate(f - atraso, [0, 40], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  const w = 936;
  return (
    <div style={{width: w}}>
      <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'baseline', marginBottom: 16}}>
        <span style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 120, letterSpacing: -4, backgroundImage: grad.marca, WebkitBackgroundClip: 'text', color: 'transparent'}}>{fmt(valor * p, 1)}</span>
        <span style={{fontFamily: fonte.texto, fontSize: 30, color: cor.suave}}>meta: <b style={{color: cor.texto}}>{meta} FPS</b></span>
      </div>
      <div style={{position: 'relative', height: 40, borderRadius: 20, background: 'rgba(255,255,255,0.08)'}}>
        <div style={{width: `${(valor / meta) * 100 * p}%`, height: '100%', borderRadius: 20, background: grad.marca, boxShadow: `0 0 40px ${cor.rosa}66`}} />
        <div style={{position: 'absolute', right: 0, top: -14, bottom: -14, width: 4, borderRadius: 2, background: cor.amarelo}} />
      </div>
      <div style={{fontFamily: fonte.texto, fontSize: 28, color: cor.suave, marginTop: 18}}>VODKA na RTX 3060 · FPS médio de {fmt(painel.rtx3060.ports[0].pcs)} PCs</div>
    </div>
  );
};

export const Pediram: React.FC = () => {
  const {cenas: c, total} = pediram;
  return (
    <AbsoluteFill style={{background: cor.fundo}}>
      <Sequence from={c[0].de} durationInFrames={c[0].dura}>
        <Fundo />
        <Parede itens={M.parede} opacidade={0.35} />
        <AbsoluteFill style={{background: 'radial-gradient(ellipse 90% 50% at 50% 50%, rgba(11,8,16,0.92) 30%, rgba(11,8,16,0.3) 100%)'}} />
        <AbsoluteFill style={{padding: L, justifyContent: 'center'}}>
          <Titulo texto="Vocês pediram." tam={150} atraso={4} />
          <Titulo texto="A gente ouviu." tam={150} atraso={36} destaque={['ouviu.']} />
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[1].de} durationInFrames={c[1].dura}>
        <Entrada><CenaRecado r={M.manoChorao} fundo={18} de={30} rotulo={`Pedido · ${M.manoChorao.data}`} /></Entrada>
      </Sequence>
      <Sequence from={c[2].de} durationInFrames={c[2].dura}>
        <Entrada><ClipCheio id={26} de={150} zoom={[1.12, 1.02]} escurece={0.4} degradeTopo={0.95} />
          <AbsoluteFill style={{padding: L, paddingTop: 300}}>
            <Aparece atraso={2}><Pilula corFundo={grad.marca} corTexto="#0B0810" style={{fontSize: 26, letterSpacing: 3, fontWeight: 800}}>PEDIDO ATENDIDO</Pilula></Aparece>
            <div style={{height: 24}} />
            <Titulo texto="VODKA chegou." tam={128} atraso={6} destaque={['VODKA']} />
            <div style={{height: 56}} />
            <Contador valor={painel.boletim.ports[0].pcs} atraso={60} tam={170} />
            <Aparece atraso={66}><div style={{fontFamily: fonte.display, fontWeight: 700, fontSize: 52, color: cor.texto}}>PCs ontem · o port mais jogado</div></Aparece>
          </AbsoluteFill>
          <AbsoluteFill style={{padding: L, justifyContent: 'flex-end', paddingBottom: 560}}>
            <Credito {...V['26']} atraso={20} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[3].de} durationInFrames={c[3].dura}>
        <Entrada><CenaRecado r={M.tasca} fundo={22} de={40} rotulo={`Desafio · ${M.tasca.data}`} /></Entrada>
      </Sequence>
      <Sequence from={c[4].de} durationInFrames={c[4].dura}>
        <Entrada><ClipCheio id={24} de={58} zoom={[1.1, 1.0]} escurece={0.35} degradeTopo={0.95} />
          <AbsoluteFill style={{padding: L, paddingTop: 300}}>
            <Aparece atraso={2}><Pilula corFundo={grad.marca} corTexto="#0B0810" style={{fontSize: 26, letterSpacing: 3, fontWeight: 800}}>DESAFIO ACEITO</Pilula></Aparece>
            <div style={{height: 24}} />
            <Titulo texto="Old Wolf na RX 580." tam={112} atraso={6} destaque={['RX', '580.']} />
            <Titulo texto="No limite, mas roda." tam={64} atraso={70} peso={600} style={{marginTop: 18, color: cor.suave}} />
          </AbsoluteFill>
          <AbsoluteFill style={{padding: L, justifyContent: 'flex-end', paddingBottom: 560}}>
            <Credito {...V['24']} atraso={20} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[5].de} durationInFrames={c[5].dura}>
        <Entrada><CenaRecado r={M.allan} fundo={16} de={30} rotulo={`Sonho · ${M.allan.data}`} /></Entrada>
      </Sequence>
      <Sequence from={c[6].de} durationInFrames={c[6].dura}>
        <Entrada><Fundo />
          <AbsoluteFill style={{padding: L, paddingTop: 280, gap: 50}}>
            <div style={{position: 'relative'}}>
              <Clip id={27} de={30} modo="cartao" />
              <div style={{position: 'absolute', left: 22, bottom: 22}}><Credito {...V['27']} compacto /></div>
            </div>
            <Kicker atraso={10} corLinha={cor.amarelo}>Ainda não é 30. Mas está perto.</Kicker>
            <Medidor valor={painel.rtx3060.ports[0].fps} meta={30} atraso={16} />
          </AbsoluteFill>
        </Entrada>
      </Sequence>
      <Sequence from={c[7].de} durationInFrames={c[7].dura}>
        <Fundo />
        <Parede itens={M.parede} opacidade={0.6} velocidade={2.2} />
        <AbsoluteFill style={{background: 'radial-gradient(ellipse 80% 40% at 50% 46%, rgba(11,8,16,0.95) 35%, rgba(11,8,16,0.1) 100%)'}} />
        <AbsoluteFill style={{padding: L, justifyContent: 'center', alignItems: 'center'}}>
          <Contador valor={M.total} atraso={4} tam={320} />
          <Aparece atraso={10}><div style={{fontFamily: fonte.display, fontWeight: 800, fontSize: 80, color: cor.texto, letterSpacing: -2, textAlign: 'center'}}>recados no mural</div></Aparece>
          <div style={{height: 30}} />
          <Aparece atraso={60}><div style={{fontFamily: fonte.texto, fontSize: 36, color: cor.suave, textAlign: 'center'}}>ideia → teste → versão nova</div></Aparece>
        </AbsoluteFill>
      </Sequence>
      <Sequence from={c[8].de} durationInFrames={c[8].dura}>
        <Entrada><Encerramento frase="Continue mandando." sub="o mural fica dentro do launcher" /></Entrada>
      </Sequence>

      {[1, 2, 3, 4, 5, 6, 7, 8].map((i) => <Flash key={i} em={c[i].de} />)}
      {c.slice(0, 8).map((x, i) => (
        <Sequence key={i} from={x.de} durationInFrames={x.dura}><Legenda cena={x} y={1478} /></Sequence>
      ))}
      <Sequence from={0} durationInFrames={c[8].de}>
        <Moldura total={total} serie="Mural" fonteTxt="Recados reais do mural do Launcher do Rafa · gravações enviadas pelos jogadores" />
      </Sequence>
      <Vinheta forca={0.5} />
      <Grao />
      <Voz cenas={c} />
      <Trilha arquivo="audio/trilha-pediram.wav" cenas={c} total={total} alto={0.5} baixo={0.16} />
    </AbsoluteFill>
  );
};
