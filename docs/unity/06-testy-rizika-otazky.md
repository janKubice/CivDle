# 06 — Testy, rizika a otevřené otázky

**Stav:** schváleno 4. 10. 2026.

## 1. Testy

### 1.1 Výchozí stav (naměřeno 4. 10. 2026)

| Sada | Výsledek | Doba |
|---|---|---:|
| `CivDle.Core.Tests` | 1 942 prošlo, 8 přeskočeno (hands-off běhy kolonií), 0 selhalo | 21 s |
| `CivDle.Ui.Tests` | 714 prošlo, 0 selhalo | 7 s |
| Build `CivDle.sln -c Release` | 0 chyb, 1 varování (xUnit2013) | 8 s |

Laťka: testy jádra musí po každé fázi projít beze změny.

### 1.2 Vrstvy testů po převodu

| Vrstva | Nástroj | Co ověřuje | Kdy běží |
|---|---|---|---|
| Jádro | xUnit, `dotnet test` (net8.0) | simulace, obsah, savy, galaxie — **beze změny** | každý build |
| Kompatibilita jádra | `dotnet build -f netstandard2.1` | žádné API mimo .NET Standard 2.1 | každý build |
| `CivDle.Logic` + `CivDle.Art` | xUnit, `dotnet test` (`tests/CivDle.Art.Tests`) | malíři bit po bitu proti MonoGame (`SpriteParityTests`, 516 spritů), formátování, rozvržení HUD, vyhledávání, nástroje, průvodce, mozky ambientního života, vstup (+ převod jmen kláves), audio mix — přenesené z `CivDle.Ui.Tests` | každý build |
| Shoda základních typů | xUnit v `CivDle.Ui.Tests` | `Rgba`/`RectI` = MonoGame `Color`/`Rectangle` (20 000 náhodných vstupů) | každý build |
| `CivDle.World` | NUnit, EditMode | `TileSpace`, pooly, synchronizátory (simulace → správné pohledy), `RoadTile`, výběr myší u vysokých budov | `build.ps1` |
| `CivDle.UI` | NUnit, EditMode | každá obrazovka se sestaví z UXML bez výjimky, každý klíč `LocLabel` existuje ve všech jazycích, dosažitelnost funkcí | `build.ps1` |
| Celá hra | NUnit, PlayMode | boot → menu → nová hra → 600 tiků → uložit → načíst; smoke nástrojů; strop alokací za snímek; výkon referenčního města | `build.ps1` (volitelně), před milníky |
| Hotový player | `--smoke-boot`, `--smoke`, `--perf` | start s daty vedle exe, nástroje, doba snímku | `build.ps1 -Smoke`, před vydáním |
| Vzhled | referenční záběry MonoGame ↔ Unity | ~20 záběrů; cíl „stejná hra, hezčí světlo" | kontrolní body A (F2), B (F4), F8 — schvaluješ ty |

### 1.3 Zvláštní kontroly

* **Determinismus napříč runtimy** (F0): stejný seed, 6 000 tiků v Unity
  (Mono) a v CoreCLR → stejný otisk stavu. Jinak riziko R2.
* **Savy oběma směry** (F0, F8): save z MonoGame verze se načte v Unity
  a naopak, beze ztráty.
* **Profil a klávesy**: profil s přemapovanými klávesami z MonoGame se
  převede na stejné klávesy v Unity.
* **Kresba bit po bitu** (F1): export z Galerie spritů = dnešní výstup
  malířů (`LOOK_PREVIEW_DIR`).
* **Obsah v playeru**: hotové exe načte Domovinu, všech 6 světů, jazyky
  a ukázkový mod (zachytí chybějící DLL i cesty).

### 1.4 Jak spouštět

```bash
dotnet test tests/CivDle.Core.Tests -c Release
```

```powershell
tools\build\build.ps1                 # sync jádra + testy + build plné hry
tools\build\build.ps1 -SkipTests -Smoke
```

Unity testy jdou spustit i z editoru (Window ▸ General ▸ Test Runner).

---

## 2. Rizika

| # | Riziko | Pravděp. | Dopad | Prevence / řešení | Ukáže se |
|---|---|---|---|---|---|
| R1 | ~~`System.Text.Json` a jeho závislosti se v Unity přou s vestavěnými DLL~~ **vyřešeno ve F0:** funguje bez konfliktu | — | — | — | F0 ✔ |
| R2 | ~~Mono a CoreCLR dají v posledních bitech jiné výsledky~~ **vyřešeno ve F0:** otisky bit po bitu shodné | — | — | sonda determinismu zůstává v testech | F0 ✔ |
| R3 | **Výkon GameObjectů**: tisíce `SpriteRenderer` u kamery (budovy, stromy, chodci) a jejich synchronizace | střední | vysoký | pooly se stropem z `DetailLevel`, synchronizace jen viditelného a jen změn, atlas (batching), agregát z výšky; měřit Profilerem hned ve F2 na 25 000 budovách | F2 |
| R4 | **Vzhled se změní** (Linear, Light2D, Bloom, Shader Graph) a nebude se líbit | střední | střední | malíři se nejdřív přenesou beze změny (ověřeno bit po bitu), kontrolní body vzhledu A, B a C, rozhoduješ ty; parametry světla v datech atmosfér | F2/F4/F4b |
| R5 | Řazení s falešnou výškou (vysoké budovy, stromy, chodci za domem) a Custom Axis | střední | střední | pivot na jižní hraně, testy výběru a řazení, záběry s vysokými budovami v referenční sadě | F2 |
| R6 | Tilemap na nekonečné mapě (silnice, zóny, hrdla) — velké souřadnice, překreslení sousedů | nízká | střední | jen řídké dlaždice (silnice existují jen kde jsou), `RefreshTile` sousedů při změně; když nestačí, překryvy po chuncích jako textury | F2 |
| R7 | Přesnost `float` daleko od počátku | nízká | nízký | `TileSpace` od začátku; plovoucí počátek, až by ho hráč reálně potkal (měřit) | F2 |
| R8 | ~~Paměť cache chunků terénu~~ **vyřešeno ve F1:** chunk je textura 32×32 (1 texel = 1 dlaždice), 400 chunků ≈ 1,6 MB | — | — | — | F1 ✔ |
| R9 | Rozpad `GameplayScreen` (5 908 ř.) zanese regrese | střední | střední | rozdělit po zodpovědnostech, smoke po každém kroku, PlayMode testy | F3/F5 |
| R10 | UI Toolkit nemá vše, co Myra (runtime tooltipy, některé prvky), a ~60 obrazovek v UXML je hodně práce | jistá | střední | `TooltipManipulator`, vlastní elementy, šablony UXML znovupoužité napříč obrazovkami; počítáno v F3/F5 | F3/F5 |
| R11 | Font: metriky jiné než FontStashSharp → pevné šířky popisků v HUD nesedí | střední | nízký | font vybrat ve F3, šířky přes USS/měření místo konstant | F3 |
| R12 | Rozdíly vstupu (kolečko, jména kláves, fokus okna, virtuální myš z gamepadu) | střední | nízký | `InputTracker` s testy, převodní tabulka jmen, ruční test | F3/F6 |
| R13 | Testy render logiky se většinou píšou znovu → období s menším pokrytím | jistá | střední | synchronizátory testovat od začátku (EditMode), vizuální kontrolní body | F2–F4 |
| R14 | Unity 6000.5 není LTS → později upgrade | střední | nízký | jen oficiální API, upgrade až po vydání | průběžně |
| R15 | Dvojí údržba během převodu (MonoGame + Unity) | jistá | nízký | zmrazit herní změny do F8 | F1–F8 |
| R16 | Antivirus / SmartScreen u nepodepsaného exe | vysoká | střední | jako dnes: podpis (`-Sign`), `docs/steam/code-signing.md` | vydání |
| R17 | Licenční podmínky Unity (Personal má strop příjmů) | nízká | vysoký | ověřit aktuální podmínky Unity Personal před vydáním | před F8 |
| R19 | Lepší pixel art je otevřená práce — 300+ sprité, snadno se z ní stane nekonečné ladění | střední | střední | stylová příručka a ukázka 12 sprité ke schválení dřív, než se překreslí zbytek; zlepšuje se hlavně společný malíř (`LookPainter`, nástroje `PixelCanvas`), ne sprite po spritu | F4b |
| R20 | Ovládání na Steam Decku nikdo neověří (Deck není k dispozici) | střední | nízký | gamepad na Windows, okno 1280×800 pro handheld měřítko; Deck spouští Windows build přes Proton | F6 |
| R18 | Rozsah se nafoukne („když už jsme v Unity, přidáme…") | střední | vysoký | parita před novinkami; nápady do seznamu na potom | celé |

---

## 3. Otázky a rozhodnutí

### Rozhodnuto (4. 10. 2026)

Všechny otázky jsou uzavřené.

| # | Otázka | Rozhodnutí |
|---|---|---|
| Q1 | Přístup | **idiomatický přepis** prezentace (jádro zůstává jako DLL) |
| Q2 | Verze Unity | **6000.5.1f1** |
| Q3 | UI | **UI Toolkit** |
| Q4 | Platformy build skriptu | **Windows x64** |
| Q5 | MonoGame verze | **zůstává**; smazání jen navrhnu po M4, udělá se na tvůj pokyn |
| Q6 | Jádro v Unity | **DLL** |
| Q7 | Font | **Noto Sans** (OFL) |
| Q8 | Company name | **Star Software** |
| Q9 | DLL jádra v gitu | bez odpovědi → **generovat skriptem**, v `.gitignore` |
| Q10 | App ID | plná hra **5045220**, demo **5262680** |
| Q11 | Git | **lokální commity** ve větvi `unity-port`, nic se nepushuje |
| Q12 | Záloha JSON | když STJ neprojde, **rovnou** Newtonsoft (jen napíšu proč) |
| Q13 | Determinismus Mono vs. CoreCLR | rozdíl v posledních bitech se **přijímá**, jen se změří a zapíše |
| Q14 | Steam Deck | **není** — gamepad se ověří běžným ovladačem na Windows |
| Q15 | Vzhled | **pixel art zůstává**, sprity se mají udělat lepší → nová fáze **F4b** |
| Q16 | Kam čistá logika a kresba | **.NET knihovny vedle jádra** (`src/CivDle.Logic`, `src/CivDle.Art`), ne Unity asmdefy |
