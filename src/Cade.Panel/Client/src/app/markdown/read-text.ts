import type { TextToRead } from './lex';
import type { Block } from './nodes';
import { workerQueue } from './worker-queue';

const textMs = 2000;
const queueMs = 10000;

const startReader = () => new Worker(new URL('./reading', import.meta.url), { type: 'module' });

export const readText = workerQueue<TextToRead, Block[]>(startReader, textMs, queueMs);
