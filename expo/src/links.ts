/** Every YouTube link in a text, cleaned, in order, once each. The same rules as the other apps: shared/links.json. */
export function find(text: string): string[] {
  return [...new Set(text.split(/[\s<>"'()[\],]+/).map(clean).filter(link => link !== null))];
}

/** On an iPhone, iOS opens the YouTube app when a page leads to YouTube's other address. So Otium keeps to the phone's one. */
export const onPhone = (link: string) => link.replace(/^https?:\/\/(www\.)?youtube\.com(?=[/?#]|$)/i, 'https://m.youtube.com');

export const isList = (link: string) => !link.includes('/watch?');
export const videoID = (link: string) => link.match(/[?&]v=([\w-]{11})/)?.[1];

function clean(word: string): string | null {
  const parts = word.replace(/^[.;:!]+|[.;:!]+$/g, '').match(/^(?:https?:\/\/)?([^/?#]+)([^?#]*)(?:\?([^#]*))?/i);
  if (!parts) return null;
  const host = parts[1].toLowerCase(), path = parts[2].split('/').filter(Boolean);
  const query = (name: string) => parts[3]?.split('&').map(one => one.split('=')).find(([key]) => key === name)?.[1];
  if (host === 'youtu.be') return watch(path[0]);
  if (host !== 'youtube.com' && !host.endsWith('.youtube.com')) return null;
  const first = path[0] ?? '';
  switch (first) {
    case 'watch': return watch(query('v'));
    case 'shorts': case 'live': case 'embed': return watch(path[1]);
    case 'playlist': return query('list') ? `https://www.youtube.com/playlist?list=${query('list')}` : null;
    case 'channel': case 'c': case 'user': return path.length > 1 ? `https://www.youtube.com/${path.join('/')}` : null;
    default: return first.startsWith('@') ? `https://www.youtube.com/${path.join('/')}` : null;
  }
}

const watch = (id?: string) => (id && /^[\w-]{11}$/.test(id) ? `https://www.youtube.com/watch?v=${id}` : null);
