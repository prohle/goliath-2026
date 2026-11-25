#!/usr/bin/env bash
# GOLIATH brief 28: builds the three on-device AI plugins for Quest 3 (Android arm64-v8a) from pinned sources.
#   libgoliath_ear.so    whisper.cpp (STT)      ear.cpp
#   libgoliath_brain.so  llama.cpp (LLM)        brain.cpp
#   libgoliath_voice.so  sherpa-onnx C API (piper VITS TTS over onnxruntime)  voice.c
# Each .so links its library statically with every third-party symbol hidden, so whisper's and llama's
# ggml copies never collide. Output: My project/Assets/Plugins/Android/arm64-v8a (committed; rerun only
# when a pin changes). Run from WSL/Linux:  bash unity/native/build-native.sh
# Needs: git, curl, unzip, python3 (cmake + ninja come from a venv in the work dir).
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
OUT="$REPO/My project/Assets/Plugins/Android/arm64-v8a"
WORK="${GOLIATH_AI_WORK:-$HOME/.cache/goliath-ai}"

# Pins (also in THIRD_PARTY_NOTICES.md and unity/fetch-ai.ps1)
NDK_ZIP=android-ndk-r27c-linux.zip           # same NDK as Unity 6000.6.2f1 (r27c, 27.2.12479018)
LLAMA_URL=https://github.com/ggml-org/llama.cpp;     LLAMA_REV=b1b770d90d94cad9e9ea5b993bdbc383a522fb28   # tag v1.0.0
WHISPER_URL=https://github.com/ggml-org/whisper.cpp; WHISPER_REV=96ec4d9823e9d0211944172da35f9f29134af990 # tag v1.9.6
SHERPA_TAG=v1.13.8 # the last sherpa-onnx with espeak-ng inside (2.x needs the caller to phonemize)
SHERPA_TAR=sherpa-onnx-$SHERPA_TAG-android.tar.bz2
SHERPA_SHA=$(grep -i "^$SHERPA_TAR " "$HERE/pins.sha256" | cut -d' ' -f2)

mkdir -p "$WORK" "$OUT"
cd "$WORK"
if [ ! -x venv/bin/cmake ]; then python3 -m venv venv && venv/bin/pip install -q cmake ninja; fi
export PATH="$WORK/venv/bin:$PATH"
if [ ! -d android-ndk-r27c ]; then curl -fsSL -o "$NDK_ZIP" "https://dl.google.com/android/repository/$NDK_ZIP" && unzip -q "$NDK_ZIP" && rm "$NDK_ZIP"; fi
NDK="$WORK/android-ndk-r27c"
TC="$NDK/build/cmake/android.toolchain.cmake"
CLANG="$NDK/toolchains/llvm/prebuilt/linux-x86_64/bin"

pin() { # dir url rev
    if [ ! -d "$1/.git" ]; then git init -q "$1" && git -C "$1" remote add origin "$2"; fi
    if [ "$(git -C "$1" rev-parse HEAD 2>/dev/null)" != "$3" ]; then
        git -C "$1" fetch -q --depth 1 origin "$3" && git -C "$1" checkout -q FETCH_HEAD
    fi
}
pin llama.cpp "$LLAMA_URL" "$LLAMA_REV"
pin whisper.cpp "$WHISPER_URL" "$WHISPER_REV"

if [ ! -f "sherpa-$SHERPA_TAG/jniLibs/arm64-v8a/libsherpa-onnx-c-api.so" ]; then
    curl -fsSL -o "$SHERPA_TAR" "https://github.com/k2-fsa/sherpa-onnx/releases/download/$SHERPA_TAG/$SHERPA_TAR"
    echo "$SHERPA_SHA  $SHERPA_TAR" | sha256sum -c -
    mkdir -p "sherpa-$SHERPA_TAG" && tar xjf "$SHERPA_TAR" -C "sherpa-$SHERPA_TAG" && rm "$SHERPA_TAR"
fi
mkdir -p "sherpa-$SHERPA_TAG/include/sherpa-onnx/c-api"
[ -f "sherpa-$SHERPA_TAG/include/sherpa-onnx/c-api/c-api.h" ] || curl -fsSL -o "sherpa-$SHERPA_TAG/include/sherpa-onnx/c-api/c-api.h" \
    "https://raw.githubusercontent.com/k2-fsa/sherpa-onnx/$SHERPA_TAG/sherpa-onnx/c-api/c-api.h"

# XR2 Gen 2 cores are ARMv8.2 with dotprod and fp16 (no i8mm): ggml's quantised dot products use them.
COMMON=(-G Ninja -DCMAKE_TOOLCHAIN_FILE="$TC" -DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-29
        -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=OFF -DGGML_OPENMP=OFF -DGGML_NATIVE=OFF
        -DGGML_CPU_ARM_ARCH=armv8.2-a+dotprod+fp16 -DCMAKE_POSITION_INDEPENDENT_CODE=ON)
cmake -S llama.cpp -B build-llama "${COMMON[@]}" -DLLAMA_CURL=OFF -DLLAMA_OPENSSL=OFF -DLLAMA_BUILD_TESTS=OFF \
    -DLLAMA_BUILD_EXAMPLES=OFF -DLLAMA_BUILD_TOOLS=OFF -DLLAMA_BUILD_SERVER=OFF -DLLAMA_BUILD_COMMON=OFF >/dev/null
cmake --build build-llama --target llama -j"$(nproc)"
cmake -S whisper.cpp -B build-whisper "${COMMON[@]}" -DWHISPER_BUILD_TESTS=OFF -DWHISPER_BUILD_EXAMPLES=OFF \
    -DWHISPER_BUILD_SERVER=OFF -DWHISPER_CURL=OFF -DWHISPER_SDL2=OFF >/dev/null
cmake --build build-whisper --target whisper -j"$(nproc)"

CXX="$CLANG/aarch64-linux-android29-clang++"
CC="$CLANG/aarch64-linux-android29-clang"
LDF=(-shared -fPIC -O3 -fvisibility=hidden -Wl,--exclude-libs,ALL -Wl,--gc-sections -Wl,-z,max-page-size=16384 -s)
libs() { find "$1" -name '*.a' | sort -r | tr '\n' ' '; } # libllama/libwhisper first, then ggml*
# shellcheck disable=SC2046
"$CXX" -std=c++17 -O3 -fPIC -fvisibility=hidden -I llama.cpp/include -I llama.cpp/ggml/include "$HERE/brain.cpp" \
    -Wl,--start-group $(libs build-llama) -Wl,--end-group "${LDF[@]}" -static-libstdc++ -llog -lm -ldl \
    -o "$OUT/libgoliath_brain.so"
# shellcheck disable=SC2046
"$CXX" -std=c++17 -O3 -fPIC -fvisibility=hidden -I whisper.cpp/include -I whisper.cpp/ggml/include "$HERE/ear.cpp" \
    -Wl,--start-group $(libs build-whisper) -Wl,--end-group "${LDF[@]}" -static-libstdc++ -llog -lm -ldl \
    -o "$OUT/libgoliath_ear.so"
"$CC" -O2 -fPIC -fvisibility=hidden -I "sherpa-$SHERPA_TAG/include" "$HERE/voice.c" \
    -L "sherpa-$SHERPA_TAG/jniLibs/arm64-v8a" -lsherpa-onnx-c-api "${LDF[@]}" -llog -o "$OUT/libgoliath_voice.so"

for f in "$OUT"/libgoliath_*.so; do
    echo "$(basename "$f"): $(stat -c %s "$f") bytes, exports: $("$CLANG/llvm-nm" -D --defined-only "$f" | awk '$2=="T"{print $3}' | grep -E '^(ear|brain|voice)_' | tr '\n' ' ')"
done
