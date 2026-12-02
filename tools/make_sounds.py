#!/usr/bin/env python3
"""Synthesises AVASilentService's sound effects and tunes into ../src/AVASilentService/Sounds as 16-bit mono WAV.

Nothing is sampled: every effect is built here from square, triangle and
noise voices, and the tunes are new compositions. Run it from anywhere:
    python3 tools/make_sounds.py
"""
import math
import os
import random
import struct
import wave

RATE = 22050
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "AVASilentService", "Sounds")
RNG = random.Random(2026)


def write(name, samples, volume=0.7):
    peak = max(1e-9, max(abs(s) for s in samples))
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(s / peak * volume * 32767)) for s in samples))


def voice(kind, phase):
    p = phase % 1.0
    if kind == "square":
        return 1.0 if p < 0.5 else -1.0
    if kind == "pulse":
        return 1.0 if p < 0.25 else -1.0
    if kind == "tri":
        return 4 * p - 1 if p < 0.5 else 3 - 4 * p
    if kind == "saw":
        return 2 * p - 1
    return RNG.uniform(-1, 1)


def tone(seconds, f0, f1=None, kind="square", attack=0.004, release=1.0, vibrato=0.0, vib_rate=8.0, gain=1.0):
    """A note gliding from f0 to f1 (exponentially), with a short attack and a shaped decay."""
    n = int(RATE * seconds)
    f1 = f1 or f0
    out, phase, held = [], 0.0, 0.0
    for i in range(n):
        t = i / RATE
        f = f0 * (f1 / f0) ** (i / max(1, n - 1))
        if vibrato:
            f *= 1 + vibrato * math.sin(2 * math.pi * vib_rate * t)
        phase += f / RATE
        if kind == "noise":
            # Noise re-sampled at the voice's rate: a lower 'pitch' sounds rougher.
            if int(phase) != int(phase - f / RATE):
                held = RNG.uniform(-1, 1)
            s = held
        else:
            s = voice(kind, phase)
        env = min(1.0, t / attack) * (1 - i / n) ** release
        out.append(s * env * gain)
    return out


def silence(seconds):
    return [0.0] * int(RATE * seconds)


def cat(*parts):
    out = []
    for p in parts:
        out.extend(p)
    return out


def mix(*parts):
    n = max(len(p) for p in parts)
    out = [0.0] * n
    for p in parts:
        for i, v in enumerate(p):
            out[i] += v
    return out


NOTES = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def hz(note):
    n = NOTES[note[0]]
    rest = note[1:]
    while rest and rest[0] in "#b":
        n += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return 440.0 * 2 ** ((12 * (int(rest) + 1) + n - 69) / 12)


def tune(bpm, lead, bass, kind="pulse"):
    """Two voices: a lead and a bass line, as (note, beats) lists; '-' is a rest."""
    beat = 60.0 / bpm

    def line(notes, k, gain, release):
        out = []
        for note, beats in notes:
            d = beats * beat
            out.extend(silence(d) if note == "-" else tone(d, hz(note), kind=k, release=release, gain=gain))
        return out

    return mix(line(lead, kind, 0.55, 0.6), line(bass, "tri", 0.6, 0.3))


def rumble(seconds, f0, f1, gain=1.0, attack=0.01, release=1.0):
    """A low, rough roar: noise sampled slowly, with a sine thump under it."""
    return mix(tone(seconds, f0, f1, "noise", attack=attack, release=release, gain=gain),
               tone(seconds * 0.6, 55, 35, "tri", attack=attack, release=1.5, gain=gain * 0.8))


def main():
    os.makedirs(OUT, exist_ok=True)
    write("Select.wav", tone(0.035, 1300, 1200, "pulse", release=1.2), 0.3)
    # The engine-room telegraph's bell.
    write("Bell.wav", mix(tone(0.6, 1760, kind="tri", release=2.5), tone(0.6, 2640, kind="tri", release=3, gain=0.4)), 0.4)
    # The diving alarm: two rasping blasts.
    blast = mix(tone(0.42, 330, 300, "square", attack=0.02, release=0.2, gain=0.6), tone(0.42, 332, 302, "pulse", attack=0.02, release=0.2, gain=0.4))
    write("Dive.wav", cat(blast, silence(0.12), blast), 0.45)
    # Blowing ballast: a long hiss.
    write("Surface.wav", tone(1.4, 5000, 2500, "noise", attack=0.1, release=0.8), 0.35)
    # A torpedo leaving the tube: a thump and the rush of air and water.
    write("Launch.wav", mix(tone(0.12, 120, 60, "tri", release=1.5), tone(0.7, 1800, 600, "noise", attack=0.02, release=1.2, gain=0.5)), 0.6)
    write("Hit.wav", cat(rumble(1.8, 400, 60, attack=0.005, release=0.9)), 0.8)
    write("Dud.wav", cat(tone(0.06, 900, 700, "square", release=2), silence(0.04), tone(0.12, 600, 500, "tri", release=2)), 0.45)
    write("Gun.wav", mix(tone(0.05, 2500, 800, "noise", release=1.5), rumble(0.5, 300, 80, gain=0.7)), 0.6)
    write("Splash.wav", tone(0.35, 3000, 900, "noise", attack=0.01, release=1.0), 0.35)
    # The escort's sonar: a clean, ringing ping.
    write("Ping.wav", tone(1.4, 1500, 1490, "tri", attack=0.003, release=3.2), 0.4)
    # A depth charge, heard through the hull: a deep, shaking boom.
    write("Charge.wav", mix(rumble(1.6, 180, 40, attack=0.003, release=0.7), tone(0.4, 80, 40, "square", release=1.2, gain=0.3)), 0.85)
    # Something giving: a creak and rivets popping.
    creak = tone(0.5, 140, 110, "saw", attack=0.05, release=0.6, gain=0.5)
    pops = cat(*[cat(silence(RNG.uniform(0.02, 0.08)), tone(0.02, RNG.uniform(1800, 3000), None, "noise", release=2)) for _ in range(6)])
    write("Damage.wav", mix(creak, pops), 0.5)
    # A ship breaking up: groaning steel over a long roar.
    write("Breakup.wav", mix(rumble(3.0, 220, 50, attack=0.2, release=0.8, gain=0.7), tone(2.4, 90, 60, "saw", attack=0.4, release=0.8, gain=0.25)), 0.6)
    # General quarters.
    write("Alarm.wav", cat(*[tone(0.11, 880, kind="square", release=0.1, gain=0.5) for _ in range(5)]), 0.3)
    write("Reload.wav", cat(tone(0.05, 300, 200, "square", release=2), silence(0.05), tone(0.08, 200, 150, "tri", release=2)), 0.3)

    # Tunes, written for this game. Home from patrol: a steady march.
    write("Victory.wav", tune(108,
        [("D4", 0.5), ("G4", 0.5), ("A4", 0.5), ("B4", 1), ("A4", 0.5), ("G4", 0.5), ("B4", 0.5), ("D5", 2), ("C5", 0.5), ("B4", 0.5), ("A4", 0.5), ("G4", 2)],
        [("G2", 1), ("D3", 1), ("G2", 1), ("D3", 1), ("C3", 1), ("G2", 1), ("D3", 1), ("G2", 2)], kind="pulse"), 0.6)
    # Lost: a slow, falling lament.
    write("Lost.wav", tune(60,
        [("A4", 1), ("G4", 1), ("F4", 1), ("E4", 2), ("D4", 1), ("C#4", 1), ("D4", 3)],
        [("D3", 2), ("A2", 2), ("Bb2", 2), ("A2", 2), ("D2", 2)], kind="tri"), 0.5)
    print("sounds written to", os.path.normpath(OUT))


if __name__ == "__main__":
    main()
