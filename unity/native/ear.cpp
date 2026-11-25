// GOLIATH brief 28, the ear: whisper.cpp behind a three-function C API for P/Invoke (IL2CPP-safe: flat
// pointers and ints only). Built static against whisper/ggml with every third-party symbol hidden
// (-Wl,--exclude-libs,ALL), so this .so and brain.so each carry their own private ggml.
#include "whisper.h"
#include <android/log.h>
#include <sys/resource.h>
#include <unistd.h>
#include <cstring>
#include <vector>
#include <string>

#define API extern "C" __attribute__((visibility("default")))

static whisper_context * g_ctx = nullptr;
static int g_threads = 3;

static void on_log(ggml_log_level level, const char * text, void *) {
    if (level >= GGML_LOG_LEVEL_WARN) __android_log_print(ANDROID_LOG_WARN, "goliath_ear", "%s", text);
}

// The calling (worker) thread and every ggml thread it spawns run under the game's render and main threads.
static void lower_priority(int nice_value) { setpriority(PRIO_PROCESS, (id_t) gettid(), nice_value); }

/// 0 on success.
API int ear_load(const char * model_path, int threads, int nice_value) {
    lower_priority(nice_value);
    whisper_log_set(on_log, nullptr);
    if (g_ctx) return 0;
    whisper_context_params cp = whisper_context_default_params();
    cp.use_gpu = false;
    cp.flash_attn = true;
    g_ctx = whisper_init_from_file_with_params(model_path, cp);
    g_threads = threads > 0 ? threads : 3;
    return g_ctx ? 0 : -1;
}

/// Transcribes one phrase of 16 kHz mono float PCM into out (UTF-8, NUL-terminated). audio_ctx: 0 = fit
/// the encoder to the phrase (fast), < 0 = the full 30 s window (slow, never loops). Returns the byte
/// length, or a negative error.
API int ear_transcribe(const float * pcm, int n, char * out, int out_len, int audio_ctx, int nice_value) {
    if (!g_ctx || !pcm || n <= 0 || !out || out_len <= 1) return -1;
    lower_priority(nice_value);
    // whisper wants a second at least; pad the phrase with silence.
    const int min_n = 16000 + 1600;
    std::vector<float> buf(pcm, pcm + n);
    if ((int) buf.size() < min_n) buf.resize(min_n, 0.0f);
    whisper_full_params p = whisper_full_default_params(WHISPER_SAMPLING_GREEDY);
    p.n_threads = g_threads;
    p.translate = false;
    p.no_context = true;
    p.no_timestamps = true;
    p.single_segment = true;
    p.print_special = p.print_progress = p.print_realtime = p.print_timestamps = false;
    p.language = "en";
    p.detect_language = false;
    p.suppress_blank = true;
    p.suppress_nst = true;
    p.temperature = 0.0f;
    p.temperature_inc = 0.0f; // no fallback re-decodes: latency over perfection
    // Speech runs about 3 words (4 tokens) a second: a cap at twice that stops a decoder loop early.
    p.max_tokens = 8 + (int) (n * 8LL / 16000);
    if (audio_ctx == 0) {
        // The audio-context trick: encode only the frames the phrase covers (+ a margin) instead of 30 s.
        int ctx = (int) (buf.size() / 320) + 128;
        ctx = ((ctx + 63) / 64) * 64;
        p.audio_ctx = ctx < 1500 ? ctx : 1500;
    } else p.audio_ctx = audio_ctx > 0 ? audio_ctx : 0;
    auto run = [&](std::string & text) -> bool {
        if (whisper_full(g_ctx, p, buf.data(), (int) buf.size()) != 0) return false;
        text.clear();
        int segs = whisper_full_n_segments(g_ctx);
        for (int i = 0; i < segs; i++) text += whisper_full_get_segment_text(g_ctx, i);
        return true;
    };
    std::string text;
    if (!run(text)) return -2;
    // The trimmed encoder sometimes loops the phrase ("put me down put me down ..."). Speech is ~15
    // characters a second: a transcript far longer than the audio allows is a loop, so redo it on the full
    // window, which never loops (~0.5 s on tiny.en instead of ~0.1 s).
    if (p.audio_ctx > 0 && (int) text.size() > 12 + (int) (n * 24LL / 16000)) {
        p.audio_ctx = 0;
        if (!run(text)) return -2;
    }
    int len = (int) text.size() < out_len - 1 ? (int) text.size() : out_len - 1;
    memcpy(out, text.data(), len);
    out[len] = 0;
    return len;
}

API void ear_free(void) {
    if (g_ctx) whisper_free(g_ctx);
    g_ctx = nullptr;
}
