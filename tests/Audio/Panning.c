/* Offline rendering: no output device, desktop interaction or audible playback. */
#include "../../src/Audio/Native/Bridge.c"
#include <stdio.h>

int main(void)
{
    ma_engine engine;
    ma_engine_config config = ma_engine_config_init();
    float input[2048], output[8192];
    float pans[] = {-1.0f, -0.5f, 0.0f, 0.5f, 1.0f};
    int channels, i, p, v, failures = 0;
    config.noDevice = MA_TRUE;
    config.channels = 2;
    config.sampleRate = 48000;
    if (ma_engine_init(&config, &engine) != MA_SUCCESS) return 1;
    for (channels = 1; channels <= 2; ++channels) {
        ma_audio_buffer buffer;
        ma_audio_buffer_config source;
        ia_sound sound = {0};
        for (i = 0; i < 2048; ++i) input[i] = channels == 2 && i % 2 ? 0.125f : 0.25f;
        source = ma_audio_buffer_config_init(ma_format_f32, channels, 1024, input, NULL);
        if (ma_audio_buffer_init(&source, &buffer) != MA_SUCCESS) return 2;
        if (ma_sound_init_from_data_source(&engine, &buffer, MA_SOUND_FLAG_NO_SPATIALIZATION, NULL, &sound.sound) != MA_SUCCESS) return 3;
        sound.volume = 1;
        ia_sound_apply_mix(&sound);
        ma_sound_set_looping(&sound.sound, MA_TRUE);
        ma_sound_start(&sound.sound);
        for (v = 0; v < 2; ++v) for (p = 0; p < 5; ++p) {
            float volume = v ? 0.8f : 0.25f;
            float angle = (pans[p] + 1.0f) * (MA_PI / 4.0f);
            float expectedLeft = 0.25f * volume * cosf(angle);
            float expectedRight = (channels == 1 ? 0.25f : 0.125f) * volume * sinf(angle);
            /* Exercise both property orders; neither may overwrite the other. */
            if (v) { ia_sound_set_pan(&sound, pans[p]); ia_sound_set_volume(&sound, volume); }
            else { ia_sound_set_volume(&sound, volume); ia_sound_set_pan(&sound, pans[p]); }
            if (ma_engine_read_pcm_frames(&engine, output, 4096, NULL) != MA_SUCCESS) return 4;
            if (fabsf(output[8190] - expectedLeft) > 0.0001f ||
                fabsf(output[8191] - expectedRight) > 0.0001f ||
                ia_sound_get_volume(&sound) != volume || ia_sound_get_pan(&sound) != pans[p]) {
                printf("FAIL channels=%d pan=%f volume=%f: L=%f R=%f expected L=%f R=%f\n",
                    channels, pans[p], volume, output[8190], output[8191], expectedLeft, expectedRight);
                ++failures;
            }
        }
        /* Compare steady-state amplitude at 375 Hz and 12 kHz, then reuse dry. */
        for (p = 0; p < 3; ++p) {
            float db = p == 0 ? -10.f : p == 1 ? -5.f : 0.f;
            for (v = 0; v < 2; ++v) {
                float expected = 0.25f * sqrtf(.5f) * powf(10.f, (v ? db : 0.f) / 20.f);
                float peak = 0;
                ma_sound_stop(&sound.sound);
                if (ia_sound_set_sonar(&sound, 0, db, 1) != MA_SUCCESS) return 5;

                ia_sound_set_volume(&sound, 1);
                for (i = 0; i < 1024 * channels; ++i)
                    input[i] = 0.25f * sinf(2 * MA_PI * ((i / channels) % 128) / (v ? 4 : 128));
                ma_sound_start(&sound.sound);
                if (ma_engine_read_pcm_frames(&engine, output, 4096, NULL) != MA_SUCCESS) return 6;
                for (i = 4096; i < 8192; i += 2) peak = fmaxf(peak, fabsf(output[i]));
                if (fabsf(peak - expected) > .003f) {
                    printf("FAIL shelf %f dB high=%d peak=%f expected=%f\n", db, v, peak, expected);
                    ++failures;
                }
            }
        }
        /* Check the processed samples while changing sides on a live voice. */
        for (p = -1; p <= 1; p += 2) {
            int nearEar = p > 0 ? 1 : 0, farEar = 1 - nearEar;
            int nearPeak = -1, farPeak = -1;
            float nearMax = 0, farMax = 0;
            if (ia_sound_set_sonar(&sound, (float)p, 0, 1) != MA_SUCCESS) return 7;
            for (i = 0; i < 1024 * channels; ++i) input[i] = .25f;
            ma_engine_read_pcm_frames(&engine, output, 4096, NULL);
            if (fabsf(output[8190+farEar] / output[8190+nearEar] - powf(10.f, -12.f/20)) > .002f)
                { printf("FAIL side level %d\n", p); ++failures; }
            for (i = 0; i < 1024 * channels; ++i) input[i] = i / channels == 128 ? .25f : 0;
            ma_engine_read_pcm_frames(&engine, output, 4096, NULL);
            for (i = 2048; i < 3072; ++i) {
                if (output[2*i+nearEar] > nearMax) { nearMax = output[2*i+nearEar]; nearPeak = i; }
                if (output[2*i+farEar] > farMax) { farMax = output[2*i+farEar]; farPeak = i; }
            }
            if (abs(farPeak - nearPeak - 32) > 1)
                { printf("FAIL ear delay %d: %d\n", p, farPeak-nearPeak); ++failures; }
            for (i = 0; i < 1024 * channels; ++i)
                input[i] = .25f * sinf(2 * MA_PI * ((i / channels) % 8) / 8);
            ma_engine_read_pcm_frames(&engine, output, 4096, NULL);
            nearMax = farMax = 0;
            for (i = 2048; i < 4096; ++i) {
                nearMax += output[2*i+nearEar]*output[2*i+nearEar];
                farMax += output[2*i+farEar]*output[2*i+farEar];
            }
            if (fabsf(10*log10f(farMax/nearMax) + 20) > 1)
                { printf("FAIL head shadow %d\n", p); ++failures; }
        }
        ma_sound_stop(&sound.sound);
        if (ia_sound_set_sonar(&sound, 0, 0, 0) != MA_SUCCESS) return 8;
        ia_sound_set_pan(&sound, 1);
        for (i = 0; i < 1024 * channels; ++i) input[i] = .25f;
        ma_sound_start(&sound.sound);
        ma_engine_read_pcm_frames(&engine, output, 4096, NULL);
        if (fabsf(output[8190]) > .001f || fabsf(output[8191] - .25f) > .001f)
            { printf("FAIL dry reuse\n"); ++failures; }
        ma_sound_uninit(&sound.sound);
        ma_audio_buffer_uninit(&buffer);
    }
    ma_engine_uninit(&engine);
    printf("Pan and shelf rendering: %d/46 checks passed.\n", 46 - failures);
    return failures ? 1 : 0;
}
