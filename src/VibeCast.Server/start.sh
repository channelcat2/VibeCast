#!/bin/sh
# Starts the VibeCast server in its folder, and puts in a new version that it has fetched.
home="${VIBECAST_SERVER_HOME:-/server}"
cd "$home" || exit 1
if [ -f next/VibeCast.Server.dll ]; then rm -rf old; mv app old; mv next app; fi
export VIBECAST_SERVER_UPDATE="$home"
exec "${VIBECAST_SERVER_DOTNET:-dotnet}" app/VibeCast.Server.dll
