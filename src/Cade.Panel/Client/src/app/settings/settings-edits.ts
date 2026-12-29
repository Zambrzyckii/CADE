import type { RoleSettings, SaveSettingsBody } from '../api/answers';
import { minutesOf } from './settings-words';

export type SettingField = 'model' | 'effort' | 'maxTurns' | 'maxBudgetUsd' | 'minutes';

// base is the text of the answer when he started to type.
export interface Edit {
  text: string;
  base: string;
}

export type Edits = Readonly<Record<string, Edit>>;

const fields: SettingField[] = ['model', 'effort', 'maxTurns', 'maxBudgetUsd', 'minutes'];

export function fieldText(role: RoleSettings, field: SettingField): string {
  return String(field === 'minutes' ? minutesOf(role.timeoutSeconds) : role[field]);
}

export function withEdit(edits: Edits, role: RoleSettings, field: SettingField, text: string): Edits {
  const key = editKey(role, field);
  const base = fieldText(role, field);
  if (text === base) {
    return Object.fromEntries(Object.entries(edits).filter(([other]) => other !== key));
  }

  return { ...edits, [key]: { text, base } };
}

export function liveEdits(edits: Edits, roles: readonly RoleSettings[]): Edits {
  const texts = new Map(roles.flatMap(role => fields.map(field => [editKey(role, field), fieldText(role, field)] as const)));
  return Object.fromEntries(Object.entries(edits).filter(([key, edit]) => texts.get(key) === edit.base));
}

export function changedRoles(roles: readonly RoleSettings[], edits: Edits): RoleSettings[] {
  return roles.filter(role => role.refusal !== null || fields.some(field => editKey(role, field) in edits));
}

export function saveBody(roles: readonly RoleSettings[], edits: Edits): SaveSettingsBody {
  return { roles: changedRoles(roles, edits).map(role => entryOf(role, edits)) };
}

function editKey(role: RoleSettings, field: SettingField): string {
  return `${role.role} ${field}`;
}

function entryOf(role: RoleSettings, edits: Edits) {
  const typed = (field: SettingField): Edit | undefined => edits[editKey(role, field)];

  return {
    role: role.role,
    basis: role.basis,
    model: typed('model')?.text ?? role.model,
    effort: typed('effort')?.text ?? role.effort,
    maxTurns: numberOf(typed('maxTurns'), role.maxTurns),
    maxBudgetUsd: numberOf(typed('maxBudgetUsd'), role.maxBudgetUsd),
    timeoutSeconds: secondsOf(typed('minutes'), role.timeoutSeconds),
  };
}

function numberOf(edit: Edit | undefined, answered: number): number | null {
  return edit === undefined ? answered : typedNumber(edit.text);
}

function secondsOf(edit: Edit | undefined, answered: number): number | null {
  if (edit === undefined) {
    return answered;
  }

  const minutes = typedNumber(edit.text);
  return minutes === null ? null : Math.round(minutes * 60);
}

function typedNumber(text: string): number | null {
  const number = Number(text);
  return text === '' || !Number.isFinite(number) ? null : number;
}
