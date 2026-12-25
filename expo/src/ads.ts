import { CryptoDigestAlgorithm, digestStringAsync } from 'expo-crypto';
import { categories } from '../../shared/ads.json';

/** An ad the maker of a video put inside it, in seconds. `of` is the length of the video it was measured on, or 0. */
export type Ad = { start: number; end: number; of: number };

/** Asks SponsorBlock (CC BY-NC-SA 4.0) for a group of videos, so it never learns which one is watched. */
export async function findAds(video: string): Promise<Ad[] | null> {
  try {
    const hash = (await digestStringAsync(CryptoDigestAlgorithm.SHA256, video)).slice(0, 5);
    const list = (words: string[]) => encodeURIComponent(JSON.stringify(words));
    const answer = await fetch(`https://sponsor.ajay.app/api/skipSegments/${hash}?categories=${list(categories)}&actionTypes=${list(['skip'])}`);
    if (answer.status === 404) return [];
    if (!answer.ok) return null;
    const groups: { videoID: string; segments: { segment: [number, number]; videoDuration?: number }[] }[] = await answer.json();
    return groups.filter(g => g.videoID === video).flatMap(g => g.segments).filter(s => s.segment[1] > s.segment[0]).map(s => ({ start: s.segment[0], end: s.segment[1], of: s.videoDuration ?? 0 }));
  } catch { return null; }
}

/** Where to land when playing went from one moment to the next and met an ad. Jumping into one on purpose plays it. */
export function landing(ads: Ad[], last: number, now: number, length: number): number | undefined {
  if (now < last || now - last >= 3) return undefined;
  return ads.find(ad => last <= ad.start && now >= ad.start && now < ad.end && (ad.of === 0 || length === 0 || Math.abs(ad.of - length) < 2))?.end;
}
