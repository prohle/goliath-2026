# GOLIATH — the opening (brief 49)

For the founder, before recording. About 60 seconds, in-engine, inside the cathedral from brief 48. It plays
on the first launch and is replayable from the gear's STORY page (REPLAY INTRO). Any pinch on a ghost, a
poke on the cog or the STORY page's SKIP skips it.

**Voice:** the TTS narrator, one line per image. Piper LibriTTS-R speaker 92, played at 0.88x so it sits
low and slow (brief 50 swaps in Kokoro). Every line is also a large caption 2.2 m ahead, 14 cm-tall type
that fades in with the voice. Without a voice (models still loading, audio off) the captions carry it alone.

**Camera:** this is VR, so the camera is the player's head and is never moved. The "camera moves" are the
world moving round it, kept inside comfort limits: one slow dolly in which the hall slides 2 m toward the
player over 16 s (peak 0.17 m/s, eased in and out, no rotation, no vertical motion), then light reveals.
Everything else is staging: light, fog, ghosts walking into frame, the title.

| # | t (s) | Image (what the player sees) | Narration |
|---|---|---|---|
| 1 | 0-6 | Black. The hall is there but every candle is out and the fog is total. Far down the nave, one altar candle lights. | "Every death leaves something behind." |
| 2 | 6-13 | The candles ignite two by two, racing from the altar toward the player. The dolly begins. | "For a thousand years, the dead stayed where we put them." |
| 3 | 13-20 | The fog draws back (its density falls from 0.5 to the hall's 0.085). The arcade, the pews and the great window come out of the dark. The dolly ends. | "Tonight, they came back. Drowned. Hanged. Burned. Buried. Starved." |
| 4 | 20-27 | Reality tears open far down the nave, left and right, one after another. A silhouette climbs out of each. | "They crawled out of the ten places where they died." |
| 5 | 27-33 | One ghost walks up the aisle and stops about 2.5 m away. It looks up at the player's eyes. The other ghosts stop too. | "And then they saw you." |
| 6 | 33-39 | A chandelier gust: every candle ducks at once. The hands' glow brightens. | "To them, you are a giant. Your hands are bigger than their graves." |
| 7 | 39-45 | The ghosts edge back. | "Pick them up. Throw them down. Crush them. Tear them apart." |
| 8 | 45-52 | The ghosts sink into the floor and the tears seal. Silence. | "Eradicate every ghost in every place, and the dead will rest for good." |
| 9 | 52-57 | **GOLIATH** slams in 5 m ahead, 1.1 m tall: it drops from 3x scale to 1x in 0.18 s with a sub-bass thud, a 6 px shake, and every candle gusting. | "Goliath." |
| 10 | 57-61 | The title holds, then fades. The first setting's name rises under it. | "Grab one." |

Then story mode starts at once: **The Wreck of the Hesper** (The Drowned) loads, its intro beat plays, and
the eradication begins. ENDLESS (today's wave game) is always one poke away on the gear's STORY page.

## The setting beats (about 12 s each, spoken as the arena opens)

| Setting | Death | Beat (narration) | Featured pair |
|---|---|---|---|
| 1 The Wreck of the Hesper | The Drowned | "The Wreck of the Hesper. Forty men drowned under a locked hatch, and the sea has given them back." "They rise in shoals here. Draw a circle round them, and the bubble lifts them away." | Captain Gillward, Banshee Bill |
| 2 Gallows Field | The Hanged | "Gallows Field, under a bruised sky. Four hundred and thirteen ropes, and every one still creaks." "They drop from above. Catch them as they fall." | Hangman Horace, The Gallows Tree |
| 3 Lantern Lane | The Plague-Dead | "Lantern Lane, in the plague year. The doors were nailed shut, and the dead came out through the walls." "They come in carts and crowds. Slap them like flies." | Doctor Beak, The Plague Pope |
| 4 The Surgeon's Tent | The Dismembered | "The Surgeon's Tent, behind the guns at Breda. Nobody left this tent in one piece." "They are already in pieces. Finish the job: pull them apart." | Headless Hendrick, Quartered Quentin |
| 5 The Coffin Stacks | The Buried Alive | "The Coffin Stacks. They were buried alive, and they have been scratching ever since." "They come up through the dirt. Give them back to it: the black hole." | Bone Baron, Coffin Carl |
| 6 Cinderwick | The Burned | "Cinderwick, the village that burned in one night. The ash is still falling." "They burn hot and fast. Throw them before they reach you." | Stake-Back Agathe, Furnace Fred |
| 7 Hollow Hall | The Starved | "Hollow Hall, at the famine banquet. The table was laid for a lord, and everyone else starved." "They climb for the food. Squash them on the table." | Gravy Sheryl, Matron Gruel |
| 8 The Theatre of Knives | The Anatomised | "The Theatre of Knives. A crown a seat to watch the dead cut open. Tonight, the dead are watching you." "They perch on the benches. Clap them out of the air." | Professor Trepan, The Organ Grinder |
| 9 The Fjord Cave | The Frozen | "The Fjord Cave, under a thousand years of ice. Whatever froze here kept perfectly." "The ice is hard. Throw one into another: they shatter together." | Mummy Moose, Hoarfrost Harald |
| 10 The Bone Throne | The Grand Dead | "The Bone Throne. The grandest dead keep court here, and they have been waiting for you." "Everything you have. You will need it." | Grave Gus, then **The Last Giant** |

The featured pair's beat is spoken when the setting's last ordinary ghost dies: their names, then one line
of each one's history (from `data/bestiary.json`, the `backstory` field).

## The finale: The Last Giant

When Grave Gus dies, the throne room goes dark except for the throne. A tear opens 8 m out, taller than the
hall's arches, and The Last Giant climbs out: about 4.2 m, 2.5 times the player's height. It is the one ghost
no hand can hold. It dies three times. The first death shrinks it to 2.7 m and the second to 1.7 m, the
player's own height. Every death opens a new tear and it climbs back out smaller. The third death puts it down
for good.
Narration on its rise: "Before you, there was another giant." On its last death: "The last giant is
dead. Long live the giant."
