import type { Role } from '../api/answers';

export const rolesOfKinds = new Map<string, Role>([
  ['implement', 'writer'],
  ['fix', 'writer'],
  ['review', 'reviewer'],
  ['plan', 'planner'],
  ['sweep', 'sweep'],
  ['triage', 'triage'],
]);

const rolesOfStates = new Map<string, Role>([
  ['running', 'writer'],
  ['fixing', 'writer'],
  ['verifying', 'checks'],
  ['reviewing', 'reviewer'],
]);

// The run says who works. Without one the state does, and CADE itself is at work in every other state.
export function roleAtWork(state: string, kind: string | null | undefined): Role | 'cade' {
  return rolesOfKinds.get(kind ?? '') ?? rolesOfStates.get(state) ?? 'cade';
}
