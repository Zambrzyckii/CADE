import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { ActiveTask } from '../api/answers';
import { fromHere } from '../shared/back-link';
import { Since } from '../shared/since';
import { roleOfTask, sinceOfTask } from './work';

const steps = ['Queue', 'Agent', 'Checks', 'Review', 'Gate', 'Delivery'];

@Component({
  selector: 'cade-rail',
  imports: [RouterLink, Since],
  template: `
    <div class="rail" [class.still]="!tasks().length || stopped()">
      <div class="railin">
        <span class="line"></span>
        @for (stop of stops(); track stop.label) {
          <div class="stop" [class.on]="stop.pins.length" [style.--c]="stop.colour">
            <div class="pins">
              @for (pin of stop.pins; track pin.key) {
                <a
                  class="pin"
                  [routerLink]="['/tasks', pin.key]"
                  [state]="fromHere()"
                  [style.--c]="pin.colour"
                  [style.view-transition-name]="'pin-' + pin.key">
                  {{ pin.title }}
                  <cade-since [at]="pin.since" />
                </a>
              }
            </div>
            <i></i>
            <b>{{ stop.label }}</b>
          </div>
        }
      </div>
    </div>
  `,
})
export class Rail {
  readonly tasks = input.required<ActiveTask[]>();
  readonly stopped = input.required<boolean>();

  protected readonly fromHere = fromHere;

  protected readonly stops = computed(() =>
    steps.map((label, step) => {
      const pins = this.tasks()
        .filter(task => task.step === step)
        .map(task => ({ key: task.task.key, title: task.task.title, since: sinceOfTask(task), colour: colourOf(task) }));
      return { label, pins, colour: pins[0]?.colour ?? null };
    }),
  );
}

function colourOf(task: ActiveTask): string {
  if (task.interrupted) {
    return 'var(--bad)';
  }

  if (task.state === 'queued') {
    return 'var(--dust)';
  }

  const role = roleOfTask(task);
  // CADE has no colour of its own and shares the one of the checks, as its avatar does.
  return `var(--${role === 'cade' ? 'checks' : role})`;
}
