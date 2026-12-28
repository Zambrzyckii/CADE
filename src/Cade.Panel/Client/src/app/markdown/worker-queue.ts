export function workerQueue<Message, Answer>(startWorker: () => Worker, oneMs: number, allMs: number) {
  let worker: Worker | undefined;
  let last: Promise<unknown> = Promise.resolve();
  let waiting = 0;
  let spentMs = 0;

  async function answerInTurn(before: Promise<unknown>, message: Message, replaced: AbortSignal): Promise<Answer> {
    try {
      await before;

      const limitMs = Math.min(oneMs, allMs - spentMs);
      if (replaced.aborted || limitMs <= 0) {
        throw new Error('The worker is not asked');
      }

      const started = performance.now();
      try {
        return await answerInWorker(message, limitMs, replaced);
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

  function answerInWorker(message: Message, limitMs: number, replaced: AbortSignal): Promise<Answer> {
    return new Promise((resolve, reject) => {
      const asked = (worker ??= startWorker());
      const stopWatching = () => {
        clearTimeout(timer);
        replaced.removeEventListener('abort', fail);
      };
      const fail = () => {
        stopWatching();
        asked.terminate();
        worker = undefined;
        reject(new Error('The worker gave no answer'));
      };
      const timer = setTimeout(fail, limitMs);

      replaced.addEventListener('abort', fail);
      asked.onerror = fail;
      asked.onmessage = ({ data }: MessageEvent<Answer | null>) => {
        if (data === null) {
          fail();
          return;
        }

        stopWatching();
        resolve(data);
      };
      asked.postMessage(message);
    });
  }

  return (message: Message, replaced: AbortSignal): Promise<Answer> => {
    waiting++;
    const answered = answerInTurn(last, message, replaced);
    last = answered.catch(() => undefined);
    return answered;
  };
}
