---
title: Remotes
description: Pair a Chromecast remote, use a media remote, or connect the one that came with your TV.
---

| Remote | What it takes |
| --- | --- |
| USB media remote, air mouse | Nothing. If Windows sees it as a keyboard, it works |
| Windows Media Center remote | Nothing. Its buttons and the shortcuts it sends are known |
| Any infrared remote, such as an old TV remote or a Logitech Harmony | A [FLIRC](#flirc) or Media Center receiver on the PC |
| Other Bluetooth remote | [Pair it in Windows](#other-bluetooth-remotes) |
| Chromecast or Google TV remote | Bluetooth in the PC, and a minute to [pair it](#chromecast-and-google-tv-remotes) |
| The TV's own remote | A [USB-CEC adapter](#the-tvs-own-remote), or a FLIRC receiver |

What each button does is on [Buttons and keys](buttons.md).

## Chromecast and Google TV remotes

![The settings for remotes](pictures/remotes.webp)

1. Open **Settings > Devices > Remotes > Add remote**.
2. Hold **Back** and **Home** on the remote until its light blinks. VibeCast connects by itself.
3. Press every button. Each one lights up on the drawing when it arrives.

The same page sets the YouTube, Netflix, Input and Power buttons to something else, and shows the battery.

If Windows still remembers the remote but pressing buttons does nothing, open its name under **Your remotes** and choose **Repair pairing**. A disconnected remote found while adding one also offers **Repair pairing**. VibeCast removes the old pairing only if you choose this, then starts looking again. Hold **Back** and **Home** again until the light blinks, and test the buttons when it connects.

### Voice search

Turn it on under **Settings > Devices > Remotes**. Then hold the microphone button and say a title, "cats on YouTube", "open Netflix", "pause" or "go home".

Changed your mind? End with "never mind", "cancel that" or "actually no", and nothing happens. If you correct yourself, as in "comedies, actually no, horror", the last thing counts. You can also say "cancel" while an answer or a ticket is being made. Titles still work: "play Nevermind" plays it.

While a box to type in is open, what you say is typed into it instead, so you can check it before you press Enter. That works for searches, names, addresses and codes, but not for passwords.

Your PC turns the words into text by itself, with OpenAI's Whisper, so nothing you say is sent anywhere. It understands English and downloads 190 MB once. With the [Assistant](assistant.md) plugin, wishes and questions go to the service you chose for it, as text or, only if you turn that on, as a recording. Titles and commands still stay on your PC.

If VibeCast says "Remote reconnecting", the Bluetooth connection broke while you were using the remote. The message goes away when the remote is back. If you see it often, plug the PC's Bluetooth adapter into a USB extension cable, away from other USB receivers and in sight of where you sit.

If VibeCast says "Can't hear the remote", it is reconnecting to the microphone. Try again after a few seconds.

### Make every button work

With some Bluetooth adapters, Windows drops the presses of ordinary buttons. A small helper can read them.

When VibeCast notices that the arrows and OK of your remote never arrive, it asks on the home page whether to turn the helper on. After you choose **Turn on**, Windows asks for an administrator's permission, and for that you need a mouse or keyboard. Then restart the PC (choose **Restart**, not **Shut down**), or unplug the Bluetooth adapter and plug it back in.

VibeCast asks only once. You can turn the helper on or off at any time under **Settings > Devices > Remotes > Enable all buttons**. If an older helper is installed and a newer one does more for your remote, VibeCast offers the update once too.

It also lets the remote do two more things:

- **Home opens VibeCast** while it is closed.
- **Remote wakes the PC** from sleep, if the Bluetooth adapter gets power meanwhile. A PC that is shut down or hibernating can't be woken this way.

> While this is on, any program that runs as administrator, and Windows services, can read what is sent over Bluetooth, including what is typed on a Bluetooth keyboard.

What it changes in Windows:

- It installs a small service, `VibeCastRemote`, in `Program Files\VibeCast Remote Helper`. The service passes that remote's button presses to VibeCast and saves none of them. It remembers the remote's address and its settings in the registry.
- It sets `EtwLogSensitiveData`, `MaxEtwBytes` and `EtwDropLargeEvents` under `HKLM\SYSTEM\CurrentControlSet\Services\BthPort\Parameters`. Microsoft does not document these.
- Turning it off removes the service and puts the settings back. Windows follows once the adapter is plugged in again or the PC restarts. Shutting down is not enough, because Windows then usually keeps its drivers as they are.

## When a button does nothing

1. Open **Settings > Devices > Remotes > Assign a button**.
2. Press the button on your remote.
3. Choose what it does: open an app, go home, pause, change the volume and more.

The button is then in the list, where you can change or remove it. If nothing happens when you press it, Windows doesn't receive that button, and VibeCast can't either.

- Arrows, OK, Back, Home, volume and the play buttons already work, so they can't be assigned.
- A letter or number key can be assigned, but it still types while you write, and it does nothing in streaming apps.
- In a [retro game](retro-games.md), the game gets the keys it uses first.

## FLIRC

A FLIRC receiver learns the buttons of an infrared remote and sends keys to the PC. In the FLIRC app, teach it the keys on [Buttons and keys](buttons.md): arrows, Enter, Backspace for Back and F10 for the quick menu. Its Windows Media Center and media key buttons work too. For an app button, teach it a key you don't use, such as F7, and then assign that in VibeCast.

## Other Bluetooth remotes

Pair the remote in Windows, under **Settings > Bluetooth & devices**. Then try its buttons in VibeCast, and assign those that do nothing.

- **Fire TV:** some people report that Windows refuses to pair the newer ones. It isn't tried with VibeCast yet.
- **Siri Remote:** we know of no way to use it on Windows.

## Which ones were tried

The Chromecast remote was tried for real. FLIRC, Media Center, Harmony and Fire TV remotes weren't, and their buttons come from what Microsoft and others publish. [Tell us how yours works](https://github.com/channelcat2/VibeCast/issues/new).

## The TV's own remote

PC graphics cards don't pass on the TV remote's buttons (HDMI-CEC), so this needs a [Pulse-Eight USB-CEC adapter](https://www.pulse-eight.com/p/104/usb-hdmi-cec-adapter).

1. Install the x64 version of [libCEC 8](https://github.com/Pulse-Eight/libcec/releases). Don't leave its CEC-Tray program running, because only one program can use the adapter.
2. Connect the adapter to the PC by USB and to the TV by HDMI. It can't carry 4K at 120 Hz, full 4K60 HDR or reliable Atmos. For those, keep the PC's own HDMI cable as it is and put the adapter on a spare HDMI input.
3. If it is on a spare input, set **Settings > Devices > Remotes > TV remote (HDMI-CEC)** to the input that shows VibeCast. Otherwise leave it on Automatic.
4. Turn on HDMI-CEC in the TV's settings. Samsung calls it Anynet+, LG Simplink, Sony Bravia Sync.

Which buttons a TV passes on differs by brand. Volume and power stay with the TV.
