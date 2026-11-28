# CivDle – propagační materiály

Všechno je z reálných záběrů hry: hra se spustí v automatickém režimu,
vypěstuje města a světy galaxie, nafotí je nebo natočí a skripty v
`tools/promo` z toho udělají trailer, GIFy a porovnání. Na obrázcích ani ve
videu nejsou slogany, jen logo hry (a v GIFech do popisu krátké nadpisy).

Média se do gitu necommitují (jsou v `.gitignore`) — vyrobí se znovu
příkazy níže.

| Složka | Co v ní je | Kam to patří |
|---|---|---|
| `video/civdle-trailer.mp4` | Trailer 1080p60, vlastní hudba, stříhaný do taktu | Steam, YouTube, press kit |
| `video/civdle-trailer-music.wav` | Hudba traileru (syntetizovaná, naše — bez licence) | |
| `steam/description/<jazyk>/NN_*.gif` | GIFy 616 px do popisu hry (5 jazyků) | Steamworks → popis hry |
| `steam/description/<jazyk>/NN_*.mp4` | Totéž jako ostré video 1232 px | editor popisu (nahrání videa) |
| `screenshots/*.png` | Screenshoty 1920×1080 (16 záběrů, z toho dva velkoměsto) | Steam (8–10 kusů), press kit |
| `porovnani/NN-*/` | Kontrolní sada vzhledu po každé změně | ladění vizuálu |
| `porovnani/NN-*-srovnani/` | Obrázky před/po (celý záběr + výřez 1:1) | |
| `raw/` | Surové sekvence PNG záběrů traileru, mezivýstupy | |

## Jak to znovu vygenerovat

Hra se vždy nejdřív přeloží (`tools\build\build.ps1`); skripty to umí samy.

```
tools\promo\look.ps1 -Name 04-neco                 # kontrolní sada vzhledu (6 záběrů)
python tools\promo\compare.py promo\porovnani\03-barvy promo\porovnani\04-neco promo\porovnani\04-neco-srovnani "Popis změny"

tools\promo\cinematic.ps1                          # filmové záběry traileru (1080p60, desítky minut)
tools\promo\cinematic.ps1 -Preview                 # rychlý náhled (540p30)
python tools\promo\music.py                        # hudba
python tools\promo\trailer.py [--nahled]           # střih traileru
python tools\promo\sections.py [czech english …]   # GIFy do popisu na Steamu
python tools\promo\sections.py --nahled            # kontrola nadpisů ve všech jazycích

dist\unity\win64\CivDle.exe -batchmode --capture promo\screenshots --promo   # screenshoty
```

* **Záběry traileru** jsou data: `src/CivDle.Logic/Capture/CinematicShots.cs`
  (svět, semínko, chvíle dne, jízda kamery, časosběr). Délky jsou v taktech
  hudby (100 BPM, takt 2,4 s); `tools/promo/trailer.py` má stejný seznam
  a při startu ověří, že snímky stačí.
* **Velkoměsto** (metropole v traileru, snímky `15-metropolis*`) staví
  `src/CivDle.Logic/Capture/MetropolisFixture.cs` — pozdní éra, věžáky ve
  středu, průmysl na okraji. Ostatní města se pěstují jako ve hře
  (`CityFixture`, první éra a měřítko).
* **Hudba** je skládaná v kódu (`tools/promo/music.py`): akordy po taktech,
  téma lesního rohu, bicí a náběhy na místech střihu. Délka 36 taktů = délka
  traileru.
* **GIFy**: `tools/promo/sections.py` — seznam sekcí (které záběry, jak rychle)
  a přeložené nadpisy (`TITLES`). Nadpis kreslí nápis značky (`tools/civdle_logo.py`).
