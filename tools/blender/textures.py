"""Paints the footballers' textures from the CC0 MakeHuman assets and draws the original club kits.

Needs numpy and Pillow: python tools/blender/textures.py. Writes godot/textures. folds.py, crowd.py and grass.py write the rest.
"""
import math
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
import kit

ROOT = Path(__file__).resolve().parents[2]
PACK, OUT = ROOT / "build" / "sources" / "makehuman", ROOT / "godot" / "textures"
FONT = str(ROOT / "godot" / "fonts" / "BarlowCondensed-Bold.ttf")


def load(path, size, mode="RGB"):
    im = Image.open(PACK / path)
    if mode == "RGBA" or im.mode in ("RGBA", "LA", "P"):
        im = im.convert("RGBA")
    im = im.convert(mode)
    return np.asarray(im.resize((size, size), Image.LANCZOS), float) / 255


def save(name, a, **options):
    a = np.clip(np.asarray(a) * 255 + .5, 0, 255).astype(np.uint8)
    im = Image.fromarray(a if a.ndim == 3 else a, "RGB" if a.ndim == 3 and a.shape[2] == 3 else "RGBA" if a.ndim == 3 else "L")
    im.save(OUT / name, **options)


def blur(a, r):
    im = Image.fromarray(np.clip(a * 255, 0, 255).astype(np.uint8))
    return np.asarray(im.filter(ImageFilter.GaussianBlur(r)), float) / 255


def soft(a, r):
    """A blur that keeps fractions: blur works in 256 steps."""
    f = np.fft.fftfreq(a.shape[0])[:, None], np.fft.rfftfreq(a.shape[1])[None]
    return np.fft.irfft2(np.fft.rfft2(a) * np.exp(-2 * (np.pi * r) ** 2 * (f[0] ** 2 + f[1] ** 2)), a.shape)


def ramp(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def hairs(size=512):
    """24 mm of skin, without a seam: whiskers of three millimetres (red), hairs of a hairline, eight millimetres long (green), and pores (blue). A hair is
    the brighter the earlier it grows, so that a share s of the skin is covered where the picture is above 1 - s."""
    chance, fine, out = np.random.default_rng(12), 2, []
    for count, long, wide, spread in ((2600, 3.0, .13, 24), (1500, 8, .10, 11)):
        dot = size * fine / 24
        im = Image.new("L", (size * fine, size * fine))
        pen = ImageDraw.Draw(im)
        for i in range(count):
            x, y, angle, bend = chance.random() * size * fine, chance.random() * size * fine, math.radians(chance.normal(0, spread)), math.radians(chance.normal(0, 14))
            steps, length = 6, long * chance.uniform(.55, 1.2) * dot
            line = [(x, y)]
            for k in range(steps):
                line.append((line[-1][0] + math.cos(angle) * length / steps, line[-1][1] + math.sin(angle) * length / steps))
                angle += bend / steps
            bright = 25 + int(230 * i / count)
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    for k in range(steps):
                        pen.line([(a + dx * size * fine, b + dy * size * fine) for a, b in line[k:k + 2]], bright, max(1, round(wide * dot * (1.25 - .8 * k / steps))))
        a = np.asarray(im.resize((size, size), Image.LANCZOS), float)
        a = a + chance.random(a.shape) * .5
        rank = np.empty(size * size)
        rank[np.argsort(a.ravel())] = np.linspace(0, 1, size * size)
        out.append(np.where(a > 6, rank.reshape(size, size), 0))
    # Pores lie four to a millimetre, no two alike.
    noise = np.random.default_rng(13).random((size, size))
    wrap = lambda a, r: soft(a, r)
    pore = wrap(noise, 1.5) - wrap(noise, 4.5)
    out.append(np.clip(-pore / pore.std() * .5 - .15, 0, 1))
    save("hairs.png", np.stack(out, -1))


# The eyebrows of each face: half their height in millimetres near the nose and at the arch, how much they arch, how thick the hair stands, how upright the
# first hairs grow, in degrees, and over what share of the brow it begins.
BROWS = [(3.2, 2.8, .1, 1.1, 62, .16), (3.5, 3.2, .2, 1.66, 40, .1), (3.5, 3.2, 0, 1.62, 40, .12), (3.9, 3.5, 0, 1.79, 34, .12), (2.6, 2.7, .1, 1.18, 70, .22), (2.8, 2.5, .3, 1.1, 45, .2),
         (2.5, 2.5, .1, 1.1, 30, .26), (3.7, 2.7, .1, 1.24, 55, .14), (2.2, 2.3, .2, 1.1, 25, .18), (3.1, 3.2, .1, 1.1, 60, .24), (3.1, 2.6, 0, 1.1, 38, .15), (3.7, 3.3, .2, 1.51, 66, .2)]


def brows():
    """Twelve eyebrows from the nose outwards, drawn hair by hair on 46 by 13 mm each, and the lashes in the rows below."""
    sheet, chance = Image.new("L", (1024, 1024)), np.random.default_rng(8)
    wide, high, fine = 512, 128, 4
    along, across = wide * fine / 46, high * fine / 13
    for number, (inner, arch, bow, dense, stand, begin) in enumerate(BROWS):
        cell = Image.new("L", (wide * fine, high * fine))
        pen = ImageDraw.Draw(cell)
        for _ in range(int(720 * dense)):
            t, s = chance.random() ** 1.05, chance.uniform(-1, .8)
            # It begins softly, is fullest between the nose and the arch and runs out in a point.
            half = np.interp(t, (0, begin, .32, .60, 1), (inner * .55, inner * .9, inner, arch, .35))
            if chance.random() > np.interp(t, (0, begin * .5, begin * 1.4, .8, 1), (.06, .30, 1, 1, .6)):
                continue
            x, y = 3 + 39 * t + chance.normal(0, .5), s * half + bow * math.sin(math.pi * min(t / .62, 1) / 2) - bow / 2
            # At the nose the hairs stand up. Further out the lower ones rise and the upper ones fall, so that they meet in the line of the brow.
            angle = math.radians(np.interp(t, (0, .12, .35, 1), (stand + 12, stand, 18, 2)) - s * np.interp(t, (.05, .35), (6, 22)) + chance.normal(0, np.interp(t, (0, .3), (17, 7))))
            length = chance.uniform(.6, 1.15) * np.interp(t, (0, .2, 1), (2.8, 5.0, 4.0))
            bright = int(chance.uniform(120, 255) * np.interp(t, (0, begin * 1.5), (.55, 1)))
            for step, width in enumerate((4, 4, 3, 3, 2)):
                to = x + math.cos(angle) * length / 5, y + math.sin(angle) * length / 5
                pen.line([(x * along, high * fine / 2 - y * across), (to[0] * along, high * fine / 2 - to[1] * across)], int(bright * (1 - .12 * step)), width)
                x, y = to
                angle -= math.radians(5)
        sheet.paste(cell.resize((wide, high), Image.LANCZOS), (number % 2 * wide, number // 2 * high))
    # Lashes on 45 by 10 mm in the last row, the upper ones in its upper half. A man has some ninety of 8 to 10 mm above and seventy of 6 to 8 mm below. They grow in
    # small tufts, thin out towards the nose and lean outwards.
    cell = Image.new("L", (1024, 1024))
    pen = ImageDraw.Draw(cell)
    for count, foot, reach, dark in ((130, 508, 330, 235), (50, 1020, 170, 80)):
        for _ in range(count):
            t = chance.random() ** .85
            x, lean = 24 + 976 * (t + math.sin(t * 95) * .006), math.radians(chance.normal(90 - 34 * (t - .35), 8))
            length, y = reach * chance.uniform(.55, 1) * np.interp(t, (0, .25, .8, 1), (.45, .85, .80, .30)), foot
            for step in range(8):
                to = x + math.cos(lean) * length / 8, y - math.sin(lean) * length / 8
                pen.line([(x, y), to], dark, max(1, round(9 * (1 - step / 8.5))))
                (x, y), lean = to, lean - math.radians(4)
    sheet.paste(cell.resize((256, 256), Image.LANCZOS), (0, 768))
    sheet.save(OUT / "brows.png")


# The kit sheet: see kit.py.
SIZE = 2048
PX = SIZE / kit.SPAN


def spot(x, z, back=False):
    """Sheet pixel of a point x metres to the player's right and z metres above the ground."""
    u, v = kit.torso(x, z, back)
    return u * SIZE, (1 - v) * SIZE


class Sheet:
    """Masks: red the second colour, green the trim, blue the print."""
    def __init__(self):
        self.mask = [Image.new("L", (SIZE * 2, SIZE * 2)) for _ in range(3)]
        self.draw = [ImageDraw.Draw(m) for m in self.mask]

    def polygon(self, layer, points, value=255):
        self.draw[layer].polygon([(x * 2, y * 2) for x, y in points], fill=value)

    def both(self, layer, points, value=255, mirrored=False):
        """The same shape on the front and the back, and on both sides of the spine if mirrored."""
        for back in (False, True):
            for side in (1, -1) if mirrored else (1,):
                self.polygon(layer, [spot(x * side, z, back) for x, z in points], value)

    def line(self, layer, points, width, value=255, mirrored=False):
        for back in (False, True):
            for side in (1, -1) if mirrored else (1,):
                self.draw[layer].line([(x * 2, y * 2) for x, y in (spot(a * side, z, back) for a, z in points)], fill=value, width=int(width * PX * 2), joint="curve")

    def word(self, text, x, z, height, spacing=0):
        font = ImageFont.truetype(FONT, int(height * PX * 2 / .7))
        cx, cy = spot(x, z)
        width = sum(font.getlength(c) + spacing * 2 for c in text) - spacing * 2
        at = cx * 2 - width / 2
        for c in text:
            self.draw[2].text((at, cy * 2), c, font=font, fill=255, anchor="lm")
            at += font.getlength(c) + spacing * 2

    def sleeves(self, layer, a, b, value=255, long=False):
        """A band around both sleeves between two distances from the shoulder, in metres."""
        for j in (0, 1):
            (left, top), (right, bottom) = kit.sleeve(j, -4, a, long), kit.sleeve(j, 4, b, long)
            self.draw[layer].rectangle([max(left, .5 * j) * SIZE * 2, (1 - top) * SIZE * 2, min(right, .5 + .5 * j) * SIZE * 2 - 1, (1 - bottom) * SIZE * 2], fill=value)

    def collar(self, layer, a=0, b=1, value=255):
        """The collar between two shares of its height."""
        self.draw[layer].rectangle([0, (1 - kit.COLLAR - .034 * b) * SIZE * 2, SIZE * 2, (1 - kit.COLLAR - .034 * a) * SIZE * 2], fill=value)

    def maker(self):
        """The manufacturer's mark on the wearer's right breast: two rising bars, invented for this game."""
        for k in (0, 1):
            self.polygon(2, [spot(x, z) for x, z in ((.070 + .019 * k, 1.325), (.081 + .019 * k, 1.325), (.092 + .019 * k, 1.350), (.081 + .019 * k, 1.350))])

    def save(self, name):
        # Nothing lies hidden under the trim: picture compression would let it shine through.
        self.mask[0] = ImageChops.multiply(self.mask[0], ImageChops.invert(self.mask[1]))
        Image.merge("RGB", [m.resize((SIZE, SIZE), Image.LANCZOS) for m in self.mask]).save(OUT / name, optimize=True)


def kits():
    # Harbour: navy shoulders with a pale piping, navy flanks, and tonal waves that rise towards the chest.
    s = Sheet()
    for i in range(20):
        z0 = .84 + i * .036
        wave = [(x / 100, z0 + .009 * math.sin(x * .30 + i * .9)) for x in range(-32, 33)]
        s.both(0, wave + [(x, z + .005 + .0009 * i) for x, z in reversed(wave)], 46 + 4 * i)
    yoke = [(0, 1.475), (.10, 1.462), (.175, 1.425), (.32, 1.40), (.32, 1.70), (0, 1.70)]
    s.both(1, yoke, mirrored=True)
    s.line(2, yoke[:4], .005, mirrored=True)
    s.both(1, [(.155, .80), (.170, 1.05), (.205, 1.32), (.40, 1.32), (.40, .80)], mirrored=True)
    s.sleeves(1, 0, .040)
    s.sleeves(2, .040, .045)
    s.sleeves(1, .262, .60)
    s.collar(1)
    s.collar(2, .55, .72)
    s.maker()
    s.word("NORTHGATE", 0, 1.205, .037, 7)
    s.save("kit0.png")
    # Atlas: a sash from the right shoulder, edged in the dark red of the collar. Backs stay plain behind the name and number.
    s = Sheet()
    for k in range(-24, 25):
        s.both(1, [(k * .0135 - .0009, .80), (k * .0135 + .0009, .80), (k * .0135 + .0009, 1.70), (k * .0135 - .0009, 1.70)], 70)
    for layer, grow, value in ((1, .010, 255), (0, 0, 255), (1, 0, 0)):
        s.polygon(layer, [spot(x, z) for x, z in ((.34, 1.66 + grow), (.34, 1.51 - grow), (-.34, .985 - grow), (-.34, 1.135 + grow))], value)
    s.sleeves(1, .245, .60)
    s.sleeves(0, .252, .264)
    s.collar(0)
    s.collar(1, .5, 1)
    s.maker()
    s.word("VOLTRA", 0, 1.195, .052, 8)
    s.save("kit1.png")
    # Union: black sleeves and flanks on yellow, with stripes one shade darker.
    s = Sheet()
    for k in range(-4, 5):
        x = k * .062
        s.both(0, [(x - .0155, .80), (x + .0155, .80), (x + .0155, 1.70), (x - .0155, 1.70)], 26)
        for e in (-1, 1):
            s.both(0, [(x + e * .0155 - .001, .80), (x + e * .0155 + .001, .80), (x + e * .0155 + .001, 1.70), (x + e * .0155 - .001, 1.70)], 150)
    s.both(1, [(.150, .80), (.176, .95), (.196, 1.33), (.40, 1.33), (.40, .80)], mirrored=True)
    s.sleeves(1, 0, .60)
    s.sleeves(1, .236, .244, 0)
    s.sleeves(1, .252, .260, 0)
    s.collar(1)
    s.maker()
    s.word("MERIDIAN", 0, 1.205, .041, 7)
    s.save("kit2.png")
    # Rovers: one broad hoop across the chest between two thin ones, which ends at the side seams.
    s = Sheet()
    for z in range(0, 30):
        s.both(1, [(-.4, .84 + z * .020), (.4, .84 + z * .020), (.4, .8465 + z * .020), (-.4, .8465 + z * .020)], int(70 * (1 - z / 30)))
    hoop = lambda layer, a, b, value=255: s.polygon(layer, [spot(x, z) for x, z in ((-.4, a), (.4, a), (.4, b), (-.4, b))], value)
    hoop(1, 1.125, 1.285, 0)
    for a, b in ((1.140, 1.270), (1.112, 1.124), (1.286, 1.298)):
        hoop(0, a, b)
    s.sleeves(0, .238, .60)
    s.sleeves(1, .250, .262)
    s.collar(0)
    s.collar(1, 0, .4)
    s.maker()
    s.word("POLAR", 0, 1.205, .058, 10)
    s.save("kit3.png")
    # Goalkeepers: broken shards that thin out towards the hem, over a dark under layer.
    s = Sheet()
    rng = np.random.default_rng(3)
    for row in range(26):
        for col in range(-11, 12):
            z, x, w = 1.66 - row * .034, col * .040 + (row % 2) * .020, .040
            tone = int(max(0, 190 - row * 9 - rng.integers(0, 95)))
            s.both(0, [(x, z), (x + w, z), (x + w / 2 + rng.uniform(-.006, .006), z - .034)], tone)
    s.both(1, [(.165, .80), (.182, 1.05), (.205, 1.32), (.40, 1.32), (.40, .80)], mirrored=True)
    s.sleeves(1, .165, 1.2, long=True)
    s.sleeves(1, .262, .275)
    s.collar(1)
    s.maker()
    s.word("KICK OFF", 0, 1.205, .039, 7)
    s.save("kit4.png")


def boots(size=512):
    """Original boot design on the trainers' unwrap: red the two-tone heel, green the sole, blue laces and stitching."""
    y, x = np.mgrid[0:size, 0:size] / size
    sole = (x > .24) & (y < .30)
    upper = ~sole & (y > .24)
    d = np.hypot(x - .50, y - .97)
    # The accent colour starts at the heel and breaks up towards the toe.
    grain = np.sin(x * 210 + y * 60) * np.sin(y * 230 - x * 40)
    heel = upper * np.clip(ramp(.34, .50, d) + ramp(.24, .44, d) * (1 - ramp(.40, .52, d)) * np.clip(grain * 2, -.6, .6), 0, 1)
    laces = upper * (np.abs(x - .5) < .055) * (y > .50) * (y < .80) * (np.sin(y * 150) > .1)
    save("boots.png", np.stack((heel, sole.astype(float), laces.astype(float)), -1))


def concrete(size=1024):
    """Seamless wear in three scales: red broad clouds, green streaks and stains, blue pores and grit."""
    rng = np.random.default_rng(9)
    f = np.fft.fftfreq(size)[:, None], np.fft.rfftfreq(size)[None]

    def field(low, high, stretch=1., power=1.6):
        r = np.hypot(f[0] / stretch, f[1]) * size
        band = np.where((r >= low) & (r <= high), 1 / np.maximum(r, 1) ** power, 0)
        a = np.fft.irfft2(np.fft.rfft2(rng.normal(size=(size, size))) * band, (size, size))
        return np.clip(.5 + (a - a.mean()) / a.std() * .19, 0, 1)
    save("concrete.jpg", np.stack((field(1, 60), field(2, 200, .16, 1.2), field(60, 480, 1, .5)), -1), quality=90)


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    hairs(), brows(), kits(), boots(), concrete()
    print(sum(f.stat().st_size for f in OUT.iterdir() if f.suffix in (".png", ".jpg")) // 1024, "KiB")
