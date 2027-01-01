// The shared script on YouTube's real pages, with a made-up account behind the pass: no page may treat him as a stranger, and Subscribe must work.
// node scripts/page-check.mjs phone|wide. Needs Chrome and the network; pictures go to a temporary folder.
import fs from 'node:fs'; import os from 'node:os'; import { spawn } from 'node:child_process';
const dir = fs.mkdtempSync(os.tmpdir() + '/otium-page-') + '/', wide = process.argv[2] === 'wide', port = wide ? 9621 : 9622, script = fs.readFileSync(new URL('../shared/youtube.js', import.meta.url), 'utf8');
const fake = `(() => { const real = fetch, on = new Set(['UCYO_jab_esuFRV4b17AJtAw']), held = new Set(); window.__calls = []; window.__said = []; window.otium = { postMessage: t => __said.push(JSON.parse(t)) };
 window.fetch = async (url, o = {}) => { if (!o.headers?.Authorization) return real(url, o); const path = url.match(/v1\\/([^?]+)/)[1], b = JSON.parse(o.body); if (path !== 'browse') __calls.push(path + ' ' + JSON.stringify(b.channelIds ?? b.url));
  if (o.headers.Authorization !== 'Bearer good') return new Response('{}', { status: 401 }); if (path === 'navigation/resolve_url') return real(url, { ...o, headers: { 'Content-Type': 'application/json' } });
  const ok = x => new Response(JSON.stringify(x)); if (path === 'subscription/subscribe') { on.add(b.channelIds[0]); return ok({}); } if (path === 'subscription/unsubscribe') { on.delete(b.channelIds[0]); return ok({}); }
  if (path === 'next') return ok({ others: { likeButtonRenderer: { target: { videoId: 'otherothero' }, likeStatus: 'LIKE' }, one: { likeStatusEntity: { key: 'EgthcXotS0UtYnBLUSA-KAE%3D', likeStatus: 'LIKE' } } }, likeButtonRenderer: { target: { videoId: b.videoId }, likeStatus: held.has('LL') ? 'LIKE' : held.has('no') ? 'DISLIKE' : 'INDIFFERENT' }, subscribeButtonRenderer: { channelId: 'UCSMOQeBJ2RAnuFungnQOxLg', subscribed: on.has('UCSMOQeBJ2RAnuFungnQOxLg') } });
  if (path === 'playlist/get_add_to_playlist') return ok({ contents: [{ addToPlaylistRenderer: { playlists: [['WL', 'Watch later'], ['PLx', 'Music']].map(([id, name]) => ({ playlistAddToOptionRenderer: { playlistId: id, title: { simpleText: name }, containsSelectedVideos: held.has(id) ? 'ALL' : 'NONE' } })) } }] });
  if (path.startsWith('like/')) { held.delete('LL'); held.delete('no'); if (path === 'like/like') held.add('LL'); if (path === 'like/dislike') held.add('no'); return ok({}); }
  if (path === 'browse/edit_playlist') { const one = b.actions[0]; if (b.playlistId === 'PLfull') return ok({ status: 'STATUS_FAILED' }); one.addedVideoId ? held.add(b.playlistId) : held.delete(b.playlistId); return ok({ status: 'STATUS_SUCCEEDED' }); }
  if (path === 'playlist/create') return ok({ playlistId: 'PLnew' });
  if (b.browseId?.startsWith('UC')) return ok({ a: [{ subscribeButtonRenderer: { channelId: 'UCother', subscribed: false } }, { subscribeButtonRenderer: { channelId: b.browseId, subscribed: on.has(b.browseId) } }] });
  const film = (n, name, who) => ({ tileRenderer: { contentType: 'TILE_CONTENT_TYPE_VIDEO', contentId: 'aircAruvnK' + n, ...who && { onLongPressCommand: { browseEndpoint: { browseId: who } } }, header: { tileHeaderRenderer: { thumbnail: { thumbnails: [{ url: 'https://i.ytimg.com/vi/aircAruvnKk/mqdefault.jpg' }] } } }, metadata: { tileMetadataRenderer: { title: 'Video ' + n, lines: [{ lineRenderer: { items: [{ lineItemRenderer: { text: { simpleText: name } } }] } }] } } } });
  if (b.browseId === 'default') return ok({ c: [film(7, 'A stranger', 'UCstranger00000000000000')] }); return ok({ t: [...on].map(id => ({ tabRenderer: { title: id, thumbnail: { thumbnails: [{ url: '//x.com/a' }] }, endpoint: { browseEndpoint: { params: btoa('xx' + id) } } } })), c: [film(1, 'Blue Brown', 'UCYO_jab_esuFRV4b17AJtAw'), film(2, 'Blue Brown', 'UCYO_jab_esuFRV4b17AJtAw'), film(3, 'Nameless'), film(8, 'A stranger', 'UCstranger00000000000000')] }) } })();`;
const home = fs.mkdtempSync(dir + 'profile-'), b = spawn('/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${home}`, '--no-first-run', '--lang=en', 'about:blank'], { stdio: 'ignore' });
const wait = ms => new Promise(r => setTimeout(r, ms)); let t; for (let i = 0; i < 40 && !t; i++) { await wait(250); t = await fetch(`http://127.0.0.1:${port}/json`).then(r => r.json()).then(l => l.find(x => x.type === 'page')).catch(() => null) }
const ws = new WebSocket(t.webSocketDebuggerUrl); await new Promise(r => ws.onopen = r); let n = 0; const back = new Map(); ws.onmessage = m => { const d = JSON.parse(m.data); if (d.id) back.get(d.id)?.(d.result ?? d.error); if (d.method === 'Runtime.exceptionThrown' && /otium|<anonymous>/.test(JSON.stringify(d).slice(0, 3000))) console.log('ERROR', d.params.exceptionDetails.exception?.description?.slice(0, 200)) };
const call = (method, params = {}) => new Promise(r => { back.set(++n, r); ws.send(JSON.stringify({ id: n, method, params })) }), run = async e => { const x = await call('Runtime.evaluate', { expression: e, awaitPromise: true, returnByValue: true }); return x.exceptionDetails ? 'FAIL ' + x.exceptionDetails.exception?.description : x.result?.value };
await call('Page.enable'); await call('Runtime.enable'); await call('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: 'dark' }] });
await call('Emulation.setDeviceMetricsOverride', wide ? { width: 1000, height: 760, deviceScaleFactor: 1, mobile: false } : { width: 390, height: 760, deviceScaleFactor: 1, mobile: true });
if (!wide) await call('Emulation.setUserAgentOverride', { userAgent: 'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Mobile Safari/537.36' });
await call('Page.addScriptToEvaluateOnNewDocument', { source: `if (location.hostname.endsWith('youtube.com') && window === top) { ${fake}\n${script}\n}` });
const host = wide ? 'www' : 'm', shoot = async name => fs.writeFileSync(dir + name + (wide ? '-w' : '-p') + '.png', Buffer.from((await call('Page.captureScreenshot')).data, 'base64'));
const strangers = `(() => { const seen = e => { const r = e.getBoundingClientRect(); return r.width > 1 && r.height > 1 && e.checkVisibility({ visibilityProperty: true, opacityProperty: true }) }; return [...document.querySelectorAll('button,a,[role=button]')].filter(e => seen(e) && !e.classList.contains('otium-follow') && /sign in|subscribe$|more actions|action menu|more options|^\\|settings|like this|comments/i.test(e.innerText.trim() + '|' + (e.getAttribute('aria-label') || ''))).map(e => (e.innerText || e.getAttribute('aria-label')).slice(0, 40)) })()`;
const button = `(() => { const b = document.querySelector('.otium-follow'); return b ? b.textContent + (b.getAttribute('aria-busy') === 'true' ? ' busy' : '') : null })()`;
for (const [p, name] of [['/@3blue1brown', 'chan'], ['/@veritasium/videos', 'other'], ['/@3blue1brown/community', 'posts'], ['/results?search_query=3blue1brown', 'search'], ['/playlist?list=PLZHQObOWTQDMsr9K-rj53DwVRMYO3t5Yr', 'list'], ['/', 'home']]) {
  await call('Page.navigate', { url: `https://${host}.youtube.com${p}` }); await wait(1800); const early = p === '/' ? await run(`getComputedStyle(document.querySelector('ytd-page-manager,ytm-browse') ?? document.body).visibility + ' ' + document.documentElement.getAttributeNames().join()`) : '';
  await run(`otiumPage.pass('good')`); await wait(4000);
  const left = await run(strangers); if (left?.length !== 0) process.exitCode = 1;
  console.log(p, '| strangers:', JSON.stringify(left), '| button:', await run(button), early && '| before the pass: ' + early); await shoot(name);
  if (name === 'chan' || name === 'other') { await run(`document.querySelector('.otium-follow').click()`); await wait(900); const a = await run(button); if (a !== (name === 'chan' ? 'Subscribe' : 'Subscribed')) process.exitCode = 1; await run(`document.querySelector('.otium-follow').click()`); await wait(900); console.log('   taps:', a, '>', await run(button), JSON.stringify(await run('__calls')), 'channels told', await run(`__said.filter(x => x.channels).map(x => x.channels.length).join()`)); }
}
// The second button on a picture, his lists, and what happens in them.
const last = `JSON.stringify(__said.filter(x => x.marks).at(-1)?.marks)`, step = async (what, expression, right) => { await run(expression); await wait(700); const said = await run(last); if (!right(JSON.parse(said ?? 'null'))) { process.exitCode = 1; console.log('WRONG', what, said); } else console.log('ok', what, said); };
const on = (list, is) => said => said?.lists?.find(one => one.id === list)?.on === is;
await wait(600); await shoot('two-buttons'); await run(`document.querySelector('#otium-mine .otium-mark:not([hidden])').click()`); const tapped = await run(`JSON.stringify(__said.at(-1))`); if (!/"mark":"https/.test(tapped)) process.exitCode = 1; console.log('second button:', tapped);
const about = async (what, script, right) => { await run(`(async () => { ${script}; await otiumPage.about('aircAruvnK1') })()`); await wait(700); const said = await run(`JSON.stringify(__said.filter(x => x.about).at(-1)?.about)`); if (!right(JSON.parse(said ?? '{}'))) { process.exitCode = 1; console.log('WRONG', what, said); } else console.log('ok', what, said); };
await about('nothing said yet', '', one => one.like === 'INDIFFERENT' && one.channel.on === false);
await about('disliked and subscribed', `await otiumPage.rate('aircAruvnK1', 'DISLIKE'); await otiumPage.follow('aircAruvnK1', 'UCSMOQeBJ2RAnuFungnQOxLg', true)`, one => one.like === 'DISLIKE' && one.channel.on);
await about('both taken back', `await otiumPage.rate('aircAruvnK1', 'INDIFFERENT'); await otiumPage.follow('aircAruvnK1', 'UCSMOQeBJ2RAnuFungnQOxLg', false)`, one => one.like === 'INDIFFERENT' && !one.channel.on);
await step('lists', `otiumPage.marks('aircAruvnK1')`, on('LL', false));
await step('liked', `(async () => { await otiumPage.put('aircAruvnK1', 'LL', true); otiumPage.marks('aircAruvnK1') })()`, on('LL', true));
await step('in Music', `(async () => { await otiumPage.put('aircAruvnK1', 'PLx', true); otiumPage.marks('aircAruvnK1') })()`, on('PLx', true));
await step('out again', `(async () => { await otiumPage.put('aircAruvnK1', 'PLx', false); await otiumPage.put('aircAruvnK1', 'LL', false); otiumPage.marks('aircAruvnK1') })()`, said => on('PLx', false)(said) && on('LL', false)(said));
await step('refused', `otiumPage.put('aircAruvnK1', 'PLfull', true)`, said => !!said?.problem);
await step('a new one', `otiumPage.make('aircAruvnK1', 'Road trip')`, on('PLnew', true));
// Only his channels; what follows a tap; leaving a channel empties his page of it, also after a new page.
const his = `[...document.querySelectorAll('#otium-mine h3')].map(x => x.textContent).join()`, equal = (what, got, right) => { if (got !== right) process.exitCode = 1; console.log(got === right ? 'ok' : 'WRONG', what, got); };
equal('only his channels', await run(his), 'Video 1,Video 2,Video 3');
await run(`document.querySelector('#otium-mine a').click()`); equal('what plays after', await run(`__said.at(-1).after.map(x => x.title).join()`), 'Video 2,Video 3');
await run(`otiumPage.speak('es', { save: 'Guardar' })`); await wait(900); equal('in Spanish', await run(`document.querySelector('#otium-mine .otium-save').title`), 'Guardar');
await run(`otiumPage.follow('', 'UCYO_jab_esuFRV4b17AJtAw', false, 'Blue Brown')`); await wait(700); equal('left at once', await run(his), 'Video 3');
equal('and from the menu', await run(`__said.filter(x => x.channels).at(-1).channels.length + ''`), '0');
await call('Page.reload'); await wait(1800); await run(`otiumPage.pass('good')`); await wait(3000); equal('still gone on a new page', await run(his), 'Video 3');
await run(`otiumPage.follow('', 'UCYO_jab_esuFRV4b17AJtAw', true, 'Blue Brown')`); await call('Page.reload'); await wait(1800); await run(`otiumPage.pass('good')`); await wait(3000); equal('back again', await run(his), 'Video 1,Video 2,Video 3'); await shoot('his');
await run(`document.querySelector('#otium-mine small.who').click()`); await wait(2500); equal('the name opens the channel', await run('location.pathname'), '/channel/UCYO_jab_esuFRV4b17AJtAw/videos');
// No connection for a moment: he is told, and the page fills itself afterwards.
await call('Page.navigate', { url: `https://${host}.youtube.com/` }); await wait(1800);
await run(`(() => { const real = window.fetch; let isOff = true; window.fetch = (...all) => isOff ? Promise.reject(new TypeError('Failed to fetch')) : real(...all); window.__back = () => { isOff = false; dispatchEvent(new Event('online')); }; otiumPage.pass('good'); })()`); await wait(1200);
equal('says there is no connection', await run(`document.querySelector('#otium-mine > p')?.textContent`), 'No connection.');
await run(`__back()`); await wait(1500); equal('and fills itself when it is back', await run(`(document.querySelectorAll('#otium-mine a').length > 0) + ' ' + !!document.querySelector('#otium-mine > p')`), 'true false');
// From one channel to another without a new page, then a pass that ran out.
await run(`otiumPage.pass('old')`); await wait(1200); console.log('old pass says stale:', await run(`__said.some(x => x.stale)`));
await run(`otiumPage.pass(null)`); await wait(300); console.log('signed out:', await run(`document.documentElement.hasAttribute('otium-in') + ' ' + localStorage.getItem('otium-in') + ' ' + !!document.getElementById('otium-mine')`));
// The app has the same menu beside the page: YouTube's own must not stand next to it, also without the pass and in a wide window.
if (wide) {
  await call('Emulation.setDeviceMetricsOverride', { width: 1500, height: 860, deviceScaleFactor: 1, mobile: false }); await call('Page.navigate', { url: 'https://www.youtube.com/@3blue1brown/videos' }); await wait(5000); await shoot('menu');
  equal('no second menu', await run(`[...document.querySelectorAll('#guide-button,tp-yt-app-drawer,ytd-guide-renderer,ytd-mini-guide-renderer')].filter(x => x.checkVisibility() && x.offsetWidth).length + ' ' + document.querySelector('ytd-page-manager').getBoundingClientRect().left`), '0 0');
}
// The words beside a video are the video too: a click there must reach Otium, and YouTube's own player must not open.
if (wide) {
  await call('Page.navigate', { url: 'https://www.youtube.com/results?search_query=3blue1brown' }); await wait(5000);
  const spot = await run(`(() => { const r = document.querySelector('ytd-video-renderer #metadata-line')?.getBoundingClientRect(); return r && [r.left + 5, r.top + r.height / 2] })()`);
  if (!spot) { process.exitCode = 1; console.log('WRONG no video to click beside'); }
  else { const had = await run('__said.length'); for (const type of ['mousePressed', 'mouseReleased']) await call('Input.dispatchMouseEvent', { type, x: spot[0], y: spot[1], button: 'left', clickCount: 1 }); await wait(1200);
    equal('a click beside a video', await run(`location.pathname + ' ' + __said.slice(${had}).some(x => /watch/.test(x.open ?? x.link ?? x.url ?? JSON.stringify(x)))`), '/results true'); }
}
console.log('pictures:', dir); b.kill(); await wait(400); fs.rmSync(home, { recursive: true, force: true }); process.exit();
