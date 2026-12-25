import type { NowResponse } from '../api/answers';

export const agentStates = new Set(['running', 'fixing', 'reviewing']);

export function workingAgents(now: NowResponse): number {
  const tasks = now.onTheLine.filter(task => task.run || (!task.interrupted && agentStates.has(task.state)));
  return tasks.length + now.lastNights.filter(night => night.run).length;
}
