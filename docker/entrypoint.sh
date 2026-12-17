#!/bin/sh
# Container entrypoint (under tini): run the app as PUID/PGID (Unraid's nobody:users = 99:100 by default) so the files it
# writes to /data belong to the right user, with a virtual display (Xvfb) so Chrome runs as a normal browser.
# Arguments are the app's (default: serve --urls http://0.0.0.0:5080; another command, e.g. `list`, runs once instead).
#
# The app itself ends up as the process tini signals (exec), so `docker stop` reaches it: running jobs stop after the
# chapter in progress (give the container a stop timeout of ~90 s for that). Xvfb runs in the background next to it.
set -eu

PUID="${PUID:-99}"
PGID="${PGID:-100}"
USER_NAME=scraper
HOME_DIR=/home/$USER_NAME

start_app() {
    # Xvfb, restarted whenever it exits. Seen on Unraid (2026-12-17): `docker restart` keeps /tmp, so the previous
    # Xvfb's lock and socket were still there; the new one quit at once ("Server is already active for display 99"),
    # the stale socket fooled the wait below, and every Chrome launch then timed out at session creation. So remove
    # them before the first start (before the wait) and before every restart. The loop also reaps Xvfb (the app,
    # which becomes its parent after exec, wouldn't).
    rm -f /tmp/.X99-lock /tmp/.X11-unix/X99
    (
        while :; do
            rm -f /tmp/.X99-lock /tmp/.X11-unix/X99
            echo "$(date '+%F %T') starting Xvfb" >>/tmp/xvfb.log
            Xvfb :99 -screen 0 1920x1080x24 -nolisten tcp >>/tmp/xvfb.log 2>&1 || true
            echo "$(date '+%F %T') Xvfb exited; restarting in 2 s" >>/tmp/xvfb.log
            sleep 2
        done
    ) &
    # Wait (up to 5 s) for the display before Chrome could need it.
    i=0
    while [ ! -e /tmp/.X11-unix/X99 ] && [ "$i" -lt 50 ]; do sleep 0.1; i=$((i + 1)); done
    [ -e /tmp/.X11-unix/X99 ] || { echo "Xvfb didn't start:"; cat /tmp/xvfb.log; exit 1; }
    export DISPLAY=:99
    exec dotnet /app/WebScrape.dll "$@"
}

if [ "${1:-}" = "--as-user" ]; then
    shift
    start_app "$@"
fi

if [ "$(id -u)" = "0" ]; then
    # A user and group with the wanted ids (Chrome wants a real passwd entry and a home folder for its profile and for
    # the ChromeDriver download). Reuse a group that already has the id (100 is "users").
    if ! getent group "$PGID" >/dev/null; then groupadd -o -g "$PGID" "$USER_NAME"; fi
    if ! id "$USER_NAME" >/dev/null 2>&1; then
        # -K: Unraid's ids (99) are below the usual range for new users; allow them without a warning.
        useradd -K UID_MIN=1 -K UID_MAX=2147483646 -o -u "$PUID" -g "$PGID" -d "$HOME_DIR" -M -s /usr/sbin/nologin "$USER_NAME"
    fi
    mkdir -p "$HOME_DIR" /data /tmp/.X11-unix
    chmod 1777 /tmp/.X11-unix
    chown "$PUID:$PGID" "$HOME_DIR"
    # Only the top of /data, not everything in it: a big library would take long, and copied-in files are the user's.
    chown "$PUID:$PGID" /data 2>/dev/null || echo "Note: couldn't change the owner of /data; make sure user $PUID can write to it."
    exec setpriv --reuid="$PUID" --regid="$PGID" --init-groups env HOME="$HOME_DIR" USER="$USER_NAME" "$0" --as-user "$@"
fi

# Already started as a non-root user (e.g. docker run --user): just run it.
start_app "$@"
