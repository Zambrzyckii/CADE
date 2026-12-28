import { Location } from '@angular/common';
import { Component, computed, effect, inject, linkedSignal, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap } from '@angular/router';

import type { NowResponse } from '../api/answers';
import { polled } from '../api/polled';
import type { ItemResponse, ItemsResponse, RepositoriesResponse } from '../api/repository-answers';
import { repositoryApi } from '../shared/item-sender';
import { ItemList, ListKey, StateKey } from './item-list';
import { ItemPane } from './item-pane';
import { frameWords } from './item-words';
import { RepositoryList } from './repository-list';

interface Picks {
  at: string | null;
  list: ListKey;
  state: StateKey;
  item: number | null | undefined;
}

@Component({
  selector: 'cade-repositories-page',
  imports: [ItemList, ItemPane, RepositoryList],
  templateUrl: './repositories-page.html',
})
export class RepositoriesPage {
  private readonly location = inject(Location);
  private readonly query = toSignal(inject(ActivatedRoute).queryParamMap, { requireSync: true });

  protected readonly words = frameWords;
  protected readonly picks = linkedSignal(() => picksOf(this.query()));
  protected readonly search = signal('');

  private readonly answer = polled<RepositoriesResponse>('/api/repositories');
  protected readonly repositories = computed(() => this.answer.value()?.repositories);
  protected readonly now = polled<NowResponse>('/api/now').value;

  protected readonly repository = computed(() => {
    const all = this.repositories();
    const at = this.picks().at?.toLowerCase();
    return all?.find(line => line.repository.toLowerCase() === at) ?? all?.at(0);
  });

  protected readonly picked = computed(() => {
    const { at, item } = this.picks();
    const shown = this.repository()?.repository.toLowerCase();
    return at === null || at.toLowerCase() === shown ? item : undefined;
  });

  protected readonly list = polled<ItemsResponse>(() => this.listPath());
  protected readonly item = polled<ItemResponse>(() => this.itemPath());

  constructor() {
    effect(() => {
      const rows = this.list.value()?.items;
      if (rows && this.picked() === undefined) {
        untracked(() => this.pick({ item: rows.at(0)?.number ?? null }));
      }
    });
  }

  protected show(change: Partial<Picks>): void {
    this.pick({ ...change, item: undefined });
  }

  protected pick(change: Partial<Picks>): void {
    const picks = { ...this.picks(), at: this.repository()?.repository ?? null, ...change };
    this.picks.set(picks);
    this.location.replaceState('/repositories', queryOf(picks), this.location.getState());
  }

  protected refresh(): void {
    this.item.refresh();
    this.list.refresh();
  }

  private listPath(): string | null {
    const repository = this.repository()?.repository;
    const { list, state } = this.picks();
    return repository ? `${repositoryApi(repository)}/lists/${list}/${state}` : null;
  }

  private itemPath(): string | null {
    const repository = this.repository()?.repository;
    const item = this.picked();
    return repository && item ? `${repositoryApi(repository)}/items/${item}` : null;
  }
}

function picksOf(query: ParamMap): Picks {
  const item = Number(query.get('item'));
  return {
    at: query.get('at'),
    list: query.get('list') === 'pulls' ? 'pulls' : 'issues',
    state: query.get('state') === 'closed' ? 'closed' : 'open',
    item: Number.isSafeInteger(item) && item > 0 ? item : undefined,
  };
}

function queryOf({ at, list, state, item }: Picks): string {
  const query = new URLSearchParams(at === null ? {} : { at });
  query.set('list', list);
  query.set('state', state);
  if (item) {
    query.set('item', String(item));
  }

  return query.toString();
}
