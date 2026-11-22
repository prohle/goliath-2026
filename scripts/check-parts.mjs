// Parts-coverage check for task 3.7: every bestiary feature token maps to part functions in
// design/parts-map.md, every part is catalogued, the library is 150-200 parts, and every part
// The Drowned (ids 1-10) use exists in blender/parts.py.
// Usage: node scripts/check-parts.mjs   — exits 0 when coverage is complete.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const errors = [];
const fail = (m) => errors.push(m);

const creatures = JSON.parse(readFileSync(join(root, 'data/bestiary.json'), 'utf8')).creatures;
const md = readFileSync(join(root, 'design/parts-map.md'), 'utf8');
const py = readFileSync(join(root, 'blender/parts.py'), 'utf8');

const BUILT_IDS = new Set([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
const CALL = /^[a-z_]+\((?:[a-z_]+=[#a-zA-Z0-9_.-]+(?:, [a-z_]+=[#a-zA-Z0-9_.-]+)*)?\)$/;

// the token map: | id | `token` | part(k=v) + part(...) |
const map = new Map();
for (const m of md.matchAll(/^\| (\d+) \| `([a-z0-9_]+)` \| (.+) \|$/gm)) {
  const [, id, token, expr] = m;
  if (map.has(token)) fail(`token mapped twice: ${token}`);
  const calls = expr.split(' + ');
  for (const call of calls) if (!CALL.test(call)) fail(`#${id} ${token}: malformed call "${call}"`);
  map.set(token, { id: Number(id), parts: calls.map((c) => c.slice(0, c.indexOf('('))) });
}

// the catalogue: | family | part | built | n |
const catalogue = new Map();
for (const m of md.matchAll(/^\| ([a-z_]+) \| ([a-z_]+) \| (yes|-) \| (\d+) \|$/gm)) {
  if (catalogue.has(m[2])) fail(`part catalogued twice: ${m[2]}`);
  catalogue.set(m[2], { family: m[1], built: m[3] === 'yes' });
}

const defined = new Set([...py.matchAll(/^@part\([^\n]*\)\ndef ([a-z_]+)\(/gm)].map((m) => m[1]));

let tokens = 0;
const unmapped = [];
const drownedParts = new Set();
for (const c of creatures) {
  for (const f of c.features) {
    tokens++;
    const entry = map.get(f);
    if (!entry) { unmapped.push(`#${c.id} ${f}`); continue; }
    if (entry.id !== c.id) fail(`${f}: mapped under #${entry.id}, belongs to #${c.id}`);
    if (BUILT_IDS.has(c.id)) entry.parts.forEach((p) => drownedParts.add(p));
  }
}
const known = new Set(creatures.flatMap((c) => c.features));
for (const t of map.keys()) if (!known.has(t)) fail(`map row for a token not in the bestiary: ${t}`);
unmapped.forEach((u) => fail(`unmapped token ${u}`));

const used = new Set([...map.values()].flatMap((e) => e.parts));
for (const p of used) if (!catalogue.has(p)) fail(`part used but not catalogued: ${p}`);
for (const p of catalogue.keys()) if (!used.has(p)) fail(`part catalogued but never used: ${p}`);
if (catalogue.size < 150 || catalogue.size > 200) fail(`library has ${catalogue.size} parts, target 150-200`);
for (const p of drownedParts) if (!defined.has(p)) fail(`Drowned part missing from blender/parts.py: ${p}`);
for (const [p, e] of catalogue) {
  if (e.built !== defined.has(p)) fail(`catalogue says ${p} built=${e.built}, parts.py says ${defined.has(p)}`);
}
for (const p of defined) if (!catalogue.has(p)) fail(`parts.py defines ${p}, not in the catalogue`);

const families = new Set([...catalogue.values()].map((e) => e.family));
console.log(`tokens=${tokens} mapped=${tokens - unmapped.length} unmapped=${unmapped.length} parts=${catalogue.size} ` +
  `families=${families.size} built=${defined.size} drowned_parts=${drownedParts.size}`);
if (errors.length) {
  errors.forEach((e) => console.error('FAIL ' + e));
  process.exit(1);
}
console.log('OK parts coverage');
