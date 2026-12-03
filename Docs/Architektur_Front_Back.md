# StarCafe – Architektur: Frontend und Backend trennen

> **Status:** Schritt 0 bis 2 sind umgesetzt und gepusht, Schritt 3 ist umgesetzt (3a: Fassade und Gäste-Simulation, 3b: Statik hinter die Fassade, Namensräume; siehe Abschnitt 8). Schritt 4a (Szenen teilen) und 4b (Panels als Szenen, ohne Launcher) sind umgesetzt (Branch `refactor/backend-frontend`, Stand 2026-11-29).
> **Neue Regel für alle:** Das Spiel besteht aus **Backend** (Regeln, Daten, KI) und **Frontend** (alles, was man sieht und hört).
> Beide werden getrennt entwickelt, damit das Frontend (Godot-Szenen, Oberfläche, Grafik) parallel zum Backend arbeiten kann,
> ohne sich gegenseitig die Dateien zu überschreiben.

## 1. Ziel und Nutzen

| Problem heute | Folge | Lösung |
|---|---|---|
| Spiellogik und Godot-Knoten sind vermischt (z. B. `EventService` benutzt Godots Zufallsgenerator, `GameSession` Godots Dateizugriff) | Backend lässt sich nicht ohne Godot testen oder ändern | Backend als eigene C#-Bibliothek **ohne Godot** |
| Der Zustand liegt in vielen statischen Klassen (`GameSession`, `ReputationService`, `EventService`, `WorldService`, `PlayerState` …), die UI-Dateien direkt aufrufen | Jede UI-Änderung kann Logik kaputt machen und umgekehrt | Ein klarer **Einstiegspunkt** (Fassade) mit Befehlen und Ereignissen |
| Fast die ganze Oberfläche ist im Code gebaut (`EventPanel` 591 Zeilen, `BarPanel` 535, `InventoryHud` 420 …) | Frontend kann nicht im Godot-Editor arbeiten | Oberfläche schrittweise als **Szenen** und `Theme`-Ressource |
| `Tavern.tscn` enthält alle drei Decks (152 Knoten) in **einer** Datei | Ständige Merge-Konflikte | Eine Szene pro Deck und pro Baustein |

## 2. Schichten

```
┌────────────────────────────────────────────────────────────┐
│ FRONTEND  (Godot-Projekt, Hauke und Milena)                │
│  Szenen, Oberfläche, Figuren, Kampf, Decks, Minispiele,    │
│  Dialogfenster, Audio-Wiedergabe, Grafik                   │
│  Adapter:  GodotPlatform  (Dateien, Zufall, Log, Umgebung) │
├──────────────── Fassade `StarCafeGame` + DTOs ─────────────┤
│ BACKEND  (StarCafe.Core, C#-Bibliothek ohne Godot, Renat)  │
│  Reputation, Zeit/Kalender, Ereignisse, Welt-Folgen, Bar    │
│  (Rezepte, Bewertung), Gäste-Logik, Inventar/Gegenstände,   │
│  Wirtschaft, Aufgaben, Spielstand, KI (Gemini, Offline),    │
│  Sprachanbieter (Piper, Gemini, ElevenLabs), Einstellungen  │
├────────────────────────────────────────────────────────────┤
│ DATEN  Data/*.json  (Ereignisse, Bar, Gegenstände)          │
└────────────────────────────────────────────────────────────┘
```

Abhängigkeitsrichtung: **Frontend → Backend → nichts.** Das Backend kennt weder Godot noch irgendeine Szene.
Das Backend meldet Änderungen über **Ereignisse** (C# `event`), das Frontend reagiert darauf.

## 3. Zielstruktur im Repository

Das Godot-Projekt bleibt im Wurzelordner (`project.godot` an der gleichen Stelle wie jetzt), damit sich für das Frontend nichts ändert.

```
StarCafe/
├─ project.godot, ai-game.csproj        ← Godot-Projekt = Frontend (verweist auf das Backend)
├─ Scenes/                              ← Frontend: .tscn (pro Deck/Baustein eine Szene)
├─ Scripts/                             ← Frontend: Knoten-Skripte (Ui, Player, Combat, Decks, Minigames, Dialogue, Launcher …)
│   └─ Platform/                        ← Frontend: GodotPlatform (Adapter zu den Backend-Schnittstellen)
├─ Assets/                              ← Frontend: Grafik, Schriften, Audio
├─ Backend/
│   ├─ StarCafe.Core/                   ← Backend: Klassenbibliothek (net8.0, KEIN Godot)
│   │   ├─ Domain/   Reputation, Time, World, Events, Bar, Items, Economy, Tasks, Guests, Player
│   │   ├─ Ai/       Llm (Gemini, Offline, Fallback, Prompts)
│   │   ├─ Voice/    Anbieter und Warteschlange (ohne Wiedergabe)
│   │   ├─ Save/     SaveData, SaveSerializer
│   │   ├─ Platform/ Schnittstellen: IFileStore, IRandom, ILogSink, IEnvironment, ISettingsStore
│   │   └─ StarCafeGame.cs   ← Fassade
│   └─ StarCafe.Core.Tests/             ← Tests ohne Godot
├─ Data/                                ← Inhalte als JSON (gemeinsam, siehe Data/README.md)
├─ Docs/   Tools/
```

Technik: Im Godot-`.csproj` steht ein `ProjectReference` auf `Backend/StarCafe.Core`, und die Backend-Quellen werden dort mit
`<Compile Remove="Backend/**" />` ausgeschlossen, sonst würden sie doppelt kompiliert.

## 4. Regeln (gelten ab sofort)

1. **Backend darf Godot nicht kennen.** Kein `using Godot;`, kein `GD.Print`, `FileAccess`, `OS`, `Vector2`, `Node` im Ordner `Backend/`. Der Compiler erzwingt es (die Bibliothek verweist nicht auf Godot).
2. **Frontend greift nur über die Fassade zu.** Kein direkter Aufruf von `ReputationService`, `EventService`, `WorldService`, `PlayerState` usw. aus Szenen-Skripten.
3. **Daten statt Code:** neue Ereignisse, Rezepte, Gäste, Gegenstände kommen in `Data/*.json`. Das Format steht in den READMEs; Änderungen am Format macht das Backend und sagt es dem Frontend vorher.
4. **Dateien haben genau einen Besitzer** (siehe Abschnitt 6). Wer eine fremde Datei ändern muss, fragt oder macht einen Pull Request.
5. **Szenen (`.tscn`) werden nur in Godot bearbeitet** und nicht von zwei Personen gleichzeitig. Große Szenen werden in Unterszenen geteilt.
6. **Änderungen der Schnittstelle** (Fassade, DTOs, Ereignisse) werden vorher im Chat angekündigt und im Pull Request beschrieben.
7. **Backend-Änderungen brauchen einen Test** (Reputation, Zeit, Ereignisse, Bar-Bewertung, Spielstand).
8. **Keine Schlüssel im Repository.** API-Schlüssel nur lokal (`user://launcher.cfg` oder Umgebungsvariable).
9. **Vor dem Push** muss `dotnet build` ohne Fehler laufen und das Spiel in Godot starten.
10. **Branches:** `backend/<thema>` (Renat), `frontend/<thema>` (Hauke, Milena), `docs/<thema>` (Nour). Zusammengeführt wird per Pull Request in `main`, nie direkt.

## 5. Schnittstelle zwischen Frontend und Backend

### 5.1 Plattform-Schnittstellen (Backend definiert, Frontend implementiert)

Definiert in `Backend/StarCafe.Core/Platform/IPlatform.cs`, umgesetzt in `Scripts/Platform/GodotPlatform.cs`. Das Godot-Projekt meldet seine Implementierung beim Laden der Spiel-DLL
automatisch an (`[ModuleInitializer]`, dabei dürfen nur normale C#-Objekte entstehen, keine Godot-Objekte). Ohne Anmeldung nimmt das Backend `InMemoryPlatform` (für Tests).
Der Zugriff im Backend geht über `GamePlatform.Files`, `.Random`, `.Log`, `.Environment`, `.Settings`, `.Host`, `.Speech`.

| Schnittstelle | Aufgabe | Ersetzt |
|---|---|---|
| `IFileStore` | Dateien lesen/schreiben/auflisten, auch `res://Data/*.json` (ersetzt das geplante `IDataSource`) | `FileAccess`, `DirAccess` |
| `IRandom` | Zufall (in Tests mit festem Startwert) | `RandomNumberGenerator` |
| `ILogSink` | Meldungen (Info, Warnung, Fehler) | `GD.Print`, `GD.PushWarning`, `GD.PrintErr` |
| `IEnvironment` | Umgebungsvariablen (`STARCAFE_OFFLINE`, `GEMINI_API_KEY` …) | `OS.GetEnvironment` |
| `ISettingsStore` | Einstellungsdateien mit Abschnitten (`user://settings.cfg`, `user://launcher.cfg`), gleiches Dateiformat wie vorher | Godot-`ConfigFile` |
| `IHost` | Lautstärke und Vollbild setzen, Bild/Datei vorhanden?, Figurenblatt laden, echte Pfade, Spieler im Schankraum? (`PlayerInTavern`) | `AudioServer`, `DisplayServer`, `ResourceLoader`, `GD.Load` |
| `ISpeechOutput` | Sprache abspielen, stoppen, Systemstimmen (das Backend liefert die WAV-Daten) | `AudioStreamPlayer`, `DisplayServer.Tts*` |
| `IPersona` | Name, Systemprompt und Gesichtsausdrücke einer Figur (`NpcPersona` setzt es um, die Bilder bleiben im Frontend) | direkter Zugriff auf `NpcPersona` |

Aufgaben mit Szenen (z. B. `GeneratorTask`) bleiben im Frontend und melden sich beim Backend an: `TaskService.Register("generator", …)`;
das Ergebnis einer Aufgabe kommt als Ereignis `TaskService.OutcomeReached` zurück (das Frontend zeigt dann `EventPanel.ShowAftermath`).

### 5.2 Fassade `StarCafeGame` (Stand Schritt 3a)

Eingang ins Backend: `StarCafeGame.Current` (`Backend/StarCafe.Core/StarCafeGame.cs`). Die Fassade gehört dem Spiel, nicht der Szene; Szenen kommen und gehen.

```csharp
public sealed class StarCafeGame
{
    public static StarCafeGame Current { get; }

    public GuestSimulation Guests { get; }        // Gäste: Ankunft, Geduld, Bestellung, Servieren

    // Zustand (lesen)
    public GameClock Clock { get; }
    public ReputationState Reputation { get; }
    public WorldState World { get; }
    public int Credits { get; }
    public Inventory Inventory { get; }
    public IReadOnlyCollection<string> KnownRecipes { get; }

    // Befehle
    public void NewGame();
    public bool Load(out string problem);          // Autosave
    public bool Save();
    public void BeginShift();
    public ShiftSummary EndShift();                // Woche vergeht, Speichern
    public GameEventDef PickEvent(bool ignoreCooldown, ISet<string> exclude);
    public int EventsPerShift();
    public EventResolution ResolveEvent(GameEventDef def, EventOutcomeDef outcome);

    // Meldungen
    public event Action ShiftStarted;
    public event Action<ShiftSummary> ShiftEnded;
    public event Action<int, string> CreditsChanged;
}
```

`GuestSimulation` meldet dem Frontend über Ereignisse, was zu zeichnen ist (`GuestArrived`, `GuestChanged`, `GuestLeft`);
das Frontend meldet zurück, was passiert ist (`Seated`, `AcceptOrder`, `Serve`). Die Figur (`Guest`) kennt keine Regeln mehr.

**Plaudern mit Gästen (Phase 5):** `Guests.CanChat(gast)` → `StartChat(gast)` liefert einen `GuestChat` (einmal pro Gast):
`Opening`, `await SayAsync(text)` → `GuestChatReply` (`Line`, `Mood` −1/0/+1, `RevealedHint`, `Notice`), `TurnsLeft`, `IsOver`;
beim Schließen `Finish()` → `GuestChatSummary` (Text mit den Folgen: Geduld, Ansehen). Klatsch je Fraktion steht in
`Data/Guests/gossip.json`.

**Taschendiebstahl (Phase 5):** `Guests.CanPickpocket(gast)` → `BeginPickpocket(gast, zeugen, sternenwachtNah)` liefert einen
`PickpocketAttempt`; das Frontend ruft jedes Bild `UpdatePickpocket(versuch, delta, tasteGehalten)` und zeigt `Stage`
(`Gather` / `Loot`), `Bank` (gesammelte Zeit, Marke `MinBank`), `Suspicion`, `Phase` (`Calm` / `Turning` / `Looking`) und
`Whisper` (Flokis Warnung) an. In der offenen Tasche (`Pocket`, Liste von `PocketSlot` mit `Cost`, `Credits`, `ItemId`,
`Hidden`) ruft es `TakeFromPocket(versuch, nr)` und zum Schluss `LeavePocket(versuch)`. Zeugen und Sternenwacht-Nähe zählt das
Frontend (es kennt die Positionen). Ist `Result` gesetzt, ist es vorbei: Beute (`Credits`, `Items`, `Message`) oder
`CaughtEvent` – das Gespräch „Erwischt!“, das wie ein normales Ereignis im `EventPanel` gezeigt wird. Ob der Gast danach geht,
entscheidet das Backend beim Auflösen des Ereignisses (`ResolveEvent` / `FinishBrawl`).

**Schritt 3b (erledigt):** Die Dienste mit Spielzustand (`GameSession`, `PlayerState`, `ReputationService`, `WorldService`, `EventService`, `TaskService`, `Economy`) sind jetzt `internal`.
Das Godot-Projekt kann sie nicht mehr aufrufen, der Compiler meldet es; alles läuft über `StarCafeGame` (Tests dürfen per `InternalsVisibleTo` dahinter schauen).
Weiterhin öffentlich, weil sie Katalog oder Einstellung sind und keinen Spielstand halten: `BarLibrary`, `ItemLibrary`, `EventLibrary` (Daten aus `Data/*.json`),
`GameSettings`, `LauncherConfig`, `TtsService`, `VoiceQueue`, `LlmProviderFactory`, `FlokiAdvisor`, `EventConversation`. Sie gehen später (Schritt 5, falls gewünscht) ebenfalls in die Fassade.
Offen bleibt das Zielbild `new StarCafeGame(platform)` statt `StarCafeGame.Current`: Die Dienste sind noch statisch, also gibt es nur ein Spiel pro Prozess.

**Namensräume:** `StarCafe.Core` (Fassade), `.Platform`, `.Ai`, `.Voice`, `.Domain.Bar | Items | Tasks | Events | Reputation | Calendar | World | Session | Money | Guests | Settings`.
Die Dateien `Backend/StarCafe.Core/GlobalUsings.cs`, `Scripts/GlobalUsings.cs` und `Backend/StarCafe.Core.Tests/GlobalUsings.cs` machen sie überall sichtbar; neue Namensräume dort eintragen.

## 6. Zuständigkeiten

| Bereich | Besitzer | Inhalt |
|---|---|---|
| `Backend/`, `Data/`, `Docs/Handlung.md` (Regeln) | **Renat** | Logik, KI, Daten, Schnittstelle, Tests |
| Figuren und Kampf: `Scripts/Player`, `Scripts/Combat`, `Scripts/Npc`, `Scenes/Characters/`, `Resources/Npc/` | **Renat** | Spielfigur, Floki, Gegner, Waffen |
| Oberfläche: `Scripts/Ui`, `Scripts/Launcher`, `Scenes/Ui/`, `Themes/` | **Hauke** | alle Menüs und Panels, Theme, Launcher |
| Welt: `Scenes/World/`, `Tavern.tscn`, `Scripts/Decks`, `Scripts/World`, `Scripts/Guests` (Anzeige) | **Hauke** | Taverne, Decks, Gästeplätze, Dekoration |
| `Assets/` | **Milena** | Grafik und Animationen (Hauke bindet ein) |
| `Docs/`, Protokolle, Präsentation | **Nour** | Doku, Credits, Tests protokollieren |

Gemeinsam zu klären (nicht eindeutig): `Scripts/Minigames` (Spielregeln = Renat, Aussehen = Hauke), `Scripts/Platform/GodotPlatform.cs` (Naht zwischen beiden, Änderungen immer zu zweit).

Faustregel: Wer eine Datei besitzt, ändert sie; der andere schreibt einen Wunsch (Issue/Aufgabe) und baut nicht parallel daran.

### 6.1 Welche Szene gehört zu wem (nach Schritt 4a)

| Szene | Inhalt | Besitzer |
|---|---|---|
| `Tavern.tscn` | nur noch das Gerüst: bindet die Teile unten ein, dazu Systemknoten (Gäste, Ereignisse, Decks) | Hauke |
| `Scenes/World/Hall.tscn` | Boden-Bild (Café-Design), Wände als Kollisionslinien, Vordergrund (Kronleuchter) | Hauke |
| `Scenes/World/Furniture.tscn` | Tresen, Regal, Tischspalten, Sofa (Sprites aus `Assets/Ship/Cafe/`) | Hauke |
| `Scenes/World/Decor.tscn` | zusätzliche Dekoration (derzeit leer, alles steckt im Café-Bild) | Hauke |
| `Scenes/World/GuestSeats.tscn`, `WorldSpots.tscn` | Sitzplätze der Gäste, Orte für Ereignisfolgen (Marker) | Hauke |
| `Scenes/Characters/Player.tscn`, `Floki.tscn` | Spielfigur (mit Kampf), Floki | Renat |
| `Scenes/Ui/*.tscn` | Panels und Anzeigen: `DialogueUI`, `PauseMenu`, `GameHud`, `InventoryHud`, `OrderPanel`, `EventPanel`, `CombatHud` (Layout in der Szene; die Tresen-Ansicht `BarCounter` zeichnet sich selbst), Skript füllt nur Texte und Listen) | Hauke |
| `Themes/StarCafe.tres` | Aussehen aller Menüs (Farben, Schrift, Knöpfe) | Hauke |

Regeln für Szenen:

* **Neue Möbel/Dekoration** in `Hall`, `Furniture` oder `Decor` ablegen. Diese Szenen haben die Gruppe `DepthContainer`: `DepthSorter` sortiert ihre Kinder einzeln nach Tiefe. Ein neues Teil direkt in `Tavern.tscn` zu legen geht auch, soll aber vermieden werden.
* **Verweise zwischen Szenen** nicht per Knotenpfad (`../Player`), sondern über Gruppen (`Player`, `DialogueUI`). Pfade nach außen brechen, sobald die Szene verschoben wird.
* **Neue Panels** wie die vorhandenen bauen: Layout in `Scenes/Ui/X.tscn`, Skript mit `[Export]`-Knoten, Theme `Themes/StarCafe.tres` an der Wurzel, Schaltflächen mit `theme_type_variation` (`HoloButton`, `HoloPrimaryButton`, `PrimaryButton`). Neue Panels vor dem Umbau als Bild festhalten und danach vergleichen.
* **Aussehen ändern** in `Themes/StarCafe.tres` (Godot-Editor, Theme-Editor). `UiTheme.cs` baut das Theme nur noch, wenn die Datei fehlt; `UiTheme.SaveThemeFile()` schreibt sie neu (setzt Änderungen zurück).

## 7. Wo gehört welche Datei hin?

Grundlage ist die Analyse von `main` am 2026-11-29: 74 Skripte. Stand nach Schritt 2: **43 Dateien im Backend**, 39 Skripte im Frontend. Nach Schritt 3a: **46 Dateien im Backend** (neu: `StarCafeGame`, `GuestSimulation`, `Tray`), 39 Skripte im Frontend.

### 7.1 Im Backend (`Backend/StarCafe.Core`)

* `Domain/Events/EventScheduler`: Takt der Ereignisse (Budget je Schicht, Uhr nur in ruhiger Spielzeit); das Frontend (`EventDirector`) meldet nur, ob die Oberfläche beschäftigt ist, und zeigt das gelieferte Ereignis
* `Domain/Memory`: `MemoryService` (Gedächtnis, Gerüchte, Fahndung, Voraussetzungen für verborgene Ausgänge)
* `Domain/Events`: `EventState`, `GameEventDef`, `EventLibrary`, `EventService`, `EventConversation`, `FlokiAdvisor`, `ConversationActions` (Täuschen, Einschüchtern, Bestehlen, Angreifen), `BrawlService` (Regeln der Schlägerei; die Kämpfer `BrawlFight` und `Brawler` zeichnet das Frontend)
* `Domain/Reputation`: `Faction`, `ReputationState` (mit `ReputationService`)
* `Domain/Time`: `GameClock`, `SaveData` (mit `SaveSerializer`)
* `Domain/World`: `WorldState` (mit `WorldService`), `WorldEffectDef`
* `Domain/Bar`: `BarModels`, `BarLibrary`, `DrinkMixer`
* `Domain/Items`: `ItemModels`, `Inventory` (mit `ItemLibrary`, `ItemStack`)
* `Domain/Tasks`: `TaskModels`, `TaskService` (mit `GameTask`)
* `Domain/Player`: `GameSession`, `PlayerState`
* `Domain/Economy`: `Economy` (Bezahlung, Trinkgeld, Wochenkosten, Schulden, Wochenbericht `WeekReport`), `BarStock` (Flaschen in Portionen, Lieferungen), `Market` (Händler der Fraktionen aus `Data/Economy/traders.json`, Preise aus Ansehen, Treue, Angebot/Nachfrage, Laderaum und Markt-Wirkungen von Ereignissen und Marktmeldungen), `TavernUpgrades` (Ausbau aus `Data/Economy/upgrades.json`, Wirkungen auf Gäste, Geduld, Andrang, Einkauf, Trinkgeld), `EconomyModels` (`LedgerCategory`, `UpgradeDef`, `EconomySnapshot`), `MarketModels` (`TraderDef`, `PriceQuote`, `MarketEffectDef`, `MarketSnapshot`)
* `Domain/Settings`: `GameSettings`, `LauncherConfig`, `LlmProviderKind`
* `Ai`: `ILlmProvider`, `GeminiProvider`, `OfflineDemoProvider`, `FallbackProvider`, `LlmProviderFactory`, `PromptComposer`, `EmotionTag`, `LlmLog`
* `Voice`: `ITtsProvider` (mit `WavFile`), `TtsService`, `VoiceQueue`, `PiperTtsProvider`, `GeminiTtsProvider`, `ElevenLabsTtsProvider`
* `Domain/Guests`: `GuestSimulation` (mit `GuestModel`, `ServeResult`): Ankunft, Geduld, Bestellung, Servieren, Bewertung, Trinkgeld, Ruf und Gedächtnis
* `Domain/Bar`: zusätzlich `BarService` (Regeln der Tresen-Ansicht) und `Tray` (Regeln des Tablett-Minispiels: Schwappen als gedämpfte Feder, Moment zum Retten, Verschütten, Pfütze, Bonus „Ruhige Hand“ über `ServeResult.SteadyBonus`)
* `Domain/Minigames`: `CircuitPuzzle` (Schaltkreis: Brett erzeugen, drehen, Stromfluss, Funken, Tipp, Sterne), `PressureValve` (Druckventil: Druck, Zone, Druckstöße, Handrad, Dampfstoß, Sterne) und `SealLock` (Schlossknacken: gekoppelte Ringe des Lerchen-Siegels, Par, Hinweis, Sterne) und `RadioFix` (Funkpeilung: Frequenz, Richtantenne, Pegel, Peilung halten, Sender, Sterne) und `DockingApproach` (Andocken: Anflug mit Versatz, Rolle, Seitendrift, Strömungen, Warten, Abprallen, Klammern, Konvoi, Sterne). Die Fenster `Scripts/Minigames/CircuitGame`, `PressureGame` zeichnen nur und reichen Eingaben weiter.
* `StarCafeGame`: die Fassade (siehe 5.2)
* `Platform`: `IPlatform` (alle Schnittstellen), `GamePlatform`, `InMemoryPlatform`, `ConfigIo`

Alles liegt vorerst im globalen Namensraum, damit das Frontend nicht umgeschrieben werden muss. Namensräume siehe 5.2.

### 7.2 Bewusst im Frontend geblieben (haben Knoten, Physik oder Szenen)

| Datei | Warum | Plan |
|---|---|---|
| `Bar/TrayBalance`, `Bar/BarStation` | `Vector2`, Physik, Knoten | nur noch Anzeige und Eingabe; die Regeln stehen in `Tray` (Backend) |
| `Guests/GuestDirector`, `Guests/Guest` | erzeugen und bewegen Figuren | nur noch Anzeige; Verhalten steht in `GuestSimulation` (Backend) |
| `Events/EventDirector` | `Node` | bleibt, ruft die Fassade `StarCafeGame` auf |
| `Tasks/GeneratorTask` | Monster, Decks, Minispiele | bleibt, meldet sich über `TaskService.Register` an |
| `Voice` (Wiedergabe) | `AudioStreamPlayer` | `GodotSpeech` in `GodotPlatform` |

### 7.3 Bleibt im Frontend

`Ui/*` (inkl. `UiTheme`, `UiKit`, `SpaceBackground`, `EventPanel`, `BarPanel`, `OrderPanel`, `InventoryHud`, `GameHud`, `CombatHud`, `PauseMenu`, `ReputationView`, `SettingsView`, `Holo`) ·
`Launcher/LauncherScreen`, `LauncherPanel` · `Player/Player` · `Combat/*` (PlayerCombat, Enemy, Monsters, CombatFx) ·
`Decks/*` · `Minigames/*` · `Dialogue/DialogueController` · `Npc/*` · `World/WorldStage` · `Guests/Guest`, `Guests/GuestDirector` (Figuren) ·
`Bar/BarStation`, `Bar/TrayBalance` (Anzeige) · · `Core/DepthSorter` · `Main.cs`, `Main.tscn`, alle `.tscn`.

## 8. Umbau in Schritten (nach Freigabe)

| Schritt | Inhalt | Ergebnis / Prüfung |
|---|---|---|
| **0. Git einrichten** (erledigt) | Frisches Klonen von `origin/main`, neuer Branch `refactor/backend-frontend`, `main` unberührt | Build läuft |
| **1. Backend-Projekt anlegen** (erledigt) | `Backend/StarCafe.Core`, `ProjectReference` und `<Compile Remove="Backend/**" />` im Godot-Projekt, `Backend/.gdignore`, reine Datentypen aus gemischten Dateien herausgelöst (`BarModels`, `ItemModels`, `TaskModels`, `LlmProviderKind`), 12 Dateien verschoben. Namensräume folgen später (alles liegt noch im globalen Namensraum) | `dotnet build` ohne Fehler, Tavern startet headless |
| **2. Nähte entkoppeln** (erledigt) | Schnittstellen aus 5.1, `GodotPlatform` im Frontend, alle Dateien ohne Knoten ins Backend, Tests in `Backend/StarCafe.Core.Tests` (inzwischen 24 Tests, laufen ohne Godot: `dotnet test Backend/StarCafe.Core.Tests`) | Backend baut ohne Godot-Referenz; Spiel startet, der Windows-Export startet |
| **3a. Fassade und Gäste** (erledigt) | `StarCafeGame` als Eingang ins Backend; `GuestSimulation` und `Tray` aus `Guest`, `GuestDirector` und `TrayBalance` ins Backend; `GuestDirector`, `EventDirector` und `BarPanel` nutzen die Fassade | 24 Tests laufen ohne Godot; Gäste bestellen, warten, werden bedient und gehen wie vorher |
| **3b. Statik hinter die Fassade** (erledigt) | 16 Frontend-Dateien auf `StarCafeGame` umgestellt; Dienste mit Spielzustand `internal`; Namensräume | Der Compiler verbietet dem Frontend den Zugriff auf `*Service`/`*State`; Export-Build startet |
| **4a. Szenen teilen** (erledigt) | `Tavern.tscn` in 14 Teilszenen zerlegt (`Scenes/World`, `Scenes/Characters`, `Scenes/Ui`), `DepthSorter` kennt Container, Querverweise per Gruppe, `Themes/StarCafe.tres` als Theme-Datei, `PauseMenu` als erste vollständige Oberflächen-Szene | Szenenbaum vorher/nachher gleich (760 Knoten, gleiche Positionen, Tiefe, Texturen); Spiel und Export starten |
| **4b. Oberfläche in Szenen** (erledigt, außer Launcher) | `PauseMenu`, `GameHud`, `CombatHud`, `OrderPanel`, `InventoryHud`, `BarPanel`, `EventPanel` aus Code in Szenen umgebaut. Das Layout liegt in `Scenes/Ui/*.tscn`, die Skripte holen nur noch Knoten per `[Export]` und füllen Texte, Listen und Schaltflächen. Die Holo-Schaltflächen sind als Theme-Varianten `HoloButton` / `HoloPrimaryButton` in `Themes/StarCafe.tres`. Jede Szene wurde vorher/nachher als Bild verglichen (Fenster, 1152×648, Pixelvergleich): 0 abweichende Pixel | **Offen:** `Launcher` (Animationen, erzeugte Verläufe, `SpaceBackground`) und die Hilfsfunktionen in `Holo.cs` (dynamische Knöpfe, Slots, Symbole) bleiben im Code |
| **5. Funktionen der alten Kette übertragen** | Die Arbeit aus den offenen PRs #3–#8 (vor dem Umbau geschrieben) wird auf die neue Struktur übertragen, je Teil ein Pull Request: **5a Gesprächsaktionen** (Täuschen, Einschüchtern, Bestehlen, Angreifen; Backend `ConversationActions`/`BrawlService`, Frontend `BrawlFight`/`Brawler`, Knöpfe im `EventPanel`, Banner im `CombatHud`) – erledigt; **5b Gedächtnis und Fahndung** (Phase 4: `MemoryService` im Backend, Fahndungsanzeige im `GameHud`, verborgene Ausgänge im `EventPanel`) – erledigt; **5c neue Bar** (`BarService` im Backend; Tresen-Ansicht mit Physik `BarCounterView`/`BarProps` ersetzt das alte `BarPanel`) – erledigt | Alte Branches bleiben bestehen, bis alles übertragen ist; `UiBus` aus #2 wird nicht übernommen |

Jeder Schritt ist ein eigener Pull Request und endet mit „Spiel startet, Build ohne Fehler, Tests grün“.

## 9. Risiken und offene Punkte

* **Herkunft des Stands:** Die Basis ist `origin/main` (enthält bereits Bar, Ereignisse, Kalender, Stimmen). Der Ordner `StarCafe_project` (aus `StarCafe.pck` per GDRE wiederhergestellt) ist nur eine Referenz und kein Repository. Änderungen, die nur dort liegen, müssen bei Bedarf einzeln übernommen werden.
* **Zustand in Statik:** Der Übergang auf eine Fassade ist der größte Eingriff (13 Dateien rufen `GameSession`/`PlayerState` auf). Deshalb in Schritten: erst Fassade als dünne Hülle um die bestehenden Klassen, dann die Statik darunter auflösen.
* **Godot-Skripte in der Bibliothek:** Alles, was `partial class … : Node` ist, muss im Frontend bleiben (Godot erzeugt dafür Code).
* **Spielstand-Kompatibilität:** `SaveData` bleibt versioniert; beim Verschieben bleiben die Feldnamen gleich.
* **Offen für das Team:** Soll `Scenes/` neu entstehen oder bleiben die `.tscn` im Wurzelordner? (Vorschlag: neu, wegen der Teilung von `Tavern.tscn`.)
