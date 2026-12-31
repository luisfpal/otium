import { GlassView } from 'expo-glass-effect';
import { Image } from 'expo-image';
import { SymbolView, type SFSymbol } from 'expo-symbols';
import { type ReactNode, useState } from 'react';
import { ActionSheetIOS, Modal, Platform, Pressable, type StyleProp, Text, type TextStyle, View, type ViewStyle, useColorScheme } from 'react-native';
import { SafeAreaProvider, useSafeAreaInsets } from 'react-native-safe-area-context';
import { tr } from './tongue';

/** Every measure and colour in the app. The colours are warm paper, ink and clay. */
const light = { accent: '#94441F', onAccent: '#FFFFFF', paper: '#FAF8F4', ink: '#171513', muted: '#615B52', fill: '#E6E0D5' };
const dark: typeof light = { accent: '#E5A076', onAccent: '#2A1408', paper: '#121110', ink: '#EEE9DF', muted: '#A69F93', fill: '#2B2926' };
export const film = { ink: '#FFFFFF', faint: 'rgba(255,255,255,.62)', fill: 'rgba(255,255,255,.16)', shade: 'rgba(0,0,0,.5)', accent: dark.accent };
export const space = { gap: 12, edge: 16, corner: 8, big: 16, touch: 44, wide: 744, sidebar: 280 };
export const useLook = () => (useColorScheme() === 'dark' ? dark : light);
export const type = {
  large: { fontSize: 34, lineHeight: 41, fontWeight: '700' }, headline: { fontSize: 20, lineHeight: 25, fontWeight: '600' }, body: { fontSize: 17, lineHeight: 22 },
  title: { fontSize: 16, lineHeight: 21, fontWeight: '500' }, detail: { fontSize: 13, lineHeight: 18, fontVariant: ['tabular-nums'] }, badge: { fontSize: 11, lineHeight: 13, fontWeight: '500', fontVariant: ['tabular-nums'] },
  heading: { fontSize: 15, lineHeight: 20, fontWeight: '600' },
} satisfies Record<string, TextStyle>;

export const clock = (seconds: number) => {
  const all = Math.max(0, Math.floor(seconds)), h = Math.floor(all / 3600), two = (n: number) => String(n).padStart(2, '0');
  return h ? `${h}:${two(Math.floor(all / 60) % 60)}:${two(all % 60)}` : `${Math.floor(all / 60)}:${two(all % 60)}`;
};

export function Icon({ name, size = 20, color, weight = 'regular' }: { name: SFSymbol; size?: number; color?: string; weight?: 'regular' | 'medium' | 'semibold' }) {
  const look = useLook();
  return <SymbolView name={name} size={size} tintColor={color ?? look.ink} weight={weight} resizeMode="scaleAspectFit" />;
}

export function Tap({ children, onPress, onLongPress, label, disabled, selected, style, hitSlop }: { children: ReactNode; onPress?: () => void; onLongPress?: () => void; label?: string; disabled?: boolean; selected?: boolean; style?: StyleProp<ViewStyle>; hitSlop?: number }) {
  return (
    <Pressable onPress={onPress} onLongPress={onLongPress} disabled={disabled} hitSlop={hitSlop} accessibilityRole="button" accessibilityLabel={label} accessibilityState={{ disabled, selected }}
      style={({ pressed }) => [style, { opacity: disabled ? 0.3 : pressed ? 0.6 : 1 }]}>{children}</Pressable>
  );
}
export const IconButton = ({ name, icon, onPress, size = 20, color, disabled }: { name: string; icon: SFSymbol; onPress: () => void; size?: number; color?: string; disabled?: boolean }) => (
  <Tap label={name} onPress={onPress} disabled={disabled} style={{ width: space.touch, height: space.touch, alignItems: 'center', justifyContent: 'center' }}><Icon name={icon} size={size} color={color} weight="medium" /></Tap>
);
export function Capsule({ children, onPress, isMain, label }: { children: string; onPress: () => void; isMain?: boolean; label?: string }) {
  const look = useLook();
  return (
    <Tap onPress={onPress} label={label ?? children} style={{ height: space.touch, borderRadius: 22, paddingHorizontal: 18, justifyContent: 'center', backgroundColor: isMain ? look.accent : look.fill }}>
      <Text style={[type.title, { fontWeight: '600', fontVariant: ['tabular-nums'], color: isMain ? look.onAccent : look.ink }]}>{children}</Text>
    </Tap>
  );
}
export function Glass({ children, style }: { children: ReactNode; style?: StyleProp<ViewStyle> }) {
  return <GlassView glassEffectStyle="regular" style={style}>{children}</GlassView>;
}

export function Cover({ link, kind, style, children }: { link?: string; kind: 'video' | 'audio'; style?: StyleProp<ViewStyle>; children?: ReactNode }) {
  const look = useLook(), [isMissing, setMissing] = useState(false);
  return (
    <View style={[{ backgroundColor: look.fill, borderRadius: space.corner, borderCurve: 'continuous', overflow: 'hidden', alignItems: 'center', justifyContent: 'center', aspectRatio: 16 / 9 }, style]}>
      {link && !isMissing ? <Image source={link} onError={() => setMissing(true)} cachePolicy="disk" contentFit="cover" style={{ position: 'absolute', inset: 0 }} /> : <Icon name={kind === 'audio' ? 'music.note' : 'film'} color={look.muted} size={22} />}
      {children}
    </View>
  );
}

export function Sheet({ isOpen, onClose, children }: { isOpen: boolean; onClose: () => void; children: ReactNode }) {
  const look = useLook();
  return (
    <Modal visible={isOpen} animationType="slide" presentationStyle={Platform.OS === 'ios' && Platform.isPad ? 'formSheet' : 'pageSheet'} onRequestClose={onClose} allowSwipeDismissal>
      <SafeAreaProvider><View style={{ flex: 1, backgroundColor: look.paper }}>{children}</View></SafeAreaProvider>
    </Modal>
  );
}
export function SheetTitle({ children, onClose, more }: { children: string; onClose: () => void; more?: ReactNode }) {
  const look = useLook();
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', paddingLeft: space.edge, paddingRight: 6, paddingVertical: 8 }}>
      <Text accessibilityRole="header" numberOfLines={1} style={[type.headline, { color: look.ink, flex: 1, fontVariant: ['tabular-nums'] }]}>{children}</Text>
      {more}<IconButton name={tr('Close')} icon="xmark" size={17} onPress={onClose} />
    </View>
  );
}
export const useEdges = useSafeAreaInsets;

export type Choice = { name: string; do: () => void; isLoss?: boolean };
/** The system's own menu of choices. */
export function ask(choices: Choice[], title?: string) {
  if (Platform.OS !== 'ios') return;
  const loss = choices.findIndex(one => one.isLoss);
  ActionSheetIOS.showActionSheetWithOptions({ title, options: [...choices.map(one => one.name), tr('Cancel')], cancelButtonIndex: choices.length, destructiveButtonIndex: loss < 0 ? undefined : loss }, at => choices[at]?.do());
}
