'use strict';

/*
 * Läuft im abgeschotteten Rahmen. Diese Seite hat keine Herkunft, also keinen
 * Zugriff auf die Jellyfin-Anmeldung, auf Cookies oder auf den Browser-Speicher.
 * Sie bekommt ROM und Spielstand von der Spielseite gereicht, lädt EmulatorJS
 * und meldet Spielstände zum Sichern zurück.
 */
(() => {
  const host = window.parent;
  if (host === window) {
    document.body.textContent = 'Diese Seite wird nur von der Spielseite von Jellyrrrom verwendet.';
    return;
  }

  const post = (data, transfer) => host.postMessage(data, '*', transfer || []);
  const report = text => post({ type: 'error', text: String(text) });

  // Warnungen und Fehler des Emulators landen sonst nur in der Browser-Konsole des Rahmens.
  for (const level of ['warn', 'error']) {
    const original = console[level].bind(console);
    console[level] = (...args) => {
      original(...args);
      try {
        const text = args.map(a => (a && a.stack) || (a && a.message) || String(a)).join(' ');
        post({ type: 'console', text: text.slice(0, 600) });
      } catch { /* Meldung nicht darstellbar */ }
    };
  }

  window.addEventListener('error', e => report(e.message || 'Unbekannter Fehler'));
  window.addEventListener('unhandledrejection', e => report(e.reason && e.reason.message ? e.reason.message : e.reason));

  // Ohne Herkunft wirft schon der Zugriff auf den Browser-Speicher einen Fehler.
  // EmulatorJS fragt nur ab, ob es ihn gibt – also gibt es ihn hier nicht.
  for (const name of ['localStorage', 'sessionStorage', 'indexedDB']) {
    try {
      Object.defineProperty(window, name, { value: undefined, configurable: true });
    } catch (error) {
      report('Speicher-Abschirmung für ' + name + ' fehlgeschlagen: ' + error.message);
    }
  }

  // So oft wird nachgesehen, ob das Spiel seinen Spielstand geändert hat.
  const SAVE_CHECK_MS = 10000;

  let started = false;
  let pendingSave = null;
  let baseline = null;

  const manager = () => window.EJS_emulator && window.EJS_emulator.gameManager;

  const sameBytes = (a, b) => {
    if (!a || !b || a.length !== b.length) return false;
    for (let i = 0; i < a.length; i++) if (a[i] !== b[i]) return false;
    return true;
  };

  /** Legt den Spielstand des Moduls ins Dateisystem des Emulators und lässt ihn einlesen. */
  function writeSave(bytes) {
    const gm = manager();
    const path = gm.getSaveFilePath();
    const parts = path.split('/');
    let dir = '';
    for (let i = 0; i < parts.length - 1; i++) {
      if (!parts[i]) continue;
      dir += '/' + parts[i];
      if (!gm.FS.analyzePath(dir).exists) gm.FS.mkdir(dir);
    }
    if (gm.FS.analyzePath(path).exists) gm.FS.unlink(path);
    gm.FS.writeFile(path, bytes);
    gm.loadSaveFiles();
  }

  function readSave() {
    try {
      const file = manager().getSaveFile();
      return file && file.length ? file : null;
    } catch {
      return null;
    }
  }

  function sendSave(bytes, manual) {
    const copy = bytes.slice();
    baseline = copy;
    const out = copy.slice().buffer;
    post({ type: 'save', data: out, manual }, [out]);
  }

  function onStart() {
    started = true;
    post({ type: 'started' });

    if (pendingSave) {
      try {
        writeSave(new Uint8Array(pendingSave));
        // Viele Spiele lesen den Spielstand nur beim Einschalten: einmal neu starten.
        manager().restart();
      } catch (error) {
        report('Spielstand konnte nicht eingespielt werden: ' + error.message);
      }
      pendingSave = null;
    }

    // Ausgangsstand merken; gesichert wird nur, was sich danach ändert.
    setTimeout(() => { baseline = readSave(); }, 3000);
    setInterval(() => {
      const now = readSave();
      if (now && !sameBytes(now, baseline)) sendSave(now, false);
    }, SAVE_CHECK_MS);
  }

  function init(m) {
    pendingSave = m.save || null;

    window.EJS_player = '#game';
    window.EJS_core = m.core;
    window.EJS_gameName = m.gameName;
    window.EJS_gameUrl = new File([m.rom], m.fileName);
    window.EJS_pathtodata = m.dataUrl;
    window.EJS_startOnLoaded = false;
    window.EJS_disableDatabases = true;
    window.EJS_disableLocalStorage = true;
    window.EJS_Buttons = { netplay: false, cacheManager: false };
    window.EJS_color = '#00a4dc';
    window.EJS_backgroundColor = '#101010';

    window.EJS_ready = () => post({ type: 'status', text: 'Bereit – unten auf „Start Game“ klicken' });
    window.EJS_onGameStart = onStart;

    // Die Speicher-Knöpfe des Emulators sichern auf dem Jellyfin-Server statt als Download.
    window.EJS_onSaveState = e => {
      const out = e.state.slice().buffer;
      post({ type: 'state', data: out }, [out]);
    };
    window.EJS_onLoadState = () => post({ type: 'wantState' });
    window.EJS_onSaveSave = e => {
      if (e.save && e.save.length) sendSave(e.save, true);
      else post({ type: 'status', text: 'Dieses Spiel hat keinen eigenen Spielstand' });
    };
    window.EJS_onLoadSave = () => post({ type: 'wantSave' });

    const loader = document.createElement('script');
    loader.src = m.dataUrl + 'loader.js';
    loader.addEventListener('error', () => report('EmulatorJS konnte nicht geladen werden (' + m.dataUrl + ').'));
    document.body.append(loader);
    post({ type: 'status', text: 'Emulator wird geladen' });
  }

  let initialised = false;
  window.addEventListener('message', event => {
    if (event.source !== host || !event.data) return;
    const m = event.data;
    try {
      if (m.type === 'init' && !initialised) {
        initialised = true;
        init(m);
      } else if (m.type === 'loadState' && started) {
        manager().loadState(new Uint8Array(m.data));
      } else if (m.type === 'loadSave' && started) {
        writeSave(new Uint8Array(m.data));
        baseline = new Uint8Array(m.data);
      }
    } catch (error) {
      report(error.message);
    }
  });

  post({ type: 'ready' });
})();
