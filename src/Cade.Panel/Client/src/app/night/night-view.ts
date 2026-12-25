import { Component, computed, input } from '@angular/core';

import type { Night } from '../api/answers';
import { Notice } from '../shared/notice';
import { RunRow } from '../shared/run-row';
import { findingTone } from '../shared/tones';
import { daysAgo, findingWord, nightWord, timeWord } from '../shared/words';
import { Count } from './count';
import { Sky } from './sky';

/**
 * Where the findings of a night stand in the sky, in percent and in their order.
 * The first three are those of the draft.
 * Up to eight keep clear of each other also on a narrow page, and all twelve on a wide one.
 */
const places = [
  { x: 22, y: 40 },
  { x: 50, y: 20 },
  { x: 78, y: 44 },
  { x: 12, y: 4 },
  { x: 86, y: 4 },
  { x: 12, y: 66 },
  { x: 34, y: 66 },
  { x: 56, y: 60 },
  { x: 68, y: 12 },
  { x: 32, y: 8 },
  { x: 36, y: 36 },
  { x: 64, y: 36 },
];

const liveSentences = new Map([
  ['sweep', 'A sweep agent reads the repository now.'],
  ['triage', 'A triage agent sorts what was found now.'],
]);

const minuteMs = 60_000;

@Component({
  selector: 'cade-night-view',
  imports: [Count, Notice, RunRow, Sky],
  template: `
    @let shown = view();
    @if (older()) {
      <h2 class="ph2">{{ shown.title }}</h2>
    } @else {
      <h1 class="ptitle">{{ shown.title }}</h1>
    }
    <p class="psub">{{ shown.sub }}</p>
    @if (night().line.outcome === 'failed' && night().reason; as reason) {
      <cade-notice [words]="reason" />
    }
    <cade-sky [stars]="shown.stars" [used]="shown.used" [words]="shown.window" [from]="shown.from" [to]="shown.to" />
    <div class="stats">
      @for (number of shown.numbers; track $index) {
        <div class="stat">
          @if (number.value === null) {
            <b class="soft">open</b>
          } @else {
            <b><cade-count [value]="number.value" [money]="number.money" /></b>
          }
          <span>{{ number.label }}</span>
        </div>
      }
    </div>
    <div class="two mt20">
      <section class="box">
        <h2>{{ shown.running ? 'What runs' : 'What ran' }}</h2>
        @if (night().runs.length) {
          <div class="runs">
            @for (run of night().runs; track run.role + run.id) {
              <cade-run-row [run]="run" />
            }
          </div>
        } @else {
          <p class="label">{{ shown.running ? 'No run to show yet.' : 'Nothing ran.' }}</p>
        }
      </section>
      <section class="box">
        <h2>{{ shown.running ? 'Found so far' : 'What it found' }}</h2>
        @for (finding of shown.findings; track finding.key) {
          <div class="finding">
            <span>{{ finding.text }}</span>
            @if (finding.url) {
              <a class="pill t-good" [href]="finding.url" target="_blank" rel="noreferrer">
                Open issue #{{ finding.issue }}
              </a>
            } @else {
              <span class="pill" [class]="'t-' + finding.tone">{{ finding.word }}</span>
            }
          </div>
        } @empty {
          <p class="label">{{ shown.running ? 'Nothing found so far.' : 'Nothing was found.' }}</p>
        }
      </section>
    </div>
  `,
})
export class NightView {
  readonly night = input.required<Night>();
  /** True for a job that was opened from its row. Its title names its night, as does that of a night before yesterday. */
  readonly older = input(false);

  /** Has no timer of its own. Every poll brings a new night, so the bar of the window moves on with the poll. */
  protected readonly view = computed(() => viewOf(this.night(), this.older()));
}

export function dayWord(night: string): string {
  return new Date(night).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', timeZone: 'UTC' });
}

/** The first run tells when the night started, because the worker can take a night up after its window has opened. */
function viewOf(night: Night, older: boolean) {
  const { line } = night;
  const running = line.outcome === null && !line.interrupted;
  const started = night.runs[0]?.startedAt ?? night.windowStart;
  const findings = night.findings.map(finding => ({
    key: finding.key,
    text: finding.text,
    url: finding.issueUrl,
    issue: finding.issue,
    word: findingWord(finding),
    tone: findingTone(finding),
  }));
  const stars = findings.slice(0, places.length).map((finding, at) => ({
    ...places[at],
    key: finding.key,
    title: finding.text.trim().split('\n', 1)[0],
    verdict: finding.word,
    tone: finding.tone,
  }));
  return {
    running,
    title: running ? 'The night is running' : titleOf(night, older),
    sub: subOf(night, running, started),
    stars,
    used: usedOf(night, running),
    window: windowWords(night, running, started),
    from: timeWord(night.windowStart),
    to: timeWord(night.windowEnd),
    numbers: numbersOf(night, running),
    findings,
  };
}

/**
 * The night gets the time T00:00, because a date alone is read as UTC and the time of day makes it a day of the browser.
 * A night that started no run looked for nothing, so it says that it did not run and not that it found no problem.
 */
function titleOf(night: Night, older: boolean): string {
  const count = night.findings.length;
  const days = daysAgo(`${night.line.night}T00:00`);
  const isLast = !older && (days === 0 || days === 1);
  const which = isLast ? 'Last night' : `The night of ${dayWord(night.line.night)}`;
  if (night.line.outcome !== null && night.line.runsStarted === 0 && count === 0) {
    return `${which} did not run`;
  }

  const problems = count === 0 ? 'no problems' : count === 1 ? '1 problem' : `${count} problems`;
  return `${which} found ${problems}`;
}

/** A night that started no run has no end worth a time, so its sentence names none. */
function subOf(night: Night, running: boolean, started: string): string {
  const { repository, outcome, runsStarted, run } = night.line;
  const word = nightWord(night.line);
  if (outcome === null) {
    const first = `It started at ${timeWord(started)} for ${repository}.`;
    if (!running) {
      return `${first} ${word}.`;
    }

    const now = liveSentences.get(run?.kind ?? '');
    return now ? `${first} ${now}` : first;
  }

  return runsStarted && night.finishedAt
    ? `The night for ${repository} ended at ${timeWord(night.finishedAt)} and ${word}.`
    : `The night for ${repository} ${word}.`;
}

/** A night that was interrupted counts as one that used its whole window. */
function usedOf(night: Night, running: boolean): number {
  const start = Date.parse(night.windowStart);
  const end = Date.parse(night.windowEnd);
  const reached = running ? Date.now() : night.finishedAt === null ? end : Date.parse(night.finishedAt);
  return Math.min(100, Math.max(0, ((reached - start) / (end - start)) * 100));
}

/**
 * A failed job gets no duration.
 * The end of an interrupted job is the moment the worker came back, so a duration would count the time it was down.
 * Such a job ends as failed.
 */
function windowWords(night: Night, running: boolean, started: string): string {
  if (running) {
    return `runs since ${timeWord(started)}`;
  }

  if (night.finishedAt === null) {
    return 'interrupted';
  }

  const ended = `ended at ${timeWord(night.finishedAt)}`;
  if (!night.runs.length || night.line.outcome === 'failed') {
    return ended;
  }

  const minutes = Math.max(0, Math.round((Date.parse(night.finishedAt) - Date.parse(started)) / minuteMs));
  return `${ended}, after ${minutes === 1 ? '1 minute' : `${minutes} minutes`}`;
}

function numbersOf(night: Night, running: boolean) {
  const found = night.findings.length;
  const problems = found === 1 ? 'problem found' : 'problems found';
  const { runsStarted, costUsd } = night.line;
  return [
    { value: found, money: false, label: running ? `${problems} so far` : problems },
    { value: night.findings.filter(finding => finding.issue !== null).length, money: false, label: 'filed as an issue' },
    { value: runsStarted, money: false, label: runsStarted === 1 ? 'agent run' : 'agent runs' },
    { value: costUsd, money: true, label: costUsd === null ? 'spent, known at the end' : 'spent' },
  ];
}
