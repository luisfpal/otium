// His YouTube, through the browser where he is already signed in: he picks the account there and allows it, as on a television. No password comes near the app.
import * as Keychain from 'expo-secure-store';
import * as Browser from 'expo-web-browser';
import { say, setSignedIn } from './store';
import { tr } from './tongue';

type Client = { client_id: string; client_secret: string };
type Pass = Client & { refresh: string; access: string; until: number };

const google = 'https://oauth2.googleapis.com', place = 'youtube';
let pass: Pass | null = JSON.parse(Keychain.getItem(place) ?? 'null'), fresh: Promise<string | null> | null = null, isAsking = false;
setSignedIn(!!pass);

const post = async (path: string, form: Record<string, string>) => (await fetch(`${google}/${path}`, { method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: new URLSearchParams(form).toString() })).json();
const pause = (ms: number) => new Promise(done => setTimeout(done, ms));
function keep(next: Pass | null) {
  pass = next;
  if (next) Keychain.setItem(place, JSON.stringify(next)); else void Keychain.deleteItemAsync(place);
  setSignedIn(!!next);
}

/** The name that YouTube's page for televisions gives itself to Google, read from that page so that it is never an old one. */
let named: Client | null = null;
async function client(): Promise<Client> {
  if (named) return named;
  const page = await (await fetch('https://www.youtube.com/tv', { headers: { 'User-Agent': 'Mozilla/5.0 (ChromiumStylePlatform) Cobalt/Version' } })).text();
  const script = page.match(/<script\s+id="base-js"\s+src="([^"]+)"/)?.[1];
  const found = script && (await (await fetch(new URL(script, 'https://www.youtube.com').href)).text()).match(/clientId:"([^"]+)",[^"]*?:"([^"]+)"/);
  if (!found) throw new Error(tr('YouTube changed its sign-in.'));
  return (named = { client_id: found[1], client_secret: found[2] });
}
/** Asks for the name before he taps, so that the browser opens at once. */
export const prepare = () => { if (!pass) void client().catch(() => {}); };

export async function signIn() {
  if (isAsking) return;
  isAsking = true;
  try {
    const who = await client(), code = await post('device/code', { client_id: who.client_id, scope: 'http://gdata.youtube.com https://www.googleapis.com/auth/youtube-paid-content' });
    if (!code.device_code) throw new Error(tr('Google gave no code.'));
    let left = Infinity;
    // He may have allowed it and closed the page before we asked, so the asking goes on a little while the button is free again.
    const closed = Browser.openAuthSessionAsync(`https://www.google.com/device?user_code=${code.user_code}`).then(() => { left = 6; });
    const asking = async () => {
      for (const end = Date.now() + code.expires_in * 1000; Date.now() < end && left-- > 0;) {
        await pause(left < 6 ? 2000 : code.interval * 1000); // Google answers about every five seconds, and calls anything sooner too soon.
        const got = await post('token', { ...who, device_code: code.device_code, grant_type: 'urn:ietf:params:oauth:grant-type:device_code' }).catch(() => ({ error: 'authorization_pending' }));
        if (got.access_token) { keep({ ...who, refresh: got.refresh_token, access: got.access_token, until: Date.now() + got.expires_in * 1000 }); Browser.dismissAuthSession(); return; }
        if (got.error !== 'authorization_pending' && got.error !== 'slow_down') { Browser.dismissAuthSession(); if (got.error !== 'access_denied') say(tr('Google did not finish the sign-in.')); return; }
      }
    };
    await Promise.race([asking(), closed]);
  } catch (error) {
    say(/network/i.test(String(error)) ? tr('No connection.') : tr('The sign-in could not start.'));
  } finally { isAsking = false; }
}

/** What the page shows his things with. It lasts some hours, and is renewed here without him. */
export function access(isStale = false): Promise<string | null> {
  if (!pass) return Promise.resolve(null);
  if (!isStale && Date.now() < pass.until - 300_000) return Promise.resolve(pass.access);
  return (fresh ??= (async () => {
    const { client_id, client_secret, refresh } = pass;
    try {
      const got = await post('token', { client_id, client_secret, refresh_token: refresh, grant_type: 'refresh_token' });
      if (got.access_token && pass) { keep({ ...pass, access: got.access_token, until: Date.now() + got.expires_in * 1000 }); return got.access_token as string; }
      if (got.error === 'invalid_grant') { keep(null); say(tr('Sign in to YouTube again.')); } // He took the permission back.
    } catch { /* No connection: he stays signed in. */ }
    return null;
  })().finally(() => { fresh = null; }));
}

/** Only this device forgets him. Telling Google to take the permission back could sign out his other devices too. */
export const signOut = () => keep(null);
