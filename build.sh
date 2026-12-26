#!/bin/sh
# Baut das Plugin im offiziellen .NET-10-Container; der Bau selbst läuft ohne Netzzugriff.
# Ergebnis in dist/:
#   Jellyrrrom.dll, meta.json        – der Inhalt des Plugin-Ordners
#   jellyrrrom_<Version>.zip (+ .sha256) – dasselbe als Paket für die Veröffentlichung
set -e
cd "$(dirname "$0")"
. tools/docker.sh
[ -f refs/MediaBrowser.Common.dll ] || sh tools/refs-holen.sh
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/Jellyrrrom.csproj)
OWNER=$(sed -n 's:.*<Authors>\(.*\)</Authors>.*:\1:p' src/Jellyrrrom.csproj)
rm -rf dist src/obj src/bin
$DOCKER run --rm --network none --user "$(id -u):$(id -g)" \
  -e HOME=/tmp -e DOTNET_CLI_HOME=/tmp -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 \
  -v "$PWD":/work -w /work/src mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet build Jellyrrrom.csproj -c Release -o /work/dist --nologo -v minimal
cat > dist/meta.json <<META
{
  "category": "General",
  "changelog": "Erste veröffentlichte Fassung.",
  "description": "Zeigt einen ROM-Ordner als Spieleliste und startet die Spiele im Browser.",
  "guid": "e0bda135-812b-41e3-8955-e7fe8f864dc3",
  "name": "Jellyrrrom",
  "overview": "Spieleliste und Browser-Emulator, bewusst klein gehalten.",
  "owner": "${OWNER:-jellyrrrom}",
  "targetAbi": "12.4.0.0",
  "timestamp": "$(date -u +%Y-%m-%dT%H:%M:%S.0000000Z)",
  "version": "$VERSION",
  "status": "Active",
  "autoUpdate": false,
  "assemblies": []
}
META
echo "$VERSION" > dist/VERSION
# Paket mit festen Zeitstempeln, damit dieselben Dateien dieselbe Prüfsumme ergeben.
python3 - "$VERSION" <<'PY'
import sys, zipfile, hashlib
version = sys.argv[1]
name = "dist/jellyrrrom_%s.zip" % version
with zipfile.ZipFile(name, "w", zipfile.ZIP_DEFLATED) as z:
    for f in ("Jellyrrrom.dll", "meta.json"):
        info = zipfile.ZipInfo(f, date_time=(2026, 1, 1, 0, 0, 0))
        info.compress_type = zipfile.ZIP_DEFLATED
        info.external_attr = 0o644 << 16
        z.writestr(info, open("dist/" + f, "rb").read())
data = open(name, "rb").read()
open(name + ".sha256", "w").write("%s  jellyrrrom_%s.zip\n" % (hashlib.sha256(data).hexdigest(), version))
PY
ls -la dist
