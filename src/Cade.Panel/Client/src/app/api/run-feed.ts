import {
  DestroyRef,
  Injectable,
  Signal,
  WritableSignal,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { HttpTransportType, HubConnectionBuilder, HubConnectionState, ISubscription } from '@microsoft/signalr';

import type { RunEventMessage } from './answers';

export interface Feed { events: RunEventMessage[]; hasGaps: boolean; ended: boolean }

interface Followed {
  run: string;
  feed: WritableSignal<Feed>;
  readers: number;
  stream?: ISubscription<RunEventMessage>;
  retry?: number;
}

const retryMs = 1000;
const emptyFeed: Feed = { events: [], hasGaps: false, ended: false };

@Injectable({ providedIn: 'root' })
export class RunFeed {
  // Without a negotiation the connection is one WebSocket and sends no other request.
  private readonly connection = new HubConnectionBuilder()
    .withUrl('/hub/runs', { transport: HttpTransportType.WebSockets, skipNegotiation: true })
    .build();
  private readonly followed = new Map<string, Followed>();
  private starting?: Promise<void>;

  // One connection to /hub/runs serves every follower.
  // The stream of a run is disposed when its last reader is destroyed or moves to another run.
  follow(run: string): Signal<Feed> {
    const destroyRef = inject(DestroyRef);
    const entry = this.retain(run);
    destroyRef.onDestroy(() => this.release(entry));
    return entry.feed.asReadonly();
  }

  // As follow, for a run that changes while its reader stays. The run before is released, and null gives the empty feed.
  followOf(run: Signal<string | null>): Signal<Feed> {
    const current = signal<Followed | undefined>(undefined);
    effect(onCleanup => {
      const id = run();
      if (id === null) {
        return;
      }

      const entry = untracked(() => this.retain(id));
      current.set(entry);
      onCleanup(() => this.release(entry));
    });
    return computed(() => {
      const entry = current();
      // Until the effect has run, the entry is the one of the run before.
      return entry && entry.run === run() ? entry.feed() : emptyFeed;
    });
  }

  private retain(run: string): Followed {
    const entry = this.followed.get(run) ?? this.startFollowing(run);
    entry.readers++;
    return entry;
  }

  private startFollowing(run: string): Followed {
    const entry: Followed = { run, feed: signal<Feed>(emptyFeed), readers: 0 };
    this.followed.set(run, entry);
    void this.open(entry);
    return entry;
  }

  private async open(entry: Followed): Promise<void> {
    try {
      await this.connect();
    } catch {
      this.followAgain(entry);
      return;
    }

    if (entry.readers === 0) {
      return;
    }

    entry.stream = this.connection.stream<RunEventMessage>('Follow', entry.run).subscribe({
      next: message => entry.feed.update(feed => withMessage(feed, message)),
      complete: () => this.followAgain(entry),
      error: () => this.followAgain(entry),
    });
  }

  private connect(): Promise<void> {
    if (this.connection.state === HubConnectionState.Connected) {
      return Promise.resolve();
    }

    this.starting ??= this.connection.start().finally(() => (this.starting = undefined));
    return this.starting;
  }

  // The only way back after a stream or the connection ended, so no run is followed twice.
  private followAgain(entry: Followed): void {
    entry.stream = undefined;
    if (entry.readers === 0 || entry.feed().ended) {
      return;
    }

    window.clearTimeout(entry.retry);
    entry.retry = window.setTimeout(() => void this.open(entry), retryMs);
  }

  private release(entry: Followed): void {
    entry.readers--;
    if (entry.readers > 0) {
      return;
    }

    window.clearTimeout(entry.retry);
    entry.stream?.dispose();
    this.followed.delete(entry.run);
  }
}

// A follow that starts again sends every held message from the first one, so a number that is there is left out.
function withMessage(feed: Feed, message: RunEventMessage): Feed {
  let at = feed.events.length;
  while (at > 0 && feed.events[at - 1].seq > message.seq) {
    at--;
  }

  if (at > 0 && feed.events[at - 1].seq === message.seq) {
    return feed;
  }

  const events = [...feed.events.slice(0, at), message, ...feed.events.slice(at)];
  return {
    events,
    hasGaps: events[events.length - 1].seq !== events.length,
    ended: feed.ended || message.type === 'run-finished',
  };
}
