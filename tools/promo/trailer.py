#!/usr/bin/env python3
"""Střih traileru CivDle: filmové záběry ze hry + vlastní hudba → MP4.

    tools/promo/cinematic.ps1 [-Preview]                            (záběry, viz CinematicRun)
    python tools/promo/music.py                                       (hudba)
    python tools/promo/trailer.py [--nahled]                          (střih)

Výstup: promo/video/civdle-trailer.mp4 (1080p60, H.264 + AAC), s --nahled
promo/video/civdle-trailer-nahled.mp4 z polovičních záběrů (30 fps).

Střih je v taktech hudby (100 BPM, takt 2,4 s): každý záběr začíná na první
době taktu, střihy jsou ostré, úvod se roztmí z černé, přes poslední tři
takty finále vyjede logo a obraz se nakonec zatmí. Délky záběrů musí sedět
s CinematicShots.Trailer (src/CivDle.Logic/Capture/CinematicShots.cs) —
skript to při startu ověří podle počtu snímků.
"""
from __future__ import annotations

import shutil
import subprocess
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))

BAR = 2.4                     # 100 BPM, 4/4
FFMPEG_FALLBACK = r"C:\ffmpeg\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe"

# (záběr, takty) v pořadí střihu — stejně jako CinematicShots.Trailer.
CUT = [
    ("01-usvit", 4), ("02-poledne", 2), ("03-pristav", 2), ("04-svetla", 4), ("05-metropole", 3),
    ("06-duna", 2), ("07-mraz", 2), ("08-souostrovi", 2), ("09-vyhen", 2), ("10-nebesa", 2), ("11-xeno", 2),
    ("12-finale", 9),
]
LOGO_BARS = 3                 # logo přes poslední takty finále
HOLD = 2.2                    # po posledním taktu: zastavený obraz s logem, než doběhne dozvuk
FADE_IN = 1.6
FADE_OUT = 1.8


def ffmpeg() -> str:
    return shutil.which("ffmpeg") or FFMPEG_FALLBACK


def logo(width: int, path: Path) -> Path:
    """Značka hry (civdle_logo.lockup) jako PNG s průhledností."""
    import civdle_logo

    if not Path(civdle_logo.WORDMARK_FONT).exists():
        # Na Windows není DejaVu; herní písmo má stejný charakter (široký tučný řez).
        civdle_logo.WORDMARK_FONT = str(ROOT / "unity" / "Assets" / "CivDle" / "UI" / "Fonts" / "NotoSans-Bold.ttf")
    mark = civdle_logo.lockup(width)
    path.parent.mkdir(parents=True, exist_ok=True)
    mark.save(path)
    return path


def main(argv: list[str]) -> int:
    preview = "--nahled" in argv
    fps = 30 if preview else 60
    width, height = (960, 540) if preview else (1920, 1080)
    frames_root = ROOT / "promo" / "raw" / ("trailer-nahled" if preview else "trailer")
    music = ROOT / "promo" / "video" / "civdle-trailer-music.wav"
    out = ROOT / "promo" / "video" / ("civdle-trailer-nahled.mp4" if preview else "civdle-trailer.mp4")
    tmp = ROOT / "promo" / "raw" / "tmp"
    if not music.exists():
        print(f"Chybí hudba {music} — spusť tools/promo/music.py.")
        return 1

    inputs: list[str] = []
    chains: list[str] = []
    for i, (name, bars) in enumerate(CUT):
        folder = frames_root / name
        frames = len(list(folder.glob("frame-*.png")))
        need = round(bars * BAR * fps)
        if frames < need:
            print(f"{name}: {frames} snímků, střih potřebuje {need} — natoč záběry znovu (--cinematic).")
            return 1
        with Image.open(next(folder.glob("frame-*.png"))) as first:
            if first.size != (width, height):
                print(f"{name}: snímky mají {first.size}, čekám {(width, height)} (náhled vs. plná verze?).")
                return 1
        inputs += ["-framerate", str(fps), "-i", str(folder / "frame-%06d.png")]
        chains.append(f"[{i}:v]trim=end_frame={need},setpts=PTS-STARTPTS,format=yuv420p[s{i}]")

    total = sum(bars for _, bars in CUT) * BAR
    logo_start = total - LOGO_BARS * BAR
    length = total + HOLD
    mark = logo(int(width * 0.42), tmp / f"trailer-logo-{width}.png")
    n = len(CUT)
    inputs += ["-loop", "1", "-framerate", str(fps), "-i", str(mark), "-i", str(music)]

    concat = "".join(f"[s{i}]" for i in range(n)) + f"concat=n={n}:v=1:a=0[cut]"
    graph = ";".join(chains + [
        concat,
        # Zastavený poslední snímek, než doběhne dozvuk závěrečného akordu.
        f"[cut]tpad=stop_mode=clone:stop_duration={HOLD},fade=t=in:st=0:d={FADE_IN}[base]",
        # Pod logem město ztmavne (černá vrstva s náběhem průhlednosti).
        f"color=c=black:s={width}x{height}:r={fps}:d={length},format=rgba,colorchannelmixer=aa=0.55,"
        f"fade=t=in:st={logo_start:.3f}:d=1.4:alpha=1[shade]",
        f"[base][shade]overlay=0:0:shortest=1[dark]",
        f"[{n}:v]format=rgba,trim=duration={length},fade=t=in:st={logo_start + 0.5:.3f}:d=1.2:alpha=1[mark]",
        f"[dark][mark]overlay=(W-w)/2:(H-h)/2:shortest=1,fade=t=out:st={length - FADE_OUT:.3f}:d={FADE_OUT},format=yuv420p[v]",
        f"[{n + 1}:a]atrim=duration={length},afade=t=out:st={length - FADE_OUT:.3f}:d={FADE_OUT}[a]",
    ])
    out.parent.mkdir(parents=True, exist_ok=True)
    command = [ffmpeg(), "-y", "-hide_banner", "-loglevel", "error", *inputs, "-filter_complex", graph,
               "-map", "[v]", "-map", "[a]", "-r", str(fps), "-c:v", "libx264", "-preset", "slow", "-crf", "17",
               "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "320k", "-movflags", "+faststart", "-t", f"{length:.3f}", str(out)]
    print(f"stříhám {n} záběrů, {length:.1f} s → {out}")
    subprocess.run(command, check=True)
    print("hotovo")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
