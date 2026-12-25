import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import { Avatar } from '../shared/avatar';
import { fromHere } from '../shared/back-link';
import { Bar } from '../shared/bar';
import { Since } from '../shared/since';
import { roleWord } from '../shared/words';
import { Term } from './term';
import type { Work } from './work';

@Component({
  selector: 'cade-agent-card',
  imports: [Avatar, Bar, RouterLink, Since, Term],
  template: `
    <div class="who">
      <cade-avatar [who]="work().role" [mode]="work().interrupted ? 'off' : 'live'" />
      <div class="names">
        <h2 [style.view-transition-name]="work().run ? 'run-' + work().run : null">{{ work().title }}</h2>
        <p class="label">{{ work().where }}</p>
      </div>
      <cade-since class="clock" [at]="work().since" />
    </div>
    <div class="foot">
      <span class="rolechip" [class]="work().interrupted ? '' : 'r-' + work().role">{{ roleWord(work().role) }}</span>
      <span class="strong" [class.bad]="work().interrupted">{{ work().words }}</span>
      @if (work().task; as task) {
        <span class="label push">step {{ task.step + 1 }} of 6</span>
      }
    </div>
    @if (work().task; as task) {
      <cade-bar [step]="task.step" [halted]="work().interrupted" />
    }
    <cade-term
      [run]="work().run"
      [checking]="work().checking"
      [liveEvents]="liveEvents()"
      [interrupted]="work().interrupted" />
    <div class="foot">
      @if (work().run; as run) {
        <a class="btn main small" [routerLink]="['/runs', run]" [state]="fromHere()">Watch the agent</a>
      }
      @if (work().task; as task) {
        <a class="link" [routerLink]="['/tasks', task.key]" [state]="fromHere()">See the whole task</a>
      } @else {
        <a class="link" routerLink="/night" [state]="fromHere()">See the night</a>
      }
    </div>
  `,
  host: {
    role: 'article',
    class: 'agent',
    '[class]': "'r-' + work().role",
    '[style.--c]': "work().interrupted ? 'var(--faint)' : null",
  },
})
export class AgentCard {
  readonly work = input.required<Work>();
  readonly liveEvents = input.required<boolean>();

  protected readonly fromHere = fromHere;
  protected readonly roleWord = roleWord;
}
