import React from 'react';
import {Composition} from 'remotion';
import {FPS, W, H} from './tema';
import {Boletim, boletim} from './videos/Boletim';
import {Rtx4060, rtx4060} from './videos/Rtx4060';
import {Pediram, pediram} from './videos/Pediram';
import {Autopsia, autopsia} from './videos/Autopsia';
import {Arvore, arvore} from './videos/Arvore';
import {Rtx3060, rtx3060} from './videos/Rtx3060';

export const Root: React.FC = () => (
  <>
    <Composition id="boletim" component={Boletim} durationInFrames={boletim.total} fps={FPS} width={W} height={H} />
    <Composition id="rtx4060" component={Rtx4060} durationInFrames={rtx4060.total} fps={FPS} width={W} height={H} />
    <Composition id="pediram" component={Pediram} durationInFrames={pediram.total} fps={FPS} width={W} height={H} />
    <Composition id="autopsia" component={Autopsia} durationInFrames={autopsia.total} fps={FPS} width={W} height={H} />
    <Composition id="arvore" component={Arvore} durationInFrames={arvore.total} fps={FPS} width={W} height={H} />
    <Composition id="rtx3060" component={Rtx3060} durationInFrames={rtx3060.total} fps={FPS} width={W} height={H} />
  </>
);
