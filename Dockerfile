# The app image (phase 4, ADR 0005/0008): the web UI on port 5080, all data in /data.
#
# Build (the tools image first, see docker/base/Dockerfile):
#   docker build -t novelfetcher-base:local docker/base
#   docker build --build-arg BASE_IMAGE=novelfetcher-base:local -t novelfetcher:local .
# Run:
#   docker run -d --name novelfetcher --shm-size=2g -p 5080:5080 -v <data folder>:/data \
#     -e TZ=America/Chicago -e PUID=99 -e PGID=100 novelfetcher:local
# Calibre (optional) is set on the Settings page, or with CALIBRE_* environment variables (they win).

# The tools image: a local build by default; the publishing workflow passes <docker hub user>/novelfetcher-base:latest.
ARG BASE_IMAGE=novelfetcher-base:local

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Restore first (cached until a project file changes), then build.
COPY WebScrape.Core/WebScrape.Core.csproj WebScrape.Core/
COPY WebScrape.Web/WebScrape.Web.csproj WebScrape.Web/
RUN dotnet restore WebScrape.Web/WebScrape.Web.csproj -r linux-x64
COPY WebScrape.Core/ WebScrape.Core/
COPY WebScrape.Web/ WebScrape.Web/
COPY config/novels.json config/sites.json config/
# linux-x64 only: without it the publish carries every OS's native libraries (~420 MB of Windows/macOS files).
# No --no-restore: the SDK only adds the package with Blazor's own script (_framework/blazor.web.js) once it sees the
# .razor files, which the restore above can't (only the project files are copied by then). Without it the pages load
# but no button works (found on Unraid, 2026-12-08). The restore above still caches the other packages.
RUN dotnet publish WebScrape.Web/WebScrape.Web.csproj -c Release -r linux-x64 --self-contained false -o /app

FROM ${BASE_IMAGE}
WORKDIR /app
COPY --from=build /app .
COPY docker/entrypoint.sh /usr/local/bin/webscrape-entrypoint
RUN chmod 755 /usr/local/bin/webscrape-entrypoint && mkdir -p /data

# Everything that's yours lives in /data: the database (novels, sites, settings, Calibre connection), the encryption
# keys, and each novel's progress, chapters, EPUBs and logs. Mount it, or it's lost when the container is replaced.
ENV WEBSCRAPE_NOVELS_DIR=/data \
    PUID=99 \
    PGID=100 \
    TZ=Etc/UTC \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    ASPNETCORE_HTTP_PORTS=
VOLUME /data
EXPOSE 5080

HEALTHCHECK --interval=1m --timeout=10s --start-period=1m --retries=3 CMD curl -fsS http://localhost:5080/ -o /dev/null || exit 1

ENTRYPOINT ["tini", "--", "webscrape-entrypoint"]
CMD ["serve", "--urls", "http://0.0.0.0:5080"]

LABEL org.opencontainers.image.source="https://github.com/noredlace/NovelFetcher" \
      org.opencontainers.image.description="NovelFetcher: web novel fetcher with a web UI, EPUB volumes, optional Calibre upload"
