# Bar: „Am Tresen“

Das Herz jeder Schicht. Alles hier ist ohne Code in JSON änderbar.

## So läuft es im Spiel

1. **Gäste kommen** durch die Schleuse, setzen sich (Plätze: Knoten *GuestSeats* in `Tavern.tscn`)
   und zeigen **!** – sie wollen bestellen. Darunter läuft ihre Geduld ab.
2. Hingehen, **E** drücken: Bestellung lesen (wird vorgelesen). **Nachfragen** verrät, was gemeint ist.
   **Bestellung aufnehmen** → der Gast zeigt **…** und wartet auf sein Getränk.
3. An der **Bar** (leuchtender Punkt am Tresen) **E**: Die Ansicht wechselt **hinter den Tresen** (wie ein
   Schreibtisch in *Papers, Please*). Alles liegt mit Physik herum und wird mit der **Maus gezogen**:
   - **Flaschen** stehen auf den Regalen. Über den Shaker halten → sie kippen und **gießen ein** (eine Portion pro Moment, höchstens **4**).
   - **Zubereitung** von Hand: den Shaker greifen und **schütteln** · den **Löffel** im Shaker hin und her = **rühren** ·
     Shaker auf den **Brenner** stellen = **erhitzen** · den **Eiskübel** über den Shaker halten = **auf Eis**.
   - **Servieren:** den Shaker über das **Glas** rechts kippen → das Getränk kommt aufs Tablett (Inventar).
     **Ausgießen:** über der **Spüle** kippen.
   - **Bestellzettel** liegen auf dem Tresen: anklicken = für diesen Gast mixen (roter Punkt). Der Holo-Bildschirm
     oben rechts zeigt Bestellung, Mischung, Geschmack und ob es ein bekanntes Rezept ist.
   - Das **Rezeptbuch** liegt auf dem Tresen: anklicken zum Blättern. Exakte Rezepte werden beim ersten Mal eingetragen.
   - Das Spiel läuft dabei weiter – die Gäste warten nicht ewig. **Esc** = zurück in den Schankraum.
4. Das Getränk liegt jetzt im **Inventar** (Schnellleiste unten). **Tragen ist ein Minispiel:**
   Abruptes Losgehen, Stoppen und Zickzack bringen das Tablett ins Schwappen (Anzeige über der Schnellleiste).
   **Umschalt** = vorsichtig gehen. Mehr Getränke = empfindlicher. Zu viel Schwappen → **verschüttet**:
   Getränk weg, Pfütze für eine Woche auf dem Boden, Floki lästert, die Tat wird gemerkt.
5. Beim Gast **E** = servieren. Serviert wird das **ausgewählte** Getränk der Schnellleiste,
   sonst eins, das für diesen Gast gemixt wurde, sonst irgendeins.
   Der Gast **bezahlt** den Rezeptpreis (Eigenkreation ₡6, schlechtes Getränk die Hälfte, Verstoß gegen die Hausordnung nichts).
   **Bewertung** (0–3 Sterne) → **Trinkgeld** (₡) obendrauf, bei begeisterten/enttäuschten Gästen ±1 Ansehen bei ihrer Fraktion.
6. Wer zu lange wartet, geht verärgert (−1 Ansehen). Geduld in Woche 1: **100 s** bis zur Bestellung, **210 s** bis zum Getränk; jede Woche 5 % weniger (bis 60 %), die Musikbox gibt mehr. Am Schichtende gehen alle; die **Kasse** steht auf dem Schichtende-Bildschirm.

### Bekanntheit und die Gäste des Abends

Wie viele Gäste kommen, entscheidet die **Bekanntheit** der Taverne (0–100, Start 8). Beim Schichtbeginn steht fest, wer heute kommt (`Fame.PlanEvening`):

| Stufe | ab | Gäste am Abend | zugleich |
|---|---|---|---|
| Unbekannt | 0 | 4 | 2 |
| Geheimtipp | 15 | 6 | 3 |
| Bekannt am Kreuzweg | 35 | 8 | 4 |
| Beliebt | 60 | 10 | 5 |
| Legende des Sektors | 85 | 12 | 6 |

- **Konjunktion:** +50 % Gäste, einer mehr zugleich, dichter getaktet. **Leuchtreklame** (`andrang`): +20 % Gäste und kürzere Abstände. **Barhocker** (`gaeste`): mehr zugleich. Nie mehr zugleich als Plätze (*GuestSeats*).
- **Gastrecht unter 40:** Die Taverne gilt als unsicher, 2 Gäste weniger (unter 20: 3 weniger).
- **Drei Wellen:** ein Viertel *Frühe Gäste* (Abstand ≈ 24 s), die Hälfte im *Hauptandrang* (≈ 13 s), ein Viertel *Späte Gäste* (≈ 31 s). Im Stromausfall steht der Abend still.
- **Welche Fraktion:** gewichtet nach Häufigkeit und Ansehen – Feind ×0,15, Misstrauisch ×0,5, Wohlwollend ×1,6, Verbündet ×2,2.
- **Volle Taverne:** Wer keinen Platz findet, wartet an der Tür. Nach 50 s dreht er um (−1 Bekanntheit).
- Sind alle Gäste des Abends gekommen und gegangen, ist **Feierabend**: Zeit, die Schicht zu beenden.

**Mundpropaganda** (zählt am Wochenende, höchstens +8 / −10 pro Woche):

| Was | Bekanntheit |
|---|---|
| perfekter Drink / guter Drink / schlechter Drink | +2 / +1 / −1 |
| Gast verärgert gegangen | −2 |
| Gegen die Hausordnung ausgeschenkt, Gast ohne Grund abgewiesen | −1 |
| Vor der vollen Tür umgedreht | −1 |
| Ereignisse | `fame` im Ausgang, sonst halber Gastrecht-Verlust (siehe `Data/Events/README.md`) |
| Woche ohne gutes Gerede bei Bekanntheit über 40 | −1 (man vergisst schnell) |

**Steuerung:** WASD laufen · Umschalt vorsichtig · E benutzen/reden · 1–8 / Mausrad Schnellleiste · Tab Inventar (Ziehen = umsortieren) · Esc schließen.

## Dateien

### `ingredients.json` – Zutaten

| Feld | Bedeutung |
|---|---|
| `id`, `name`, `description` | wie immer |
| `waerme`, `suesse`, `staerke` | Beitrag zum Geschmack (darf negativ sein, z. B. Kupferbitter −1 Süße) |
| `alcohol` | alkoholisch? (Bestellungen „ohne Alkohol“) |
| `color` | Farbe des Platzhalter-Symbols |
| `price` | Listenpreis pro Portion; eine Flasche = 8 Portionen, der Händler verlangt Listenpreis × seine Faktoren (`Data/Economy/README.md`). `0` = kostenlos, geht nie aus (Eiswasser) |
| `requiresItem` | Zutat ist begrenzt: jede Verwendung verbraucht diesen Gegenstand aus dem Inventar (z. B. Alienschleim) |

### `recipes.json` – Zubereitung & Rezepte

`methods`: Schütteln (+1 Süße), Rühren (+1 Stärke), Erhitzen (+2 Wärme), Auf Eis (−2 Wärme).

`recipes`: **genaue Zutaten** (Reihenfolge egal, doppelte zählen) + **Methode** = benanntes Getränk.

| Feld | Bedeutung |
|---|---|
| `ingredients` | 1–4 Zutaten-IDs |
| `method` | Methoden-ID |
| `price` | Verkaufspreis – das bezahlt der Gast; das Trinkgeld hängt davon ab (perfekt 30 % + 1, gut 15 %) |
| `effects` | Wirkung für spätere Systeme: `wahrheit` (Figuren reden mehr), `beruhigend`, `heilung` (Kampf), `mutig` |

Geschmack eines Getränks = Summe der Zutaten + Methode, jede Achse 0–9.

### `guests.json` – Spezies, Bestellungen, Reaktionen

**Spezies** mit Regeln, die jeder Bestellung übergeordnet sind:
Myrr `maxStaerke: 1`, Ghel `minStaerke: 4`, Quirren `minSuesse: 2`, Vhorren `maxWaerme: 4`.
Verstößt ein Getränk dagegen, gibt es höchstens 25 Punkte und die passende Beschwerde (`tooStrong` usw.).
Gäste bekommen **nie unmögliche Bestellungen** (ein Myrr bestellt keinen Sandsturm).

**Bestellungen** (`orders`):
- `"kind": "rezept"` + `"recipe"` – ein benanntes Getränk.
- `"kind": "geschmack"` + `"min"` / `"max"` (Achsen `waerme`, `suesse`, `staerke`) und/oder `"noAlcohol": true` – Rätsel-Bestellung („Was Warmes, ich hatte einen miesen Tag“).
- `"kind": "ueberraschung"` – irgendein benanntes Rezept.
- `"hint"` – was „Nachfragen“ verrät.

**Reaktionen** je Bewertung: `perfekt` (≥ 90), `gut` (≥ 65), `mittel` (≥ 40), `schlecht`.

## Gedächtnis (Vorarbeit für Phase 4)

Jede Handlung landet als **Tat** im Spielstand – mit Schlagwörtern:
`serviert` (Gast, Spezies, Fraktion, Rezept, Bewertung, Wirkung), `bestellung_aufgenommen`,
`warten_lassen`, `verschuettet`. Später können Ereignisse und Figuren darauf reagieren.

## Wirtschaft

Flaschen im Regal, Lieferant, Wochenkosten, Schulden und Ausbau der Taverne: siehe `Data/Economy/README.md`.
Kurz: Mixen verbraucht Portionen aus den Flaschen (kostet beim Mixen nichts mehr), leere Flaschen beim Lieferanten nachbestellen.
