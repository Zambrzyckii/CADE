import {
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  afterRenderEffect,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';

import type { NowResponse } from './api/answers';
import { pollError, pollFailed, polled } from './api/polled';
import { Notice } from './shared/notice';
import { workingAgents } from './shared/working-agents';

const tabPages = ['now', 'decisions', 'agents', 'night', 'tasks'];

/** The line under the active tab is as wide as the words of the tab, without this padding on each side. */
const tabPadding = 14;

@Component({
  selector: 'app-root',
  imports: [Notice, RouterLink, RouterOutlet],
  templateUrl: './app.html',
})
export class App {
  private readonly now = polled<NowResponse>('/api/now');
  private readonly destroyRef = inject(DestroyRef);
  private readonly nav = viewChild.required<ElementRef<HTMLElement>>('nav');

  private readonly working = computed(() => {
    const now = this.now.value();
    return now ? workingAgents(now) : 0;
  });

  private readonly waiting = computed(() => this.now.value()?.waiting ?? 0);

  protected readonly tabs = computed(() => [
    { page: 'now', name: 'Now', count: this.working(), tone: 't-good' },
    { page: 'decisions', name: 'Decisions', count: this.waiting(), tone: 't-wait' },
    { page: 'agents', name: 'Agents', count: 0, tone: '' },
    { page: 'night', name: 'Night', count: 0, tone: '' },
    { page: 'tasks', name: 'Tasks', count: 0, tone: '' },
  ]);

  protected readonly active = signal<string | null>(null);
  protected readonly slider = signal<{ width: number; left: number } | null>(null);
  protected readonly silent = pollFailed;
  protected readonly silentWords = computed(
    () => `${pollError() || 'The panel does not answer.'} The page shows what it last got.`,
  );

  constructor() {
    inject(Router).events.pipe(takeUntilDestroyed()).subscribe(event => {
      if (event instanceof NavigationEnd) {
        this.active.set(tabOf(event.urlAfterRedirects, this.active()));
      }
    });

    afterRenderEffect(() => {
      this.active();
      this.tabs();
      this.placeSlider();
    });

    afterNextRender(() => {
      const observer = new ResizeObserver(() => this.placeSlider());
      observer.observe(this.nav().nativeElement);
      this.destroyRef.onDestroy(() => observer.disconnect());
    });
  }

  private placeSlider(): void {
    const tab = this.nav().nativeElement.querySelector<HTMLElement>('.ptab[aria-current]');
    this.slider.set(tab ? { width: tab.offsetWidth - 2 * tabPadding, left: tab.offsetLeft + tabPadding } : null);
  }
}

/** A task or a run keeps the tab that it was opened from. An address that was opened directly has no such tab. */
function tabOf(address: string, previous: string | null): string {
  const [page, id] = address.split('/').filter(Boolean);
  if (!id) {
    return page;
  }

  const from = (history.state as { from?: string } | null)?.from?.slice(1);
  if (from && tabPages.includes(from)) {
    return from;
  }

  return from && previous ? previous : page === 'tasks' ? 'tasks' : 'now';
}
