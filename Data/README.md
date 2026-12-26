# StarCafe – Spielsysteme im Überblick

| Bereich | Wo ändern | Anleitung |
|---|---|---|
| Prolog (Planet, Brief als Hologramm, Name des Helden, erzählte Szenen) | `Data/Story/prolog.json` | `Data/Story/README.md` |
| Ereignisse, Konflikte, Aufgaben | `Data/Events/*.json` | `Data/Events/README.md` |
| Bar: Zutaten, Rezepte, Gäste, Bestellungen | `Data/Bar/*.json` | `Data/Bar/README.md` |
| Gegenstände & Waffen | `Data/Items/items.json` | unten |
| Wirtschaft: Flaschen, Markt (Händler, Angebot/Nachfrage, Marktmeldungen), Wochenkosten, Schulden, Ausbau | `Data/Economy/traders.json`, `market_events.json`, `upgrades.json` | `Data/Economy/README.md` |

## Steuerung

| Taste | Aktion |
|---|---|
| **WASD** | laufen |
| **Umschalt** | vorsichtig gehen (Tablett) |
| **E** | benutzen / reden / bestellen / servieren / Aufzug |
| **Linksklick** | Schlag in Richtung Mauszeiger |
| **Leertaste** | Schlag in Laufrichtung (in Minispielen: Ventil) |
| **Rechtsklick / F** | ausgewählten Gegenstand benutzen (Getränk trinken = heilen) |
| **1–8 / Mausrad** | Schnellleiste |
| **Tab** | Inventar |
| **Esc** | schließen / Pause |

Alle Tasten sind Aktionen in *Projekteinstellungen → Input Map* (`move_*`, `interact`, `walk_careful`, `attack`, `use_item`, `debug_event`) und dort änderbar.

## Decks & Aufzug

Das Schiff hat drei Decks, alle in `Tavern.tscn` (weit auseinander, damit Zeit, Gäste und Ereignisse weiterlaufen):
**Deck 1 Schankraum**, **Deck 2 Wohndeck** (Bett: Schicht beenden; hier wachst du nach einer Ohnmacht auf;
zwei Personalzimmer für später), **Unterdeck Technik** (Hauptgenerator, Rohre, Kisten, Werkzeugkiste mit der
Rohrzange, Flokis Rechenkern, die **versiegelte Tür zum Frachtraum**). Aufzug: **E** am Aufzug, Deck wählen.

**Licht:** Ohne Strom (Stromausfall) ist das ganze Schiff dunkel und du hast eine Taschenlampe.
Im Technikdeck gibt es auch mit Strom nur Notbeleuchtung.

## Kampf (im Stil von Stardew Valley)

- Die Waffe ist der **ausgewählte Platz der Schnellleiste** (ohne Waffe: Fäuste, 1 Schaden).
- Schläge treffen in einem Bogen vor dir, stoßen zurück, zeigen Schadenszahlen.
- **Leben (HP)** und **Energie (EN)** unten rechts. Schläge kosten Energie; sie erholt sich in Ruhe. Ohne Energie: schwächer und langsamer.
- Nach einem Treffer kurz unverwundbar (Blinken).
- **Getränke heilen** (+12 HP, +20 EN), Rezepte mit Wirkung *Heilung* (Glühender Schleimer) viel mehr (+60 HP).
- **Ohnmacht** bei 0 HP: Floki holt dich ins Bett, du verlierst bis zu ₡30, eine laufende Aufgabe scheitert.
- Gäste werden später (Phase 3) nur k.o. geschlagen, Monster sterben.

**Waffen** (`Data/Items/items.json`): `damage`, `cooldown` (Sekunden zwischen Schlägen), `reach` (Reichweite in Pixeln), `knockback`.
Barhockerbein (Start, schnell, schwach) · Rohrzange (Werkzeugkiste im Technikdeck, kräftig, auch zum Reparieren) · Schockstab (Platzhalter).

## Monster (Technikdeck)

| Monster | Verhalten | Tipp |
|---|---|---|
| **Kabelfresser** | klein, schnell, im Schwarm; zittert kurz, dann **Sprung** | nach dem Zittern zur Seite gehen |
| **Rohrkriecher** | sitzt in Rohröffnungen, kommt heraus, **leuchtet auf und spuckt Säure** | nur angreifbar, solange er draußen ist |
| **Brutknoten** | wächst am Generator, **brütet Kabelfresser**, lässt eine **Schockwelle** los (Ring leuchtet vorher auf) | aus dem Ring gehen, wenn er leuchtet; zuerst ihn töten |

Monster lassen **Alienschleim** fallen (fliegt dir zu, wenn du nah bist) – eine Zutat für die Bar.
Code: `Scripts/Combat/Monsters.cs` (Werte wie Leben, Schaden, Geschwindigkeit stehen oben in jeder Klasse).

## Minispiele

| Minispiel | Ablauf | Wo |
|---|---|---|
| **Am Tresen** | Getränke mixen (Geschmacksachsen, Rezepte). Jede Zutat verbraucht eine Portion aus der Flasche (Füllstand und „×12“ an der Flasche, gelb wenn knapp, „leer“) – nachbestellen am **Lieferterminal** links neben dem Tresen (Aktionsrad: Markt & Händler, Vorrat, Taverne ausbauen, Wochenbuch; siehe `Data/Economy/README.md`) | Bar |
| **Tablett** | Getränke tragen: das Tablett mit einem Glas pro Getränk schwebt über dem Wirt, die Flüssigkeit schwappt wie an einer Feder. Losgehen, Anhalten, Abbiegen schubsen sie; im Takt hin und her schaukelt auf, gegen den Schwung beruhigt. Ein normaler Weg zum Tisch verschüttet nichts. Am Rand blinkt der Rand rot („!“) – kurz ruhig halten rettet das Getränk („Gerade noch!“), erst nach 0,3 s über dem Rand ist es weg (Pfütze). **Umschalt** = vorsichtig. Ruhig getragen gibt es beim Servieren **+1 ₡** („Ruhige Hand“) | überall |
| **Taschendiebstahl** | Zifferblatt in zwei Stufen. **Zeit sammeln:** am Gast **Q** halten, der Ring füllt sich; der Kopf des Gastes dreht sich sichtbar, bevor er herschaut („?“) – dann loslassen. Hinter der Marke „ÖFFNEN“ loslassen öffnet die Tasche. **Tasche:** Kleingeld, Geldbeutel, Gegenstände, verdeckte Fächer „?“ liegen um den Ring; Zeigen zeigt die Kosten rot auf dem Ring, Klick oder **1–9** nimmt, **Q**/Esc/Mitte = Hand raus. Die Zeit läuft ab (schneller, wenn er herschaut) – Zeit aus = erwischt. Misstrauen als Auge. Klänge: Stoff, Münzen | Gäste |
| **Schaltkreis** | Leitungsstücke drehen, bis Strom vom Eingang zum Generator fließt; der Strom läuft sichtbar Stück für Stück durch. Maus: Linksklick/Mausrad runter = drehen, Rechtsklick/Mausrad hoch = zurück. Tastatur: Pfeile/WASD wählen, E/Leertaste drehen, Q zurück. **H** = Tipp (markiert ein falsch gedrehtes Stück, kostet 8 s). Rote Stücke sind kaputt, leiten nicht und **sprühen Funken** (Schaden), wenn man Strom hineinleitet. Immer lösbar, 60 s, 1–3 Sterne nach Zügen, Funken und Tipps | Generator |
| **Druckventil** | Manometer mit Nadel, wanderndem grünem Bereich und rotem Gefahrenbereich. Leertaste/Maus halten = das Handrad öffnet das Ventil (nicht sofort, es dreht sich erst auf), Dampf zischt ab. 7 s im grünen Bereich halten (Ring um das Manometer). Die gelbe Lampe blinkt vor einem **Druckstoß**. Über 100 bar = Dampfstoß (Schaden, ein Viertel Fortschritt weg). 50 s, 1–3 Sterne nach Zeit und Dampfstößen | Generator |
| **Schlossknacken** | Vargas Lerchen-Siegel an der versiegelten Tür (Technikdeck), sobald das Siegel aus dem dritten Spant gefunden ist: vier Kupferringe mit Teilen des Lerchen-Wappens. Jeder Ring nimmt über ein Zahnrad den nächsten inneren in die Gegenrichtung mit, der innerste dreht allein – von außen nach innen lösen. Maus: Klick/Mausrad dreht den Ring unter dem Zeiger, Rechtsklick zurück; Tastatur: W/S wählen, A/D drehen; **H** = Hinweis (kostenlos). Kein Zeitdruck, 1–3 Sterne nach Zügen. Danach ist die Tür offen – dahinter der verschlüsselte Speicherkern | Technikdeck |
| **Funkpeilung** | Am Funkgerät hinter der Bar (Aktionsrad „Das Licht peilen“): Frequenz abstimmen (**A/D**, Umschalt = fein, Mausrad oder Ziehen an Knopf/Skala), bis aus dem Rauschen der Rhythmus des Signals wird (Oszilloskop, Piepen); dann die Richtantenne drehen (**Q/E**, Klick in den Peilschirm), bis der Pegel im Grünen steht – der Peilschirm zeichnet eine Keule in Richtung Signal. **Leertaste** (oder PEILEN) halten hält die Peilung fest. Sender des Galaktischen Radios auf der Skala zur Orientierung. Kein Zeitdruck, 1–3 Sterne nach der Zeit. Die erste Peilung zeigt: das Licht sendet aus dem Frachtraum hinter der versiegelten Tür (Flag `licht_gepeilt`) | Schankraum |
| **Andocken** | Am Andockleitstand im Technikdeck (neben dem Aufzug): Dockkamera, das Schiff kommt von selbst näher (durch grüne Leit-Tore, nah am Port langsamer). Mit den Manövrierdüsen (**WASD**/Pfeile, oder linke Maustaste halten = zum Zeiger schieben) das Zielkreuz in den grünen Ring bringen, mit **Q/E** (Mausrad) rollen, bis die Positionslichter waagerecht sind. Strömungen schieben leicht. **Leertaste** (rechte Maustaste) halten = das Schiff wartet. Rechts: Versatz-Schirm mit Drift-Pfeil, Rollen-Anzeige, Abstand. Schief oder seitlich rutschend angestoßen = Abprall (kein Schaden), das Schiff setzt zurück. Kein Zeitdruck, Sterne nach Abprallern (0 = 3, 1–2 = 2). **„Konvoi einweisen“**, wenn der Konvoi der Weitwanderer aufgenommen wurde (Ereignis *Sie fragen nach dem Licht*, Flag `konvoi_wartet`, die Lampe am Leitstand blinkt): drei Schiffe – Wanderkind (flink), Lastträger (träge), Alte Sorge (rollt von selbst); danach Flag `konvoi_angedockt`, Weitwanderer +2 (+3 bei 3 Sternen). **„Anflug üben“** geht immer (ein Schiff, ohne Belohnung) | Technikdeck |

Die Regeln der Generator-Minispiele, des Siegels, der Peilung und des Andockens stehen im Backend (`Backend/StarCafe.Core/Domain/Minigames/`: `CircuitPuzzle`, `PressureValve`, `SealLock`, `RadioFix`, `DockingApproach`, mit Tests),
die Fenster in `Scripts/Minigames/` zeichnen nur. Klänge: `Assets/Audio/Minigames/` (CC0, Kenney).

## Aufgaben

Ein Ausgang eines Ereignisses kann eine **Aufgabe** starten (`"task"`, siehe `Data/Events/README.md`).
Erste Aufgabe: **„Strom wiederherstellen“** (Ereignis *Stromausfall*): Gäste beruhigen (= mehr Zeit),
mit dem Aufzug ins Technikdeck, Brutknoten vernichten, Rohrzange holen, Generator reparieren (Schaltkreis + Druckventil).
Je nachdem, ob du es in der Zeit schaffst, zu spät kommst oder ohnmächtig wirst, gibt es einen anderen Schluss.
Oben links zeigt ein Aufgabenfenster die Schritte und die Zeit.

Neue Aufgabentypen: Klasse wie `Scripts/Tasks/GeneratorTask.cs` anlegen und in `TaskService.Create` eintragen.

## Test-Schalter (nur Editor/Debug)

| Umgebungsvariable | Wirkung |
|---|---|
| `STARCAFE_EVENT=<id>` | Strg+Umschalt+E öffnet genau dieses Ereignis |
| `STARCAFE_OFFLINE=1` | Ereignisse im Offline-Modus (Schlüsselwörter statt KI) |
| `STARCAFE_NO_EVENTS=1` | keine automatischen Ereignisse |
| `STARCAFE_TEST_AUTOWIN=1` | Minispiele gelten nach 1,5 s als gewonnen (für automatische Tests) |
| `STARCAFE_TEST_DEMO=1` | Minispiele spielen sich selbst vor (Schaltkreis Stück für Stück, Ventil wie ein geübter Spieler, Siegel Ring für Ring, Funkgerät stimmt ab und peilt, Andocken steuert den Konvoi ein), für Bildschirmfotos |
