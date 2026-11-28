"""Brief 60 (the founder: "none of them speak at all"): pre-renders every fixed line a held ghost can say (the frozen
grumble corpus in Grumbles.cs and GhostArgue's interjections) with Kokoro-82M v1.0 on the PC, in a male (am_onyx) and a
female (bf_emma) voice, into My project/Assets/Resources/Lines/<m|f>_<fnv1a32 of the UTF-8 text>.wav. GhostArgue plays
the baked clip at once (pitched per creature) instead of waiting on the headset's own synthesis; the LLM's replies
still go through on-device Kokoro. Same deps as bake_narration.py. Usage:
  python tools/bake_lines.py <dir with kokoro-multi-lang-v1_0 and kokoro-int8-multi-lang-v1_0>"""
import os, re, sys, time
import sherpa_onnx as so
import soundfile as sf

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
scripts = os.path.join(root, "My project", "Assets", "Scripts")
src = sys.argv[1] if len(sys.argv) > 1 else os.path.expanduser("~/.cache/goliath-ai/kokoro")
data = os.path.join(src, "kokoro-int8-multi-lang-v1_0")
fp32 = os.path.join(src, "kokoro-multi-lang-v1_0", "model.onnx")
model = fp32 if os.path.exists(fp32) else os.path.join(data, "model.int8.onnx")
tts = so.OfflineTts(so.OfflineTtsConfig(model=so.OfflineTtsModelConfig(kokoro=so.OfflineTtsKokoroModelConfig(
    model=model, voices=os.path.join(data, "voices.bin"), tokens=os.path.join(data, "tokens.txt"),
    data_dir=os.path.join(data, "espeak-ng-data"), lexicon=os.path.join(data, "lexicon-us-en.txt"), lang="en-us"),
    num_threads=4, provider="cpu"), max_num_sentences=4))


def fnv(text):
    h = 0x811C9DC5
    for b in text.encode("utf-8"):
        h = ((h ^ b) * 0x01000193) & 0xFFFFFFFF
    return f"{h:08x}"


lines = re.findall(r'new Grumble\("[^"]*", "[^"]*", "((?:[^"\\]|\\.)*)"\)', open(os.path.join(scripts, "Grumbles.cs"), encoding="utf-8").read())
argue = open(os.path.join(scripts, "GhostArgue.cs"), encoding="utf-8").read()
for name in ("CowerLines", "ShakeLines", "UpsideLines", "SqueezeLines"):
    block = re.search(name + r"\s*=\s*\{(.*?)\};", argue, re.S).group(1)
    lines += re.findall(r'"((?:[^"\\]|\\.)*)"', block)
lines = sorted(set(l.replace('\\"', '"') for l in lines if not l.startswith("*")))
out = os.path.join(root, "My project", "Assets", "Resources", "Lines")
os.makedirs(out, exist_ok=True)
t0, secs = time.time(), 0.0
for text in lines:
    for tag, sid in (("m", 17), ("f", 21)):  # am_onyx, bf_emma
        a = tts.generate(text, sid=sid, speed=1.0)
        secs += len(a.samples) / a.sample_rate
        sf.write(os.path.join(out, f"{tag}_{fnv(text)}.wav"), a.samples, a.sample_rate, subtype="PCM_16")
print(f"{len(lines)} lines x 2 voices -> {out}: {secs:.0f} s of speech in {time.time() - t0:.0f} s ({os.path.basename(model)})")
