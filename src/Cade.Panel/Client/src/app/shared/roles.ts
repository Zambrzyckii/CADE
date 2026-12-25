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

/**
 * The run says who works.
 * Without one the task does, and CADE itself is at work in every other state.
 * An epic in running has the planner, because RunningStage of the worker plans it there and starts no writer for it.
 */
export function roleAtWork(state: string, taskKind: string, runKind: string | null | undefined): Role | 'cade' {
  const role = rolesOfKinds.get(runKind ?? '');
  if (role) {
    return role;
  }

  if (taskKind === 'epic' && state === 'running') {
    return 'planner';
  }

  return rolesOfStates.get(state) ?? 'cade';
}
