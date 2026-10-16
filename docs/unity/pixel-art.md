# Pixel art — stylová příručka (F4b)

**Stav:** platí od 16. 10. 2026 (fáze F4b, docs/unity/04-roadmapa.md).
Sprity se dál malují **v kódu** (`CivDle.Art`) — obsah je data-driven
(vzhled budov z JSON, mody), takže kresba musí vznikat za běhu. Zlepšuje se
malíř, ne data.

## Rozlišení

| Co | Plátno | Pozn. |
|---|---|---|
| Budova 1×1 | 32 × 32 px | `SpriteCatalog.SpriteSize` |
| Vysoká budova | 16 × 32, 32 × 48, 32 × 64 | poměr stran jako cíl (`BuildingDef.VisualHeight`) |
| Velká budova, div | 64 × 64, 96 × 96 | `BigSpriteSize`, `MegaSpriteSize` |
| Ikona suroviny, UI | 24 × 24 | |
| Chodec | 12 × 12 | |
| Zvíře | podle druhu (~13 × 12) | `FaunaSprites` |

Velké budovy zatím zůstávají na 32 px za dlaždici; 48 px se zváží, až to
bude u divů znát.

## Světlo

* **Zleva shora.** Levá hrana plochy a hřeben střechy svítí, pravá hrana,
  pata a okap jsou ve stínu. Totéž platí pro stíny budov na zemi
  (`SceneLight`) — sprite, který by svítil po svém, je na mapě vidět hned.
* Kopule, koruny stromů a kameny se stínují jako koule
  (`PixelBrush.Dome`), nádrže a kmeny jako válec (`PixelBrush.Cylinder`).

## Barvy: rampy materiálů

Žádná plocha nemá jednu barvu se ztmavením. Každý materiál je **rampa**
(`Materials`, `SpritePalette`) o pěti až šesti stupních: obrys → stín →
základ → světlo → odlesk. Rampy mají **posun odstínu**: stín je chladnější
(k modré a fialové), světlo teplejší (ke žluté) — prosté ztmavení dělá
kresbu špinavou.

| Materiál | K čemu |
|---|---|
| `Concrete` | beton, obrysy, kámen ve stínu, podezdívky |
| `Stone` | neutrální šeď: kámen, papír, šedé ikony |
| `Plaster` | omítka a teplý kámen — zdi chalup |
| `Wood` | trámy, prkna, dveře, kůra |
| `Brick` | cihly, terakota |
| `RoofTile` | pálené tašky |
| `Thatch` | došky, sláma |
| `Slate` | břidlice, modrá |
| `Metal` | ocel, technika |
| `Glass` | okna, skleníky, kopule |
| `Foliage` | listí, tráva, terasy |
| `Gold` | světlo, oheň, kování |
| `Arcane` | věda, energie, noc |
| `Sand` | písek, pleť, světlé dřevo |
| `Teal` | měď, chemie, voda u břehu |
| `Snow` | sníh (do modra — čistá bílá vypadá jako díra) |

Barva z dat (vzhled budovy, barva zvířete) si najde nejbližší rampu
a stupeň (`Materials.Nearest`) a stínuje se po sousedních stupních.

**Paleta spritů** (`SpritePalette`) jsou všechny rampy dohromady. Hotová
kresba se na ni srovná na konci (`SpriteCatalog.AddTall`) — malíř si může
míchat průhlednosti po svém, srovná se výsledek. Terén zůstává na
`GamePalette` (plynulé přechody, shoda s MonoGame).

## Obrys

**Selektivní, ne černý.** Krajní pixely kresby ztmavnou — odvrácená strana
(dole a vpravo) víc, strana ke světlu méně (`PixelBrush.ShadeRim`). Barva
obrysu je tmavší odstín výplně; srovnání na paletu z ní udělá stupeň téže
rampy. Pod 24 px a u drobností (agenti, zvířata) se neobtahuje.

## Textury

Textura je v odstínech **téže** rampy a je deterministická (z polohy,
`PixelBrush.Noise`), nikdy z náhody — sprite vyjde pokaždé stejně.

* **Omítka:** řídké skvrny o stupeň světlejší a tmavší (≈ 1 z 19 a 1 z 23
  pixelů — víc je zrnité).
* **Cihla:** vodorovné spáry po 3 px, svislé střídavě posunuté, občas
  cihla o tón jinak.
* **Kvádry, prkna, srub, plech:** `PixelBrush.Texture`.
* **Střecha:** řady tašek po 2 px ve stínovém odstínu svahu; došky bez řad.
* **Listí:** shluky jako kopule, pár lístků o tón světlejších na straně ke
  světlu.
* **Pole:** brázdy s bokem ke slunci, jednotlivé rostliny, hroudy v úvrati.

## Okna a dveře

* Okno má **rám, sklo, odlesk a parapet** (`PixelBrush.FramedWindow`):
  sklo ve stínovém odstínu, levý horní pixel chytá nebe, větší okno má
  příčle. Malé okno (pod 4 px) je sklo s odleskem.
* Okno se zapisuje přes `PixelCanvas.Window` — **jen tak v noci svítí**
  (noční okna si polohy čtou ze spritu).
* Dveře: tmavý rám, výplň, světlá levá hrana, klika (`PixelBrush.Door`).

## Pravidla

* **Žádné osamělé pixely** mimo záměrné detaily (klika, odlesk, lístek).
* **Dithering jen na přechodech** (pata u země, okraj stínu), ne jako
  výplň plochy.
* Každá budova stojí na **podezdívce** nebo patě — dosedne na zem.
* Silueta se čte i z oddálení: tvar střechy, komín, věž, kopule.

## Nástroje

| Nástroj | Co dělá |
|---|---|
| `PixelBrush.Wall` | zeď s texturou, světlo vlevo, stín vpravo a dole |
| `PixelBrush.GableRoof` | sedlová střecha: světlý a stinný svah, tašky, hřeben, stín okapu na zdi |
| `PixelBrush.FlatRoof` | plochá střecha s atikou |
| `PixelBrush.FramedWindow`, `Door`, `Chimney` | okna, dveře, komín |
| `PixelBrush.Cylinder`, `Dome` | válec a koule stínované světlem zleva shora |
| `PixelBrush.ShadeRim` | selektivní obrys |
| `PixelBrush.SnapToSpritePalette` | srovnání na rampy |

`LookPainter` (vzhledy z JSON) používá tytéž nástroje ve svých společných
pomocnících (stěna, střecha, okna), takže 31 tvarů a 26 prvků drží stejný
rukopis jako ruční kresby.

## Náhled a reference

* **Náhled:** `SPRITE_PREVIEW_DIR=<složka> SPRITE_PREVIEW_TAG=<štítek> dotnet test tests/CivDle.Art.Tests --filter SpritePreview`
  — ukázka kontrolního bodu C (12 spritů, den a noc) a galerie všech spritů
  do PNG, bez grafické karty.
* **Reference:** `Fixtures/sprites.tsv` hlídá, že se kresba nemění
  potichu. Po záměrné změně ji přegenerovat
  (`UPDATE_SPRITE_REFERENCE=1 dotnet test tests/CivDle.Art.Tests --filter SpriteReferenceTests`)
  a commitnout s kresbou.
