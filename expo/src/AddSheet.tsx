import { ClipboardPasteButton } from 'expo-clipboard';
import { ActivityIndicator, FlatList, Text, View } from 'react-native';
import { format } from './engine';
import { askFormat, formatName } from './Library';
import { Capsule, Cover, Icon, IconButton, Sheet, SheetTitle, Tap, space, type, useEdges, useLook } from './look';
import { Notice } from './Notice';
import { add, coverOf, endChoosing, readList, remove, saveReady, useStore } from './store';
import { tr } from './tongue';

/** Many links at once: paste, choose picture or sound, get them all. */
export function AddSheet({ isOpen, onClose }: { isOpen: boolean; onClose: () => void }) {
  const close = () => { endChoosing(); onClose(); };
  return <Sheet isOpen={isOpen} onClose={close}><Inside close={close} /></Sheet>;
}

function Inside({ close }: { close: () => void }) {
  const look = useLook(), edges = useEdges(), store = useStore();
  const ready = store.items.filter(one => one.state === 'ready');
  // A playlist that was read well speaks through its videos.
  const readings = store.readings.filter(one => !(typeof one.result === 'object' && 'found' in one.result));
  const isReading = readings.some(one => !one.result);
  // The system's own button: it needs no permission.
  const paste = (isSmall: boolean) => (
    <ClipboardPasteButton onPress={data => { if (data.type === 'text') add(data.text); }} acceptedContentTypes={['plain-text', 'url']} displayMode={isSmall ? 'iconOnly' : 'iconAndLabel'} cornerStyle="capsule"
      backgroundColor={isSmall ? look.fill : look.accent} foregroundColor={isSmall ? look.ink : look.onAccent} style={{ width: isSmall ? 44 : 130, height: isSmall ? 36 : 48 }} />
  );
  return (
    <>
      <SheetTitle onClose={close} more={ready.length > 0 && <>
        {paste(true)}
        {ready.length > 1 && <IconButton name={tr('Leave out all')} icon="trash" size={18} onPress={() => { remove(ready.map(one => one.id)); close(); }} />}
      </>}>{ready.length ? tr('{} to save', ready.length) : tr('YouTube links')}</SheetTitle>
      {!ready.length && !readings.length ? (
        <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', gap: space.edge, padding: 24, paddingBottom: 100 }}>
          <Text style={[type.headline, { color: look.ink, textAlign: 'center' }]}>{tr('Copy one link, many links or a playlist')}</Text>
          {paste(false)}
        </View>
      ) : (
        <FlatList data={ready} keyExtractor={one => one.id} style={{ flex: 1 }}
          ListHeaderComponent={<>{readings.map(one => {
            const failed = typeof one.result === 'object' && 'failed' in one.result ? one.result.failed : null;
            return (
              <View key={one.link} style={{ flexDirection: 'row', alignItems: 'center', gap: space.gap, paddingHorizontal: space.edge, paddingVertical: 8 }}>
                <View style={{ width: 112, height: 63, borderRadius: space.corner, backgroundColor: look.fill, alignItems: 'center', justifyContent: 'center' }}>
                  {one.result ? <Icon name={failed ? 'exclamationmark.triangle' : 'checkmark'} color={failed ? look.muted : look.accent} /> : <ActivityIndicator color={look.accent} />}
                </View>
                <View style={{ flex: 1 }}>
                  <Text numberOfLines={2} style={[type.title, { color: look.ink }]}>{one.title ?? tr('Playlist')}</Text>
                  <Text style={[type.detail, { color: look.muted }]}>{(failed && tr(failed)) ?? (one.result ? tr('You already have all of it') : tr('Finding its videos'))}</Text>
                </View>
                {failed && <Capsule onPress={() => void readList(one.link)}>{tr('Try again')}</Capsule>}
              </View>
            );
          })}</>}
          renderItem={({ item: one }) => (
            <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.gap, paddingLeft: space.edge, paddingRight: 4, paddingVertical: 8 }}>
              <Cover link={coverOf(one.link)} kind={one.kind} style={{ width: 96 }} />
              <View style={{ flex: 1 }}>
                <Text numberOfLines={2} style={[type.title, { color: look.ink }]}>{one.title ?? one.link}</Text>
                <Tap onPress={() => askFormat(one.id)} hitSlop={10} label={`${tr('Format of this one')}, ${formatName(one.format)}`} style={{ flexDirection: 'row', alignItems: 'center', gap: 4, marginTop: 3 }}>
                  <Text style={[type.detail, { color: look.accent, fontWeight: '600' }]}>{one.kind === 'audio' ? tr('Sound') : tr('Video')} {formatName(one.format)}</Text>
                  <Icon name="chevron.up.chevron.down" size={10} color={look.accent} />
                </Tap>
              </View>
              <IconButton name={tr('Leave out')} icon="minus.circle" color={look.muted} onPress={() => remove([one.id])} />
            </View>
          )} />
      )}
      {ready.length > 0 && (
        <View style={{ flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', padding: space.edge, paddingBottom: Math.max(edges.bottom, space.edge) }}>
          <Capsule onPress={() => askFormat()} label={tr('Save all as')}>{`${format(store.format).kind === 'audio' ? tr('Sound') : tr('Video')} ${formatName(store.format)}`}</Capsule>
          {!isReading && <Capsule isMain onPress={() => { saveReady(); close(); }}>{ready.length === 1 ? tr('Save') : tr('Save {}', ready.length)}</Capsule>}
        </View>
      )}
      <Notice top={56} />
    </>
  );
}
