import { StatusBar } from 'expo-status-bar';
import { useEffect, useRef, useState } from 'react';
import { Text, View, useWindowDimensions } from 'react-native';
import { GestureHandlerRootView } from 'react-native-gesture-handler';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { AddSheet } from './src/AddSheet';
import { Library } from './src/Library';
import { Drawer, Sidebar, YouTubeMenu } from './src/Menu';
import { Notice } from './src/Notice';
import { MarkSheet } from './src/MarkSheet';
import { Settings } from './src/Settings';
import { MiniPlayer, PlayerView } from './src/PlayerView';
import { YouTube, type YouTubeHandle, home } from './src/YouTube';
import { Glass, Icon, Tap, space, type, useEdges, useLook } from './src/look';
import { lookAt, page as marksPage } from './src/marks';
import { setOpen, touch, usePlayer } from './src/player';
import { fill, useStore } from './src/store';
import { tr } from './src/tongue';

export default function App() {
  return <GestureHandlerRootView style={{ flex: 1 }}><SafeAreaProvider><Root /></SafeAreaProvider></GestureHandlerRootView>;
}

function Root() {
  const look = useLook(), edges = useEdges(), store = useStore(), { now, isOpen } = usePlayer(), isWide = useWindowDimensions().width >= space.wide, page = useRef<YouTubeHandle | null>(null);
  const [place, setPlace] = useState<'library' | 'youtube'>('library'), [list, setList] = useState<string | null>(null), [isAdding, setAdding] = useState(false), [showsMenu, setShowsMenu] = useState(false), [showsSettings, setShowsSettings] = useState(false);
  useEffect(fill, []);
  // YouTube is loaded when he first goes there, not while the library opens.
  const [first, setFirst] = useState<string | null>(null), start = (at: string) => { setFirst(at); };
  useEffect(() => { marksPage.open = () => setFirst(at => at ?? home); }, []);
  // Asked also with the player closed: what comes next can depend on it.
  const link = now?.id ? undefined : now?.link;
  useEffect(() => lookAt(link), [link, store.isIn]);
  const early: YouTubeHandle = { show: start, home: () => start(home) };
  const go = (to: 'library' | 'youtube') => { setPlace(to); if (to === 'youtube') setFirst(at => at ?? home); };
  const visit = (link: string) => { setOpen(false); go('youtube'); (page.current ?? early).show(link); };
  const tabs = isWide ? 0 : 62, below = edges.bottom + tabs + (now ? 72 : 0) + 12, menu = { page: { get current() { return page.current ?? early; } } };
  return (
    <View onStartShouldSetResponderCapture={() => { touch(); return false; }} style={{ flex: 1, flexDirection: 'row', backgroundColor: look.paper }}>
      <StatusBar style="auto" hidden={!store.habits.showsClock} />
      {isWide && <Sidebar place={place} list={list} playlists={store.playlists} go={(to, one) => { go(to); setList(one ?? null); }} openSettings={() => setShowsSettings(true)}><YouTubeMenu {...menu} onChoose={() => setPlace('youtube')} /></Sidebar>}
      <View style={{ flex: 1 }}>
        {/* Both stay alive: the page keeps its place while he is in the library. */}
        <View style={{ flex: 1, display: place === 'library' ? 'flex' : 'none' }}><Library list={store.playlists.find(one => one.id === list) ?? null} openList={setList} openAdd={() => setAdding(true)} openSettings={() => setShowsSettings(true)} isWide={isWide} below={below} /></View>
        <View style={{ flex: 1, display: place === 'youtube' ? 'flex' : 'none' }}>{first && <YouTube ref={page} first={first} isWide={isWide} below={below} openMenu={() => setShowsMenu(true)} openAdd={() => setAdding(true)} />}</View>
        <View pointerEvents="box-none" style={{ position: 'absolute', left: 0, right: 0, bottom: Math.max(edges.bottom - 6, 10), alignItems: 'center', gap: 8, paddingHorizontal: space.edge }}>
          <View style={{ width: '100%', maxWidth: 560 }}><MiniPlayer /></View>
          {!isWide && (
            <Glass style={{ flexDirection: 'row', borderRadius: 31, padding: 4, overflow: 'hidden' }}>
              {([['library', tr('Library'), 'rectangle.stack.fill'], ['youtube', 'YouTube', 'play.rectangle.fill']] as const).map(([to, name, icon]) => (
                <Tap key={to} label={name} selected={place === to} onPress={() => { if (place === to && to === 'library') setList(null); if (place === to && to === 'youtube') page.current?.home(); go(to); }}
                  style={{ width: 104, height: 54, borderRadius: 27, alignItems: 'center', justifyContent: 'center', gap: 2, backgroundColor: place === to ? look.fill : undefined }}>
                  <Icon name={icon} size={22} color={place === to ? look.accent : look.ink} /><Text style={[type.badge, { color: place === to ? look.accent : look.ink }]}>{name}</Text>
                </Tap>
              ))}
            </Glass>
          )}
        </View>
      </View>
      <Drawer isOpen={showsMenu} onClose={() => setShowsMenu(false)}><YouTubeMenu {...menu} hasHome onChoose={() => setShowsMenu(false)} /></Drawer>
      <PlayerView visit={visit} />
      <MarkSheet />
      <AddSheet isOpen={isAdding} onClose={() => setAdding(false)} />
      <Settings isOpen={showsSettings} onClose={() => setShowsSettings(false)} />
      <Notice {...(isOpen ? { top: edges.top + 8 } : { bottom: below })} />
    </View>
  );
}
