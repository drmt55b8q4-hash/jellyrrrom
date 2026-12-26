#!/bin/sh
# Installiert Jellyrrrom in ein vorhandenes Jellyfin.
#
#   sh install.sh <Plugin-Ordner>          z. B. /srv/jellyfin/config/plugins
#   sh install.sh --container <Name>       ermittelt den Plugin-Ordner eines Docker-Containers
#
# Optionen:
#   --version 0.2.0.0    eine bestimmte Version statt der neuesten
#   --lokal              das selbst gebaute Paket aus dist/ nehmen (nach sh build.sh)
#
# Das Skript lädt das Paket der Veröffentlichung von GitHub, prüft dessen Prüfsumme,
# entpackt es nach <Plugin-Ordner>/Jellyrrrom_<Version>/ und entfernt ältere Fassungen.
# Jellyfin wird nicht neu gestartet – das machst du danach selbst.
set -e

REPO="drmt55b8q4-hash/jellyrrrom"
TARGET=""
CONTAINER=""
VERSION=""
LOCAL=0

while [ $# -gt 0 ]; do
  case "$1" in
    --container) CONTAINER="$2"; shift 2 ;;
    --version) VERSION="$2"; shift 2 ;;
    --lokal) LOCAL=1; shift ;;
    -h|--help) sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    -*) echo "Unbekannte Option: $1" >&2; exit 2 ;;
    *) TARGET="$1"; shift ;;
  esac
done

if [ -n "$CONTAINER" ]; then
  if docker info >/dev/null 2>&1; then DOCKER=docker; else DOCKER="sudo docker"; fi
  CONFIG=$($DOCKER inspect "$CONTAINER" --format '{{range .Mounts}}{{if eq .Destination "/config"}}{{.Source}}{{end}}{{end}}')
  [ -n "$CONFIG" ] || { echo "Der Container \"$CONTAINER\" hat keinen eingebundenen Ordner /config." >&2; exit 1; }
  # linuxserver.io legt Plugins nach /config/data/plugins, das offizielle Image nach /config/plugins.
  if [ -d "$CONFIG/data/plugins" ]; then TARGET="$CONFIG/data/plugins"
  elif [ -d "$CONFIG/plugins" ]; then TARGET="$CONFIG/plugins"
  else echo "In $CONFIG wurde kein Plugin-Ordner gefunden." >&2; exit 1
  fi
fi

[ -n "$TARGET" ] || { sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//' >&2; exit 2; }
[ -d "$TARGET" ] || { echo "Den Ordner $TARGET gibt es nicht." >&2; exit 1; }
[ -w "$TARGET" ] || { echo "Keine Schreibrechte in $TARGET – mit sudo oder als Besitzer des Ordners ausführen." >&2; exit 1; }

WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT

if [ "$LOCAL" = 1 ]; then
  HERE=$(dirname "$0")
  [ -f "$HERE/dist/VERSION" ] || { echo "Kein Bau in dist/ gefunden – zuerst sh build.sh ausführen." >&2; exit 1; }
  VERSION=$(cat "$HERE/dist/VERSION")
  cp "$HERE/dist/jellyrrrom_$VERSION.zip" "$HERE/dist/jellyrrrom_$VERSION.zip.sha256" "$WORK/"
else
  if [ -z "$VERSION" ]; then
    # Die Adresse der neuesten Veröffentlichung leitet auf …/tag/v<Version> weiter.
    LATEST=$(curl -fsSI -o /dev/null -w '%{redirect_url}' "https://github.com/$REPO/releases/latest")
    VERSION=${LATEST##*/v}
    case "$VERSION" in
      [0-9]*.[0-9]*) ;;
      *) echo "Die neueste Version ließ sich nicht ermitteln. Mit --version angeben." >&2; exit 1 ;;
    esac
  fi
  BASE="https://github.com/$REPO/releases/download/v$VERSION"
  echo "Lade Jellyrrrom $VERSION …"
  curl -fsSL -o "$WORK/jellyrrrom_$VERSION.zip" "$BASE/jellyrrrom_$VERSION.zip"
  curl -fsSL -o "$WORK/jellyrrrom_$VERSION.zip.sha256" "$BASE/jellyrrrom_$VERSION.zip.sha256"
fi

(cd "$WORK" && sha256sum -c "jellyrrrom_$VERSION.zip.sha256" >/dev/null) \
  || { echo "Die Prüfsumme des Pakets stimmt nicht – abgebrochen, nichts verändert." >&2; exit 1; }

mkdir "$WORK/inhalt"
if command -v unzip >/dev/null 2>&1; then
  unzip -q "$WORK/jellyrrrom_$VERSION.zip" -d "$WORK/inhalt"
else
  python3 -c 'import sys, zipfile; zipfile.ZipFile(sys.argv[1]).extractall(sys.argv[2])' "$WORK/jellyrrrom_$VERSION.zip" "$WORK/inhalt"
fi
[ -f "$WORK/inhalt/Jellyrrrom.dll" ] && [ -f "$WORK/inhalt/meta.json" ] \
  || { echo "Das Paket hat nicht den erwarteten Inhalt – abgebrochen, nichts verändert." >&2; exit 1; }

DEST="$TARGET/Jellyrrrom_$VERSION"
mkdir -p "$DEST"
cp "$WORK/inhalt/Jellyrrrom.dll" "$WORK/inhalt/meta.json" "$DEST/"
# Die neuen Dateien sollen demselben Benutzer gehören wie der Plugin-Ordner.
chown -R --reference="$TARGET" "$DEST" 2>/dev/null || true

# Ältere Fassungen entfernen, damit Jellyfin das Plugin nicht doppelt lädt.
for old in "$TARGET"/Jellyrrrom_*; do
  [ "$old" = "$DEST" ] || rm -rf "$old"
done

echo "Jellyrrrom $VERSION liegt in $DEST."
echo "Jetzt Jellyfin neu starten, dann im Browser <deine Jellyfin-Adresse>/Jellyrrrom öffnen."
