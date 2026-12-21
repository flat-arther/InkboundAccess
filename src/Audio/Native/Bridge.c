#define MA_NO_ENCODING
#define STB_VORBIS_HEADER_ONLY
#include "../../../third_party/miniaudio/extras/stb_vorbis.c"
#define MINIAUDIO_IMPLEMENTATION
#include "../../../third_party/miniaudio/miniaudio.h"
#undef STB_VORBIS_HEADER_ONLY
#include "../../../third_party/miniaudio/extras/stb_vorbis.c"

#include "Sonar.h"

#define API __declspec(dllexport)

typedef struct {
    ma_sound sound;
    ma_decoder decoder;
    void* data;
    float volume;
    float pan;
    ia_sonar* sonar;
} ia_sound;

/* Use miniaudio's balance stage plus a common gain to produce Grimdark's
   equal-power curve. Keep caller volume/pan independent of those mixer values. */
static void ia_sound_apply_mix(ia_sound* s)
{
    if (s->sonar) {
        ma_sound_set_pan(&s->sound, 0);
        ma_sound_set_volume(&s->sound, s->volume);
        return;
    }
    float angle = (s->pan + 1.0f) * (MA_PI / 4.0f);
    float left = s->pan == 1.0f ? 0.0f : cosf(angle);
    float right = s->pan == -1.0f ? 0.0f : sinf(angle);
    float peak = left > right ? left : right;
    ma_sound_set_pan(&s->sound, right > left ? 1.0f - left / right : right / left - 1.0f);
    ma_sound_set_volume(&s->sound, s->volume * peak);
}

API const char* ia_error(int result)
{
    return ma_result_description(result);
}

API int ia_engine_create(ma_engine** output)
{
    ma_engine* engine = calloc(1, sizeof(ma_engine));
    ma_result result;
    *output = NULL;
    if (!engine) return MA_OUT_OF_MEMORY;
    result = ma_engine_init(NULL, engine);
    if (result != MA_SUCCESS) {
        free(engine);
        return result;
    }
    *output = engine;
    return MA_SUCCESS;
}

API void ia_engine_destroy(ma_engine* engine)
{
    ma_engine_uninit(engine);
    free(engine);
}

/* The decoder retains the encoded bytes for the entire sound lifetime. */
API int ia_sound_load(ma_engine* engine, const void* data, size_t size, ia_sound** output)
{
    ia_sound* sound = calloc(1, sizeof(ia_sound));
    ma_decoder_config config = ma_decoder_config_init(ma_format_f32, 0, 0);
    ma_result result;
    *output = NULL;
    if (!sound) return MA_OUT_OF_MEMORY;
    sound->data = malloc(size);
    if (!sound->data) {
        free(sound);
        return MA_OUT_OF_MEMORY;
    }
    memcpy(sound->data, data, size);
    result = ma_decoder_init_memory(sound->data, size, &config, &sound->decoder);
    if (result == MA_SUCCESS) {
        result = ma_sound_init_from_data_source(engine, &sound->decoder, MA_SOUND_FLAG_NO_SPATIALIZATION, NULL, &sound->sound);
        if (result != MA_SUCCESS) ma_decoder_uninit(&sound->decoder);
    }
    if (result != MA_SUCCESS) {
        free(sound->data);
        free(sound);
        return result;
    }
    sound->volume = 1.0f;
    ia_sound_apply_mix(sound);
    *output = sound;
    return MA_SUCCESS;
}

API void ia_sound_destroy(ia_sound* sound)
{
    ma_sound_uninit(&sound->sound);
    if (sound->sonar) {
        ma_node_uninit(sound->sonar, NULL);
        free(sound->sonar);
    }
    ma_decoder_uninit(&sound->decoder);
    free(sound->data);
    free(sound);
}

/* Attach once per pulse. Movement updates the existing node atomically. */
API int ia_sound_set_sonar(ia_sound* s, float pan, float rearDB, int enabled)
{
    ma_engine* engine = ma_sound_get_engine(&s->sound);
    ma_node* endpoint = ma_engine_get_endpoint(engine);
    ma_result result;
    s->pan = pan;
    if (!enabled) {
        if (s->sonar) {
            result = ma_node_attach_output_bus(&s->sound, 0, endpoint, 0);
            if (result != MA_SUCCESS) return result;
            ma_node_uninit(s->sonar, NULL);
            free(s->sonar);
            s->sonar = NULL;
            ia_sound_apply_mix(s);
        }
        return MA_SUCCESS;
    }
    if (s->sonar) {
        ia_sonar_target(s->sonar, pan, rearDB);
        return MA_SUCCESS;
    }
    ia_sonar* node = calloc(1, sizeof(*node));
    ma_node_config config = ma_node_config_init();
    if (!node) return MA_OUT_OF_MEMORY;
    node->channels = ma_engine_get_channels(engine);
    node->rate = (float)ma_engine_get_sample_rate(engine);
    node->applied = 0xffffffffu;
    ia_sonar_target(node, pan, rearDB);
    config.vtable = &ia_sonar_vtable;
    config.pInputChannels = config.pOutputChannels = &node->channels;
    result = ma_node_init(ma_engine_get_node_graph(engine), &config, NULL, node);
    if (result != MA_SUCCESS) { free(node); return result; }
    result = ma_node_attach_output_bus(node, 0, endpoint, 0);
    if (result == MA_SUCCESS) result = ma_node_attach_output_bus(&s->sound, 0, node, 0);
    if (result != MA_SUCCESS) {
        ma_node_uninit(node, NULL);
        free(node);
        return result;
    }
    s->sonar = node;
    ia_sound_apply_mix(s);
    return MA_SUCCESS;
}

API int ia_sound_play(ia_sound* sound)
{
    return ma_sound_start(&sound->sound);
}

API int ia_sound_pause(ia_sound* sound)
{
    return ma_sound_stop(&sound->sound);
}

API int ia_sound_stop(ia_sound* sound)
{
    ma_result result = ma_sound_stop(&sound->sound);
    if (result != MA_SUCCESS) return result;
    return ma_sound_seek_to_pcm_frame(&sound->sound, 0);
}

API void ia_sound_set_volume(ia_sound* s, float value)
{
    s->volume = value;
    ia_sound_apply_mix(s);
}
API float ia_sound_get_volume(ia_sound* s)
{
    return s->volume;
}

API void ia_sound_set_pitch(ia_sound* s, float value)
{
    ma_sound_set_pitch(&s->sound, value);
}
API float ia_sound_get_pitch(ia_sound* s)
{
    return ma_sound_get_pitch(&s->sound);
}

API void ia_sound_set_pan(ia_sound* s, float value)
{
    s->pan = ma_clamp(value, -1.0f, 1.0f);
    ia_sound_apply_mix(s);
}
API float ia_sound_get_pan(ia_sound* s)
{
    return s->pan;
}

API void ia_sound_set_min_distance(ia_sound* s, float value)
{
    ma_sound_set_min_distance(&s->sound, value);
}
API float ia_sound_get_min_distance(ia_sound* s)
{
    return ma_sound_get_min_distance(&s->sound);
}

API void ia_sound_set_max_distance(ia_sound* s, float value)
{
    ma_sound_set_max_distance(&s->sound, value);
}
API float ia_sound_get_max_distance(ia_sound* s)
{
    return ma_sound_get_max_distance(&s->sound);
}

API int ia_sound_get_playing(ia_sound* s)
{
    return ma_sound_is_playing(&s->sound);
}

API int ia_sound_get_looping(ia_sound* s)
{
    return ma_sound_is_looping(&s->sound);
}
API void ia_sound_set_looping(ia_sound* s, int value)
{
    ma_sound_set_looping(&s->sound, value);
}

API int ia_sound_get_spatialized(ia_sound* s)
{
    return ma_sound_is_spatialization_enabled(&s->sound);
}
API void ia_sound_set_spatialized(ia_sound* s, int value)
{
    ma_sound_set_spatialization_enabled(&s->sound, value);
}

API void ia_sound_set_position(ia_sound* s, float x, float y, float z)
{
    ma_sound_set_position(&s->sound, x, y, z);
}

API void ia_sound_set_direction(ia_sound* s, float x, float y, float z)
{
    ma_sound_set_direction(&s->sound, x, y, z);
}

API void ia_sound_set_velocity(ia_sound* s, float x, float y, float z)
{
    ma_sound_set_velocity(&s->sound, x, y, z);
}

API void ia_sound_get_position(ia_sound* s, float* x, float* y, float* z)
{
    ma_vec3f value = ma_sound_get_position(&s->sound);
    *x = value.x;
    *y = value.y;
    *z = value.z;
}
API void ia_sound_set_attenuation(ia_sound* s, int model)
{
    ma_sound_set_attenuation_model(&s->sound, (ma_attenuation_model)model);
}
API int ia_engine_set_volume(ma_engine* e, float volume)
{
    return ma_engine_set_volume(e, volume);
}
API float ia_engine_get_volume(ma_engine* e)
{
    return ma_engine_get_volume(e);
}
API void ia_listener_set_position(ma_engine* e, float x, float y, float z)
{
    ma_engine_listener_set_position(e, 0, x, y, z);
}

API void ia_listener_set_direction(ma_engine* e, float x, float y, float z)
{
    ma_engine_listener_set_direction(e, 0, x, y, z);
}

API void ia_listener_set_world_up(ma_engine* e, float x, float y, float z)
{
    ma_engine_listener_set_world_up(e, 0, x, y, z);
}

API void ia_listener_set_velocity(ma_engine* e, float x, float y, float z)
{
    ma_engine_listener_set_velocity(e, 0, x, y, z);
}
