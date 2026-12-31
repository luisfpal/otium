import type { ReactNode } from 'react';
import { ScrollView, Switch, Text, View } from 'react-native';
import { Icon, Sheet, SheetTitle, Tap, ask, space, type, useLook } from './look';
import { NewVersion } from './NewVersion';
import { Notice } from './Notice';
import { remember, speak, useStore } from './store';
import { names, tr } from './tongue';
import { look as lookNow, useVersion, version } from './version';

/** The few things he may want otherwise, and which Otium this is. */
export function Settings({ isOpen, onClose }: { isOpen: boolean; onClose: () => void }) {
  return <Sheet isOpen={isOpen} onClose={onClose}><Inside close={onClose} /></Sheet>;
}

function Inside({ close }: { close: () => void }) {
  const { habits } = useStore(), { says } = useVersion(), chosen = habits.language;
  const choose = () => ask([{ name: `${chosen ? '' : '✓ '}${tr('As on this device')}`, do: () => speak() }, ...Object.entries(names).map(([id, name]) => ({ name: `${chosen === id ? '✓ ' : ''}${name}`, do: () => speak(id) }))], tr('Language'));
  return (
    <>
      <SheetTitle onClose={close}>{tr('Settings')}</SheetTitle>
      <ScrollView>
        <GoesOn />
        <SettingSwitch name={tr("Ask if I'm still there")} says={tr('After 2 hours of YouTube, or 4 hours of your own files, without a touch.')} isOn={!habits.neverAsks} turn={on => remember({ neverAsks: !on })} />
        <Row name={tr('Language')} onPress={choose}><Value icon>{chosen ? names[chosen]! : tr('As on this device')}</Value></Row>
        <Row name={version} hint={`${tr(says)}. ${tr('Check for a newer version')}`} onPress={() => void lookNow()}><Value>{tr(says)}</Value></Row>
        <View style={{ paddingHorizontal: space.edge }}><NewVersion /></View>
      </ScrollView>
      <Notice top={56} />
    </>
  );
}

/** Also at the top of what comes next, where he thinks of it. */
export function GoesOn() {
  const { habits } = useStore();
  return <SettingSwitch name={tr('Play the next video by itself')} isOn={!habits.stopsAfterOne} turn={on => remember({ stopsAfterOne: !on })} />;
}

function Value({ children, icon }: { children: string; icon?: boolean }) {
  const look = useLook();
  return <View style={{ flexDirection: 'row', alignItems: 'center', gap: 5 }}><Text style={[type.title, { color: look.muted }]}>{children}</Text>{icon && <Icon name="chevron.up.chevron.down" size={12} color={look.muted} />}</View>;
}

const line = { minHeight: 60, flexDirection: 'row', alignItems: 'center', gap: space.edge, paddingHorizontal: space.edge, paddingVertical: 8 } as const;
function Words({ name, says }: { name: string; says?: string }) {
  const look = useLook();
  return <View style={{ flex: 1, gap: 2 }}><Text style={[type.title, { color: look.ink }]}>{name}</Text>{!!says && <Text style={[type.detail, { color: look.muted }]}>{says}</Text>}</View>;
}
const Row = ({ name, hint, onPress, children }: { name: string; hint?: string; onPress: () => void; children: ReactNode }) => <Tap label={hint ? `${name}. ${hint}` : name} onPress={onPress} style={line}><Words name={name} />{children}</Tap>;
function SettingSwitch({ name, says, isOn, turn }: { name: string; says?: string; isOn: boolean; turn: (on: boolean) => void }) {
  const look = useLook();
  return <View style={line}><Words name={name} says={says} /><Switch accessibilityLabel={name} value={isOn} onValueChange={turn} trackColor={{ true: look.accent }} style={{ alignSelf: 'center' }} /></View>;
}
