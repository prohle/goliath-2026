#!/usr/bin/env python3
"""Brief 58: the VAD gate at the founder's level, off-device.

A line-for-line port of GhostArgue.Vad (16 kHz, 20 ms frames: gate = max(startK x noise floor, minRms), 3 voiced
frames open a phrase, endSilenceS of quiet closes it, minVoicedS of voiced speech makes it a phrase, the floor tracks
unvoiced frames). Ten recorded speech phrases (the b43 conversation WAVs: the game's own voices) are levelled to the
57 log's -58.9 dBFS speech peak over a -80 dBFS noise floor and fed in one stream, as the mic would. The check
passes when the brief-58 constants close 10/10; the brief-57 constants are run beside them for the record.

    python3 scripts/check-vad.py            exit 0 = 10/10 closed with the brief-58 gate
"""
import sys
import wave
import numpy as np

RATE, FRAME = 16000, 320
WAVS = ["reports/b43/goliath-ear-20261125-212915.wav", "reports/b43/goliath-ear-20261125-213001.wav"]
PEAK_DB, FLOOR_DB = -58.9, -80.0


def load(path):
    w = wave.open(path)
    n, ch, rate = w.getnframes(), w.getnchannels(), w.getframerate()
    x = np.frombuffer(w.readframes(n), dtype=np.int16).astype(np.float32) / 32768.0
    x = x.reshape(-1, ch).mean(axis=1)
    t = np.arange(int(len(x) * RATE / rate)) * rate / RATE
    return np.interp(t, np.arange(len(x)), x).astype(np.float32)


def phrases(x, want=10):
    """Speech runs in the loud original: frames over -20 dBFS rms, split at 0.5 s of quiet, 0.6-8 s long."""
    rms = np.sqrt(np.mean(x[: len(x) // FRAME * FRAME].reshape(-1, FRAME) ** 2, axis=1) + 1e-12)
    on = rms > 10 ** (-20 / 20)  # the mix has a music bed near -30 dBFS under the voices
    out, start, quiet = [], None, 0
    for i, v in enumerate(on):
        if v:
            if start is None:
                start = i
            quiet = 0
        elif start is not None:
            quiet += 1
            if quiet >= 25:
                end = i - quiet + 1
                if 30 <= end - start <= 400:
                    out.append(x[start * FRAME: end * FRAME])
                start, quiet = None, 0
    return out[:want]


def run(stream, startK, minRms, endSilenceS=1.0, minVoicedS=0.25, maxPhraseS=8.0, noise=0.0005, creep=True, holdK=None, openFrames=3):
    closes, in_phrase, voiced_run, voiced_total, last_voiced, length = 0, False, 0, 0.0, 0.0, 0
    for i in range(len(stream) // FRAME):
        now = (i + 1) * FRAME / RATE
        f = stream[i * FRAME:(i + 1) * FRAME]
        rms = float(np.sqrt(np.mean(f * f)))
        gate = max(noise * (holdK if in_phrase and holdK else startK), minRms)
        voiced = rms > gate
        if not in_phrase:
            if creep:
                noise += (max(rms, 1e-5) - noise) * (0.002 if voiced else 0.05)
            elif not voiced:
                noise += (max(rms, 1e-4) - noise) * 0.05
        voiced_run = voiced_run + 1 if voiced else 0
        if not in_phrase:
            if voiced_run >= openFrames:
                in_phrase, length, voiced_total, last_voiced = True, 0, 0.0, now
            continue
        length += FRAME
        if voiced:
            last_voiced = now
            voiced_total += FRAME / RATE
        if now - last_voiced < endSilenceS and length / RATE < maxPhraseS:
            continue
        in_phrase, voiced_run = False, 0
        if voiced_total >= minVoicedS:
            closes += 1
    return closes


def main():
    speech = []
    for p in WAVS:
        speech += phrases(load(p), 10 - len(speech))
    if len(speech) < 10:
        print(f"check-vad: only {len(speech)} speech phrases found in the WAVs")
        return 1
    rng = np.random.default_rng(58)
    floor_amp = 10 ** (FLOOR_DB / 20) * np.sqrt(3.0)  # uniform noise at -80 dBFS rms
    parts = []
    for s in speech:
        s = s * (10 ** (PEAK_DB / 20) / max(np.abs(s).max(), 1e-9))
        parts += [rng.uniform(-floor_amp, floor_amp, int(1.5 * RATE)), s + rng.uniform(-floor_amp, floor_amp, len(s)),
                  rng.uniform(-floor_amp, floor_amp, int(1.8 * RATE))]
    stream = np.concatenate(parts).astype(np.float32)
    new = run(stream, 2.0, 0.0001, holdK=1.4, openFrames=2)
    old = run(stream, 3.2, 0.006, noise=0.004, creep=False)
    quiet = run(rng.uniform(-floor_amp, floor_amp, 60 * RATE).astype(np.float32), 2.0, 0.0001, holdK=1.4, openFrames=2)
    print(f"check-vad: brief-58 gate on 60 s of the -80 dBFS floor alone: {quiet} false phrase(s)")
    lens = ", ".join(f"{len(s) / RATE:.1f}" for s in speech)
    print(f"check-vad: 10 phrases ({lens} s) at peak {PEAK_DB} dBFS over a {FLOOR_DB} dBFS floor")
    print(f"check-vad: brief-58 gate (2.0 x floor to open in 40 ms, 1.4 x to hold, min -80 dBFS): {new}/10 phrases closed")
    print(f"check-vad: brief-57 gate (3.2 x floor, min -44 dBFS): {old}/10 phrases closed")
    return 0 if new == 10 and quiet == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
