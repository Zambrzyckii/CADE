import { Component, computed, input, signal } from '@angular/core';

export interface ColumnSlot { from: string; name: string; label: string; values: number[] }
export interface ColumnPart { name: string; words: string; colour: string }

const topSteps = [2, 4, 6, 8, 10];
const wideTopSteps = [1.2, 1.6, 2, 3, 4, 5, 6, 8, 10];
const smallestMost = 0.01;
const emptyTop = 2;

@Component({
  selector: 'cade-columns',
  template: `
    @let shown = view();
    <figure class="fig box" [class.astable]="table()">
      <figcaption>
        <h2>{{ heading() }}</h2>
        <button class="link" type="button" [attr.aria-pressed]="table()" (click)="table.set(!table())">
          {{ table() ? 'Show the chart' : 'Show the table' }}
        </button>
      </figcaption>
      <div class="plot">
        <div class="ticks" aria-hidden="true">
          @for (tick of shown.ticks; track $index) {
            <span>{{ tick }}</span>
          }
        </div>
        <div class="cols">
          @for (column of shown.columns; track column.from) {
            <div class="col" tabindex="0" [attr.aria-label]="column.spoken">
              <div class="stack">
                @for (piece of column.pieces; track piece.name) {
                  <i [style.height.%]="piece.height" [style.--c]="piece.colour"></i>
                }
              </div>
              @if (column.label) {
                <span class="x">{{ column.label }}</span>
              }
              <div class="tip">
                @for (line of column.lines; track $index) {
                  <b>{{ line }}</b>
                }
                {{ column.name }}
              </div>
            </div>
          }
        </div>
      </div>
      @if (parts().length > 1) {
        <div class="legend">
          @for (part of parts(); track part.name) {
            <span><i [style.--c]="part.colour"></i>{{ part.name }}</span>
          }
        </div>
      }
      <table class="twin">
        <thead>
          <tr>
            <th>When</th>
            @for (part of parts(); track part.name) {
              <th>{{ part.name }}</th>
            }
          </tr>
        </thead>
        <tbody>
          @for (column of shown.columns; track column.from) {
            <tr>
              <td>{{ column.name }}</td>
              @for (value of column.values; track $index) {
                <td>{{ value }}</td>
              }
            </tr>
          }
        </tbody>
      </table>
    </figure>
  `,
})
export class Columns {
  readonly heading = input.required<string>();
  readonly slots = input.required<ColumnSlot[]>();
  readonly parts = input.required<ColumnPart[]>();
  readonly format = input.required<(value: number) => string>();
  readonly unit = input('');

  protected readonly table = signal(false);

  protected readonly view = computed(() => {
    const slots = this.slots();
    const parts = this.parts();
    const format = this.format();
    const unit = this.unit();

    const top = topOf(Math.max(0, ...slots.map(slot => slot.values.reduce((sum, value) => sum + value, 0))));
    return {
      ticks: [top, top / 2, 0].map(tick => (tick ? `${unit}${tick}` : '0')),
      columns: slots.map(slot => columnOf(slot, parts, format, top)),
    };
  });
}

function topOf(most: number): number {
  if (most <= 0) {
    return emptyTop;
  }

  const reached = Math.max(most, smallestMost);
  const tens = 10 ** Math.floor(Math.log10(reached));
  const tops = (tens >= 10 ? wideTopSteps : topSteps).map(step => Number((step * tens).toPrecision(3)));
  return tops.find(top => top >= reached) ?? reached;
}

function columnOf(slot: ColumnSlot, parts: ColumnPart[], format: (value: number) => string, top: number) {
  const { from, name, label, values } = slot;
  const lines = parts.map((part, at) => `${format(values[at])} ${part.words}`);
  const stacked = parts.map(({ name, colour }, at) => ({ name, colour, height: (values[at] / top) * 100 }));
  return {
    from,
    name,
    label,
    lines,
    spoken: `${name}, ${lines.join(', ')}`,
    pieces: stacked.filter(piece => piece.height > 0),
    values: values.map(value => format(value)),
  };
}
