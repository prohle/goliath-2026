# Brief 60 — THE LAST DISPATCH: the founder's five, from their live session's own boot log

**claude-opus-5.5.** The final build is installed and photographically proven to render both
modes (reports/b58/boot-world.jpg, boot-room.jpg). The founder tested it and reports,
verbatim:

> none of them speak at all, the story does not start with the intro (backstory of what
> need to be done, how many place will this games offer?), no voice. i also can't grasp some
> of the ghosts. and also i feel like seats too high off the floor and the garlic is not on
> my left and the cross is not on my right. i dont understand how this is fun. there is no
> talking of any kind, and while i grasp it and not doing anything, the ghost still got pop
> for some reason.

**Budget: ~120 credits. This is the last dispatch the project can afford.** Fix in priority
order; ship what fits; the project freezes when you stop. Diagnose FIRST from the founder's
REAL session: the boot log file survives on the headset now — pull
`/sdcard/Android/data/com.intentionalstudio.goliath/files/goliath-boot.log` from the
founder's current/last session and read what actually happened on their boot before changing
anything.

## Priority 1 — the voices speak on the founder's device, or the pitch dies

The verifier's VAD step never completed (its output file was never written) — the speech
path is UNPROVEN on-device, and the founder hears nothing. From their session's boot log:
what did the audio rebuild do? What did `[GOLIATH ear]` see? Then: run the VAD test properly
(it writes vad-soak-device.txt), fix what it shows, and prove the chain end-to-end ON THE
DEVICE: a played recording → phrases close → whisper transcribes → the reply streams to the
bubble AND speaks. If the gates cannot close on-device in your budget: enable brief 28's
tier-3 (whisper+llama+kokoro on the PC over local Wi-Fi — no cloud) and say so loudly; the
Devpost wording changes to "fully local" and the argument beat is guaranteed on camera.

## Priority 2 — the story begins at boot (the founder: "the story does not start with the
intro... backstory of what need to be done, how many place will this games offer?")

The intro must play on the founder's cold start — the boot log will show whether it tried.
If it plays only on true cold boots and the founder's launches were warm, make the first
launch of every session play it (skippable). The intro must answer their question in its
narration: what to do, and how many places the game offers (one cathedral now, the endless
room beside it — the script may state this plainly).

## Priority 3 — the held ghost must never pop on its own

"while i grasp it and not doing anything, the ghost still got pop" — the safe-hold invariant
is broken in this build. The founder's session log has the kill line: find WHO killed it
(the squish gate? the multi-grasp? a Director event? the paint/fade?), and restore the law:
a calm hold never kills, ever.

## Priority 4 — seated height + the layout

- The founder plays SEATED and reports everything "too high off the floor": the anchors,
  spawns, and props assume standing head height. Calibrate to the actual tracked head (the
  seated pose): the gear, garlic, cross, black hole, and the objective UI all derive from
  the live head height — the game fits the player, seated or standing.
- The layout law verbatim: garlic LEFT, cross RIGHT, black hole RIGHT within arm's reach, at
  HAND level relative to the actual head — all tracking-frame pinned (58 v2's work, verified
  against a SEATED player this time).

## Priority 5 — the grasps

"i can't grasp some of the ghosts" — the odd-bodied audit (58 v2's close-out item, if it
didn't fit the budget): every grasp path against the renderer's real bounds; if only the top
three offenders fit the remaining credits, fix those three and name them.

## Verify

HARDWARE HARD RULES bind this turn (steering/goal.md): no proximity override, no guardian
pause, nothing left awake; every device touch is short, self-terminating, restored — even on
failure. Install exactly ONCE, as the FINAL action, and only after your own pulled-and-opened
screenshots. Pull the founder's boot log first; end with the boot log of YOUR build.
Deliverables: the founder's boot-log diagnosis, the VAD test file (this time it exists), the
conversation WAV or the tier-3 statement, the intro's cold-start capture, the held-ghost
kill-line root cause, and the seated-layout photo. Then the project freezes — what ships is
what films.
