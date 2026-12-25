import { Component, computed, inject, linkedSignal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';

import type { NowResponse, RunLine, RunResponse, TaskLine, TaskRef } from '../api/answers';
import { polled } from '../api/polled';
import { RunFeed } from '../api/run-feed';
import { Avatar } from '../shared/avatar';
import { BackLink, fromHere } from '../shared/back-link';
import { Bar } from '../shared/bar';
import { Notice } from '../shared/notice';
import { Since } from '../shared/since';
import { Tone, runTone, stateTone } from '../shared/tones';
import { clockWord, moneyWord, resultWord, roleWord, runName, stateWord } from '../shared/words';
import { FeedView } from './feed';

const noLiveEventsWords = 'Live events are missing because Kafka does not answer. This page fills in again when it is back.';

const timeLabels = { live: 'Works for', ended: 'Finished after', interrupted: 'Interrupted after' };

// The colour of the side of an ended run, and the class of its result.
const endedLooks: Record<Tone, { colour: string; result: string }> = {
  good: { colour: 'var(--ok)', result: 'ok' },
  bad: { colour: 'var(--bad)', result: 'bad' },
  wait: { colour: 'var(--wait)', result: 'wait' },
  idle: { colour: 'var(--dust)', result: '' },
  work: { colour: 'var(--writer)', result: '' },
};

@Component({
  selector: 'cade-run-page',
  imports: [Avatar, BackLink, Bar, FeedView, Notice, RouterLink, Since],
  templateUrl: './run-page.html',
})
export class RunPage {
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';
  private readonly run = polled<RunResponse>(`/api/runs/${encodeURIComponent(this.id)}`);
  private readonly now = polled<NowResponse>('/api/now').value;

  protected readonly missing = this.run.missing;

  // Followed only once the panel answered with the run. The hub ends the stream of a text that is no run id at once,
  // and the client would follow it again every second.
  protected readonly feed = inject(RunFeed).followOf(
    computed(() => (this.run.missing() ? null : (this.run.value()?.line.id ?? null))),
  );

  protected readonly fromHere = fromHere;
  protected readonly noLiveEvents = noLiveEventsWords;
  protected readonly roleWord = roleWord;

  protected readonly page = computed(() => {
    const answer = this.run.value();
    return answer ? pageOf(answer) : null;
  });

  protected readonly silent = computed(
    () => this.now()?.liveEvents === false && this.run.value()?.line.status === 'live',
  );

  // The worker saves the row of a run before it publishes its end, so one answer can name a gap that is none.
  protected readonly gaps = linkedSignal<RunResponse | undefined, boolean>({
    source: this.run.value,
    computation: (answer, previous) => answer?.hasGaps === true && previous?.source?.hasGaps === true,
  });

  // The number of events that the panel held when the page got its first answer.
  protected readonly heldAtFirst = linkedSignal<RunResponse | undefined, number>({
    source: this.run.value,
    computation: (answer, previous) => (previous?.source ? previous.value : (answer?.eventsHeld ?? 0)),
  });

  // The events of a run leave the topic in time, and its row stays.
  protected readonly gone = computed(() => {
    const answer = this.run.value();
    return !!answer && answer.recordPath !== null && answer.eventsHeld === 0 && this.feed().events.length === 0;
  });

  // Only the row counts the calls. Until it is there the feed does.
  protected readonly toolsUsed = computed(
    () => this.run.value()?.line.toolCalls ?? this.feed().events.filter(event => event.type === 'tool-called').length,
  );

  // An interrupted run has no end, so its time runs to the last event that is held.
  protected readonly time = computed(() => {
    const line = this.run.value()?.line;
    if (!line) {
      return '';
    }

    const last = this.feed().events.at(-1)?.at;
    if (line.durationMs !== null) {
      return clockWord(line.durationMs / 1000);
    }

    return last === undefined ? '' : clockWord(Math.max(0, (Date.parse(last) - Date.parse(line.startedAt)) / 1000));
  });
}

function pageOf({ line, task, repository, recordPath }: RunResponse) {
  const ref = line.task ?? task?.task ?? null;
  const look = line.status === 'ended' ? endedLooks[runTone(line)] : null;
  return {
    line,
    recordPath,
    task: ref,
    // A run whose start was lost names no job, so its role tells a run of a night.
    ofNight: line.role === 'sweep' || line.role === 'triage',
    title: ref?.title ?? roleWord(line.role),
    sub: sentenceOf(line, ref, repository),
    colour: line.status === 'interrupted' ? endedLooks.bad.colour : (look?.colour ?? null),
    timeLabel: timeLabels[line.status],
    state: task ? stateOf(task) : null,
    result: look ? { words: resultWord(line), look: look.result } : null,
    cost: costOf(line),
  };
}

// What the run does, built from its kind and its issue. An ended run is told in the past.
function sentenceOf(line: RunLine, task: TaskRef | null, repository: string | null): string {
  const past = line.status === 'ended';
  const issue = task?.issue ?? null;
  const ofIssue = issue === null ? '' : ` of issue #${issue}`;
  const forIssue = issue === null ? '' : ` for issue #${issue}`;
  const inRepository = repository === null ? '' : ` in ${repository}`;
  switch (line.kind) {
    case 'implement':
      return `The agent ${past ? 'wrote' : 'writes'} the change${forIssue}`;
    case 'fix':
      return `The agent ${past ? 'fixed' : 'fixes'} the change${forIssue}`;
    case 'review': {
      const what = line.attempt === null ? 'the change' : `attempt ${line.attempt}`;
      return `A second agent ${past ? 'reviewed' : 'reviews'} ${what}${ofIssue}`;
    }
    case 'plan':
      return `The planner ${past ? 'planned' : 'plans'} the epic${ofIssue}`;
    case 'sweep':
      return `The night run ${past ? 'looked' : 'looks'} for problems${inRepository}`;
    case 'triage':
      return `The night run ${past ? 'sorted' : 'sorts'} what was found${inRepository}`;
    default:
      return runName(line);
  }
}

// Where the task of the run stands now.
function stateOf(task: TaskLine) {
  return { step: task.step, halted: stateTone(task) === 'bad', word: stateWord(task) };
}

function costOf(line: RunLine): { words: string; soft: boolean } {
  if (line.costUsd !== null) {
    return { words: moneyWord(line.costUsd), soft: false };
  }

  return { words: line.status === 'ended' ? 'not known' : 'known at the end', soft: true };
}
