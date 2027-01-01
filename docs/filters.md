---
title: Video filters
description: Watch a film or a YouTube video as on an old television, or play a game the way it was meant to look.
---

![One film with five filters](pictures/filters.webp)

Video filters are included in VibeCast. Films and videos look the same until you choose a filter, while [retro games](retro-games.md) start with the look of their time. During a film, open the [quick menu](getting-started.md#the-quick-menu) with Menu, or hold Esc on a keyboard, and choose **Filter**. You can try them while the film goes on: Up and Down change the filter, Left and Right its preset. In the menu itself, Left and Right change the filter and its preset too, and OK shows the whole list of each. **Customize**, right below them, has every part of the filter. While you choose, the picture stays bright, so you see what each one does.

| Filter | What it does |
| --- | --- |
| Picture tube | A CRT television with its phosphors, scanlines, glow and curved glass |
| Radiance | Lamps, skies and sparks get their light back, and the picture more depth. On an HDR screen, ordinary films and games get close to HDR |
| Ultra detail | Fine detail and texture without halos. Smooths away noise and blocky compression |
| Cinema colour | The colours of a modern film: golden hour, blockbuster, moonlight, silver or neon |
| Cinema lens | Light that blooms, blue streaks from lamps, and darker corners, as from a film camera |
| Anime | Redraws low-resolution anime with sharp, clean lines and less compression noise. Only for films and online videos |
| Smooth pixels | Smooths game pixels into clean shapes |
| Sharp pixels | Every pixel of a game as an even square with clean edges |
| Handheld screen | The small screen of a handheld, with three colours in every pixel |
| Video tape | Soft, noisy colours that run, and lines that tremble |
| Film grain | From fine 35 mm to coarse 8 mm |
| Black and white | Today's film, a red filter, or early film |

![The picture tube close up](pictures/tube.webp)

## For one video, a series or an app

A filter is only for the film, episode or video you're watching, and VibeCast remembers it there. To use it for more, open **Filter** in the quick menu and choose **Applies to**. It says what the current filter is for, and OK lets you change that:

- **This video**, or **This episode** in a series.
- **This series** in Plex, or **This channel** in YouTube and Twitch.
- **All Plex videos**, or all videos of YouTube, Twitch or Instagram.

The narrowest choice counts. An episode with a filter of its own keeps it, whatever its series has, and **Off** is a choice too: you can switch a series' filter off for one episode. **Reset filter** removes the choice that counts now, so that the next wider one is used. VibeCast remembers the last 400 videos and the last 400 series or channels with a filter, and each profile has its own.

Earlier versions had one filter for everything. If you had chosen one, it is now set for all videos of the app.

## YouTube, Twitch and Instagram

Their videos can have a filter too. While one plays, open the quick menu, go to the app's card and choose **Filter**.

- HDR videos play in SDR while a filter is on, as the browser has no HDR for changed pictures.
- Netflix, Crunchyroll, Disney+, Hulu, HBO Max, Prime Video and Apple TV have no filters. Their videos are copy-protected, and VibeCast leaves that alone.

## Anime

Old series are often made for small screens, and look soft and blocky on a large one. **Anime** redraws them in up to four times the resolution, with neural networks trained on drawings. It works for Plex and for YouTube, Twitch and Instagram, but not for games.

- **Restore** is for old, blurry or heavily compressed anime. It also redraws the lines.
- **Sharp** is for anime in good quality. It stays closest to the original.
- **Soft** is for noisy anime, without added sharpness.
- Subtitles in Plex stay as they are.
- If your graphics card is too slow for a video, the filter does less by itself, so that the video stays smooth.
- Videos in more than 1200 lines, such as 4K, aren't changed. Live-action films look painted, so use **Ultra detail** for those.

## Presets of your own

Choose a preset, change what you like under **Customize**, then choose **Save as new preset** at the top of that list. A name is there already, so OK is enough, or write one with the remote, a controller or a keyboard. Yours are in the list after those that come with the filter, in films, online videos and games.

- **Manage custom presets** has all of them, to use, rename or delete.
- When you adjust one of yours, **Save changes to**, also under **Customize**, updates it. Every film and game that uses it follows.
- The presets that come with a filter never change. What you make from them is a new one.
- Delete one that a game uses, and the game keeps its picture.

## Good to know

- The picture tube looks best on a 4K screen, where each phosphor gets pixels of its own.
- **Vivid television** is brighter than **Living room television**, and its phosphors swell the brighter they are, also in HDR. With **Saturation** and **Phosphor bloom** you can set both yourself.
- The preset **Megatron monitor** is made for bright HDR screens. Its phosphors shine at full strength, with nothing lit between them. Without HDR it is darker, so that white does not fill the gaps.
- LG's OLED televisions have the colours in each pixel in another order than most screens. If yours is one, choose **Red, white, blue, green** in **Settings > Plugins > Video filters > Subpixel layout**.
- On curved glass the phosphors stay straight, so that bright scenes show no curved lines. **Curve the mask** curves them too, as on a real tube.
- Without a filter, nothing touches the picture.
- VibeCast downloads the filters shortly after its first start, while nothing is playing. Without the internet it does so later. If **Filter** is missing in the quick menu, look under **Settings > Plugins**: you can turn **Video filters** on there, or add them again after removing them.

The source is in [VibeCast-plugin-filters](https://github.com/channelcat2/VibeCast-plugin-filters).
