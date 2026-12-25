import { Text, View } from 'react-native';
import Animated, { FadeIn, FadeOut } from 'react-native-reanimated';
import { type, useLook } from './look';
import { useStore } from './store';

/** A short word at the top. A sheet covers the screen under it, so every sheet that can cause one shows its own. */
export function Notice({ top }: { top: number }) {
  const look = useLook(), { notice } = useStore();
  if (!notice) return null;
  return (
    <Animated.View entering={FadeIn} exiting={FadeOut} pointerEvents="none" accessibilityLiveRegion="polite" style={{ position: 'absolute', top, left: 24, right: 24, alignItems: 'center' }}>
      <View style={{ backgroundColor: look.ink, borderRadius: 20, paddingHorizontal: 16, paddingVertical: 10 }}><Text style={[type.title, { color: look.paper, textAlign: 'center' }]}>{notice}</Text></View>
    </Animated.View>
  );
}
