import { useEffect, useMemo, useState } from 'react';
import { Alert, FlatList, ScrollView, Share, Text, TextInput, View } from 'react-native';
import * as Sharing from 'expo-sharing';
import { formats, format } from './engine';
import { Capsule, Cover, Glass, Icon, IconButton, Tap, ask, clock, space, type, useEdges, useLook } from './look';
import { forget, play, playNext, show as showPlayer, usePlayer } from './player';
import { type Item, type Playlist, addFiles, addPlaylist, again, choose, coverOf, discard, fileOf, move, now as library, orders, put, remember, remove, removePlaylist, rename, renamePlaylist, shows, takeOut, useStore } from './store';
import { NewVersion } from './NewVersion';
import { tr } from './tongue';

/** Out of the library, with its file. It stops playing too. */
export function drop(some: Item[]) {
  const gone = some.map(one => one.id); forget(gone);
  if (some.every(one => one.state !== 'saved')) remove(gone); else discard(gone);
}

/** Asks which of his playlists they go into. */
export const intoPlaylist = (ids: string[], from?: string) => ask([
  ...library().playlists.filter(one => one.id !== from).map(one => ({ name: one.name, do: () => put(ids, one.id) })),
  { name: tr('New playlist'), do: () => Alert.prompt(tr('New playlist'), undefined, name => addPlaylist(name, ids)) },
], tr('Add to a playlist'));
export const sharing = (one: Item) => [
  ...(one.link ? [{ name: tr('Share the link'), do: () => void Share.share({ url: one.link! }) }] : []),
  { name: tr('Share the file'), do: () => void Sharing.shareAsync(fileOf(one).uri) },
];

export function Library({ list, openList, openAdd, openSettings, isWide, below }: { list: Playlist | null; openList: (id: string | null) => void; openAdd: () => void; openSettings: () => void; isWide: boolean; below: number }) {
  const look = useLook(), edges = useEdges(), store = useStore(), { now, isPlaying } = usePlayer();
  const [search, setSearch] = useState(''), [picked, setPicked] = useState<string[]>([]);
  const all = useMemo(() => (list ? list.items.map(id => store.items.find(one => one.id === id)) : store.items).filter(one => one && one.state !== 'ready') as Item[], [list, store.items]);
  // With only songs, or only videos, there is nothing to choose.
  const isMixed = all.some(one => one.kind === 'audio') && all.some(one => one.kind === 'video'), show = (isMixed && store.habits.show) || 'All', order = store.habits.order ?? 'Newest';
  const shown = useMemo(() => {
    const words = search.trim().toLowerCase();
    const some = all.filter(one => (show === 'All' || (show === 'Songs') === (one.kind === 'audio')) && (!words || `${one.title ?? ''} ${one.channel ?? ''}`.toLowerCase().includes(words)));
    if (list || order === 'Newest') return some;
    const by = (one: Item) => (order === 'Title' ? one.title ?? '' : `${one.channel ?? '\uffff'} ${one.title ?? ''}`);
    return [...some].sort((a, b) => by(a).localeCompare(by(b), undefined, { numeric: true, sensitivity: 'base' }));
  }, [all, list, order, search, show]);
  const saved = shown.filter(one => one.state === 'saved'), byChannel = !list && order === 'Channel';
  // Held rows. While there are some, a tap picks and the bar at the top says what can be done with them.
  const chosen = shown.filter(one => picked.includes(one.id)), ids = chosen.map(one => one.id), done = () => setPicked([]);
  const pick = (id: string) => setPicked(ids.includes(id) ? ids.filter(other => other !== id) : [...ids, id]);
  useEffect(done, [list?.id]);

  const menu = (one: Item) => ask([
    ...(one.state === 'saved' ? [
      { name: tr('Play next'), do: () => playNext([one]) },
      { name: tr('Add to a playlist'), do: () => intoPlaylist([one.id], list?.id) },
      ...(list && list.items[0] !== one.id ? [{ name: tr('Move up'), do: () => move(one.id, list.id, -1) }] : []),
      ...(list && list.items.at(-1) !== one.id ? [{ name: tr('Move down'), do: () => move(one.id, list.id, 1) }] : []),
      { name: tr('Rename'), do: () => Alert.prompt(tr('Rename'), undefined, name => rename(one.id, name), 'plain-text', one.title) },
      ...sharing(one),
    ] : []),
    list ? { name: tr('Take out of this playlist'), do: () => takeOut([one.id], list.id), isLoss: true } : { name: one.state === 'saved' ? tr('Delete') : tr('Stop'), do: () => drop([one]), isLoss: true },
  ], one.title);

  const changes = (one: Playlist) => [
    { name: tr('Rename playlist'), do: () => Alert.prompt(tr('Rename playlist'), undefined, name => renamePlaylist(one.id, name), 'plain-text', one.name) },
    { name: tr('Delete playlist'), do: () => { openList(null); removePlaylist(one.id); }, isLoss: true },
  ];
  const more = () => ask(list ? changes(list) : orders.map(one => ({ name: one === order ? `✓ ${tr(one)}` : tr(one), do: () => remember({ order: one }) })), list?.name ?? tr('Order'));

  const act = (one: Item) => { if (ids.length) pick(one.id); else if (one.state === 'failed') again(one.id); else if (one.state === 'saved') { if (now?.id === one.id) showPlayer(); else play(one, shown); } };

  return (
    <View style={{ flex: 1 }}>
      <FlatList
        data={shown} keyExtractor={one => one.id} keyboardDismissMode="on-drag" keyboardShouldPersistTaps="handled"
        contentContainerStyle={{ paddingTop: edges.top + 4, paddingBottom: below, flexGrow: 1 }}
        ListHeaderComponent={
          <View style={{ paddingHorizontal: space.edge }}>
            <View style={{ flexDirection: 'row', justifyContent: 'flex-end', marginRight: -8, height: space.touch, opacity: ids.length ? 0 : 1 }}>
              {list && !isWide && <View style={{ flex: 1, marginLeft: -12 }}><IconButton name={tr('Library')} icon="chevron.left" onPress={() => openList(null)} /></View>}
              {saved.length > 1 && <IconButton name={tr('Shuffle')} icon="shuffle" onPress={() => play(saved[Math.floor(Math.random() * saved.length)], saved, true)} />}
              {all.length > 0 && <IconButton name={list ? tr('Playlist') : tr('Order')} icon={list ? 'ellipsis' : 'line.3.horizontal.decrease'} onPress={more} />}
              {!list && <IconButton name={tr('Add')} icon="plus" onPress={() => ask([{ name: tr('YouTube links'), do: openAdd }, { name: tr('Files from this device'), do: () => void addFiles() }, { name: tr('New playlist'), do: () => Alert.prompt(tr('New playlist'), undefined, name => addPlaylist(name)) }])} />}
              {!list && !isWide && <IconButton name={tr('Settings')} icon="gearshape" onPress={openSettings} />}
            </View>
            <Text accessibilityRole="header" numberOfLines={2} style={[type.large, { color: look.ink }]}>{list?.name ?? tr('Library')}</Text>
            {!list && !isWide && <NewVersion />}
            {all.length > 7 && (
              <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8, height: 40, borderRadius: 20, paddingHorizontal: 12, marginTop: 10, backgroundColor: look.fill }}>
                <Icon name="magnifyingglass" size={16} color={look.muted} />
                <TextInput value={search} onChangeText={setSearch} placeholder={tr('Search')} placeholderTextColor={look.muted} clearButtonMode="while-editing" autoCorrect={false} returnKeyType="search" accessibilityLabel={tr('Search')} style={[{ flex: 1, height: 40, fontSize: 17, color: look.ink }]} />
              </View>
            )}
            {!list && !isWide && store.playlists.length > 0 && (
              <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ marginHorizontal: -space.edge, marginTop: 14 }} contentContainerStyle={{ paddingHorizontal: space.edge, gap: space.gap }}>
                {store.playlists.map(one => (
                  <Tap key={one.id} label={`${tr('Playlist')} ${one.name}`} onPress={() => openList(one.id)} onLongPress={() => ask(changes(one), one.name)} style={{ width: 150 }}>
                    <Cover kind="audio" link={coverOf(store.items.find(some => some.id === one.items[0])?.link)} />
                    <Text numberOfLines={1} style={[type.title, { color: look.ink, marginTop: 6 }]}>{one.name}</Text>
                    <Text style={[type.detail, { color: look.muted }]}>{one.items.length === 1 ? tr('1 item') : tr('{} items', one.items.length)}</Text>
                  </Tap>
                ))}
              </ScrollView>
            )}
            {isMixed && (
              <View accessibilityRole="tablist" style={{ flexDirection: 'row', gap: 8, marginTop: 10 }}>
                {shows.map(one => (
                  <Tap key={one} label={tr(one)} selected={one === show} onPress={() => remember({ show: one })} style={{ height: space.touch, justifyContent: 'center' }}>
                    <View style={{ borderRadius: 16, paddingHorizontal: 16, paddingVertical: 7, backgroundColor: one === show ? look.accent : look.fill }}><Text style={[type.detail, { fontWeight: '600', color: one === show ? look.onAccent : look.ink }]}>{tr(one)}</Text></View>
                  </Tap>
                ))}
              </View>
            )}
            <View style={{ height: 6 }} />
          </View>
        }
        ListEmptyComponent={
          <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', gap: space.edge, padding: 24, paddingBottom: 80 }}>
            <Text style={[type.headline, { color: look.ink, textAlign: 'center' }]}>{all.length ? tr('Nothing like that here') : list ? tr('Add items from the library') : tr('Your songs and videos, offline')}</Text>
            {!list && !all.length && <Capsule isMain onPress={openAdd}>{tr('Add')}</Capsule>}
          </View>
        }
        renderItem={({ item: one, index }) => <>
          {byChannel && (!index || shown[index - 1].channel !== one.channel) && <Text accessibilityRole="header" numberOfLines={1} style={[type.headline, { color: look.ink, paddingHorizontal: space.edge, paddingTop: 18, paddingBottom: 4 }]}>{one.channel ?? tr('Others')}</Text>}
          <Row one={one} namesChannel={!byChannel} isPicked={ids.length ? ids.includes(one.id) : null} onHold={() => pick(one.id)} progress={store.progress[one.id]} isNow={now?.id === one.id} isPlaying={isPlaying} onPress={() => act(one)} onMore={() => menu(one)} />
        </>}
      />
      {ids.length > 0 && (
        <Glass style={{ position: 'absolute', top: edges.top, left: 12, right: 12, height: 52, borderRadius: 26, overflow: 'hidden' }}>
          <View style={{ flex: 1, flexDirection: 'row', alignItems: 'center', paddingHorizontal: 4 }}>
            <IconButton name={tr('Stop picking')} icon="xmark" size={17} onPress={done} />
            <Text style={[type.headline, { color: look.ink, flex: 1, fontVariant: ['tabular-nums'] }]}>{ids.length}</Text>
            <IconButton name={tr('Play next')} icon="text.line.first.and.arrowtriangle.forward" onPress={() => { playNext(chosen); done(); }} />
            <IconButton name={tr('Add to a playlist')} icon="text.badge.plus" onPress={() => { intoPlaylist(ids, list?.id); done(); }} />
            {list ? <IconButton name={tr('Take out of this playlist')} icon="minus.circle" onPress={() => { takeOut(ids, list.id); done(); }} /> : <IconButton name={tr('Delete')} icon="trash" onPress={() => { drop(chosen); done(); }} />}
          </View>
        </Glass>
      )}
    </View>
  );
}

function Row({ one, progress, isNow, isPlaying, namesChannel, isPicked, onPress, onHold, onMore }: { one: Item; namesChannel: boolean; isPicked: boolean | null; onHold: () => void; progress?: number; isNow: boolean; isPlaying: boolean; onPress: () => void; onMore: () => void }) {
  const look = useLook();
  const under = one.state === 'failed' ? one.why && tr(one.why) : one.state === 'waiting' ? tr(one.why ?? 'Waiting') : one.state === 'running' ? (!progress ? tr('Starting') : progress >= 1 ? tr('Finishing') : `${Math.floor(progress * 100)}%`) : namesChannel ? one.channel : undefined;
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', backgroundColor: isPicked ? look.fill : undefined, paddingLeft: space.edge, paddingRight: 6 }}>
      <Tap onPress={onPress} onLongPress={onHold} selected={isPicked ?? undefined} label={`${one.title ?? tr('YouTube video')}. ${under ?? ''}`} style={{ flex: 1, flexDirection: 'row', alignItems: 'center', gap: space.gap, paddingVertical: 8 }}>
        <Cover link={coverOf(one.link)} kind={one.kind} style={{ width: 112 }}>
          {one.state === 'saved' && one.seconds ? <View style={{ position: 'absolute', right: 4, bottom: 4, flexDirection: 'row', gap: 3, alignItems: 'center', backgroundColor: 'rgba(0,0,0,.7)', borderRadius: 4, paddingHorizontal: 5, paddingVertical: 2 }}>
            {one.kind === 'audio' && <Icon name="music.note" size={9} color="#fff" />}<Text style={[type.badge, { color: '#fff' }]}>{clock(one.seconds)}</Text>
          </View> : null}
          {one.state === 'running' && <View style={{ position: 'absolute', left: 0, right: 0, bottom: 0, height: 3, backgroundColor: 'rgba(0,0,0,.4)' }}><View style={{ height: 3, width: `${(progress ?? 0) * 100}%`, backgroundColor: look.accent }} /></View>}
          {one.state === 'saved' && !!one.position && !!one.seconds && <View style={{ position: 'absolute', left: 0, bottom: 0, height: 3, width: `${(one.position / one.seconds) * 100}%`, backgroundColor: look.accent }} />}
          {isPicked && <View style={{ position: 'absolute', inset: 0, backgroundColor: look.accent, opacity: 0.9, alignItems: 'center', justifyContent: 'center' }}><Icon name="checkmark" size={24} weight="semibold" color={look.onAccent} /></View>}
        </Cover>
        <View style={{ flex: 1, gap: 2 }}>
          <Text numberOfLines={2} style={[type.title, { color: isNow ? look.accent : look.ink }]}>{one.title ?? one.link}</Text>
          {!!under && <Text numberOfLines={2} style={[type.detail, { color: look.muted }]}>{under}</Text>}
        </View>
        {isNow && <Icon name={isPlaying ? 'waveform' : 'pause.fill'} size={16} color={look.accent} />}
        {one.state === 'failed' && <Icon name="arrow.clockwise" size={18} color={look.accent} />}
      </Tap>
      {isPicked === null && <IconButton name={tr('More')} icon="ellipsis" size={17} color={look.muted} onPress={onMore} />}
    </View>
  );
}

export const askFormat = (id?: string) => ask(formats.map(one => ({ name: one.kind === 'audio' ? `${tr('Only sound')}, ${one.label}` : `${tr('Video')}, ${one.label}`, do: () => choose(one.id, id) })));
export const formatName = (id: string) => format(id).label;
