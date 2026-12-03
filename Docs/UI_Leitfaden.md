# Leitfaden für Oberfläche & Grafik (Frontend)

Für alle, die am Aussehen arbeiten: Menüs, HUD, Fenster, Platzhalter durch echte Grafik ersetzen.
Spiellogik und Inhalte (Ereignisse, Rezepte …) stehen in `Data/README.md`.

## Grundsätze

- **Oberflächen werden im Code gebaut**, nicht als Szene (siehe README, „Arbeiten im Team“). Jedes Fenster ist eine
  Klasse in `Scripts/Ui/` (bzw. `Scripts/Minigames/`), die ihre Knoten in `Build…()`-Methoden anlegt.
- **Bildschirmgröße:** 1152 × 648, Stretch-Modus `canvas_items`, Seitenverhältnis `expand`.
- **Schrift:** `UiTheme.BodyFont`, `HeadingFont`, `TitleFont` (`Scripts/Ui/UiTheme.cs`).
- **Logik bleibt getrennt:** Fenster lesen Zustände (`PlayerState`, `EventService`, `TaskService` …) und rufen Methoden auf –
  sie speichern selbst nichts. Wer nur das Aussehen ändert, muss die Logik nicht anfassen.

## Zwei Stile

| Stil | Wo | Datei |
|---|---|---|
| **Holo** (neu): dunkles Glas, dünne türkise Linien, sanftes Leuchten, kleine Großbuchstaben | Inventar, Bar, Bestellung, Aufzug, Minispiele, Kampf-HUD, Aufgaben | `Scripts/Ui/Holo.cs` |
| **Taverne** (bestehend): warmes Bernstein | Launcher, Pause, Einstellungen, Ereignis-Fenster, Schichtende | `Scripts/Ui/UiTheme.cs`, `UiKit.cs` |

`Holo.cs` ist der Baukasten: Farben (`Glass`, `Line`, `Accent`, `Warm`, `Sweet`, `Strong` …), `Panel()`, `Slot()`,
`Button()`, `Caption()`, `Text_()`, `Icon()` (Platzhalter-Symbol), `ItemIcon()`, `AxisBar()`.
**Farben/Abstände dort ändern = überall geändert.**

## Fenster und Ebenen

| Klasse | Zeigt | CanvasLayer |
|---|---|---|
| `GameHud` | Datum, Konjunktion, Bekanntheit (Sterne, Stufe, Balken `FameMeter`), Gäste des Abends, Schichtende-Bildschirm (Wochenbuch, Markt, Bekanntheit, Radio, Gerüchte; scrollt, wenn er zu lang wird) | 20 |
| `InventoryHud` | Schnellleiste, Credits (rot im Minus), Hinweise („+₡12“), Inventar (Tab) | 15 |
| `SupplyWindow` (`Scripts/Ui/SupplyWindow.cs`, im Code gebaut) | Lieferterminal: Laufband „MARKT LIVE“ (`MarketTicker`) unter den Reitern; Reiter **Markt & Händler** (`Scripts/Ui/MarketView.cs`: links die Händler mit Wappen, Ansehen-Balken und Preis-Chip; in der Mitte der gewählte Händler mit Gruß, Fakten, Sperr-Banner, laufenden Folgen und seinen Waren samt Laderaum, Verlauf, „+1“ / „Express“; rechts die gewählte Ware mit Preiskurve, Angebot/Nachfrage, allen Angeboten und dem Preisaufbau), **Vorrat** (Regal je Sorte mit bestem Angebot, „+1“ beim günstigsten Händler, „Markt ›“, „Heute Nacht kommt“), **Ausbau** (Karten mit Wirkung, Preis, Unterhalt), **Wochenbuch** (Kasse der Woche nach Gruppen, letzte Buchungen, letzte Woche, Schulden-Warnung). Hält das Spiel an. `SupplyWindow.OpenMarket(host, händler, ware)` öffnet den Markt auf einer Ware. Das Gerät im Schankraum: `Scripts/World/SupplyTerminal.cs` (Preiskurve auf dem Schirm, „!“ bei neuen Marktmeldungen) | 29 |
| `CombatHud` | Leben/Energie, roter Treffer-Rand, Aufgabenfenster | 14 |
| `PickpocketHud` (`Scenes/Ui/PickpocketHud.tscn`) | Taschendiebstahl: gezeichnetes Zifferblatt `PocketDial` (Kopf des Gastes, Zeit-Ring mit Marke, Beute-Marken um den Ring mit Kosten-Vorschau, Misstrauens-Auge; mittig zentriert über der Schnellleiste), Warnung, Flokis Flüstern; wird beim ersten Mal geladen (Taste **Q** am Gast) | 26 |
| `GuestChatPanel` (`Scenes/Ui/GuestChat.tscn`) | Plaudern mit einem Gast: Chat, Eingabe, Stimmung, „Bestellung erklärt“; wird beim ersten Mal geladen | 29 |
| `ActionWheel` (`Scripts/Ui/ActionWheel.cs`) | **Aktionsrad** über dem Wirt (Kind des Spielers, im Code gezeichnet): kleines „E“-Abzeichen, auf E das Rad mit allen Aktionen | Welt (Z 4095) |
| `TrayBalance` / `TrayView` (Bar) | Tablett mit einem Glas pro Getränk über dem Kopf des Wirts (Weltraum, Z 4090): Flüssigkeit schwappt, Tropfen, roter Rand am Überlaufen, „Gerade noch!“ | – |
| `BarCounterView` (`Scripts/Ui/BarCounter/`, Szene `Scenes/Ui/BarCounter.tscn`) | Ansicht hinter dem Tresen: Regale, Shaker, Werkzeuge, Zettel, Rezeptbuch – mit Physik in eigenem `SubViewport`; Holo-Anzeige, aufgeschlagenes Buch | 28 |
| `OrderPanel` | Bestellung / Bewertung am Tisch | 28 |
| `EventPanel` | Ereignis als Gespräch (Chat, Ausgänge, Floki) | 30 |
| `DockingGame` | Minispiel Andocken: Dockkamera der Schleuse (`DockCamera`: Sterne, Leit-Tore, Schiff von vorn mit Andockring, Zielkreuz und Positionslichtern, Düsenwolken) und Instrumente (`DockPanel`: Versatz-Schirm, Rollen-Anzeige, Abstandsband, Konvoi-Liste). Der Leitstand im Technikdeck: `Scripts/World/DockConsole.cs` | 32 |
| `RadioGame` | Minispiel Funkpeilung: Funkgerät mit Peilschirm (Keule aus Pegel-Punkten), Frequenzskala mit Sendern, Oszilloskop, Pegel-Instrument, Knöpfe; Rauschen und Piepen im Code erzeugt (`RadioSound`). Das Gerät im Schankraum: `Scripts/World/ShipRadio.cs` | 32 |
| `SealLockGame` | Minispiel Schlossknacken: Kupfer-Siegel mit Ringen und Lerchen-Wappen (selbst gezeichnet in `SealBoard._Draw`, Wappen aus `Geometry2D` in Ringstücke geschnitten) | 32 |
| `CircuitGame` / `PressureGame` | Minispiele Schaltkreis / Druckventil (selbst gezeichnet in `CircuitBoard._Draw` / `PressureGauge._Draw`; gemeinsamer Rahmen, Sterne, Schrauben, Blitze, Wackeln in `MinigameShell.cs`) | 32 |
| `DeckManager` | Aufzug-Menü, Abblende beim Deckwechsel | 40 |
| `PauseMenu` | Pause | 100 |
| `DialogueController` (Szene) | Gespräch mit Floki, Porträts | Szene `Tavern.tscn` → `DialogueUI` |
| `PrologScreen` (`Scripts/Story/PrologScreen.cs`, Szene `Prolog.tscn`) | Prolog beim neuen Spiel und über „Intro ansehen“ im Launcher: Planet Osthal, Hologramm-Schriftrolle vom Datenchip (Namenseingabe „Für wen ist dieser Brief bestimmt?“), die Rolle öffnet sich (zwei Rollen-Bilder fahren auseinander, ein Shader gibt das Blatt dazwischen frei), der Brief wird geschrieben und vorgelesen, danach Textkarten. Drehbuch: `Data/Story/prolog.json` (`StarCafeGame.PrologueSteps`), Stimme: `TtsService.PrepareAsync` (drei Zeilen im Voraus). Bilder in `Assets/Ship/` (schwarzer Grund wird im Shader durchsichtig) | eigene Szene |
| `ThesskStage` (`Scripts/Story/ThesskStage.cs`, im Prolog) | Schwarzmarkt von Thessk in 2.5D: Markt, Händler Schnorr (drei Mienen), Ladentisch, Headset (sein Licht pulsiert, wenn Floki darüber spricht) und ausgeschalteter Servicerobot als Zugabe. Floki selbst ist nur zu hören. Die Ebenen folgen der Maus verschieden schnell. Bilder `Assets/Prolog/Thessk/` (Prompts: `Docs/Bildprompts_Prolog.md`); Grün wird im Shader durchsichtig, fehlende Bilder ersetzt ein gezeichneter Platzhalter | im Prolog |
| `HagglePanel` (`Scripts/Story/HagglePanel.cs`, im Prolog) | Handel um Floki im Hologramm-Stil: Preis (zählt hoch/runter), Konto, Schnorrs Laune, Runde. Mit KI ein Chat (`HaggleChat`: Eingabe, Verlauf, „Für ₡X einschlagen“), ohne KI drei Taktik-Knöpfe (`Haggle`) | im Prolog |

Fenster, die das Spiel anhalten, setzen `GetTree().Paused = true` und laufen selbst mit `ProcessMode = Always`.

## Platzhalter → echte Grafik

| Was | Wo eintragen |
|---|---|
| **Gegenstands-Symbole** (Schnellleiste, Inventar, Aufheben) | `Data/Items/items.json` → `"texture": "res://…png"` (sonst farbige Kachel mit Buchstaben) |
| **Gegenstände und Figuren als Folgen von Ereignissen** (Stuhl, Kerzen, Nomadenkind …) | `Data/Events/*.json` → in `world` `"texture"` setzen (sonst beschrifteter Kasten / Figur) |
| **Held: Größe und Laufen** | `Scripts/Player/Player.cs`: Größe über `Player.SpriteScale` (1.1 ≈ 157 px, passend zu Tischen und Stühlen; Tablett, Aktionsrad und Schlaghöhe folgen über `HeadTop`/`ChestHeight`). Seitwärts: `player_walk_1.png …` (nach rechts, links wird gespiegelt; bis 8 Bilder, derzeit 6 – zwei Schritte pro Zyklus, das Spiel passt das Tempo an die Bildzahl an). **Nach vorn/hinten laufen:** `Assets/Sprites/Player/player_walk_down_1.png …` und `player_walk_up_1.png …` (je bis 8 Bilder, 108 × 156, Füße unten am Bildrand) ablegen – das Spiel nimmt sie von selbst; ohne sie zeigt er Vorder-/Rückansicht mit Wippen |
| **Gäste** (Spezies × Fraktion) | `Scripts/Guests/Guest.cs` → `_Ready()` (nutzt `WorldStage.BuildCharacterPlaceholder`) – hier später Sprites je Spezies |
| **Monster** | `Scripts/Combat/Monsters.cs` → `BuildLook()` je Monster (`Blob(...)`) |
| **Technikdeck / Wohndeck** (Generator, Rohre, Kisten, Bett, Aufzug …) | `Scripts/Decks/TechnikDeck.cs`, `WohnDeck.cs` (`DeckBuilder.Block`, `DeckBuilder.Floor`) – Kästen durch Sprites ersetzen |
| **Sprecher in Ereignissen** (Karte mit Anfangsbuchstabe) | `Scripts/Ui/EventPanel.cs` → `_portrait`; Ereignisse haben `speaker.placeholder` |
| **Floki** | fertig: `Assets/Characters/Floki/` – Körper + 4 Augen-Ebenen (gleiche Leinwand), `floki_world.png` für den Schankraum. Neue Mimik: Bild ablegen, in `Resources/Npc/Floki.tres` unter *Emotions* eintragen |
| **Launcher-Hintergrund & Schiff** | `Assets/Art/pastel_background.png`, `spaceship.png` (`Scripts/Launcher/LauncherScreen.cs`) |
| **Bar: Flaschen, Shaker, Eiskübel, Löffel, Zettel, Buch** | `Scripts/Ui/BarCounter/BarProps.cs` – jedes Teil zeichnet sich in `_Draw()`; durch Sprites ersetzen (Kollisionsgröße `Size` beibehalten). Flaschenfarbe: `Data/Bar/ingredients.json` → `color` |
| **Bar: Wand, Regale, Tresen, Brenner, Spüle, Glas** | `BarBackdrop._Draw()` in derselben Datei; Positionen als Konstanten oben in `BarCounterView` |

Orte im Schankraum, an denen Folgen erscheinen: Knoten **WorldSpots** in `Tavern.tscn`; Sitzplätze der Gäste:
Knoten **GuestSeats**. Beide sind Marker – im Editor verschieben genügt.

## Schankraum-Grafik (Café-Design)

Der Schankraum ist ein gezeichnetes Bild in Ebenen (Originale 5760×3240 in `Assets/Ship/`, **nicht** im Repo).
Im Spiel liegen die auf 1920×1080 verkleinerten Teile in `Assets/Ship/Cafe/`:

| Datei | Szene → Knoten | Hinweis |
|---|---|---|
| `cafe_boden.png` | `Hall.tscn` → `Floor` | Boden, Wände, Fenster, Aufzugstür, Schatten (ganz hinten, Z −4000) |
| `cafe_vordergrund.png` | `Hall.tscn` → `Vordergrund` | Kronleuchter und Lichtkegel, liegt über allem |
| `cafe_schrank.png`, `cafe_theke.png` | `Furniture.tscn` → `Schrank`, `BarCounter` | Regal hinter dem Tresen, Tresen mit Kollision |
| `cafe_sofa.png`, `cafe_sofatisch.png` | `Furniture.tscn` → `Sofa`, `Sofatisch` | Sitzecke rechts oben |
| `cafe_tisch_1…4_oben/_unten.png` | `Furniture.tscn` → `Tisch1Oben` … `Tisch4Unten` | jeder Tisch mit seinen Stühlen ein eigenes Sprite (eigene Tiefe). Die Kollision steht getrennt in `TischKollision`: nur Tisch und vordere Stühle, dazwischen bleibt ein Gang, durch den der Wirt an die Gäste herankommt |

Neue Fassung vom Design: `Tools/cafe_slice.ps1 -Src <Ordner mit den Ebenen> -Dst Assets/Ship/Cafe` ausführen. Das Skript gibt die Rechtecke
`[x, y, w, h]` der Einzelteile aus; die Sprites in `Furniture.tscn` stehen auf der Mitte (`x + w/2`, `y + h/2`).
Wände sind Linien im Knoten `Hall.tscn` → `Walls`; die Laufwege der Gäste (Gänge zwischen den Tischspalten, Eingang unten links)
stehen oben in `Scripts/Guests/GuestDirector.cs` (`Entrance`, `AisleY`, `Aisles`). Sitzende Gäste werden um `SeatedLift` tiefer
einsortiert, damit der eigene Stuhl sie nicht verdeckt. Oberer und unterer Tisch einer Spalte berühren sich im Bild; das Skript
schneidet sie entlang der Linie mit den wenigsten Pixeln auseinander.

## Handlungen im Ereignis-Gespräch (für das Ereignis-Fenster)

Im Gespräch kann der Spieler nicht nur reden, sondern **täuschen, einschüchtern, bestehlen oder angreifen**. Die Regeln liegen im Backend
(`Backend/StarCafe.Core/Domain/Events/ConversationActions.cs`); das Fenster ruft nur diese Methoden auf und zeigt den `ActionReport`.

| Das Fenster ruft … | liefert |
|---|---|
| `ConversationActions.CanUse(gespräch, aktion, out grund)` | Knopf an/aus und Tooltip-Grund (z. B. „nicht im Raum“, „nur im Schankraum“) |
| `ConversationActions.Label(aktion)`, `Hint(aktion)`, `NeedsText(aktion)` | Beschriftung, Erklärung, ob der Text aus dem Eingabefeld nötig ist (Täuschen, Einschüchtern) |
| `await ConversationActions.DeceiveAsync(gespräch, text)` / `IntimidateAsync(gespräch, text)` | `ActionReport` |
| `ConversationActions.Steal(gespräch)` / `Attack(gespräch)` | `ActionReport` |

`ActionReport`: `Narration` (Erzählertext mit der Chance), `Success`, `Chance`, `Step.SpeakerLine` (Antwort der Figur), `Outcome` (≠ null: Ereignis entschieden,
anzeigen wie beim Reden) und `StartsBrawl` (Fenster schließen; die Schlägerei beginnt, sobald es zu ist).
Weitere Werte für die Anzeige: `gespräch.TurnsLeft`, `gespräch.Anger`.

**Schlägerei:** Das Backend meldet über die Fassade `StarCafeGame.Current.BrawlChanged(läuft, gegner)` (läuft oder endet) und `IsBrawlActive`; ein Banner im `CombatHud` hängt sich daran.
Die Kämpfer selbst zeichnet das Frontend (`Scripts/Combat/BrawlFight.cs`, `Brawler.cs`); danach zeigt es das Ergebnis mit `EventPanel.ShowAftermath`.
Zum Ausprobieren ohne Würfeln: Umgebungsvariable `STARCAFE_ACTION_ROLL=hit` oder `miss`.

## Bar (Tresen-Ansicht)

Die Tresen-Ansicht hält einen `DrinkMixer` und benutzt nur `BarService` (`Backend/StarCafe.Core/Domain/Bar/BarService.cs`):
`Available(zutat, mixer)` (Vorrat, z. B. Alienschleim), `TryAdd(mixer, zutat, out grund)`, `Finish(mixer, bestellung)` → `MixResult`
(Getränk aufs Tablett, neues Rezept, Meldung), `NextOrder()`, `HasDrinkFor(bestellung)`. Wie geschüttelt, gerührt oder eingegossen wird,
ist reine Darstellung; die Regeln stehen nur im Backend. Das Spiel läuft in der Tresen-Ansicht weiter (die Gäste warten nicht ewig).

**Hausordnung und Gastkarten (Tiefe der Bar):** Regeln, Prüfung und Strafen stehen im Backend (`HouseRules`, `GuestSimulation.Serve/Refuse`, `BarShiftStats`).
Das Frontend zeigt nur: Gastkarte „IM DIENST“ (Zettel, Gast, Bestellfenster), die Hausordnung als Buch auf dem Tresen, die Warnung im Holo-Display,
die Taste „Verweigern“ im Bestellfenster, das Urteil in der Bewertung und den Block „BAR“ am Schichtende.

**Vier Ansichten hinter dem Tresen** (Tasten 1–4, Pfeiltasten/A/D oder die Leiste oben; Esc verlässt die Bar von überall):

| Taste | Ansicht | Inhalt | Datei |
|---|---|---|---|
| 1 | **Tresen** | Hier wird gemixt (Physik): Flaschen, Shaker, Glas rechts (Servieren), Platte, Spüle ganz links (zum Ausgießen), Bestellzettel | `BarCounterView.cs`, `BarProps.cs`, `BarBackdrop.cs` |
| 2 | **Regal** | Alle Zutaten groß mit Geschmackswerten, Preis, Vorrat (nur ansehen) | `ShelfView` in `BarViews.cs` |
| 3 | **Brett** | Korkbrett mit Notizen: Hausordnung, Rezeptbuch, offene Bestellungen, Schicht, Fahndung, Gerüchte. Die Zettel fallen beim Öffnen aufs Brett, hängen an einer Nadel und pendeln, heben sich unter der Maus und lassen sich frei verschieben (Klick ohne Ziehen öffnet) | `BoardView`, `NoteCard` in `BarViews.cs` |
| 4 | **Fenster** | Nachthimmel mit den Sternen der Designerin (`Assets/Art/sterne.png`, im Bullauge `Sterne low.png`), zwei Ebenen mit Parallaxe; kein Schiff (das ist das Schiff des Spielers, es gehört nicht ins Bild); Radio-Nachrichten | `WindowView` in `BarViews.cs` |

Damit nichts verwirrt: die Bestellung, für die gerade gemixt wird, steht in jeder Ansicht oben rechts; beim Wechsel lässt der Wirt los, was er in der Hand hält, die Mischung im Shaker bleibt;
nur am Tresen bewegt man Dinge. Regeln, Zahlen und Texte kommen aus dem Backend; die Ansichten zeigen sie nur.

**Look:** gemütlich und technisch, und klar auf einem Schiff: Wände sind Stahlplatten mit Nieten, Rohren und einem Träger an der Decke (`BarLook.DrawHull`), dazu warmes Holz (Tresen, Regalbretter, Sockel), Messing, Papier, Lampenlicht und ein wenig Türkis (`BarLook` in `BarViews.cs`). Das große Fenster ist ein verschraubtes Sichtfenster aus Stahl mit Messingring, kein Holzfenster wie in einem Haus. Gezeichnet wird alles im Code; Bilder können später einzelne Teile ersetzen
(Größe der Kollisionsbox `Size` der Gegenstände beibehalten). Die Sterne im Bullauge und im Fenster sind die Bilder der Designerin (transparent): neue Fassung einfach unter demselben Namen ablegen.

**Ton:** Jede Handlung hat ihr eigenes Geräusch (`BarSfx.Kind`: aufnehmen, abstellen, eingießen, Klirren, Schütteln, Zischen, Glocke, Ablehnen, Stempel, Papier, Umrühren). Liegt unter `Assets/Audio/Bar/`
eine Datei mit dem passenden Namen (`pick.ogg`, `pour2.wav` … siehe README dort), wird sie benutzt (bei mehreren zufällig eine); sonst erzeugt `BarSfx.cs` das Geräusch im Code
(Glas mit Obertönen, Eis als viele kleine Klicks, Flüssigkeit mit Blasen, Holz dumpf; rauschige Töne bewusst leise). Die Minispiele Schaltkreis und Druckventil haben zusätzlich eigene Klänge (Metall-Klack beim Drehen, Funken, Zischen
des Ventils, Brummen des Generators) in `Assets/Audio/Minigames/` (CC0 von Kenney, Quellen im README dort), abgespielt über `MinigameSfx`.

## Gedächtnis, Gerüchte und Fahndung (Phase 4)

Die Welt merkt sich, was der Wirt tut. Das Frontend zeigt davon nur etwas an; alle Werte kommen aus der Fassade `StarCafeGame.Current`:

| Wert / Meldung | Wo anzeigen |
|---|---|
| `Wanted` (0–100), `WantedChanged(alt, neu, grund)`, `StarCafeGame.WantedStage(stufe)` | Fahndungsanzeige im `GameHud` (nur sichtbar, solange > 0) |
| `LastShiftRumors`, `LastShiftWantedChange` | Schichtende-Bildschirm („GERÜCHTE“, „FAHNDUNG“) |
| `StarCafeGame.Notice` (Text) | kurze Meldung als Toast, z. B. wenn eine Fahndungsstufe überschritten wird |
| `GameEventDef.LockedOutcomes` / `outcome.IsSecret` / `outcome.Requires` | Verborgene Ausgänge im `EventPanel`: gesperrte als „???“ mit `Requires.Hint`, freigeschaltete mit ★ und `Requires.Reason` als Tooltip |

## Bekanntheit und Gäste des Abends

Wie viele Gäste an einem Abend kommen, plant das Backend (`Fame.PlanEvening`, Regeln: `Data/Bar/README.md`). Das Frontend lässt
keine Gäste mehr selbst erscheinen: `GuestDirector` ruft nur `StartShift()` und `Update()`; ein Gast kommt, wenn der Plan ihn vorsieht.

| Wert / Meldung | Wo anzeigen |
|---|---|
| `Fame` (0–100), `FameLevel`, `NextFameLevel`, `FameLevels`, `FamePending` | `GameHud` oben links: „Bekanntheit ★★★☆☆ Bekannt am Kreuzweg“, darunter `FameMeter` (Gold = erreicht in der Stufe, Grün/Rot = Gerede dieser Woche); Tooltip mit allen Stufen |
| `FameNotes` (`FameNote.Line`: „3× Perfekter Drink +6“), `FameHistory` | Tooltip der Bekanntheit |
| `Evening` (`EveningPlan`: `Total`, `AtOnce`, `Arrivals`, `Reasons`), `EveningStatus` (`Arrived`, `Planned`, `AtDoor`, `Inside`, `TurnedAway`, `Phase`, `Over`) | Zeile „Heute 3/8 Gäste · Hauptandrang · 1 an der Tür“ (gelb, solange jemand an der Tür wartet), am Ende „Feierabend – alle Gäste waren da“ |
| `LastFameReport` (`FameReport`: `Before`, `After`, `Change`, `Lines`, `LevelUp`, `LevelDown`) | Schichtende-Bildschirm („BEKANNTHEIT“) |

## Wirtschaft

Alles über `StarCafeGame.Current` (Regeln: `Data/Economy/README.md`):

| Wert / Befehl | Wo anzeigen |
|---|---|
| `DrinkRating.Paid`, `DrinkRating.Tip` | Bewertung im `OrderPanel` („Bezahlt ₡9 · Trinkgeld ₡4“) |
| `Credits` (darf negativ sein), `DebtWeeks` | `InventoryHud` rot im Minus; Lampe am Lieferterminal blinkt rot |
| `IsStocked`, `Portions`, `PendingBottles`, `FreeShelf` | Flaschen am Tresen (Füllstand, „×12“, gelb wenn knapp), Regal-Karten, Reiter „Vorrat“ |
| `Traders`, `Trader(id)`, `TraderStatus(id)` (`TraderStatus`: `Open`, `Blocker`, `Standing`, `Level`, `Loyalty`, `LoyaltyName`, `Present`, `Weakened`, `Greeting`, `Effects`) | Händlerliste und Kopf des Händlers im Reiter „Markt & Händler“ |
| `Quote(händler, ware, express)` (`PriceQuote`: `Price`, `ListPrice`, `Factors`, `Change`, `Stock`, `CanBuy`, `Blocker`), `BuyBottles(händler, ware, flaschen, express)` | Warenzeilen mit Preis, ▲/▼ zur Vorwoche, Laderaum, „+1“ und „Express“; Tooltip = Preisaufbau |
| `MarketGood(ware)` (`Supply`, `Demand`, `Index`, `ReferencePrice`, `History`, `Causes`), `QuotesFor(ware)` | Rechte Spalte: Preiskurve, Angebot/Nachfrage, alle Angebote am Kreuzweg |
| `MarketEffects`, `MarketWeeksLeft(effekt)`, `MarketNews`, `SeizeChance` | Laufband, Folgen-Zeilen (◆ Entscheidung, ◇ Marktmeldung, „noch 3 Wo.“), Schmuggel-Fakt |
| `BestQuote(ware)`, `BottlePrice`, `OrderBottles` | Reiter „Vorrat“: bestes Angebot und „+1“ beim günstigsten offenen Händler |
| `Shipments` (`Shipment`: Ware, Flaschen, Händler) | „Heute Nacht kommt“ im Reiter „Vorrat“ (Schmuggelware mit Beschlagnahme-Chance) |
| `Upgrades`, `OwnsUpgrade`, `UpgradeBlocker`, `BuyUpgrade` | Reiter „Ausbau“; gekaufte Ausbauten stehen im Schankraum (`Scripts/World/TavernUpgradeProps.cs`: Barhocker, Musikbox, Leuchtreklame, Kühllager, Lichterketten und Pflanzen) |
| `Ledger`, `LastWeekReport` (`WeekReport`: `Groups()`, `Result`, `Deliveries`, `Market`), `WeeklyCosts` | Reiter „Wochenbuch“, Schichtende-Bildschirm („WOCHENBUCH“, „MARKT AM KREUZWEG“) |
| `EconomyChanged` | Fenster und Ausbauten neu zeichnen |

Geld im Text immer über `GameHud.Money(betrag)`: „+₡12“ / „–₡40“ (Halbgeviertstrich – das Minuszeichen fehlt in der Schrift und macht die Zeile höher).

Gezeichnete Bausteine (Preiskurve, Wappen, Laufband) zeichnen **einmal** und bewegen sich nur über `Modulate`, `Scale` oder `Position` (`Glow` in `MarketView.cs`). `QueueRedraw()` in jedem Bild mit Kreisen und Polygonen legt jedes Mal neue Grafikpuffer an; unter D3D12 lief der Speicher damit nach Sekunden voll. Scroll-Bereiche mit umbrechendem Text bekommen `VerticalScrollMode = Reserve`, und lange Namen werden mit „…“ gekürzt: Ein Balken, der kommt und geht, oder eine zu breite Zeile ändert die Fensterbreite, der Text bricht neu um, und das Fenster flackert in jedem Bild.

## Aktionsrad (ein HUD für alle Interaktionen)

Alles, womit man etwas tun kann, zeigt **keine eigenen „[E] …“-Schilder** mehr. Steht der Wirt in der Nähe, schwebt über
seinem Kopf ein kleines **E**-Abzeichen mit dem Namen; **E** öffnet das Rad mit allen Aktionen (Gast: Bestellung,
Servieren, Plaudern, Tasche). Wählen mit Maus-Richtung, A/D oder 1–9, bestätigen mit E/Klick, Esc/Rechtsklick schließt.
Aktionen mit Taste (Q = Tasche) gehen auch ohne Rad. Am Bildschirmrand rutscht das Rad ins Bild.

**Neues Objekt anschließen:** `IWheelSource` umsetzen (`WheelNode`, `WheelTitle`, `CollectOptions(liste)`) und beim
Betreten/Verlassen der Nähe `ActionWheel.Register(this)` / `ActionWheel.Unregister(this)` aufrufen (auch in `_ExitTree`).
Eine Aktion ist eine `WheelOption` (`Label`, `Glyph`, `Run`, optional `Enabled` + `Reason`, `Hotkey` + `HotkeyLabel`).
Für einfache Dinge reicht `Interactable` (Decks): der `Prompt` wird zu Titel und Aktion.
Fenster, die das Rad sperren sollen, stehen in `ActionWheel.Blocked`.
## Bitte nicht umbenennen

- Knoten, auf die Skripte per Pfad zeigen: `Player`, `Player/Camera2D`, `DialogueUI/NpcPortraitBig/Emotion`, `WorldSpots`, `GuestSeats`, `Events`, `WorldStage`, `Technikdeck`.
- Eingabe-Aktionen: `move_*`, `interact`, `walk_careful`, `attack`, `use_item`, `debug_event` (Tasten dürfen geändert werden).

## Testen ohne Durchspielen

Umgebungsvariablen (nur Editor/Debug): `STARCAFE_EVENT=<id>` + Strg+Umschalt+E öffnet ein bestimmtes Ereignis,
`STARCAFE_OFFLINE=1` (ohne KI), `STARCAFE_NO_EVENTS=1` (keine automatischen Ereignisse). Mehr in `Data/README.md`.
