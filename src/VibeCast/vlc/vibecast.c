/*
 * Two small parts for VLC 3. A sound filter that does nothing by itself: VibeCast works on the sound, see SoundWork.cs. And a renderer for
 * subtitles that leaves the drawing to VLC's own, and starts that again when the look was changed. See SubtitleStyle.cs.
 * Built with build.ps1 against the headers that come with VideoLAN.LibVLC.Windows.
 *
 * Copyright (C) 2026 the authors of VibeCast. GNU General Public License, version 2 or any later version.
 */
#include <windows.h>
#include <stddef.h>
#include <string.h>
typedef SSIZE_T ssize_t;
#define __attribute__(x)
#define __PLUGIN__
#define MODULE_STRING "vibecast"
#include <vlc_common.h>
#include <vlc_plugin.h>
#include <vlc_filter.h>
#include <vlc_aout.h>
#include <vlc_block.h>
#include <vlc_modules.h>
#include <vlc_subpicture.h>

/* What VibeCast does. The channels are VLC's masks, and their order in the sound is VLC's own. A handle of 0 says no. */
typedef intptr_t (*open_fn)(int rate, int in, int out, int *delay);
typedef void (*work_fn)(intptr_t handle, const float *in, float *out, int frames);
typedef void (*mark_fn)(intptr_t handle);

static struct { open_fn open; work_fn work; mark_fn flush, close; } app;

/* skip counts the silence that comes out first. It is dropped, or everything would begin late. */
struct filter_sys_t { intptr_t handle; int delay; unsigned skip; };

__declspec(dllexport) void vibecast_connect(open_fn open, work_fn work, mark_fn flush, mark_fn close)
{
    app.work = work; app.flush = flush; app.close = close; app.open = open;
}

/* VLC opens an output with as many channels as the film has, and Windows takes that. The other speakers would then stay silent, whatever a
 * filter does. So while a mode is on, the output is opened with all of them. What leaves undecoded is not touched. */
static int (*real_start)(audio_output_t *, audio_sample_format_t *);
static volatile int speakers;

static unsigned Count(unsigned mask) { unsigned n = 0; for (; mask != 0; mask &= mask - 1) n++; return n; }

static int Start(audio_output_t *aout, audio_sample_format_t *fmt)
{
    const int all = speakers;
    if (all != 0 && AOUT_FMT_LINEAR(fmt) && fmt->channel_type == AUDIO_CHANNEL_TYPE_BITMAP && Count(all) > aout_FormatNbChannels(fmt))
    {
        fmt->i_format = VLC_CODEC_FL32;
        fmt->i_physical_channels = all;
        fmt->i_chan_mode = 0;
        aout_FormatPrepare(fmt);
    }
    return real_start(aout, fmt);
}

/* Puts the filter into the sound of a player, or takes it out, also while something plays. all are the speakers of the output, or 0.
 * passthrough is what mmdevice-passthrough takes, and counts from the next time that a sound track starts. Says how many outputs there were. */
__declspec(dllexport) int vibecast_use(void *player, int on, int all, int passthrough)
{
    speakers = on ? all : 0;
    vlc_object_t *mp = player;
    const char *chain = on ? MODULE_STRING : "";
    int found = 0;
    var_Create(mp, "mmdevice-passthrough", VLC_VAR_INTEGER);
    var_SetInteger(mp, "mmdevice-passthrough", passthrough);
    var_Create(mp, "audio-filter", VLC_VAR_STRING); /* For an output that is made later. */
    var_SetString(mp, "audio-filter", chain);
    vlc_list_t *children = vlc_list_children(mp);
    if (children == NULL) return 0;
    for (int i = 0; i < children->i_count; i++)
    {
        vlc_object_t *o = children->p_values[i].p_address;
        if (o->obj.object_type == NULL || strcmp(o->obj.object_type, "audio output")) continue;
        audio_output_t *aout = (audio_output_t *)o;
        if (aout->start != Start && (real_start == NULL || aout->start == real_start)) { real_start = aout->start; aout->start = Start; }
        var_SetString(o, "audio-filter", chain); /* VLC sets its filters up again when this changes. */
        found++;
    }
    vlc_list_release(children);
    return found;
}

static block_t *Work(filter_t *f, block_t *in)
{
    filter_sys_t *sys = f->p_sys;
    const unsigned frames = in->i_nb_samples;
    block_t *out = block_Alloc((size_t)frames * f->fmt_out.audio.i_bytes_per_frame);
    if (out != NULL)
    {
        app.work(sys->handle, (const float *)in->p_buffer, (float *)out->p_buffer, (int)frames);
        block_CopyProperties(out, in);
        /* What comes out was put in a little earlier. VLC goes by this time, so picture and sound stay together. */
        const vlc_tick_t back = CLOCK_FREQ * (vlc_tick_t)sys->delay / f->fmt_in.audio.i_rate;
        out->i_pts -= back;
        if (out->i_dts > VLC_TICK_INVALID) out->i_dts -= back;
        if (sys->skip > 0)
        {
            const unsigned drop = sys->skip < frames ? sys->skip : frames;
            const vlc_tick_t time = CLOCK_FREQ * (vlc_tick_t)drop / f->fmt_in.audio.i_rate;
            sys->skip -= drop;
            out->p_buffer += (size_t)drop * f->fmt_out.audio.i_bytes_per_frame;
            out->i_buffer -= (size_t)drop * f->fmt_out.audio.i_bytes_per_frame;
            out->i_nb_samples -= drop;
            out->i_pts += time;
            out->i_length -= time;
            if (out->i_nb_samples == 0) { block_Release(out); out = NULL; }
        }
    }
    block_Release(in);
    return out;
}

static void Flush(filter_t *f) { app.flush(f->p_sys->handle); f->p_sys->skip = f->p_sys->delay; }

static int Open(vlc_object_t *obj)
{
    filter_t *f = (filter_t *)obj;
    if (app.open == NULL || f->fmt_in.audio.i_physical_channels == 0 || f->fmt_out.audio.i_physical_channels == 0) return VLC_EGENERIC;
    filter_sys_t *sys = malloc(sizeof(*sys));
    if (sys == NULL) return VLC_ENOMEM;
    f->fmt_in.audio.i_format = VLC_CODEC_FL32;
    aout_FormatPrepare(&f->fmt_in.audio);
    f->fmt_out.audio.i_format = VLC_CODEC_FL32;
    f->fmt_out.audio.i_rate = f->fmt_in.audio.i_rate;
    aout_FormatPrepare(&f->fmt_out.audio);
    sys->delay = 0;
    sys->handle = app.open((int)f->fmt_in.audio.i_rate, f->fmt_in.audio.i_physical_channels, f->fmt_out.audio.i_physical_channels, &sys->delay);
    if (sys->handle == 0) { free(sys); return VLC_EGENERIC; }
    sys->skip = sys->delay;
    f->p_sys = sys;
    f->pf_audio_filter = Work;
    f->pf_flush = Flush;
    msg_Dbg(f, "sound mode, %d samples behind", sys->delay);
    return VLC_SUCCESS;
}

static void Close(vlc_object_t *obj)
{
    filter_t *f = (filter_t *)obj;
    app.close(f->p_sys->handle);
    free(f->p_sys);
}

/* ---- Subtitles ---- */

static volatile LONG looks; /* Goes up with every change. */

/* Sets how a player draws subtitles that are text, now and in later films. VLC's own renderer reads some of this only when it starts. */
__declspec(dllexport) void vibecast_subtitles(void *player, const char *font, int color, int scale, int outline, int thickness, int shadow, float distance, int back)
{
    vlc_object_t *mp = player;
    var_Create(mp, "freetype-font", VLC_VAR_STRING);
    var_SetString(mp, "freetype-font", font);
    const struct { const char *name; int value; } all[] =
    {
        { "freetype-color", color }, { "sub-text-scale", scale }, { "freetype-outline-opacity", outline }, { "freetype-outline-thickness", thickness },
        { "freetype-shadow-opacity", shadow }, { "freetype-background-opacity", back },
    };
    for (size_t i = 0; i < sizeof(all) / sizeof(all[0]); i++)
    {
        var_Create(mp, all[i].name, VLC_VAR_INTEGER);
        var_SetInteger(mp, all[i].name, all[i].value);
    }
    var_Create(mp, "freetype-shadow-distance", VLC_VAR_FLOAT);
    var_SetFloat(mp, "freetype-shadow-distance", distance);
    InterlockedIncrement(&looks);
}

typedef struct { filter_t *inner; LONG looks; } text_sys_t;

static void EndText(filter_t *t)
{
    if (t == NULL) return;
    if (t->p_module != NULL) module_unneed(t, t->p_module);
    vlc_object_release(t);
}

static filter_t *StartText(filter_t *f)
{
    filter_t *t = vlc_object_create(f, sizeof(*t));
    if (t == NULL) return NULL;
    t->owner = f->owner;
    t->pf_get_attachments = f->pf_get_attachments; /* Fonts that come with the film. */
    es_format_Init(&t->fmt_in, VIDEO_ES, 0);
    es_format_Init(&t->fmt_out, VIDEO_ES, 0);
    t->fmt_out.video = f->fmt_out.video;
    t->p_module = module_need(t, "text renderer", "freetype", true);
    var_Create(t, "spu-elapsed", VLC_VAR_INTEGER);
    var_Create(t, "text-rerender", VLC_VAR_BOOL);
    if (t->p_module != NULL) return t;
    EndText(t);
    return NULL;
}

static int RenderText(filter_t *f, subpicture_region_t *out, subpicture_region_t *in, const vlc_fourcc_t *chromas)
{
    text_sys_t *sys = (text_sys_t *)f->p_sys;
    const LONG now = looks;
    if (now != sys->looks)
    {
        sys->looks = now;
        filter_t *t = StartText(f);
        if (t != NULL) { EndText(sys->inner); sys->inner = t; } /* Otherwise the old one goes on. */
    }
    sys->inner->fmt_out.video = f->fmt_out.video; /* The size of the picture. */
    /* For words that light up one by one, as in karaoke. */
    var_SetInteger(sys->inner, "spu-elapsed", var_GetInteger(f, "spu-elapsed"));
    var_SetBool(sys->inner, "text-rerender", false);
    const int result = sys->inner->pf_render(sys->inner, out, in, chromas);
    if (var_GetBool(sys->inner, "text-rerender")) var_SetBool(f, "text-rerender", true);
    return result;
}

static int OpenText(vlc_object_t *obj)
{
    filter_t *f = (filter_t *)obj;
    text_sys_t *sys = malloc(sizeof(*sys));
    if (sys == NULL) return VLC_ENOMEM;
    sys->looks = looks;
    sys->inner = StartText(f);
    if (sys->inner == NULL) { free(sys); return VLC_EGENERIC; } /* VLC then takes its own. */
    f->p_sys = (filter_sys_t *)sys;
    f->pf_render = RenderText;
    return VLC_SUCCESS;
}

static void CloseText(vlc_object_t *obj)
{
    text_sys_t *sys = (text_sys_t *)((filter_t *)obj)->p_sys;
    EndText(sys->inner);
    free(sys);
}

vlc_module_begin()
    set_shortname("VibeCast")
    set_description("VibeCast sound modes")
    set_category(CAT_AUDIO)
    set_subcategory(SUBCAT_AUDIO_AFILTER)
    set_capability("audio filter", 0)
    add_shortcut("vibecast")
    set_callbacks(Open, Close)
    add_submodule()
    set_description("VibeCast subtitles")
    set_category(CAT_VIDEO)
    set_subcategory(SUBCAT_VIDEO_SUBPIC)
    set_capability("text renderer", 0)
    add_shortcut("vibecast_text")
    set_callbacks(OpenText, CloseText)
vlc_module_end()
