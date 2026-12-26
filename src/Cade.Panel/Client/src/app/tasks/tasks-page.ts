import { Component, computed } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { TaskLine, TasksResponse } from '../api/answers';
import { polled } from '../api/polled';
import { fromHere } from '../shared/back-link';
import { Dots } from '../shared/dots';
import { followRowLink } from '../shared/row-link';
import { stateTone } from '../shared/tones';
import { moneyWord, stateWord, waitWord } from '../shared/words';
import { agentStates } from '../shared/working-agents';

@Component({
  selector: 'cade-tasks-page',
  imports: [Dots, RouterLink],
  templateUrl: './tasks-page.html',
})
export class TasksPage {
  private readonly answer = polled<TasksResponse>('/api/tasks').value;

  protected readonly followRowLink = followRowLink;
  protected readonly fromHere = fromHere;

  /** The time in it moves on only with the poll, which brings new lines each time. */
  protected readonly rows = computed(() => this.answer()?.tasks.map(rowOf));
}

function rowOf(line: TaskLine) {
  const first = line.runs === 0 && !line.interrupted && agentStates.has(line.state);
  return {
    line,
    tone: stateTone(line),
    state: stateWord(line),
    cost: first ? 'open' : moneyWord(line.costUsd),
    changed: `${waitWord(line.stateSince)} ago`,
  };
}
