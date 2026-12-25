// node expo/test.mjs: the rules that need no phone.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { find, isList, videoID } from './src/links.ts';
import { emptyQueue, shuffled, step } from './src/queue.ts';

for (const { text, links } of JSON.parse(readFileSync(new URL('../shared/links.json', import.meta.url), 'utf8'))) assert.deepEqual(find(text), links, text);
assert(isList('https://www.youtube.com/@a/videos') && !isList('https://www.youtube.com/watch?v=aqz-KE-bpKQ'));
assert.equal(videoID('https://www.youtube.com/watch?v=aqz-KE-bpKQ'), 'aqz-KE-bpKQ');
const queue = { ...emptyQueue, now: 'b', order: ['a', 'b'] };
assert.equal(step(queue, -1), 'a');
assert.equal(step(queue, 1), null);
assert.equal(step({ ...queue, repeat: 'all' }, 1), 'a');
assert.equal(step({ ...queue, repeat: 'one' }, 1, true), 'b');
assert.equal(step({ ...queue, repeat: 'one' }, -1), 'a');
assert.deepEqual(shuffled(['a', 'b', 'c']).sort(), ['a', 'b', 'c']);
console.log('expo rules: ok');
