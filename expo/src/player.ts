import { createVideoPlayer } from 'expo-video';
import { useSyncExternalStore } from 'react';
import { AppState } from 'react-native';
import { type Ad, findAds, landing } from './ads';
import { ahead, answer, forget as isOld } from './asked';
import { type Entry } from './engine';
import { explain } from './failures';
import { videoID } from './links';
import { suggested } from './marks';
import { type Queue, type Repeat, emptyQueue, putNext, shuffled, step } from './queue';
import { type Film, type Item, change, coverOf, fileOf, item, now as shelf, remember, say, write } from './store';
import { tr } from './tongue';

type Now = Entry & { channelID?: string; id?: string; kind: 'video' | 'audio'; isLive?: boolean };
export type Sleep = { at: number } | 'end' | null;
type State = { now: Now | null; queue: Queue; isPlaying: boolean; isWaiting: boolean; time: number; length: number; speed: number; sleep: Sleep; why: string | null; isOpen: boolean;
  /** The videos that stood below the one he picked, that one first, and which of them this is. */
  films: Film[]; at: number;
  /** Nobody touched it for hours, so it waits for a word. */
  asks: boolean };

export const video = createVideoPlayer(null);
video.staysActiveInBackground = true;
video.showNowPlayingNotification = true;
video.preservesPitch = true;
video.timeUpdateEventInterval = 0.5;

let stopped = 0;
const nothing: State = { now: null, queue: emptyQueue, isPlaying: false, isWaiting: false, time: 0, length: 0, speed: 1, sleep: null, why: null, isOpen: false, films: [], at: 0, asks: false };
/** Longer than this is no song: it goes on where he left it even when it only comes next. */
const long = 600, edge = 5, patience = 2 * 3_600_000;
let state = asLeft();
/** What was on when the app closed is shown, and loaded only when he plays it. */
let isLoaded = false;
let ads: Ad[] = [], load = 0, noted = state.time, touched = Date.now(), goOn = () => {};
const listeners = new Set<() => void>();
const set = (to: Partial<State>) => { state = { ...state, ...to }; listeners.forEach(tell => tell()); };
export const player = () => state;
export const touch = () => { touched = Date.now(); };
export const usePlayer = () => useSyncExternalStore(tell => { listeners.add(tell); return () => listeners.delete(tell); }, player);

/** How he likes it: apart for his own library and for YouTube, where a video that repeats is not what he wants after a song that does. */
function likes(isYouTube: boolean): { speed: number; repeat: Repeat } {
  const { speed, repeat, speedYouTube, repeatYouTube } = shelf().habits;
  return isYouTube ? { speed: speedYouTube ?? 1, repeat: repeatYouTube ?? 'off' } : { speed, repeat };
}

function asLeft(): State {
  const { last } = shelf().habits, { speed, repeat } = likes(!!last?.films?.length), fresh = { ...nothing, speed, queue: { ...emptyQueue, repeat } };
  if (!last || (last.now.id && item(last.now.id)?.state !== 'saved')) return fresh;
  return { ...fresh, now: last.now, time: last.time, length: last.length, films: last.films ?? [], at: last.at ?? 0, queue: { now: last.now.id ?? null, order: last.order.filter(id => item(id)), repeat } };
}

video.addListener('playingChange', ({ isPlaying }) => { if (!isLoaded) return; set({ isPlaying }); if (!isPlaying) note(); });
video.addListener('statusChange', ({ status, error }) => {
  if (!isLoaded) return;
  set({ isWaiting: status === 'loading' && !state.why });
  // The answer was from before, perhaps from another connection.
  if (status === 'error' && state.now && !state.now.id && isOld(state.now.link)) return tryAgain();
  if (status === 'error' && state.now) set({ why: state.now.id ? 'This file does not play here.' : explain(error?.message), isWaiting: false });
});
video.addListener('sourceLoad', ({ duration }) => { if (isLoaded) set({ length: Number.isFinite(duration) ? duration : 0 }); });
video.addListener('timeUpdate', ({ currentTime }) => {
  if (!isLoaded || !currentTime) return;
  const end = landing(ads, state.time, currentTime, state.length);
  if (end !== undefined) { video.currentTime = Math.min(end, state.length || end); set({ time: end }); return; }
  set({ time: currentTime });
  if (Math.abs(currentTime - noted) > 5) note();
  if (state.sleep && state.sleep !== 'end' && Date.now() >= state.sleep.at) { stopped = Date.now(); video.pause(); set({ sleep: null }); }
});
video.addListener('playToEnd', () => {
  if (Date.now() - stopped < 1000) return; // The sleep timer stopped it as it ended.
  set({ time: 0 }); note();
  if (state.sleep === 'end') { set({ sleep: null }); return; }
  const { repeat, order } = state.queue;
  // The same one again: a player that is handed the file it already holds stays paused.
  if (repeat === 'one' || (repeat === 'all' && !state.films.length && order.every(id => id === state.now?.id))) { video.replay(); video.play(); return; }
  const next = follower(true); if (!next) return;
  if (shelf().habits.neverAsks || Date.now() - touched < (state.now?.id ? patience * 2 : patience)) return next();
  goOn = next; set({ asks: true });
});
AppState.addEventListener('change', to => { if (to !== 'active') { note(); write(); } });

/** Remembers what is on and where he is in it. The first and the last seconds count as the start. */
function note() {
  noted = state.time;
  const { now, length, queue, films, at } = state; if (!now) return;
  const position = !now.isLive && (!length || (state.time > edge && state.time < length - edge)) ? state.time : 0;
  if (now.id) { if (item(now.id) && item(now.id)!.position !== position) change(now.id, { position }); remember({ last: { now, order: queue.order, time: position, length, films, at } }); return; }
  const { [videoID(now.link)!]: _, ...others } = shelf().habits.places;
  remember({ last: { now, order: queue.order, time: position, length, films, at }, places: position ? { ...others, [videoID(now.link)!]: position } : others });
}

/** `at` is known from the start, so his place is not lost when YouTube refuses or there is no connection. */
async function start(now: Now, at: number, uri: () => Promise<{ uri: string; more?: Partial<Now>; ads: Promise<Ad[] | null> }>) {
  note();
  const mine = ++load; ads = []; isLoaded = false; video.pause();
  const { speed, repeat } = likes(state.films.length > 0);
  set({ speed, queue: { ...state.queue, repeat }, now, time: at, length: now.seconds ?? 0, why: null, asks: false, isWaiting: true, isPlaying: false });
  try {
    const from = await uri(); if (mine !== load) return;
    const whole = { ...now, ...from.more };
    set({ now: whole });
    isLoaded = true;
    await video.replaceAsync({ uri: from.uri, contentType: from.uri.startsWith('http') ? 'hls' : 'auto', metadata: { title: whole.title, artist: whole.channel, artwork: coverOf(whole.link) } });
    if (mine !== load) return;
    noted = whole.isLive ? 0 : at;
    if (noted) video.currentTime = noted;
    set({ time: noted });
    video.playbackRate = state.speed; video.play();
    if (!now.id) setTimeout(() => {
      const next = mine === load && !shelf().habits.stopsAfterOne ? nextFilm()?.link : undefined;
      if (next && !shelf().items.some(one => one.link === next && one.state === 'saved')) ahead(next);
    }, 10_000);
    const found = await from.ads; if (mine === load && found) ads = found;
  } catch (error) { if (mine === load) set({ why: explain(error), isWaiting: false }); }
}

/** What he picks or goes back to goes on where he left it. A song that only comes next in the row starts at its start. */
async function go(id: string, isNext = false) {
  const one = item(id); if (!one?.file) return;
  set({ queue: { ...state.queue, now: id } });
  await start({ ...one, link: one.link ?? '', id }, isNext && (state.queue.repeat === 'one' || (one.seconds ?? 0) <= long) ? 0 : one.position ?? 0, async () => ({ uri: fileOf(one).uri, ads: Promise.resolve(one.ads ?? null) }));
}

export function play(one: Item, among: Item[], isShuffled = false) {
  const ids = among.filter(other => other.state === 'saved').map(other => other.id);
  touch();
  set({ films: [], at: 0, queue: { ...state.queue, order: isShuffled ? [one.id, ...shuffled(ids.filter(id => id !== one.id))] : ids }, isOpen: one.kind === 'video' || state.isOpen });
  void go(one.id);
}
/** These follow what plays now. With nothing playing they start. */
export function playNext(some: Item[]) {
  const ready = some.filter(one => one.state === 'saved'); if (!ready.length) return;
  if (!state.now) return play(ready[0], ready);
  set({ queue: putNext(state.queue, ready.map(one => one.id)) }); note();
  say(ready.length === 1 ? tr('Plays next') : tr('{} play next', ready.length));
}
/** Watches a video of YouTube's without saving it. The saved file is used when there is one. */
export function watch(link: string, title?: string, after: Film[] = []) {
  touch();
  set({ films: [{ link, title }, ...after], at: 0, queue: { ...emptyQueue, repeat: state.queue.repeat } });
  view(state.films[0], true);
}
/** Plays one of the row. What he did not pick himself does not open the player. */
export function see(at: number, opens = true) { const film = state.films[at]; if (film) { if (opens) touch(); set({ at }); view(film, opens); } }

function view({ link, title }: Film, opens: boolean) {
  const own = shelf().items.find(one => one.link === link && one.kind === 'video' && one.state === 'saved');
  const { queue } = state, rest = queue.now === null ? queue.order : queue.order.slice(queue.order.indexOf(queue.now) + 1);
  set({ queue: { ...queue, now: null, order: own ? [own.id, ...rest.filter(id => id !== own.id)] : rest }, isOpen: opens || state.isOpen });
  if (own) return void go(own.id);
  void start({ link, title, kind: 'video' }, shelf().habits.places[videoID(link)!] ?? 0, async () => {
    const found = await answer(link);
    return { uri: found.address, more: { title: found.title, channel: found.channel, channelID: found.channelID, seconds: found.seconds, isLive: found.isLive }, ads: findAds(videoID(link)!) };
  });
}
export const tryAgain = () => { const now = state.now; if (now?.id) void go(now.id); else if (now) view({ link: now.link, title: now.title }, false); };

/** The video that comes after this one: the next below the one he picked, then what YouTube would play. */
function nextFilm(): Film | undefined {
  const { films, at, now } = state, link = films.length && now ? suggested(now.link) : undefined;
  return films[at + 1] ?? (link && !films.some(one => one.link === link) ? { link } : undefined);
}
/** What comes after this: his own row first, then the videos. */
function follower(isAuto: boolean): (() => void) | null {
  const id = step(state.queue, 1, isAuto);
  if (id && (!state.films.length || id !== state.now?.id)) return () => void go(id, true);
  const film = isAuto && shelf().habits.stopsAfterOne ? undefined : nextFilm();
  return film ? () => { if (!state.films[state.at + 1]) set({ films: [...state.films, film] }); see(state.at + 1, false); } : null;
}
/** Shows the player. What was left from last time goes on at once. */
export const show = () => { set({ isOpen: true }); if (!isLoaded && !state.isWaiting && !state.why) wake(); };
const wake = () => { note(); tryAgain(); };
export const toggle = () => { touch(); if (state.asks) { set({ asks: false }); goOn(); } else if (!isLoaded) { if (!state.isWaiting) wake(); } else if (state.isPlaying) video.pause(); else if (state.length && state.time >= state.length - 0.5) video.replay(); else video.play(); };
export const seek = (to: number) => { touch(); const time = Math.max(0, Math.min(to, state.length || to)); if (isLoaded) video.currentTime = time; set({ time }); };
export const skip = (by: number) => seek(state.time + by);
export const next = () => { touch(); follower(false)?.(); };
export const previous = () => {
  touch();
  const id = state.films.length ? null : step(state.queue, -1);
  if (state.time > 5 || (!id && !state.at)) seek(0); else if (id) void go(id); else see(state.at - 1);
};
/** With one song on repeat, Next would only start it again. */
export const hasNext = () => { const id = step(state.queue, 1); return (id !== null && id !== state.now?.id) || !!nextFilm(); };
export const setSpeed = (speed: number) => { video.playbackRate = speed; set({ speed }); remember(state.films.length ? { speedYouTube: speed } : { speed }); };
export const setSleep = (sleep: Sleep) => set({ sleep });
export function turnRepeat() {
  const turn = (repeat: Repeat) => set({ queue: { ...state.queue, repeat } });
  // YouTube has no list of his to start over.
  if (state.films.length) { const repeatYouTube = state.queue.repeat === 'one' ? 'off' : 'one'; turn(repeatYouTube); return remember({ repeatYouTube }); }
  const all: Repeat[] = ['off', 'all', 'one'], repeat = all[(all.indexOf(state.queue.repeat) + 1) % 3]; turn(repeat); remember({ repeat });
}
export const setOpen = (isOpen: boolean) => set({ isOpen });
export function close() { note(); remember({ last: undefined }); load++; isLoaded = false; video.pause(); void video.replaceAsync(null); set({ now: null, queue: { ...emptyQueue, repeat: state.queue.repeat }, isOpen: false, isPlaying: false, isWaiting: false, why: null, time: 0, length: 0, sleep: null, films: [], at: 0, asks: false }); }
/** What was deleted stops playing. */
export function forget(ids: string[]) {
  if (state.now?.id && ids.includes(state.now.id)) close();
  else set({ queue: { ...state.queue, order: state.queue.order.filter(id => !ids.includes(id)) } });
}
export const upNext = () => state.queue.order.map(id => shelf().items.find(one => one.id === id)).filter(one => one !== undefined);
