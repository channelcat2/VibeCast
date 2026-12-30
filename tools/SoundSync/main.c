/* Plays a film with VLC into receiver.c. Arguments: film, 1 to use VibeCast's part of VLC, start in seconds, then steps such as wait:5000 jump:40000 delay:-100 pause:2000. */
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef SSIZE_T ssize_t;
#include <vlc/vlc.h>

static void Log(void *d, int level, const libvlc_log_t *c, const char *f, va_list v)
{
    char t[1000];
    vsnprintf(t, sizeof t, f, v);
    if (strstr(t, "playback") || strstr(t, "buffer too") || strstr(t, "zeroes") || strstr(t, "failed to create audio output") || strstr(t, "sample frequency") || strstr(t, "pass-through") || getenv("SYNC_ALL")) printf("    vlc: %s\n", t);
}

int main(int n, char **a)
{
    const char *o[] = { "--aout=receiver", "--spdif", "--vout=vdummy", "--file-caching=1500", "--no-video-title-show" };
    libvlc_instance_t *lib = libvlc_new(5, o);
    if (!lib) { puts("no VLC"); return 1; }
    libvlc_log_set(lib, Log, NULL);
    libvlc_media_player_t *p = libvlc_media_player_new(lib);
    if (atoi(a[2]))
    {
        HMODULE own = LoadLibraryA("libvibecast_plugin.dll");
        int (*use)(void *, int, int, int) = own ? (void *)GetProcAddress(own, "vibecast_use") : NULL;
        if (!use) { puts("VibeCast's part is missing"); return 1; }
        printf("  VibeCast's part is in, %d outputs\n", use(p, 0, 0, 2));
    }
    libvlc_media_t *m = libvlc_media_new_path(lib, a[1]);
    char start[60];
    snprintf(start, sizeof start, ":start-time=%s", a[3]);
    if (atof(a[3]) > 0) libvlc_media_add_option(m, start);
    libvlc_media_player_set_media(p, m);
    libvlc_media_player_play(p);
    for (int i = 4; i < n; i++)
    {
        const int by = atoi(strchr(a[i], ':') + 1);
        printf("%s\n", a[i]);
        fflush(stdout);
        if (a[i][0] == 'w') Sleep(by);
        if (a[i][0] == 'j') libvlc_media_player_set_time(p, by);
        if (a[i][0] == 'd') libvlc_audio_set_delay(p, by * 1000LL);
        if (a[i][0] == 'p') { libvlc_media_player_set_pause(p, 1); Sleep(by); libvlc_media_player_set_pause(p, 0); }
    }
    int (*late)(int *) = (void *)GetProcAddress(GetModuleHandleA("libvibecast_plugin.dll"), "vibecast_late"), us;
    if (late && late(&us)) printf("  VibeCast says %.1f ms late\n", us / 1000.0);
    libvlc_media_player_stop(p);
    return 0;
}
