# Minispiel-Sounds

Klänge der Generator-Minispiele (Schaltkreis, Druckventil). Abgespielt über `Scripts/Minigames/MinigameSfx.cs`:
`MinigameSfx.Play(knoten, "rotate")` wählt zufällig eine Variante (`rotate.ogg`, `rotate2.ogg` …),
`MinigameSfx.Loop(knoten, "hiss_loop")` spielt in Schleife (Lautstärke im Code regeln).
Fehlt eine Datei, bleibt es still – das Spiel läuft weiter.

| Datei | Wann |
|---|---|
| `rotate*` | Leitungsstück gedreht (kurzer Metall-Klack) |
| `spark` | Strom läuft in ein kaputtes Stück (Kurzschluss-Knistern) |
| `power` | Strom fließt zum Generator |
| `hiss_loop` | Ventil offen, Dampf strömt aus (Schleife) |
| `hum_loop` | Generator brummt im Hintergrund (Schleife, leise) |
| `surge` | Druckstoß trifft ein |
| `burst` | Dampfstoß (über 100 bar) |

Geprüft vor der Übernahme: Spitzenpegel um 0,9, keine Stille am Anfang, kurze Klänge unter 1 s, Schleifen 5 s.

## Quellen

Alle Dateien sind **CC0 (Public Domain)** aus dem Paket [Sci-Fi Sounds 1.0 von Kenney](https://kenney.nl/assets/sci-fi-sounds)
(Namensnennung nicht nötig, aber gern):

| Datei hier | Original |
|---|---|
| `rotate.ogg` | `impactMetal_000.ogg` |
| `rotate2.ogg` | `impactMetal_002.ogg` |
| `rotate3.ogg` | `impactMetal_004.ogg` |
| `spark.ogg` | `explosionCrunch_000.ogg` |
| `power.ogg` | `forceField_000.ogg` |
| `hiss_loop.ogg` | `thrusterFire_000.ogg` |
| `hum_loop.ogg` | `spaceEngineLow_000.ogg` |
| `surge.ogg` | `lowFrequency_explosion_001.ogg` |
| `burst.ogg` | `explosionCrunch_003.ogg` |
