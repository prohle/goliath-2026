// Pure damage, bar, seeded-wave and fist logic. No DOM, no three.js.

import { REGISTRY, type GhostVariant } from './registry';
import { waveSize } from './waves';

// --- damage ---
export interface Damageable {
  hp: number;
  maxHp: number;
  hitAt: number; // ms timestamp of the last non-lethal hit
  dyingAt: number; // ms timestamp of death, -1 = alive
  byFist?: boolean; // killed by the fist: never counts as a flick hit
}

export const FLICK_DAMAGE = 1;
export const FLASH_MS = 80;
export const FLASH_BOOST = 3; // colour multiplier at the peak of the pulse
export const FLINCH_MS = 150;
export const FLINCH_UNITS = 0.1;

/** One flick hit: 1 damage. 'kill' at 0 HP, 'hit' (flash + flinch) otherwise. */
export function hitGhost(g: Damageable, now: number): 'hit' | 'kill' | 'none' {
  if (g.dyingAt >= 0) return 'none';
  g.hp = Math.max(0, g.hp - FLICK_DAMAGE);
  if (g.hp <= 0) {
    g.dyingAt = now;
    return 'kill';
  }
  g.hitAt = now;
  return 'hit';
}

/** 1 -> 0 over FLASH_MS after a hit. */
export function flashAmount(ms: number): number {
  return ms < 0 || ms >= FLASH_MS ? 0 : 1 - ms / FLASH_MS;
}
/** Backward knock in world units, decaying linearly to 0. */
export function flinchOffset(ms: number): number {
  return ms < 0 || ms >= FLINCH_MS ? 0 : FLINCH_UNITS * (1 - ms / FLINCH_MS);
}

// --- the life bar ---
export const BAR_COLOR_GREEN = 0x3ddc5a;
export const BAR_COLOR_AMBER = 0xffb02e;
export const BAR_COLOR_RED = 0xff3b30;
export const GHOST_WIDTH_PER_SIZE = 0.8; // the capsule is 0.8 wide at size 1
export const GHOST_TOP_PER_SIZE = 2.25; // hood tip at size 1
export const BAR_HEIGHT = 0.08;
export const BAR_GAP = 0.2;

export function barColor(frac: number): number {
  return frac > 0.5 ? BAR_COLOR_GREEN : frac >= 0.25 ? BAR_COLOR_AMBER : BAR_COLOR_RED;
}

export interface BarSpec {
  frac: number;
  width: number; // never wider than the ghost
  fillWidth: number;
  height: number;
  y: number; // world height of the bar centre
  color: number;
}
/** null while the bar must be hidden: full HP (or dead). */
export function barSpec(hp: number, maxHp: number, size: number): BarSpec | null {
  if (hp >= maxHp || hp <= 0) return null;
  const frac = hp / maxHp;
  const width = GHOST_WIDTH_PER_SIZE * size;
  return {
    frac,
    width,
    fillWidth: width * frac,
    height: BAR_HEIGHT,
    y: GHOST_TOP_PER_SIZE * size + BAR_GAP,
    color: barColor(frac),
  };
}

// --- seeded waves ---
export const MINI_BOSS_EVERY = 5;
export const MINI_BOSS_HP = 5;
export const isBossWave = (wave: number): boolean => wave % MINI_BOSS_EVERY === 0;

export function mulberry32(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const COMMON = REGISTRY.filter((v) => v.hp < MINI_BOSS_HP);
const BOSSES = REGISTRY.filter((v) => v.hp === MINI_BOSS_HP);

/**
 * The wave's ghosts, in spawn order. Seed = wave number, so a wave is always the same.
 * hp-5 variants appear only on every 5th wave, exactly one, at a seeded slot.
 */
export function waveVariants(wave: number): GhostVariant[] {
  const rnd = mulberry32(wave);
  const list = Array.from({ length: waveSize(wave) }, () => COMMON[Math.floor(rnd() * COMMON.length)]);
  if (isBossWave(wave)) {
    const slot = Math.floor(rnd() * list.length);
    list[slot] = BOSSES[Math.floor(rnd() * BOSSES.length)];
  }
  return list;
}

/** 300 ms slow zoom on the HUD wave counter: 1 -> 1.6 -> 1. */
export const ZOOM_MS = 300;
export const ZOOM_PEAK = 1.6;
export function zoomScale(ms: number): number {
  if (ms < 0 || ms >= ZOOM_MS) return 1;
  const k = ms / ZOOM_MS;
  return 1 + (ZOOM_PEAK - 1) * (k < 0.5 ? k * 2 : (1 - k) * 2);
}

// --- the fist ---
export const FIST_RADIUS = 2.0; // world units
export const FIST_COOLDOWN_MS = 3000;
export const FIST_SHAKE_MS = 200;
export const FIST_SHAKE_PX = 6;
export const FIST_THUD_OCTAVES_BELOW_MULTI = 0.5;
export const RING_MS = 240;
export const FLASH_RED_MS = 60;

export class Fist {
  private last = -Infinity;
  ready(now: number): boolean {
    return now - this.last >= FIST_COOLDOWN_MS;
  }
  /** Spends the cooldown and returns true, or returns false without any effect. */
  fire(now: number): boolean {
    if (!this.ready(now)) return false;
    this.last = now;
    return true;
  }
  /** Recharge 0..1 (1 = ready). */
  charge(now: number): number {
    return Math.min(1, Math.max(0, (now - this.last) / FIST_COOLDOWN_MS));
  }
}

export interface FistTarget extends Damageable {
  x: number;
  z: number;
}
/**
 * Ground-pound at (px, pz). Everything alive inside FIST_RADIUS dies now, any HP.
 * Returns the killed indices, or null if the fist was cooling (nothing happens).
 */
export function smash(
  ghosts: FistTarget[],
  px: number,
  pz: number,
  fist: Fist,
  now: number,
): number[] | null {
  if (!fist.fire(now)) return null;
  const killed: number[] = [];
  ghosts.forEach((g, i) => {
    if (g.dyingAt >= 0) return;
    if (Math.hypot(g.x - px, g.z - pz) > FIST_RADIUS) return;
    g.hp = 0;
    g.dyingAt = now;
    g.byFist = true;
    killed.push(i);
  });
  return killed;
}

export function fistShake(ms: number): number {
  return ms < 0 || ms >= FIST_SHAKE_MS ? 0 : FIST_SHAKE_PX * (1 - ms / FIST_SHAKE_MS);
}
/** The ground ring: expands to FIST_RADIUS while fading out over RING_MS. */
export function ringState(ms: number): { radius: number; opacity: number } | null {
  if (ms < 0 || ms >= RING_MS) return null;
  const k = ms / RING_MS;
  return { radius: FIST_RADIUS * (0.15 + 0.85 * k), opacity: 1 - k };
}
