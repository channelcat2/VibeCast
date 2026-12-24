<div align="center">

<img src="docs/assets/icon.png" width="88" alt="">

# VibeCast

**Plex, YouTube, Netflix and more on one home screen, made for a TV and a remote.**

[**Download for Windows**](https://github.com/channelcat2/VibeCast/releases/latest/download/VibeCastApp-win-Setup.exe) · [Website and docs](https://channelcat2.github.io/VibeCast/)

![The home page of VibeCast](docs/pictures/home.webp)

</div>

- **Plex at its best**: plays the original files, with HDR and Dolby Atmos.
- **Everything in one place**: YouTube, Netflix, Crunchyroll, Twitch, Disney+, Hulu, HBO Max, Prime Video, Apple TV and Instagram's reels.
- **Any remote**: a Chromecast remote, a media remote, the TV's own, a game controller or a keyboard.
- **Plugins**: play your old console games, or watch a film as on a picture tube.
- **Together**: watch parties and shared games over [a server of your own](#the-vibecast-server).

| | |
| --- | --- |
| ![The page of a film](docs/pictures/title.webp) | ![A film with its controls](docs/pictures/playing.webp) |
| ![The game room](docs/pictures/room.webp) | ![One film with five filters](docs/pictures/filters.webp) |

## Get started

You need Windows 10 or 11. Run the installer, pick the plugins you like, then open Plex and enter the code it shows at [plex.tv/link](https://plex.tv/link). It is not signed, so if Windows warns you, choose **More info**, then **Run anyway**.

[Getting started](https://channelcat2.github.io/VibeCast/getting-started.html) · [Remotes](https://channelcat2.github.io/VibeCast/remotes.html) · [Picture and sound](https://channelcat2.github.io/VibeCast/picture-and-sound.html) · [Plugins](https://channelcat2.github.io/VibeCast/plugins.html) · [Help](https://channelcat2.github.io/VibeCast/help.html) · [Build it yourself](https://channelcat2.github.io/VibeCast/develop.html)

## The VibeCast server

Run your own small server to watch and play with friends in other houses, share your retro games and saves between your devices, and let phones join a party. It updates itself, and nobody gets in without an invitation.

- **Windows**: in VibeCast, choose **Settings > VibeCast > Server > Set up a server on this PC**, or [download the installer](https://github.com/channelcat2/VibeCast/releases/latest/download/VibeCastServer-win-Setup.exe).
- **TrueNAS, Synology, Unraid, Docker**: one [compose.yaml](src/VibeCast.Server/compose.yaml).
- **Linux**: `curl -fsSL https://raw.githubusercontent.com/channelcat2/VibeCast/main/src/VibeCast.Server/install.sh | sudo sh`

[Set up a server](https://channelcat2.github.io/VibeCast/server-install.html) · [What it does](https://channelcat2.github.io/VibeCast/server.html)

## Licence

GNU General Public License, version 2 or any later version. See [LICENSE](LICENSE). VibeCast includes LibCecSharp (GPL-2.0-or-later), LibVLC and LibVLCSharp (LGPL-2.1-or-later), Velopack (MIT), Whisper.net and whisper.cpp (MIT), QRCoder (MIT), SDL (zlib) and SDL3-CS (MIT), emoji pictures from Microsoft's Fluent Emoji (MIT) and the Microsoft WebView2 SDK.

The films and games in the pictures are invented.
