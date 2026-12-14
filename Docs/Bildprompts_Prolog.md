# Bilder für den Prolog – Prompts

Alle Bilder im Stil von `Assets/Ship/world(home).jpeg` (Planet Osthal) und der Hologramm-Schriftrolle:
handgemalt, weiche Pinselstriche, dunkle Nacht mit Bernstein- und Türkis-Licht. **Das Referenzbild
`world(home).jpeg` bei jedem Prompt mitgeben** (Gemini: Bild anhängen; Midjourney: `--sref`) und vorne anfügen:

```
Match the art style, brushwork and color palette of the reference image.
```

Fertige Bilder **genau unter diesen Namen** in `Assets/Prolog/Thessk/` ablegen. Das Spiel nimmt sie sofort;
fehlt ein Bild, zeigt es einen Platzhalter.

**Freisteller** (Händler, Kiste, Headset, Vordergrund) brauchen einen leeren Hintergrund. Zwei Wege, beide gehen:

1. **Grüner Hintergrund**: im Prompt steht schon `solid pure green background (#00FF00)`. Das Spiel macht Grün
   durchsichtig. Wichtig: kein Grün in der Figur selbst.
2. **Transparentes PNG**: Hintergrund mit einem Werkzeug entfernen (z. B. remove.bg) und als PNG speichern.

## Wie die Szene aufgebaut ist (2.5D)

Blick über den Ladentisch eines Schrotthändlers auf dem Schwarzmarkt von Thessk (Wüstenmond, gesetzlos):

| Ebene (hinten → vorn) | Datei | bewegt sich |
|---|---|---|
| Hintergrund: Markt, Himmel, Monde | `thessk_markt.jpeg` | langsam |
| Händler (Quirr), steht hinter dem Tisch | `quirr_neutral.png`, `quirr_gierig.png`, `quirr_genervt.png` | atmet, wechselt die Miene |
| Ladentisch und Kram im Vordergrund | `thessk_vordergrund.png` | schneller (Parallaxe) |
| Kiste mit Flokis Rechenkern auf dem Tisch | `floki_kiste.png` | Augen leuchten, wenn Floki spricht |
| Zugabe: Headset | `headset.png` | gleitet beim Handschlag ins Bild |
| Zugabe: Servicerobot | schon da: `Assets/Characters/Floki/floki_body.png` | ohne Augen = ausgeschaltet |

---

## 1. `thessk_markt.jpeg` – Hintergrund (16:9)

```
Wide 16:9 painted background, eye level, looking across a narrow night alley of a lawless black market on a desert moon called Thessk. Two moons in a deep navy and violet night sky, sand dunes and rusty rock towers in the distance. The market is built from scrap: tents of patched canvas, ship hull plates, old cargo containers turned into stalls. Warm amber lanterns and strings of bulbs, a few flickering teal neon signs with unreadable alien glyphs, drifting sand and dust in the lantern light, tall cactus plants in old fuel barrels. In the center, directly facing the viewer, the back wall of a junk dealer's stall: shelves crammed with cables, circuit boards, broken robot parts, old monitors and glowing vacuum tubes, a hanging scale, crates. The lower third of the picture is darker and calm (a counter will be placed in front later), the center is empty of characters. No people, no creatures, no text.
```

## 2. `thessk_vordergrund.png` – Ladentisch im Vordergrund (16:9, Freisteller)

```
Wide 16:9 foreground layer for a 2.5D scene: a battered junk dealer's market counter seen from the customer side, filling the bottom third of the picture from edge to edge. The counter is made of welded scrap metal and old wood, scratched, with rust and stickers, cluttered at the left and right ends with junk: coils of cable, a cracked helmet, a tin box of screws, a small brass lantern glowing amber, a tiny cactus in a cup. The middle part of the counter top is clear and empty. At the very top edge of the picture: a few cables and a tattered canvas awning edge hanging down into the frame, silhouetted. Everything else is solid pure green background (#00FF00), flat, no shadows on the background, no green on the objects.
```

## 3. `quirr_neutral.png` – der Händler (Hochformat 2:3, Freisteller)

```
Character portrait, 2:3 vertical, waist-up, facing the viewer, centered: a small furry alien merchant of the Quirren species, about one meter tall, quick and clever. Fox-and-ferret like face, big amber eyes, long twitching whiskers, large pointed ears with brass rings, sand-colored fur with darker stripes. He wears a patched desert coat with dozens of pockets stuffed with trinkets, coins, cables and data chips, a scarf against the sand, and brass magnifier goggles pushed up on his forehead. Both small four-fingered hands are visible in front of his chest, one holding a glowing credit chip. Neutral, attentive salesman expression. Warm amber light from the left, a little teal rim light from the right. Solid pure green background (#00FF00), flat, no shadows on the background, no green on the character.
```

**Zwei weitere Mienen** – am besten als Bearbeitung des ersten Bildes („same character, same pose, same framing, only change the expression“), damit er gleich aussieht:

- `quirr_gierig.png`: `...only change the expression: a wide sly greedy grin, eyes half closed with delight, rubbing his hands together.`
- `quirr_genervt.png`: `...only change the expression: annoyed and offended, ears flattened back, whiskers drooping, arms crossed.`

## 4. `floki_kiste.png` – Kiste mit Flokis Rechenkern (1:1, Freisteller)

```
Square image, a battered open cargo crate seen slightly from above and from the front, stuffed with a tangle of old cables, ribbon wires and broken circuit boards. Nested in the middle of the cables sits a round compact computer core the size of a melon: brushed silver-grey metal with rust spots like old patina, a small speaker grille in front, and two big glowing blue eye-shaped lights on its face, the same style as a cute old service robot's eyes. Faint blue glow spilling onto the cables. A torn price tag hangs from the crate saying only a big red "-70%". Warm amber light from the left. Solid pure green background (#00FF00), flat, no shadows on the background, no green on the objects.
```

(Wenn das Preisschild schiefe Buchstaben bekommt: weglassen, das Schild zeichnet sonst das Spiel.)

## 5. `headset.png` – das Headset (1:1, Freisteller)

```
Square image, a single worn communication headset lying slightly tilted: one padded ear cup with a scratched brass housing and a small glowing teal status light, a thin bent microphone arm, a frayed cable with an old connector. Used and cheap but sturdy, a bit of tape on the band. Warm amber light from the left. Solid pure green background (#00FF00), flat, no shadows on the background, no green on the object.
```

## Der Servicerobot

Nicht neu erzeugen: Das Spiel nimmt Flokis Körper `Assets/Characters/Floki/floki_body.png` (ohne Augen = ausgeschaltet).

## Format und Größe

- Hintergrund und Vordergrund: 16:9 (z. B. 1344 × 756 oder größer).
- Händler: 2:3 Hochformat (z. B. 896 × 1344). Kiste und Headset: quadratisch (z. B. 1024 × 1024).
- JPEG oder PNG, beides geht. Freisteller lieber PNG.
