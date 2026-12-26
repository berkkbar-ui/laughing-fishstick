"""Draws what stands behind the pages of the menus: a stadium at night, far out of focus, with its floodlights above and the grass in front.

    python backdrop.py          needs numpy, scipy and pillow

Writes godot/textures/backdrop.webp. The middle two thirds of it fill a screen of 16 to 9, the rest is there for screens of other shapes.
"""
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter as blur

OUT = Path(__file__).resolve().parents[2] / "godot" / "textures" / "backdrop.webp"
W, H = 1920, 1080
# Where the grass begins and where the lamps hang, in rows of the picture.
TURF, LAMPS = 700, 212


def mix(a, b, t):
    return np.asarray(a, float) * (1 - t) + np.asarray(b, float) * t


def draw():
    rng = np.random.default_rng(18)
    y, x = np.mgrid[0:H, 0:W].astype(float)
    # Violet dusk under the roof, lighter towards the lamps.
    t = np.clip((y - LAMPS) / (TURF - LAMPS), 0, 1)[..., None]
    picture = mix((.33, .34, .54), (.10, .10, .23), t ** .6)
    # The crowd in two tiers: specks of every brightness, and the walkway between them.
    specks = rng.random((H // 6, W // 6, 1)) ** 3 * (.6 + .8 * rng.random((H // 6, W // 6, 3)))
    crowd = np.repeat(np.repeat(specks, 6, 0), 6, 1)
    crowd = blur(crowd, (5, 5, 0)) - .2
    stand = ((y > 330) & (y < 640))[..., None]
    picture += crowd * stand * .5 * (1 - .5 * t)
    for top, high, light in ((478, 16, .10), (640, 46, .05)):
        picture += np.exp(-((y - top - high / 2) / high) ** 4)[..., None] * np.array((light, light * 1.05, light * 1.6))
    # Boards along the touchline.
    board = np.exp(-((y - 664) / 20) ** 8)[..., None]
    panel = (.5 + .5 * np.sign(np.sin(x / W * 2 * np.pi * 9 + .7)))[..., None]
    picture = picture * (1 - board * .8) + board * .8 * mix((.16, .15, .42), (.45, .48, .72), panel * .7)
    picture = blur(picture, (11, 11, 0))
    # Lamps in a row, as round spots, and their beams falling into the stadium.
    glow = np.zeros((H, W))
    for i in range(27):
        at = (i + .5) / 27 * W
        spot = np.hypot(x - at, (y - LAMPS + 24 * np.cos((at / W - .5) * 3)) * 1.05)
        glow += np.clip((24 - spot) / 9, 0, 1) * rng.choice((.95, .8, .55, .3), p=(.5, .25, .15, .1))
    glow = blur(glow, 6)
    haze = blur(glow, (46, 70)) * 2 + blur(glow, (130, 170)) * 1.5
    beam = np.zeros((H, W))
    for at, lean, wide in ((.16, .30, .05), (.33, .13, .06), (.5, 0, .10), (.67, -.13, .06), (.84, -.30, .05)):
        down = np.clip((y - LAMPS) / H, 0, 1)
        beam += np.exp(-((x / W - at - lean * down) / (wide * (.5 + 1.8 * down))) ** 2) * np.exp(-down * 3.4) * (y > LAMPS)
    picture += (haze + blur(beam, 18) * .34)[..., None] * np.array((.86, .90, 1.0)) + glow[..., None]
    # Grass: mown in stripes that run to the far side, brighter where the light falls, its blades sharper the nearer they are.
    depth = np.clip((y - TURF) / (H - TURF), 0, 1)
    away = 1 / (.12 + depth)
    stripe = .5 + .5 * np.tanh(6 * np.sin((x / W - .5) * away * 9))
    turf = mix((.13, .27, .08), (.19, .36, .10), stripe[..., None]) * (1.25 - .75 * depth)[..., None]
    turf *= (.62 + .62 * np.exp(-((x / W - .5) / .34) ** 2))[..., None]
    fine = rng.normal(size=(H, W))
    blades = blur(fine, (7, 1.1)) * 9 * depth ** 1.2 + blur(fine, (3, 1.6)) * 3 * depth
    turf *= (1 + .26 * blades)[..., None]
    soft = blur(turf, (6, 6, 0))
    turf = soft + (turf - soft) * np.clip((depth - .2) * 1.8, 0, 1)[..., None]
    edge = np.clip((y - TURF + 14) / 28, 0, 1)[..., None]
    picture = picture * (1 - edge) + turf * edge
    # Darker towards the rim, so that what is written there can be read.
    rim = 1 - .42 * np.clip(np.hypot((x / W - .5) * 1.5, (y / H - .47) * 1.5) - .3, 0, 1) ** 1.3
    picture *= rim[..., None]
    picture += rng.normal(size=(H, W, 1)) * .006
    return np.clip(picture, 0, 1)


if __name__ == "__main__":
    Image.fromarray((draw() * 255 + .5).astype(np.uint8)).save(OUT, quality=88, method=6)
