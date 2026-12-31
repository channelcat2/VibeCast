---
title: Working on VibeCast
description: Build it, try it without a Plex server, and publish a version.
---

## Build it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
dotnet test -c Release
dotnet publish src/VibeCast -c Release -o dist/VibeCast
.\dist\VibeCast\VibeCast.exe
```

A copy built this way does not update itself. It shares its settings with the installed one.

## Try it without Plex

`tools/DemoServer` is a stand-in Plex server. `tools/make_demo_media.py` makes simple artwork and a film for it, and `tools/site/art.py` the invented films on this site.

```powershell
python tools/site/art.py demo\media
dotnet run --project tools/DemoServer -- demo\media
```

Then start a Debug build with `VIBECAST_SERVER` set to the address it shows.

## This site

The pages are Markdown files in `docs`. GitHub turns them into this site whenever `main` changes. `docs/_data/nav.yml` is the menu. `tools/site/shots.py` takes all pictures again, and says at its top what it needs.

## What is where

- `src/VibeCast.Core`: the Plex client (sign-in, server discovery, browsing, progress). No interface code.
- `src/VibeCast`: the WPF app. `Launcher` is the home page, `PopupMenu` the menus and `MenuList` their lines, `SettingsScreen` the settings, where each section is a page of its own and some lead to pages under them, `Sounds` makes the menu sounds, `PlexPages` has the Plex pages, `Showcase` the artwork, previews and zoom, `Glide` moves and fades running video as a layer of its own, `TileBoard` draws the artwork rows, `Playback` runs VLC and the on-screen controls, `FilmSound` puts the sound modes of `VibeCast.Core` (`SoundModes`, `SoundWork`) into VLC through `vlc/vibecast.c`, `Displays` handles HDR and refresh rate, `Cec` the TV's remote. `Remotes` pairs Bluetooth remotes and reads their buttons and microphone, `RemoteActions` says what the buttons do, `RemotesScreen` is their page, `RemoteHelper` talks to the helper service, `Receivers` follows the audio receiver in use and turns its volume (what each brand understands is in `ReceiverKind`, `ReceiverLink` and `ReceiverSearch` of `VibeCast.Core`), `ReceiversScreen` is their page, `VolumeView` shows the volume, `VoiceSearch` follows what is said and `Speech` turns it into text. `WebApps` hosts the streaming sites, and `remote.js` runs inside them to make them work with a remote. For YouTube, `youtube.js` is the browsing screen and `watch.js` the one over a playing video. `common.js` has the logo and the account menu of all of them. `tv.js` is the screen of the other services, and `twitch.js`, `crunchyroll.js` and `netflix.js` say what is on it. `shelves.js` reads the rows of a service's own home page, for `disney.js`, `hulu.js`, `max.js` and `prime.js`.
- `src/VibeCast/Lean.cs` and `Pc.cs`: how much memory VibeCast keeps, by what the PC has, and when it gives some back. Every minute, `input.log` notes what is in use, when that has changed much.
- `src/VibeCast/Updates.cs`: finds, downloads and hands over new versions. `UpdateNotice` is the card that offers them, and `UpdateScreen` the page that updates VibeCast and all plugins in one go.
- `src/VibeCast.RemoteHelper`: the optional service that reads the button presses Windows drops. `Trace` listens to the Bluetooth driver, `Packets` picks out the remote, `Server` talks to VibeCast, `Launch` starts it when Home is pressed, `Wake` lets the remote wake the PC, `Keep` is what it remembers, and `Setup` installs and removes it.
- `src/VibeCast.Server`: the [server](server.md). `Program` answers, `Door` decides who gets in, `Store` keeps people and devices, `Parties` the parties, `Updater` fetches new versions, and `Reach` looks whether other houses get through. `Setup` installs it as a service of Windows, `compose.yaml` and `start.sh` are for Docker, and `install.sh` for Linux. `ServerHere` in `src/VibeCast` runs the Windows installer.
- `src/VibeCast.Updating`: the progress screen during an update, a small program of its own, because VibeCast is being replaced meanwhile. `Curtain.cs` opens and closes it.
- `src/VibeCast.Sdk`: what plugins are made against, and the parts of the interface they share with VibeCast. `PluginManager` adds and starts them, and `FilmFilter` draws their filters on films.
- `tests/VibeCast.Tests`: tests, with `FakePlex`, a stand-in Plex server. `AppScreenTests` opens every streaming app in Microsoft Edge without a window, on the invented pages in `Pages`. A new app needs a page there.
- `tools/DemoServer`: runs that stand-in so the app can be tried without Plex. Make its artwork and film with `tools/make_demo_media.py`.
- `tools/DemoReceivers`: pretends to be receivers on this PC alone, for the tests and to try the app with `VIBECAST_RECEIVERS`.
- `tools/make_icon.py`: draws the app's icon.

## Publish a new version

Whoever makes the change also releases it, from their own PC. Write what people will notice under **Next** in [CHANGES.md]({{ site.repo }}/blob/main/CHANGES.md), which the app shows as what's new. Commit it all, then run:

```powershell
.\tools\release.ps1
```

That runs the tests, builds the installer with [Velopack](https://velopack.io), pushes main and publishes the release with the next number. If any step fails, nothing is published. Add a number such as `0.2.0` to choose it yourself, or `-DryRun` to stop before pushing and publishing. `-Busy` is for a PC that other work keeps full: it runs with normal priority and fewer tests at once. It uses your Git sign-in for GitHub. Installed copies download only what changed since the version before.

`tools/test.ps1 <folder>` runs all tests of a plugin and notes which files passed. `tools/plugin.ps1 <folder>` publishes a plugin, and does not repeat the tests when exactly those files passed them on this PC. `tools/ship.ps1` merges several finished branches, tests the result once and publishes it, for a plugin or for VibeCast. It says at its top how to run it. Releases and full test runs started with these scripts wait for each other, so two never run at once.

## Try the server

```powershell
dotnet run --project src/VibeCast.Server
```

It shows a setup code, and `VIBECAST_LINK=127.0.0.1:30053` has a Debug VibeCast look only there. `.github/workflows/server.yml` builds the server from nothing at GitHub and installs it on fresh Windows and Linux machines and with Docker, each time something in it changes. The release brings `VibeCast.Server.zip`, which runs anywhere with the ASP.NET Core 10 runtime, and `VibeCastServer-win-Setup.exe`, the same with .NET inside. `src/VibeCast.Server/Dockerfile` makes an image, which is not published.

## Register the sign-in services

All servers use one registration of VibeCast at Google, Discord and Apple, whose public ids are in `src/VibeCast.Core/Logins.cs`. A service without an id is not offered. There is no secret, and none may ever go into this repository.

The services send the browser to these two addresses, which have to be registered exactly like this. `docs/login` is the page there, which only passes the answer on.

- `https://channelcat2.github.io/VibeCast/login/`
- `https://channelcat2.github.io/VibeCast/login/phone/`

| Service | Where | What |
| --- | --- | --- |
| Google | Google Cloud console, Google Auth Platform | A client of the type **Web application**, with the scope `openid` alone |
| Discord | Discord developer portal | An application with **Public client** turned on |
| Apple | Apple developer account, which costs money each year | A Services ID with Sign in with Apple |

To try it without an account, `VIBECAST_LOGIN_STANDIN` gives both the server and a Debug VibeCast the address of a stand-in, see `tools/DemoLogins`.

## Variables

Debug builds read `VIBECAST_SERVER` (a stand-in server's address), `VIBECAST_CAST` (a stand-in for YouTube's cast service and the port where phones ask, such as `http://127.0.0.1:5000/api/lounge/,5001`; without it a test copy can't be cast to), `VIBECAST_WINDOW` (such as `1280x720`, needed to start one: it runs on a Windows desktop that is never shown), `VIBECAST_DESKTOP` (`current` opens it on the desktop in use instead, and `first` on Desktop 1 when nobody is there), `VIBECAST_HDR` (a stand-in HDR screen), `VIBECAST_MOTION` (`1` keeps the home page moving over remote desktop) and `VIBECAST_SCRIPT` (see `Dev.cs`). Every build reads `VIBECAST_DATA` (settings folder), `VIBECAST_UPDATES` (a folder or address with releases, in place of GitHub) and `VIBECAST_LOG` (VLC log file, with tokens removed).

A Debug build of the server only answers this PC, so that Windows does not ask about the firewall. Set `VIBECAST_SERVER_LOCAL` to `0` to reach it from other devices, or to `1` to keep any other build on this PC too.

If VibeCast stops unexpectedly, the reason is in `crash.txt` beside its settings. The installer and updater write their log to `%LOCALAPPDATA%\velopack`.

