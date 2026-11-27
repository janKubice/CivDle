#!/usr/bin/env python3
"""Porovnání vzhledu před a po: ke každému záběru jeden obrázek 1920×1080.

Nahoře celý záběr vedle sebe (před | po, zmenšený na polovinu), dole výřez
ze středu 1:1 — na pixel artu je rozdíl poznat až zblízka a zmenšenina by ho
schovala.

    python tools/promo/compare.py <před> <po> <výstup> ["Popis změny"]

Složky obsahují PNG se stejnými jmény (nafocené tou samou sadou, např.
``CivDle.exe --capture <složka> --look``), takže jde o tutéž scénu.
"""
from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

W, H = 1920, 1080
FONT = "C:/Windows/Fonts/segoeuib.ttf"


def font(size: int) -> ImageFont.FreeTypeFont:
    try:
        return ImageFont.truetype(FONT, size)
    except OSError:
        return ImageFont.load_default()


def label(draw: ImageDraw.ImageDraw, xy: tuple[int, int], text: str, accent: tuple[int, int, int]) -> None:
    f = font(30)
    x, y = xy
    box = draw.textbbox((x, y), text, font=f)
    draw.rectangle((box[0] - 12, box[1] - 6, box[2] + 12, box[3] + 8), fill=(10, 14, 20))
    draw.rectangle((box[0] - 12, box[3] + 4, box[2] + 12, box[3] + 8), fill=accent)
    draw.text((x, y), text, font=f, fill=(240, 240, 240))


def compose(before: Image.Image, after: Image.Image, caption: str) -> Image.Image:
    sheet = Image.new("RGB", (W, H), (10, 14, 20))
    half = (W // 2, H // 2)
    sheet.paste(before.resize(half, Image.LANCZOS), (0, 0))
    sheet.paste(after.resize(half, Image.LANCZOS), (W // 2, 0))

    # Výřez 1:1 ze středu (960×540 z každé verze).
    cx, cy = before.width // 2, before.height // 2
    crop = (cx - W // 4, cy - H // 4, cx + W // 4, cy + H // 4)
    sheet.paste(before.crop(crop), (0, H // 2))
    sheet.paste(after.crop(crop), (W // 2, H // 2))

    d = ImageDraw.Draw(sheet)
    d.line((W // 2, 0, W // 2, H), fill=(255, 210, 90), width=3)
    d.line((0, H // 2, W, H // 2), fill=(10, 14, 20), width=3)
    label(d, (24, 18), "PŘED", (150, 150, 150))
    label(d, (W // 2 + 24, 18), "PO", (255, 196, 70))
    label(d, (24, H // 2 + 18), "výřez 1:1", (150, 150, 150))
    if caption:
        f = font(26)
        box = d.textbbox((0, 0), caption, font=f)
        tw = box[2] - box[0]
        d.rectangle(((W - tw) // 2 - 14, H - 54, (W + tw) // 2 + 14, H - 12), fill=(10, 14, 20))
        d.text(((W - tw) // 2, H - 50), caption, font=f, fill=(255, 220, 140))
    return sheet


def main(argv: list[str]) -> int:
    if len(argv) not in (4, 5):
        print(__doc__)
        return 2

    before_dir, after_dir, out_dir = Path(argv[1]), Path(argv[2]), Path(argv[3])
    caption = argv[4] if len(argv) == 5 else ""
    out_dir.mkdir(parents=True, exist_ok=True)
    made = 0
    for after_path in sorted(after_dir.glob("*.png")):
        before_path = before_dir / after_path.name
        if not before_path.exists():
            continue
        sheet = compose(Image.open(before_path).convert("RGB"), Image.open(after_path).convert("RGB"), caption)
        sheet.save(out_dir / after_path.name, optimize=True)
        made += 1
    print(f"{made} porovnání -> {out_dir}")
    return 0 if made else 1


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
