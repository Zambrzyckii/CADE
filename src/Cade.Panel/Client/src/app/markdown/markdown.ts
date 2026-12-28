import { Component, computed, input } from '@angular/core';

import { MarkdownBlocks } from './blocks';
import { lex } from './lex';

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
  });

  protected readonly blocks = computed(() => lex(this.text(), this.source(), this.breaks()));
}
