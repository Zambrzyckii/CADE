import { Component, computed, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { AgentsResponse, Role, RunLine } from '../api/answers';
import { polled } from '../api/polled';
import { Avatar } from '../shared/avatar';
import { fromHere } from '../shared/back-link';
import { followRowLink } from '../shared/row-link';
import { Since } from '../shared/since';
import { runTone } from '../shared/tones';
import { clockWord, countWord, moneyWord, resultReason, resultWord, roleWord } from '../shared/words';

type Crew = 'all' | 'bad' | Role;

// The order of the tiles.
const roles: Role[] = ['writer', 'reviewer', 'planner', 'checks', 'sweep', 'triage'];

const dayMs = 86_400_000;

@Component({
  selector: 'cade-agents-page',
  imports: [Avatar, RouterLink, Since],
  templateUrl: './agents-page.html',
})
export class AgentsPage {
  private readonly answer = polled<AgentsResponse>('/api/agents').value;

  protected readonly chosen = signal<Crew>('all');
  protected readonly followRowLink = followRowLink;
  protected readonly fromHere = fromHere;

  protected readonly page = computed(() => {
    const answer = this.answer();
    return answer ? pageOf(answer.runs, this.chosen()) : null;
  });
}

function pageOf(runs: RunLine[], chosen: Crew) {
  const wrong = runs.filter(run => run.wentWrong);
  const tiles = tilesOf(runs, wrong.length);
  // A role whose runs have left the answer has no tile. The choice stays, and all runs show until the role is back.
  const crew = tiles.some(tile => tile.key === chosen) ? chosen : 'all';
  const shown = crew === 'all' ? runs : crew === 'bad' ? wrong : runs.filter(run => run.role === crew);
  return { sub: subOf(runs.length, wrong.length), tiles, crew, rows: shown.map(rowOf) };
}

function tilesOf(runs: RunLine[], wrong: number) {
  const crews = roles.flatMap(role => {
    const count = runs.filter(run => run.role === role).length;
    return count ? [{ key: role as Crew, words: roleWord(role), tone: `r-${role}`, count }] : [];
  });
  return [
    { key: 'all' as Crew, words: 'All runs', tone: '', count: runs.length },
    ...crews,
    { key: 'bad' as Crew, words: 'Went wrong', tone: 't-bad', count: wrong },
  ];
}

function subOf(runs: number, wrong: number): string {
  if (!runs) {
    return 'No run in the last seven days.';
  }

  const went = wrong === 0 ? 'None' : String(wrong);
  return `${countWord(runs, 'run')} in the last seven days, the newest on top. ${went} of them went wrong.`;
}

// A row leads to its run, and a row of the checks to its task.
function rowOf(run: RunLine) {
  const checks = run.role === 'checks';
  const link = checks ? (run.task ? ['/tasks', run.task.key] : null) : ['/runs', run.id];
  return {
    // The line of the checks can carry the id of a run.
    key: `${run.role}-${run.id}`,
    run,
    link,
    started: startedWord(run.startedAt),
    agent: roleWord(run.role),
    where: whereOf(run),
    tone: runTone(run),
    result: resultWord(run),
    why: resultReason(run),
    time: run.durationMs === null ? '' : clockWord(run.durationMs / 1000),
    cost: costOf(run),
  };
}

// The issue and the attempt of the task, each only when it is known.
function whereOf(run: RunLine): string {
  const issue = run.task?.issue ?? null;
  const parts = [issue === null ? null : `#${issue}`, run.attempt === null ? null : `attempt ${run.attempt}`];
  return parts.filter(part => part !== null).join(', ');
}

function costOf(run: RunLine): string {
  if (run.costUsd !== null) {
    return moneyWord(run.costUsd);
  }

  return run.status === 'live' && run.role !== 'checks' ? 'open' : '';
}

// The day and the time of the browser, as "today, 14:02".
function startedWord(at: string): string {
  const started = new Date(at);
  const days = Math.round((new Date().setHours(0, 0, 0, 0) - new Date(at).setHours(0, 0, 0, 0)) / dayMs);
  const day = days <= 0 ? 'today' : days === 1 ? 'yesterday' : `${days} days ago`;
  return `${day}, ${started.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })}`;
}
