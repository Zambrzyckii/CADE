import { lineBreaks, spacesOnly } from './lines';

const possibleQuoteLead = /^(?:[>\s]|[-*+]\s|\d{1,9}[.)]\s)*/;
const certainQuoteLead = /^(?: {0,3}> ?)*/;

export function quotesFall(text: string, deeperThan: number): boolean {
  let above = 0;
  for (const line of text.split(lineBreaks)) {
    if (spacesOnly.test(line)) {
      above = 0;
      continue;
    }

    if (above > deeperThan && quoteMarks(line, certainQuoteLead) < above) {
      return true;
    }

    above = quoteMarks(line, possibleQuoteLead);
  }

  return false;
}

function quoteMarks(line: string, lead: RegExp): number {
  const run = line.match(lead)?.[0] ?? '';
  return run.split('>').length - 1;
}
