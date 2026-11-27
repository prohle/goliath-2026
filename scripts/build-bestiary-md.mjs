// Writes design/bestiary.md from data/bestiary.json so the book and the data cannot drift.
// Usage: node scripts/build-bestiary-md.mjs
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const { creatures } = JSON.parse(readFileSync(join(root, 'data/bestiary.json'), 'utf8'));

const out = [
  '# GOLIATH — the bestiary',
  '',
  'One hundred dead, each designed on its own. This book is the spec: Blender builds what is written',
  'here and Unity moves it the way it is written here. `data/bestiary.json` is the compiled form;',
  'this file is generated from it by `scripts/build-bestiary-md.mjs` and checked by',
  '`scripts/check-bestiary.mjs`.',
  '',
];
let theme = null;
for (const c of creatures) {
  if (c.theme !== theme) {
    theme = c.theme;
    const first = String(c.id).padStart(3, '0');
    const last = String(c.id + 9).padStart(3, '0');
    out.push(`## ${theme} (${first}–${last})`, '');
  }
  out.push(
    `### ${String(c.id).padStart(3, '0')} — ${c.name}`,
    `**Appearance:** ${c.text.appearance}`,
    `**Colour:** ${c.text.colour}`,
    `**Movement:** ${c.text.movement}`,
    `**Death:** ${c.text.death}`,
  );
  // Brief 49: the featured ghosts of story mode carry a history, a confession and their taunts
  if (c.backstory) {
    out.push(
      `**Featured in story setting ${c.featured}.** **Backstory:** ${c.backstory.join(' ')}`,
      `**Confession (held upside down):** ${c.confession}`,
      `**Taunts:** ${c.taunts.map((t) => `"${t}"`).join(' / ')}`,
    );
  }
  out.push('');
}
mkdirSync(join(root, 'design'), { recursive: true });
writeFileSync(join(root, 'design/bestiary.md'), out.join('\n'));
console.log(`wrote design/bestiary.md (${creatures.length} entries)`);
