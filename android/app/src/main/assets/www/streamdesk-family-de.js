// StreamDESK: German texts of the FamilyDESK widgets (widgets/family.js). A classic script like streamdesk-de.js: the
// settings page loads it after that file (the widget catalog), and the widgets import it for the panel.
(() => {
  const I = window.PhoneBoxI18n;
  if (!I) return;
  const fix = (dict, entries) => { if (dict) Object.assign(dict, entries); };
  fix(I.CATALOG && I.CATALOG.de, {
    'Family (FamilyDESK)': 'Familie (FamilyDESK)',
    'From FamilyDESK: who finishes school when (the next school day once everyone is done), the shopping list, the next countdown, holidays and open family tasks. Set up in Settings › General › FamilyDESK.':
      'Aus FamilyDESK: wer wann Schluss hat (abends schon der nächste Schultag), Einkaufsliste, nächster Countdown, Ferien und offene Familienaufgaben. Einrichten unter Einstellungen › Allgemein › FamilyDESK.',
    'School day (FamilyDESK)': 'Schultag (FamilyDESK)',
    'One person\'s school day from FamilyDESK (normally your own): the lesson now with a countdown to the bell, the next one, the day as a strip, the next school day in the evening, the next holidays.':
      'Ein Schultag aus FamilyDESK (normalerweise deiner): die Stunde jetzt mit Countdown bis zum Klingeln, die nächste, der Tag als Leiste, abends der nächste Schultag und die nächsten Ferien.',
    'Title (empty = default)': 'Titel (leer = Standard)',
    'Show teachers too': 'Lehrkräfte mit anzeigen',
    'Shopping list': 'Einkaufsliste',
    'Next countdown': 'Nächster Countdown',
    'Holidays': 'Ferien',
    'Open family tasks': 'Offene Familienaufgaben',
    'Family garden (minutes this week)': 'Familiengarten (Minuten dieser Woche)',
    'Person (empty = the first teacher)': 'Person (leer = die erste Lehrkraft)',
  });
  fix(I.PANEL && I.PANEL.de, {
    'Loading…': 'Lädt …',
    'No data yet': 'Noch keine Daten',
    'No FamilyDESK widget on an enabled page': 'Keine FamilyDESK-Kachel auf einer aktiven Seite',
    'Set up FamilyDESK in Settings › General': 'Richte FamilyDESK unter Einstellungen › Allgemein ein',
    'FamilyDESK did not answer': 'FamilyDESK antwortet nicht',
    'FamilyDESK refused the token': 'FamilyDESK lehnt das Token ab',
    'FamilyDESK has no panel token set up yet': 'In FamilyDESK ist noch kein Panel-Token eingerichtet',
    'FamilyDESK has no panel endpoint yet': 'FamilyDESK hat den Panel-Zugang noch nicht',
    'FamilyDESK sent no usable answer': 'FamilyDESK schickt keine brauchbare Antwort',
  });
})();
