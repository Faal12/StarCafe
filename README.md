# StarCafe – Simulator einer Raumtaverne

KI-gesteuertes 2D-Dialogspiel mit der Godot Engine (C#). Der Spieler führt eine Taverne an Bord eines Raumschiffs,
die Figuren antworten per KI (Gemini). Projektarbeit (FOI) an der BBS am Pottgraben.

## Projekt in Godot öffnen

Benötigt:

| Was | Version |
|---|---|
| Godot **.NET / Mono**-Version (nicht die normale!) | **4.7.2** |
| .NET SDK | **8.0** oder neuer (`dotnet --version`) |

Schritte:

1. Repository klonen: `git clone https://github.com/Faal12/StarCafe.git`
2. Godot **4.7.2 (.NET)** starten → **Import** → die Datei `project.godot` wählen.
3. Beim ersten Öffnen importiert Godot alle Bilder (dauert eine Minute) und baut das C#-Projekt.
   Falls Godot fragt, ob das C#-Projekt gebaut werden soll: **Ja** (oder oben rechts auf den Hammer klicken).
4. Mit **F5** starten. Startszene ist `Launcher.tscn` (Hauptmenü), das Spiel selbst ist `Tavern.tscn`
   (mit **F6** startet nur die Taverne direkt).

Der Ordner `.godot/` entsteht automatisch und ist nicht im Repository.

## Steuerung

| Taste | Aktion |
|---|---|
| **WASD** | laufen (Umschalt = vorsichtig, z. B. mit vollem Tablett) |
| **E** | **Aktionsrad** über dem Wirt öffnen (Gäste, Floki, Bar, Aufzug, Generator …): Maus, A/D oder 1–9 wählen, E/Klick bestätigen, Esc zurück |
| **Q** | Taschendiebstahl am Gast (halten; loslassen, wenn er herschaut) |
| **Linksklick / Leertaste** | Schlag (Richtung Mauszeiger / Laufrichtung) |
| **Rechtsklick / F** | ausgewählten Gegenstand benutzen (Getränk trinken = heilen) |
| **1–8 / Mausrad** | Schnellleiste · **Tab** Inventar |
| **Esc** | Pause: Ansehen, Einstellungen, „KI & Stimme“, „Schicht beenden“ |

Alle Tasten sind Aktionen unter *Projekt → Projekteinstellungen → Input Map* und dort änderbar.
Debug: **Strg+Umschalt+E** löst sofort ein Ereignis aus (nicht F8 – das beendet im Editor das laufende Spiel).

## KI und Sprachausgabe

* **Ohne Schlüssel** startet das Spiel mit der Offline-Demo (feste Antworten).
* **Echte KI-Gespräche:** Hauptmenü → „KI & Stimme“ → Anbieter „Gemini (Google)“ und einen eigenen
  API-Schlüssel eintragen. Alternativ die Umgebungsvariable `GEMINI_API_KEY` setzen (Godot danach komplett neu starten).
  Schlüssel gehören **nie** ins Repository; sie werden nur lokal in `user://launcher.cfg` gespeichert.
* **Stimmen:** Standard ist Piper (offline). Das Voice-Paket (ca. 176 MB) liegt nicht im Repository.
  Laden mit `python Tools/get_voices.py` (legt den Ordner `voices/` an). Ohne Paket spricht die Windows-Stimme.

## Ordner

| Ordner | Inhalt |
|---|---|
| `Backend/StarCafe.Core/` | **Backend**: Spiellogik als C#-Bibliothek **ohne Godot** (Ereignisse, Reputation, Kalender, Bar, Inventar, KI, Sprachanbieter, Einstellungen, Spielstand). Tests: `Backend/StarCafe.Core.Tests` (`dotnet test Backend/StarCafe.Core.Tests`) |
| `Scripts/` | **Frontend**: Godot-Code (Knoten, Oberfläche, Kampf, Decks, Minispiele, `Platform/GodotPlatform`). Die Ordner `Llm`, `Voice`, `Reputation` … enthalten nur noch den Godot-Teil. Früher: `Player`, `Dialogue`, `Llm` (KI-Anbieter), `Voice`, `Reputation`, `Time`, `Ui`, `Launcher`, `Core`, `Events` (Ereignisse), `Bar` (Mixen, Tablett), `Guests`, `Items` (Inventar), `Combat` (Kampf, Monster), `Decks` (Aufzug, Wohn- und Technikdeck), `Tasks` (Aufgaben), `Minigames`, `World` (Folgen im Schankraum) |
| `Scenes/` | Teilszenen: `World/` (Halle, Möbel, Dekoration, Sitzplätze), `Characters/` (Spieler, Floki), `Ui/` (Panels). `Tavern.tscn` bindet sie zusammen |
| `Themes/` | `StarCafe.tres`: Theme (Farben, Schrift, Knöpfe) aller Menüs, im Godot-Editor änderbar |
| `Data/` | Spielinhalte als JSON, ohne Code änderbar: Ereignisse, Bar (Zutaten, Rezepte, Gäste), Gegenstände – Übersicht in `Data/README.md` |
| `Resources/Npc/` | Figuren (Persona-Prompts), z. B. `Floki.tres` |
| `Assets/` | Grafiken, die das Spiel wirklich lädt (Ship, Sprites/Player, Portraits, UI) |
| `Docs/` | Handlung (`Handlung.md`), Zeichenlisten für Grafik, Demo-README, **Leitfaden für Oberfläche und Grafik** (`UI_Leitfaden.md`) |
| `Tools/` | Hilfsskripte (Python): Voice-Paket laden, Spielerbilder und UI-Grafik aus den Quellbildern bauen |
| `export_presets.cfg` | Export-Einstellung „Windows Demo“ |

## Arbeiten im Team

* **Szenen (`*.tscn`) nur in Godot bearbeiten** und nicht gleichzeitig von zwei Personen ändern, sonst gibt es
  Merge-Konflikte. Wem welche Szene gehört, steht in `Docs/Architektur_Front_Back.md` (Abschnitt 6.1). Oberflächen werden nach und nach aus dem Code in Szenen umgebaut (`Scenes/Ui`: alle Panels außer dem Launcher); das Aussehen kommt aus `Themes/StarCafe.tres`.
* Neue Grafiken nur einchecken, wenn das Spiel sie wirklich benutzt. Rohdateien und große Quellbilder bleiben lokal.
* **Frontend und Backend sind getrennt** (siehe `Docs/Architektur_Front_Back.md`): In `Backend/` darf kein Godot vorkommen. Das Frontend ruft das Backend nur über die Fassade `StarCafeGame.Current` auf (die Dienste dahinter sind `internal`, der Compiler erzwingt es). Neue Backend-Namensräume in `Scripts/GlobalUsings.cs` eintragen.
* Vor dem Push: Projekt in Godot starten, `dotnet build` im Projektordner und `dotnet test Backend/StarCafe.Core.Tests` müssen ohne Fehler laufen.

## Demo-Build (Windows)

Godot-Exportvorlagen 4.7.2 (.NET) installieren → Projekt → Exportieren → „Windows Demo“. Fertige Demo:
`build/StarCafe_Demo/StarCafe.exe` (Ordner `build/` wird nicht eingecheckt).
