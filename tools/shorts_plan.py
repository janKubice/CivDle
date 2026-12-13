"""Generates docs/steam/shorts-plan.md and docs/steam/shorts-plan.csv.

One table of videos (what) + per-platform templates (how) = consistent copy.
Run: py -3 tools/shorts_plan.py .   (from the repo root)
"""
import csv
import sys
from pathlib import Path

STEAM = "https://store.steampowered.com/app/5045220/"
RELEASE = "December 18"

# Schedule: (date label, weekday, slot time CET, phase, video number)
# phase: pre = before release, launch = launch week (-40 %), post = after launch week
SCHEDULE = [
    ("2026-12-13", "Sun", "17:00", "pre", 1),
    ("2026-12-13", "Sun", "21:00", "pre", 2),
    ("2026-12-14", "Mon", "13:00", "pre", 10),
    ("2026-12-14", "Mon", "17:00", "pre", 33),
    ("2026-12-14", "Mon", "21:00", "pre", 3),
    ("2026-12-15", "Tue", "17:00", "pre", 22),
    ("2026-12-15", "Tue", "21:00", "pre", 4),
    ("2026-12-16", "Wed", "13:00", "pre", 32),
    ("2026-12-16", "Wed", "17:00", "pre", 14),
    ("2026-12-16", "Wed", "21:00", "pre", 25),
    ("2026-12-17", "Thu", "17:00", "pre", 30),
    ("2026-12-17", "Thu", "21:00", "pre", 24),
    ("2026-12-18", "Fri", "19:00", "launch", 35),
    ("2026-12-18", "Fri", "22:00", "launch", 12),
    ("2026-12-19", "Sat", "17:00", "launch", 29),
    ("2026-12-19", "Sat", "21:00", "launch", 11),
    ("2026-12-20", "Sun", "17:00", "launch", 28),
    ("2026-12-20", "Sun", "21:00", "launch", 6),
    ("2026-12-21", "Mon", "17:00", "launch", 31),
    ("2026-12-21", "Mon", "21:00", "launch", 13),
    ("2026-12-22", "Tue", "17:00", "launch", 34),
    ("2026-12-22", "Tue", "21:00", "launch", 18),
    ("2026-12-23", "Wed", "17:00", "launch", 26),
    ("2026-12-23", "Wed", "21:00", "launch", 8),
    ("2026-12-24", "Thu", "17:00", "launch", 7),
    ("2026-12-24", "Thu", "21:00", "launch", 5),
    ("2026-12-25", "Fri", "17:00", "launch", 27),
    ("2026-12-25", "Fri", "21:00", "launch", 23),
    ("2026-12-26", "Sat", "17:00", "post", 17),
    ("2026-12-27", "Sun", "17:00", "post", 9),
    ("2026-12-28", "Mon", "17:00", "post", 15),
    ("2026-12-29", "Tue", "17:00", "post", 19),
    ("2026-12-30", "Wed", "17:00", "post", 20),
    ("2026-12-31", "Thu", "17:00", "post", 38),
    ("2027-01-01", "Fri", "17:00", "post", 16),
    ("2027-01-02", "Sat", "17:00", "post", 21),
    ("2027-01-03", "Sun", "17:00", "post", 36),
    ("2027-01-04", "Mon", "17:00", "post", 37),
]

# Videos: number -> (slug, seconds, on-screen hook, title, one-liner, specific hashtag, specific YT tags)
VIDEOS = {
    1: ("one-hut-to-metropolis", 20, "It started with one hut", "One hut → a city of millions",
        "A single campfire grows into a sprawling city, and it mostly builds itself.",
        "#timelapse", ["city timelapse", "city growth", "timelapse"]),
    2: ("city-lights-up", 12, "Wait for the lights", "Watch the whole city light up at dusk",
        "Sunset, then thousands of windows, street lamps and headlights switch on.",
        "#pixelart", ["day night cycle", "city lights", "pixel city"]),
    3: ("how-big-can-it-get", 15, "How big can it get?", "From one street to a metropolis at night",
        "Zoom out from a single street until the whole sprawl is a map of lights.",
        "#satisfying", ["zoom out", "metropolis", "city at night"]),
    4: ("four-seasons", 20, "Same town, four seasons", "Spring, summer, autumn and winter in 20 seconds",
        "The whole world changes with the seasons, snow included.",
        "#cozygames", ["seasons", "winter", "cozy game"]),
    5: ("first-snow", 16, "Watch the first snow fall", "The first snow of winter falls on the city",
        "Autumn turns to winter right before your eyes.",
        "#winter", ["winter", "snow", "first snow"]),
    6: ("harbour-asmr", 15, "Just the sea and the harbour", "A tiny harbour town (sound on)",
        "Foam on the shore, fishermen, boats and gulls.",
        "#asmr", ["harbour", "ocean sounds", "asmr game"]),
    7: ("night-city-relax", 30, "Relax. Just watch.", "30 seconds of a sleeping city",
        "A slow flight over the city at night. Nothing to do but watch.",
        "#relaxing", ["relaxing", "night city", "ambient"]),
    8: ("traffic-through-the-ages", 20, "From handcarts to buses", "Traffic through the ages",
        "Handcarts and ox wagons in the village, lorries in the town, buses between the towers of the metropolis.",
        "#pixelart", ["vehicles", "eras", "history"]),
    9: ("huts-to-skyscrapers", 20, "Huts → skyscrapers", "From a village of huts to a city of skyscrapers",
        "Village, town, metropolis: every era rebuilds the city in its own style.",
        "#history", ["eras", "civilization", "evolution"]),
    10: ("governor-builds", 20, "It builds itself", "Paint a zone and the governor does the rest",
         "Mark an area and watch a whole neighbourhood grow along the roads.",
         "#automation", ["automation", "governor", "zoning"]),
    11: ("draw-a-road", 15, "Draw a road...", "Draw a road and the traffic shows up instantly",
         "One stroke of road and carts are already rolling.",
         "#satisfying", ["roads", "traffic", "satisfying"]),
    12: ("satisfying-build", 15, "Oddly satisfying", "Building a perfect grid, one house at a time",
         "Scaffolding, then a finished house. Again. And again.",
         "#satisfying", ["satisfying", "building", "construction"]),
    13: ("terraforming", 15, "Need more land?", "Terraform a lake in seconds",
         "Dig a lake, drain the shallows, reshape the coastline.",
         "#terraforming", ["terraforming", "landscape", "sandbox"]),
    14: ("animals", 20, "Spot them all", "48 animals live in this tiny world",
         "Deer, camels, penguins, whales and more, each in its own landscape.",
         "#animals", ["animals", "wildlife", "pixel animals"]),
    15: ("natural-wonders", 20, "Hidden in the wild", "Stone circles, volcanoes and shipwrecks",
         "Natural wonders to discover and harvest all over the map.",
         "#exploration", ["landmarks", "exploration", "natural wonders"]),
    16: ("into-the-fog", 15, "What's past the fog?", "Grow into the fog and find another city",
         "Expand, explore and meet the neighbouring towns.",
         "#exploration", ["fog of war", "exploration", "discovery"]),
    17: ("ufo", 12, "Wait... is that a UFO?", "A UFO visited my city",
         "Rare visitors leave crop circles, gifts, or a little chaos.",
         "#ufo", ["ufo", "aliens", "crop circle"]),
    18: ("meteor-prayer", 12, "Pray carefully", "When the prayer is a meteor",
         "Faith can bring rain and good harvests... or a meteor.",
         "#godgame", ["god game", "meteor", "faith"]),
    19: ("defence-wave", 15, "They're coming", "Holding the walls against a raid",
         "Towers and walls keep the city safe when a raid comes.",
         "#towerdefense", ["tower defense", "defence", "raid"]),
    20: ("grand-work", 15, "Dig deeper", "The Grand Work keeps growing",
         "Terraces, scaffolding, cranes, and lights at night.",
         "#megaproject", ["megaproject", "construction", "wonder"]),
    21: ("lake-drain", 15, "Watch the lake vanish", "Draining a whole lake for new land",
         "Stage by stage, the water retreats into marshland.",
         "#satisfying", ["lake", "land reclamation", "satisfying"]),
    22: ("ascend", 20, "Start over. 10x stronger.", "Ascend: reset the world, grow an order of magnitude faster",
         "Prestige that changes the scale of everything.",
         "#incremental", ["prestige", "incremental", "idle game prestige"]),
    23: ("back-after-8-hours", 12, "Back after 8 hours", "What my city did while I slept",
         "It keeps growing while you're away.",
         "#idlegames", ["offline progress", "idle", "afk game"]),
    24: ("1h-vs-10h", 15, "1 hour vs 10 hours", "1 hour vs 10 hours in CivDle",
         "Same game, very different city.",
         "#beforeandafter", ["before and after", "progress", "comparison"]),
    25: ("street-to-planet", 15, "Keep zooming out...", "From one street to a whole planet",
         "Zoom out from a single street all the way to the galaxy map.",
         "#space", ["zoom out", "planet", "galaxy"]),
    26: ("star-gate", 20, "The end of chapter one", "Building the Star Gate",
         "Four stages, millions of resources, and then the gate opens.",
         "#scifi", ["star gate", "megastructure", "sci-fi"]),
    27: ("planet-is-your-map", 12, "That planet is my city", "Your planet is made from your actual map",
         "Every world in the galaxy is baked from its map, with your city lights on the night side.",
         "#space", ["planet", "galaxy map", "procedural"]),
    28: ("colony-landing", 20, "New world, new rules", "Landing a colony on a new planet",
         "Pick a landing site, set down the module, start all over again.",
         "#space", ["colony", "space colony", "new planet"]),
    29: ("dune", 20, "Water is everything", "Desert world: green only where the water flows",
         "Build water networks, grow date groves and survive sandstorms.",
         "#desert", ["desert", "water", "sandstorm"]),
    30: ("frost-polar-night", 20, "This city runs on heat", "Ice world: heat keeps the whole city alive",
         "Heat melts the snow around the city. Without it, buildings freeze.",
         "#winter", ["ice world", "heat", "snow"]),
    31: ("archipelago-tides", 20, "Watch the tide come in", "Tides roll across the islands",
         "Stilt houses ride out high tide; the rest waits for low water.",
         "#islands", ["tides", "islands", "ocean"]),
    32: ("forge-lava", 20, "Lava vs. my wall", "Stopping a lava flow with one wall",
         "Eruptions flow downhill. One wall in the right place stops the lava before it reaches the houses.",
         "#volcano", ["volcano", "lava", "eruption"]),
    33: ("heavens-cloud-city", 20, "A city in the clouds", "Building on platforms above a gas giant",
         "No ground at all: just decks, balloons and lightning storms.",
         "#scifi", ["cloud city", "gas giant", "sci-fi"]),
    34: ("xeno-living-forest", 20, "This forest is alive", "The alien flora spreads every 30 seconds",
         "Prune it, block it, or let it glow.",
         "#scifi", ["alien world", "bioluminescence", "alien plants"]),
    35: ("six-worlds", 30, "6 worlds. 1 city builder.", "Six worlds in 30 seconds: CivDle is out now",
         "A desert, an ice world, islands, a volcano, a gas giant and a living alien forest.",
         "#space", ["six worlds", "galaxy", "planets"]),
    36: ("flooded-world", 15, "Almost no land", "Challenge: build a city on a flooded world",
         "The sea rose. Every tile of land counts.",
         "#challenge", ["challenge", "flooded world", "islands"]),
    37: ("only-sand", 15, "Nothing but sand", "Challenge: a desert world with only oases",
         "One biome, a few oases, and a city that has to make it work.",
         "#challenge", ["challenge", "desert", "oasis"]),
    38: ("eternal-night", 15, "The sun never rises", "Challenge: a city lit only by lanterns",
         "Eternal night. Fields grow slower, but the city has never looked better.",
         "#challenge", ["challenge", "eternal night", "lanterns"]),
}

BASE_YT_TAGS = ["CivDle", "idle city builder", "city builder", "idle game", "incremental game", "pixel art",
                "indie game", "cozy game", "relaxing game", "steam game", "pc game", "city building game"]


def end_card(phase):
    return {
        "pre": f"Wishlist on Steam · Out {RELEASE}",
        "launch": "Out now on Steam · −40% launch week",
        "post": "Out now on Steam",
    }[phase]


def cta(phase):
    return {
        "pre": f"Wishlist CivDle on Steam, out {RELEASE}.",
        "launch": "CivDle is out now on Steam, 40% off in launch week.",
        "post": "CivDle is out now on Steam.",
    }[phase]


def short_cta(phase):
    return {"pre": "Wishlist on Steam", "launch": "Out now on Steam (−40%)", "post": "Out now on Steam"}[phase]


ABOUT = "CivDle is a relaxing idle city-builder: one hut grows into a city of millions, and later into six worlds across a galaxy."


def x_hashtags(weekday, phase):
    tags = ["#indiegame", "#CivDle"]
    if weekday == "Sat":
        tags.insert(0, "#ScreenshotSaturday")
    if weekday == "Wed" and phase == "pre":
        tags.insert(0, "#WishlistWednesday")
    return " ".join(tags[:3])


def build_rows():
    rows = []
    for date, weekday, time, phase, number in SCHEDULE:
        slug, seconds, hook, title, line, tag, yt_specific = VIDEOS[number]
        hashtags_yt = f"#Shorts #CivDle #citybuilder #idlegame {tag}"
        yt_desc = f"{line}\n\n{ABOUT}\n{cta(phase)}\n{STEAM}\n\n{hashtags_yt}"
        yt_tags = ", ".join(BASE_YT_TAGS + yt_specific)
        tiktok = f"{hook} {line} {short_cta(phase)}, link in bio. #CivDle #citybuilder #idlegame #indiegame {tag}"
        instagram = f"{hook}\n\n{line}\n{cta(phase)} Link in bio.\n\n#CivDle #citybuilder #idlegame #indiegame {tag}"
        facebook = f"{hook}\n\n{line}\n\n{cta(phase)}\n{STEAM}\n\n#CivDle #citybuilder #indiegame"
        x_post = f"{hook}\n\n{line}\n\n{x_hashtags(weekday, phase)}"
        x_reply = f"{short_cta(phase)}: {STEAM}"
        rows.append({
            "no": number, "date": date, "weekday": weekday, "time_cet": time, "phase": phase,
            "file": f"{number:02d}-{slug}.mp4", "seconds": seconds,
            "onscreen_hook": hook, "end_card": end_card(phase),
            "yt_title": title, "yt_description": yt_desc, "yt_tags": yt_tags,
            "tiktok_caption": tiktok, "instagram_caption": instagram,
            "facebook_caption": facebook, "x_post": x_post, "x_reply": x_reply,
        })
    return rows


PHASE_NAMES = {
    "pre": "Před vydáním (13.–17. 12.) — wishlist",
    "launch": "Vydání a týden slevy (18.–25. 12.) — out now, −40 %",
    "post": "Po týdnu slevy (od 26. 12.) — out now",
}


def markdown(rows):
    out = []
    out.append("# Shorts — rozpis a texty pro sítě\n")
    out.append("**Stav:** návrh ke schválení (12. 12. 2026). Videa jsou popsaná v "
               "[`shorts-navrh.md`](shorts-navrh.md); tady je kdy vyjde které a co k němu napsat.\n")
    out.append("Vygenerováno z jedné tabulky (`shorts-plan.csv` má totéž po sloupcích pro plánovače "
               "jako Meta Business Suite, Buffer nebo YouTube Studio).\n")
    out.append("## Pravidla rozpisu\n")
    out.append("* **Před vydáním 14 videí** (13.–17. 12.: 2–3 denně), nejsilnější háčky napřed. Konec videa: "
               f"„Wishlist on Steam · Out {RELEASE}\".")
    out.append("* **Den vydání (pá 18. 12.)**: „Šest světů za 30 s\" v okamžiku vydání, večer „Uspokojivá stavba\".")
    out.append("* **Týden slevy (18.–25. 12.)**: 2 videa denně, konec „Out now on Steam · −40% launch week\".")
    out.append("* **Od 26. 12.**: 1 video denně do 4. 1., konec „Out now on Steam\".")
    out.append("* **Časy jsou SEČ.** 17:00 = 11:00 New York / 8:00 Los Angeles, 21:00 = 15:00 NY / 12:00 LA, "
               "13:00 = ranní Evropa. Video na den vydání nastav na čas, kdy hra na Steamu opravdu "
               "vyjde (Steam má výchozí 10:00 PT = 19:00 SEČ).")
    out.append("* **Na všech pěti sítích stejné video ve stejný čas** (YouTube Shorts, TikTok, Instagram Reels, "
               "Facebook Reels, X).")
    out.append("")
    out.append("## Pravidla platforem\n")
    out.append("| Platforma | Co z textu použít | Poznámka |")
    out.append("|---|---|---|")
    out.append("| YouTube Shorts | Title, Description, Tags | Odkaz v popisu Shorts není klikací — připni komentář s odkazem, nebo nastav „Related video\" na trailer. První 3 hashtagy se ukážou nad názvem. |")
    out.append("| TikTok | Caption | Odkaz jen v biu (dej tam Steam). Zvuk: původní hudba ze hry. Titulní obrázek s háčkem. |")
    out.append("| Instagram Reels | Caption | Instagram bere nejvýš 5 hashtagů — texty jich mají přesně 5. Odkaz v biu. Sdílet i do Feedu. |")
    out.append("| Facebook Reels | Caption | Odkaz je klikací přímo v textu. |")
    out.append("| X | Post + Reply | Odkaz dej až do první odpovědi (příspěvky s odkazem mají menší dosah). V sobotu #ScreenshotSaturday, ve středu před vydáním #WishlistWednesday. |")
    out.append("")
    out.append("## Přehled\n")
    out.append("| Datum | Čas | # | Video | Háček ve videu |")
    out.append("|---|---|---|---|---|")
    for r in rows:
        out.append(f"| {r['weekday']} {r['date']} | {r['time_cet']} | {r['no']} | {r['yt_title']} | {r['onscreen_hook']} |")
    out.append("")
    current = None
    for r in rows:
        if r["phase"] != current:
            current = r["phase"]
            out.append(f"## {PHASE_NAMES[current]}\n")
        out.append(f"### {r['weekday']} {r['date']} {r['time_cet']} · #{r['no']} {r['yt_title']}\n")
        out.append(f"Soubor `{r['file']}` · {r['seconds']} s · háček ve videu: **{r['onscreen_hook']}** · "
                   f"konec: **{r['end_card']}**\n")
        out.append("**YouTube — title**\n```\n" + r["yt_title"] + "\n```")
        out.append("**YouTube — description**\n```\n" + r["yt_description"] + "\n```")
        out.append("**YouTube — tags**\n```\n" + r["yt_tags"] + "\n```")
        out.append("**TikTok**\n```\n" + r["tiktok_caption"] + "\n```")
        out.append("**Instagram**\n```\n" + r["instagram_caption"] + "\n```")
        out.append("**Facebook**\n```\n" + r["facebook_caption"] + "\n```")
        out.append("**X — post**\n```\n" + r["x_post"] + "\n```")
        out.append("**X — reply**\n```\n" + r["x_reply"] + "\n```\n")
    return "\n".join(out)


def main():
    root = Path(sys.argv[1])
    rows = build_rows()
    numbers = sorted(r["no"] for r in rows)
    assert numbers == list(range(1, 39)), numbers
    for r in rows:
        assert len(r["yt_title"]) <= 100, r["yt_title"]
        assert len(r["x_post"]) <= 280, (r["no"], len(r["x_post"]))
        assert r["instagram_caption"].count("#") <= 5, r["no"]
    (root / "docs/steam/shorts-plan.md").write_text(markdown(rows), encoding="utf-8")
    with open(root / "docs/steam/shorts-plan.csv", "w", newline="", encoding="utf-8-sig") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
        writer.writeheader()
        writer.writerows(rows)
    longest_x = max(len(r["x_post"]) for r in rows)
    print(f"ok: {len(rows)} videí, nejdelší X post {longest_x} znaků")


main()
