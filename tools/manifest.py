#!/usr/bin/env python3
"""
Trägt das Paket aus dist/ in manifest.json ein. Diese Datei ist die Paketliste, die man
in Jellyfin unter Dashboard → Plugins → Repositories als Adresse hinterlegt.

Aufruf (nach sh build.sh):  python3 tools/manifest.py <GitHub-Besitzer>/<Repository>
"""
import hashlib
import json
import os
import sys

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
repo = sys.argv[1]
meta = json.load(open(os.path.join(root, "dist", "meta.json"), encoding="utf-8"))
version = meta["version"]
package = os.path.join(root, "dist", "jellyrrrom_%s.zip" % version)

entry = {
    "version": version,
    "changelog": meta["changelog"],
    "targetAbi": meta["targetAbi"],
    "sourceUrl": "https://github.com/%s/releases/download/v%s/jellyrrrom_%s.zip" % (repo, version, version),
    # Jellyfin prüft heruntergeladene Pakete gegen eine MD5-Summe.
    "checksum": hashlib.md5(open(package, "rb").read()).hexdigest(),
    "timestamp": meta["timestamp"][:19] + "Z",
}

path = os.path.join(root, "manifest.json")
manifest = json.load(open(path, encoding="utf-8")) if os.path.exists(path) else []
if not manifest:
    manifest = [{
        "guid": meta["guid"],
        "name": meta["name"],
        "description": meta["description"],
        "overview": meta["overview"],
        "owner": meta["owner"],
        "category": meta["category"],
        "versions": [],
    }]

plugin = manifest[0]
plugin["versions"] = [entry] + [v for v in plugin["versions"] if v["version"] != version]
with open(path, "w", encoding="utf-8") as f:
    json.dump(manifest, f, ensure_ascii=False, indent=2)
    f.write("\n")
print("manifest.json: Version %s eingetragen (%s)" % (version, entry["checksum"]))
