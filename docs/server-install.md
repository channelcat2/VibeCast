---
title: Set up a server
description: Put the VibeCast server on a Windows PC, a NAS or a Linux computer. It takes a few minutes and looks after itself.
---

Choose a computer that is always on, such as a NAS. A Windows PC is fine too, for as long as it is on. The server needs little: what takes space are the games you put on it.

| You have | Do this |
| --- | --- |
| VibeCast on a Windows PC | [Let VibeCast set it up](#on-the-pc-with-vibecast) |
| Another Windows PC | [Run the installer](#on-another-windows-pc) |
| A NAS, or anything with Docker | [Use one file](#on-a-nas-or-with-docker) |
| Linux without Docker | [Run one command](#on-linux) |

## On the PC with VibeCast

Open **Settings > VibeCast > Server**, choose **Set up a server on this PC**, then **Install**. Windows asks for permission once. VibeCast connects by itself, you choose your name, and you own the server.

It runs in the background from the start of Windows on, also when VibeCast is closed or nobody is signed in.

## On another Windows PC

1. [Download VibeCastServer-win-Setup.exe]({{ site.server_download }}) and open it. It is not signed, so Windows may show a warning. Choose **More info**, then **Run anyway**.
2. Choose **Yes**. When it is done, it shows your setup code.
3. [Connect VibeCast](#become-the-owner) with that code.

The installer also lets the server through the firewall of Windows. Games go into `C:\ProgramData\VibeCast Server\games`. To remove the server, uninstall **VibeCast server** under Windows' **Settings > Apps**. It asks whether what is on it goes too.

## On a NAS, or with Docker

All it needs is [compose.yaml]({{ site.repo }}/blob/main/src/VibeCast.Server/compose.yaml). It fetches the server by itself, on x64 and ARM.

```sh
mkdir vibecast-server && cd vibecast-server
curl -fsSLO https://raw.githubusercontent.com/channelcat2/VibeCast/main/src/VibeCast.Server/compose.yaml
docker compose up -d
docker compose logs
```

The log shows the setup code. The folder `data` beside the file keeps everything, and games go into `data/games`.

- **TrueNAS**: under **Apps > Discover Apps**, open the menu beside **Custom App** and choose **Install via YAML**. Paste the file, and put folders of your own in place of `./server` and `./data`, such as `/mnt/tank/vibecast/server`.
- **Synology**: in **Container Manager**, create a **Project** and upload the file.
- **Unraid**: add a stack with the **Compose Manager** plugin and paste the file, with folders of your own such as `/mnt/user/appdata/vibecast-server/data`.

The setup code is in the log of the container there too, and in `setup-code.txt` in the data folder.

## On Linux

With systemd, on x64 and ARM:

```sh
curl -fsSL https://raw.githubusercontent.com/channelcat2/VibeCast/main/src/VibeCast.Server/install.sh | sudo sh
```

It installs the server as a service with a user of its own, brings .NET along, and shows the setup code. Everything the server keeps is in `/var/lib/vibecast-server`, with games in `games` there. Run the same line with `sudo sh -s remove` at its end to remove the server. What it keeps stays.

## Become the owner

1. In VibeCast, open **Settings > VibeCast > Server > Connect to a server**. A server on your home network is found by itself.
2. Choose it, and enter the setup code.
3. Choose your name and character. You own the server now, and [invite everybody else](server.md#invite-people).

Until somebody enters the setup code, the server lets nobody in. After a few wrong ones it makes a new code, which is in the log and in `setup-code.txt` again.

## Reach it from other houses

1. On the server's home network, open **Settings > VibeCast > Server** and turn on **Remote access**. Only the owner can.
2. In your router, forward TCP port 30053 to the computer that the server runs on. VibeCast shows its address.
3. Choose **Check connection**. It says whether the server can be reached from the internet, and what to do if not.

Then invitations have 15 letters and digits, and work from anywhere without a VPN.

VibeCasts that are connected already stay connected, at home and away. They learn the new address of your home when it changes, as long as they are at home or connected at that time. A name that follows your address, set as `VIBECAST_SERVER_ADDRESS`, works at any time.

With remote access on, the server asks ipify.org or Amazon for its address on the internet every ten minutes, unless it has a name. **Check connection** has ifconfig.co try the port. With remote access off, it asks none of them.

### A web name for phones

With a free name from [DuckDNS](https://www.duckdns.org) and a certificate from [Let's Encrypt](https://letsencrypt.org), phones open the page of a party without a security warning. An admin sets it up once. It needs remote access, as above, and nothing else changes in your router.

1. Sign in at [duckdns.org](https://www.duckdns.org), type a name of your choice and choose **add domain**.
2. In VibeCast, open **Settings > VibeCast > Server > Web name for phones** and enter that name.
3. Copy the token from the top of duckdns.org, paste it with Ctrl+V and choose **Save**.

After a minute or two the name is shown there, and new codes under **Party > Phones** use it. The server renews the certificate and tells DuckDNS when the address of your home changes.

The token is a secret, for whoever has it can point your name elsewhere. It is kept only on your server, and VibeCast never shows it again. The name itself becomes public, as every certificate is listed publicly, so choose one that doesn't say who or where you are. Some routers don't let phones on your Wi-Fi use the name. The server notices that, and codes made at home then use the address there, with the warning. VibeCasts don't use the name.

## Updates and backups

The server fetches new versions by itself and starts them while no party is on. Its version is under **Settings > VibeCast > Server > About this server**.

Everything it knows is in its data folder, so that is the one to back up: `data` with Docker, `/var/lib/vibecast-server` on Linux, `C:\ProgramData\VibeCast Server` on Windows.

## Settings

Most of it is in VibeCast. These are for Docker, under `environment` in `compose.yaml`, and for Linux, in `/etc/vibecast-server.conf`:

| Setting | What it does |
| --- | --- |
| `VIBECAST_SERVER_NAME` | The name people see |
| `VIBECAST_SERVER_DATA` | The folder for everything it keeps |
| `VIBECAST_SERVER_GAMES` | The folder with the games, if it is not `games` in the folder above |
| `VIBECAST_SERVER_PORT` | The port, 30053 unless you change it. VibeCast only finds that one by itself |
| `VIBECAST_SERVER_ANYWHERE` | `1` turns [remote access](#reach-it-from-other-houses) on from the first start, for a server that is not in your home. The setup code then has 15 letters and digits. Later the switch in VibeCast counts |
| `VIBECAST_SERVER_ADDRESS` | Its name on the internet, if it has one, such as `home.example.com`. Without it, the server finds out its address by itself |

## When VibeCast does not find it

- Is the server on? Open `https://` and its address with `:30053` in a browser, such as `https://192.168.1.20:30053`. The browser warns about the certificate, because the server made it itself. Then a page says that the server is running.
- Nothing there? A firewall on that computer may block TCP port 30053. The installer for Windows opens it, and `install.sh` says how to on Linux.
- The page is there, but VibeCast finds nothing? The two may be in different networks, such as a guest Wi-Fi. Choose **Enter address** in **Connect to a server**.
- Nothing starts? The log says why: `docker compose logs`, `journalctl -u vibecast-server` on Linux, or `server.log` in the data folder on Windows.
