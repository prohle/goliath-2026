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

// --- 2.1: the horde ---
const bundle = async (entry) =>
  import(
    'data:text/javascript;base64,' +
      Buffer.from(
        (await build({ entryPoints: [entry], bundle: true, format: 'esm', platform: 'node', write: false, logLevel: 'silent' }))
          .outputFiles[0].text,
      ).toString('base64')
  );
const W = await bundle('src/waves.ts');
const comp = [1, 2, 3, 4, 5].map((n) => `w${n}=${W.waveSize(n)}`).join(' ');
assert.equal(W.waveSize(5), 16, 'wave 5 spawns 16 ghosts');
const t5 = W.spawnTimes(5);
assert.equal(t5.length, 16);
assert.ok(t5[0] === 0 && t5.at(-1) < 5000 && t5.at(-1) > 4000, 'wave 5 spawns over 5 s');
near(W.waveSpeedMul(5), Math.pow(1.04, 4));
console.log(`ok: wave composition ${comp}; wave 5 = 16 ghosts over ${(t5.at(-1) / 1000).toFixed(2)} s, speed x${W.waveSpeedMul(5).toFixed(3)}`);

let seed = 7;
const rnd = () => ((seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296);
const edges = new Set();
for (let i = 0; i < 5000; i++) {
  const p = W.spawnEdgePoint(rnd);
  edges.add(p.edge);
  assert.ok(p.y < 0.5 && p.edge !== 'top', 'no spawn on the top edge');
  assert.ok(Math.abs(p.x) === 1 || p.y === -1, 'spawn point is on the border');
}
assert.deepEqual([...edges].sort(), ['bottom', 'left', 'right']);
console.log('ok: 5000 spawn points, all on left/right/bottom, none on top');

const g1 = W.makeMarchGhost(0, -10, 1, () => 0);
const g2 = W.makeMarchGhost(0, -10, 1, () => 0.5);
g2.speed = g1.speed;
for (let i = 0; i < 60; i++) { W.stepGhost(g1, 1 / 60, 0, 5); W.stepGhost(g2, 1 / 60, 0, 5); }
assert.ok(Math.hypot(g1.x - g2.x, g1.z - g2.z) > 0.01, 'same target, different drift');
for (let i = 0; i < 60 * 30; i++) W.stepGhost(g1, 1 / 60, 0, 5);
assert.equal(g1.idle, true, 'ghost idles at reach distance');
assert.ok(Math.hypot(g1.bx, g1.bz - 5) >= W.GHOST_REACH_DIST - 1e-6, 'ghost stops at reach distance');
console.log('ok: drift separates ghosts with one target; ghost idles at GHOST_REACH_DIST');

const dir = new W.WaveDirector();
let spawned = 0;
for (let ms = 0; ms < 6000; ms += 16) spawned += dir.update(16);
assert.equal(spawned, 8, 'wave 1 = 8 ghosts');
assert.equal(dir.wave, 1);
dir.killed(8);
let n2 = 0;
for (let ms = 0; ms < 1900; ms += 16) n2 += dir.update(16);
assert.equal(dir.wave, 1, 'pause holds the next wave');
for (let ms = 0; ms < 400; ms += 16) dir.update(16);
assert.equal(dir.wave, 2, 'wave 2 follows the 2 s pause');
console.log('ok: wave ends when all dead, 2 s pause, next wave');

const H = await bundle('src/hash.ts');
const F = await bundle('src/flick.ts');
const hash = new H.ScreenHash();
hash.begin();
const targets = [];
for (let i = 0; i < 100; i++) {
  const x = (i % 10) * 190 + 40, y = Math.floor(i / 10) * 100 + 40;
  hash.add(x, y, 30);
  targets.push({ pos: { x, y }, size: 30 });
}
const sk = { start: { x: 0, y: 40 }, end: { x: 150, y: 40 } };
const viaHash = F.sweepHash(sk, hash).sort((a, b) => a - b);
const brute = F.sweepCapsule(sk, targets);
assert.deepEqual(viaHash, brute, 'hash sweep matches brute force');
assert.ok(hash.lastScanned <= 10, `sweep scanned ${hash.lastScanned} of 100`);
const mainSrc = (await import('node:fs')).readFileSync('src/main.ts', 'utf8');
assert.ok(mainSrc.includes('sweepHash(') && !mainSrc.includes('sweepCapsule('), 'main sweeps through the hash');
console.log(`ok: sweep scanned ${hash.lastScanned}/100 ghosts, same hits as brute force; main uses the hash`);

// --- registry: 100 ghost variants (frozen) ---
const RG = await bundle('src/registry.ts');
const REG = RG.REGISTRY;
const BODIES = ['hood', 'blob', 'skull', 'tall', 'squat', 'spindly', 'crowned', 'horned'];
const ABILITIES = ['march', 'arrow', 'fireball', 'fast-dodge', 'splitter', 'healer', 'tank', 'bomber'];
assert.equal(REG.length, 100, 'registry has exactly 100 entries');
const ids = new Set(REG.map((v) => v.id));
assert.equal(ids.size, 100, 'ids are unique');
for (let i = 1; i <= 100; i++) assert.ok(ids.has(i), `id ${i} present`);
const names = new Set();
const bodyCount = Object.fromEntries(BODIES.map((b) => [b, 0]));
const abilCount = Object.fromEntries(ABILITIES.map((a) => [a, 0]));
const hueBand = new Array(12).fill(0);
let hp5 = 0;
for (const v of REG) {
  const where = `registry id ${v.id}`;
  assert.deepEqual(
    Object.keys(v).sort(),
    ['ability', 'body', 'emissive', 'hp', 'hue', 'id', 'name', 'opacity', 'size', 'speed'],
    `${where}: shape`,
  );
  assert.equal(typeof v.name, 'string', `${where}: name is a string`);
  assert.equal(v.name.trim().split(/\s+/).length, 2, `${where}: name is two words`);
  const key = v.name.toLowerCase();
  assert.ok(!names.has(key), `${where}: duplicate name "${v.name}"`);
  names.add(key);
  assert.ok(BODIES.includes(v.body), `${where}: body ${v.body}`);
  assert.ok(ABILITIES.includes(v.ability), `${where}: ability ${v.ability}`);
  assert.ok(v.hue >= 0 && v.hue <= 360, `${where}: hue range`);
  assert.ok(v.emissive >= 0.2 && v.emissive <= 1.0, `${where}: emissive range`);
  assert.ok(v.opacity >= 0.5 && v.opacity <= 0.9, `${where}: opacity range`);
  assert.ok(v.size >= 0.5 && v.size <= 2.2, `${where}: size range`);
  assert.ok(Number.isInteger(v.hp) && v.hp >= 1 && v.hp <= 5, `${where}: hp 1..5`);
  assert.ok(v.speed >= 0.6 && v.speed <= 1.4, `${where}: speed range`);
  bodyCount[v.body]++;
  abilCount[v.ability]++;
  hueBand[Math.min(11, Math.floor(v.hue / 30))]++;
  if (v.hp === 5) {
    hp5++;
    assert.ok(v.size >= 2.0, `${where}: hp 5 is a mini-boss (size >= 2.0)`);
    assert.ok(v.speed <= 0.7, `${where}: hp 5 is slow (speed <= 0.7)`);
  }
}
for (const b of BODIES) assert.ok(bodyCount[b] >= 8, `body ${b} >= 8 (has ${bodyCount[b]})`);
for (const a of ABILITIES) assert.ok(abilCount[a] >= 8, `ability ${a} >= 8 (has ${abilCount[a]})`);
hueBand.forEach((n, b) => assert.ok(n >= 6, `hue band ${b * 30}-${b * 30 + 29} >= 6 (has ${n})`));
assert.equal(hp5, 5, 'exactly 5 hp-5 mini-bosses');
const hpDist = [1, 2, 3, 4, 5].map((h) => REG.filter((v) => v.hp === h).length);
console.log(`ok: registry 100 entries; bodies ${BODIES.map((b) => bodyCount[b]).join('/')}; abilities ${ABILITIES.map((a) => abilCount[a]).join('/')}; hp ${hpDist.join('/')}; min hue band ${Math.min(...hueBand)}`);
