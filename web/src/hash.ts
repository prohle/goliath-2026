// Screen-space spatial hash for the flick sweep. No DOM, no three.js.
// Rebuilt once per frame (O(ghosts)); queried per pointermove (O(cells under the stroke)).

export const HASH_CELL_PX = 96;

export class ScreenHash {
  readonly xs: number[] = [];
  readonly ys: number[] = [];
  readonly sizes: number[] = [];
  /** Candidates returned by the last query: the number of ghosts the sweep actually scanned. */
  lastScanned = 0;
  private cells = new Map<number, number[]>();
  private maxSize = 0;

  private key(cx: number, cy: number): number {
    return (cx + 32768) * 65536 + (cy + 32768);
  }

  begin(): void {
    for (const c of this.cells.values()) c.length = 0;
    this.xs.length = 0;
    this.ys.length = 0;
    this.sizes.length = 0;
    this.maxSize = 0;
  }

  /** Ids are sequential in call order. size <= 0 reserves an id that can never be hit. */
  add(x: number, y: number, size: number): number {
    const id = this.xs.length;
    this.xs.push(x);
    this.ys.push(y);
    this.sizes.push(size);
    if (size <= 0) return id;
    if (size > this.maxSize) this.maxSize = size;
    const k = this.key(Math.floor(x / HASH_CELL_PX), Math.floor(y / HASH_CELL_PX));
    let c = this.cells.get(k);
    if (!c) this.cells.set(k, (c = []));
    c.push(id);
    return id;
  }

  /** Ids whose cell lies under the stroke's bounding box grown by `reach` px. */
  candidates(a: { x: number; y: number }, b: { x: number; y: number }, reach: number): number[] {
    const r = this.maxSize + reach;
    const x0 = Math.floor((Math.min(a.x, b.x) - r) / HASH_CELL_PX);
    const x1 = Math.floor((Math.max(a.x, b.x) + r) / HASH_CELL_PX);
    const y0 = Math.floor((Math.min(a.y, b.y) - r) / HASH_CELL_PX);
    const y1 = Math.floor((Math.max(a.y, b.y) + r) / HASH_CELL_PX);
    const out: number[] = [];
    for (let cx = x0; cx <= x1; cx++) {
      for (let cy = y0; cy <= y1; cy++) {
        const c = this.cells.get(this.key(cx, cy));
        if (c) for (let i = 0; i < c.length; i++) out.push(c[i]);
      }
    }
    this.lastScanned = out.length;
    return out;
  }
}
