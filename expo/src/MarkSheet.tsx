import type { SFSymbol } from 'expo-symbols';
import { ActivityIndicator, Alert, ScrollView, Text, View } from 'react-native';
import { signIn } from './account';
import { Capsule, Icon, Sheet, SheetTitle, Tap, space, type, useEdges, useLook } from './look';
import { askLists, closeMarks, make, put, useMarking } from './marks';
import { useStore } from './store';
import { tr } from './tongue';

/** Likes a video and puts it in his playlists on YouTube. */
export function MarkSheet() {
  return <Sheet isOpen={!!useMarking()} onClose={closeMarks}><Inside /></Sheet>;
}

function Inside() {
  const look = useLook(), edges = useEdges(), { isIn } = useStore(), now = useMarking();
  if (!now) return null;
  const row = (key: string, name: string, icon: SFSymbol, isOn: boolean, onPress: () => void) => (
    <Tap key={key} label={name} selected={isOn} onPress={onPress} style={{ minHeight: 52, flexDirection: 'row', alignItems: 'center', gap: space.edge, paddingHorizontal: 20 }}>
      <Icon name={icon} size={21} color={look.accent} />
      <Text numberOfLines={1} style={[type.body, { color: look.ink, flex: 1 }]}>{name}</Text>
      {isOn && <Icon name="checkmark" size={18} color={look.accent} weight="semibold" />}
    </Tap>
  );
  return (
    <>
      <SheetTitle onClose={closeMarks}>{tr('Add to a playlist')}</SheetTitle>
      {!!now.title && <Text numberOfLines={1} style={[type.detail, { color: look.muted, paddingHorizontal: space.edge, paddingBottom: 8 }]}>{now.title}</Text>}
      {!!now.problem && <Text accessibilityRole="alert" style={[type.title, { color: look.ink, paddingHorizontal: space.edge, paddingVertical: 8 }]}>{now.problem}</Text>}
      {!isIn ? (
        <View style={{ alignItems: 'center', gap: 20, padding: 32 }}>
          <Text style={[type.title, { color: look.muted, textAlign: 'center' }]}>{tr('Sign in to like videos and fill your YouTube playlists.')}</Text>
          <Capsule isMain onPress={() => void signIn()}>{tr('Continue with Google')}</Capsule>
        </View>
      ) : now.lists ? (
        <>
          <ScrollView style={{ flex: 1 }}>{now.lists.map(one => row(one.id, one.title, one.id === 'LL' ? 'hand.thumbsup' : one.id === 'WL' ? 'clock' : 'music.note.list', one.on, () => put(one)))}</ScrollView>
          {/* Always in reach, however many lists he has. */}
          <Tap label={tr('New playlist')} disabled={now.isMaking} onPress={() => Alert.prompt(tr('New playlist'), undefined, [{ text: tr('Cancel'), style: 'cancel' }, { text: tr('Create'), onPress: (name?: string) => make(name ?? '') }])} style={{ height: 50, borderRadius: 25, backgroundColor: look.fill, flexDirection: 'row', gap: 8, alignItems: 'center', justifyContent: 'center', marginHorizontal: 20, marginTop: 8, marginBottom: edges.bottom + 12 }}>
            <Icon name="plus" size={17} color={look.ink} weight="semibold" />
            <Text style={[type.title, { color: look.ink, fontWeight: '600' }]}>{now.isMaking ? tr('Making it…') : tr('New playlist')}</Text>
          </Tap>
        </>
      ) : (
        <View style={{ flex: 1, alignItems: 'center', paddingTop: 80 }}>{now.problem ? <Capsule onPress={askLists}>{tr('Try again')}</Capsule> : <ActivityIndicator color={look.muted} />}</View>
      )}
    </>
  );
}
