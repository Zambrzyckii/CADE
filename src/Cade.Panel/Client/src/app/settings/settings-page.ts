import { Component, computed } from '@angular/core';

import type { RoleSettings, SettingsAnswer, SettingsChange } from '../api/answers';
import { polled } from '../api/polled';
import { Avatar } from '../shared/avatar';
import { moneyWord, roleWord } from '../shared/words';
import { fieldText } from './settings-edits';
import {
  changeWords,
  columnWords,
  controlLabels,
  frameWords,
  minutesWord,
  sourceWords,
  unitWords,
  unusedWords,
  whenWord,
} from './settings-words';

@Component({
  selector: 'cade-settings-page',
  imports: [Avatar],
  templateUrl: './settings-page.html',
})
export class SettingsPage {
  private readonly answer = polled<SettingsAnswer>('/api/settings').value;

  protected readonly words = frameWords;
  protected readonly columns = columnWords;
  protected readonly changeWords = changeWords;
  protected readonly units = unitWords;

  protected readonly page = computed(() => {
    const answer = this.answer();
    if (!answer) {
      return null;
    }

    return { recorded: answer.recorded, efforts: answer.efforts, changes: answer.changes.map(changeRow) };
  });

  protected readonly rows = computed(() => {
    const answer = this.answer();
    return answer ? answer.roles.map(role => roleRow(role, answer.models)) : [];
  });
}

function roleRow(settings: RoleSettings, offered: string[]) {
  const { role, changedAt, fileModel, refusal } = settings;
  const agent = roleWord(role);
  return {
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
