'use strict';

/* Spieleliste: lädt die Liste vom Server, filtert nach Konsole und Suchtext. */
(() => {
  const grid = document.getElementById('grid');
  const chips = document.getElementById('platforms');
  const message = document.getElementById('message');
  const count = document.getElementById('count');
  const search = document.getElementById('search');
  const refresh = document.getElementById('refresh');

  let games = [];
  let platform = '';
  const coverUrls = new Map();

  // Cover werden erst geholt, wenn die Kachel ins Bild kommt.
  const lazy = new IntersectionObserver(entries => {
    for (const entry of entries) {
      if (entry.isIntersecting) {
        lazy.unobserve(entry.target);
        loadCover(entry.target.querySelector('img'));
      }
    }
  }, { rootMargin: '300px' });

  async function loadCover(img) {
    const id = img.dataset.id;
    try {
      if (!coverUrls.has(id)) {
        // Cover darf der Browser eine Stunde behalten, damit der Server nicht jedes Mal die ZIP öffnet.
        const response = await SR.request('/Games/' + id + '/Cover', { cache: 'default' });
        if (!response.ok) return;
        coverUrls.set(id, URL.createObjectURL(await response.blob()));
      }
      img.src = coverUrls.get(id);
      img.hidden = false;
      img.parentElement.classList.add('has-cover');
    } catch {
      /* ohne Cover bleibt die Text-Kachel stehen */
    }
  }

  function card(game) {
    const link = document.createElement('a');
    link.className = 'card';
    link.href = 'play.html?id=' + encodeURIComponent(game.id);

    const art = document.createElement('div');
    art.className = 'art art-' + game.platform;
    const label = document.createElement('span');
    label.className = 'art-label';
    label.textContent = game.platformName;
    art.append(label);

    if (game.hasCover) {
      const img = document.createElement('img');
      img.alt = '';
      img.hidden = true;
      img.dataset.id = game.id;
      art.append(img);
      // Beobachtet wird die Kachel: Das Bild selbst ist bis zum Laden ausgeblendet
      // und würde deshalb nie als sichtbar gemeldet.
      lazy.observe(art);
    }

    const title = document.createElement('span');
    title.className = 'card-title';
    title.textContent = game.title;

    const meta = document.createElement('span');
    meta.className = 'card-meta';
    meta.textContent = [game.platformName, game.tags, SR.formatSize(game.size)].filter(Boolean).join(' · ');

    link.append(art, title, meta);
    return link;
  }

  function renderChips() {
    const counts = new Map();
    for (const g of games) {
      const entry = counts.get(g.platform) || { name: g.platformName, n: 0 };
      entry.n++;
      counts.set(g.platform, entry);
    }

    chips.textContent = '';
    if (counts.size < 2) return;

    const add = (key, text) => {
      const b = document.createElement('button');
      b.type = 'button';
      b.className = 'chip';
      b.textContent = text;
      b.setAttribute('aria-pressed', String(platform === key));
      b.addEventListener('click', () => {
        platform = key;
        renderChips();
        renderGrid();
      });
      chips.append(b);
    };

    add('', 'Alle (' + games.length + ')');
    for (const [key, entry] of counts) add(key, entry.name + ' (' + entry.n + ')');
  }

  function renderGrid() {
    const needle = search.value.trim().toLowerCase();
    const shown = games.filter(g =>
      (!platform || g.platform === platform) &&
      (!needle || g.title.toLowerCase().includes(needle) || g.fileName.toLowerCase().includes(needle)));

    grid.textContent = '';
    const fragment = document.createDocumentFragment();
    for (const g of shown) fragment.append(card(g));
    grid.append(fragment);

    count.hidden = games.length === 0;
    count.textContent = shown.length === games.length
      ? games.length + (games.length === 1 ? ' Spiel' : ' Spiele')
      : shown.length + ' von ' + games.length + ' Spielen';
  }

  /** Hinweise über der Liste: Fehler, leerer Ordner, übersprungene Ordner und Dateien. */
  function explain(data) {
    const lines = [];
    if (data.error) {
      lines.push(data.error);
    } else if (!games.length) {
      lines.push('Im ROM-Ordner wurden keine Spiele gefunden.');
      lines.push('Lege je Konsole einen Unterordner an, zum Beispiel „SNES“, „Game Boy“, „N64“ oder „Mega Drive“, und kopiere die ROM-Dateien hinein.');
    }
    if (data.looseFiles) {
      lines.push((data.looseFiles === 1 ? 'Eine Datei liegt' : data.looseFiles + ' Dateien liegen') +
        ' direkt im ROM-Ordner und ' + (data.looseFiles === 1 ? 'wird' : 'werden') +
        ' nicht angezeigt. Spiele gehören in den Unterordner ihrer Konsole.');
    }
    if (data.ignoredFolders && data.ignoredFolders.length) {
      lines.push('Nicht als Konsole erkannte Ordner: ' + data.ignoredFolders.join(', '));
    }

    message.textContent = '';
    message.hidden = lines.length === 0;
    for (const line of lines) {
      const p = document.createElement('span');
      p.className = 'message-line';
      p.textContent = line;
      message.append(p);
    }
  }

  async function load(force) {
    refresh.disabled = true;
    try {
      const data = await SR.json('/Games' + (force ? '?refresh=true' : ''));
      games = data.games || [];
      explain(data);
      if (platform && !games.some(g => g.platform === platform)) platform = '';
      renderChips();
      renderGrid();
    } catch (error) {
      grid.textContent = '';
      chips.textContent = '';
      count.hidden = true;
      SR.showProblem(message, error);
    } finally {
      refresh.disabled = false;
    }
  }

  search.addEventListener('input', renderGrid);
  refresh.addEventListener('click', () => load(true));
  load(false);
})();
