import { Component, computed, input } from '@angular/core';

import type { Tone } from '../shared/tones';

export interface Star { key: number; x: number; y: number; title: string; verdict: string; tone: Tone }

// The findings of a night as stars, joined in their order, over the bar of its window.
@Component({
  selector: 'cade-sky',
  template: `
    <div class="nsky">
      <svg viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true">
        @for (line of lines(); track line.key) {
          <svg:line
            pathLength="1"
            [style.--i]="$index"
            [attr.x1]="line.from.x"
            [attr.y1]="line.from.y"
            [attr.x2]="line.to.x"
            [attr.y2]="line.to.y" />
        }
      </svg>
      @for (star of stars(); track star.key) {
        <span
          class="fstar"
          [class]="'t-' + star.tone"
          [style.left.%]="star.x"
          [style.top.%]="star.y"
          [style.--i]="$index">
          <i></i>
          <div>
            <b class="clip">{{ star.title }}</b>
            <span class="label">{{ star.verdict }}</span>
          </div>
        </span>
      }
      <div class="window">
        {{ from() }}
        <div class="bar">
          <i [style.width.%]="used()"></i>
          <span
            [class.ml10]="!late()"
            [class.mr10]="late()"
            [style.left.%]="late() ? null : used()"
            [style.right.%]="late() ? 100 - used() : null">
            {{ words() }}
          </span>
        </div>
        {{ to() }}
      </div>
    </div>
  `,
})
export class Sky {
  readonly stars = input.required<Star[]>();
  // The share of the window that has passed, from 0 to 100.
  readonly used = input.required<number>();
  readonly words = input.required<string>();
  readonly from = input.required<string>();
  readonly to = input.required<string>();

  // Past the middle the words stand before the end of the bar, so that the sky does not cut them off.
  protected readonly late = computed(() => this.used() > 50);

  protected readonly lines = computed(() => {
    const stars = this.stars();
    return stars.slice(1).map((star, place) => ({ key: star.key, from: stars[place], to: star }));
  });
}
