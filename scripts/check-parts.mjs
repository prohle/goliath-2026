// Parts-coverage check for task 3.7: every bestiary feature token maps to part functions in
// design/parts-map.md, every part is catalogued, the library is 150-200 parts, every part all 100
// creatures use exists in blender/parts.py or blender/parts_themes.py, and every creature has an
// exported glb in unity/Assets/Art/Creatures under the Quest budget of 20,000 triangles.
// Usage: node scripts/check-parts.mjs   — exits 0 when coverage is complete.
import { existsSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const errors = [];
const fail = (m) => errors.push(m);

const creatures = JSON.parse(readFileSync(join(root, 'data/bestiary.json'), 'utf8')).creatures;
const md = readFileSync(join(root, 'design/parts-map.md'), 'utf8');
const py = ['blender/parts.py', 'blender/parts_themes.py'].map((f) => readFileSync(join(root, f), 'utf8')).join('\n');

const BUILT_IDS = new Set(creatures.map((c) => c.id));
const TRI_BUDGET = 20000;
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
for (const p of drownedParts) if (!defined.has(p)) fail(`part missing from the parts library: ${p}`);
for (const [p, e] of catalogue) {
  if (e.built !== defined.has(p)) fail(`catalogue says ${p} built=${e.built}, parts.py says ${defined.has(p)}`);
}
for (const p of defined) if (!catalogue.has(p)) fail(`parts.py defines ${p}, not in the catalogue`);

// every creature exported: read each glb's JSON chunk and count triangles from its accessors
function glbTriangles(path) {
  const buf = readFileSync(path);
  if (buf.readUInt32LE(0) !== 0x46546c67) throw new Error('not a glb');
  const len = buf.readUInt32LE(12);
  const gltf = JSON.parse(buf.subarray(20, 20 + len).toString('utf8'));
  let tris = 0;
  for (const mesh of gltf.meshes || []) {
    for (const prim of mesh.primitives) {
      const mode = prim.mode ?? 4;
      if (mode !== 4) throw new Error(`primitive mode ${mode}, expected triangles`);
      const acc = gltf.accessors[prim.indices ?? prim.attributes.POSITION];
      tris += acc.count / 3;
    }
  }
  return tris;
}
const counts = [];
for (const c of creatures) {
  const path = join(root, 'unity/Assets/Art/Creatures', `${String(c.id).padStart(3, '0')}.glb`);
  if (!existsSync(path)) { fail(`#${c.id} ${c.name}: no exported glb`); continue; }
  let tris;
  try { tris = glbTriangles(path); } catch (e) { fail(`#${c.id}: unreadable glb (${e.message})`); continue; }
  counts.push(tris);
  if (tris >= TRI_BUDGET) fail(`#${c.id} ${c.name}: ${tris} triangles, budget ${TRI_BUDGET}`);
}

const families = new Set([...catalogue.values()].map((e) => e.family));
console.log(`tokens=${tokens} mapped=${tokens - unmapped.length} unmapped=${unmapped.length} parts=${catalogue.size} ` +
  `families=${families.size} built=${defined.size} used_parts=${drownedParts.size}`);
console.log(`glbs=${counts.length}/${creatures.length} tris_min=${Math.min(...counts)} tris_max=${Math.max(...counts)} budget<${TRI_BUDGET}`);
if (errors.length) {
  errors.forEach((e) => console.error('FAIL ' + e));
  process.exit(1);
}
console.log('OK parts coverage');
