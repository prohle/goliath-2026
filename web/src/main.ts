import {
  AmbientLight,
  Color,
  DirectionalLight,
  Fog,
  Mesh,
  MeshStandardMaterial,
  PerspectiveCamera,
  PlaneGeometry,
  PointLight,
  Scene,
  Vector3,
  WebGLRenderer,
} from 'three';
import { animateGhost, createGhost } from './ghost';
import {
  FLICK_TRAIL_MS,
  FLICK_WINDOW_MS,
  sampleStroke,
  sweepCapsule,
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

const ghost = createGhost();
scene.add(ghost.root);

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
const RESPAWN_MS = 1000; // 1.2-only scaffold; waves arrive in 2.1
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
let respawnAt = 0;
let trail: { a: Vec2; b: Vec2; t0: number } | null = null;

const centre = new Vector3();
function ghostTarget(): { pos: Vec2; size: number } {
  const w = window.innerWidth;
  const h = window.innerHeight;
  const proj = (v: Vector3): Vec2 => {
    const p = v.clone().project(camera);
    return { x: ((p.x + 1) / 2) * w, y: ((1 - p.y) / 2) * h };
  };
  centre.set(0, 1.1, 0);
  const c = proj(centre);
  const e = proj(centre.clone().add(new Vector3(0.6, 0, 0)));
  return { pos: c, size: Math.abs(e.x - c.x) };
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
  if (ghost.root.visible && sweepCapsule(stroke, [ghostTarget()]).length) {
    ghost.root.visible = false; // same event handler: well inside 50 ms of stroke end
    respawnAt = performance.now() + RESPAWN_MS;
    scoreEl.textContent = String(++score);
  }
}
canvas.addEventListener('pointerdown', (e) => {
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
  if (!ghost.root.visible && performance.now() >= respawnAt) ghost.root.visible = true;
  animateGhost(ghost, ms / 1000);
  renderer.render(scene, camera);
  drawTrail(performance.now());
});
