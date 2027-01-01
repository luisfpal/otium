// Runs inside YouTube's pages on every device. A tap on a video never loads its page: the address goes to the app. What only distracts is not shown.
(() => {
  // The words of the app's language, from the app. Without them it is English.
  let said = {}, tongue = navigator.language;
  const tr = text => said[text.toLowerCase()] ?? text;
  const css = `ytd-ad-slot-renderer,ytd-promoted-sparkles-web-renderer,ytd-promoted-video-renderer,ytd-in-feed-ad-layout-renderer,ytm-promoted-sparkles-web-renderer,ytm-promoted-video-renderer,ad-slot-renderer,#masthead-ad,#player-ads,ytd-display-ad-renderer,ytd-search-pyv-renderer,ytd-companion-slot-renderer,ytm-companion-ad-renderer,ytd-statement-banner-renderer,ytm-statement-banner-renderer,ytd-banner-promo-renderer,
    ytd-rich-item-renderer:has(ytd-ad-slot-renderer),ytm-rich-item-renderer:has(ad-slot-renderer),ytd-channel-video-player-renderer,ytm-channel-featured-video-renderer,
    ytd-rich-section-renderer:not(:has(ytd-feed-nudge-renderer)),ytd-reel-shelf-renderer,ytm-reel-shelf-renderer,ytm-rich-section-renderer:not(:has(ytm-feed-nudge-renderer)),grid-shelf-view-model,ytd-video-preview,ytm-app-promo-renderer,.ytm-app-upsell,ytd-mealbar-promo-renderer,ytm-mealbar-promo-renderer,
    .mobile-topbar-header-sign-in-button,ytm-pivot-bar-renderer,ytd-mini-guide-renderer,#guide-button,tp-yt-app-drawer,ytd-guide-renderer{display:none!important}
    ytd-app ytd-page-manager.ytd-app{margin-left:0!important}
    .otium-save{all:unset;position:absolute;top:0;left:0;width:48px;height:48px;z-index:900;display:grid;place-items:center;cursor:pointer;-webkit-tap-highlight-color:transparent}
    .otium-save svg{width:18px;height:18px;padding:7px;border-radius:50%;background:#fff;box-shadow:0 1px 6px rgb(0 0 0/.45);fill:none;stroke:#111;stroke-width:2;stroke-linecap:round;stroke-linejoin:round;transition:transform .15s}
    .otium-save:active svg{transform:scale(.9)}.otium-save:focus-visible svg{outline:2px solid #e5a076}
    .otium-save.on svg{background:#e5a076;stroke:#2a1408}.otium-save path+path{display:none}.otium-save:is(.on,.has) path{display:none}.otium-save:is(.on,.has) path+path{display:inline}.otium-save.has svg{background:#121110;stroke:#e5a076}
    .otium-save.busy path{display:none!important}.otium-save.busy::after{content:'';position:absolute;width:14px;height:14px;border-radius:50%;border:2px solid rgb(0 0 0/.18);border-top-color:#111;animation:otium-turn .8s linear infinite}@keyframes otium-turn{to{transform:rotate(1turn)}}
    .otium-mark{left:auto;right:0}.otium-mark[hidden]{display:none}.otium-mark path+path{display:inline}html:not([otium-in]) .otium-mark{display:none}
    html[otium-in] :is(a[href*="ServiceLogin"],.mobile-topbar-header-content>:is(button,.search-bar)~button,ytd-topbar-menu-button-renderer,ytd-background-promo-renderer,ytm-sign-in-promo-with-background-renderer,ytd-channel-renderer #buttons,ytm-subscribe-button-renderer,ytd-subscribe-button-renderer,ytd-grid-channel-renderer #subscribe,ytm-slim-video-action-bar-renderer,ytd-watch-metadata #actions,ytd-comment-action-buttons-renderer,ytm-comment-action-buttons-renderer,ytd-playlist-header-renderer ytd-toggle-button-renderer,yt-page-header-view-model yt-flexible-actions-view-model>:not(.otium-follow)),
    html[otium-in] :is(ytd-menu-renderer,ytm-menu-renderer,ytm-bottom-sheet-renderer,yt-lockup-metadata-view-model button-view-model):not(#otium-mine *),
    html[otium-in] :is(tp-yt-iron-dropdown,tp-yt-paper-dialog,.dialog-container,bottom-sheet-container):has(a[href*="ServiceLogin"]){display:none!important}
    html[otium-his] :is(ytd-page-manager,ytm-browse,ytm-playlist){visibility:hidden}
    .otium-follow{all:unset;box-sizing:border-box;min-width:128px;height:44px;padding:0 20px;border-radius:22px;text-align:center;cursor:pointer;font:600 15px/44px -apple-system,system-ui,Roboto,'Segoe UI',sans-serif;background:#0f0f0f;color:#fff;-webkit-tap-highlight-color:transparent;transition:opacity .15s}
    .otium-follow.on{background:rgb(128 128 128/.2);color:#0f0f0f}.otium-follow:active,.otium-follow[aria-busy=true]{opacity:.5}.otium-follow:focus-visible{outline:2px solid #e5a076}
    #otium-mine{position:absolute;top:var(--otium-top,48px);left:0;right:0;z-index:1;min-height:100vh;box-sizing:border-box;padding:16px 16px 96px;background:#fff;color:#0f0f0f;font:15px/20px -apple-system,system-ui,Roboto,'Segoe UI',sans-serif}
    html:has(#otium-mine) :is(ytd-page-manager,ytm-browse,ytm-playlist,ytm-app-footer){display:none!important}#otium-mine>h2{margin:0 0 16px;font-size:22px;line-height:28px;font-weight:700}#otium-mine>p{margin:48px auto;max-width:36ch;text-align:center;opacity:.6}
    #otium-mine>div{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,260px),1fr));gap:24px 16px}#otium-mine a{display:block;position:relative;color:inherit;text-decoration:none}
    #otium-mine span{display:block;position:relative;aspect-ratio:16/9;border-radius:12px;overflow:hidden;background:rgb(128 128 128/.18)}#otium-mine img{width:100%;height:100%;object-fit:cover;display:block}
    #otium-mine time{position:absolute;right:8px;bottom:8px;padding:0 6px;border-radius:6px;background:rgb(0 0 0/.75);color:#fff;font-size:12px;line-height:20px;font-variant-numeric:tabular-nums}
    #otium-mine h3{margin:8px 0 2px;font-size:15px;line-height:20px;font-weight:600;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}#otium-mine small{display:block;font-size:13px;line-height:18px;opacity:.6}#otium-mine small.who{width:fit-content;max-width:100%;padding:6px 12px 6px 0;margin:-4px 0;opacity:.85;font-weight:500}#otium-mine small.who:active{opacity:.5}@media(hover:hover){#otium-mine small.who:hover{text-decoration:underline}}
    @media(prefers-color-scheme:dark){#otium-mine{background:#0f0f0f;color:#f1f1f1}.otium-follow{background:#f1f1f1;color:#0f0f0f}.otium-follow.on{background:rgb(128 128 128/.25);color:#f1f1f1}}`;
  function place() {
    const list = location.pathname === '/playlist' && new URL(location.href).searchParams.get('list');
    if (list) return ['', `VL${list}`];
    return { '/': ['', 'FEsubscriptions'], '/feed/subscriptions': ['Subscriptions', 'FEsubscriptions'], '/feed/playlists': ['Playlists', 'FEplaylist_aggregation'], '/feed/history': ['History', 'FEhistory'] }[location.pathname] ?? null;
  }
  // The page remembers that he is signed in, never the pass, so that no stranger's page shows before the pass is here.
  const known = on => { try { if (on === undefined) return localStorage.getItem('otium-in') === '1'; if (on) localStorage.setItem('otium-in', '1'); else localStorage.removeItem('otium-in'); } catch { return false; } };
  const greet = on => { const page = document.documentElement; page.toggleAttribute('otium-in', on); page.toggleAttribute('otium-his', on && !!place()); };
  const dress = () => { if (!document.documentElement || document.getElementById('otium')) return; if (known()) { greet(true); setTimeout(() => { if (!pass) { send({ stale: true }); document.documentElement.removeAttribute('otium-his'); } }, 12000); } const s = document.createElement('style'); s.id = 'otium'; s.textContent = css; document.documentElement.append(s); };
  dress(); document.addEventListener('DOMContentLoaded', dress);
  // The wide site keeps its own idea of light and dark. This makes it follow the device.
  const night = matchMedia('(prefers-color-scheme: dark)');
  const tint = () => { const page = document.documentElement; if (page && location.hostname === 'www.youtube.com' && page.hasAttribute('dark') !== night.matches) page.toggleAttribute('dark', night.matches); };
  const keep = () => { tint(); new MutationObserver(tint).observe(document.documentElement, { attributeFilter: ['dark'] }); };
  if (document.documentElement) keep(); else document.addEventListener('DOMContentLoaded', keep);
  night.addEventListener('change', tint);
  const video = a => { try { const u = new URL(a.href, location.href); return (u.pathname === '/watch' && u.searchParams.get('v')) || u.pathname.startsWith('/shorts/') ? u.href : null; } catch { return null; } };
  const send = tap => { if (window.webkit?.messageHandlers?.otium) webkit.messageHandlers.otium.postMessage(tap); else otium.postMessage(JSON.stringify(tap)); };
  // YouTube's own player is where the ads are, so nothing plays in the page and what tried to goes to the app.
  // The one exception is a video the app could not get, which it opens here on request, marked in the address.
  const here = location.hash === '#otium' ? new URL(location.href).searchParams.get('v') : null;
  const isHere = () => here && new URL(location.href).searchParams.get('v') === here, began = Date.now();
  // YouTube starts it without sound, and does so again each time it loads it in the first seconds.
  if (here) document.addEventListener('playing', e => {
    const player = document.querySelector('#movie_player');
    if (!isHere() || Date.now() - began > 10000 || !player?.isMuted?.()) return;
    player.unMute();
    // Where the system refuses sound before a touch, it goes on as YouTube started it.
    setTimeout(() => { if (e.target.paused && e.target.isConnected) { player.mute(); player.playVideo(); } }, 400);
  }, true);
  document.addEventListener('play', e => {
    if (isHere()) return;
    e.target.muted = true; e.target.pause();
    const link = video(location);
    if (link) { send({ link, title: '' }); if (history.length > 1) history.back(); }
  }, true);
  // A card of a whole playlist also carries its first video. Mixes never end, so they count as the video.
  const playlist = a => { try {
    const u = new URL(a.href, location.href), id = u.searchParams.get('list');
    if (!id || id.startsWith('RD') || u.searchParams.has('index')) return null;
    return u.pathname === '/playlist' || (u.pathname === '/watch' && (picture(a) || a.closest('h3'))) ? `https://www.youtube.com/playlist?list=${id}` : null;
  } catch { return null; } };
  const picture = a => a.querySelector('img,yt-image,yt-thumbnail-view-model,.video-thumbnail-img');
  const id = link => { const u = new URL(link); return u.searchParams.get('v') || u.pathname.split('/')[2]; };
  const card = 'ytd-rich-item-renderer,ytd-video-renderer,ytd-compact-video-renderer,ytd-grid-video-renderer,ytd-playlist-video-renderer,yt-lockup-view-model,ytm-video-with-context-renderer,ytm-rich-item-renderer,ytm-compact-video-renderer,ytm-compact-playlist-renderer,ytm-playlist-video-renderer';
  const title = a => { const box = a.closest(card) || a; return (box.querySelector('#video-title,h3,.media-item-headline,.compact-media-item-headline')?.textContent || a.title || '').trim(); };
  const pageName = () => document.title.replace(/^\(\d+\)\s*/, '').replace(/ - YouTube$/, '');

  // Two buttons on every picture. Left: into the basket, or out of it; on a playlist it takes the whole list. Right: into his playlists on YouTube.
  let kept = new Set(), had = new Set(), busy = new Set();
  const button = (kind, lines) => {
    const b = document.createElement('button'), svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    b.className = kind; b.type = 'button'; svg.setAttribute('viewBox', '0 0 24 24');
    for (const d of lines) { const p = document.createElementNS(svg.namespaceURI, 'path'); p.setAttribute('d', d); svg.append(p); }
    b.append(svg); return b;
  };
  const mark = () => {
    for (const a of document.querySelectorAll('a[href*="/watch?"],a[href*="/playlist?"]')) {
      let b = a.querySelector(':scope>.otium-save:not(.otium-mark)');
      if (!b) {
        if (a.offsetWidth < 100 || !picture(a) || a.closest('ytd-macro-markers-list-item-renderer,ytd-guide-renderer')) continue;
        if (getComputedStyle(a).position === 'static') a.style.position = 'relative';
        a.style.isolation = 'isolate'; // Or the button floats over YouTube's own bars.
        a.append(b = button('otium-save', ['M12 4v11m-5-5 5 5 5-5M5 20h14', 'm5 12.5 4.5 4.5L19 7.5']));
        const keeps = button('otium-save otium-mark', ['M6 4h12v16l-6-4.5L6 20z']); a.append(keeps);
      }
      // YouTube uses its cards again for other videos, so the button asks its link every time.
      const list = playlist(a), link = video(a), on = !list && !!link && kept.has(id(link)), has = !on && !list && !!link && had.has(id(link));
      b.nextElementSibling.hidden = !!list; b.nextElementSibling.title = tr('Add to a YouTube playlist'); b.nextElementSibling.setAttribute('aria-label', b.nextElementSibling.title);
      b.classList.toggle('on', on); b.classList.toggle('has', has); b.setAttribute('aria-pressed', on);
      const turns = !!list && busy.has(new URL(list).searchParams.get('list')); b.classList.toggle('busy', turns); b.setAttribute('aria-busy', turns);
      const name = tr(list ? 'Save this playlist' : on ? 'Leave out' : has ? 'Saved. Save again' : 'Save'); b.setAttribute('aria-label', name); b.title = name;
    }
  };
  // His own pages. He signed in through his browser, which gives the app a pass and not this page, so what is his is asked for with the pass and drawn here.
  let pass, shown = null;
  const all = function* (part, name) { if (part && typeof part === 'object') for (const [key, value] of Object.entries(part)) { if (key === name) yield value; yield* all(value, name); } };
  const words = text => (typeof text === 'string' ? text : null) ?? text?.simpleText ?? text?.runs?.map(run => run.text).join('') ?? '';
  const call = async (path, body, client = { clientName: 'TVHTML5', clientVersion: '7.20260311.12.00' }) => {
    const answer = await fetch(`/youtubei/v1/${path}?prettyPrint=false`, { method: 'POST', credentials: 'omit', keepalive: true, headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${pass}` },
      body: JSON.stringify({ context: { client: { ...client, hl: tongue } }, ...body }) });
    if (answer.status === 401) { pass = undefined; send({ stale: true }); }
    if (!answer.ok) throw new Error(`YouTube answered ${answer.status}.`);
    return answer.json();
  };
  const ask = async body => {
    const page = await call('browse', body), cards = [];
    for (const tile of all(page, 'tileRenderer')) {
      const about = tile.metadata?.tileMetadataRenderer, head = tile.header?.tileHeaderRenderer, kind = tile.contentType, name = words(about?.title);
      const link = kind === 'TILE_CONTENT_TYPE_VIDEO' ? `https://www.youtube.com/watch?v=${tile.contentId}` : kind === 'TILE_CONTENT_TYPE_PLAYLIST' ? `https://www.youtube.com/playlist?list=${tile.contentId.replace(/^VL/, '')}` : null;
      if (!link || !name) continue;
      const lines = (about.lines ?? []).map(line => (line.lineRenderer?.items ?? []).map(item => words(item.lineItemRenderer?.text).trim()).filter(word => word && word !== '•').join(' · ')).filter(Boolean);
      const time = words([...all(head?.thumbnailOverlays, 'thumbnailOverlayTimeStatusRenderer')][0]?.text);
      const who = kind === 'TILE_CONTENT_TYPE_VIDEO' ? { ids: [...new Set([...JSON.stringify(tile).matchAll(/"browseId":"(UC[\w-]{22})"/g)].map(one => one[1]))], name: lines[0]?.split(' · ')[0] ?? '' } : null;
      cards.push({ link, title: name, who, picture: head?.thumbnail?.thumbnails?.at(-1)?.url, time, lines });
    }
    // The last one goes on with the page; the ones before belong to single rows.
    return { page, cards, next: [...all(page, 'nextContinuationData')].at(-1)?.continuation ?? null };
  };
  // Channels he has just left. YouTube's lists need a while to forget them; ours do not.
  const LEFT = 'otium-left', FORGETS = 600_000;
  const left = new Map(Object.entries(JSON.parse(localStorage.getItem(LEFT) ?? '{}')).filter(([, one]) => Date.now() - one.at < FORGETS));
  const isLeft = who => !!who && (who.ids.length ? who.ids.every(one => left.has(one)) : !!who.name && [...left.values()].some(one => one.name === who.name));
  const leave = (id, name, on) => {
    if (on) left.delete(id); else left.set(id, { name, at: Date.now() });
    localStorage.setItem(LEFT, JSON.stringify(Object.fromEntries(left)));
    if (['/', '/feed/subscriptions'].includes(location.pathname)) for (const a of document.querySelectorAll('#otium-mine a')) if (isLeft(a.who)) a.remove();
  };
  // Where the name of a channel leads. YouTube's lists do not always say, but the video does.
  const visit = async (who, link) => {
    try { const to = who.ids[0] ?? (await about(id(link))).channel?.id; if (to) location.href = `/channel/${to}/videos`; } catch { /* The name stays a name. */ }
  };
  const make = (kind, text) => { const e = document.createElement(kind); if (text) e.textContent = text; return e; };
  const paint = async () => {
    const at = pass && place(), key = at ? at.join() : null;
    if (key === shown || !document.body) return;
    shown = key; document.getElementById('otium-mine')?.remove();
    if (!at) return;
    const [name, ...asked] = at, box = make('main'), grid = make('div');
    box.id = 'otium-mine'; if (name) box.append(make('h2', tr(name))); box.append(grid); document.body.append(box);
    const bar = document.querySelector('ytd-masthead,ytm-mobile-topbar-renderer,header'); if (bar?.offsetHeight) box.style.setProperty('--otium-top', `${bar.offsetHeight}px`);
    const here = () => shown === key && box.isConnected, seen = new Set();
    // Only what the channels he follows made. YouTube's page of them names them all.
    const isHis = asked[0] === 'FEsubscriptions'; let mine = null;
    const add = (cards, page) => { if (isHis && page) { const found = followed(page); if (found.size) mine = found; } for (const one of cards) {
      if (seen.has(one.link)) continue; seen.add(one.link);
      if (isHis && (isLeft(one.who) || (mine && one.who?.ids.length && !one.who.ids.some(who => mine.has(who))))) continue;
      const a = make('a'), frame = make('span'); a.href = one.link;
      if (one.picture) { const img = make('img'); img.src = one.picture; img.alt = ''; img.loading = 'lazy'; frame.append(img); }
      if (one.time) frame.append(make('time', one.time));
      a.who = one.who; a.append(frame, make('h3', one.title), ...one.lines.map(line => make('small', line)));
      // His own lists say who made each video. A tap there opens the channel.
      const maker = one.who?.name && a.querySelector('small'); if (maker) { maker.className = 'who'; maker.tabIndex = 0; maker.setAttribute('role', 'link'); }
      grid.append(a);
    } soon(); };
    let next = null, busy = false;
    const more = async () => {
      if (!next || busy || !here() || scrollY + innerHeight * 2 < box.offsetHeight) return;
      busy = true; const from = next; next = null;
      try { const got = await ask({ continuation: from }); if (here()) { add(got.cards); next = got.next; } } catch { /* The next scroll asks again. */ next = from; busy = false; return; }
      busy = false; if (here()) more();
    };
    addEventListener('scroll', () => { if (here()) more(); }, { passive: true });
    scrollTo(0, 0);
    try {
      let got; for (const id of asked) { got = await ask({ browseId: id }); if (got.cards.length) break; }
      if (!here()) return;
      if (asked[0].startsWith('VL')) { const title = words([...all(got.page, 'entityMetadataRenderer')][0]?.title); if (title) { box.prepend(make('h2', title)); document.title = `${title} - YouTube`; } }
      add(got.cards, got.page); next = got.next;
      if (!got.cards.length) box.append(make('p', words([...all(got.page, 'genericPromoRenderer')][0]?.bodyText) || tr(isHis ? 'New videos from the channels you subscribe to show up here.' : 'Nothing here yet.')));
      more();
    } catch (error) {
      if (!here()) return;
      // Without a connection it fills itself as soon as there is one.
      const isOffline = error instanceof TypeError; if (isOffline) addEventListener('online', () => { if (here()) { shown = null; void paint(); } }, { once: true });
      box.append(make('p', isOffline ? tr('No connection.') : pass ? error.message : tr('One moment…')));
    }
  };
  // YouTube's own button on a channel only knows strangers. This one asks and tells YouTube with his pass.
  const follows = new Map(), channel = () => location.pathname.match(/^\/(@[^/]+|(?:channel|c|user)\/[^/]+)/)?.[0] ?? null;
  const follow = () => {
    const at = pass && channel(), room = document.querySelector('yt-page-header-view-model yt-flexible-actions-view-model');
    let b = document.querySelector('.otium-follow');
    if (!at || !room) return b?.remove();
    if (!follows.has(at)) {
      const one = { id: null, on: null, busy: true }; follows.set(at, one);
      void (async () => {
        try {
          one.id = at.match(/UC[\w-]{22}/)?.[0] ?? (await call('navigation/resolve_url', { url: `https://www.youtube.com${at}` })).endpoint?.browseEndpoint?.browseId;
          const told = [...all(await call('browse', { browseId: one.id }), 'subscribeButtonRenderer')].find(button => button.channelId === one.id)?.subscribed;
          one.on = told ?? (await following()).has(one.id); one.busy = false;
        } catch { follows.delete(at); return; } // The next look asks again, with a fresh pass if that was it.
        follow();
      })();
    }
    const one = follows.get(at);
    if (!b) { b = make('button'); b.type = 'button'; b.className = 'otium-follow'; }
    if (b.parentElement !== room) room.append(b);
    const name = one.on === null ? '…' : tr(one.on ? 'Subscribed' : 'Subscribe');
    if (b.textContent !== name) b.textContent = name;
    b.classList.toggle('on', one.on !== false); b.setAttribute('aria-busy', one.busy); b.setAttribute('aria-pressed', !!one.on);
    b.onclick = async () => {
      if (one.busy) return;
      one.busy = true; follow();
      try { await call(`subscription/${one.on ? 'unsubscribe' : 'subscribe'}`, { channelIds: [one.id] }); one.on = !one.on; leave(one.id, pageName(), one.on); void otiumPage.channels(); } catch { /* It stays as it was. */ }
      one.busy = false; follow();
    };
  };
  const followed = page => { const found = new Map(); for (const tab of all(page, 'tabRenderer')) {
    let who; try { who = tab.thumbnail && atob(decodeURIComponent(tab.endpoint.browseEndpoint.params).replace(/-/g, '+').replace(/_/g, '/')).match(/UC[\w-]{22}/)?.[0]; } catch { continue; }
    if (who) found.set(who, { link: `https://www.youtube.com/channel/${who}`, title: words(tab.title), picture: new URL(tab.thumbnail.thumbnails.at(-1).url, location.href).href });
  } return found; };
  const following = async () => followed((await ask({ browseId: 'FEsubscriptions' })).page);
  let due = 0;
  const soon = () => { due ||= setTimeout(() => { due = 0; if (pass) greet(true); void paint(); follow(); mark(); }, 200); };
  const look = () => { new MutationObserver(soon).observe(document.documentElement, { childList: true, subtree: true, attributeFilter: ['href'] }); soon(); };
  if (document.documentElement) look(); else document.addEventListener('DOMContentLoaded', look);

  // What a page of YouTube carries for its own drawing. The phone's site writes it as a quoted text.
  const inside = page => {
    const raw = page.match(/ytInitialData\s*=\s*('(?:[^'\\]|\\.)*'|\{.*?\})\s*;?\s*<\/script>/s)?.[1];
    if (!raw) return null;
    return JSON.parse(raw[0] !== "'" ? raw : raw.slice(1, -1).replace(/\\(x([\da-f]{2})|u([\da-f]{4})|.)/gi, (_, one, x, u) => x || u ? String.fromCharCode(parseInt(x || u, 16)) : one === 'n' ? '\n' : one));
  };

  // Waits for the pass, and for a fresh one if the first was too old.
  const signed = async work => {
    for (let tries = 0; ; tries++) {
      for (let wait = 0; !pass && wait < 80; wait++) await new Promise(done => setTimeout(done, 250));
      if (!pass) throw new Error('YouTube did not answer.');
      try { return await work(); } catch (error) { if (pass || tries) throw error; }
    }
  };
  const done = answer => { if (answer.status && answer.status !== 'STATUS_SUCCEEDED') throw new Error('YouTube did not take that.'); return answer; };
  // What he thinks of this one video. The answer also speaks of others, and one he liked among those is not a like for this one.
  const liked = (page, id) => {
    const his = part => part?.likeStatus && (part.target?.videoId === id || (() => { try { return atob(decodeURIComponent(part.key).replace(/-/g, '+').replace(/_/g, '/')).includes(id); } catch { return false; } })());
    return [...all(page, 'likeButtonRenderer'), ...all(page, 'likeStatusEntity')].find(his)?.likeStatus ?? 'INDIFFERENT';
  };
  // The lists he can put a video in, the liked ones first, and which of them hold it.
  const lists = async id => {
    const [about, mine] = await Promise.all([call('next', { videoId: id }), call('playlist/get_add_to_playlist', { videoIds: [id] })]);
    return [{ id: 'LL', title: tr('Liked videos'), on: liked(about, id) === 'LIKE' }, ...[...all(mine, 'playlistAddToOptionRenderer')].map(one => ({ id: one.playlistId, title: words(one.title), on: one.containsSelectedVideos === 'ALL' }))];
  };
  // What went wrong comes with how things are, if YouTube still answers that.
  const failed = async (id, error) => send({ marks: { id, lists: pass && await lists(id).catch(() => null) || undefined, problem: error.message } });
  const tell = async (id, work) => { try { send({ marks: { id, lists: await signed(work) } }); } catch (error) { await failed(id, error); } };

  // What he thinks of a video, and whether he follows who made it.
  const about = async id => {
    const page = await call('next', { videoId: id }), owner = [...all(page, 'videoOwnerRenderer')][0], buttons = [...all(page, 'subscribeButtonRenderer')], maker = owner?.navigationEndpoint?.browseEndpoint?.browseId;
    const button = buttons.find(one => one.channelId === maker) ?? buttons[0], who = button?.channelId ?? maker;
    // What YouTube itself would play after it, for when his own list has ended.
    const next = [...all([...all(page, 'autoplayVideoRenderer')][0], 'watchEndpoint')][0]?.videoId, title = words(owner?.title) || words(button?.channelName) || '';
    return { id, next: next && next !== id ? `https://www.youtube.com/watch?v=${next}` : undefined, like: liked(page, id), channel: who ? { id: who, title, on: !!button?.subscribed && !left.has(who) } : undefined };
  };

  const undone = async (id, error) => send({ about: { id, ...pass && await about(id).catch(() => null), problem: error.message } });

  // The app asks these. A private playlist can only be read here, where he is signed in.
  window.otiumPage = {
    // The app's language and its words.
    speak(language, words) { const isNew = tongue !== language; tongue = language; said = words; if (isNew) shown = null; mark(); follow(); void paint(); },
    // The videos in the basket, and those he already has.
    keep(ids, saved = []) { kept = new Set(ids); had = new Set(saved); mark(); },
    busy(lists) { busy = new Set(lists); mark(); },
    // The pass of a sign-in through his browser, or null.
    pass(one) { if (one === pass) return; pass = one; known(!!one); greet(!!one); shown = null; void paint(); follow(); },
    // His playlists and whether this video is in them. The app shows them.
    marks(id) { void tell(id, () => lists(id)); },
    // Puts a video in a list or takes it out, and says how things are only if that went wrong.
    async put(id, list, on) {
      try {
        await signed(async () => done(list === 'LL' ? await call(`like/${on ? 'like' : 'removelike'}`, { target: { videoId: id } })
          : await call('browse/edit_playlist', { playlistId: list, actions: [on ? { action: 'ACTION_ADD_VIDEO', addedVideoId: id } : { action: 'ACTION_REMOVE_VIDEO_BY_VIDEO_ID', removedVideoId: id }] })));
      } catch (error) { await failed(id, error); }
    },
    async about(id) { try { send({ about: await signed(() => about(id)) }); } catch (error) { send({ about: { id, problem: error.message } }); } },
    // LIKE, DISLIKE or INDIFFERENT. Says how things are only if that went wrong.
    async rate(id, how) {
      try { await signed(() => call(`like/${{ LIKE: 'like', DISLIKE: 'dislike', INDIFFERENT: 'removelike' }[how]}`, { target: { videoId: id } })); } catch (error) { await undone(id, error); }
    },
    async follow(id, channel, on, name = '') {
      leave(channel, name, on);
      try { await signed(() => call(`subscription/${on ? 'subscribe' : 'unsubscribe'}`, { channelIds: [channel] })); follows.clear(); void otiumPage.channels(); } catch (error) { leave(channel, name, !on); if (id) await undone(id, error); else { void otiumPage.channels(); send({ say: error.message }); } }
    },
    // A new list, which only he can see, with this video in it.
    make(id, title) {
      void tell(id, async () => {
        const made = done(await call('playlist/create', { title, videoIds: [id], privacyStatus: 'PRIVATE' }, { clientName: 'WEB', clientVersion: '2.20260311.01.00' })).playlistId;
        if (!made) throw new Error('YouTube did not make that playlist.');
        const now = await lists(id).catch(() => []), at = now.find(one => one.id === made);
        // YouTube needs a moment before it names a new one itself.
        if (at) at.on = true; else now.splice(Math.min(2, now.length), 0, { id: made, title, on: true });
        return now;
      });
    },
    // The channels he follows, in YouTube's order, from YouTube's own page of them.
    async channels() {
      const found = new Map();
      if (pass) {
        try { return send({ channels: [...await following()].filter(([id]) => !left.has(id)).map(([, one]) => one) }); } catch { return; }
      }
      const walk = part => {
        if (!part || typeof part !== 'object') return;
        const picture = part.thumbnail?.thumbnails?.at?.(-1)?.url, name = part.title?.simpleText || part.title?.runs?.map(run => run.text).join('');
        if (part.channelId && picture && name) found.set(part.channelId, { link: `https://www.youtube.com/channel/${part.channelId}`, title: name, picture: new URL(picture, location.href).href });
        else Object.values(part).forEach(walk);
      };
      try { walk(inside(await (await fetch('/feed/channels')).text())); } catch { return; } // The app keeps the list it has.
      send({ channels: [...found.values()] });
    },
    async read(list = new URL(location.href).searchParams.get('list')) {
      const found = new Map(), pause = ms => new Promise(done => setTimeout(done, ms));
      if (pass) {
        let name = '';
        for (let next = { browseId: `VL${list}` }; next;) {
          const got = await ask(next).catch(() => null); if (!got) break;
          name ||= words([...all(got.page, 'entityMetadataRenderer')][0]?.title);
          const before = found.size; for (const { link, title } of got.cards) found.set(link, { link, title });
          next = got.next && found.size > before ? { continuation: got.next } : null;
        }
        return send({ read: list, title: name, items: [...found.values()] });
      }
      for (let still = 0; still < 40;) {
        const before = found.size;
        for (const a of document.querySelectorAll('a[href*="index="]')) {
          const link = video(a); if (!link || new URL(link).searchParams.get('list') !== list) continue;
          const name = title(a); if (!found.get(id(link))?.title) found.set(id(link), { link, title: name });
        }
        const more = [...document.querySelectorAll('ytd-continuation-item-renderer,ytm-continuation-item-renderer')].some(e => e.offsetParent);
        // Behind another window YouTube draws nothing, so that time does not count.
        still = found.size > before || document.hidden ? 0 : still + 1;
        if (found.size && !more && still > 5) break;
        scrollTo(0, document.documentElement.scrollHeight); await pause(300);
      }
      scrollTo(0, 0);
      send({ read: location.href, title: pageName(), items: [...found.values()] });
    },
  };

  // On phones a swipe to the right opens the app's menu, as soon as it cannot be anything else. A row of the page that still has something on its left moves instead, and the very edge belongs to the device.
  let from = null;
  const moves = e => { for (let n = e.target; n && n !== document.documentElement; n = n.parentElement) if (n.scrollLeft > 0 || n.matches?.('input,textarea,[contenteditable=true]')) return true; return false; };
  document.addEventListener('touchstart', e => { const at = e.touches[0]; from = location.hostname === 'm.youtube.com' && e.touches.length === 1 && at.clientX > 24 && !moves(e) ? { x: at.clientX, y: at.clientY } : null; }, { capture: true, passive: true });
  document.addEventListener('touchmove', e => {
    if (!from) return;
    const x = e.touches[0].clientX - from.x, y = Math.abs(e.touches[0].clientY - from.y);
    if (e.touches.length > 1 || x < -10 || y > 24) from = null;
    else if (x > 36 && x > y * 2) { from = null; send({ menu: true }); }
  }, { capture: true, passive: true });
  for (const end of ['touchend', 'touchcancel']) document.addEventListener(end, () => { from = null; }, { capture: true, passive: true });

  // The videos that stand below this one on the page, in order: they play after it.
  const after = a => {
    const seen = new Set([id(video(a))]), found = [];
    for (const one of document.querySelectorAll('a[href*="/watch?"]')) {
      if (!(a.compareDocumentPosition(one) & 4) || found.length === 100 || !picture(one) || one.offsetWidth < 100 || playlist(one)) continue;
      const link = video(one); if (!link || seen.has(id(link))) continue;
      seen.add(id(link)); found.push({ link: `https://www.youtube.com/watch?v=${id(link)}`, title: title(one) });
    }
    return found;
  };

  document.addEventListener('click', e => {
    const path = e.composedPath();
    // The text beside a picture opens the video too, and YouTube would do that in its own player.
    const box = path.find(n => n.matches?.(card)), inside = path.slice(0, path.indexOf(box));
    const a = path.find(n => n.tagName === 'A' && n.href) || (box && !inside.some(n => n.matches?.('button,input,[role=button],[role=menu]')) ? [...box.querySelectorAll('a[href*="/watch?"]')].find(picture) : null);
    if (!a) return;
    if (path.some(n => n.classList?.contains('who'))) { e.preventDefault(); e.stopImmediatePropagation(); return void visit(a.who, a.href); }
    const list = playlist(a), link = video(a), saves = path.some(n => n.classList?.contains('otium-save')), marks = path.some(n => n.classList?.contains('otium-mark'));
    if (!saves && !link) return;
    e.preventDefault(); e.stopImmediatePropagation();
    if (marks) send({ mark: link, title: title(a) });
    else if (saves) send(list ? { list, title: location.pathname === '/playlist' ? pageName() : title(a) } : { keep: link, title: title(a) });
    else if (list && location.pathname !== '/playlist') location.href = `/playlist?list=${new URL(list).searchParams.get('list')}`;
    else { for (const one of document.querySelectorAll('video')) one.pause(); send({ link, title: title(a), after: after(a) }); }
  }, true);
})();
