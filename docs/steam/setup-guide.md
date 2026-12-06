# Steamworks od nuly: co udělat a v jakém pořadí

Návod předpokládá, že hru vydáváš sám. Kroky jsou v pořadí, ve kterém je Steam
odemyká — přeskočit se nedají.

---

## 0. Než začneš (jednorázově, trvá dny)

1. **Partner účet** — <https://partner.steamgames.com>. Potřebuješ IČO nebo
   rodné číslo (daňový formulář), bankovní účet a doklad totožnosti.
2. **Daňový dotazník** (W-8BEN pro ČR). Bez něj ti Steam nevyplatí nic. Vyřízení
   trvá i týden.
3. **Zaplať poplatek za aplikaci** — 100 USD za App ID. Vrátí se ti, až hra
   vydělá 1 000 USD.
4. Steam ti přidělí **App ID** (číslo jako `2345670`). Zapiš si ho, budeš ho
   potřebovat všude.

> **Do App ID se nedá nic naprogramovat.** Steam achievementy ani žebříčky
> nejdou testovat bez něj — proto je hra postavená tak, že běží úplně
> bez Steamu a Steam se do ní zapojí až potom. Viz `platform-integration.md`.

---

## 1. Založ App ID a základní nastavení

Steamworks → *Apps & Packages* → tvá aplikace.

| Sekce | Co vyplnit |
|---|---|
| Application → General | Jméno, podpora, jazyky |
| Application → Store Settings | Kategorie, žánry, tagy — vše z `tags-categories-assets.md` |
| Store Presence → Basic Info | Texty z `store-page-cs.md` a `store-page-en.md` |
| Store Presence → Graphical Assets | Kapsle vygenerované přes `--capsules` |
| Store Presence → Screenshots | Screenshoty z `--capture`, min. 5 |
| Store Presence → Trailers | Video (ne GIF) |

**Store stránku můžeš zveřejnit dřív, než je hra hotová** — a měl bys.
Wishlisty před vydáním jsou to jediné, co rozhoduje o viditelnosti v den vydání.
Steam vyžaduje **minimálně 2 týdny** mezi zveřejněním stránky a vydáním.

---

## 2. Depoty a nahrání buildu

**Depot** = balík souborů pro jednu platformu. Minimum je jeden.

1. *SteamPipe → Depots* → přidej depot (dostane ID `<AppID>+1`: plná hra
   **5045221**, demo **5262681** — kdyby dostal jiné, oprav ho
   v `tools/build/steam/app_build_*.vdf`).
2. Stáhni **SteamCMD** (stačí rozbalit) a přidej ho do PATH, nebo nastav
   `CIVDLE_STEAMCMD`.
3. Sestav a nahraj jedním příkazem — skript vyplní šablonu SteamPipe, ověří, že
   ve výstupu není `steam_appid.txt`, a spustí SteamCMD. Heslo a Steam Guard
   zadáváš ty, skript je nezná:

```powershell
tools\build\build.ps1 -Smoke -Upload beta -SteamAccount <účet>
tools\build\build.ps1 -Edition demo -Smoke -Upload beta -SteamAccount <účet>
```

4. Ve Steamworks → *SteamPipe → Builds* přiřaď build k větvi a **publikuj
   změny** (`setlive` je v šablonách schválně prázdné — na `default` jde build
   jen tvým rozhodnutím).

Podrobnosti (podpis exe, verze, demo): `docs/unity/05-build.md`.

---

## 3. Achievementy

Steamworks → *Application → Achievements*. Hra jich má **100** — přesně
limit, který Steam povolí hře, než projde prověřením (víc až po splnění
„Profile Features"; test `TheGameStaysWithinSteamsAchievementLimit` hlídá, že
se nepřekročí). Všechno je připravené pro **hromadný import**:

| Soubor (`docs/steam/generated/`) | Co v něm je |
|---|---|
| `achievements-definitions.csv` | API jména, `spoiler` (= skryté ve hře), oprávnění `Client` |
| `achievements-localization.csv` | jméno a popis v angličtině, češtině, němčině, polštině a španělštině |
| `achievement-icons/ACH_*_ACHIEVED.png` | ikona 256×256 (odemčená) |
| `achievement-icons/ACH_*_UNACHIEVED.png` | ikona 256×256 (zamčená, odbarvená) |
| `achievement-icons-overview.png` | přehled všech ikon na jednom archu (ke kontrole) |

Postup:

1. Nejdřív v *Application → General* zapni jazyky **English, Czech, German,
   Polish, Spanish** — lokalizační CSV má sloupce `english`, `czech`,
   `german`, `polish`, `spanish` a Steam bere jen zapnuté jazyky.
2. Na stránce achievementů přetáhni do pole pro nahrávání
   `achievements-definitions.csv` a všech 200 ikon z `achievement-icons/`
   (jmenují se `API_ACHIEVED.png` / `API_UNACHIEVED.png`, Steam je přiřadí
   sám).
3. Pak přetáhni `achievements-localization.csv`.
4. Klikni **Publish** v sekci *Stats & Achievements*. Bez publikace se
   achievementy ze hry neodemknou ani v testu.

> **Podklady se negenerují ručně.** Když se změní achievementy, statistiky
> nebo žebříčky, obnoví se z dat: `STEAM_EXPORT=1 dotnet
> test --filter SteamworksExport` (CSV) a `STEAM_ICONS=1 dotnet test
> --filter AchievementIcon` (ikony). Testy bez proměnných hlídají, že
> commitnuté soubory sedí s daty.

16 achievementů je **účetních** (galaxie a výzvy): odemykají se z profilu
hráče (kolonie, hvězdy světů, obchodní trasy, dohrané výzvy) a fungují na
Domovině i na koloniích.

---

## 4. Statistiky

Statistiky jsou čísla za hráčem (Steam je synchronizuje mezi stroji).
Hromadný import nemají — zadej je ručně podle `docs/steam/generated/stats.csv`
(13 řádků: jméno, typ, výchozí hodnota).

Steamworks → *Application → Stats*: pro každou *New Stat*, **API Name** přesně
z CSV, *Set By* = **Client**, *Increment Only* nezaškrtávej.

**Pozor na `INT` vs `FLOAT`:** síla ×N (`STAT_TOTAL_POWER`) přeroste `int`
velmi rychle, proto je FLOAT. U FLOAT nech `Max Change` prázdné, jinak ti Steam
velké skoky zahodí jako podezřelé.

---

## 5. Žebříčky

**Ručně nic nezakládej.** Hra si každý žebříček najde, a když neexistuje,
založí ho sama (`FindOrCreateLeaderboard`) se správným řazením a zobrazením.
Přehled je v `docs/steam/generated/leaderboards.csv`:

| Žebříček | Řazení | Zobrazení | Co měří |
|---|---|---|---|
| `LB_TOTAL_POWER` | Descending | Numeric | síla civilizace ×N (posílá se jako 1000 × log₁₀, hra ukáže přesně) |
| `LB_PEAK_POPULATION` | Descending | Numeric | nejlidnatější město (strop int32 ≈ 2,1 miliardy) |
| `LB_ASCENSIONS`, `LB_LEGACIES`, `LB_GRAND_WORK`, `LB_BUILDINGS`, `LB_CITIES_ABSORBED`, `LB_TILES_EXPLORED` | Descending | Numeric | jak se jmenují |
| `LB_GALAXY_STARS` | Descending | Numeric | hvězdy světů galaxie (max. 24) |
| `LB_FASTEST_ASCENSION` | Ascending | Time (ms) | nejrychlejší první Vzestup čistého běhu (herní čas) |
| `LB_CHALLENGE_<VÝZVA>` (11×) | Ascending | Time (ms) | nejrychlejší dohrání výzvy (herní čas) |

Časy se měří v **herním čase** (tiky simulace), ne reálném — rychlost hry ani
výkon počítače výsledek nemění, a výzvy mají pevný seed, takže se v nich
poměřuje opravdu jen hra. Přesná hodnota jede v detailech zápisu, takže hra
ukáže přesné číslo i tam, kde Steam ukazuje převedené skóre. S modem se do
sdílených žebříčků neposílá nic.

---

## 6. Steam Cloud

Steamworks → *Application → Steam Cloud* → **Auto-Cloud** (bez kódu — Steam
synchronizuje soubory ve složce profilu sám).

| Položka | Hodnota |
|---|---|
| Byte quota | 200 000 000 (200 MB — save galaxie nese snímky všech světů) |
| Number of files | 500 |
| Root (všechny řádky) | `WinAppDataRoaming` (`%APPDATA%`) |
| Subdirectory | `CivDle` |
| Pattern | `profile.json`, `settings.json` |
| Pattern (Subdirectory `CivDle/saves`) | `*.civdle`, `platform.json` |
| Pattern (Subdirectory `CivDle/saves/archiv`) | `*.civdle` |

Do cloudu **nedávej** `saves/obrazky` (fotky, videa) a odložené nečitelné
savy (`save.necitelny-*`) — jsou velké a nejsou to postup. Save je sekce po
sekcích a čte ho jádro tolerantně, takže sync mezi verzemi rozehranou hru
nerozbije. Otestuj na dvou strojích: uložit na jednom, spustit na druhém.

---

## 6b. Rich Presence (co hráč dělá, vidí přátelé)

Steamworks → *Community → Rich Presence* → nahraj
`docs/steam/generated/rich-presence.vdf` (všech pět jazyků v jednom
souboru; generuje se s ostatními podklady, `STEAM_EXPORT=1`).

Hra posílá stav jednou za pár sekund (jen změnu): *V hlavním menu*,
*Zakládá vesnici*, *Staví Trondheim · 1,2M obyvatel*, *Kolonie na Duně ·
…*, *Výzva: Tvrdá zima*. Jména světů a výzev překládá Steam vnořenými
tokeny (`#World_<id>`, `#Challenge_<id>`). Texty jsou v
`data/lang/*.json` pod `presence.*` — překládají se s ostatními.

Hra také **pozastaví hru, když hráč otevře Steam overlay** (Shift+Tab).

---
## 7. Workshop

**Vypnutý (5. 12. 2026).** Modování je ze hry odstraněné (editor modů,
načítání modů, nahrávání na Workshop) a Workshop je ve Steamworks skrytý.
`workshop.md` zůstává jen jako záznam, jak byl nastavený.

---

## 8. Než pošleš hru na review

Steam kontroluje build ručně, trvá to 1–5 pracovních dní. Nejčastější důvody
zamítnutí, na které narazíš:

- **Zaškrtnutá kategorie, kterou build nemá.** Máš-li v kategoriích „Steam
  Achievements", musí se aspoň jeden opravdu odemknout.
- **Screenshoty nejsou ze hry.** Koláže, loga a texty přes celý obrázek Steam
  odmítá. Proto je `--capture` režim — fotí skutečnou hru.
- **Chybí Store stránka v angličtině.** Čeština nestačí ani pro české studio.
- **Hra nejde spustit z čistého systému.** Otestuj na stroji bez .NET SDK.
- **Nesouhlasí název** mezi App ID, store stránkou a spustitelným souborem.

---

## 9. Checklist před vydáním

```
[ ] App ID zaplacené, daňový formulář schválený
[ ] Store stránka zveřejněná ≥ 14 dní před vydáním
[x] 14 screenshotů z --capture --promo (kategorie „ze hry“, vitrína achievementů „herní
    nabídka“), staré z MonoGame smazané — zveřejněno 5. 11. 2026
[ ] Trailer nahraný
[ ] Všechny kapsle ve správných rozměrech
[x] 100 achievementů naimportovaných (CSV + ikony, 5 jazyků) a PUBLIKOVANÝCH (31. 10. 2026)
[x] 13 statistik zadaných podle stats.csv (publikováno 31. 10. 2026)
[x] 21 žebříčků založených předem s anglickými názvy (hra je jinak založí sama)
[x] Auto-Cloud pro všechny hráče (5 cest, 200 MB / 500 souborů) — omezení „jen pro
    vývojáře" zrušené a zveřejněné 5. 12. 2026
[~] Rich Presence nahraná (5 jazyků) — ověřit u kamaráda
[x] Workshop skrytý, mody ze hry i z popisu obchodu odstraněné (5. 12. 2026)
[~] Build na větvi default (plná 27187082 aktivní; demo 27187117 nahrané,
    aktivaci potvrzuje mobilní aplikace Steam — 6. 12. 2026, s hudbou) — ještě
    spustit z čisté Windows instalace
[ ] Odeslat build ke kontrole (landing aplikace → „Připravit ke kontrole…“,
    Valve kontroluje až 14 pracovních dní), pak vydat
[x] Cena 9,99 $ / 9,99 € (ostatní měny podle doporučení Valve) a sleva k vydání
    −40 % na 7 dní (Steam víc než 40 % nedovolí) — 6. 12. 2026
[x] Dotazník obsahu vyplněný, hodnocení „všechny věkové kategorie“ zveřejněné
[x] Podporované OS: Windows 64 bit ve Steamworks, depotu i obchodě; žádné
    redistributables (build nic z VC++/DirectX nepotřebuje) — 6. 12. 2026
[x] Trailer „CivDle Trailer“ (promo/video/civdle-trailer.mp4) nahraný, kategorie
    „Ukázka ze hry“, stránka obchodu zveřejněná (revize 6, 6. 12. 2026)
[x] Ikona aplikace a zástupce = emblém (tools/civdle_logo.py), zveřejněno 6. 12. 2026
[x] Checklist buildu kompletní (5 minut přes Steam, soubory ve Steam Cloud)
[ ] Review odeslaná ≥ 2 týdny před plánovaným vydáním
```

## Demoverze

Demo je **samostatný build** (samostatná aplikace 5262680), ne přepínač za
běhu. Unity build: `tools\build\build.ps1 -Edition demo` → `dist\unity\win64-demo`
(nebo dvojklik `tools\build\build-demo.cmd`).

O edici rozhoduje překladová konstanta `DEMO`
(`unity/Assets/CivDle/Scripts/App/Edition.cs`, v MonoGame `src/CivDle/Edition.cs`),
takže se plná hra nemůže omylem tvářit jako demo ani naopak — na disku není nic,
co by šlo přejmenovat nebo smazat a tím edici přepnout. Že běží demo, ukáže
smoke běh (`edice: demo`).

### Co demo omezuje

| Věc | V demu |
|---|---|
| Obyvatelé | strop z `data/gameplay.json` → `demo.populationCap` (výchozí 10 000) |
| Vzestup | **první normální**, od druhého práh `demo.ascensionRequirement` |
| Strom výzkumu | `demo.techFraction` dílu (výchozí 20 %), vždy souvislý výřez |
| Achievementy, žebříčky | zamčené v HUD; do Steamu se **neposílá nic** (viz níž) |

Meze jsou v **datech**, ne v kódu: demo se ladí podle toho, jak dlouho má trvat,
a překládat kvůli tomu hru je zbytečné. Blok `demo` v `gameplay.json` má i plná
hra — tam se jen ignoruje.

### Proč právě takhle

- **Výřez stromu je uzávěr přes předpoklady**, ne „prvních N v pořadí". Strom
  není psaný striktně od kořene, takže prostý řez by nechal v nabídce uzly, ke
  kterým v ukázce nevede cesta. Hlídá to test `TheCutKeepsTheTreeConnected`.
- **První Vzestup zůstává normální**, aby si hráč osahal mechaniku, na které hra
  stojí. Druhý je cíl, na kterém ukázka končí.
- **Zamčené kvůli demu vypadá jinak než nesplněná podmínka.** Zámek v popisce,
  teplá barva uzlu ve stromu, odznak „DEMO" v menu. Bez toho by hráč hledal ve
  hře cestu, která neexistuje.

### Demo na Steamworks (kontrola 5. 12. 2026)

| Věc | Plná hra 5045220 | Demo 5262680 |
|---|---|---|
| Achievementy, statistiky | 100 + 13, publikováno | žádné — demo je do Steamu neposílá (`SteamPlatformServices`, `stats: false`); odemčené se drží v profilu a po koupi plné hry je `CatchUp` dožene |
| Žebříčky | 21 | 10 starých, založených dřívějšími demo buildy (`FindOrCreateLeaderboard`); nové demo už je nezakládá ani neplní |
| Rich Presence | 5 jazyků | 5 jazyků (stejný `rich-presence.vdf`, demo ho používá) |
| Steam Cloud | Auto-Cloud pro všechny hráče | žádný (profil a savy jsou na disku sdílené s plnou hrou) |
| Platformy obchodu | jen Windows (Unity build je Win64) | jen Windows |
| Jazyky obchodu | 5 × rozhraní (hra nemá mluvené slovo) | totéž |
| Spouštění | `CivDle.exe`, Windows 64bit | totéž |

Při změně achievementů, statistik nebo Rich Presence: plná hra podle
`docs/steam/generated/`, demu stačí Rich Presence.
