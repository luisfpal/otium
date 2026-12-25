import { useSyncExternalStore } from 'react';
import { videoID } from './links';
import { now as store } from './store';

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
export const arrived = () => { if (marking && !marking.lists) askLists(); };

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
export function heard({ id, lists, problem = 'YouTube did not answer.' }: { id: string; lists?: Mark[]; problem?: string }) {
  if (marking?.id !== id) return;
  if (lists) return set({ ...marking, lists, isMaking: false });
  const had = !!marking.lists;
  set({ ...marking, isMaking: false });
  if (had) askLists();
  set({ ...marking, problem });
}
