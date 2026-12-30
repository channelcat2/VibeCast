---
title: Picture and sound
description: Get HDR, Dolby Atmos and smooth motion from your TV and receiver.
---

## HDR

**Settings > Picture > Automatic HDR** is on from the start. It turns Windows HDR on for HDR films, and off again afterwards.

- Films without HDR have a brightness of their own when the screen stays in HDR. Choose it under **Settings > Picture > SDR film brightness**:
  - **Original (100 nits)** is how they were made, for a dark room.
  - **Brighter (200 nits)** is the standard, for a room with some light. **Brightest (280 nits)** is for a bright room. Both keep the contrast of the film.
  - **Same as Windows** follows Windows' **SDR content brightness** slider. Dark scenes can look washed out.
- HDR10 and HLG play as they are.
- Dolby Vision plays its HDR10 layer.
- Dolby Vision profile 5 has no such layer and shows wrong colours. The film's page warns you about it.

## Dolby Atmos and surround

Under **Settings > Sound**, set **Dolby Atmos and surround** to **Send to receiver**, and choose the HDMI output under **Sound output**. The sound then goes untouched to your receiver, soundbar or TV.

| Atmos in | Found in | Works |
| --- | --- | --- |
| Dolby Digital Plus | Files from streaming services | Yes |
| Dolby TrueHD | Copies of Blu-rays | Not on every setup, because of an [open VLC issue](https://code.videolan.org/videolan/vlc/-/issues/25293) |

With headphones or PC speakers, leave it on **Decode on this PC**.

## VibeCast's own volume

Without a receiver, the volume buttons change only VibeCast. Windows' volume and other apps, such as Discord, stay as they are. It covers films, streaming apps and retro games, and VibeCast remembers it. The controls of a video show the volume too: choose it to change or mute it, or turn the mouse wheel over it. **Volume** in the menu is a slider from muted to 100%: drag it, or press Left and Right. OK mutes and unmutes. Over a Steam or Xbox game, the buttons change Windows' volume.

Dolby and DTS sound that goes out untouched can't be made quieter on the PC. Use the volume of the TV or receiver, or choose **Decode on this PC**.

## Sound modes

Sound modes spread the sound of a Plex film over your surround speakers. Choose **Sound mode** in the film's menu, then **Live preview**: Left and Right go through them.

- **Cinema**, **Concert**, **Game**, **Hall** and **All speakers** fill the room in different ways.
- **Dialogue boost** makes speech louder than music and effects, and **Night mode** evens out loud and quiet scenes. Use them with a mode or alone.

**Standard** plays the original sound, and is what you start with.

Windows sends stereo to most TVs and receivers, even when they support 7.1. **Settings > Sound > Automatic surround output** sets Windows to 7.1 or 5.1 while a sound mode, a film with decoded surround sound or a YouTube video in 5.1 plays, and puts it back about two seconds after it ends, or when you leave YouTube. Your receiver should then show PCM with 7.1 or 5.1 channels. If VibeCast is closed by a crash, it puts Windows back the next time it starts.

Dolby and DTS that go to a receiver stay untouched, unless you turn on **Apply to Dolby and DTS**. This PC then decodes them while a mode is on, which gives up Atmos. YouTube and the streaming services can't be changed.

## Subtitles

**Settings > Playback > Subtitles** sets one look for Plex and the streaming apps: size, font, colour, edge and background. A picture shows how it turns out. During a film, the same choices are under **Audio and subtitles**, and the film changes as you go.

- Plex subtitles with a look of their own, as many anime films have, keep it. So do words with a colour of their own.
- Subtitles that are pictures, as on Blu-rays and DVDs, stay as they are.
- Turn off **Use in streaming apps** to leave it out for YouTube, Netflix and the others. It works where their players allow it. On Crunchyroll that is what is said in a dub. Its translated subtitles keep the look and the places their makers gave them.
- On YouTube, each line comes in with a short fade. It leaves that out while animations are off in Windows.

## Smooth motion

**Settings > Picture > Match refresh rate** switches the screen to a multiple of the film's frame rate. A 120 Hz screen already fits films and ordinary video, and is left alone.

## Netflix and the others

- **HDR**: websites only offer it while Windows has HDR on. **HDR in YouTube and Netflix** does that for you.
- **Atmos in Netflix**: VibeCast sets Windows to Dolby Atmos for home theater while Netflix is open, and puts it back afterwards. That needs the Dolby Access app, a TV or receiver with Atmos, and a Dolby Digital Plus decoder in Windows, which many PCs do not have.

## Ultrawide screens

Films use the whole screen. The pages, menus and controls stay 16:9 in the middle.

Many widescreen films are stored as 16:9 video with black bars above and below the picture. On a screen wider than 16:9, VibeCast crops those bars, so the film is as large as its shape allows. The picture itself is never cut off or stretched, and subtitles that were in the bars move into the picture. VibeCast looks for the bars while a film opens, and ahead of time in a few films on your home page. It only looks ahead when your Plex server is on your home network and the connection isn't metered. This never delays a film. If the bars aren't found in time, the film starts with them and then grows to full size.

Films that change shape, such as those with IMAX scenes, are cropped only as far as their tallest scene allows. **Details** in the player shows the size after cropping. To see the bars, turn off **Settings > Picture > Crop black bars**. Trailers and streaming apps aren't cropped.
