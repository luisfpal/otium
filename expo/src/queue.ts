export type Repeat = 'off' | 'all' | 'one';

/** What plays, and what plays next. Holds no player. */
export type Queue = { now: string | null; order: string[]; repeat: Repeat };

export const emptyQueue: Queue = { now: null, order: [], repeat: 'off' };

export function shuffled(ids: string[], random = Math.random): string[] {
  const all = [...ids];
  for (let i = all.length - 1; i > 0; i--) { const j = Math.floor(random() * (i + 1)); [all[i], all[j]] = [all[j], all[i]]; }
  return all;
}

/** Puts these right after what plays now, wherever they were before. */
export function putNext(queue: Queue, ids: string[]): Queue {
  const more = ids.filter(id => id !== queue.now), rest = queue.order.filter(id => !more.includes(id)), at = queue.now === null ? 0 : rest.indexOf(queue.now) + 1;
  return { ...queue, order: [...rest.slice(0, at), ...more, ...rest.slice(at)] };
}

/** `auto` is the end of an item. Repeating one ends only when he presses next. */
export function step(queue: Queue, by: 1 | -1, auto = false): string | null {
  if (auto && queue.repeat === 'one') return queue.now;
  // A video watched from YouTube is in no list; what he put after it still follows.
  if (queue.now === null) return by > 0 ? queue.order[0] ?? null : null;
  const at = queue.order.indexOf(queue.now);
  if (at < 0) return null;
  const to = queue.order[at + by];
  if (to !== undefined) return to;
  return queue.repeat === 'off' ? null : by > 0 ? queue.order[0] : queue.order[queue.order.length - 1];
}
