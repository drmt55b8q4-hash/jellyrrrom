#!/bin/sh
# Holt die Jellyfin-Bibliotheken, gegen die das Plugin gebaut wird, nach refs/.
# Quelle ist dein eigenes Jellyfin, damit Plugin und Server sicher zusammenpassen:
#   - ein laufender Container (Voreinstellung: "jellyfin", sonst JELLYFIN_CONTAINER=name)
#   - oder ein Image (JELLYFIN_IMAGE=jellyfin/jellyfin:12.4.0)
set -e
cd "$(dirname "$0")/.."
. tools/docker.sh
FILES="MediaBrowser.Common.dll MediaBrowser.Controller.dll MediaBrowser.Model.dll Jellyfin.Data.dll Jellyfin.Database.Implementations.dll Jellyfin.Extensions.dll"
CONTAINER="${JELLYFIN_CONTAINER:-jellyfin}"
TEMP=""
if [ -n "$JELLYFIN_IMAGE" ]; then
  TEMP=$($DOCKER create "$JELLYFIN_IMAGE")
  CONTAINER="$TEMP"
fi
mkdir -p refs
ok=0
# Das offizielle Image legt die Dateien nach /jellyfin, das von linuxserver.io nach /usr/lib/jellyfin/bin.
for dir in /jellyfin /usr/lib/jellyfin/bin; do
  if $DOCKER cp "$CONTAINER:$dir/MediaBrowser.Common.dll" refs/ >/dev/null 2>&1; then
    for f in $FILES; do $DOCKER cp "$CONTAINER:$dir/$f" refs/ >/dev/null 2>&1 || true; done
    ok=1
    break
  fi
done
[ -n "$TEMP" ] && $DOCKER rm "$TEMP" >/dev/null
[ "$ok" = 1 ] || { echo "Keine Jellyfin-Bibliotheken gefunden. JELLYFIN_CONTAINER oder JELLYFIN_IMAGE setzen." >&2; exit 1; }
[ -w refs/MediaBrowser.Common.dll ] || sudo chown -R "$(id -u):$(id -g)" refs
echo "refs/ gefüllt aus $CONTAINER"
