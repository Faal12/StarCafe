# Wirtschaft

Regeln: `Backend/StarCafe.Core/Domain/Economy/` (`Economy`, `BarStock`, `TavernUpgrades`). Das Frontend fragt nur über `StarCafeGame` nach.

**Im Spiel:** das **Lieferterminal** im Schankraum links neben dem Tresen (Aktionsrad: *Vorrat & Lieferant*, *Taverne ausbauen*, *Wochenbuch*).
Die Lampe blinkt gelb, wenn eine Flasche knapp wird, rot, wenn die Kasse im Minus ist. Gekaufte Ausbauten stehen danach sichtbar im Schankraum.

## Geldfluss einer Woche

| Was | Wann | Betrag |
|---|---|---|
| **Verkauf** | beim Servieren | Rezeptpreis (`price` in `Data/Bar/recipes.json`), Eigenkreation ₡6; schlechtes Getränk (unter 40 Punkte) die Hälfte; Verstoß gegen die Hausordnung nichts |
| **Trinkgeld** | beim Servieren | perfekt: 30 % des Preises + 1, gut: 15 %, sonst nichts; „Ruhige Hand“ +1 |
| **Einkauf** | am Lieferterminal | Flasche = 8 Portionen × Portionspreis (`price` in `Data/Bar/ingredients.json`) |
| **Fixkosten** | Schichtende | Liegegebühr ₡30, Energie ₡10, dazu der Unterhalt der Ausbauten |
| **Ausbau** | am Terminal | einmaliger Preis |
| **Strafen** | jederzeit | Bußgeld der Hafenaufsicht (Hausordnung), Zinsen auf Schulden |

Der **Wochenbericht** auf dem Schichtende-Bildschirm zeigt die Kasse nach diesen Gruppen (`LedgerCategory`).

## Flaschen und Lieferant

- Jede gekaufte Zutat (Preis > 0, kein `requiresItem`) steht als **Flaschen** im Regal; Mixen verbraucht eine Portion je Zutat.
- Neues Spiel: **2 Flaschen** von allem. Regalplatz: **6 Flaschen** je Zutat (inklusive Bestellungen).
- **Bestellen:** normal kommt die Ware mit der **Nachtlieferung** am Schichtende; **Express** steht sofort im Regal, kostet aber +50 %.
- Bezahlt wird sofort. **Kein Kredit:** wer nicht genug Credits hat, kann nichts bestellen.
- Eiswasser ist kostenlos und geht nie aus; Alienschleim bleibt ein Gegenstand aus dem Technikdeck.

## Schulden

Feste Kosten (Liegegebühr, Energie, Unterhalt, Bußgelder) werden immer abgebucht – die Kasse darf dabei **ins Minus** gehen.

- Endet eine Woche im Minus: **10 % Zinsen** (mindestens ₡2), Hinweis der Hafenverwaltung.
- Ab der **3. Woche in Folge** im Minus: jede Woche **−5 Gastrecht** („Schulden bei der Hafenverwaltung“), bis die Kasse wieder im Plus ist.
- Einkäufe und Ausbau gehen nur mit Guthaben.

## `upgrades.json` – Ausbau der Taverne

| Feld | Bedeutung |
|---|---|
| `id`, `name`, `description` | wie immer |
| `price` | einmaliger Preis |
| `upkeep` | Unterhalt pro Woche (Fixkosten) |
| `effect` | `gaeste` (mehr Gäste gleichzeitig, Wert = Anzahl), `geduld` (Geduld × (1 + Wert)), `andrang` (Gäste kommen schneller: Wartezeit × (1 − Wert), höchstens halbiert), `einkauf` (Flaschen billiger um Wert), `trinkgeld` (Trinkgeld × (1 + Wert)) |
| `value` | Stärke der Wirkung (0.2 = 20 %) |
| `requires` | optional: anderer Ausbau, der vorher gekauft sein muss |

Gleiche Wirkungen addieren sich. Unbekannte Wirkungen oder doppelte IDs werden beim Laden übersprungen (Warnung im Log).

Im Spielstand stehen Flaschen, offene Bestellungen, gekaufte Ausbauten und die Wochen im Minus (`SaveData.Economy`; fehlt es in alten Spielständen, gibt es die Startflaschen).

**Noch offen:** Reparaturen nach Schlägereien, Bestechung (Phase 3), Strafen der Sternenwacht (Phase 4), Löhne für Personal (Akt II), Verkauf von Gegenständen.
