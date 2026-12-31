import { Text, View } from 'react-native';
import Animated, { FadeIn, FadeOut } from 'react-native-reanimated';
import { Tap, space, type, useLook } from './look';
import { useStore } from './store';
import { tr } from './tongue';

/** A short word at the top. A sheet covers the screen under it, so every sheet that can cause one shows its own. */
export function Notice({ top, bottom }: { top?: number; bottom?: number }) {
  const look = useLook(), { notice, undo } = useStore();
  if (!notice) return null;
  return (
    <Animated.View entering={FadeIn} exiting={FadeOut} pointerEvents={undo ? 'box-none' : 'none'} accessibilityLiveRegion="polite" style={{ position: 'absolute', top, bottom, left: 24, right: 24, alignItems: 'center' }}>
      <View style={{ backgroundColor: look.ink, borderRadius: 22, paddingLeft: 16, paddingRight: undo ? 4 : 16, flexDirection: 'row', alignItems: 'center', maxWidth: 560 }}>
        <Text numberOfLines={3} style={[type.title, { color: look.paper, flexShrink: 1, paddingVertical: 10, textAlign: undo ? 'left' : 'center' }]}>{notice}</Text>
        {undo && <Tap label={tr('Undo')} onPress={undo} style={{ height: space.touch, justifyContent: 'center', paddingHorizontal: 14 }}><Text style={[type.title, { fontWeight: '700', color: look.paper, textDecorationLine: 'underline' }]}>{tr('Undo')}</Text></Tap>}
      </View>
    </Animated.View>
  );
}
