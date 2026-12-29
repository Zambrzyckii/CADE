import { Component, computed, linkedSignal, signal } from '@angular/core';

import type { RoleSettings, SettingsAnswer, SettingsChange } from '../api/answers';
import { sendJson } from '../api/panel-api';
import { polled } from '../api/polled';
import { Avatar } from '../shared/avatar';
import { noAnswerWords } from '../shared/command-words';
import { moneyWord, roleWord } from '../shared/words';
import { Amount } from './amount';
import { Choice } from './choice';
import { Edits, SettingField, changedRoles, fieldText, liveEdits, saveBody, withEdit } from './settings-edits';
import {
  barWords,
  changeWords,
  columnWords,
  controlLabels,
  frameWords,
  minutesWord,
  savedWords,
  sourceWords,
  unitWords,
  unusedWords,
  whenWord,
} from './settings-words';

@Component({
  selector: 'cade-settings-page',
  imports: [Amount, Avatar, Choice],
  templateUrl: './settings-page.html',
})
export class SettingsPage {
  private readonly poll = polled<SettingsAnswer>('/api/settings');
  private readonly answer = this.poll.value;
  private readonly roles = computed(() => this.answer()?.roles ?? []);
  private readonly edits = linkedSignal<readonly RoleSettings[], Edits>({
    source: this.roles,
    computation: (roles, previous) => liveEdits(previous?.value ?? {}, roles),
  });
  private readonly builds = signal(0);
  protected readonly sending = signal(false);

  protected readonly words = frameWords;
  protected readonly columns = columnWords;
  protected readonly changeWords = changeWords;
  protected readonly units = unitWords;
  protected readonly barWords = barWords;

  protected readonly outcome = signal<{ tone: 'ok' | 'bad'; words: string } | null>(null);

  protected readonly page = computed(() => {
    const answer = this.answer();
    if (!answer) {
      return null;
    }

    return { recorded: answer.recorded, efforts: answer.efforts, changes: answer.changes.map(changeRow) };
  });

  protected readonly rows = computed(() => {
    const build = this.builds();
    const answer = this.answer();
    return answer ? answer.roles.map(settings => roleRow(settings, answer.models, build)) : [];
  });

  protected readonly edited = computed(() => Object.keys(this.edits()).length > 0);
  protected readonly savable = computed(() => !this.sending() && changedRoles(this.roles(), this.edits()).length > 0);

  protected type(settings: RoleSettings, field: SettingField, text: string): void {
    this.edits.update(edits => liveEdits(withEdit(edits, settings, field, text), this.roles()));
    this.outcome.set(null);
  }

  protected discard(): void {
    this.rebuild();
    this.outcome.set(null);
  }

  protected async save(): Promise<void> {
    const body = saveBody(this.roles(), this.edits());
    this.sending.set(true);
    this.outcome.set(null);
    let refusal: string | null;
    try {
      refusal = await sendJson('/api/settings', body);
    } catch {
      this.outcome.set({ tone: 'bad', words: noAnswerWords });
      return;
    } finally {
      this.sending.set(false);
    }

    if (refusal === null) {
      this.rebuild();
    }

    this.poll.refresh();
    this.outcome.set(refusal === null ? { tone: 'ok', words: savedWords } : { tone: 'bad', words: refusal });
  }

  private rebuild(): void {
    this.edits.set({});
    this.builds.update(build => build + 1);
  }
}

function roleRow(settings: RoleSettings, offered: string[], build: number) {
  const { role, changedAt, fileModel, refusal } = settings;
  const agent = roleWord(role);
  return {
    key: `${role} ${build}`,
    settings,
    role,
    agent,
    labels: controlLabels(agent),
    source: sourceWords(changedAt),
    unused: refusal === null ? null : unusedWords(refusal),
    model: fieldText(settings, 'model'),
    models: offered.includes(fileModel) ? offered : [...offered, fileModel],
    effort: fieldText(settings, 'effort'),
    turns: fieldText(settings, 'maxTurns'),
    budget: fieldText(settings, 'maxBudgetUsd'),
    minutes: fieldText(settings, 'minutes'),
  };
}

function changeRow(change: SettingsChange) {
  return {
    id: change.id,
    when: whenWord(change.changedAt),
    role: change.role,
    agent: roleWord(change.role),
    model: change.model,
    effort: change.effort,
    turns: change.maxTurns,
    budget: moneyWord(change.maxBudgetUsd),
    timeLimit: minutesWord(change.timeoutSeconds),
  };
}
