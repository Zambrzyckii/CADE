import { Component, computed } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { NightLine, NowResponse } from '../api/answers';
import { polled } from '../api/polled';
import { Avatar } from '../shared/avatar';
import { fromHere } from '../shared/back-link';
import { Notice } from '../shared/notice';
import { Since } from '../shared/since';
import { countWord, moneyWord, nightWord, whereWords } from '../shared/words';
import { workingAgents } from '../shared/working-agents';
import { AgentCard } from './agent-card';
import { Rail } from './rail';
import { isLeased, workOfNight, workOfTask } from './work';

const noLiveEventsWords =
  'Live events are missing because Kafka does not answer. The agents go on, and the steps below are current.';

@Component({
  selector: 'cade-now-page',
  imports: [AgentCard, Avatar, Notice, Rail, RouterLink, Since],
  templateUrl: './now-page.html',
})
export class NowPage {
  private readonly answer = polled<NowResponse>('/api/now').value;

  protected readonly fromHere = fromHere;
  protected readonly noLiveEvents = noLiveEventsWords;
  protected readonly whereWords = whereWords;

  protected readonly page = computed(() => {
    const answer = this.answer();
    return answer ? pageOf(answer) : null;
  });
}

/**
 * The worker counts as stopped only when every lease has run out.
 * One live lease shows a worker that lives, also when no agent works, as in the checks or at the gate.
 */
function pageOf(now: NowResponse) {
  const nightCards = now.lastNights.flatMap(night => (night.run ? [workOfNight(night, night.run)] : []));
  const working = workingAgents(now);
  const leased = now.onTheLine.filter(isLeased);
  const stopped = working === 0 && leased.length > 0 && leased.every(task => task.interrupted);
  return {
    title: stopped ? 'The worker has stopped' : titleOf(working),
    sub: stopped ? 'Its leases have run out. Start it, and it takes the tasks up again.' : subOf(now),
    stopped,
    liveEvents: now.liveEvents,
    brokerConfigured: now.brokerConfigured,
    onTheLine: now.onTheLine,
    cards: [...leased.map(workOfTask), ...nightCards],
    queued: now.onTheLine.filter(task => task.state === 'queued'),
    nights: now.lastNights.map(night => ({
      job: night.job,
      repository: night.repository,
      words: nightWord(night),
      result: resultOf(night),
    })),
  };
}

function titleOf(working: number): string {
  if (working === 0) {
    return 'No agent is working';
  }

  return working === 1 ? '1 agent is working' : `${working} agents are working`;
}

function subOf(now: NowResponse): string {
  if (!now.onTheLine.length) {
    const night = now.lastNights.find(line => line.run);
    return night
      ? `The night run looks for problems in ${night.repository}. No task is on the line.`
      : 'Give an issue the label agent, and it shows up here within a minute.';
  }

  const checking = now.onTheLine.filter(task => task.state === 'verifying').length;
  const queued = now.onTheLine.filter(task => task.state === 'queued').length;
  const sentences = [];
  if (checking) {
    sentences.push(checking === 1 ? '1 task is in the checks.' : `${checking} tasks are in the checks.`);
  }

  if (queued) {
    sentences.push(queued === 1 ? '1 more task waits for a free agent.' : `${queued} more tasks wait for a free agent.`);
  }

  return sentences.join(' ');
}

/** The cost is left out while the night has no outcome, because it is not known until then. */
function resultOf(night: NightLine): string {
  const findings = countWord(night.findings, 'finding');
  return night.costUsd === null ? findings : `${findings}, ${moneyWord(night.costUsd)}`;
}
