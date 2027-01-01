// Every sentence an app shows must be in shared/words.json, and every one that is there must go through tr(), or it stays English for him.
import fs from 'node:fs'; import path from 'node:path';
const root = new URL('..', import.meta.url).pathname, { words } = JSON.parse(fs.readFileSync(root + 'shared/words.json', 'utf8')), wrong = [];
const [first, ...rest] = Object.keys(words), known = new Set(Object.keys(words[first]));
for (const one of rest) for (const key of new Set([...known, ...Object.keys(words[one])])) if (!known.has(key) || !words[one][key]) wrong.push(`${one}: "${key}" is not in every language`);
const failures = JSON.parse(fs.readFileSync(root + 'shared/failures.json', 'utf8'));
for (const said of [failures.nothingSaved, failures.unknown, ...failures.known.map(one => one.say)]) if (!known.has(said.toLowerCase())) wrong.push(`failures.json: "${said}"`);
const files = folder => fs.readdirSync(root + folder, { withFileTypes: true }).flatMap(one => one.isDirectory() ? /^(obj|bin|build|node_modules)$/.test(one.name) ? [] : files(folder + '/' + one.name) : [folder + '/' + one.name]);
const all = ['android/app/src/main/java', 'apple/Sources', 'windows/App', 'windows/Core', 'linux/App', 'expo/src'].flatMap(files).concat('expo/App.tsx', 'shared/youtube.js').filter(one => /\.(kt|swift|cs|a?xaml|tsx?|js)$/.test(one) && !one.endsWith('expo/src/page.ts'));
let used = 0;
for (const file of all) fs.readFileSync(root + file, 'utf8').split('\n').forEach((line, at) => {
  const say = what => wrong.push(`${path.basename(file)}:${at + 1} ${what}`);
  for (const [, , text] of line.matchAll(/\b(?:tr|Tongue\.Say)\((["'])((?:(?!\1).)+)\1/g)) { used++; if (!known.has(text.toLowerCase())) say(`"${text}" has no translation`); }
  for (const [, text] of [...line.matchAll(/\{\w+:Say (?:'((?:[^'\\]|\\')+)'|([^}'][^}]*))\}/g)].map(([, one, other]) => [0, one ?? other])) { used++; if (!known.has(text.replaceAll('\\', '').toLowerCase())) say(`"${text}" has no translation`); }
  if (/^\s*(\/\/|\*|\/\*)|\ben(um|) (class )?\w+|SerialName|words-ok|case \w+ = "/.test(line)) return;
  if (/(valueOf\(|(?<!facts\()\[|[=!]==?|\b(?:get|put|set)\w*\([^()]*\) ?\?[:?]|case) ?tr\(|tr\((["'])[A-Z]{2,}\2|(?:putString|setItem)\([^)]*tr\(/.test(line)) say('a translated word is kept or compared');
  // Text put on the screen without tr().
  for (const [, , text] of line.matchAll(/\b(?:Text|MenuRow|MenuTitle|Button|Label|Do|Heading|Say|say|help|accessibilityLabel)\((["'])([A-Z][a-z]+(?: (?:(?!\1).)*)?)\1/g)) if (!/^(Otium|YouTube)$/.test(text)) say(`"${text}" is shown without tr()`);
  if (/\.a?xaml$/.test(file)) for (const [, , text] of line.matchAll(/ (Text|Content|ToolTip(?:\.Tip)?|Header|AutomationProperties\.Name)="([A-Z][^"{]+)"/g)) if (!/^(Otium|YouTube|Height)$/.test(text)) say(`"${text}" is shown without tr()`);
  if (file.endsWith('.tsx')) for (const [, text] of line.matchAll(/>([A-Z][a-z][^<>{}=;()]*)</g)) if (!/^(Otium|YouTube)$/.test(text)) say(`"${text}" is shown without tr()`);
});
console.log(wrong.length ? wrong.join('\n') : `ok: ${used} uses of ${known.size} sentences in ${rest.length + 1} languages`); process.exitCode = wrong.length ? 1 : 0;
