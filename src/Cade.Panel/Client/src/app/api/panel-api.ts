// A request that never ends counts as a panel that does not answer, as behind a tunnel that went dead.
const answerTimeoutMs = 10_000;

export async function readAnswer<T>(path: string, stop: AbortSignal): Promise<T> {
  const response = await fetch(path, { signal: AbortSignal.any([stop, AbortSignal.timeout(answerTimeoutMs)]) });
  if (!response.ok) {
    throw new Error(`${path} answered ${response.status}`);
  }

  return (await response.json()) as T;
}
