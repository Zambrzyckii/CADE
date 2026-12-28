import { signal } from '@angular/core';

import { sendJson } from '../api/panel-api';
import type { ItemOffer, SendAction } from '../api/repository-answers';
import { noAnswerWords } from './command-words';

export function itemSender(offer: () => ItemOffer) {
  let form = crypto.randomUUID();
  let formSince: string | null = null;
  const sending = signal(false);
  const refusal = signal<string | null>(null);

  const send = async (repository: string, number: number, action: SendAction): Promise<boolean> => {
    const since = offer().sent?.since ?? null;
    if (since !== formSince) {
      form = crypto.randomUUID();
      formSince = since;
    }

    sending.set(true);
    refusal.set(null);
    let words: string | null;
    try {
      words = await sendJson(`${repositoryApi(repository)}/items/${number}/actions`, { ...action, form });
    } catch {
      words = noAnswerWords;
    }

    refusal.set(words);
    sending.set(false);
    if (words !== null) {
      return false;
    }

    form = crypto.randomUUID();
    return true;
  };

  return { sending: sending.asReadonly(), refusal: refusal.asReadonly(), send };
}

export function itemKey({ repository, number }: ItemOffer): string {
  return `${repository}#${number}`;
}

export function repositoryApi(repository: string): string {
  return `/api/repositories/${repository.split('/').map(encodeURIComponent).join('/')}`;
}
