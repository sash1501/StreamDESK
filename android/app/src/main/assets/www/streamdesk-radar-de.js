// StreamDESK: German texts of the DESK-Radar. A classic script like streamdesk-leitstand-de.js: the settings page loads
// it after streamdesk-de.js (the widget catalog), and widgets/streamdesk-radar.js imports it for the panel.
// Keys are the English texts (CATALOG for the editor, PANEL for tp() in the panel); the user is addressed with "du".
(() => {
  const I = window.PhoneBoxI18n;
  if (!I) return;
  const fix = (dict, entries) => { if (dict) Object.assign(dict, entries); };
  fix(I.CATALOG && I.CATALOG.de, {
    'DESK radar': 'DESK-Radar',
    'Your projects and web apps at a glance: which sites are down, which projects have commits not pushed or changes not committed. Everything in order is just a number. Only project names, numbers and host names reach the phone.':
      'Deine Projekte und Web-Apps auf einen Blick: welche Site nicht erreichbar ist, wo Commits nicht gepusht oder Änderungen nicht committet sind. Alles, was in Ordnung ist, steht nur als Zahl da. Ans Telefon gehen nur Projektnamen, Zahlen und Hostnamen.',
    'Sites to check over HTTPS (one per line: host/path, then the project after a space)':
      'Sites, die per HTTPS geprüft werden (eine pro Zeile: Host/Pfad, nach einem Leerzeichen das Projekt)',
    'Show the projects with commits today': 'Projekte mit Commits von heute zeigen',
    'List projects without a remote': 'Projekte ohne Remote auflisten',
  });
  fix(I.PANEL && I.PANEL.de, {
    'DESK radar': 'DESK-Radar',
    'The radar is checking your projects…': 'Das Radar prüft deine Projekte…',
    'The radar has no answer from the Mac': 'Das Radar bekommt keine Antwort vom Mac',
    'Git was not found on the Mac': 'Git wurde auf dem Mac nicht gefunden',
    'No Git projects found in “Programmierung”': 'Keine Git-Projekte in „Programmierung“ gefunden',
    'All clean': 'Alles sauber',
    '{n} project': '{n} Projekt',
    '{n} projects': '{n} Projekte',
    '{up}/{all} online': '{up}/{all} online',
    '{up}/{all} sites online': '{up}/{all} Sites online',
    'checking sites…': 'prüfe Sites…',
    '{n} site down': '{n} Site down',
    '{n} sites down': '{n} Sites down',
    '{n} project with open changes': '{n} Projekt mit offenen Änderungen',
    '{n} projects with open changes': '{n} Projekte mit offenen Änderungen',
    '{n} open': '{n} offen',
    '{n} not pushed': '{n} nicht gepusht',
    '{n} project clean': '{n} Projekt sauber',
    '{n} projects clean': '{n} Projekte sauber',
    'active today:': 'heute aktiv:',
    'checking…': 'prüft…',
    'as of {when}': 'Stand: {when}',
    // the tags of a row
    'Site down': 'Site down',
    'not pushed': 'nicht gepusht',
    'file': 'Datei',
    'files': 'Dateien',
    'no remote': 'kein Remote',
    'no upstream': 'kein Upstream',
    'detached': 'kein Branch',
    'not checked': 'nicht prüfbar',
    'now': 'jetzt',
    '{n} min': '{n} Min.',
    '{n} h': '{n} Std.',
    '{n} d': '{n} T.',
    '{n} wk': '{n} Wo.',
    '{n} mo': '{n} Mon.',
    // the details of an opened row
    '{host}: status {code}': '{host}: Status {code}',
    '{host}: {why}': '{host}: {why}',
    'no answer in time': 'keine Antwort in der Zeit',
    'host name not found': 'Hostname nicht gefunden',
    'certificate or TLS error': 'Zertifikats- oder TLS-Fehler',
    'connection refused': 'Verbindung abgelehnt',
    'no answer': 'keine Antwort',
    '{n} file with changes not committed': '{n} Datei mit nicht committeten Änderungen',
    '{n} files with changes not committed': '{n} Dateien mit nicht committeten Änderungen',
    '{n} commit not pushed': '{n} Commit nicht gepusht',
    '{n} commits not pushed': '{n} Commits nicht gepusht',
    'No upstream: {n} commit is on no remote': 'Kein Upstream: {n} Commit liegt auf keinem Remote',
    'No upstream: {n} commits are on no remote': 'Kein Upstream: {n} Commits liegen auf keinem Remote',
    'Upstream deleted: {n} commit is on no remote': 'Upstream gelöscht: {n} Commit liegt auf keinem Remote',
    'Upstream deleted: {n} commits are on no remote': 'Upstream gelöscht: {n} Commits liegen auf keinem Remote',
    'No branch checked out: {n} commit is on no remote': 'Kein Branch ausgecheckt: {n} Commit liegt auf keinem Remote',
    'No branch checked out: {n} commits are on no remote': 'Kein Branch ausgecheckt: {n} Commits liegen auf keinem Remote',
    'The branch has no upstream': 'Der Branch hat keinen Upstream',
    'No remote: everything is only on this Mac': 'Kein Remote: alles liegt nur auf diesem Mac',
    'Git did not answer in time': 'Git hat nicht rechtzeitig geantwortet',
    'Last commit {when}': 'Letzter Commit {when}',
    'No commit yet': 'Noch kein Commit',
  });
})();
