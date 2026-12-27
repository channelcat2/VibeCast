---
title: Install
description: One installer brings everything along. It takes a few minutes.
---

## What you need

- A PC with Windows 10 or 11, 64-bit.
- For Plex: a Plex account with a server you can watch from.
- For the streaming services: your own account with each. YouTube, Twitch, Prime Video and Apple TV can be browsed without one, and Instagram shows a few reels.

VibeCast adapts to the memory of your PC. With 8 GB, or when other programs use most of it, it closes streaming apps you left a while ago. They open again at the page you were on. With more than 32 GB, it keeps all of them ready.

VLC and .NET are built in. If the Microsoft Edge WebView2 Runtime is missing, the installer adds it.

## Install it

1. [Download VibeCastApp-win-Setup.exe]({{ site.download }}).
2. Run it. The installer is not signed, so Windows may show a warning. Choose **More info**, then **Run anyway**.
3. VibeCast opens and suggests [plugins](plugins.md). Pick what you like, or choose **Not now**.
4. Open **Plex** on the home page. It shows a code. Enter it at [plex.tv/link](https://plex.tv/link) on your phone or computer.

Every version is on the [releases page]({{ site.repo }}/releases).

## Add a server

For watching and playing together, shared games and saves, [set up a VibeCast server](server-install.md). It is a program of its own, and VibeCast works without one.

## Updates

VibeCast looks for a new version shortly after it starts and every 15 minutes, and downloads it while nothing is playing. A card then lists what is new and offers **Update now** or **Later**. After **Later**, the update goes in when you exit.

**Update VibeCast**, under **Settings** in the [quick menu](getting-started.md#the-quick-menu), does it all with one press: it looks for a new version, shows how far the download is, and restarts into it. It shows the number of a new version that is already known, and says **Up to date** when there is none. Close the menu before the download is done and VibeCast does not restart. The card offers the update then. In a party you come back to it after the restart, and a host stays the host. The others watch on meanwhile.

Plugins are looked for every hour. They take over when VibeCast restarts, which a card and VibeCast's menu offer.

When your plugins have an update that is not here yet, updating VibeCast asks about them too. Everything that is new since your versions stands beside the question, plugin by plugin. **Update all** fetches them first and restarts once for everything. **VibeCast only** leaves the plugins as they are. A plugin that needs the new VibeCast is fetched along with it, and takes over once that runs.

Under **Settings > VibeCast** you can reach your [server](server.md), look for an update of VibeCast and your plugins, read what changed, or turn automatic updates off. When you start an update there, VibeCast shows everything it brings while it downloads. **What's new** also lists newer versions that you do not have yet, and has a tab for each of your plugins. After an update, a card shows what VibeCast and your plugins got.

## Remove it

Uninstall VibeCast under Windows' **Settings > Apps**. If you turned on **Enable all buttons** for a Chromecast remote, [turn that off](remotes.md#make-every-button-work) first.
