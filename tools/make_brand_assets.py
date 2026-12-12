#!/usr/bin/env python3
"""Obrázky značky do hry: znak CivDle a logo studia pro úvodní obrazovku.

    python tools/make_brand_assets.py [cesta-k-logu-studia.png]

Výstup do ``unity/Assets/CivDle/Resources/Brand/`` (hra je načítá přes
Resources): ``emblem.png`` (znak 1024 px, stejný jako ikona na Steamu)
a ``starsoftware.png`` - logo studia převedené pro tmavé pozadí: bílé pozadí
zprůhlední, tmavomodré písmo zesvětlí do bílé, modrá kresba do světle modré,
a obrázek se zvětší na dvojnásobek (Lanczos + jemné doostření), ať na
velké obrazovce nepůsobí rozmazaně.
"""
from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(Path(__file__).resolve().parent))
from civdle_logo import emblem  # noqa: E402

OUT = ROOT / "unity" / "Assets" / "CivDle" / "Resources" / "Brand"
DEFAULT_STUDIO_LOGO = Path("C:/Users/janku/Projects/Voidsweep/_preview/logo_new.png")


def studio_logo(source: Path, scale: int = 2) -> Image.Image:
    rgb = source.convert("RGB")
    big = rgb.resize((rgb.width * scale, rgb.height * scale), Image.LANCZOS)
    big = big.filter(ImageFilter.UnsharpMask(radius=2, percent=60, threshold=2))
    out = Image.new("RGBA", big.size)
    src = big.load()
    dst = out.load()
    light_blue = (128, 190, 245)
    for y in range(big.height):
        for x in range(big.width):
            r, g, b = src[x, y]
            darkness = 255 - min(r, g, b)
            alpha = min(255, int(darkness * 1.15))
            if alpha < 8:
                dst[x, y] = (0, 0, 0, 0)
                continue
            # tmavomodré „STAR" (málo modré) -> bílá, modrá kresba -> světle modrá
            t = max(0.0, min(1.0, (b - 60) / 90))
            color = tuple(int(255 * (1 - t) + c * t) for c in light_blue)
            dst[x, y] = (*color, alpha)
    return out.crop(out.getbbox())


def main(argv: list[str]) -> int:
    OUT.mkdir(parents=True, exist_ok=True)
    emblem(1024).save(OUT / "emblem.png", optimize=True)
    source = Path(argv[0]) if argv else DEFAULT_STUDIO_LOGO
    studio_logo(Image.open(source)).save(OUT / "starsoftware.png", optimize=True)
    for name in ("emblem.png", "starsoftware.png"):
        image = Image.open(OUT / name)
        print(f"{OUT / name}: {image.size[0]}x{image.size[1]}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
