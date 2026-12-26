"""Hair that is grown: bundles of strands on narrow cards that start in the scalp, bend over the skull and lie on each other as the cut wants it.

    python hair.py             draws the bundles, godot/textures/strands.webp

All heads share that picture, and heads.py calls grow for each. Red is how light a strand is, green how deep in its bundle it lies, blue how far it is from the root,
and alpha where there is any hair. Roots are at the bottom.
"""
import sys
from pathlib import Path
import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import rig
from mesh import Part, normals, ramp

# The picture: two rows of eight bundles, the first four of a row thick, the last thin at the edges, and under them the lashes of an upper and a lower lid.
SIZE, CELLS, TALL = 1024, 8, 384
LASH_UP, LASH_LOW = (768, 160), (928, 96)      # first row and height
# Where hair begins, all the way round: degrees from straight ahead and millimetres above the eyes. From the middle of the forehead over the corner of the temple down to the
# end of the sideburn, up in front of the ear, over it, and down behind it to the nape.
HAIRLINE = [(0, 67), (16, 68), (30, 66), (39, 60), (45, 51), (49, 41), (54, 31), (60, 22), (66, 12), (69, 2), (71, -9), (73, -20), (76, -27), (81, -26), (83, -12), (85, 0),
            (89, 9), (97, 15), (106, 12), (113, 1), (118, -12), (123, -27), (131, -41), (146, -53), (165, -59), (180, -61)]
# The cuts, from photographs of footballers. Lengths in millimetres: on top at the crown and at the forehead, and at the edge between the top and the sides. sides: how long the
# sides are at the bottom, in the middle and further up, as a share of that edge. part: how far the top is combed to his left (-1 to 1), back: how far backwards. rise: how
# steeply hair leaves the scalp at the forehead and further back, in degrees. messy: how far strands stray, in degrees.
CUTS = dict(
    quiff=dict(top=26, front=40, edge=13, sides=(.03, .10, .26, .58), part=.55, back=.95, rise=(66, 26), messy=9),
    swept=dict(top=30, front=36, edge=13, sides=(.04, .14, .32, .64), part=.95, back=.35, rise=(48, 24), messy=9),
    crop=dict(top=20, front=18, edge=10, sides=(.05, .14, .34, .66), part=.15, back=-.55, rise=(26, 22), messy=12),
    short=dict(top=11, front=12, edge=8, sides=(.06, .20, .42, .72), part=.10, back=.1, rise=(48, 34), messy=11),
)


def _strand(canvas, points, width, tone, depth):
    """Draws one hair as a chain of short lines that get thinner towards the tip. canvas: red, green, blue and alpha, drawn four times as large."""
    import cv2
    n = len(points) - 1
    for i in range(n):
        t = i / n
        thick = max(1, int(round(width * (1 - .75 * t ** 2))))
        shade = (float(tone * (.80 + .20 * t)), float(depth), float(t), 1.)
        cv2.line(canvas, tuple(int(x) for x in points[i]), tuple(int(x) for x in points[i + 1]), shade, thick, cv2.LINE_8)


def draw():
    """The picture of all bundles."""
    big, random = 4, np.random.default_rng(4)
    out = np.zeros((SIZE, SIZE, 4), np.float32)

    def cell(wide, tall, strands):
        canvas = np.zeros((tall * big, wide * big, 4), np.float32)
        for points, width, tone, depth in strands:
            _strand(canvas, points * big, width * big, tone, depth)
        small = canvas.reshape(tall, big, wide, big, 4).mean((1, 3))
        # Colours of what is there, not mixed with the black of what is not.
        small[..., :3] /= np.maximum(small[..., 3:], 1e-3)
        return small
    wide = SIZE // CELLS
    for row in range(2):
        for k in range(CELLS):
            sparse = k >= 4
            count = (26 if sparse else 54) + int(random.integers(-4, 5))
            strands = []
            # A lock comes to two or three loose points: strands lean a little towards the nearest of them, and no two are as long.
            tips = np.sort(random.uniform(.12, .88, 3)) * wide
            for i in range(count):
                depth = i / count
                x0 = wide * random.uniform(.07, .93)
                tip = tips[np.argmin(np.abs(tips - x0))]
                reach = TALL * np.clip(random.uniform(.55, 1.02) if random.random() < .75 else random.uniform(.30, .65), .25, .985)
                t = np.linspace(0, 1, 14)
                x = x0 + (tip - x0) * t ** 1.8 * random.uniform(.15, .60) + random.normal(0, 2.2) * np.sin(np.pi * t * random.uniform(.7, 1.6)) + random.normal(0, 4.0) * t
                y = TALL - 1 - reach * t
                strands.append((np.stack((np.clip(x, 2, wide - 3), y), 1), random.uniform(1.5, 2.5), np.clip(random.normal(.60, .17), .2, 1) * (.60 + .40 * depth), depth))
            out[row * TALL:(row + 1) * TALL, k * wide:(k + 1) * wide] = cell(wide, TALL, strands)
    # Lashes: in little groups, longest a little outside the middle, bent outwards.
    for (first, tall), count, longest in ((LASH_UP, 105, .66), (LASH_LOW, 62, .42)):
        strands, x = [], 0
        for i in range(count):
            at = (i + random.uniform(-.3, .3)) / count
            group = np.round(at * count / 4) * 4 / count
            size = tall * longest * (.45 + .55 * np.sin(np.pi * np.clip(at * .9 + .08, 0, 1)) ** .8) * random.uniform(.72, 1)
            t = np.linspace(0, 1, 10)
            lean = (at - .42) * tall * 1.1
            x = SIZE * at + (group - at) * SIZE * .5 * t + lean * t ** 1.5
            strands.append((np.stack((np.clip(x, 3, SIZE - 4), tall - 1 - size * t ** .9), 1), random.uniform(2.0, 3.0), random.uniform(.3, .5), .5))
        out[first:first + tall] = cell(SIZE, tall, strands)
    return out


class Scalp:
    """The part of a head where hair grows: its points, the way out of it, and the ways hair lies on it."""

    def __init__(self, v, faces, eyes):
        """v and faces: the skin of a head. eyes: how high the middle of the eyes is."""
        from scipy.spatial import cKDTree
        self.v, self.n, self.faces, self.eyes = v, normals(v, faces), faces, eyes
        high = v[v[:, 2] > eyes + .02]
        self.middle = np.array([0, (high[:, 1].min() + high[:, 1].max()) / 2, eyes + .030])
        self.tree = cKDTree(v)

    def near(self, q):
        """The normal of the scalp under points and how far they are above it, between the closest points of the mesh."""
        far, i = self.tree.query(q, k=6)
        share = 1 / (far ** 2 + 1e-7)
        share /= share.sum(1, keepdims=True)
        n = np.einsum("ij,ijk->ik", share, self.n[i])
        n /= np.linalg.norm(n, axis=1, keepdims=True)
        return n, np.einsum("ij,ij->i", share, np.einsum("ijk,ijk->ij", q[:, None] - self.v[i], self.n[i]))

    def places(self, q):
        """The angle from straight ahead, 0 to 180 degrees, and the height above the eyes in millimetres."""
        d = q - self.middle
        return np.degrees(np.abs(np.arctan2(d[:, 0], d[:, 1]))), (q[:, 2] - self.eyes) * 1000

    def top(self, q):
        """1 on top of the head, 0 on its sides and its back. The edge between them runs from the corners of the forehead round above the ears."""
        around, high = self.places(q)
        return ramp(-9, 9, high - self.edge(around))

    @staticmethod
    def edge(around):
        return np.interp(around, (0, 35, 50, 70, 95, 130, 180), (40, 46, 53, 59, 61, 57, 46))

    def inside(self, q):
        """How far from the hairline points are, in millimetres: positive where hair grows. Measured on the unrolled head."""
        around, high = self.places(q)
        p, line = np.stack((around * 1.4, high), 1), np.array(HAIRLINE, float) * (1.4, 1)
        a, d = line[:-1], np.diff(line, axis=0)
        t = np.clip(np.einsum("ijk,jk->ij", p[:, None] - a, d) / (d ** 2).sum(1), 0, 1)
        off = p[:, None] - a - t[..., None] * d
        far = np.sqrt((off ** 2).sum(2))
        # Whoever is above the line at his angle is inside, but the line goes back on itself at the sideburn: count how often a way straight up crosses it.
        x = p[:, 0] + 1e-6
        over = (a[:, 0] <= x[:, None]) != (a[:, 0] + d[:, 0] <= x[:, None])
        with np.errstate(divide="ignore", invalid="ignore"):
            cross = a[:, 1] + (x[:, None] - a[:, 0]) / d[:, 0] * d[:, 1]
        crossed = (over & (cross > p[:, 1:])).sum(1)
        return np.where(crossed % 2 == 0, 1, -1) * far.min(1)

    def length(self, q, cut, random=None):
        """How long the hair is, in millimetres."""
        around, high = self.places(q)
        foot = np.interp(around, (0, 50, 66, 76, 90, 113, 125, 150, 180), (30, 20, -4, -26, 4, -4, -26, -50, -60))
        up = np.clip((high - foot) / (self.edge(around) - foot), 0, 1)
        side = cut["edge"] * np.interp(up, (0, .25, .5, .75, 1), (*cut["sides"], 1))
        ahead = ramp(-.01, .065, q[:, 1] - self.middle[1])
        top = self.top(q)
        long = side * (1 - top) + (cut["top"] * (1 - ahead) + cut["front"] * ahead) * top
        # It gets shorter towards its edge, where the finest hairs grow.
        return long * ramp(-1, 9, self.inside(q)) ** .5

    def flow(self, q, n, part, back):
        """The way hair lies on the scalp: away from the whorl at the back of the crown, on top combed aside, and at the forehead backwards."""
        whorl = self.middle + np.array([.012, -.052, .080])
        away = q - whorl
        away[:, 2] -= .02 * (1 - self.top(q))
        ahead = ramp(-.03, .05, q[:, 1] - self.middle[1])[:, None] * self.top(q)[:, None]
        way = away / np.linalg.norm(away, axis=1, keepdims=True)
        way = way * (1 - .80 * ahead) + ahead * (np.array([-1., 0, 0]) * part - np.array([0, 1., 0]) * back)
        # At the temples it lies close and runs back and down over the ears, instead of standing off to the side.
        temple = (ramp(.030, .055, np.abs(q[:, 0])) * ramp(-.01, .04, q[:, 1] - self.middle[1]))[:, None]
        way = way * (1 - .75 * temple) + temple * np.array([0, -.62, -.38])
        way = way - np.einsum("ij,ij->i", way, n)[:, None] * n
        return way / np.maximum(np.linalg.norm(way, axis=1, keepdims=True), 1e-6)


def _noise(q, size, random):
    """A smooth random number for each point, about -1 to 1: sums of waves about so many metres long."""
    waves = random.normal(0, 2 * np.pi / size / 1.7, (12, 3))
    return np.sin(q @ waves.T + random.uniform(0, 6.3, 12)).sum(1) / np.sqrt(6)


def _roots(scalp, density, gap, random):
    """Points on the scalp no closer to each other than gap, a length for each point of the mesh. density: 0 to 1, the chance that something grows there."""
    from scipy.spatial import cKDTree
    tri = np.array([(f[0], f[k], f[k + 1]) for f in scalp.faces for k in range(1, len(f) - 1) if density[list(f)].max() > .05])
    a, b, c = scalp.v[tri].transpose(1, 0, 2)
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1) / 2
    many = int(area.sum() / gap.min() ** 2 * 6)
    k = random.choice(len(tri), many, p=area / area.sum())
    s, t = random.random((2, many))
    s, t = np.where(s + t > 1, 1 - s, s), np.where(s + t > 1, 1 - t, t)
    share = np.stack((1 - s - t, s, t), 1)
    q = np.einsum("ij,ijk->ik", share, scalp.v[tri[k]])
    room, chance = np.einsum("ij,ij->i", share, gap[tri[k]]), np.einsum("ij,ij->i", share, density[tri[k]])
    live = random.random(many) < chance
    q, room = q[live], room[live]
    tree, taken, keep = cKDTree(q), np.zeros(len(q), bool), []
    for i in range(len(q)):
        if not taken[i]:
            keep.append(i)
            taken[tree.query_ball_point(q[i], room[i])] = True
    return q[keep]


def _uneven(q, random):
    """How much a hairline strays from its line, in millimetres."""
    return 1.6 * _noise(q, .012, random) + 1.0 * _noise(q, .005, random)


def drawn(v, faces, eyes, cut, seed, many=70000):
    """Every hair of the scalp as a short stroke on it: root, the way it lies in space, its length in metres, its polygon with the shares of the root in the corners, and how
    strongly it shows. Where hair is short this is all there is to see, and further up it is what shines through between the cards."""
    cut, random, scalp = CUTS[cut], np.random.default_rng(seed + 100), Scalp(v, faces, eyes)
    tri = np.array([(i, 0, k, k + 1) for i, f in enumerate(faces) for k in range(1, len(f) - 1)])
    at = np.array([[faces[i][j] for j in js] for i, *js in tri])
    near = scalp.inside(v)[at].max(1) > -6
    tri, at = tri[near], at[near]
    a, b, c = v[at].transpose(1, 0, 2)
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    k = random.choice(len(tri), many, p=area / area.sum())
    s, t = random.random((2, many))
    s, t = np.where(s + t > 1, 1 - s, s), np.where(s + t > 1, 1 - t, t)
    share = np.stack((1 - s - t, s, t), 1)
    q = np.einsum("ij,ijk->ik", share, v[at[k]])
    depth = scalp.inside(q) + _uneven(q, random)
    live = random.random(many) < ramp(-2.5, 6, depth) ** 1.3
    q, k, share, depth = q[live], k[live], share[live], depth[live]
    n, _ = scalp.near(q)
    long = scalp.length(q, cut)
    way = scalp.flow(q, n, cut["part"], cut["back"])
    stray = np.radians(14) * random.normal(0, 1, len(q)) + np.radians(10) * _noise(q, .02, random)
    way = way * np.cos(stray)[:, None] + np.cross(n, way) * np.sin(stray)[:, None]
    return q, way, np.clip(long * random.uniform(.7, 1.2, len(q)), .5, 7) / 1000, tri[k], share, long


def grow(v, faces, eyes, cut, seed):
    """The hair of one man as cards, where it is long enough to stand off the scalp. cut: a name of CUTS."""
    cut, random, scalp = CUTS[cut], np.random.default_rng(seed), Scalp(v, faces, eyes)
    top = scalp.top(v)
    inside, long = scalp.inside(v), scalp.length(v, cut)
    q = _roots(scalp, ramp(0, 7, inside + _uneven(v, random)) * ramp(3.0, 6.0, long), np.where(top > .5, .0043, .0040), random)
    n, _ = scalp.near(q)
    top, edge = scalp.top(q), ramp(12, 1, scalp.inside(q))
    front = ramp(.030, .075, q[:, 1] - scalp.middle[1])
    long = scalp.length(q, cut) * random.uniform(.82, 1.10, len(q)) * (1 + .08 * _noise(q, .03, random))
    temple = ramp(.026, .050, np.abs(q[:, 0]))
    lift = np.radians((cut["rise"][1] * (1 - front) + cut["rise"][0] * front) * top * (1 - .72 * temple) + 7 * (1 - top)) * random.uniform(.85, 1.15, len(q))
    # Locks: what grows close together leans the same way.
    stray = np.radians(cut["messy"]) * (_noise(q, .018, random) + .35 * random.normal(0, 1, len(q)))
    out, uv, shade, facing, cards = [], [], [], [], []
    steps = np.where(long > 18, 5, np.where(long > 9, 3, 2))
    for i in range(len(q)):
        at, way, up = q[i] + n[i] * .0004, None, n[i]
        many, length = int(steps[i]), long[i] / 1000
        # At the edge and on the sides only loose strands.
        cell, row = int(random.integers(4, 8) if random.random() < max(.22, edge[i], 1 - top[i]) else random.integers(0, 4)), int(random.integers(0, 2))
        flip, wide = random.random() < .5, (.0036 + .0009 * top[i]) * random.uniform(.8, 1.25)
        # A short card shows only the outer part of the strands, or they would look squeezed.
        root = max(0, 1 - length / .022) * .45
        tone, first = random.random(), len(out)
        for k in range(many + 1):
            t = k / many
            lie = scalp.flow(at[None], up[None], cut["part"], cut["back"])[0]
            aside = np.cross(up, lie)
            lie = lie * np.cos(stray[i]) + aside * np.sin(stray[i])
            # It leaves the scalp steeply and bends over until it nearly lies.
            slope = lift[i] * (1 - .78 * t ** .8)
            want = lie * np.cos(slope) + up * np.sin(slope)
            way = want if way is None else (lambda w: w / np.linalg.norm(w))(way * .5 + want * .5)
            across = np.cross(up, way)
            across /= np.linalg.norm(across)
            width = wide * (1 - .15 * t)
            for side in (-1, 1):
                out.append(at + across * side * width)
                left = (cell + (.03 if (side < 0) != flip else .97)) / CELLS
                uv.append((left, 1 - (row * TALL + TALL * (1 - (root + (1 - root) * t) * .985)) / SIZE))
                shade.append((1 - top[i] * .5 * (1 - t ** .6), tone, 0.))
                f = up * .9 + across * side * .35 + way * .2
                facing.append(f / np.linalg.norm(f))
            if k < many:
                cards.append((first + 2 * k, first + 2 * k + 1, first + 2 * k + 3, first + 2 * k + 2))
                at = at + way * length / many
                normal, above = scalp.near(at[None])
                up = normal[0]
                floor = .0007 + .0004 * t + .0020 * t * top[i]
                if above[0] < floor:
                    at = at + up * (floor - above[0])
    corners = [[uv[j] for j in f] for f in cards]
    w = np.zeros((len(out), len(rig.BONES)))
    w[:, rig.BONES.index("Head")] = 1
    print(f"hair: {len(q)} cards, {2 * len(cards)} triangles")
    return Part("Strands", np.array(out), cards, corners, corners, w, np.array(shade), facing=np.array(facing))


def save():
    from textures import OUT
    from skins import filled
    out = draw()
    # Coverage falls when the picture is made smaller, so what surrounds the strands keeps their colour.
    out[..., :3] = filled(out[..., :3], out[..., 3] > .15)
    Image.fromarray((np.clip(out, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / "strands.webp", quality=92, method=6, exact=True)


if __name__ == "__main__":
    save()
