import { Component, computed, effect, input, signal } from '@angular/core';

import { MarkdownBlocks } from './blocks';
import { type Block, wholeText } from './nodes';
import type { PictureSource } from './pictures';
import { readText } from './read-text';

@Component({
  selector: 'cade-markdown',
  imports: [MarkdownBlocks],
  template: `<cade-md-blocks class="md" [blocks]="blocks()" />`,
  host: { class: 'contents' },
})
export class Markdown {
  readonly text = input.required<string>();
  readonly run = input<string | null>(null);
  readonly pictures = input<string[]>([]);
  readonly breaks = input(true);

  private readonly source = computed(() => {
    const run = this.run();
    return run === null ? null : { run, names: this.pictures() };
  }, { equal: sameSource });

  protected readonly blocks = signal<Block[]>([]);

  constructor() {
    effect(onCleanup => {
      const replaced = new AbortController();
      onCleanup(() => replaced.abort());
      void this.show(this.text(), this.source(), this.breaks(), replaced.signal);
    });
  }

  private async show(text: string, pictures: PictureSource | null, breaks: boolean, replaced: AbortSignal): Promise<void> {
    const blocks = await readText({ text, pictures, breaks }, replaced).catch(() => wholeText(text));
    if (!replaced.aborted) {
      this.blocks.set(blocks);
    }
  }
}

function sameSource(one: PictureSource | null, other: PictureSource | null): boolean {
  return JSON.stringify(one) === JSON.stringify(other);
}
