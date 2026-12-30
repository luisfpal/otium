// node expo/test.mjs: the rules that need no phone.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { find, isList, onPhone, videoID } from './src/links.ts';
import { emptyQueue, putNext, shuffled, step } from './src/queue.ts';

for (const { text, links } of JSON.parse(readFileSync(new URL('../shared/links.json', import.meta.url), 'utf8'))) assert.deepEqual(find(text), links, text);
assert(isList('https://www.youtube.com/@a/videos') && !isList('https://www.youtube.com/watch?v=aqz-KE-bpKQ'));
assert.equal(videoID('https://www.youtube.com/watch?v=aqz-KE-bpKQ'), 'aqz-KE-bpKQ');
assert.equal(onPhone('https://www.youtube.com/feed/history'), 'https://m.youtube.com/feed/history');
assert.equal(onPhone('https://youtube.com/playlist?list=WL'), 'https://m.youtube.com/playlist?list=WL');
for (const link of ['https://m.youtube.com/', 'https://www.youtube.com.example.com/', 'https://accounts.google.com/']) assert.equal(onPhone(link), link);
const queue = { ...emptyQueue, now: 'b', order: ['a', 'b'] };
assert.equal(step(queue, -1), 'a');
for (const { items, now, put = '', repeat, auto, ...one } of JSON.parse(readFileSync(new URL('../shared/queue.json', import.meta.url))).cases) {
  const it = putNext({ now, order: [...items], repeat }, [...put]);
  if ('previous' in one) assert.equal(step(it, -1), one.previous); else assert.equal(step(it, 1, auto), one.next);
}
assert.equal(step(putNext(emptyQueue, ['a', 'b']), 1, true), 'a');
assert.equal(step(queue, 1), null);
assert.equal(step({ ...queue, repeat: 'all' }, 1), 'a');
assert.equal(step({ ...queue, repeat: 'one' }, 1, true), 'b');
assert.equal(step({ ...queue, repeat: 'one' }, -1), 'a');
assert.deepEqual(shuffled(['a', 'b', 'c']).sort(), ['a', 'b', 'c']);
console.log('expo rules: ok');
