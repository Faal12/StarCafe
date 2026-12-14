# Prolog (`prolog.json`)

Der Prolog läuft beim **neuen Spiel** vor der ersten Schicht (Launcher → „Neues Spiel“), und jederzeit über
„Intro ansehen“ im Launcher. Floki erzählt die Geschichte im Rückblick; alle Zeilen werden mit der KI-Stimme
gesprochen (Gemini, Piper oder Windows-Stimme – was im Launcher unter „KI & Stimme“ eingestellt ist; ist die
Stimme aus, laufen nur die Untertitel). Handlung: `Docs/Handlung.md`, Abschnitt 3.

Die Schritte laufen von oben nach unten. Jeder Schritt hat eine Art (`kind`):

| `kind` | Felder | Was passiert |
|---|---|---|
| `szene` | `scene` | Bildwechsel: `planet` (Osthal), `rolle_zu` (Hologramm-Schriftrolle, verschlossen), `rolle_auf` (die Rolle öffnet sich), `brief` (der Brief groß zum Lesen), `sterne` (Sternenhimmel für Textkarten), `thessk` (Schwarzmarkt: Händler Schnorr hinter dem Ladentisch, Flokis Kiste darauf), `zubehoer` (Headset und Servicerobot kommen dazu), `stumm` (Schnorr klemmt Flokis Lautsprecher ab), `schiff` (das Schiff), `schwarz` |
| `zeile` | `speaker`, `text`, `mood` | Gesprochene Zeile mit Untertitel. `speaker` wählt die Stimme: `Floki` = Flokis Stimme, jeder andere Name bekommt eine eigene, gleichbleibende Stimme (z. B. `Datenchip`, `Schnorr`). `mood`: beim Händler seine Miene (`neutral`, `gierig`, `genervt`); bei Floki `kiste` (spricht aus der Kiste, die Augen leuchten) oder `headset` (nur der Held hört ihn); ohne `mood` erzählt Floki im Rückblick |
| `handel` | – | Der Handel um Floki (`handel.json`, siehe unten). Genau einmal im Prolog |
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

## Der Handel um Floki (`handel.json`)

Auf dem Schwarzmarkt von Thessk feilscht der Held drei Runden lang mit dem Quirr-Händler **Schnorr**. Jede Runde
wählt der Spieler eine Taktik; der Held sagt seinen Satz, Schnorr antwortet (mit Miene), Floki kommentiert aus der Kiste.
Was vom Geld übrig bleibt, sind die **Credits zum Spielstart** (`budget − Preis`, mit den Zahlen unten ₡20–₡90; ohne
Handel, z. B. übersprungen, bleibt es bei ₡50).

| Feld | Bedeutung |
|---|---|
| `budget`, `startPrice`, `floorPrice` | Konto vor dem Kauf (₡330), erster Preis (₡310), niedrigster Preis (₡240). Der Preis steigt nie über den ersten |
| `rounds` | Anzahl der Runden (3) |
| `startAnnoyance` | Wie gereizt Schnorr am Anfang ist (0 ruhig … 3 hat genug); Start 1 = misstrauisch |
| `tactics[]` | `id`, `label` (Knopf), `hint` (Tooltip), `hero` (Satz des Helden), `price` (Änderung), `annoyance` (Änderung), `mood` (Miene danach) |
| `wears: true` | Ab Gereiztheit 2 hört er nicht mehr hin: nur der halbe Nachlass (Mängel aufzählen) |
| `bluff: true` | Klappt nur, solange er ruhig ist (0). Sonst steigt der Preis um `failPrice`, er wird gereizter, Miene `failMood`, Texte aus `failReplies` / `failFloki` |
| `replies[]`, `floki[]` | Schnorrs Antwort und Flokis Kommentar je Runde (1., 2., 3.; der letzte wiederholt sich) |
| `deal` | Schnorrs letzter Satz und Flokis Urteil: `good` (zwei Drittel des möglichen Nachlasses), `ok` (ein Drittel), `bad` |

Die Lösung, auf die Floki anspielt: erst freundlich sein (er beruhigt sich), dann mit Gehen drohen. `dotnet test` prüft
alle 27 Wege durch den Handel (`HaggleTests`).

**Bilder** für Thessk: `Assets/Prolog/Thessk/` (Prompts und Dateinamen: `Docs/Bildprompts_Prolog.md`). Fehlt ein Bild,
zeigt das Spiel einen gezeichneten Platzhalter.

**Bilder** (vom Design, im Ordner `Assets/Ship/`): `world(home).jpeg` (Planet Osthal), `closed.jpeg` (Rolle zu),
`open.jpeg` (Rolle offen), `roll.jpeg` (eine Rolle, für die Öffnen-Bewegung), `List.jpeg` (das Blatt zum Lesen).
Alle auf schwarzem Grund; eine neue Fassung einfach unter demselben Namen ablegen.
