# unity/fetch-ai.ps1 - brief 28: fetch the local AI's models and prebuilt runtimes by pinned hash from their
# official sources, into the Unity project (all git-ignored; licences in THIRD_PARTY_NOTICES.md):
#   My project/Assets/StreamingAssets/ai/   whisper tiny.en, the Qwen2.5 Instruct GGUF, the piper voice + espeak-ng-data,
#                                           manifest.txt (path + size per file: LocalAI copies them out of the APK)
#   My project/Assets/Plugins/Android/arm64-v8a/   libsherpa-onnx-c-api.so + libonnxruntime.so (sherpa-onnx v1.13.8)
# The three GOLIATH shims beside them (libgoliath_ear/brain/voice.so) are built by unity/native/build-native.sh
# and committed. Idempotent: a file whose hash already matches is not downloaded again (cache: $Cache).
# Usage (Windows PowerShell, repo root):  .\unity\fetch-ai.ps1 [-Brain 1.5b|0.5b]
# build-and-install.ps1 runs it before every build.

param(
    [ValidateSet("1.5b", "0.5b")] [string]$Brain = "1.5b",
    [string]$Cache = (Join-Path $env:LOCALAPPDATA "goliath-ai-cache")
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue" # Invoke-WebRequest is 10x slower with the progress bar
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo "My project"
$ai = Join-Path $project "Assets\StreamingAssets\ai"
$plugins = Join-Path $project "Assets\Plugins\Android\arm64-v8a"

# The pins. Hugging Face files are fetched at a fixed repo commit; GitHub assets by release tag. SHA-256 of every download.
$hf = "https://huggingface.co"
$whisper = @{ Url = "$hf/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-tiny.en-q8_0.bin"
              Sha = "5bc2b3860aa151a4c6e7bb095e1fcce7cf12c7b020ca08dcec0c6d018bb7dd94"; To = "whisper\ggml-tiny.en-q8_0.bin" }
$brains = @{
    "1.5b" = @{ Url = "$hf/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/91cad51170dc346986eccefdc2dd33a9da36ead9/qwen2.5-1.5b-instruct-q4_k_m.gguf"
                Sha = "6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e"; To = "llm\qwen2.5-1.5b-instruct-q4_k_m.gguf" }
    "0.5b" = @{ Url = "$hf/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/9217f5db79a29953eb74d5343926648285ec7e67/qwen2.5-0.5b-instruct-q4_k_m.gguf"
                Sha = "74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db"; To = "llm\qwen2.5-0.5b-instruct-q4_k_m.gguf" }
}
$voice = @{ Url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/vits-piper-en_US-libritts_r-medium-int8.tar.bz2"
            Sha = "7e4552e239988f4896872822b56e99e0e9e00958164e3f6bdf5ee14391fbe829" }
# Brief 53 (brief 50's swap): Kokoro-82M v1.0, int8 (Apache-2.0), 54 voice packs, the English lexicon + espeak-ng-data.
$kokoro = @{ Url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/kokoro-int8-multi-lang-v1_0.tar.bz2"
             Sha = "72c347230107ef8a31098ec4d468a605244beef5f1ed00db97efa13518800653" }
$sherpa = @{ Url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/v1.13.8/sherpa-onnx-v1.13.8-android.tar.bz2"
             Sha = "2ff63469a71cb6009aa2e3ed5f4a670f8abdcbe4bb9ffd23776afc792a6b4f44" }

function Get-Pinned($pin) {
    New-Item -ItemType Directory -Force -Path $Cache | Out-Null
    $file = Join-Path $Cache ([IO.Path]::GetFileName(([Uri]$pin.Url).AbsolutePath))
    if ((Test-Path $file) -and (Get-FileHash $file -Algorithm SHA256).Hash -eq $pin.Sha.ToUpper()) { return $file }
    Write-Host "  downloading $($pin.Url)"
    Invoke-WebRequest -Uri $pin.Url -OutFile "$file.part" -UseBasicParsing
    $got = (Get-FileHash "$file.part" -Algorithm SHA256).Hash
    if ($got -ne $pin.Sha.ToUpper()) { Remove-Item "$file.part"; throw "SHA-256 mismatch for $($pin.Url): got $got, pinned $($pin.Sha)" }
    Move-Item -Force "$file.part" $file
    return $file
}

function Expand-Tar($archive, $into) {
    New-Item -ItemType Directory -Force -Path $into | Out-Null
    & tar.exe -xjf $archive -C $into
    if ($LASTEXITCODE -ne 0) { throw "tar failed on $archive" }
}

Write-Host "== local AI (brief 28): models into $ai =="
New-Item -ItemType Directory -Force -Path $ai, $plugins | Out-Null

# whisper + the brain: plain files
foreach ($pin in @($whisper, $brains[$Brain])) {
    $src = Get-Pinned $pin
    $dst = Join-Path $ai $pin.To
    New-Item -ItemType Directory -Force -Path (Split-Path $dst) | Out-Null
    if (-not (Test-Path $dst) -or (Get-Item $dst).Length -ne (Get-Item $src).Length) { Copy-Item -Force $src $dst }
}
# one brain only: drop the other size if a previous run bundled it
Get-ChildItem (Join-Path $ai "llm") -Filter *.gguf | Where-Object { $_.Name -ne (Split-Path $brains[$Brain].To -Leaf) } | Remove-Item -Force

# the piper voice: the onnx, its tokens and espeak-ng-data (English dictionary only: the other 100+ languages are 15 MB)
$tts = Join-Path $ai "tts"
if (-not (Test-Path (Join-Path $tts "en_US-libritts_r-medium.onnx"))) {
    $tmp = Join-Path $Cache "voice-x"
    if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
    Expand-Tar (Get-Pinned $voice) $tmp
    $v = Join-Path $tmp "vits-piper-en_US-libritts_r-medium-int8"
    if (Test-Path $tts) { Remove-Item -Recurse -Force $tts }
    New-Item -ItemType Directory -Force -Path $tts | Out-Null
    Copy-Item (Join-Path $v "en_US-libritts_r-medium.onnx"), (Join-Path $v "tokens.txt"), (Join-Path $v "MODEL_CARD") $tts
    Copy-Item -Recurse (Join-Path $v "espeak-ng-data") $tts
    Get-ChildItem (Join-Path $tts "espeak-ng-data") -Filter *_dict | Where-Object { $_.Name -ne "en_dict" } | Remove-Item -Force
    Remove-Item -Recurse -Force $tmp
}

# Brief 53: the Kokoro voice (model.int8.onnx, voices.bin, tokens.txt, the US-English lexicon, English espeak-ng-data only).
# The piper voice above stays bundled as the fallback (LocalAI loads it only when Kokoro fails): never a silent ghost.
$kdir = Join-Path $ai "kokoro"
if (-not (Test-Path (Join-Path $kdir "model.int8.onnx"))) {
    $tmp = Join-Path $Cache "kokoro-x"
    if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
    Expand-Tar (Get-Pinned $kokoro) $tmp
    $k = Join-Path $tmp "kokoro-int8-multi-lang-v1_0"
    if (Test-Path $kdir) { Remove-Item -Recurse -Force $kdir }
    New-Item -ItemType Directory -Force -Path $kdir | Out-Null
    Copy-Item (Join-Path $k "model.int8.onnx"), (Join-Path $k "voices.bin"), (Join-Path $k "tokens.txt"), (Join-Path $k "lexicon-us-en.txt"), (Join-Path $k "LICENSE") $kdir
    Copy-Item -Recurse (Join-Path $k "espeak-ng-data") $kdir
    Get-ChildItem (Join-Path $kdir "espeak-ng-data") -Filter *_dict | Where-Object { $_.Name -ne "en_dict" } | Remove-Item -Force
    Remove-Item -Recurse -Force $tmp
}

# sherpa-onnx + onnxruntime for arm64
foreach ($lib in @("libsherpa-onnx-c-api.so", "libonnxruntime.so")) {
    if (-not (Test-Path (Join-Path $plugins $lib))) {
        $tmp = Join-Path $Cache "sherpa-x"
        if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
        Expand-Tar (Get-Pinned $sherpa) $tmp
        Copy-Item (Join-Path $tmp "jniLibs\arm64-v8a\libsherpa-onnx-c-api.so"), (Join-Path $tmp "jniLibs\arm64-v8a\libonnxruntime.so") $plugins
        Remove-Item -Recurse -Force $tmp
        break
    }
}

# the manifest LocalAI copies by (forward slashes, path then size); no Unity .meta files
$lines = @("# brief 28: written by unity/fetch-ai.ps1 - path size (bytes), relative to StreamingAssets/ai")
Get-ChildItem $ai -Recurse -File | Where-Object { $_.Name -ne "manifest.txt" -and $_.Extension -ne ".meta" } | Sort-Object FullName | ForEach-Object {
    $rel = $_.FullName.Substring($ai.Length + 1).Replace('\', '/')
    $lines += "$rel $($_.Length)"
}
[IO.File]::WriteAllLines((Join-Path $ai "manifest.txt"), $lines)
$mb = [math]::Round(((Get-ChildItem $ai -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB)
Write-Host "OK: $($lines.Count - 1) files, $mb MB in StreamingAssets/ai (brain $Brain); sherpa-onnx + onnxruntime in Plugins/Android/arm64-v8a."
foreach ($lib in @("libgoliath_ear.so", "libgoliath_brain.so", "libgoliath_voice.so")) {
    if (-not (Test-Path (Join-Path $plugins $lib))) { Write-Warning "$lib missing: run  bash unity/native/build-native.sh  from WSL" }
}
