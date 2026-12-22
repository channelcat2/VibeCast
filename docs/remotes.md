---
title: Remotes
description: Pair a Chromecast remote, use a media remote, or connect the one that came with your TV.
---

| Remote | What it takes |
| --- | --- |
| USB or Bluetooth media remote, air mouse, infrared media remote | Nothing. If Windows sees it as a keyboard, it works |
| Chromecast or Google TV remote | Bluetooth in the PC, and a minute to [pair it](#chromecast-and-google-tv-remotes) |
| The TV's own remote | A [USB-CEC adapter](#the-tvs-own-remote), or a FLIRC receiver |

What each button does is on [Buttons and keys](buttons.md).

## Chromecast and Google TV remotes

![The settings for remotes](pictures/remotes.webp)

1. Open **Settings > Devices > Remotes > Add a remote**.
2. Hold **Back** and **Home** on the remote until its light blinks. VibeCast connects by itself.
3. Press every button. Each one lights up on the drawing when it arrives.

The same page sets the YouTube, Netflix, Input and Power buttons to something else, and shows the battery.

### Voice search

Turn it on under **Settings > Devices > Remotes**. Then hold the microphone button and say a title, "cats on YouTube", "open Netflix", "pause" or "go home".

Your PC turns the words into text by itself, with OpenAI's Whisper, so nothing you say is sent anywhere. It understands English and downloads 190 MB once.

### Make every button work

With some Bluetooth adapters, Windows drops the presses of ordinary buttons. If some buttons stay dark on the drawing, turn on **Settings > Devices > Remotes > Make every button work**. It asks for an administrator's permission. Afterwards, unplug the Bluetooth adapter and plug it back in, or restart the PC.

It also lets the remote do two more things:

- **Home opens VibeCast** while it is closed.
- **Remote wakes the PC** from sleep, if the Bluetooth adapter gets power meanwhile. A PC that is shut down or hibernating can't be woken this way.

> While this is on, any program that runs as administrator can read what is sent over Bluetooth, including what is typed on a Bluetooth keyboard.

What it changes in Windows:

- It installs a small service, `VibeCastRemote`, in `Program Files\VibeCast Remote Helper`. The service passes that remote's button presses to VibeCast and saves none of them. It remembers the remote's address and its settings in the registry.
- It sets `EtwLogSensitiveData`, `MaxEtwBytes` and `EtwDropLargeEvents` under `HKLM\SYSTEM\CurrentControlSet\Services\BthPort\Parameters`. Microsoft does not document these.
- Turning it off removes the service and puts the settings back. Windows follows once the adapter is plugged in again or the PC restarts.

## The TV's own remote

PC graphics cards don't pass on the TV remote's buttons (HDMI-CEC), so this needs a [Pulse-Eight USB-CEC adapter](https://www.pulse-eight.com/p/104/usb-hdmi-cec-adapter).

1. Install the x64 version of [libCEC 8](https://github.com/Pulse-Eight/libcec/releases). Don't leave its CEC-Tray program running, because only one program can use the adapter.
2. Connect the adapter to the PC by USB and to the TV by HDMI. It can't carry 4K at 120 Hz, full 4K60 HDR or reliable Atmos. For those, keep the PC's own HDMI cable as it is and put the adapter on a spare HDMI input.
3. If it is on a spare input, set **Settings > Devices > Remotes > TV remote (HDMI-CEC)** to the input that shows VibeCast. Otherwise leave it on Automatic.
4. Turn on HDMI-CEC in the TV's settings. Samsung calls it Anynet+, LG Simplink, Sony Bravia Sync.

Which buttons a TV passes on differs by brand. Volume and power stay with the TV.
