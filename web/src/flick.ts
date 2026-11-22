// Pure flick logic. No DOM, no three.js. Units: screen px and ms.

import type { ScreenHash } from './hash';

export interface Vec2 {
  x: number;
  y: number;
}

export interface Target {
  pos: Vec2;
  /** Ghost screen radius in px. */
  size: number;
}

export interface Stroke {
  start: Vec2;
  end: Vec2;
  length: number;
  speed: number;
  isFlick: boolean;
}

/** Shipped constants (record changes in the task report). */
export const FLICK_MIN_SPEED = 1.2; // px/ms, average over the window
export const FLICK_MAX_LEN = 180; // px, path length inside the window
export const FLICK_MIN_LEN = 30; // px, rejects jitter
export const FLICK_MIN_SAMPLES = 3;
export const FLICK_WINDOW_MS = 100;
export const FLICK_MARGIN_PX = 24; // added to ghost size for the capsule radius
export const FLICK_TRAIL_MS = 80;

/**
 * Classify a stroke from the last FLICK_WINDOW_MS of pointer samples.
 * `points` are evenly spaced `dt` ms apart, oldest first.
 */
export function sampleStroke(points: Vec2[], dt: number): Stroke {
  const n = points.length;
  const start = n ? points[0] : { x: 0, y: 0 };
  const end = n ? points[n - 1] : start;
  let length = 0;
  for (let i = 1; i < n; i++) {
    length += Math.hypot(points[i].x - points[i - 1].x, points[i].y - points[i - 1].y);
  }
  const duration = (n - 1) * dt;
  const speed = duration > 0 ? length / duration : 0;
  const isFlick =
    n >= FLICK_MIN_SAMPLES &&
    duration <= FLICK_WINDOW_MS &&
    speed > FLICK_MIN_SPEED &&
    length >= FLICK_MIN_LEN &&
    length < FLICK_MAX_LEN;
  return { start, end, length, speed, isFlick };
}

function distToSegment(p: Vec2, a: Vec2, b: Vec2): number {
  const dx = b.x - a.x;
  const dy = b.y - a.y;
  const len2 = dx * dx + dy * dy;
  const t = len2 > 0 ? Math.max(0, Math.min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / len2)) : 0;
  return Math.hypot(p.x - (a.x + t * dx), p.y - (a.y + t * dy));
}

/** Ids inside the stroke's capsule, scanning only the hash cells under the stroke. */
export function sweepHash(stroke: Pick<Stroke, 'start' | 'end'>, hash: ScreenHash): number[] {
  const hit: number[] = [];
  for (const id of hash.candidates(stroke.start, stroke.end, FLICK_MARGIN_PX)) {
    const p = { x: hash.xs[id], y: hash.ys[id] };
    if (distToSegment(p, stroke.start, stroke.end) <= hash.sizes[id] + FLICK_MARGIN_PX) hit.push(id);
  }
  return hit;
}

/** Indices of targets inside the stroke's capsule (radius = size + margin). */
export function sweepCapsule(stroke: Pick<Stroke, 'start' | 'end'>, ghosts: Target[]): number[] {
  const hit: number[] = [];
  ghosts.forEach((g, i) => {
    if (distToSegment(g.pos, stroke.start, stroke.end) <= g.size + FLICK_MARGIN_PX) hit.push(i);
  });
  return hit;
}
