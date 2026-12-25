#include "forge_audio.h"
#include "miniaudio.h"
#include <algorithm>
#include <array>
#include <cmath>
#include <memory>

namespace {
constexpr uint64_t max_bytes = 64ULL * 1024 * 1024;
constexpr size_t max_voices = 16;
constexpr uint32_t mix_rate = 48000;

struct Voice {
    ma_audio_buffer buffer{};
    ma_sound sound{};
    bool buffer_ready = false;
    bool sound_ready = false;
    ForgeAudioVoice id = 0;
    uint64_t bytes = 0;
    ~Voice() {
        // Detach from the playback graph before freeing its PCM.
        if (sound_ready) ma_sound_uninit(&sound);
        if (buffer_ready) ma_audio_buffer_uninit(&buffer);
    }
};
}
struct ForgeAudioEngine {
    ma_engine backend{};
    bool ready = false;
    bool silent = false;
    uint64_t bytes = 0;
    ForgeAudioVoice next_id = 1;
    std::array<std::unique_ptr<Voice>, max_voices> voices{};
    ~ForgeAudioEngine() {
        if (ready) {
            for (auto& voice : voices) voice.reset();
            ma_engine_uninit(&backend);
        }
    }
    Voice* find(ForgeAudioVoice id) const {
        for (auto& voice : voices) if (voice && voice->id == id) return voice.get();
        return nullptr;
    }
};
namespace {
// Initialization occurs on the calling thread, never the device callback.
bool initialize(ForgeAudioEngine& engine, bool silent) {
    auto config = ma_engine_config_init();
    config.noDevice = silent ? MA_TRUE : MA_FALSE;
    config.channels = 2;
    config.sampleRate = mix_rate;
    if (ma_engine_init(&config, &engine.backend) != MA_SUCCESS) return false;
    engine.ready = true;
    engine.silent = silent;
    if (!silent) {
        const auto* device = ma_engine_get_device(&engine.backend);
        if (device == nullptr || device->pContext == nullptr || device->pContext->backend == ma_backend_null) {
            ma_engine_uninit(&engine.backend);
            engine.ready = false;
            return initialize(engine, true);
        }
    }
    return true;
}
int32_t result(ma_result value) { return value == MA_SUCCESS ? FORGE_AUDIO_OK : FORGE_AUDIO_BACKEND_ERROR; }
}
uint32_t forge_audio_version(void) { return 1; }
int32_t forge_audio_create(uint32_t silent, ForgeAudioEngine** out_engine) {
    if (!out_engine) return FORGE_AUDIO_BAD_ARGUMENT;
    *out_engine = nullptr;
    if (silent > 1) return FORGE_AUDIO_BAD_ARGUMENT;
    try {
        auto engine = std::make_unique<ForgeAudioEngine>();
        if (!initialize(*engine, silent != 0) && (silent != 0 || !initialize(*engine, true)))
            return FORGE_AUDIO_BACKEND_ERROR;
        *out_engine = engine.release();
        return FORGE_AUDIO_OK;
    } catch (...) { return FORGE_AUDIO_BACKEND_ERROR; }
}
void forge_audio_destroy(ForgeAudioEngine* engine) { delete engine; }
int32_t forge_audio_mode(const ForgeAudioEngine* engine, uint32_t* out_mode) {
    if (!engine || !out_mode) return FORGE_AUDIO_BAD_ARGUMENT;
    *out_mode = engine->silent ? FORGE_AUDIO_SILENT : FORGE_AUDIO_DEVICE;
    return FORGE_AUDIO_OK;
}
int32_t forge_audio_add_pcm16(ForgeAudioEngine* engine, const int16_t* samples, uint32_t sample_count,
    uint32_t channels, uint32_t sample_rate, ForgeAudioVoice* out_voice) {
    if (!out_voice) return FORGE_AUDIO_BAD_ARGUMENT;
    *out_voice = 0;
    if (!engine || !samples || sample_count == 0 || (channels != 1 && channels != 2) ||
        sample_count % channels != 0 || sample_rate < 8000 || sample_rate > 192000 ||
        static_cast<uint64_t>(sample_count / channels) > static_cast<uint64_t>(sample_rate) * 600)
        return FORGE_AUDIO_BAD_ARGUMENT;
    const auto bytes = static_cast<uint64_t>(sample_count) * sizeof(int16_t);
    if (bytes > max_bytes - engine->bytes || engine->next_id == 0) return FORGE_AUDIO_LIMIT;
    auto slot = std::find_if(engine->voices.begin(), engine->voices.end(), [](const auto& voice) { return !voice; });
    if (slot == engine->voices.end()) return FORGE_AUDIO_LIMIT;
    try {
        auto voice = std::make_unique<Voice>();
        auto config = ma_audio_buffer_config_init(ma_format_s16, channels, sample_count / channels, samples, nullptr);
        config.sampleRate = sample_rate;
        if (ma_audio_buffer_init_copy(&config, &voice->buffer) != MA_SUCCESS) return FORGE_AUDIO_BACKEND_ERROR;
        voice->buffer_ready = true;
        if (ma_sound_init_from_data_source(&engine->backend, &voice->buffer,
            MA_SOUND_FLAG_NO_SPATIALIZATION, nullptr, &voice->sound) != MA_SUCCESS) return FORGE_AUDIO_BACKEND_ERROR;
        voice->sound_ready = true;
        voice->bytes = bytes;
        voice->id = engine->next_id++;
        *out_voice = voice->id;
        engine->bytes += bytes;
        *slot = std::move(voice);
        return FORGE_AUDIO_OK;
    } catch (...) { return FORGE_AUDIO_BACKEND_ERROR; }
}
int32_t forge_audio_release(ForgeAudioEngine* engine, ForgeAudioVoice id) {
    if (!engine) return FORGE_AUDIO_BAD_ARGUMENT;
    for (auto& voice : engine->voices) {
        if (voice && voice->id == id) {
            engine->bytes -= voice->bytes;
            voice.reset();
            return FORGE_AUDIO_OK;
        }
    }
    return FORGE_AUDIO_NOT_FOUND;
}
int32_t forge_audio_play(ForgeAudioEngine* engine, ForgeAudioVoice id) {
    if (!engine) return FORGE_AUDIO_BAD_ARGUMENT;
    auto voice = engine->find(id);
    if (!voice) return FORGE_AUDIO_NOT_FOUND;
    if (ma_sound_at_end(&voice->sound) && ma_sound_seek_to_pcm_frame(&voice->sound, 0) != MA_SUCCESS)
        return FORGE_AUDIO_BACKEND_ERROR;
    return result(ma_sound_start(&voice->sound));
}
int32_t forge_audio_pause(ForgeAudioEngine* engine, ForgeAudioVoice id) {
    if (!engine) return FORGE_AUDIO_BAD_ARGUMENT;
    auto voice = engine->find(id);
    return voice ? result(ma_sound_stop(&voice->sound)) : FORGE_AUDIO_NOT_FOUND;
}
int32_t forge_audio_stop(ForgeAudioEngine* engine, ForgeAudioVoice id) {
    if (!engine) return FORGE_AUDIO_BAD_ARGUMENT;
    auto voice = engine->find(id);
    if (!voice) return FORGE_AUDIO_NOT_FOUND;
    if (ma_sound_stop(&voice->sound) != MA_SUCCESS) return FORGE_AUDIO_BACKEND_ERROR;
    return result(ma_sound_seek_to_pcm_frame(&voice->sound, 0));
}
int32_t forge_audio_loop(ForgeAudioEngine* engine, ForgeAudioVoice id, uint32_t loop) {
    if (!engine || loop > 1) return FORGE_AUDIO_BAD_ARGUMENT;
    auto voice = engine->find(id);
    if (!voice) return FORGE_AUDIO_NOT_FOUND;
    ma_sound_set_looping(&voice->sound, loop ? MA_TRUE : MA_FALSE);
    return FORGE_AUDIO_OK;
}
int32_t forge_audio_volume(ForgeAudioEngine* engine, ForgeAudioVoice id, float volume) {
    if (!engine || !std::isfinite(volume) || volume < 0 || volume > 1) return FORGE_AUDIO_BAD_ARGUMENT;
    auto voice = engine->find(id);
    if (!voice) return FORGE_AUDIO_NOT_FOUND;
    ma_sound_set_volume(&voice->sound, volume);
    return FORGE_AUDIO_OK;
}
int32_t forge_audio_state(ForgeAudioEngine* engine, ForgeAudioVoice id, uint64_t* out_frame,
    uint32_t* out_playing, uint32_t* out_ended) {
    if (!engine || !out_frame || !out_playing || !out_ended) return FORGE_AUDIO_BAD_ARGUMENT;
    auto voice = engine->find(id);
    if (!voice) return FORGE_AUDIO_NOT_FOUND;
    ma_uint64 frame = 0;
    if (ma_sound_get_cursor_in_pcm_frames(&voice->sound, &frame) != MA_SUCCESS) return FORGE_AUDIO_BACKEND_ERROR;
    *out_frame = static_cast<uint64_t>(frame);
    *out_playing = ma_sound_is_playing(&voice->sound) ? 1U : 0U;
    *out_ended = ma_sound_at_end(&voice->sound) ? 1U : 0U;
    return FORGE_AUDIO_OK;
}
int32_t forge_audio_advance_silent(ForgeAudioEngine* engine, uint32_t frames) {
    if (!engine || frames > mix_rate) return FORGE_AUDIO_BAD_ARGUMENT;
    if (!engine->silent) return FORGE_AUDIO_WRONG_MODE;
    // Fixed bounded discard buffer; the backend owns playback mixing.
    std::array<float, 1024 * 2> scratch{};
    while (frames) {
        const auto count = std::min(frames, uint32_t{1024});
        if (ma_engine_read_pcm_frames(&engine->backend, scratch.data(), count, nullptr) != MA_SUCCESS)
            return FORGE_AUDIO_BACKEND_ERROR;
        frames -= count;
    }
    return FORGE_AUDIO_OK;
}
