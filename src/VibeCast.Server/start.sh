#!/bin/sh
# Starts the VibeCast server in /server, and puts in a new version that it has fetched.
cd /server || exit 1
if [ -f next/VibeCast.Server.dll ]; then rm -rf old; mv app old; mv next app; fi
export VIBECAST_SERVER_UPDATE=/server
exec dotnet app/VibeCast.Server.dll
