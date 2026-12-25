"""Speaks the commentary and gives the crowd its voices, all with the speech model Kokoro.

  voice.py MODEL VOICES commentary   writes godot/sounds/Commentary.ogg and commentary.txt beside it
  voice.py MODEL VOICES crowd        writes what the crowd calls: a chant for each club, a roar, a groan, a jeer and applause

MODEL and VOICES are kokoro-v1.0.onnx and voices-v1.0.bin from https://github.com/thewh1teagle/kokoro-onnx/releases (model-files-v1.0).
Needs kokoro-onnx, numpy, scipy and soundfile. commentary.txt gives the topic, the start and the length in seconds, and the words of every clip.
"""
import pathlib
import re
import sys

import numpy as np
import soundfile
from kokoro_onnx import Kokoro
from scipy.signal import butter, fftconvolve, resample_poly, sosfilt

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = ROOT / "godot" / "sounds"
RATE = 24000
SPEAKER = "bm_fable"
# Silence between two clips, so that a player that stops late never starts the next.
GAP = .35
# How much higher an excited voice is.
LIFT = (15, 14)


def clubs():
    """The clubs with the names of their players, from the file the game reads."""
    found = {}
    for line in (ROOT / "src" / "FootballSim.Core" / "Squads.txt").read_text().splitlines():
        if line.startswith("club "):
            club = line.split()[1]
            found[club] = []
        elif found and re.match(r"\s*\d+ \w+ +[LR] ", line):
            found[club].append(line.split()[1])
    return found


def script():
    """Every clip as topic, words and whether it is shouted."""
    squads, topic, loud = clubs(), "", False
    for line in (HERE / "commentary.txt").read_text().splitlines():
        if not line or line.startswith("#"):
            continue
        if re.fullmatch(r"[A-Z]\w*( !)?", line):
            topic, loud = line.split()[0], line.endswith("!")
        elif "{club}" in line:
            for club in squads:
                yield f"{topic}.{club}", line.replace("{club}", club), loud
        else:
            yield topic, line, loud
    for names in squads.values():
        for name in names:
            yield f"Name.{name}", name + ".", False
            yield f"Shout.{name}", name + "!", True


def trim(a):
    """Cut the silence at both ends, and soften the cuts."""
    loud = np.flatnonzero(np.abs(a) > .012 * np.abs(a).max())
    a = a[max(0, loud[0] - 240):loud[-1] + 1200].copy()
    a[:120] *= np.linspace(0, 1, 120)
    a[-960:] *= np.linspace(1, 0, 960)
    return a


def level(a, target, squeeze):
    """An even loudness, as from a commentator's microphone: no rumble, and the loudest moments held back."""
    a = sosfilt(butter(2, 110, "high", fs=RATE, output="sos"), a)
    window = np.hanning(1200)
    loud = np.sqrt(np.convolve(a * a, window / window.sum(), "same")) + 1e-4
    a = a * (loud / loud.max()) ** -squeeze
    speaking = np.abs(a) > .05 * np.abs(a).max()
    a *= target / np.sqrt(np.mean(a[speaking] ** 2))
    return np.tanh(a * 1.1) / 1.1


def speak(model, words, loud):
    if loud:
        a, rate = model.create(words, voice=SPEAKER, speed=1.06, lang="en-gb")
        a = resample_poly(a, *reversed(LIFT))
    else:
        a, rate = model.create(words, voice=SPEAKER, speed=1.1, lang="en-gb")
    assert rate == RATE
    return level(trim(a), .2 if loud else .15, .45 if loud else .35)


def commentary(model):
    index, parts, at = [], [], 0.
    clips = list(script())
    for i, (topic, words, loud) in enumerate(clips):
        a = speak(model, words, loud)
        length = len(a) / RATE
        index.append(f"{topic}\t{at:.3f}\t{length:.3f}\t{words}")
        parts += [a, np.zeros(int(GAP * RATE))]
        at += length + int(GAP * RATE) / RATE
        if i % 25 == 0:
            print(f"{i} of {len(clips)}: {topic} {length:.1f} s", flush=True)
    write("Commentary", np.concatenate(parts))
    (OUT / "commentary.txt").write_text("\n".join(index) + "\n")
    print(f"{len(clips)} clips, {at / 60:.1f} minutes")


def write(name, a):
    a = np.clip(a, -1, 1).astype(np.float32)
    with soundfile.SoundFile(OUT / f"{name}.ogg", "w", RATE, 1 if a.ndim == 1 else 2, format="OGG", subtype="VORBIS", compression_level=.55) as f:
        # In pieces, because the encoder overflows its stack on a long recording.
        for i in range(0, len(a), RATE):
            f.write(a[i:i + RATE])


def stretch(a, start, end):
    """Play a at a pitch that slides from start to end."""
    pace = np.linspace(start, end, int(len(a) * 2 / (start + end)))
    return np.interp(np.cumsum(pace) - pace[0], np.arange(len(a)), a, right=0)


class Stand:
    """A stand full of people. Everybody is one of the model's voices at his own pitch, place, distance and moment."""

    def __init__(self, model, seed):
        self.model, self.chance = model, np.random.default_rng(seed)
        self.voices = [v for v in model.get_voices() if v[0] in "ab"]

    def takes(self, words, speed, pitch=(1, 1)):
        """Each voice saying it once."""
        found = []
        for voice in self.voices:
            a, _ = self.model.create(self.chance.choice(words), voice=voice, speed=speed, lang="en-gb")
            a = trim(a)
            found.append(stretch(a / np.sqrt(np.mean(a * a)), *pitch))
        return found

    def add(self, mix, takes, at, people, spread, lift=1.08):
        """Everybody says it at about the same moment."""
        for _ in range(people):
            a = takes[self.chance.integers(len(takes))]
            own = lift * np.exp(self.chance.normal(0, .075))
            a = stretch(a, own, own)
            far = self.chance.uniform(0, 1)
            a = sosfilt(butter(1, 5200 - 3600 * far, fs=RATE, output="sos"), a) * (1 - .75 * far)
            start = int((at + max(-at, self.chance.normal(0, spread)) + .05 * far) * RATE)
            a = a[:max(0, len(mix) - start)]
            pan = self.chance.uniform(.15, .85)
            mix[start:start + len(a), 0] += a * np.sqrt(1 - pan)
            mix[start:start + len(a), 1] += a * np.sqrt(pan)

    def clap(self, mix, at, people, spread, loud=1.6):
        for _ in range(people):
            n = int(.03 * RATE)
            a = self.chance.normal(0, 1, n) * np.exp(-np.arange(n) / RATE * self.chance.uniform(150, 260))
            low = self.chance.uniform(700, 1300)
            a = sosfilt(butter(1, (low, low * 2.4), "band", fs=RATE, output="sos"), a) * self.chance.uniform(.3, 1) * loud
            start = int(max(0, at + self.chance.normal(0, spread)) * RATE)
            a = a[:max(0, len(mix) - start)]
            pan = self.chance.uniform(.15, .85)
            mix[start:start + len(a), 0] += a * np.sqrt(1 - pan)
            mix[start:start + len(a), 1] += a * np.sqrt(pan)

    def finish(self, name, mix, peak=.8, tail=1.1):
        """The echo of the stands, and an even level."""
        n = int(tail * 1.6 * RATE)
        echo = self.chance.normal(0, 1, (n, 2)) * np.exp(-np.arange(n) / RATE * 6.9 / tail)[:, None]
        echo = sosfilt(butter(1, 2600, fs=RATE, output="sos"), echo, axis=0)
        echo /= np.sqrt((echo ** 2).sum(0))
        wet = np.stack([fftconvolve(mix[:, i], echo[:, i])[:len(mix)] for i in (0, 1)], -1)
        out = sosfilt(butter(2, 140, "high", fs=RATE, output="sos"), .5 * mix + .9 * wet, axis=0)
        out[-2400:] *= np.linspace(1, 0, 2400)[:, None]
        # The loudest hundredth of it may touch the ceiling.
        out = np.tanh(out / np.percentile(np.abs(out), 99) * peak)
        write(name, out)
        print(f"{name}: {len(out) / RATE:.1f} s, {np.sqrt(np.mean(out ** 2)):.2f} loud", flush=True)


def crowd(model):
    def empty(seconds):
        return np.zeros((int(seconds * RATE), 2))

    stand = Stand(model, 5)
    # The name of the club, then five claps, four times over.
    beat = .58
    for club in clubs():
        mix, takes = empty(4 * 8 * beat + 1.2), stand.takes([club + "!"], .82)
        for i in range(4):
            bar = .15 + i * 8 * beat
            stand.add(mix, takes, bar, 150, .05)
            for hit in (2.5, 3.5, 4.5, 5, 5.5):
                stand.clap(mix, bar + hit * beat, 120, .028)
        stand.finish(club, mix)
    mix = empty(6)
    stand.add(mix, stand.takes(["Yes!", "Yeees!", "Goal!", "Yeah!"], .6, (1, 1.05)), .12, 260, .14, 1.12)
    stand.add(mix, stand.takes(["Yeees!", "Come on!", "Goal!"], .7), 1.3, 320, .7, 1.1)
    for _ in range(9):
        stand.clap(mix, stand.chance.uniform(2, 5), 160, .5, 1)
    stand.finish("Roar", mix, 1.1, 1.5)
    mix = empty(3)
    stand.add(mix, stand.takes(["Oh!", "Ohhh!", "Aah!", "Oh no!"], .55, (1.1, .8)), .15, 220, .09, 1)
    stand.finish("Groan", mix)
    mix = empty(4.5)
    boos = stand.takes(["Boo!", "Booo!"], .5, (1, .92))
    stand.add(mix, boos, .4, 120, .22, .98)
    stand.add(mix, boos, 1.5, 150, .5, .98)
    t = np.arange(len(mix)) / RATE
    for _ in range(14):
        start, length, tone = stand.chance.uniform(.2, 2.6), stand.chance.uniform(.5, 1.3), stand.chance.uniform(1900, 3100)
        on = np.clip((t - start) * 12, 0, 1) * np.clip((start + length - t) * 12, 0, 1)
        note = tone * (1 + .05 * np.sin(2 * np.pi * stand.chance.uniform(3, 7) * t))
        pan = stand.chance.uniform(.2, .8)
        mix += (np.sin(2 * np.pi * np.cumsum(note) / RATE) * on)[:, None] * np.sqrt([1 - pan, pan]) * stand.chance.uniform(.5, 1.6)
    stand.finish("Jeer", mix, .7)
    mix = empty(5)
    for _ in range(420):
        at, pace = stand.chance.uniform(0, .5), stand.chance.uniform(.24, .34)
        stop = stand.chance.uniform(2.4, 4.6)
        while at < stop:
            stand.clap(mix, at, 1, .012)
            at += pace
    stand.finish("Applause", mix, .7)


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    kokoro = Kokoro(sys.argv[1], sys.argv[2])
    {"commentary": commentary, "crowd": crowd}[sys.argv[3]](kokoro)
