---
title: Adding plugins
description: Games, downloads and more, added only if you want them. Video filters are included.
---

![VibeCast suggesting plugins when it first opens](pictures/welcome.webp)

When VibeCast opens for the first time, it shows the plugins as cards. Those that suit your PC are picked already, such as Steam when it is installed. Left and Right move along the cards, OK picks one or leaves it out, and Down leads to the button that adds them. **Not now** or Back skips it.

[Video filters](filters.md) are included: VibeCast downloads them in the background, and films and videos look the same until you choose a filter. [Retro games](retro-games.md) start with the look of a picture tube or a handheld's screen. If you remove them or turn them off, they stay that way.

## Add one later

![The settings for plugins](pictures/plugins.webp)

Open **Settings > Plugins** and choose one under **Available plugins**. Whatever it needs comes along with it. OK on a plugin you have opens its settings. The switch at the top turns it on or off, and at the end are its version, its release notes and **Remove**. While it is off you still see its settings, but they are dimmed and can't be changed. An update appears right below the switch. A plugin with an update shows what is new since your version, and **What's new** shows that for all of them.

| Plugin | What it does |
| --- | --- |
| [Video filters](filters.md) | Included. Makes films, YouTube videos and games look like a picture tube, video tape, film grain and more |
| [Retro games](retro-games.md) | Plays your own console games with any controller |
| [Xbox games](xbox-games.md) | Starts the PC games of the Xbox app, and shows what is in PC Game Pass |
| [Assistant](assistant.md) | Claude, ChatGPT, Gemini or Grok helps you find something to watch, listen to or play |
| [Steam](steam.md) | Plays and installs the games of your Steam account |
| [Spotify](spotify.md) | A full-screen player for the music in Spotify, which continues while you browse |
| [Reelhound](reelhound.md) | Downloads films and series into your Plex |

## Where they come from

A plugin is a program that runs inside VibeCast with the same rights. So VibeCast adds only the exact files named in [its own list]({{ site.repo }}/blob/main/plugins/registry.json), and checks each one before using it.

You can [make a plugin](make-a-plugin.md) yourself.
