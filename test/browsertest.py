#!/usr/bin/env python3
"""
Browser-Test für Jellyrrrom: steuert einen Firefox ohne Fenster über dessen
Fernsteuer-Schnittstelle (Marionette) und prüft Spieleliste und Spielstart.

Aufruf:  browsertest.py <Jellyfin-Adresse> <Token> <Ausgabeordner> [Titel-Teil [erwartete Spieldatei]]
"""
import base64
import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time


class Marionette:
    def __init__(self, port=2828):
        deadline = time.time() + 60
        while True:
            try:
                self.sock = socket.create_connection(("127.0.0.1", port), timeout=5)
                break
            except OSError:
                if time.time() > deadline:
                    raise
                time.sleep(0.5)
        self.sock.settimeout(120)
        self.buf = b""
        self.msgid = 0
        self._read()  # Begrüßung

    def _read(self):
        while b":" not in self.buf:
            self.buf += self.sock.recv(65536)
        length, _, rest = self.buf.partition(b":")
        length = int(length)
        while len(rest) < length:
            rest += self.sock.recv(1 << 20)
        self.buf = rest[length:]
        return json.loads(rest[:length])

    def cmd(self, name, **params):
        self.msgid += 1
        data = json.dumps([0, self.msgid, name, params]).encode()
        self.sock.sendall(str(len(data)).encode() + b":" + data)
        _, _, error, result = self._read()
        if error:
            raise RuntimeError(f"{name}: {error.get('error')}: {error.get('message')}")
        return result.get("value") if isinstance(result, dict) and "value" in result else result

    def js(self, script, *args):
        return self.cmd("WebDriver:ExecuteScript", script=script, args=list(args))

    def shot(self, path):
        with open(path, "wb") as f:
            f.write(base64.b64decode(self.cmd("WebDriver:TakeScreenshot", full=False)))

    def click(self, x, y):
        self.cmd("WebDriver:PerformActions", actions=[{
            "type": "pointer", "id": "maus", "parameters": {"pointerType": "mouse"},
            "actions": [
                {"type": "pointerMove", "x": int(x), "y": int(y), "duration": 50},
                {"type": "pointerDown", "button": 0},
                {"type": "pause", "duration": 80},
                {"type": "pointerUp", "button": 0},
            ]}])
        self.cmd("WebDriver:ReleaseActions")


def wait_for(m, script, timeout=60, step=1.0):
    end = time.time() + timeout
    value = None
    while time.time() < end:
        value = m.js(script)
        if value:
            return value
        time.sleep(step)
    return value


def main():
    base, token, out = sys.argv[1].rstrip("/"), sys.argv[2], sys.argv[3]
    os.makedirs(out, exist_ok=True)
    profile = tempfile.mkdtemp(prefix="jellyrrrom-ff-")
    # Ohne Grafikkarte: WebGL über die Software-Darstellung von Mesa erzwingen.
    with open(os.path.join(profile, "user.js"), "w") as f:
        for name, value in (("webgl.force-enabled", "true"), ("webgl.disabled", "false"),
                            ("webgl.enable-webgl2", "true"), ("gfx.webrender.software", "true"),
                            ("layers.acceleration.force-enabled", "true"),
                            ("dom.security.featurePolicy.webidl.enabled", "true"),
                            ("datareporting.policy.dataSubmissionEnabled", "false"),
                            ("toolkit.telemetry.enabled", "false"), ("app.update.enabled", "false")):
            f.write('user_pref("%s", %s);\n' % (name, value))
    env = dict(os.environ, MOZ_HEADLESS="1", MOZ_HEADLESS_WIDTH="1280", MOZ_HEADLESS_HEIGHT="800",
               LIBGL_ALWAYS_SOFTWARE="1", MOZ_WEBRENDER="1")
    firefox = subprocess.Popen(
        ["firefox-esr", "--headless", "--marionette", "--no-remote", "--profile", profile, "about:blank"],
        env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    ok = True
    try:
        m = Marionette()
        m.cmd("WebDriver:NewSession", capabilities={"alwaysMatch": {"acceptInsecureCerts": True}})
        print("Firefox:", m.js("return navigator.userAgent"))
        webgl = m.js("return !!document.createElement('canvas').getContext('webgl2') || !!document.createElement('canvas').getContext('webgl')")
        print("WebGL im Test-Browser:", webgl)
        if not webgl:
            print("   Grund:", m.js("""
                const c = document.createElement('canvas'); let why = '';
                c.addEventListener('webglcontextcreationerror', e => { why = e.statusMessage });
                c.getContext('webgl2') || c.getContext('webgl'); return why"""))

        # 1) Ohne Anmeldung
        m.cmd("WebDriver:Navigate", url=base + "/Jellyrrrom")
        text = wait_for(m, "const e=document.getElementById('message'); return e && !e.hidden ? e.textContent : ''", 20)
        print("1) ohne Anmeldung:", repr(text))
        print("   Adresse:", m.js("return location.pathname"))
        ok &= "nicht angemeldet" in (text or "")

        # 2) Mit Anmeldung (so legt sie auch der Jellyfin-Web-Client ab)
        m.js("localStorage.setItem('jellyfin_credentials', JSON.stringify({Servers:[{AccessToken: arguments[0], DateLastAccessed: Date.now()}]}))", token)
        m.cmd("WebDriver:Refresh")
        cards = wait_for(m, "return [...document.querySelectorAll('.card')].map(c => c.querySelector('.card-title').textContent + ' | ' + c.querySelector('.card-meta').textContent)", 20)
        print("2) Spieleliste:", cards)
        print("   Zähler:", m.js("return document.getElementById('count').textContent"))
        print("   fremde Skripte auf der Seite:", m.js("return [...document.scripts].map(s => s.src.replace(location.origin, '')).filter(s => !s.startsWith('/Jellyrrrom/ui/'))"))
        covers = wait_for(m, "return [...document.querySelectorAll('.art.has-cover')].map(a => a.parentElement.querySelector('.card-title').textContent)", 8) or []
        print("   Kacheln mit Cover:", covers)
        m.shot(os.path.join(out, "1-liste.png"))
        ok &= bool(cards)

        # 3) Spielseite
        # Optional ein bestimmtes Spiel wählen (Teil des Titels als viertes Argument), sonst das erste.
        want = sys.argv[4] if len(sys.argv) > 4 else ""
        href = m.js("const c=[...document.querySelectorAll('.card')].find(c => c.querySelector('.card-title').textContent.includes(arguments[0])); return c ? c.href : null", want)
        if not href:
            raise RuntimeError("Kein Spiel mit '%s' im Titel gefunden" % want)
        m.cmd("WebDriver:Navigate", url=href)
        log = "return (window.__jellyrrrom || {log: []}).log"
        wait_for(m, log + ".some(l => l.startsWith('Bereit') || l.startsWith('Fehler') || l.startsWith('Emulator meldet'))", 90)
        print("3) Verlauf nach dem Laden:", m.js(log))
        print("   Titel:", m.js("return document.getElementById('title').textContent"))
        frame = m.js("const f=document.querySelector('iframe'); if(!f) return null; const r=f.getBoundingClientRect(); return {x:r.x,y:r.y,w:r.width,h:r.height,sandbox:f.getAttribute('sandbox')}")
        print("   Rahmen:", frame)
        # Der Rahmen darf von außen nicht einsehbar sein (leere Herkunft).
        print("   Rahmen von außen lesbar:", m.js("try { return !!document.querySelector('iframe').contentWindow.document } catch (e) { return false }"))
        # Im Rahmen selbst nachsehen: Was darf der Emulator, was nicht?
        if frame:
            probe = '''
                return (async () => {
                    const policy = document.featurePolicy;
                    const allowed = f => policy ? policy.allowsFeature(f) : null;
                    let storage; try { storage = typeof localStorage } catch (e) { storage = 'gesperrt' }
                    const wake = !navigator.wakeLock ? 'nicht vorhanden'
                        : await navigator.wakeLock.request('screen').then(l => { l.release(); return 'erlaubt' }, e => e.name + ': ' + e.message);
                    return { herkunft: origin, sichererKontext: isSecureContext, speicher: storage,
                             gamepadApi: typeof navigator.getGamepads, gamepadErlaubt: allowed('gamepad'),
                             wachhaltungErlaubt: allowed('screen-wake-lock'), wachhaltungAnfrage: wake };
                })();
            '''
            m.cmd("WebDriver:SwitchToFrame", id=0)
            inside = m.js(probe)
            m.cmd("WebDriver:SwitchToParentFrame")
            print("   im Rahmen:", inside)
            ok &= inside["herkunft"] == "null" and inside["gamepadApi"] == "function"
            ok &= inside["wachhaltungErlaubt"] is not False and inside["gamepadErlaubt"] is not False

            # Gegenprobe: ein zweiter Rahmen ohne die Erlaubnisse muss beides verweigert bekommen,
            # sonst sagt die Prüfung oben nichts aus.
            m.js('''
                const f = document.createElement('iframe');
                f.id = 'gegenprobe'; f.setAttribute('sandbox', 'allow-scripts'); f.src = 'emu.html';
                document.body.append(f);
                return new Promise(r => f.addEventListener('load', () => r(true)));
            ''')
            m.cmd("WebDriver:SwitchToFrame", id=1)
            bare = m.js(probe)
            m.cmd("WebDriver:SwitchToParentFrame")
            m.js("document.getElementById('gegenprobe').remove()")
            print("   Gegenprobe ohne Erlaubnis:", {k: bare[k] for k in ("gamepadErlaubt", "wachhaltungErlaubt", "wachhaltungAnfrage")})
        time.sleep(2)
        m.shot(os.path.join(out, "2-bereit.png"))

        # 4) Start-Knopf des Emulators anklicken
        if frame:
            # Der Knopf "Start Game" sitzt unten in der Mitte des Rahmens.
            m.click(frame["x"] + frame["w"] / 2, frame["y"] + frame["h"] - 42)
            started = wait_for(m, log + ".some(l => l === 'Spiel läuft' || l.startsWith('Konsole: Failed to start game'))", 90)
            started = bool(m.js(log + ".includes('Spiel läuft')"))
            time.sleep(6)
            m.shot(os.path.join(out, "3-spiel.png"))
            # Welche Datei hat der Emulator als Spiel genommen (wichtig bei Archiven mit Beigaben)?
            m.cmd("WebDriver:SwitchToFrame", id=0)
            chosen = m.js("const e = window.EJS_emulator || (window.wrappedJSObject || {}).EJS_emulator; return e ? e.fileName : null")
            m.cmd("WebDriver:SwitchToParentFrame")
            print("   vom Emulator gewählte Spieldatei:", chosen)
            if len(sys.argv) > 5:
                ok &= chosen == sys.argv[5]
            if started:
                print("4) Spiel gestartet: ja")
            elif not webgl:
                # Ohne WebGL kann kein Emulator-Kern ein Bild aufbauen; das liegt am Test-Browser.
                core_ran = bool(m.js(log + ".some(l => l.includes('webgl_destroy_context') || l.includes('wasm-function'))"))
                print("4) Spielstart ÜBERSPRUNGEN: Test-Browser ohne WebGL. Kern geladen und bis zum Bildaufbau gelaufen:", core_ran)
                print("   Hinweis auf der Seite:", m.js("return document.getElementById('status').textContent"))
                ok &= core_ran
            else:
                print("4) Spiel gestartet: NEIN")
                print("   Verlauf:", m.js(log))
                ok = False
        else:
            ok = False
    finally:
        try:
            m.cmd("Marionette:Quit")
        except Exception:
            pass
        try:
            firefox.wait(timeout=10)
        except Exception:
            firefox.kill()
        shutil.rmtree(profile, ignore_errors=True)
    print("ERGEBNIS:", "bestanden" if ok else "NICHT bestanden")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
