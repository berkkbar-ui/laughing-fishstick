"""Paints the footballers' textures from the CC0 MakeHuman assets and draws the original club kits.

Needs numpy and Pillow: python tools/blender/textures.py. Writes godot/textures. folds.py, crowd.py and grass.py write the rest.
"""
import math
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
import human, kit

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


def skins(size=2048):
    """Six skin tones, and masks of the cropped scalp (red), the beard (green) and the lips (blue)."""
    first, second, third, dark, older, darker = (load(f"skins/{path}.png", size) for path in (
        "young_caucasian_male/young_lightskinned_male_diffuse", "young_caucasian_male2/young_lightskinned_male_diffuse2", "young_asian_male/young_lightskinned_male_diffuse3",
        "young_african_male/young_darkskinned_male_diffuse", "middleage_caucasian_male/middleage_lightskinned_male_diffuse", "middleage_african_male/middleage_darkskinned_male_diffuse"))
    light = first
    y, x = np.mgrid[0:size, 0:size] / size
    # The head lies on the right edge. The dark skin's painted crop is far darker than its face.
    head = ramp(.62, .64, x) * ramp(.16, .19, y) * (1 - ramp(.846, .85, y))
    dy = np.abs(y - .516)
    scalp = head * (1 - ramp(.10, .21, blur(dark.mean(2), 4))) * np.clip(ramp(.10, .125, dy) + 1 - ramp(.785, .80, x), 0, 1)
    # The painted hairline leaves the temples bare. Draw one across the forehead, down the temples and in front of the ears.
    noise = np.random.default_rng(5).random((size, size))
    ragged = soft(noise, 5)
    ragged = (ragged - ragged.mean()) / ragged.std() * .0022
    line = np.interp(dy, (0, .02, .045, .062, .076, .088, .097, .104, .112, .118), (.777, .778, .781, .787, .799, .815, .833, .843, .846, .838))
    scalp = np.where(dy < .118, head * (1 - ramp(-.006, .006, x - line + ragged)), scalp)
    # The painting is thin above the ears. Close the gaps, or the skin shows through short hair.
    closed = Image.fromarray(np.clip(scalp * 255, 0, 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(41)).filter(ImageFilter.MinFilter(41))
    scalp = np.where(dy < .118, scalp, np.maximum(scalp, np.asarray(closed, float) / 255))
    # Red says how deep in the hair a place is. Over the forehead it rises within a centimetre, and above the ears and the nape, where a barber
    # tapers it, within four.
    # Only the head counts: fingers and hips lie right beside it on the sheet, and no hair must grow there.
    sheet, base = Image.new("L", (size, size)), human.base()
    throat = human.joint(base.v, "neck")[1]
    for corners, face, group in zip(base.faces, base.face_uv, base.groups):
        if group == "body" and base.v[list(corners), 1].mean() > throat:
            ImageDraw.Draw(sheet).polygon([(base.uv[i][0] * size, (1 - base.uv[i][1]) * size) for i in face], fill=1)
    # What lies beside the skin on the sheet does not count, and the seams of the painting are not to be trusted.
    skin, sure = np.asarray(sheet, float), np.asarray(sheet.filter(ImageFilter.MinFilter(31)), float)
    within = lambda a, r, known: soft(a * known, r * size / 2048) / np.maximum(soft(known, r * size / 2048), 1e-4)
    scalp = np.where(sure > 0, scalp, np.where(np.abs(x - .74) < .13, within(scalp, 14, sure), scalp))
    near = lambda r: within(scalp, r, skin)
    brow, taper = near(13), np.clip(near(58) * 1.55 - .55, 0, 1)
    depth = (brow + (np.minimum(taper, brow) - brow) * ramp(.092, .118, dy)) * np.asarray(sheet.filter(ImageFilter.MaxFilter(5)), float)
    lips = ramp(.045, .11, blur((light[..., 0] - light[..., 1]) - blur(light[..., 0] - light[..., 1], 80), 3)) * (np.hypot((x - .912) / .024, dy / .034) < 1)
    # The face lies sideways: mouth at (.912, .516), ears at .14 to each side, chin towards the right edge.
    cheek = np.interp(dy, (0, .03, .045, .075, .105, .12), (.930, .925, .900, .885, .850, .835))
    jaw = np.interp(dy, (0, .05, .09, .115, .125), (.966, .956, .928, .885, .84))
    beard = ramp(-.006, .008, x - cheek) * ramp(-.004, .012, jaw - x) * (1 - ramp(.110, .124, dy))
    moustache = ramp(.884, .890, x) * (1 - ramp(.897, .902, x)) * (1 - ramp(.030, .044, dy)) * ramp(.001, .005, dy)
    corners = ramp(.026, .034, dy) * (1 - ramp(.044, .054, dy)) * ramp(.884, .892, x) * (1 - ramp(.93, .94, x))
    beard = np.clip(beard + .9 * moustache + .8 * corners, 0, 1) * (1 - np.clip(lips * 2, 0, 1))
    grain = blur(noise, .8)
    grain = (grain - grain.mean()) / grain.std()
    save("skin_masks.png", np.stack((depth, np.clip(beard * (.75 + .25 * grain), 0, 1), np.clip(lips, 0, 1)), -1)[::2, ::2])

    def even(c, bare):
        """Calmer lips, and a scalp without the painted stubble: the game's shader adds the crop in the hair's colour."""
        c = c * (1 - .25 * lips[..., None]) + .25 * lips[..., None] * blur(c, 24)
        return c * (1 - scalp[..., None] * .75) + scalp[..., None] * .75 * np.array(bare)
    fair, sallow, golden = even(first * .7 + older * .3, (.80, .60, .47)), even(second, (.78, .60, .47)), even(third, (.76, .60, .46))
    deep, brown = even(dark, (.30, .19, .13)), even(dark * .5 + darker * .5, (.30, .19, .13))
    for i, (c, mix, gain, warm) in enumerate(((fair, 0, 1.0, 1.0), (sallow, .08, .99, 1.03), (golden, .30, .98, 1.05), (sallow, .55, 1.0, 1.05), (fair, .80, 1.02, 1.03), (deep, 1, 1.05, 1.0))):
        # Mix in linear light, where absorption adds up.
        c = np.exp(np.log(c ** 2.2 + .004) * (1 - mix) + np.log((brown if mix < 1 else deep) ** 2.2 + .004) * mix) ** (1 / 2.2) * gain
        save(f"skin{i}.jpg", c * np.array([warm, 1, 2 - warm]), quality=90)
    # Relief from the paint: creases and pores are darker than their surroundings at every scale.
    height = np.zeros((size, size))
    for c, share in ((older, .55), (first, .2), (darker, .45)):
        tone = np.log(c.mean(2) + .06)
        for near, far, gain in ((.8, 3, .9), (2.5, 9, 1.0), (7, 26, .7)):
            band = soft(tone, near) - soft(tone, far)
            height += np.clip(band, -.10, .06) * gain * share
    height += (soft(noise, .9) - soft(noise, 2.4)) * .05
    height *= 1 - scalp * .8
    dy, dx = np.gradient(height)
    n = np.stack((-dx * 9, -dy * -9, np.ones_like(dx)), -1)
    save("skin_normal.jpg", n / np.linalg.norm(n, axis=-1, keepdims=True) * .5 + .5, quality=88)


# The eyebrows of each face: half their height in millimetres near the nose and at the arch, how much they arch, and how thick the hair stands.
BROWS = [(2.5, 2.2, .3, .75), (2.7, 2.3, .4, 1.1), (1.9, 1.5, .1, .55), (3.0, 2.8, 0, 1.25), (2.2, 2.1, .2, .85), (2.1, 1.9, .6, .8),
         (1.8, 1.8, .2, .50), (2.8, 2.2, .3, 1.0), (1.7, 1.7, .4, .60), (2.6, 2.4, .2, 1.0), (2.3, 2.0, 0, .70), (2.9, 2.5, .4, 1.15)]


def brows():
    """Twelve eyebrows from the nose outwards, drawn hair by hair on 46 by 13 mm each, and the lashes in the rows below."""
    sheet, chance = Image.new("L", (1024, 1024)), np.random.default_rng(8)
    wide, high, fine = 512, 128, 4
    along, across = wide * fine / 46, high * fine / 13
    for number, (inner, arch, bow, dense) in enumerate(BROWS):
        cell = Image.new("L", (wide * fine, high * fine))
        pen = ImageDraw.Draw(cell)
        for _ in range(int(620 * dense)):
            t, s = chance.random() ** 1.15, chance.uniform(-1, .8)
            # It begins softly, is fullest between the nose and the arch and runs out in a point.
            half = np.interp(t, (0, .08, .25, .60, 1), (inner * .75, inner, inner, arch, .35))
            if chance.random() > np.interp(t, (0, .10, .8, 1), (.35, 1, 1, .7)):
                continue
            x, y = 3 + 39 * t, s * half + bow * math.sin(math.pi * min(t / .62, 1) / 2) - bow / 2
            # At the nose the hairs stand up. Further out the lower ones rise and the upper ones fall, so that they meet in the line of the brow.
            angle = math.radians(np.interp(t, (0, .12, .35, 1), (82, 52, 18, 2)) - s * np.interp(t, (.05, .35), (6, 22)) + chance.normal(0, 7))
            length, bright = chance.uniform(.7, 1.15) * np.interp(t, (0, .2, 1), (4.2, 5.6, 4.0)), int(chance.uniform(130, 255))
            for step, width in enumerate((5, 5, 4, 3, 2)):
                to = x + math.cos(angle) * length / 5, y + math.sin(angle) * length / 5
                pen.line([(x * along, high * fine / 2 - y * across), (to[0] * along, high * fine / 2 - to[1] * across)], int(bright * (1 - .12 * step)), width)
                x, y = to
                angle -= math.radians(5)
        sheet.paste(cell.resize((wide, high), Image.LANCZOS), (number % 2 * wide, number // 2 * high))
    sheet.paste(Image.open(PACK / "eyelashes/eyelashes01/eyelashes01.png").convert("RGBA").getchannel("A").resize((256, 256), Image.LANCZOS), (0, 768))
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
    skins(), brows(), kits(), boots(), concrete()
    print(sum(f.stat().st_size for f in OUT.iterdir() if f.suffix in (".png", ".jpg")) // 1024, "KiB")
