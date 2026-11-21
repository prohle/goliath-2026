// Smoke check: bundle the pure ghost module, assert on it, then run the real build.
import { build } from 'esbuild';
import { spawnSync } from 'node:child_process';
import assert from 'node:assert/strict';

const out = await build({
  entryPoints: ['src/ghost.ts'],
  bundle: true,
  format: 'esm',
  platform: 'node',
  write: false,
  logLevel: 'silent',
});
const url = 'data:text/javascript;base64,' + Buffer.from(out.outputFiles[0].text).toString('base64');
const { createGhost, triangleCount } = await import(url);

const g = createGhost();
assert.ok(g.root && g.root.children.length > 0, 'ghost mesh constructed');
const tris = triangleCount(g.root);
assert.ok(tris < 200, `triangle count ${tris} must be < 200`);
assert.equal(g.material.transparent, true, 'material is transparent');
console.log(`ok: ghost constructed, ${tris} triangles, transparent material`);

const r = spawnSync('npm', ['run', 'build', '--silent'], { stdio: 'inherit' });
assert.equal(r.status, 0, 'build exits 0');
console.log('ok: build exits 0');
