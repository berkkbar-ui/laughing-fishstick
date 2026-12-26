"""Hair on the scanned heads: tight curls and short cuts as layers over the scalp, straight hair as flat locks."""
import numpy as np
import heads
import skins
from mesh import Part, nearest, ramp, smooth

# Hair by height on the head (0 at the eyes, 1 at the crown) and from the back to the front, 0 to 1.
# Tight curls and hair that is cut short stand on the scalp: their length in metres.
CURLS = dict(
    fade=lambda h, front: .0010 + .0120 * ramp(.48, .64, h),
    afro=lambda h, front: .0050 + .0230 * ramp(.10, .60, h),
    curls=lambda h, front: .0015 + .0225 * ramp(.44, .60, h),
    crew=lambda h, front: .0018 + .0100 * ramp(.38, .62, h) * (.55 + .45 * front),
    crop=lambda h, front: .0025 + .0065 * ramp(.36, .62, h))
# Straight hair lies in locks: their length in metres, the way it is combed on top, and how steeply a lock leaves the scalp and ends, in radians.
# Hair parts in a star where the scalp faces against the comb: at the crown, or on no part of the scalp at all.
LOCKS = dict(
    fringe=(lambda h, front: .006 + .036 * ramp(.46, .74, h) * (1 - .55 * ramp(.86, .98, front)), (.35, .80, -.60), .42, -.25),
    slick=(lambda h, front: .006 + .054 * ramp(.42, .66, h), (.10, -.95, .10), .40, -.10),
    quiff=(lambda h, front: .006 + .036 * ramp(.48, .80, h) * (.40 + .60 * front), (.30, -.75, .60), .80, -.10),
    swept=(lambda h, front: .011 + .054 * ramp(.36, .66, h), (.70, -.45, .60), .60, -.05),
    parted=(lambda h, front: .009 + .050 * ramp(.42, .68, h) * (.65 + .35 * front), (-.72, -.45, .62), .70, -.05))
# Sides and nape are clipped short, whatever hangs over them: a length in metres that layers show better than locks. Single locks begin where the hair is longer.
CLIPPED = lambda h, front: .0022 + .0050 * ramp(.10, .55, h)
LOCK = .010, .017
# How the barber fades the sides: the height at which no hair stands off the skin, and that from which it is full. Below lies a shadow of stubble, which runs
# out over four centimetres. Behind the ears all of it runs down to the nape.
FADES = dict(fade=(.22, .60), afro=(-.02, .28), curls=(.18, .54), crew=(.08, .52), crop=(.06, .44), fringe=(.12, .50), slick=(.18, .54), quiff=(.10, .50),
             swept=(-.22, .14), parted=(.00, .36), none=(-.90, -.40))


def full(style, h, front, lower=0):
    """How full the hair stands, 0 to 1, or how dense the stubble is that begins so much lower."""
    bare, thick = FADES[style]
    return ramp(bare - lower, thick - lower / 3, h + .42 * ramp(.62, .20, front))


class Scalp:
    """Where hair grows on a head."""

    def __init__(self, him, sheet):
        plain = skins.centre(heads.model()["mean"])
        inside = skins.hair(plain, heads.ear())
        # How deep in the hair each vertex is, 0 on the hairline and 1 two centimetres behind it.
        self.depth = np.clip(inside / 20, 0, 1)
        self.keep = [i for i, f in enumerate(him.faces) if inside[list(f)].max() > 0]
        self.faces, self.sheet = him.faces, sheet
        self.v, self.n, self.w = him.v, him.n, him.w
        # The height on the head, 0 at the eyes and 1 at the crown, and how far a place lies from its back, 0 to 1 at the hairline of the forehead.
        eyes = (him.eyes[0][0][2] + him.eyes[1][0][2]) / 2
        skull = self.v[np.unique([k for i in self.keep for k in self.faces[i]])]
        above = skull[skull[:, 2] > eyes + .06, 1]
        self.high, self.front = (self.v[:, 2] - eyes) / (skull[:, 2].max() - eyes), ramp(above.min(), above.max(), self.v[:, 1])
        near = self.v[:, 2] > him.chin
        near[max(max(f) for f in him.faces) + 1:] = False
        self.ground = np.where(near)[0]


def curls(scalp, style):
    """Tight curls and clipped hair as layers over the scalp. The shader leaves of each layer only what the hair reaches.

    The unwrap spreads the scalp around the crown, half a metre wide. The colour holds the layer, 0 to 1, the length there as a share of five centimetres, and
    how thick the hair stands, which falls to nothing at the hairline and where the barber has faded it."""
    h, front = scalp.high, scalp.front
    dense = full(style, h, front)
    if style in LOCKS:
        # Under the locks nobody sees them.
        dense = dense * ramp(LOCK[1] * 1.6, LOCK[0], LOCKS[style][0](h, front))
    # The layers need far fewer corners than the skull below them.
    at, faces = heads.thin(scalp.v, [scalp.faces[i] for i in scalp.keep if dense[list(scalp.faces[i])].max() > .02], .22)
    of = lambda values: nearest(at, scalp.v, values.reshape(len(values), -1), 4)
    n, weight = of(scalp.n), of(scalp.w)
    n /= np.linalg.norm(n, axis=1, keepdims=True)
    depth, dense, h, front = (of(x)[:, 0] for x in (scalp.depth, dense, h, front))
    # Short at the hairline, so that it does not stand out like the edge of a cap.
    length = CURLS.get(style, CLIPPED)(h, front) * (.25 + .75 * ramp(0, .8, depth)) * (.35 + .65 * dense)
    length = smooth(length[:, None], faces, 1, np.ones(len(at)))[:, 0]
    thick = np.minimum(depth, .40 + .55 * dense) * ramp(0, .05, dense)
    layers = int(np.clip(np.ceil(length.max() / .0011), 5, 20))
    # Straight lines from the crown keep their length on the flat, as on a map around the pole.
    centre = np.array([0, (at[:, 1].min() + at[:, 1].max()) / 2, at[:, 2].max() - .10])
    ball = at - centre
    radius = np.linalg.norm(ball, axis=1)
    arc = np.arccos(np.clip(ball[:, 2] / radius, -1, 1)) * radius.mean()
    bearing = np.arctan2(ball[:, 0], ball[:, 1])
    flat = np.stack((arc * np.sin(bearing), arc * np.cos(bearing)), 1) / .5 + .5
    vs, fs, shade = [], [], []
    for k in range(layers):
        t = (k + 1) / layers
        vs.append(at + n * (t * length[:, None] + .0008))
        fs += [tuple(i + k * len(at) for i in f) for f in faces]
        shade.append(np.stack((np.full(len(at), t), length / .05, thick), 1))
    uv = [[tuple(flat[i]) for i in f] for f in faces] * layers
    return Part("Hair", np.concatenate(vs), fs, uv, uv, np.tile(weight, (layers, 1)), np.concatenate(shade))


def locks(scalp, style):
    """Straight hair as some two thousand flat locks. Each leaves the scalp at a slope, bends the way it is combed and slides over the skull and the
    locks below it.

    The unwrap runs across a lock and along it from the root. The sheet holds a number that is the lock's own, and how deep in the hair its root is,
    0 to 1. Light falls on it as on a round head."""
    long, comb, rise, end = LOCKS[style]
    rng = np.random.default_rng(11)
    v, h, front, depth = scalp.v, scalp.high, scalp.front, scalp.depth
    dense = full(style, h, front)
    depth = np.minimum(depth, .30 + .70 * dense)
    skull, out = v[scalp.ground], scalp.n[scalp.ground]
    # Roots, spread evenly by dropping whatever falls too close to another one.
    tri = np.array([(f[0], f[k], f[k + 1]) for f in (scalp.faces[i] for i in scalp.keep) for k in range(1, len(f) - 1)])
    area = np.linalg.norm(np.cross(v[tri[:, 1]] - v[tri[:, 0]], v[tri[:, 2]] - v[tri[:, 0]]), axis=1)
    from_ = tri[rng.choice(len(tri), 24000, p=area / area.sum())]
    a, b = np.sqrt(rng.random(len(from_))), rng.random(len(from_))
    share = np.stack((1 - a, a * (1 - b), a * b), 1)
    mix = lambda values: np.einsum("ij,ij...->i...", share, values[from_])
    root, deep, high, fore, weight = mix(v), mix(depth), mix(h), mix(front), mix(scalp.w)
    # Where hair is short there are more locks and they are narrower.
    cells, chosen, apart = {}, [], .0046
    room = apart * (.70 + .30 * ramp(.40, .66, high))
    for i in np.where(rng.random(len(root)) < ramp(-.1, .15, deep) * ramp(*LOCK, long(high, fore)))[0]:
        cell = tuple((root[i] / apart).astype(int))
        near = [k for dx in (-1, 0, 1) for dy in (-1, 0, 1) for dz in (-1, 0, 1) for k in cells.get((cell[0] + dx, cell[1] + dy, cell[2] + dz), ())]
        if not near or ((root[near] - root[i]) ** 2).sum(1).min() > room[i] ** 2:
            cells.setdefault(cell, []).append(i)
            chosen.append(i)
    root, deep, high, fore, weight = (x[chosen] for x in (root, deep, high, fore, weight))
    count, steps = len(root), 5

    def ground(q):
        """The skull's height below each point and its direction there."""
        n, foot = np.empty_like(q), np.empty_like(q)
        for i in range(0, len(q), 400):
            d = ((q[i:i + 400, None] - skull[None]) ** 2).sum(2)
            near = np.argpartition(d, 4, axis=1)[:, :4]
            k = 1 / (np.take_along_axis(d, near, 1) + 1e-6)
            k /= k.sum(1, keepdims=True)
            n[i:i + 400], foot[i:i + 400] = np.einsum("ij,ijk->ik", k, out[near]), np.einsum("ij,ijk->ik", k, skull[near])
        n /= np.linalg.norm(n, axis=1, keepdims=True)
        return ((q - foot) * n).sum(1), n
    # On the sides and the nape hair falls down and back, on top the way it is combed. Neighbours lean the same way.
    length = long(high, fore) * (.65 + .35 * ramp(0, .6, deep)) * rng.uniform(.80, 1.12, count)
    top = ramp(.42, .72, high)[:, None]
    lean = sum(np.sin(root @ rng.normal(0, 130, 3) + rng.uniform(0, 6.3)) for _ in range(4)) * .10 + rng.normal(0, .10, count)
    way = np.array(comb) * top + np.array([0, -.45, -1.]) * (1 - top)
    way += np.stack((np.zeros(count), np.full(count, .5) * (1 - top[:, 0]) * ramp(.55, .8, fore), np.zeros(count)), 1)
    lies = rng.uniform(0, 1, count) * (.0012 + .055 * length)
    at, rows = root.copy(), []
    _, n = ground(root)
    for k in range(steps + 1):
        t = k / steps
        flat = way - n * (way * n).sum(1)[:, None]
        flat /= np.maximum(np.linalg.norm(flat, axis=1, keepdims=True), 1e-6)
        aside = np.cross(n, flat)
        flat = flat * np.cos(lean)[:, None] + aside * np.sin(lean)[:, None]
        slope = (rise * (.30 + .40 * top[:, 0] + .30 * top[:, 0] * fore)) * (1 - t) ** 1.3 + end * t
        along = flat * np.cos(slope)[:, None] + n * np.sin(slope)[:, None]
        rows.append((at.copy(), np.cross(along, n), n.copy()))
        at = at + along * (length / steps)[:, None]
        height, n = ground(at)
        # Nothing goes into the skin, and each lock keeps its own height above it.
        at += n * np.maximum(.0014 + lies * min(t * 3, 1) - height, 0)[:, None]
    wide = .0040 * (1 + 18 * length)
    # Where hair is combed back, a lock that hangs onto the forehead all the same is a short one.
    if comb[1] < 0:
        short = np.where((fore > .75) & (high < .85) & (at[:, 2] < root[:, 2]), .3, 1)[:, None]
        rows = [(root + (at - root) * short, side, n) for at, side, n in rows]
    vs, fs, uv, sheet, facing = [], [], [], [], []
    for k, (at, side, n) in enumerate(rows):
        half = side / np.linalg.norm(side, axis=1, keepdims=True) * (wide * (1 - .45 * (k / steps) ** 2) / 2)[:, None]
        vs += [at - half, at + half]
        facing += [n] * 2
    at = lambda k, s: (2 * k + s) * count
    for k in range(steps):
        for i in range(count):
            fs.append((at(k, 0) + i, at(k, 1) + i, at(k + 1, 1) + i, at(k + 1, 0) + i))
            uv.append([(0, k / steps), (1, k / steps), (1, (k + 1) / steps), (0, (k + 1) / steps)])
            sheet.append([(i / count, deep[i])] * 4)
    print(style, count, "locks", flush=True)
    return Part("Locks", np.concatenate(vs), fs, uv, sheet, np.tile(weight, (2 * steps + 2, 1)), facing=np.concatenate(facing))
