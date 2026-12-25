import type { SFSymbol } from 'expo-symbols';
import { ActivityIndicator, Alert, ScrollView, Text, View } from 'react-native';
import { signIn } from './account';
import { Capsule, Icon, Sheet, SheetTitle, Tap, space, type, useEdges, useLook } from './look';
import { askLists, closeMarks, make, put, useMarking } from './marks';
import { useStore } from './store';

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
      <SheetTitle onClose={closeMarks}>Add to a playlist</SheetTitle>
      {!!now.title && <Text numberOfLines={1} style={[type.detail, { color: look.muted, paddingHorizontal: space.edge, paddingBottom: 8 }]}>{now.title}</Text>}
      {!!now.problem && <Text accessibilityRole="alert" style={[type.title, { color: look.ink, paddingHorizontal: space.edge, paddingVertical: 8 }]}>{now.problem}</Text>}
      {!isIn ? (
        <View style={{ alignItems: 'center', gap: 20, padding: 32 }}>
          <Text style={[type.title, { color: look.muted, textAlign: 'center' }]}>Sign in to like videos and fill your YouTube playlists.</Text>
          <Capsule isMain onPress={() => void signIn()}>Continue with Google</Capsule>
        </View>
      ) : now.lists ? (
        <ScrollView contentContainerStyle={{ paddingBottom: edges.bottom + 16 }}>
          {now.lists.map(one => row(one.id, one.title, one.id === 'LL' ? 'hand.thumbsup' : one.id === 'WL' ? 'clock' : 'music.note.list', one.on, () => put(one)))}
          {row('new', now.isMaking ? 'Making it…' : 'New playlist', 'plus', false, () => { if (!now.isMaking) Alert.prompt('New playlist', undefined, [{ text: 'Cancel', style: 'cancel' }, { text: 'Create', onPress: (name?: string) => make(name ?? '') }]); })}
        </ScrollView>
      ) : (
        <View style={{ flex: 1, alignItems: 'center', paddingTop: 80 }}>{now.problem ? <Capsule onPress={askLists}>Try again</Capsule> : <ActivityIndicator color={look.muted} />}</View>
      )}
    </>
  );
}
