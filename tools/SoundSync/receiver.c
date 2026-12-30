/*
 * A sound output for VLC 3 that has no speakers. It keeps time exactly as VLC's own for Windows (modules/audio_output/wasapi.c) does with a
 * receiver behind it: 192000 frames a second for Dolby TrueHD, Dolby Digital Plus and DTS-HD, whatever VLC takes them for, and room for 200 ms.
 * For every piece of sound it says how much later than its time in the film it would be heard. The picture goes by the same clock.
 */
#include <windows.h>
#include <stdio.h>
#include <string.h>
typedef SSIZE_T ssize_t;
#define __attribute__(x)
#define __PLUGIN__
#define MODULE_STRING "receiver"
#include <vlc_common.h>
#include <vlc_plugin.h>
#include <vlc_aout.h>
#include <vlc_block.h>

#include <stdarg.h>
/* Into the file that SOUNDSYNC_OUT names, for a program without a console. */
static void Tell(const char *text, ...)
{
    const char *to = getenv("SOUNDSYNC_OUT");
    FILE *f = to ? fopen(to, "a") : stdout;
    if (f == NULL) return;
    va_list v;
    va_start(v, text);
    vfprintf(f, text, v);
    va_end(v);
    if (to) fclose(f); else fflush(f);
}

struct aout_sys_t
{
    unsigned rate, room;
    uint64_t written;     /* Frames since the last flush. */
    vlc_tick_t began, paused, told; /* began: when the first of them was heard, as far as nothing ran dry. */
    bool running, raw, first;
    double worst, best, sum; int count;
};

static uint64_t Heard(struct aout_sys_t *s)
{
    if (!s->running) return 0;
    const vlc_tick_t now = s->paused ? s->paused : mdate();
    const uint64_t n = (uint64_t)(now - s->began) * s->rate / CLOCK_FREQ;
    if (n <= s->written) return n;
    s->began = now - (vlc_tick_t)(s->written * CLOCK_FREQ / s->rate); /* It ran dry. The clock of the output waits then. */
    return s->written;
}

static int TimeGet(audio_output_t *a, vlc_tick_t *delay)
{
    struct aout_sys_t *s = a->sys;
    *delay = (vlc_tick_t)((s->written - Heard(s)) * CLOCK_FREQ / s->rate);
    return 0;
}

static void Say(struct aout_sys_t *s)
{
    if (s->count) { Tell("  late by %6.1f ms (%.1f to %.1f, %d pieces)\n", s->sum / s->count, s->best, s->worst, s->count); }
    s->count = 0; s->sum = 0; s->worst = -1e9; s->best = 1e9;
}

static void Play(audio_output_t *a, block_t *b)
{
    struct aout_sys_t *s = a->sys;
    const bool sound = !s->raw || b->i_buffer >= 4 && b->p_buffer[0] == 0x72 && b->p_buffer[1] == 0xF8;
    vlc_tick_t delay;
    TimeGet(a, &delay);
    const double late = (mdate() + delay - b->i_pts) / 1000.0;
    if (!sound || s->first) { Tell("  %s at %+.1f ms, %.1f ms long, meant to be %.1f\n", sound ? "sound" : "silence", late, b->i_nb_samples * 1000.0 / s->rate, b->i_length / 1000.0); }
    if (sound)
    {
        s->first = false;
        s->sum += late; s->count++;
        if (late > s->worst) s->worst = late;
        if (late < s->best) s->best = late;
        if (mdate() - s->told > 2 * CLOCK_FREQ) { s->told = mdate(); Say(s); }
    }
    for (unsigned left = b->i_nb_samples; ; )
    {
        const uint64_t waiting = s->written - Heard(s);
        unsigned n = s->room - (unsigned)waiting;
        if (n > left) n = left;
        if (!s->running) { s->running = true; s->began = mdate(); }
        s->written += n;
        left -= n;
        if (left == 0) break;
        msleep((vlc_tick_t)s->room * (CLOCK_FREQ / 2) / s->rate);
    }
    block_Release(b);
}

static void Pause(audio_output_t *a, bool on, vlc_tick_t date)
{
    struct aout_sys_t *s = a->sys;
    (void)date;
    if (on) { Heard(s); s->paused = mdate(); }
    else if (s->paused) { s->began += mdate() - s->paused; s->paused = 0; }
}

static void Flush(audio_output_t *a, bool wait)
{
    struct aout_sys_t *s = a->sys;
    if (wait) return;
    Say(s);
    Tell("  flush\n");
    s->written = 0; s->running = false; s->paused = 0; s->first = true; s->told = mdate();
}

static int Start(audio_output_t *a, audio_sample_format_t *f)
{
    struct aout_sys_t *s = a->sys;
    memset(s, 0, sizeof(*s));
    s->rate = f->i_rate;
    s->raw = !AOUT_FMT_LINEAR(f);
    if (AOUT_FMT_HDMI(f) || f->i_format == VLC_CODEC_DTS)
    {
        s->rate = 192000;
        if (f->i_format == VLC_CODEC_DTS && !var_GetBool(a, "dtshd")) return VLC_EGENERIC;
        f->i_bytes_per_frame = f->i_format == VLC_CODEC_EAC3 ? 4 : 16;
        if (f->i_format != VLC_CODEC_EAC3) f->i_rate = 768000;
        f->i_format = VLC_CODEC_SPDIFL;
        f->i_frame_length = 1;
    }
    else if (s->raw) return VLC_EGENERIC;
    else { f->i_format = VLC_CODEC_FL32; aout_FormatPrepare(f); }
    s->room = s->raw ? s->rate / 5 : s->rate * 2;
    s->first = true;
    s->told = mdate();
    s->worst = -1e9; s->best = 1e9;
    Tell("  output opens: VLC counts %u a second, the output plays %u\n", f->i_rate, s->rate);
    return VLC_SUCCESS;
}

static void Stop(audio_output_t *a) { Say(a->sys); }

static int Open(vlc_object_t *o)
{
    audio_output_t *a = (audio_output_t *)o;
    if ((a->sys = calloc(1, sizeof(*a->sys))) == NULL) return VLC_ENOMEM;
    a->start = Start; a->stop = Stop; a->time_get = TimeGet; a->play = Play; a->pause = Pause; a->flush = Flush;
    a->volume_set = NULL; a->mute_set = NULL; a->device_select = NULL;
    return VLC_SUCCESS;
}
static void Close(vlc_object_t *o) { free(((audio_output_t *)o)->sys); }

vlc_module_begin()
    set_shortname("receiver")
    set_description("A receiver that only keeps time")
    set_capability("audio output", 10)
    add_shortcut("receiver", "adummy") /* A Debug build of VibeCast with VIBECAST_SILENT=1 asks for adummy, and gets this with VLC_PLUGIN_PATH. */
    set_category(CAT_AUDIO)
    set_subcategory(SUBCAT_AUDIO_AOUT)
    set_callbacks(Open, Close)
vlc_module_end()
