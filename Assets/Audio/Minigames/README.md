# Minispiel-Sounds

Klänge der Minispiele (Schaltkreis, Druckventil, Taschendiebstahl, Schlossknacken, Andocken). Abgespielt über `Scripts/Minigames/MinigameSfx.cs`:
`MinigameSfx.Play(knoten, "rotate")` wählt zufällig eine Variante (`rotate.ogg`, `rotate2.ogg` …),
`MinigameSfx.Loop(knoten, "hiss_loop")` spielt in Schleife (Lautstärke im Code regeln).
Fehlt eine Datei, bleibt es still – das Spiel läuft weiter. Das Tablett nutzt die Bar-Klänge (`Assets/Audio/Bar/`).

| Datei | Wann |
|---|---|
| `rotate*` | Leitungsstück gedreht (kurzer Metall-Klack) |
| `spark` | Strom läuft in ein kaputtes Stück (Kurzschluss-Knistern) |
| `power` | Strom fließt zum Generator |
| `hiss_loop` | Ventil offen, Dampf strömt aus (Schleife) |
| `hum_loop` | Generator brummt im Hintergrund (Schleife, leise) |
| `surge` | Druckstoß trifft ein |
| `burst` | Dampfstoß (über 100 bar) |
| `pocket_rustle*` | Taschendiebstahl: Stoff raschelt, solange die Finger arbeiten |
| `letgo` | Taschendiebstahl: Hand loslassen |
| `coins` | Taschendiebstahl gelungen (Münzen) |
| `ring` | Schlossknacken: Ring knarzt beim Drehen |
| `click` | Schlossknacken: Ring rastet ein |
| `unlock` | Schlossknacken: das Siegel gibt nach |
| `engine_loop` | Andocken: Triebwerk des anfliegenden Schiffs (Schleife, lauter und höher bei mehr Tempo) |
| `thruster_loop` | Andocken: Manövrierdüsen zischen, solange gesteuert wird (Schleife) |
| `bump` | Andocken: Abprall am Schleusenport (dumpfer Stoß) |
| `clamp*` | Andocken: die Klammern schließen |
| `docked` | Andocken: Druckausgleich, das Schiff liegt fest |

Geprüft vor der Übernahme: Lizenz, Spitzenpegel (keine übersteuerten Dateien), kaum Stille am Anfang, kurze Klänge unter 1 s,
Schleifen 5 s.

## Quellen

Alle Dateien sind **CC0 (Public Domain)** von [Kenney](https://kenney.nl) (Namensnennung nicht nötig, aber gern):

| Datei hier | Original | Paket |
|---|---|---|
| `rotate.ogg` | `impactMetal_000.ogg` | [Sci-Fi Sounds 1.0](https://kenney.nl/assets/sci-fi-sounds) |
| `rotate2.ogg` | `impactMetal_002.ogg` | Sci-Fi Sounds |
| `rotate3.ogg` | `impactMetal_004.ogg` | Sci-Fi Sounds |
| `spark.ogg` | `explosionCrunch_000.ogg` | Sci-Fi Sounds |
| `power.ogg` | `forceField_000.ogg` | Sci-Fi Sounds |
| `hiss_loop.ogg` | `thrusterFire_000.ogg` | Sci-Fi Sounds |
| `hum_loop.ogg` | `spaceEngineLow_000.ogg` | Sci-Fi Sounds |
| `surge.ogg` | `lowFrequency_explosion_001.ogg` | Sci-Fi Sounds |
| `burst.ogg` | `explosionCrunch_003.ogg` | Sci-Fi Sounds |
| `pocket_rustle.ogg` | `cloth1.ogg` | [RPG Audio](https://kenney.nl/assets/rpg-audio) |
| `pocket_rustle2.ogg` | `cloth2.ogg` | RPG Audio |
| `pocket_rustle3.ogg` | `cloth3.ogg` | RPG Audio |
| `coins.ogg` | `handleCoins.ogg` | RPG Audio |
| `letgo.ogg` | `beltHandle1.ogg` | RPG Audio |
| `ring.ogg` | `creak3.ogg` | RPG Audio |
| `click.ogg` | `metalClick.ogg` | RPG Audio |
| `unlock.ogg` | `doorOpen_001.ogg` | Sci-Fi Sounds |
| `engine_loop.ogg` | `spaceEngine_000.ogg` | Sci-Fi Sounds |
| `thruster_loop.ogg` | `thrusterFire_002.ogg` | Sci-Fi Sounds |
| `bump.ogg` | `lowFrequency_explosion_000.ogg` | Sci-Fi Sounds |
| `clamp.ogg` | `doorClose_000.ogg` | Sci-Fi Sounds |
| `clamp2.ogg` | `doorClose_002.ogg` | Sci-Fi Sounds |
| `docked.ogg` | `forceField_002.ogg` | Sci-Fi Sounds |
