import file from '../../shared/words.json';

/** What each language calls itself. */
export const names: Record<string, string> = file.names;
const words: Record<string, Record<string, string>> = file.words;
let chosen: string | undefined;

/** The one he chose, or nothing to follow the device. */
export const speakIn = (language?: string) => { chosen = language; };
export const language = () => {
  const own = Intl.DateTimeFormat().resolvedOptions().locale.slice(0, 2).toLowerCase();
  return chosen ?? (own in names ? own : 'en');
};
/** For YouTube's page, which speaks it too. */
export const allWords = () => words[language()] ?? {};

/** This text in his language, from `shared/words.json`. Each {} takes one part, in order. */
export const tr = (text: string, ...parts: unknown[]) => parts.reduce<string>((done, part) => done.replace('{}', () => String(part)), allWords()[text.toLowerCase()] ?? text);
