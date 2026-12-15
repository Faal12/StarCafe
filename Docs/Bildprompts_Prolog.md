# Bilder für den Prolog – Prompts (Nano Banana 3)

Geschrieben für **Nano Banana 3 in der Gemini-App** (kostenlos mit Tageslimit). Die Bilder sollen aussehen, als hätte
sie ein Concept Artist für ein kleines Abenteuerspiel gemalt – im Stil des Prolog-Anfangs (`Assets/Ship/world(home).jpeg`,
die Hologramm-Schriftrolle): gemalt, weiche und harte Pinselkanten, dunkle Nacht mit Bernstein- und Türkis-Licht.

## So geht's

1. In Gemini ein neues Gespräch öffnen, **Bilder erstellen** wählen.
2. **Referenzbilder anhängen** (steht bei jedem Prompt): immer `Assets/Ship/world(home).jpeg` für den Stil, beim
   Händler und Ladentisch zusätzlich `Assets/Prolog/Thessk/thessk_markt.jpeg` für Licht und Farben des Markts.
3. Den Prompt **komplett** einfügen (er ist absichtlich in ganzen Sätzen geschrieben – Nano Banana versteht
   Beschreibungen besser als Stichwortlisten).
4. In **voller Auflösung** herunterladen und **genau unter dem Namen** in `Assets/Prolog/Thessk/` ablegen. Das Spiel
   nimmt `.png` vor `.jpeg`: die alten JPEGs dürfen liegen bleiben, die neuen PNGs ersetzen sie.

**Transparenter Hintergrund (Händler, Ladentisch, Headset):** Die Prompts verlangen ein PNG mit echtem
Alpha-Kanal. Prüfen: Liegt das Bild im Explorer auf dunklem Grund und sieht man ein **graues Schachbrett**, hat die KI
das Schachbrett gemalt statt durchsichtig zu machen. Dann im selben Gespräch nachschieben:

```
The background must be truly transparent (a PNG with an alpha channel), not a painted checkerboard pattern. Keep the character exactly as it is.
```

Klappt es gar nicht, geht auch Grün: am Ende des Prompts den Hintergrund-Satz ersetzen durch
`Background: a flat pure green (#00FF00), no green on the character.` – das Spiel macht Grün selbst durchsichtig.

## Damit es nicht nach KI aussieht

Jeder Prompt enthält denselben **Stil-Block** (unten, schon eingebaut). Er sagt der KI, *wie ein Mensch malen würde*:

- **Pinselstriche sichtbar**, leicht körnige Gouache-/Öl-Oberfläche statt glatter Airbrush-Haut.
- **Kanten gemalt, nicht umrandet**: manche scharf, andere verlieren sich im Schatten (keine dicken schwarzen Linien).
- **Begrenzte Palette** und **ein klarer Blickpunkt** – der Rest ist vereinfacht, nicht jedes Eckchen voller Details.
- **Ausdrücklich verboten**: Plastik-Glanz, überall Glühen, perfekte Symmetrie, sinnloser Kleinkram, Fantasie-Schrift,
  zusätzliche Finger.

Wirkt ein Ergebnis trotzdem zu „glatt“, im selben Gespräch nachschieben:

```
Make it look more hand-painted: rougher, more visible brush strokes, fewer tiny details, softer shadows that merge into the background, less shine. Keep the design and the composition exactly the same.
```

## Wenn es immer noch nach KI aussieht: erst Skizze, dann malen

Eine KI „rendert“ in einem Schritt alles glatt: perfekte Verläufe, Detail überall, gleichmäßiges Glühen. Ein Zeichner
arbeitet anders – erst Linien, dann Flächen, dann Schatten. Genau so in **zwei Schritten** im selben Gespräch:

**Referenzen statt Planet:** Für Figuren und Gegenstände die **gezeichneten Bilder unserer Designerin** anhängen –
`Assets/Portraits/player_fullbody.png` (der Held) und `Assets/Characters/Floki/floki_body.png`. Dünne, leicht
unregelmäßige Linien, weiche matte Schattierung, wenig Details: So soll Schnorr neben dem Helden aussehen.

**Schritt 1 – Skizze** (Bildbeschreibung aus dem Prompt unten einfügen, wo `[…]` steht):

```
Draw a rough but confident pencil sketch on plain white paper, the way a character designer starts a drawing: loose construction lines, a few searching strokes, clear silhouette, no colour, no shading, no rendering. Same proportions and line feel as the attached hand-drawn reference images.

[Beschreibung von Figur / Gegenstand, Bildausschnitt und Format aus dem Prompt unten]
```

**Schritt 2 – darübermalen:**

```
Now turn this sketch into a finished drawing in exactly the style of the attached hand-drawn reference images (the hero and the robot): clean but slightly uneven thin dark lineart traced from the sketch, flat base colours, soft matte brush shading in two or three tones, simple highlights, almost no texture detail. It must look drawn by hand in a drawing program by an illustrator — not rendered, not photographic, no glossy surfaces, no glow, no airbrushed fur, no tiny details everywhere.

Colours and light: [Farben/Licht aus dem Prompt unten]. Keep the pose and proportions of the sketch exactly. Background: fully transparent (PNG with alpha channel), no checkerboard pattern.
```

Danach die Mienen wie unten als Bearbeitung („keep everything identical, only change the expression“).

**Im Spiel hilft zusätzlich ein Filter:** Die Thessk-Bilder werden beim Laden einmal „gezeichnet“ – feine KI-Details
werden zu Pinselflächen geglättet, entlang der Formen entstehen dünne Tuschelinien, dazu leichtes Papierkorn
(`Scripts/Story/HandDrawnFilter.cs`). Er wirkt auf jedes Bild in `Assets/Prolog/Thessk/`.

## Wie die Szene aufgebaut ist (2.5D)

Blick über den Ladentisch eines Schrotthändlers auf dem Schwarzmarkt von Thessk (Wüstenmond, gesetzlos):

| Ebene (hinten → vorn) | Datei | Hintergrund |
|---|---|---|
| Markt, Himmel, Monde | `thessk_markt.png` | voll gemalt |
| Händler Schnorr (Quirr), steht hinter dem Tisch | `quirr_neutral.png`, `quirr_gierig.png`, `quirr_genervt.png` | transparent |
| Ladentisch und Kram im Vordergrund | `thessk_vordergrund.png` | transparent |
| Zugabe: Headset | `headset.png` | transparent |
| Zugabe: Servicerobot | schon da: `Assets/Characters/Floki/floki_body.png` | – |

---

## 1. `thessk_markt.png` – Hintergrund (16:9)

Anhängen: `world(home).jpeg`.

```
Create a wide 16:9 landscape painting to be used as the background of a scene in a hand-crafted 2.5D indie adventure game.

The scene: eye level, looking down a narrow night alley of a lawless black market on a desert moon called Thessk. Two moons hang in a deep navy-to-violet sky, behind sand dunes and tall rusty rock towers. The market is built from scrap: tents of patched, sun-bleached canvas, old ship hull plates, cargo containers turned into stalls. Strings of warm bulbs and brass lanterns zigzag above the alley, a few teal neon signs flicker without readable letters, fine sand drifts through the lantern light, tall cacti grow in old fuel barrels. In the centre, directly facing us, stands the back wall of a junk dealer's stall: shelves full of coiled cables, circuit boards, broken robot heads, old monitors, glowing vacuum tubes and a hanging brass scale. A character will be placed in front of this stall later, so keep the middle calm and readable. The bottom third is quieter and darker, because a counter will cover it. No people, no creatures.

Style: paint this like a concept artist for a hand-crafted indie game, in the same style as the attached reference image — a digital painting with visible, confident brush strokes and a slightly grainy, gouache-like surface. Edges are painted, not outlined: some crisp, many soft and lost in shadow; no black ink outlines. A limited, harmonious palette: dusty sand, rust, warm leather browns and brass, deep navy and violet shadows, a few small turquoise accents. One clear focal point, the rest simplified; not every area needs detail. Moody, directional light from warm lanterns on a desert night, atmospheric haze in the distance.

Avoid the typical AI look: no airbrushed or plastic-smooth surfaces, no glossy over-rendered details, no glow or bloom on everything, no perfect symmetry, no meaningless clutter, no text, letters or logos, no watermark.
```

## 2. `thessk_vordergrund.png` – Ladentisch (16:9, transparent)

Anhängen: `world(home).jpeg` und `thessk_markt.jpeg` (bzw. das neue `thessk_markt.png`).

```
Create a wide 16:9 foreground layer for a 2.5D game scene, as a PNG with a transparent background. It will be placed in front of the attached market background, so match its perspective, light and colours.

What it shows: a battered junk dealer's counter seen from the customer's side, filling the bottom third of the image from edge to edge. It is welded together from scrap metal plates and old planks: scratched, dented, rusty at the rivets, with a few faded stickers. Junk is piled at the left and right ends only — a coil of copper cable, a cracked old helmet, a tin box of screws, a small brass lantern glowing warm amber, a tiny cactus in a tin cup, a wrench. The middle of the counter top stays clear and empty. Along the very top edge of the image, a tattered canvas awning edge and a few loose cables hang down into the frame, dark against the night. Everything between the awning and the counter is empty.

Style: paint this like a concept artist for a hand-crafted indie game, in the same style as the attached reference images — visible, confident brush strokes, a slightly grainy gouache-like surface, painted edges instead of black outlines, a limited palette of rust, wood brown, brass and deep shadow, warm lantern light from the upper left.

Avoid the typical AI look: no plastic-smooth surfaces, no glossy over-rendered details, no glow on everything, no meaningless clutter, no text or logos.

Background: fully transparent (PNG with alpha channel). Only the counter, the junk on it and the hanging awning and cables are painted; no floor, no wall, no shadow on the background, no checkerboard pattern.
```

## 3. `quirr_neutral.png` – Händler Schnorr (Hochformat 2:3, transparent)

Anhängen: `world(home).jpeg` und `thessk_markt.jpeg`. (Ist schon ein Schnorr da, den du magst, ihn als drittes Bild
anhängen und dazuschreiben: `Keep the character design of the third image.`)

```
Paint a character portrait in a 2:3 vertical format for a hand-crafted 2.5D indie adventure game, as a PNG with a transparent background.

The character: SCHNORR, a small furry alien merchant of the Quirren species, about one meter tall — quick, clever and greedy, the kind of trader who loves haggling more than money. Fennec-fox and ferret like face with very large pointed ears, several small brass rings in them, big warm amber eyes with a sly sparkle, long pale whiskers, short sand-coloured fur with darker tabby stripes on forehead and cheeks, a small dark nose. Round brass magnifier goggles pushed up on his forehead. A thick sand-coloured scarf with a faded woven desert pattern. A patched, dusty tan desert coat with dozens of pockets, leather straps and brass buckles; the pockets are stuffed with small things — data chips, a coil of coloured wire, a few coins on a chain, a screwdriver. Both small four-fingered hands are clearly visible in front of his chest, holding a softly glowing turquoise credit chip.

Expression: neutral, attentive salesman — a polite little smile while his eyes measure the customer.

Framing: waist-up, facing the viewer, centred. The tips of the ears end about one tenth below the top edge, the belt sits at about 80 % of the image height (a counter covers everything below it in the game). Nothing is cut off at the sides.

Lighting that matches the attached night market: warm amber lantern light from the upper left as the main light, a cool turquoise neon rim light from the right, soft violet-blue shadows. The credit chip throws a faint turquoise glow onto his fingers.

Style: paint him like a concept artist for a hand-crafted indie game, in the same style as the attached reference images — visible, confident brush strokes, fur suggested with a few expressive strokes instead of thousands of hairs, a slightly grainy gouache-like surface, painted edges instead of black ink outlines, a limited palette of sand, rust, leather brown and brass with small turquoise accents. Clear focus on the face and hands, the coat simplified towards the bottom.

Avoid the typical AI look: no plastic or airbrushed fur, no glossy over-rendered details, no glow everywhere, no perfectly symmetrical face, no extra fingers (four per hand), no text or logos.

Background: fully transparent (PNG with alpha channel). Only the character is painted; no floor, no shadow behind him, no checkerboard pattern.
```

### Die anderen Mienen – als Bearbeitung von `quirr_neutral.png`

Im **selben Gespräch** (oder `quirr_neutral.png` anhängen), damit er gleich aussieht:

`quirr_gierig.png`
```
Edit this image. Keep everything identical — the character design, clothing, proportions, brushwork, lighting, framing and the transparent background. Only change his expression and hands: a wide, sly, greedy grin showing small sharp teeth, eyes half closed with delight, ears perked up, whiskers lifted, rubbing his little hands together around the glowing credit chip.
```

`quirr_genervt.png`
```
Edit this image. Keep everything identical — the character design, clothing, proportions, brushwork, lighting, framing and the transparent background. Only change his expression and arms: offended and annoyed, ears flattened back, whiskers drooping, eyes narrowed, mouth a tight frown, arms crossed over his chest with the credit chip pressed against his coat.
```

## 4. `headset.png` – das Headset (1:1, transparent)

Anhängen: `world(home).jpeg`.

```
Paint a single game prop in a square format for a hand-crafted 2.5D indie game, as a PNG with a transparent background: a worn communication headset lying slightly tilted, as if just put down on a counter. One padded ear cup in a scratched brass housing with a tiny glowing turquoise status light, a thin bent microphone arm with a worn foam tip, a frayed cable ending in an old round connector, a strip of grey tape wrapped around the headband. Cheap, used, but sturdy.

Style: like a concept artist's prop painting in the same style as the attached reference image — visible brush strokes, a slightly grainy gouache-like surface, painted edges instead of outlines, brass, worn leather and dark metal, warm amber light from the upper left.

Avoid the typical AI look: no plastic shine, no glow on everything, no extra parts that make no sense, no text or logos.

Background: fully transparent (PNG with alpha channel). Only the headset is painted; no table, no shadow, no checkerboard pattern.
```

## Der Servicerobot

Nicht neu erzeugen: Das Spiel nimmt Flokis Körper `Assets/Characters/Floki/floki_body.png` (ohne Augen = ausgeschaltet).

## Format und Größe

- Hintergrund und Ladentisch: 16:9, mindestens 1344 × 756.
- Händler: 2:3 Hochformat, mindestens 832 × 1248. Headset: quadratisch, mindestens 1024 × 1024.
- Freisteller als **PNG** (nur PNG hat Transparenz). Der Hintergrund darf PNG oder JPEG sein.
