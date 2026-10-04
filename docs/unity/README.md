# CivDle → Unity: dokumentace převodu

**Stav:** schváleno 4. 10. 2026 — závazný plán práce (jako `mvp-roadmap.md`
pro první verzi hry). Práce běží v lokální větvi `unity-port`.

**Rozhodnuto:** idiomatický Unity přepis všeho viditelného (simulační jádro
zůstává jako DLL), **Unity 6000.5.1f1**, **UI Toolkit**, build pro
**Windows x64**, pixel art zůstává a dostane **lepší sprity** (fáze F4b).

## Dokumenty

| # | Dokument | Obsah |
|---|---|---|
| 01 | [Audit](01-audit.md) | co dnes existuje: rozsah, vrstvy, render, UI, audio, vstup, Steam, data, savy, build, testy — naměřeno |
| 02 | [Architektura](02-architektura.md) | cílová podoba v Unity: jádro jako DLL, assembly, scény, `WorldPresenter` a synchronizátory, světlo, UI Toolkit, vstup, audio, Steam, cesty |
| 03 | [Mapa převodu](03-mapa-portu.md) | kam patří každý z 227 souborů herní vrstvy, převod API, osud testů a skriptů |
| 04 | [Roadmapa](04-roadmapa.md) | fáze F0–F8, kritéria „hotovo", odhady, milníky, kontrolní body vzhledu, seznam parity |
| 05 | [Build skript](05-build.md) | rozhraní a chování `tools/build/build.ps1`, výstup, podpis, Steam |
| 06 | [Testy, rizika, rozhodnutí](06-testy-rizika-otazky.md) | testovací strategie, 20 rizik, všechna rozhodnutí |

## Shrnutí v deseti bodech

1. **Simulace zůstává.** Jádro (55 763 řádků, 1 942 testů) je bez enginu
   a data-oriented — přesně podle `CLAUDE.md`. Přeloží se pro .NET Standard 2.1
   s desítkou drobných úprav a Unity ho dostane jako DLL; testy běží dál.
2. **Všechno viditelné se přepíše „po unitovsku":** GameObjecty se
   `SpriteRenderer` z poolů, Tilemap pro silnice a překryvy, `ParticleSystem`,
   Global Light 2D, Bloom, Shader Graph pro vodu, mraky, mlhu a lávu,
   TextMeshPro pro popisky, UI Toolkit (UXML + USS) pro obrazovky.
3. **Jen to, co je vidět.** `WorldPresenter` s deseti synchronizátory
   promítá simulaci do scény jen u kamery a jen při změně; z výšky pečené
   textury hustoty — milion obyvatel nikdy nebude milion objektů.
4. **Lepší pixel art, nové světlo.** Procedurální malíři se nejdřív
   přenesou beze změny (ověří se bit po bitu), pak se ve fázi F4b udělají
   lepší (rampy barev, materiály, obrysy — pořád pixel art). Směr vzhledu
   schvaluješ na třech kontrolních bodech (A: světlo, B: atmosféra,
   C: ukázka nových spritů).
5. **Žádné binární assety ani teď.** Sprity, terén, planety i zvuky vznikají
   za běhu z dat — kvůli modům a data-driven obsahu to tak zůstane.
6. **Data, mody a savy zůstávají, kde jsou:** `data/` a `mods/` v repu
   (build je kopíruje vedle exe), profil a savy v `%APPDATA%\CivDle` —
   rozehraná hra i nastavení přejdou bez migrace.
7. **Build skript** `tools/build/build.ps1` (+ dvojklikové
   `build-plna-hra.cmd`, `build-demo.cmd`): přeloží jádro, pustí testy,
   postaví Windows player v batchmode, přidá data, volitelně smoke test,
   zip, podpis, snímky do obchodu a nahrání do Steamu.
8. **Roadmapa:** 10 fází (F0–F8 + F4b), **80–110 člověkodnů**, milníky
   M1 „Unity ukazuje moje město", M2 „začátek hry je hratelný",
   M3 „všechno je dostupné", M4 „vydatelné z Unity".
9. **Největší rizika** řeší F0 spiky (JSON v Unity, determinismus Mono vs.
   CoreCLR, načtení dnešního savu) a F2 měření výkonu GameObjectů na městě
   s 25 000 budovami.
10. MonoGame verze **zůstává** jako reference a záloha; smazání jen
    navrhnu po M4 a udělá se na tvůj pokyn.

## Rozhodnutí

Všechny otázky jsou uzavřené — přehled v
[06 §3](06-testy-rizika-otazky.md#3-otázky-a-rozhodnutí): company
**Star Software**, font **Noto Sans**, App ID plná hra **5045220** / demo
**5262680**, lokální commity, záloha JSON rovnou na Newtonsoft, rozdíly
determinismu Mono/CoreCLR se přijímají, Steam Deck není k dispozici.

## Co je na stroji připravené

* Unity **6000.5.1f1** s Windows Build Support (Mono); dál 6000.2.8f1
  a 6000.2.12f1.
* .NET SDK 10.0.100 (jádro na .NET 8 s ním jde přeložit i otestovat).
* Build i všechny testy dnešní verze jsou zelené (1 942 + 714).
