# The tools image under the app (phase 4, ADR 0005/0006): the ASP.NET runtime, Google Chrome on a virtual display
# (Xvfb), Calibre's calibredb (pinned), tini and tzdata. About 2.5 GB, so it's its own image: rebuilt only when these
# tools need updating, and the app image on top of it stays a small download.
#
# Build: docker build -t novelfetcher-base:local docker/base

FROM mcr.microsoft.com/dotnet/aspnet:10.0

# Chrome (stable, from Google's apt repo) + Xvfb so it runs as a normal, non-headless browser (spike S1).
# tini reaps processes as PID 1 (without it xvfb-run can hang, S1). tzdata makes TZ (e.g. America/Chicago) work, so the
# daily run time is local time. util-linux provides setpriv (the entrypoint drops root to PUID/PGID).
RUN apt-get update \
 && apt-get install -y --no-install-recommends ca-certificates curl gnupg xvfb xauth tini tzdata util-linux \
 && curl -fsSL https://dl.google.com/linux/linux_signing_key.pub | gpg --dearmor -o /usr/share/keyrings/google-chrome.gpg \
 && echo "deb [arch=amd64 signed-by=/usr/share/keyrings/google-chrome.gpg] https://dl.google.com/linux/chrome/deb/ stable main" > /etc/apt/sources.list.d/google-chrome.list \
 && apt-get update \
 && apt-get install -y --no-install-recommends google-chrome-stable \
 && rm -rf /var/lib/apt/lists/* \
 && google-chrome --version

# Calibre from the official Linux binary archive, pinned (spike S2). Only calibredb is used (list and add, through the
# app's uploader); the GUI isn't. The libraries below are what calibredb needs to start headless.
ARG CALIBRE_VERSION=9.20.0
RUN apt-get update \
 && apt-get install -y --no-install-recommends xz-utils libegl1 libopengl0 libxcb-cursor0 libxkbcommon0 libfontconfig1 libglx0 \
 && rm -rf /var/lib/apt/lists/* \
 && mkdir -p /opt/calibre \
 && curl -fsSL -o /tmp/calibre.txz "https://download.calibre-ebook.com/${CALIBRE_VERSION}/calibre-${CALIBRE_VERSION}-x86_64.txz" \
 && tar -xJf /tmp/calibre.txz -C /opt/calibre && rm /tmp/calibre.txz \
 && chmod -R a+rX /opt/calibre \
 && /opt/calibre/calibredb --version \
 && rm -rf /root/.config

ENV CALIBREDB_PATH=/opt/calibre/calibredb

LABEL org.opencontainers.image.source="https://github.com/noredlace/NovelFetcher" \
      org.opencontainers.image.description="NovelFetcher tools: ASP.NET runtime, Chrome + Xvfb, calibredb"
