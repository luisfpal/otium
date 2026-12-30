import { useMemo, useState } from 'react';
import { Alert, FlatList, ScrollView, Share, Text, TextInput, View } from 'react-native';
import * as Sharing from 'expo-sharing';
import { formats, format } from './engine';
import { Capsule, Cover, Icon, IconButton, Tap, ask, clock, space, type, useEdges, useLook } from './look';
import { forget, play, show as showPlayer, usePlayer } from './player';
import { type Item, type Playlist, addFiles, addPlaylist, again, choose, coverOf, fileOf, put, remove, removePlaylist, rename, renamePlaylist, takeOut, useStore } from './store';

const shows = ['All', 'Songs', 'Videos'] as const, orders = ['Newest', 'Title', 'Channel'] as const;
const drop = (ids: string[]) => { forget(ids); remove(ids); };

export function Library({ list, openList, openAdd, isWide, below }: { list: Playlist | null; openList: (id: string | null) => void; openAdd: () => void; isWide: boolean; below: number }) {
  const look = useLook(), edges = useEdges(), store = useStore(), { now, isPlaying } = usePlayer();
  const [search, setSearch] = useState(''), [show, setShow] = useState<(typeof shows)[number]>('All'), [order, setOrder] = useState<(typeof orders)[number]>('Newest');
  const all = useMemo(() => (list ? list.items.map(id => store.items.find(one => one.id === id)) : store.items).filter(one => one && one.state !== 'ready') as Item[], [list, store.items]);
  const shown = useMemo(() => {
    const words = search.trim().toLowerCase();
    const some = all.filter(one => (show === 'All' || (show === 'Songs') === (one.kind === 'audio')) && (!words || `${one.title ?? ''} ${one.channel ?? ''}`.toLowerCase().includes(words)));
    if (list || order === 'Newest') return some;
    const by = (one: Item) => (order === 'Title' ? one.title ?? '' : `${one.channel ?? '\uffff'} ${one.title ?? ''}`);
    return [...some].sort((a, b) => by(a).localeCompare(by(b), undefined, { numeric: true, sensitivity: 'base' }));
  }, [all, list, order, search, show]);
  const saved = shown.filter(one => one.state === 'saved');

  const menu = (one: Item) => ask([
    ...(one.state === 'saved' ? [
      { name: 'Add to a playlist', do: () => ask([...store.playlists.map(some => ({ name: some.name, do: () => put([one.id], some.id) })), { name: 'New playlist', do: () => Alert.prompt('New playlist', undefined, name => addPlaylist(name, [one.id])) }]) },
      { name: 'Rename', do: () => Alert.prompt('Rename', undefined, name => rename(one.id, name), 'plain-text', one.title) },
      ...(one.link ? [{ name: 'Share the link', do: () => void Share.share({ url: one.link! }) }] : []),
      { name: 'Share the file', do: () => void Sharing.shareAsync(fileOf(one).uri) },
    ] : []),
    list ? { name: 'Take out of this playlist', do: () => takeOut(one.id, list.id), isLoss: true } : { name: one.state === 'saved' ? 'Delete' : 'Stop', do: () => drop([one.id]), isLoss: true },
  ], one.title);

  const changes = (one: Playlist) => [
    { name: 'Rename playlist', do: () => Alert.prompt('Rename playlist', undefined, name => renamePlaylist(one.id, name), 'plain-text', one.name) },
    { name: 'Delete playlist', do: () => { openList(null); removePlaylist(one.id); }, isLoss: true },
  ];
  const more = () => ask([
    ...shows.filter(one => one !== show).map(one => ({ name: one === 'All' ? 'Show songs and videos' : `Show only ${one.toLowerCase()}`, do: () => setShow(one) })),
    ...(list ? changes(list) : orders.filter(one => one !== order).map(one => ({ name: `Sort by ${one.toLowerCase()}`, do: () => setOrder(one) }))),
  ]);

  const act = (one: Item) => { if (one.state === 'failed') again(one.id); else if (one.state === 'saved') { if (now?.id === one.id) showPlayer(); else play(one, shown); } };

  return (
    <View style={{ flex: 1 }}>
      <FlatList
        data={shown} keyExtractor={one => one.id} keyboardDismissMode="on-drag" keyboardShouldPersistTaps="handled"
        contentContainerStyle={{ paddingTop: edges.top + 4, paddingBottom: below, flexGrow: 1 }}
        ListHeaderComponent={
          <View style={{ paddingHorizontal: space.edge }}>
            <View style={{ flexDirection: 'row', justifyContent: 'flex-end', marginRight: -8, height: space.touch }}>
              {list && !isWide && <View style={{ flex: 1, marginLeft: -12 }}><IconButton name="Library" icon="chevron.left" onPress={() => openList(null)} /></View>}
              {saved.length > 1 && <IconButton name="Shuffle" icon="shuffle" onPress={() => play(saved[Math.floor(Math.random() * saved.length)], saved, true)} />}
              {all.length > 0 && <IconButton name="Show and sort" icon="line.3.horizontal.decrease" onPress={more} />}
              {!list && <IconButton name="Add" icon="plus" onPress={() => ask([{ name: 'YouTube links', do: openAdd }, { name: 'Files from this device', do: () => void addFiles() }, { name: 'New playlist', do: () => Alert.prompt('New playlist', undefined, name => addPlaylist(name)) }])} />}
            </View>
            <Text accessibilityRole="header" numberOfLines={2} style={[type.large, { color: look.ink }]}>{list?.name ?? 'Library'}</Text>
            {all.length > 7 && (
              <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8, height: 40, borderRadius: 20, paddingHorizontal: 12, marginTop: 10, backgroundColor: look.fill }}>
                <Icon name="magnifyingglass" size={16} color={look.muted} />
                <TextInput value={search} onChangeText={setSearch} placeholder="Search" placeholderTextColor={look.muted} clearButtonMode="while-editing" autoCorrect={false} returnKeyType="search" accessibilityLabel="Search" style={[{ flex: 1, height: 40, fontSize: 17, color: look.ink }]} />
              </View>
            )}
            {!list && !isWide && store.playlists.length > 0 && (
              <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ marginHorizontal: -space.edge, marginTop: 14 }} contentContainerStyle={{ paddingHorizontal: space.edge, gap: space.gap }}>
                {store.playlists.map(one => (
                  <Tap key={one.id} label={`Playlist ${one.name}`} onPress={() => openList(one.id)} onLongPress={() => ask(changes(one), one.name)} style={{ width: 150 }}>
                    <Cover kind="audio" link={coverOf(store.items.find(some => some.id === one.items[0])?.link)} />
                    <Text numberOfLines={1} style={[type.title, { color: look.ink, marginTop: 6 }]}>{one.name}</Text>
                    <Text style={[type.detail, { color: look.muted }]}>{one.items.length === 1 ? '1 item' : `${one.items.length} items`}</Text>
                  </Tap>
                ))}
              </ScrollView>
            )}
            <View style={{ height: 10 }} />
          </View>
        }
        ListEmptyComponent={
          <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', gap: space.edge, padding: 24, paddingBottom: 80 }}>
            <Text style={[type.headline, { color: look.ink, textAlign: 'center' }]}>{all.length ? 'Nothing like that here' : list ? 'Add items from the library' : 'Your songs and videos, offline'}</Text>
            {!list && !all.length && <Capsule isMain onPress={openAdd}>Add</Capsule>}
          </View>
        }
        renderItem={({ item: one }) => <Row one={one} progress={store.progress[one.id]} isNow={now?.id === one.id} isPlaying={isPlaying} onPress={() => act(one)} onMore={() => menu(one)} />}
      />
    </View>
  );
}

function Row({ one, progress, isNow, isPlaying, onPress, onMore }: { one: Item; progress?: number; isNow: boolean; isPlaying: boolean; onPress: () => void; onMore: () => void }) {
  const look = useLook();
  const under = one.state === 'failed' ? one.why : one.state === 'waiting' ? 'Waiting' : one.state === 'running' ? (!progress ? 'Starting' : progress >= 1 ? 'Finishing' : `${Math.floor(progress * 100)}%`) : one.channel;
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', paddingLeft: space.edge, paddingRight: 6 }}>
      <Tap onPress={onPress} onLongPress={onMore} label={`${one.title ?? 'YouTube video'}. ${under ?? ''}`} style={{ flex: 1, flexDirection: 'row', alignItems: 'center', gap: space.gap, paddingVertical: 8 }}>
        <Cover link={coverOf(one.link)} kind={one.kind} style={{ width: 112 }}>
          {one.state === 'saved' && one.seconds ? <View style={{ position: 'absolute', right: 4, bottom: 4, flexDirection: 'row', gap: 3, alignItems: 'center', backgroundColor: 'rgba(0,0,0,.7)', borderRadius: 4, paddingHorizontal: 5, paddingVertical: 2 }}>
            {one.kind === 'audio' && <Icon name="music.note" size={9} color="#fff" />}<Text style={[type.badge, { color: '#fff' }]}>{clock(one.seconds)}</Text>
          </View> : null}
          {one.state === 'running' && <View style={{ position: 'absolute', left: 0, right: 0, bottom: 0, height: 3, backgroundColor: 'rgba(0,0,0,.4)' }}><View style={{ height: 3, width: `${(progress ?? 0) * 100}%`, backgroundColor: look.accent }} /></View>}
          {one.state === 'saved' && !!one.position && !!one.seconds && <View style={{ position: 'absolute', left: 0, bottom: 0, height: 3, width: `${(one.position / one.seconds) * 100}%`, backgroundColor: look.accent }} />}
        </Cover>
        <View style={{ flex: 1, gap: 2 }}>
          <Text numberOfLines={2} style={[type.title, { color: isNow ? look.accent : look.ink }]}>{one.title ?? one.link}</Text>
          {!!under && <Text numberOfLines={2} style={[type.detail, { color: look.muted }]}>{under}</Text>}
        </View>
        {isNow && <Icon name={isPlaying ? 'waveform' : 'pause.fill'} size={16} color={look.accent} />}
        {one.state === 'failed' && <Icon name="arrow.clockwise" size={18} color={look.accent} />}
      </Tap>
      <IconButton name="More" icon="ellipsis" size={17} color={look.muted} onPress={onMore} />
    </View>
  );
}

export const askFormat = (id?: string) => ask(formats.map(one => ({ name: one.kind === 'audio' ? `Only sound, ${one.label}` : `Video, ${one.label}`, do: () => choose(one.id, id) })));
export const formatName = (id: string) => format(id).label;
