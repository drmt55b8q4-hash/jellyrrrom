'use strict';

/*
 * Spielseite. Sie holt ROM und Spielstände mit der Jellyfin-Anmeldung und
 * reicht nur die reinen Daten an den Emulator weiter. Der Emulator selbst
 * läuft in einem abgeschotteten Rahmen (emu.html) ohne Zugriff auf Jellyfin.
 */
(() => {
  const title = document.getElementById('title');
  const status = document.getElementById('status');
  const message = document.getElementById('message');
  const holder = document.getElementById('holder');
  const fullscreen = document.getElementById('fullscreen');
  const saved = document.getElementById('saved');

  const id = new URLSearchParams(location.search).get('id') || '';
  const dataPath = '/Games/' + id + '/Data/';
  let frame = null;
  let statusTimer = 0;

  // Für automatische Tests und zur Fehlersuche: der Verlauf der Ereignisse.
  const log = [];
  window.__jellyrrrom = { log };

  function note(text, sticky, ms) {
    log.push(text);
    status.textContent = text;
    clearTimeout(statusTimer);
    if (!sticky) statusTimer = setTimeout(() => { status.textContent = ''; }, ms || 4000);
  }

  /** Bleibt stehen: So sieht man jederzeit, wann zuletzt auf dem Server gesichert wurde. */
  function markSaved(what) {
    const time = new Date().toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
    saved.textContent = '✓ ' + what + ' gesichert ' + time;
    saved.title = 'Zuletzt auf dem Jellyfin-Server gesichert um ' + time + ' Uhr';
    saved.hidden = false;
  }

  function fail(error) {
    log.push('Fehler: ' + (error && error.message ? error.message : error));
    holder.hidden = true;
    fullscreen.hidden = true;
    SR.showProblem(message, error);
  }

  async function download(path, onProgress) {
    const response = await SR.request(path);
    if (response.status === 404) return null;
    if (!response.ok) throw new Error('Der Server antwortet mit Fehler ' + response.status + '.');

    const total = Number(response.headers.get('Content-Length')) || 0;
    if (!response.body || !onProgress) return response.arrayBuffer();

    const reader = response.body.getReader();
    const parts = [];
    let received = 0;
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      parts.push(value);
      received += value.length;
      onProgress(received, total);
    }

    const all = new Uint8Array(received);
    let offset = 0;
    for (const part of parts) {
      all.set(part, offset);
      offset += part.length;
    }
    return all.buffer;
  }

  async function upload(kind, buffer) {
    const response = await SR.request(dataPath + kind, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/octet-stream' },
      body: buffer
    });
    if (response.status === 413) throw new Error('Der Spielstand ist zu groß für den Server.');
    if (!response.ok) throw new Error('Speichern fehlgeschlagen (Fehler ' + response.status + ').');
  }

  function send(data, transfer) {
    // Der Rahmen hat keine eigene Herkunft, deshalb '*'; es gehen nur Spieldaten hinein.
    frame.contentWindow.postMessage(data, '*', transfer || []);
  }

  async function onFrameMessage(event) {
    if (!frame || event.source !== frame.contentWindow || !event.data) return;
    const m = event.data;

    try {
      switch (m.type) {
        case 'status':
          note(String(m.text).slice(0, 200), true);
          break;
        case 'started':
          log.push('Spiel läuft');
          note('Spielstände werden automatisch gesichert – nach dem Speichern im Spiel auf das ✓ warten', false, 9000);
          break;
        case 'console':
          log.push('Konsole: ' + String(m.text).slice(0, 600));
          if (String(m.text).startsWith('Failed to start game')) {
            note('Spielstart fehlgeschlagen – der Browser braucht dafür WebGL (Hardware-Beschleunigung)', true);
          }
          break;
        case 'error':
          note('Emulator meldet: ' + String(m.text).slice(0, 300), true);
          break;
        case 'state':
          await upload('state', m.data);
          markSaved('Schnellspeicher');
          note('Schnellspeicher auf dem Server gesichert');
          break;
        case 'save':
          await upload('save', m.data);
          markSaved('Spielstand');
          note('Spielstand auf dem Server gesichert');
          if (!m.manual) log.push('Spielstand automatisch gesichert');
          break;
        case 'wantState': {
          const data = await download(dataPath + 'state');
          if (!data) { note('Auf dem Server liegt kein Schnellspeicher'); break; }
          send({ type: 'loadState', data }, [data]);
          note('Schnellspeicher geladen');
          break;
        }
        case 'wantSave': {
          const data = await download(dataPath + 'save');
          if (!data) { note('Auf dem Server liegt kein Spielstand'); break; }
          send({ type: 'loadSave', data }, [data]);
          note('Spielstand geladen');
          break;
        }
      }
    } catch (error) {
      if (error instanceof SR.AuthError) note('Anmeldung abgelaufen – bitte in Jellyfin neu anmelden', true);
      else note(error.message || String(error), true);
    }
  }

  async function start() {
    if (!/^[0-9a-f]{16}$/.test(id)) throw new Error('Dieses Spiel gibt es nicht.');

    const [info, game] = await Promise.all([SR.json('/Info'), SR.json('/Games/' + id)]);
    title.textContent = game.title;
    document.title = game.title + ' – Jellyrrrom';
    if (!info.emulatorDataUrl) throw new Error('In den Plugin-Einstellungen fehlt eine gültige https-Adresse für EmulatorJS.');

    const rom = await download('/Games/' + id + '/Rom', (received, total) => {
      message.textContent = total
        ? 'Spiel wird geladen … ' + Math.round(received / total * 100) + ' %'
        : 'Spiel wird geladen … ' + SR.formatSize(received);
    });
    if (!rom) throw new Error('Die Spieldatei wurde auf dem Server nicht gefunden.');
    const save = await download(dataPath + 'save');

    frame = document.createElement('iframe');
    frame.className = 'frame';
    frame.title = game.title;
    // Kein "allow-same-origin": der Emulator bekommt eine leere Herkunft.
    frame.setAttribute('sandbox', 'allow-scripts allow-pointer-lock');
    frame.setAttribute('allow', 'fullscreen *; gamepad *; autoplay *; screen-wake-lock *');
    frame.setAttribute('allowfullscreen', '');

    window.addEventListener('message', event => {
      if (frame && event.source === frame.contentWindow && event.data && event.data.type === 'ready') {
        const transfer = save ? [rom, save] : [rom];
        send({
          type: 'init',
          core: game.core,
          dataUrl: info.emulatorDataUrl,
          fileName: game.fileName,
          gameName: game.title,
          rom,
          save
        }, transfer);
        log.push('Spieldaten an den Emulator übergeben');
      } else {
        onFrameMessage(event);
      }
    });

    frame.src = 'emu.html';
    holder.append(frame);
    message.hidden = true;
    holder.hidden = false;
    fullscreen.hidden = !document.fullscreenEnabled;
    note('Emulator wird geladen', true);
  }

  fullscreen.addEventListener('click', () => {
    if (document.fullscreenElement) document.exitFullscreen();
    else holder.requestFullscreen().catch(() => note('Vollbild ist hier nicht möglich'));
  });

  start().catch(fail);
})();
