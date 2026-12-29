import type { RoleSettings } from '../api/answers';
import { minutesOf } from './settings-words';

export type SettingField = 'model' | 'effort' | 'maxTurns' | 'maxBudgetUsd' | 'minutes';

export function fieldText(role: RoleSettings, field: SettingField): string {
  return String(field === 'minutes' ? minutesOf(role.timeoutSeconds) : role[field]);
}
