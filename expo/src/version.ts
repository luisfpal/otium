import { reloadAppAsync } from 'expo';
import Constants from 'expo-constants';
import { useSyncExternalStore } from 'react';
import { AppState } from 'react-native';
import { tr } from './tongue';

// What Expo published. While it is being written there is none.
const published = Constants.manifest2 as { createdAt?: string; metadata?: { branchName?: string } } | null;
const mine = published?.createdAt ? new Date(published.createdAt) : null, address = Constants.expoConfig?.updates?.url;

/** Which Otium this is. */
export const version = `Otium ${Constants.expoConfig?.version ?? ''}`;

const channel = published?.metadata?.branchName ?? 'main', runtime = `exposdk:${Constants.expoConfig?.sdkVersion ?? '58.0.0'}`;

/** Asks Expo for the newest one. */
async function newest() {
  const answer = await fetch(address!, { headers: { accept: 'multipart/mixed,application/expo+json,application/json', 'expo-protocol-version': '1', 'expo-platform': 'ios', 'expo-runtime-version': runtime, 'expo-channel-name': channel } });
  if (!answer.ok) throw new Error(`Expo answered ${answer.status}.`);
  const text = await answer.text();
  return { made: new Date(text.match(/"createdAt":"([^"]+)"/)![1]!), name: text.match(/"version":"([^"]+)"/)?.[1] };
}

let state: { says: string; ready: string | null; isOpening?: boolean } = { says: 'Checking…', ready: null }, lookedAt = 0, isLooking = false;
const listeners = new Set<() => void>(), set = (next: typeof state) => { state = next; listeners.forEach(tell => tell()); };

export async function look() {
  if (isLooking) return;
  isLooking = true; lookedAt = Date.now();
  set({ ...state, says: 'Checking…' });
  try {
    const { made, name } = await newest(), isNewer = !!mine && made.getTime() - mine.getTime() > 1000;
    set(isNewer ? { says: name ? tr('{} is here', name) : 'A newer one', ready: name ?? '' } : { says: 'Up to date', ready: null });
  } catch { set({ ...state, says: 'Could not check' }); }
  isLooking = false;
}

/** Expo Go fetches the newest one as Otium starts again, and does not tell how far it is. One drawn moment first, so that the tap has an answer. */
export const restart = () => { set({ ...state, isOpening: true }); setTimeout(() => void reloadAppAsync('A newer Otium'), 300); };

// He may come back after days to an app that never closed.
AppState.addEventListener('change', to => { if (to === 'active' && Date.now() - lookedAt > 30 * 60_000) void look(); });
void look();

export const useVersion = () => useSyncExternalStore(tell => { listeners.add(tell); return () => listeners.delete(tell); }, () => state);
