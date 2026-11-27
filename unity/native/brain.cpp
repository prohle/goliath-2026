// GOLIATH brief 28, the brain: llama.cpp behind a small C API for P/Invoke.
// brain_prefix() decodes a ChatML system prompt into the KV cache once per held creature (while the player
// is still talking); brain_reply() trims the cache back to that prefix, decodes only the new turns, and
// brain_next() streams one token piece per call. Two slots (KV sequences): one per hand, so two held
// ghosts can argue with each other without re-reading their personas. One caller thread at a time.
#include "llama.h"
#include <android/log.h>
#include <sys/resource.h>
#include <unistd.h>
#include <cstring>
#include <vector>
#include <string>

#define API extern "C" __attribute__((visibility("default")))

static llama_model * g_model = nullptr;
static llama_context * g_ctx = nullptr;
static const llama_vocab * g_vocab = nullptr;
static llama_sampler * g_smpl = nullptr;
static const int SLOTS = 3; // brief 53: slot 2 is the live Director (ShowRunner); 0 and 1 are the hands
static int g_prefix[SLOTS];   // tokens of each slot's cached system prefix
static int g_past[SLOTS];     // tokens in each slot's sequence now
static int g_slot = 0;        // the slot the reply streams from
static int g_seq_ctx = 0;     // context per slot
static int g_left = 0;     // tokens the reply may still emit
static llama_token g_last = -1;
static std::string g_pending; // bytes of an unfinished UTF-8 sequence
static std::vector<llama_token> g_said[SLOTS]; // each slot's recent reply tokens: the repeat penalty sees them,
static const int SAID = 128;                    // so a ghost does not recite its last reply word for word

static void on_log(ggml_log_level level, const char * text, void *) {
    if (level >= GGML_LOG_LEVEL_WARN) __android_log_print(ANDROID_LOG_WARN, "goliath_brain", "%s", text);
}

static void lower_priority(int nice_value) { setpriority(PRIO_PROCESS, (id_t) gettid(), nice_value); }

static bool decode(const llama_token * toks, int count, int slot, bool logits_last) {
    const int nb = (int) llama_n_batch(g_ctx);
    llama_batch b = llama_batch_init(nb, 0, 1);
    bool ok = true;
    for (int i = 0; i < count && ok; i += nb) {
        int n = count - i < nb ? count - i : nb;
        if (g_past[slot] + n >= g_seq_ctx) { ok = false; break; }
        b.n_tokens = n;
        for (int j = 0; j < n; j++) {
            b.token[j] = toks[i + j];
            b.pos[j] = g_past[slot] + j;
            b.n_seq_id[j] = 1;
            b.seq_id[j][0] = slot;
            b.logits[j] = logits_last && i + j == count - 1;
        }
        if (llama_decode(g_ctx, b) != 0) ok = false;
        else g_past[slot] += n;
    }
    llama_batch_free(b);
    return ok;
}

static bool tokenize(const char * text, std::vector<llama_token> & out) {
    int len = (int) strlen(text);
    out.resize(len + 16);
    int n = llama_tokenize(g_vocab, text, len, out.data(), (int) out.size(), false, true);
    if (n < 0) {
        out.resize(-n);
        n = llama_tokenize(g_vocab, text, len, out.data(), (int) out.size(), false, true);
    }
    if (n < 0) return false;
    out.resize(n);
    return true;
}

/// 0 on success.
API int brain_load(const char * model_path, int n_ctx, int threads, int nice_value) {
    lower_priority(nice_value);
    llama_log_set(on_log, nullptr);
    if (g_ctx) return 0;
    llama_backend_init();
    llama_model_params mp = llama_model_default_params();
    mp.n_gpu_layers = 0;
    g_model = llama_model_load_from_file(model_path, mp);
    if (!g_model) return -1;
    llama_context_params cp = llama_context_default_params();
    g_seq_ctx = n_ctx > 0 ? n_ctx : 1024;
    cp.n_ctx = (uint32_t) (g_seq_ctx * SLOTS);
    cp.n_seq_max = SLOTS;
    cp.n_batch = 512;
    cp.n_ubatch = 512;
    cp.n_threads = threads > 0 ? threads : 3;
    cp.n_threads_batch = cp.n_threads;
    cp.no_perf = true;
    g_ctx = llama_init_from_model(g_model, cp);
    if (!g_ctx) return -2;
    g_vocab = llama_model_get_vocab(g_model);
    return 0;
}

static bool bad_slot(int slot) { return slot < 0 || slot >= SLOTS; }

/// Decodes text (ChatML, special tokens parsed) as slot's cached prefix. Returns its token count or < 0.
API int brain_prefix(const char * text, int slot, int nice_value) {
    if (!g_ctx || bad_slot(slot)) return -1;
    lower_priority(nice_value);
    llama_memory_seq_rm(llama_get_memory(g_ctx), slot, -1, -1);
    g_past[slot] = 0;
    g_prefix[slot] = 0;
    g_said[slot].clear();
    std::vector<llama_token> toks;
    if (!tokenize(text, toks)) return -2;
    if (!decode(toks.data(), (int) toks.size(), slot, false)) {
        llama_memory_seq_rm(llama_get_memory(g_ctx), slot, -1, -1);
        g_past[slot] = 0;
        return -3;
    }
    g_prefix[slot] = g_past[slot];
    return g_prefix[slot];
}

/// Arms a reply in slot. keep = 0: trims the sequence to its persona prefix and decodes text (the turns
/// after it, ending with the assistant header). keep = 1: the conversation so far stays in the cache (the
/// last reply's tokens included) and text is only what follows it ("<|im_end|>\n<|im_start|>user..."), so a
/// reply costs its own user turn, not the whole history again. Returns the tokens decoded, -3 when the
/// slot's context is full (call again with keep = 0 and the history), other negatives on error.
API int brain_reply(const char * text, int slot, int keep, float temp, float top_p, int top_k, float repeat_penalty,
                    int max_tokens, unsigned int seed, int nice_value) {
    if (!g_ctx || bad_slot(slot)) return -1;
    lower_priority(nice_value);
    if (!keep || g_past[slot] < g_prefix[slot]) {
        llama_memory_seq_rm(llama_get_memory(g_ctx), slot, g_prefix[slot], -1);
        g_past[slot] = g_prefix[slot];
    }
    // the last sampled token was never decoded: the text that follows closes the turn itself
    g_last = -1;
    g_slot = slot;
    g_left = 0;
    std::vector<llama_token> toks;
    if (!tokenize(text, toks) || toks.empty()) return -2;
    if (g_past[slot] + (int) toks.size() + max_tokens + 8 >= g_seq_ctx) return -3;
    int before = g_past[slot];
    if (!decode(toks.data(), (int) toks.size(), slot, true)) {
        llama_memory_seq_rm(llama_get_memory(g_ctx), slot, before, -1);
        g_past[slot] = before;
        return -4;
    }
    if (g_smpl) llama_sampler_free(g_smpl);
    g_smpl = llama_sampler_chain_init(llama_sampler_chain_default_params());
    llama_sampler_chain_add(g_smpl, llama_sampler_init_top_k(top_k)); // first: the penalties then scan k, not the vocab
    llama_sampler_chain_add(g_smpl, llama_sampler_init_penalties(llama_vocab_n_tokens(g_vocab), SAID, repeat_penalty, 0.0f, 0.0f));
    llama_sampler_chain_add(g_smpl, llama_sampler_init_top_p(top_p, 1));
    llama_sampler_chain_add(g_smpl, llama_sampler_init_temp(temp));
    llama_sampler_chain_add(g_smpl, llama_sampler_init_dist(seed));
    if (!keep) g_said[slot].clear();
    for (llama_token t : g_said[slot]) llama_sampler_accept(g_smpl, t);
    g_left = max_tokens;
    g_last = -1;
    g_pending.clear();
    return (int) toks.size();
}

static int utf8_complete_len(const std::string & s) {
    // Length of the longest prefix of s that ends on a whole UTF-8 sequence.
    int n = (int) s.size(), i = n - 1, back = 0;
    while (i >= 0 && back < 4 && ((unsigned char) s[i] & 0xC0) == 0x80) { i--; back++; }
    if (i < 0) return n;
    unsigned char c = (unsigned char) s[i];
    int need = c < 0x80 ? 1 : (c >> 5) == 6 ? 2 : (c >> 4) == 14 ? 3 : (c >> 3) == 30 ? 4 : 1;
    return (n - i) >= need ? n : i;
}

/// The next piece of the reply into out (UTF-8, NUL-terminated). Returns its byte length (0 is possible
/// for a partial UTF-8 sequence), -1 at the end of the reply, < -1 on error.
API int brain_next(char * out, int out_len, int nice_value) {
    if (!g_ctx || !g_smpl) return -2;
    if (g_left <= 0) return -1;
    lower_priority(nice_value);
    if (g_last >= 0 && !decode(&g_last, 1, g_slot, true)) { g_left = 0; return -3; }
    llama_token t = llama_sampler_sample(g_smpl, g_ctx, -1);
    if (llama_vocab_is_eog(g_vocab, t)) { g_left = 0; return -1; }
    g_last = t;
    g_left--;
    g_said[g_slot].push_back(t);
    if ((int) g_said[g_slot].size() > SAID) g_said[g_slot].erase(g_said[g_slot].begin());
    char piece[256];
    int n = llama_token_to_piece(g_vocab, t, piece, sizeof(piece), 0, false);
    if (n < 0) n = 0;
    g_pending.append(piece, n);
    int ok = utf8_complete_len(g_pending);
    if (ok > out_len - 1) ok = out_len - 1;
    memcpy(out, g_pending.data(), ok);
    out[ok] = 0;
    g_pending.erase(0, ok);
    return ok;
}

API void brain_free(void) {
    if (g_smpl) llama_sampler_free(g_smpl);
    if (g_ctx) llama_free(g_ctx);
    if (g_model) llama_model_free(g_model);
    g_smpl = nullptr; g_ctx = nullptr; g_model = nullptr; g_vocab = nullptr;
}
