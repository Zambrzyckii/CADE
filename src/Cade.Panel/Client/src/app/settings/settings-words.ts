import { daysAgo, timeWord } from '../shared/words';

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

export const unitWords = { money: 'USD', time: 'min' };

export const barWords = {
  note: 'An agent that works now keeps the settings it started with.',
  discard: 'Discard',
  save: 'Save changes',
};

export const savedWords = 'Saved. Runs that start later use these settings.';

export function controlLabels(agent: string) {
  return {
    model: `Model of the ${agent}`,
    effort: `Effort of the ${agent}`,
    turns: `Turns of the ${agent}`,
    budget: `Budget of the ${agent}`,
    timeLimit: `Time limit of the ${agent}`,
  };
}

export function sourceWords(changedAt: string | null): string {
  if (changedAt === null) {
    return "From the worker's file";
  }

  const days = daysAgo(changedAt);
  if (days <= 0) {
    return `Changed today at ${timeWord(changedAt)}`;
  }

  return days === 1 ? `Changed yesterday at ${timeWord(changedAt)}` : `Changed ${days} days ago`;
}

export function unusedWords(refusal: string): string {
  return `${refusal} The worker runs this agent with its own file. Save to replace the stored settings.`;
}

export function whenWord(at: string): string {
  const day = new Date(at).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  return `${day}, ${timeWord(at)}`;
}

export function minutesOf(seconds: number): number {
  return Math.round((seconds / 60) * 100) / 100;
}

export function minutesWord(seconds: number): string {
  return `${minutesOf(seconds)} ${unitWords.time}`;
}
