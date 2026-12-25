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

  // Every poll brings new lines, so the time since the last state change moves on with the poll.
  protected readonly rows = computed(() => this.answer()?.tasks.map(rowOf));
}

function rowOf(line: TaskLine) {
  // Runs counts the finished ones. While an agent works on the first run, the cost is not known.
  const first = line.runs === 0 && !line.interrupted && agentStates.has(line.state);
  return {
    line,
    tone: stateTone(line),
    state: stateWord(line),
    cost: first ? 'open' : moneyWord(line.costUsd),
    changed: `${waitWord(line.stateSince)} ago`,
  };
}
