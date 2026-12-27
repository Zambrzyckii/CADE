import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { Timeline, TimelineBar } from '../api/answers';
import { fromHere } from './back-link';
import { barName, clockWord, laneWord } from './words';

const minBarWidthPx = 3;
const earlyBeforePercent = 25;
const lateAfterPercent = 75;

@Component({
  selector: 'cade-timeline',
  imports: [NgTemplateOutlet, RouterLink],
  template: `
    @let shown = view();
    <figure class="fig tline" [class.astable]="table()">
      <figcaption>
        <span class="label">{{ words() }}</span>
        <button class="link" type="button" [attr.aria-pressed]="table()" (click)="table.set(!table())">
          {{ table() ? 'Show the timeline' : 'Show the table' }}
        </button>
      </figcaption>
      <div class="tlanes">
        @for (lane of shown.lanes; track $index) {
          <div class="tlane" [class.tsteps]="$index === 2">
            @for (bar of lane; track bar.key) {
              @if (bar.run) {
                <a
                  class="tbar"
                  [class]="bar.look"
                  [routerLink]="['/runs', bar.run]"
                  [state]="fromHere()"
                  [style.left]="bar.left"
                  [style.width.%]="bar.width"
                  [attr.aria-label]="bar.label">
                  <ng-container [ngTemplateOutlet]="inside" [ngTemplateOutletContext]="{ bar }" />
                </a>
              } @else {
                <span
                  class="tbar"
                  tabindex="0"
                  [class]="bar.look"
                  [style.left]="bar.left"
                  [style.width.%]="bar.width"
                  [attr.aria-label]="bar.label">
                  <ng-container [ngTemplateOutlet]="inside" [ngTemplateOutletContext]="{ bar }" />
                </span>
              }
            }
          </div>
        }
      </div>
      <div class="taxis" aria-hidden="true"><span>{{ starts() }}</span><span>{{ shown.length }}</span></div>
      <table class="twin">
        <thead>
          <tr><th>Kind</th><th>What</th><th>Started</th><th>Took</th><th>Result</th></tr>
        </thead>
        <tbody>
          @for (bar of shown.bars; track bar.key) {
            <tr>
              <td>{{ bar.kind }}</td>
              <td>{{ bar.name }}</td>
              <td>{{ bar.from }}</td>
              <td>{{ bar.took }}</td>
              <td>{{ bar.result }}</td>
            </tr>
          }
        </tbody>
      </table>
    </figure>
    <ng-template #inside let-bar="bar">
      <em>{{ bar.name }}</em>
      @if (bar.ready !== null) {
        <i class="tboot" [style.width.%]="bar.ready"></i>
      }
      @if (bar.firstOutput !== null) {
        <i class="tmark" [style.left.%]="bar.firstOutput"></i>
      }
      <span class="tip">
        <b>{{ bar.name }}</b>{{ bar.summary }}
        @if (bar.events) {
          <span>{{ bar.events }}</span>
        }
      </span>
    </ng-template>
  `,
})
export class TimelineView {
  readonly timeline = input.required<Timeline>();
  readonly starts = input.required<string>();
  readonly words = input.required<string>();

  protected readonly fromHere = fromHere;
  protected readonly table = signal(false);

  protected readonly view = computed(() => {
    const { startedAt, durationMs, bars } = this.timeline();
    const origin = Date.parse(startedAt);
    const drawn = bars.map(bar => drawnOf(bar, origin, durationMs));
    return {
      lanes: [0, 1, 2].map(lane => drawn.filter(bar => bar.lane === lane)),
      bars: drawn,
      length: lengthWord(durationMs),
    };
  });
}

function drawnOf(bar: TimelineBar, origin: number, total: number) {
  const kind = laneWord(bar.lane);
  const name = barName(bar.lane, bar.word);
  const result = barResult(bar);
  const took = lengthWord(bar.durationMs);
  const from = `+${lengthWord(bar.startMs)}`;
  const left = percentOf(bar.startMs, total);
  return {
    key: `${bar.lane} ${bar.word} ${origin + bar.startMs}`,
    lane: laneAt(bar.lane),
    run: bar.run,
    look: lookOf(bar, total),
    left: `min(${left.toFixed(2)}%, 100% - ${minBarWidthPx}px)`,
    width: Math.min(percentOf(bar.durationMs, total), 100 - left),
    kind,
    name,
    result,
    took,
    from,
    label: `${kind} ${name}, ${took}, ${result.toLowerCase()}`,
    summary: `${result}, ${took}, from ${from}`,
    ready: bar.readyMs === null ? null : percentOf(bar.readyMs, bar.durationMs),
    firstOutput: bar.firstOutputMs === null ? null : percentOf(bar.firstOutputMs, bar.durationMs),
    events: eventWords(bar),
  };
}

export function percentOf(part: number, whole: number): number {
  return whole > 0 ? Math.min(100, Math.max(0, (part / whole) * 100)) : 0;
}

function laneAt(lane: TimelineBar['lane']): number {
  if (lane === 'run') {
    return 1;
  }

  return lane === 'step' ? 2 : 0;
}

function lookOf(bar: TimelineBar, total: number): string {
  const role = bar.role ? `r-${bar.role}` : '';
  const wrong = bar.failed ? 'twrong' : '';
  const open = bar.open ? 'topen' : '';
  const sent = bar.lane === 'delivery' ? 'tsent' : '';
  return `${role} ${wrong} ${open} ${sent} ${edgeOf(bar, total)}`;
}

function edgeOf(bar: TimelineBar, total: number): string {
  if (percentOf(bar.startMs, total) < earlyBeforePercent) {
    return 'tearly';
  }

  return percentOf(bar.startMs + bar.durationMs, total) > lateAfterPercent ? 'tlate' : '';
}

function barResult(bar: TimelineBar): string {
  if (bar.open) {
    return 'Works now';
  }

  if (bar.stopped) {
    return 'Stopped';
  }

  return bar.failed ? 'Failed' : 'Done';
}

function eventWords({ readyMs, firstOutputMs }: TimelineBar): string {
  const events: string[] = [];
  if (readyMs !== null) {
    events.push(`Sandbox ready after ${lengthWord(readyMs)}`);
  }

  if (firstOutputMs !== null) {
    events.push(`${events.length ? 'first' : 'First'} output after ${lengthWord(firstOutputMs)}`);
  }

  return events.join(', ');
}

function lengthWord(ms: number): string {
  return clockWord(ms / 1000);
}
