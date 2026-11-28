"""Brief 53: pre-renders data/narration.json with Kokoro-82M v1.0 (fp32, the best quality) into
My project/Assets/Resources/Narration/<key>.wav (16-bit mono, 24 kHz) and prints each line's timing.
Needs: pip install sherpa-onnx==1.13.8 soundfile numpy; the kokoro-multi-lang-v1_0 archive extracted
(sherpa-onnx tts-models release, pinned in unity/fetch-ai.ps1). Usage:
  python tools/bake_narration.py <dir with kokoro-multi-lang-v1_0 or kokoro-int8-multi-lang-v1_0> [key,key]"""
import json, os, sys, time
import sherpa_onnx as so
import soundfile as sf

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
src = sys.argv[1] if len(sys.argv) > 1 else os.path.expanduser("~/.cache/goliath-ai/kokoro")
data = os.path.join(src, "kokoro-int8-multi-lang-v1_0")  # voices, tokens, lexicon, espeak-ng-data
fp32 = os.path.join(src, "kokoro-multi-lang-v1_0", "model.onnx")
model = fp32 if os.path.exists(fp32) else os.path.join(data, "model.int8.onnx")
tts = so.OfflineTts(so.OfflineTtsConfig(model=so.OfflineTtsModelConfig(kokoro=so.OfflineTtsKokoroModelConfig(
    model=model, voices=os.path.join(data, "voices.bin"), tokens=os.path.join(data, "tokens.txt"),
    data_dir=os.path.join(data, "espeak-ng-data"), lexicon=os.path.join(data, "lexicon-us-en.txt"), lang="en-us"),
    num_threads=4, provider="cpu"), max_num_sentences=4))
out = os.path.join(root, "My project", "Assets", "Resources", "Narration")
os.makedirs(out, exist_ok=True)
lines = json.load(open(os.path.join(root, "data", "narration.json"), encoding="utf-8"))["lines"]
only = sys.argv[2].split(",") if len(sys.argv) > 2 else None  # brief 60: bake only these keys
for ln in lines:
    if only and ln["key"] not in only: continue
    t = time.time()
    a = tts.generate(ln["text"], sid=ln["voice"], speed=ln.get("speed", 1.0))
    sf.write(os.path.join(out, ln["key"] + ".wav"), a.samples, a.sample_rate, subtype="PCM_16")
    print(f'{ln["key"]:14s} voice {ln["voice"]:2d}: {len(a.samples) / a.sample_rate:5.2f} s ({(time.time() - t) * 1000:5.0f} ms) "{ln["text"]}"')
print(f"{len(lines)} lines -> {out} ({os.path.basename(model)})")
