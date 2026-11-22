# Brief 07 — the grumble corpus

You are running on **claude-haiku-5.5**, the cheap model, deliberately: this is data invention. Write
the file, follow the schema, touch nothing else.

## What to produce

`web/src/grumbles.ts` — the frozen corpus of ghost speech, for the lift mechanic:

```ts
export interface Grumble {
  body: string;      // hood | blob | skull | tall | squat | spindly | crowned | horned | any
  moment: string;    // lifted | held | dropped | thrown | killed
  line: string;      // short, funny, in-character
}
export const GRUMBLES: Grumble[] = [ ... ];
```

## Rules

- **30 lines per moment** (lifted, held, dropped, thrown, killed) = 150 lines total.
- Each line is assigned to a body type where the voice suits it; spread the 8 body types roughly
  evenly across each moment's 30, and each body may also appear as `any` no more than twice.
- **Lifted** = outrage at being picked up ("Unhand me! I was HAUNTING!").
- **Held** = ongoing complaint, rotating (the game shows a new one every ~1.5 s) ("This is
  embarrassing for both of us.").
- **Dropped** = indignant relief ("I meant to fall.").
- **Thrown** = brief airborne panic ("I REGRET NOTHI—").
- **Killed** = a last word, funny not gory ("Tell my spawn... nothing, actually.").
- Max 8 words per line where possible; 12 absolute. No repeats, no near-duplicates.
- The 5 mini-bosses (Grave Gus, Bone Baron, Banshee Bill, Mummy Moose, Gravy Sheryl) each get one
  exclusive `lifted` line each, tagged `body: any` but with the name in the line ("GRAVE GUS DOES NOT
  DANGLE.") — 5 extra lines, 155 total.

## Acceptance

```
npm run check
```

Exits 0, gaining a `grumbles` check: 155 entries; 30 per moment; every line <= 12 words; no duplicate
lines; the 5 mini-boss lines present with the names in them.

## Report

The file, the per-moment count, and your 3 funniest held-lines. Do not commit.
