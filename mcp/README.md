# Claude benutzt das Fold: der StreamDESK-MCP-Server

Mit diesem kleinen MCP-Server kann Claude Code dein Fold selbst benutzen, statt dass nur der Mac etwas hinschickt. Claude kann dann:

- **dir etwas zeigen** („Claude zeigt“): eine Karte mit Titel, ein paar Zeilen und Werten, etwa ein Testergebnis oder eine Checkliste,
- **dich etwas fragen** („Claude fragt“): eine Frage mit 2 bis 6 großen Knöpfen. Du tippst auf dem Fold, und Claude arbeitet mit deiner Antwort weiter,
- **dir einen kurzen Hinweis schicken** (Toast mit Vibration),
- **eine Seite aufschlagen** (z. B. „Musik“ oder „Pult“),
- **eigene Seiten bauen**: nur Seiten, deren ID mit `claude-` beginnt. Deine anderen Seiten fasst Claude nicht an.

Der Server ist eine einzige Datei (`streamdesk-mcp.mjs`) ohne npm-Pakete. Er braucht Node 22 oder neuer und spricht mit dem PhoneBox-Agenten auf deinem Mac (`http://127.0.0.1:8765`).

## Voraussetzungen

1. Der **StreamDESK-Agent** läuft in einer Version, die die Endpunkte `/api/streamdesk/…` kennt. Ältere Agenten erkennt der Server: Claude bekommt dann den Hinweis, den Agenten neu zu installieren (`scripts/streamdesk-agent.sh`).
2. Die **StreamDESK-App** auf dem Fold ist neu genug für die Fragen und Karten (`scripts/streamdesk-install.sh`).
3. Node 22: `node --version`.

## Einrichten

Einmal im Terminal, mit dem absoluten Pfad zu dieser Datei:

```bash
claude mcp add --scope user streamdesk -- node /Users/sascha/Programmierung/SteamDESK/mcp/streamdesk-mcp.mjs
```

`--scope user` heißt: Der Server steht dir in allen Projekten zur Verfügung. Prüfen kannst du das mit `claude mcp list` oder in Claude Code mit `/mcp`. Entfernen: `claude mcp remove --scope user streamdesk`.

Optional über Umgebungsvariablen (`claude mcp add … -e NAME=wert …`):

| Variable | Bedeutung |
|---|---|
| `STREAMDESK_URL` | Adresse des Agenten, Standard `http://127.0.0.1:8765` |
| `STREAMDESK_TOKEN` | Webhook-Schlüssel des Agenten. Nur nötig, wenn der Agent auf einem anderen Rechner läuft; dann gehen nur Karten, Fragen, Hinweise und Seitenwechsel, keine eigenen Seiten. |

## Die Werkzeuge

| Werkzeug | Was es tut |
|---|---|
| `streamdesk_show` | Karte mit `title`, `body` (Zeilen, `- ` für Aufzählungen, `**fett**`, `` `code` ``), optional `items` (`[{label, value}]`) und `level` (`info`, `ok`, `warn`, `error`). Die Karte erscheint groß, bis du darauf tippst, und bleibt im Widget „Claude shows“. |
| `streamdesk_ask` | Frage mit `options` (2 bis 6), optional `detail` und `timeout_sec` (Standard 180, höchstens 900). Gibt den Text der gewählten Antwort zurück, sonst „Keine Antwort innerhalb von N s“. |
| `streamdesk_notify` | Kurzer Hinweis mit `text` und optional `title`. |
| `streamdesk_goto` | Springt sofort zu einer Seite, per ID oder Titel. |
| `streamdesk_pages` | Listet deine Seiten; mit `widget_types: true` auch alle Widget-Typen mit Größe und Optionen. |
| `streamdesk_put_page` | Legt eine Seite `claude-…` an oder ersetzt sie. Raster 12 × 6, Widgets mit `type`, `x`, `y`, `w`, `h`, optional `options`; Überlappungen und unbekannte Typen werden abgelehnt. |

## So sieht es auf dem Fold aus

- **Fragen** erscheinen als Karte mit „Claude fragt“, dem Projekt, einem Countdown und großen Knöpfen. Im L-Modus liegen sie in der **unteren Hälfte** (wie die Freigaben), auf dem Außendisplay passen sie in die schmale Leiste. Mit **„Später“** schiebst du eine Frage beiseite; sie bleibt offen und steht im Widget „Claude shows“ mit dem Knopf „Antworten“. Mehrere Fragen stehen in einer Schlange. Das Fold vibriert, wenn eine Frage kommt.
- **Karten** erscheinen im L-Modus in der **oberen Hälfte** (zum Lesen); ein Tipp schließt sie. Nach zwei Minuten verschwinden sie von selbst, im Widget bleiben die letzten zehn.
- **Freigaben** von Claude Code (Erlauben/Ablehnen) liegen immer über einer Frage.
- Das **Widget „Claude shows“** (Typ `claude-cards`) findest du im Editor unter „AI & code“. Es zeigt die offenen Fragen und die neuesten Karten.

## Beispiele für Prompts

- „Lass die Tests laufen und zeig mir das Ergebnis auf dem Fold.“
- „Frag mich auf dem Fold, ob du Variante A oder B nehmen sollst, und mach dann weiter.“
- „Wenn der Build fertig ist, schick mir einen Hinweis aufs Fold.“
- „Mach mir eine Seite fürs Volleyball-Turnier am Samstag: Uhr, Countdown bis 10 Uhr, Wetter und eine Notiz mit der Mannschaftsaufstellung.“
- „Zeig auf dem Fold eine Checkliste mit den offenen Punkten aus diesem PR.“
- „Spring auf dem Fold zur Seite Musik.“

## Wie es funktioniert

```
Claude Code ──stdio (MCP, JSON-RPC)──► streamdesk-mcp.mjs ──HTTP──► PhoneBox-Agent (127.0.0.1:8765)
                                                                    │  /api/streamdesk/card, /api/streamdesk/ask …
                                                                    ▼  Live-Ereignis (wie Freigaben)
                                                              Fold: streamdesk-ask.js
```

- Der Server schickt dieselben Fetch-Metadata-Kopfzeilen wie die Einstellungsseite (`Sec-Fetch-Site: same-origin` usw.). Damit lässt ihn das lokale Tor des Agenten durch, und er bekommt die vollständigen Einstellungen, sodass beim Speichern einer Seite keine Geheimnisse verloren gehen.
- Eine Frage wartet per Long-Poll (`GET /api/streamdesk/ask/{id}?wait=50`), bis du antwortest oder die Zeit abläuft. Bricht Claude Code den Aufruf ab, verschwindet die Frage auch vom Fold.
- Eigene Seiten speichert der Server mit `X-Config-Version`: Hat sich die Konfiguration inzwischen geändert, liest er sie neu und versucht es noch einmal, statt deine Änderungen zu überschreiben.
- Ausgaben auf stderr, stdout gehört allein dem Protokoll.

## Testen

```bash
node mcp/test-mcp.mjs
```

Der Test startet einen kleinen Schein-Agenten auf einem freien Port und spricht MCP mit dem Server (initialize, tools/list, alle Werkzeuge). Einen laufenden Agenten oder das Fold braucht er nicht. Die Endpunkte im Agenten testen `StreamDeskAskTests` und `StreamDeskAskHttpTests` (`dotnet test agent/PhoneBox.Agent.Tests --filter StreamDeskAsk`); der HTTP-Test lässt dabei auch den MCP-Server einmal gegen die echten Endpunkte fragen.
