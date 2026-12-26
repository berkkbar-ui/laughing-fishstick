"""The skin of a head: a photograph of the library on the sheet of the game, cleaned of the hair that is not his, evened, tanned, and with brows, stubble and scalp drawn on
it hair by hair.

    python skins.py            draws the pores that all of them share, godot/textures/pores.webp
"""
import sys
from functools import cache
from pathlib import Path
import cv2
import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import hair, library, scan
from mesh import ramp

# The sheet: the face on the left, as high as it is wide, the skull and the neck on the right, half as fine, and under them two patches: plain skin for his arms and legs,
# and to its left the colour of his hair. There are about five dots to a millimetre of the face.
WIDE, HIGH, BACK, PATCH = 2048, 1536, (512, 1024), 96
# Strokes are drawn this much larger.
BIG = 2


def soft(picture, wide):
    """A picture blurred by so many dots. Its edges stay what they are."""
    return cv2.GaussianBlur(np.asarray(picture, np.float32), (0, 0), wide, borderType=cv2.BORDER_REPLICATE)


def linear(c):
    return np.where(c > .04045, ((c + .055) / 1.055) ** 2.4, c / 12.92)


def display(c):
    return np.where(c > .0031308, 1.055 * np.maximum(c, 0) ** (1 / 2.4) - .055, c * 12.92)


def on_sheet(uv):
    """Where a corner of the scan's unwrap lies on the sheet, in dots from the upper left."""
    u, v = uv
    return (u * HIGH, (1 - v) * HIGH) if u <= 1 else (HIGH + (u - 1) * BACK[0], (1 - v) * BACK[1])


def paint(corners, values, size, scale=1):
    """Values at the corners of polygons, spread over the sheet. Returns the picture and where it is covered."""
    out, covered = np.zeros((size[1], size[0], values[0].shape[1]), np.float32), np.zeros((size[1], size[0]), bool)
    for corner, value in zip(corners, values):
        corner = np.asarray(corner) * scale
        for k in range(1, len(corner) - 1):
            (ax, ay), (bx, by), (cx, cy) = corner[0], corner[k], corner[k + 1]
            area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay)
            if abs(area) < 1e-9:
                continue
            x0, x1 = max(int(min(ax, bx, cx) - 1), 0), min(int(max(ax, bx, cx) + 2), size[0])
            y0, y1 = max(int(min(ay, by, cy) - 1), 0), min(int(max(ay, by, cy) + 2), size[1])
            x, y = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5)
            s = ((x - ax) * (cy - ay) - (cx - ax) * (y - ay)) / area
            t = ((bx - ax) * (y - ay) - (x - ax) * (by - ay)) / area
            # A little over the edge, so that no line of holes is left between two triangles.
            inside = (s > -.02) & (t > -.02) & (s + t < 1.02)
            box = out[y0:y1, x0:x1]
            box[inside] = ((1 - s - t)[..., None] * value[0] + s[..., None] * value[k] + t[..., None] * value[k + 1])[inside]
            covered[y0:y1, x0:x1] |= inside
    return out, covered


def filled(picture, covered):
    """Carries what the sheet shows into its empty places, from the nearest dot."""
    from scipy.ndimage import distance_transform_edt
    near = distance_transform_edt(~covered, return_distances=False, return_indices=True)
    return picture[near[0], near[1]]


@cache
def warp():
    """For every dot of the sheet the dot of the library's that belongs there. The same for all men, so it is kept beside the sources."""
    kept = library.SOURCES / "warp.npy"
    if not kept.exists():
        dots, _ = scan.match()
        faces, corners = scan.polygons("skin")
        values = []
        for f in faces:
            q = dots[list(f)].copy()
            # The library's sheet ends at the back of the head: what lies across that line goes on beyond it.
            if np.ptp(q[:, 0]) > 1024:
                q[q[:, 0] < 1024, 0] += 2048
            values.append(q)
        picture, covered = paint([[on_sheet(c) for c in f] for f in corners], values, (WIDE, HIGH))
        np.save(kept, filled(picture, covered))
    return np.load(kept)


@cache
def covered():
    """Where the sheet belongs to a polygon, without the outermost dots."""
    kept = library.SOURCES / "covered.npy"
    if not kept.exists():
        corners = [[on_sheet(c) for c in f] for f in scan.polygons("skin")[1]]
        np.save(kept, paint(corners, [np.zeros((len(c), 1)) for c in corners], (WIDE, HIGH))[1])
    return cv2.erode(np.load(kept).astype(np.uint8), np.ones((3, 3), np.uint8)) > 0


def carried(sheet):
    """A picture of the library on the sheet of the game."""
    at = warp()
    wrapped = np.concatenate((sheet, sheet[:, :1024]), 1)
    return np.maximum(cv2.remap(wrapped, at[..., 0] - .5, at[..., 1] - .5, cv2.INTER_CUBIC), 0)


def complexion(light):
    """What his skin is like, from the cheeks and the forehead on the library's sheet."""
    return np.median(np.concatenate([light[a:b, c:d].reshape(-1, 3) for a, b, c, d in ((640, 760, 720, 840), (640, 760, 1208, 1328), (330, 440, 900, 1148))]), 0)


def spread(values, size=(WIDE // 4, HIGH // 4)):
    """A value for each point of the skin as a picture of the sheet."""
    faces, corners = scan.polygons("skin")
    picture, covered = paint([[on_sheet(c) for c in f] for f in corners], [np.asarray(values)[list(f)][:, None] for f in faces], size, size[0] / WIDE)
    small = Image.fromarray(filled(picture, covered)[..., 0])
    return np.asarray(small.resize((WIDE, HIGH), Image.BILINEAR), np.float32)


@cache
def dots():
    """Where each point of the skin lies on the sheet."""
    faces, corners = scan.polygons("skin")
    out = np.zeros((scan.SKIN, 2))
    for f, c in zip(faces, corners):
        for i, at in zip(f, c):
            out[i] = on_sheet(at)
    return out


def area(marks, grow=0, blur=2.):
    """The inside of a line through some of the scan's landmarks, or through dots, as a picture of the sheet, 0 to 1."""
    out = np.zeros((HIGH, WIDE), np.uint8)
    line = np.array([dots()[scan.MARKS[m]] if np.isscalar(m) else m for m in marks])
    cv2.fillPoly(out, [cv2.convexHull(np.round(line).astype(np.int32))] if grow < 0 else [np.round(line).astype(np.int32)], 1)
    if grow:
        out = cv2.dilate(out, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * abs(grow) + 1,) * 2))
    return soft(out.astype(np.float32), blur)


def around(light, trust, wide):
    """What the trusted places around each dot look like on average, as far as wide dots."""
    # Such a soft picture needs few dots.
    k = max(1, int(wide // 6))
    small = lambda x: cv2.resize(x.astype(np.float32), (WIDE // k, HIGH // k), interpolation=cv2.INTER_AREA)
    weight = small(trust) + 1e-4
    mean = small(light * trust[..., None]) + 1e-4 * np.average(light.reshape(-1, 3)[::97], 0, trust.ravel()[::97] + 1e-6).astype(np.float32)
    out = soft(mean, wide / k) / soft(weight, wide / k)[..., None]
    return cv2.resize(out, (WIDE, HIGH), interpolation=cv2.INTER_CUBIC)


def strokes(light, mask, start, way, tone, show, colour, width=1., layers=6):
    """Draws hairs: start and way in dots, tone how light each is, show how strongly it covers. Later layers lie over earlier ones."""
    for layer in range(layers):
        canvas = np.zeros((HIGH * BIG, WIDE * BIG), np.uint8)
        a = np.round(start[layer::layers] * BIG * 16).astype(int)
        b = np.round((start + way)[layer::layers] * BIG * 16).astype(int)
        for p, q, s in zip(a, b, np.clip(show[layer::layers] * 255, 0, 255)):
            cv2.line(canvas, (int(p[0]), int(p[1])), (int(q[0]), int(q[1])), float(s), max(1, round(width * BIG)), cv2.LINE_AA, 4)
        cover = cv2.resize(canvas, (WIDE, HIGH), interpolation=cv2.INTER_AREA).astype(np.float32) / 255
        shade = colour * (.55 + .9 * layer / max(layers - 1, 1)) * tone
        light = light * (1 - cover[..., None]) + shade * cover[..., None]
        mask = 1 - (1 - mask) * (1 - cover)
    return light, mask


def along(him, which, share, way):
    """Ways in space, in metres, as ways on the sheet, for places on polygons."""
    f, *js = which.T
    p = np.array([[him.v[him.faces[i][j]] for j in row] for i, *row in which])
    d = np.array([[on_sheet(him.unwrapped[i][j]) for j in row] for i, *row in which])
    e1, e2, d1, d2 = p[:, 1] - p[:, 0], p[:, 2] - p[:, 0], d[:, 1] - d[:, 0], d[:, 2] - d[:, 0]
    dot = lambda a, b: np.einsum("ij,ij->i", a, b)
    aa, ab, bb, a, b = dot(e1, e1), dot(e1, e2), dot(e2, e2), dot(e1, way), dot(e2, way)
    det = np.maximum(aa * bb - ab * ab, 1e-14)
    s, t = (a * bb - b * ab) / det, (b * aa - a * ab) / det
    return np.einsum("ij,ijk->ik", share, d), s[:, None] * d1 + t[:, None] * d2


def scattered(him, chance, many, random):
    """Random places on the skin, even in space: which triangle, the shares of its corners, and the place. chance: how likely one stays, for each point."""
    tri = np.array([(i, 0, k, k + 1) for i, f in enumerate(him.faces) for k in range(1, len(f) - 1) if chance[list(f)].max() > .01])
    at = np.array([[him.faces[i][j] for j in js] for i, *js in tri])
    a, b, c = him.v[at].transpose(1, 0, 2)
    size = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    k = random.choice(len(tri), many, p=size / size.sum())
    s, t = random.random((2, many))
    s, t = np.where(s + t > 1, 1 - s, s), np.where(s + t > 1, 1 - t, t)
    share = np.stack((1 - s - t, s, t), 1)
    live = random.random(many) < np.einsum("ij,ij->i", share, chance[at[k]])
    return tri[k[live]], share[live], np.einsum("ij,ijk->ik", share[live], him.v[at[k[live]]])


def lashes(light, colour):
    """A thin dark line where the lashes grow from each upper lid, too thick to tell apart. The scan has strips for its lashes: their roots show where."""
    from scipy.spatial import cKDTree
    m, first = scan.model(), scan.FACES["lashes"][0]
    skin = cKDTree(m["mean"][:scan.FACE])
    for eye in (first, first + 540):
        rows = slice(eye, eye + 90)
        corners, at = m["faces"][rows].ravel(), m["uv"][m["corners"][rows]].reshape(-1, 2)
        root = np.unique(corners[at[:, 1] < at[:, 1].min() + .02 * np.ptp(at[:, 1])])
        far, near = skin.query(m["mean"][root], k=4)
        share = 1 / (far + 1e-5)
        q = np.einsum("ij,ijk->ik", share / share.sum(1, keepdims=True), dots()[near])
        q = q[np.argsort(np.abs(q[:, 0] - HIGH / 2))]
        # Past the outer corner of the eye the strip turns down over the cheek.
        q = q[:np.argmax(np.abs(q[:, 0] - HIGH / 2) > np.abs(q[:, 0] - HIGH / 2).max() - 9)]
        q = np.stack([np.convolve(np.pad(q[:, k], 2, mode="edge"), np.ones(5) / 5, "valid") for k in (0, 1)], 1)
        canvas = np.zeros((HIGH * BIG, WIDE * BIG), np.uint8)
        for k in range(len(q) - 1):
            a, b = (tuple(int(x) for x in np.round(p * BIG * 16)) for p in (q[k], q[k + 1]))
            thick = 6.5 * np.interp(k / len(q), (0, .3, .85, 1), (.4, .85, 1.15, .7))
            cv2.line(canvas, a, b, 255, max(1, round(BIG * thick)), cv2.LINE_AA, 4)
        cover = soft(cv2.resize(canvas, (WIDE, HIGH), interpolation=cv2.INTER_AREA), 1.2)[..., None] / 255 * .95
        light = light * (1 - cover) + colour * cover
    return light


def brows(light, mask, colour, full, random):
    """Makes the brows of the photograph fuller. Theirs are found first: how high the middle is above each column of dots, and how thick they are."""
    level = soft(light.mean(2), 2)
    for marks in (range(21, 16, -1), range(22, 27)):
        line = np.array([dots()[scan.MARKS[m]] for m in marks])
        side = np.sign(line[-1, 0] - line[0, 0])
        x = np.arange(line[0, 0] - side * 16, line[-1, 0] + side * 26, side).astype(int)
        # Brows are straighter on the sheet than in space: they lie about the line between their ends.
        y0 = np.interp(x * side, line[[0, -1], 0] * side, line[[0, -1], 1])
        off = np.arange(-40, 41)
        box = np.array([level[np.clip((y + off).astype(int), 0, HIGH - 1), c] for c, y in zip(x, y0)])
        dark = np.clip(1 - box / np.quantile(box, .75, axis=1, keepdims=True) - .16, 0, 1) * np.exp(-(off / 30.) ** 4)
        weight = soft(np.repeat(dark.sum(1)[:, None], 3, 1).astype(np.float32), 8)[:, 1] + 1e-3
        middle = soft(np.repeat((dark @ off / (dark.sum(1) + 1e-3))[:, None], 3, 1).astype(np.float32), 14)[:, 1]
        thick = soft(np.repeat(np.sqrt((dark * (off - middle[:, None]) ** 2).sum(1) / (dark.sum(1) + 1e-3))[:, None], 3, 1).astype(np.float32), 14)[:, 1]
        t = np.linspace(0, 1, len(x))
        half = np.clip(thick * 1.45, 7, 17) * np.interp(t, (0, .12, .6, 1), (.95, 1.08, 1, .45))
        many = int(760 * full)
        s = random.beta(1.25, 1.35, many)
        o = np.clip(random.normal(0, .48, many), -1, 1)
        i = np.minimum((s * len(x)).astype(int), len(x) - 1)
        lean = np.radians(np.interp(s, (0, .10, .3, .55, .8, 1), (78, 62, 36, 18, -2, -14)) + 24 * o + random.normal(0, 7, many))
        long = np.interp(s, (0, .3, .7, 1), (19, 27, 25, 17)) * random.uniform(.6, 1.1, many)
        way = np.stack((side * np.cos(lean) * long, -np.sin(lean) * long), 1)
        start = np.stack((x[i] + random.uniform(-.5, .5, many), y0[i] + middle[i] + o * half[i]), 1) - way * .4
        show = .52 * ramp(0, .22, s) ** .8 * ramp(1.02, .80, s) * random.uniform(.6, 1, many) * (1 - .35 * np.abs(o))
        light, mask = strokes(light, mask, start, way, .9, show, colour, 1.)
    return light, mask


def sheets(him, look):
    """The textures of one man: his colour and his relief."""
    from textures import OUT
    number, random = him.number, np.random.default_rng(him.number)
    photo = linear(library.sheet(number, "head_color"))
    skin = complexion(photo)
    scalp = hair.Scalp(him.v[:scan.SKIN], him.faces, him.eyes)
    turn, high = scalp.places(scalp.v)
    inside = scalp.inside(scalp.v)
    # The photographs do not show much of the neck behind his ears.
    bare = spread(np.maximum(him.bare, ramp(93, 106, turn) * ramp(-34, -46, high)))[..., None]
    light = carried(photo)
    level = soft(light.mean(2), 2) / skin.mean()
    # What colour his hair is.
    scalped = spread(inside)
    grown = light[(scalped > 12) & (level < .5)]
    colour = np.array(look.get("hair", np.quantile(grown, .42, 0) if len(grown) > 500 else skin * .12), np.float32)

    # His own hair goes: it does not end where that of his new cut does, and over the top it is stretched.
    ear = spread(((turn > 83) & (turn < 114) & (high > -56) & (high < 14) & (np.arange(scan.SKIN) < scan.FACE)).astype(float))
    # At the temples and before the ears its last hairs reach far into the face, so there the skin is made anew as far as they go, and it changes over slowly.
    temple = spread(ramp(44, 58, turn) * ramp(-50, -30, high) * ramp(60, 40, high))
    hidden = np.maximum.reduce((ramp(-6, 3, scalped), ramp(-24, -14, scalped) * ramp(.86, .66, soft(light.mean(2), 5) / skin.mean()), temple * ramp(-48, -26, scalped)))
    hidden = np.clip(soft(hidden * (1 - soft(ear, 3)), 9), 0, 1)
    eyes = np.maximum(area([36, 37, 38, 39, 40, 41], 26, 6), area([42, 43, 44, 45, 46, 47], 26, 6))
    lips = area([48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59], 3, 3)
    rim = np.array([dots()[i] for i in (4618, 4613, 4609, 4782)])
    centre = dots()[scan.MARKS[33], 0]
    nose = np.maximum(area(list(rim), -16, 4), area(list(rim * (-1, 1) + (2 * centre, 0)), -16, 4))
    hairy = np.zeros((HIGH, WIDE), np.float32)
    for marks in (range(17, 22), range(22, 27)):
        line = [dots()[scan.MARKS[m]] for m in marks]
        hairy = np.maximum(hairy, area([p - (0, 34) for p in line] + [p + (0, 30) for p in line[::-1]], 6, 5))
    trust = np.clip((1 - hidden) * (1 - np.maximum.reduce((eyes, lips, nose, hairy, np.clip(ear * 1.5, 0, 1)))), 0, 1)
    fill = around(light, trust, 60)
    # New skin has the pores of his cheek.
    box = light[640:800, 330:530].mean(2)
    fine = np.clip(box / soft(box, 7), .8, 1.2)
    fine = np.block([[fine, fine[:, ::-1]], [fine[::-1], fine[::-1, ::-1]]])
    fine = np.tile(fine, (HIGH // fine.shape[0] + 1, WIDE // fine.shape[1] + 1))[:HIGH, :WIDE, None]
    light = light * (1 - hidden[..., None]) + fill * fine * hidden[..., None]

    # Shadows of the studio and blotches as wide as a finger go for the most part, above all under the jaw and round the eyes. Pores, freckles and creases stay.
    under = spread(ramp(-84, -104, high))[..., None]
    socket = soft(np.maximum(area([36, 37, 38, 39, 40, 41], 60, 14), area([42, 43, 44, 45, 46, 47], 60, 14)), 6)[..., None]
    even = around(light, np.clip(trust + under[..., 0] * (1 - hidden), 0, 1), 26)
    broad = .45 * around(light, trust * (1 - under[..., 0]), 170) + .55 * skin
    much = np.maximum.reduce((np.full_like(under, .42), .92 * under, .85 * socket)) * (1 - lips[..., None]) * (1 - .6 * ear[..., None])
    light = light * (np.maximum(broad, 1e-3) / np.maximum(even, 1e-3)) ** much

    # Nostrils and the canals of the ears are dark brown all the way in, without a hard edge. The photographs show scraps of both there.
    mean = scan.model()["mean"][:scan.SKIN]
    canal = np.minimum(*(np.linalg.norm(mean - mean[7065] * (side, 1, 1), axis=1) for side in (1, -1))) * 1000
    shut = cv2.morphologyEx(light.astype(np.float32), cv2.MORPH_OPEN, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (49, 49)))
    hollow = np.maximum(ramp(.34, .16, shut.mean(2) / skin.mean()) * np.clip(nose * 1.5, 0, 1), soft(spread(ramp(9, 4, canal)), 5))[..., None]
    light = light * (1 - hollow) + skin * (.16, .08, .06) * hollow

    # Blood shows where the skin is thin: cheeks, nose, ears and the chin a little. The sun tans the rest.
    place = (him.v[:scan.SKIN] - him.middle) * 1000
    spot = lambda x, z, w, h: np.exp(-((np.abs(place[:, 0]) - x) / w) ** 2 - ((place[:, 2] - z) / h) ** 2) * (place[:, 1] > -60)
    warm = spread(np.clip(.9 * spot(42, -34, 20, 15) + 1.0 * spot(0, -42, 15, 12) + .35 * spot(0, -102, 16, 10) + .9 * ((turn > 88) & (turn < 114) & (high > -56) & (high < 14)), 0, 1))
    tan = np.array(look.get("tan", (1, 1, 1)), np.float32)
    light = light * tan * (1 - soft(warm, 8)[..., None] * (.0, .085, .075)) * (1 - lips[..., None] * np.array(look.get("lips", (0, .02, 0))))
    skin = skin * tan
    light = light * (1 - bare) + skin * bare
    clean = light.copy()
    mask = np.zeros((HIGH, WIDE), np.float32)

    # Stubble: a shadow, and in it every hair.
    beard = look.get("beard", 0.)
    if beard:
        from_ = np.interp(turn, (0, 13, 20, 28, 40, 52, 64, 72, 80, 90), (-53, -54, -66, -73, -71, -62, -42, -20, -8, -60))
        to = np.interp(turn, (0, 40, 70, 95), (-136, -130, -104, -84))
        grows = ramp(3, -9, high - from_) * ramp(-9, 6, high - to) * (turn < 95) * np.interp(turn, (0, 30, 45, 60, 95), (1, .95, .75, .8, .9))
        # It is thin under the corners of the mouth.
        grows = grows * (1 - .55 * np.exp(-((np.abs(place[:, 0]) - 21) / 7) ** 2 - ((place[:, 2] + 84) / 7) ** 2))
        cover = soft(spread(grows), 4) * (1 - np.clip(lips * 1.6, 0, 1)) * (1 - bare[..., 0])
        light = light * (1 - cover[..., None] * beard * (.17, .15, .11))
        which, share, q = scattered(him, grows, int(52000 * beard), random)
        n, _ = scalp.near(q)
        down = np.array([0, .25, -1.]) + random.normal(0, .35, (len(q), 3))
        down = down - np.einsum("ij,ij->i", down, n)[:, None] * n
        down /= np.linalg.norm(down, axis=1, keepdims=True)
        start, way = along(him, which, share, down * random.uniform(.00025, .0008, len(q))[:, None])
        x, y = np.clip(start.astype(int).T, 0, ((WIDE - 1,), (HIGH - 1,)))
        good = lips[y, x] < .15
        light, _ = strokes(light, mask, start[good], way[good], 1., random.uniform(.18, .55, good.sum()), colour * .8, .75, 4)
    light = lashes(light, np.minimum(colour * .5, .012))
    light, mask = brows(light, mask, colour * .85, look.get("brows", 1.), random)

    # The scalp: darker where more hair covers it, and every hair on top of that.
    if "cut" in look:
        cut = hair.CUTS[look["cut"]]
        long = spread(scalp.length(scalp.v, cut))
        dense = ramp(-3.5, 5, scalped + 1.6 * soft(random.standard_normal((HIGH, WIDE)).astype(np.float32), 5) * 9)
        base = dense * np.interp(long, (0, .5, 1.5, 4, 9, 16), (0, .12, .30, .62, .88, .96)).astype(np.float32)
        light = light * (1 - base[..., None]) + colour * .58 * base[..., None]
        mask = np.maximum(mask, base)
        q, lie, size, which, share, length = hair.drawn(scalp.v, him.faces, him.eyes, look["cut"], number)
        start, way = along(him, which, share, lie * size[:, None])
        # At the seams of the sheet a way can be torn to any length.
        far = np.linalg.norm(way, axis=1)
        way = way * np.minimum(1, 45 / np.maximum(far, 1e-6))[:, None]
        show = np.interp(length, (0, .5, 1.5, 4, 10), (.10, .26, .42, .58, .66)) * random.uniform(.6, 1.1, len(q))
        # The back of the head has half as many dots to a millimetre, so each hair is twice as wide there.
        show = show * np.where(start[:, 0] > HIGH, .55, 1)
        light, mask = strokes(light, mask, start, way, 1., show, colour, .8)

    # What lies between the pieces of the sheet looks like their edges, or it would shine through at the seams.
    whole = filled(np.dstack((light, mask)), covered())
    light, mask = whole[..., :3], whole[..., 3]
    # Plain skin is never quite even.
    uneven = sum(a * soft(random.standard_normal((PATCH, PATCH)).astype(np.float32), s) * 2 * s for a, s in ((.030, 1), (.035, 3), (.035, 8)))[..., None]
    light[-PATCH:, -PATCH:] = skin * (1 + uneven * (1, 1.25, 1.35))
    light[-PATCH:, -2 * PATCH:-PATCH] = colour
    mask[-PATCH:, -2 * PATCH:] = 0
    sheet = np.concatenate((display(light), mask[..., None]), 2)
    Image.fromarray((np.clip(sheet, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / f"head{number}.webp", quality=92, method=4, exact=True)

    # Creases are darker than the skin around them, so the photographs tell how deep they are: what is finer than 1.5 mm, as a height in dots. Hair stands on the skin.
    tone = np.log(np.maximum(clean.mean(2), 1e-3))
    height = np.clip(soft(tone, .6) - soft(tone, 6), -.35, .35) * 4.5 * (1 - bare[..., 0]) * (1 - hidden) * (1 - .5 * mask) + 1.1 * (soft(mask, .7) - soft(mask, 5))
    slope = np.stack((np.gradient(height, axis=1), np.gradient(height, axis=0)), 2)
    up = np.concatenate((-slope[..., :1], slope[..., 1:], np.ones((HIGH, WIDE, 1))), 2)
    up /= np.linalg.norm(up, axis=2, keepdims=True)
    gloss = np.clip(carried(library.sheet(number, "head_specular")).mean(2) * 4, 0, 1)
    usual = float(np.median(gloss[trust > .9]))
    # Of the picture only what is finer than a finger, and by place the oil of the forehead, the nose, the cheekbones and the lower lip.
    oil = spread(np.clip(.9 * spot(0, 42, 30, 14) + 1.0 * spot(0, -28, 9, 26) + .55 * spot(46, -22, 13, 10) + .4 * spot(0, -98, 10, 8), 0, 1))
    plain = hidden + bare[..., 0] * (1 - hidden)
    gloss = .35 + np.clip((gloss - soft(gloss, 30)) * .5, -.12, .12) * (1 - plain) + .22 * soft(oil, 10) + .25 * lips - .10 * under[..., 0]
    relief = np.concatenate((up[..., :2] * .5 + .5, (np.clip(gloss, .15, 1) * (1 - hollow[..., 0]))[..., None]), 2)
    relief[-PATCH:, -PATCH:] = (.5, .5, .35)
    half = relief.reshape(HIGH // 2, 2, WIDE // 2, 2, 3).mean((1, 3))
    Image.fromarray((np.clip(half, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / f"head{number}_relief.webp", lossless=True, method=2)


def pores():
    """Two and a half centimetres of skin that repeat: pores about a millimetre apart, and between them the net of fine lines that every skin has. Red and green tell the slope,
    blue how deep a place lies."""
    from textures import OUT
    from scipy.spatial import cKDTree
    size, random = 512, np.random.default_rng(7)
    q = random.random((2600, 2)) * size
    keep, tree = np.ones(len(q), bool), cKDTree(q, boxsize=size)
    for i, near in enumerate(tree.query_ball_point(q, 13)):
        if keep[i]:
            keep[[j for j in near if j > i]] = False
    q = q[keep]
    y, x = np.mgrid[:size, :size]
    at = np.stack((x.ravel(), y.ravel()), 1) + .5
    far, which = cKDTree(q, boxsize=size).query(at, k=2)
    wide, deep = random.uniform(2.2, 4.4, len(q)), random.uniform(.35, 1, len(q))
    pit = (deep[which[:, 0]] * np.exp(-(far[:, 0] / wide[which[:, 0]]) ** 2)).reshape(size, size)
    # The lines run from pore to pore: they are where two cells of a second set of points meet.
    p = random.random((2400, 2)) * size
    cells, _ = cKDTree(p, boxsize=size).query(at, k=2)
    line = np.exp(-((cells[:, 1] - cells[:, 0]) / 1.5) ** 2).reshape(size, size)
    height = -2.6 * pit - .75 * line
    wrap = lambda a: cv2.GaussianBlur(np.pad(a, 16, mode="wrap"), (0, 0), .8)[16:-16, 16:-16]
    height = wrap(height)
    dx, dy = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / 2, (np.roll(height, -1, 0) - np.roll(height, 1, 0)) / 2
    up = np.stack((-dx, dy, np.ones_like(dx)), 2)
    up /= np.linalg.norm(up, axis=2, keepdims=True)
    out = np.dstack((up[..., :2] * .5 + .5, np.clip(1 + height / 3.4, 0, 1)))
    Image.fromarray((np.clip(out, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / "pores.webp", quality=90, method=6)


if __name__ == "__main__":
    pores()
