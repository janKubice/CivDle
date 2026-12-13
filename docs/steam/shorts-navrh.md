# Shorts — návrh automaticky natočených videí

**Stav:** návrh ke schválení (12. 12. 2026). Nic z toho ještě není natočené.

Cíl: co nejvíc krátkých svislých videí (YouTube Shorts, TikTok, Reels),
která vypadají jako opravdové hraní, ne jako reklama, a dohromady pokryjí
celou hru — od první chatrče po šest světů galaxie.

---

## 1. Jak to natočím (a proč to bude vypadat přirozeně)

Hra už umí natáčet sama (`--cinematic`, `--trailer`, fotky do obchodu):
svět se vykresluje mimo obrazovku pevným krokem 60 fps, simulace jde podle
snímků, ne podle výkonu počítače, takže video nikdy nezasekne a jde kdykoli
přesně zopakovat (seed). Na to postavím nový nástroj **`--shorts`**:

| Co | Jak |
|---|---|
| **Formát** | Nativně 1080×1920, 60 fps, H.264. Žádný ořez širokého obrazu, svět se kreslí rovnou na výšku. |
| **Kamera „jako hráč"** | Plynulé přesuny s náběhem a doběhem, přibližování po krocích jako kolečkem myši (s dojezdem), jemný drift ±0,3 dlaždice, nikdy úplně stojící obraz. Žádné rychlé střihy (nejkratší záběr 2 s). |
| **Hráčova ruka** (u videí označených 🖱) | Kurzor se pohybuje po křivce jako ruka, klik má malý kroužek, před stavbou je vidět průsvitný náhled budovy. Stavby jdou přes skutečné API simulace, takže se staví s lešením, jak to hráč zná. |
| **HUD** | Většina videí bez HUD (jako fotorežim, bez tilt-shiftu nebo jen jemně). U videí 🎮 je HUD vidět: buď HUD přímo na výšku (nejdřív vyzkouším), nebo „karta" — herní okno 16:9 uprostřed a nad/pod ním rozmazaný svět. |
| **Titulky** | Háček v první 1,5 s (velký text nahoře), nejvýš jeden popisek uprostřed, na konci logo a „Wishlist / Out now on Steam". Písmo ze hry (Noto Sans). Drží se bezpečných zón Shorts/TikTok (nahoře 250 px, dole 450 px, vpravo 150 px). |
| **Zvuk** | Hudba světa ze hry (`home`, `dune`, `frost`, …) + ambient (vítr, moře, déšť), stažené na −14 LUFS. Bez dabingu. |
| **Smyčka** | Kde to jde, konec navazuje na začátek (den → noc → den), což Shorts výrazně zvyšuje dokoukanost. |
| **Výstup** | `dist/promo/shorts/NN-nazev.mp4` + titulní obrázek + textový soubor s návrhem názvu, popisu a hashtagů (CZ i EN). Nahrávání na YouTube/TikTok dělá člověk. |

Legenda: 🎬 jen svět a kamera · 🖱 kurzor a akce hráče · 🎮 s HUD/obrazovkou hry ·
⚙️ potřebuje drobnou úpravu hry/nástroje navíc (viz poznámka).

---

## 2. Seznam videí

### A. Domovina — růst, měřítko, atmosféra

| # | Název (háček) | Co je vidět | Délka | Typ |
|---|---|---|---|---|
| 1 | **Z jedné chatrče velkoměsto** | Časosběr: táborák → chatrče → čtvrť → město, pevná kamera, na konci odjezd nad celé město | 20 s | 🎬 |
| 2 | **Město se rozsvítí** | Jedno místo, západ slunce → noc, rozsvěcují se okna, lampy, světla aut; smyčka | 12 s | 🎬 |
| 3 | **Jak velké to může být?** | Nájezd z jedné ulice až nad noční aglomeraci (světelná mapa) | 15 s | 🎬 |
| 4 | **Čtyři roční období za 20 s** | Stejné místo: jaro → léto → podzim → zima se sněhem | 20 s | 🎬 |
| 5 | **Počasí ve městě** | Déšť → bouřka s blesky → mlha → sněžení → tornádo | 20 s | 🎬 ⚙️ |
| 6 | **Pobřeží (ASMR)** | Pěna u břehu, odlesky, rybáři, lodě, racci, zvuk moře | 15 s | 🎬 |
| 7 | **Noční město, jen se dívej** | Pomalý let nad nočním městem, ambient — „relax" formát | 30 s | 🎬 |
| 8 | **Doprava v průběhu věků** | Na silnicích vozíky → povozy → parní nákladáky → autobusy → vznášedla, na nebi balon → vzducholoď → dvouplošník → dopravní letadlo → raketoplán | 20 s | 🎬 ⚙️ |
| 9 | **Stejná ulice v 10 érách** | Jedna čtvrť přestavěná podle ér, od chatrčí po budoucnost | 20 s | 🎬 ⚙️ |
| 10 | **Guvernér staví za tebe** | Kurzor namaluje zónu, čtvrť v ní sama vyroste podél cest | 20 s | 🖱 |
| 11 | **Postav silnici, auta jedou hned** | Kurzor táhne silnici, vozidla se hned rozjedou | 15 s | 🖱 |
| 12 | **Uspokojivá stavba** | Budova po budově do pravidelné mřížky, lešení → hotovo | 15 s | 🖱 |
| 13 | **Terraformace** | Kurzor přidá jezero, vysuší mělčinu, krajina se změní | 15 s | 🖱 |
| 14 | **Zvířata v CivDle** | Přehlídka zvířat v jejich krajině: jeleni v lese, velbloudi v poušti, tučňáci, velryby, plameňáci… 8 záběrů po 2,5 s | 20 s | 🎬 |
| 15 | **Divy krajiny** | Kamenný kruh, sopka, vodopád, gejzír, oáza, ledový oblouk, vrak lodi | 20 s | 🎬 |
| 16 | **Mlha a objevování** | Město roste do mlhy, odkryje se cizí město | 15 s | 🎬 |
| 17 | **Přiletělo UFO** | UFO nad polem, kruh v obilí / únos | 12 s | 🎬 ⚙️ |
| 18 | **Modlitba: meteorit** | Kurzor vybere cíl, meteorit dopadne; pak déšť na pole | 12 s | 🖱 |
| 19 | **Obrana: vlna útočníků** | Útočníci proti věžím, vlna odražena | 15 s | 🎬 |
| 20 | **Velké dílo roste** | Jáma s terasami, lešení, jeřáb, v noci světla | 15 s | 🎬 |
| 21 | **Jezero mizí** | Projekt vysušení jezera — voda ustupuje po pásech, zůstává bažina | 15 s | 🎬 |
| 22 | **Vzestup: začni znovu, o řád výš** | ×N vyskočí, obrazovka Vzestupu, svět se resetuje a roste rychleji | 20 s | 🎮 |
| 23 | **Vrátil ses po 8 hodinách** | Souhrn offline postupu a co mezitím vyrostlo | 12 s | 🎮 |
| 24 | **Před a po** | Rozdělená obrazovka: po hodině vs. po deseti hodinách | 15 s | 🎬 |

### B. Galaxie a šest světů

| # | Název (háček) | Co je vidět | Délka | Typ |
|---|---|---|---|---|
| 25 | **Od ulice až na planetu** | Nekonečný odjezd: ulice → město → aglomerace → planeta na mapě galaxie | 15 s | 🎬 🎮 |
| 26 | **Hvězdná brána** | Stupně stavby, aktivace, průlet nad nočním městem (bez prozrazení konce) | 20 s | 🎬 ⚙️ |
| 27 | **Tvoje planeta je tvoje mapa** | Mapa galaxie: planety upečené z map, světla měst na noční straně | 12 s | 🎮 |
| 28 | **Přistání kolonie** | Skok, výběr místa, modul přistane, první budovy | 20 s | 🎮 🎬 |
| 29 | **Duna: voda je všechno** | Poušť zezelená podél vodní sítě; písečná bouře zasype domy | 20 s | 🎬 |
| 30 | **Mráz: polární noc** | Teplo taje sníh, okna svítí, polární záře | 20 s | 🎬 |
| 31 | **Souostroví: příliv a odliv** | Čára přílivu putuje, domy na kůlech, cyklón | 20 s | 🎬 |
| 32 | **Výheň: láva proti hrázi** | Erupce, láva teče po spádu, hráz ji odkloní | 20 s | 🎬 |
| 33 | **Nebesa: město v oblacích** | Paluby nad oblačným mořem, paralaxa, bouřkový pás s blesky | 20 s | 🎬 |
| 34 | **Xeno: les, který žije** | Flóra se šíří, v noci všechno svítí | 20 s | 🎬 |
| 35 | **Šest světů za 30 s** | Souhrn 29–34 po 5 s | 30 s | 🎬 |

### C. Výzvy (jiná pravidla = jiný svět)

| # | Název (háček) | Co je vidět | Délka | Typ |
|---|---|---|---|---|
| 36 | **Svět pod vodou** | Výzva Potopa: město na zbytcích souše | 15 s | 🎬 |
| 37 | **Jen písek** | Celý svět poušť, život jen v oázách | 15 s | 🎬 |
| 38 | **Věčná noc** | Město jen ve světle luceren | 15 s | 🎬 |

**Celkem 38 videí.**

---

## 3. Co je hned a co chce úpravu

* **Hned (nástroj `--shorts` + nastavení záběru):** 1–4, 6, 7, 14–16, 19–21,
  24, 29–38 — svět, kamera, čas dne, roční období, světy a výzvy už hra umí
  připravit (fixtury měst, kolonií, metropole, výzev).
* **🖱 kurzor a akce:** 10–13, 18 — kurzor, náhled budovy a kroužek kliku se
  kreslí do snímku; samotné akce jdou přes API simulace.
* **🎮 obrazovky hry:** 22, 23, 25, 27, 28 — obrazovku vykreslím mimo okno
  (to už umí test se snímky) a dám ji do videa.
* **⚙️ drobnost navíc:**
  * 5 Počasí — vynutit konkrétní počasí na pár vteřin (teď ho vybírá rozvrh
    ze seedu; buď najdu seed a čas, kdy přijde, nebo přidám ladicí přepínač).
  * 8, 9 Éry — města v různých érách (ladicí udělení výzkumu existuje,
    vyzkouším, jak spolehlivě přepne vzhled).
  * 17 UFO — návštěva je náhodná ze seedu; najdu čas, kdy přiletí, jinak
    ladicí přepínač.
  * 26 Brána — průlet z konce kapitoly už ve hře je, jen ho nahraju.

## 4. Postup a odhad

1. **Nástroj `--shorts`** (na výšku, kamera „jako hráč", titulky, kurzor,
   hudba přes ffmpeg): ~1 den.
2. **Ukázka ke schválení:** natočím 3 videa různých typů (např. 2 🎬, 10 🖱,
   22 🎮), ať vidíš styl, než se natočí zbytek.
3. **Zbytek:** 15–45 min práce na video (nastavení záběru), samotné
   renderování běží v dávce (5–15 min na video).

## 5. Rozhodnuto (12. 12. 2026)

* **Všech 38 videí**, titulky **anglicky**.
* **Dvě části:** 14 videí před vydáním (13.–17. 12., aspoň 2 denně, konec
  „Wishlist on Steam · Out December 18"), 24 po vydání (týden slevy 2 denně,
  pak 1 denně do 4. 1.).
* Rozpis, časy a texty pro YouTube, TikTok, Instagram, Facebook a X:
  [`shorts-plan.md`](shorts-plan.md) (a `shorts-plan.csv` pro plánovače).
  Generuje je `tools/shorts_plan.py` z jedné tabulky — úpravy dělej tam.
* Natáčí se v pořadí rozpisu (první dvě videa musí být hotová na neděli 13. 12. 17:00).
