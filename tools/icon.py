"""Draws godot/icon.png: the ball of the game on the colours of its menus. Needs numpy and pillow."""
import pathlib

import numpy as np
from PIL import Image

SIZE, FINE = 512, 3
n = SIZE * FINE
y, x = np.mgrid[0:n, 0:n] / n * 2 - 1
paint = np.zeros((n, n, 4))


def over(mask, colour):
    a = np.clip(mask, 0, 1)[..., None]
    paint[..., :3] = paint[..., :3] * (1 - a) + np.asarray(colour) * a
    paint[..., 3:] = np.maximum(paint[..., 3:], a)


def rgb(text):
    return np.array([int(text[i:i + 2], 16) / 255 for i in (0, 2, 4)])


# A dark tile with round corners, and the slanted bar that marks every title in the game.
corner = np.hypot(np.maximum(np.abs(x) - .68, 0), np.maximum(np.abs(y) - .68, 0)) < .27
over(corner, rgb("0d1733"))
slant = x + y * .32
over(corner & (slant > -.98) & (slant < -.62), rgb("35e0a1"))
over(corner & (slant > .62) & (slant < .98), rgb("1f5fc4"))

# The ball: a truncated icosahedron. Whoever is nearest among the centres of its 12 pentagons and 20 hexagons owns a spot.
phi = (1 + 5 ** .5) / 2
five = np.array([p for a in (-1, 1) for b in (-phi, phi) for p in ((0, a, b), (a, b, 0), (b, 0, a))], float)
five /= np.linalg.norm(five[0])
six = np.array([a + b + c for i, a in enumerate(five) for j, b in enumerate(five[:i]) for c in five[:j] if min(a @ b, b @ c, a @ c) > .4])
six /= np.linalg.norm(six, axis=1)[:, None]
R = .70
u, v = x / R, y / R
r2 = u * u + v * v
ball = r2 < 1
z = np.sqrt(np.clip(1 - r2, 0, 1))
tilt, turn = .35, .32
spot = np.stack([u, -v, z], -1)
spot = spot @ np.array([[1, 0, 0], [0, np.cos(tilt), -np.sin(tilt)], [0, np.sin(tilt), np.cos(tilt)]])
spot = spot @ np.array([[np.cos(turn), 0, np.sin(turn)], [0, 1, 0], [-np.sin(turn), 0, np.cos(turn)]])
# Each face is flat, and the pentagons lie a little further out than the hexagons.
cut = np.concatenate([spot @ five.T / 2.3274 * 2.2673, spot @ six.T], -1)
order = np.sort(cut, -1)
seam = order[..., -1] - order[..., -2] < .016
dark = cut.argmax(-1) < 12
light = np.array([-.45, .65, .62])
shade = np.clip(np.stack([u, -v, z], -1) @ (light / np.linalg.norm(light)), 0, 1)
tone = (.42 + .62 * shade)[..., None]
# Its shadow on the tile, then the ball.
soft = np.clip(1.25 - np.hypot(x - .03, y - .07) / R, 0, .25) * 2.2
over(corner * soft * ~ball, rgb("050914"))
face = np.where(dark[..., None], rgb("16233f"), rgb("f7f9ff"))
face = np.where(seam[..., None], rgb("8793ad"), face)
gloss = (np.clip(shade, 0, 1) ** 40 * .35)[..., None]
paint[ball] = np.concatenate([np.clip(face * tone + gloss, 0, 1), np.ones((n, n, 1))], -1)[ball]

# Average in light as it adds up, so that edges come out even.
small = paint.reshape(SIZE, FINE, SIZE, FINE, 4)
alpha = small[..., 3:].mean((1, 3))
colour = (small[..., :3] ** 2.2 * small[..., 3:]).mean((1, 3)) / np.maximum(alpha, 1e-6)
out = np.concatenate([colour ** (1 / 2.2), alpha], -1)
Image.fromarray((out * 255 + .5).astype(np.uint8)).save(pathlib.Path(__file__).parent.parent / "godot" / "icon.png")
