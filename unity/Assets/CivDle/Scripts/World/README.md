# CivDle.World

Svět ve scéně: promítnutí simulace do Unity (docs/unity/02-architektura.md §7).
Simulaci jen **čte** — nic do ní nezapisuje.

| Soubor | Zodpovědnost |
|---|---|
| `TileSpace` | jediný převod souřadnic hra (Y dolů, world pixely) ↔ Unity (Y nahoru, 1 jednotka = 1 dlaždice) |
| `RuntimeTextures` | pixely z kresby (`Rgba`, řádky shora) → `Texture2D` (řádky zdola), bodové vzorkování |
| `CameraRig` | logická kamera `Camera2D` (z `CivDle.Logic`) → Unity kamera, viditelné dlaždice |
| `RuntimeSpriteAtlas` | sprity knihovny kresby v texturách 2048² (řádkový packer, okraje proti prosakování), převod předvynásobené alfy na přímou, sněhové čepice budov, výřezy staveniště |
| `WorldDraw` | barvy hry → Unity (`Faded` = MonoGame `barva * krytí`) a sprite na obdélník ve world pixelech |
| `UnityObjects` | uvolnění objektů za hry i v editoru (`Destroy` / `DestroyImmediate`) |
| `Terrain/TerrainChunkSync` | terén po chuncích 32×32: pool objektů a textur, pečení přes `TerrainChunkBaker`, přepékání po období/terraformaci, strop 400 chunků |
| `Buildings/BuildingSync` | budovy u kamery: dotaz na prostorový index, pool pohledů, klíč = dlaždice počátku, práh pohledu z výšky |
| `Buildings/BuildingView` | jedna budova: tělo, stín, odraz, sníh, přístavky, prosperita, staveniště, balon, velké dílo (převod MonoGame `BuildingRenderer`) |
| `Buildings/BuildingDrawContext` | stav snímku společný všem budovám, sprity předem vyhledané podle typu (bez skládání řetězců za snímek) |
| `Buildings/PixelPart` | jeden díl pohledu — líně vzniklý `SpriteRenderer`, zapisuje jen změny |

**Řazení:** budova = `SortingGroup` ve vrstvě `Objects` na jižní hraně
půdorysu (Custom Axis 0,1,0 → řazení od severu k jihu jako v MonoGame);
stíny a odrazy jsou ve vrstvě `Shadows` pod všemi budovami.

Přibývá ve F2: silnice (Tilemap), dekorace, popisky, agregátní pohled,
překryvy — každý jako samostatný synchronizátor.
