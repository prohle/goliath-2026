// Pure wave logic. No DOM, no three.js.

export const GHOST_BASE_SPEED = 1.6; // world units/s in wave 1
export const GHOST_REACH_DIST = 2.0; // horizontal distance from the camera at which a ghost stops
export const DRIFT_AMPLITUDE = 0.15; // world units
export const DRIFT_RAD_PER_S = 1.3; // slow sinusoid
export const WAVE_PAUSE_MS = 2000;
export const SPAWN_MAX_DIST = 16; // world units from the camera; the fog hides the pop-in

/** wave n = 6 + 2n ghosts. */
export const waveSize = (n: number): number => 6 + 2 * n;
/** Each wave's ghosts are 4% faster than the last (wave 1 = 1.0). */
export const waveSpeedMul = (n: number): number => Math.pow(1.04, n - 1);

/** Spawn offsets in ms from wave start: `waveSize(n)` ghosts spread over n seconds. */
export function spawnTimes(n: number): number[] {
  const count = waveSize(n);
  return Array.from({ length: count }, (_, i) => (i * n * 1000) / count);
}

export type SpawnEdge = 'left' | 'right' | 'bottom';
/** A point on the screen border in NDC (-1..1). Never the top edge. */
export interface EdgePoint {
  edge: SpawnEdge;
  x: number;
  y: number;
}
/** Left and right edges below the horizon (ndc y ~0.23), and the bottom edge. */
export const SPAWN_Y_MAX = 0.15;
export function spawnEdgePoint(rand: () => number = Math.random): EdgePoint {
  const r = rand();
  if (r < 0.2) return { edge: 'bottom', x: rand() * 2 - 1, y: -1 };
  const y = -1 + rand() * (SPAWN_Y_MAX + 1);
  return r < 0.6 ? { edge: 'left', x: -1, y } : { edge: 'right', x: 1, y };
}

export interface MarchGhost {
  bx: number; // base position on the straight line to the target
  bz: number;
  phase: number; // drift phase, random per ghost
  age: number; // seconds since spawn
  speed: number;
  idle: boolean;
  x: number; // final position = base + drift
  z: number;
}

export function makeMarchGhost(x: number, z: number, wave: number, rand: () => number = Math.random): MarchGhost {
  return {
    bx: x,
    bz: z,
    phase: rand() * Math.PI * 2,
    age: 0,
    speed: GHOST_BASE_SPEED * waveSpeedMul(wave) * (0.9 + rand() * 0.2),
    idle: false,
    x,
    z,
  };
}

/** Advance one ghost toward (tx, tz). Reaching GHOST_REACH_DIST makes it idle (bob only). */
export function stepGhost(g: MarchGhost, dtS: number, tx: number, tz: number): void {
  g.age += dtS;
  const dx = tx - g.bx;
  const dz = tz - g.bz;
  const d = Math.hypot(dx, dz) || 1e-6;
  if (!g.idle) {
    if (d <= GHOST_REACH_DIST) g.idle = true;
    else {
      const step = Math.min(g.speed * dtS, d - GHOST_REACH_DIST);
      g.bx += (dx / d) * step;
      g.bz += (dz / d) * step;
      if (d - step <= GHOST_REACH_DIST + 1e-9) g.idle = true;
    }
  }
  const drift = DRIFT_AMPLITUDE * Math.sin(g.age * DRIFT_RAD_PER_S + g.phase);
  // perpendicular to the heading
  g.x = g.bx + (-dz / d) * drift;
  g.z = g.bz + (dx / d) * drift;
}

/** Wave state machine. Wave 1 starts at construction. */
export class WaveDirector {
  wave = 0;
  private size = 0;
  private times: number[] = [];
  private spawned = 0;
  private alive = 0;
  private clock = 0;
  private pause = 0; // ms until the next wave

  constructor() {
    this.begin();
  }
  private begin(): void {
    this.wave++;
    this.size = waveSize(this.wave);
    this.times = spawnTimes(this.wave);
    this.spawned = 0;
    this.clock = 0;
  }
  /** Ghosts of the current wave still alive or unspawned. */
  get remaining(): number {
    return this.size - this.spawned + this.alive;
  }
  /** Call when a ghost of the current wave dies. */
  killed(n = 1): void {
    this.alive -= n;
  }
  /** Advance time; returns how many ghosts to spawn now. */
  update(dtMs: number): number {
    if (this.pause > 0) {
      this.pause -= dtMs;
      if (this.pause <= 0) this.begin();
      return 0;
    }
    this.clock += dtMs;
    let n = 0;
    while (this.spawned < this.size && this.times[this.spawned] <= this.clock) {
      this.spawned++;
      this.alive++;
      n++;
    }
    if (this.spawned === this.size && this.alive <= 0) this.pause = WAVE_PAUSE_MS;
    return n;
  }
}
