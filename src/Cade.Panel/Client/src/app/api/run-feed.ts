import { Injectable, Signal, WritableSignal, computed, effect, signal, untracked } from '@angular/core';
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
  /** Skips the negotiation, so the connection is one WebSocket and sends no other request. */
  private readonly connection = new HubConnectionBuilder()
    .withUrl('/hub/runs', { transport: HttpTransportType.WebSockets, skipNegotiation: true })
    .build();
  private readonly followed = new Map<string, Followed>();
  private starting?: Promise<void>;

  /**
   * One connection to /hub/runs serves every follower.
   * The stream of a run is disposed when its last reader is destroyed or moves to another run.
   * The run is a signal, because it can change while its reader stays, and null gives the empty feed.
   * The entry is compared with the run, because until the effect has run it is the one of the run before.
   */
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

  /** The only way back after a stream or the connection ended, so that no run is followed twice. */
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

/** A number that the feed holds is left out, because a follow that starts again sends every held message from the first. */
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
