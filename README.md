# CivDle

2D top-down idle city-builder: hráč staví město a výrobní řetězce, civilizace
se časem rozrůstá sama — od vesnice po planetární aglomeraci a galaxii šesti
světů. **Unity 6 (URP 2D) + simulační jádro v čistém C#.** Návrh hry je
v design dokumentech v kořeni repozitáře (`tech-stack.md`, `mvp-roadmap.md`,
`docs/endgame.md`, `docs/svety-design.md`, …), pravidla vývoje v `CLAUDE.md`,
převod z MonoGame na Unity v `docs/unity/`.

## Spuštění (vývoj)

Vyžaduje **Unity 6000.5.1f1** s modulem Windows Build Support (Mono)
a **.NET SDK 8+**.

```powershell
tools\build\open-unity.cmd
```

Skript přeloží jádro pro Unity (`tools\build\sync-unity-plugins.ps1`)
a otevře projekt `unity/`. V editoru spusť scénu `Boot`. Po změně jádra
(`src/CivDle.Core`, `Logic`, `Art`) znovu přelož: menu **CivDle ▸ Přeložit
jádro**. Nastavení projektu (scény, render, písma, UI) se obnoví menu
**CivDle ▸ Nastavit projekt**.

V editoru se savy a nastavení zapisují do `dist/unity/editor-profile`;
skutečný profil hráče (`%APPDATA%\CivDle`) se jen čte.

## Build

```powershell
tools\build\build.ps1                    # plná hra → dist\unity\win64
tools\build\build.ps1 -Edition demo      # demo    → dist\unity\win64-demo
tools\build\build.ps1 -Smoke -SmokeRun   # + kontrola hotového exe a průjezd hrou
```

Dvojklikem totéž: `tools\build\build-plna-hra.cmd`, `build-demo.cmd`.
Všechny volby (testy, měření výkonu, snímky do obchodu, trailer, zip, podpis,
SteamCMD) popisuje [`docs/unity/05-build.md`](docs/unity/05-build.md). Vedle
exe leží `data/` s JSON definicemi — obsah je záměrně editovatelný (mody,
ladění balance).

## Testy

```powershell
dotnet test tests\CivDle.Core.Tests     # jádro (simulace, obsah, save)
dotnet test tests\CivDle.Art.Tests      # logika prezentace a kresba (bez Unity)
```

Unity testy (EditMode, PlayMode) běží z Test Runneru v editoru nebo
v dávce: `build.ps1` pouští EditMode, s `-PlayModeTests` i PlayMode.

## Struktura

```
data/                     obsah hry v JSON (budovy, suroviny, výzkum, světy, jazyky, …)
src/CivDle.Core/          jádro: obsah, generátor, simulace, galaxie, save (bez Unity)
src/CivDle.Logic/         logika prezentace: kamera, LOD, texty HUD, zvuk, vstup (bez Unity)
src/CivDle.Art/           kresba spritů a scény do pixelů (bez Unity)
unity/                    Unity projekt: World (render), UI (UI Toolkit), App (kořen, nástroje)
tests/                    xUnit testy jádra a kresby
tools/build/              build, synchronizace jádra, šablony SteamPipe
docs/                     návrh pozdní hry, světů, převodu na Unity, Steam
src/CivDle/               původní MonoGame verze (reference, do rozhodnutí o smazání)
```

Simulace je čistá C# knihovna tikající pevným krokem; render ji jen čte
a nikdy do ní nezapisuje. Obsah je data-driven (`data-driven-content.md`):
definice v JSON se při startu fail-fast zvalidují a simulace na ně odkazuje
indexy.

## Ovládání

| Akce | Klávesnice a myš | Ovladač |
|---|---|---|
| Posun mapy | WASD / šipky / tažení pravým či prostředním tlačítkem | levá páčka, kříž |
| Zoom | kolečko (ke kurzoru) | spouště |
| Kurzor | myš | pravá páčka (A = klik, B = zpět) |
| Stavění | katalog budov dole, levý klik postaví, pravý klik / Esc zruší | Y = katalog |
| Ruční těžba | klik na strom nebo kámen | A |
| Pauza | Esc | Start |

Klávesy jdou přemapovat v Nastavení; celý přehled je ve hře pod **Jak hrát**.

## Mody

Složka `mods/` vedle hry: každá podsložka s `mod.json` přebíjí nebo doplňuje
JSON z `data/`. Odebírané mody ze Steam Workshopu se načtou taky (napřed
Workshop, pak vlastní složka). Správce modů ve hře ukáže, co je zapnuté a co
rozbité, a vlastní mod publikuje do Workshopu.

## Ukládání

Profil hráče: `%APPDATA%\CivDle\` — `settings.json`, `saves\save.civdle`
(hlavní město), `saves\challenge.civdle` (výzva), archiv měst a obrázky.
Save je binární, komprimovaný a verzovaný; stejný soubor načte Unity
i MonoGame verze. Save, který nejde načíst, se před přepsáním odloží vedle.
