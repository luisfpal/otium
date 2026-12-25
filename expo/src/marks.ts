import { useSyncExternalStore } from 'react';
import { videoID } from './links';
import { say, now as store } from './store';

/** One of his playlists on YouTube, and whether the video is in it. */
export type Mark = { id: string; title: string; on: boolean };
/** The video he is putting in his playlists, while the sheet for that is open. The lists come from YouTube. */
export type Marking = { id: string; title?: string; lists?: Mark[]; problem?: string; isMaking?: boolean };

let marking: Marking | null = null;
const listeners = new Set<() => void>();
const set = (next: Marking | null) => { marking = next; listeners.forEach(one => one()); };
export const useMarking = () => useSyncExternalStore(one => { listeners.add(one); return () => { listeners.delete(one); }; }, () => marking);

/** The page of YouTube does the asking, with his pass. Without a page yet, `open` makes one and the page asks as it arrives. */
export const page: { run?: (script: string) => void; open?: () => void } = {};
const tell = (what: string, ...with_: unknown[]) => { if (page.run) page.run(`void window.otiumPage?.${what}(${with_.map(one => JSON.stringify(one)).join()})`); else page.open?.(); };

export function mark(link: string, title?: string) {
  const id = videoID(link);
  if (!id) return;
  set({ id, title });
  if (store().isIn) askLists();
}
export const closeMarks = () => set(null);
export function askLists() { if (marking) { set({ ...marking, problem: undefined }); tell('marks', marking.id); } }
export const arrived = () => { if (marking && !marking.lists) askLists(); if (about && !about.like) tell('about', about.id); };

/** Shown at once. YouTube says so if it did not take it, and then the truth is asked for. */
export function put(one: Mark) {
  if (!marking) return;
  set({ ...marking, problem: undefined, lists: marking.lists?.map(other => (other.id === one.id ? { ...other, on: !one.on } : other)) });
  tell('put', marking.id, one.id, !one.on);
}
export function make(name: string) {
  if (!marking || !name.trim()) return;
  set({ ...marking, problem: undefined, isMaking: true });
  tell('make', marking.id, name.trim());
}
export function heard({ id, lists, problem }: { id: string; lists?: Mark[]; problem?: string }) {
  if (marking?.id === id) set({ ...marking, lists, problem, isMaking: false });
}

/** What he thinks of the video that plays, and whether he follows who made it. YouTube says it, so there is no `like` until then. */
export type About = { id: string; like?: 'LIKE' | 'DISLIKE' | 'INDIFFERENT'; channel?: { id: string; on: boolean }; problem?: string };
let about: About | null = null;
const now = (next: About | null) => { about = next; listeners.forEach(one => one()); };
export const useAbout = () => useSyncExternalStore(one => { listeners.add(one); return () => { listeners.delete(one); }; }, () => about);

export function lookAt(link?: string) {
  const id = link ? videoID(link) : null;
  if (id !== (about?.id ?? null)) now(id ? { id } : null);
  if (store().isIn && about && !about.like) tell('about', about.id);
}
/** The same again takes it back. */
export function rate(how: 'LIKE' | 'DISLIKE') {
  if (!about) return;
  const like = about.like === how ? 'INDIFFERENT' : how;
  now({ ...about, like });
  tell('rate', about.id, like);
}
export function follow() {
  if (!about?.channel) return;
  const { id, on } = about.channel;
  now({ ...about, channel: { id, on: !on } });
  tell('follow', about.id, id, !on);
}
export function heardAbout(said: About) {
  if (about?.id !== said.id) return;
  now(said);
  if (said.problem) say(said.problem);
}
