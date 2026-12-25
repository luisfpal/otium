import Constants from 'expo-constants';
import { useEffect, useState } from 'react';

// What Expo published. While it is being written there is none.
const published = Constants.manifest2 as { id?: string; createdAt?: string } | null;
const mine = published?.createdAt ? new Date(published.createdAt) : null, address = Constants.expoConfig?.updates?.url;
const when = (date: Date) => date.toLocaleString('en', { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' });

/** Which Otium this is. Every publication is new, so its day and hour belong to it. */
export const version = `Otium ${Constants.expoConfig?.version ?? ''}${mine ? `, ${when(mine)}` : ''}`;

/** Asks Expo for the newest one. Expo Go takes it by itself the next time it opens Otium. */
async function newest() {
  const answer = await fetch(address!, { headers: { accept: 'multipart/mixed,application/expo+json,application/json', 'expo-protocol-version': '1', 'expo-platform': 'ios', 'expo-runtime-version': `exposdk:${Constants.expoConfig?.sdkVersion ?? '58.0.0'}`, 'expo-channel-name': 'main' } });
  if (!answer.ok) throw new Error(`Expo answered ${answer.status}.`);
  const text = await answer.text();
  return new Date(text.match(/"createdAt":"([^"]+)"/)![1]!);
}

export function useVersion() {
  const [says, setSays] = useState('Looking for a newer version…');
  const look = () => {
    setSays('Looking for a newer version…');
    newest().then(theirs => setSays(mine && theirs.getTime() - mine.getTime() > 1000 ? `A newer one is here, from ${when(theirs)}. Close Expo Go and open Otium again` : 'This is the newest version'), () => setSays('Could not look for a newer version. Tap to try again'));
  };
  useEffect(look, []);
  return { says, look };
}
