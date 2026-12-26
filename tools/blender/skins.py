"""The sheets of the skin: what the blood, the pigment and the relief of a head look like, on the unwrap of the scanned heads, and one sheet for bare limbs.

    python skins.py        writes head_maps.png, head_masks.png, head_relief.png and limbs.jpg to godot/textures

The colour of each man is made in skin.gdshader from how much melanin and blood he has (optics.py). The sheets only say where there is more or less of either,
so that one set serves everybody. Distances are millimetres on the mean head, seen from the middle between his eyes: x to his left, y up, z forward.
"""
import bpy  # brings mathutils
import numpy as np
from PIL import Image
from concurrent.futures import ThreadPoolExecutor
from functools import cache
import heads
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
# A grown man's goes back over the temples, which a boy's does not.
HAIRLINE = np.array([(0, 60), (12, 61), (24, 63), (33, 62), (41, 55), (48, 36), (52, 18), (57, 4), (63, -14), (72, -20), (80, -18), (92, 2), (104, -2), (113, -14), (122, -36), (135, -58), (155, -66), (180, -68)])
AXIS = -78              # the middle of the skull lies this far behind the eyes


def bearing(p):
    return np.degrees(np.abs(np.arctan2(p[..., 0], p[..., 2] - AXIS)))


def hair(p, ear):
    """How far inside the hairline a place lies, in millimetres along the head. ear is 1 on the ears."""
    line = np.interp(bearing(p), *HAIRLINE.T)
    slope = np.gradient(np.interp(np.arange(181), *HAIRLINE.T))[np.clip(bearing(p).astype(int), 0, 180)] / 1.45          # a degree is 1.45 mm on a skull of 83 mm
    return np.where(ear > .5, -9, (p[..., 1] - line) / np.sqrt(1 + slope ** 2))


# Where a beard begins on the cheek and ends on the throat, by the angle from straight ahead: from the corner of the mouth up to the sideburn, and below the jaw.
CHEEK = np.array([(0, -52), (6, -52), (11, -55), (15, -62), (20, -67), (28, -64), (38, -53), (48, -38), (56, -22), (62, -2), (66, 14), (75, 16)])
THROAT = np.array([(0, -132), (20, -128), (35, -116), (50, -98), (62, -72), (70, -46), (76, -24)])


def growth(p, n, lips):
    """How dense a beard grows, 0 to 1."""
    at = bearing(p)
    top, bottom = np.interp(at, *CHEEK.T), np.interp(at, *THROAT.T)
    soften = np.interp(at, (0, 14, 26, 60), (3, 5, 12, 8))
    full = ramp(-2, soften, top - p[..., 1]) * ramp(-4, 14, p[..., 1] - bottom) * (1 - ramp(70, 76, at))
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


# The lips against the skin around them, by colour: a man's are only a little redder.
LIPS = (.80, .57, .56)
# Millimetres in one step of the scan's height map, by eye.
STEP = .016


def photo(v, p):
    """The skin of the scanned man on the model's sheet: its colour against his mean skin, its relief in millimetres and his brows."""
    import grown
    colour = np.asarray(Image.open(grown.SCAN / "Map-COL.jpg").convert("RGB")).astype(np.float32) / 255
    rough = np.asarray(Image.open(grown.SCAN / "Infinite-Level_02_Disp_NoSmoothUV-4096.jpg")).astype(np.float32)
    light = np.where(colour > .04045, ((colour + .055) / 1.055) ** 2.4, colour / 12.92)
    # His brows and the marks in the corners of his eyes go. Every man of the game has brows of his own.
    y, x = np.mgrid[:1024, :1024] / 1024
    dark = light.mean(2) / soft(light.mean(2), 60)
    brow = (np.abs(x - .5) < .172) & (y > .232) & (y < .312) & (y - .24 > (np.abs(x - .5) - .10) * .6) & ((dark < .93) | (y < .285) | (np.abs(x - .5) > .135))
    brow &= ~((y > .275) & (np.abs(x - .5) < .125))
    red = (np.hypot(np.abs(x - .5) - .047, y - .296) < .010)
    gone = np.clip(soft((brow | red).astype(np.float32), 3) * 3, 0, 1)
    keep = 1 - gone
    # His lips as well: they were shut tight, and the model's lie a little differently.
    lip = (np.abs(x - .5) < .075) & (np.abs(y - .468) < .032) & (light[..., 0] / soft(light[..., 1], 1) > 2.25)
    hidden = np.clip(soft(lip.astype(np.float32), 5) * 4, 0, 1)
    gone = np.maximum(gone, hidden)
    keep = 1 - gone
    filled = np.stack([soft(light[..., k] * keep, 14) / np.maximum(soft(keep, 14), 1e-3) for k in range(3)], -1)
    grain = light / np.maximum(np.stack([soft(light[..., k], 4) for k in range(3)], -1), 1e-3)
    # How dark his brows are against the skin, 0 to 1, and none of the few hairs above the nose.
    brows = np.clip((1 - light.mean(2) / filled.mean(2)) / .8, 0, 1) * np.clip(soft(brow.astype(np.float32), 3) * 3, 0, 1) * ramp(.012, .034, np.abs(x - .5))
    light = light * keep[..., None] + filled * np.roll(grain, 90, 0) * gone[..., None]
    # Neither do the others share his scars and scratches: what is brighter or redder than the skin around it. Stubble is darker.
    around = np.stack([soft(light[..., k], 9) for k in range(3)], -1)
    ratio = light / around
    flaw = np.clip(soft(((ratio.mean(2) > 1.10) | (ratio[..., 0] / ratio[..., 1] > 1.13)).astype(np.float32), 1.5) * 2.5, 0, 1)[..., None]
    light = light * (1 - flaw) + around * flaw
    skin = np.median(light[np.r_[170:225, 330:380]][:, 400:620].reshape(-1, 3), 0)
    height = (rough - soft(rough, 26)) * STEP
    height *= 1 - np.asarray(Image.fromarray(np.where(np.abs(y - .468) < .06, 0, gone).astype(np.float32)).resize((4096, 4096)))
    # Where a polygon crosses the seam of his unwrap, at the back of the head, there is nothing to take.
    at, _ = bake(grown.places().astype(np.float32))
    u, w = at[..., 0], 1 - at[..., 1]
    step = np.hypot(np.gradient(u, axis=1), np.gradient(w, axis=0))
    good = soft((step < 4 * np.median(step)).astype(np.float32), 2) > .98
    from scipy.ndimage import map_coordinates
    pick = lambda q, size: map_coordinates(q, (w * size - .5, u * size - .5), order=1, mode="nearest")
    tint = np.stack([pick(light[..., k], 1024) for k in range(3)], -1) / skin
    from scipy.ndimage import distance_transform_edt
    near = distance_transform_edt(~good, return_distances=False, return_indices=True)
    return np.clip(tint, .15, 1.6)[near[0], near[1]], np.where(good, pick(height, 4096), 0), np.where(good, pick(brows, 1024), 0)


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
    ragged = spots[3] * .5 + spots[4] * .9
    # The nape and the sides are tapered over three centimetres, the front of the hair is closed within one.
    taper = np.interp(bearing(p), (0, 40, 60, 100, 180), (12, 13, 13, 13, 24))
    scalp = np.clip((depth + ragged) / taper, 0, 1) * (1 - ear)
    beard = growth(p + ragged[..., None] * (0, .8, 0), normal, lips)
    tint, pores, brows = photo(v, p)
    # The scanned man is painted over where the game has something of its own: hair, lips, and the neck below the collar, where the body begins.
    lids = np.min([np.linalg.norm(p - marks[i], axis=-1) for i in range(36, 48)], 0)
    bare = (np.clip(1 - depth / 12, 0, 1) * (1 - ear) + ear) * ramp(-150, -115, y) * ramp(-150, -110, z)
    tint = 1 + (tint - 1) * bare[..., None]
    crease = soft(pores, 1.2)
    tint = tint * (1 - lips[..., None]) + lips[..., None] * np.array(LIPS) * (1 + .9 * np.clip(crease, -.12, .12))[..., None]
    save("head_maps.png", np.concatenate([np.sqrt(np.clip(tint / 2, 0, 1)), brows[..., None]], -1))
    save("head_masks.png", np.stack((scalp, beard, lips, free), -1)[::2, ::2])
    # Relief in millimetres: his own pores and lines, and lines between the pores that his scan was too coarse for.
    dot = 330 / SIZE
    coarse = cells((SIZE, SIZE), 1.1 / dot, 3)
    height = pores * bare * (1 - .75 * np.exp(-(lids / 4) ** 2)) - .010 * np.exp(-((coarse[..., 1] - coarse[..., 0]) / .16) ** 2) * (1 - lips) + .008 * spots[1]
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
