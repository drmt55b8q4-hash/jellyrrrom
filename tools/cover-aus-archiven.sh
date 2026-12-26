#!/bin/sh
# Legt für 7z-Archive, die ein Cover enthalten, das Bild daneben ab (gleicher Name wie das
# Archiv). So findet Jellyrrrom es – in 7z-Archive kann das Plugin selbst nicht hineinsehen,
# in ZIP-Dateien schon. Vorhandene Bilder werden nie überschrieben, Archive nie verändert.
#
# Braucht das Programm 7z (Paket p7zip-full oder 7zip).
#
# Aufruf: tools/cover-aus-archiven.sh <ROM-Ordner>
ROOT="${1:?Aufruf: $0 <ROM-Ordner>}"
find "$ROOT" -mindepth 2 -type f -iname '*.7z' | sort | while IFS= read -r archive; do
  base="${archive%.*}"
  [ -e "$base.png" ] || [ -e "$base.jpg" ] || [ -e "$base.jpeg" ] || [ -e "$base.webp" ] && continue
  # Erstes Bild mit "cover" im Namen; die Liste kommt aus dem Archiv und wird nur als Name benutzt.
  entry=$(7z l -ba -slt "$archive" 2>/dev/null | sed -n 's/^Path = //p' | grep -iE 'cover[^/]*\.(png|jpe?g|webp)$' | head -n 1)
  [ -n "$entry" ] || continue
  ext=$(printf '%s' "${entry##*.}" | tr 'A-Z' 'a-z')
  tmp="$base.$ext.teil"
  # -so schreibt den Inhalt in die Ausgabe: Es wird nichts an Pfaden aus dem Archiv angelegt.
  if 7z e -so "$archive" "$entry" 2>/dev/null | head -c 10485760 > "$tmp" && [ -s "$tmp" ]; then
    mv -n "$tmp" "$base.$ext" && echo "Cover: ${base#"$ROOT"/}.$ext"
  fi
  rm -f "$tmp"
done
