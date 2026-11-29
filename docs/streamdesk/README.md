# StreamDESK – PhoneBox für das Galaxy Z Fold

StreamDESK ist ein Fork von [PhoneBox](https://github.com/ersinkoc/phonebox) (MIT). Er macht ein Galaxy Z Fold zum Schreibtisch-Panel für den Mac. Gegenüber dem Original kommt eine Sache hinzu: **Das Panel erkennt, wie das Fold steht, und teilt sich im L-Modus in zwei Bereiche.**

Stand: 29.11.2026 · Basis: PhoneBox v0.9.32 · Branch `feature/fold-flex` · Gerät: Galaxy Z Fold 5 (SM-F946B) · Host: Mac mini M4

---

## So benutzt du es

| Haltung des Fold | Was das Panel zeigt |
|---|---|
| **L-Form** (halb aufgeklappt, eine Hälfte steht, eine liegt) | **Oben:** deine normalen Seiten (Home, AI quotas, Sessions, System …) zum Ansehen. Wischen und die Seitenpunkte funktionieren wie gewohnt, nur eben in der oberen Hälfte. **Unten:** fest die Seite **„Pult“** zum Bedienen. |
| **Ganz aufgeklappt** | wie im normalen PhoneBox: eine Seite im Vollbild. „Pult“ ist dann eine ganz normale Seite (die zweite). |
| **Zugeklappt** (Außendisplay) | wie im normalen PhoneBox |

- **Freigaben von Claude Code** (Erlauben/Ablehnen) erscheinen im L-Modus **in der unteren Hälfte**, also dort, wo deine Hände sind. Die Übersicht oben bleibt dabei lesbar.
- Das Panel dreht sich im L-Modus selbst so, dass der Falz quer liegt. Klappst du das Fold wieder flach, gilt wieder die Ausrichtung aus den Einstellungen (standardmäßig Querformat).

### Die Pult-Seite anpassen
1. Öffne auf dem Mac http://127.0.0.1:8765 und gehe zu **Seiten**.
2. Wähle die Seite **„Pult“** und ziehe Widgets hinein oder hinaus. Gut geeignet sind *Shortcuts*, *Button*, *Volume*, *Timer*, *Pomodoro*, *Trackpad*, *Media*, *Home Assistant* und *Hotkeys/Macro pad*.
3. Speichere. Das Fold übernimmt die Änderung sofort.

Die untere Hälfte nimmt die Seite, deren **Titel** mit *Pult*, *Deck*, *Tasten*, *Bedienung* oder *Control* beginnt (ein Emoji davor ist erlaubt), oder die Seite mit der ID `pult`. Gibt es keine solche Seite, erscheint unten ein Hinweis, wie man sie anlegt.

Eingerichtet ist zurzeit: links deine 11 Mac-Kurztasten (Terminal, Finder, VS Code, Browser, Spotify, Rechner, Einstellungen, Aktivitätsanzeige, Stumm, Bildschirm aus, Sperren), rechts Lautstärke und Timer.

Jede Hälfte ist etwa so groß wie ein Handy im Querformat und benutzt dasselbe 12×6-Raster. **Die Seiten aus dem Editor passen also ohne Umbau in beide Hälften**, sie werden nur kleiner dargestellt.

---

## Was in dieser Installation geändert wurde (29.11.2026)

| Was | Wo | Rückgängig machen |
|---|---|---|
| PhoneBox-Agent 0.9.32 installiert, Autostart per launchd | `~/Library/Application Support/PhoneBox/`, `~/Library/LaunchAgents/net.oxog.phonebox.agent.plist` | Deinstallations-Skript aus der PhoneBox-README |
| `nowplaying-cli` installiert | Homebrew | `brew uninstall nowplaying-cli` |
| Claude-Code-Hooks für Freigaben am Handy | `~/.claude/settings.json` (Sicherung: `settings.json.phonebox.bak`) | PhoneBox-Einstellungen › AI coding agent permission prompts › *Remove hook* |
| Seite „Pult“ angelegt | PhoneBox-Konfiguration (Sicherung: `config.before-streamdesk.json` im selben Ordner) | Seite im Editor löschen |
| **Automatische Updates ausgeschaltet** | PhoneBox-Einstellungen › Updates | Wieder einschalten, siehe unten |
| App auf dem Fold durch die StreamDESK-Version ersetzt (eigene Signatur) | Fold 5 | Deinstallieren und die Release-App neu installieren |

**Warum die Auto-Updates aus sind:** Die StreamDESK-App ist mit einem eigenen Schlüssel signiert. Der Agent kann sie daher nicht durch die offizielle App ersetzen; Android lehnt das ab, und der Agent deinstalliert nie. Ein automatisches Update des *Agenten* auf eine neuere Version könnte aber irgendwann nicht mehr zur App passen. Deshalb gilt: **erst den Fork auf die neue PhoneBox-Version heben, dann gemeinsam aktualisieren.**

Auf dem Fold ist außerdem die Samsung-**„Automatische Sperre“** ausgeschaltet. Ohne das geht kein USB-Debugging.

---

## Technik

### Ablauf
```
Fold-Scharnier ──► Jetpack WindowManager (FoldingFeature)
                     │  FoldPosture.kt: tabletop | book | flat | none  + Lage des Falzes (0..1)
                     ▼
               MainActivity ── dreht im halb offenen Zustand mit (FULL_SENSOR), sonst Einstellung
                     │  window.onFoldPosture({...})   +   Android.foldPosture() beim Start
                     ▼
               Panel (main.js) ── buildLayout(): oben #pager (Seiten), unten #deck (Pult-Seite)
                                   style.css: body.fold-tabletop, --fold-top / --fold-bottom
```

### Geänderte Dateien
| Datei | Änderung |
|---|---|
| `android/app/build.gradle.kts` | `androidx.window:window` + `window-java` 1.3.0 |
| `android/.../FoldPosture.kt` | **neu**: liest die Haltung und meldet sie als JSON |
| `android/.../MainActivity.kt` | startet und stoppt `FoldPosture`, dreht mit im halb offenen Zustand, Brücke `foldPosture()` |
| `android/.../assets/www/main.js` | Haltung empfangen, Seiten auf zwei Bereiche verteilen, Pult-Seite unter `DECK_PI` einhängen |
| `android/.../assets/www/index.html` | Container `#deck` |
| `android/.../assets/www/style.css` | Layout im L-Modus, Linie am Falz, Freigabe-Karte unten |
| `scripts/streamdesk-install.sh` | **neu**: bauen und per USB installieren |

Agent und Editor sind **unverändert**. Deshalb läuft der offizielle Agent 0.9.32 weiter, und kein .NET-SDK ist nötig.

### Bauen und installieren
```bash
scripts/streamdesk-install.sh
```
Das braucht JDK 17, das Android SDK und USB-Debugging. Mit `--fresh` wird die App vorher deinstalliert. Das ist nötig, wenn die Release-App von PhoneBox installiert ist (andere Signatur).

### Im Browser testen (ohne Fold)
```bash
python3 tools/demo-server.py 8790
```
Öffne dann `http://127.0.0.1:8790/panel/?fold=tabletop` (optional `&hinge=0.5`) mit einem hochkant gestellten Fenster, z. B. 690×830.

### Am Fold ohne Anfassen testen
```bash
adb shell cmd device_state state 2      # 2 = HALF_OPENED, 3 = OPENED, 0 = CLOSED
adb shell cmd device_state state reset  # zurück zur echten Scharnierstellung
```

### Getestet (29.11.2026)
- Browser (Demo-Server): L-Layout mit Pult, Hinweis ohne Pult-Seite, Freigabe-Karte unten, Wechsel L ↔ flach, keine Konsolenfehler.
- Fold 5: halb aufgeklappt ergibt die Teilung, flach (simuliert) die Ganzseite, und zurück ins L wieder die Teilung. USB-Verbindung zum Agenten steht.

---

## Nächste Ideen
Siehe [KONZEPT.md](KONZEPT.md), Abschnitte 3 bis 5. Ganz oben auf der Liste:
1. **Das Außendisplay als Statusleiste**, wenn das Fold zugeklappt als Zelt steht.
2. **Das Scharnier als Schalter:** L aufstellen startet den Arbeitsmodus, Zuklappen sperrt den Mac.
3. Eine **Risiko-Ampel** für Claude-Freigaben.
4. **Eigene Widgets** für Serverstatus, Git-Wand, TaskDESK, Jarvis und eventuell CGM.
5. Die Einstellung „Pult-Seite“ in den Editor übernehmen (dafür muss der Agent geändert werden), dann einen Upstream-PR an PhoneBox.
