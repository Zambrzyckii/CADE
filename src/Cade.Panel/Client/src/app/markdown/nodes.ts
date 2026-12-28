export type InlineKind =
  | 'text' | 'strong' | 'em' | 'del' | 'code' | 'break' | 'link' | 'address' | 'picture' | 'lost';

export interface Inline { kind: InlineKind; text: string; address: string; parts: Inline[] }

export type BlockKind =
  | 'heading' | 'paragraph' | 'line' | 'picture' | 'lost' | 'code' | 'diagram' | 'quote' | 'list' | 'table' | 'rule'
  | 'raw';

export interface Block {
  kind: BlockKind;
  depth: number;
  text: string;
  address: string;
  ordered: boolean;
  start: number;
  parts: Inline[];
  blocks: Block[];
  items: Item[];
  head: Cell[];
  rows: Cell[][];
}

export interface Item { task: boolean; done: boolean; blocks: Block[] }

export interface Cell { align: 'left' | 'center' | 'right' | null; parts: Inline[] }

export function wholeText(text: string): Block[] {
  return [blockOf('code', { text })];
}

export function blockOf(kind: BlockKind, fields: Partial<Block>): Block {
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
