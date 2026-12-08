// StreamDESK: German texts of the page navigation (widgets/streamdesk-pagenav.js). A classic script like
// streamdesk-de.js: the settings page loads it after that file (the widget catalog), the widget imports it.
(() => {
  const I = window.PhoneBoxI18n;
  if (!I) return;
  const fix = (dict, entries) => { if (dict) Object.assign(dict, entries); };
  fix(I.CATALOG && I.CATALOG.de, {
    'Page navigation': 'Seiten-Navigation',
    'Turns the pages without swiping: two large arrows with the page you are on between them, and a labelled button per page to jump there. Made for the Pult in the L, where it turns the upper half.':
      'Blättert ohne Wischen: zwei große Pfeile mit der aktuellen Seite dazwischen und darunter ein beschrifteter Knopf je Seite zum direkten Springen. Gedacht fürs Pult im L-Modus, dort blättert es die obere Hälfte.',
    'Arrows (previous / next)': 'Pfeile (zurück / weiter)',
    'Buttons for the pages': 'Knöpfe für die Seiten',
    'Pages (none ticked = all)': 'Seiten (keine angehakt = alle)',
    'After the last page, start again at the first': 'Nach der letzten Seite wieder bei der ersten anfangen',
    'Minecraft server (small)': 'Minecraft-Server (klein)',
    'The Minecraft server in a small tile: online or not, how many are playing and who. Set up in Settings › General › Minecraft.':
      'Der Minecraft-Server als kleine Kachel: läuft er, wie viele spielen und wer. Einrichten unter Einstellungen › Allgemein › Minecraft.',
  });
  fix(I.PANEL && I.PANEL.de, {
    'Previous page': 'Vorige Seite',
    'Next page': 'Nächste Seite',
  });
})();
