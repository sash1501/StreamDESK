// StreamDESK: German texts of the control tower (Agenten-Leitstand). A classic script like streamdesk-de.js: the
// settings page loads it after that file (the widget catalog), and widgets/leitstand.js imports it for the panel.
// Keys are the English texts (CATALOG for the editor, PANEL for tp() in the panel); the user is addressed with "du".
(() => {
  const I = window.PhoneBoxI18n;
  if (!I) return;
  const fix = (dict, entries) => { if (dict) Object.assign(dict, entries); };
  fix(I.CATALOG && I.CATALOG.de, {
    'Agent control tower': 'Agenten-Leitstand',
    'All running Claude Code sessions as tiles: which one works, which one waits for you, which one is done. While one waits, the screen edge glows orange.':
      'Alle laufenden Claude-Code-Sitzungen als Kacheln: welche arbeitet, welche auf dich wartet und welche fertig ist. Solange eine wartet, leuchtet der Bildschirmrand orange.',
    'Soft chime when a session is done': 'Leiser Gong, wenn eine Sitzung fertig ist',
  });
  fix(I.PANEL && I.PANEL.de, {
    'Agent control tower': 'Agenten-Leitstand',
    'No Claude session running': 'Keine Claude-Sitzung aktiv',
    'working': 'arbeitet',
    'waiting for you': 'wartet auf dich',
    'done': 'fertig',
    'ready': 'bereit',
    'for {d}': 'seit {d}',
    'just now': 'gerade eben',
    'Editing {x}': 'bearbeitet {x}',
    'Writing {x}': 'schreibt {x}',
    'Reading {x}': 'liest {x}',
    'Running: {x}': 'führt aus: {x}',
    'Running a command': 'führt einen Befehl aus',
    'Searching: {x}': 'sucht: {x}',
    'Searching the web: {x}': 'sucht im Netz: {x}',
    'Fetching {x}': 'ruft {x} ab',
    'Delegating: {x}': 'beauftragt einen Helfer: {x}',
    'Planning the next steps': 'plant die nächsten Schritte',
    'Using {x}': 'nutzt {x}',
    'Thinking…': 'denkt nach…',
    'Last: {x}': 'zuletzt: {x}',
    'Needs your OK: {x}': 'braucht dein OK: {x}',
    'Has a question for you': 'hat eine Frage an dich',
    'Answer at the Mac': 'Antworte am Mac',
    'This session waits for your answer at the Mac.': 'Diese Sitzung wartet auf deine Antwort am Mac.',
    '{n} waiting for you': '{n} wartet auf dich',
    '{n} done': '{n} fertig',
    // the approval titles the agent sends (ClaudeHook.ToolTitle), for the waiting line of a tile
    'Run a command': 'Befehl ausführen',
    'Edit a file': 'Datei bearbeiten',
    'Write a file': 'Datei schreiben',
    'Edit a notebook': 'Notebook bearbeiten',
    'Fetch a web page': 'Webseite abrufen',
    'Search the web': 'Im Netz suchen',
    'Read a file': 'Datei lesen',
    'Claude has a question': 'Claude hat eine Frage',
  });
})();
