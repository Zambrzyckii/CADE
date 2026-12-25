import { Component, computed, input, linkedSignal, signal } from '@angular/core';

import type { Role } from '../api/answers';
import { Avatar } from '../shared/avatar';
import { Call, Turn } from '../shared/turns';
import { countWord, momentWord, otherToolVerb, roleWord } from '../shared/words';

// What the agent said, and under it the calls it made after that.
@Component({
  selector: 'cade-turn',
  imports: [Avatar],
  template: `
    <cade-avatar [who]="role()" [mode]="working() ? 'small live' : 'small'" />
    <div>
      <div class="meta">
        <b>{{ roleWord(role()) }}</b><span>{{ time() }}</span>
      </div>
      @if (turn().say) {
        <p class="pre">{{ turn().say }}</p>
      }
      @if (turn().calls.length) {
        <div class="sum">
          {{ summary() }}
          @if (failed()) {
            <span class="bad">{{ failed() }}</span>
          }
          <button class="link" type="button" [attr.aria-expanded]="open()" (click)="pinned.set(!open())">
            {{ open() ? 'Hide' : 'Show' }}
          </button>
        </div>
        <div class="fold" [class.open]="open()">
          <div>
            <div class="calls">
              @if (drawn()) {
                @for (call of turn().calls; track call.seq) {
                  <div class="call" [class.new]="call.seq > freshAfter()">
                    <b>{{ call.verb }}</b><code>{{ call.detail }}</code>
                    @if (call.state === 'running' && live()) {
                      <span class="res soft"><span class="dotdot" aria-hidden="true"><i></i><i></i><i></i></span></span>
                    } @else if (call.state === 'failed') {
                      <span class="res bad">failed</span>
                    }
                  </div>
                }
              }
            </div>
          </div>
        </div>
      }
    </div>
  `,
  host: { class: 'say', '[class]': "'r-' + role()", '[class.new]': 'turn().seq > freshAfter()' },
})
export class TurnView {
  readonly turn = input.required<Turn>();
  readonly role = input.required<Role>();
  readonly live = input.required<boolean>();
  readonly newest = input.required<boolean>();
  // What came after the page was opened slides in.
  readonly freshAfter = input.required<number>();

  protected readonly roleWord = roleWord;

  // Null until the owner presses Show or Hide. Until then only the newest turn of a live run is open.
  protected readonly pinned = signal<boolean | null>(null);
  protected readonly working = computed(() => this.live() && this.newest());
  protected readonly open = computed(() => this.pinned() ?? this.working());

  // The calls of a turn that was never open stay out of the page, which keeps a long run light. Once drawn they stay, so
  // that the fold can close over them.
  protected readonly drawn = linkedSignal<boolean, boolean>({
    source: this.open,
    computation: (open, previous) => open || (previous?.value ?? false),
  });

  protected readonly time = computed(() => momentWord(this.turn().at));
  protected readonly summary = computed(() => summaryOf(this.turn().calls));

  protected readonly failed = computed(() => {
    const count = this.turn().calls.filter(call => call.state === 'failed').length;
    return count ? `${countWord(count, 'command')} failed` : '';
  });
}

// A file that was read or changed twice counts as one file.
function summaryOf(calls: Call[]): string {
  const of = (verb: string) => calls.filter(call => call.verb === verb);
  const files = (verb: string) => new Set(of(verb).map(call => call.detail)).size;
  const times = (count: number) => (count === 1 ? 'once' : `${count} times`);
  const parts = [
    files('Reads') && `read ${countWord(files('Reads'), 'file')}`,
    of('Searches').length && `searched ${times(of('Searches').length)}`,
    files('Changes') && `changed ${countWord(files('Changes'), 'file')}`,
    files('Creates') && `created ${countWord(files('Creates'), 'file')}`,
    of('Runs').length && `ran ${countWord(of('Runs').length, 'command')}`,
    of(otherToolVerb).length && `used other tools ${times(of(otherToolVerb).length)}`,
  ];
  const words = parts.filter(Boolean).join(', ');
  return words.charAt(0).toUpperCase() + words.slice(1);
}
