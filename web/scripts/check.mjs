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

const fout = await build({
  entryPoints: ['src/flick.ts'],
  bundle: true,
  format: 'esm',
  platform: 'node',
  write: false,
  logLevel: 'silent',
});
const flick = await import(
  'data:text/javascript;base64,' + Buffer.from(fout.outputFiles[0].text).toString('base64')
);
const line = (n, dx, dy) => Array.from({ length: n }, (_, i) => ({ x: (dx * i) / (n - 1), y: (dy * i) / (n - 1) }));

// 150 px in 60 ms (5 samples, 15 ms apart) = 2.5 px/ms
const fast = flick.sampleStroke(line(5, 150, 0), 15);
assert.equal(fast.isFlick, true, 'fast short stroke classifies as flick');
console.log(`ok: flick classifies (${fast.length} px, ${fast.speed} px/ms)`);

// 300 px in 400 ms = 0.75 px/ms, and over the length cap
const drag = flick.sampleStroke(line(25, 300, 0), 16.7);
assert.equal(drag.isFlick, false, 'slow long drag does not classify');
const slowShort = flick.sampleStroke(line(6, 100, 0), 40);
assert.equal(slowShort.isFlick, false, 'slow short drag does not classify');
console.log(`ok: drag does not classify (${drag.speed.toFixed(2)} px/ms)`);

const stroke = { start: { x: 0, y: 0 }, end: { x: 150, y: 0 } };
const mk = (x, y) => ({ pos: { x, y }, size: 20 });
const hit = flick.sweepCapsule(stroke, [mk(20, 5), mk(75, -10), mk(140, 30), mk(75, 200)]);
assert.deepEqual(hit, [0, 1, 2], 'three ghosts on the stroke die, far ghost lives');
console.log('ok: sweep kills 3 on the stroke, spares 1 far off');

const r = spawnSync('npm', ['run', 'build', '--silent'], { stdio: 'inherit' });
assert.equal(r.status, 0, 'build exits 0');
console.log('ok: build exits 0');
