import {Config} from '@remotion/cli/config';
Config.setVideoImageFormat('jpeg');
Config.setBrowserExecutable('/opt/pw-browsers/chromium_headless_shell');
Config.setChromiumOpenGlRenderer('swangle');
Config.setConcurrency(4);
