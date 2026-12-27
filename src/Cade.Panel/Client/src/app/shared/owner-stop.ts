import type { RunLine, TaskLine } from '../api/answers';

export function stoppedByOwner(run: RunLine, task: TaskLine | null): boolean {
  if (run.status !== 'interrupted' || !task) {
    return false;
  }

  return task.stoppedByOwner && run.attempt === task.attempt;
}
