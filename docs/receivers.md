---
title: Audio receivers
description: Turn an Emotiva processor up and down with the same remote as everything else.
---

VibeCast can turn the volume of Emotiva processors over your network. It was tried with an XMC-2.

1. Switch the receiver on, and open **Settings > Devices > Receivers > Add receiver**.
2. Choose it once it is found, or enter its address.

The volume and mute buttons of a Chromecast remote now turn the receiver. Those of a keyboard do too while VibeCast is in front. The volume shows small at the top of the screen for a moment, also when somebody turns the receiver itself. The bar is full at the volume limit.

The same page sets how far one press goes, and how high VibeCast may turn it. That is 0 dB at first.

## If it is not found

- The PC and the receiver have to be on the same network.
- Another program that controls the receiver from the same PC can be in the way, because the receiver always answers to the same ports.
- Windows' firewall needs no change. VibeCast uses UDP ports 7001 and 7002, and only answers come in.
