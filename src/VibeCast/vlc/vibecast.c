/*
 * Three small parts for VLC 3. A sound filter that does nothing by itself: VibeCast works on the sound, see SoundWork.cs. And a renderer for
 * subtitles that leaves the drawing to VLC's own, and starts that again when the look was changed. See SubtitleStyle.cs.
 * And one that puts subtitles into the right place and shape in a film that is shown without its black bars. See BlackBars.cs.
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

/* Before a film begins and after a jump, VLC sends silence until the first sound is due. For what goes to a receiver undecoded in one of the
 * large formats, it reckons the length of that with another rate than the output has: four times too long for Dolby TrueHD and DTS-HD, whose
 * sound then stayed late for the whole film, and four times too short for Dolby Digital Plus. VLC's own output for Windows (wasapi.c) always
 * plays these at 192000 frames a second. So the silence gets the length here that it was meant to have. tools/SoundSync measures it. */
static void (*real_play)(audio_output_t *, block_t *);
static volatile unsigned undecoded; /* The true rate, or 0 when VLC reckons with the right one. */

/* How much later than its time in the film the sound leaves for the output, by VLC's clock, which the picture goes by too. In microseconds.
 * What a TV or receiver adds after that is not in it. */
static volatile LONG late;
static volatile LONG measured;
__declspec(dllexport) int vibecast_late(int *us) { *us = late; return measured; }

static void Measure(audio_output_t *aout, const block_t *b)
{
    static vlc_tick_t last;
    const vlc_tick_t now = mdate();
    vlc_tick_t wait;
    if (measured && now - last < CLOCK_FREQ / 2 || aout->time_get == NULL || b->i_pts <= VLC_TICK_INVALID || aout->time_get(aout, &wait) != 0) return;
    last = now;
    late = (LONG)(wait + now - b->i_pts);
    measured = 1;
}

static void Play(audio_output_t *aout, block_t *b)
{
    static const uint8_t nothing[8];
    const unsigned rate = undecoded, frames = b->i_nb_samples;
    /* What holds undecoded sound begins with a mark of its own. */
    const bool silent = b->i_buffer >= sizeof(nothing) && memcmp(b->p_buffer, nothing, sizeof(nothing)) == 0;
    if (!silent) Measure(aout, b);
    else if (rate != 0 && frames != 0 && b->i_length > 0)
    {
        const size_t frame = b->i_buffer / frames;
        const unsigned right = (unsigned)(b->i_length * rate / CLOCK_FREQ);
        if (right > frames)
        {
            block_t *longer = block_Alloc(right * frame);
            if (longer != NULL)
            {
                memset(longer->p_buffer, 0, longer->i_buffer);
                block_CopyProperties(longer, b);
                block_Release(b);
                b = longer;
                b->i_nb_samples = right;
            }
        }
        else if (right == 0) { block_Release(b); return; }
        else
        {
            b->i_nb_samples = right;
            b->i_buffer = right * frame;
        }
    }
    real_play(aout, b);
}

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
    const vlc_fourcc_t film = fmt->i_format;
    const bool large = AOUT_FMT_HDMI(fmt);
    measured = 0;
    const int result = real_start(aout, fmt);
    /* DTS goes out in the large format or in the old one, which VLC reckons right. */
    undecoded = result == VLC_SUCCESS && (large || film == VLC_CODEC_DTS && fmt->i_rate > 192000) ? 192000 : 0;
    return result;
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
        if (aout->play != Play && (real_play == NULL || aout->play == real_play)) { real_play = aout->play; aout->play = Play; }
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

/* Is told each line of text when it is drawn, on a thread of VLC. */
typedef void (*line_fn)(const char *text);
static volatile line_fn drawn;
__declspec(dllexport) void vibecast_lines(line_fn fn) { drawn = fn; }

static void Tell(const subpicture_region_t *in)
{
    const line_fn fn = drawn;
    char text[1024];
    size_t n = 0;
    if (fn == NULL || in == NULL) return;
    for (const text_segment_t *s = in->p_text; s != NULL; s = s->p_next)
        for (const char *c = s->psz_text; c != NULL && *c != 0 && n < sizeof(text) - 1; c++) text[n++] = *c;
    text[n] = 0;
    if (n > 0) fn(text);
}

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
    Tell(in);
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

/* ---- Subtitles of a film without its black bars ---- */

/* When a part of the video is left out, VLC 3 goes on reckoning with the whole of it: text ends up beside the middle, and pictures, which are made
 * for the whole video, are squeezed into the part that is left. Without anything left out, all of this passes everything on as it is. */

static bool IsCropped(const video_format_t *f) { return f->i_visible_height < f->i_height - f->i_height / 32; }

/* As if what is left were the whole video. */
static video_format_t Left(const video_format_t *f)
{
    video_format_t l = *f;
    if (!IsCropped(f)) return l;
    l.i_width = l.i_visible_width;
    l.i_height = l.i_visible_height;
    l.i_x_offset = l.i_y_offset = 0;
    return l;
}

typedef struct { subpicture_updater_t inner, own; } words_t;

static int CheckWords(subpicture_t *s, bool new_src, const video_format_t *src, bool new_dst, const video_format_t *dst, vlc_tick_t at)
{
    words_t *w = (words_t *)s->updater.p_sys;
    const video_format_t from = Left(src), to = Left(dst);
    s->updater = w->inner;
    const int result = s->updater.pf_validate(s, new_src, &from, new_dst, &to, at);
    s->updater = w->own;
    return result;
}

static void UpdateWords(subpicture_t *s, const video_format_t *src, const video_format_t *dst, vlc_tick_t at)
{
    words_t *w = (words_t *)s->updater.p_sys;
    const video_format_t from = Left(src), to = Left(dst);
    s->updater = w->inner;
    s->updater.pf_update(s, &from, &to, at);
    s->updater = w->own;
}

static void EndWords(subpicture_t *s)
{
    words_t *w = (words_t *)s->updater.p_sys;
    s->updater = w->inner;
    if (s->updater.pf_destroy != NULL) s->updater.pf_destroy(s);
    free(w);
}

enum { MOST = 8 };
typedef struct { int height, count, y[MOST]; } pictures_t; /* As they were made. */

/* Pictures keep their shape and their place in the film. Those in the bars move into the picture, each group of lines as one. */
static int PlacePictures(subpicture_t *s, bool new_src, const video_format_t *src, bool new_dst, const video_format_t *dst, vlc_tick_t at)
{
    (void)new_src; (void)new_dst; (void)dst; (void)at;
    const pictures_t *p = (const pictures_t *)s->updater.p_sys;
    const bool cropped = IsCropped(src);
    const int height = cropped ? (int)((int64_t)p->height * src->i_visible_height / src->i_height) : p->height;
    const int above = cropped ? (int)((int64_t)p->height * src->i_y_offset / src->i_height) : 0;
    const int margin = height / 25;
    int top = height, bottom = 0, i = 0;
    for (const subpicture_region_t *r = s->p_region; r != NULL && i < p->count; r = r->p_next, i++)
    {
        const int y = p->y[i] - above, end = y + (int)r->fmt.i_visible_height;
        if (y + end < height) { if (y < top) top = y; }
        else if (end > bottom) bottom = end;
    }
    const int down = cropped && top < 0 ? margin - top : 0, up = cropped && bottom > height ? bottom - (height - margin) : 0;
    i = 0;
    for (subpicture_region_t *r = s->p_region; r != NULL && i < p->count; r = r->p_next, i++)
    {
        const int y = p->y[i] - above;
        r->i_y = 2 * y + (int)r->fmt.i_visible_height < height ? y + down : y - up;
        if (r->i_y < 0) r->i_y = 0;
    }
    s->i_original_picture_height = height;
    return VLC_SUCCESS; /* Nothing has to be made anew. */
}

static void NoUpdate(subpicture_t *s, const video_format_t *src, const video_format_t *dst, vlc_tick_t at) { (void)s; (void)src; (void)dst; (void)at; }
static void EndPictures(subpicture_t *s) { free(s->updater.p_sys); }

static subpicture_t *Subtitle(filter_t *f, subpicture_t *s)
{
    (void)f;
    if (!s->b_subtitle) return s;
    if (s->updater.pf_validate != NULL && s->updater.pf_update != NULL)
    {
        words_t *w = malloc(sizeof(*w));
        if (w == NULL) return s;
        w->inner = s->updater;
        w->own = (subpicture_updater_t){ .pf_validate = CheckWords, .pf_update = UpdateWords, .pf_destroy = EndWords, .p_sys = (subpicture_updater_sys_t *)w };
        s->updater = w->own;
        return s;
    }
    /* Only pictures made for a whole 16:9 video, as on Blu-rays. */
    const int width = s->i_original_picture_width, height = s->i_original_picture_height;
    if (s->updater.pf_validate != NULL || s->p_region == NULL || !s->b_absolute || height <= 0 || abs(width * 9 - height * 16) > height / 4) return s;
    int count = 0;
    for (const subpicture_region_t *r = s->p_region; r != NULL; r = r->p_next) count++;
    if (count > MOST) return s;
    pictures_t *p = malloc(sizeof(*p));
    if (p == NULL) return s;
    p->height = height;
    p->count = 0;
    for (const subpicture_region_t *r = s->p_region; r != NULL; r = r->p_next) p->y[p->count++] = r->i_y;
    const subpicture_updater_t updater = { .pf_validate = PlacePictures, .pf_update = NoUpdate, .pf_destroy = EndPictures, .p_sys = (subpicture_updater_sys_t *)p };
    subpicture_t *n = subpicture_New(&updater); /* VLC only asks one that was made with an updater. */
    if (n == NULL) { free(p); return s; }
    n->i_channel = s->i_channel;
    n->i_order = s->i_order;
    n->i_start = s->i_start;
    n->i_stop = s->i_stop;
    n->b_ephemer = s->b_ephemer;
    n->b_fade = s->b_fade;
    n->b_subtitle = s->b_subtitle;
    n->b_absolute = s->b_absolute;
    n->i_original_picture_width = width;
    n->i_original_picture_height = height;
    n->i_alpha = s->i_alpha;
    n->p_region = s->p_region;
    s->p_region = NULL;
    subpicture_Delete(s);
    return n;
}

static int OpenPlace(vlc_object_t *obj) { ((filter_t *)obj)->pf_sub_filter = Subtitle; return VLC_SUCCESS; }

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
    add_submodule()
    set_description("VibeCast subtitles without black bars")
    set_category(CAT_VIDEO)
    set_subcategory(SUBCAT_VIDEO_SUBPIC)
    set_capability("sub filter", 0)
    add_shortcut("vibecast_place")
    set_callbacks(OpenPlace, NULL)
vlc_module_end()
