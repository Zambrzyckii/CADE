import type { RunEventMessage } from '../api/answers';
import { otherToolVerb, toolVerb } from './words';

/** seq is the number of the message that brought the call. It names the call within a run. */
export interface Call { seq: number; id: string; verb: string; detail: string; state: 'running' | 'ok' | 'failed' }
/** seq is the number of the message that opened the turn. It names the turn within a run. */
export interface Turn { seq: number; at: string; say: string | null; calls: Call[]; lostBefore: boolean }

/** A call after a gap opens a turn of its own, because its text can be among the lost events. */
export function turnsOf(events: RunEventMessage[]): Turn[] {
  const turns: Turn[] = [];
  const calls = new Map<string, Call>();
  let previous = 0;
  for (const event of events) {
    const lostBefore = event.seq !== previous + 1;
    previous = event.seq;
    switch (event.type) {
      case 'agent-said':
        turns.push({ seq: event.seq, at: event.at, say: event.text ?? '', calls: [], lostBefore });
        break;
      case 'tool-called': {
        let turn = turns.at(-1);
        if (!turn || lostBefore) {
          turn = { seq: event.seq, at: event.at, say: null, calls: [], lostBefore };
          turns.push(turn);
        }

        const call = callOf(event);
        calls.set(call.id, call);
        turn.calls.push(call);
        break;
      }
      case 'tool-returned': {
        const call = calls.get(event.call ?? '');
        if (call) {
          call.state = event.failed ? 'failed' : 'ok';
        }

        break;
      }
    }
  }

  return turns;
}

export function callsOf(events: RunEventMessage[]): Call[] {
  return turnsOf(events).flatMap(turn => turn.calls);
}

/** The name of a tool without a verb of its own stands before the detail, because it would not be told apart otherwise. */
function callOf(event: RunEventMessage): Call {
  const tool = event.tool ?? '';
  const detail = event.detail ?? '';
  const verb = toolVerb(tool);
  return {
    seq: event.seq,
    id: event.call ?? '',
    verb,
    detail: verb === otherToolVerb ? `${tool} ${detail}`.trim() : detail,
    state: 'running',
  };
}
