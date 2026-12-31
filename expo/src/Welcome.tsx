import { Image } from 'expo-image';
import { useState } from 'react';
import { Text, View } from 'react-native';
import Animated, { FadeIn, FadeOut } from 'react-native-reanimated';
import { signIn } from './account';
import { Tap, space, type, useEdges, useLook } from './look';
import { skipSignIn } from './store';
import { tr } from './tongue';

const mark = `data:image/svg+xml;base64,${btoa('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><path d="M24 22H76L50 62Z" stroke="#000" stroke-width="10" stroke-linejoin="round"/><rect x="18" y="76" width="64" height="9" rx="4.5"/></svg>')}`;

/** What YouTube's place shows until he signs in or says that he does not want to. */
export function Welcome({ below }: { below: number }) {
  const look = useLook(), edges = useEdges(), [isBusy, setBusy] = useState(false);
  const start = async () => { setBusy(true); await signIn(); setBusy(false); };
  return (
    <Animated.View entering={FadeIn.duration(200)} exiting={FadeOut.duration(200)} style={{ position: 'absolute', inset: 0, backgroundColor: look.paper, alignItems: 'center', paddingHorizontal: 24, paddingBottom: Math.max(below, edges.bottom) + 24 }}>
      <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', gap: space.edge, maxWidth: 360 }}>
        <Image source={mark} tintColor={look.accent} style={{ width: 64, height: 64 }} />
        <Text accessibilityRole="header" style={[type.large, { fontSize: 28, lineHeight: 34, color: look.ink, textAlign: 'center' }]}>{tr('Your YouTube, in Otium')}</Text>
        <Text style={[type.body, { color: look.muted, textAlign: 'center' }]}>{tr('Your subscriptions and playlists are here once you sign in. Watching and saving also work without an account.')}</Text>
      </View>
      <View style={{ width: '100%', maxWidth: 420, gap: 4 }}>
        <Tap label={tr('Continue with Google')} disabled={isBusy} onPress={() => void start()} style={{ height: 52, borderRadius: 26, alignItems: 'center', justifyContent: 'center', backgroundColor: look.accent }}>
          <Text style={[type.body, { fontWeight: '600', color: look.onAccent }]}>{isBusy ? tr('Waiting for Google…') : tr('Continue with Google')}</Text>
        </Tap>
        <Tap label={tr('Not now')} onPress={skipSignIn} style={{ height: 48, alignItems: 'center', justifyContent: 'center' }}><Text style={[type.body, { color: look.ink }]}>{tr('Not now')}</Text></Tap>
      </View>
    </Animated.View>
  );
}
