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

const jout = await build({
  entryPoints: ['src/juice.ts'],
  bundle: true,
  format: 'esm',
  platform: 'node',
  write: false,
  logLevel: 'silent',
});
const j = await import(
  'data:text/javascript;base64,' + Buffer.from(jout.outputFiles[0].text).toString('base64')
);
const near = (a, b) => assert.ok(Math.abs(a - b) < 1e-6, `${a} ~ ${b}`);

// squash: two phases, then gone
const s0 = j.squashScale(0);
near(s0.y, 1); near(s0.x, 1);
const s120 = j.squashScale(120);
near(s120.y, 0.1); near(s120.x, 1.6); near(s120.z, 1.6);
const s60 = j.squashScale(60);
assert.ok(s60.y < 1 && s60.y > 0.1 && s60.x > 1 && s60.x < 1.6, 'mid squash is between');
const s185 = j.squashScale(185);
assert.ok(s185.y < 0.1 && s185.x < 1.6 && s185.x > 0, 'phase 2 shrinks toward 0');
assert.equal(j.squashScale(250), null, 'gone at 250 ms');
console.log('ok: squash 1 -> (1.6, 0.1, 1.6) in 120 ms, -> 0 by 250 ms');

// particles: 12 spawn, none after 400 ms
const ps = new j.ParticleSystem();
ps.spawn(0, 1, 0);
assert.equal(ps.alive, 12, '12 particles spawn');
for (let t = 0; t < 400; t += 16) ps.update(16);
assert.equal(ps.alive, 0, 'no particles after 400 ms');
console.log('ok: 12 particles spawn, 0 remain after 400 ms');

// audio: fake context records the thud
const fake = () => {
  const log = { starts: 0, freqs: [], gains: [] };
  const param = (arr) => ({
    setValueAtTime: (v) => arr.push(v),
    exponentialRampToValueAtTime: (v) => arr.push(v),
  });
  return {
    log,
    ctx: {
      currentTime: 0,
      destination: {},
      createOscillator: () => ({
        type: '',
        frequency: param(log.freqs),
        connect() {},
        start: () => log.starts++,
        stop() {},
      }),
      createGain: () => ({ gain: param(log.gains), connect() {} }),
    },
  };
};
const a = fake();
j.playThud(a.ctx, false);
const b = fake();
j.playThud(b.ctx, true);
assert.equal(a.log.starts, 1, 'thud fires on kill');
assert.equal(a.log.freqs.at(-1), 70, 'single-kill thud settles at 70 Hz');
assert.ok(b.log.freqs.at(-1) < a.log.freqs.at(-1), 'multi-kill is lower');
near(b.log.freqs.at(-1) / a.log.freqs.at(-1), 2 / 3);
assert.ok(b.log.gains[0] > a.log.gains[0], 'multi-kill is louder');
console.log('ok: thud fires; multi-kill is a fifth lower and louder');

const r = spawnSync('npm', ['run', 'build', '--silent'], { stdio: 'inherit' });
assert.equal(r.status, 0, 'build exits 0');
console.log('ok: build exits 0');
