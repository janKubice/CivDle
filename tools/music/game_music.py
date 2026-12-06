#!/usr/bin/env python3
"""Hudba do hry CivDle - klidné skladby pro menu, galaxii a každý svět.

    python tools/music/game_music.py [id ...]       (bez argumentů všechny)

Výstup: data/music/<id>.ogg (Vorbis přes ffmpeg) - hra je bere podle
data/music.json. Stejně jako hudba k traileru (tools/promo/music.py) je
všechno syntetizované od nuly v numpy: tóny jsou součty harmonických
s obálkou, dozvuk je konvoluce se syntetickou odezvou místnosti. Žádné
samply ani cizí nahrávky, takže skladby jsou naše a smí do hry i na Steam.

Každá skladba je pevná (seed), ~3 minuty: úvod jen s plochou, dvě části
s arpeggiem, basou a melodií, klidný konec. Hra mezi opakováními nechá
chvíli ticho, proto skladby nemusí navazovat bez švu.

Nálada světů je z návrhu (docs/svety-design.md): Duna loutna a bubínek,
Mráz zvonkohra a hluboký sbor, Souostroví marimba, Výheň hluboké žestě
a bicí, Nebesa smyčce a harfa, Xeno syntetické plochy a zvonky.
"""
from __future__ import annotations

import subprocess
import sys
import wave
from dataclasses import dataclass, field
from pathlib import Path

import numpy as np

SR = 44100
ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "data" / "music"
FFMPEG_CANDIDATES = [
    Path("C:/ffmpeg/ffmpeg-9.1-essentials_build/bin/ffmpeg.exe"),
    Path("ffmpeg"),
]

NOTE = {"C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4, "F": 5, "F#": 6, "Gb": 6,
        "G": 7, "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11}


def hz(midi: float) -> float:
    return 440.0 * 2.0 ** ((midi - 69.0) / 12.0)


def chord_notes(name: str, octave: int = 4) -> list[int]:
    """Akord ze jména (C, Am, Fmaj7, Dsus2, Bm7, G/B se nepoužívá) jako MIDI tóny od kořene."""
    root = name[0] + (name[1] if len(name) > 1 and name[1] in "#b" else "")
    kind = name[len(root):]
    base = 12 * (octave + 1) + NOTE[root]
    shapes = {
        "": [0, 4, 7], "m": [0, 3, 7], "maj7": [0, 4, 7, 11], "m7": [0, 3, 7, 10], "7": [0, 4, 7, 10],
        "sus2": [0, 2, 7], "sus4": [0, 5, 7], "add9": [0, 4, 7, 14], "madd9": [0, 3, 7, 14], "6": [0, 4, 7, 9],
    }
    return [base + step for step in shapes[kind]]


# ----- nástroje -----------------------------------------------------------

class Bus:
    """Stereo stopa, do které se přičítají tóny."""

    def __init__(self, seconds: float):
        self.data = np.zeros((int(seconds * SR) + SR, 2), dtype=np.float64)

    def add(self, start: float, mono: np.ndarray, gain: float, pan: float = 0.0) -> None:
        i = int(start * SR)
        if i >= len(self.data):
            return
        mono = mono[: len(self.data) - i]
        left = gain * np.cos((pan + 1) * np.pi / 4)
        right = gain * np.sin((pan + 1) * np.pi / 4)
        self.data[i:i + len(mono), 0] += mono * left
        self.data[i:i + len(mono), 1] += mono * right


def envelope(n: int, attack: float, release: float) -> np.ndarray:
    env = np.ones(n)
    a = max(1, min(n // 2, int(attack * SR)))
    r = max(1, min(n - a, int(release * SR)))
    env[:a] = 0.5 - 0.5 * np.cos(np.linspace(0, np.pi, a))
    env[n - r:] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, r))
    return env


def additive(freq: float, seconds: float, partials, decay=None, vibrato: float = 0.0, detune: float = 0.0,
             rng: np.random.Generator | None = None) -> np.ndarray:
    """Součet částečných tónů (poměr, hlasitost[, vlastní útlum]) - nad 16 kHz nic."""
    n = int(seconds * SR)
    t = np.arange(n) / SR
    phase_mod = 0.0
    if vibrato > 0:
        phase_mod = vibrato * np.sin(2 * np.pi * 5.0 * t + (rng.random() * 6.28 if rng is not None else 0))
    out = np.zeros(n)
    for p in partials:
        ratio, amp = p[0], p[1]
        f = freq * ratio * (2 ** (detune / 1200))
        if f > 16000:
            continue
        tone = amp * np.sin(2 * np.pi * f * t + phase_mod * ratio)
        if len(p) > 2:
            tone *= np.exp(-t * p[2])
        elif decay is not None:
            tone *= np.exp(-t * decay * (1 + 0.6 * (ratio - 1)))
        out += tone
    return out


def piano(bus: Bus, midi: int, start: float, gain: float, pan: float = 0.0, length: float = 3.5) -> None:
    f = hz(midi)
    partials = [(1, 1.0), (2, 0.45), (3, 0.22), (4, 0.12), (5, 0.06), (6, 0.03)]
    tone = additive(f, length, partials, decay=1.1 + f / 900)
    tone *= envelope(len(tone), 0.004, 0.6)
    bus.add(start, tone, gain, pan)


def celesta(bus: Bus, midi: int, start: float, gain: float, pan: float = 0.0) -> None:
    f = hz(midi)
    tone = additive(f, 3.0, [(1, 1.0, 1.4), (2.0, 0.25, 3.0), (2.76, 0.18, 4.5), (5.4, 0.07, 8.0)])
    tone *= envelope(len(tone), 0.002, 0.8)
    bus.add(start, tone, gain, pan)


def bell(bus: Bus, midi: int, start: float, gain: float, pan: float = 0.0) -> None:
    f = hz(midi)
    tone = additive(f, 5.0, [(1, 1.0, 0.7), (2.0, 0.5, 1.2), (2.76, 0.35, 1.6), (5.4, 0.18, 2.6), (8.9, 0.08, 4.0)])
    tone *= envelope(len(tone), 0.002, 1.5)
    bus.add(start, tone, gain, pan)


def marimba(bus: Bus, midi: int, start: float, gain: float, pan: float = 0.0) -> None:
    f = hz(midi)
    tone = additive(f, 1.4, [(1, 1.0, 3.2), (4.0, 0.22, 14.0), (9.9, 0.05, 30.0)])
    tone *= envelope(len(tone), 0.002, 0.25)
    bus.add(start, tone, gain, pan)


def pluck(bus: Bus, midi: int, start: float, gain: float, pan: float = 0.0, bright: float = 1.0,
          length: float = 2.2) -> None:
    """Drnknutí - kytara, loutna, harfa: jasný začátek, vyšší harmonické rychle tmavnou."""
    f = hz(midi)
    partials = [(k, (0.9 ** k) * (1.0 if k == 1 else 0.55 * bright), 1.6 + 1.2 * k) for k in range(1, 9)]
    tone = additive(f, length, partials)
    tone *= envelope(len(tone), 0.003, 0.4)
    bus.add(start, tone, gain, pan)


def oud(bus: Bus, midi: int, start: float, gain: float, pan: float = 0.0) -> None:
    """Loutna (Duna): nosovější drnknutí - sudé harmonické silnější."""
    f = hz(midi)
    partials = [(1, 0.8, 2.6), (2, 0.7, 3.4), (3, 0.35, 4.6), (4, 0.4, 5.5), (5, 0.15, 7.0), (6, 0.18, 8.0)]
    tone = additive(f, 1.8, partials)
    tone *= envelope(len(tone), 0.003, 0.35)
    bus.add(start, tone, gain, pan)


def flute(bus: Bus, midi: int, start: float, seconds: float, gain: float, pan: float = 0.0,
          rng: np.random.Generator | None = None) -> None:
    f = hz(midi)
    tone = additive(f, seconds, [(1, 1.0), (2, 0.18), (3, 0.06)], vibrato=0.0035 * 2 * np.pi, rng=rng)
    breath = np.convolve(np.random.default_rng(midi).standard_normal(len(tone)), np.ones(24) / 24, "same") * 0.025
    tone = (tone + breath) * envelope(len(tone), 0.09, min(0.35, seconds * 0.4))
    bus.add(start, tone, gain, pan)


def pad(bus: Bus, notes: list[int], start: float, seconds: float, gain: float, bright: float = 0.6,
        attack: float = 1.2) -> None:
    """Plocha: tři rozladěné tlumené „pily" na tón, pomalý náběh."""
    for i, midi in enumerate(notes):
        f = hz(midi)
        count = max(2, int(6 * bright))
        partials = [(k, (1.0 / k) * (bright ** (k - 1))) for k in range(1, count + 1)]
        for j, cents in enumerate((-7, 0, 7)):
            tone = additive(f, seconds, partials, detune=cents)
            tone *= envelope(len(tone), attack, min(1.5, seconds * 0.4))
            bus.add(start, tone, gain / (len(notes) * 3), pan=(j - 1) * 0.5 * (1 if i % 2 else -1))


def choir(bus: Bus, notes: list[int], start: float, seconds: float, gain: float) -> None:
    """Sbor „á": dva formanty, pomalé vibrato."""
    for i, midi in enumerate(notes):
        f = hz(midi)
        partials = []
        for k in range(1, 30):
            fk = f * k
            if fk > 5000:
                break
            w = np.exp(-((fk - 700) / 260) ** 2) + 0.6 * np.exp(-((fk - 1150) / 300) ** 2) + 0.25 / k
            partials.append((k, w))
        tone = additive(f, seconds, partials, vibrato=0.004 * 2 * np.pi, detune=(i - 1) * 4)
        tone *= envelope(len(tone), 1.4, min(1.6, seconds * 0.4))
        bus.add(start, tone, gain / len(notes), pan=(i - 1.5) * 0.3)


def strings(bus: Bus, notes: list[int], start: float, seconds: float, gain: float) -> None:
    for i, midi in enumerate(notes):
        f = hz(midi)
        partials = [(k, 1.0 / k ** 1.3) for k in range(1, 12)]
        tone = additive(f, seconds, partials, vibrato=0.003 * 2 * np.pi, detune=(i % 3 - 1) * 5)
        tone *= envelope(len(tone), 1.6, min(1.8, seconds * 0.45))
        bus.add(start, tone, gain / len(notes), pan=(i - 1.5) * 0.35)


def brass(bus: Bus, notes: list[int], start: float, seconds: float, gain: float) -> None:
    """Hluboké žestě (Výheň): tmavá pila s pomalým náběhem."""
    for i, midi in enumerate(notes):
        f = hz(midi)
        partials = [(k, (1.0 / k) * 0.75 ** (k - 1)) for k in range(1, 9)]
        tone = additive(f, seconds, partials, vibrato=0.002 * 2 * np.pi)
        tone *= envelope(len(tone), 0.9, min(1.2, seconds * 0.4))
        bus.add(start, tone, gain / len(notes), pan=(i - 1) * 0.3)


def bass(bus: Bus, midi: int, start: float, seconds: float, gain: float) -> None:
    f = hz(midi)
    tone = additive(f, seconds, [(1, 1.0), (2, 0.3), (3, 0.08)])
    tone *= envelope(len(tone), 0.03, min(0.8, seconds * 0.5)) * np.exp(-np.arange(len(tone)) / SR * 0.35)
    bus.add(start, tone, gain)


def soft_drum(bus: Bus, start: float, gain: float, pitch: float = 1.0, pan: float = 0.0) -> None:
    """Měkký bubínek: tón s klesající výškou a krátký tlumený šum."""
    n = int(0.6 * SR)
    t = np.arange(n) / SR
    f = 95 * pitch * (1 + 0.6 * np.exp(-t * 25))
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 9)
    hit = np.random.default_rng(int(start * 1000)).standard_normal(n) * np.exp(-t * 60)
    hit = np.convolve(hit, np.ones(12) / 12, "same")
    bus.add(start, body + 0.25 * hit, gain, pan)


def shaker(bus: Bus, start: float, gain: float, pan: float = 0.0) -> None:
    n = int(0.12 * SR)
    t = np.arange(n) / SR
    noise = np.random.default_rng(int(start * 997)).standard_normal(n)
    noise = noise - np.convolve(noise, np.ones(6) / 6, "same")  # jen výšky
    bus.add(start, noise * np.exp(-t * 45) * envelope(n, 0.01, 0.05), gain, pan)


# ----- dozvuk a mastering -------------------------------------------------

def reverb_ir(seconds: float, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    n = int(seconds * SR)
    t = np.arange(n) / SR
    ir = rng.standard_normal((n, 2)) * np.exp(-t * (6.9 / seconds))[:, None]
    # tmavší dozvuk: vyhlazení (dolní propust) roste s časem
    for c in range(2):
        ir[:, c] = np.convolve(ir[:, c], np.ones(8) / 8, "same")
    ir[: int(0.012 * SR)] = 0  # předzpoždění
    return ir / np.sqrt(np.sum(ir ** 2, axis=0, keepdims=True))


def convolve(signal: np.ndarray, ir: np.ndarray) -> np.ndarray:
    """Overlap-add přes FFT po blocích (dlouhé skladby se nevejdou do jedné FFT)."""
    block = 1 << 17
    m = len(ir)
    size = 1 << int(np.ceil(np.log2(block + m - 1)))
    out = np.zeros((len(signal) + m, 2))
    for c in range(2):
        H = np.fft.rfft(ir[:, c], size)
        for i in range(0, len(signal), block):
            seg = signal[i:i + block, c]
            y = np.fft.irfft(np.fft.rfft(seg, size) * H, size)[: len(seg) + m - 1]
            out[i:i + len(y), c] += y
    return out[: len(signal)]


def _highpass(x: np.ndarray, alpha: float) -> np.ndarray:
    """Jednopólová horní propust y[n] = a*(y[n-1] + x[n] - x[n-1]) - vektorově přes kumulativní součet."""
    # Po blocích s přenosem stavu: a^-k v jednom kuse přes celou skladbu by přeteklo.
    out = np.empty_like(x)
    dx = np.diff(x, prepend=0.0)
    block = 4096
    powers = alpha ** np.arange(1, block + 1)
    state = 0.0
    for i in range(0, len(x), block):
        seg = dx[i:i + block]
        m = len(seg)
        p = powers[:m]
        # y_j = a^(j+1)*state + sum_{k<=j} a^(j-k+1) * seg_k
        acc = np.cumsum(seg / p) * p
        y = acc + p * state
        out[i:i + m] = y
        state = y[-1]
    return out


def master(dry: np.ndarray, wet_gain: float, ir_seconds: float, seed: int) -> np.ndarray:
    wet = convolve(dry, reverb_ir(ir_seconds, seed))
    mix = dry + wet * wet_gain
    # jemná dolní propust (měkký zvuk, žádné syčení) a horní propust pod 35 Hz (bez dunění)
    alpha = 1.0 / (1.0 + 2 * np.pi * 35.0 / SR)
    for c in range(2):
        x = np.convolve(mix[:, c], np.array([0.25, 0.5, 0.25]), "same")
        mix[:, c] = _highpass(x, alpha)
    # hlasitost: RMS -22 dBFS (hudba na pozadí), špičky měkce pod -1 dBFS
    rms = np.sqrt(np.mean(mix ** 2))
    mix *= (10 ** (-22 / 20)) / max(rms, 1e-9)
    mix = np.tanh(mix * 1.1) / np.tanh(1.1)
    peak = np.max(np.abs(mix))
    if peak > 0.89:
        mix *= 0.89 / peak
    return mix


# ----- skladba ------------------------------------------------------------

@dataclass
class Piece:
    """Předpis skladby: tónina, tempo, akordy (po dvou taktech) a nástroje vrstev."""
    id: str
    bpm: float
    progression: list[str]
    scale: list[int]          # půltóny stupnice od kořene tóniny
    tonic: int                # MIDI kořen tóniny (pro melodii)
    arp: str                  # piano | pluck | marimba | celesta | oud | harp
    lead: str                 # flute | piano | celesta | bell | strings | none
    bed: str                  # pad | choir | strings | brass
    drums: str = "none"       # none | frame | shaker | low
    sparkle: bool = False     # občasné vysoké zvony
    arp_pattern: list[int] = field(default_factory=lambda: [0, 1, 2, 1, 3, 2, 1, 2])
    reverb: float = 3.2
    wet: float = 0.45
    seed: int = 1
    bars_per_chord: int = 2
    cycles: int = 6           # kolikrát se projde progrese (bez úvodu a konce)


PIECES = {
    "menu": Piece("menu", 72, ["C", "G", "Am", "F"], [0, 2, 4, 5, 7, 9, 11], 72, "piano", "piano", "pad", seed=11),
    "home": Piece("home", 76, ["G", "Em", "C", "D"], [0, 2, 4, 7, 9], 67, "pluck", "flute", "pad", seed=12,
                  arp_pattern=[0, 2, 1, 2, 3, 2, 1, 2]),
    "galaxy": Piece("galaxy", 58, ["Dmaj7", "Esus2", "Bm7", "Gmaj7"], [0, 2, 4, 6, 7, 9, 11], 74, "celesta", "bell",
                    "choir", sparkle=True, reverb=4.5, wet=0.6, seed=13, arp_pattern=[0, 2, 3, 2, 1, 2, 3, 1]),
    "dune": Piece("dune", 80, ["Dm", "C", "Bb", "C"], [0, 2, 3, 5, 7, 9, 10], 62, "oud", "flute", "pad", drums="frame",
                  seed=14, reverb=2.6, wet=0.35, arp_pattern=[0, 1, 2, 1, 0, 2, 1, 3]),
    "frost": Piece("frost", 64, ["Em", "C", "G", "D"], [0, 2, 3, 5, 7, 8, 10], 76, "celesta", "bell", "choir",
                   reverb=4.2, wet=0.55, seed=15, arp_pattern=[0, 2, 1, 3, 2, 1, 2, 3]),
    "archipelago": Piece("archipelago", 88, ["F", "Dm", "Bb", "C"], [0, 2, 4, 7, 9], 72, "marimba", "flute", "pad",
                         drums="shaker", seed=16, reverb=2.4, wet=0.32, arp_pattern=[0, 1, 2, 3, 2, 1, 2, 1]),
    "forge": Piece("forge", 66, ["Dm", "Bb", "Gm", "A"], [0, 2, 3, 5, 7, 8, 10], 62, "piano", "strings", "brass",
                   drums="low", seed=17, reverb=3.4, wet=0.42, arp_pattern=[0, 2, 1, 2, 0, 2, 1, 3]),
    "gas_giant": Piece("gas_giant", 58, ["A", "Bm", "F#m", "E"], [0, 2, 4, 6, 7, 9, 11], 69, "harp", "strings",
                       "strings", reverb=4.4, wet=0.55, seed=18, arp_pattern=[0, 1, 2, 3, 2, 3, 1, 2]),
    "xeno": Piece("xeno", 62, ["Cmaj7", "Dsus2", "Am7", "Em7"], [0, 2, 4, 6, 7, 9, 11], 72, "celesta", "bell", "pad",
                  sparkle=True, reverb=4.8, wet=0.62, seed=19, arp_pattern=[0, 3, 1, 2, 3, 1, 2, 0]),
}


def instrument_arp(kind: str, bus: Bus, midi: int, start: float, gain: float, pan: float) -> None:
    if kind == "piano":
        piano(bus, midi, start, gain, pan)
    elif kind == "pluck":
        pluck(bus, midi, start, gain, pan)
    elif kind == "harp":
        pluck(bus, midi, start, gain * 0.9, pan, bright=0.6, length=3.2)
    elif kind == "marimba":
        marimba(bus, midi, start, gain, pan)
    elif kind == "celesta":
        celesta(bus, midi, start, gain, pan)
    elif kind == "oud":
        oud(bus, midi, start, gain, pan)


def melody(piece: Piece, rng: np.random.Generator, chord: list[int], bars: int) -> list[tuple[float, float, int]]:
    """Fráze na dva takty: (doba, délka v dobách, MIDI). Silné doby na tónech akordu."""
    scale_notes = sorted({piece.tonic - 12 + octave * 12 + s for octave in range(3) for s in piece.scale})
    chord_pcs = {n % 12 for n in chord}
    rhythms = [
        [(0, 2), (2, 1), (3, 1), (4, 3), (7, 1)],
        [(0, 1.5), (1.5, 0.5), (2, 2), (4, 2), (6, 2)],
        [(0, 3), (3, 1), (4, 4)],
        [(1, 1), (2, 1), (3, 1), (4, 4)],
    ]
    rhythm = rhythms[rng.integers(len(rhythms))]
    notes = []
    current = min(scale_notes, key=lambda n: abs(n - piece.tonic))
    for beat, length in rhythm:
        if beat >= bars * 4:
            break
        strong = beat % 2 == 0
        candidates = [n for n in scale_notes if abs(n - current) <= 5 and piece.tonic - 5 <= n <= piece.tonic + 12]
        if strong:
            on_chord = [n for n in candidates if n % 12 in chord_pcs]
            candidates = on_chord or candidates
        current = candidates[rng.integers(len(candidates))]
        notes.append((beat, length, current))
    return notes


def compose(piece: Piece) -> np.ndarray:
    rng = np.random.default_rng(piece.seed)
    beat = 60.0 / piece.bpm
    bar = 4 * beat
    chord_seconds = piece.bars_per_chord * bar
    intro_chords = 2
    body_chords = len(piece.progression) * piece.cycles
    outro_chords = 2
    total_chords = intro_chords + body_chords + outro_chords
    length = total_chords * chord_seconds + 6.0
    bus = Bus(length)
    progression = piece.progression

    for index in range(total_chords):
        name = progression[index % len(progression)]
        start = index * chord_seconds
        in_body = intro_chords <= index < intro_chords + body_chords
        cycle = (index - intro_chords) // len(progression) if in_body else -1
        outro = index >= intro_chords + body_chords
        last = index == total_chords - 1
        notes = chord_notes(name, 4 if piece.bed != "brass" else 3)
        bed_seconds = chord_seconds + (4.0 if last else 0.8)
        bed_gain = 0.32 if not outro else 0.26

        if piece.bed == "pad":
            pad(bus, notes, start, bed_seconds, bed_gain)
        elif piece.bed == "choir":
            choir(bus, [n - 12 for n in notes[:3]] + [notes[0]], start, bed_seconds, bed_gain * 0.9)
        elif piece.bed == "strings":
            strings(bus, notes, start, bed_seconds, bed_gain * 0.85)
        elif piece.bed == "brass":
            brass(bus, notes, start, bed_seconds, bed_gain * 0.8)

        # basa: kořen akordu, dvě dlouhé noty na akord (ne v úvodu)
        if index >= 1 and not last:
            root = chord_notes(name, 2)[0]
            for k in range(piece.bars_per_chord):
                bass(bus, root, start + k * bar, bar * 0.95, 0.12)
        elif last:
            bass(bus, chord_notes(name, 2)[0], start, chord_seconds + 3, 0.11)

        # arpeggio: od druhého akordu úvodu, v konci řídne
        if index >= 1:
            arp_notes = chord_notes(name, 4)
            if len(arp_notes) == 3:
                arp_notes = arp_notes + [arp_notes[0] + 12]
            steps = piece.bars_per_chord * 8
            for s in range(steps):
                if outro and s % 2 == 1:
                    continue
                if last and s >= 8:
                    break
                if index == 1 and s < steps // 2:
                    continue
                pattern_index = piece.arp_pattern[s % len(piece.arp_pattern)]
                midi = arp_notes[pattern_index % len(arp_notes)]
                gain = 0.16 if s % 2 == 0 else 0.11
                humanize = rng.normal(0, 0.006)
                instrument_arp(piece.arp, bus, midi, start + s * beat / 2 + humanize, gain, pan=-0.25 + 0.5 * ((s * 3) % 4) / 3)

        # melodie: v těle skladby, v každém druhém průchodu progrese (dýchá)
        if in_body and cycle % 2 == 1 and piece.lead != "none":
            phrase = melody(piece, rng, notes, piece.bars_per_chord)
            for b, dur, midi in phrase:
                t0 = start + b * beat
                if piece.lead == "flute":
                    flute(bus, midi, t0, dur * beat * 0.95, 0.14, pan=0.1, rng=rng)
                elif piece.lead == "piano":
                    piano(bus, midi + 12, t0, 0.17, pan=0.15)
                elif piece.lead == "celesta":
                    celesta(bus, midi + 12, t0, 0.16, pan=0.15)
                elif piece.lead == "bell":
                    bell(bus, midi + 12, t0, 0.12, pan=0.2)
                elif piece.lead == "strings":
                    strings(bus, [midi], t0, dur * beat + 0.6, 0.16)

        # bicí
        if in_body and piece.drums != "none":
            for k in range(piece.bars_per_chord):
                bar_start = start + k * bar
                if piece.drums == "frame":
                    soft_drum(bus, bar_start, 0.16, 1.0, -0.2)
                    soft_drum(bus, bar_start + 1.5 * beat, 0.08, 1.4, 0.2)
                    soft_drum(bus, bar_start + 2 * beat, 0.11, 1.15, -0.1)
                    soft_drum(bus, bar_start + 3.5 * beat, 0.06, 1.5, 0.25)
                elif piece.drums == "shaker":
                    for e in range(8):
                        shaker(bus, bar_start + e * beat / 2, 0.035 if e % 2 else 0.05, pan=0.3)
                elif piece.drums == "low":
                    soft_drum(bus, bar_start, 0.2, 0.7)
                    if k % 2 == 1:
                        soft_drum(bus, bar_start + 2.5 * beat, 0.1, 0.75, 0.15)

        # třpyt: občas vysoký zvon
        if piece.sparkle and index >= 2 and rng.random() < 0.55:
            top = chord_notes(name, 6)
            bell(bus, top[rng.integers(len(top))], start + rng.integers(8) * beat / 2, 0.05, pan=rng.uniform(-0.6, 0.6))

    mix = master(bus.data, piece.wet, piece.reverb, piece.seed)
    # celkový nájezd a doznění bez lupnutí
    n = len(mix)
    mix *= envelope(n, 2.5, 6.0)[:, None]
    return mix


def write_ogg(mix: np.ndarray, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    wav = path.with_suffix(".wav")
    pcm = (np.clip(mix, -1, 1) * 32767).astype("<i2")
    with wave.open(str(wav), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    ffmpeg = next((str(c) for c in FFMPEG_CANDIDATES if c.exists()), "ffmpeg")
    subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", str(wav), "-c:a", "libvorbis", "-q:a", "2.5", str(path)],
                   check=True)
    wav.unlink()


def main(argv: list[str]) -> int:
    ids = argv or list(PIECES)
    for piece_id in ids:
        piece = PIECES[piece_id]
        mix = compose(piece)
        target = OUT / f"{piece_id}.ogg"
        write_ogg(mix, target)
        print(f"{piece_id}: {len(mix) / SR:.0f} s -> {target.relative_to(ROOT)} ({target.stat().st_size // 1024} kB)")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
