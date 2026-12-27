import { Component, computed, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';

import type { DecidedPullRequest, StageSum, StatisticsResponse } from '../api/answers';
import { polled } from '../api/polled';
import { Avatar } from '../shared/avatar';
import { BackLink } from '../shared/back-link';
import { percentOf } from '../shared/timeline';
import { barName, clockWord, daysAgo, durationWord, moneyWord, roleWord } from '../shared/words';
import { ColumnPart, Columns } from './columns';

type Period = StatisticsResponse['period'];

const periodWords: Record<Period, { tab: string; before: string; nothing: string }> = {
  today: { tab: 'Today', before: 'yesterday', nothing: 'Nothing yesterday' },
  week: { tab: '7 days', before: 'the 7 days before', nothing: 'Nothing in the 7 days before' },
  month: { tab: '30 days', before: 'the 30 days before', nothing: 'Nothing in the 30 days before' },
};

const decisionKinds: Record<DecidedPullRequest['decision'], { shape: string; colour: string; words: string }> = {
  'as-is': { shape: 'asis', colour: 'var(--ok)', words: 'Merged as it was' },
  changed: { shape: 'changed', colour: 'var(--wait)', words: 'Merged after your changes' },
  closed: { shape: 'closed', colour: 'var(--dust)', words: 'Closed without a merge' },
};

const costParts: ColumnPart[] = [{ name: 'Spent', words: 'spent', colour: 'var(--blue)' }];

const runParts: ColumnPart[] = [
  { name: 'Went well', words: 'went well', colour: 'var(--blue)' },
  { name: 'Went wrong', words: 'went wrong', colour: 'var(--bad)' },
];

const neutral = 'var(--dust)';

@Component({
  selector: 'cade-statistics-page',
  imports: [Avatar, BackLink, Columns, RouterLink],
  templateUrl: './statistics-page.html',
})
export class StatisticsPage {
  private readonly address = inject(ActivatedRoute).snapshot.paramMap.get('period') ?? '';
  private readonly answer = polled<StatisticsResponse>(pathOf(this.address));

  protected readonly missing = this.answer.missing;
  protected readonly moneyWord = moneyWord;
  protected readonly countOf = String;
  protected readonly costParts = costParts;
  protected readonly runParts = runParts;
  protected readonly periods = Object.entries(periodWords).map(([key, { tab }]) => ({ key, tab }));

  protected readonly page = computed(() => {
    const answer = this.answer.value();
    return answer ? pageOf(answer) : null;
  });
}

function pathOf(period: string): string {
  const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  return `/api/statistics/${encodeURIComponent(period)}?zone=${encodeURIComponent(zone)}`;
}

function pageOf(answer: StatisticsResponse) {
  const { period } = answer;
  const unit = period === 'today' ? 'hour' : 'day';
  const slots = answer.slots.map(slot => ({
    ...slot,
    ...(period === 'today' ? hourWords(slot.from) : dayWords(slot.from, period)),
  }));
  return {
    period,
    tiles: tilesOf(answer),
    spentHeading: `Spent per ${unit}`,
    spent: slots.map(slot => ({ ...slot, values: [slot.costUsd] })),
    runsHeading: `Runs per ${unit}`,
    runs: slots.map(slot => ({ ...slot, values: [slot.wentWell, slot.wentWrong] })),
    roles: rolesOf(answer),
    pulls: pullsOf(answer.pullRequests),
    stages: stagesOf(answer.stages),
  };
}

function hourWords(from: string) {
  const hour = new Date(from).getHours();
  const two = (value: number) => String(value).padStart(2, '0');
  return { name: `${two(hour)}:00 to ${two(hour + 1)}:00`, label: hour % 3 ? '' : two(hour) };
}

function dayWords(from: string, period: Period) {
  const day = new Date(from);
  const ago = daysAgo(from);
  const long = () => day.toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long' });
  const short = () => day.toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric' });
  return {
    name: ago === 0 ? 'Today' : ago === 1 ? 'Yesterday' : long(),
    label: period === 'month' && ago % 5 ? '' : short(),
  };
}

function tilesOf({ period, totals, before }: StatisticsResponse) {
  const wait = (ms: number | null) => (ms === null ? null : durationWord(ms));
  return [
    { label: 'Spent', value: moneyWord(totals.costUsd), ...changeOf(totals.costUsd, before.costUsd, true, period) },
    {
      label: 'Runs',
      value: String(totals.runs),
      colour: totals.wentWrong ? 'var(--bad)' : 'var(--ok)',
      note: `${totals.wentWrong} went wrong`,
    },
    {
      label: 'Pull requests opened',
      value: String(totals.pullRequests),
      ...changeOf(totals.pullRequests, before.pullRequests, false, period),
    },
    {
      label: 'Median time to a pull request',
      value: wait(totals.toPullRequestMs),
      colour: neutral,
      note: 'From the label to the pull request',
    },
    {
      label: 'A decision waited for you',
      value: wait(totals.answerWaitMs),
      colour: neutral,
      note: 'Median, from the question to your answer',
    },
    {
      label: 'A merge or a split waited for you',
      value: wait(totals.decisionWaitMs),
      colour: neutral,
      note: 'Median, from the proposal to your decision',
    },
  ];
}

function changeOf(now: number, before: number, lessIsGood: boolean, period: Period) {
  const words = periodWords[period];
  if (before === 0 && now !== 0) {
    return { colour: neutral, note: words.nothing };
  }

  const share = before ? Math.round((Math.abs(now - before) / before) * 100) : 0;
  if (share === 0) {
    return { colour: neutral, note: `The same as ${words.before}` };
  }

  const less = now < before;
  return {
    colour: less === lessIsGood ? 'var(--ok)' : 'var(--bad)',
    note: `${share}% ${less ? 'less' : 'more'} than ${words.before}`,
  };
}

function rolesOf({ roles, totals }: StatisticsResponse) {
  const dearest = Math.max(0, ...roles.map(row => row.costUsd));
  return roles.map(({ role, runs, wentWrong, medianMs, costUsd }) => ({
    role,
    name: roleWord(role),
    runs,
    wentWrong,
    median: medianMs === null ? null : clockWord(medianMs / 1000),
    spent: costUsd ? moneyWord(costUsd) : '',
    meter: costUsd
      ? {
          width: percentOf(costUsd, dearest),
          words: `${Math.round(percentOf(costUsd, totals.costUsd))}% of what was spent`,
        }
      : null,
  }));
}

function pullsOf(pullRequests: DecidedPullRequest[]) {
  const marks = pullRequests.map(({ number, decision }) => {
    const kind = decisionKinds[decision];
    return { number, ...kind, spoken: `Pull request #${number}, ${kind.words.toLowerCase()}` };
  });
  const kinds = Object.values(decisionKinds).map(kind => ({
    ...kind,
    count: marks.filter(mark => mark.shape === kind.shape).length,
  }));

  const asIs = marks.filter(mark => mark.shape === decisionKinds['as-is'].shape).length;
  const merged = asIs === 1 ? 'was merged as it was' : 'were merged as they were';
  return { marks, kinds, sentence: `${asIs} of them ${merged}. The newest is on the right.` };
}

function stagesOf(stages: StageSum[]) {
  const spent = stages.reduce((sum, row) => sum + row.totalMs, 0);
  const longest = Math.max(0, ...stages.map(row => row.totalMs));
  return stages.map(({ state, times, medianMs, totalMs }) => ({
    state,
    name: barName('stage', state),
    times,
    median: clockWord(medianMs / 1000),
    width: percentOf(totalMs, longest),
    words: `${Math.round(percentOf(totalMs, spent))}% of the time`,
    total: durationWord(totalMs),
  }));
}
