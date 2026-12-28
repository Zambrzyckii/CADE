const drawingMs = 5000;
const queueMs = 20000;

let worker: Worker | undefined;
let last: Promise<unknown> = Promise.resolve();
let waiting = 0;
let spentMs = 0;

export function draw(text: string, replaced: AbortSignal): Promise<string> {
  waiting++;
  const drawn = drawInTurn(last, text, replaced);
  last = drawn.catch(() => undefined);
  return drawn;
}

async function drawInTurn(before: Promise<unknown>, text: string, replaced: AbortSignal): Promise<string> {
  try {
    await before;

    const limitMs = Math.min(drawingMs, queueMs - spentMs);
    if (replaced.aborted || limitMs <= 0) {
      throw new Error('The diagram is not drawn');
    }

    const started = performance.now();
    try {
      return await drawInWorker(text, limitMs, replaced);
    } finally {
      spentMs += performance.now() - started;
    }
  } finally {
    waiting--;
    if (waiting === 0) {
      spentMs = 0;
    }
  }
}

function drawInWorker(text: string, limitMs: number, replaced: AbortSignal): Promise<string> {
  return new Promise((resolve, reject) => {
    const drawer = (worker ??= new Worker(new URL('./drawing', import.meta.url), { type: 'module' }));
    const stopWatching = () => {
      clearTimeout(timer);
      replaced.removeEventListener('abort', fail);
    };
    const fail = () => {
      stopWatching();
      drawer.terminate();
      worker = undefined;
      reject(new Error('The diagram was not drawn'));
    };
    const timer = setTimeout(fail, limitMs);

    replaced.addEventListener('abort', fail);
    drawer.onerror = fail;
    drawer.onmessage = ({ data }: MessageEvent<string | null>) => {
      if (data === null) {
        fail();
        return;
      }

      stopWatching();
      resolve(data);
    };
    drawer.postMessage(text);
  });
}
