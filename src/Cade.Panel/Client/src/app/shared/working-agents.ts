import type { NowResponse } from '../api/answers';

/** The states of a task in which an agent writes or reads. */
export const agentStates = new Set(['running', 'fixing', 'reviewing']);

/**
 * A task counts by its state too, also without a run.
 * Postgres decides whether a task is at work, and the event of its run may never arrive.
 */
export function workingAgents(now: NowResponse): number {
  const tasks = now.onTheLine.filter(task => task.run || (!task.interrupted && agentStates.has(task.state)));
  return tasks.length + now.lastNights.filter(night => night.run).length;
}
