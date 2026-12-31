import { File, Paths } from 'expo-file-system';
import { ALL_FORMATS, type AudioCodec, CustomSource, EncodedAudioPacketSource, EncodedPacketSink, EncodedVideoPacketSource, Input, Mp4OutputFormat, Output, StreamTarget, type VideoCodec } from 'mediabunny';
import { Innertube } from 'youtubei.js/react-native';
import { videoID } from './links';

export type Kind = 'video' | 'audio';
export type Format = { id: string; kind: Kind; label: string; height: number };
export type Entry = { link: string; title?: string; channel?: string; seconds?: number };
export type Stream = { address: string; title: string; channel?: string; channelID?: string; seconds?: number; isLive: boolean };

/** What the phone plays itself. MP3 needs an encoder that is not here; M4A is the same sound without a second loss. */
export const formats: Format[] = [
  { id: 'video-1080', kind: 'video', label: '1080p', height: 1080 }, { id: 'video-720', kind: 'video', label: '720p', height: 720 },
  { id: 'video-480', kind: 'video', label: '480p', height: 480 }, { id: 'audio-m4a', kind: 'audio', label: 'M4A', height: 0 },
];
export const format = (id: string) => formats.find(one => one.id === id) ?? formats[0];

export class Stopped extends Error {}

const step = 8_000_000;
let youTube: Promise<Innertube> | undefined;
/** Says hello to YouTube, which the first video would otherwise wait for. */
export const connect = () => (youTube ??= Innertube.create({ retrieve_player: false }).catch(error => { youTube = undefined; throw error; }));

async function ask(link: string) {
  const info = await (await connect()).getBasicInfo(videoID(link)!, { client: 'VISIONOS' });
  if (info.playability_status?.status !== 'OK') throw new Error(info.playability_status?.reason || 'video unavailable');
  return info;
}

export async function stream(link: string): Promise<Stream> {
  const info = await ask(link), address = info.streaming_data?.hls_manifest_url;
  if (!address) throw new Error('no stream');
  return { address, title: info.basic_info.title ?? 'YouTube', channel: info.basic_info.author, channelID: info.basic_info.channel_id ?? undefined, seconds: info.basic_info.duration, isLive: !!info.basic_info.is_live };
}

/** Saves the video as one file that opens anywhere and returns its name. */
export async function save(link: string, as: Format, name: string, onInfo: (entry: Entry) => void, onProgress: (part: number) => void, isStopped: () => boolean): Promise<string> {
  const info = await ask(link);
  if (info.basic_info.is_live) throw new Error('This is live right now. Save it when it ends.');
  onInfo({ link, title: info.basic_info.title, channel: info.basic_info.author, seconds: info.basic_info.duration });
  const all = (info.streaming_data?.adaptive_formats ?? []).filter(one => one.url);
  // The voice the maker recorded, not one of YouTube's translations.
  const sounds = all.filter(one => one.mime_type.startsWith('audio/mp4'));
  const sound = (sounds.some(one => one.is_original) ? sounds.filter(one => one.is_original) : sounds).sort((a, b) => b.bitrate - a.bitrate)[0];
  const side = (one: { width?: number; height?: number }) => Math.min(one.width ?? 0, one.height ?? 0);
  const pictures = all.filter(one => one.mime_type.includes('avc1')).sort((a, b) => side(b) - side(a) || b.bitrate - a.bitrate);
  const picture = as.kind === 'audio' ? undefined : pictures.find(one => side(one) <= as.height) ?? pictures.at(-1);
  if (!sound || (as.kind === 'video' && !picture)) throw new Error('no format');

  const wanted = picture ? [picture, sound] : [sound];
  const whole = wanted.reduce((sum, one) => sum + Number(one.content_length ?? 0), 0);
  const parts = wanted.map(one => new File(Paths.cache, `${name}.${one.itag}`));
  const done = new File(Paths.document, `${name}.${picture ? 'mp4' : 'm4a'}`);
  let had = 0;
  try {
    for (const [at, one] of wanted.entries()) {
      had += await fetchWhole(one.url!, Number(one.content_length ?? 0), parts[at], got => onProgress((had + got) / whole), isStopped);
    }
    await join(parts, done, !!picture, isStopped);
  } catch (error) {
    if (done.exists) done.delete();
    throw error;
  } finally {
    for (const part of parts) if (part.exists) part.delete();
  }
  return done.name;
}

/** In pieces, so that a lost connection costs one piece and stopping is quick. */
async function fetchWhole(address: string, size: number, to: File, onProgress: (got: number) => void, isStopped: () => boolean): Promise<number> {
  to.create({ overwrite: true });
  const handle = to.open();
  try {
    for (let from = 0; from < size; from += step) {
      const end = Math.min(size, from + step);
      for (let tries = 1; ; tries++) {
        if (isStopped()) throw new Stopped();
        try {
          const answer = await fetch(`${address}&range=${from}-${end - 1}`);
          if (!answer.ok) throw new Error(`HTTP Error ${answer.status}`);
          const bytes = new Uint8Array(await answer.arrayBuffer());
          if (bytes.length !== end - from) throw new Error('connection reset');
          handle.offset = from;
          await handle.writeBytes(bytes);
          break;
        } catch (error) {
          if (tries === 4) throw error;
          await new Promise(go => setTimeout(go, 1000 * tries));
        }
      }
      onProgress(end);
    }
  } finally { handle.close(); }
  return size;
}

const pictures: VideoCodec[] = ['avc', 'hevc', 'av1'], sounds: AudioCodec[] = ['aac', 'mp3', 'ac3', 'eac3', 'flac', 'opus'];
/** Apple's player opens these as they are. Anything else is tried through `unwrap`. */
const native = ['mp4', 'm4v', 'mov', 'mp3', 'm4a', 'aac', 'wav', 'flac', 'aif', 'aiff', 'caf'];
export const isNative = (end: string) => native.includes(end);
export const isMedia = (name: string) => [...native, 'mkv', 'mka', 'webm', 'ts', 'mts', 'm2ts', 'ogg', 'oga', 'ogv', 'opus', 'avi', 'wmv', 'wma', 'flv', 'mpg', 'mpeg', '3gp'].includes(name.split('.').at(-1)!.toLowerCase());
export const cannotPlay = 'This device cannot play this kind of file.';

/** The same picture and sound in a file that Apple's player opens, for MKV and its kind. */
export async function unwrap(from: File, name: string, onProgress: (part: number) => void, isStopped: () => boolean): Promise<{ file: string; kind: Kind }> {
  const done = new File(Paths.document, `${name}.mp4`);
  try { return { kind: await join([from], done, 'if there', isStopped, onProgress), file: done.name }; } catch (error) {
    if (done.exists) done.delete();
    throw error;
  }
}

/** Puts picture and sound in one file, as they are: nothing is encoded again. */
async function join(parts: File[], to: File, hasPicture: boolean | 'if there', isStopped: () => boolean, onProgress?: (part: number) => void): Promise<Kind> {
  const inputs = parts.map(part => {
    const handle = part.open(), size = part.size;
    return new Input({ formats: ALL_FORMATS, source: new CustomSource({ getSize: () => size, read: (start, end) => { handle.offset = start; return handle.readBytesSync(end - start); }, dispose: () => handle.close() }) });
  });
  to.create({ overwrite: true });
  const handle = to.open();
  try {
    const video = hasPicture ? await inputs[0].getPrimaryVideoTrack() : null, audio = await inputs[inputs.length - 1].getPrimaryAudioTrack();
    if (!(audio || (video && onProgress)) || (hasPicture === true && !video)) throw new Error('no tracks');
    if ((video && !pictures.includes(video.codec!)) || (audio && !sounds.includes(audio.codec!))) throw new Error('codec');
    const length = onProgress && await (video ?? audio)!.computeDuration();
    const write = async ({ data, position }: { data: Uint8Array; position: number }) => { handle.offset = position; await handle.writeBytes(data); };
    const output = new Output({ format: new Mp4OutputFormat({ fastStart: false }), target: new StreamTarget(new WritableStream({ write }), { chunked: true }) });
    const picture = new EncodedVideoPacketSource(video?.codec ?? 'avc'), sound = new EncodedAudioPacketSource(audio?.codec ?? 'aac');
    if (video) output.addVideoTrack(picture);
    if (audio) output.addAudioTrack(sound);
    await output.start();
    let videoIs = video ? { decoderConfig: (await video.getDecoderConfig())! } : undefined, audioIs = audio ? { decoderConfig: (await audio.getDecoderConfig())! } : undefined;
    const frames = video ? new EncodedPacketSink(video).packets()[Symbol.asyncIterator]() : null, waves = audio ? new EncodedPacketSink(audio).packets()[Symbol.asyncIterator]() : null;
    let frame = await frames?.next(), wave = await waves?.next(), count = 0;
    while ((frame && !frame.done) || (wave && !wave.done)) {
      const at = (frame && !frame.done ? frame : wave)!.value!.timestamp;
      if (frame && !frame.done && (!wave || wave.done || frame.value.timestamp <= wave.value.timestamp)) {
        await picture.add(frame.value, videoIs); videoIs = undefined; frame = await frames!.next();
      } else if (wave && !wave.done) {
        await sound.add(wave.value, audioIs); audioIs = undefined; wave = await waves!.next();
      }
      // The screen stays alive meanwhile.
      if (++count % 600 === 0) { if (isStopped()) throw new Stopped(); if (length) onProgress!(Math.min(at / length, 0.99)); await new Promise(go => setTimeout(go, 0)); }
    }
    await output.finalize();
    return video ? 'video' : 'audio';
  } finally {
    handle.close();
    for (const input of inputs) input.dispose();
  }
}

/** The videos of a playlist or a channel, to the end. */
export async function entries(link: string): Promise<{ title?: string; entries: Entry[] }> {
  const tube = await connect(), found = new Map<string, Entry>();
  type Page = { videos: Iterable<unknown>; has_continuation: boolean; getContinuation(): Promise<Page> };
  const list = link.match(/[?&]list=([\w-]+)/)?.[1];
  let title: string | undefined, page: Page;
  if (list) {
    const first = await tube.getPlaylist(list);
    title = first.info.title; page = first as unknown as Page;
  } else {
    const where = await tube.resolveURL(link.split('/').slice(0, link.includes('/@') ? 4 : 5).join('/'));
    const channel = await tube.getChannel(where.payload.browseId);
    title = channel.metadata.title; page = await channel.getVideos() as unknown as Page;
  }
  for (;;) {
    for (const one of page.videos) { const entry = read(one as Loose); if (entry && !found.has(entry.link)) found.set(entry.link, entry); }
    if (!page.has_continuation) break;
    page = await page.getContinuation();
  }
  return { title, entries: [...found.values()] };
}

type Loose = {
  id?: string; video_id?: string; content_id?: string; title?: { text?: string; toString(): string }; author?: { name?: string };
  duration?: { seconds?: number }; metadata?: { title?: { text?: string } }; is_playable?: boolean;
};
function read(one: Loose): Entry | null {
  const id = one.video_id ?? one.content_id ?? one.id;
  if (!id || !/^[\w-]{11}$/.test(id) || one.is_playable === false) return null;
  return { link: `https://www.youtube.com/watch?v=${id}`, title: one.metadata?.title?.text ?? one.title?.text ?? one.title?.toString(), channel: one.author?.name, seconds: one.duration?.seconds };
}
