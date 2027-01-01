import { type Stream, stream } from './engine';

// What YouTube answered about a video stays good for hours. So one he comes back to starts at once, and so does the next one, asked for ahead.
/** An address belongs to one connection and ends after six hours. */
const good = 3 * 3_600_000, fresh = 60_000, most = 30;
const answers = new Map<string, { at: number; stream: Stream }>();
let coming: { link: string; stream: Promise<Stream | null> } | undefined;

const kept = (link: string) => { const one = answers.get(link); return one && Date.now() - one.at < good ? one.stream : undefined; };
async function ask(link: string) {
  const found = await stream(link);
  if (!found.isLive) { answers.delete(link); answers.set(link, { at: Date.now(), stream: found }); if (answers.size > most) answers.delete(answers.keys().next().value!); }
  return found;
}
export async function answer(link: string): Promise<Stream> {
  return kept(link) ?? (coming?.link === link ? await coming.stream : null) ?? ask(link);
}
/** He will probably want this one next. What goes wrong is asked again, and said, when he gets there. */
export function ahead(link: string) {
  if (kept(link) || coming?.link === link) return;
  const one = { link, stream: ask(link).catch(() => null).finally(() => { if (coming === one) coming = undefined; }) };
  coming = one;
}
/** An answer did not play. True when asking again can help: once, and not again within a minute. */
let forgotten: { link: string; at: number } | undefined;
export function forget(link: string) {
  const isFirst = forgotten?.link !== link || Date.now() - forgotten.at > fresh;
  forgotten = { link, at: Date.now() };
  return answers.delete(link) && isFirst;
}
