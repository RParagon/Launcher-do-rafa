// Identidade do Launcher do Rafa (cores tiradas do próprio launcher e do README).
export const FPS = 30;
export const W = 1080;
export const H = 1920;

export const cor = {
  fundo: '#0B0810',
  fundo2: '#140E1C',
  painel: 'rgba(24, 17, 33, 0.78)',
  linha: 'rgba(255, 255, 255, 0.10)',
  texto: '#F5F1FA',
  suave: '#B8B2C6',
  apagado: '#7D7590',
  rosa: '#FF2A6D',
  rosaClaro: '#FF7AA2',
  laranja: '#FFA45C',
  amarelo: '#FFD166',
  ciano: '#24D6C5',
  verde: '#3DDC97',
  roxo: '#8B5CF6',
};

export const grad = {
  marca: `linear-gradient(90deg, ${cor.rosa} 0%, ${cor.laranja} 100%)`,
  frio: `linear-gradient(90deg, ${cor.ciano} 0%, #7C6CFF 55%, ${cor.rosa} 100%)`,
};

export const fonte = {
  display: '"Inter Display", "Inter", sans-serif',
  texto: '"Inter", sans-serif',
  mono: '"JetBrains Mono", monospace',
};

// margens de segurança do Shorts/Reels/TikTok (topo e base têm interface por cima)
export const seguro = {topo: 210, base: 330, lado: 72};

export const fmt = (n: number, casas = 0) =>
  n.toLocaleString('pt-BR', {minimumFractionDigits: casas, maximumFractionDigits: casas});
