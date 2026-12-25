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

// The run says who works. Without one the task does, and CADE itself is at work in every other state.
export function roleAtWork(state: string, taskKind: string, runKind: string | null | undefined): Role | 'cade' {
  const role = rolesOfKinds.get(runKind ?? '');
  if (role) {
    return role;
  }

  // RunningStage of the worker plans an epic in running and starts no writer for it.
  if (taskKind === 'epic' && state === 'running') {
    return 'planner';
  }

  return rolesOfStates.get(state) ?? 'cade';
}
