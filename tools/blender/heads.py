"""The heads: twelve men drawn from a statistical model of scanned people, ICT-FaceKit of the University of Southern California (MIT licence).

The model is a mean head and a hundred shapes, the principal components of light-stage scans, scaled so that people scatter by about one in each. A man is
the most probable head that has his measurements (see fit), so he lies among real people in everything that nobody measured as well.
Lengths are in millimetres here, and the axes are x to his left, y up and z forward.
"""
import json
from functools import cache
import numpy as np
import rig
from human import SOURCES
from mesh import Part, nearest, ramp

ICT = SOURCES / "ict"
UNIT = 10                      # millimetres in one unit of the model
SKIN = 11144                   # polygons of the face, the ears, the skull and the neck come first
# Landmarks by vertex number: the model's own table of the 68 points of Multi-PIE, and points on the middle line.
MARKS = [1225, 1888, 1052, 367, 1719, 1722, 2199, 1447, 966, 3661, 4390, 3927, 3924, 2608, 3272, 4088, 3443, 268, 493, 1914, 2044, 1401, 3615, 4240, 4114, 2734, 2509, 978, 4527, 4942, 4857,
         1140, 2075, 1147, 4269, 3360, 1507, 1542, 1537, 1528, 1518, 1511, 3742, 3751, 3756, 3721, 3725, 3732, 5708, 5695, 2081, 0, 4275, 6200, 6213, 6346, 6461, 5518, 5957, 5841, 5702, 5711,
         5533, 6216, 6207, 6470, 5517, 5966]
GLABELLA, SELLION, TIP, MENTON = 2052, 933, 4841, 969
SUBNASALE = MARKS[33]
EYES = (21451, 22221), (23021, 23791)      # the white of the left and of the right eye

# Men of 18 to 29: mean and standard deviation. Means of white men of that age and the shifts by background from Zhuang et al., Ann. Occup. Hyg. 54 (2010),
# 2003 survey of 3997 US workers (stacks.cdc.gov/view/cdc/187926); deviations from its report by Zhuang and Bradtmiller, 2005, table 8 (nap.edu/resource/11815).
# The mouth's height: 20 to 40 years, Sci. Rep. 12 (2022) 21821 (PMC9759541), deviation from 50 Spaniards of 22 (PMC6714104).
MEN = dict(face_length=(118.2, 7.0), bizygomatic=(141.5, 6.9), bigonial=(119.2, 10.4), nose_length=(50.5, 4.1), nose_breadth=(34.3, 4.1), nose_protrusion=(20.7, 2.7),
           lip_length=(48.6, 4.2), pupils=(62.9, 3.6), head_breadth=(151.2, 6.0), head_length=(195.0, 7.4), lips=(14.7, 3.7))
# Footballers carry about five kilograms less fat than those workers of the same height. In the face it is missing over the cheekbones and on the jaw: by eye.
LEAN = dict(bizygomatic=-4.5, bigonial=-7, head_breadth=-2, lips=-1.6, pupils=-1)
SHIFT = dict(white={},
             african=dict(face_length=2.7, nose_breadth=7.6, nose_protrusion=-2.3, nose_length=-1.2, lip_length=3.7, pupils=3.4, head_length=1.5),
             hispanic=dict(nose_breadth=2.7, lip_length=1.5, pupils=1.3),
             asian=dict(bigonial=4.9, nose_breadth=3.5, nose_protrusion=-2.1, pupils=1.5, head_breadth=3.5, head_length=-3.1))


def vertices(name):
    return np.array([line.split()[1:4] for line in open(ICT / f"{name}.obj") if line.startswith("v ")], float) * UNIT


@cache
def model():
    """The mean head, the hundred shapes, the expressions, the polygons and their unwrap. Read once and kept beside the source, because it is 700 MB of text."""
    kept = ICT.parent / "ict.npz"
    if not kept.exists():
        mean = vertices("generic_neutral_mesh")
        corners = [[tuple(int(k) - 1 for k in c.split("/")[:2]) for c in line.split()[1:]] for line in open(ICT / "generic_neutral_mesh.obj") if line.startswith("f ")]
        uv = np.array([line.split()[1:3] for line in open(ICT / "generic_neutral_mesh.obj") if line.startswith("vt ")], float)
        names = json.load(open(ICT / "vertex_indices.json"))["expressions"]
        square = lambda k: np.array([[c[k] for c in f] + [-1] * (4 - len(f)) for f in corners])
        np.savez(kept, mean=mean, shapes=np.array([vertices(f"identity{i:03d}") - mean for i in range(100)], np.float32), names=names,
                 moves=np.array([vertices(n) - mean for n in names], np.float32), faces=square(0), corners=square(1), uv=uv)
    return dict(np.load(kept))


@cache
def regions():
    """The vertices among which the widest place is looked for: the cheekbones in front of the ears, the wings of the nose, the skull above the ears."""
    v = model()["mean"]
    skin = np.unique(model()["faces"][:SKIN])
    skin = skin[skin >= 0]
    x, y, z = v[skin].T
    return dict(bizygomatic=skin[(y > -15) & (y < 35) & (z > 45) & (z < 90)], nose_breadth=skin[(np.abs(x) < 26) & (y > -12) & (y < 6) & (z > 103)], head_breadth=skin[(y > 55) & (y < 120)],
                back=skin[(z < 0) & (y > 20)])


def measure(v):
    """The distances of MEN on a head, by the definitions of the survey. The corner of the jaw lies between two of the model's landmarks."""
    far = lambda a, b: np.linalg.norm(v[a] - v[b])
    wide = lambda name: np.ptp(v[regions()[name], 0])
    pupils = [v[a:b].mean(0) for a, b in EYES]
    return dict(face_length=far(SELLION, MENTON), bizygomatic=wide("bizygomatic"), bigonial=(far(MARKS[3], MARKS[13]) + far(MARKS[4], MARKS[12])) / 2, nose_length=far(SELLION, SUBNASALE),
                nose_breadth=wide("nose_breadth"), nose_protrusion=far(TIP, SUBNASALE), lip_length=far(MARKS[48], MARKS[54]), pupils=np.linalg.norm(pupils[0] - pupils[1]),
                head_breadth=wide("head_breadth"), head_length=v[GLABELLA, 2] - v[regions()["back"], 2].min(), lips=far(MARKS[51], MARKS[57]))


def expected(background):
    """Means and deviations for a man whose background is a mixture: shares by name."""
    return {k: (mean + LEAN.get(k, 0) + sum(share * SHIFT[b].get(k, 0) for b, share in background.items()), sd) for k, (mean, sd) in MEN.items()}


def fit(background, seed, spread=.6, within=1.0, exact=.2):
    """The head of one man: his shares in the hundred shapes.

    His measurements are drawn from those of his background, no further than `within` standard deviations from the mean, and everything else from the model itself with
    `spread` of its scatter, which keeps out the extremes. Of all heads he is then the most probable one that has the measurements to `exact` standard
    deviations (Gauss-Newton on a linear model with a normal prior, that is Tikhonov's regularisation)."""
    chance = np.random.default_rng(seed)
    mean, shapes = model()["mean"], model()["shapes"]
    own = chance.normal(0, spread, len(shapes)) * (np.abs(np.arange(len(shapes))) < 60)
    want = {k: m + sd * np.clip(chance.normal(0, .6), -within, within) for k, (m, sd) in expected(background).items()}
    sds = np.array([MEN[k][1] for k in want])
    at = own.copy()
    of = lambda v: np.array(list(measure(v).values()))
    for _ in range(4):
        here = mean + np.tensordot(at, shapes, 1)
        now = of(here)
        slope = np.array([of(here + shape) - now for shape in shapes]).T / sds[:, None] / exact
        miss = (np.array(list(want.values())) - now) / sds / exact
        # Minimise |at - own|^2 / spread^2 + |miss|^2.
        a = slope.T @ slope + np.eye(len(shapes)) / spread ** 2
        at = at + np.linalg.solve(a, slope.T @ miss + (own - at) / spread ** 2)
    return at


def head(shares):
    return model()["mean"] + np.tensordot(shares, model()["shapes"], 1)


def even(v, share=.8):
    """Most of what differs between the two halves of a face goes. Nobody is quite symmetrical, but scans of unknown people are less so than faces that please."""
    from scipy.spatial import cKDTree
    mean = model()["mean"]
    other = cKDTree(mean).query(mean * (-1, 1, 1))[1]
    return v * (1 - share / 2) + v[other] * (-1, 1, 1) * share / 2


def trained(v):
    """The face of a man who runs ten kilometres twice a week, out of the same head: hollow below the cheekbones, a firm edge to the jaw with nothing hanging under it, and
    a stronger brow and chin. The mean of the model is the mean of men and women, with a brow that stands out by one millimetre instead of five and lies too high over
    the eyes, so without this every face looks like a boy's. Sculpted by eye."""
    v = v.copy()
    m = v[MARKS]
    # The lower face of a man is longer, and his skull smaller for the size of his face.
    below, above = np.minimum(v[:, 1] - m[33][1], 0), np.maximum(v[:, 1] - m[24][1] - 8, 0)
    v[:, 1] += .055 * below * (v[:, 1] > m[8][1] - 25) - .085 * above
    v[:, 0] *= 1 - .03 * np.clip(above / 50, 0, 1)
    m = v[MARKS]
    # A little narrower the further down, in front of the ears.
    low = np.clip((v[SELLION, 1] - v[:, 1]) / 75, 0, 1) * ramp(20, 60, v[:, 2])
    v[:, 0] *= 1 - .045 * low
    out = np.zeros_like(v)

    def push(centre, way, amount, wide):
        near = np.exp(-(((v - centre) ** 2).sum(1)) / (2 * wide * wide))
        out[:] += near[:, None] * np.array(way, float) / np.linalg.norm(way) * amount

    # x runs to his left: the marks of his right side come first.
    for s, jaw, mouth, eye, brow, inner in ((-1, m[:9], m[48], m[36], m[19], m[21]), (1, m[16:7:-1], m[54], m[45], m[24], m[22])):
        push((jaw[3] + mouth) / 2 + (0, 12, 0), (-s, 0, -.45), 5.6, 15)          # the hollow of the cheek
        push((eye + jaw[1]) / 2 + (0, -13, 0), (.7 * s, .1, .7), 2.1, 11)        # the cheekbone
        push(jaw[4], (.8 * s, -.5, .1), 2.6, 9)                                  # the corner of the jaw
        push(jaw[5] + (0, -15, -22), (-.5 * s, .8, -.3), 6, 14)                  # below its edge
        push((brow + inner) / 2 + (0, -5, 0), (0, -.25, 1), 3, 9)              # the ridge over the eye
        push(jaw[7], (.7 * s, -.2, .3), 1.9, 8)
        push(brow + (0, -2, 0), (0, -1, .1), 2.6, 11)                            # the brow itself, lower and straighter
    push(v[MENTON] + (0, 9, 0), (0, 0, 1), 3, 12)
    return v + out


def polygons(start, end):
    return [tuple(int(i) for i in f if i >= 0) for f in model()["faces"][start:end]]


@cache
def ear():
    """1 for the vertices of both ears: they stand out from the side of the skull, whose curve runs on underneath them."""
    v = model()["mean"] - model()["mean"][SELLION] * (0, 1, 1)
    skin = np.unique([i for f in polygons(0, SKIN) for i in f])
    x, y, z = v[skin].T
    x = np.abs(x)
    beside = (z > -150) & (z < -45) & (y > -95) & (y < 45) & (x > 45)
    box = (z > -130) & (z < -62) & (y > -74) & (y < 12)
    terms = lambda y, z: np.stack((np.ones_like(y), y, z, y * y, y * z, z * z, y ** 3, z ** 3), 1)
    plain = beside & ~box
    curve = np.linalg.lstsq(terms(y[plain] / 50, (z[plain] + 100) / 50), x[plain], rcond=None)[0]
    out = np.zeros(len(v))
    out[skin[box & beside]] = (x - terms(y / 50, (z + 100) / 50) @ curve)[box & beside] > 3
    return out


# The scanned people looked into a ring of cameras with wide eyes, 10.9 mm open over the pupil in our pictures. Men of 20 to 40 have 9.8 mm (PMC9759541): the lids
# come down by this share of a blink.
RELAXED = .11
# Faces the game can make, as shares of the model's own expressions, which come from scans as well. Names without a side stand for both. AthletePose.cs mixes them.
EXPRESSIONS = dict(
    Blink=dict(eyeBlink=1 - RELAXED),
    Strain=dict(browDown=.75, eyeSquint=.7, cheekSquint=.4, noseSneer=.5, mouthStretch=.5, mouthUpperUp=.35, mouthLowerDown=.5, jawOpen=.12),
    Joy=dict(mouthSmile=.95, cheekSquint=.6, eyeSquint=.35, browOuterUp=.35, browInnerUp=.2, mouthUpperUp=.30, mouthLowerDown=.25, jawOpen=.42),
    Grief=dict(browInnerUp=.9, browDown=.25, mouthFrown=.65, mouthShrugLower=.35, eyeSquint=.15, mouthPress=.2))
# What a face looks like while nothing happens: nobody alive is quite blank.
MOODS = dict(easy=dict(mouthSmile=.10, browDown=.24), calm=dict(eyeSquint=.02, mouthPress=.10, browDown=.26), open=dict(browDown=.16, mouthSmile=.08), keen=dict(browDown=.36, eyeSquint=.05))


def shift(shares):
    """How far an expression moves each vertex."""
    m = model()
    names = [str(n) for n in m["names"]]
    out = np.zeros_like(m["mean"])
    for name, share in shares.items():
        for n in ([name] if name in names else [name + "_L", name + "_R"]):
            out += m["moves"][names.index(n)] * share
    return out


def game(v):
    """From the model's millimetres to metres in the axes of the game: x to the right, y forward, z up."""
    return np.stack((-v[..., 0], v[..., 2], v[..., 1]), -1) * .001


def ball(white):
    """The sphere through the white of an eye: centre and radius (least squares)."""
    found = np.linalg.lstsq(np.c_[2 * white, np.ones(len(white))], (white ** 2).sum(1), rcond=None)[0]
    return found[:3], np.sqrt(found[3] + found[:3] @ found[:3])


def thin(v, faces, share):
    """Fewer polygons for what is seen in passing: Blender's edge collapse. Returns the new vertices and faces."""
    import bpy
    mesh = bpy.data.meshes.new("thin")
    used = np.unique([i for f in faces for i in f])
    index = {int(k): i for i, k in enumerate(used)}
    mesh.from_pydata(v[used].tolist(), [], [tuple(index[i] for i in f) for f in faces])
    obj = bpy.data.objects.new("thin", mesh)
    bpy.context.scene.collection.objects.link(obj)
    modifier = obj.modifiers.new("thin", "DECIMATE")
    modifier.ratio = share
    done = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    out = np.array([p.co for p in done.vertices]), [tuple(p.vertices) for p in done.polygons]
    bpy.data.objects.remove(obj)
    return out


def crown(faces, way):
    """The polygons of a tooth that the gums leave bare. way: 1 if it stands up, -1 if it hangs down. The crown of a front tooth is 9 to 11 mm long."""
    y = model()["mean"][:, 1] * way
    edge = max(y[list(f)].max() for f in faces)
    return [f for f in faces if y[list(f)].min() > edge - 11.5]


class Head:
    """The head of one man on his body: v are all vertices of the model in game metres, moves how far each expression shifts them."""

    def __init__(self, spec, crown, axis, radius):
        """crown: how high the top of the skull is. axis: the middle of the body's neck at a height. radius: how far the body's skin is from it that way."""
        raw = trained(even(head(fit(spec["background"], spec["seed"])))) + shift(MOODS[spec["mood"]] | dict(eyeBlink=RELAXED))
        # Some of the scanned people held their lips a little apart. The jaw closes until they meet.
        upper, lower = MARKS[62], MARKS[66]
        jaw = shift(dict(jawOpen=1))
        raw -= jaw * (raw[upper, 1] - raw[lower, 1] + .5) / (jaw[upper, 1] - jaw[lower, 1])
        self.v, self.faces = game(raw), polygons(0, SKIN)
        self.moves = {name: game(shift(shares)) for name, shares in EXPRESSIONS.items()}
        used = np.unique([i for f in self.faces for i in f])
        self.v[:, 2] += crown - self.v[used, 2].max()
        self.chin = self.v[MENTON, 2]
        # The neck stands on that of the body: both have their middle in one place where the collar lies, and from the chin down one skin runs into the other.
        ring = used[np.abs(self.v[used, 2] - (self.chin - .055)) < .006]
        self.v[:, 1] += axis(self.chin - .055)[1] - (self.v[ring, 1].min() + self.v[ring, 1].max()) / 2
        # The collar stands higher behind the neck than in front of it.
        behind = np.clip((axis(self.chin)[1] - self.v[:, 1]) / .055, 0, 1)
        into = ramp(self.chin - .012, self.chin - .060, self.v[:, 2] - .055 * behind)
        for i in used[into[used] > 0]:
            middle = axis(self.v[i, 2])
            out = (self.v[i] - middle) * (1, 1, 0)
            own = np.linalg.norm(out)
            other = radius(middle, out / own)
            if other is not None:
                self.v[i] += out / own * np.clip(other - own, -.03, .03) * into[i]
        self.n = normals(self.v, self.faces)
        self.marks = self.v[MARKS]
        self.eyes = [ball(self.v[a:b]) for a, b in EYES]

    def weigh(self, body, w):
        """The skull moves as one. The neck bends as that of the body does."""
        self.w = nearest(self.v, body, w)
        whole = np.zeros(len(rig.BONES))
        whole[rig.BONES.index("Head")] = 1
        firm = ramp(self.chin - .035, self.chin + .010, self.v[:, 2] + .35 * np.minimum(self.v[:, 1] - self.v[MENTON, 1] + .06, 0) * -1)[:, None]
        self.w = self.w * (1 - firm) + whole * firm

    def skin(self, sheet):
        corners = [[tuple(c) for c in q[:len(f)]] for f, q in zip(self.faces, sheet)]
        return Part("Head", self.v.copy(), self.faces, corners, corners, self.w, moves=self.moves)

    def loose(self, slot, faces, mark, share):
        """A thinner copy of some polygons that all have one place on the sheet."""
        v, faces = thin(self.v, faces, share) if share < 1 else (self.v, faces)
        carried = lambda values: nearest(v, self.v, values, 1)
        uv = [[mark] * len(f) for f in faces]
        return Part(slot, v, faces, uv, uv, carried(self.w), moves={k: carried(d) for k, d in self.moves.items()})

    def mouth(self):
        """Teeth, gums with the tongue, and the hollow behind the lips share the material of the eyes. The shader knows them by a U of 3, 4 and 5. V numbers the
        teeth from the middle outwards, from 20 for the lower ones, and a half, because the shader draws the gaps at whole numbers."""
        # Polygons of the teeth from the second bicuspid on the left to that on the right, above and below: the model's own table.
        upper = [17593, 17718, 17886, 17980, 18054, 18128, 18202, 18276, 18370, 18538, 18663]
        lower = [19832, 19973, 20104, 20194, 20289, 20373, 20457, 20552, 20642, 20773, 20914]
        parts = [self.loose("Eye", crown(polygons(a, b), way), (3, first + 4.5 - min(k, 9 - k)), 1)
                 for first, row, way in ((0, upper, -1), (20, lower, 1)) for k, (a, b) in enumerate(zip(row[:-1], row[1:]))]
        return [*parts, self.loose("Eye", polygons(14034, 17006), (4, 0), .14), self.loose("Eye", polygons(11144, 13226), (5, 0), .20)]

    def lashes(self):
        """Of the model's strips one for each lid. They share the material of the brows, and the shader finds their picture by a U above 2: see brows in textures.py."""
        m = model()
        for start in (25304, 25844):
            for strip, low in ((0, .5), (3, 0)):
                rows = slice(start + strip * 90, start + (strip + 1) * 90)
                at = m["uv"][m["corners"][rows]]
                at = (at - at.min((0, 1))) / np.ptp(at, (0, 1))
                yield polygons(rows.start, rows.stop), [[(2 + a, low + b / 2) for a, b in f] for f in at]

    def lash(self):
        faces, uv = zip(*self.lashes())
        faces, uv = sum(faces, []), sum(uv, [])
        return Part("Brow", self.v.copy(), faces, uv, uv, self.w, moves=self.moves)

    def brows(self, style):
        """Two strips on the skin along the brows of the scan, from the nose outwards. Picture number style of brows.png lies on them."""
        from mathutils.bvhtree import BVHTree
        tree = BVHTree.FromPolygons(self.v.tolist(), self.faces)
        along, across, half = np.linspace(-.06, 1.10, 23), np.linspace(-1, 1, 7), .0086
        left, top, n = style % 2 / 2, 1 - style // 2 / 8, len(across)
        cells = [(i * n + j, i * n + j + 1, (i + 1) * n + j + 1, (i + 1) * n + j) for i in range(len(along) - 1) for j in range(n - 1)]
        uv = [(left + a / 2, top - (1 - b) / 16) for a in np.linspace(0, 1, len(along)) for b in across]
        out, faces, weight, moved = [], [], [], {k: [] for k in self.moves}
        for marks in (self.marks[21:16:-1], self.marks[22:27]):
            line = np.stack([np.polyval(np.polyfit(np.linspace(0, 1, 5), marks[:, k], 3), along) for k in range(3)], 1)
            # The landmarks are set along the upper edge of the brow, and men's lie lower over the eye than that.
            line -= (0, 0, .0080)
            way = np.gradient(line, axis=0)
            faces += [tuple(len(out) + a for a in f) for f in cells]
            for at, ahead in zip(line, way):
                _, up, _, _ = tree.find_nearest(at.tolist())
                side = np.cross(up, ahead)
                side *= np.sign(side[2]) / np.linalg.norm(side)
                for b in across:
                    hit, up_, face, _ = tree.find_nearest((at + side * b * half).tolist())
                    near = list(self.faces[face])
                    share = 1 / (np.linalg.norm(self.v[near] - np.array(hit), axis=1) + 1e-5)
                    share /= share.sum()
                    out.append(np.array(hit) + np.array(up_) * .0006)
                    weight.append(share @ self.w[near])
                    for k, d in self.moves.items():
                        moved[k].append(share @ d[near])
        corners = [[uv[a] for a in f] for f in cells] * 2
        return Part("Brow", np.array(out), faces, corners, corners, np.array(weight), moves={k: np.array(d) for k, d in moved.items()})


def normals(v, faces):
    """Of the vertices, weighted by the area around them."""
    n = np.zeros_like(v)
    for size in (3, 4):
        f = np.array([q for q in faces if len(q) == size])
        if len(f):
            up = np.cross(v[f[:, 2]] - v[f[:, 0]], v[f[:, -1]] - v[f[:, 1]])
            for k in range(size):
                np.add.at(n, f[:, k], up)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)

