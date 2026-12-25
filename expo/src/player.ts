import { createVideoPlayer } from 'expo-video';
import { useSyncExternalStore } from 'react';
import { AppState } from 'react-native';
import { type Ad, findAds, landing } from './ads';
import { type Entry, stream } from './engine';
import { explain } from './failures';
import { videoID } from './links';
import { type Queue, type Repeat, emptyQueue, shuffled, step } from './queue';
import { type Item, change, coverOf, fileOf, item, now as shelf, write } from './store';

type Now = Entry & { id?: string; kind: 'video' | 'audio'; isLive?: boolean };
export type Sleep = { at: number } | 'end' | null;
type State = { now: Now | null; queue: Queue; isPlaying: boolean; isWaiting: boolean; time: number; length: number; speed: number; sleep: Sleep; why: string | null; isOpen: boolean };

export const video = createVideoPlayer(null);
video.staysActiveInBackground = true;
video.showNowPlayingNotification = true;
video.preservesPitch = true;
video.timeUpdateEventInterval = 0.5;

let stopped = 0;
let state: State = { now: null, queue: emptyQueue, isPlaying: false, isWaiting: false, time: 0, length: 0, speed: 1, sleep: null, why: null, isOpen: false };
let ads: Ad[] = [], load = 0, noted = 0;
const listeners = new Set<() => void>();
const set = (to: Partial<State>) => { state = { ...state, ...to }; listeners.forEach(tell => tell()); };
export const player = () => state;
export const usePlayer = () => useSyncExternalStore(tell => { listeners.add(tell); return () => listeners.delete(tell); }, player);

video.addListener('playingChange', ({ isPlaying }) => { set({ isPlaying }); if (!isPlaying) note(); });
video.addListener('statusChange', ({ status, error }) => {
  set({ isWaiting: status === 'loading' && !state.why });
  if (status === 'error' && state.now) set({ why: state.now.id ? 'This file does not play here.' : explain(error?.message), isWaiting: false });
});
video.addListener('sourceLoad', ({ duration }) => set({ length: Number.isFinite(duration) ? duration : 0 }));
video.addListener('timeUpdate', ({ currentTime }) => {
  const end = landing(ads, state.time, currentTime, state.length);
  if (end !== undefined) { video.currentTime = Math.min(end, state.length || end); set({ time: end }); return; }
  set({ time: currentTime });
  if (Math.abs(currentTime - noted) > 10) note();
  if (state.sleep && state.sleep !== 'end' && Date.now() >= state.sleep.at) { stopped = Date.now(); video.pause(); set({ sleep: null }); }
});
video.addListener('playToEnd', () => {
  if (Date.now() - stopped < 1000) return; // The sleep timer stopped it as it ended.
  if (state.now?.id) change(state.now.id, { position: 0 });
  if (state.sleep === 'end') { set({ sleep: null }); return; }
  const next = step(state.queue, 1, true);
  // The same one again: a player that is handed the file it already holds stays paused.
  if (next && next === state.now?.id) { video.replay(); video.play(); } else if (next) void go(next, true);
});
AppState.addEventListener('change', to => { if (to !== 'active') { note(); write(); } });

/** Where he is, so that a long one goes on from there. The first and the last seconds count as the start. */
function note() {
  noted = state.time;
  const id = state.now?.id; if (!id || !state.length) return;
  const position = state.length > 600 && state.time > 15 && state.time < state.length - 15 ? state.time : 0;
  if (item(id) && item(id)!.position !== position) change(id, { position });
}

async function start(now: Now, uri: () => Promise<{ uri: string; position?: number; more?: Partial<Now>; ads: Promise<Ad[] | null> }>) {
  note();
  const mine = ++load; ads = []; video.pause();
  set({ now, time: 0, length: now.seconds ?? 0, why: null, isWaiting: true, isPlaying: false });
  try {
    const from = await uri(); if (mine !== load) return;
    const whole = { ...now, ...from.more };
    set({ now: whole });
    await video.replaceAsync({ uri: from.uri, contentType: from.uri.startsWith('http') ? 'hls' : 'auto', metadata: { title: whole.title, artist: whole.channel, artwork: coverOf(whole.link) } });
    if (mine !== load) return;
    noted = from.position ?? 0;
    if (from.position) { video.currentTime = from.position; set({ time: from.position }); }
    video.playbackRate = state.speed; video.play();
    const found = await from.ads; if (mine === load && found) ads = found;
  } catch (error) { if (mine === load) set({ why: explain(error), isWaiting: false }); }
}

async function go(id: string, isNext = false) {
  const one = item(id); if (!one?.file) return;
  set({ queue: { ...state.queue, now: id } });
  await start({ ...one, link: one.link ?? '', id }, async () => ({ uri: fileOf(one).uri, position: isNext && state.queue.repeat === 'one' ? 0 : one.position, ads: Promise.resolve(one.ads ?? null) }));
}

export function play(one: Item, among: Item[], isShuffled = false) {
  const ids = among.filter(other => other.state === 'saved').map(other => other.id);
  set({ queue: { ...state.queue, order: isShuffled ? [one.id, ...shuffled(ids.filter(id => id !== one.id))] : ids }, isOpen: one.kind === 'video' || state.isOpen });
  void go(one.id);
}
export function watch(link: string, title?: string) {
  set({ queue: { ...emptyQueue, repeat: state.queue.repeat }, isOpen: true });
  void start({ link, title, kind: 'video' }, async () => {
    const found = await stream(link);
    return { uri: found.address, more: { title: found.title, channel: found.channel, seconds: found.seconds, isLive: found.isLive }, ads: findAds(videoID(link)!) };
  });
}
export const tryAgain = () => { const now = state.now; if (now?.id) void go(now.id); else if (now) watch(now.link, now.title); };
export const toggle = () => { if (state.isPlaying) video.pause(); else if (state.length && state.time >= state.length - 0.5) video.replay(); else video.play(); };
export const seek = (to: number) => { const time = Math.max(0, Math.min(to, state.length || to)); video.currentTime = time; set({ time }); };
export const skip = (by: number) => seek(state.time + by);
export const next = () => { const id = step(state.queue, 1); if (id) void go(id); };
export const previous = () => { const id = step(state.queue, -1); if (state.time > 5 || !id) seek(0); else void go(id); };
export const hasNext = () => step(state.queue, 1) !== null;
export const setSpeed = (speed: number) => { video.playbackRate = speed; set({ speed }); };
export const setSleep = (sleep: Sleep) => set({ sleep });
export const turnRepeat = () => { const all: Repeat[] = ['off', 'all', 'one']; set({ queue: { ...state.queue, repeat: all[(all.indexOf(state.queue.repeat) + 1) % 3] } }); };
export const setOpen = (isOpen: boolean) => set({ isOpen });
export function close() { note(); load++; video.pause(); void video.replaceAsync(null); set({ now: null, queue: { ...emptyQueue, repeat: state.queue.repeat }, isOpen: false, isPlaying: false, isWaiting: false, why: null, time: 0, length: 0, sleep: null }); }
/** What was deleted stops playing. */
export function forget(ids: string[]) {
  if (state.now?.id && ids.includes(state.now.id)) close();
  else set({ queue: { ...state.queue, order: state.queue.order.filter(id => !ids.includes(id)) } });
}
export const upNext = () => state.queue.order.map(id => shelf().items.find(one => one.id === id)).filter(one => one !== undefined);
