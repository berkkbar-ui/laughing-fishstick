"""Paints the footballers' textures from the CC0 MakeHuman assets and draws the original club kits.

Needs numpy and Pillow: python tools/blender/textures.py. Writes godot/textures.
"""
import math
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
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


def ramp(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def skins(size=1024):
    """Six skin tones, and masks of the cropped scalp (red), the beard (green) and the lips (blue)."""
    light, dark = load("skins/young_caucasian_male/young_lightskinned_male_diffuse.png", size), load("skins/young_african_male/young_darkskinned_male_diffuse.png", size)
    y, x = np.mgrid[0:size, 0:size] / size
    # The head lies on the right edge. The dark skin's painted crop is far darker than its face.
    head = ramp(.62, .64, x) * ramp(.16, .19, y) * (1 - ramp(.846, .85, y))
    dy = np.abs(y - .516)
    scalp = head * (1 - ramp(.10, .21, blur(dark.mean(2), 2))) * np.clip(ramp(.10, .125, dy) + 1 - ramp(.785, .80, x), 0, 1)
    lips = ramp(.045, .11, blur((light[..., 0] - light[..., 1]) - blur(light[..., 0] - light[..., 1], 40), 1.5)) * (np.hypot((x - .912) / .024, dy / .034) < 1)
    # The face lies sideways: mouth at (.912, .516), ears at .14 to each side, chin towards the right edge.
    cheek = np.interp(dy, (0, .03, .045, .075, .105, .12), (.930, .925, .900, .885, .850, .835))
    jaw = np.interp(dy, (0, .05, .09, .115, .125), (.966, .956, .928, .885, .84))
    beard = ramp(-.006, .008, x - cheek) * ramp(-.004, .012, jaw - x) * (1 - ramp(.110, .124, dy))
    moustache = ramp(.884, .890, x) * (1 - ramp(.897, .902, x)) * (1 - ramp(.030, .044, dy)) * ramp(.001, .005, dy)
    corners = ramp(.026, .034, dy) * (1 - ramp(.044, .054, dy)) * ramp(.884, .892, x) * (1 - ramp(.93, .94, x))
    beard = np.clip(beard + .9 * moustache + .8 * corners, 0, 1) * (1 - np.clip(lips * 2, 0, 1))
    noise = np.random.default_rng(5).random((size, size))
    grain = blur(noise, .8)
    grain = (grain - grain.mean()) / grain.std()
    save("skin_masks.png", np.stack((scalp, np.clip(beard * (.75 + .25 * grain), 0, 1), np.clip(lips, 0, 1)), -1))
    even = light * (1 - .25 * lips[..., None]) + .25 * lips[..., None] * blur(light, 12)
    # The light skin's scalp is painted with stubble. Even it out: the game's shader adds the crop in the hair's colour.
    bald = scalp[..., None] * .55
    even = even * (1 - bald) + bald * np.array([.80, .60, .47])
    dark_even = dark * (1 - scalp[..., None] * .75) + scalp[..., None] * .75 * np.array([.30, .19, .13])
    for i, (mix, gain, warm) in enumerate(((0, 1.0, 1.0), (.10, .97, 1.03), (.32, .98, 1.05), (.55, 1.0, 1.05), (.80, 1.02, 1.03), (1, .92, 1.0))):
        # Mix in linear light, where absorption adds up.
        c = np.exp(np.log(even ** 2.2 + .004) * (1 - mix) + np.log(dark_even ** 2.2 + .004) * mix) ** (1 / 2.2) * gain
        c = c * np.array([warm, 1, 2 - warm])
        save(f"skin{i}.jpg", c, quality=90)


def hair():
    """Grey hair with coverage in alpha. The game tints it."""
    for name, path in dict(short01="hair/short01/short01_diffuse.png", short02="hair/short02/short02_diffuse.png", short04="hair/short04/short04_diffuse.png", afro01="hair/afro01/afro_diffuse.png").items():
        a = load(path, 1024, "RGBA")
        grey = a[..., :3].mean(2)
        solid = a[..., 3] > .5
        low, high = np.percentile(grey[solid], (3, 98))
        grey = np.clip((grey - low) / (high - low), 0, 1) * .75 + .25
        # Bleed colour under the transparent edge so that mipmaps do not turn dark.
        w = solid.astype(float)
        fill = blur(grey * w, 6) / np.maximum(blur(w, 6), .02)
        grey = np.where(solid, grey, np.clip(fill, .2, 1))
        im = Image.fromarray((np.stack((grey, a[..., 3]), -1) * 255).astype(np.uint8), "LA").resize((512, 512), Image.LANCZOS)
        im.save(OUT / f"hair_{name}.png")
    sheet = Image.new("L", (1024, 512))
    for i in range(10):
        a = Image.open(PACK / f"eyebrows/eyebrow{i + 1:03d}/eyebrow{i + 1:03d}.png").convert("RGBA").getchannel("A").resize((204, 204), Image.LANCZOS)
        sheet.paste(a, (i % 5 * 205, i // 5 * 256))
    sheet.save(OUT / "brows.png")


def eyes():
    out = Image.new("RGB", (1024, 256))
    for i, name in enumerate(("brown", "brownlight", "green", "blue")):
        out.paste(Image.open(PACK / f"eyes/materials/{name}_eye.png").convert("RGB").resize((256, 256), Image.LANCZOS), (i * 256, 0))
    out.save(OUT / "eyes.jpg", quality=92)


def folds(size=1024):
    """Cloth folds: normal in red and green, occlusion in blue."""
    n = load("clothes/male_casualsuit06/male_casualsuit06_normal.png", size)
    ao = load("clothes/male_casualsuit06/male_casualsuit06_ao.png", size, "L")
    save("folds.png", np.stack((n[..., 0], n[..., 1], ao), -1))


# The kit sheet covers 1.1 m: front on the left half, back on the right, sleeves in the strip below. See footballer.py.
SIZE = 1024
PX = SIZE / 1.1


def spot(x, z, back=False):
    """Sheet pixel of a point x metres to the player's right and z metres above the ground."""
    u = .75 + x / 1.1 if back else .25 - x / 1.1
    return u * SIZE, (1 - ((z - .80) / 1.1 + .36)) * SIZE


class Sheet:
    """Masks: red the second colour, green the trim, blue the print."""
    def __init__(self):
        self.mask = [Image.new("L", (SIZE * 2, SIZE * 2)) for _ in range(3)]
        self.draw = [ImageDraw.Draw(m) for m in self.mask]

    def polygon(self, layer, points, value=255):
        self.draw[layer].polygon([(x * 2, y * 2) for x, y in points], fill=value)

    def both(self, layer, points, value=255):
        for back in (False, True):
            self.polygon(layer, [spot(x, z, back) for x, z in points], value)

    def word(self, layer, text, x, z, height, back=False, spacing=0):
        font = ImageFont.truetype(FONT, int(height * PX * 2 / .7))
        cx, cy = spot(x, z, back)
        width = sum(font.getlength(c) + spacing * 2 for c in text) - spacing * 2
        at = cx * 2 - width / 2
        for c in text:
            self.draw[layer].text((at, cy * 2), c, font=font, fill=255, anchor="lm")
            at += font.getlength(c) + spacing * 2

    def sleeves(self, layer, a, b, value=255):
        """A band around both sleeves between two distances from the shoulder, in metres."""
        for j in (0, 1):
            u = .25 + .5 * j
            self.draw[layer].rectangle([(u - .25) * SIZE * 2, (1 - (.30 - a / 1.1)) * SIZE * 2, (u + .25) * SIZE * 2, (1 - (.30 - b / 1.1)) * SIZE * 2], fill=value)

    def save(self, name):
        Image.merge("RGB", [m.resize((SIZE, SIZE), Image.LANCZOS) for m in self.mask]).save(OUT / name)


def crest(s, kind):
    """Invented club crests on the wearer's left breast."""
    x, z = -.085, 1.335
    cx, cy = spot(x, z)
    r = .030 * PX
    d = s.draw[2]
    p = lambda pts: [((cx + a * r) * 2, (cy + b * r) * 2) for a, b in pts]
    if kind == 0:      # anchor in a shield
        d.polygon(p([(-1, -1.1), (1, -1.1), (1, .3), (0, 1.4), (-1, .3)]), fill=255)
        d.line(p([(0, -.8), (0, .8)]), fill=0, width=5)
        d.line(p([(-.45, -.45), (.45, -.45)]), fill=0, width=5)
        d.arc([*p([(-.65, -.5)])[0], *p([(.65, .85)])[0]], 20, 160, fill=0, width=5)
    elif kind == 1:    # globe
        d.ellipse([*p([(-1.1, -1.1)])[0], *p([(1.1, 1.1)])[0]], outline=255, width=6)
        d.ellipse([*p([(-.5, -1.1)])[0], *p([(.5, 1.1)])[0]], outline=255, width=4)
        d.line(p([(-1.1, 0), (1.1, 0)]), fill=255, width=4)
    elif kind == 2:    # interlocked bars
        d.polygon(p([(0, -1.4), (1.2, 0), (0, 1.4), (-1.2, 0)]), fill=255)
        d.rectangle([*p([(-.5, -.35)])[0], *p([(-.2, .35)])[0]], fill=0)
        d.rectangle([*p([(.2, -.35)])[0], *p([(.5, .35)])[0]], fill=0)
        d.rectangle([*p([(-.5, .1)])[0], *p([(.5, .35)])[0]], fill=0)
    elif kind == 3:    # compass star
        star = [(math.sin(k * math.pi / 4) * (1.4 if k % 2 == 0 else .42), -math.cos(k * math.pi / 4) * (1.4 if k % 2 == 0 else .42)) for k in range(8)]
        d.polygon(p(star), fill=255)
    else:
        d.polygon(p([(-1, -1), (1, -1), (0, 1.2)]), fill=255)


def kits():
    collar = [(-.20, 1.60), (.20, 1.60), (.20, 1.505), (-.20, 1.505)]

    def common(s, kind, sponsor, height=.052):
        s.sleeves(1, .155, .60)
        crest(s, kind)
        s.word(2, sponsor, 0, 1.225, height, spacing=5)
        # Manufacturer's mark: two rising bars, invented for this game.
        for k in (0, 1):
            s.polygon(2, [spot(x, z) for x, z in ((.075 + .022 * k, 1.322), (.088 + .022 * k, 1.322), (.100 + .022 * k, 1.352), (.087 + .022 * k, 1.352))])

    # Harbour: tonal waves across the chest and dark side panels.
    s = Sheet()
    for i in range(12):
        z0 = .90 + i * .055
        line = [(x / 100, z0 + .012 * math.sin(x * .32 + i * .8)) for x in range(-32, 33, 2)]
        s.both(0, line + [(x, z + .010 + .0016 * i) for x, z in reversed(line)], 120)
    for side in (-1, 1):
        s.both(1, [(side * .19, .90), (side * .40, .90), (side * .40, 1.30), (side * .235, 1.30)], 255)
    common(s, 0, "HARBOUR", .044)
    s.save("kit0.png")
    # Atlas: a broad sash.
    s = Sheet()
    for back in (False, True):
        s.polygon(0, [spot(x, z, back) for x, z in ((.34, 1.52), (.34, 1.36), (-.34, .93), (-.34, 1.09))])
    common(s, 1, "ATLAS", .062)
    s.save("kit1.png")
    # Union: vertical stripes.
    s = Sheet()
    for k in range(-4, 5):
        if k % 2:
            s.both(0, [(k * .064 - .032, .85), (k * .064 + .032, .85), (k * .064 + .032, 1.56), (k * .064 - .032, 1.56)])
    s.polygon(0, [spot(x, z, True) for x, z in ((-.135, 1.03), (.135, 1.03), (.135, 1.43), (-.135, 1.43))], 0)
    common(s, 2, "UNION", .060)
    s.save("kit2.png")
    # Rovers: hoops fading out towards the hem.
    s = Sheet()
    for k in range(7):
        z = 1.40 - k * .075
        s.both(0, [(-.42, z), (.42, z), (.42, z - .040 + k * .0035), (-.42, z - .040 + k * .0035)], 255 - k * 26)
    s.sleeves(0, .05, .09)
    common(s, 3, "ROVERS", .048)
    s.save("kit3.png")
    # Goalkeepers: a faceted fade from the shoulders.
    s = Sheet()
    rng = np.random.default_rng(3)
    for row in range(16):
        for col in range(-8, 9):
            z, x = 1.56 - row * .045, col * .052 + (row % 2) * .026
            s.both(0, [(x, z), (x + .052, z), (x + .026, z - .045)], int(max(0, 235 - row * 19 - rng.integers(0, 50))))
    common(s, 4, "KICK OFF", .042)
    s.save("kit4.png")


def boots(size=512):
    """Original boot design on the trainers' unwrap: red accent, green sole, blue laces and stitching shade."""
    shade = load("clothes/shoes05/shoes05_diffuse.png", size).mean(2)
    y, x = np.mgrid[0:size, 0:size] / size
    sole = (x > .24) & (y < .30)
    upper = ~sole & (y > .24)
    d = np.hypot(x - .50, y - .97)
    accent = upper * ramp(.30, .31, d) * (1 - ramp(.36, .37, d)) + upper * ramp(.405, .415, d) * (1 - ramp(.43, .44, d))
    laces = upper * (np.abs(x - .5) < .055) * (y > .50) * (y < .80) * (np.sin(y * 150) > .1)
    save("boots.png", np.stack((np.clip(accent, 0, 1), sole.astype(float), laces.astype(float)), -1))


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
    skins(), hair(), eyes(), folds(), kits(), boots(), concrete()
    print(sum(f.stat().st_size for f in OUT.iterdir() if f.suffix in (".png", ".jpg")) // 1024, "KiB")
