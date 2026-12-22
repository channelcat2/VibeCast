---
title: VibeCast server
description: Bring the VibeCasts of your home together, with a name and an icon for everybody.
---

A VibeCast server is a small program for a NAS or another PC that is always on. Everybody who connects to it has a name and an icon there, and sees who else is on. VibeCast works without one too.

## Connect to a server

1. Open **Settings > Server** and choose **Connect to a server**. VibeCast looks for it on your home network by itself.
2. Enter the code, if it asks for one. The very first VibeCast needs none, and whoever uses it owns the server.
3. Say who you are: choose yourself, or **Somebody new** with a name, an icon and a colour.

You are then at the top of the home page, with how many others are on. Choose your name to change your profile, or to see who is there.

## Invite somebody

**Settings > Server > Invite somebody** shows six digits. On the other VibeCast they go in after **Connect to a server**. A code works once, for five minutes.

The owner can take people off the server again: choose them in the same list.

## Set up a server

It runs in a container, on anything with Docker, such as TrueNAS, Unraid or Synology.

1. Make a folder for it, with a folder `server/app` and a folder `data` inside.
2. Download **VibeCast.Server.zip** from the [latest release](https://github.com/channelcat2/VibeCast/releases/latest) and unpack it into `server/app`.
3. Copy `compose.yaml` from there into the outer folder, change the name in it to your liking, and run `docker compose up -d`.

Then connect the first VibeCast right away, because that one becomes the owner.

New versions are fetched by the server itself. Everything it knows is in `data`, so that is the folder to back up.

Without Docker: install the [ASP.NET Core 10 runtime](https://dotnet.microsoft.com/download/dotnet/10.0) and run `dotnet VibeCast.Server.dll`.

| Setting | What it does |
| --- | --- |
| `VIBECAST_SERVER_NAME` | The name people see |
| `VIBECAST_SERVER_DATA` | The folder for everything it keeps |
| `VIBECAST_SERVER_PORT` | The port, 30053 unless you change it. VibeCast only finds that one by itself |
| `VIBECAST_SERVER_ANYWHERE` | `1` also answers from outside your home. Leave it off unless you know that you need it |

## Is it safe?

The server only answers your home network and private networks such as Tailscale. The connection is encrypted, and each VibeCast remembers the certificate of its server, so it talks to no other. Codes are never sent over the network.
