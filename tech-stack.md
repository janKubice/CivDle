# Tech Stack — Idle City Builder

*Pracovní dokument · verze 0.2 (Unity, říjen 2026)*

Technologická dokumentace pro plnohodnotnou Steam verzi navazující na tech demo (itch.io). Žánr: top-down 2D idle / city-builder s lehkou správou výrobního řetězce. Cíl: vizuálně rostoucí město až po civilizaci o milionech obyvatel na (prakticky) nekonečné mapě.

Podrobná architektura Unity verze: [`docs/unity/02-architektura.md`](docs/unity/02-architektura.md); jak a proč se hra převáděla z MonoGame: [`docs/unity/README.md`](docs/unity/README.md).

---

## 1. Vůdčí princip

Celý stack stojí na jednom rozhodnutí, které je potřeba držet od prvního commitu:

> **Simulace a vykreslování jsou dvě oddělené vrstvy, které o sobě vědí co nejméně.**

Populaci a ekonomiku *simuluješ jako čísla* (levné — milion je jen `int`). *Vykresluješ jen to*, co se vejde na obrazovku (pár tisíc spritů max). Milion agentů se nikdy nerenderuje, protože se na obrazovku nevejde. Tohle rozhodnutí je jediná věc, která rozhoduje o tom, jestli hra škáluje, nebo ne — všechno ostatní je vyměnitelné. Že je vyměnitelné doopravdy, ukázal převod z MonoGame na Unity: simulační jádro přešlo beze změny.

---

## 2. Jazyk a runtime

| Vrstva | Volba | Poznámka |
|---|---|---|
| Jádro (simulace, obsah, save) | **C#, `netstandard2.1` + `net8.0`** | Jeden zdroják, dva cíle: Unity (Mono) i testy a nástroje (.NET 8). |
| Unity strana | **C# 9** (Unity 6) | Vyšší verze jazyka Unity nepřekládá. |
| Styl kódu | **Data-oriented jádro, OOP kolem** | Struktury v plochých polích v tiku; všechno ostatní normální třídy (CLAUDE.md). |

Jádro nezná `UnityEngine` — překládá se mimo Unity (`tools\build\sync-unity-plugins.ps1`) a Unity ho dostane jako hotové DLL. Díky tomu se dá celé testovat v xUnit bez editoru.

---

## 3. Engine: Unity 6 (URP 2D)

Hra začala na **MonoGame** (framework, „žádný balast") a v říjnu 2026 přešla na **Unity 6000.5 s URP 2D** (rozhodnutí a důvody v `docs/unity/`). Unity dává to, co by se v MonoGame psalo ručně měsíce: osvětlení a Bloom, UI Toolkit s layoutem, Input System s ovladačem, profiler, build pipeline.

Pravidlo „nepiš si engine" platí dál, jen obráceně: **Unity se nepoužívá na herní logiku.** GameObjecty jsou jen pro to, co je vidět; herní čísla nikdy v Inspectoru; simulace je čistá knihovna.

MonoGame verze (`src/CivDle`) zůstává v repu jako reference, dokud se nerozhodne o jejím smazání.

---

## 4. Architektura: rozdělení SIM / RENDER

```
┌─────────────────────────────────────────────┐
│  JÁDRO  (CivDle.Core — čisté C#)             │
│  · tik 10–20× / s (ne 60+)                   │
│  · populace, ekonomika, produkční řetězec    │
│  · plochá pole struktur, žádné GC spiky      │
│  · nezná Unity, nezná obrazovku              │
└───────────────────────┬─────────────────────┘
                        │  jen čtení
                        ▼
┌─────────────────────────────────────────────┐
│  LOGIKA PREZENTACE (CivDle.Logic, Art)       │
│  · co a jak kreslit — bez UnityEngine        │
│  · kresba spritů, syntéza zvuku, texty HUD   │
└───────────────────────┬─────────────────────┘
                        ▼
┌─────────────────────────────────────────────┐
│  UNITY  (World, UI, App — 60 FPS)            │
│  · vykresluje jen viditelné chunky           │
│  · culling + LOD podle zoomu                 │
│  · panáčci / auta / vlaky = vizuální dekorace│
│  · nikdy nemění stav simulace                │
└─────────────────────────────────────────────┘
```

Render vrstva čte ze simulace, ale nikdy do ní nezapisuje. Díky tomu můžeš simulaci tikat jiným tempem než render, pauzovat ji, přetáčet offline progres, nebo ji celou přepsat, aniž bys sáhl na grafiku.

---

## 5. Simulační vrstva (detail)

- **Tik ~10–20 Hz.** Idle hra nepotřebuje simulovat na 144 FPS. Nižší frekvence = víc prostoru pro víc entit.
- **Data-oriented layout.** Entity jako struktury v souvislých polích (SoA / `struct[]`), ne třídy s referencemi. Cílem je, aby CPU četlo paměť sekvenčně.
- **Produkční řetězec jako graf zdrojů.** Uzly = budovy (produkují / spotřebovávají), hrany = tok materiálu.
- **Populace jako agregát.** Milion lidí = statistiky (počty, spokojenost, poptávka), ne milion objektů. Jednotliví panáčci existují jen jako vizuál blízko kamery.
- **Deterministická.** Seed + tiky; stejný save dá stejný výsledek na každém počítači (Mono i CoreCLR — sonda determinismu ve smoke testu).
- **Offline progres** a souhrnná simulace neaktivních světů galaxie jsou čistá čísla, ne dohánění každého tiku.

---

## 6. Renderovací vrstva (detail)

- **Chunking mapy.** Terén je čistá funkce šumu; textury chunků se pečou jen kolem kamery.
- **Culling** a **LOD podle zoomu:** zblízka jednotlivé budovy, lidé a auta; z dálky mapa hustoty, světla a tahy (`WorldLod`).
- **Sprity se kreslí kódem** (`CivDle.Art`, `PixelCanvas`) a skládají do atlasu za běhu (`RuntimeSpriteAtlas`) — žádné binární assety, mody přidají PNG.
- **Bez alokací za snímek** ve světě: pooly, předpočítané texty, pečení jen při změně.

---

## 7. UI

**UI Toolkit** (UXML + USS), písmo **Noto Sans** (OFL) se záložními písmy pro symboly. Texty a čísla skládá `CivDle.Logic` (testovatelné bez Unity), Unity vrstva jen staví prvky a drží je (`HudController`, obrazovky v `ScreenStack`).

---

## 8. Perzistence / save systém

- **Formát:** vlastní binární sekční formát (komprimovaný, verzovaný), čte ho jádro — Unity i MonoGame verze načtou tytéž savy.
- **Struktura:** hlavička (verze, seed, svět, pravidla) + sekce; galaxie nese snímky neaktivních světů jako celé savy.
- **Bezpečnost:** save, který nejde načíst, se před přepsáním odloží vedle (`save.necitelny-…`).

---

## 9. Podpůrné knihovny (drž seznam krátký)

| Účel | Volba | Poznámka |
|---|---|---|
| Data (JSON) | System.Text.Json | Obsah hry; v Unity přes jádro. |
| Zvuk | vlastní syntéza (`SoundSynth`) | Žádné zvukové soubory; Unity jen přehrává. |
| Vstup | Unity Input System | Klávesnice, myš, ovladač. |
| Steam | **Steamworks.NET** (Unity balíček 2024.8.0) | Achievementy, statistiky, Workshop, přátelé. |

Princip: každou závislost si zasluž. Míň knihoven = míň balastu, míň konfliktů, míň updatů.

---

## 10. Steam integrace

- **Steamworks.NET** jako obálka nad lokální platformou: achievementy a statistiky se zapisují do Steamu i do souboru v profilu — hráč bez Steamu o nic nepřijde.
- **Workshop:** odebrané mody se načtou do hry, vlastní mod jde ze správce modů publikovat.
- **Přátelé:** karavany vozí kamarádi ze Steamu (jméno a obrázek).
- Sdílené žebříčky zatím ne (jen lokální rekordy).

---

## 11. Nástroje a build

- **Build:** `tools\build\build.ps1` (plná hra / demo, testy, smoke, měření, snímky do obchodu, trailer, zip, podpis, SteamCMD) — viz [`docs/unity/05-build.md`](docs/unity/05-build.md).
- **Testy:** jádro xUnit (`dotnet test`), Unity EditMode + PlayMode (Unity Test Framework).
- **Cílová platforma:** Windows x64.

---

## 12. Hlavní rizika a jak jim předejít

| Riziko | Prevence |
|---|---|
| **Renderování „milionu" entit** | Nikdy nerenderuj populaci. Jen čísla + LOD. |
| **Herní logika v enginu** | Simulace je knihovna bez Unity; MonoBehaviour jen skládá a kreslí. |
| **GC spiky** | Data-oriented struktury v polích; testy alokací tiku (jádro) i snímku (Unity). |
| **Scope creep** | IN/OUT tabulka v `mvp-roadmap.md` je zákon. |
| **Save soubory bez verzování** | Hlavička s verzí; staré savy se migrují nebo odloží, nikdy tiše nepřepíšou. |

---

## 13. Shrnutí stacku

```
Jádro            →  C# · netstandard2.1 + net8.0 · data-oriented · tik 10–20 Hz
Engine           →  Unity 6 (URP 2D) · Windows x64
Render           →  sprity kreslené kódem · atlas za běhu · chunking · culling · LOD
UI               →  UI Toolkit (UXML + USS) · Noto Sans
Zvuk             →  vlastní syntéza
Save             →  vlastní binární sekční formát, verzovaný
Steam            →  Steamworks.NET
Verzování        →  Git
```

**Jádro filozofie:** simulace jsou čísla, render je iluze. Drž je oddělené a všechno ostatní je jen detail.
