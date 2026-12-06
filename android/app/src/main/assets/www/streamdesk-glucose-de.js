// StreamDESK: German texts of the glucose widget (widgets/glucose.js). A classic script like streamdesk-de.js: the
// settings page loads it after that file (the widget catalog), and the widget imports it for the panel.
(() => {
  const I = window.PhoneBoxI18n;
  if (!I) return;
  const fix = (dict, entries) => { if (dict) Object.assign(dict, entries); };
  fix(I.CATALOG && I.CATALOG.de, {
    'Glucose (CGM)': 'Glukose (CGM)',
    'A CGM value from Home Assistant (Dexcom integration): large number, trend arrow and the last hours as a curve. Quiet on purpose: a low or high reading only tints the screen edge, and a small badge shows the value on every other page.':
      'Ein CGM-Wert aus Home Assistant (Dexcom-Integration): große Zahl, Trendpfeil und die letzten Stunden als Kurve. Bewusst leise: Bei Tief oder Hoch färbt sich nur der Bildschirmrand, und ein kleines Abzeichen zeigt den Wert auf allen anderen Seiten.',
    'Name (e.g. whose value it is)': 'Name (z. B. wessen Wert es ist)',
    'Home Assistant sensor (empty = find the Dexcom sensor)': 'Home-Assistant-Sensor (leer = Dexcom-Sensor automatisch finden)',
    'Hours in the curve': 'Stunden in der Kurve',
    'Low below (mg/dL)': 'Tief unter (mg/dL)',
    'Urgent low below (mg/dL)': 'Sehr tief unter (mg/dL)',
    'High above (mg/dL)': 'Hoch über (mg/dL)',
    'Tint the screen edge when low or high': 'Bildschirmrand bei Tief oder Hoch einfärben',
    'Show the value in a corner of every other page': 'Wert auf allen anderen Seiten in der Ecke zeigen',
    'Show example data (to try the layout)': 'Beispieldaten zeigen (zum Ausprobieren)',
  });
  fix(I.PANEL && I.PANEL.de, {
    'Glucose': 'Glukose',
    'Example': 'Beispiel',
    'EXAMPLE': 'BEISPIEL',
    'Loading…': 'Lädt …',
    'No reading yet': 'Noch kein Wert',
    'just now': 'gerade eben',
    '{m} min ago': 'vor {m} Min.',
    'no new reading for {m} min': 'seit {m} Min. kein neuer Wert',
    '{d} in 5 min': '{d} in 5 Min.',
    '{p} % in range': '{p} % im Zielbereich',
    'rising quickly': 'steigt schnell',
    'rising': 'steigt',
    'rising slightly': 'steigt leicht',
    'steady': 'gleichbleibend',
    'falling slightly': 'fällt leicht',
    'falling': 'fällt',
    'falling quickly': 'fällt schnell',
    // the agent's messages (StreamDeskGlucose.cs)
    'No glucose widget on an enabled page': 'Kein Glukose-Widget auf einer aktiven Seite',
    'Set up Home Assistant in Settings › General': 'Richte Home Assistant unter Einstellungen › Allgemein ein',
    'No Dexcom sensor in Home Assistant yet': 'Noch kein Dexcom-Sensor in Home Assistant',
    'Home Assistant does not know this entity': 'Home Assistant kennt diesen Sensor nicht',
    'Home Assistant did not answer': 'Home Assistant antwortet nicht',
  });
})();
