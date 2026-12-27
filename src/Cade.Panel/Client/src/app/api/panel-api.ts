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

// The refusal in the words of the panel, or null when the write was taken.
export async function sendJson(path: string, body: unknown): Promise<string | null> {
  const response = await fetch(path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
    signal: AbortSignal.timeout(answerTimeoutMs),
  });
  if (response.ok) {
    return null;
  }

  const words = await errorOf(response);
  if (words === null) {
    throw new Error(`${path} answered ${response.status}`);
  }

  return words;
}

async function errorOf(response: Response): Promise<string | null> {
  try {
    const body = (await response.json()) as { error?: unknown } | null;
    return typeof body?.error === 'string' ? body.error : null;
  } catch {
    return null;
  }
}
