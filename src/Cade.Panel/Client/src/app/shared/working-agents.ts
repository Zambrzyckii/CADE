import type { NowResponse } from '../api/answers';

export const agentStates = new Set(['running', 'fixing', 'reviewing']);

export function workingAgents(now: NowResponse): number {
  return repositoriesAtWork(now).length;
}

export function workingAgentsOf(now: NowResponse, repository: string): number {
  const wanted = repository.toLowerCase();
  return repositoriesAtWork(now).filter(other => other.toLowerCase() === wanted).length;
}

function repositoriesAtWork(now: NowResponse): string[] {
  const tasks = now.onTheLine.filter(task => task.run || (!task.interrupted && agentStates.has(task.state)));
  const nights = now.lastNights.filter(night => night.run);
  return [...tasks.map(({ task }) => task.repository), ...nights.map(night => night.repository)];
}
