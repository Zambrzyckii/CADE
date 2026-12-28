import { Component, computed, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';

import type { CommandOffer, Note, RunLine, TaskLine, TaskResponse } from '../api/answers';
import { polled } from '../api/polled';
import { Markdown } from '../markdown/markdown';
import { Avatar } from '../shared/avatar';
import { BackLink } from '../shared/back-link';
import { CommandBox } from '../shared/command-box';
import { formWords } from '../shared/command-words';
import { conversationWords, pullRequestLabel } from '../shared/document-words';
import { Dots } from '../shared/dots';
import { roleAtWork } from '../shared/roles';
import { RunRow } from '../shared/run-row';
import { StopBar } from '../shared/stop-bar';
import { TimelineView } from '../shared/timeline';
import { Tone, stateTone } from '../shared/tones';
import { daysAgo, stateWord, timeWord, whereWords } from '../shared/words';
import { Thread } from './thread';

const stopHintWords = 'An agent that works cannot read a message. You can stop it.';

const retryHintWords =
  'An agent that works cannot read a message. You can stop it and then tell it what to do with a retry.';

@Component({
  selector: 'cade-task-page',
  imports: [Avatar, BackLink, CommandBox, Dots, Markdown, RunRow, StopBar, Thread, TimelineView],
  templateUrl: './task-page.html',
})
export class TaskPage {
  private readonly key = inject(ActivatedRoute).snapshot.paramMap.get('key') ?? '';
  private readonly task = polled<TaskResponse>(`/api/tasks/${encodeURIComponent(this.key)}`);

  protected readonly missing = this.task.missing;
  protected readonly refresh = this.task.refresh;
  protected readonly timeWord = timeWord;
  protected readonly conversationWords = conversationWords;

  protected readonly page = computed(() => {
    const answer = this.task.value();
    return answer ? pageOf(answer) : null;
  });
}

function pageOf({ line, spec, attempts, commands, notes, pullRequestText }: TaskResponse) {
  const tone = stateTone(line);
  const live = attempts.flatMap(attempt => attempt.runs).find(run => run.status === 'live');
  return {
    line,
    spec,
    pullRequest: pullRequestOf(line, pullRequestText),
    tone,
    state: stateWord(line),
    where: whereWords(line.task.repository, line.task.issue),
    role: roleAtWork(line.state, line.kind, live?.kind),
    current: currentOf(tone),
    attempts: attempts.map(({ number, runs, timeline }) => ({ number, runs, timeline, started: startedWords(runs) })),
    conversation: conversationOf(line, commands, notes),
  };
}

function pullRequestOf({ pullRequest }: TaskLine, text: string | null) {
  return text ? { label: pullRequestLabel(pullRequest), text } : null;
}

function conversationOf(line: TaskLine, offer: CommandOffer | null, notes: Note[]) {
  const reply = replyOf(line, offer);
  return notes.length || reply ? { notes, reply } : null;
}

function replyOf(line: TaskLine, offer: CommandOffer | null) {
  if (offer && (offer.takes.length || offer.sent || offer.retryFrom)) {
    return commandReplyOf(offer);
  }

  return line.canStop ? stopReplyOf(line, offer !== null) : null;
}

function commandReplyOf(offer: CommandOffer) {
  const kind = offer.takes.at(0) ?? offer.sent?.kind ?? 'retry';
  const isSent = offer.sent !== null && offer.sent.state !== 'failed';
  return {
    title: formWords(kind === 'approve' ? 'reject' : kind, offer.number).title,
    small: isSent ? null : 'not sent yet',
    offer,
    stop: null,
  };
}

function stopReplyOf({ state, attempt }: TaskLine, takesCommands: boolean) {
  const queued = state === 'queued';
  return {
    title: queued ? 'This task waits for an agent' : 'An agent works on this task',
    small: 'nothing to answer',
    offer: null,
    stop: { attempt, queued, hint: takesCommands ? retryHintWords : stopHintWords },
  };
}

function currentOf(tone: Tone): 'at' | 'halt' | 'done' {
  if (tone === 'bad') {
    return 'halt';
  }

  return tone === 'work' ? 'at' : 'done';
}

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
