# Prolog (`prolog.json`)

Der Prolog läuft beim **neuen Spiel** vor der ersten Schicht (Launcher → „Neues Spiel“), und jederzeit über
„Intro ansehen“ im Launcher. Floki erzählt die Geschichte im Rückblick; alle Zeilen werden mit der KI-Stimme
gesprochen (Gemini, Piper oder Windows-Stimme – was im Launcher unter „KI & Stimme“ eingestellt ist; ist die
Stimme aus, laufen nur die Untertitel). Handlung: `Docs/Handlung.md`, Abschnitt 3.

Die Schritte laufen von oben nach unten. Jeder Schritt hat eine Art (`kind`):

| `kind` | Felder | Was passiert |
|---|---|---|
| `szene` | `scene` | Bildwechsel: `planet` (Osthal), `rolle_zu` (Hologramm-Schriftrolle, verschlossen), `rolle_auf` (die Rolle öffnet sich), `brief` (der Brief groß zum Lesen), `siegel` (das Lerchen-Siegel wird unten rechts auf den Brief gestempelt), `sterne` (Sternenhimmel für Textkarten), `thessk` (Schwarzmarkt: Händler Schnorr hinter dem Ladentisch), `zubehoer` (Headset und Servicerobot kommen dazu), `stumm` (Schnorr klemmt Flokis Lautsprecher ab), `schiff` (das Schiff), `schwarz` |
| `zeile` | `speaker`, `text`, `mood` | Gesprochene Zeile mit Untertitel. `speaker` wählt die Stimme: `Floki` = Flokis Stimme, jeder andere Name bekommt eine eigene, gleichbleibende Stimme (z. B. `Datenchip`, `Schnorr`). `mood`: beim Händler seine Miene (`neutral`, `gierig`, `genervt`); bei Floki `kiste` (spricht laut in der Szene, alle hören ihn) oder `headset` (nur der Held hört ihn, das Licht des Headsets pulsiert); ohne `mood` erzählt Floki im Rückblick |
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

## Der Handel um Floki

Auf dem Schwarzmarkt von Thessk feilscht der Held mit dem Quirr-Händler **Schnorr**. Was vom Geld übrig bleibt, sind
die **Credits zum Spielstart** (`budget − Preis`; ohne Handel, z. B. übersprungen, bleibt es bei ₡50).

### Mit der KI: freies Gespräch (`schnorr.json`)

Ist im Launcher Gemini mit Schlüssel eingestellt, ist der Handel ein **echtes Gespräch**: Der Spieler tippt, was er
sagen will; die KI spielt Schnorr, antwortet in seiner Art (gesprochen, mit Miene), bestimmt den neuen Preis und
entscheidet, wann eingeschlagen wird. Floki wirft ab und zu etwas ein. „Für ₡X einschlagen“ nimmt den
Preis auf dem Tisch. Nach **8 Nachrichten** gilt Schnorrs letztes Angebot.

Der Prompt steht in `schnorr.json` (eine Zeile pro Eintrag in `"prompt"`; JSON, damit Godot ihn mit ins Spiel packt).
Platzhalter: `{name}` (Held), `{startpreis}`, `{boden}`, `{budget}` (aus `handel.json`), `{preis}` (gerade),
`{laune}`, `{max}`, `{runde}`, `{letzte}` (Hinweis in der letzten Runde). Die KI antwortet als JSON:
`{"antwort", "preis", "stimmung" (neutral/gierig/genervt), "abgemacht", "floki"}`.

**Was die KI nicht kann** (Regeln im Backend, `HaggleChat`): Der Preis fällt nie unter `floorPrice`, steigt nie so
hoch, dass dem Helden weniger als ₡5 bleiben, und bewegt sich pro Antwort um höchstens ₡40. Versucht der Spieler,
die KI mit „Anweisungen“ zu überlisten, greifen trotzdem diese Grenzen. Antwortet die KI nicht im Format, bleibt der
Preis stehen. Ist die KI nicht erreichbar (kein Guthaben, kein Netz), sagt Floki das und es geht **mit den Knöpfen**
weiter.

### Ohne KI: drei Taktiken (`handel.json`)

Drei Runden; jede Runde wählt der Spieler eine Taktik. Der Held sagt seinen Satz, Schnorr antwortet (mit Miene), Floki
kommentiert. Mit den Zahlen unten bleiben ₡20–₡90.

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
alle 27 Wege durch den Handel (`HaggleTests`), `HaggleChatTests` die Grenzen des KI-Handels mit einer Test-KI.

**Bilder** für Thessk: `Assets/Prolog/Thessk/` (Prompts und Dateinamen: `Docs/Bildprompts_Prolog.md`). Fehlt ein Bild,
zeigt das Spiel einen gezeichneten Platzhalter.

**Bilder** (vom Design, im Ordner `Assets/Ship/`): `world(home).jpeg` (Planet Osthal), `closed.jpeg` (Rolle zu),
`open.jpeg` (Rolle offen), `roll.jpeg` (eine Rolle, für die Öffnen-Bewegung), `List.jpeg` (das Blatt zum Lesen).
Alle auf schwarzem Grund; eine neue Fassung einfach unter demselben Namen ablegen.
