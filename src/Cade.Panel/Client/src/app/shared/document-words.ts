import type { DocumentOutcome, Role } from '../api/answers';
import { roleWord } from './words';

export const lostPictureWords = 'A picture is not shown, because it is no file of this run.';
export const diagramFailedWords = 'The diagram could not be drawn, so its text is shown.';
export const diagramName = 'A diagram';
export const conversationWords =
  'What CADE and the agents wrote to you and what you sent, the newest at the bottom.';
export const readingWords = 'Reading the document.';
export const goneWords = 'The document is no longer in the record of the run.';

const outcomeWords = new Map<DocumentOutcome, string>([
  ['text_too_large', 'Its text is too large.'],
  ['not_text', 'Its text is no plain text.'],
  ['linked', 'One of its files is a link.'],
  ['too_many_pictures', 'It has too many pictures.'],
  ['picture_too_large', 'One of its pictures is too large.'],
  ['not_a_picture', 'A file in its pictures folder is no PNG, JPEG, GIF or WebP picture with a plain name.'],
  ['picture_holds_secret', 'One of its pictures holds a secret.'],
  ['not_stored', 'CADE could not read or store its files.'],
]);

export function pullRequestLabel(number: number | null): string {
  const request = number === null ? 'the pull request' : `pull request #${number}`;
  return `The text that CADE wrote for ${request}.`;
}

export function refusalWords(role: Role, outcome: DocumentOutcome): [string, string] {
  const writer = roleWord(role).toLowerCase();
  return [`The ${writer} left a document that CADE did not keep.`, outcomeWords.get(outcome) ?? outcome];
}
