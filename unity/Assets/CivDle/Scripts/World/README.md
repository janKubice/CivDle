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
| `WorldPresenter` | drží všechny synchronizátory jednoho světa, jednou za snímek je srovná s kamerou; přepíná zblízka ↔ pohled z výšky |
| `SortingLayers` | jména vrstev řazení (pořadí drží `ProjectSetup`) |
| `Meshes/QuadBatch` | příjemce malířů scény (`IQuadSink`) → síť; obdoba `SpriteBatch` |
| `Meshes/ChunkMeshLayer` | vrstva sítí po čtvercích dlaždic: kreslí při změně revize, s rozpočtem za snímek, pool, strop |
| `Meshes/ImmediateLayer` | vrstva kreslená každý snímek (překryvy, animované značky) |
| `Meshes/WorldMaterials`, `TexturedQuad` | materiály sítí (výchozí sprite, aditivní záře), jedna textura na obdélníku |
| `Ground/GroundSync` | dekorace a zpevněná zem (vrstva `Ground`) |
| `Ground/PropSync` | stromy a kameny (i naklikané), landmarky, nálezy, zvláštní místa |
| `Roads/RoadSync` | silnice zblízka (po dlaždicích) a z výšky (síť ze seznamu silnic) |
| `Overlays/OverlaySync`, `WorldOverlays` | zóny, podmoří, sítě, čtvrti, cizí města, znečištění, hrdla, mlha; stav zapnutých překryvů |
| `Aggregate/AggregateViewSync` | pohled z výšky: upečená hustota den/reliéf/noční záře |
| `Buildings/BuildingSync` | budovy u kamery: dotaz na prostorový index, hotové do řádků, pohyblivé do poolu pohledů (klíč = dlaždice počátku), práh pohledu z výšky |
| `Buildings/BuildingRows` | hotové budovy upečené po řádcích dlaždic: řazení podle jižní hrany, sloupce s ořezem, otisk čtverce, kontrola po čtvrtinách, odrazy za snímek |
| `Buildings/BuildingPainter` | kresba hotové budovy (tělo, sníh, přístavky, prosperita, stín, odraz) — jediný zdroj vzhledu pro pohled i řádek (`IBuildingCanvas`) |
| `Buildings/BuildingView` | pohyblivá budova ve scéně: staveniště, balon, velké dílo; hotovou část kreslí přes `BuildingPainter` |
| `Buildings/BuildingDrawContext` | stav snímku společný všem budovám, sprity předem vyhledané podle typu (bez skládání řetězců za snímek) |
| `Buildings/PixelPart` | jeden díl pohledu — líně vzniklý `SpriteRenderer`, zapisuje jen změny |

**Řazení:** budova = `SortingGroup` ve vrstvě `Objects` na jižní hraně
půdorysu (Custom Axis 0,1,0 → řazení od severu k jihu jako v MonoGame);
stíny a odrazy jsou ve vrstvě `Shadows` pod všemi budovami.

Kresba („co kde je") je v `CivDle.Art/Scene` bez enginu a testovaná proti
MonoGame; tady je jen „jak to dostat do Unity".

Přibývá ve F2: popisky (UI Toolkit), výběr myší.
