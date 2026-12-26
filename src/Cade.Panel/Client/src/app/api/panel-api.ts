const answerTimeoutMs = 10_000;

export class NotFound extends Error {}

export class AnswerFailed extends Error {}

export async function readAnswer<T>(path: string, stop: AbortSignal): Promise<T> {
  const response = await fetch(path, { signal: AbortSignal.any([stop, AbortSignal.timeout(answerTimeoutMs)]) });
  if (response.status === 404) {
    throw new NotFound(`${path} answered 404`);
  }

  if (!response.ok) {
    const words = await errorOf(response);
    throw words === null ? new Error(`${path} answered ${response.status}`) : new AnswerFailed(words);
  }

  return (await response.json()) as T;
}

async function errorOf(response: Response): Promise<string | null> {
  try {
    const body = (await response.json()) as { error?: unknown } | null;
    return typeof body?.error === 'string' ? body.error : null;
  } catch {
    return null;
  }
}
