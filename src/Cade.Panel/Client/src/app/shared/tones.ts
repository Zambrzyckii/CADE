import type { Finding, RunLine, TaskLine } from '../api/answers';
import { agentStates } from './working-agents';

/** The colour of a pill, whose class is t- and the tone. */
export type Tone = 'work' | 'wait' | 'good' | 'bad' | 'idle';

/** The states in which a task moves along the line without the owner. */
const movingStates = new Set([...agentStates, 'verifying', 'gated', 'delivering']);

export function stateTone(task: TaskLine): Tone {
  if (task.interrupted || task.state === 'needs_human') {
    return 'bad';
  }

  if (task.waitsFor !== null) {
    return task.waitsFor === 'merge' ? 'good' : 'wait';
  }

  return movingStates.has(task.state) ? 'work' : 'idle';
}

export function runTone(run: RunLine): Tone {
  if (run.status === 'live') {
    return 'work';
  }

  if (run.wentWrong) {
    return 'bad';
  }

  if (run.asked || run.proposedSplit) {
    return 'wait';
  }

  return run.outcome === 'cancelled' || run.verdict === 'request_changes' ? 'idle' : 'good';
}

export function findingTone(finding: Finding): Tone {
  if (finding.verdict !== 'file') {
    return 'idle';
  }

  return finding.issue === null ? 'wait' : 'good';
}
