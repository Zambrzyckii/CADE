import type { ActiveTask, LiveRun, NightLine, Role } from '../api/answers';
import { roleWord, stateWord, whereWords } from '../shared/words';

// What one card of the page Now shows, for a task or for a run of a night.
export interface Work {
  id: string;
  role: Role | 'cade';
  title: string;
  where: string;
  since: string;
  words: string;
  task: { key: number; step: number } | null; // null for a run of a night
  run: string | null;
  checking: boolean;
  interrupted: boolean;
}

const leasedStates = new Set(['running', 'verifying', 'reviewing', 'fixing', 'gated']);

const rolesOfKinds = new Map<string, Role>([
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

export function isLeased(task: ActiveTask): boolean {
  return leasedStates.has(task.state);
}

// The run says who works. Without one the state does, and CADE itself is at work in every other state.
export function roleOfTask(task: ActiveTask): Role | 'cade' {
  return rolesOfKinds.get(task.run?.kind ?? '') ?? rolesOfStates.get(task.state) ?? 'cade';
}

export function sinceOfTask(task: ActiveTask): string {
  return task.run?.startedAt ?? task.stateSince;
}

export function workOfTask(task: ActiveTask): Work {
  return {
    id: `task-${task.task.key}`,
    role: roleOfTask(task),
    title: task.task.title,
    where: whereWords(task.task.repository, task.task.issue),
    since: sinceOfTask(task),
    words: stateWord({ ...task, waitsFor: null, mergeState: null }),
    task: { key: task.task.key, step: task.step },
    run: task.run?.id ?? null,
    checking: task.state === 'verifying',
    interrupted: task.interrupted,
  };
}

export function workOfNight(night: NightLine, run: LiveRun): Work {
  const role = rolesOfKinds.get(run.kind) ?? 'sweep';
  return {
    id: `night-${night.job}`,
    role,
    title: roleWord(role),
    where: `${night.repository}, night run`,
    since: run.startedAt,
    words: role === 'triage' ? 'Sorts what was found' : 'Looks for problems',
    task: null,
    run: run.id,
    checking: false,
    interrupted: false,
  };
}
