import { useSyncExternalStore } from 'react';
import { videoID } from './links';
import { type Channel, keepChannels, say, now as store } from './store';
import { tr } from './tongue';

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
  agree();
  tell('put', marking.id, one.id, !one.on);
}
export function make(name: string) {
  if (!marking || !name.trim()) return;
  set({ ...marking, problem: undefined, isMaking: true });
  tell('make', marking.id, name.trim());
}
export function heard({ id, lists, problem }: { id: string; lists?: Mark[]; problem?: string }) {
  if (marking?.id !== id) return;
  set({ ...marking, lists, problem, isMaking: false });
  agree();
}

/** What he thinks of the video that plays, and whether he follows who made it. YouTube says it, so there is no `like` until then. */
export type About = { id: string; like?: 'LIKE' | 'DISLIKE' | 'INDIFFERENT'; channel?: { id: string; title?: string; on: boolean }; next?: string; problem?: string };
let about: About | null = null;
const now = (next: About | null) => { about = next; listeners.forEach(one => one()); };
/** What he tapped before YouTube said how things are. It is told as soon as YouTube has. */
let wish: About['like'];
export const useLike = () => useSyncExternalStore(one => { listeners.add(one); return () => { listeners.delete(one); }; }, () => wish ?? about?.like);
/** "Liked videos" in the sheet and the thumb are one thing. */
function agree() {
  const liked = marking?.lists?.find(one => one.id === 'LL');
  if (liked && about?.like && about.id === marking!.id && liked.on !== (about.like === 'LIKE')) now({ ...about, like: liked.on ? 'LIKE' : 'INDIFFERENT' });
}
export const useAbout = () => useSyncExternalStore(one => { listeners.add(one); return () => { listeners.delete(one); }; }, () => about);

export function lookAt(link?: string) {
  const id = link ? videoID(link) : null;
  if (id !== (about?.id ?? null)) { wish = undefined; now(id ? { id } : null); }
  if (store().isIn && about && !about.like) tell('about', about.id);
}
/** The same again takes it back. */
export function rate(how: 'LIKE' | 'DISLIKE') {
  if (!about) return;
  const like = (wish ?? about.like) === how ? 'INDIFFERENT' : how;
  if (!about.like) { wish = like; now({ ...about }); return tell('about', about.id); }
  now({ ...about, like });
  tell('rate', about.id, like);
}
export function follow() {
  if (!about?.channel) return;
  const { id, title, on } = about.channel;
  now({ ...about, channel: { id, title, on: !on } });
  if (on) keepChannels(store().channels.filter(one => idOf(one) !== id));
  tell('follow', about.id, id, !on, title);
  if (on) say(tr('Unsubscribed from {}', title), follow);
}
const idOf = (one: Channel) => one.link.slice(one.link.lastIndexOf('/') + 1);
/** From the menu, without watching anything of theirs. */
export function followChannel(one: Channel, on: boolean) {
  const id = idOf(one), rest = store().channels.filter(other => other.link !== one.link);
  keepChannels(on ? [...rest, one] : rest);
  if (about?.channel && about.channel.id === id) now({ ...about, channel: { ...about.channel, on } });
  tell('follow', '', id, on, one.title);
  if (!on) say(tr('Unsubscribed from {}', one.title), () => followChannel(one, true));
}
/** What YouTube would play after this one. */
export const suggested = (link: string) => { const said: About | null = about; return said && said.id === videoID(link) ? said.next : undefined; };
export function heardAbout(said: About) {
  // Asked twice, the second answer may be older than what he tapped since the first.
  if (about?.id !== said.id || (about.like && !said.problem)) return;
  const wanted = wish; wish = undefined;
  now(said);
  if (said.problem) say(said.problem);
  else if (wanted && said.like && wanted !== said.like) { now({ ...said, like: wanted }); tell('rate', said.id, wanted); }
}
