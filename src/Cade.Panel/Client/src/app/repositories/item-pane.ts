import { Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { TaskLine } from '../api/answers';
import type { ItemLine, ItemOffer, ItemResponse, PullRequestFacts } from '../api/repository-answers';
import { Markdown } from '../markdown/markdown';
import { Avatar } from '../shared/avatar';
import { fromHere } from '../shared/back-link';
import { CommandBox } from '../shared/command-box';
import { shortCommit } from '../shared/item-action-words';
import { ItemDecision } from '../shared/item-decision';
import { StopBar } from '../shared/stop-bar';
import { ItemComment } from './item-comment';
import { ItemLabels } from './item-labels';
import { bylineWords, changedWords, checksPill, paneWords, pillOf, runsWords, taskLinkWords } from './item-words';

@Component({
  selector: 'cade-item-pane',
  imports: [Avatar, CommandBox, ItemComment, ItemDecision, ItemLabels, Markdown, RouterLink, StopBar],
  templateUrl: './item-pane.html',
  host: { class: 'contents' },
})
export class ItemPane {
  readonly item = input<ItemResponse>();
  readonly nothingPicked = input.required<boolean>();

  readonly changed = output();

  protected readonly words = paneWords;
  protected readonly fromHere = fromHere;

  protected readonly view = computed(() => {
    const item = this.item();
    return item ? viewOf(item) : null;
  });
}

function viewOf(item: ItemResponse) {
  const { line, offer, commands } = item;
  return {
    pill: pillOf(line),
    changed: changedWords(line.changedAt),
    title: line.title,
    byline: bylineWords(item),
    text: item.text.trim() ? item.text : null,
    labels: line.labels,
    offer,
    repositoryLabels: item.repositoryLabels,
    facts: factsOf(item),
    issue: line.kind === 'issue' ? { work: workOf(line), sentence: sentenceOf(line, offer) } : null,
    stop: stopOf(line.task),
    command: commands && line.task ? { task: line.task.task.key, offer: commands } : null,
    url: item.url,
  };
}

function factsOf({ line, openedBy, pullRequest, offer }: ItemResponse) {
  if (line.kind !== 'pull_request') {
    return null;
  }

  const review = offer.merge?.reviewReasons ?? [];
  const branches = pullRequest ? { ...branchesOf(pullRequest, openedBy !== 'other'), review } : null;
  const task = line.task ? taskLinkOf(line.task) : null;
  return branches || task ? { branches, task } : null;
}

function branchesOf({ headBranch, baseBranch, head, draft, checks }: PullRequestFacts, ofOwner: boolean) {
  return {
    head: headBranch,
    base: baseBranch,
    commit: shortCommit(head),
    checks: ofOwner ? checksPill(checks) : null,
    draft,
  };
}

function taskLinkOf({ task }: TaskLine) {
  return { key: task.key, words: taskLinkWords(task.title, task.issue) };
}

function workOf({ task }: ItemLine) {
  return task ? { key: task.task.key, words: runsWords(task.runs, task.costUsd) } : null;
}

function sentenceOf({ state, task, finding }: ItemLine, { takes }: ItemOffer) {
  if (takes.includes('reject_finding')) {
    return { look: '', words: paneWords.foundAtNight };
  }

  if (takes.includes('start')) {
    return { look: '', words: paneWords.notTaken };
  }

  if (state === 'open' || task) {
    return null;
  }

  return { look: 'soft', words: finding ? paneWords.rejected : paneWords.closedIssue };
}

function stopOf(task: TaskLine | null) {
  return task?.canStop ? { key: task.task.key, attempt: task.attempt, queued: task.state === 'queued' } : null;
}
