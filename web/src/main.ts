import {
  AmbientLight,
  Color,
  DirectionalLight,
  Fog,
  DoubleSide,
  InstancedMesh,
  Matrix4,
  Mesh,
  MeshBasicMaterial,
  Plane,
  Raycaster,
  RingGeometry,
  MeshStandardMaterial,
  PerspectiveCamera,
  PlaneGeometry,
  Quaternion,
  PointLight,
  Scene,
  Vector2,
  Vector3,
  WebGLRenderer,
} from 'three';
import {
  FIST_THUD_OCTAVES_BELOW_MULTI,
  FLASH_BOOST,
  FLASH_RED_MS,
  Fist,
  barSpec,
  fistShake,
  flashAmount,
  flinchOffset,
  hitGhost,
  isBossWave,
  ringState,
  smash,
  waveVariants,
  zoomScale,
  type Damageable,
} from './combat';
import type { GhostVariant } from './registry';
import { createHordeMeshes, ghostMatrix, HORDE_CAPACITY } from './horde';
import { ScreenHash } from './hash';
import {
  SPAWN_MAX_DIST,
  WaveDirector,
  makeMarchGhost,
  spawnEdgePoint,
  stepGhost,
  type MarchGhost,
} from './waves';
import {
  MULTI_KILL,
  PARTICLE_CAPACITY,
  PARTICLE_LIFE_MS,
  ParticleSystem,
  killLabel,
  playThud,
  popScale,
  POINTS_PER_KILL,
    shakeAmplitude,
  squashScale,
  type AudioCtxLike,
} from './juice';
import {
  FLICK_TRAIL_MS,
  FLICK_WINDOW_MS,
  sampleStroke,
  sweepHash,
  type Vec2,
} from './flick';

const canvas = document.getElementById('c') as HTMLCanvasElement;
const renderer = new WebGLRenderer({ canvas, antialias: true });
renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));

const scene = new Scene();
scene.background = new Color(0x05070a);
scene.fog = new Fog(0x05070a, 6, 22);

const camera = new PerspectiveCamera(55, 1, 0.1, 60);
camera.position.set(0, 1.8, 5);
camera.lookAt(0, 1.2, 0);
camera.updateMatrixWorld(); // static camera: matrices valid before the first frame

const ground = new Mesh(
  new PlaneGeometry(80, 80),
  new MeshStandardMaterial({ color: 0x10151a, roughness: 1 }),
);
ground.rotation.x = -Math.PI / 2;
scene.add(ground);

scene.add(new AmbientLight(0x223040, 0.6));
const key = new DirectionalLight(0xa8c4ff, 1.2);
key.position.set(3, 6, 4);
scene.add(key);
const glow = new PointLight(0x66ffaa, 8, 8);
glow.position.set(0, 2.6, 1.5);
scene.add(glow);

const horde = createHordeMeshes();
scene.add(horde.body, horde.eyes);

interface HordeGhost extends MarchGhost, Damageable {
  bobT: number;
  size: number; // from the registry: scales the mesh, the hit circle and the bar
  boss: boolean;
}
const ghosts: HordeGhost[] = [];
const director = new WaveDirector();
const hash = new ScreenHash();
const idleEl = document.getElementById('idle')!;
const waveEl = document.getElementById('wave')!;

// one shared particle system: 12 quads per kill, one InstancedMesh
const particles = new ParticleSystem();
const quads = new InstancedMesh(
  new PlaneGeometry(0.12, 0.12),
  new MeshBasicMaterial({ color: 0xcfffe0, transparent: true, opacity: 0.9, depthWrite: false }),
  PARTICLE_CAPACITY,
);
quads.frustumCulled = false;
quads.count = 0;
scene.add(quads);
const mtx = new Matrix4();
const camQ = new Quaternion();
const pPos = new Vector3();
const pScl = new Vector3();
function drawParticles(): void {
  camQ.copy(camera.quaternion);
  let n = 0;
  for (let i = 0; i < PARTICLE_CAPACITY; i++) {
    const a = particles.age[i];
    if (a < 0) continue;
    const s = 1 - a / PARTICLE_LIFE_MS; // fade by shrinking
    pPos.set(particles.x[i], particles.y[i], particles.z[i]);
    pScl.set(s, s, s);
    quads.setMatrixAt(n++, mtx.compose(pPos, camQ, pScl));
  }
  quads.count = n;
  quads.instanceMatrix.needsUpdate = true;
}

// --- life bars: ONE InstancedMesh, two quads (back, fill) per damaged ghost, per-instance colour ---
const bars = new InstancedMesh(
  new PlaneGeometry(1, 1),
  new MeshBasicMaterial({ color: 0xffffff, transparent: true, depthTest: false, depthWrite: false }),
  HORDE_CAPACITY * 2,
);
bars.frustumCulled = false;
bars.renderOrder = 10;
bars.count = 0;
scene.add(bars);
const barCol = new Color();
const barPos = new Vector3();
const barRight = new Vector3();
const barScl = new Vector3();
function drawBars(): void {
  let n = 0;
  for (const g of ghosts) {
    if (g.dyingAt >= 0) continue;
    const b = barSpec(g.hp, g.maxHp, g.size);
    if (!b) continue;
    barPos.set(g.x, b.y, g.z);
    barScl.set(b.width + 0.03, b.height + 0.03, 1);
    bars.setMatrixAt(n, mtx.compose(barPos, camQ, barScl));
    bars.setColorAt(n++, barCol.setHex(0x101010));
    barRight.set(-(b.width - b.fillWidth) / 2, 0, 0).applyQuaternion(camQ);
    barPos.add(barRight);
    barScl.set(b.fillWidth, b.height, 1);
    bars.setMatrixAt(n, mtx.compose(barPos, camQ, barScl));
    bars.setColorAt(n++, barCol.setHex(b.color));
  }
  bars.count = n;
  bars.instanceMatrix.needsUpdate = true;
  if (bars.instanceColor) bars.instanceColor.needsUpdate = true;
}

// --- audio: created on the first pointerdown (browser gesture rule) ---
let audio: AudioContext | null = null;
function thud(multi: boolean, octavesDown = 0): void {
  if (!audio) return;
  if (audio.state === 'suspended') void audio.resume();
  playThud(audio as unknown as AudioCtxLike, multi, octavesDown);
}

// --- kill juice state ---
let shakeAt = -1e9;
let shakeMulti = false;
let popAt = -1e9;
let lastFrame = performance.now();
function floatText(text: string, at: Vec2, multi: boolean): void {
  const el = document.createElement('div');
  el.textContent = text;
  el.style.cssText = `position:fixed;left:${at.x}px;top:${at.y}px;transform:translate(-50%,-50%);
    font:800 ${multi ? 34 : 26}px system-ui,sans-serif;color:${multi ? '#ffe36b' : '#e6fff0'};
    text-shadow:0 0 10px #3f8;pointer-events:none;user-select:none`;
  document.body.appendChild(el);
  const anim = el.animate(
    [
      { transform: 'translate(-50%,-50%)', opacity: 1 },
      { transform: 'translate(-50%,-190%)', opacity: 0 },
    ],
    { duration: 700, easing: 'ease-out' },
  );
  anim.onfinish = () => el.remove();
}
/** Score and juice for ghosts that just died. `fistKill`: base points only, never BANISHED. */
function scoreKills(ids: number[], fistKill: boolean): void {
  const now = performance.now();
  const multi = !fistKill && ids.length >= MULTI_KILL;
  for (const i of ids) particles.spawn(ghosts[i].x, 1.1 * ghosts[i].size, ghosts[i].z);
  popAt = now;
  score += ids.length * POINTS_PER_KILL;
  scoreEl.textContent = String(score);
  const label = fistKill ? `+${ids.length * POINTS_PER_KILL}` : killLabel(ids.length);
  floatText(label, { x: hash.xs[ids[0]], y: hash.ys[ids[0]] }, multi);
  if (!fistKill) {
    shakeAt = now;
    shakeMulti = multi;
    thud(multi);
  }
}
/** The flick's damage path: 1 damage each; flash + flinch on survivors, the old death at 0 HP. */
function flickGhosts(ids: number[]): void {
  const now = performance.now();
  const dead: number[] = [];
  for (const i of ids) if (hitGhost(ghosts[i], now) === 'kill') dead.push(i);
  if (dead.length) scoreKills(dead, false);
}
function resize(): void {
  const w = window.innerWidth;
  const h = window.innerHeight;
  renderer.setSize(w, h, false);
  camera.aspect = w / h;
  camera.updateProjectionMatrix();
}
window.addEventListener('resize', resize);
resize();

// --- the flick ---
const overlay = document.createElement('canvas');
overlay.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;pointer-events:none';
document.body.appendChild(overlay);
const ctx = overlay.getContext('2d')!;
const scoreEl = document.getElementById('score')!;
let score = 0;

interface Sample extends Vec2 {
  t: number;
}
let samples: Sample[] = [];
let pressed = false;
let trail: { a: Vec2; b: Vec2; t0: number } | null = null;

const v3 = new Vector3();
const spawnDir = new Vector3();
const PX_PER_UNIT_AT_1 = () => window.innerHeight / 2 / Math.tan((camera.fov * Math.PI) / 360);
const GHOST_RADIUS = 0.6; // world units, for the screen-space hit circle

/** Rebuild the screen hash from the live ghosts: O(ghosts) once per frame. */
function rebuildHash(): void {
  const w = window.innerWidth;
  const h = window.innerHeight;
  const k = PX_PER_UNIT_AT_1();
  hash.begin();
  for (const g of ghosts) {
    v3.set(g.x, 1.1 * g.size, g.z).applyMatrix4(camera.matrixWorldInverse);
    const depth = -v3.z;
    if (depth < 0.1 || g.dyingAt >= 0) {
      hash.add(0, 0, 0);
      continue;
    }
    v3.applyMatrix4(camera.projectionMatrix);
    hash.add(((v3.x + 1) / 2) * w, ((1 - v3.y) / 2) * h, (GHOST_RADIUS * g.size * k) / depth);
  }
}

/** A point on the left/right/bottom screen edge, dropped onto the ground. Never the top. */
let listWave = 0;
let variants: GhostVariant[] = [];
let spawnIdx = 0;
let bossAt = -1e9;
function spawnGhost(): void {
  if (ghosts.length >= HORDE_CAPACITY) {
    director.killed(); // over capacity: the ghost never existed
    return;
  }
  const e = spawnEdgePoint();
  spawnDir.set(e.x, e.y, 0.5).unproject(camera).sub(camera.position);
  const horiz = Math.hypot(spawnDir.x, spawnDir.z) || 1;
  const t = spawnDir.y < -0.02 ? -camera.position.y / spawnDir.y : Infinity;
  const dist = Math.min(t * horiz, SPAWN_MAX_DIST);
  const x = camera.position.x + (spawnDir.x / horiz) * dist;
  const z = camera.position.z + (spawnDir.z / horiz) * dist;
  if (listWave !== director.wave) {
    listWave = director.wave;
    variants = waveVariants(listWave);
    spawnIdx = 0;
  }
  const v = variants[spawnIdx++ % variants.length];
  const boss = isBossWave(listWave) && v.hp >= 5;
  if (boss) {
    bossAt = performance.now();
    thud(true); // bigger thud; the HUD wave counter zooms
  }
  ghosts.push({
    ...makeMarchGhost(x, z, director.wave),
    hp: v.hp,
    maxHp: v.hp,
    hitAt: -1e9,
    dyingAt: -1,
    bobT: Math.random() * 10,
    size: v.size,
    boss,
  });
}

function onMove(e: PointerEvent): void {
  if (!pressed) return;
  const now = e.timeStamp;
  samples.push({ x: e.clientX, y: e.clientY, t: now });
  while (samples.length > 2 && now - samples[0].t > FLICK_WINDOW_MS) samples.shift();
  if (samples.length < 2) return;
  const dt = (now - samples[0].t) / (samples.length - 1);
  const stroke = sampleStroke(samples, dt);
  if (!stroke.isFlick) return;
  samples = []; // one flick, one sweep
  trail = { a: stroke.start, b: stroke.end, t0: performance.now() };
  // same event handler: well inside 50 ms of stroke end
  const hit = sweepHash(stroke, hash).filter((i) => ghosts[i].dyingAt < 0);
  if (hit.length) flickGhosts(hit);
}
// --- the fist: right-click, or a second finger down. Never a double-click. ---
const fist = new Fist();
const fistEl = document.getElementById('fist')!;
const ring = new Mesh(
  new RingGeometry(0.9, 1, 48),
  new MeshBasicMaterial({ color: 0xe6fff0, transparent: true, depthWrite: false, side: DoubleSide }),
);
ring.rotation.x = -Math.PI / 2;
ring.position.y = 0.03;
ring.visible = false;
scene.add(ring);
let ringAt = -1e9;
let fistShakeAt = -1e9;
let redAt = -1e9;
const ray = new Raycaster();
const groundPlane = new Plane(new Vector3(0, 1, 0), 0);
const hitPt = new Vector3();
const ndc = new Vector2();
function fistAt(cx: number, cy: number): void {
  audio ??= new AudioContext();
  const now = performance.now();
  ray.setFromCamera(ndc.set((cx / window.innerWidth) * 2 - 1, 1 - (cy / window.innerHeight) * 2), camera);
  if (!ray.ray.intersectPlane(groundPlane, hitPt)) return; // aimed at the sky: nothing spent
  const killed = smash(ghosts, hitPt.x, hitPt.z, fist, now);
  if (!killed) {
    redAt = now;
    return;
  }
  ring.position.set(hitPt.x, 0.03, hitPt.z);
  ringAt = now;
  fistShakeAt = now;
  thud(true, FIST_THUD_OCTAVES_BELOW_MULTI);
  if (killed.length) scoreKills(killed, true);
}
window.addEventListener('contextmenu', (e) => e.preventDefault());
const touches = new Map<number, Vec2>();

canvas.addEventListener('pointerdown', (e) => {
  audio ??= new AudioContext();
  if (e.button === 2) {
    fistAt(e.clientX, e.clientY);
    return;
  }
  if (e.pointerType === 'touch') {
    touches.set(e.pointerId, { x: e.clientX, y: e.clientY });
    if (touches.size === 2) {
      const [a, b] = [...touches.values()];
      pressed = false;
      samples = [];
      fistAt((a.x + b.x) / 2, (a.y + b.y) / 2);
      return;
    }
    if (touches.size > 2) return;
  }
  pressed = true;
  samples = [{ x: e.clientX, y: e.clientY, t: e.timeStamp }];
});
const release = (e?: PointerEvent): void => {
  if (e) touches.delete(e.pointerId);
  pressed = false;
  samples = [];
};
window.addEventListener('pointerup', release);
window.addEventListener('pointercancel', release);
window.addEventListener('pointermove', onMove);

function drawTrail(now: number): void {
  const dpr = window.devicePixelRatio || 1;
  if (overlay.width !== innerWidth * dpr) {
    overlay.width = innerWidth * dpr;
    overlay.height = innerHeight * dpr;
  }
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, innerWidth, innerHeight);
  if (!trail) return;
  const age = now - trail.t0;
  if (age > FLICK_TRAIL_MS) {
    trail = null;
    return;
  }
  const { a, b } = trail;
  const mx = (a.x + b.x) / 2 + (a.y - b.y) * 0.15;
  const my = (a.y + b.y) / 2 + (b.x - a.x) * 0.15;
  ctx.globalAlpha = 1 - age / FLICK_TRAIL_MS;
  ctx.strokeStyle = '#e6fff0';
  ctx.shadowColor = '#3f8';
  ctx.shadowBlur = 12;
  ctx.lineWidth = 5;
  ctx.lineCap = 'round';
  ctx.beginPath();
  ctx.moveTo(a.x, a.y);
  ctx.quadraticCurveTo(mx, my, b.x, b.y);
  ctx.stroke();
  ctx.globalAlpha = 1;
}

renderer.setAnimationLoop((ms: number) => {
  const now = performance.now();
  const dt = Math.min(now - lastFrame, 50);
  lastFrame = now;
  const dtS = dt / 1000;
  for (let n = director.update(dt); n > 0; n--) spawnGhost();
  let idle = 0;
  for (let i = ghosts.length - 1; i >= 0; i--) {
    const g = ghosts[i];
    if (g.dyingAt >= 0 && !squashScale(now - g.dyingAt)) {
      director.killed();
      ghosts[i] = ghosts[ghosts.length - 1];
      ghosts.pop();
    }
  }
  ghosts.forEach((g, i) => {
    stepGhost(g, dtS, camera.position.x, camera.position.z);
    g.bobT += dtS;
    if (g.idle && g.dyingAt < 0) idle++;
    const sc = g.dyingAt >= 0 ? squashScale(now - g.dyingAt)! : { x: 1, y: 1, z: 1 };
    const yaw = Math.atan2(camera.position.x - g.x, camera.position.z - g.z);
    // flinch: a small knock away from the player, decaying
    const kb = flinchOffset(now - g.hitAt);
    const dx = g.x - camera.position.x;
    const dz = g.z - camera.position.z;
    const dl = Math.hypot(dx, dz) || 1;
    const m = ghostMatrix(g.x + (dx / dl) * kb, g.z + (dz / dl) * kb, yaw, g.bobT, g.idle, sc.x * g.size, sc.y * g.size, sc.z * g.size);
    horde.body.setMatrixAt(i, m);
    horde.eyes.setMatrixAt(i, m);
    // hit flash: a white pulse (instance colour boost on the lit, glowing body)
    const f = 1 + FLASH_BOOST * flashAmount(now - g.hitAt);
    horde.body.setColorAt(i, barCol.setRGB(f, f, f));
  });
  horde.body.count = horde.eyes.count = ghosts.length;
  horde.body.instanceMatrix.needsUpdate = horde.eyes.instanceMatrix.needsUpdate = true;
  if (horde.body.instanceColor) horde.body.instanceColor.needsUpdate = true;
  camera.updateMatrixWorld();
  drawBars();
  rebuildHash();
  idleEl.textContent = String(idle);
  waveEl.textContent = String(director.wave);
  waveEl.style.display = 'inline-block';
  waveEl.style.transform = `scale(${zoomScale(now - bossAt)})`;
  const charge = fist.charge(now);
  fistEl.style.setProperty('--p', `${Math.round(charge * 360)}deg`);
  fistEl.classList.toggle('cool', charge < 1);
  fistEl.classList.toggle('red', now - redAt < FLASH_RED_MS);
  const rs = ringState(now - ringAt);
  ring.visible = !!rs;
  if (rs) {
    ring.scale.set(rs.radius, rs.radius, 1);
    (ring.material as MeshBasicMaterial).opacity = rs.opacity;
  }
  particles.update(dt);
  drawParticles();
  const amp = Math.max(shakeAmplitude(now - shakeAt, shakeMulti), fistShake(now - fistShakeAt));
  const sx = amp ? (Math.random() * 2 - 1) * amp : 0;
  const sy = amp ? (Math.random() * 2 - 1) * amp : 0;
  const tf = amp ? `translate(${sx}px,${sy}px)` : '';
  canvas.style.transform = tf;
  overlay.style.transform = tf;
  const pop = popScale(now - popAt);
  scoreEl.style.display = 'inline-block';
  scoreEl.style.transform = `scale(${pop})`;
  renderer.render(scene, camera);
  drawTrail(performance.now());
});
