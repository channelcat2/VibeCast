# PlexTV

A Plex browser and player for a Windows PC on a TV. It plays the original files through VLC, with HDR output and Dolby Atmos passthrough, and works entirely from a remote. YouTube, Netflix, Crunchyroll and Twitch are one menu away.

## Run it

Needs Windows 10 or 11 (x64) and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). VLC is built in, so it does not have to be installed. The other services use the Microsoft Edge WebView2 Runtime, which Windows 11 includes.

```powershell
dotnet publish src/PlexTV -c Release -o dist/PlexTV
.\dist\PlexTV\PlexTV.exe
```

The first start shows a code to enter at [plex.tv/link](https://plex.tv/link).

## Remote and keyboard

| Button | Browsing | Playing |
| --- | --- | --- |
| Arrows | Move | Left/Right skip, Up shows progress, Down opens audio and subtitles |
| OK / Enter / Space | Open | Pause |
| Back / Backspace | Back, then the top bar | Hide controls, then stop |
| Esc | Menu: home, settings, window, exit | Pauses and opens a menu: audio, window, stop, exit |
| F11 / Alt+Enter | Switch between full screen and a window | Same, and F |
| Play, Pause, Stop | Play | Same |
| Rewind / Fast forward | | 1 minute |
| Channel or Page up/down | One screen | 5 minutes |
| Next / Previous | | Next or previous episode |
| Letter keys | Jump to that letter in a film or TV library | |

With a mouse: right-click a film for a menu of audio, subtitles and the rest, click or drag the timeline to move through a film, click the picture to pause, and double-click it to switch between full screen and a window. PlexTV remembers which one you used last.

Any remote that Windows sees as a keyboard or media remote works: USB and Bluetooth remotes, air mice, MCE infrared remotes, or a FLIRC receiver with the TV's own remote. Most PC graphics cards do not pass TV remote buttons over HDMI (CEC), so the TV's remote needs an adapter such as FLIRC or Pulse-Eight.

## YouTube, Netflix, Crunchyroll and Twitch

Open them from **Apps** in the top bar, from **Switch app** in the Esc menu, or with Ctrl+2 to Ctrl+5 (Ctrl+1 is Plex). Each one is the service's own website and player in a built-in Edge browser, because their streams are copy protected or only offered to their own players, so VLC cannot play them. Switching pauses the one you leave and keeps its place.

| Button | Browsing | Playing |
| --- | --- | --- |
| Arrows | Move the highlight | Left/Right skip, Up/Down reach the player's own controls |
| OK / Enter | Open. On a text field, opens the on-screen keyboard | Pause, or press Skip when the site offers it |
| Back / Backspace | Previous page | Leave the controls, then the video |
| Esc / Menu | Pause and open the menu: switch app, home, HDR, window | Same |

Sign in once on each site. The sign-ins stay in `%LOCALAPPDATA%\PlexTV\Web` on this PC. Websites only offer HDR while Windows has HDR on, so the Esc menu can turn it on until you go back to Plex. Dolby Atmos depends on what each website sends to a browser, which is often less than its TV app gets.

## Picture and sound

- **HDR**: "Automatic HDR" turns Windows HDR on for HDR films and off afterwards. HDR10 and HLG play as they are. Dolby Vision plays its HDR10 layer; profile 5 files have none and show wrong colours in VLC, so the film page warns about them.
- **Dolby Atmos**: set "Dolby Atmos and surround" to "Send to receiver" and pick the HDMI output. Atmos in Dolby Digital Plus (streaming-style files) is supported by VLC. Atmos in TrueHD (Blu-ray rips) has an [open VLC issue](https://code.videolan.org/videolan/vlc/-/issues/25293) and may not work on every setup.
- **Smooth motion**: "Match refresh rate" switches the screen to a multiple of the film's frame rate. A 120 Hz screen already fits 24 fps film and is left alone.

## How it is built

- `src/PlexTV.Core`: the Plex client (sign-in, server discovery, browsing, progress). No interface code.
- `src/PlexTV`: the WPF app. `TileBoard` draws the artwork rows, `Playback` runs VLC and the on-screen controls, `Displays` handles HDR and refresh rate. `WebApps` hosts the streaming sites, and `remote.js` runs inside them to make them work with a remote.
- `tests/PlexTV.Tests`: tests, with `FakePlex`, a stand-in Plex server.
- `tools/DemoServer`: runs that stand-in so the app can be tried without Plex. Make its artwork and film with `tools/make_demo_media.py`.

```powershell
dotnet test
```

Debug builds read `PLEXTV_SERVER` (a stand-in server's address), `PLEXTV_WINDOW` (such as `1280x720`) and `PLEXTV_SCRIPT` (see `Dev.cs`). Every build reads `PLEXTV_DATA` (settings folder) and `PLEXTV_LOG` (VLC log file, with tokens removed).

Settings are in `%LOCALAPPDATA%\PlexTV`. The Plex sign-in there is encrypted for your Windows account.
