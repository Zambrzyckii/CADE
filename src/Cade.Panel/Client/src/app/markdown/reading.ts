import { type TextToRead, lex } from './lex';

addEventListener('message', ({ data }: MessageEvent<TextToRead>) => {
  postMessage(lex(data.text, data.pictures, data.breaks));
});
