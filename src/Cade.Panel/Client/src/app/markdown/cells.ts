const lineBreaks = /\r\n|\r|\n/;
const spacesOnly = /^ *$/;
const delimiterCharacters = /^[|\-:>\s]*$/;
const columnMarks = /[|:]/;
const quoteMarksAndSpaces = /^[> \t]*$/;
const spacesAndTabs = /^[ \t]*$/;

export function cellBound(text: string, stopAbove: number): number {
  let columns = 0;
  let cells = 0;
  for (const line of text.split(lineBreaks)) {
    columns = spacesOnly.test(line) ? 0 : columns + columnsDelimitedBy(line);
    cells += columns;
    if (cells > stopAbove) {
      break;
    }
  }

  return cells;
}

function columnsDelimitedBy(line: string): number {
  const canDelimit = delimiterCharacters.test(line) && line.includes('-') && columnMarks.test(line);
  if (!canDelimit) {
    return 0;
  }

  const parts = line.split('|');
  const opening = parts.length > 1 && quoteMarksAndSpaces.test(parts[0]) ? 1 : 0;
  const closing = parts.length > 1 && spacesAndTabs.test(parts[parts.length - 1]) ? 1 : 0;
  return parts.length - opening - closing;
}
