import { Component, computed, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';

import type { RunLine, TaskResponse } from '../api/answers';
import { polled } from '../api/polled';
import { Avatar } from '../shared/avatar';
import { BackLink } from '../shared/back-link';
import { Dots } from '../shared/dots';
import { roleAtWork } from '../shared/roles';
import { RunRow } from '../shared/run-row';
import { Tone, stateTone } from '../shared/tones';
import { daysAgo, stateWord, timeWord, whereWords } from '../shared/words';

@Component({
  selector: 'cade-task-page',
  imports: [Avatar, BackLink, Dots, RunRow],
  templateUrl: './task-page.html',
})
export class TaskPage {
  private readonly key = inject(ActivatedRoute).snapshot.paramMap.get('key') ?? '';
  private readonly task = polled<TaskResponse>(`/api/tasks/${encodeURIComponent(this.key)}`);

  protected readonly missing = this.task.missing;

  protected readonly page = computed(() => {
    const answer = this.task.value();
    return answer ? pageOf(answer) : null;
  });
}

function pageOf({ line, spec, attempts }: TaskResponse) {
  const tone = stateTone(line);
  const live = attempts.flatMap(attempt => attempt.runs).find(run => run.status === 'live');
  return {
    line,
    spec,
    tone,
    state: stateWord(line),
    where: whereWords(line.task.repository, line.task.issue),
    role: roleAtWork(line.state, line.kind, live?.kind),
    current: currentOf(tone),
    attempts: attempts.map(({ number, runs }) => ({ number, runs, started: startedWords(runs) })),
  };
}

// The mark of the step that the task stands at, on the track under the head.
function currentOf(tone: Tone): 'at' | 'halt' | 'done' {
  if (tone === 'bad') {
    return 'halt';
  }

  return tone === 'work' ? 'at' : 'done';
}

// An attempt without a run has not started yet.
function startedWords(runs: RunLine[]): string | null {
  const first = runs.at(0)?.startedAt;
  if (first === undefined) {
    return null;
  }

  const days = daysAgo(first);
  if (days <= 0) {
    return `started at ${timeWord(first)}`;
  }

  return days === 1 ? 'yesterday' : `${days} days ago`;
}
