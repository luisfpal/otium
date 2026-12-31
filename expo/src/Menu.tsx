import { Image } from 'expo-image';
import type { SFSymbol } from 'expo-symbols';
import { type ReactNode, type RefObject, useState } from 'react';
import { ScrollView, Text, View } from 'react-native';
import Animated, { FadeIn, FadeOut, SlideInLeft, SlideOutLeft } from 'react-native-reanimated';
import { signIn, signOut } from './account';
import { Icon, Tap, ask, space, type, useEdges, useLook } from './look';
import { followChannel } from './marks';
import { type Playlist, useStore } from './store';
import type { YouTubeHandle } from './YouTube';
import { NewVersion } from './NewVersion';
import { tr } from './tongue';

const places: [string, SFSymbol, string][] = [
  ['Subscriptions', 'rectangle.stack.person.crop', 'feed/subscriptions'], ['Playlists', 'list.and.film', 'feed/playlists'], ['Watch later', 'clock', 'playlist?list=WL'],
  ['Liked videos', 'hand.thumbsup', 'playlist?list=LL'], ['History', 'clock.arrow.circlepath', 'feed/history'],
];

function Line({ name, icon, onPress, onHold, isHere }: { name: string; icon: ReactNode; onPress: () => void; onHold?: () => void; isHere?: boolean }) {
  const look = useLook();
  return (
    <Tap label={name} selected={isHere} onPress={onPress} onLongPress={onHold} style={{ height: space.touch, flexDirection: 'row', alignItems: 'center', gap: 14, paddingHorizontal: 12, borderRadius: 12, borderCurve: 'continuous', backgroundColor: isHere ? look.fill : undefined }}>
      <View style={{ width: 26, height: 26, alignItems: 'center', justifyContent: 'center' }}>{icon}</View>
      <Text numberOfLines={1} style={[type.body, { color: look.ink, flex: 1 }]}>{name}</Text>
    </Tap>
  );
}

/** His places on YouTube and the channels he follows. */
export function YouTubeMenu({ page, onChoose, hasHome }: { page: RefObject<YouTubeHandle | null>; onChoose: () => void; hasHome?: boolean }) {
  const look = useLook(), { channels, isIn } = useStore(), [isShown, setShown] = useState(true);
  const symbol = (name: SFSymbol) => <Icon name={name} size={21} color={look.accent} />, go = (what: () => void) => () => { what(); onChoose(); };
  const heading = [type.heading, { color: look.muted, paddingHorizontal: 12, paddingTop: 20, paddingBottom: 6 }];
  return (
    <>
      {hasHome && <Line name={tr('Home')} icon={symbol('house')} onPress={go(() => page.current?.home())} />}
      {isIn ? (
        <>
          {!hasHome && <Text accessibilityRole="header" style={heading}>{tr('Your YouTube')}</Text>}
          {places.map(([name, icon, to]) => <Line key={name} name={tr(name)} icon={symbol(icon)} onPress={go(() => page.current?.show(`https://www.youtube.com/${to}`))} />)}
          {channels.length > 0 && <Tap label={`${tr('Channels')}. ${isShown ? tr('Fold') : tr('Unfold')}`} onPress={() => setShown(!isShown)} style={{ flexDirection: 'row', alignItems: 'flex-end' }}><Text style={heading}>{tr('Channels')}</Text><View style={{ paddingBottom: 9, marginLeft: -6 }}><Icon name={isShown ? 'chevron.down' : 'chevron.right'} size={11} color={look.muted} weight="semibold" /></View></Tap>}
          {isShown && channels.map(one => <Line key={one.link} name={one.title} onPress={go(() => page.current?.show(`${one.link}/videos`))} onHold={() => ask([{ name: tr('Unsubscribe'), do: () => followChannel(one, false), isLoss: true }], one.title)} icon={<Image source={one.picture} cachePolicy="disk" style={{ width: 26, height: 26, borderRadius: 13, backgroundColor: look.fill }} />} />)}
          <View style={{ height: space.gap }} /><Line name={tr('Sign out')} icon={symbol('rectangle.portrait.and.arrow.right')} onPress={go(() => { signOut(); page.current?.home(); })} />
        </>
      ) : <Line name={tr('Sign in to YouTube')} icon={symbol('person.crop.circle')} onPress={go(() => { page.current?.home(); void signIn(); })} />}
    </>
  );
}

/** A panel from the left edge, for screens with no room for a sidebar. */
export function Drawer({ isOpen, onClose, children }: { isOpen: boolean; onClose: () => void; children: ReactNode }) {
  const look = useLook(), edges = useEdges();
  if (!isOpen) return null;
  return (
    <View style={{ position: 'absolute', inset: 0 }} accessibilityViewIsModal onAccessibilityEscape={onClose}>
      <Animated.View entering={FadeIn.duration(180)} exiting={FadeOut.duration(180)} style={{ position: 'absolute', inset: 0, backgroundColor: 'rgba(0,0,0,.35)' }}><Tap label={tr('Close the menu')} onPress={onClose} style={{ flex: 1 }}>{null}</Tap></Animated.View>
      <Animated.View entering={SlideInLeft.springify().duration(350).dampingRatio(1)} exiting={SlideOutLeft.duration(200)} style={{ width: 300, height: '100%', backgroundColor: look.paper }}>
        <ScrollView contentContainerStyle={{ paddingTop: edges.top + 8, paddingBottom: edges.bottom + 16, paddingHorizontal: 12 }}>{children}</ScrollView>
      </Animated.View>
    </View>
  );
}

export function Sidebar({ place, list, playlists, go, openSettings, children }: { place: 'library' | 'youtube'; list: string | null; playlists: Playlist[]; go: (place: 'library' | 'youtube', list?: string) => void; openSettings: () => void; children: ReactNode }) {
  const look = useLook(), edges = useEdges(), symbol = (name: SFSymbol) => <Icon name={name} size={21} color={look.accent} />;
  return (
    <View style={{ width: space.sidebar, borderRightWidth: 0.5, borderColor: look.fill }}>
      <ScrollView style={{ flex: 1 }} contentContainerStyle={{ paddingTop: edges.top + 12, paddingBottom: 12, paddingHorizontal: 12 }}>
      <Line name={tr('Library')} icon={symbol('rectangle.stack')} isHere={place === 'library' && !list} onPress={() => go('library')} />
      <Line name="YouTube" icon={symbol('play.rectangle')} isHere={place === 'youtube'} onPress={() => go('youtube')} />
      {playlists.length > 0 && <Text accessibilityRole="header" style={[type.heading, { color: look.muted, paddingHorizontal: 12, paddingTop: 20, paddingBottom: 6 }]}>{tr('Playlists')}</Text>}
      {playlists.map(one => <Line key={one.id} name={one.name} icon={symbol('music.note.list')} isHere={place === 'library' && list === one.id} onPress={() => go('library', one.id)} />)}
      {children}
      </ScrollView>
      <View style={{ paddingHorizontal: 12, paddingTop: 8, paddingBottom: edges.bottom + 12 }}><NewVersion /><Line name={tr('Settings')} icon={symbol('gearshape')} onPress={openSettings} /></View>
    </View>
  );
}
