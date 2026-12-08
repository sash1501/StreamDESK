# StreamDESK – die Anleitung für den Alltag

Der Editor (http://127.0.0.1:8765) kann sehr viel, aber **du brauchst nur einen kleinen Teil davon.** Diese Anleitung sagt dir, was sich lohnt, was du ignorieren kannst und wie du Claude, ChatGPT, Gemini und Home Assistant sinnvoll einbindest.

Stand: 29.11.2026 · Gerät: Galaxy Z Fold 5 · Mac mini M4

---

## 1. Was schon fertig ist (nichts tun)

| Was | Stand |
|---|---|
| Verbindung Fold ↔ Mac | läuft per USB und startet mit dem Mac |
| Sprache | Deutsch |
| Seiten | Home, Pult (unten im L), Haus (Home Assistant), KI-Kontingente, Leitstand, Meeting, System, Prozesse, Kurzbefehle (im L ausgeblendet), Musik, Leiste (nur Außendisplay) |
| Claude-Freigaben am Fold | an, Bedenkzeit 90 Sekunden |
| Wetter | Greven |
| Updates | bewusst aus (siehe README) |
| Einbrennschutz (Pixel-Verschiebung) | an |

## 2. Die zehn Minuten, die sich lohnen

Alles andere im Editor kannst du vorerst **ignorieren**. Ungenutztes ist ohnehin zugeklappt und mit „nicht genutzt“ markiert.

1. **Kalender** (*Daten & Dienste › Kalender*): In iCloud am Mac unter *Kalender › Kalender teilen › Öffentlicher Kalender* den Link kopieren und hier einfügen. Danach bekommt die Leiste ein Widget **„Als Nächstes“**: dein nächster Termin, groß und mit Countdown. Das ist im Alltag eines der nützlichsten Widgets.
2. **Regeln** (*Regeln* links): Drei Regeln machen das Panel „mitdenkend“, siehe Abschnitt 4.
3. **Nachtmodus** (*Darstellung › Nachtmodus*): zum Beispiel 23:00–06:30, damit das Fold nachts dunkel ist.
4. **Akku schonen – am Fold selbst:** Das Fold lädt über das USB-Kabel am Mac, deshalb hilft der Akkuschutz von PhoneBox (schaltbare Steckdose) hier nicht. Stell stattdessen am Fold ein: *Einstellungen › Akku › Akkuschutz › Maximum* (lädt nur bis 80 %). Für ein Gerät, das dauernd am Kabel hängt, ist das die wichtigste Einstellung.
5. **Pult und Leiste** nach deinem Geschmack umbauen (*Seiten*). Ein Widget lässt sich per Ziehen platzieren; Speichern nicht vergessen.

## 3. KI: Claude, ChatGPT und Gemini

PhoneBox kennt KI an drei Stellen: **Freigaben** (Erlauben/Ablehnen am Fold), **Sitzungen** (wer arbeitet, wer wartet auf dich) und **Kontingente** (wie viel vom Limit verbraucht ist). Diese drei funktionieren nur mit **Coding-Agenten**, die auf dem Mac laufen, nicht mit dem Chat im Browser.

| Dienst | Was am Fold geht | Was du dafür brauchst |
|---|---|---|
| **Claude Code** | Freigaben, Sitzungen, Kontingent (5-Stunden- und Wochenlimit) | ✅ eingerichtet |
| **ChatGPT** | Nur über **Codex** (der Coding-Agent von OpenAI, im ChatGPT-Abo enthalten): Freigaben, Sitzungen, Kontingent | Codex CLI installieren und anmelden, dann unter *KI & Claude* den Hook für Codex installieren |
| **Gemini** | Nur über **Antigravity** (Googles Coding-Umgebung mit Gemini): Sitzungen und Kontingent | Antigravity nutzen und unter *KI & Claude › Antigravity-Sitzungen* einschalten |
| **ChatGPT-/Gemini-/Claude-Chat** im Browser oder in der App | keine direkte Anbindung, aber zwei gute Tricks (unten) | – |

**Ehrliche Empfehlung:** Solange du ChatGPT und Gemini nur als Chat nutzt, lohnt sich Codex oder Antigravity nur, wenn du sie ohnehin zum Programmieren ausprobieren willst. Der große Gewinn steckt in Claude Code, und das ist schon fertig.

**Zwei Tricks für die Chats:**
- **Diktat in den Chat:** Das Widget **„Diktat“** (aufs Pult legen) nimmt Sprache am Fold auf und tippt den Text in die App, die am Mac vorne ist. Also: ChatGPT, Gemini oder die Claude-App vorne, Taste drücken, sprechen, und der Prompt steht im Eingabefeld.
- **Ein-Tasten-Start:** Unter *Kurzbefehle* je einen Befehl anlegen, der ChatGPT, Gemini oder Claude öffnet (App oder Webseite). Eine **„Große Taste“** oder das Widget *Kurzbefehle* auf dem Pult macht daraus eine Taste.

## 4. Die besten Use Cases (mit dem meisten Nutzen)

**🧠 Claude arbeitet, du machst etwas anderes**
- Regel: *Wenn eine KI-Sitzung auf dich wartet → Seite „Sitzungen“ zeigen.* Dann springt das Panel von selbst um, sobald Claude eine Frage hat, und die Freigabe erscheint unten im L.
- Auf der Leiste stehen die beiden Kontingent-Ringe. So siehst du, bevor du eine große Aufgabe startest, ob das Limit noch reicht.
- Unter *KI & Claude* gibt es die Option „Nur wenn ich nicht am Computer bin“. Dann fragt das Fold nur, wenn du gerade nicht an der Tastatur sitzt, sonst kommt die normale Abfrage am Mac.

**🎵 Musik und Fokus**
- Regel: *Wenn Musik läuft (Spotify) → Seite „Musik“ zeigen.*
- **Pomodoro** oder **Timer** auf dem Pult: Korrekturphasen, Arbeitsblöcke, Pausen.

**🌙 Ruhe am Abend**
- Regel: *Zeit 22:00–07:00 → eine ruhige Seite* (z. B. nur Uhr und Wetter), dazu der Nachtmodus.

**🏠 Zuhause im Blick** (siehe Abschnitt 6): Strom vom Dach, Heizung, „Geschirrspüler fertig“ und „Müll morgen“ als Hinweis am Fold.

**🖥️ Mac und Server**
- Die Seite *System* zeigt CPU, RAM und Netzwerk.
- Das Widget **„Befehl“** führt alle paar Sekunden einen Befehl aus und zeigt das Ergebnis, zum Beispiel ob ein Server erreichbar ist (`curl -s -o /dev/null -w '%{http_code}' https://…`).
- Das Widget **„GitHub“** zeigt offene Pull Requests und CI-Ergebnisse (braucht ein GitHub-Token).

## 5. Regeln, Leitstand und Claude aufs Fold ✅ eingerichtet

### Regeln (laufen schon)
Zu finden im Editor unter *Regeln*. Mit der Priorität legst du fest, was gewinnt, wenn zwei Regeln gleichzeitig zutreffen.

| Regel | Wenn | Dann | Priorität |
|---|---|---|---|
| Claude wartet → Leitstand | eine Claude-Sitzung wartet auf dich | Seite „Leitstand“ | 9 |
| Meeting-App vorne | FaceTime, Zoom, Teams, Webex, Discord, Slack oder Meet im Vordergrund (3 s) | Seite „Meeting“ | 7 |
| Kamera an | irgendeine App nutzt die Kamera | Seite „Meeting“ | 7 |
| Mikro in Meeting-App | eine dieser Apps nutzt das Mikro | Seite „Meeting“ | 7 |
| Arbeit *(aus seit 06.12.)* | Claude, VS Code, Terminal oder Xcode 10 s vorne (danach 5 Min. Pause) | Seite „Leitstand“ | 3 |
| Musik *(aus)* | Medien spielen 20 s | Seite „Musik“ | 2 |

Das Mikro der Claude-App zählt absichtlich nicht als Meeting, weil die App es oft offen hält.

Die Regel „Arbeit“ ist aus: Wer den ganzen Tag in Claude oder im Terminal arbeitet, hätte das Fold sonst dauernd auf dem Leitstand. Nützlich sind Regeln, die auf ein **Ereignis** reagieren (Claude wartet, Kamera geht an), nicht auf die App, die ohnehin vorne ist.

### Seite „Meeting“
Tasten für **Mikro an/aus** (schaltet die Eingangslautstärke des Mac zwischen 0 und 80), Stumm, Bildschirm aus und Sperren, dazu Lautstärke, Gesprächsdauer, Uhr, „Auf Sendung“ und der nächste Termin.

### Seite „Leitstand“
- **Agenten-Leitstand:** jede Claude-Sitzung als Kachel mit Projekt, Name, Zustand (*arbeitet* blau, *wartet auf dich* orange, *fertig* grün, *bereit* grau) und dem, was sie gerade tut („bearbeitet main.js“, „führt aus: dotnet build“). Wartende stehen oben. Ein Tipp auf eine wartende Kachel holt ihre Freigabe nach vorn.
- **Rahmen-Licht:** Wartet irgendeine Sitzung, leuchtet der Bildschirmrand orange – auf jeder Seite, auch auf dem Außendisplay.
- **Gong:** Wird eine Sitzung fertig, klingt ein leiser Gong (Option „Ton“ am Widget).
- **Claude zeigt:** die letzten Karten und offenen Fragen von Claude.

Die Daten kommen aus den Claude-Code-Hooks, die PhoneBox ohnehin eingerichtet hat, und aus `~/.claude/sessions`. Das funktioniert auch mit Sitzungen aus der Claude-App.

### Claude benutzt das Fold (MCP-Server `streamdesk`)
Der Server ist für alle Projekte angemeldet (`claude mcp add --scope user streamdesk …`, Details in [mcp/README.md](../../mcp/README.md)). Er wirkt in **neuen** Claude-Code-Sitzungen. Sag Claude zum Beispiel:
- „Zeig mir die Zusammenfassung auf dem Fold.“ → Karte „Claude zeigt“.
- „Frag mich auf dem Fold, welche Variante ich will.“ → Frage mit großen Knöpfen; dein Tipp geht als Antwort an Claude zurück. „Später“ legt sie beiseite.
- „Bau mir eine Seite fürs Volleyball-Turnier am Samstag.“ → Claude legt eine Seite `claude-…` an. Andere Seiten fasst es nie an.
- „Spring auf dem Fold zur Seite Haus.“

### Claude-Nutzung (5-Stunden- und Wochenlimit)
StreamDESK liest die Nutzung mit dem Token des Terminal-Programms `claude`. Die Claude-App gibt Claude Code ein eigenes Token und frischt dieses nicht auf. Ist die Anzeige leer („Token abgelaufen“), einmal im Terminal anmelden:

```bash
claude auth login
```

### Tildas Zucker (Widget „Glukose (CGM)“)
Auf der Seite „Home“ steht der aktuelle Wert groß, mit Trendpfeil, Veränderung in 5 Minuten, Anteil im Zielbereich und den letzten 3 Stunden als Kurve (grünes Band = Zielbereich).
- **Bewusst leise:** kein Ton, keine Vibration. Bei *Tief* (unter 70) wird der Bildschirmrand rot, bei *sehr tief* (unter 55) atmet er langsam, bei *Hoch* (über 180) wird er gelb. Die Grenzen stellst du im Widget ein.
- Auf allen anderen Seiten zeigt ein kleines Abzeichen unten rechts den Wert.
- Kommt 12 Minuten kein neuer Wert, wird alles grau und es steht „seit … Min. kein neuer Wert“; dann färbt sich auch kein Rand.
- Es ist ein Blick nebenbei, **kein Ersatz** für die Alarme von SugarDESK oder Dexcom.

**Einmal einrichten (machst du selbst):** In Home Assistant *Einstellungen › Geräte & Dienste › Integration hinzufügen › Dexcom*. Dort meldest du dich mit Tildas Dexcom-Konto an (dieselben Zugangsdaten wie in SugarDESK, Server „außerhalb USA“), Einheit mg/dL. StreamDESK findet den Sensor `sensor.…_glucose_value` dann von selbst. Damit stehen die Werte auch in Home Assistant für spätere Lampen oder Hinweise bereit.

### Seite „Familie“ (aus FamilyDESK)
Links steht dein **Schultag**: die Stunde jetzt mit Countdown bis zum Klingeln und Fortschrittsbalken, die nächste Stunde, der Tag als Leiste, abends der nächste Schultag und unten die nächsten Ferien. Rechts steht die **Familie**: wer heute wann Schluss hat (sind alle fertig, schon der nächste Schultag), dazu Einkaufsliste, nächster Countdown, Ferien, offene Familienaufgaben und die Familienzeit im Garten.
- Die Daten kommen aus FamilyDESK; Stundenpläne und Klingelzeiten pflegst du dort wie gewohnt. TeacherDESK bleibt außen vor.
- StreamDESK fragt höchstens einmal pro Minute den Nur-Lese-Zugang `/api/panel` mit eigenem Token (`PANEL_TOKEN`). Es sieht nur die Familienansicht: keine privaten Countdowns, keine Wunschlisten, kein Geld.
- **Einrichten:** Token in FamilyDESK setzen (Server-`.env`) und denselben Wert im Editor unter *Allgemein › Daten & Dienste › FamilyDESK* eintragen, dann *Testen*.

### Seite „Minecraft“ (CraftAttack-Server)
Zeigt, ob dein Minecraft-Server läuft und wer gerade spielt: für jeden Spieler die Welt (Oberwelt, Nether, End), seit wann er online ist und wie lange er heute schon gespielt hat. Ist niemand da, steht dort, wer zuletzt gespielt hat und wie lange heute. Unten zeigt eine Kurve die Spielerzahl der letzten Stunden.
- **Leise:** Kommt jemand dazu, erscheint kurz „Ella ist jetzt online“, ohne Ton und ohne Vibration. Ab 21 Uhr zeigt ein Abzeichen unten links auf jeder anderen Seite, wer noch spielt. Die Uhrzeit stellst du im Widget ein, 0 schaltet das Abzeichen aus.
- **Woher:** Den Status gibt jeder Minecraft-Server ohne Passwort heraus. Wer in welcher Welt ist, liest StreamDESK aus der squaremap-Karte (`http://192.168.178.10:8080`), die nur im Heimnetz erreichbar ist. StreamDESK fragt alle 20 Sekunden, aber nur, solange die Kachel auf einer aktiven Seite liegt.
- **Mit RCON (optional):** zusätzlich TPS (wie flüssig der Server läuft), ms pro Tick und Tag oder Nacht in der Welt. Dafür muss der RCON-Port 25575 im Heimnetz erreichbar sein. Beim CraftAttack-Server ist er bewusst nicht veröffentlicht. Das RCON-Passwort trägst du im Editor unter *Allgemein › Daten & Dienste › Minecraft* ein; es bleibt auf dem Mac.
- Spielzeit und Kurve merkt sich der Agent im Speicher. Nach einem Neustart des Agenten fangen sie neu an.
- **Kleine Kachel:** „Minecraft-Server (klein)“ zeigt nur Punkt, Spielerzahl, Tageszeit und Namen. Sie passt ab 2 × 1 Feldern, zum Beispiel auf Home oder die Leiste.

### Seite „Projekte“ (DESK-Radar)
Alle Git-Repos in `~/Programmierung` und deine Web-Apps auf dem Server auf einen Blick, mit Ausnahmen zuerst. Oben steht, wie viele Sites erreichbar sind, wie viele Projekte offene Änderungen haben und was nicht gepusht ist. Darunter stehen nur die Projekte mit Handlungsbedarf; alle anderen zählen als „sauber“. Ein Tipp auf ein Projekt klappt Details auf.
- Geprüft wird alle 3 Minuten, aber nur lokal und ohne `git fetch`. Die Sites werden alle 5 Minuten geprüft.
- Welche Sites geprüft werden, stellst du im Widget unter „Sites“ ein, eine pro Zeile.

### Seiten nur in bestimmten Haltungen
- **Leiste** erscheint nur auf dem Außendisplay.
- **Pult** steht im L-Modus unten, aufgeklappt und außen ist es eine normale Seite.
- **Blättern im L-Modus:** Rechts unten im Pult sitzt die *Seiten-Navigation*. Die großen Pfeile blättern die obere Hälfte vor und zurück, die Mitte zeigt die aktuelle Seite. Darunter springt je ein beschrifteter Knopf direkt auf eine Seite. Welche Seiten dort stehen, hakst du im Widget unter „Seiten“ an; ohne Haken stehen alle da. Dafür ist der Timer vom Pult gewichen. Er steht weiter im Katalog.
- **Im L-Modus ausblenden:** Im Editor unter *Seiten* → Seite wählen → Schalter „Im L-Modus ausblenden“. So ist es bei *Kurzbefehle* eingestellt, weil dieselben Tasten im L-Modus schon unten im Pult stehen. Aufgeklappt und auf dem Außendisplay bleibt die Seite da.

## 6. Home Assistant – was du damit machen kannst

Dein Home Assistant ist groß: über 1.600 Entitäten, PV-Anlage mit Batterie, Heizung (ems-esp), Geschirrspüler, Rauchmelder, Teichpumpe, Müllkalender, Familie als Personen. Mit PhoneBox gibt es **vier Wege**, und du musst nicht alle nutzen.

### Weg 1: Geräte und Werte als Widget (Token nötig)
1. In Home Assistant: *Profil › Sicherheit › Langlebige Zugangstokens › Token erstellen*, den Token kopieren.
2. Im Editor: *Daten & Dienste › Home Assistant*, die Adresse (z. B. `http://homeassistant.local:8123`) und den Token eintragen, dann speichern. Der Token bleibt auf dem Mac, das Fold bekommt ihn nie.
3. Auf eine Seite das Widget **„Home Assistant“** legen und in seinen Optionen die Entitäten auswählen.

Danach siehst du Werte wie Temperaturen oder Strom, und **Schalter, Lichter, Szenen und Skripte schaltest du mit einem Tipp.**

**Vorschläge aus deinem System:**
- *Leiste oder Home:* „PV-Energie heute“, Batterieladung, aktuelle Einspeisung, dazu Außentemperatur und die Heizkreise.
- *Pult:* die Szenen deiner Sungrow-Anlage (z. B. Eigenverbrauch, Batterie laden), Lichterketten, Bürolicht.
- *Eine Seite „Haus“:* Rauchmelder-Status, Teichpumpe, Geschirrspüler, wer zuhause ist (Personen).

### Weg 2: Ein ganzes Dashboard (ohne Basteln)
Dafür ist bei dir schon **„PhoneBox embed“** aus dem Marketplace installiert: Es legt ein Home-Assistant-Dashboard ohne Rand und Hintergrund in das 12×6-Raster des Panels. Nötig wären noch ein eigenes Dashboard (z. B. „StreamDESK“) und in `configuration.yaml` die Zeile `http: use_x_frame_options: false`, damit Home Assistant sich in die App einbetten lässt.
Das Widget **„Home-Assistant-Dashboard“** zeigt ein vorhandenes Home-Assistant-Dashboard so, wie es ist. Gut, wenn du dein Dashboard schon magst, zum Beispiel flach aufgeklappt als großer Leitstand.

### Weg 3: Home Assistant schickt Hinweise ans Fold ✅ eingerichtet
Home Assistant hat dafür den Dienst **`notify.phonebox`**. Er funktioniert wie jede andere Benachrichtigung: In einer Automation *Aktion hinzufügen › Benachrichtigungen › phonebox*, Titel und Nachricht eintragen. Auf dem Fold erscheint eine Karte mit Vibration.

So ist es aufgebaut:
- **PhoneBox:** *Telefon & Verbindung › WLAN & Tailscale* „Verbindung ohne USB-Kabel erlauben“ ist an. Port 8766 nimmt Hinweise nur mit dem **Webhook-Schlüssel** an.
- **Home Assistant `secrets.yaml`:** `phonebox_webhook: "Bearer <Schlüssel>"` (von dir eingetragen).
- **Home Assistant `configuration.yaml`:**
  ```yaml
  notify:
    - platform: rest
      name: phonebox
      resource: "https://192.168.178.222:8766/api/notify"
      method: POST_JSON
      headers:
        authorization: !secret phonebox_webhook
      message_param_name: text
      title_param_name: title
      verify_ssl: false
      data:
        vibrate: true
  ```
  `192.168.178.222` ist der Mac mini am Kabel. Ändert sich seine Adresse, muss sie hier angepasst werden. Am besten gibst du ihm in der FRITZ!Box eine feste Adresse („Diesem Netzwerkgerät immer die gleiche IPv4-Adresse zuweisen“).
- **Selbst testen:** *Entwicklerwerkzeuge › Aktionen*, `notify.phonebox`, Nachricht „Test“, ausführen.

**Diese Automationen schicken jetzt zusätzlich einen Hinweis ans Fold** (als letzter Schritt mit „bei Fehler weitermachen“, die Push-Nachricht ans Flip 7 bleibt also unberührt):

| Automation | Hinweis auf dem Fold |
|---|---|
| Geschirrspüler fertig – Durchsage | 🍽️ Geschirrspüler fertig, mit Verbrauch in kWh |
| Müllabfuhr – Erinnerung am Vorabend (16 Uhr) | 🗑️ Morgen Abfuhr, mit den Abfallarten |
| Gartenteich Pumpenausfall ALARM | 🐟 Teichpumpe ausgefallen. Die Automation hatte einen Tippfehler im Entitätsnamen (`…_pumpe_laeuft` statt `…_pumpe_lauft`) und konnte nie auslösen; das ist behoben. |
| **neu:** Rauchalarm – Hinweis aufs Fold | 🚨 Rauchalarm, mit dem Namen des Melders (alle 14 X-Sense-Melder und die Basisstation) |

**Woher weiß Home Assistant, dass die Teichpumpe läuft?** Die Pumpe hängt an der schaltbaren Steckdose „Gartenteich“, die ihren Stromverbrauch misst. Der Sensor „Gartenteich Pumpe läuft“ ist an, solange die Steckdose mindestens 5 W misst. Unter 5 W für 15 Minuten, während „Teich-Saison aktiv“ an ist, löst der Alarm aus. Das passiert auch, wenn jemand die Steckdose ausschaltet.

Genauso kann Home Assistant **Werte** schicken (`/api/push/<name>`), die ein Widget „Push-Wert“ anzeigt, zum Beispiel den Hausverbrauch.

### Weg 4: Akkuschutz per Steckdose – bei dir nicht nötig
PhoneBox kann eine schaltbare Steckdose ein- und ausschalten, damit der Akku zwischen 50 und 80 % bleibt. Dein Fold lädt aber über den Mac, also nutzt du stattdessen die Samsung-Einstellung aus Abschnitt 2.

### Schon eingerichtet: die Seite „Haus“
Gleich nach dem Pult kommt die Seite **„Haus“** mit fünf Kacheln:

| Kachel | Inhalt |
|---|---|
| Energie | PV-Leistung jetzt, Batterie, Netz (Smart Meter), Wärmepumpe |
| Heizung | Außentemperatur, Warmwasser, beide Heizkreise |
| Haushalt | Geschirrspüler läuft, Teich-Status, Rauchmelder-Basisstation |
| Familie | Wer ist zuhause (Sascha, Annette, Ella). Lilly und Tilda fehlen, weil Home Assistant für sie keinen Standort kennt; hat ihr Handy einmal die Home-Assistant-App, kommen sie dazu. |
| Licht | Lichterketten 1–4 („Kette 1–4“) und Terrasse, **antippen zum Schalten** |

Werte zeigt sie, sobald PhoneBox einen Token hat (Weg 1, Schritte 1–2). Ändern kannst du alles im Editor unter *Seiten › Haus*: Entitäten hinzufügen, umbenennen, Symbole wählen.

## 7. Was du getrost ignorieren kannst

Steam, Discord, OBS, Aktien, Kameras, Bilderrahmen, News-Feeds, App-Konsole, Plex, Radiosender, MIDI/OSC, Telefonmikrofon, Telefonbrücke, Cursor, Pi und Antigravity: Das sind Angebote für andere Nutzer. Du verpasst nichts, wenn sie zugeklappt bleiben.

Unter **Erweitert** steht die rohe Konfiguration als JSON. Die brauchst du nur, wenn ich dich darum bitte.
