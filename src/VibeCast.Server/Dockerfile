# The server as an image of its own, for NAS boxes that install apps from one. Not published yet: compose.yaml needs none.
#   docker build -f src/VibeCast.Server/Dockerfile -t vibecast-server .
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
ARG VERSION=0.0.1
WORKDIR /src
COPY . .
RUN dotnet publish src/VibeCast.Server -c Release -o /app -p:Version=$VERSION -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
COPY --from=build /app /image
ENV VIBECAST_SERVER_DATA=/data
VOLUME ["/server", "/data"]
EXPOSE 30053
HEALTHCHECK --interval=1m --timeout=10s --start-period=1m CMD wget -q --no-check-certificate -O /dev/null https://127.0.0.1:30053/v1/hello
# It updates itself in /server, which begins with the version of the image.
CMD ["sh", "-ec", "if [ ! -f /server/app/start.sh ]; then rm -rf /server/app; cp -r /image /server/app; fi; exec sh /server/app/start.sh"]
