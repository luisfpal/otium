import { Directory, File, Paths } from 'expo-file-system';
import { useSyncExternalStore } from 'react';
import { type Ad, findAds } from './ads';
import { type Entry, type Kind, Stopped, cannotPlay, entries, format, isMedia, isNative, save, unwrap } from './engine';
import { explain } from './failures';
import { find, isList, videoID } from './links';
import { speakIn, tr } from './tongue';

export type Item = {
  id: string; link?: string; title?: string; channel?: string; seconds?: number; kind: Kind; format: string;
  state: 'ready' | 'waiting' | 'running' | 'saved' | 'failed'; why?: string; file?: string; position?: number; ads?: Ad[];
  /** He chose this video himself. One that came with a whole playlist waits only while the save sheet is open. */
  isPicked?: boolean;
};
export type Playlist = { id: string; name: string; items: string[] };
/** A playlist or channel being read for the save sheet. No result: still reading. */
export type Reading = { link: string; title?: string; result?: { found: number } | { failed: string } | 'had' };
/** What is on, so that it is there again when he comes back. */
export type Last = { now: Entry & { channelID?: string; id?: string; kind: Kind; isLive?: boolean }; order: string[]; time: number; length: number; films?: Film[]; at?: number };
/** A video of YouTube's in the row that plays. */
export type Film = { link: string; title?: string };
/** How he left the player. `places` holds where he is in the videos he watches without saving. */
/** Seconds that the two round buttons of the player jump. */
export const jumps = [5, 10, 15, 30, 45, 60] as const;
export type Jump = typeof jumps[number];
export type Habits = { last?: Last; places: Record<string, number>; speed: number; repeat: 'off' | 'all' | 'one'; /** The same two for YouTube, apart from his own library. */ speedYouTube?: number; repeatYouTube?: 'off' | 'one'; back?: Jump; ahead?: Jump; showsClock?: boolean; show?: Show; order?: Order; language?: string; stopsAfterOne?: boolean; neverAsks?: boolean };
export const shows = ['All', 'Songs', 'Videos'] as const, orders = ['Newest', 'Title', 'Channel'] as const;
export type Show = (typeof shows)[number];
export type Order = (typeof orders)[number];
type Kept = { items: Item[]; playlists: Playlist[]; format: string; channels: Channel[]; skipsSignIn?: boolean; habits: Habits };
export type Channel = { link: string; title: string; picture: string };
type State = Kept & { progress: Record<string, number>; readings: Reading[]; notice: string | null; undo: (() => void) | null; isIn: boolean };

const shelf = new File(Paths.document, 'library.json');
const atOnce = 2;
const newID = () => Date.now().toString(36) + Math.random().toString(36).slice(2, 8);

function open(): Kept {
  const empty: Kept = { items: [], playlists: [], format: 'video-1080', channels: [], habits: { places: {}, speed: 1, repeat: 'off' } };
  if (!shelf.exists) return empty;
  try {
    const kept: Kept = { ...empty, ...JSON.parse(shelf.textSync()) };
    // What was on its way when the app was closed starts again.
    const habits = { speedYouTube: kept.habits.speed, ...kept.habits }; // Until 2.10 there was one speed for both.
    return { ...kept, habits, items: kept.items.filter(one => one.state !== 'ready' || one.isPicked).map(one => (one.state === 'running' ? { ...one, state: 'waiting' as const } : one)) };
  } catch {
    // Kept aside and not written over: it is his library.
    shelf.copy(new File(Paths.document, `library-unread-${Date.now()}.json`));
    return empty;
  }
}

let state: State = { ...open(), progress: {}, readings: [], notice: null, undo: null, isIn: false };
speakIn(state.habits.language);
const listeners = new Set<() => void>(), stopped = new Set<string>();
let gathered: { name: string; ids: string[] }[] = [], late: ReturnType<typeof setTimeout> | undefined, quiet: ReturnType<typeof setTimeout> | undefined;

function set(change: Partial<State>) {
  const isKept = 'items' in change || 'playlists' in change || 'format' in change || 'channels' in change || 'skipsSignIn' in change || 'habits' in change;
  state = { ...state, ...change };
  listeners.forEach(tell => tell());
  if (isKept) { clearTimeout(late); late = setTimeout(write, 300); }
}
/** Written whole beside the old one and then moved over it, so a crash leaves one of the two. */
export function write() {
  clearTimeout(late);
  const { items, playlists, format, channels, skipsSignIn, habits } = state, fresh = new File(Paths.document, 'library.new');
  fresh.create({ overwrite: true });
  fresh.write(JSON.stringify({ items, playlists, format, channels, skipsSignIn, habits }));
  fresh.move(shelf, { overwrite: true });
}

export const now = () => state;
export const useStore = () => useSyncExternalStore(tell => { listeners.add(tell); return () => listeners.delete(tell); }, now);
export const item = (id: string | null) => state.items.find(one => one.id === id);
export const change = (id: string, to: Partial<Item>) => set({ items: state.items.map(one => (one.id === id ? { ...one, ...to } : one)) });
export const fileOf = (one: Item) => new File(Paths.document, one.file!);
export const coverOf = (link?: string) => { const id = link && videoID(link); return id ? `https://i.ytimg.com/vi/${id}/mqdefault.jpg` : undefined; };
/** Out: his channels go too. */
export const setSignedIn = (isIn: boolean) => set(isIn ? { isIn } : { isIn, channels: [] });
export const remember = (to: Partial<Habits>) => set({ habits: { ...state.habits, ...to } });
export const speak = (language?: string) => { speakIn(language); remember({ language }); };
export const skipSignIn = () => set({ skipsSignIn: true });
export const keepChannels = (channels: Channel[]) => set({ channels });

/** `undo` takes back what the notice tells, while it is there. */
export function say(notice: string, undo?: () => void) {
  set({ notice, undo: undo ? () => { hush(); undo(); } : null });
  clearTimeout(quiet); quiet = setTimeout(hush, undo ? 7000 : 2600);
}
function hush() { clearTimeout(quiet); set({ notice: null, undo: null }); }

// Adding

const fresh = (entry: Entry, as = state.format): Item => ({ ...entry, id: newID(), kind: format(as).kind, format: as, state: 'ready' });
const isUnfinished = (one: Item) => one.state === 'waiting' || one.state === 'running';

export function add(text: string, title?: string) {
  const links = find(text);
  if (!links.length) return say(tr('That is not a YouTube video or playlist.'));
  const open = new Set(state.items.filter(one => one.state === 'ready' || isUnfinished(one)).map(one => one.link));
  const videos = links.filter(link => !isList(link) && !open.has(link)).map(link => ({ ...fresh({ link }), isPicked: true }));
  if (!videos.length && !links.some(isList) && state.items.some(one => isUnfinished(one) && links.includes(one.link!))) say(tr('Already on its way.'));
  set({ items: [...videos, ...state.items] });
  videos.forEach(name);
  links.filter(isList).forEach(link => void readList(link, title));
}

async function name(one: Item) {
  try {
    const answer = await fetch(`https://www.youtube.com/oembed?format=json&url=${encodeURIComponent(one.link!)}`);
    if (answer.ok) { const { title, author_name } = await answer.json(); change(one.id, { title, channel: author_name }); }
  } catch { /* The link itself is shown, and saving finds the name. */ }
}

/** Reads a playlist that only he may see. The page of YouTube does it, with his pass. */
export const his: { read?: (link: string) => Promise<{ title?: string; entries: Entry[] } | null> } = {};
const readAll = async (link: string) => {
  const open = await entries(link).catch((error: unknown) => ({ error, entries: [] as Entry[], title: undefined }));
  const list = open.entries.length || !state.isIn || !/[?&]list=/.test(link) ? null : await his.read?.(link);
  if (!list && 'error' in open) throw open.error;
  return list ?? open;
};

export async function readList(link: string, title = state.readings.find(one => one.link === link)?.title) {
  if (state.readings.some(one => one.link === link && !one.result)) return;
  set({ readings: [...state.readings.filter(one => one.link !== link), { link, title }] });
  let result: Reading['result'];
  try {
    const list = await readAll(link);
    // He closed the sheet meanwhile, so nothing of it may stay chosen.
    if (!state.readings.some(one => one.link === link)) return;
    result = take(list.entries, list.title ?? title);
  } catch (error) { result = { failed: explain(error) }; }
  set({ readings: state.readings.map(one => (one.link === link ? { ...one, result } : one)) });
}
/** The sheet closed: only what he picked himself stays chosen. */
export function endChoosing() {
  gathered = [];
  set({ readings: [] });
  const left = state.items.filter(one => one.state === 'ready' && !one.isPicked).map(one => one.id);
  if (left.length) remove(left);
}

/** Only what he does not have yet waits to be saved, so a playlist that grew can be taken again. */
function take(found: Entry[], name?: string): Reading['result'] {
  if (!found.length) return { failed: 'Nothing to save there.' };
  const kind = format(state.format).kind, more: Item[] = [];
  const ids = found.map(entry => {
    const same = state.items.find(one => one.link === entry.link && (one.state === 'ready' || isUnfinished(one) || (one.state === 'saved' && one.kind === kind)));
    if (same) return same.id;
    const one = fresh(entry); more.push(one); return one.id;
  });
  set({ items: [...more, ...state.items] });
  if (name) gathered.push({ name, ids });
  if (more.length || ids.some(id => item(id)?.state === 'ready')) return { found: ids.length };
  keepGathered();
  return 'had';
}

function keepGathered() {
  for (const { name, ids } of gathered) {
    const here = ids.filter(id => item(id)); if (!here.length) continue;
    const same = state.playlists.find(one => one.name === name);
    if (same) put(here, same.id); else addPlaylist(name, here);
  }
  gathered = [];
}

/** The button on a video in YouTube's page: in, or out again. */
export function turn(link: string, title?: string) {
  const same = state.items.find(one => one.link === link && one.state === 'ready');
  if (same) return remove([same.id]);
  set({ items: [{ ...fresh({ link, title }), isPicked: true }, ...state.items] });
}

export function choose(as: string, id?: string) {
  const to = { format: as, kind: format(as).kind };
  if (id) return change(id, to);
  set({ format: as, items: state.items.map(one => (one.state === 'ready' ? { ...one, ...to } : one)) });
}

// Saving

export function saveReady() {
  set({ items: state.items.map(one => (one.state === 'ready' ? { ...one, state: 'waiting' as const } : one)) });
  keepGathered(); fill();
}
export function saveNow(entry: Entry, as: string) {
  const same = state.items.find(one => one.link === entry.link && one.format === as && one.state !== 'ready');
  if (same) return same.state === 'failed' ? again(same.id) : say(isUnfinished(same) ? tr('Already on its way.') : tr('You already have it.'));
  // It no longer waits among those he ticked.
  set({ items: [{ ...fresh(entry, as), state: 'waiting' }, ...state.items.filter(one => one.link !== entry.link || one.state !== 'ready')] });
  say(tr('Saving to your library.')); fill();
}
export function again(id: string) { change(id, { state: 'waiting', why: undefined }); isOffline = false; fill(); }

/** The connection is gone. What waits goes on by itself: it is tried again after a while, and ever less often. */
let isOffline = false, pause = 10_000;
function waitForConnection(id: string) {
  change(id, { state: 'waiting', why: 'No connection.' });
  if (isOffline) return;
  isOffline = true;
  setTimeout(() => { pause = Math.min(pause * 2, 120_000); isOffline = false; fill(); }, pause);
}

export function fill() {
  if (isOffline) return;
  while (state.items.filter(one => one.state === 'running').length < atOnce) {
    const next = state.items.filter(one => one.state === 'waiting').at(-1);
    if (!next) return;
    change(next.id, { state: 'running', why: undefined });
    void run(next);
  }
}

async function run(one: Item) {
  const onProgress = (part: number) => set({ progress: { ...state.progress, [one.id]: part } }), isStopped = () => stopped.has(one.id) || !item(one.id);
  try {
    if (!one.link) {
      const from = fileOf(one), made = await unwrap(from, one.id, onProgress, isStopped);
      change(one.id, { state: 'saved', ...made }); from.delete();
      return;
    }
    const file = await save(one.link, format(one.format), one.id, ({ title, channel, seconds }) => change(one.id, { title, channel, seconds }),
      onProgress, isStopped);
    pause = 10_000;
    change(one.id, { state: 'saved', file, ads: (await findAds(videoID(one.link)!)) ?? undefined });
  } catch (error) {
    if (error instanceof Stopped) return;
    // The phone says it in its own language, so the network itself is asked.
    if (one.link && (explain(error) === 'No connection.' || !(await fetch('https://m.youtube.com/generate_204').then(() => true, () => false)))) waitForConnection(one.id);
    else change(one.id, { state: 'failed', why: one.link ? explain(error) : explain(error, cannotPlay) });
  } finally {
    stopped.delete(one.id);
    const { [one.id]: _, ...progress } = state.progress; set({ progress });
    fill();
  }
}

// Files of his own

export async function addFiles() {
  // Every file can be chosen: iOS does not know that an MKV is a video and would grey it out.
  const { result, canceled } = await File.pickFileAsync({ multipleFiles: true });
  if (canceled) return;
  const media = result.filter(one => isMedia(one.name));
  if (media.length < result.length) say(tr('Only songs and videos can be added.'));
  const found = media.map(from => {
    const id = newID(), dot = from.name.lastIndexOf('.'), end = from.name.slice(dot + 1).toLowerCase(), to = new File(Paths.document, `${id}.${end}`);
    from.move(to);
    return { id, title: from.name.slice(0, dot), kind: ['mp3', 'm4a', 'aac', 'wav', 'flac', 'aif', 'aiff', 'caf', 'opus', 'ogg', 'oga', 'mka', 'wma'].includes(end) ? 'audio' : 'video', format: '', state: isNative(end) ? 'saved' : 'waiting', file: to.name } satisfies Item;
  });
  set({ items: [...found, ...state.items] });
  fill();
}

export function remove(ids: string[]) {
  for (const id of ids) {
    const one = item(id); if (one?.state === 'running') stopped.add(id);
    if (one?.file && fileOf(one).exists) fileOf(one).delete();
  }
  set({ items: state.items.filter(one => !ids.includes(one.id)), playlists: state.playlists.map(list => ({ ...list, items: list.items.filter(id => !ids.includes(id)) })) });
}

/** Deleted files wait here while he can still take them back. What a closed app left in it goes when the app opens. */
const bin = new Directory(Paths.cache, 'bin');
if (bin.exists) bin.delete();

export function discard(ids: string[]) {
  const were = state.items, lists = state.playlists, gone = were.filter(one => ids.includes(one.id)); if (!gone.length) return;
  bin.create({ idempotent: true, intermediates: true });
  const files = gone.filter(one => one.file && fileOf(one).exists).map(one => one.file!);
  for (const file of files) new File(Paths.document, file).move(new File(bin, file), { overwrite: true });
  remove(ids);
  say(gone.length === 1 ? tr('“{}” is deleted', gone[0].title ?? tr('That one')) : tr('{} items are deleted', gone.length), () => {
    for (const file of files) new File(bin, file).move(new File(Paths.document, file));
    const old = were.flatMap(one => item(one.id) ?? (!ids.includes(one.id) ? [] : one.state === 'running' ? { ...one, state: 'failed' as const, why: 'Stopped' } : one));
    set({
      items: [...state.items.filter(one => !were.some(other => other.id === one.id)), ...old],
      playlists: state.playlists.map(list => {
        const had = lists.find(one => one.id === list.id)?.items ?? [];
        return { ...list, items: [...had.filter(id => list.items.includes(id) || ids.includes(id)), ...list.items.filter(id => !had.includes(id))] };
      }),
    });
    fill();
  });
}
export const rename = (id: string, title: string) => { if (title.trim()) change(id, { title: title.trim() }); };

// Playlists

export function addPlaylist(name: string, items: string[] = []) {
  const clean = name.trim() || tr('Playlist'); let free = clean;
  for (let n = 2; state.playlists.some(one => one.name === free); n++) free = `${clean} ${n}`;
  set({ playlists: [...state.playlists, { id: newID(), name: free, items }] });
}
const changeList = (id: string, to: (list: Playlist) => Partial<Playlist>) => set({ playlists: state.playlists.map(one => (one.id === id ? { ...one, ...to(one) } : one)) });
export const put = (ids: string[], list: string) => changeList(list, one => ({ items: [...new Set([...one.items, ...ids])] }));
export const takeOut = (ids: string[], list: string) => changeList(list, one => ({ items: one.items.filter(id => !ids.includes(id)) }));
export const move = (id: string, list: string, by: 1 | -1) => changeList(list, one => {
  const items = [...one.items], at = items.indexOf(id), to = at + by; if (at < 0 || to < 0 || to >= items.length) return {};
  [items[at], items[to]] = [items[to], items[at]]; return { items };
});
export const renamePlaylist = (id: string, name: string) => { if (name.trim()) changeList(id, () => ({ name: name.trim() })); };
export function removePlaylist(id: string) {
  const gone = state.playlists.find(one => one.id === id); if (!gone) return;
  const at = state.playlists.indexOf(gone);
  set({ playlists: state.playlists.filter(one => one !== gone) });
  say(tr('“{}” is deleted. What was in it stays in your library.', gone.name), () => set({ playlists: [...state.playlists.slice(0, at), gone, ...state.playlists.slice(at)] }));
}
