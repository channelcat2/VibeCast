---
title: Reelhound
description: Download films and series into your Plex from the page of a title.
---

This plugin is for people who already run [Reelhound](https://github.com/channelcat2/overseerr-discord-bot), a Discord bot for Overseerr, beside their Plex server.

It adds rows to the home page with what is downloading and what came into Plex lately. The page of a title gets **Download**, better copies and missing episodes.

## Quality and upgrades

The page of a film or series in Plex shows how good your copies are, for a series beside the season you picked. **Downloads and quality** says it for all seasons, such as "Season 1 is in 480p and 720p. Season 2 is in 4K with Dolby Vision and Dolby Atmos."

When there can be a better copy, the button says **Upgrade to 4K** instead. Choose it there, and Reelhound looks for one. The page then shows how far it is, and says so when no copy was found yet. The new copy replaces the old one. What is offered depends on your Reelhound: upgrading a series to 4K needs a version that can do that. Otherwise the page says that Reelhound doesn't offer it.

When there is no 4K copy of a film anywhere but one that is better than yours, such as in 1080p, VibeCast asks whether to **upgrade to 1080p instead**. If you say no, Reelhound keeps looking for 4K. The question comes when nothing is playing. It is also on the page of the film and in Discord. This needs a Reelhound from after December 27, 2026.

## Connect it

1. Add **Reelhound** under **Settings > Plugins**.
2. Open **Settings > Plugins > Reelhound > Connect**, or **Connect Reelhound** at the end of the home page.
3. Type the 12-digit code that `/pair` shows in Discord.

VibeCast looks for the bot beside your Plex server, on your network and through a VPN. The last digits of the code tell it which bot is yours. Away from home it works when the bot's owner allowed that.

The source is in [VibeCast-plugin-reelhound](https://github.com/channelcat2/VibeCast-plugin-reelhound).
