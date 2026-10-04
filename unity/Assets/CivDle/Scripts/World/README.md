# CivDle.World

Svět ve scéně: promítnutí simulace do Unity (docs/unity/02-architektura.md §7).
Simulaci jen **čte** — nic do ní nezapisuje.

| Soubor | Zodpovědnost |
|---|---|
| `TileSpace` | jediný převod souřadnic hra (Y dolů, world pixely) ↔ Unity (Y nahoru, 1 jednotka = 1 dlaždice) |
| `RuntimeTextures` | pixely z kresby (`Rgba`, řádky shora) → `Texture2D` (řádky zdola), bodové vzorkování |
| `CameraRig` | logická kamera `Camera2D` (z `CivDle.Logic`) → Unity kamera, viditelné dlaždice |
| `Terrain/TerrainChunkSync` | terén po chuncích 32×32: pool objektů a textur, pečení přes `TerrainChunkBaker`, přepékání po období/terraformaci, strop 400 chunků |

Přibývá ve F2: silnice (Tilemap), budovy, dekorace, popisky, agregátní pohled,
překryvy — každý jako samostatný synchronizátor.
