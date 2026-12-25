#include "forge_audio.h"
#include <array>
#include <cstdlib>
#include <limits>
#include <cstdio>
#define REQUIRE(condition) do { if (!(condition)) { std::fprintf(stderr, "Contract failed at line %d\n", __LINE__); std::abort(); } } while(false)

int main() {
    ForgeAudioEngine* engine = nullptr;
    REQUIRE(forge_audio_create(1, &engine) == FORGE_AUDIO_OK && engine);
    uint32_t mode = 0;
    REQUIRE(forge_audio_mode(engine, &mode) == 0 && mode == FORGE_AUDIO_SILENT);
    // Silent source fixture only, discarded by the manual test backend.
    std::array<int16_t, 4800> samples{};
    ForgeAudioVoice id = 0;
    REQUIRE(forge_audio_add_pcm16(engine, samples.data(), samples.size(), 3, 48000, &id) == FORGE_AUDIO_BAD_ARGUMENT);
    REQUIRE(forge_audio_add_pcm16(engine, samples.data(), samples.size(), 1, 48000, &id) == 0 && id);
    REQUIRE(forge_audio_volume(engine, id, std::numeric_limits<float>::quiet_NaN()) == FORGE_AUDIO_BAD_ARGUMENT);
    REQUIRE(forge_audio_volume(engine, id, 0.5f) == 0);
    REQUIRE(forge_audio_play(engine, id) == 0);
    REQUIRE(forge_audio_advance_silent(engine, 1024) == 0);
    uint64_t frame = 0;
    uint32_t playing = 0, ended = 0;
    REQUIRE(forge_audio_state(engine, id, &frame, &playing, &ended) == 0 && playing && frame > 0);
    REQUIRE(forge_audio_pause(engine, id) == 0);
    REQUIRE(forge_audio_advance_silent(engine, 1024) == 0);
    REQUIRE(forge_audio_state(engine, id, &frame, &playing, &ended) == 0 && !playing);
    REQUIRE(forge_audio_stop(engine, id) == 0);
    REQUIRE(forge_audio_loop(engine, id, 1) == 0 && forge_audio_play(engine, id) == 0);
    REQUIRE(forge_audio_advance_silent(engine, 10000) == 0);
    REQUIRE(forge_audio_state(engine, id, &frame, &playing, &ended) == 0 && playing && !ended);
    REQUIRE(forge_audio_release(engine, id) == 0);
    REQUIRE(forge_audio_play(engine, id) == FORGE_AUDIO_NOT_FOUND);
    for (int i = 0; i < 16; ++i)
        REQUIRE(forge_audio_add_pcm16(engine, samples.data(), samples.size(), 1, 48000, &id) == 0);
    REQUIRE(forge_audio_add_pcm16(engine, samples.data(), samples.size(), 1, 48000, &id) == FORGE_AUDIO_LIMIT);
    forge_audio_destroy(engine);
}
