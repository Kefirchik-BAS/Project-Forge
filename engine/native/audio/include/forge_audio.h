#ifndef FORGE_AUDIO_H
#define FORGE_AUDIO_H
#include <stdint.h>
#if defined(_WIN32)
# if defined(FORGE_AUDIO_EXPORTS)
# define FORGE_AUDIO_API __declspec(dllexport)
# else
# define FORGE_AUDIO_API __declspec(dllimport)
# endif
#else
# define FORGE_AUDIO_API __attribute__((visibility("default")))
#endif
#ifdef __cplusplus
extern "C" {
#endif
typedef struct ForgeAudioEngine ForgeAudioEngine;
typedef uint64_t ForgeAudioVoice;
enum { FORGE_AUDIO_OK = 0, FORGE_AUDIO_BAD_ARGUMENT = 1, FORGE_AUDIO_BACKEND_ERROR = 2,
       FORGE_AUDIO_LIMIT = 3, FORGE_AUDIO_NOT_FOUND = 4, FORGE_AUDIO_WRONG_MODE = 5 };
enum { FORGE_AUDIO_DEVICE = 0, FORGE_AUDIO_SILENT = 1 };
/* Calls must be serialized by the owner. The device callback is owned exclusively by the backend. */
FORGE_AUDIO_API uint32_t forge_audio_version(void);
FORGE_AUDIO_API int32_t forge_audio_create(uint32_t silent, ForgeAudioEngine** out_engine);
FORGE_AUDIO_API void forge_audio_destroy(ForgeAudioEngine* engine);
FORGE_AUDIO_API int32_t forge_audio_mode(const ForgeAudioEngine* engine, uint32_t* out_mode);
/* Copies existing validated PCM16. Input remains caller-owned. 16 voices and 64 MiB total. */
FORGE_AUDIO_API int32_t forge_audio_add_pcm16(ForgeAudioEngine* engine, const int16_t* samples,
    uint32_t sample_count, uint32_t channels, uint32_t sample_rate, ForgeAudioVoice* out_voice);
FORGE_AUDIO_API int32_t forge_audio_release(ForgeAudioEngine* engine, ForgeAudioVoice voice);
FORGE_AUDIO_API int32_t forge_audio_play(ForgeAudioEngine* engine, ForgeAudioVoice voice);
FORGE_AUDIO_API int32_t forge_audio_pause(ForgeAudioEngine* engine, ForgeAudioVoice voice);
FORGE_AUDIO_API int32_t forge_audio_stop(ForgeAudioEngine* engine, ForgeAudioVoice voice);
FORGE_AUDIO_API int32_t forge_audio_loop(ForgeAudioEngine* engine, ForgeAudioVoice voice, uint32_t loop);
FORGE_AUDIO_API int32_t forge_audio_volume(ForgeAudioEngine* engine, ForgeAudioVoice voice, float volume);
FORGE_AUDIO_API int32_t forge_audio_state(ForgeAudioEngine* engine, ForgeAudioVoice voice,
    uint64_t* out_frame, uint32_t* out_playing, uint32_t* out_ended);
/* Silent test backend only: bounded manual clock, output discarded. */
FORGE_AUDIO_API int32_t forge_audio_advance_silent(ForgeAudioEngine* engine, uint32_t frames);
#ifdef __cplusplus
}
#endif
#endif
