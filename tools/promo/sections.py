#!/usr/bin/env python3
"""GIFy do popisu hry na Steamu: krátká smyčka ze hry v rámečku s nadpisem.

    python tools/promo/sections.py [jazyk…] [--nahled]

Výstup: promo/steam/description/<jazyk>/NN_<id>.gif (616 px — nejužší sloupec
popisu na Steamu, do 2,2 MB, 3,5 s) a .mp4 (1232 px, ostré, pro nahrání videa
v editoru popisu). --nahled uloží jen jeden obrázek všech nadpisů ve všech
jazycích (kontrola písma a délky).

Styl podle rámečků ve hře: tmavý panel se seříznutými rohy, zlatý nadpis
nápisem značky (civdle_logo.wordmark), pod ním zlato-tyrkysová linka
a zlaté rohy okna se záběrem. Záběry jsou filmové záběry traileru
(promo/raw/trailer/<záběr>/frame-NNNNNN.png z ``CivDle.exe --cinematic``).
"""
from __future__ import annotations

import shutil
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))

import civdle_logo  # noqa: E402

FFMPEG_FALLBACK = r"C:\ffmpeg\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe"
FRAMES = ROOT / "promo" / "raw" / "trailer"
OUT = ROOT / "promo" / "steam" / "description"
TMP = ROOT / "promo" / "raw" / "tmp" / "sections"
SOURCE_FPS = 60

# (id, [(záběr, začátek s, délka s)…], rychlost). Víc dílů = rychlý sestřih.
SECTIONS = [
    ("metropolis", [("05-metropole", 0.6, 6.4)], 1.6),
    ("lights", [("04-svetla", 0.4, 9.0)], 2.2),
    ("living-city", [("02-poledne", 0.3, 4.2)], 1.0),
    ("six-worlds", [("06-duna", 0.6, 0.8), ("07-mraz", 0.6, 0.8), ("08-souostrovi", 0.6, 0.8),
                    ("09-vyhen", 0.6, 0.8), ("10-nebesa", 0.6, 0.8), ("11-xeno", 0.6, 0.8)], 1.0),
    ("rules", [("09-vyhen", 0.5, 4.2)], 1.0),
]
TITLES = {
    "english": ["FROM VILLAGE TO METROPOLIS", "WATCH THE CITY LIGHT UP", "A CITY THAT LIVES ON ITS OWN",
                "SIX NEW WORLDS", "EVERY WORLD PLAYS DIFFERENTLY"],
    "czech": ["OD VESNICE K METROPOLI", "MĚSTO SE ROZSVÍTÍ", "MĚSTO, KTERÉ ŽIJE SAMO",
              "ŠEST NOVÝCH SVĚTŮ", "KAŽDÝ SVĚT SE HRAJE JINAK"],
    "german": ["VOM DORF ZUR METROPOLE", "DIE STADT ERSTRAHLT", "EINE STADT, DIE VON SELBST LEBT",
               "SECHS NEUE WELTEN", "JEDE WELT SPIELT SICH ANDERS"],
    "polish": ["OD WIOSKI DO METROPOLII", "MIASTO ROZBŁYSKA", "MIASTO, KTÓRE ŻYJE SAMO",
               "SZEŚĆ NOWYCH ŚWIATÓW", "KAŻDY ŚWIAT GRA SIĘ INACZEJ"],
    "spanish": ["DE ALDEA A METRÓPOLIS", "LA CIUDAD SE ILUMINA", "UNA CIUDAD QUE VIVE SOLA",
                "SEIS MUNDOS NUEVOS", "CADA MUNDO SE JUEGA DISTINTO"],
}

W = 616                      # šířka GIFu; rámeček se kreslí v téhle velikosti, MP4 ho zdvojí
HEAD = 64                    # výška štítku s nadpisem
PAD = 10
VW = W - PAD * 2             # okno se záběrem
VH = round(VW * 9 / 16)
H = HEAD + VH + PAD * 2 + 4
INK = (12, 15, 21)
PLATE = (22, 27, 36)
GOLD = civdle_logo.GOLD_TOP
GOLD_DEEP = civdle_logo.GOLD_BOTTOM
TEAL = civdle_logo.TEAL


def ffmpeg() -> str:
    return shutil.which("ffmpeg") or FFMPEG_FALLBACK


def frame() -> tuple[Image.Image, tuple[int, int]]:
    """Rámeček v RGBA (1×) s průhledným oknem pro záběr."""
    im = Image.new("RGBA", (W, H), (*INK, 255))
    d = ImageDraw.Draw(im)
    c = 12
    poly = [(c, 0), (W - 1 - c, 0), (W - 1, c), (W - 1, H - 1 - c), (W - 1 - c, H - 1), (c, H - 1), (0, H - 1 - c), (0, c)]
    d.polygon(poly, fill=(*PLATE, 255))
    d.line(poly + [poly[0]], fill=(*GOLD_DEEP, 170), width=2)
    # Štítek nadpisu: tmavší pruh, pod ním linka ze zlata do tyrkysu.
    d.rectangle((4, 4, W - 5, HEAD - 2), fill=(15, 19, 27, 255))
    for x in range(PAD, W - PAD):
        t = (x - PAD) / (W - PAD * 2)
        col = tuple(int(GOLD[i] + (TEAL[i] - GOLD[i]) * t) for i in range(3))
        d.point((x, HEAD), fill=(*col, 255))
        d.point((x, HEAD + 1), fill=(*col, 150))
    # Okno záběru: tenký lem a zlaté rohy.
    x0, y0, x1, y1 = PAD, HEAD + PAD - 2, PAD + VW - 1, HEAD + PAD - 2 + VH - 1
    d.rectangle((x0 - 2, y0 - 2, x1 + 2, y1 + 2), outline=(*GOLD_DEEP, 110), width=1)
    k = 16
    for (px, py, sx, sy) in ((x0 - 3, y0 - 3, 1, 1), (x1 + 3, y0 - 3, -1, 1), (x0 - 3, y1 + 3, 1, -1), (x1 + 3, y1 + 3, -1, -1)):
        d.line([(px, py + sy * k), (px, py), (px + sx * k, py)], fill=(*GOLD, 255), width=2)
    # Drobné kosočtverce v rozích štítku (jako ozdoby panelů ve hře).
    for px in (16, W - 20):
        d.polygon([(px, 27), (px + 4, 31), (px, 35), (px - 4, 31)], fill=(*TEAL, 255))
    im.paste((0, 0, 0, 0), (x0, y0, x1 + 1, y1 + 1))
    return im, (x0, y0)


def title(text: str) -> tuple[Image.Image, Image.Image]:
    """Nadpis nápisem značky, vtěsnaný do štítku, a teplá zář pod ním."""
    if not Path(civdle_logo.WORDMARK_FONT).exists():
        civdle_logo.WORDMARK_FONT = str(ROOT / "unity" / "Assets" / "CivDle" / "UI" / "Fonts" / "NotoSans-Bold.ttf")
    mark = civdle_logo.wordmark(30, text)
    maxw = W - 64
    if mark.width > maxw:
        mark = mark.resize((maxw, round(mark.height * maxw / mark.width)), Image.LANCZOS)
    m = 14  # místo pro rozostření, ať zář nekončí hranou
    big = Image.new("RGBA", (mark.width + m * 2, mark.height + m * 2), (0, 0, 0, 0))
    big.alpha_composite(mark, (m, m))
    alpha = big.split()[3].filter(ImageFilter.GaussianBlur(6)).point(lambda v: int(v * 0.35))
    glow = Image.new("RGBA", big.size, (*GOLD, 0))
    glow.putalpha(alpha)
    return big, glow


def overlay(text: str, scale: int) -> tuple[Image.Image, tuple[int, int]]:
    fr, (x0, y0) = frame()
    mark, glow = title(text)
    px, py = (W - mark.width) // 2, (HEAD - mark.height) // 2 + 1
    fr.alpha_composite(glow, (px, py))
    fr.alpha_composite(mark, (px, py))
    if scale != 1:
        fr = fr.resize((W * scale, H * scale), Image.NEAREST)
    return fr, (x0 * scale, y0 * scale)


def clip(parts: list[tuple[str, float, float]], speed: float, path: Path) -> float:
    """Sestřih dílů záběrů (PNG 60 fps) do jednoho MP4 v plném rozlišení; vrací délku po zrychlení."""
    inputs: list[str] = []
    chains = []
    for i, (shot, start, length) in enumerate(parts):
        folder = FRAMES / shot
        if not folder.exists():
            raise SystemExit(f"Chybí záběr {folder} — natoč ho: CivDle.exe -batchmode --cinematic promo/raw/trailer")
        first = int(start * SOURCE_FPS)
        inputs += ["-framerate", str(SOURCE_FPS), "-start_number", str(first), "-i", str(folder / "frame-%06d.png")]
        chains.append(f"[{i}:v]trim=end_frame={int(length * SOURCE_FPS)},setpts=PTS-STARTPTS[p{i}]")
    joined = "".join(f"[p{i}]" for i in range(len(parts)))
    graph = ";".join(chains + [f"{joined}concat=n={len(parts)}:v=1:a=0,setpts=PTS/{speed},fps=30[v]"])
    path.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run([ffmpeg(), "-y", "-hide_banner", "-loglevel", "error", *inputs, "-filter_complex", graph, "-map", "[v]",
                    "-c:v", "libx264", "-preset", "veryfast", "-crf", "12", "-pix_fmt", "yuv420p", str(path)], check=True)
    return sum(length for _, _, length in parts) / speed


def render(lang: str, index: int, sid: str, source: Path, duration: float) -> None:
    (OUT / lang).mkdir(parents=True, exist_ok=True)
    name = f"{index + 1:02d}_{sid}"
    fade = 0.3
    for kind, scale in (("mp4", 2), ("gif", 1)):
        d = duration if kind == "mp4" else min(duration, 3.5)   # GIF je těžký: nejvýš 3,5 s ze středu
        s0 = (duration - d) * 0.5
        ov, (x0, y0) = overlay(TITLES[lang][index], scale)
        ov_path = TMP / f"{lang}_{name}_{scale}.png"
        ov.save(ov_path)
        vw, vh, cw, ch = VW * scale, VH * scale, W * scale, H * scale
        base = (f"[0:v]scale={vw}:{vh}:flags=lanczos,setsar=1,fade=t=in:st=0:d={fade},fade=t=out:st={d - fade:.3f}:d={fade},"
                f"pad={cw}:{ch}:{x0}:{y0}:color=0x0c0f15[v];[v][1:v]overlay=0:0")
        common = [ffmpeg(), "-y", "-hide_banner", "-loglevel", "error", "-ss", f"{s0:.3f}", "-t", f"{d:.3f}", "-i", str(source),
                  "-i", str(ov_path), "-filter_complex"]
        if kind == "mp4":
            out = OUT / lang / f"{name}.mp4"
            subprocess.run(common + [base + ",fps=30,format=yuv420p", "-an", "-c:v", "libx264", "-preset", "slow", "-crf", "24",
                                     "-maxrate", "2400k", "-bufsize", "4800k", "-movflags", "+faststart", str(out)], check=True)
        else:
            out = OUT / lang / f"{name}.gif"
            # Nejdřív s rozptylem (hladší přechody), pak bez něj: pixel art se bez
            # rozptylu komprimuje mnohem líp a jeho plochy rozptyl stejně nepotřebují.
            for fps, colors, dither in ((12, 128, "bayer:bayer_scale=4"), (10, 112, "bayer:bayer_scale=4"),
                                        (10, 112, "none"), (10, 96, "none"), (8, 96, "none"), (8, 64, "none"), (6, 64, "none")):
                graph = (base + f",fps={fps},split[a][b];[a]palettegen=max_colors={colors}:stats_mode=full[p];"
                         f"[b][p]paletteuse=dither={dither}:diff_mode=rectangle")
                subprocess.run(common + [graph, str(out)], check=True)
                if out.stat().st_size < 2.2e6:
                    break
        print(f"  {lang}/{out.name}  {out.stat().st_size / 1e6:.2f} MB")


def preview() -> None:
    """Všechny nadpisy ve všech jazycích na jednom obrázku (kontrola písma a délky)."""
    rows = []
    for lang in TITLES:
        for i in range(len(SECTIONS)):
            ov, _ = overlay(TITLES[lang][i], 1)
            rows.append(ov.crop((0, 0, W, HEAD + 6)))
    sheet = Image.new("RGBA", (W * 2, (HEAD + 6) * ((len(rows) + 1) // 2)), (0, 0, 0, 255))
    for k, row in enumerate(rows):
        sheet.alpha_composite(row, ((k % 2) * W, (k // 2) * (HEAD + 6)))
    path = ROOT / "promo" / "raw" / "check" / "section_titles.png"
    path.parent.mkdir(parents=True, exist_ok=True)
    sheet.convert("RGB").save(path)
    print(path)


def main(argv: list[str]) -> int:
    TMP.mkdir(parents=True, exist_ok=True)
    if "--nahled" in argv:
        preview()
        return 0
    langs = [a for a in argv[1:] if a in TITLES] or list(TITLES)
    sources = {}
    for sid, parts, speed in SECTIONS:
        path = TMP / f"clip_{sid}.mp4"
        sources[sid] = (path, clip(parts, speed, path))
    for lang in langs:
        for i, (sid, _, _) in enumerate(SECTIONS):
            path, duration = sources[sid]
            render(lang, i, sid, path, duration)
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
