import { marked, type MarkedToken, type Token, type Tokens } from 'marked';

import { cellBound } from './cells';
import { linkOf } from './links';
import type { Block, BlockKind, Cell, Inline, InlineKind, Item } from './nodes';
import { type PictureSource, pictureAddress } from './pictures';
import { quoteWork } from './quotes';

export const maxDepth = 12;
export const maxCells = 20_000;
export const maxQuoteWork = 1_000_000;

const references = new Map([
  ['&lt;', '<'],
  ['&gt;', '>'],
  ['&amp;', '&'],
  ['&quot;', '"'],
  ['&apos;', "'"],
  ['&nbsp;', '\u00a0'],
]);

const kindsShownAsWords: InlineKind[] = ['text', 'strong', 'em', 'del', 'code'];

export function lex(text: string, pictures: PictureSource | null, breaks: boolean): Block[] {
  if (cellBound(text, maxCells) > maxCells || quoteWork(text, maxQuoteWork) > maxQuoteWork) {
    return wholeText(text);
  }

  try {
    return blocksOf(marked.lexer(text, { gfm: true, breaks }), pictures, 1);
  } catch {
    return wholeText(text);
  }
}

export function plain(text: string): string {
  return text.replace(/&(?:lt|gt|amp|quot|apos|nbsp);/g, reference => references.get(reference) ?? reference);
}

function wholeText(text: string): Block[] {
  return [blockOf('code', { text })];
}

function blocksOf(tokens: Token[], pictures: PictureSource | null, depth: number): Block[] {
  if (depth > maxDepth) {
    return [rawBlock(sourceOf(tokens))];
  }

  return (tokens as MarkedToken[]).flatMap(token => blocksFrom(token, pictures, depth));
}

function blocksFrom(token: MarkedToken, pictures: PictureSource | null, depth: number): Block[] {
  switch (token.type) {
    case 'space':
    case 'def':
    case 'checkbox':
      return [];
    case 'heading':
      return [blockOf('heading', { depth: token.depth, parts: inlinesOf(token.tokens, pictures, 1) })];
    case 'paragraph':
      return paragraphOf(token, pictures);
    case 'text':
      return [blockOf('line', { parts: lineOf(token, pictures) })];
    case 'code':
      return [codeOf(token)];
    case 'blockquote':
      return [blockOf('quote', { blocks: blocksOf(token.tokens, pictures, depth + 1) })];
    case 'list':
      return [listOf(token, pictures, depth)];
    case 'table':
      return [tableOf(token, pictures)];
    case 'hr':
      return [blockOf('rule', {})];
    default:
      return [rawBlock(token.raw)];
  }
}

function paragraphOf({ tokens }: Tokens.Paragraph, pictures: PictureSource | null): Block[] {
  const parts = inlinesOf(tokens, pictures, 1);
  const first = parts.at(0);
  if (first === undefined) {
    return [];
  }

  if (parts.length === 1 && (first.kind === 'picture' || first.kind === 'lost')) {
    return [blockOf(first.kind, { text: first.text, address: first.address })];
  }

  return [blockOf('paragraph', { parts })];
}

function lineOf({ tokens, text }: Tokens.Text, pictures: PictureSource | null): Inline[] {
  return tokens ? inlinesOf(tokens, pictures, 1) : [inlineOf('text', { text: plain(text) })];
}

function codeOf({ lang, text }: Tokens.Code): Block {
  const language = lang?.split(' ')[0];
  return blockOf(language === 'mermaid' ? 'diagram' : 'code', { text });
}

function listOf({ ordered, start, items }: Tokens.List, pictures: PictureSource | null, depth: number): Block {
  const mapped = items.map(item => itemOf(item, pictures, depth + 1));
  return blockOf('list', { ordered, start: Number(start), items: mapped });
}

function itemOf({ task, checked, tokens }: Tokens.ListItem, pictures: PictureSource | null, depth: number): Item {
  return { task, done: checked === true, blocks: blocksOf(tokens, pictures, depth) };
}

function tableOf({ header, rows }: Tokens.Table, pictures: PictureSource | null): Block {
  const cellOf = ({ align, tokens }: Tokens.TableCell): Cell => ({ align, parts: inlinesOf(tokens, pictures, 1) });
  return blockOf('table', { head: header.map(cellOf), rows: rows.map(row => row.map(cellOf)) });
}

function inlinesOf(tokens: Token[], pictures: PictureSource | null, depth: number): Inline[] {
  if (depth > maxDepth) {
    return [inlineOf('text', { text: sourceOf(tokens) })];
  }

  return (tokens as MarkedToken[]).flatMap(token => inlinesFrom(token, pictures, depth));
}

function inlinesFrom(token: MarkedToken, pictures: PictureSource | null, depth: number): Inline[] {
  switch (token.type) {
    case 'checkbox':
      return [];
    case 'text':
      return [inlineOf('text', { text: plain(token.text) })];
    case 'escape':
      return [inlineOf('text', { text: token.text })];
    case 'strong':
    case 'em':
    case 'del':
      return [inlineOf(token.type, { parts: inlinesOf(token.tokens, pictures, depth + 1) })];
    case 'codespan':
      return [inlineOf('code', { text: token.text })];
    case 'br':
      return [inlineOf('break', {})];
    case 'link':
      return [anchorOf(token, pictures, depth)];
    case 'image':
      return [imageOf(token, pictures, depth)];
    default:
      return [inlineOf('text', { text: token.raw })];
  }
}

function anchorOf({ href, tokens }: Tokens.Link, pictures: PictureSource | null, depth: number): Inline {
  const address = linkOf(href);
  const parts = inlinesOf(tokens, pictures, depth + 1);
  const kind = address === null ? 'address' : 'link';
  return inlineOf(kind, { address: address ?? href, parts, text: wordsOf(parts) });
}

function imageOf({ href, tokens }: Tokens.Image, pictures: PictureSource | null, depth: number): Inline {
  const address = pictureAddress(pictures, href);
  const text = wordsOf(inlinesOf(tokens, pictures, depth + 1));
  return inlineOf(address === null ? 'lost' : 'picture', { address: address ?? '', text });
}

function wordsOf(parts: Inline[]): string {
  return parts.map(wordsIn).join('');
}

function wordsIn({ kind, text, parts }: Inline): string {
  const words = text || wordsOf(parts);
  return kindsShownAsWords.includes(kind) ? words : `\n${words}`;
}

function sourceOf(tokens: Token[]): string {
  return tokens.map(token => token.raw).join('');
}

function rawBlock(source: string): Block {
  return blockOf('raw', { text: source.trimEnd() });
}

function blockOf(kind: BlockKind, fields: Partial<Block>): Block {
  return {
    kind,
    depth: 0,
    text: '',
    address: '',
    ordered: false,
    start: 0,
    parts: [],
    blocks: [],
    items: [],
    head: [],
    rows: [],
    ...fields,
  };
}

function inlineOf(kind: InlineKind, fields: Partial<Inline>): Inline {
  return { kind, text: '', address: '', parts: [], ...fields };
}
