# Brief 05 — the registry: 100 ghosts, haiku-priced

You are running on **claude-haiku-5.5**, the cheap model, deliberately: this task is data invention,
not engineering. Generate the data, follow the schema exactly, do not touch any other file.

## What to produce

`web/src/registry.ts` — exactly 100 ghost variants, each one a line in a frozen, committed array:

```ts
export interface GhostVariant {
  id: number;               // 1..100
  name: string;             // funny two words: "Grave Gus", "Bone Baron", "Spectral Steve"
  body: string;             // one of: hood, blob, skull, tall, squat, spindly, crowned, horned
  hue: number;              // 0..360
  emissive: number;         // 0.2..1.0
  opacity: number;          // 0.5..0.9
  size: number;             // 0.5..2.2 (2.2 = mini-boss)
  ability: string;          // one of: march, arrow, fireball, fast-dodge, splitter, healer, tank, bomber
  hp: number;               // 1..5, correlate with size and inverse speed
  speed: number;            // 0.6..1.4, inversely correlated with hp
}

export const REGISTRY: GhostVariant[] = [ ... 100 entries ... ];
```

## Rules

- **Deterministic:** same input, same 100 ghosts. No randomness in the generation itself; *you* are
  the randomness, and the file is frozen once written.
- **Coverage discipline:** all 8 bodies appear at least 8 times; all 8 abilities appear at least 8
  times; all 12 hue bands (30° apart) appear at least 6 times; hp 5 appears on exactly 5 variants
  (the mini-bosses, all size >= 2.0, all slow). Spread them — no runs of 10 identical bodies.
- **Names are the fun:** each must be a genuinely different two-word name, funny, spooky-lite,
  readable in a score ticker. No repeats, no near-duplicates ("Grave Gus" and "Grave Gus II" is a
  near-duplicate).
- The 5 hp-5 mini-bosses get the 5 best names.

## Acceptance

```
npm run check
```

Exits 0, gaining a `registry` check: 100 entries; the interface shape holds; all bodies/abilities/hue
bands meet their minimums; hp-5 count is exactly 5; no duplicate names. TypeScript compiles.

## Report

The file, the coverage table (bodies, abilities, hues, hp distribution), and your 5 mini-boss names.
Do not commit; the PM reviews and freezes.
