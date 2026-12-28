import { workerQueue } from './worker-queue';

const drawingMs = 5000;
const queueMs = 20000;

const startDrawer = () => new Worker(new URL('./drawing', import.meta.url), { type: 'module' });

export const draw = workerQueue<string, string>(startDrawer, drawingMs, queueMs);
