#!/bin/sh
# Installs the VibeCast server on Linux with systemd, on x64 and ARM. It runs as a user of its own and updates itself.
#   curl -fsSL https://raw.githubusercontent.com/channelcat2/VibeCast/main/src/VibeCast.Server/install.sh | sudo sh
# Run it again to repair it. This removes it, and leaves everything it kept in /var/lib/vibecast-server:
#   curl -fsSL https://raw.githubusercontent.com/channelcat2/VibeCast/main/src/VibeCast.Server/install.sh | sudo sh -s remove
set -eu

home=/opt/vibecast-server
data=/var/lib/vibecast-server
user=vibecast-server
unit=/etc/systemd/system/vibecast-server.service
settings=/etc/vibecast-server.conf
command=/usr/local/bin/vibecast-server
port=30053
download="${VIBECAST_DOWNLOAD:-https://github.com/channelcat2/VibeCast/releases/latest/download/VibeCast.Server.zip}"

stop() { echo "$1" >&2; exit 1; }

remove() {
  systemctl disable --now vibecast-server 2>/dev/null || true
  rm -f "$unit" "$command"
  systemctl daemon-reload
  rm -rf "$home"
  if id "$user" >/dev/null 2>&1; then userdel "$user" || true; fi
  echo "The VibeCast server was removed. Its profiles, saves and games are still in $data. Delete that folder and $settings if you no longer need them."
}

unpack() {
  if command -v unzip >/dev/null; then unzip -q "$1" -d "$2"
  elif command -v python3 >/dev/null; then python3 -m zipfile -e "$1" "$2"
  else stop "Install unzip first, then run this again."
  fi
}

install() {
  command -v curl >/dev/null || stop "Install curl first, then run this again."
  command -v bash >/dev/null || stop "Install bash first, then run this again."
  command -v unzip >/dev/null || command -v python3 >/dev/null || stop "Install unzip first, then run this again."

  systemctl stop vibecast-server 2>/dev/null || true
  if command -v ss >/dev/null && ss -Hltn "sport = :$port" | grep -q .; then
    stop "Port $port is already in use on this computer, perhaps by another VibeCast server, such as one in Docker. Stop that one first."
  fi

  nologin=$(command -v nologin || echo /usr/sbin/nologin)
  id "$user" >/dev/null 2>&1 || useradd --system --user-group --home-dir "$home" --shell "$nologin" "$user"
  mkdir -p "$home" "$data/games"
  tmp=$(mktemp -d)
  trap 'rm -rf "$tmp"' EXIT

  echo "Downloading the VibeCast server..."
  curl -fsSL "$download" -o "$tmp/server.zip"
  mkdir "$tmp/app"
  unpack "$tmp/server.zip" "$tmp/app"
  [ -f "$tmp/app/VibeCast.Server.dll" ] || stop "The download holds no server. Try again later."

  echo "Downloading .NET from Microsoft..."
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$tmp/dotnet-install.sh"
  bash "$tmp/dotnet-install.sh" --channel 10.0 --runtime aspnetcore --install-dir "$home/dotnet" --no-path >/dev/null

  rm -rf "$home/app" "$home/next"
  mv "$tmp/app" "$home/app"
  mv "$tmp/dotnet-install.sh" "$home/dotnet-install.sh"
  chown -R "$user:$user" "$home" "$data"
  chmod 750 "$data" # Codes and keys are in there.

  if [ ! -f "$settings" ]; then
    cat >"$settings" <<END
# Settings of the VibeCast server, see https://channelcat2.github.io/VibeCast/server-install.html#settings
# After a change: sudo systemctl restart vibecast-server
#VIBECAST_SERVER_NAME=VibeCast server
#VIBECAST_SERVER_GAMES=$data/games
END
  fi

  cat >"$unit" <<END
[Unit]
Description=VibeCast server
Documentation=https://channelcat2.github.io/VibeCast/server.html
Wants=network-online.target
After=network-online.target

[Service]
User=$user
Environment=HOME=$home DOTNET_CLI_TELEMETRY_OPTOUT=1
Environment=VIBECAST_SERVER_HOME=$home VIBECAST_SERVER_DATA=$data VIBECAST_SERVER_DOTNET=$home/dotnet/dotnet
EnvironmentFile=-$settings
# Brings .NET up to date. Without internet the one that is there does.
ExecStartPre=-/usr/bin/env timeout 120 bash $home/dotnet-install.sh --channel 10.0 --runtime aspnetcore --install-dir $home/dotnet --no-path
ExecStart=/bin/sh $home/app/start.sh
# It ends by itself to put in a new version.
Restart=always
RestartSec=2
TimeoutStartSec=300
NoNewPrivileges=true
PrivateTmp=true
ProtectHome=read-only
ProtectSystem=full

[Install]
WantedBy=multi-user.target
END
  cat >"$command" <<END
#!/bin/sh
# Asks the VibeCast server on this computer for something: sudo vibecast-server invite [guest|member|admin|owner]
[ \$# -gt 0 ] || { echo "Use it like this: sudo vibecast-server invite"; exit 1; }
# As its own user, who may change these files. Root must not run them.
cd "$data" && exec runuser -u "$user" -- env HOME="$home" VIBECAST_SERVER_DATA="$data" "$home/dotnet/dotnet" "$home/app/VibeCast.Server.dll" "\$@"
END
  chmod 755 "$command"
  systemctl daemon-reload
  systemctl enable vibecast-server >/dev/null 2>&1
  echo "Starting it..."
  systemctl restart vibecast-server

  n=0
  until curl -fsk "https://127.0.0.1:$port/v1/hello" >"$tmp/hello" 2>/dev/null; do
    n=$((n + 1))
    [ "$n" -lt 60 ] || stop "The server doesn't answer. This may say why: journalctl -u vibecast-server"
    sleep 1
  done
  echo
  echo "The VibeCast server is running, and starts with this computer."
  if grep -q '"setup":true' "$tmp/hello"; then
    n=0
    until [ -f "$data/setup-code.txt" ] || [ "$n" -ge 20 ]; do n=$((n + 1)); sleep 1; done
    echo "To become its owner, open Settings > VibeCast > Server > Connect to a server in VibeCast, and enter this setup code:"
    echo
    echo "    $(cat "$data/setup-code.txt")"
    echo
  fi
  if command -v ufw >/dev/null && ufw status 2>/dev/null | grep -q '^Status: active'; then
    echo "This computer's firewall is on. To let VibeCast through, run: sudo ufw allow $port/tcp"
  elif command -v firewall-cmd >/dev/null && firewall-cmd --state >/dev/null 2>&1; then
    echo "This computer's firewall is on. To let VibeCast through, run: sudo firewall-cmd --permanent --add-port=$port/tcp && sudo firewall-cmd --reload"
  fi
}

# All of it is read before anything runs, so half a download does nothing.
main() {
  [ "$(id -u)" = 0 ] || stop "Run this with sudo."
  [ -d /run/systemd/system ] || stop "This needs a Linux with systemd. Everywhere else, use Docker: https://channelcat2.github.io/VibeCast/server-install.html"
  case "${1:-install}" in
    install) install ;;
    remove) remove ;;
    *) stop "Use it without anything, or with: remove" ;;
  esac
}
main "$@"
