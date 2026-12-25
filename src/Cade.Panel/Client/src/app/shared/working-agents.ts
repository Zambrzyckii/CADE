import type { NowResponse } from '../api/answers';

// The states of a task in which an agent writes or reads.
export const agentStates = new Set(['running', 'fixing', 'reviewing']);

// One count for the title of Now and the number on its tab. Postgres decides whether a task is at work, and the event of
// its run may never arrive, so its state counts it too.
export function workingAgents(now: NowResponse): number {
  const tasks = now.onTheLine.filter(task => task.run || (!task.interrupted && agentStates.has(task.state)));
  return tasks.length + now.lastNights.filter(night => night.run).length;
}
