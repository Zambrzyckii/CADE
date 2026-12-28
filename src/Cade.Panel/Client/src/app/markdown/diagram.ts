import { Component, effect, input, signal } from '@angular/core';

import { diagramFailedWords, diagramName } from '../shared/document-words';
import { draw } from './mermaid';

@Component({
  selector: 'cade-diagram',
  template: `
    @if (address(); as drawn) {
      <figure>
        <div class="pic"><img [src]="drawn" [alt]="diagramName" (error)="fail()" /></div>
      </figure>
    } @else {
      @if (failed()) {
        <p class="soft">{{ diagramFailedWords }}</p>
      }
      <pre><code>{{ text() }}</code></pre>
    }
  `,
  host: { class: 'contents' },
})
export class Diagram {
  readonly text = input.required<string>();

  protected readonly address = signal<string | null>(null);
  protected readonly failed = signal(false);
  protected readonly diagramName = diagramName;
  protected readonly diagramFailedWords = diagramFailedWords;

  constructor() {
    effect(onCleanup => {
      const replaced = new AbortController();
      onCleanup(() => replaced.abort());
      void this.show(this.text(), replaced.signal);
    });
  }

  protected fail(): void {
    this.address.set(null);
    this.failed.set(true);
  }

  private async show(text: string, replaced: AbortSignal): Promise<void> {
    this.address.set(null);
    this.failed.set(false);

    try {
      const drawing = await draw(text, replaced);
      if (replaced.aborted) {
        return;
      }

      const address = URL.createObjectURL(new Blob([drawing], { type: 'image/svg+xml' }));
      replaced.addEventListener('abort', () => URL.revokeObjectURL(address));
      this.address.set(address);
    } catch {
      if (!replaced.aborted) {
        this.fail();
      }
    }
  }
}
