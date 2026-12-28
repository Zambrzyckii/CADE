import { Component, computed, inject, input } from '@angular/core';
import { Router } from '@angular/router';

const backWords = new Map([
  ['now', 'Back to Now'],
  ['decisions', 'Back to Decisions'],
  ['agents', 'Back to Agents'],
  ['night', 'Back to the night'],
  ['tasks', 'Back to tasks'],
  ['repositories', 'Back to Repositories'],
  ['statistics', 'Back to Statistics'],
]);

let here = { from: '' };

// Gives the same object while the address stays, so that a template can call it.
export function fromHere(): { from: string } {
  const address = location.pathname + location.search;
  if (here.from !== address) {
    here = { from: address };
  }

  return here;
}

@Component({
  selector: 'cade-back',
  template: `
    <a class="back" [href]="target()" (click)="goBack($event)">
      <svg width="16" height="12" viewBox="0 0 16 12" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true">
        <path d="M16 6H2M6.5 1.5 2 6l4.5 4.5" />
      </svg>
      {{ words() }}
    </a>
  `,
})
export class BackLink {
  readonly fallback = input.required<string>();

  private readonly router = inject(Router);
  private readonly from = (history.state as { from?: string } | null)?.from;

  protected readonly target = computed(() => this.from ?? this.fallback());

  protected readonly words = computed(() => {
    const [page, id] = this.target().split('?')[0].split('/').filter(Boolean);
    if (page === 'runs') {
      return 'Back to the agent';
    }

    return page === 'tasks' && id ? 'Back to the task' : backWords.get(page);
  });

  protected goBack(click: MouseEvent): void {
    if (click.button !== 0 || click.ctrlKey || click.metaKey || click.shiftKey || click.altKey) {
      return;
    }

    click.preventDefault();
    if (this.from) {
      history.back();
    } else {
      void this.router.navigateByUrl(this.fallback());
    }
  }
}
