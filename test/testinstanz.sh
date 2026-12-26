#!/bin/sh
# Startet ein zweites, leeres Jellyfin nur für Tests (Port 18096, nur von diesem Rechner
# erreichbar) mit dem Plugin aus dist/ und den ROMs aus test/roms. Das echte Jellyfin
# bleibt unberührt, niemand wird beim Schauen gestört.
#
#   sh test/testinstanz.sh start   -> gibt am Ende ein Zugangstoken aus
#   ROMS=/pfad/zu/roms sh test/testinstanz.sh start   -> mit eigenen ROMs (nur lesend)
#
# Das Image ist das des laufenden Containers "jellyfin"; sonst JELLYFIN_IMAGE=… setzen.
#   sh test/testinstanz.sh stop    -> Container und Daten wieder entfernen
set -e
cd "$(dirname "$0")/.."
. tools/docker.sh
NAME=jellyrrrom-test
DATA="${TMPDIR:-/tmp}/jellyrrrom-test"
URL=http://127.0.0.1:18096

stop() {
  $DOCKER rm -f "$NAME" >/dev/null 2>&1 || true
  rm -rf "$DATA" 2>/dev/null || sudo rm -rf "$DATA"
}

case "$1" in
  stop) stop; echo "Test-Instanz entfernt" ;;
  start)
    stop
    [ -n "$ROMS" ] || [ -d test/roms ] || python3 tools/testroms.py >/dev/null
    IMAGE="${JELLYFIN_IMAGE:-$($DOCKER inspect jellyfin --format '{{.Config.Image}}')}"
    mkdir -p "$DATA/config/data/plugins/Jellyrrrom_$(cat dist/VERSION)"
    cp dist/Jellyrrrom.dll dist/meta.json "$DATA/config/data/plugins/Jellyrrrom_$(cat dist/VERSION)/"
    $DOCKER run -d --name "$NAME" -p 127.0.0.1:18096:8096 -e PUID="$(id -u)" -e PGID="$(id -g)" \
      -v "$DATA/config":/config -v "${ROMS:-$PWD/test/roms}":/nas/Spiele:ro "$IMAGE" >/dev/null
    for i in $(seq 1 90); do
      curl -s -m 3 "$URL/System/Info/Public" | grep -q '"Version"' && break
      sleep 2
    done
    # Einrichtung durchlaufen und ein Wegwerf-Konto anlegen; das Kennwort wird nirgends gespeichert.
    PW=$(head -c 18 /dev/urandom | base64 | tr -d '/+=')
    H='Content-Type: application/json'
    curl -s -m 20 -o /dev/null -X POST "$URL/Startup/Configuration" -H "$H" -d '{"UICulture":"de","MetadataCountryCode":"DE","PreferredMetadataLanguage":"de"}'
    curl -s -m 20 -o /dev/null "$URL/Startup/User"
    curl -s -m 20 -o /dev/null -X POST "$URL/Startup/User" -H "$H" -d "{\"Name\":\"test\",\"Password\":\"$PW\"}"
    curl -s -m 20 -o /dev/null -X POST "$URL/Startup/Complete"
    curl -s -m 20 -X POST "$URL/Users/AuthenticateByName" -H "$H" \
      -H 'Authorization: MediaBrowser Client="Jellyrrrom-Test", Device="Test", DeviceId="jellyrrrom-test", Version="1"' \
      -d "{\"Username\":\"test\",\"Pw\":\"$PW\"}" | sed -n 's/.*"AccessToken":"\([0-9a-f]*\)".*/\1/p'
    ;;
  *) echo "Aufruf: $0 start|stop" >&2; exit 2 ;;
esac
