import { createVideoPlayer } from 'expo-video';
import { useSyncExternalStore } from 'react';
import { AppState } from 'react-native';
import { type Ad, findAds, landing } from './ads';
import { type Entry, stream } from './engine';
import { explain } from './failures';
import { videoID } from './links';
import { type Queue, type Repeat, emptyQueue, putNext, shuffled, step } from './queue';
import { type Item, change, coverOf, fileOf, item, now as shelf, remember, say, write } from './store';

type Now = Entry & { id?: string; kind: 'video' | 'audio'; isLive?: boolean };
export type Sleep = { at: number } | 'end' | null;
type State = { now: Now | null; queue: Queue; isPlaying: boolean; isWaiting: boolean; time: number; length: number; speed: number; sleep: Sleep; why: string | null; isOpen: boolean };

export const video = createVideoPlayer(null);
video.staysActiveInBackground = true;
video.showNowPlayingNotification = true;
video.preservesPitch = true;
video.timeUpdateEventInterval = 0.5;

let stopped = 0;
const nothing: State = { now: null, queue: emptyQueue, isPlaying: false, isWaiting: false, time: 0, length: 0, speed: 1, sleep: null, why: null, isOpen: false };
/** Longer than this is no song: it goes on where he left it even when it only comes next. */
const long = 600, edge = 5;
let state = asLeft();
/** What was on when the app closed is shown, and loaded only when he plays it. */
let isLoaded = false;
let ads: Ad[] = [], load = 0, noted = state.time;
const listeners = new Set<() => void>();
const set = (to: Partial<State>) => { state = { ...state, ...to }; listeners.forEach(tell => tell()); };
export const player = () => state;
export const usePlayer = () => useSyncExternalStore(tell => { listeners.add(tell); return () => listeners.delete(tell); }, player);

function asLeft(): State {
  const { last, speed, repeat } = shelf().habits, fresh = { ...nothing, speed, queue: { ...emptyQueue, repeat } };
  if (!last || (last.now.id && item(last.now.id)?.state !== 'saved')) return fresh;
  return { ...fresh, now: last.now, time: last.time, length: last.length, queue: { now: last.now.id ?? null, order: last.order.filter(id => item(id)), repeat } };
}

video.addListener('playingChange', ({ isPlaying }) => { if (!isLoaded) return; set({ isPlaying }); if (!isPlaying) note(); });
video.addListener('statusChange', ({ status, error }) => {
  if (!isLoaded) return;
  set({ isWaiting: status === 'loading' && !state.why });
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
  const next = step(state.queue, 1, true);
  // The same one again: a player that is handed the file it already holds stays paused.
  if (next && next === state.now?.id) { video.replay(); video.play(); } else if (next) void go(next, true);
});
AppState.addEventListener('change', to => { if (to !== 'active') { note(); write(); } });

/** Remembers what is on and where he is in it. The first and the last seconds count as the start. */
function note() {
  noted = state.time;
  const { now, length, queue } = state; if (!now) return;
  const position = !now.isLive && (!length || (state.time > edge && state.time < length - edge)) ? state.time : 0;
  if (now.id) { if (item(now.id) && item(now.id)!.position !== position) change(now.id, { position }); remember({ last: { now, order: queue.order, time: position, length } }); return; }
  const { [videoID(now.link)!]: _, ...others } = shelf().habits.places;
  remember({ last: { now, order: queue.order, time: position, length }, places: position ? { ...others, [videoID(now.link)!]: position } : others });
}

/** `at` is known from the start, so his place is not lost when YouTube refuses or there is no connection. */
async function start(now: Now, at: number, uri: () => Promise<{ uri: string; more?: Partial<Now>; ads: Promise<Ad[] | null> }>) {
  note();
  const mine = ++load; ads = []; isLoaded = false; video.pause();
  set({ now, time: at, length: now.seconds ?? 0, why: null, isWaiting: true, isPlaying: false });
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
    const found = await from.ads; if (mine === load && found) ads = found;
  } catch (error) { if (mine === load) set({ why: explain(error), isWaiting: false }); }
}

/** What he picks goes on where he left it. A song that only comes next in the row starts at its start. */
async function go(id: string, isNext = false) {
  const one = item(id); if (!one?.file) return;
  set({ queue: { ...state.queue, now: id } });
  await start({ ...one, link: one.link ?? '', id }, isNext && (state.queue.repeat === 'one' || (one.seconds ?? 0) <= long) ? 0 : one.position ?? 0, async () => ({ uri: fileOf(one).uri, ads: Promise.resolve(one.ads ?? null) }));
}

export function play(one: Item, among: Item[], isShuffled = false) {
  const ids = among.filter(other => other.state === 'saved').map(other => other.id);
  set({ queue: { ...state.queue, order: isShuffled ? [one.id, ...shuffled(ids.filter(id => id !== one.id))] : ids }, isOpen: one.kind === 'video' || state.isOpen });
  void go(one.id);
}
/** These follow what plays now. With nothing playing they start. */
export function playNext(some: Item[]) {
  const ready = some.filter(one => one.state === 'saved'); if (!ready.length) return;
  if (!state.now) return play(ready[0], ready);
  set({ queue: putNext(state.queue, ready.map(one => one.id)) }); note();
  say(ready.length === 1 ? 'Plays next' : `${ready.length} play next`);
}
/** Watches a video of YouTube's without saving it. The saved file is used when there is one. */
export function watch(link: string, title?: string) {
  const own = shelf().items.find(one => one.link === link && one.kind === 'video' && one.state === 'saved');
  if (own) return play(own, [own]);
  set({ queue: { ...emptyQueue, repeat: state.queue.repeat }, isOpen: true });
  void start({ link, title, kind: 'video' }, shelf().habits.places[videoID(link)!] ?? 0, async () => {
    const found = await stream(link);
    return { uri: found.address, more: { title: found.title, channel: found.channel, seconds: found.seconds, isLive: found.isLive }, ads: findAds(videoID(link)!) };
  });
}
export const tryAgain = () => { const now = state.now; if (now?.id) void go(now.id); else if (now) watch(now.link, now.title); };
/** Shows the player. What was left from last time goes on at once. */
export const show = () => { set({ isOpen: true }); if (!isLoaded && !state.isWaiting && !state.why) wake(); };
const wake = () => { note(); tryAgain(); };
export const toggle = () => { if (!isLoaded) { if (!state.isWaiting) wake(); } else if (state.isPlaying) video.pause(); else if (state.length && state.time >= state.length - 0.5) video.replay(); else video.play(); };
export const seek = (to: number) => { const time = Math.max(0, Math.min(to, state.length || to)); if (isLoaded) video.currentTime = time; set({ time }); };
export const skip = (by: number) => seek(state.time + by);
/** A song he skips is done with; it does not wait in its middle. */
const skipTo = (id: string) => { if (state.length <= long) set({ time: 0 }); void go(id, true); };
export const next = () => { const id = step(state.queue, 1); if (id) skipTo(id); };
export const previous = () => { const id = step(state.queue, -1); if (state.time > 5 || !id) seek(0); else skipTo(id); };
export const hasNext = () => step(state.queue, 1) !== null;
export const setSpeed = (speed: number) => { video.playbackRate = speed; set({ speed }); remember({ speed }); };
export const setSleep = (sleep: Sleep) => set({ sleep });
export const turnRepeat = () => { const all: Repeat[] = ['off', 'all', 'one'], repeat = all[(all.indexOf(state.queue.repeat) + 1) % 3]; set({ queue: { ...state.queue, repeat } }); remember({ repeat }); };
export const setOpen = (isOpen: boolean) => set({ isOpen });
export function close() { note(); remember({ last: undefined }); load++; isLoaded = false; video.pause(); void video.replaceAsync(null); set({ now: null, queue: { ...emptyQueue, repeat: state.queue.repeat }, isOpen: false, isPlaying: false, isWaiting: false, why: null, time: 0, length: 0, sleep: null }); }
/** What was deleted stops playing. */
export function forget(ids: string[]) {
  if (state.now?.id && ids.includes(state.now.id)) close();
  else set({ queue: { ...state.queue, order: state.queue.order.filter(id => !ids.includes(id)) } });
}
export const upNext = () => state.queue.order.map(id => shelf().items.find(one => one.id === id)).filter(one => one !== undefined);
