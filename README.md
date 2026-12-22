# VibeCast

A Plex browser and player for a Windows PC on a TV. It plays the original files through VLC, with HDR output and Dolby Atmos passthrough, and works entirely from a remote. YouTube, Netflix, Crunchyroll, Twitch, Disney+, Hulu, HBO Max, Prime Video and Apple TV are beside it on the home page.

## Install it

Needs Windows 10 or 11 (x64). Download `VibeCastApp-win-Setup.exe` from the [latest release](https://github.com/channelcat2/VibeCast/releases/latest) and run it. VLC and .NET are built in, and it adds the Microsoft Edge WebView2 Runtime if that is missing. The installer is not signed, so Windows may show a warning: choose **More info**, then **Run anyway**.

The first start shows a code to enter at [plex.tv/link](https://plex.tv/link).

### Updates

VibeCast looks for a new release shortly after it starts and every 6 hours, and downloads it when nothing is playing. When it is ready and nobody is pressing anything, a card offers **Update now** or **Later**. A screen with the progress stays up until the new version has opened. After **Later**, the update goes in when you exit, and **Update now** stays at the top of the home page. The Esc menu has **Restart to update**.

The card lists what the new version brings, and shows it once more after the update. **Settings > What's new** has the whole list. **Settings > Version** shows the version and looks for a new one, and **Settings > Automatic updates** turns the automatic part off.

Plugins are looked for every hour and fetched the same way. They take over when VibeCast restarts, which a card and the Esc menu offer. **Settings > Plugins** shows the version of each, what a newer one brings, **Update all** and **Check for updates**.

Updates come from this repository's GitHub releases, read without an account, so they only work while the repository is public.

## Home page

VibeCast opens on a page with every app, and under them the films and episodes you have started in Plex. Left and Right choose an app, OK opens it. Down reaches "Continue watching", where OK carries on from where you stopped, and Up reaches the settings.

Below that, "Recommended for you" suggests films and series from your Plex libraries that you have not started, with their ratings and a description. It prefers high ratings and the genres you watched lately, and changes every day. The ratings are the ones your Plex server has, such as IMDb or Rotten Tomatoes.

**Search**, at the top of the page, finds films, series and YouTube videos at once. Type with the arrows and OK on the letters, or on a keyboard, and the rows fill in as you type. A film or series opens a page with its description and every service it can be watched on: Plex first when it is in your library, then the services it comes with, then the stores with their prices to rent or buy. The prices are those of the country Windows is set to, from [JustWatch](https://www.justwatch.com). VibeCast cannot see what was bought in a store already, so a film you own there may still show a price. Choosing Netflix, YouTube, Disney+, Hulu, HBO Max, Prime Video or Apple TV opens the title in VibeCast; another service opens in the web browser.

**Discover** rows run on down the home page, under what you are watching: films and series that are trending, new, coming soon and most watchlisted, from Plex's own catalog online, and "More like what you watch" from what you watched in Plex lately. They load once the page is up and are drawn only as you reach them. It needs only your Plex sign-in. Down in the rows, the top of the page says what the title in focus is, how it is rated and what it is about. A title's page, the same from Discover and from Search, has its IMDb, Rotten Tomatoes and TMDB scores, what critics say, who made it and who is in it, a line for parents, where to watch, rent or buy it, threads about it on Reddit when Reddit's public archive answers, **Watch in Plex** if it is in your Plex, its trailer, and your Plex watchlist. With Reelhound, home also shows what is downloading and what came into Plex in the last week.

To download titles too, add the **Reelhound** plugin under **Settings > Plugins** and connect [Reelhound](https://github.com/channelcat2/overseerr-discord-bot), a Discord bot for Overseerr: choose **Connect Reelhound** at the end of the home page, or **Settings > Reelhound**. Type the 12-digit code that `/pair` shows in Discord. VibeCast looks for the bot beside your Plex server, on your network and through a VPN, and the last digits of the code, which come from the bot's certificate, tell it which one is yours. Away from home it works when the bot's owner allowed that (see Reelhound's README). The home page then has a Downloading row, and a title's page offers Download, better copies and missing episodes.

Moving through the menus makes quiet sounds. They stay silent during films, and **Settings > Menu sounds** turns them off.

To come back, choose the VibeCast mark at the top of the Esc menu, press Ctrl+0, or keep pressing Back. The background stands still after 3 minutes without a button press, and also when Windows has animations turned off or there is no graphics card to draw it, as over remote desktop.

## Browsing Plex

The title in focus opens into a wide picture, with its artwork behind the page and its ratings, quality and description above. Rest on it and a little of it plays there without sound. Plex is not told about that, so nothing counts as watched. **Settings > Previews** turns it off.

Press OK and the picture grows until it fills the screen, and the film fades in over it. If a preview was running, it keeps running while it grows. When you stop, the sound goes at once and the film keeps moving while it shrinks back into its place. A film has its own page first, with the cast, subtitles and audio to choose beforehand, and similar titles. A series opens on the next episode you have not seen, and "About the series" holds its description.

Your name is at the end of the bar at the top. Choose it to change to another person of your Plex Home, with their PIN if they have one, or to sign out.

The Menu button, or a right-click, offers more for the title in focus: play from the start, subtitles, audio, and marking it watched.

During a film, press Down and then OK to turn subtitles on or off. The first time, that picks those in the language of your Windows. The same row has the description, every audio and subtitle track, and the next episode. Where Plex has found an intro or the credits of an episode, a button offers to skip them: press OK.

## Remote and keyboard

| Button | Browsing | Playing |
| --- | --- | --- |
| Arrows | Move | Left/Right skip, Up shows progress, Down reaches the buttons: comments, subtitles, description and more |
| OK / Enter / Space | Open | Pause, or skip the intro when that is offered |
| Menu / F1 | More for this title | Audio, subtitles and timing |
| S, I | | Subtitles on or off, description |
| Back / Backspace | Back, then the top bar, then the home page | Hide controls, then stop |
| Esc | Menu: the apps, settings, full screen, exit | Pauses and opens a menu: the apps, subtitles, audio, full screen, stop, exit |
| F11 / Alt+Enter | Switch between full screen and a window | Same, and F |
| Play, Pause, Stop | Play | Same |
| Rewind / Fast forward | | 1 minute |
| Channel or Page up/down | One screen | 5 minutes |
| Next / Previous | | Next or previous episode |
| Letter keys | Jump to that letter in a film or TV library | |

With a mouse: right-click a film for a menu of audio, subtitles and the rest, click or drag the timeline to move through a film, click the picture to pause, and double-click it to switch between full screen and a window. VibeCast remembers which one you used last.

Any remote that Windows sees as a keyboard or media remote works: USB and Bluetooth remotes, air mice, MCE infrared remotes, or a FLIRC receiver with the TV's own remote.

### Chromecast and Google TV remotes

VibeCast pairs these Bluetooth remotes itself. The PC needs Bluetooth.

1. Open **Settings > Remotes > Add a remote**.
2. Hold **Back** and **Home** on the remote until its light blinks. VibeCast connects by itself.
3. Press every button. Each one lights up on the drawing when it arrives.

| Button | What it does |
| --- | --- |
| Ring, OK | Move and choose. Keep the ring pressed to go on. Hold OK for the menu of a title |
| Back, Home | One step back, and the VibeCast home page |
| Volume, Mute | The sound of the PC |
| YouTube, Netflix | Open that app |
| Input | The menu with all apps |
| Power | Turns the screen off. Any button turns it on again |
| Microphone | Voice search, once it is turned on under **Settings > Remotes** |

The YouTube, Netflix, Input and Power buttons can be set to something else on the same page, which also shows each remote's battery and removes it.

Hold the microphone button and say a title, "cats on YouTube", "open Netflix", "pause" or "go home". A title is searched in the app you are in, or in Plex from the home page. OpenAI's Whisper turns the words into text on the PC itself, so nothing you say is sent anywhere. It understands English and is downloaded once (190 MB).

With some Bluetooth adapters and versions of the remote, Windows drops the presses of ordinary buttons. The microphone still works then. A remote that was set up to control a TV sends volume, mute, power and input in another way, which VibeCast reads too.

For the other buttons there is **Settings > Remotes > Make every button work**, which is off at first. It needs an administrator's permission, and afterwards the Bluetooth adapter has to be unplugged and plugged back in, or the PC restarted. What it does:

- It installs a small Windows service, `VibeCastRemote`, in `Program Files\VibeCast Remote Helper`. The service reads the Bluetooth driver's messages, passes on that remote's button presses to VibeCast, and saves none of them. It remembers the remote's address and its settings in the registry.
- While VibeCast is closed it goes on listening for **Home**, which opens VibeCast. Turn that off with **Home opens VibeCast**, and it stops listening two minutes after VibeCast closes.
- **Remote wakes the PC** lets the remote wake the PC from sleep, the same switch as "Allow this device to wake the computer" in Device Manager. The Bluetooth adapter needs power while the PC sleeps, which not every adapter and BIOS gives it. A PC that is shut down or hibernating can't be woken this way. If Windows asks for a sign-in after sleep, VibeCast is behind it.
- It sets `EtwLogSensitiveData`, `MaxEtwBytes` and `EtwDropLargeEvents` under `HKLM\SYSTEM\CurrentControlSet\Services\BthPort\Parameters`, so that Windows includes the content of Bluetooth messages. Microsoft does not document these settings. **While they are set, any program that runs as administrator can read that content, including what is typed on a Bluetooth keyboard.**
- Turning it off removes the service and puts the settings back. Windows follows them after the adapter is plugged in again or the PC restarts. If VibeCast is uninstalled, the helper asks to be removed, and otherwise removes itself later.

### Audio receivers

VibeCast can turn the volume of Emotiva processors over the network. It was tried with an XMC-2.

1. Switch the receiver on, and open **Settings > Receivers > Add a receiver**. Choose it once it is found, or enter its address.
2. The volume and mute buttons of a Chromecast remote now turn the receiver, and so do those of a keyboard while VibeCast is in front. The volume shows at the top of the screen, also when somebody turns the receiver itself. The Esc menu has it as well.

The same page sets how far one press goes and how high VibeCast may turn it, which is 0 dB at first. VibeCast asks the receiver for its volume every 1.5 seconds from UDP port 7002, and looks for receivers from port 7001. Only answers come in, so Windows' firewall needs no change. Another program that controls the receiver from the same PC can be in the way, because the receiver always answers to those ports.

### The TV's own remote (HDMI-CEC)

PC graphics cards do not pass the TV remote's buttons on, so this needs a [Pulse-Eight USB-CEC adapter](https://www.pulse-eight.com/p/104/usb-hdmi-cec-adapter).

1. Install the x64 version of [libCEC 8](https://github.com/Pulse-Eight/libcec/releases), which has the adapter's driver and `cec.dll`. Do not leave its CEC-Tray program running, because only one program can use the adapter.
2. Connect the adapter to the PC by USB, and to the TV by HDMI. The adapter cannot carry 4K at 120 Hz, full 4K60 HDR or reliable Atmos. For those, keep the PC's own HDMI cable as it is and put the adapter on a spare HDMI input of the TV.
3. If the adapter is on a spare input, set **Settings > Remotes > TV remote (HDMI-CEC)** to the input that shows VibeCast. Otherwise leave it on Automatic.
4. Turn on HDMI-CEC in the TV's settings. Samsung calls it Anynet+, LG Simplink, Sony Bravia Sync.

VibeCast connects when it starts, or when the adapter is plugged in, and the TV switches to it. The arrows, OK, Back, playback, channel and menu buttons do what the table above says. Which buttons a TV passes on differs by brand. Volume and power stay with the TV.

## YouTube, Netflix, Crunchyroll, Twitch, Disney+, Hulu, HBO Max, Prime Video and Apple TV

Open them from the home page, from the line of apps at the top of the Esc menu (Up, then Left and Right), or with Ctrl+2 to Ctrl+9 (Ctrl+1 is Plex). When there are more apps than fit on the screen, the line slides along as you move. Each one is the service's own website and player in a built-in Edge browser, because their streams are copy protected or only offered to their own players, so VLC cannot play them. Switching pauses the one you leave and keeps its place.

| Button | Browsing | Playing |
| --- | --- | --- |
| Arrows | Move the highlight, one video at a time | Left/Right skip, Up/Down reach the buttons |
| OK / Enter | Open. On a text field, opens the on-screen keyboard | Pause, or press Skip when the site offers it |
| Back / Backspace | Previous page | Leave the controls, then the video |
| Esc / Menu | Pause and open the menu: switch app, home, HDR, window | Same |

YouTube opens as a simple screen made for a TV: rows of large pictures, search, and little else. Rest on a video and it plays a preview in place, with sound. Press OK and that picture grows to fill the screen and carries on from there. Back shrinks it into its row again, and opening it later carries on where you left off. The mouse works too, and typing starts a search. The film itself still plays in YouTube's own player, so quality, adverts and watch history are the same as on the website. "Full YouTube website" in the Esc menu brings back the ordinary pages, and so does the "Simple YouTube" setting. Shorts are only on the full website.

While a YouTube video plays:

| Button | What it does |
| --- | --- |
| Down | Opens the row of round buttons, starting on Play/Pause. The chosen one says its name beneath it. Down again shows recommended videos, Left/Right to browse, OK to play |
| Up | From the buttons, moves to the timeline: Left/Right skip with a picture, OK pauses, Down goes back to the buttons. Up again closes them |
| Left / Right | Skips 10 seconds, with a picture of where you are going. Hold to go faster |
| Channel or Page up/down | Next or previous chapter, or 1 minute when there are none |
| OK | Pause |
| Back | Closes what is open, then the video |

With a mouse, hover over the timeline or drag along it to see the picture at that place. Above the timeline is the name of the current chapter, when a video has them. The buttons are icons, most used first: Play/Pause, Comments, Subtitles, Settings, Like, Up next, then Dislike, Start over and More (⋯). Like and Dislike are filled in once chosen. OK again takes it back. They need you to be signed in to YouTube, and OK twice takes you to the sign-in. Comments, Settings, Up next and More (Description and Chapters) open beside the video, which keeps playing in the space that is left. There, Left and Right change the page, Up and Down read on, and OK on a comment shows the rest of it and its replies. Settings has the subtitle language and size, speed, quality, and whether the next video plays by itself. On a keyboard, C turns subtitles on and off. Adverts keep YouTube's own controls, and OK skips one when YouTube offers that.

In every app, the first line of the menu at the left shows who is signed in. Choose it to switch to another profile, with a mark at the one in use, open the settings, or log out. On YouTube these are the accounts and channels under "Switch account". Twitch has one account at a time. The settings open on the service's own website.

Netflix, Crunchyroll and Twitch open on the same kind of screen, with the same switch back to the full website in the Esc menu and the settings:

- **Twitch** shows who is live, the categories, and the channels you follow once you are signed in. Rest on a stream for a silent preview, which can begin with one of Twitch's adverts. While you watch, Up or Down opens buttons for the chat beside the stream, subtitles (when the stream has them), what the stream is about, and the picture quality. Searching opens Twitch's own search page, because Twitch only lets that page search.
- **Netflix** first asks who is watching, with the last profile already chosen. Then it opens with Netflix's banner, whose clip plays with sound while the banner is in view, and stops when you move on. Not every banner has a clip. Below are that profile's own rows, My List, series, films and search, with a description and whether a title has Dolby Vision or Atmos. OK on a series shows its seasons, and OK in Continue Watching carries on at once. While it plays, Down or Up opens buttons for subtitles, audio, episodes, the description and Quality, which shows the resolution, format and protection Netflix really uses. VibeCast also keeps the last of these in `netflix-quality.txt` beside its settings, without the name of the film.
- **Crunchyroll** shows what you were watching, Crunchyroll's suggestions for your profile, your watchlist, new episodes, popular series, collections and genres, each with a description. OK on a series shows its seasons. While you watch, Up or Down opens the episode list and the description. It has no previews to play, so the picture moves a little instead.

- **Disney+, Hulu, HBO Max and Prime Video** show the rows of their own home page for your profile, read from the page itself, as large pictures. OK on a title opens the service's own page of it, with Play already chosen, so OK again starts it. The film fills the screen, and Back leaves it, then the title's page, and returns to the rows. Searching opens the service's own search page. Until you are signed in, they show the service's own sign-in or welcome page instead. Prime Video shows its rows without an account.
- **Apple TV** shows the rows of its Apple TV page (Apple Originals), also without an account, read the same way. Sign in, on its rail, opens Apple's own sign-in window. These web players are limited by each service: most stream at most 1080p to a browser, and Dolby Atmos and 4K HDR are generally only offered in their Windows or TV apps.

In all of them, "Player's own buttons" reaches everything else the website's player offers.

Sign in once on each site. On a sign-in page the on-screen keyboard opens by itself, with keys for common email endings. After the first service, your email is one button on the others. It is kept encrypted in VibeCast's settings, where "Sign-in email" forgets it. Passwords are never kept. Crunchyroll sends a code to your email, so no password is needed. To use the password instead, close the keyboard and choose "Log in with password". Netflix may send a code too. A code has a keyboard with only numbers. 

The sign-ins stay in `%LOCALAPPDATA%\VibeCast\Web` on this PC. Websites only offer HDR while Windows has HDR on. The setting "HDR in YouTube and Netflix" does that for you, and the Esc menu can do it once.

The built-in browser is Edge itself, with the same hardware copy protection (PlayReady SL3000) and HEVC support. Netflix also wants its own conditions met for 4K: a plan with Ultra HD and a 4K, 60 Hz, HDCP 2.2 screen. Dolby Atmos needs a Dolby Digital Plus decoder in Windows, which many PCs do not have, in Edge or here. A website cannot send Dolby to a receiver untouched, so VibeCast sets Windows to "Dolby Atmos for home theater" while Netflix is open and puts it back afterwards. That needs the Dolby Access app and a TV or receiver with Atmos.

## Picture and sound

- **HDR**: "Automatic HDR" turns Windows HDR on for HDR films and off afterwards. HDR10 and HLG play as they are. Dolby Vision plays its HDR10 layer; profile 5 files have none and show wrong colours in VLC, so the film page warns about them.
- **Dolby Atmos**: set "Dolby Atmos and surround" to "Send to receiver" and pick the HDMI output. Atmos in Dolby Digital Plus (streaming-style files) is supported by VLC. Atmos in TrueHD (Blu-ray rips) has an [open VLC issue](https://code.videolan.org/videolan/vlc/-/issues/25293) and may not work on every setup.
- **Sound modes**: Cinema, Concert, Game, Big hall and Every speaker spread the sound of a Plex film over your surround speakers, and Clearer voices and Night work with them or alone. Choose **Sound mode** in the film's menu, then **Try them while it plays**. Windows has to be set up for 5.1 or 7.1 at that output (Sound settings, More sound settings, Configure). They are off at first, and the sound is then left alone. Dolby and DTS that go to a receiver stay untouched too, unless you turn on **Dolby and DTS too**: this PC then decodes them while a mode is on, which gives up Atmos. YouTube and the streaming services play their own, mostly protected sound, which VibeCast can't change.
- **Smooth motion**: "Match refresh rate" switches the screen to a multiple of the film's frame rate. A 120 Hz screen already fits film (24 or 23.976 fps) and 30 and 60 fps video, and is left alone.

## Plugins

**Settings > Plugins** adds more to VibeCast, turns it off again, or removes it. What a plugin needs comes along with it.

| Plugin | What it does |
| --- | --- |
| [Retro games](https://github.com/channelcat2/VibeCast-plugin-retro) | Plays your Super Nintendo games, with their boxes, descriptions, places to save to and any controller |
| [Video filters](https://github.com/channelcat2/VibeCast-plugin-filters) | Changes how films and games look: a picture tube with real phosphors, video tape, film grain and more. Choose **Filter** in the menu of a film |
| [Reelhound](https://github.com/channelcat2/VibeCast-plugin-reelhound) | Downloads films and series into Plex |

Each has its own repository. VibeCast only adds the exact files listed in [plugins/registry.json](plugins/registry.json). [docs/plugins.md](docs/plugins.md) says how to make one.

## How it is built

- `src/VibeCast.Core`: the Plex client (sign-in, server discovery, browsing, progress). No interface code.
- `src/VibeCast`: the WPF app. `Launcher` is the home page, `PopupMenu` the menus and `MenuList` their lines, `SettingsScreen` the settings, where each section is a page of its own, `Sounds` makes the menu sounds, `PlexPages` has the Plex pages, `Showcase` the artwork, previews and zoom, `Glide` moves and fades running video as a layer of its own, `TileBoard` draws the artwork rows, `Playback` runs VLC and the on-screen controls, `FilmSound` puts the sound modes of `VibeCast.Core` (`SoundModes`, `SoundWork`) into VLC through `vlc/vibecast.c`, `Displays` handles HDR and refresh rate, `Cec` the TV's remote. `Remotes` pairs Bluetooth remotes and reads their buttons and microphone, `RemoteActions` says what the buttons do, `RemotesScreen` is their page, `RemoteHelper` talks to the helper service, `Receivers` finds audio receivers and turns their volume, `ReceiversScreen` is their page, `VolumeView` shows the volume, `VoiceSearch` follows what is said and `Speech` turns it into text. `WebApps` hosts the streaming sites, and `remote.js` runs inside them to make them work with a remote. For YouTube, `youtube.js` is the browsing screen and `watch.js` the one over a playing video. `common.js` has the logo and the account menu of all of them. `tv.js` is the screen of the other services, and `twitch.js`, `crunchyroll.js` and `netflix.js` say what is on it. `shelves.js` reads the rows of a service's own home page, for `disney.js`, `hulu.js`, `max.js` and `prime.js`.
- `src/VibeCast/Updates.cs`: finds, downloads and hands over new versions. `UpdateNotice` is the card that offers them.
- `src/VibeCast.RemoteHelper`: the optional service that reads the button presses Windows drops. `Trace` listens to the Bluetooth driver, `Packets` picks out the remote, `Server` talks to VibeCast, `Launch` starts it when Home is pressed, `Wake` lets the remote wake the PC, `Keep` is what it remembers, and `Setup` installs and removes it.
- `src/VibeCast.Updating`: the progress screen during an update, a small program of its own, because VibeCast is being replaced meanwhile. `Curtain.cs` opens and closes it.
- `src/VibeCast.Sdk`: what plugins are made against, and the parts of the interface they share with VibeCast. `PluginManager` adds and starts them, and `FilmFilter` draws their filters on films.
- `tests/VibeCast.Tests`: tests, with `FakePlex`, a stand-in Plex server.
- `tools/DemoServer`: runs that stand-in so the app can be tried without Plex. Make its artwork and film with `tools/make_demo_media.py`.
- `tools/make_icon.py`: draws the app's icon.

```powershell
dotnet test
dotnet publish src/VibeCast -c Release -o dist/VibeCast
.\dist\VibeCast\VibeCast.exe
```

A copy built this way does not update itself. It shares its settings with the installed one.

### Publish a new version

Whoever makes the change also releases it, from their own PC. Write what people will notice under **Next** in [CHANGES.md](CHANGES.md), which the app shows as what's new. Commit it all, then run:

```powershell
.\tools\release.ps1
```

That runs the tests, builds the installer with [Velopack](https://velopack.io), pushes main and publishes the release with the next number. If any step fails, nothing is published. Add a number such as `0.2.0` to choose it yourself, or `-DryRun` to stop before pushing and publishing. It uses your Git sign-in for GitHub. Installed copies download only what changed since the version before.

Debug builds read `VIBECAST_SERVER` (a stand-in server's address), `VIBECAST_WINDOW` (such as `1280x720`, which also keeps the windows on Desktop 1 and out of the front), `VIBECAST_DESKTOP` (`current` opens them on the desktop in use instead), `VIBECAST_HDR` (a stand-in HDR screen), `VIBECAST_MOTION` (`1` keeps the home page moving over remote desktop) and `VIBECAST_SCRIPT` (see `Dev.cs`). Every build reads `VIBECAST_DATA` (settings folder), `VIBECAST_UPDATES` (a folder or address with releases, in place of GitHub) and `VIBECAST_LOG` (VLC log file, with tokens removed).

If VibeCast stops unexpectedly, the reason is in `crash.txt` beside its settings. The installer and updater write their log to `%LOCALAPPDATA%\velopack`.

Settings are in `%LOCALAPPDATA%\VibeCast`. The Plex sign-in there is encrypted for your Windows account.

## Licence

GNU General Public License, version 2 or any later version. See [LICENSE](LICENSE). VibeCast includes LibCecSharp (GPL-2.0-or-later), LibVLC and LibVLCSharp (LGPL-2.1-or-later), Velopack (MIT), Whisper.net and whisper.cpp (MIT) and the Microsoft WebView2 SDK.
