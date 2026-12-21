/* One sonar node per playing voice. Only the packed target crosses threads.
   The render callback owns the history and never allocates or changes routing. */
typedef struct {
    float b0, b1, b2, a1, a2, z1, z2;
} ia_shelf;

/* RBJ high shelf, slope 1. Preserve the delay state across bearing changes. */
static void ia_shelf_set(ia_shelf* s, float db, float hz, float rate)
{
    double a = pow(10.0, db / 40.0);
    double w = 2.0 * MA_PI * hz / rate;
    double c = cos(w), k = sqrt(2 * a) * sin(w);
    double p = a + 1, m = a - 1, d = p - m*c + k;
    s->b0 = (float)(a * (p + m*c + k) / d);
    s->b1 = (float)(-2*a * (m + p*c) / d);
    s->b2 = (float)(a * (p + m*c - k) / d);
    s->a1 = (float)(2 * (m - p*c) / d);
    s->a2 = (float)((p - m*c - k) / d);
}

static float ia_shelf_sample(ia_shelf* s, float x)
{
    float y = s->b0*x + s->z1;
    s->z1 = s->b1*x - s->a1*y + s->z2;
    s->z2 = s->b2*x - s->a2*y;
    return y;
}

#define IA_RING 512
typedef struct {
    ma_node_base base;
    ma_uint32 target, applied, cursor, channels;
    float rate, ring[IA_RING];
    ia_shelf rear, shadow[2];
    float gain[2], delay, nextGain[2], nextDelay;
} ia_sonar;

static void ia_sonar_target(ia_sonar* node, float pan, float rear)
{
    ma_uint32 lateral = (ma_uint32)(ma_clamp(pan, -1.f, 1.f) * 30000.f + 30000.5f);
    ma_uint32 cut = (ma_uint32)(ma_clamp(-rear, 0.f, 10.f) * 1000.f + .5f);
    ma_atomic_exchange_32(&node->target, (cut << 16) | lateral);
}

static void ia_sonar_process(ma_node* base, const float** input, ma_uint32* inCount,
                             float** output, ma_uint32* outCount)
{
    ia_sonar* n = (ia_sonar*)base;
    ma_uint32 i, frames = *outCount, target = ma_atomic_load_32(&n->target);
    ma_uint32 channels = n->channels;
    (void)inCount;
    if (!frames) return;
    if (target != n->applied) {
        float pan = ((float)(target & 65535) - 30000.f) / 30000.f;
        float mag = fabsf(pan);
        float ratio = powf(10.f, -12.f * mag / 20.f);
        float nearGain = 1.f / sqrtf(1.f + ratio*ratio);
        n->nextGain[0] = pan > 0 ? nearGain * ratio : nearGain;
        n->nextGain[1] = pan < 0 ? nearGain * ratio : nearGain;
        /* Spherical head path difference, capped at 0.66 ms at either side. */
        n->nextDelay = .00066f * n->rate * (asinf(pan) + pan) / (MA_PI/2.f + 1.f);
        ia_shelf_set(&n->rear, -(float)(target >> 16) / 1000.f, 3000, n->rate);
        ia_shelf_set(&n->shadow[0], pan > 0 ? -8*mag : 0, 1500, n->rate);
        ia_shelf_set(&n->shadow[1], pan < 0 ? -8*mag : 0, 1500, n->rate);
        if (n->applied == 0xffffffffu) {
            n->gain[0] = n->nextGain[0];
            n->gain[1] = n->nextGain[1];
            n->delay = n->nextDelay;
        }
        n->applied = target;
    }
    for (i = 0; i < frames; ++i) {
        const float* src = input[0] + i*channels;
        float* dst = output[0] + i*channels;
        float t = (float)(i+1) / frames;
        float delay = n->delay + t*(n->nextDelay - n->delay);
        float x = ia_shelf_sample(&n->rear, channels == 1 ? src[0] : .5f*(src[0]+src[1]));
        float lag = ma_min(fabsf(delay), IA_RING - 2.f);
        ma_uint32 index = n->cursor - (ma_uint32)lag;
        float fraction = lag - (ma_uint32)lag;
        float delayed;
        ma_uint32 ear;
        if (channels == 1) { dst[0] = x; continue; }
        n->ring[n->cursor++ % IA_RING] = x;
        delayed = n->ring[index % IA_RING]*(1-fraction) + n->ring[(index-1) % IA_RING]*fraction;
        for (ear = 0; ear < 2; ++ear) {
            float g = n->gain[ear] + t*(n->nextGain[ear] - n->gain[ear]);
            float sample = (ear == 0 ? delay > 0 : delay < 0) ? delayed : x;
            dst[ear] = g * ia_shelf_sample(&n->shadow[ear], sample);
        }
        for (ear = 2; ear < channels; ++ear) dst[ear] = 0;
    }
    n->gain[0] = n->nextGain[0];
    n->gain[1] = n->nextGain[1];
    n->delay = n->nextDelay;
}

static ma_node_vtable ia_sonar_vtable = { ia_sonar_process, NULL, 1, 1, 0 };
