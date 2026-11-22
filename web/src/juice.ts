// Juice constants and pure helpers (no three.js, so the check harness can run them in node).

export const SQUASH_IN_MS = 120; // Y -> 0.1, XZ -> 1.6
export const SQUASH_OUT_MS = 130; // all axes -> 0
export const SQUASH_Y = 0.1;
export const SQUASH_XZ = 1.6;

/** Scale of a dying ghost `ms` after the kill; null once it has popped out of existence. */
export function squashScale(ms: number): { x: number; y: number; z: number } | null {
  if (ms < 0) ms = 0;
  if (ms >= SQUASH_IN_MS + SQUASH_OUT_MS) return null;
  if (ms <= SQUASH_IN_MS) {
    const k = ms / SQUASH_IN_MS;
    const xz = 1 + (SQUASH_XZ - 1) * k;
    return { x: xz, y: 1 + (SQUASH_Y - 1) * k, z: xz };
  }
  const k = 1 - (ms - SQUASH_IN_MS) / SQUASH_OUT_MS;
  return { x: SQUASH_XZ * k, y: SQUASH_Y * k, z: SQUASH_XZ * k };
}

// --- particles: one shared system ---
export const PARTICLES_PER_KILL = 12;
export const PARTICLE_LIFE_MS = 300;
export const PARTICLE_CAPACITY = 512;

export class ParticleSystem {
  readonly x = new Float32Array(PARTICLE_CAPACITY);
  readonly y = new Float32Array(PARTICLE_CAPACITY);
  readonly z = new Float32Array(PARTICLE_CAPACITY);
  readonly vx = new Float32Array(PARTICLE_CAPACITY);
  readonly vy = new Float32Array(PARTICLE_CAPACITY);
  readonly vz = new Float32Array(PARTICLE_CAPACITY);
  readonly age = new Float32Array(PARTICLE_CAPACITY); // ms; <0 = free
  constructor() {
    this.age.fill(-1);
  }
  spawn(x: number, y: number, z: number, n = PARTICLES_PER_KILL, rand: () => number = Math.random): void {
    let made = 0;
    for (let i = 0; i < PARTICLE_CAPACITY && made < n; i++) {
      if (this.age[i] >= 0) continue;
      const a = rand() * Math.PI * 2;
      const out = 1.5 + rand() * 2; // outward, world units/s
      this.x[i] = x;
      this.y[i] = y;
      this.z[i] = z;
      this.vx[i] = Math.cos(a) * out;
      this.vz[i] = Math.sin(a) * out;
      this.vy[i] = 2 + rand() * 3; // up
      this.age[i] = 0;
      made++;
    }
  }
  update(dtMs: number): void {
    const dt = dtMs / 1000;
    for (let i = 0; i < PARTICLE_CAPACITY; i++) {
      if (this.age[i] < 0) continue;
      this.age[i] += dtMs;
      if (this.age[i] >= PARTICLE_LIFE_MS) {
        this.age[i] = -1;
        continue;
      }
      this.vy[i] -= 9.8 * dt;
      this.x[i] += this.vx[i] * dt;
      this.y[i] += this.vy[i] * dt;
      this.z[i] += this.vz[i] * dt;
    }
  }
  get alive(): number {
    let n = 0;
    for (let i = 0; i < PARTICLE_CAPACITY; i++) if (this.age[i] >= 0) n++;
    return n;
  }
}

// --- screen shake ---
export const SHAKE_MS = 80;
export const SHAKE_PX = 2;
export const SHAKE_PX_MULTI = 4;
/** Shake amplitude in px, decaying linearly to 0. */
export function shakeAmplitude(ms: number, multi = false): number {
  if (ms < 0 || ms >= SHAKE_MS) return 0;
  return (multi ? SHAKE_PX_MULTI : SHAKE_PX) * (1 - ms / SHAKE_MS);
}

// --- score pop ---
export const POP_MS = 150;
export const POP_PEAK = 1.35;
/** 1.0 -> 1.35 -> 1.0 over 150 ms. */
export function popScale(ms: number): number {
  if (ms < 0 || ms >= POP_MS) return 1;
  const k = ms / POP_MS;
  return 1 + (POP_PEAK - 1) * (k < 0.5 ? k * 2 : (1 - k) * 2);
}

export const MULTI_KILL = 3;
export const POINTS_PER_KILL = 10;
export function killLabel(kills: number): string {
  const pts = kills * POINTS_PER_KILL;
  return kills >= MULTI_KILL ? `+${pts} BANISHED` : `+${pts}`;
}

// --- the thud: generated, no files ---
export const THUD_HZ = 70;
export const THUD_HZ_MULTI = THUD_HZ * (2 / 3); // a fifth lower
export const THUD_GAIN = 0.7;
export const THUD_GAIN_MULTI = 1.0;
export const THUD_S = 0.12;

// Structural subset of AudioContext, so tests can pass a fake.
export interface AudioParamLike {
  setValueAtTime(v: number, t: number): unknown;
  exponentialRampToValueAtTime(v: number, t: number): unknown;
}
export interface AudioCtxLike {
  currentTime: number;
  destination: unknown;
  createOscillator(): {
    type: string;
    frequency: AudioParamLike;
    connect(n: unknown): unknown;
    start(t?: number): void;
    stop(t?: number): void;
  };
  createGain(): { gain: AudioParamLike; connect(n: unknown): unknown };
}

export function playThud(ctx: AudioCtxLike, multi: boolean, octavesDown = 0): { freq: number; gain: number } {
  const freq = (multi ? THUD_HZ_MULTI : THUD_HZ) * Math.pow(2, -octavesDown);
  const gain = multi ? THUD_GAIN_MULTI : THUD_GAIN;
  const t = ctx.currentTime;
  const osc = ctx.createOscillator();
  const g = ctx.createGain();
  osc.type = 'sine';
  osc.frequency.setValueAtTime(freq * 2.5, t); // fast pitch drop
  osc.frequency.exponentialRampToValueAtTime(freq, t + 0.04);
  g.gain.setValueAtTime(gain, t);
  g.gain.exponentialRampToValueAtTime(0.001, t + THUD_S); // exponential decay
  osc.connect(g);
  g.connect(ctx.destination);
  osc.start(t);
  osc.stop(t + THUD_S + 0.02);
  return { freq, gain };
}
