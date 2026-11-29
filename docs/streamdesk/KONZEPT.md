# StreamDESK – Vision und Konzept

Stand: 28.11.2026 · Basis: Fork von [ersinkoc/phonebox](https://github.com/ersinkoc/phonebox) (MIT) · Gerät: Galaxy Z Fold 3, später Fold 5 · Host: Mac mini (danach MacBook)

> **Stand 29.11.2026:** Phase 0 und der Fold-Kern aus Phase 1 laufen auf dem Fold 5: der L-Modus (oben die Seiten, unten das Pult) und die Statusleiste auf dem Außendisplay (Seite „Leiste“). Bedienung und Technik stehen in [README.md](README.md).

> **Die Idee in einem Satz:** Das Fold steht als halb aufgeklapptes „L“ neben der Tastatur. **Unten liegt ein Tastenpult**, das sich deinem Tun anpasst, **oben steht eine Statuswand**, die dir alles Wichtige zeigt, bevor du danach suchst. Zugeklappt wird es zur Statusleiste, aufgeklappt zum großen Dashboard.

---

## 1. Ausgangslage: was PhoneBox schon mitbringt

PhoneBox besteht aus einer Android-App (Kotlin mit WebView, das Panel selbst ist HTML/JS) und einem Agenten auf dem Mac (.NET 10, in der Menüleiste). Dazu kommt ein Editor im Browser mit 138 Widgets, Seiten in einem 12×6-Raster, Webhooks, Regeln, Home Assistant, Trackpad, Shortcuts und **Erlauben/Ablehnen für Claude-Code-Freigaben**. Die Verbindung läuft über USB oder WLAN mit TLS, ohne Cloud.

**Was im Code fehlt** (geprüft): Die App kennt nur Hoch- und Querformat (`grid.js` kennt `portrait` und `tablet`). Jetpack WindowManager wird nicht verwendet, also weiß die App nichts vom Falz, vom Flex-Modus oder vom Außendisplay. **Das ist unser Einstiegspunkt.**

---

## 2. Das Fold als Möbelstück: vier Haltungen, vier Rollen

| Haltung | Rolle | Was erscheint |
|---|---|---|
| **L-Form** (Flex, ca. 90–120°) | **Arbeitsplatz-Modus** ⭐ | **Oben die Statuswand**, nur zum Ansehen und ruhig gestaltet. **Unten das Tastenpult**: große Tasten, Freigabe-Karten, ein Trackpad-Streifen. |
| **Flach aufgeklappt** im Ständer | **Leitstand** | Das große 7,6"-Dashboard mit allem auf einen Blick, z. B. für den Wochenstart oder einen Planungstag |
| **Zugeklappt, als Zelt aufgestellt** | **Statusleiste** | Auf dem breiten Außendisplay ein Laufband: Glukose, Uhrzeit, Claude-Status, nächster Termin |
| **Zugeklappt, flach hingelegt** | **Ruhemodus** | Bildschirm aus, nur bei Alarmen geht er an (schont OLED und Akku) |

**Großgedacht – das Scharnier als Schalter:** Android meldet den Öffnungswinkel des Fold als Sensorwert. So könnte die Haltung selbst etwas auslösen:
- **L aufstellen** → am Mac den Arbeits-Fokus aktivieren, im Büro das Licht auf „Arbeiten“ stellen (Home Assistant) und die Statuswand einblenden.
- **Zuklappen** → den Mac sperren, Musik pausieren und den Fokus beenden. Der Feierabend wird so zu einer Bewegung.
- **Flach legen** → „Bitte nicht stören“, die Freigabe-Karten bleiben aber an.

*(Jede dieser Kopplungen ist abschaltbar, und keine wirkt, ohne dass du sie einrichtest.)*

---

## 3. Was dir im Alltag helfen könnte – auf dich zugeschnitten

Ich habe mir deine Projekte unter `~/Programmierung` angesehen. Daraus ergibt sich ein ziemlich klares Bild: Du baust viel mit Claude Code, betreibst eigene Server (Hetzner und Mac mini im Tailnet), hast mit Jarvis einen eigenen KI-Assistenten, organisierst Familie, Schule, Volleyball und Finanzen in eigenen Apps, und Diabetes-Management ist ein Dauerthema (DiaDESK, GlukoDESK, SugarDESK).

### 🧠 Claude Code – das Herzstück
- **Freigabe-Karten unten:** Erlauben/Ablehnen kommt aus PhoneBox. Wir erweitern es um eine **Ampel nach Risiko**: Lesen ist grün, Schreiben gelb, `rm`, `git push` und Deployments sind rot und verlangen einen langen Druck.
- **Sitzungsübersicht oben:** Welche Claude-Sitzung arbeitet gerade, welche **wartet auf dich** und in welchem Projekt (FoodDESK, VolleyDESK …)? Wartende Sitzungen pulsieren.
- **Limits und Verbrauch:** die Reset-Zeit und wie viel Budget heute noch übrig ist.
- **Kurztasten:** „Neue Sitzung in Projekt X“, „Tests laufen lassen“, „Zusammenfassung des Stands“.

### 🩸 Glukose im Blick (optional, du entscheidest)
- Ein **CGM-Widget** auf der Statuswand und in der Statusleiste: Wert, Trendpfeil und die Kurve der letzten 3 Stunden, Farbe nach Zielbereich.
- Als Quelle käme deine bestehende Kette in Frage (GlukoDESK/GlucoDataHandler, Dexcom Share oder Nightscout). Die Anbindung kläre ich mit dir.
- ⚠️ Das wäre nur eine **zusätzliche Anzeige**. Es ersetzt weder Alarme noch deine eigentlichen Apps, und Gesundheitsdaten bleiben lokal.

### 🖥️ Server und Projekte
- **Ampel für die Hetzner-Dienste** hinter IngressDESK (FamilyDESK, TeamMasterDESK, Einstein/TeachDESK, TacticBoard …): erreichbar oder nicht, Antwortzeit und Zertifikatslaufzeit.
- **Mac mini:** CPU, RAM, SSD, Temperatur, läuft FinanzDESK, ist Tailscale verbunden?
- **Git-Wand:** In welchen DESK-Repos gibt es offene Änderungen oder ungepushte Commits, und wie steht die CI?
- **Deploy-Tasten** pro App, z. B. `deploy.sh` – immer mit Bestätigung und rot markiert.

### 🗓️ Tag und Familie
- **Nächster Termin** und der heutige Tag (iCloud-Kalender), **TaskDESK-Aufgaben** für heute zum Abhaken.
- **FamilyDESK:** Wer hat heute was, Hunderunde, Einkaufsliste.
- **Volleyball:** nächster Spieltag oder nächstes Training, wie viele Zu- und Absagen es gibt (TeamMasterDESK).
- **Schule:** Korrektur-Pomodoro mit Zähler („Heft 12 von 28“) und dem nächsten Unterrichtstag.

### 🏠 Zuhause und Assistent
- **Home Assistant:** Bürolicht, Heizung oder Klima, Türklingel-Kamera, Waschmaschine fertig?
- **Jarvis-Taste:** Gedrückt halten und sprechen. Das Fold diktiert, schickt den Text an Jarvis (HTTP-API) und zeigt die Antwort an.

### 🎛️ Tastenpult, das mitdenkt
Die untere Hälfte passt sich an die **App an, die auf dem Mac gerade vorne ist**. PhoneBox hat dafür schon Regeln, die auf Aktivität am Rechner reagieren:
- **Terminal oder Claude** → Freigaben, Sitzungswechsel, Test- und Git-Tasten
- **Browser** → Tabs, Lesezeichen deiner Apps, Entwicklertools
- **Keynote oder Präsentationen** → Fernbedienung mit Weiter, Zurück, Zeit und Notizen
- **Musik** → Medientasten und Playlists
- **Sonst** → deine Standard-Kurztasten wie Screenshot, Fokus, Mac sperren, Bildschirm aus und Zwischenablage

### 💡 Neue Ideen nach dem ersten Test (29.11.2026)
Die Z-Stellung (eine Hälfte liegt, die andere leicht angewinkelt) hat sich als Lieblingshaltung herausgestellt. Daraus folgen ein paar Ideen:

| Idee | Was es bringt | Aufwand |
|---|---|---|
| **„Claude wartet“-Rahmen** | Wartet eine Sitzung auf dich, leuchtet der Rand des Panels (oder der Leiste im Zelt) orange und pulsiert. Du siehst es aus dem Augenwinkel, ohne hinzuschauen. | klein |
| **Freigabe mit Kontext** | Die Karte zeigt nicht nur den Befehl, sondern in einem Satz, *warum* Claude ihn ausführen will (aus dem Transkript), und das Projekt in seiner Farbe. | mittel |
| **Diktat an Claude** | Taste auf dem Pult halten, sprechen, loslassen: Der Text landet als Prompt in der vordersten Claude-Sitzung. Das Mikro des Fold und ein Diktat-Widget gibt es in PhoneBox schon. | mittel |
| **Feierabend-Check** | Beim Zuklappen fasst die Leiste zusammen: „3 Repos mit ungepushten Commits, 1 Sitzung wartet noch, Mac läuft seit 9 h“. Mit einer Taste wird der Mac gesperrt. | mittel |
| **Projekt-Zeitkonto** | Pomodoro mit Projekt-Zuordnung (FoodDESK, VolleyDESK, Schule …). Am Freitag zeigt die Leiste die Woche als Balken. | mittel |
| **Morgen-Leiste** | Bis 9 Uhr zeigt die Leiste etwas anderes: Wetter für den Weg, erste Stunde laut Stundenplan, Müllabfuhr, Training heute Abend. | klein bis mittel |
| **Klassenraum-Fernbedienung** | Am MacBook im Unterricht: Weiter/Zurück, Timer für Arbeitsphasen, Zufallsschüler, Lautstärke, groß und blind bedienbar. | klein |
| **Taktikbrett** | Flach aufgeklappt wird das Fold zum TacticBoard für Volleyball-Aufstellungen und zeigt dasselbe am Mac-Bildschirm. | groß |
| **Nachttisch-Modus** | Flach hingelegt nach 22 Uhr: nur eine gedimmte Uhr, Wecker und (falls gewünscht) der Glukosewert in Rot nur bei Bedarf. | klein |

---

## 4. Technischer Plan

| Ebene | Änderung | Aufwand |
|---|---|---|
| **Android (Kotlin)** | Jetpack WindowManager einbauen: Haltung (`FLAT`/`HALF_OPENED`), Lage des Falzes und welches Display aktiv ist. Den Scharnierwinkel als Sensor lesen. Alles über die vorhandene JS-Brücke `window.Android` an das Panel melden. | klein bis mittel |
| **Panel (JS)** | **Layouts je Haltung**, wobei jede Seite eigene Varianten bekommt. Im **Flex-Modus ein geteiltes Raster**: zwei Zonen mit dem Falz als Grenze, oben „nur ansehen“, unten „bedienen“. Ein Laufband-Layout für das Außendisplay. | mittel |
| **Editor (Browser)** | Haltung als Vorschau-Schalter, Zonen per Drag & Drop belegen | mittel |
| **Regeln** | Neue Auslöser „Haltung gewechselt“ und „Scharnierwinkel“. Neue Aktionen am Mac: sperren, Fokus, Home Assistant. | klein bis mittel |
| **Eigene Widgets** | CGM, Serverstatus, Git-Wand, TaskDESK, TeamMasterDESK, Jarvis – je nach Bedarf über Custom-HTML, Webhooks oder native Widgets | pro Widget klein |
| **Freigaben** | Risiko-Ampel und langer Druck für gefährliche Aktionen | klein |

**Strategie für den Fork:** Unsere Änderungen halten wir möglichst **getrennt und upstream-fähig**. Die Fold-Unterstützung ist für alle PhoneBox-Nutzer interessant und lässt sich als Pull Request anbieten; das Projekt arbeitet gerade ohnehin an Layouts fürs Hochformat (#758). Deine persönlichen Widgets bleiben in unserem Fork. So bekommst du weiterhin die Updates des Originals.

---

## 5. Fahrplan

| Phase | Inhalt | Ergebnis |
|---|---|---|
| **0 – Grundlage** | Fork auf GitHub anlegen, das Setup-Skript prüfen, den Agenten auf dem Mac mini installieren, das Fold 3 per USB koppeln, den Claude-Hook testen | Original-PhoneBox läuft am Fold |
| **1 – Fold-Kern** | Haltung erkennen, Layouts je Haltung, geteiltes Flex-Raster | Das „L“ funktioniert |
| **2 – Dein Alltag** | Claude-Sitzungswand, Risiko-Ampel, Serverampel, Git-Wand, TaskDESK, Home Assistant | Täglich nutzbar |
| **3 – Großgedacht** | Scharnier als Schalter, Kontext-Tastenpult, Laufband auf dem Außendisplay, Jarvis-Taste, eventuell CGM | Das eigene Stream Deck |
| **4 – Zweites Gerät** | Fold 5 am MacBook, ein Upstream-PR für die Fold-Unterstützung | Zwei Panels |

### Praktisches für den Dauerbetrieb
- **OLED schonen:** dunkles Theme, langsames Verschieben der Inhalte, Bildschirm aus bei Abwesenheit.
- **Akku:** Am Fold den Akkuschutz mit Ladegrenze einschalten.
- **Sicherheit:** Das Fold bekommt eine Displaysperre, weil man damit Befehle auf dem Mac genehmigen kann. Rote Aktionen verlangen immer eine zweite Bestätigung.

---

## 6. Was ich von dir brauche
1. **Fork:** Darf ich ihn unter deinem GitHub-Konto anlegen? Welchen Namen soll er bekommen (z. B. `StreamDESK`)?
2. **Ordnername:** `SteamDESK` → `StreamDESK`? Das machst du am besten selbst, wenn diese Sitzung beendet ist.
3. **Prioritäten:** Welche drei Dinge aus Abschnitt 3 willst du zuerst?
4. **Glukose:** Soll das Widget rein, und woher kommen die Daten am liebsten?
