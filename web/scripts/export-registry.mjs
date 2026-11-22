// Emit the frozen ghost registry as data/registry.json, the shared source of truth for Blender
// and Unity. Node 24 strips the TypeScript types on import. Validates the parameter space first.
import { writeFileSync, mkdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, resolve } from 'node:path';
import { REGISTRY } from '../src/registry.ts';

const BODIES = ['hood', 'blob', 'skull', 'tall', 'squat', 'spindly', 'crowned', 'horned', 'crawler'];
const errors = [];
const ids = new Set();
for (const g of REGISTRY) {
  const at = `ghost ${g.id} (${g.name})`;
  if (ids.has(g.id)) errors.push(`${at}: duplicate id`);
  ids.add(g.id);
  if (g.name.trim().split(/\s+/).length !== 2) errors.push(`${at}: name is not two words`);
  if (!BODIES.includes(g.body)) errors.push(`${at}: unknown body ${g.body}`);
  if (!(g.hp >= 1 && g.hp <= 5)) errors.push(`${at}: hp ${g.hp} outside 1-5`);
  if (!(g.size >= 0.5 && g.size <= 2.2)) errors.push(`${at}: size ${g.size} outside 0.5-2.2`);
  if (!(g.opacity >= 0.5 && g.opacity <= 0.9)) errors.push(`${at}: opacity outside 0.5-0.9`);
  if (!(g.emissive >= 0.2 && g.emissive <= 1.0)) errors.push(`${at}: emissive outside 0.2-1.0`);
  if (!(g.hue >= 0 && g.hue <= 360)) errors.push(`${at}: hue outside 0-360`);
}
if (REGISTRY.length !== 100) errors.push(`registry has ${REGISTRY.length} variants, expected 100`);
for (let i = 1; i <= 100; i++) if (!ids.has(i)) errors.push(`id ${i} missing`);
if (errors.length) {
  console.error(errors.join('\n'));
  process.exit(1);
}

const out = resolve(dirname(fileURLToPath(import.meta.url)), '../../data/registry.json');
mkdirSync(dirname(out), { recursive: true });
const rows = REGISTRY.map((g) => '    ' + JSON.stringify(g)).join(',\n');
writeFileSync(out, `{\n  "frozen": true,\n  "count": ${REGISTRY.length},\n  "ghosts": [\n${rows}\n  ]\n}\n`);
console.log(`ok: ${REGISTRY.length} ghosts -> ${out}`);
