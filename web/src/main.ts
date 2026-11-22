import {
  AmbientLight,
  Color,
  DirectionalLight,
  Fog,
  InstancedMesh,
  Matrix4,
  Mesh,
  MeshBasicMaterial,
  MeshStandardMaterial,
  PerspectiveCamera,
  PlaneGeometry,
  Quaternion,
  PointLight,
  Scene,
  Vector3,
  WebGLRenderer,
} from 'three';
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

interface HordeGhost extends MarchGhost {
  dyingAt: number; // performance.now() of the kill, -1 = alive
  bobT: number;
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

// --- audio: created on the first pointerdown (browser gesture rule) ---
let audio: AudioContext | null = null;
function thud(multi: boolean): void {
  if (!audio) return;
  if (audio.state === 'suspended') void audio.resume();
  playThud(audio as unknown as AudioCtxLike, multi);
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
function killGhosts(ids: number[]): void {
  const now = performance.now();
  const multi = ids.length >= MULTI_KILL;
  for (const i of ids) {
    const g = ghosts[i];
    g.dyingAt = now;
    particles.spawn(g.x, 1.1, g.z);
  }
  shakeAt = now;
  shakeMulti = multi;
  popAt = now;
  thud(multi);
  score += ids.length * POINTS_PER_KILL;
  scoreEl.textContent = String(score);
  floatText(killLabel(ids.length), { x: hash.xs[ids[0]], y: hash.ys[ids[0]] }, multi);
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
    v3.set(g.x, 1.1, g.z).applyMatrix4(camera.matrixWorldInverse);
    const depth = -v3.z;
    if (depth < 0.1 || g.dyingAt >= 0) {
      hash.add(0, 0, 0);
      continue;
    }
    v3.applyMatrix4(camera.projectionMatrix);
    hash.add(((v3.x + 1) / 2) * w, ((1 - v3.y) / 2) * h, (GHOST_RADIUS * k) / depth);
  }
}

/** A point on the left/right/bottom screen edge, dropped onto the ground. Never the top. */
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
  ghosts.push({ ...makeMarchGhost(x, z, director.wave), dyingAt: -1, bobT: Math.random() * 10 });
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
  if (hit.length) killGhosts(hit);
}
canvas.addEventListener('pointerdown', (e) => {
  audio ??= new AudioContext();
  pressed = true;
  samples = [{ x: e.clientX, y: e.clientY, t: e.timeStamp }];
});
const release = (): void => {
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
    const m = ghostMatrix(g.x, g.z, yaw, g.bobT, g.idle, sc.x, sc.y, sc.z);
    horde.body.setMatrixAt(i, m);
    horde.eyes.setMatrixAt(i, m);
  });
  horde.body.count = horde.eyes.count = ghosts.length;
  horde.body.instanceMatrix.needsUpdate = horde.eyes.instanceMatrix.needsUpdate = true;
  camera.updateMatrixWorld();
  rebuildHash();
  idleEl.textContent = String(idle);
  waveEl.textContent = String(director.wave);
  particles.update(dt);
  drawParticles();
  const amp = shakeAmplitude(now - shakeAt, shakeMulti);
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
