import { lineBreaks, spacesOnly } from './lines';

const possibleQuoteLead = /^(?:[>\s]|[-*+]\s|\d{1,9}[.)]\s)*/;
const certainQuoteLead = /^(?: {0,3}> ?)*/;

export function quoteWork(text: string, stopAbove: number): number {
  let earlierRuns = 0;
  let thisRun = 0;
  let length = 0;
  let deepest = 0;
  let falls = false;
  for (const line of text.split(lineBreaks)) {
    if (spacesOnly.test(line)) {
      earlierRuns += thisRun;
      thisRun = 0;
      length = 0;
      deepest = 0;
      falls = false;
      continue;
    }

    falls ||= quoteMarks(line, certainQuoteLead) < deepest;
    deepest = Math.max(deepest, quoteMarks(line, possibleQuoteLead));
    length += line.length + 1;
    thisRun = falls ? length * 2 ** deepest : 0;
    if (earlierRuns + thisRun > stopAbove) {
      break;
    }
  }

  return earlierRuns + thisRun;
}

function quoteMarks(line: string, lead: RegExp): number {
  const run = line.match(lead)?.[0] ?? '';
  return run.split('>').length - 1;
}
