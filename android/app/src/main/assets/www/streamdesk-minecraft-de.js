// StreamDESK: German texts of the Minecraft widget (widgets/minecraft.js). A classic script like streamdesk-de.js: the
// settings page loads it after that file (the widget catalog), and the widget imports it for the panel.
(() => {
  const I = window.PhoneBoxI18n;
  if (!I) return;
  const fix = (dict, entries) => { if (dict) Object.assign(dict, entries); };
  fix(I.CATALOG && I.CATALOG.de, {
    'Minecraft server': 'Minecraft-Server',
    'Your Minecraft server: online or not, who is playing and where, today\'s play time and the player count over the day. With RCON also TPS and the time of day. Quiet: a join shows a short note, late in the evening a corner badge says who is still playing. Set up in Settings › General › Minecraft.':
      'Dein Minecraft-Server: läuft er, wer spielt gerade und wo, die Spielzeit von heute und die Spielerzahl über den Tag. Mit RCON auch TPS und Tageszeit in der Welt. Leise: Kommt jemand dazu, erscheint ein kurzer Hinweis, und spätabends zeigt ein Abzeichen in der Ecke, wer noch spielt. Einrichten unter Einstellungen › Allgemein › Minecraft.',
    'Title (empty = the server\'s message)': 'Titel (leer = Servernachricht)',
    'Short note when someone joins (no sound)': 'Kurzer Hinweis, wenn jemand dazukommt (ohne Ton)',
    'From this hour, show who is playing in a corner of every page (0 = never)': 'Ab dieser Uhrzeit in der Ecke jeder Seite zeigen, wer spielt (0 = nie)',
    'Player count over the day': 'Spielerzahl über den Tag',
    'Hours in the curve': 'Stunden in der Kurve',
    'Player heads from mc-heads.net (sends the names there)': 'Spielerköpfe von mc-heads.net (schickt die Namen dorthin)',
  });
  fix(I.PANEL && I.PANEL.de, {
    'Loading…': 'Lädt …',
    'No data yet': 'Noch keine Daten',
    'offline': 'offline',
    // the agent's messages (StreamDeskMinecraft.cs)
    'No Minecraft widget on an enabled page': 'Kein Minecraft-Widget auf einer aktiven Seite',
    'Set up the Minecraft server in Settings › General': 'Richte den Minecraft-Server unter Einstellungen › Allgemein ein',
    'The server did not answer': 'Server antwortet nicht',
    'The server is not running': 'Server läuft nicht',
    'Unknown server address': 'Unbekannte Serveradresse',
    'The server cannot be reached': 'Server nicht erreichbar',
    'The server sent no usable answer': 'Keine brauchbare Antwort vom Server',
  });
})();
