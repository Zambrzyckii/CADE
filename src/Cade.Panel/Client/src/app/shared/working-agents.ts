import type { NowResponse } from '../api/answers';

// The states of a task in which an agent writes or reads.
export const agentStates = new Set(['running', 'fixing', 'reviewing']);

// One count for the title of Now and the number on its tab. Without live events a run that starts is not heard of, so the
// state of its task stands for it.
export function workingAgents(now: NowResponse): number {
  const tasks = now.onTheLine.filter(
    task => task.run || (!now.liveEvents && !task.interrupted && agentStates.has(task.state)),
  );
  return tasks.length + now.lastNights.filter(night => night.run).length;
}
