'use strict';

/*
 * Gemeinsame Hilfen für die Jellyrrrom-Seiten.
 * Die Anmeldung wird vom Jellyfin-Web-Client übernommen: Er legt sie im
 * Browser-Speicher dieser Adresse ab, und nur von dort wird sie gelesen.
 */
const SR = (() => {
  // Die Seiten liegen unter …/Jellyrrrom/ui/, die Daten eine Ebene darüber.
  const api = new URL('../', location.href).pathname.replace(/\/$/, '');
  const jellyfinWeb = new URL('../../web/', location.href).pathname;

  class AuthError extends Error {
    constructor() {
      super('Nicht angemeldet');
      this.name = 'AuthError';
    }
  }

  function credentials() {
    try {
      const stored = JSON.parse(localStorage.getItem('jellyfin_credentials') || '{}');
      const servers = (stored.Servers || []).filter(s => s && s.AccessToken);
      servers.sort((a, b) => (b.DateLastAccessed || 0) - (a.DateLastAccessed || 0));
      return servers[0] || null;
    } catch {
      return null;
    }
  }

  async function request(path, options = {}) {
    const login = credentials();
    if (!login) {
      throw new AuthError();
    }

    const response = await fetch(api + path, {
      ...options,
      // Nur das Token: so bleibt der Geräte-Eintrag der Jellyfin-Sitzung unverändert.
      headers: { ...(options.headers || {}), Authorization: 'MediaBrowser Token="' + login.AccessToken + '"' },
      credentials: 'omit',
      cache: options.cache || 'no-store'
    });

    if (response.status === 401 || response.status === 403) {
      throw new AuthError();
    }

    return response;
  }

  async function json(path) {
    const response = await request(path);
    if (!response.ok) {
      throw new Error('Der Server antwortet mit Fehler ' + response.status + '.');
    }

    return response.json();
  }

  function formatSize(bytes) {
    if (bytes >= 1024 * 1024 * 1024) return (bytes / 1024 / 1024 / 1024).toFixed(1).replace('.', ',') + ' GB';
    if (bytes >= 1024 * 1024) return (bytes / 1024 / 1024).toFixed(1).replace('.', ',') + ' MB';
    return Math.max(1, Math.round(bytes / 1024)) + ' KB';
  }

  /** Zeigt eine Meldung; bei fehlender Anmeldung mit Verweis auf Jellyfin. */
  function showProblem(element, error) {
    element.hidden = false;
    element.textContent = '';
    if (error instanceof AuthError) {
      element.append('Du bist in Jellyfin nicht angemeldet. ');
      const link = document.createElement('a');
      link.href = jellyfinWeb;
      link.textContent = 'Jetzt in Jellyfin anmelden';
      element.append(link, ' und danach diese Seite neu laden.');
    } else {
      element.textContent = error && error.message ? error.message : String(error);
    }
  }

  return { api, jellyfinWeb, AuthError, credentials, request, json, formatSize, showProblem };
})();
