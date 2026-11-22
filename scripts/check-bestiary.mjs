// Uniqueness and completeness validator for the bestiary (task 3.6).
// Usage: node scripts/check-bestiary.mjs   — exits 0 when the book is valid.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const errors = [];
const fail = (m) => errors.push(m);

const data = JSON.parse(readFileSync(join(root, 'data/bestiary.json'), 'utf8'));
const md = readFileSync(join(root, 'design/bestiary.md'), 'utf8');
const list = data.creatures ?? [];

const BOSSES = { 91: 'Grave Gus', 92: 'Bone Baron', 93: 'Banshee Bill', 94: 'Mummy Moose', 95: 'Gravy Sheryl' };
// Feature tokens must name something a modeller can point at; these words mark abstractions.
const ABSTRACT = /(presence|aura|vibe|scary|menac|creepy|spooky|evil|feeling|mood|energy|essence|sinister)/;
const TOKEN = /^[a-z0-9]+(_[a-z0-9]+)*$/;
const HEX = /^#[0-9a-f]{6}$/i;

if (list.length !== 100) fail(`expected 100 records, found ${list.length}`);
if (data.count !== list.length) fail(`count field ${data.count} != ${list.length} records`);

const seen = { name: new Map(), design: new Map(), palette: new Map(), death: new Map(), gait: new Map() };
const claim = (kind, key, id) => {
  if (seen[kind].has(key)) fail(`#${id}: duplicate ${kind} with #${seen[kind].get(key)} (${key})`);
  else seen[kind].set(key, id);
};
const featureTokens = new Set();
const archetypes = new Set();
const themes = new Map();

list.forEach((c, i) => {
  const id = c.id;
  if (id !== i + 1) fail(`record ${i}: id ${id}, expected ${i + 1}`);
  if (!c.name || typeof c.name !== 'string') fail(`#${id}: missing name`);
  claim('name', c.name?.toLowerCase(), id);
  if (!c.archetype || !TOKEN.test(c.archetype)) fail(`#${id}: bad archetype ${c.archetype}`);
  archetypes.add(c.archetype);
  themes.set(c.theme, (themes.get(c.theme) ?? 0) + 1);

  const f = c.features ?? [];
  if (f.length < 4) fail(`#${id}: only ${f.length} features (need 4+)`);
  if (new Set(f).size !== f.length) fail(`#${id}: repeated feature token`);
  for (const t of f) {
    if (!TOKEN.test(t)) fail(`#${id}: feature token not snake_case: ${t}`);
    if (ABSTRACT.test(t)) fail(`#${id}: abstract feature token: ${t}`);
    featureTokens.add(t);
  }
  claim('design', `${c.archetype}|${[...f].sort().join(',')}`, id);

  const p = c.palette ?? {};
  for (const k of ['body', 'bone', 'fluid']) if (!HEX.test(p[k] ?? '')) fail(`#${id}: palette.${k} missing or not #rrggbb`);
  claim('palette', JSON.stringify(Object.keys(p).sort().map((k) => [k, p[k].toLowerCase()])), id);

  if (!c.movement?.gait || !TOKEN.test(c.movement.gait)) fail(`#${id}: movement.gait missing`);
  if (!c.movement?.tell || !TOKEN.test(c.movement.tell)) fail(`#${id}: movement.tell missing`);
  claim('gait', c.movement?.gait, id);
  if (!c.death || !TOKEN.test(c.death)) fail(`#${id}: death missing`);
  claim('death', c.death, id);

  if (!(c.size > 0)) fail(`#${id}: size`);
  if (!Number.isInteger(c.hp) || c.hp < 1 || c.hp > 5) fail(`#${id}: hp ${c.hp} outside 1-5`);
  if (!(c.speed > 0)) fail(`#${id}: speed`);

  const t = c.text ?? {};
  for (const k of ['appearance', 'colour', 'movement', 'death']) if (!t[k]) fail(`#${id}: text.${k} missing`);
  const words = Object.values(t).join(' ').split(/\s+/).filter(Boolean).length;
  if (words < 30 || words > 80) fail(`#${id} ${c.name}: ${words} words (need 30-80)`);
});

for (const [id, name] of Object.entries(BOSSES)) {
  const c = list[id - 1];
  if (c?.name !== name) fail(`#${id}: must be mini-boss ${name}, found ${c?.name}`);
  else if (c.hp !== 5) fail(`#${id}: mini-boss hp must be 5`);
}
if (archetypes.size < 25 || archetypes.size > 40) fail(`${archetypes.size} archetypes, expected 25-40`);
if (themes.size !== 10) fail(`expected 10 themes, found ${themes.size}`);
for (const [th, n] of themes) if (n !== 10) fail(`theme ${th} has ${n} entries, expected 10`);

// The markdown and the JSON must agree on ids and names, in order.
const heads = [...md.matchAll(/^### (\d{3}) — (.+)$/gm)].map((m) => ({ id: Number(m[1]), name: m[2].trim() }));
if (heads.length !== list.length) fail(`markdown has ${heads.length} entries, JSON ${list.length}`);
heads.forEach((h, i) => {
  const c = list[i];
  if (!c || h.id !== c.id || h.name !== c.name) fail(`markdown entry ${i + 1} (${h.id} ${h.name}) != JSON (${c?.id} ${c?.name})`);
});
for (const field of ['Appearance', 'Colour', 'Movement', 'Death']) {
  const n = (md.match(new RegExp(`^\\*\\*${field}:\\*\\* \\S`, 'gm')) ?? []).length;
  if (n !== list.length) fail(`markdown has ${n} ${field} lines, expected ${list.length}`);
}
if (/\bvariants?\b/i.test(md) || /variant/i.test(JSON.stringify(list))) fail('the word "variant" appears; there are no variants');

if (errors.length) {
  console.error(errors.join('\n'));
  console.error(`\nbestiary: ${errors.length} error(s)`);
  process.exit(1);
}
console.log(`bestiary ok: ${list.length} creatures, ${themes.size} themes, ${archetypes.size} archetypes, ${featureTokens.size} feature tokens`);
