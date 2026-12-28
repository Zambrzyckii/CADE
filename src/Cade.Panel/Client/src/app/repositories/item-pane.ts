import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { TaskLine } from '../api/answers';
import type { ItemLine, ItemResponse, PullRequestFacts } from '../api/repository-answers';
import { Markdown } from '../markdown/markdown';
import { Avatar } from '../shared/avatar';
import { fromHere } from '../shared/back-link';
import { ItemLabels } from './item-labels';
import { bylineWords, changedWords, checksPill, paneWords, pillOf, runsWords, taskLinkWords } from './item-words';

const shortCommit = 7;

@Component({
  selector: 'cade-item-pane',
  imports: [Avatar, ItemLabels, Markdown, RouterLink],
  templateUrl: './item-pane.html',
  host: { class: 'contents' },
})
export class ItemPane {
  readonly item = input<ItemResponse>();
  readonly nothingPicked = input.required<boolean>();

  protected readonly words = paneWords;
  protected readonly fromHere = fromHere;

  protected readonly view = computed(() => {
    const item = this.item();
    return item ? viewOf(item) : null;
  });
}

function viewOf(item: ItemResponse) {
  const { line } = item;
  return {
    pill: pillOf(line),
    changed: changedWords(line.changedAt),
    title: line.title,
    byline: bylineWords(item),
    text: item.text.trim() ? item.text : null,
    labels: line.labels,
    facts: factsOf(item),
    work: workOf(line),
    url: item.url,
  };
}

function factsOf({ line, openedBy, pullRequest }: ItemResponse) {
  if (line.kind !== 'pull_request') {
    return null;
  }

  const branches = pullRequest ? branchesOf(pullRequest, openedBy !== 'other') : null;
  const task = line.task ? taskLinkOf(line.task) : null;
  return branches || task ? { branches, task } : null;
}

function branchesOf({ headBranch, baseBranch, head, draft, checks }: PullRequestFacts, ofOwner: boolean) {
  return {
    head: headBranch,
    base: baseBranch,
    commit: head.slice(0, shortCommit),
    checks: ofOwner ? checksPill(checks) : null,
    draft,
  };
}

function taskLinkOf({ task }: TaskLine) {
  return { key: task.key, words: taskLinkWords(task.title, task.issue) };
}

function workOf({ kind, task }: ItemLine) {
  return kind === 'issue' && task ? { key: task.task.key, words: runsWords(task.runs, task.costUsd) } : null;
}
