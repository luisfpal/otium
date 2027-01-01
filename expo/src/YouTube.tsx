import script from './page';
import { forwardRef, useEffect, useImperativeHandle, useRef, useState } from 'react';
import { ActivityIndicator, Platform, Text, View } from 'react-native';
import { WebView, type WebViewNavigation } from 'react-native-webview';
import { access, prepare, signIn } from './account';
import { connect } from './engine';
import { find, isList, onPhone, videoID } from './links';
import { Capsule, IconButton, space, type, useEdges, useLook } from './look';
import { type About, type Mark, heardAbout, arrived as marksArrived, heard, mark as markVideo, page as marksPage } from './marks';
import { watch } from './player';
import { Welcome } from './Welcome';
import { type Channel, add, his, keepChannels, now, say, turn, useStore } from './store';
import { allWords, language, tr } from './tongue';

const bridge = `window.otium={postMessage:t=>window.ReactNativeWebView.postMessage(t)};\n${script}\n;true;`;
const isPad = Platform.OS === 'ios' && Platform.isPad;
const at = isPad ? (link: string) => link : onPhone;
/** The wide page on an iPad, also where YouTube once took it for a phone. */
export const home = isPad ? 'https://www.youtube.com/?app=desktop&persist_app=1' : 'https://m.youtube.com/';
/** The browser's own name with ours at the end. */
const name = `Mozilla/5.0 (${isPad ? 'Macintosh; Intel Mac OS X 10_15_7' : 'iPhone; CPU iPhone OS 18_7 like Mac OS X'}) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/${Platform.Version} ${isPad ? 'Safari/605.1.15' : 'Mobile/15E148 Safari/604.1'} Otium`;
export type YouTubeHandle = { show: (link: string) => void; home: () => void };
type Heard = { menu?: boolean; about?: About; mark?: string; marks?: { id: string; lists?: Mark[]; problem?: string }; link?: string; keep?: string; list?: string; title?: string; say?: string; after?: { link: string; title: string }[]; channels?: Channel[]; stale?: boolean; read?: string; items?: { link: string; title: string }[] };

export const YouTube = forwardRef<YouTubeHandle, { first: string; isWide: boolean; below: number; openMenu: () => void; openAdd: () => void }>(function YouTube({ first, isWide, below, openMenu, openAdd }, ref) {
  const look = useLook(), edges = useEdges(), store = useStore(), page = useRef<WebView<object>>(null), asked = useRef(0), isThere = useRef(false), moved = useRef({ url: '', at: 0 }), waiting = useRef<((list: Awaited<ReturnType<NonNullable<typeof his.read>>>) => void) | null>(null);
  const [start] = useState(at(first)), [address, setAddress] = useState(first), [canGoBack, setCanGoBack] = useState(false), [failure, setFailure] = useState<string | null>(null), [pageTitle, setPageTitle] = useState(''), [isSent, setSent] = useState(first !== home), [isBlank, setBlank] = useState(true);
  /** The one video he asked to see on YouTube's own page, because the player could not get it. */
  const allowed = useRef(first.endsWith('#otium') ? videoID(first) : undefined);
  const run = (script: string) => page.current?.injectJavaScript(`${script};true;`);
  const go = (to: string) => { setFailure(null); run(`location.href=${JSON.stringify(at(to))}`); };
  useImperativeHandle(ref, () => ({ show: link => { setSent(true); allowed.current = link.endsWith('#otium') ? videoID(link) : undefined; go(link); }, home: () => go(home) }));

  const kept = JSON.stringify(store.items.filter(one => one.state === 'ready' && one.isPicked && one.link).map(one => videoID(one.link!)));
  const busy = JSON.stringify(store.readings.filter(one => !one.result).map(one => one.link.match(/[?&]list=([\w-]+)/)?.[1]).filter(Boolean));
  const had = JSON.stringify(store.items.filter(one => one.link && ['waiting', 'running', 'saved'].includes(one.state)).map(one => videoID(one.link!)));
  const mark = () => run(`window.otiumPage?.keep(${kept},${had});window.otiumPage?.busy(${busy})`);
  useEffect(mark, [kept, had, busy]);
  const talk = () => run(`window.otiumPage?.speak(${JSON.stringify(language())},${JSON.stringify(allWords())})`);
  useEffect(talk, [store.habits.language]);
  useEffect(() => { connect().catch(() => {}); }, []);

  /** The page is given his pass whenever it is new, and draws his own things with it. */
  const introduce = async (isStale = false) => {
    let pass = await access(isStale);
    // One failed request does not make him a stranger.
    for (let wait = 1; wait <= 3 && !pass && now().isIn; wait++) { await new Promise(done => setTimeout(done, wait * 2000)); pass = await access(); }
    if (!pass && now().isIn) return;
    if (isStale) { if (!pass) return; asked.current = 0; }
    run(`window.otiumPage?.pass(${JSON.stringify(pass)})`);
    if (pass && isThere.current) { marksPage.run = run; marksArrived(); }
    if (pass && isThere.current && Date.now() - asked.current > 3_600_000) { asked.current = Date.now(); run('void window.otiumPage?.channels()'); }
  };
  useEffect(() => {
    his.read = link => new Promise(done => {
      waiting.current?.(null);
      const late = setTimeout(() => done(null), 120_000);
      waiting.current = list => { clearTimeout(late); waiting.current = null; done(list); };
      run(`void window.otiumPage?.read(${JSON.stringify(link.match(/[?&]list=([\w-]+)/)?.[1])})`);
    });
    return () => { his.read = undefined; marksPage.run = undefined; };
  }, []);
  useEffect(() => { if (!store.isIn) { asked.current = 0; prepare(); } void introduce(); }, [store.isIn]);

  const hear = (text: string) => {
    let said: Heard; try { said = JSON.parse(text); } catch { return; }
    const clean = (link?: string) => (link ? find(link)[0] : undefined), title = said.title || undefined;
    const link = clean(said.link), keep = clean(said.keep), list = clean(said.list);
    if (link) watch(link, title, said.after?.flatMap(one => { const other = clean(one.link); return other ? [{ link: other, title: one.title }] : []; }));
    if (said.say) say(tr(said.say));
    if (keep) turn(keep, title);
    const marked = clean(said.mark); if (marked) markVideo(marked, title);
    if (said.marks) heard(said.marks);
    if (said.about) heardAbout(said.about);
    if (list) { add(list, title); openAdd(); }
    if (said.channels?.length) keepChannels(said.channels);
    if (said.stale) void introduce(true);
    if (said.menu && !isWide) openMenu();
    if (said.read && said.items) {
      const entries = said.items.flatMap(one => { const link = clean(one.link); return link ? [{ link, title: one.title }] : []; });
      waiting.current?.(entries.length ? { title, entries } : null);
    }
  };
  const mayOpen = ({ url, isTopFrame = true }: { url: string; isTopFrame?: boolean }) => {
    if (!isTopFrame) return true;
    const link = /^https?:\/\/([\w-]+\.)?(youtube\.com|youtu\.be)\//.test(url) ? find(url)[0] : undefined;
    if (link && !isList(link) && videoID(link) !== allowed.current) { watch(link); return false; }
    // Right back again means that YouTube insists: then it may.
    if (at(url) !== url && !(moved.current.url === url && Date.now() - moved.current.at < 3000)) { moved.current = { url, at: Date.now() }; go(url); return false; }
    const host = url.match(/^https?:\/\/([^/?#]+)/)?.[1] ?? '';
    // YouTube's own buttons for signing in lead to the same place as ours.
    if (host === 'accounts.google.com') { if (!now().isIn) void signIn(); return false; }
    return url === 'about:blank' || /(^|\.)(youtube\.com|google\.com|youtu\.be)$/.test(host) || host.includes('.google.');
  };
  const arrived = ({ url }: WebViewNavigation | { url: string }) => {
    if (/^https:\/\/(www|m)\.youtube\.com\//.test(url)) { isThere.current = true; talk(); mark(); void introduce(); }
  };
  // It loads by itself once there is a connection again.
  useEffect(() => {
    if (failure !== 'No connection.') return;
    const look = setInterval(() => { fetch('https://m.youtube.com/generate_204').then(() => { setFailure(null); page.current?.reload(); }, () => {}); }, 4000);
    return () => clearInterval(look);
  }, [failure]);
  const list = find(address)[0], ready = store.items.filter(one => one.state === 'ready' && one.isPicked).length;

  return (
    <View style={{ flex: 1, paddingTop: edges.top, backgroundColor: look.paper }}>
      <View style={{ flexDirection: 'row', alignItems: 'center', height: 52, paddingHorizontal: 6 }}>
        {!isWide && <IconButton name={tr('Your YouTube')} icon="line.3.horizontal" onPress={openMenu} />}
        <IconButton name={tr('Back')} icon="chevron.left" disabled={!canGoBack} onPress={() => page.current?.goBack()} />
        {isWide && <IconButton name={tr('Home')} icon="house" onPress={() => go(home)} />}
        <View style={{ flex: 1 }} />
        <View style={{ flexDirection: 'row', gap: 8, paddingRight: 8 }}>
          {list?.includes('/playlist?') && <Capsule label={tr('Save everything on this page')} onPress={() => { add(list, pageTitle); openAdd(); }}>{tr('Save all')}</Capsule>}
          {ready > 0 && <Capsule isMain onPress={openAdd}>{tr('Save {}', ready)}</Capsule>}
        </View>
      </View>
      <View style={{ flex: 1 }}>
        <WebView ref={page} source={{ uri: start }} userAgent={name} injectedJavaScriptBeforeContentLoaded={bridge} onMessage={at => hear(at.nativeEvent.data)}
          onShouldStartLoadWithRequest={mayOpen} onLoadEnd={at => arrived(at.nativeEvent)} onLoadStart={() => setFailure(null)} onLoadProgress={at => { if (at.nativeEvent.progress > 0.7) setBlank(false); }}
          onNavigationStateChange={at => { setAddress(at.url); setCanGoBack(at.canGoBack); setPageTitle((at.title ?? '').replace(/^\(\d+\)\s*/, '').replace(/ - YouTube$/, '')); }}
          onError={at => { setBlank(false); const { code, description } = at.nativeEvent; if (code !== -999 && code !== 102) setFailure(code === -1009 ? 'No connection.' : description); }}
          onContentProcessDidTerminate={() => page.current?.reload()} onOpenWindow={at => go(at.nativeEvent.targetUrl)}
          contentMode={isPad ? 'desktop' : 'mobile'} allowsBackForwardNavigationGestures allowsInlineMediaPlayback mediaPlaybackRequiresUserAction={false} sharedCookiesEnabled pullToRefreshEnabled
          contentInset={{ bottom: below }} style={{ backgroundColor: look.paper }} />
        {isBlank && <ActivityIndicator color={look.muted} style={{ position: 'absolute', alignSelf: 'center', top: '35%' }} />}
        {failure && (
          <View style={{ position: 'absolute', inset: 0, backgroundColor: look.paper, alignItems: 'center', justifyContent: 'center', gap: space.edge, padding: 24 }}>
            <Text style={[type.headline, { color: look.ink, textAlign: 'center' }]}>{tr(failure)}</Text>
            <Capsule isMain onPress={() => { setFailure(null); page.current?.reload(); }}>{tr('Try again')}</Capsule>
          </View>
        )}
        {!store.isIn && !store.skipsSignIn && !isSent && <Welcome below={below} />}
      </View>
    </View>
  );
});
