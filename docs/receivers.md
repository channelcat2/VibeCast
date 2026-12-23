---
title: Audio receivers
description: Change the volume of your receiver with the same remote as everything else.
---

VibeCast can control these receivers over your network:

| Brand | Which ones | Volume, mute | On and off | Input | Sound mode | Tried on a real one |
| --- | --- | --- | --- | --- | --- | --- |
| Emotiva | Processors with network control, such as the XMC-2 | Yes | | | | Yes, an XMC-2 |
| Denon, Marantz | Receivers with network control | Yes | Yes | Yes | Yes | Not yet |
| Yamaha | Receivers and soundbars with MusicCast | Yes | Yes | Yes | Yes | Not yet |
| Onkyo, Integra | Receivers with a network connection | Yes | Yes | Yes | Yes | Not yet |
| Pioneer, 2016 and later | Receivers with a network connection | Yes | Yes | Yes | Yes | Not yet |
| Pioneer, before 2016 | Models with network control, such as the VSX-1120 | Yes | Yes | Yes | | Not yet |

Those marked "Not yet" were built from the makers' own documents and tested with simulated receivers. If you have one, [tell us how it went](#tell-us-how-it-went).

## Add your receiver

1. Turn the receiver on, and open **Settings > Devices > Receivers > Add receiver**.
2. Choose it once it is found, or choose **Enter address**. If VibeCast can't tell what is at that address, it asks for the brand.

VibeCast only looks for receivers while that page is open, and only sends commands to the one you added.

The volume and mute buttons of a Chromecast remote now control the receiver. Those of a keyboard, or of a remote that Windows sees as one, do too while VibeCast is in front. The volume shows small at the top of the screen for a moment, also when somebody changes it on the receiver itself. The bar is full at the volume limit.

Choose the receiver on the same page to turn it on or off, or to change its input or sound mode. The lists have the usual ones, and your model may not have them all.

## Volume step and limit

The same page sets how far one press goes, and how high VibeCast may turn it. The limit is 0 dB at first, or 80% for Yamaha, which has no decibels here. Onkyo, Integra and newer Pioneer receivers use their own numbers and their own step, and the limit is 64 at first. Some of their models count to 200 in half steps, so VibeCast then shows twice the number on the receiver.

VibeCast changes the volume in small steps, so a lost button press can't make it jump.

## If it is not found

- The PC and the receiver have to be on the same network.
- Turn on network control in the receiver's own settings. Denon and Marantz call it **Network > IP Control** or **Network Control**, and **Always On** also lets VibeCast turn the receiver on.
- Onkyo, Integra and older Pioneer receivers may accept only one or a few connections at a time. Close other apps that control the receiver.
- Another program on the same PC can be in the way of an Emotiva, because it always answers to the same ports.
- Windows' firewall needs no change, because VibeCast starts every connection itself.

## Tell us how it went

Choose the receiver in **Settings > Devices > Receivers**, then **Report how it works**. It opens a form on GitHub in your browser with the model filled in. Nothing is sent until you submit it, and reports are public.
