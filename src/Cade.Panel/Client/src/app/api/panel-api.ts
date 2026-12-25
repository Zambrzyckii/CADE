/** A request that never ends counts as a panel that does not answer, as behind a tunnel that went dead. */
const answerTimeoutMs = 10_000;

export class NotFound extends Error {}

/** Its message holds the words of the panel on why it could not answer. */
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

/** Null for an answer that holds no error text, such as one that a proxy in between gives. */
async function errorOf(response: Response): Promise<string | null> {
  try {
    const body = (await response.json()) as { error?: unknown } | null;
    return typeof body?.error === 'string' ? body.error : null;
  } catch {
    return null;
  }
}
