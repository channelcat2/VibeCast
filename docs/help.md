---
title: Help
description: Answers to what most often gets in the way.
---

## Windows warns about the installer

It is not signed. Choose **More info**, then **Run anyway**.

## A film has wrong colours

It is probably Dolby Vision profile 5, which VLC can't show properly. The film's page warns about it. Another copy of the film with HDR10 or ordinary colours works.

## No Dolby Atmos

- Set **Settings > Sound > Dolby Atmos and surround** to **Send to receiver**, and choose the HDMI output.
- Atmos in TrueHD may not work on your setup. See [picture and sound](picture-and-sound.md#dolby-atmos-and-surround).
- In Netflix, [more is needed](picture-and-sound.md#netflix-and-the-others).

## Netflix or another service isn't in 4K

Most services send at most 1080p to a browser. Netflix can send 4K when [its conditions](apps.md#netflix) are met.

## Some buttons of my Chromecast remote do nothing

Windows drops them with some Bluetooth adapters. Turn on [Make every button work](remotes.md#make-every-button-work).

## A streaming service looks wrong

If a page doesn't load, or breaks later, a screen says what is wrong: whether your internet connection is down, only the service isn't responding, or something else. **Try again** loads the page at once, and **Details** has the error for a report. While that screen is open, VibeCast also tries again by itself, first after 30 seconds and then less and less often.

If the page loads but VibeCast finds no titles on it, OK tries again. If that doesn't help, it shows the service's own website, which works with the remote too. If a page is stuck, go to the home page and open the service again. If it looks wrong, press F5 on a keyboard to reload it, or restart VibeCast. You stay signed in. Services change their pages, so an update may already fix it.

## VibeCast stopped by itself

If Windows stops drawing VibeCast, it restarts by itself and returns to what was on. If that happens a third time within ten minutes, it closes with a message instead. The reason is in `crash.txt` in `%LOCALAPPDATA%\VibeCast`. Problems with plugins are in `plugins.log` there. If keys or buttons seemed dead, `input.log` says where they went. It never says which keys were pressed or what was typed. It also says who in a party was ready and when, without names. `web.log` says how long streaming apps took to open and why one did not come up, never what you watched. [Report it on GitHub]({{ site.repo }}/issues), and read what you attach first, because reports are public.

## Where is my data?

- Settings and sign-ins are in `%LOCALAPPDATA%\VibeCast` on your PC. The Plex sign-in is encrypted for your Windows account.
- The sign-ins of the streaming sites are in its `Web` folder.
- The installer and updater write their log to `%LOCALAPPDATA%\velopack`.
