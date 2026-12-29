import { timeWord } from '../shared/words';

export const frameWords = {
  title: 'Settings',
  lead: 'The model and the limits of each agent.',
  notRecorded: 'The worker has not recorded its settings yet. Start the worker once, and this page shows them.',
};

export const columnWords = {
  when: 'When',
  agent: 'Agent',
  model: 'Model',
  effort: 'Effort',
  turns: 'Turns in a run',
  budget: 'Budget for a run',
  timeLimit: 'Time limit',
};

export const changeWords = {
  heading: 'Last changes',
  none: "No change yet. Every agent runs with the worker's own file.",
};

export function whenWord(at: string): string {
  const day = new Date(at).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  return `${day}, ${timeWord(at)}`;
}

export function minutesWord(seconds: number): string {
  return `${Math.round((seconds / 60) * 100) / 100} min`;
}
