# Fraktions-Symbole – Briefing für das Design

Für jede Fraktion brauchen wir **ein Symbol als Outline** (nur Linien, keine Flächen). Es erscheint im Spiel klein
(Gästekarte, Ansehen-Anzeige, Radio, Ereignisse), muss also auch bei **32 px** noch erkennbar sein.

## Vorgaben für alle Symbole

- **Stil:** Outline, eine Linienstärke für alle Symbole (ca. 6–8 % der Bildbreite), runde Linienenden, keine Füllungen, kein Text.
- **Farbe:** einfarbig weiß auf transparentem Grund (eingefärbt wird im Spiel).
- **Format:** quadratisch, 512 × 512 px, PNG mit Transparenz (gern zusätzlich SVG), Motiv mit ca. 10 % Rand.
- **Form:** einfache, klare Silhouette; höchstens 2–3 Elemente pro Symbol. Alle acht sollen wie **eine Familie** aussehen.
- **Welt:** Sci-Fi-Cantina auf einem Raumschiff, komisch und abenteuerlich – **eigene Welt**, keine Anlehnung an bekannte Logos (Star Wars o. Ä.).
- **Dateinamen:** `fraktion_<id>.png` (IDs siehe Tabelle), Ablage in `Assets/Factions/`.

## Die zwei Großmächte

| ID | Fraktion | Wer sie sind | Ideen für das Symbol |
|---|---|---|---|
| `imperium` | **Das Imperium** (Ordanisches Imperium) | Große, straff geführte Zentralmacht: Ordnung, Lizenzen, Kontrolle. Streng, symmetrisch, kalt. | Strenge, symmetrische Form: Krone oder Stern in einem Sechseck/Schild, gerade Kanten, wirkt wie ein Siegel oder Stempel |
| `rebellen` | **Die Rebellen** (Bund der Freien Häfen) | Loses Netzwerk aus Zellen, Schmugglern, Deserteuren und Flüchtlingen. Arm, idealistisch, chaotisch. | Asymmetrisch, „von Hand“: zerbrochene Kette, Funke/Flamme, offener Ring mit Lücke, Stern aus verbundenen Punkten (Netzwerk) |

Imperium und Rebellen sind Feinde – die Symbole sollen **sichtbar gegensätzlich** wirken (streng/symmetrisch gegen frei/unruhig).

## Die sechs lokalen Gruppen

| ID | Fraktion | Wer sie sind | Ideen für das Symbol |
|---|---|---|---|
| `silberkiel` | **Silberkiel-Gilde** – Handel | Größte Handelsmacht am Knoten. Förmlich, gepflegt, zahlungskräftig. | Schiffskiel/Bug eines Frachters, kombiniert mit Münze oder Waage; elegant, gepflegt |
| `grauehaende` | **Die Grauen Hände** – Schmuggler | Familienähnliches Syndikat; charmant, großzügig, gefährlich. | Offene Hand (oder zwei Hände, die etwas weiterreichen), Handfläche mit Auge oder Schlüssel; leicht verschwörerisch |
| `sternenwacht` | **Die Sternenwacht** – Zoll & Grenzpatrouille | Örtliche Ordnungsmacht des Imperiums. Pflichtbewusst, unterbesetzt, nicht unbestechlich. | Stern mit Auge oder Fernrohr, Abzeichen/Marke, Schranke; verwandt mit dem Imperium-Symbol, aber kleiner/schlichter |
| `funkenwerkstatt` | **Die Funkenwerkstatt** – Technik & Robotik | Tüftlerkollektiv aus Mechanikern und Robotikern. Chaotisch, begeisterungsfähig. | Zahnrad mit Funke/Blitz, Schraubenschlüssel, kleiner Roboterkopf; verspielt |
| `weitwanderer` | **Die Weitwanderer** – Nomadenflotten | Familien, die in Konvois durch die Galaxis ziehen. Wenig Geld, viele Geschichten, langes Gedächtnis. | Drei kleine Schiffe hintereinander (Konvoi), Kompass, Laterne/Licht (sie „fragen nach dem Licht“), Bogen einer Route |
| `soeldner` | **Die Söldner** (Freilanzen) | Freie Kämpfer, Kopfgeldjäger, Ex-Soldaten aller Seiten. Rau, ehrlich, käuflich – aber verlässlich. | Gekreuzte Lanzen oder Klingen, Helm, Münze mit Kerbe (Kopfgeld); rau, kantig |

## Vorlage für einen Bild-Generator (pro Fraktion anpassen)

> Minimal outline icon, single consistent line weight, white lines on transparent background, no fill, no text,
> flat vector style, sci-fi space cantina setting, centered, square. Motif: **&lt;Symbol-Idee aus der Tabelle&gt;**.
> Mood: **&lt;2–3 Eigenschaften aus „Wer sie sind“&gt;**. Readable at 32 px.

Beispiel Silberkiel-Gilde: *Motif: the keel of a cargo ship merged with a coin. Mood: formal, wealthy, elegant.*

Rückfragen zur Handlung: `Docs/Handlung.md`, Kapitel 6.
