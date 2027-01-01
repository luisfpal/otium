import failures from '../../shared/failures.json';

/** YouTube refuses the app, and its own page still plays the video. */
export const isForPage = (why: string | null) => failures.known.some(one => 'onPage' in one && one.say === why);

/** YouTube's words, or the network's, in his. */
export function explain(error: unknown, otherwise = failures.unknown): string {
  const text = String((error as Error)?.message ?? error).toLowerCase();
  if (text.includes('network request failed') || text.includes('fetch failed')) return 'No connection.';
  return failures.known.find(one => one.match.some(word => text.includes(word)))?.say ?? otherwise;
}
