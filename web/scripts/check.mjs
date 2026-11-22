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
const BODIES = ['hood', 'blob', 'skull', 'tall', 'squat', 'spindly', 'crowned', 'horned', 'crawler'];
const CRAWLER_ABILITIES = ['march', 'fast-dodge', 'splitter', 'bomber', 'healer'];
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
  if (v.body === 'crawler') {
    assert.equal(v.hp, 2, `${where}: crawler hp 2`);
    assert.ok(v.speed <= 0.7, `${where}: crawler speed <= 0.7`);
    assert.ok(v.size >= 0.7 && v.size <= 1.1, `${where}: crawler size 0.7-1.1`);
    assert.ok(CRAWLER_ABILITIES.includes(v.ability), `${where}: crawler cannot have ${v.ability}`);
  }
  bodyCount[v.body]++;
  abilCount[v.ability]++;
  hueBand[Math.min(11, Math.floor(v.hue / 30))]++;
  if (v.hp === 5) {
    hp5++;
    assert.ok(v.size >= 2.0, `${where}: hp 5 is a mini-boss (size >= 2.0)`);
    assert.ok(v.speed <= 0.7, `${where}: hp 5 is slow (speed <= 0.7)`);
  }
}
for (const b of BODIES) assert.equal(bodyCount[b], b === 'crawler' ? 12 : 11, `body ${b} count (has ${bodyCount[b]})`);
{
  const fs = await import('node:fs');
  const json = JSON.parse(fs.readFileSync(new URL('../../data/registry.json', import.meta.url), 'utf8'));
  assert.deepEqual(json.ghosts, REG, 'data/registry.json matches src/registry.ts (run node scripts/export-registry.mjs)');
}
for (const a of ABILITIES) assert.ok(abilCount[a] >= 8, `ability ${a} >= 8 (has ${abilCount[a]})`);
hueBand.forEach((n, b) => assert.ok(n >= 6, `hue band ${b * 30}-${b * 30 + 29} >= 6 (has ${n})`));
assert.equal(hp5, 5, 'exactly 5 hp-5 mini-bosses');
const hpDist = [1, 2, 3, 4, 5].map((h) => REG.filter((v) => v.hp === h).length);
console.log(`ok: registry 100 entries; bodies ${BODIES.map((b) => bodyCount[b]).join('/')}; abilities ${ABILITIES.map((a) => abilCount[a]).join('/')}; hp ${hpDist.join('/')}; min hue band ${Math.min(...hueBand)}`);

// --- 2.5: HP, the life bar, seeded waves ---
const C = await bundle('src/combat.ts');
const mkG = (hp, x = 0, z = 0) => ({ hp, maxHp: hp, hitAt: -1e9, dyingAt: -1, x, z });

const g3 = mkG(3);
assert.equal(C.hitGhost(g3, 100), 'hit');
assert.equal(g3.hitAt, 100, 'first flick flinches');
assert.equal(C.hitGhost(g3, 200), 'hit');
assert.equal(g3.hitAt, 200, 'second flick flinches');
assert.equal(g3.hp, 1);
assert.equal(C.barSpec(g3.hp, g3.maxHp, 1).frac, 1 / 3, 'bar at 1/3');
assert.equal(g3.dyingAt, -1, 'still alive after two flicks');
assert.equal(C.hitGhost(g3, 300), 'kill');
assert.equal(g3.dyingAt, 300, 'dies on the third flick');
assert.equal(C.hitGhost(g3, 310), 'none', 'a dying ghost takes no more damage');
assert.ok(C.flashAmount(0) === 1 && C.flashAmount(80) === 0 && C.flinchOffset(0) === 0.1 && C.flinchOffset(150) === 0);
console.log('ok: hp-3 ghost: 2 flinches, bar 1/3, dies on flick 3');

assert.equal(C.barSpec(4, 4, 1), null, 'bar hidden at full hp');
const dmg = C.barSpec(3, 4, 1);
assert.ok(dmg && dmg.width <= 0.8 * 1 + 1e-9, 'bar visible after damage, no wider than the ghost');
assert.equal(C.barSpec(2, 2, 2.1), null);
assert.ok(C.barSpec(4, 5, 2.1).width <= 0.8 * 2.1 + 1e-9, 'bar scales with size, never wider');
assert.equal(C.barSpec(3, 5, 1).color, C.BAR_COLOR_GREEN, '3/5 green');
assert.equal(C.barSpec(2, 4, 1).color, C.BAR_COLOR_AMBER, '1/2 amber (50% is not > 50%)');
assert.equal(C.barSpec(2, 5, 1).color, C.BAR_COLOR_AMBER, '2/5 amber');
assert.equal(C.barSpec(1, 4, 1).color, C.BAR_COLOR_AMBER, '1/4 amber (25% boundary)');
assert.equal(C.barSpec(1, 5, 1).color, C.BAR_COLOR_RED, '1/5 red');
const mainTxt = (await import('node:fs')).readFileSync('src/main.ts', 'utf8');
assert.ok(/new InstancedMesh\(\s*new PlaneGeometry\(1, 1\)/.test(mainTxt) && !mainTxt.includes('new Sprite'), 'bars are one InstancedMesh');
console.log('ok: bar hidden at full, visible after damage, green/amber/red thresholds');

const waveIds = (n) => C.waveVariants(n).map((v) => v.id).join(',');
assert.equal(waveIds(7), waveIds(7), 'wave 7 is identical across calls');
assert.equal(C.waveVariants(7).length, W.waveSize(7));
for (let n = 1; n <= 40; n++) {
  const bosses = C.waveVariants(n).filter((v) => v.hp === 5).length;
  assert.equal(bosses, n % 5 === 0 ? 1 : 0, `wave ${n}: ${bosses} mini-boss(es)`);
}
const w7 = C.waveVariants(7).slice(0, 5).map((v) => `${v.name}(hp${v.hp})`).join(', ');
console.log(`ok: wave 7 seeded and stable; mini-boss only on waves 5,10,15...; wave 7 first 5: ${w7}`);

// --- 2.6: the fist ---
const f = new C.Fist();
const crowd = [mkG(1, 0, 0), mkG(2, 1, 0), mkG(3, -1, 0.5), mkG(4, 0.5, -1.5), mkG(5, 1.4, 1.4), mkG(3, 2.5, 0)];
const k = C.smash(crowd, 0, 0, f, 1000);
assert.deepEqual(k, [0, 1, 2, 3, 4], '5 ghosts in radius die, including the hp-5');
assert.ok(crowd.slice(0, 5).every((g) => g.hp === 0 && g.dyingAt === 1000 && g.byFist === true), 'instant, flagged as fist kills');
assert.equal(crowd[5].dyingAt, -1, 'ghost outside the radius lives');
assert.equal(crowd[5].hp, 3);
const again = [mkG(1, 0, 0)];
assert.equal(C.smash(again, 0, 0, f, 3999), null, 'second fist inside 3 s does nothing');
assert.equal(again[0].dyingAt, -1);
assert.deepEqual(C.smash(again, 0, 0, f, 4000), [0], 'fist is back at 3 s');
const hasFlickFlag = crowd.every((g) => g.byFist === undefined || g.byFist === true);
assert.ok(hasFlickFlag);
assert.ok(mainTxt.includes("addEventListener('contextmenu'") && mainTxt.includes('e.button === 2') && !mainTxt.includes('dblclick'), 'right-click, no double-click');
const fistScore = mainTxt.slice(mainTxt.indexOf('function scoreKills'), mainTxt.indexOf('function flickGhosts'));
assert.ok(fistScore.includes('fistKill ? `+${ids.length * POINTS_PER_KILL}`'), 'fist kills: base points, no BANISHED');
const thudFist = (() => {
  const ff = []; const p = () => ({ setValueAtTime: (v) => ff.push(v), exponentialRampToValueAtTime: (v) => ff.push(v) });
  const c = { currentTime: 0, destination: {}, createOscillator: () => ({ frequency: p(), connect() {}, start() {}, stop() {} }), createGain: () => ({ gain: { setValueAtTime() {}, exponentialRampToValueAtTime() {} }, connect() {} }) };
  j.playThud(c, true, C.FIST_THUD_OCTAVES_BELOW_MULTI);
  return ff.at(1);
})();
near(thudFist, j.THUD_HZ_MULTI * Math.SQRT1_2);
console.log(`ok: fist kills 5 in radius (incl. hp 5), spares 1 outside, cooldown holds 3 s; thud ${thudFist.toFixed(1)} Hz`);

// --- grumbles: the frozen lift corpus ---
const GG = await bundle('src/grumbles.ts');
const GRUMBLE_LIST = GG.GRUMBLES;
const MOMENTS = ['lifted', 'held', 'dropped', 'thrown', 'killed'];
const BODY_TYPES = ['hood', 'blob', 'skull', 'tall', 'squat', 'spindly', 'crowned', 'horned'];
const BOSSES = ['GRAVE GUS', 'BONE BARON', 'BANSHEE BILL', 'MUMMY MOOSE', 'GRAVY SHERYL'];
assert.equal(GRUMBLE_LIST.length, 155, 'grumbles: 155 entries');
const momentCount = Object.fromEntries(MOMENTS.map((m) => [m, 0]));
const seenLines = new Set();
for (const g of GRUMBLE_LIST) {
  assert.ok(MOMENTS.includes(g.moment), `grumble moment ${g.moment}`);
  assert.ok([...BODY_TYPES, 'any'].includes(g.body), `grumble body ${g.body}`);
  const words = g.line.trim().split(/\s+/).length;
  assert.ok(words <= 12, `grumble "${g.line}" is ${words} words (max 12)`);
  const key = g.line.toLowerCase();
  assert.ok(!seenLines.has(key), `grumble duplicate: "${g.line}"`);
  seenLines.add(key);
  momentCount[g.moment]++;
}
for (const m of MOMENTS) {
  const want = m === 'lifted' ? 35 : 30; // lifted = 30 generic + 5 mini-boss lines
  assert.equal(momentCount[m], want, `grumbles: ${m} has ${momentCount[m]}, want ${want}`);
}
for (const boss of BOSSES) {
  const hit = GRUMBLE_LIST.find((g) => g.moment === 'lifted' && g.body === 'any' && g.line.includes(boss));
  assert.ok(hit, `grumbles: mini-boss line for ${boss} present`);
}
for (const m of MOMENTS) {
  const generic = GRUMBLE_LIST.filter((g) => g.moment === m && !BOSSES.some((b) => g.line.includes(b)));
  assert.equal(generic.length, 30, `grumbles: ${m} has 30 generic lines`);
  const anyCount = generic.filter((g) => g.body === 'any').length;
  assert.ok(anyCount <= 2, `grumbles: ${m} has ${anyCount} any-lines (max 2)`);
  for (const b of BODY_TYPES) {
    const n = generic.filter((g) => g.body === b).length;
    assert.ok(n >= 3 && n <= 4, `grumbles: ${m} body ${b} has ${n} (want 3-4)`);
  }
}
console.log(`ok: grumbles ${GRUMBLE_LIST.length} lines; ${MOMENTS.map((m) => `${m} ${momentCount[m]}`).join(', ')}; all <= 12 words, no duplicates, 5 mini-boss lines`);

// --- Unity parity: C# structure, and every default tagged `// web: <file> <NAME>` equals the web constant ---
{
  const fs = await import('node:fs');
  const scripts = new URL('../../unity/Assets/Scripts/', import.meta.url);
  const readme = new URL('../../unity/README-ASSEMBLY.md', import.meta.url);
  if (fs.existsSync(scripts)) {
    const srcCache = {};
    const webConst = (file, name) => {
      const src = (srcCache[file] ??= fs.readFileSync(new URL(`../src/${file}`, import.meta.url), 'utf8'));
      if (name === 'camera.fov') return Number(src.match(/new PerspectiveCamera\(\s*([\d.]+)/)?.[1]);
      const m = src.match(new RegExp(`\\bconst ${name}\\s*=\\s*(-?[\\d.]+)\\s*;`));
      return m ? Number(m[1]) : undefined;
    };
    const guide = fs.readFileSync(readme, 'utf8');
    const files = fs.readdirSync(scripts).filter((f) => f.endsWith('.cs'));
    let tagged = 0;
    for (const f of files) {
      const text = fs.readFileSync(new URL(f, scripts), 'utf8');
      const code = text
        .replace(/\/\*[\s\S]*?\*\//g, '')
        .replace(/\/\/.*$/gm, '')
        .replace(/\$?@?"(?:\\.|[^"\\])*"/g, '""')
        .replace(/'(?:\\.|[^'\\])'/g, "''");
      for (const [o, c] of ['{}', '()', '[]']) {
        assert.equal(code.split(o).length, code.split(c).length, `unity ${f}: unbalanced ${o}${c}`);
      }
      const cls = f.replace(/\.cs$/, '');
      assert.ok(new RegExp(`\\b(class|struct) ${cls}\\b`).test(code), `unity ${f}: declares ${cls}`);
      assert.ok(guide.includes(cls), `unity README-ASSEMBLY names ${cls}`);
      for (const m of text.matchAll(/=\s*(-?[\d.]+)f?\s*;\s*\/\/ web: (\S+) (\S+)/g)) {
        const want = webConst(m[2], m[3]);
        assert.ok(Number.isFinite(want), `unity ${f}: web constant ${m[2]} ${m[3]} not found`);
        assert.ok(Math.abs(Number(m[1]) - want) < 1e-9, `unity ${f}: ${m[3]} = ${m[1]}, web says ${want}`);
        tagged++;
      }
      for (const m of code.matchAll(/\[SerializeField\]\s+(?:Material|Transform|GameObject)\s+(\w+)/g)) {
        assert.ok(guide.includes(m[1]), `unity README-ASSEMBLY names the ${cls}.${m[1]} reference`);
      }
    }
    assert.ok(tagged >= 30, `unity: only ${tagged} tagged web constants`);
    console.log(`ok: unity ${files.length} C# files balanced and named in README-ASSEMBLY; ${tagged} defaults equal their web constants`);
  }
}
