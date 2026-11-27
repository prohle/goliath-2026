/* GOLIATH brief 28, the voice: a piper VITS voice through sherpa-onnx's C API (onnxruntime underneath),
 * wrapped flat for P/Invoke so the C# side never marshals sherpa's nested config structs.
 * Brief 53 (brief 50's swap): voice_load_kokoro loads Kokoro-82M v1.0 (53 voice packs in voices.bin, an
 * English lexicon, espeak-ng for out-of-dictionary words) through the same handle; voice_say is unchanged
 * (sid picks the voice pack). voice_load (piper) stays as the fallback when the Kokoro files are absent. */
#include "sherpa-onnx/c-api/c-api.h"
#include <android/log.h>
#include <string.h>
#include <sys/resource.h>
#include <unistd.h>

#define API __attribute__((visibility("default")))

static const SherpaOnnxOfflineTts * g_tts = 0;

static void lower_priority(int nice_value) { setpriority(PRIO_PROCESS, (id_t) gettid(), nice_value); }

/* 0 on success. */
API int voice_load(const char * model, const char * tokens, const char * espeak_data, int threads, int nice_value) {
    lower_priority(nice_value);
    if (g_tts) return 0;
    SherpaOnnxOfflineTtsConfig c;
    memset(&c, 0, sizeof(c));
    c.model.vits.model = model;
    c.model.vits.tokens = tokens;
    c.model.vits.data_dir = espeak_data;
    c.model.vits.noise_scale = 0.667f;
    c.model.vits.noise_scale_w = 0.8f;
    c.model.vits.length_scale = 1.0f;
    c.model.num_threads = threads > 0 ? threads : 2;
    c.model.provider = "cpu";
    c.max_num_sentences = 1;
    g_tts = SherpaOnnxCreateOfflineTts(&c);
    return g_tts ? 0 : -1;
}

/* 0 on success. lexicon may be "" (espeak-ng alone). */
API int voice_load_kokoro(const char * model, const char * voices, const char * tokens, const char * espeak_data,
                          const char * lexicon, int threads, int nice_value) {
    lower_priority(nice_value);
    if (g_tts) return 0;
    SherpaOnnxOfflineTtsConfig c;
    memset(&c, 0, sizeof(c));
    c.model.kokoro.model = model;
    c.model.kokoro.voices = voices;
    c.model.kokoro.tokens = tokens;
    c.model.kokoro.data_dir = espeak_data;
    c.model.kokoro.length_scale = 1.0f;
    c.model.kokoro.lexicon = (lexicon && lexicon[0]) ? lexicon : 0;
    c.model.kokoro.lang = "en-us";
    c.model.num_threads = threads > 0 ? threads : 2;
    c.model.provider = "cpu";
    c.max_num_sentences = 1;
    g_tts = SherpaOnnxCreateOfflineTts(&c);
    return g_tts ? 0 : -1;
}

API int voice_rate(void) { return g_tts ? SherpaOnnxOfflineTtsSampleRate(g_tts) : 0; }
API int voice_speakers(void) { return g_tts ? SherpaOnnxOfflineTtsNumSpeakers(g_tts) : 0; }

/* Speaks text as speaker sid at speed into out (mono floats at voice_rate()). Returns the samples written
 * (capped at max), or < 0 on error. */
API int voice_say(const char * text, int sid, float speed, float * out, int max, int nice_value) {
    if (!g_tts || !text || !out || max <= 0) return -1;
    lower_priority(nice_value);
    const SherpaOnnxGeneratedAudio * a = SherpaOnnxOfflineTtsGenerate(g_tts, text, sid, speed);
    if (!a) return -2;
    int n = a->n < max ? a->n : max;
    memcpy(out, a->samples, sizeof(float) * (size_t) n);
    SherpaOnnxDestroyOfflineTtsGeneratedAudio(a);
    return n;
}

API void voice_free(void) {
    if (g_tts) SherpaOnnxDestroyOfflineTts(g_tts);
    g_tts = 0;
}
