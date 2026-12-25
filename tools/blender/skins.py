"""The sheets of the skin: what the blood, the pigment and the relief of a head look like, on the unwrap of the scanned heads, and one sheet for bare limbs.

    python skins.py        writes head_maps.png, head_masks.png, head_relief.png and limbs.jpg to godot/textures

The colour of each man is made in skin.gdshader from how much melanin and blood he has (optics.py). The sheets only say where there is more or less of either,
so that one set serves everybody. Distances are millimetres on the mean head, seen from the middle between his eyes: x to his left, y up, z forward.
"""
import bpy  # brings mathutils
import numpy as np
from concurrent.futures import ThreadPoolExecutor
from functools import cache
from PIL import Image, ImageFilter
import heads
from human import PACK
from textures import ramp, save, soft

SIZE = 2048
# The face takes the upper three quarters of the sheet, where a dot is .16 mm. Skull and neck share the strip below.
FACE_HIGH, BACK_WIDE = .75, .60


def place(tile, uv):
    """From the model's two tiles, one for the face and one for the back of the head and the neck, to the sheet. V counts upwards."""
    u, v = uv[..., 0] - tile, uv[..., 1]
    return np.stack((u * np.where(tile == 0, 1, BACK_WIDE), np.where(tile == 0, 1 - FACE_HIGH + v * FACE_HIGH, v * (1 - FACE_HIGH) * .985)), -1)


@cache
def unwrap():
    """The corner of each skin polygon on the sheet, and which tile it came from."""
    m = heads.model()
    corner = m["uv"][m["corners"][:heads.SKIN]]
    tile = (corner[..., 0].mean(1) > 1).astype(int)[:, None].repeat(4, 1)
    return place(tile, corner), tile[:, 0]


def centre(v):
    """Heads seen from the middle between the eyes."""
    return v - (v[slice(*heads.EYES[0])].mean(0) + v[slice(*heads.EYES[1])].mean(0)) / 2 * (0, 1, 1)


def bake(values, size=SIZE):
    """Values of the vertices spread over the sheet. What lies beside the skin gets the value of the nearest skin."""
    sheet, _ = unwrap()
    faces = heads.model()["faces"][:heads.SKIN]
    out, seen = np.zeros((size, size, values.shape[1]), np.float32), np.zeros((size, size), bool)
    for corners, at in zip(faces, sheet * (size, -size) + (0, size)):
        for pick in ((0, 1, 2), (0, 2, 3)) if corners[3] >= 0 else ((0, 1, 2),):
            p, q = at[list(pick)], values[corners[list(pick)]]
            (x0, y0), (x1, y1) = np.floor(p.min(0)).astype(int) - 1, np.ceil(p.max(0)).astype(int) + 1
            y, x = np.mgrid[max(y0, 0):min(y1, size), max(x0, 0):min(x1, size)]
            a, b, c = p
            area = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
            if abs(area) < 1e-9:
                continue
            s = ((x + .5 - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (y + .5 - a[1])) / area
            t = ((b[0] - a[0]) * (y + .5 - a[1]) - (x + .5 - a[0]) * (b[1] - a[1])) / area
            inside = (s >= -.02) & (t >= -.02) & (s + t <= 1.02)
            out[y[inside], x[inside]] = q[0] + s[inside][:, None] * (q[1] - q[0]) + t[inside][:, None] * (q[2] - q[0])
            seen[y[inside], x[inside]] = True
    from scipy.ndimage import distance_transform_edt
    near = distance_transform_edt(~seen, return_distances=False, return_indices=True)
    return out[near[0], near[1]], seen


# The hairline round the head, by the angle from straight ahead in degrees: how high it lies. Over the forehead 60 mm above the root of the nose (men of 18 to 25
# have 65 mm to it along the skin, PMC5878156), back at the temples, down as a sideburn to the middle of the ear, round the ear and low on the nape.
HAIRLINE = np.array([(0, 57), (14, 58), (28, 56), (38, 50), (46, 36), (52, 18), (57, 4), (63, -14), (72, -20), (80, -18), (92, 4), (104, 10), (113, -6), (122, -34), (135, -58), (155, -66), (180, -68)])
AXIS = -78              # the middle of the skull lies this far behind the eyes


def bearing(p):
    return np.degrees(np.abs(np.arctan2(p[..., 0], p[..., 2] - AXIS)))


def ears(p):
    """How far a place is from the ears, 0 on them: they stand out from the side of the head."""
    return np.maximum(np.hypot((p[..., 1] + 22) / 36, (p[..., 2] + 68) / 24), 0) * 30 - 30


def hair(p, ear):
    """How far inside the hairline a place lies, in millimetres along the head. ear is 1 on the ears."""
    line = np.interp(bearing(p), *HAIRLINE.T)
    slope = np.gradient(np.interp(np.arange(181), *HAIRLINE.T))[np.clip(bearing(p).astype(int), 0, 180)] / 1.45          # a degree is 1.45 mm on a skull of 83 mm
    return np.where(ear > .5, -9, (p[..., 1] - line) / np.sqrt(1 + slope ** 2))


# Where a beard begins on the cheek and ends on the throat, by the angle from straight ahead: from the corner of the mouth up to the sideburn, and below the jaw.
CHEEK = np.array([(0, -31), (4, -31), (9, -33), (13, -39), (17, -46), (24, -52), (34, -48), (46, -36), (56, -22), (64, -12), (75, -12)])
THROAT = np.array([(0, -132), (20, -128), (35, -116), (50, -98), (62, -72), (70, -46), (76, -24)])


def growth(p, n, lips):
    """How dense a beard grows, 0 to 1."""
    at = bearing(p)
    top, bottom = np.interp(at, *CHEEK.T), np.interp(at, *THROAT.T)
    soften = np.interp(at, (0, 14, 26, 60), (2, 3, 9, 6))
    full = ramp(-1, soften, top - p[..., 1]) * ramp(-4, 14, p[..., 1] - bottom) * (1 - ramp(70, 76, at))
    # Not on the red of the lips, thin beside the tuft under the lower one.
    bare = np.exp(-((np.abs(p[..., 0]) - 15) / 6) ** 2 - ((p[..., 1] + 88) / 6) ** 2)
    return full * (1 - np.clip(lips * 3, 0, 1)) * (1 - .6 * bare)


def outline(marks, count=160):
    """A closed smooth line through points (Catmull and Rom)."""
    p = np.asarray(marks)
    t = np.linspace(0, len(p), count, endpoint=False)
    i, f = t.astype(int), (t % 1)[:, None]
    a, b, c, d = (p[(i + k) % len(p)] for k in (-1, 0, 1, 2))
    return .5 * (2 * b + (c - a) * f + (2 * a - 5 * b + 4 * c - d) * f ** 2 + (3 * b - a - 3 * c + d) * f ** 3)


def distance(p, line):
    """How far points of the plane are inside a closed line, negative outside."""
    from matplotlib.path import Path
    out = np.full(len(p), 1e9)
    for a, b in zip(line, np.roll(line, -1, 0)):
        t = np.clip(((p - a) @ (b - a)) / max((b - a) @ (b - a), 1e-9), 0, 1)
        out = np.minimum(out, np.linalg.norm(p - a - t[:, None] * (b - a), axis=1))
    return np.where(Path(line).contains_points(p), out, -out)


def shelter(v, rays=96, reach=45):
    """How much of the sky above each vertex the head itself leaves free within a few centimetres, 0 to 1: nostrils, ears, the corners of the eyes."""
    from mathutils.bvhtree import BVHTree
    faces = heads.polygons(0, heads.SKIN)
    tree, n = BVHTree.FromPolygons(v.tolist(), faces), heads.normals(v, faces)
    chance = np.random.default_rng(1)
    ray = chance.normal(size=(rays, 3))
    ray /= np.linalg.norm(ray, axis=1, keepdims=True)
    free = np.ones(len(v))
    for i in np.unique([k for f in faces for k in f]):
        up = ray * np.sign(ray @ n[i])[:, None]
        weight = up @ n[i]
        hit = np.array([tree.ray_cast((v[i] + n[i] * .15).tolist(), r.tolist(), reach)[0] is None for r in up])
        free[i] = (weight * hit).sum() / weight.sum()
    return free


def cells(shape, apart, seed):
    """Distance to the nearest of scattered points, as a share of the mean distance between them: pores and the creases between them (Worley)."""
    from scipy.spatial import cKDTree
    chance = np.random.default_rng(seed)
    h, w = shape
    points = chance.random((int(h * w / apart ** 2), 2)) * (h, w)
    y, x = np.mgrid[:h, :w]
    far, _ = cKDTree(points).query(np.stack((y.ravel(), x.ravel()), 1), k=2, workers=-1)
    return (far / apart).reshape(h, w, 2)


def head():
    v = centre(heads.model()["mean"])
    faces = heads.polygons(0, heads.SKIN)
    n = heads.normals(v, faces)
    ear = heads.ear()
    maps, seen = bake(np.c_[v, n, shelter(v), ear].astype(np.float32))
    p, normal, free, ear = maps[..., :3], maps[..., 3:6], maps[..., 6], np.clip(soft(maps[..., 7], 2), 0, 1)
    x, y, z = p[..., 0], p[..., 1], p[..., 2]
    marks = v[heads.MARKS]
    # The red of the lips, from the scans' own landmarks.
    near = (np.abs(x) < 34) & (y > -100) & (y < -48) & (z > 0) & (np.arange(SIZE)[:, None] < SIZE * FACE_HIGH)
    inside = np.full((SIZE, SIZE), -9.)
    inside[near] = distance(np.stack((x[near], y[near]), 1), outline(marks[48:60, :2]))
    lips = ramp(-.9, .9, inside)
    depth = hair(p, ear)
    chance = np.random.default_rng(6)
    noise = [chance.random((SIZE, SIZE)) for _ in range(5)]
    with ThreadPoolExecutor() as pool:
        spots = [(a - a.mean()) / a.std() for a in pool.map(soft, noise, (1.5, 6, 30, 3, 14))]
    ragged = spots[3] * .9 + spots[4] * 1.6
    # The nape and the sides are tapered over three centimetres, the front of the hair is closed within one.
    taper = np.interp(bearing(p), (0, 40, 60, 100, 180), (9, 11, 20, 26, 32))
    scalp = np.clip((depth + ragged) / taper, 0, 1) * (1 - ear)
    beard = growth(p + ragged[..., None] * (0, .8, 0), normal, lips)
    # Blood, 1 on average: more where vessels lie close under thin skin. The places are those of the haemoglobin maps of J. Jimenez et al., ACM Trans. Graph. 29
    # (2010) 141; how much is tuned by eye.
    at = lambda a, b, c, wide: np.exp(-(((np.abs(x) - a) ** 2 + (y - b) ** 2 + (z - c) ** 2) / wide ** 2))
    tip = v[heads.TIP]
    blood = 1 + .75 * at(40, -30, 22, 17) + 1.0 * at(0, tip[1], tip[2], 11) + .8 * at(13, tip[1] - 6, tip[2] - 14, 7) + .35 * at(0, marks[8][1] + 8, marks[8][2], 14) + 1.1 * ear
    lids = np.min([np.linalg.norm(p - marks[i], axis=-1) for i in range(36, 48)], 0)
    blood += .9 * np.exp(-(lids / 3.2) ** 2) - .25 * ramp(20, 45, y)
    blood = blood * (1 + .10 * spots[0] + .07 * spots[1] + .08 * spots[2])
    blood = blood * (1 - lips) + 5.0 * lips * (1 + .06 * spots[1])
    # Pigment: a little more on the forehead, under the eyes and where the beard grows, less in the lips.
    pigment = 1 + .10 * ramp(15, 40, y) + .22 * np.exp(-(((np.abs(x) - 30) / 15) ** 2 + ((y + 13) / 7) ** 2)) * (z > -20) + .10 * beard + .35 * np.exp(-(lids / 2.5) ** 2)
    pigment = pigment * (1 - np.roll(spots[0], 700, 0) * .05 + np.roll(spots[1], 700, 1) * .06 + np.roll(spots[2], 300, 0) * .06)
    pigment = pigment * (1 - .45 * lips)
    save("head_maps.png", np.stack((np.sqrt(np.clip(blood, 0, None) / 6), np.sqrt(np.clip(pigment, 0, None) / 2), free), -1))
    save("head_masks.png", np.stack((scalp, beard, lips), -1)[::2, ::2])
    # Relief in millimetres. Pores lie .5 to 1 mm apart and are wider beside the nose; fine lines join them; the lips have creases from rim to rim.
    dot = 330 / SIZE
    fine, coarse = cells((SIZE, SIZE), .75 / dot, 2), cells((SIZE, SIZE), 1.6 / dot, 3)
    wide = np.exp(-(((np.abs(x) - 18) / 16) ** 2 + ((y + 28) / 16) ** 2)) * (z > 0)
    height = -.020 * (1 + 1.2 * wide) * np.clip(1 - fine[..., 0] / .42, 0, 1) - .012 * np.exp(-((coarse[..., 1] - coarse[..., 0]) / .16) ** 2) + .012 * spots[1] + .020 * spots[4]
    crease = np.sin(x * 2 * np.pi / 1.9 + 1.3 * spots[4] + .8 * spots[1]) * .5 + np.sin(x * 2 * np.pi / 1.1 + 2 * spots[4]) * .3
    height = height * (1 - lips) * (1 - .5 * ear) + lips * .035 * crease
    dy, dx = np.gradient(soft(height, .7) / dot)
    relief = np.stack((-dx, dy, np.ones_like(dx)), -1)
    relief /= np.linalg.norm(relief, axis=-1, keepdims=True)
    save("head_relief.png", relief * .5 + .5)


def limbs(size=1024):
    """Arms and legs keep MakeHuman's painting, but only what is lighter or darker there (red), redder (green) and the pale palms and soles of dark hands (blue)."""
    from textures import load
    fair, dark = (load(f"skins/{path}.png", size) ** 2.2 for path in ("young_caucasian_male/young_lightskinned_male_diffuse", "young_african_male/young_darkskinned_male_diffuse"))
    y, x = np.mgrid[:size, :size] / size
    arm = (x > .16) & (x < .6) & (y > .2) & (y < .55)
    shade, red = fair.mean(2), fair[..., 0] / np.maximum(fair[..., 1], 1e-3)
    pale = dark.mean(2) / np.maximum(shade, 1e-3)
    out = np.stack((shade / np.median(shade[arm]) / 2, red / np.median(red[arm]) / 2, ramp(1.5, 3, pale / np.median(pale[arm])) * (y > .82)), -1)
    save("limbs.jpg", out, quality=90)


if __name__ == "__main__":
    with ThreadPoolExecutor() as pool:
        done = [pool.submit(limbs), pool.submit(head)]
    for d in done:
        d.result()
