import { Text, View } from 'react-native';
import { Icon, Tap, type, useLook } from './look';
import { look, restart, useVersion, version } from './version';

/** Which Otium this is, and whether there is a newer one. A tap looks at once, or opens the new one. */
export function VersionLine() {
  const colors = useLook(), { says, ready } = useVersion();
  if (ready === null) return <Tap label={`${version}, ${says}. Check for a newer version`} onPress={() => void look()} hitSlop={12} style={{ alignSelf: 'flex-start' }}><Text style={[type.detail, { color: colors.muted }]}>{version} · {says}</Text></Tap>;
  return (
    <Tap label={`Update Otium${ready && ` to ${ready}`}`} onPress={restart} style={{ height: 52, marginVertical: 8, flexDirection: 'row', alignItems: 'center', gap: 10, borderRadius: 16, borderCurve: 'continuous', paddingHorizontal: 14, backgroundColor: colors.fill }}>
      <Icon name="arrow.down.circle.fill" size={21} color={colors.accent} />
      <View style={{ flex: 1 }}><Text numberOfLines={1} style={[type.title, { color: colors.ink }]}>Otium {ready} is here</Text></View>
      <Text style={[type.title, { color: colors.accent, fontWeight: '600' }]}>Update</Text>
    </Tap>
  );
}
