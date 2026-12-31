import { ActivityIndicator, Text, View } from 'react-native';
import { Icon, Tap, type, useLook } from './look';
import { tr } from './tongue';
import { restart, useVersion } from './version';

/** A newer Otium, ready to be opened. There only while there is one. */
export function NewVersion() {
  const colors = useLook(), { ready, isOpening } = useVersion();
  if (ready === null) return null;
  return (
    <Tap label={tr('Update to {}', ready)} onPress={() => { if (!isOpening) restart(); }} style={{ height: 52, marginVertical: 8, flexDirection: 'row', alignItems: 'center', gap: 10, borderRadius: 16, borderCurve: 'continuous', paddingHorizontal: 14, backgroundColor: colors.fill }}>
      {isOpening ? <ActivityIndicator color={colors.accent} /> : <Icon name="arrow.down.circle.fill" size={21} color={colors.accent} />}
      <View style={{ flex: 1 }}><Text numberOfLines={1} style={[type.title, { color: colors.ink }]}>{tr(isOpening ? 'Opening Otium {}' : 'Otium {} is here', ready)}</Text></View>
      {!isOpening && <Text style={[type.title, { color: colors.accent, fontWeight: '600' }]}>{tr('Update')}</Text>}
    </Tap>
  );
}
