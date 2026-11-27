#!/usr/bin/env python3
"""Hudba k traileru CivDle — vlastní skladba, syntetizovaná od nuly (numpy).

    python tools/promo/music.py [výstup.wav]     (výchozí promo/video/civdle-trailer-music.wav)

Žádné samply ani cizí nahrávky: každý tón je součet harmonických s obálkou,
dozvuk je konvoluce se syntetickou odezvou místnosti. Skladba je tedy naše
a dá se použít kdekoli (Steam, YouTube) bez licence.

Stavba (100 BPM, takt 2,4 s, 36 taktů) sedí na střih traileru
(src/CivDle.Logic/Capture/CinematicShots.cs):

    1–4    úsvit          klavír a plochy, klid
    5–8    poledne, přístav  přidá se pulz a basa
    9–12   světla (časosběr)  smyčce rostou, buben, náběh do zlomu
    13–15  metropole      úder, plná harmonie, půlený rytmus
    16–27  šest světů     hnací bicí, ostinato, hlavní téma (lesní roh)
    28–33  finále         téma se sborem, nejvyšší bod, náběh
    34–36  logo           závěrečný akord a dozvuk

Harmonie: D dur / h moll, smyčka I–V–vi–IV (D A Hm G), finále končí
dominantou A a rozřešením do D pod logem.
"""
from __future__ import annotations

import math
import sys
import wave
from pathlib import Path

import numpy as np

SR = 44100
BPM = 100.0
BEAT = 60.0 / BPM
BAR = 4 * BEAT
BARS = 36
TAIL = 4.5
LENGTH = BARS * BAR + TAIL
N = int(LENGTH * SR)
RNG = np.random.default_rng(20261127)

ROOT = Path(__file__).resolve().parents[2]

# Akordy po taktech (1. takt = index 0).
D, A, Bm, G, Em = "D", "A", "Bm", "G", "Em"
CHORDS = (
    [D, A, Bm, G] * 2            # 1–8
    + [Bm, G, D, A]              # 9–12 náběh, končí dominantou
    + [D, A, Bm]                 # 13–15 úder
    + [G, D, A, Bm] * 3          # 16–27 světy
    + [G, A, Bm, G, Em, A]       # 28–33 finále
    + [D, D, D]                  # 34–36 logo
)
assert len(CHORDS) == BARS

# Hlasy akordů (MIDI) — plochy a smyčce ve středu, basa dole.
VOICING = {
    D: [57, 62, 66, 69], A: [57, 61, 64, 69], Bm: [59, 62, 66, 71], G: [55, 59, 62, 67], Em: [55, 59, 64, 67],
}
BASS = {D: 38, A: 33, Bm: 35, G: 31, Em: 40}
ARP = {  # tóny arpeggia klavíru (dva oktávy)
    D: [62, 66, 69, 74, 78, 74, 69, 66], A: [61, 64, 69, 73, 76, 73, 69, 64], Bm: [62, 66, 71, 74, 78, 74, 71, 66],
    G: [62, 67, 71, 74, 79, 74, 71, 67], Em: [64, 67, 71, 76, 79, 76, 71, 67],
}

# Téma (lesní roh): (takt od začátku úseku, doba, délka v dobách, MIDI).
THEME = [
    (0, 0, 2, 74), (0, 2, 1, 71), (0, 3, 1, 69),
    (1, 0, 3, 69), (1, 3, 1, 66),
    (2, 0, 2, 64), (2, 2, 1, 66), (2, 3, 1, 69),
    (3, 0, 4, 71),
    (4, 0, 2, 74), (4, 2, 1, 76), (4, 3, 1, 78),
    (5, 0, 3, 78), (5, 3, 1, 76),
    (6, 0, 2, 76), (6, 2, 1, 73), (6, 3, 1, 69),
    (7, 0, 4, 71),
]


def t_bar(bar: float, beat: float = 0.0) -> float:
    """Čas začátku taktu (od 1) a doby (od 0) v sekundách."""
    return (bar - 1) * BAR + beat * BEAT


def hz(midi: float) -> float:
    return 440.0 * 2.0 ** ((midi - 69.0) / 12.0)


class Bus:
    """Stereo stopa, do které se přičítají tóny."""

    def __init__(self) -> None:
        self.data = np.zeros((2, N), dtype=np.float64)

    def add(self, start: float, mono: np.ndarray, gain: float = 1.0, pan: float = 0.0) -> None:
        i = int(start * SR)
        if i >= N or i + len(mono) <= 0:
            return
        j0 = max(0, -i)
        seg = mono[j0: max(0, min(len(mono), N - i))]
        left = math.cos((pan + 1) * math.pi / 4) * gain
        right = math.sin((pan + 1) * math.pi / 4) * gain
        a = i + j0
        self.data[0, a:a + len(seg)] += seg * left
        self.data[1, a:a + len(seg)] += seg * right

    def add_stereo(self, start: float, left: np.ndarray, right: np.ndarray, gain: float = 1.0) -> None:
        self.add(start, left, gain, pan=-1.0)
        self.add(start, right, gain, pan=1.0)


def envelope(n: int, attack: float, release: float, sustain_curve: np.ndarray | None = None) -> np.ndarray:
    """Obálka s měkkým náběhem a doběhem (kosinové hrany — bez lupnutí)."""
    env = np.ones(n)
    a = max(1, int(attack * SR))
    r = max(1, int(release * SR))
    a = min(a, n)
    env[:a] = 0.5 - 0.5 * np.cos(np.linspace(0, math.pi, a))
    r = min(r, n)
    env[n - r:] *= 0.5 + 0.5 * np.cos(np.linspace(0, math.pi, r))
    if sustain_curve is not None:
        env *= sustain_curve[:n]
    return env


def harmonic_tone(freq: float, seconds: float, weights, detune_cents: float = 0.0, vibrato: float = 0.0,
                  bright_env: np.ndarray | None = None, phase_seed: int = 0) -> np.ndarray:
    """Součet harmonických (pásmově omezený: nad 18 kHz nic)."""
    n = int(seconds * SR)
    t = np.arange(n) / SR
    f = freq * 2.0 ** (detune_cents / 1200.0)
    if vibrato > 0:
        vib = 1.0 + vibrato * np.sin(2 * math.pi * 5.2 * t + phase_seed) * np.clip(t / 0.6, 0, 1)
        phase = 2 * math.pi * f * np.cumsum(vib) / SR
    else:
        phase = 2 * math.pi * f * t
    out = np.zeros(n)
    rng = np.random.default_rng(phase_seed + int(freq * 100))
    for k, w in enumerate(weights, start=1):
        if w == 0 or k * f > 18000:
            continue
        amp = w
        if bright_env is not None:
            amp = w * bright_env[:n] ** (1.0 + 0.35 * (k - 1))
        out += amp * np.sin(k * phase + rng.uniform(0, 2 * math.pi))
    return out


def saw_weights(count: int, tilt: float = 1.0):
    return [1.0 / (k ** tilt) for k in range(1, count + 1)]


def formant_weights(freq: float, count: int = 40):
    """Váhy harmonických se dvěma formanty („á") — sbor bez samplů."""
    formants = [(700, 1.0, 130), (1150, 0.6, 110), (2600, 0.25, 160)]
    weights = []
    for k in range(1, count + 1):
        fk = k * freq
        w = 0.08 / k
        for fc, gain, bw in formants:
            w += gain * math.exp(-((fk - fc) / bw) ** 2)
        weights.append(w)
    return weights


# ---------------------------------------------------------------- nástroje

def pad(bus: Bus, chord: str, start: float, seconds: float, gain: float, bright: float = 1.0) -> None:
    """Plocha: tři rozladěné „pily" na tón, měkký náběh, stereo."""
    for i, m in enumerate(VOICING[chord]):
        tilt = 1.6 - 0.4 * bright
        for d, side in ((-7, -0.7), (0, 0.0), (6, 0.7)):
            tone = harmonic_tone(hz(m), seconds + 0.8, saw_weights(24, tilt), detune_cents=d, phase_seed=i * 7 + d)
            env = envelope(len(tone), attack=0.9, release=1.2)
            bus.add(start, tone * env, gain * 0.07, pan=side * (0.4 + 0.15 * i))


def strings(bus: Bus, chord: str, start: float, seconds: float, gain: float, swell: bool = False) -> None:
    """Smyčce: jasnější plocha s vibratem, volitelně crescendo přes celý takt."""
    notes = VOICING[chord] + [VOICING[chord][0] + 12]
    for i, m in enumerate(notes):
        n = int((seconds + 0.6) * SR)
        curve = np.linspace(0.25, 1.0, n) ** 1.5 if swell else None
        for d, side in ((-5, -0.8), (5, 0.8)):
            tone = harmonic_tone(hz(m), seconds + 0.6, saw_weights(30, 1.15), detune_cents=d, vibrato=0.004, phase_seed=i * 13 + d)
            env = envelope(len(tone), attack=0.35, release=0.6, sustain_curve=curve)
            bus.add(start, tone * env, gain * 0.045, pan=side * 0.6)


def piano(bus: Bus, midi: int, start: float, gain: float, pan: float = 0.0) -> None:
    """Klavír/celesta: pár harmonických, rychlý útok, dlouhý doznívající konec."""
    seconds = 2.8
    n = int(seconds * SR)
    t = np.arange(n) / SR
    f = hz(midi)
    out = np.zeros(n)
    for k, w in enumerate((1.0, 0.45, 0.22, 0.12, 0.06), start=1):
        fk = f * k * (1 + 0.0004 * k * k)  # trocha neharmoničnosti strun
        out += w * np.sin(2 * math.pi * fk * t) * np.exp(-t * (1.6 + 0.9 * k))
    out *= envelope(n, attack=0.004, release=0.3)
    bus.add(start, out, gain * 0.16, pan)


def pluck(bus: Bus, midi: int, start: float, gain: float, pan: float = 0.0) -> None:
    """Drnknutí (ostinato): jasný začátek, rychle tmavne."""
    seconds = 0.45
    n = int(seconds * SR)
    t = np.arange(n) / SR
    f = hz(midi)
    out = np.zeros(n)
    for k in range(1, 12):
        out += (1.0 / k) * np.sin(2 * math.pi * f * k * t) * np.exp(-t * (7 + 3.5 * k))
    out *= envelope(n, attack=0.002, release=0.08)
    bus.add(start, out, gain * 0.12, pan)


def bass(bus: Bus, midi: int, start: float, seconds: float, gain: float) -> None:
    n = int((seconds + 0.2) * SR)
    t = np.arange(n) / SR
    f = hz(midi)
    out = np.sin(2 * math.pi * f * t) + 0.35 * np.sin(2 * math.pi * 2 * f * t) + 0.12 * np.sin(2 * math.pi * 3 * f * t)
    out *= envelope(n, attack=0.02, release=0.25)
    bus.add(start, out, gain * 0.32)


def horn(bus: Bus, midi: int, start: float, seconds: float, gain: float, pan: float = 0.0) -> None:
    """Lesní roh (téma): harmonické jasní s hlasitostí, vibrato."""
    n = int((seconds + 0.3) * SR)
    swell = np.clip(np.arange(n) / (0.18 * SR), 0, 1) ** 0.7
    tone = np.zeros(n)
    for d in (-4, 4):
        tone += harmonic_tone(hz(midi), seconds + 0.3, saw_weights(16, 1.35), detune_cents=d, vibrato=0.005,
                              bright_env=swell, phase_seed=midi + d)
    tone *= envelope(n, attack=0.06, release=0.25)
    bus.add(start, tone, gain * 0.11, pan)


def choir(bus: Bus, chord: str, start: float, seconds: float, gain: float) -> None:
    for i, m in enumerate(VOICING[chord] + [VOICING[chord][1] + 12]):
        for d, side in ((-9, -0.9), (0, 0.0), (8, 0.9)):
            f = hz(m)
            tone = harmonic_tone(f, seconds + 1.0, formant_weights(f), detune_cents=d, vibrato=0.006, phase_seed=i * 31 + d)
            env = envelope(len(tone), attack=0.7, release=1.0)
            bus.add(start, tone * env, gain * 0.05, pan=side * 0.7)


def noise(n: int) -> np.ndarray:
    return RNG.standard_normal(n)


def spectral(signal: np.ndarray, low: float | None = None, high: float | None = None) -> np.ndarray:
    """Pásmová propust přes FFT (statický filtr, měkké hrany)."""
    spec = np.fft.rfft(signal)
    freqs = np.fft.rfftfreq(len(signal), 1 / SR)
    gain = np.ones_like(freqs)
    if low is not None:
        gain *= 1 / (1 + (low / np.maximum(freqs, 1)) ** 4)
    if high is not None:
        gain *= 1 / (1 + (freqs / high) ** 4)
    return np.fft.irfft(spec * gain, n=len(signal))


def taiko(bus: Bus, start: float, gain: float, pitch: float = 1.0, pan: float = 0.0) -> None:
    seconds = 1.2
    n = int(seconds * SR)
    t = np.arange(n) / SR
    f = (55 + 95 * np.exp(-t * 26)) * pitch
    body = np.sin(2 * math.pi * np.cumsum(f) / SR) * np.exp(-t * 4.2)
    skin = spectral(noise(n), low=80, high=1800) * np.exp(-t * 32) * 0.5
    out = (body + skin) * envelope(n, attack=0.001, release=0.2)
    bus.add(start, out, gain * 0.55, pan)


def frame_drum(bus: Bus, start: float, gain: float, pan: float = 0.0) -> None:
    n = int(0.3 * SR)
    t = np.arange(n) / SR
    out = spectral(noise(n), low=180, high=5200) * np.exp(-t * 28) + 0.6 * np.sin(2 * math.pi * 180 * t) * np.exp(-t * 30)
    bus.add(start, out * envelope(n, 0.001, 0.05), gain * 0.18, pan)


def crash(bus: Bus, start: float, gain: float) -> None:
    n = int(3.5 * SR)
    t = np.arange(n) / SR
    left = spectral(noise(n), low=3500, high=15000) * np.exp(-t * 1.3)
    right = spectral(noise(n), low=3500, high=15000) * np.exp(-t * 1.3)
    env = envelope(n, 0.002, 0.5)
    bus.add_stereo(start, left * env, right * env, gain * 0.07)


def swell(bus: Bus, end: float, seconds: float, gain: float) -> None:
    """Obrácený činel / šum, který se nadechne do zlomu."""
    n = int(seconds * SR)
    rise = np.linspace(0, 1, n) ** 3
    left = spectral(noise(n), low=2500, high=14000) * rise
    right = spectral(noise(n), low=2500, high=14000) * rise
    bus.add_stereo(end - seconds, left * envelope(n, 0.05, 0.01), right * envelope(n, 0.05, 0.01), gain * 0.08)


def riser(bus: Bus, end: float, seconds: float, gain: float) -> None:
    """Stoupající tón a šum do zlomu (náběh)."""
    n = int(seconds * SR)
    t = np.arange(n) / SR
    f = 110 * 2 ** (3.0 * (t / seconds) ** 1.6)
    tone = np.sin(2 * math.pi * np.cumsum(f) / SR) + 0.4 * np.sin(4 * math.pi * np.cumsum(f) / SR)
    rise = (t / seconds) ** 2.2
    hiss = spectral(noise(n), low=1200, high=9000)
    bus.add(end - seconds, (0.5 * tone + 0.6 * hiss) * rise * envelope(n, 0.1, 0.02), gain * 0.12)


def impact(bus: Bus, start: float, gain: float) -> None:
    """Úder: hluboký pád tónu, buben a krátký šum."""
    n = int(3.0 * SR)
    t = np.arange(n) / SR
    f = 30 + 70 * np.exp(-t * 3.5)
    sub = np.sin(2 * math.pi * np.cumsum(f) / SR) * np.exp(-t * 1.4)
    hit = spectral(noise(n), low=60, high=3000) * np.exp(-t * 9)
    bus.add(start, (sub + 0.5 * hit) * envelope(n, 0.002, 0.6), gain * 0.6)
    taiko(bus, start, gain * 1.2, pitch=0.8)
    crash(bus, start, gain)


# ---------------------------------------------------------------- dozvuk a mix

def reverb_ir(seconds: float, decay: float, seed: int) -> np.ndarray:
    n = int(seconds * SR)
    t = np.arange(n) / SR
    rng = np.random.default_rng(seed)
    ir = rng.standard_normal(n) * np.exp(-t * decay)
    # Výšky doznívají rychleji než basy (tmavý konec sálu).
    dark = spectral(ir, high=2500) * (1 - np.exp(-t * 3))
    ir = ir * np.exp(-t * 2.0) + dark
    ir[: int(0.012 * SR)] = 0  # předzpoždění
    return ir / np.sqrt(np.sum(ir ** 2))


def convolve(signal: np.ndarray, ir: np.ndarray) -> np.ndarray:
    size = 1 << int(math.ceil(math.log2(len(signal) + len(ir))))
    out = np.fft.irfft(np.fft.rfft(signal, size) * np.fft.rfft(ir, size), size)
    return out[: len(signal)]


#: Hlasitost nejhlasitějšího taktu (RMS, dBFS) — obvyklá hladina trailerů.
LOUDEST_BAR_DB = -12.5


def master(dry: np.ndarray, wet: np.ndarray) -> np.ndarray:
    mix = dry + wet
    # Hlasitost podle nejhlasitějšího taktu, ne podle špičky: jeden úder bubnu
    # by jinak srazil celou skladbu. Špičky nad nulou měkce zakulatí tanh.
    mono = mix.mean(axis=0)
    step = int(BAR * SR)
    loudest = max(np.sqrt(np.mean(mono[i:i + step] ** 2)) for i in range(0, len(mono) - step, step))
    mix *= 10 ** (LOUDEST_BAR_DB / 20) / loudest
    mix = np.tanh(mix * 0.9) / 0.9
    mix *= 10 ** (-1.0 / 20) / max(1.0, np.max(np.abs(mix)))
    # Závěrečné ztišení dozvuku.
    fade = int(2.5 * SR)
    mix[:, -fade:] *= np.linspace(1, 0, fade) ** 2
    return mix


# ---------------------------------------------------------------- skladba

def compose() -> tuple[np.ndarray, np.ndarray]:
    dry = Bus()       # suché a blízké (bicí, basa, drnkání)
    hall = Bus()      # do sálu (plochy, smyčce, roh, klavír, sbor)

    for bar in range(1, BARS + 1):
        chord = CHORDS[bar - 1]
        start = t_bar(bar)

        # Plochy celou dobu, sílí s dramaturgií.
        if bar <= 33:
            level = 0.55 if bar <= 4 else 0.7 if bar <= 12 else 0.9
            pad(hall, chord, start, BAR, level, bright=0.6 if bar <= 8 else 1.0)

        # Klavír: arpeggio v osminách (úvod a poledne), v náběhu řidší.
        if bar <= 12:
            notes = ARP[chord]
            for i, m in enumerate(notes):
                if bar >= 9 and i % 2:
                    continue
                piano(hall, m, start + i * BEAT / 2, 0.75 if bar <= 4 else 0.6, pan=-0.3 + 0.08 * i)

        # Basa od 5. taktu.
        if 5 <= bar <= 33:
            root = BASS[chord]
            if bar >= 13:
                for b in range(4):
                    bass(dry, root, start + b * BEAT, BEAT * 0.9, 0.9 if b == 0 else 0.6)
            else:
                bass(dry, root, start, BAR * 0.95, 0.7)

        # Drnkané ostinato: osminy od 5., šestnáctiny od 13.
        if 5 <= bar <= 33:
            tones = [VOICING[chord][0] + 12, VOICING[chord][2] + 12, VOICING[chord][1] + 12, VOICING[chord][3]]
            sixteenths = bar >= 13
            count = 16 if sixteenths else 8
            for i in range(count):
                step = BEAT / 4 if sixteenths else BEAT / 2
                m = tones[i % len(tones)]
                pluck(dry, m, start + i * step, (0.55 if i % 4 == 0 else 0.38) * (1.0 if bar >= 13 else 0.8),
                      pan=0.45 if i % 2 else -0.45)

        # Smyčce: náběh (crescendo) 9–12, pak plné.
        if 9 <= bar <= 12:
            strings(hall, chord, start, BAR, 0.7 + 0.15 * (bar - 9), swell=True)
        elif 13 <= bar <= 33:
            strings(hall, chord, start, BAR, 1.0)

        # Sbor ve finále a pod logem.
        if 28 <= bar <= 36:
            choir(hall, chord, start, BAR if bar < 34 else BAR * 3 - 0.5, 1.0 if bar < 34 else 1.2)
            if bar >= 34:
                break

    # Bicí.
    for bar in range(9, 13):
        taiko(dry, t_bar(bar), 0.5 + 0.12 * (bar - 9))
        taiko(dry, t_bar(bar, 2), 0.35 + 0.1 * (bar - 9), pitch=1.2)
    # Víření do zlomu (12. takt): šestnáctiny, sílí.
    for i in range(16):
        taiko(dry, t_bar(12, i / 4), 0.15 + 0.03 * i, pitch=1.25 + 0.02 * (i % 2), pan=-0.3 if i % 2 else 0.3)
    swell(hall, t_bar(13), BAR, 1.0)
    riser(hall, t_bar(13), BAR, 0.9)

    impact(dry, t_bar(13), 1.0)
    for bar in range(13, 16):
        taiko(dry, t_bar(bar), 1.0)
        taiko(dry, t_bar(bar, 2), 0.8, pitch=0.9)
        for b in (1, 3):
            frame_drum(dry, t_bar(bar, b), 0.8)

    # Světy: hnací rytmus, každý svět (dva takty) začíná úderem.
    for bar in range(16, 28):
        first = (bar - 16) % 2 == 0
        taiko(dry, t_bar(bar), 1.1 if first else 0.9)
        taiko(dry, t_bar(bar, 1.5), 0.55, pitch=1.15, pan=0.25)
        taiko(dry, t_bar(bar, 2), 0.85, pitch=0.95)
        taiko(dry, t_bar(bar, 3.5), 0.55, pitch=1.15, pan=-0.25)
        for e in range(8):
            frame_drum(dry, t_bar(bar, e / 2), 0.55 if e % 2 else 0.8, pan=0.3 if e % 2 else -0.3)
        if first:
            crash(dry, t_bar(bar), 0.45)
            swell(hall, t_bar(bar), BEAT * 2, 0.5)
    for i in range(8):  # přechod do finále
        taiko(dry, t_bar(27, 2 + i / 4), 0.3 + 0.07 * i, pitch=1.2)
    riser(hall, t_bar(28), BAR, 1.0)

    impact(dry, t_bar(28), 1.15)
    for bar in range(28, 34):
        taiko(dry, t_bar(bar), 1.2)
        taiko(dry, t_bar(bar, 1), 0.6, pitch=1.1)
        taiko(dry, t_bar(bar, 2), 1.0, pitch=0.9)
        taiko(dry, t_bar(bar, 3), 0.6, pitch=1.1)
        for e in range(8):
            frame_drum(dry, t_bar(bar, e / 2), 0.9 if e % 2 == 0 else 0.6)
        if bar in (28, 30, 32):
            crash(dry, t_bar(bar), 0.6)
    for i in range(16):  # víření do loga
        taiko(dry, t_bar(33, i / 4), 0.25 + 0.05 * i, pitch=1.2, pan=-0.3 if i % 2 else 0.3)
    swell(hall, t_bar(34), BAR, 1.2)
    riser(hall, t_bar(34), BAR, 1.1)

    # Logo: závěrečný úder a akord, který se nechá doznít.
    impact(dry, t_bar(34), 1.3)
    final = 3 * BAR + TAIL - 1.0
    pad(hall, D, t_bar(34), final, 1.1)
    strings(hall, D, t_bar(34), final * 0.8, 1.1)
    bass(dry, 26, t_bar(34), final * 0.7, 1.0)
    for i, m in enumerate((62, 66, 69, 74, 78, 81)):
        piano(hall, m, t_bar(34, 0.5 + i * 0.5), 0.55, pan=-0.4 + 0.16 * i)

    # Téma: lesní roh přes světy (dvakrát po 8 taktech nejde — světů je 12 taktů,
    # proto první polovina tématu, pak celé ve finále o oktávu výš se sborem).
    for (bar, beat, length, m) in THEME[:9]:
        horn(hall, m, t_bar(20 + bar, beat), length * BEAT, 0.9, pan=-0.15)
    for (bar, beat, length, m) in THEME:
        if 28 + bar <= 33:
            horn(hall, m, t_bar(28 + bar, beat), length * BEAT, 1.1, pan=-0.1)
            horn(hall, m + 12, t_bar(28 + bar, beat), length * BEAT, 0.55, pan=0.2)

    return dry.data, hall.data


def main(argv: list[str]) -> int:
    out = Path(argv[1]) if len(argv) > 1 else ROOT / "promo" / "video" / "civdle-trailer-music.wav"
    out.parent.mkdir(parents=True, exist_ok=True)
    print(f"skládám {BARS} taktů ({LENGTH:.1f} s, {BPM:.0f} BPM)…")
    dry, hall = compose()
    print("dozvuk…")
    ir_left = reverb_ir(3.2, 1.6, 1)
    ir_right = reverb_ir(3.2, 1.6, 2)
    wet = np.vstack([convolve(hall[0], ir_left), convolve(hall[1], ir_right)]) * 0.55
    # Do sálu jde trochu i suchá stopa (bicí v prostoru), plochy mají i přímý zvuk.
    wet += np.vstack([convolve(dry[0], ir_left), convolve(dry[1], ir_right)]) * 0.18
    mix = master(dry + hall * 0.45, wet)
    pcm = (np.clip(mix.T, -1, 1) * 32767).astype("<i2")
    with wave.open(str(out), "wb") as file:
        file.setnchannels(2)
        file.setsampwidth(2)
        file.setframerate(SR)
        file.writeframes(pcm.tobytes())
    print(f"hotovo: {out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
