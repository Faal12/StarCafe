# Bar-Sounds (echte Aufnahmen)

Lege hier freie Klangdateien ab, dann werden sie statt der selbst erzeugten Sounds benutzt.
Ohne Datei klingt es wie bisher (Synthese in `BarSfx.cs`), man kann also Sound für Sound ersetzen.

| Dateiname (ohne Endung) | Wann | Gesucht |
|---|---|---|
| `pick`  | Flasche/Glas aufnehmen | kurzes leises Glas-Tippen |
| `drop`  | etwas auf die Theke stellen | dumpfes Holzklopfen |
| `pour`  | Flüssigkeit läuft in den Shaker | kurzes Gießen/Plätschern |
| `clink` | Eis/Glas | helles Klirren |
| `shake` | Schütteln | Eiswürfel im Metallshaker |
| `sizzle`| Erhitzen/Ventil | leises Zischen |
| `ding`  | Getränk gelungen / Servierglocke | Tischglocke |
| `deny`  | Regel verletzt / geht nicht | dumpfer tiefer Ton, keine Sirene |
| `stamp` | Stempel | Stempel auf Papier |
| `page`  | Seite/Notiz | Papierrascheln |
| `stir`  | Umrühren | Löffel im Glas |

- Formate: `.ogg` (am besten), `.wav`, `.mp3`.
- Mehrere Varianten: `pick.ogg`, `pick2.ogg`, `pick3.ogg` … (bis 9; bei jedem Abspielen wird zufällig eine gewählt).
- Kurz halten (unter 1,5 s), ohne Rauschteppich, Lautstärke ähnlich zwischen den Dateien.
- Nur Lizenzen, die ein Spiel erlauben (CC0 / CC-BY). Quelle und Lizenz unten eintragen (Pflicht bei CC-BY):

## Quellen

Alle Dateien sind **CC0 (Public Domain)** von [Kenney](https://kenney.nl) (Namensnennung nicht nötig, aber gern):

| Datei hier | Original | Paket |
|---|---|---|
| `pick`, `pick2`, `pick3` | `impact_glass_light_000-002.ogg` | Kenney „Impact Sounds“ |
| `clink`, `clink2` | `impact_glass_medium_000-001.ogg` | Kenney „Impact Sounds“ |
| `drop`, `drop2`, `drop3` | `impact_wood_medium_000-002.ogg` | Kenney „Impact Sounds“ |
| `ding`, `ding2` | `impact_bell_heavy_000`, `_002.ogg` | Kenney „Impact Sounds“ |
| `stamp`, `stamp2` | `book_place_1-2.ogg` | Kenney „RPG Audio“ |
| `page`, `page2`, `page3` | `book_flip_1-3.ogg` | Kenney „RPG Audio“ |
| `deny`, `deny2` | `error_004.wav`, `error_008.wav` | Kenney „Interface Sounds“ |

Noch ohne Aufnahme (klingen aus dem Code): `pour`, `shake`, `sizzle`, `stir`.

Bezogen über die CC0-Spiegel `Boyquotes/kenney-impact-sounds-for-godot`, `Boyquotes/kenney-rpg-audio-for-godot` und `Calinou/kenney-interface-sounds` auf GitHub.
