import { Component, computed } from '@angular/core';

import type { SettingsAnswer, SettingsChange } from '../api/answers';
import { polled } from '../api/polled';
import { Avatar } from '../shared/avatar';
import { moneyWord, roleWord } from '../shared/words';
import { changeWords, columnWords, frameWords, minutesWord, whenWord } from './settings-words';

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

  protected readonly page = computed(() => {
    const answer = this.answer();
    return answer ? { recorded: answer.recorded, changes: answer.changes.map(changeRow) } : null;
  });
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
