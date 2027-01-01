import Slider from '@react-native-community/slider';
import * as Screen from 'expo-screen-orientation';
import { StatusBar } from 'expo-status-bar';
import { type SubtitleTrack, VideoView } from 'expo-video';
import { useEffect, useRef, useState } from 'react';
import { ActivityIndicator, AppState, FlatList, Platform, Share, Text, View, useWindowDimensions } from 'react-native';
import { Gesture, GestureDetector } from 'react-native-gesture-handler';
import Animated, { FadeIn, FadeOut, SlideInDown, SlideOutDown, runOnJS, useAnimatedStyle, useSharedValue, withSpring } from 'react-native-reanimated';
import { drop, intoPlaylist, sharing } from './Library';
import { GoesOn } from './Settings';
import { formats } from './engine';
import { isForPage } from './failures';
import { Cover, Glass, Icon, IconButton, Sheet, SheetTitle, Tap, ask, clock, film, space, type, useEdges, useLook } from './look';
import { follow, mark, rate, useAbout, useLike } from './marks';
import { type Sleep, close, hasNext, next, play, player, previous, see, seek, setOpen, setSleep, setSpeed, show, skip, toggle, tryAgain, turnRepeat, upNext, usePlayer, video } from './player';
import { coverOf, item, saveNow, useStore } from './store';
import { tr } from './tongue';

const isPad = Platform.OS === 'ios' && Platform.isPad;
const speeds = [0.5, 0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3], naps = [15, 30, 45, 60, 90];

export function PlayerView({ visit }: { visit: (link: string) => void }) {
  const { isOpen, now } = usePlayer();
  return isOpen && now ? <Inside visit={visit} /> : null;
}

/** Only what is playing. On its side the controls lie on the picture, so there they leave after a moment. */
function Inside({ visit }: { visit: (link: string) => void }) {
  const { now, isPlaying, isWaiting, why, asks } = usePlayer(), { width, height } = useWindowDimensions(), edges = useEdges();
  const isVideo = now!.kind === 'video', isWide = width > height, picture = useRef<VideoView>(null);
  const [shows, setShows] = useState(true), [touched, setTouched] = useState(0), [showsQueue, setShowsQueue] = useState(false);
  const touch = () => { setShows(true); setTouched(Date.now()); };
  useEffect(() => {
    if (!isVideo || !isWide || !isPlaying || showsQueue) { setShows(true); return; }
    const rest = setTimeout(() => setShows(false), 4000);
    return () => clearTimeout(rest);
  }, [touched, isVideo, isPlaying, isWide, showsQueue]);
  // A phone turned by the button turns back; after that it follows the hand again.
  useEffect(() => () => { void (async () => { if (!isPad) await Screen.lockAsync(Screen.OrientationLock.PORTRAIT_UP); await Screen.unlockAsync(); })(); }, []);

  const pulled = useSharedValue(0);
  const pull = Gesture.Pan().activeOffsetY(20).failOffsetX([-20, 20])
    .onUpdate(at => { pulled.value = Math.max(0, at.translationY); })
    .onEnd(at => { if (at.translationY > 140 || at.velocityY > 900) runOnJS(setOpen)(false); else pulled.value = withSpring(0, { duration: 350, dampingRatio: 1 }); });
  const moved = useAnimatedStyle(() => ({ transform: [{ translateY: pulled.value }] }));

  const pictureHeight = isWide ? height : Math.min(width * 9 / 16, height * 0.5);
  const own = now!.id ? item(now!.id) : undefined;
  // Whose video this is leads to the rest of theirs. What is saved has nothing to do with YouTube.
  const makerID = useAbout()?.channel?.id ?? now!.channelID, maker = !own && makerID ? `https://www.youtube.com/channel/${makerID}/videos` : null;
  const names = (
    <View style={{ flex: isWide ? 1 : undefined, gap: 4 }}>
      <Text numberOfLines={isWide ? 1 : 2} style={[type.headline, { color: film.ink }]}>{now!.title ?? 'YouTube'}</Text>
      {!!now!.channel && (
        <Tap label={maker ? tr('More from {}', now!.channel) : now!.channel} disabled={!maker} hitSlop={12} onPress={() => visit(maker!)} style={{ alignSelf: 'flex-start', flexDirection: 'row', alignItems: 'center', gap: 5 }}>
          <Text numberOfLines={1} style={[type.detail, { color: film.faint, flexShrink: 1 }]}>{now!.channel}</Text>
          {maker && <Icon name="chevron.right" size={10} weight="semibold" color={film.faint} />}
        </Tap>
      )}
    </View>
  );
  const top = (
    <View style={{ flexDirection: 'row', alignItems: 'center' }}>
      <IconButton name={tr('Close')} icon="chevron.down" color={film.ink} onPress={() => setOpen(false)} />
      {isWide ? names : <View style={{ flex: 1 }} />}
      {isVideo && <IconButton name={tr('Picture in picture')} icon="pip.enter" size={19} color={film.ink} onPress={() => void picture.current?.startPictureInPicture()} />}
      {isVideo && !isPad && <IconButton name={isWide ? tr('Leave full screen') : tr('Full screen')} icon={isWide ? 'arrow.down.right.and.arrow.up.left' : 'arrow.up.left.and.arrow.down.right'} size={17} color={film.ink}
        onPress={() => void Screen.lockAsync(isWide ? Screen.OrientationLock.PORTRAIT_UP : Screen.OrientationLock.LANDSCAPE_RIGHT)} />}
      {isVideo && <Words touch={touch} />}
      {!now!.id && !now!.isLive && <IconButton name={tr('Save')} icon="arrow.down.to.line" color={film.ink} onPress={() => ask(formats.map(one => ({ name: one.kind === 'audio' ? `${tr('Only sound')}, ${one.label}` : `${tr('Video')}, ${one.label}`, do: () => saveNow(now!, one.id) })), tr('Save to your library'))} />}
      {own && <IconButton name={tr('More')} icon="ellipsis" color={film.ink} onPress={() => { touch(); ask([{ name: tr('Add to a playlist'), do: () => intoPlaylist([own.id]) }, ...sharing(own), { name: tr('Delete'), do: () => drop([own]), isLoss: true }], own.title); }} />}
    </View>
  );
  const toPage = () => { const link = `${now!.link}&t=${Math.floor(player().time)}#otium`; close(); visit(link); };
  const refused = !now!.id && isForPage(why);
  useEffect(() => { if (refused && AppState.currentState === 'active') toPage(); }, [refused]);
  const problem = (why || asks) && (
    <View style={{ position: 'absolute', alignSelf: 'center', top: (isWide ? 0 : (height - pictureHeight) * 0.3) + pictureHeight / 2 - 60, alignItems: 'center', gap: 12, padding: 20, borderRadius: space.big, backgroundColor: 'rgba(0,0,0,.75)', maxWidth: 340 }}>
      <Text style={[type.title, { color: film.ink, textAlign: 'center' }]}>{asks ? tr('Are you still there?') : tr(why!)}</Text>
      <Tap onPress={asks ? toggle : tryAgain} style={{ height: space.touch, paddingHorizontal: 20, borderRadius: 22, justifyContent: 'center', backgroundColor: asks ? '#fff' : film.fill }}><Text style={[type.title, { fontWeight: '600', color: asks ? '#000' : film.ink }]}>{asks ? tr('Keep playing') : tr('Try again')}</Text></Tap>
      {!asks && !now!.id && <Tap onPress={toPage} style={{ height: space.touch, paddingHorizontal: 20, borderRadius: 22, justifyContent: 'center', backgroundColor: film.fill }}><Text style={[type.title, { fontWeight: '600', color: film.ink }]}>{tr('Watch on YouTube')}</Text></Tap>}
    </View>
  );

  return (
    <GestureDetector gesture={pull}>
      <Animated.View entering={SlideInDown.springify().duration(350).dampingRatio(1)} exiting={SlideOutDown.duration(220)} accessibilityViewIsModal onAccessibilityEscape={() => setOpen(false)}
        style={[{ position: 'absolute', inset: 0, backgroundColor: '#000' }, moved]}>
        <StatusBar style="light" hidden />
        <View onTouchEnd={() => { if (isVideo && isWide && shows) setShows(false); else touch(); }}
          style={isWide ? { position: 'absolute', inset: 0 } : { position: 'absolute', left: 0, right: 0, top: (height - pictureHeight) * 0.3, height: pictureHeight, alignItems: 'center', justifyContent: 'center' }}>
          {isVideo ? <VideoView ref={picture} player={video} nativeControls={false} allowsPictureInPicture startsPictureInPictureAutomatically contentFit="contain" style={{ width: '100%', height: '100%' }} />
            : <Cover link={coverOf(now!.link)} kind="audio" style={{ width: Math.min(width - 48, 560, isWide ? height * 0.8 : 560), borderRadius: space.big, alignSelf: 'center', marginTop: isWide ? 60 : 0 }} />}
          {isWaiting && !why && <ActivityIndicator size="large" color="#fff" style={{ position: 'absolute', alignSelf: 'center', top: pictureHeight / 2 - 18 }} />}
        </View>
        {shows && (
          <Animated.View entering={FadeIn.duration(180)} exiting={FadeOut.duration(180)} pointerEvents="box-none"
            style={{ position: 'absolute', inset: 0, justifyContent: 'space-between', paddingTop: Math.max(edges.top, 12), paddingBottom: Math.max(edges.bottom, 16), paddingLeft: Math.max(edges.left, isWide ? 16 : 12), paddingRight: Math.max(edges.right, isWide ? 16 : 12) }}>
            {isWide && isVideo && <View pointerEvents="none" style={{ position: 'absolute', inset: 0, backgroundColor: film.shade }} />}
            {top}
            <View style={{ alignSelf: 'center', width: '100%', maxWidth: isWide ? 760 : 560, paddingHorizontal: isWide ? 0 : 12, gap: 14 }}>
              {!isWide && <View style={{ flexDirection: 'row', alignItems: 'center', gap: 12 }}><View style={{ flex: 1 }}>{names}</View><Follow touch={touch} /></View>}
              <Thoughts isWide={isWide} touch={touch} />
              <Controls touch={touch} openQueue={() => setShowsQueue(true)} />
            </View>
          </Animated.View>
        )}
        {problem}
        <Sheet isOpen={showsQueue} onClose={() => setShowsQueue(false)}><UpNext close={() => setShowsQueue(false)} /></Sheet>
      </Animated.View>
    </GestureDetector>
  );
}

function Controls({ touch, openQueue }: { touch: () => void; openQueue: () => void }) {
  const { isPlaying, length, time, speed, sleep, queue, now, films } = usePlayer(), [held, setHeld] = useState<number | null>(null);
  const { back = 15, ahead = 15 } = useStore().habits;
  const at = held ?? time, then = (go: () => void) => () => { go(); touch(); };
  const chip = (name: string, isOn: boolean, onPress: () => void, inside: React.ReactNode) => <Tap label={name} selected={isOn} onPress={onPress} style={{ minWidth: 60, height: space.touch, alignItems: 'center', justifyContent: 'center', flexDirection: 'row', gap: 4 }}>{inside}</Tap>;
  const words = (text: string, isOn: boolean) => <Text style={[type.title, { fontWeight: '600', fontVariant: ['tabular-nums'], color: isOn ? film.accent : film.faint }]}>{text}</Text>;
  const nap = (to: Sleep) => () => { setSleep(to); touch(); };
  return (
    <View style={{ gap: 10 }}>
      {now?.isLive ? <Text style={[type.title, { color: film.ink, textAlign: 'center' }]}>{tr('Live')}</Text> : (
        <View>
          <Slider value={length ? at : 0} minimumValue={0} maximumValue={Math.max(length, 1)} disabled={!length} minimumTrackTintColor="#fff" maximumTrackTintColor="rgba(255,255,255,.25)" accessibilityLabel={tr('Position')} accessibilityValue={{ text: tr('{} of {}', clock(at), clock(length)) }}
            onSlidingStart={setHeld} onValueChange={to => { if (held !== null) { setHeld(to); touch(); } }} onSlidingComplete={to => { seek(to); setHeld(null); touch(); }} style={{ height: 36 }} />
          <View style={{ flexDirection: 'row', justifyContent: 'space-between' }}>
            <Text style={[type.detail, { color: film.faint }]}>{clock(at)}</Text><Text style={[type.detail, { color: film.faint }]}>{length ? `-${clock(length - at)}` : ''}</Text>
          </View>
        </View>
      )}
      <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', width: '100%', maxWidth: 440, alignSelf: 'center' }}>
        <IconButton name={tr('Previous')} icon="backward.fill" size={24} color={film.ink} onPress={then(previous)} />
        <IconButton name={tr('Back {} seconds', back)} icon={`gobackward.${back}`} size={28} color={film.ink} onPress={then(() => skip(-back))} />
        <Tap label={isPlaying ? tr('Pause') : tr('Play')} onPress={then(toggle)} style={{ width: 68, height: 68, borderRadius: 34, backgroundColor: '#fff', alignItems: 'center', justifyContent: 'center' }}><Icon name={isPlaying ? 'pause.fill' : 'play.fill'} size={30} color="#000" /></Tap>
        <IconButton name={tr('Forward {} seconds', ahead)} icon={`goforward.${ahead}`} size={28} color={film.ink} onPress={then(() => skip(ahead))} />
        <IconButton name={tr('Next')} icon="forward.fill" size={24} color={film.ink} disabled={!hasNext()} onPress={then(next)} />
      </View>
      <View style={{ flexDirection: 'row', justifyContent: 'space-between', width: '100%', maxWidth: 440, alignSelf: 'center' }}>
        {chip(tr('Speed'), speed !== 1, () => ask(speeds.map(one => ({ name: one === 1 ? tr('Normal') : `${one}×`, do: then(() => setSpeed(one)) })), tr('Speed')), words(`${speed}×`, speed !== 1))}
        {chip(queue.repeat === 'off' ? tr('Repeat, off') : queue.repeat === 'all' ? tr('Repeat all') : tr('Repeat this one'), queue.repeat !== 'off', then(turnRepeat), <Icon name={queue.repeat === 'one' ? 'repeat.1' : 'repeat'} size={20} weight="medium" color={queue.repeat === 'off' ? film.faint : film.accent} />)}
        {chip(tr('Sleep timer'), !!sleep, () => ask([...(sleep ? [{ name: tr('Off'), do: nap(null) }] : []), { name: tr('At the end of this one'), do: nap('end') }, ...naps.map(one => ({ name: tr('In {} minutes', one), do: () => nap({ at: Date.now() + one * 60_000 })() }))], tr('Stop playing')),
          <><Icon name={sleep ? 'moon.fill' : 'moon'} size={19} weight="medium" color={sleep ? film.accent : film.faint} />{sleep && words(sleep === 'end' ? tr('End') : `${Math.max(1, Math.ceil((sleep.at - Date.now()) / 60_000))}`, true)}</>)}
        {chip(tr('Up next'), false, openQueue, <Icon name="list.bullet" size={20} weight="medium" color={queue.order.length > 1 || films.length > 1 ? film.ink : film.faint} />)}
      </View>
    </View>
  );
}

/** Follows who made the video. */
function Follow({ touch }: { touch: () => void }) {
  const { now } = usePlayer(), { isIn } = useStore(), about = useAbout(), on = !!about?.channel?.on;
  if (!now?.link || now.id || (isIn && !about?.channel)) return null;
  return (
    <Tap label={on ? tr('Subscribed') : tr('Subscribe')} selected={on} onPress={() => { touch(); if (isIn) follow(); else mark(now.link!, now.title); }} hitSlop={6} style={{ height: 34, borderRadius: 17, paddingHorizontal: 14, justifyContent: 'center', backgroundColor: on ? film.fill : '#fff' }}>
      <Text style={[type.detail, { fontWeight: '600', color: on ? film.ink : '#000' }]}>{on ? tr('Subscribed') : tr('Subscribe')}</Text>
    </Tap>
  );
}

/** What he can do with a video of YouTube's, as under the video there. */
function Thoughts({ isWide, touch }: { isWide: boolean; touch: () => void }) {
  const { now } = usePlayer(), { isIn } = useStore(), like = useLike(), link = now?.id ? undefined : now?.link;
  if (!link) return null;
  const think = (how: 'LIKE' | 'DISLIKE') => () => { touch(); if (isIn) rate(how); else mark(link, now!.title); };
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', justifyContent: isWide ? 'flex-end' : 'space-between', gap: isWide ? 4 : 0, width: '100%' }}>
      {isWide && <><Follow touch={touch} /><View style={{ flex: 1 }} /></>}
      <IconButton name={like === 'LIKE' ? tr('Take the like back') : tr('Like')} icon={like === 'LIKE' ? 'hand.thumbsup.fill' : 'hand.thumbsup'} color={like === 'LIKE' ? film.accent : film.ink} onPress={think('LIKE')} />
      <IconButton name={like === 'DISLIKE' ? tr('Take the dislike back') : tr('Dislike')} icon={like === 'DISLIKE' ? 'hand.thumbsdown.fill' : 'hand.thumbsdown'} color={like === 'DISLIKE' ? film.accent : film.ink} onPress={think('DISLIKE')} />
      <IconButton name={tr('Add to a YouTube playlist')} icon="bookmark" color={film.ink} onPress={() => { touch(); mark(link, now!.title); }} />
      <IconButton name={tr('Share')} icon="square.and.arrow.up" color={film.ink} onPress={() => void Share.share({ url: link })} />
    </View>
  );
}

/** Subtitles, once the video says which it has. */
function Words({ touch }: { touch: () => void }) {
  const [tracks, setTracks] = useState<SubtitleTrack[]>(video.availableSubtitleTracks), [chosen, setChosen] = useState(video.subtitleTrack);
  useEffect(() => { const heard = video.addListener('availableSubtitleTracksChange', ({ availableSubtitleTracks }) => setTracks(availableSubtitleTracks)); return () => heard.remove(); }, []);
  if (!tracks.length) return null;
  const choose = (one: SubtitleTrack | null) => { video.subtitleTrack = one; setChosen(one); touch(); };
  return <IconButton name={tr('Subtitles')} icon={chosen ? 'captions.bubble.fill' : 'captions.bubble'} color={chosen ? film.accent : film.ink} onPress={() => ask([{ name: tr('Off'), do: () => choose(null) }, ...tracks.map(one => ({ name: one.label || one.language || tr('Subtitles'), do: () => choose(one) }))], tr('Subtitles'))} />;
}

function UpNext({ close: leave }: { close: () => void }) {
  const look = useLook(), { queue, films, at } = usePlayer(), all = upNext(), rest = all.slice(Math.max(0, all.findIndex(one => one.id === queue.now)));
  if (films.length > 1) return (
    <>
      <SheetTitle onClose={leave}>{tr('Up next')}</SheetTitle>
      <GoesOn />
      <FlatList data={films.slice(at)} keyExtractor={one => one.link} renderItem={({ item: one, index }) => (
        <Tap label={one.title ?? 'YouTube'} onPress={() => { see(at + index); leave(); }} style={{ flexDirection: 'row', alignItems: 'center', gap: space.gap, paddingHorizontal: space.edge, paddingVertical: 8 }}>
          <Cover link={coverOf(one.link)} kind="video" style={{ width: 112 }} />
          <Text numberOfLines={2} style={[type.title, { flex: 1, color: index ? look.ink : look.accent }]}>{one.title || 'YouTube'}</Text>
        </Tap>
      )} />
    </>
  );
  return (
    <>
      <SheetTitle onClose={leave}>{tr('Up next')}</SheetTitle>
      <FlatList data={rest} keyExtractor={one => one.id} ListEmptyComponent={<Text style={[type.title, { color: look.muted, textAlign: 'center', padding: 40 }]}>{tr('Nothing after this one')}</Text>}
        renderItem={({ item: one }) => (
          <Tap label={one.title} onPress={() => { play(one, all); leave(); }} style={{ flexDirection: 'row', alignItems: 'center', gap: space.gap, paddingHorizontal: space.edge, paddingVertical: 8 }}>
            <Cover link={coverOf(one.link)} kind={one.kind} style={{ width: 96 }} />
            <View style={{ flex: 1 }}><Text numberOfLines={2} style={[type.title, { color: one.id === queue.now ? look.accent : look.ink }]}>{one.title}</Text>{!!one.channel && <Text numberOfLines={1} style={[type.detail, { color: look.muted }]}>{one.channel}</Text>}</View>
          </Tap>
        )} />
    </>
  );
}

export function MiniPlayer() {
  const look = useLook(), { now, isPlaying, isWaiting, length, time, why, asks } = usePlayer();
  if (!now) return null;
  return (
    <Glass style={{ height: 60, borderRadius: 30, overflow: 'hidden' }}>
      <View style={{ flex: 1, flexDirection: 'row', alignItems: 'center', paddingLeft: 12, paddingRight: 6 }}>
        <Tap label={`${tr('Open the player')}. ${now.title ?? ''}`} onPress={show} style={{ flex: 1, height: 60, flexDirection: 'row', alignItems: 'center', gap: 10 }}>
          <Cover link={coverOf(now.link)} kind={now.kind} style={{ width: 64, borderRadius: 10 }} />
          <View style={{ flex: 1 }}><Text numberOfLines={1} style={[type.title, { color: look.ink }]}>{now.title ?? 'YouTube'}</Text><Text numberOfLines={1} style={[type.detail, { color: look.muted }]}>{asks ? tr('Are you still there?') : why ? tr(why) : now.channel ?? clock(time)}</Text></View>
        </Tap>
        {isWaiting && !why ? <ActivityIndicator style={{ width: space.touch }} color={look.ink} /> : <IconButton name={isPlaying ? tr('Pause') : tr('Play')} icon={isPlaying ? 'pause.fill' : 'play.fill'} onPress={why ? tryAgain : toggle} />}
        <IconButton name={tr('Close the player')} icon="xmark" size={16} color={look.muted} onPress={close} />
      </View>
      {length > 0 && <View pointerEvents="none" style={{ position: 'absolute', left: 0, bottom: 0, height: 2.5, width: `${Math.min(100, (time / length) * 100)}%`, backgroundColor: look.accent }} />}
    </Glass>
  );
}
