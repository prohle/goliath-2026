# Combat roles â€” 2026-12-04

- Flick: 1 HP and ballistic knockback for survivors; landing adds no hidden damage.
- Throw: existing 1 HP on landing.
- Close slap, fist smash, clap, squeeze, tear: lethal finishers (existing immunity rules retained).
- Tornado: 2 HP per ghost per cast, gathers enemies and stuns survivors for 2 seconds. Charge increases capture radius from 0.8 to 1.6 metres. No automatic smug-immunity break.
- Galaxy: 2 HP per ghost per cast; direct impact and bloom share the same hit ledger. Breaks smug immunity and knocks survivors back. Existing 8-second cooldown retained.
- Bubble: containment followed by 1 HP on pop. Survivors leave the trapped state and fall without additional landing damage.
- Black hole: existing lethal precision disposal, requiring the ghost to enter the opening.
- Garlic: repel, no damage. Cross: 3-second stun, no damage.

Audio: retain launch wind, galaxy explosion/chime, bubble pop, flick thump and ward cues. Add ranged survivor impact cues, explicit tearing audio and close-finisher impact cues.

Review checks: cast ledgers clear only on launch; impact and bloom use the same galaxy ledger; tornado survivors excluded from recapture in the same cast; bubble survivors explicitly clear trapped state; knockback disables landing damage; deaths still use the shared score/wave accounting. Android build validates compilation. Headset balance and subjective sound feedback require playtesting.

## Galaxy control follow-up

Galaxy release now uses the last 0.10 seconds of hand displacement rather than the fastest velocity in a 0.20-second window. Gentle outward pushes release at 0.45 m/s; projectile speed follows the gesture between 0.45 and 5 m/s, replacing the 3.5 m/s minimum. Launch offset is 5 cm along the throw direction. Near targets can be hit immediately; the flight segment is sampled at up to 4 cm spacing (12 subdivisions maximum) to reduce tunneling.

Galaxy launch combines a bright chime and airy whoosh; impact retains the deeper explosion and resonant chime. Attack sound effects retain direction with reduced distance attenuation. Tornado still controls crowds and stuns survivors; galaxy retains its small blast and immunity-breaking role. Both deal 2 HP once per target per cast.

## Throw strength and tornado falloff follow-up

Galaxy now measures a 120 ms toss window after the release threshold, retaining its strongest measured speed with recent motion for aiming. Launch speed is 1.25 times measured hand speed, capped at 8 m/s with a 0.45 m/s minimum. Flight lifetime is 8 seconds, downward acceleration 0.8 m/s², bloom lifetime 3 seconds. Collision still ends flight earlier. New serialized tuning names intentionally replace prior scene values of 5 s / 2.5 m/s² / 1.5 s.

Tornado damage is recorded when a ghost first enters capture: inner third 4 HP, middle third 3 HP, outer third 2 HP. Direct funnel contact is 4 HP if not already captured. Pulling an edge-caught ghost inward does not upgrade that hit; the existing once-per-cast ledger prevents repeated damage. Survivor stun remains 2 seconds.
