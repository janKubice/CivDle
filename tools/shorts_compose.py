#!/usr/bin/env python3
"""Skládá hotová svislá videa (YouTube Shorts, TikTok, Reels) ze snímků ze hry.

Kde to sedí v řetězu
--------------------
1. Hra spuštěná s ``--shorts`` vyrenderuje pro každé video složku
   ``dist/promo/shorts/frames/<jméno>/``: segmenty PNG snímků
   (``seg-00/frame-000000.png`` …) a ``manifest.json`` (rozměr, fps, hudba,
   prolínání, rozvržení segmentů, mezititulky, smyčka).
2. Tenhle nástroj z nich složí video, které jde rovnou nahrát:

   * segmenty prolne (``xfade``); segment s rozvržením ``card`` (krajinný
     záběr i s HUD) postaví jako kartu na rozmazaném a ztmaveném pozadí
     z téhož záběru;
   * přidá úvodní hák (``onscreen_hook`` z ``docs/steam/shorts-plan.csv``)
     a mezititulky z manifestu — text kreslí Pillow do průhledných PNG,
     ffmpeg je jen překrývá (cesty k fontům uvnitř filtrů s písmenem disku
     jsou na Windows křehké);
   * připojí závěrečnou kartu (znak, nápis CivDle, výzva ``end_card``)
     na rozmazaném posledním záběru;
   * podloží hudbu ze ``data/music/<music>.ogg`` srovnanou na −14 LUFS
     (bez hudby tichá stopa — Shorts zvukovou stopu chtějí);
   * vedle videa uloží obálku ``<jméno>-cover.png`` a balíček textů
     k publikaci ``<jméno>.txt`` (YouTube, TikTok, Instagram, Facebook, X).

Proč dvě fáze: (1) každý segment a závěrečná karta se zakódují zvlášť do
skoro bezeztrátového meziproduktu (yuv444p, crf 10), (2) teprve ty se prolnou,
dostanou texty a zvuk a jednou se zakódují načisto. Chyba se tak hledá po
kouscích a délky pro ``xfade`` se berou ze skutečných souborů.

Barvy: převod RGB → YUV je všude výslovně BT.709 (výchozí převod ffmpegu je
BT.601 a pixelart by na YouTube vybledl do zelena).

Použití (z kořene repozitáře)::

    py -3 tools/shorts_compose.py [--frames dist/promo/shorts/frames]
        [--plan docs/steam/shorts-plan.csv] [--out dist/promo/shorts]
        [--only 1,2,13] [--ffmpeg PATH] [--keep-temp] [--draft]

``--only`` bere čísla videí (sloupec ``no``) i jména složek. ``--draft`` je
rychlý náhled (veryfast, crf 26, 30 fps). Ověření: ``tools/shorts_compose_selftest.py``.
"""
from __future__ import annotations

import argparse
import csv
import functools
import json
import math
import os
import shutil
import struct
import subprocess
import sys
import time
from dataclasses import dataclass
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[1]

DEFAULT_FFMPEG = Path("C:/ffmpeg/ffmpeg-9.1-essentials_build/bin/ffmpeg.exe")
DEFAULT_FRAMES = ROOT / "dist" / "promo" / "shorts" / "frames"
DEFAULT_PLAN = ROOT / "docs" / "steam" / "shorts-plan.csv"
DEFAULT_OUT = ROOT / "dist" / "promo" / "shorts"

MUSIC_DIR = ROOT / "data" / "music"
EMBLEM = ROOT / "unity" / "Assets" / "CivDle" / "Resources" / "Brand" / "emblem.png"
FONT_DIR = ROOT / "unity" / "Assets" / "CivDle" / "UI" / "Fonts"
FONT_BOLD = FONT_DIR / "NotoSans-Bold.ttf"
FONT_REGULAR = FONT_DIR / "NotoSans-Regular.ttf"

# --- Značka (stejné barvy jako tools/civdle_logo.py) -------------------------
GOLD_TOP = (255, 226, 150)
GOLD_BOTTOM = (214, 150, 46)
INK = (14, 18, 26)
CREAM = (240, 234, 216)
WHITE = (255, 255, 255)

# --- Rozvržení: vše v souřadnicích 1080×1920, pro jiný rozměr se škáluje -----
REF_W = 1080
#: Bezpečná zóna Shorts/TikTok/Reels: nahoře 250 px titulek kanálu, dole
#: 450 px popisek a tlačítka, vpravo 150 px sloupec ikon. (x0, y0, x1, y1)
SAFE = (60, 250, 930, 1470)
#: Texty se centrují na střed obrazu (540), ne na střed bezpečné zóny — mimo
#: střed by působily jako chyba. Aby se vešly vlevo od ikon, je šířka řádku
#: souměrně omezená: 540 ± 390 = 150 … 930.
TEXT_CENTER_X = 540
TEXT_MAX_W = 2 * (SAFE[2] - TEXT_CENTER_X)


@dataclass(frozen=True)
class TextSpec:
    """Vzhled a místo jednoho textového bloku (hák, mezititulek)."""

    size: int
    min_size: int
    top: int
    max_lines: int
    font: Path = FONT_BOLD


HOOK = TextSpec(size=86, min_size=60, top=300, max_lines=2)
CAPTION = TextSpec(size=64, min_size=46, top=380, max_lines=2)

# --- Časování (s) ------------------------------------------------------------
HOOK_IN, HOOK_OUT = 0.15, 2.2
TEXT_FADE = 0.2
TEXT_SLIDE = 22          # o kolik px text při objevení „dosedne" zdola
START_FADE = 0.25        # nástup z černé (jen když video není smyčka)
END_CARD_SECONDS = 2.5   # o kolik závěrečná karta prodlouží video
END_FADE = 0.4           # prolnutí posledního záběru do karty
END_FG_DELAY, END_FG_FADE, END_FG_SLIDE = 0.3, 0.45, 30
MUSIC_FADE_IN, MUSIC_FADE_OUT = 0.3, 1.5
COVER_AT = 1.0

# --- Karta (krajinný záběr na svislém plátně) --------------------------------
CARD_BG_DARKEN = 0.55    # pozadí ztmavené o ~45 %
CARD_BG_SIGMA = 8        # rozmazání pozadí ve čtvrtinovém rozlišení (≈ 32 px), ffmpeg gblur
#: Stejné rozmazání v Pillow (obálka, pozadí konce): poloměr 6 dává snímek
#: nejbližší gblur se sigmou 8 (změřeno na zkušebním záběru, odchylka ~2/255).
CARD_BG_RADIUS_PIL = 6

#: Převod do YUV pro meziprodukty a překryvy — výslovně BT.709, viz docstring.
TO_YUV444 = "scale=out_color_matrix=bt709:out_range=tv,format=yuv444p"
COLOR_TAGS = ["-colorspace", "bt709", "-color_primaries", "bt709",
              "-color_trc", "bt709", "-color_range", "tv"]


class ComposeError(Exception):
    """Srozumitelná chyba jednoho videa — vypíše se a pokračuje se dalším."""


# =============================================================================
# Vstupy: manifest, snímky, plán
# =============================================================================

# Ořez karet: obrazovka hry na šířku (1920 px) by se na šířku telefonu
# zmenšila na 56 % a text dialogu by nebyl čitelný. Dialog uprostřed se proto
# ořízne na užší výřez, který vyplní šířku videa skoro 1:1. Klíč je
# "<short>/<segment>", hodnota šířka výřezu (na střed). Manifest může ořez
# nést sám (klíč "crop" u segmentu) — pak má přednost.
CARD_CROPS = {
    "22-ascend/seg-01": 1000,
}


@dataclass(frozen=True)
class Segment:
    """Jeden souvislý záběr: složka PNG snímků a jak ho položit na plátno."""

    path: Path
    frames: int
    layout: str                      # "full" | "card"
    frame_size: tuple[int, int]      # rozměr karty po ořezu (šířka, výška)
    crop_x: int = 0                  # levý okraj ořezu v původním snímku (jen karta)
    source_width: int = 0            # šířka původního snímku (0 = bez ořezu)

    def duration(self, fps: float) -> float:
        return self.frames / fps

    def frame(self, index: int) -> Path:
        return self.path / f"frame-{index:06d}.png"


@dataclass(frozen=True)
class Caption:
    text: str
    start: float
    end: float


@dataclass(frozen=True)
class Manifest:
    name: str
    width: int
    height: int
    fps: float
    music: str | None
    crossfade: float
    segments: tuple[Segment, ...]
    captions: tuple[Caption, ...]
    loop: bool

    @property
    def scale(self) -> float:
        """Násobek rozvržení vůči referenčním 1080 px šířky."""
        return self.width / REF_W


def png_size(path: Path) -> tuple[int, int]:
    """Rozměr PNG z hlavičky IHDR — bez dekódování, tisíce snímků za zlomek sekundy."""
    with path.open("rb") as f:
        head = f.read(24)
    if len(head) < 24 or head[:8] != b"\x89PNG\r\n\x1a\n" or head[12:16] != b"IHDR":
        raise ComposeError(f"not a valid PNG: {path}")
    return struct.unpack(">II", head[16:24])


def load_manifest(folder: Path) -> Manifest:
    """Načte a ověří ``manifest.json`` i snímky segmentů (fail-fast, jasné hlášky)."""
    path = folder / "manifest.json"
    try:
        raw = json.loads(path.read_text(encoding="utf-8-sig"))
    except json.JSONDecodeError as e:
        raise ComposeError(f"{path}: invalid JSON ({e})") from e

    def need(key: str, kind: type | tuple[type, ...], default=None):
        value = raw.get(key, default)
        if value is None or not isinstance(value, kind) or isinstance(value, bool) and kind is not bool:
            raise ComposeError(f"{path}: '{key}' is missing or has a wrong type")
        return value

    width = need("width", int, 1080)
    height = need("height", int, 1920)
    fps = float(need("fps", (int, float)))
    if width <= 0 or height <= 0 or width % 2 or height % 2:
        raise ComposeError(f"{path}: width/height must be positive and even (got {width}x{height})")
    if fps <= 0:
        raise ComposeError(f"{path}: fps must be positive")
    crossfade = float(need("crossfade", (int, float), 0.5))
    if crossfade < 0:
        raise ComposeError(f"{path}: crossfade must not be negative")

    music = raw.get("music")
    if music is not None and (not isinstance(music, str) or not music.strip()):
        raise ComposeError(f"{path}: 'music' must be a track name or null")

    segments: list[Segment] = []
    for i, seg in enumerate(need("segments", list)):
        where = f"{path}: segments[{i}]"
        if not isinstance(seg, dict):
            raise ComposeError(f"{where} must be an object")
        seg_dir = seg.get("dir")
        frames = seg.get("frames")
        layout = seg.get("layout", "full")
        if not isinstance(seg_dir, str) or not isinstance(frames, int) or frames <= 0:
            raise ComposeError(f"{where}: needs 'dir' (string) and 'frames' (positive int)")
        if layout not in ("full", "card"):
            raise ComposeError(f"{where}: layout must be 'full' or 'card', got '{layout}'")
        size = validate_frames(folder / seg_dir, frames, where)
        crop = seg.get("crop", CARD_CROPS.get(f"{folder.name}/{seg_dir}"))
        crop_x, source_width = 0, 0
        if layout == "card" and crop is not None:
            if not isinstance(crop, int) or crop <= 0 or crop > size[0] or crop % 2:
                raise ComposeError(f"{where}: 'crop' must be an even width up to {size[0]}, got {crop!r}")
            crop_x, source_width = (size[0] - crop) // 2, size[0]
            size = (crop, size[1])
        if layout == "full" and size != (width, height):
            raise ComposeError(f"{where}: layout 'full' needs {width}x{height} frames, got {size[0]}x{size[1]}")
        if layout == "card" and round(width * size[1] / size[0]) > height:
            raise ComposeError(f"{where}: layout 'card' frames {size[0]}x{size[1]} are too tall for the canvas")
        segments.append(Segment(folder / seg_dir, frames, layout, size, crop_x, source_width))
    if not segments:
        raise ComposeError(f"{path}: 'segments' is empty")
    for i, seg in enumerate(segments):
        if len(segments) > 1 and seg.duration(fps) <= crossfade:
            raise ComposeError(f"{path}: segments[{i}] lasts {seg.duration(fps):.2f} s, "
                               f"shorter than the crossfade {crossfade:.2f} s")
    if segments[-1].duration(fps) <= END_FADE:
        raise ComposeError(f"{path}: the last segment must be longer than {END_FADE} s (end card fade)")

    captions: list[Caption] = []
    for i, cap in enumerate(raw.get("captions") or []):
        try:
            text, start, end = str(cap["text"]).strip(), float(cap["start"]), float(cap["end"])
        except (KeyError, TypeError, ValueError) as e:
            raise ComposeError(f"{path}: captions[{i}] needs text, start and end") from e
        if not text or start < 0 or end <= start:
            raise ComposeError(f"{path}: captions[{i}] has empty text or start >= end")
        captions.append(Caption(text, start, end))

    return Manifest(
        name=str(raw.get("name") or folder.name), width=width, height=height, fps=fps,
        music=music.strip() if isinstance(music, str) else None, crossfade=crossfade,
        segments=tuple(segments), captions=tuple(captions), loop=bool(raw.get("loop", False)))


def validate_frames(seg_dir: Path, frames: int, where: str) -> tuple[int, int]:
    """Ověří, že složka má přesně ``frames`` souvislých snímků stejného rozměru."""
    if not seg_dir.is_dir():
        raise ComposeError(f"{where}: folder not found: {seg_dir}")
    found = sorted(e.name for e in os.scandir(seg_dir)
                   if e.name.startswith("frame-") and e.name.endswith(".png"))
    expected = [f"frame-{i:06d}.png" for i in range(frames)]
    if found != expected:
        missing = sorted(set(expected) - set(found))
        extra = sorted(set(found) - set(expected))
        detail = "; ".join(filter(None, [
            f"missing {len(missing)} (e.g. {', '.join(missing[:3])})" if missing else "",
            f"unexpected {len(extra)} (e.g. {', '.join(extra[:3])})" if extra else ""]))
        raise ComposeError(f"{where}: manifest says {frames} frames, folder {seg_dir.name} "
                           f"has {len(found)} PNGs: {detail}")
    size = png_size(seg_dir / expected[0])
    for name in expected[1:]:
        other = png_size(seg_dir / name)
        if other != size:
            raise ComposeError(f"{where}: {name} is {other[0]}x{other[1]}, first frame is {size[0]}x{size[1]}")
    return size


@dataclass(frozen=True)
class PlanRow:
    """Řádek ``shorts-plan.csv`` — texty do videa a k publikaci."""

    fields: dict[str, str]

    def __getitem__(self, key: str) -> str:
        return (self.fields.get(key) or "").strip()

    @property
    def stem(self) -> str:
        return Path(self["file"]).stem


def load_plan(path: Path) -> list[PlanRow]:
    with path.open(encoding="utf-8-sig", newline="") as f:
        rows = [PlanRow(dict(r)) for r in csv.DictReader(f)]
    if rows and "file" not in rows[0].fields:
        raise ComposeError(f"{path}: no 'file' column")
    return rows


# =============================================================================
# Grafika (Pillow): texty, karta, závěrečná karta, obálka
# =============================================================================

@functools.lru_cache(maxsize=64)
def font(path: Path, size: int) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(str(path), size)


def tinted(mask: Image.Image, rgb: tuple[int, int, int], opacity: float = 1.0) -> Image.Image:
    """Plná barva s alfou z masky — pro ``alpha_composite`` (``paste`` s maskou by
    míchal i alfu a okraje písmen by zešedly)."""
    alpha = mask if opacity >= 1.0 else mask.point(lambda v: round(v * opacity))
    layer = Image.new("RGBA", mask.size, rgb + (0,))
    layer.putalpha(alpha)
    return layer


def vertical_gradient(size: tuple[int, int], top: tuple[int, int, int],
                      bottom: tuple[int, int, int]) -> Image.Image:
    column = Image.new("RGB", (1, size[1]))
    for y in range(size[1]):
        t = y / max(1, size[1] - 1)
        column.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)))
    return column.resize(size, Image.NEAREST)


#: Slova, na kterých nemá končit první řádek („Just the sea and / the harbour").
_WEAK_LINE_END = {"a", "an", "the", "and", "or", "of", "to", "in", "on", "at", "is", "with", "for", "my", "your", "vs"}
#: Tečky, které nejsou konec věty.
_ABBREVIATIONS = {"vs.", "etc.", "e.g.", "i.e.", "mr.", "dr.", "st."}


def _break_strength(word: str) -> int:
    """Jak dobré je zlomit řádek za tímhle slovem: 2 konec věty, 1 čárka, 0 nic."""
    if word.lower() in _ABBREVIATIONS:
        return 0
    if word.endswith((".", "!", "?", "…", ":")):
        return 2
    return 1 if word.endswith((",", ";", "—", "–")) else 0


def wrap_text(text: str, fnt: ImageFont.FreeTypeFont, max_width: float, max_lines: int) -> list[str] | None:
    """Rozdělí text do nejvýš ``max_lines`` řádků. Dva řádky se lámou jako by je
    lámal sazeč: přednostně za koncem věty („6 worlds. / 1 city builder."),
    jinak co nejvyrovnaněji („It started / with one hut") a ne za předložkou."""
    words = text.split()
    if fnt.getlength(text) <= max_width or len(words) < 2:
        return [text] if fnt.getlength(text) <= max_width else None
    if max_lines < 2:
        return None
    candidates = []                     # (nejširší řádek, síla zlomu, slabý konec, řádky)
    for i in range(1, len(words)):
        lines = [" ".join(words[:i]), " ".join(words[i:])]
        widest = max(fnt.getlength(line) for line in lines)
        if widest <= max_width:
            candidates.append((widest, _break_strength(words[i - 1]),
                               words[i - 1].lower() in _WEAK_LINE_END, lines))
    if candidates:
        balanced = min(c[0] for c in candidates)
        # Zlom za interpunkcí vyhrává, pokud řádky nejsou o moc nevyrovnanější.
        punctuated = [c for c in candidates if c[1] and c[0] <= balanced * 1.4]
        if punctuated:
            return min(punctuated, key=lambda c: (-c[1], c[0]))[3]
        return min(candidates, key=lambda c: c[0] * (1.4 if c[2] else 1.0))[3]
    if max_lines > 2:   # obecný hladový zlom pro delší texty
        lines, current = [], ""
        for word in words:
            trial = f"{current} {word}".strip()
            if fnt.getlength(trial) <= max_width or not current:
                current = trial
            else:
                lines.append(current)
                current = word
        lines.append(current)
        if len(lines) <= max_lines and all(fnt.getlength(line) <= max_width for line in lines):
            return lines
    return None


def fit_text(text: str, path: Path, size: int, min_size: int, max_width: float,
             max_lines: int) -> tuple[ImageFont.FreeTypeFont, list[str]]:
    """Největší velikost písma (po 2 px dolů), při které se text vejde."""
    for candidate in range(size, min_size - 1, -2):
        fnt = font(path, candidate)
        lines = wrap_text(text, fnt, max_width, max_lines)
        if lines:
            return fnt, lines
    fnt = font(path, min_size)
    print(f"    ! text does not fit even at {min_size} px, it may overflow: {text!r}")
    return fnt, wrap_text(text, fnt, 10 ** 6, 1) or [text]


def draw_text_block(canvas: Image.Image, lines: list[str], fnt: ImageFont.FreeTypeFont,
                    center_x: float, top: float, fill: tuple[int, int, int] = WHITE,
                    halo: float = 0.45) -> tuple[int, int, int, int]:
    """Bílý text s tmavým obrysem, stínem a měkkou tmavou září — čitelný nad
    sněhem, pouští i nocí. ``top`` je horní hrana velkých písmen prvního řádku.
    Vrací obdélník, který text skutečně zabral (i se stínem)."""
    size = fnt.size
    cap = -fnt.getbbox("H", anchor="ls")[1]
    gap = round(size * 1.16)
    stroke = max(2, round(size * 0.075))

    glyphs = Image.new("L", canvas.size, 0)
    outlined = Image.new("L", canvas.size, 0)
    g, o = ImageDraw.Draw(glyphs), ImageDraw.Draw(outlined)
    for i, line in enumerate(lines):
        xy = (center_x, top + cap + i * gap)
        g.text(xy, line, font=fnt, anchor="ms", fill=255)
        o.text(xy, line, font=fnt, anchor="ms", fill=255, stroke_width=stroke, stroke_fill=255)

    glow = outlined.filter(ImageFilter.GaussianBlur(size * 0.28))
    drop = ImageChops.offset(outlined, 0, max(2, round(size * 0.06))).filter(
        ImageFilter.GaussianBlur(max(1, size * 0.05)))
    canvas.alpha_composite(tinted(glow, (0, 0, 0), halo))
    canvas.alpha_composite(tinted(drop, (0, 0, 0), 0.6))
    canvas.alpha_composite(tinted(outlined, INK, 0.92))
    canvas.alpha_composite(tinted(glyphs, fill))
    return outlined.getbbox() or (0, 0, 0, 0)


def check_safe(box: tuple[int, int, int, int], scale: float, what: str) -> None:
    x0, y0, x1, y1 = (round(v * scale) for v in SAFE)
    if box[0] < x0 or box[1] < y0 or box[2] > x1 or box[3] > y1:
        print(f"    ! {what} leaves the safe zone: {box} vs {(x0, y0, x1, y1)}")


def render_text_layer(width: int, height: int, scale: float, text: str, spec: TextSpec,
                      what: str) -> Image.Image:
    """Průhledné plátno přes celý obraz s jedním textovým blokem (hák, titulek)."""
    layer = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    fnt, lines = fit_text(text, spec.font, round(spec.size * scale), round(spec.min_size * scale),
                          (TEXT_MAX_W - 2 * spec.size * 0.075) * scale, spec.max_lines)
    box = draw_text_block(layer, lines, fnt, TEXT_CENTER_X * scale, spec.top * scale)
    check_safe(box, scale, what)
    return layer


def card_geometry(manifest: Manifest, seg: Segment) -> tuple[int, int]:
    """Výška karty (sudá, kvůli YUV 4:2:0) a její horní hrana na plátně."""
    w, h = seg.frame_size
    card_h = int(round(manifest.width * h / w / 2) * 2)
    return card_h, (manifest.height - card_h) // 2


def render_card_frame(width: int, height: int, card_h: int, top: int, scale: float) -> Image.Image:
    """Rámování karty: měkký stín nad a pod kartou a tenká světlá linka na hraně.
    Karta má plnou šířku, takže rámeček je vidět jen nahoře a dole."""
    layer = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    mask = Image.new("L", (width, height), 0)
    ImageDraw.Draw(mask).rectangle((-200, top, width + 200, top + card_h), fill=255)
    layer.alpha_composite(tinted(mask.filter(ImageFilter.GaussianBlur(30 * scale)), (0, 0, 0), 0.75))
    line = max(2, round(2 * scale))
    edge = Image.new("L", (width, height), 0)
    d = ImageDraw.Draw(edge)
    d.rectangle((0, top - line, width, top - 1), fill=255)
    d.rectangle((0, top + card_h, width, top + card_h + line - 1), fill=255)
    layer.alpha_composite(tinted(edge, WHITE, 0.42))
    return layer


def compose_still(manifest: Manifest, seg: Segment, index: int,
                  card_frame: Image.Image | None) -> Image.Image:
    """Jeden snímek segmentu tak, jak vypadá ve videu (obálka, pozadí konce).
    Kartu skládá stejně jako ffmpeg ve fázi 1."""
    with Image.open(seg.frame(index)) as src:
        frame = src.convert("RGB")
    if seg.source_width:
        frame = frame.crop((seg.crop_x, 0, seg.crop_x + seg.frame_size[0], seg.frame_size[1]))
    if seg.layout == "full":
        return frame
    w, h = manifest.width, manifest.height
    card_h, top = card_geometry(manifest, seg)
    cover = max(w / frame.width, h / frame.height)
    big = frame.resize((math.ceil(frame.width * cover), math.ceil(frame.height * cover)), Image.BILINEAR)
    big = big.crop(((big.width - w) // 2, (big.height - h) // 2, (big.width - w) // 2 + w, (big.height - h) // 2 + h))
    bg = big.resize((w // 4, h // 4), Image.BOX).filter(ImageFilter.GaussianBlur(CARD_BG_RADIUS_PIL))
    bg = ImageEnhance.Brightness(bg.resize((w, h), Image.BICUBIC)).enhance(CARD_BG_DARKEN).convert("RGBA")
    if card_frame is not None:
        bg.alpha_composite(card_frame)
    bg.paste(frame.resize((w, card_h), Image.LANCZOS), (0, top))
    return bg.convert("RGB")


def render_wordmark(text: str, size: int) -> Image.Image:
    """Nápis „CivDle" ve stylu značky: zlatý přechod, tmavý obrys, stín a světlá
    horní hrana (viz tools/civdle_logo.py — tady s fontem, který je v repu)."""
    fnt = font(FONT_BOLD, size)
    x0, y0, x1, y1 = fnt.getbbox(text)
    pad = size // 3
    canvas = (x1 - x0 + 2 * pad, y1 - y0 + 2 * pad)
    origin = (pad - x0, pad - y0)
    outline = max(2, size // 16)
    glyphs = Image.new("L", canvas, 0)
    outlined = Image.new("L", canvas, 0)
    ImageDraw.Draw(glyphs).text(origin, text, font=fnt, fill=255)
    ImageDraw.Draw(outlined).text(origin, text, font=fnt, fill=255, stroke_width=outline, stroke_fill=255)

    image = Image.new("RGBA", canvas, (0, 0, 0, 0))
    shadow = ImageChops.offset(outlined, 0, max(2, size // 18)).filter(ImageFilter.GaussianBlur(max(1, size // 24)))
    image.alpha_composite(tinted(shadow, (0, 0, 0), 0.8))
    image.alpha_composite(tinted(outlined, INK))
    gradient = vertical_gradient(canvas, GOLD_TOP, GOLD_BOTTOM).convert("RGBA")
    gradient.putalpha(glyphs)
    image.alpha_composite(gradient)
    bevel = ImageChops.subtract(glyphs, ImageChops.offset(glyphs, 0, max(1, size // 34)))
    image.alpha_composite(tinted(bevel, (255, 248, 220), 0.6))
    return image.crop(image.getbbox())


def render_pill(text: str, size: int, max_width: float) -> tuple[Image.Image, int]:
    """Výzva jako zlaté „tlačítko" s tmavým písmem. Hrany se kreslí ve
    čtyřnásobku a zmenšují (Pillow tvary nevyhlazuje). Vrací obrázek
    a šířku průhledného okraje kolem pilulky (místo pro stín)."""
    fnt, lines = fit_text(text, FONT_BOLD, size, max(20, size * 3 // 4), max_width - 1.5 * size, 1)
    fnt_size = fnt.size
    text_w = fnt.getlength(lines[0])
    pill_w, pill_h = round(text_w + 1.5 * fnt_size), round(fnt_size * 1.9)
    pad = round(fnt_size * 0.6)
    canvas = (pill_w + 2 * pad, pill_h + 2 * pad)

    ss = 4
    big = Image.new("L", (canvas[0] * ss, canvas[1] * ss), 0)
    ImageDraw.Draw(big).rounded_rectangle(
        (pad * ss, pad * ss, (pad + pill_w) * ss, (pad + pill_h) * ss), radius=pill_h * ss // 2, fill=255)
    shape = big.resize(canvas, Image.LANCZOS)

    image = Image.new("RGBA", canvas, (0, 0, 0, 0))
    shadow = ImageChops.offset(shape, 0, max(2, fnt_size // 10)).filter(ImageFilter.GaussianBlur(fnt_size * 0.25))
    image.alpha_composite(tinted(shadow, (0, 0, 0), 0.7))
    body = vertical_gradient(canvas, GOLD_TOP, GOLD_BOTTOM).convert("RGBA")
    body.putalpha(shape)
    image.alpha_composite(body)
    rim = ImageChops.subtract(shape, ImageChops.offset(shape, 0, max(1, fnt_size // 18)))
    image.alpha_composite(tinted(rim, (255, 250, 230), 0.7))
    label = Image.new("L", canvas, 0)
    ImageDraw.Draw(label).text((canvas[0] / 2, pad + pill_h / 2), lines[0], font=fnt, anchor="mm", fill=255)
    image.alpha_composite(tinted(label, INK))
    return image, pad


def render_end_foreground(width: int, height: int, scale: float, end_text: str) -> Image.Image:
    """Popředí závěrečné karty: znak se zlatou září, nápis, výzva a podtitul.
    Blok je svisle na středu bezpečné zóny."""
    layer = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    cx = TEXT_CENTER_X * scale

    emblem_size = round(380 * scale)
    with Image.open(EMBLEM) as src:
        emblem = src.convert("RGBA").resize((emblem_size, emblem_size), Image.LANCZOS)
    wordmark = render_wordmark("CivDle", round(120 * scale))
    parts = [p.strip() for p in end_text.split("·") if p.strip()]
    pill, pill_pad = render_pill(parts[0], round(52 * scale), TEXT_MAX_W * scale) if parts else (None, 0)
    rest = " · ".join(parts[1:])
    rest_font, rest_lines = (fit_text(rest, FONT_BOLD, round(50 * scale), round(38 * scale),
                                      (TEXT_MAX_W - 10) * scale, 2) if rest else (None, []))

    gap_mark, gap_pill, gap_rest = round(40 * scale), round(34 * scale), round(22 * scale)
    rest_h = 0
    if rest_font:
        cap = -rest_font.getbbox("H", anchor="ls")[1]
        rest_h = cap + (len(rest_lines) - 1) * round(rest_font.size * 1.16)
    total = (emblem.height + gap_mark + wordmark.height
             + (gap_pill + pill.height - 2 * pill_pad if pill else 0)
             + (gap_rest + rest_h if rest_font else 0))
    y = round((SAFE[1] + SAFE[3]) / 2 * scale - total / 2)

    glow_mask = Image.new("L", (width, height), 0)
    glow_mask.paste(emblem.getchannel("A"), (round(cx - emblem.width / 2), y))
    layer.alpha_composite(tinted(glow_mask.filter(ImageFilter.GaussianBlur(46 * scale)), GOLD_BOTTOM, 0.55))
    layer.alpha_composite(emblem, (round(cx - emblem.width / 2), y))
    y += emblem.height + gap_mark
    layer.alpha_composite(wordmark, (round(cx - wordmark.width / 2), y))
    y += wordmark.height
    if pill:
        y += gap_pill - pill_pad
        layer.alpha_composite(pill, (round(cx - pill.width / 2), y))
        y += pill.height - pill_pad
    if rest_font:
        y += gap_rest
        draw_text_block(layer, rest_lines, rest_font, cx, y, fill=CREAM, halo=0.3)
    check_safe(layer.getbbox() or (0, 0, 0, 0), scale, "end card")
    return layer


def render_end_background(still: Image.Image) -> Image.Image:
    """Pozadí závěrečné karty: poslední záběr silně rozmazaný, ztmavený,
    trochu odbarvený a s vinětou, aby znak a text vynikly."""
    w, h = still.size
    bg = still.convert("RGB").resize((w // 4, h // 4), Image.BOX).filter(ImageFilter.GaussianBlur(7))
    bg = bg.resize((w, h), Image.BICUBIC)
    bg = ImageEnhance.Color(bg).enhance(0.8)
    bg = ImageEnhance.Brightness(bg).enhance(0.45)
    vignette = Image.radial_gradient("L").resize((w, h), Image.BICUBIC).point(lambda v: min(255, round(v * 0.55)))
    return Image.composite(Image.new("RGB", (w, h), INK), bg, vignette)


# =============================================================================
# ffmpeg
# =============================================================================

def fmt(value: float) -> str:
    """Číslo do filtru: bez exponentu a bez zbytečných nul."""
    text = f"{value:.6f}".rstrip("0").rstrip(".")
    return text or "0"


class FFmpeg:
    """Tenký obal: argumenty vždy jako seznam (Windows cesty bez uvozovkových pastí)."""

    def __init__(self, exe: Path):
        self.exe = exe
        probe = exe.with_name("ffprobe" + exe.suffix)
        self.probe_exe = probe if probe.exists() else Path(shutil.which("ffprobe") or "ffprobe")

    @staticmethod
    def locate(override: str | None) -> "FFmpeg":
        for candidate in (override, os.environ.get("CIVDLE_FFMPEG"), str(DEFAULT_FFMPEG), shutil.which("ffmpeg")):
            if candidate and Path(candidate).is_file():
                return FFmpeg(Path(candidate))
        raise ComposeError("ffmpeg not found: pass --ffmpeg PATH or set CIVDLE_FFMPEG")

    def run(self, args: list[str], what: str) -> None:
        cmd = [str(self.exe), "-hide_banner", "-nostdin", "-loglevel", "error", "-y", *args]
        result = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace")
        if result.returncode != 0:
            code = result.returncode - 2 ** 32 if result.returncode >= 2 ** 31 else result.returncode
            tail = "\n".join("      " + line for line in result.stderr.strip().splitlines()[-25:])
            raise ComposeError(f"ffmpeg failed while {what} (exit {code}):\n{tail}")

    def probe(self, path: Path) -> dict:
        cmd = [str(self.probe_exe), "-v", "error", "-show_streams", "-show_format", "-of", "json", str(path)]
        result = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace")
        if result.returncode != 0:
            raise ComposeError(f"ffprobe failed on {path}: {result.stderr.strip()}")
        return json.loads(result.stdout)

    def frame_count(self, path: Path) -> int:
        stream = next(s for s in self.probe(path)["streams"] if s.get("codec_type") == "video")
        if str(stream.get("nb_frames", "")).isdigit():
            return int(stream["nb_frames"])
        cmd = [str(self.probe_exe), "-v", "error", "-select_streams", "v:0", "-count_packets",
               "-show_entries", "stream=nb_read_packets", "-of", "csv=p=0", str(path)]
        return int(subprocess.run(cmd, capture_output=True, text=True, check=True).stdout.strip())


@dataclass(frozen=True)
class Quality:
    """Nastavení kódování. ``fps`` None = podle manifestu."""

    fps: float | None
    crf: int
    preset: str
    mid_crf: int
    mid_preset: str


FINAL = Quality(fps=None, crf=18, preset="slow", mid_crf=10, mid_preset="veryfast")
DRAFT = Quality(fps=30, crf=26, preset="veryfast", mid_crf=16, mid_preset="ultrafast")


# =============================================================================
# Skládání jednoho videa
# =============================================================================

@dataclass
class Result:
    name: str
    status: str = "ok"
    duration: float = 0.0
    size_mb: float = 0.0
    planned: str = ""
    message: str = ""


class ShortComposer:
    """Z jedné složky snímků udělá video, obálku a balíček textů."""

    def __init__(self, ffmpeg: FFmpeg, quality: Quality, out_dir: Path, keep_temp: bool):
        self.ff = ffmpeg
        self.q = quality
        self.out_dir = out_dir
        self.keep_temp = keep_temp

    # --- veřejné -------------------------------------------------------------

    def compose(self, folder: Path, row: PlanRow | None) -> Result:
        result = Result(folder.name, planned=row["seconds"] if row else "")
        started = time.perf_counter()
        tmp = self.out_dir / "_tmp" / folder.name
        try:
            manifest = load_manifest(folder)
            if manifest.name != folder.name:
                print(f"    ! manifest name '{manifest.name}' differs from folder, using '{folder.name}'")
            if row is None:
                print("    ! no row in the plan CSV: no hook, end card without call to action, no .txt")
            shutil.rmtree(tmp, ignore_errors=True)
            tmp.mkdir(parents=True)
            self.out_dir.mkdir(parents=True, exist_ok=True)
            result.duration = self._compose(folder.name, manifest, row, tmp)
            result.size_mb = (self.out_dir / f"{folder.name}.mp4").stat().st_size / 1e6
            result.message = f"{time.perf_counter() - started:.0f} s"
        except Exception as e:  # noqa: BLE001 — jedno rozbité video nesmí zastavit celou dávku
            message = str(e) if isinstance(e, ComposeError) else f"{type(e).__name__}: {e}"
            result.status, result.message = "FAILED", message
            print(f"    x {message}")
            if self.keep_temp:
                print(f"    temp kept: {tmp}")
        finally:
            if not self.keep_temp:
                shutil.rmtree(tmp, ignore_errors=True)
                tmp_root = tmp.parent
                if tmp_root.is_dir() and not any(tmp_root.iterdir()):
                    tmp_root.rmdir()
        return result

    # --- průběh --------------------------------------------------------------

    def _compose(self, name: str, m: Manifest, row: PlanRow | None, tmp: Path) -> float:
        fps = min(self.q.fps, m.fps) if self.q.fps else m.fps   # náhled nikdy nepřidává snímky
        hook = row["onscreen_hook"] if row else ""
        end_text = row["end_card"] if row else ""

        card_frames: dict[int, Image.Image] = {}
        for seg in m.segments:
            if seg.layout == "card":
                card_h, top = card_geometry(m, seg)
                if card_h not in card_frames:
                    card_frames[card_h] = render_card_frame(m.width, m.height, card_h, top, m.scale)
                    card_frames[card_h].save(tmp / f"card-frame-{card_h}.png")

        clips: list[Path] = []
        for i, seg in enumerate(m.segments):
            print(f"    [{i + 1}/{len(m.segments) + 2}] segment {seg.path.name}: {seg.frames} frames, {seg.layout}")
            clips.append(self._encode_segment(m, seg, i, fps, tmp))

        print(f"    [{len(m.segments) + 1}/{len(m.segments) + 2}] end card, cover, overlays")
        last = m.segments[-1]
        last_still = compose_still(m, last, last.frames - 1, card_frames.get(card_geometry(m, last)[0]))
        render_end_background(last_still).save(tmp / "end-bg.png")
        render_end_foreground(m.width, m.height, m.scale, end_text).save(tmp / "end-fg.png")
        clips.append(self._encode_end_card(m, fps, tmp))

        hook_png, hook_layer = None, None
        if hook:
            hook_layer = render_text_layer(m.width, m.height, m.scale, hook, HOOK, "hook")
            hook_png = tmp / "hook.png"
            hook_layer.save(hook_png)
        self._write_cover(name, m, card_frames, hook_layer)
        caption_pngs = []
        for i, cap in enumerate(m.captions):
            if cap.start < HOOK_OUT and hook:
                print(f"    ! caption {i} starts at {cap.start:.2f} s while the hook is still visible")
            path = tmp / f"caption-{i:02d}.png"
            render_text_layer(m.width, m.height, m.scale, cap.text, CAPTION, f"caption {i}").save(path)
            caption_pngs.append((cap, path))

        print(f"    [{len(m.segments) + 2}/{len(m.segments) + 2}] final encode ({self.q.preset}, crf {self.q.crf}, {fmt(fps)} fps)")
        durations = [self.ff.frame_count(c) / fps for c in clips]
        total = self._encode_final(m, clips, durations, hook_png, caption_pngs, fps, tmp)
        final = self.out_dir / f"{name}.mp4"
        shutil.move(str(tmp / "final.mp4"), final)
        self._verify(final, m, total)
        if row:
            write_pack(self.out_dir / f"{name}.txt", row, total)
        return total

    def _encode_args(self) -> list[str]:
        return ["-an", "-c:v", "libx264", "-preset", self.q.mid_preset, "-crf", str(self.q.mid_crf),
                "-pix_fmt", "yuv444p", *COLOR_TAGS]

    def _encode_segment(self, m: Manifest, seg: Segment, index: int, fps: float, tmp: Path) -> Path:
        out = tmp / f"seg-{index:02d}.mp4"
        source = ["-framerate", fmt(m.fps), "-start_number", "0", "-i", str(seg.path / "frame-%06d.png")]
        if seg.layout == "full":
            self.ff.run([*source, "-vf", f"fps={fmt(fps)},{TO_YUV444}", *self._encode_args(), str(out)],
                        f"encoding segment {seg.path.name}")
            return out
        w, h = m.width, m.height
        card_h, top = card_geometry(m, seg)
        crop = f"crop={seg.frame_size[0]}:{seg.frame_size[1]}:{seg.crop_x}:0," if seg.source_width else ""
        graph = (
            f"[0:v]fps={fmt(fps)},{crop}format=gbrp,split=2[a][b];"
            f"[a]scale={w}:{h}:force_original_aspect_ratio=increase:flags=bilinear,crop={w}:{h},"
            f"scale={w // 4}:{h // 4}:flags=area,gblur=sigma={CARD_BG_SIGMA},scale={w}:{h}:flags=bicubic,"
            f"colorchannelmixer=rr={CARD_BG_DARKEN}:gg={CARD_BG_DARKEN}:bb={CARD_BG_DARKEN}[bg];"
            f"[b]scale={w}:{card_h}:flags=lanczos[card];"
            f"[bg][1:v]overlay=0:0:format=gbrp[framed];"
            f"[framed][card]overlay=0:{top}:format=gbrp,{TO_YUV444}[v]")
        self.ff.run([*source, "-i", str(tmp / f"card-frame-{card_h}.png"), "-filter_complex", graph,
                     "-map", "[v]", *self._encode_args(), str(out)], f"encoding card segment {seg.path.name}")
        return out

    def _encode_end_card(self, m: Manifest, fps: float, tmp: Path) -> Path:
        out = tmp / "end.mp4"
        seconds = END_CARD_SECONDS + END_FADE
        still = ["-loop", "1", "-framerate", fmt(fps), "-t", fmt(seconds)]
        slide = (f"{round(END_FG_SLIDE * m.scale)}*pow(1-clip((t-{fmt(END_FG_DELAY)})/{fmt(END_FG_FADE)},0,1),3)")
        graph = (
            f"[1:v]format=rgba,fade=t=in:st={fmt(END_FG_DELAY)}:d={fmt(END_FG_FADE)}:alpha=1[fg];"
            f"[0:v][fg]overlay=x=0:y='{slide}':eval=frame:format=gbrp,{TO_YUV444}[v]")
        self.ff.run([*still, "-i", str(tmp / "end-bg.png"), *still, "-i", str(tmp / "end-fg.png"),
                     "-filter_complex", graph, "-map", "[v]", "-frames:v", str(round(seconds * fps)),
                     *self._encode_args(), str(out)], "encoding the end card")
        return out

    def _encode_final(self, m: Manifest, clips: list[Path], durations: list[float], hook_png: Path | None,
                      captions: list[tuple[Caption, Path]], fps: float, tmp: Path) -> float:
        args: list[str] = []
        for clip in clips:
            args += ["-i", str(clip)]
        inputs = len(clips)                     # index příštího vstupu ffmpegu
        parts = [f"[{i}:v]fps={fmt(fps)},format=yuv444p,setsar=1[c{i}]" for i in range(len(clips))]

        # Prolínání: offset = délka dosud složeného videa − délka přechodu.
        label, length = "c0", durations[0]
        for i in range(1, len(clips)):
            fade = END_FADE if i == len(clips) - 1 else m.crossfade
            out = f"x{i}"
            if fade > 0:
                parts.append(f"[{label}][c{i}]xfade=transition=fade:duration={fmt(fade)}:offset={fmt(length - fade)}[{out}]")
            else:
                # concat vrací časovou základnu 1/1000000 a další xfade by ji odmítl.
                parts.append(f"[{label}][c{i}]concat=n=2:v=1:a=0,fps={fmt(fps)}[{out}]")
            label, length = out, length + durations[i] - fade
        total = length

        if not m.loop:
            parts.append(f"[{label}]fade=t=in:st=0:d={fmt(START_FADE)}[faded]")
            label = "faded"

        # Texty musí zmizet dřív, než se záběr začne prolínat do závěrečné karty.
        gameplay_end = total - END_CARD_SECONDS - END_FADE
        overlays: list[tuple[Path, float, float]] = []
        if hook_png:
            overlays.append((hook_png, HOOK_IN, min(HOOK_OUT, gameplay_end)))
        overlays += [(path, cap.start, min(cap.end, gameplay_end)) for cap, path in captions]
        for k, (png, start, end) in enumerate(overlays):
            if end <= start:
                print(f"    ! overlay {png.name} would start after the gameplay ends, skipped")
                continue
            args += ["-loop", "1", "-framerate", fmt(fps), "-t", fmt(end + 0.1), "-i", str(png)]
            index, inputs = inputs, inputs + 1
            fade = min(TEXT_FADE, (end - start) / 3)
            slide = f"{round(TEXT_SLIDE * m.scale)}*pow(1-clip((t-{fmt(start)})/{fmt(fade * 1.5)},0,1),3)"
            parts.append(
                f"[{index}:v]format=rgba,fade=t=in:st={fmt(start)}:d={fmt(fade)}:alpha=1,"
                f"fade=t=out:st={fmt(end - fade)}:d={fmt(fade)}:alpha=1,"
                f"scale=out_color_matrix=bt709:out_range=tv,format=yuva444p[t{k}]")
            parts.append(f"[{label}][t{k}]overlay=x=0:y='{slide}':eval=frame:format=yuv444:eof_action=pass:"
                         f"enable='between(t,{fmt(start)},{fmt(end)})'[o{k}]")
            label = f"o{k}"
        parts.append(f"[{label}]format=yuv420p[vout]")

        music = self._music_path(m)
        if music:
            args += ["-stream_loop", "-1", "-i", str(music)]
            parts.append(
                f"[{inputs}:a]atrim=0:{fmt(total)},asetpts=PTS-STARTPTS,"
                f"loudnorm=I=-14:TP=-1.5:LRA=11,aresample=48000,"
                f"aformat=sample_fmts=fltp:channel_layouts=stereo,"
                f"afade=t=in:st=0:d={fmt(MUSIC_FADE_IN)},"
                f"afade=t=out:st={fmt(max(0.0, total - MUSIC_FADE_OUT))}:d={fmt(MUSIC_FADE_OUT)}[aout]")
        else:
            args += ["-f", "lavfi", "-t", fmt(total), "-i", "anullsrc=r=48000:cl=stereo"]
            parts.append(f"[{inputs}:a]anull[aout]")

        args += ["-filter_complex", ";".join(parts), "-map", "[vout]", "-map", "[aout]",
                 "-c:v", "libx264", "-profile:v", "high", "-preset", self.q.preset, "-crf", str(self.q.crf),
                 "-pix_fmt", "yuv420p", "-r", fmt(fps), *COLOR_TAGS,
                 "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
                 "-t", fmt(total), "-movflags", "+faststart", str(tmp / "final.mp4")]
        self.ff.run(args, "encoding the final video")
        return total

    def _music_path(self, m: Manifest) -> Path | None:
        if not m.music:
            print("    - no music in the manifest: silent audio track")
            return None
        path = MUSIC_DIR / (m.music if m.music.endswith(".ogg") else f"{m.music}.ogg")
        if not path.is_file():
            print(f"    ! music not found ({path}): silent audio track")
            return None
        return path

    def _write_cover(self, name: str, m: Manifest, card_frames: dict[int, Image.Image],
                     hook_layer: Image.Image | None) -> None:
        first = m.segments[0]
        index = min(first.frames - 1, round(COVER_AT * m.fps))
        frame = compose_still(m, first, index, card_frames.get(card_geometry(m, first)[0]))
        cover = frame.convert("RGBA")
        if hook_layer is not None:
            cover.alpha_composite(hook_layer)
        cover.convert("RGB").save(self.out_dir / f"{name}-cover.png", optimize=True)

    def _verify(self, path: Path, m: Manifest, total: float) -> None:
        info = self.ff.probe(path)
        video = next((s for s in info["streams"] if s.get("codec_type") == "video"), None)
        audio = next((s for s in info["streams"] if s.get("codec_type") == "audio"), None)
        if not video or (video["width"], video["height"]) != (m.width, m.height):
            raise ComposeError(f"{path.name}: unexpected video stream {video and (video['width'], video['height'])}")
        if not audio:
            raise ComposeError(f"{path.name}: audio stream missing")
        duration = float(info["format"]["duration"])
        if abs(duration - total) > 0.15:
            print(f"    ! duration {duration:.2f} s, expected {total:.2f} s")


# =============================================================================
# Balíček textů k publikaci
# =============================================================================

PACK_SECTIONS = [
    ("YouTube Shorts", [("Title", "yt_title"), ("Description", "yt_description"), ("Tags", "yt_tags")]),
    ("TikTok", [("Caption", "tiktok_caption")]),
    ("Instagram Reels", [("Caption", "instagram_caption")]),
    ("Facebook Reels", [("Caption", "facebook_caption")]),
    ("X (Twitter)", [("Post", "x_post"), ("Reply (link)", "x_reply")]),
]


def write_pack(path: Path, row: PlanRow, duration: float) -> None:
    """Texty z plánu pod sebou, ať jde při publikaci jen kopírovat."""
    lines = [
        f"CivDle short #{row['no']}: {row['file']}",
        f"Publish: {row['weekday']} {row['date']}, {row['time_cet']} CET   Phase: {row['phase']}",
        f"Length: {duration:.1f} s (planned {row['seconds']} s)",
        f"On-screen hook: {row['onscreen_hook']}",
        f"End card: {row['end_card']}",
    ]
    for platform, fields in PACK_SECTIONS:
        lines += ["", "=" * 60, platform.upper(), "=" * 60]
        for label, key in fields:
            lines += ["", f"--- {label} ---", row[key]]
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")


# =============================================================================
# CLI
# =============================================================================

def select_folders(frames_root: Path, plan: list[PlanRow], only: str | None) -> list[tuple[str, Path | None]]:
    """Vrátí (jméno, složka nebo None) pro zpracování. Bez ``--only`` všechny
    složky s manifestem; s ``--only`` přesně vyžádané (chybějící = None)."""
    folders = sorted(p for p in frames_root.iterdir() if p.is_dir()) if frames_root.is_dir() else []
    if not only:
        chosen = []
        for folder in folders:
            if (folder / "manifest.json").is_file():
                chosen.append((folder.name, folder))
            else:
                print(f"  - skipping {folder.name}: no manifest.json (still rendering?)")
        return chosen

    chosen = []
    by_no = {row["no"]: row.stem for row in plan}
    for token in (t.strip() for t in only.split(",")):
        if not token:
            continue
        if token.isdigit():
            name = by_no.get(str(int(token)))
            if name is None:
                prefix = f"{int(token):02d}-"
                match = [f.name for f in folders if f.name.startswith(prefix)]
                name = match[0] if match else f"#{token}"
        else:
            name = Path(token).stem if token.endswith(".mp4") else token
        folder = frames_root / name
        ok = folder.is_dir() and (folder / "manifest.json").is_file()
        if not ok:
            print(f"  - {name}: no frames folder with manifest.json in {frames_root}")
        if all(name != n for n, _ in chosen):
            chosen.append((name, folder if ok else None))
    return chosen


def print_summary(results: list[Result]) -> None:
    width = max([len(r.name) for r in results] + [4])
    print()
    print(f"{'name':<{width}}  {'length':>7}  {'plan':>5}  {'size':>8}  status")
    print(f"{'-' * width}  {'-' * 7}  {'-' * 5}  {'-' * 8}  {'-' * 20}")
    for r in results:
        length = f"{r.duration:.1f} s" if r.duration else "-"
        plan = f"{r.planned} s" if r.planned else "-"
        size = f"{r.size_mb:.1f} MB" if r.size_mb else "-"
        note = r.message.splitlines()[0] if r.message else ""
        print(f"{r.name:<{width}}  {length:>7}  {plan:>5}  {size:>8}  {r.status} {note}".rstrip())


def main(argv: list[str] | None = None) -> int:
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(errors="replace")
    parser = argparse.ArgumentParser(description="Compose finished vertical shorts from rendered frames.")
    parser.add_argument("--frames", type=Path, default=DEFAULT_FRAMES, help="folder with one subfolder per short")
    parser.add_argument("--plan", type=Path, default=DEFAULT_PLAN, help="shorts-plan.csv (hooks, end cards, copy)")
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT, help="output folder for .mp4, -cover.png, .txt")
    parser.add_argument("--only", help="comma list of video numbers (CSV 'no') or folder names")
    parser.add_argument("--ffmpeg", help="path to ffmpeg (else CIVDLE_FFMPEG, the default install, PATH)")
    parser.add_argument("--keep-temp", action="store_true", help="keep intermediate files in <out>/_tmp/<name>")
    parser.add_argument("--draft", action="store_true", help="fast preview: veryfast, crf 26, 30 fps")
    args = parser.parse_args(argv)

    try:
        ffmpeg = FFmpeg.locate(args.ffmpeg)
        plan = load_plan(args.plan)
    except (ComposeError, OSError) as e:
        print(f"error: {e}")
        return 2
    for asset in (EMBLEM, FONT_BOLD, FONT_REGULAR):
        if not asset.is_file():
            print(f"error: brand asset missing: {asset}")
            return 2
    rows = {row.stem: row for row in plan}

    print(f"Frames: {args.frames}\nOutput: {args.out}\nffmpeg: {ffmpeg.exe}"
          + ("\nMode:   DRAFT (veryfast, crf 26, 30 fps)" if args.draft else ""))
    selected = select_folders(args.frames, plan, args.only)
    if not args.only:
        rendered = {name for name, _ in selected}
        pending = [row["no"] for row in plan if row.stem not in rendered]
        if pending:
            print(f"  - {len(pending)} planned shorts have no frames yet (no. {', '.join(pending)})")
    if not selected:
        print("Nothing to compose.")
        return 1

    composer = ShortComposer(ffmpeg, DRAFT if args.draft else FINAL, args.out, args.keep_temp)
    results = []
    for name, folder in selected:
        if folder is None:
            results.append(Result(name, status="MISSING", message="no frames/manifest"))
            continue
        print(f"\n> {name}")
        results.append(composer.compose(folder, rows.get(name)))

    print_summary(results)
    return 0 if all(r.status == "ok" for r in results) else 1


if __name__ == "__main__":
    sys.exit(main())
