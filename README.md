# Jellyrrrom

Ein kleines Jellyfin-Plugin: Es zeigt einen ROM-Ordner als Spieleliste und startet die Spiele
direkt im Browser. Spielstände liegen je Jellyfin-Benutzer auf dem Server.

*A small Jellyfin plugin that lists a ROM folder and runs the games in the browser via
[EmulatorJS](https://emulatorjs.org). Saves are stored per Jellyfin user on the server.
The interface and this documentation are in German.*

![Spieleliste](docs/liste.png)

Gebaut und getestet mit **Jellyfin 12.4** (.NET 10).

## Was es kann

- **Spieleliste** unter `<deine Jellyfin-Adresse>/Jellyrrrom`, mit Suche und Filter nach Konsole.
- **Spielen im Browser** mit EmulatorJS 4.2.3, auch mit Controller.
- **Spielstände auf dem Server**, getrennt nach Jellyfin-Benutzer: am PC speichern, am Handy weiterspielen.
- **Cover** aus einem Bild neben dem Spiel oder aus der ZIP-Datei des Spiels.
- **Einstellungen** im Jellyfin-Dashboard: ROM-Ordner, EmulatorJS-Adresse, größter Spielstand.

Was es bewusst nicht tut: Es greift nicht in die Jellyfin-Oberfläche ein, braucht kein anderes
Plugin, fragt keine Metadaten-Dienste ab und kennt weder Netplay noch Erfolge.

## Installieren

### Über die Plugin-Verwaltung von Jellyfin

1. Dashboard → Plugins → Repositories → neues Repository mit dieser Adresse:
   `https://raw.githubusercontent.com/drmt55b8q4-hash/jellyrrrom/main/manifest.json`
2. Im Katalog „Jellyrrrom" installieren.
3. Jellyfin neu starten.

### Mit dem Installationsskript

```sh
curl -fsSLO https://raw.githubusercontent.com/drmt55b8q4-hash/jellyrrrom/main/install.sh
sh install.sh --container jellyfin        # Jellyfin läuft in Docker
sh install.sh /pfad/zu/jellyfin/plugins   # oder den Plugin-Ordner direkt angeben
```

Das Skript lädt das Paket der neuesten Veröffentlichung, prüft dessen Prüfsumme und legt es
in den Plugin-Ordner. Danach Jellyfin neu starten. Lies das Skript vorher – es ist kurz.

### Aus dem Quelltext

```sh
git clone https://github.com/drmt55b8q4-hash/jellyrrrom && cd jellyrrrom
sh build.sh                               # braucht Docker; holt die Jellyfin-Bibliotheken aus deinem Container
sh install.sh --lokal --container jellyfin
```

## ROMs ablegen

Im ROM-Ordner (Voreinstellung `/nas/Spiele`, änderbar in den Einstellungen) gehört jedes Spiel
in den Unterordner seiner Konsole. Der Ordnername entscheidet, welcher Emulator startet.

| Ordner | Konsole | Dateien |
|---|---|---|
| `NES` | NES | .nes, .fds |
| `SNES` | Super Nintendo | .sfc, .smc |
| `GB`, `GBC` | Game Boy, Game Boy Color | .gb, .gbc |
| `GBA` | Game Boy Advance | .gba |
| `N64` | Nintendo 64 | .n64, .z64, .v64 |
| `NDS` | Nintendo DS | .nds |
| `Virtual Boy` | Virtual Boy | .vb |
| `Mega Drive` | Mega Drive / Genesis | .md, .gen, .smd, .bin |
| `Master System` | Master System | .sms |
| `Game Gear` | Game Gear | .gg |
| `32X` | Sega 32X | .32x |
| `PlayStation` | PlayStation | .chd, .pbp |
| `PC Engine` | PC Engine / TurboGrafx-16 | .pce |
| `Neo Geo Pocket` | Neo Geo Pocket | .ngp, .ngc |
| `WonderSwan` | WonderSwan | .ws, .wsc |
| `Lynx` | Atari Lynx | .lnx |
| `Atari 2600` | Atari 2600 | .a26, .bin |
| `ColecoVision` | ColecoVision | .col |

- `.zip` und `.7z` gehen bei jeder Konsole, ein Spiel je Archiv. Beigaben wie Cover oder
  Textdateien stören nicht; der Emulator sucht sich die Spieldatei heraus.
- Weitere erkannte Ordnernamen (etwa `Super Nintendo`, `Genesis`, `PSX`) stehen in
  [`src/Platforms.cs`](src/Platforms.cs).
- Dateien direkt im ROM-Ordner werden nicht angezeigt; die Seite weist darauf hin.
- Nach dem Kopieren in der Spieleliste auf „Neu einlesen" klicken.

**Cover:** ein Bild mit demselben Namen wie das Spiel daneben legen (`Zelda.sfc` und
`Zelda.jpg`) oder in einen Unterordner `covers`. Aus ZIP-Dateien holt das Plugin das Bild
selbst. In 7z-Archive kann es nicht hineinsehen; `sh tools/cover-aus-archiven.sh <ROM-Ordner>`
legt deren Cover einmalig als Bild daneben.

ROMs liegen dem Plugin nicht bei. Verwende nur Spiele, die du benutzen darfst.

## Spielstände

- **Im Spiel speichern:** Das Plugin sieht alle 10 Sekunden nach, ob sich der Spielstand
  geändert hat, und sichert ihn dann auf den Server. Oben rechts erscheint
  „✓ Spielstand gesichert" mit Uhrzeit – darauf warten, bevor du den Tab schließt.
- **Schnellspeicher:** Die Speichern- und Laden-Knöpfe in der Leiste des Emulators halten
  den exakten Moment fest. Es gibt einen Platz je Spiel.
- Abgelegt wird unter `<Jellyfin-Daten>/data/jellyrrrom/saves/<Benutzer>/<Spiel>/`.

## Controller

EmulatorJS erkennt Gamepads, sobald du eine Taste drückst; die Belegung änderst du im Menü
des Emulators. Browser geben Controller nur an Seiten weiter, die über **HTTPS** (oder
`localhost`) geladen wurden. Dasselbe gilt dafür, dass der Bildschirm beim Spielen an bleibt.

## Sicherheit

- Spieleliste, ROMs, Cover und Spielstände gibt es nur mit Jellyfin-Anmeldung. Ohne
  Anmeldung liefert das Plugin ausschließlich seine acht festen Seiten-Dateien aus.
- Der Emulator ist fremder Code und wird vom Browser von `cdn.emulatorjs.org` geladen, fest
  auf Version 4.2.3. Er läuft in einem abgeschotteten Rahmen ohne eigene Herkunft
  (`Content-Security-Policy: sandbox`) und kommt weder an die Jellyfin-Anmeldung noch an
  Cookies oder die Jellyfin-API. Die Spielseite reicht ihm nur ROM und Spielstand als Daten.
- Die eigenen Seiten laden nur Dateien des eigenen Servers (strenge `Content-Security-Policy`).
- ROMs werden über eine Kennung abgerufen, die der Server beim Einlesen vergibt. Pfade aus
  dem Browser werden nie verwendet.

## Grenzen

- Der Browser braucht WebGL.
- PlayStation nur als einzelne Datei (`.chd`, `.pbp`); ein BIOS wird nicht mitgeliefert.
- Es gibt keinen Menüpunkt in Jellyfin, nur die Adresse `/Jellyrrrom`.
- PSP, GameCube und neuere Konsolen werden nicht unterstützt.

## Entwickeln

| Datei | Aufgabe |
|---|---|
| `src/Plugin.cs`, `src/PluginConfiguration.cs` | Anmeldung bei Jellyfin, Einstellungen |
| `src/Platforms.cs` | Konsolen: Ordnernamen, Dateiendungen, Emulator-Kern |
| `src/GameLibrary.cs` | Einlesen des ROM-Ordners |
| `src/ZipCover.cs` | Cover aus ZIP-Dateien |
| `src/JellyrrromController.cs` | alle Adressen unter `/Jellyrrrom` |
| `src/Web/start.html`, `app.js` | Spieleliste |
| `src/Web/play.html`, `play.js` | Spielseite: holt ROM und Spielstände |
| `src/Web/emu.html`, `emu.js` | abgeschotteter Rahmen mit dem Emulator |
| `src/Web/config.html` | Einstellungsseite im Jellyfin-Dashboard |

```sh
sh build.sh                     # baut dist/ im .NET-10-Container, der Bau läuft ohne Netzzugriff
sh test/testinstanz.sh start    # zweites, leeres Jellyfin auf 127.0.0.1:18096 mit dem Plugin; gibt ein Token aus
python3 test/browsertest.py http://127.0.0.1:18096 <Token> test/ergebnis
sh test/testinstanz.sh stop
```

Der Browser-Test steuert einen Firefox ohne Fenster. Die Test-ROMs erzeugt `tools/testroms.py`
selbst: ein NES-Programm, das den Bildschirm grün färbt, einmal lose und einmal als ZIP mit
Cover. Ohne WebGL (etwa auf einem Server ohne Grafikkarte) prüft der Test alles bis zum
Bildaufbau des Spiels.

Für eine andere Jellyfin-Version: `refs/` löschen, `targetAbi` in `build.sh` anpassen, neu bauen.

**Veröffentlichen:** Version in `src/Jellyrrrom.csproj` erhöhen, `sh build.sh`,
`python3 tools/manifest.py <Besitzer>/jellyrrrom`, alles einchecken, dann eine Veröffentlichung
`v<Version>` mit `dist/jellyrrrom_<Version>.zip` und der `.sha256`-Datei anlegen.

## Lizenz und Dank

Jellyrrrom steht unter der [GNU General Public License, Version 3](LICENSE).

Jellyrrrom ist ein unabhängiges Projekt und gehört weder zu Jellyfin noch zu EmulatorJS.
Der Emulator stammt von [EmulatorJS](https://github.com/EmulatorJS/EmulatorJS) (GPL-3.0) und
den darin enthaltenen libretro-Kernen; er wird nicht mit diesem Plugin verteilt, sondern vom
Browser geladen.
