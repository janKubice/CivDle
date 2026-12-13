#!/usr/bin/env python3
"""Self-test nástroje ``tools/shorts_compose.py`` — bez hry a bez Unity.

Vyrobí do dočasné složky falešné snímky (svislý segment se sluncem a domky,
krajinný segment s „HUD" pro rozvržení ``card``), manifest a řádek plánu,
pustí skládání v režimu ``--draft`` se skutečnou hudbou ``home`` a ffprobe
ověří výsledek: 1080×1920, zvuková stopa AAC 48 kHz stereo, délka = segmenty
− prolnutí + 2,5 s závěrečné karty, obálka a balíček textů. Zkusí i rozbitou
složku (chybí snímek) — ta musí skončit nenulovým kódem a jasnou hláškou.

Nakonec vytáhne tři kontrolní snímky (hák, karta s titulkem, závěrečná karta)
do ``<workdir>/inspect`` — na ty se má podívat člověk.

    py -3 tools/shorts_compose_selftest.py [--workdir DIR] [--keep]
"""
from __future__ import annotations

import argparse
import csv
import json
import math
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

TOOLS = Path(__file__).resolve().parent
COMPOSER = TOOLS / "shorts_compose.py"
sys.path.insert(0, str(TOOLS))
import shorts_compose as sc  # noqa: E402

FPS = 60
SEG0_FRAMES, SEG1_FRAMES = 120, 120          # 2 s svisle + 2 s karta
CROSSFADE = 0.5
EXPECTED = (SEG0_FRAMES + SEG1_FRAMES) / FPS - CROSSFADE + sc.END_CARD_SECONDS   # 6,0 s
NAME = "99-selftest"
BROKEN = "98-selftest-broken"
COLUMNS = ["no", "date", "weekday", "time_cet", "phase", "file", "seconds", "onscreen_hook", "end_card",
           "yt_title", "yt_description", "yt_tags", "tiktok_caption", "instagram_caption",
           "facebook_caption", "x_post", "x_reply"]


def town(draw: ImageDraw.ImageDraw, x0: int, y0: int, x1: int, y1: int, seed: int) -> None:
    """Řady domků s červenými střechami — ať snímek připomíná město."""
    step = 70
    for row, y in enumerate(range(y0, y1, step)):
        for col, x in enumerate(range(x0 + (row % 2) * 30, x1, step)):
            h = 26 + ((col * 7 + row * 13 + seed) % 5) * 9
            draw.rectangle((x, y + 40 - h, x + 44, y + 40), fill=(226, 218, 196))
            draw.polygon([(x - 4, y + 40 - h), (x + 22, y + 22 - h), (x + 48, y + 40 - h)], fill=(196, 86, 62))
            draw.rectangle((x + 16, y + 24, x + 28, y + 40), fill=(90, 70, 52))


def portrait_base() -> Image.Image:
    """Svislý záběr: obloha s jasnými mraky právě tam, kde je hák (zkouška čitelnosti)."""
    img = Image.new("RGB", (1080, 1920))
    d = ImageDraw.Draw(img)
    for y in range(1920):
        t = y / 1919
        d.line([(0, y), (1080, y)], fill=(round(150 + 90 * t), round(200 + 40 * t), 245))
    for cx, cy, r in [(300, 360, 150), (520, 330, 170), (760, 400, 140), (640, 470, 120)]:
        d.ellipse((cx - r, cy - r * 0.55, cx + r, cy + r * 0.55), fill=(252, 252, 250))
    d.rectangle((0, 1050, 1080, 1920), fill=(98, 150, 90))
    d.rectangle((0, 1380, 1080, 1440), fill=(120, 116, 108))
    town(d, 40, 1080, 1060, 1900, 3)
    return img


def landscape_base() -> Image.Image:
    """Krajinný záběr „ze hry" s horní lištou a spodní nabídkou."""
    img = Image.new("RGB", (1920, 1080), (92, 140, 88))
    d = ImageDraw.Draw(img)
    d.rectangle((0, 620, 1920, 1080), fill=(74, 122, 168))
    town(d, 30, 90, 1900, 600, 7)
    font = ImageFont.truetype(str(sc.FONT_BOLD), 30)
    d.rectangle((0, 0, 1920, 64), fill=(24, 28, 38))
    d.text((24, 14), "Population 1 520 000   Food +4 210/s   Wood 43.3M   Year 412", font=font, fill=(236, 228, 206))
    d.rectangle((560, 990, 1360, 1080), fill=(24, 28, 38))
    for i in range(8):
        d.rounded_rectangle((580 + i * 98, 1002, 660 + i * 98, 1068), radius=10, fill=(60, 68, 88))
    return img


def write_segment(folder: Path, base: Image.Image, frames: int, label: str) -> None:
    folder.mkdir(parents=True)
    font = ImageFont.truetype(str(sc.FONT_BOLD), 34)
    for i in range(frames):
        img = base.copy()
        d = ImageDraw.Draw(img)
        x = round((img.width - 160) * (0.5 + 0.5 * math.sin(i / frames * 2 * math.pi)))
        y = round(img.height * 0.62)
        d.rectangle((x, y, x + 120, y + 120), fill=(240, 190, 70), outline=(30, 30, 30), width=4)
        d.text((24, img.height - 60), f"{label} {i:03d}", font=font, fill=(255, 255, 255))
        img.save(folder / f"frame-{i:06d}.png", compress_level=1)


def make_fixture(work: Path) -> tuple[Path, Path, Path]:
    frames = work / "frames"
    short = frames / NAME
    write_segment(short / "seg-00", portrait_base(), SEG0_FRAMES, "full")
    write_segment(short / "seg-01", landscape_base(), SEG1_FRAMES, "card")
    (short / "manifest.json").write_text(json.dumps({
        "name": NAME, "width": 1080, "height": 1920, "fps": FPS, "music": "home", "crossfade": CROSSFADE,
        "segments": [{"dir": "seg-00", "frames": SEG0_FRAMES, "layout": "full"},
                     {"dir": "seg-01", "frames": SEG1_FRAMES, "layout": "card"}],
        "captions": [{"text": "Then it keeps growing on its own", "start": 2.4, "end": 3.4}],
        "loop": False}, indent=2), encoding="utf-8")

    broken = frames / BROKEN
    write_segment(broken / "seg-00", portrait_base(), 6, "broken")
    (broken / "seg-00" / "frame-000003.png").unlink()
    (broken / "manifest.json").write_text(json.dumps({
        "fps": FPS, "music": None, "segments": [{"dir": "seg-00", "frames": 6, "layout": "full"}]}),
        encoding="utf-8")

    plan = work / "plan.csv"
    with plan.open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=COLUMNS)
        writer.writeheader()
        writer.writerow({
            "no": "99", "date": "2026-12-31", "weekday": "Thu", "time_cet": "17:00", "phase": "test",
            "file": f"{NAME}.mp4", "seconds": "6", "onscreen_hook": "It started with one hut",
            "end_card": "Wishlist on Steam · Out December 18", "yt_title": "Self-test title",
            "yt_description": "Line one.\n\n#Shorts #CivDle", "yt_tags": "CivDle, test",
            "tiktok_caption": "TikTok caption", "instagram_caption": "Instagram caption",
            "facebook_caption": "Facebook caption", "x_post": "X post", "x_reply": "X reply"})
        writer.writerow({**{c: "" for c in COLUMNS}, "no": "98", "file": f"{BROKEN}.mp4"})
    return frames, plan, work / "out"


def run_composer(frames: Path, plan: Path, out: Path, only: str) -> subprocess.CompletedProcess:
    cmd = [sys.executable, str(COMPOSER), "--frames", str(frames), "--plan", str(plan),
           "--out", str(out), "--only", only, "--draft"]
    return subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--workdir", type=Path, help="where to build the fixture (default: a temp dir)")
    parser.add_argument("--keep", action="store_true", help="keep the work dir (inspection frames)")
    args = parser.parse_args()

    work = args.workdir or Path(tempfile.mkdtemp(prefix="civdle-shorts-selftest-"))
    if args.workdir:
        shutil.rmtree(work, ignore_errors=True)
        work.mkdir(parents=True)
    failures: list[str] = []

    def check(ok: bool, what: str) -> None:
        print(f"  {'ok  ' if ok else 'FAIL'} {what}")
        if not ok:
            failures.append(what)

    try:
        print(f"Fixture in {work}")
        frames, plan, out = make_fixture(work)

        print("Composing the valid short (draft) ...")
        run = run_composer(frames, plan, out, "99")
        print("\n".join("    | " + line for line in run.stdout.strip().splitlines()))
        check(run.returncode == 0, f"composer exit code 0 (got {run.returncode})")

        video = out / f"{NAME}.mp4"
        check(video.is_file(), "video exists")
        if video.is_file():
            ff = sc.FFmpeg.locate(None)
            info = ff.probe(video)
            v = next((s for s in info["streams"] if s["codec_type"] == "video"), {})
            a = next((s for s in info["streams"] if s["codec_type"] == "audio"), {})
            duration = float(info["format"]["duration"])
            check((v.get("width"), v.get("height")) == (1080, 1920), f"1080x1920 (got {v.get('width')}x{v.get('height')})")
            check(v.get("pix_fmt") == "yuv420p", f"yuv420p (got {v.get('pix_fmt')})")
            check(a.get("codec_name") == "aac" and a.get("sample_rate") == "48000" and a.get("channels") == 2,
                  f"audio AAC 48 kHz stereo (got {a.get('codec_name')} {a.get('sample_rate')} {a.get('channels')})")
            check(abs(duration - EXPECTED) <= 0.2, f"duration {duration:.2f} s ~ {EXPECTED:.2f} s")

            vol = subprocess.run([str(ff.exe), "-hide_banner", "-nostdin", "-i", str(video), "-map", "0:a",
                                  "-af", "volumedetect", "-f", "null", "-"],
                                 capture_output=True, text=True, encoding="utf-8", errors="replace").stderr
            mean = next((float(l.split(":")[1].split()[0]) for l in vol.splitlines() if "mean_volume" in l), -99.0)
            check(mean > -40, f"music is audible (mean volume {mean:.1f} dB)")

            inspect = work / "inspect"
            inspect.mkdir(exist_ok=True)
            for label, at in [("hook", 1.0), ("card-caption", 2.75), ("end-card", EXPECTED - 0.3)]:
                png = inspect / f"{label}.png"
                subprocess.run([str(ff.exe), "-hide_banner", "-loglevel", "error", "-y", "-ss", f"{at:.2f}",
                                "-i", str(video), "-frames:v", "1", str(png)], check=True)
                check(png.is_file(), f"inspection frame {png}")

        cover = out / f"{NAME}-cover.png"
        check(cover.is_file() and Image.open(cover).size == (1080, 1920), "cover PNG 1080x1920")
        pack = out / f"{NAME}.txt"
        text = pack.read_text(encoding="utf-8") if pack.is_file() else ""
        check("Self-test title" in text and "X reply" in text and "17:00 CET" in text, "copy pack .txt")
        check(not (out / "_tmp").exists(), "temp folder cleaned up")

        print("Composing the broken short (must fail) ...")
        bad = run_composer(frames, plan, out, "98")
        check(bad.returncode != 0, f"broken short -> non-zero exit (got {bad.returncode})")
        check("frame" in bad.stdout and "missing" in bad.stdout, "broken short -> clear message about frames")
        check(not (out / f"{BROKEN}.mp4").exists(), "no output for the broken short")
    finally:
        if args.keep or args.workdir or failures:
            print(f"Work dir kept: {work}")
        else:
            shutil.rmtree(work, ignore_errors=True)

    print("SELFTEST " + ("PASSED" if not failures else f"FAILED ({len(failures)})"))
    return 0 if not failures else 1


if __name__ == "__main__":
    sys.exit(main())
