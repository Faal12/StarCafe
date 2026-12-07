# Wirtschaft

Regeln: `Backend/StarCafe.Core/Domain/Economy/` (`Economy`, `BarStock`, `Market`, `TavernUpgrades`). Das Frontend fragt nur über `StarCafeGame` nach.

**Im Spiel:** das **Lieferterminal** im Schankraum links neben dem Tresen (Aktionsrad: *Markt & Händler*, *Vorrat*, *Taverne ausbauen*, *Wochenbuch*).
Die Lampe blinkt gelb, wenn eine Flasche knapp wird, rot, wenn die Kasse im Minus ist. Gekaufte Ausbauten stehen danach sichtbar im Schankraum.

## Geldfluss einer Woche

| Was | Wann | Betrag |
|---|---|---|
| **Verkauf** | beim Servieren | Rezeptpreis (`price` in `Data/Bar/recipes.json`), Eigenkreation ₡6; schlechtes Getränk (unter 40 Punkte) die Hälfte; Verstoß gegen die Hausordnung nichts |
| **Trinkgeld** | beim Servieren | perfekt: 30 % des Preises + 1, gut: 15 %, sonst nichts; „Ruhige Hand“ +1 |
| **Einkauf** | am Lieferterminal | Preis des Händlers, siehe „Markt“ |
| **Fixkosten** | Schichtende | Liegegebühr ₡30, Energie ₡10, dazu der Unterhalt der Ausbauten |
| **Ausbau** | am Terminal | einmaliger Preis |
| **Strafen** | jederzeit | Bußgeld der Hafenaufsicht (Hausordnung), Zinsen auf Schulden |

Der **Wochenbericht** auf dem Schichtende-Bildschirm zeigt die Kasse nach diesen Gruppen (`LedgerCategory`).

## Flaschen im Regal

- Jede gekaufte Zutat (Preis > 0, kein `requiresItem`) steht als **Flaschen** im Regal; Mixen verbraucht eine Portion je Zutat.
- Neues Spiel: **2 Flaschen** von allem. Regalplatz: **6 Flaschen** je Zutat (inklusive Bestellungen).
- Gekauft wird auf dem **Markt** bei den Händlern der Fraktionen (nächster Abschnitt). Normal kommt die Ware mit der **Nachtlieferung** am Schichtende; **Express** (nur wo der Händler es anbietet) steht sofort im Regal.
- Bezahlt wird sofort. **Kein Kredit:** wer nicht genug Credits hat, kann nichts bestellen.
- Eiswasser ist kostenlos und geht nie aus; Alienschleim bleibt ein Gegenstand aus dem Technikdeck.

## Markt: Händler, Angebot und Nachfrage

Regeln: `Backend/StarCafe.Core/Domain/Economy/Market.cs`. Am Kreuzweg handeln sieben Händler, jeder gehört zu einer Fraktion (`traders.json`):

| Händler | Fraktion | Besonderheit |
|---|---|---|
| Kontor Kraal & Töchter | Silberkiel | führt **alles**, immer da, Express +50 %, etwas teurer |
| Der Graue Markt | Graue Hände | Schnaps und Bitter **billig**, aber **Schmuggelware**: jede Bestellung Fahndung +3, die Nachtlieferung kann **beschlagnahmt** werden (5 % + Fahndung ÷ 250, höchstens 50 %) |
| Konvoi der Weitwanderer | Weitwanderer | Gewürze, Tee, Algen billig – nur in **55 %** der Wochen am Kreuzweg |
| Imperiale Intendantur | Imperium | Perlwein billig, Express +30 %; wer hier kauft, verliert bei den Rebellen (−1 pro Woche mit Einkauf) |
| Tarns Nachschubnetz | Rebellen | Kaldor-Ware billig, verkauft **erst ab Ansehen 20**; kleiner Laderaum, Fahndung +1, kostet beim Imperium |
| Dahls Kantinenlager | Söldner | Bier und Schnaps, **großer Laderaum**, kein Express |
| Pixis Drohnenpost | Funkenwerkstatt | kleines Sortiment, dafür **Express fast umsonst** (+15 %) |

**Preis einer Flasche** = Listenpreis (Portionspreis × 8) × alle Faktoren – das Terminal zeigt jeden einzeln:

| Faktor | Wirkung |
|---|---|
| Händlerpreis | Wert aus `goods` (0.7 = 30 % unter Liste) |
| Marktlage | (Nachfrage ÷ Angebot)^0.7, zwischen ×0.55 und ×1.9 – für alle Händler gleich |
| Laderaum | leerer Laderaum bis +35 % (Knappheit); jede Woche füllt der Händler um `restock` × Angebot auf |
| Ansehen bei der Fraktion | Ansehen +100 = −25 %, −100 = +25 %; unter `minStanding` verkauft er gar nicht |
| Kundschaft | pro ₡8 Einkauf ein Treuepunkt (0–100) → bis −10 %; Wochen ohne Einkauf kosten 3 Punkte. Stufen: Neukunde, Kunde (10), Stammkunde (40), Geschäftsfreund (75) |
| Schlüsselfigur tot | +20 %, der Händler füllt nur halb so schnell auf |
| Markt-Wirkungen | aus Entscheidungen in Ereignissen und aus Marktmeldungen, siehe unten |
| Kühllager | Ausbau, −15 % |
| Express | Zuschlag des Händlers |

**Angebot und Nachfrage** jeder Ware bewegen sich jede Woche: sie streben zurück zur Mitte, wackeln ein wenig, jede gekaufte Flasche erhöht die Nachfrage (+0,03), in der **Konjunktion** ist Alkohol gefragt (+0,25). Der Verlauf der letzten 12 Wochen steht im Terminal als Kurve.

**Beziehung:** Einkaufen macht dich zum Kunden (Treue), je ₡60 in einer Woche gibt es +1 Ansehen bei der Fraktion (höchstens +2 pro Händler und Woche). `rival` kostet Ansehen bei einer anderen Fraktion (einmal pro Woche mit Einkauf), `wanted` erhöht die Fahndung.

### `traders.json`

| Feld | Bedeutung | Standard |
|---|---|---|
| `id`, `name`, `owner`, `description` | Kennung, Name des Geschäfts, Ansprechpartner, Beschreibung | – |
| `faction` | Fraktion (`Imperium`, `Rebellen`, `Soeldner`, `Silberkiel`, `GraueHaende`, `Sternenwacht`, `Funkenwerkstatt`, `Weitwanderer`) | Pflicht |
| `emblem` | 1–2 Buchstaben im Wappen | Anfang des Namens |
| `goods` | Zutat-Id → Preisfaktor | Pflicht |
| `capacity`, `restock` | Flaschen je Sorte im Laderaum, Nachschub pro Woche | 6, 2 |
| `minStanding` | darunter kein Handel | −60 |
| `presence` | Chance, in einer Woche da zu sein (1 = immer) | 1 |
| `express` | Zuschlag für Express (0.5 = +50 %); fehlt = kein Express | kein Express |
| `wanted` | Schmuggel: Fahndung je Bestellung, Lieferungen können beschlagnahmt werden | 0 |
| `rival` | Fraktion → Ansehen-Änderung in jeder Woche mit Einkauf | keine |
| `greetings` | Satz des Händlers je Ansehen-Stufe (`Feind`, `Misstrauisch`, `Neutral`, `Wohlwollend`, `Verbuendet`) | `Neutral` |

### Markt-Wirkungen (`market` in Ereignissen, `effects` in Marktmeldungen)

| Feld | Bedeutung |
|---|---|
| `trader` / `faction` / `good` | wen es trifft: einen Händler, alle Händler einer Fraktion, eine Ware (allein: überall; mit Händler/Fraktion: nur dort). Alles leer = alle |
| `price` | Preis-Änderung, `0.2` = +20 %, `-0.15` = −15 % |
| `supply`, `demand` | Angebot / Nachfrage der Ware ändern (z. B. `-0.5` = Missernte) |
| `embargo` | `true`: verkauft dir nichts (mit `good`: nur diese Ware nicht) |
| `present` | `true`: der Händler ist sicher am Kreuzweg (Konvoi) |
| `weeks` | wie lange (mindestens 1) |
| `text` | Zeile für Laufband und Ereignis-Ergebnis; leer = das Spiel schreibt eine |

Entscheidungen in Ereignissen wirken so auf den Markt, z. B. *Die neue Abgabe* verweigert → die Intendantur sperrt dich 3 Wochen; *Ein Zimmer ohne Fragen* vermietet → Grauer Markt −20 % für 6 Wochen. Das Ergebnis-Fenster des Ereignisses zeigt die Folgen als „Markt: …“.

### `market_events.json` – Marktmeldungen

Zu Wochenbeginn kommt mit 45 % Chance eine neue Meldung (höchstens zwei laufen gleichzeitig, keine doppelt): `id`, `title`, `text` (Laufband), `weight`, `minWeek`, `effects` (Liste wie oben). Beispiele: Missernte auf Ysmera, Streik in den Minen von Kaldor, ein großer Konvoi naht, verschärfte Zollkontrollen.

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
| `effect` | `gaeste` (mehr Gäste gleichzeitig, Wert = Anzahl), `geduld` (Geduld × (1 + Wert)), `andrang` (mehr Gäste am Abend: + Wert × Gäste der Bekanntheitsstufe, und sie kommen schneller: Abstand × (1 − Wert), höchstens halbiert), `einkauf` (Flaschen billiger um Wert), `trinkgeld` (Trinkgeld × (1 + Wert)) |
| `value` | Stärke der Wirkung (0.2 = 20 %) |
| `requires` | optional: anderer Ausbau, der vorher gekauft sein muss |

Gleiche Wirkungen addieren sich. Unbekannte Wirkungen oder doppelte IDs werden beim Laden übersprungen (Warnung im Log).

Im Spielstand stehen Flaschen, Lieferungen je Händler, gekaufte Ausbauten, die Wochen im Minus und der ganze Markt – Laderäume, Treue, Angebot/Nachfrage, Preisverlauf, laufende Wirkungen (`SaveData.Economy`; fehlt es in alten Spielständen, gibt es die Startflaschen und einen frischen Markt).

**Noch offen:** Reparaturen nach Schlägereien, Bestechung (Phase 3), Strafen der Sternenwacht (Phase 4), Löhne für Personal (Akt II), Verkauf von Gegenständen.
