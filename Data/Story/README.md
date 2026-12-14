# Prolog (`prolog.json`)

Der Prolog läuft beim **neuen Spiel** vor der ersten Schicht (Launcher → „Neues Spiel“), und jederzeit über
„Intro ansehen“ im Launcher. Floki erzählt die Geschichte im Rückblick; alle Zeilen werden mit der KI-Stimme
gesprochen (Gemini, Piper oder Windows-Stimme – was im Launcher unter „KI & Stimme“ eingestellt ist; ist die
Stimme aus, laufen nur die Untertitel). Handlung: `Docs/Handlung.md`, Abschnitt 3.

Die Schritte laufen von oben nach unten. Jeder Schritt hat eine Art (`kind`):

| `kind` | Felder | Was passiert |
|---|---|---|
| `szene` | `scene` | Bildwechsel: `planet` (Osthal), `rolle_zu` (Hologramm-Schriftrolle, verschlossen), `rolle_auf` (die Rolle öffnet sich), `brief` (der Brief groß zum Lesen), `sterne` (Sternenhimmel für Textkarten), `schiff` (das Schiff), `schwarz` |
| `zeile` | `speaker`, `text` | Gesprochene Zeile mit Untertitel. `speaker` wählt die Stimme: `Floki` = Flokis Stimme, jeder andere Name bekommt eine eigene, gleichbleibende Stimme (z. B. `Datenchip`) |
| `brief` | `speaker`, `text` | Ein Absatz des Briefs: wird auf das Hologramm geschrieben und vorgelesen (`\n` = neue Zeile) |
| `name` | – | Der Datenchip fragt, für wen der Brief ist; der Spieler gibt den Namen des Helden ein (genau einmal im Prolog) |
| `karte` | `title`, `speaker`, `text` | Textkarte: Überschrift groß, der Text wird vorgelesen (für Szenen, die nur erzählt werden) |

`{name}` im Text wird zum Namen des Helden. Das geht erst **nach** dem Schritt `name`; davor meldet das Spiel einen Fehler.

**Name des Helden:** 2–20 Zeichen, nur Buchstaben, Leerzeichen, Bindestrich und Apostroph; der erste Buchstabe jedes
Wortes wird groß („renat“ → „Renat“). Er steht im Spielstand (`PlayerName`) und auf dem Knopf „Weiter“ im Launcher.
Alte Spielstände ohne Namen laden weiter; das Spiel sagt dann „Chef“.

**Bedienung im Prolog:** Klick, Leertaste oder Enter – nächste Zeile. **Esc halten** – Prolog überspringen (beim
neuen Spiel wird vorher noch der Name gefragt).

Fehler in der Datei (unbekannte Art, fehlender Text, `{name}` vor dem Schritt `name` …) stehen im Log mit „Prolog:“;
der fehlerhafte Schritt wird übersprungen. `dotnet test` prüft die Datei (`PrologueTests`).

**Bilder** (vom Design, im Ordner `Assets/Ship/`): `world(home).jpeg` (Planet Osthal), `closed.jpeg` (Rolle zu),
`open.jpeg` (Rolle offen), `roll.jpeg` (eine Rolle, für die Öffnen-Bewegung), `List.jpeg` (das Blatt zum Lesen).
Alle auf schwarzem Grund; eine neue Fassung einfach unter demselben Namen ablegen.
