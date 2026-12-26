"""The shape of every head: ICT-FaceKit of the University of Southern California (MIT licence), a mean head and a hundred shapes measured on scanned people,
matched to the men of the Microsoft Rocketbox library, whose skin was painted from photographs.

The library's faces are coarse, 500 points each, but all 28 lie on their sheet in one way, to the dot. So one careful match (see match) tells for every man
which dot of his photographs belongs to which of the 11 000 points of the scan, and where that point lies on him (see man).
Lengths are in metres, and the axes are those of the game: x to his right, y forward, z up.
"""
import json
from functools import cache
import numpy as np
from human import SOURCES
from mesh import normals, ramp

ICT = SOURCES / "ict"
# The first points and polygons of the scan: the face with its ears, then the skull and the neck, then the hollow of the mouth.
FACE, SKIN, FLESH = 9409, 11248, 13294
FACES = dict(skin=(0, 11144), mouth=(11144, 13226), tongue=(14034, 17006), lashes=(25304, 26384))
WHITES = (21451, 22221), (23021, 23791)      # the white of the left and of the right eye
# Landmarks of the scan by number, on his left where there are two: the model's own table of the 68 points of Multi-PIE, and points read off pictures of it.
MENTON, LIP_UP, LIP_LOW = 969, 5533, 5517
UPPER, LOWER, PART_UP, PART_LOW = (0, 4275, 6200, 6213), (5518, 6461, 6346, 6213), (5533, 6216, 6207), (5517, 6470, 6207)

# The same places on the sheet of the library, 2048 dots wide, read off the photographs of number 21. They are on the right half of the sheet, his left.
# From the inner corner of the eye to the outer: the edge of the upper lid, where the lashes grow, and that of the lower one.
LID_UP = [(1100.5, 585), (1105, 579), (1112, 574), (1120, 570), (1130, 564), (1140, 558.5), (1150, 556.5), (1160, 555.5), (1170, 556), (1180, 557.5), (1190, 560), (1200, 564.5),
          (1210, 571), (1217, 578), (1221, 585), (1223, 592)]
LID_LOW = [(1100.5, 585), (1104, 590), (1108, 591.5), (1113, 593), (1120, 593.5), (1130, 596), (1140, 599), (1150, 602), (1160, 604), (1170, 605), (1180, 606), (1190, 606),
           (1200, 605), (1210, 601.5), (1217, 597), (1223, 592)]
# From the middle to the corner of the mouth: the edges of the lips and the line between them.
LIP_EDGE = [(1024, 804), (1030, 802), (1040, 799), (1050, 798.5), (1060, 799), (1070, 803), (1080, 809), (1090, 816), (1100, 822), (1110, 827), (1121, 832)]
LIP_FOOT = [(1024, 871), (1056, 869), (1084, 859), (1100, 851.5), (1112, 844), (1121, 832)]
PARTING = [(1024, 826.5), (1040, 826), (1050, 826), (1060, 825.5), (1070, 826.5), (1080, 828), (1090, 830), (1100, 831), (1110, 832), (1121, 833)]
# Points of the scan, on either side, and where they lie on the sheet: the rim of the ear, its lobe, the tragus and the hollow; the nostril and the fold beside it.
EAR = {10575: (1535.4, 636.7), 6857: (1593, 734), 7243: (1566, 784), 7123: (1530.6, 850.4), 7113: (1494.6, 838.5), 7030: (1493, 732.6), 7065: (1506.5, 731), 6785: (1488.7, 694.6),
       7268: (1508.7, 644), 7079: (1505, 768)}
NOSE = {4618: (1071, 726), 4613: (1055, 738), 4609: (1036, 731), 4782: (1053, 719.5), 64: (1098, 712), 63: (1097, 702), 1265: (1085, 733), 1139: (1075, 740.5), 68: (1063, 743)}
# The 68 points of Multi-PIE among those of the scan: the model's own table. 0 to 16 run along the jaw, 17 to 26 along the brows, 27 to 35 down the nose, 36 to 47 round the
# eyes and 48 to 67 round the lips, each from his right to his left. After them, first on his left and then on his right, the cheekbone, the middle of the
# cheek, a lower place on it and one above the edge of the jaw, and last the skin under his chin.
MARKS = (1225, 1888, 1052, 367, 1719, 1722, 2199, 1447, 966, 3661, 4390, 3927, 3924, 2608, 3272, 4088, 3443, 268, 493, 1914, 2044, 1401, 3615, 4240, 4114, 2734, 2509, 978, 4527,
         4942, 4857, 1140, 2075, 1147, 4269, 3360, 1507, 1542, 1537, 1528, 1518, 1511, 3742, 3751, 3756, 3721, 3725, 3732, 5708, 5695, 2081, 0, 4275, 6200, 6213, 6346, 6461, 5518,
         5957, 5841, 5702, 5711, 5533, 6216, 6207, 6470, 5517, 5966,
         3424, 1206, 2750, 509, 2445, 204, 3009, 768, 970)
# How far a point stands out from the middle of two others, seen half from the side.
_out = lambda p, a, b, side: tuple(x for i, k in ((p, .5), (a, -.25), (b, -.25)) for x in ((i, 0, .8 * k * side), (i, 1, .6 * k)))
# What can be asked of a face, each a sum of coordinates of those points: (point, axis, share), with the axes across, forward and up.
_wide = lambda a, b: ((a, 0, 1), (b, 0, -1))
_tall = lambda a, b: ((a, 2, 1), (b, 2, -1))
MEASURES = dict(
    cheeks=_wide(1, 15), jaw=_wide(4, 12), lower=_wide(6, 10), chin_out=((8, 1, 1), (27, 1, -1)), chin_down=_tall(27, 8), chin_tall=_tall(57, 8),
    nose_wide=_wide(31, 35), nose_long=_tall(27, 33), nose_out=((30, 1, 1), (31, 1, -.5), (35, 1, -.5)), nose_up=_tall(30, 33),
    bridge=((28, 1, 1), (27, 1, -.667), (30, 1, -.333)), ridge=((29, 1, 1), (27, 1, -.333), (30, 1, -.667)),
    eyes=_wide(36, 45), between=_wide(39, 42), eye_wide=((36, 0, .5), (39, 0, -.5), (42, 0, .5), (45, 0, -.5)),
    brow_up=((19, 2, .5), (24, 2, .5), (36, 2, -.25), (39, 2, -.25), (42, 2, -.25), (45, 2, -.25)), brow_out=((21, 1, .5), (22, 1, .5), (27, 1, -1)),
    mouth=_wide(48, 54), upper=_tall(51, 62), under=_tall(66, 57), philtrum=_tall(33, 51), cheek_out=((2, 1, .5), (14, 1, .5), (27, 1, -1)),
    bones=_wide(69, 68), low=_wide(73, 72), edge=_wide(75, 74), hollow=(*_out(71, 69, 4, 1), *_out(70, 68, 12, -1)), throat=((76, 2, 1), (8, 2, -1)))
# Places of a face that can be changed for themselves, 0 to 1 by how far a point is from the middle between the eyes: aside, ahead and above, in millimetres.
PLACES = dict(jaw=lambda x, y, z: ramp(-56, -84, z), cheeks=lambda x, y, z: ramp(24, 40, x) * ramp(4, -12, z) * ramp(-78, -50, z) * ramp(-75, -45, y),
              nose=lambda x, y, z: ramp(27, 15, x) * ramp(16, 0, z) * ramp(-64, -54, z))
# How widely people scatter in an expression when they are told to look at nothing, next to one for a shape of the skull. Tuned.
STILL = 3
# Which expressions a face at rest cannot have.
NEVER = ("eyeLook", "jawLeft", "jawRight", "mouthLeft", "mouthRight", "Funnel", "Pucker", "Puff")


def game(v):
    """From the model's axes to those of the game."""
    return np.stack((-v[..., 0], v[..., 2], v[..., 1]), -1) * .001


def _points(name):
    """The points of one file in millimetres, which are tenths of its unit."""
    return np.array([line.split()[1:4] for line in open(ICT / f"{name}.obj") if line.startswith("v ")], np.float32) * 10


@cache
def model():
    """The mean head, the hundred shapes, the expressions, the polygons (-1 fills up triangles), their unwrap, all in the axes of the game. Read once and kept beside the source,
    because it is 400 MB of text."""
    kept = ICT.parent / "ict.npz"
    if not kept.exists():
        lines = open(ICT / "generic_neutral_mesh.obj").read().split("\n")
        corners = [[tuple(int(k) - 1 for k in c.split("/")[:2]) for c in line.split()[1:]] for line in lines if line.startswith("f ")]
        uv = np.array([line.split()[1:3] for line in lines if line.startswith("vt ")], float)
        names = json.load(open(ICT / "vertex_indices.json"))["expressions"]
        square = lambda k: np.array([[c[k] for c in f] + [-1] * (4 - len(f)) for f in corners])
        mean = _points("generic_neutral_mesh")
        np.savez(kept, mean=game(mean), shapes=game(np.array([_points(f"identity{i:03d}") - mean for i in range(100)])), names=names,
                 moves=game(np.array([_points(n) - mean for n in names])), faces=square(0), corners=square(1), uv=uv)
    return dict(np.load(kept))


def polygons(piece):
    """The polygons of a piece of the head and the corners of their unwrap."""
    m, (a, b) = model(), FACES[piece]
    return ([tuple(int(i) for i in f if i >= 0) for f in m["faces"][a:b]],
            [[tuple(m["uv"][i]) for i in f if i >= 0] for f in m["corners"][a:b]])


def expression(shares):
    """How far a mixture of the model's expressions moves each point. A name without a side stands for both."""
    m, out = model(), 0
    names = [str(n) for n in m["names"]]
    for name, share in shares.items():
        for n in ([name] if name in names else [name + "_L", name + "_R"]):
            out = out + share * m["moves"][names.index(n)]
    return out


class Library:
    """The face of one of the library's men: points, triangles and the dots of their corners on the sheet, without the inside of his mouth."""

    def __init__(self, number):
        from library import mouthed, pieces, read
        v, faces = read(number)
        skin = pieces([f for f in faces if f[0].startswith("head")], lambda f: f[1])[0]
        inside = mouthed(skin)
        skin = [f for f in skin if id(f) not in inside]
        self.v, self.faces = v, np.array([f[1] for f in skin])
        uv = np.array([f[2] for f in skin])
        self.dots = np.stack((uv[..., 0], 1 - uv[..., 1]), -1) * 2048

    def lift(self, dots):
        """Dots of the sheet as points in space."""
        a, b, c = self.dots.transpose(1, 0, 2)
        area = (b[:, 0] - a[:, 0]) * (c[:, 1] - a[:, 1]) - (c[:, 0] - a[:, 0]) * (b[:, 1] - a[:, 1])
        area = np.where(np.abs(area) < 1e-9, 1e-9, area)
        out = []
        for x, y in np.atleast_2d(dots):
            s = ((x - a[:, 0]) * (c[:, 1] - a[:, 1]) - (c[:, 0] - a[:, 0]) * (y - a[:, 1])) / area
            t = ((b[:, 0] - a[:, 0]) * (y - a[:, 1]) - (x - a[:, 0]) * (b[:, 1] - a[:, 1])) / area
            shares = np.stack((1 - s - t, s, t), 1)
            k = np.argmax(shares.min(1))
            share = np.clip(shares[k], 0, 1)
            out.append(share / share.sum() @ self.v[self.faces[k]])
        return np.array(out)

    @cache
    def surface(self, n=10):
        """Points all over it with their normals and their dots, n + 1 along each edge."""
        share = np.array([(i, j, n - i - j) for i in range(n + 1) for j in range(n + 1 - i)], float) / n
        up = normals(self.v, [tuple(f) for f in self.faces])
        q, up, dots = (np.einsum("kb,tbc->tkc", share, x).reshape(-1, x.shape[-1]) for x in (self.v[self.faces], up[self.faces], self.dots))
        return q, up / np.linalg.norm(up, axis=1, keepdims=True), dots

    def crowned(self, at):
        """1 where hair may hide the skull: above a line that runs from the hairline over the temples and round behind the ears."""
        parting = self.lift([(1024, 826.5)])[0, 2]
        around = np.degrees(np.abs(np.arctan2(at[:, 0], at[:, 1] - at[:FACE, 1].mean())))
        line = np.interp(around, (0, 30, 50, 65, 80, 110, 180), (116, 114, 88, 53, 33, 18, -7))
        return ramp(-4, 6, (at[:, 2] - parting) * 1000 - line)


def _rows(edges):
    """Which points of the scan have an edge in common."""
    near = {}
    for a, b in edges:
        near.setdefault(a, set()).add(b)
        near.setdefault(b, set()).add(a)
    return near


def _lid(faces, mean, near):
    """The front edges of the lids of his left eye, from the inner corner to the outer: four rows of points outwards from the hole."""
    count = {}
    for f in faces:
        for i in range(len(f)):
            e = tuple(sorted((f[i], f[i - 1])))
            count[e] = count.get(e, 0) + 1
    hole = {i for e, c in count.items() if c == 1 for i in e if -.050 < mean[i, 0] < -.015 and .02 < mean[i, 2] < .05 and mean[i, 1] > .07}
    seen = row = hole
    for _ in range(4):
        row = {b for a in row for b in near[a] if b < FACE} - seen
        seen = seen | row
    row = np.array(sorted(row))
    inner, outer = row[np.argmax(mean[row, 0])], row[np.argmin(mean[row, 0])]
    line = mean[inner, 2] + (mean[outer, 2] - mean[inner, 2]) * (mean[inner, 0] - mean[row, 0]) / (mean[inner, 0] - mean[outer, 0])
    ends = (row == inner) | (row == outer)
    return [sorted(row[mask | ends], key=lambda i: -mean[i, 0]) for mask in (mean[row, 2] > line, mean[row, 2] < line)]


def _profile(q):
    """The tip of the nose, the saddle above it and the chin on the middle line of a face, which q are points of."""
    q = q[np.argsort(q[:, 2])]
    z = np.linspace(q[0, 2], q[-1, 2], 2000)
    y = np.interp(z, q[:, 2], q[:, 1])
    tip = z[np.argmax(y)]
    place = lambda low, high, best: z[(z > low) & (z < high)][best(y[(z > low) & (z < high)])]
    return [np.array([0, np.interp(a, z, y), a]) for a in (tip, place(tip + .020, tip + .055, np.argmin), place(tip - .080, tip - .045, np.argmax))]


def _similar(a, b, w):
    """The scale, the turn and the shift that bring a onto b (Umeyama 1991)."""
    w = w / w.sum()
    ca, cb = w @ a, w @ b
    u, d, vt = np.linalg.svd((a - ca).T @ ((b - cb) * w[:, None]))
    sign = np.array([1, 1, np.sign(np.linalg.det(vt.T @ u.T))])
    turn = vt.T @ np.diag(sign) @ u.T
    scale = (d * sign).sum() / (w[:, None] * (a - ca) ** 2).sum()
    return scale, turn, cb - scale * turn @ ca


def _shares(goal, weight, onto=None):
    """The likeliest head of the model that goes through goal, points of a man as far as weight is not zero: shares in the shapes and in the expressions, and how it is turned.
    Gauss-Newton on a linear model with a normal prior, that is Tikhonov's regularisation. onto(x) may add points that slide on a surface: which, where, and the normal there."""
    m = model()
    mean, basis = m["mean"][:SKIN], np.concatenate((m["shapes"][:, :SKIN], m["moves"][:, :SKIN]))
    prior = np.r_[np.ones(100), [1e3 if any(k in str(n) for k in NEVER) else STILL for n in m["names"]]]
    at = np.where(weight > 0)[0]
    w, x, precision = weight[at], mean, .0010
    scale, turn, shift = _similar(mean[at], goal[at], w)
    for step in range(8):
        own = lambda q: (q - shift) @ turn / scale
        a = [(basis[:, at] * w[:, None]).transpose(1, 2, 0).reshape(-1, len(basis)) / precision]
        b = [((own(goal[at]) - mean[at]) * w[:, None]).ravel() / precision]
        if onto and step > 2:
            who, where, up = onto(scale * x @ turn.T + shift)
            up = up @ turn
            a.append(np.einsum("bic,ic->ib", basis[:, who], up) * .12 / precision)
            b.append(np.einsum("ic,ic->i", own(where) - mean[who], up) * .12 / precision)
        a, b = np.concatenate(a), np.concatenate(b)
        shares = np.linalg.solve(a.T @ a + np.diag(prior ** 2) * 4, a.T @ b)
        x = mean + np.tensordot(shares, basis, 1)
        scale, turn, shift = _similar(x[at], goal[at], w)
    return shares, (scale, turn, shift), scale * x @ turn.T + shift


def _soft(base, goal, weight, stiff):
    """base, bent towards goal where weight is not zero, so that what is added changes as little as possible from point to point."""
    import scipy.sparse as sp
    from scipy.sparse.linalg import splu
    faces, _ = polygons("skin")
    e = np.unique(np.sort([(f[i], f[i - 1]) for f in faces for i in range(len(f))], 1), axis=0)
    n = len(base)
    near = sp.coo_matrix((np.ones(2 * len(e)), (np.r_[e[:, 0], e[:, 1]], np.r_[e[:, 1], e[:, 0]])), (n, n)).tocsr()
    bend = sp.diags(1 / np.maximum(np.asarray(near.sum(1)).ravel(), 1)) @ near - sp.eye(n)
    left = splu((sp.diags(weight + 1e-4) + stiff * (bend.T @ bend)).tocsc())
    return base + left.solve(weight[:, None] * (goal - base))


@cache
def match():
    """For every point of the scan's skin the dot of the library's sheet that belongs to it, and whether that is on open skin: found once, on number 21. The landmarks above
    lead, what lies between them slides on his face, first within the shapes of real heads and then a little beyond them. Kept beside the source."""
    kept = SOURCES / "match.npz"
    if kept.exists():
        found = np.load(kept)
        return found["dots"], found["open"]
    from scipy.spatial import cKDTree
    his, mean, (faces, _) = Library(21), model()["mean"][:SKIN], polygons("skin")
    everybody = cKDTree(mean)
    left = lambda i: i if mean[i, 0] < 0 else int(everybody.query(mean[i] * (-1, 1, 1))[1])
    marks = {}

    def add(i, dot, weight):
        i = left(i)
        marks[i] = (*dot, weight)
        marks[int(everybody.query(mean[i] * (-1, 1, 1))[1])] = (2048 - dot[0], dot[1], weight)

    def along(points, dots):
        """Points of the scan in a row, by the share of the way along a line of dots."""
        length = lambda q: (lambda s: s / s[-1])(np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))])
        way, dots = length(his.lift(dots)), np.array(dots, float)
        for i, s in zip(points, length(mean[points])):
            add(i, (np.interp(s, way, dots[:, 0]), np.interp(s, way, dots[:, 1])), 2)

    def between(ends, many):
        """The points of the scan on the way through a few of them."""
        q = mean[list(ends)]
        s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]
        q = np.stack([np.interp(np.linspace(0, s[-1], many), s, q[:, k]) for k in range(3)], 1)
        return list(dict.fromkeys(int(i) for i in everybody.query(q)[1]))
    front = faces[:9230]
    up, low = _lid(front, mean, _rows({tuple(sorted((f[i], f[i - 1]))) for f in front for i in range(len(f))}))
    along(up, LID_UP)
    along(low, LID_LOW)
    along(between(UPPER, 24), LIP_EDGE)
    along(between(LOWER, 24), LIP_FOOT)
    along(between(PART_UP, 14), PARTING)
    along(between(PART_LOW, 14), [(x, y + 1.5) for x, y in PARTING])
    for i, dot in EAR.items():
        add(i, dot, 1)
    for i, dot in NOSE.items():
        add(i, dot, 1.5)
    goal, weight = np.zeros((SKIN, 3)), np.zeros(SKIN)
    at = list(marks)
    goal[at], weight[at] = his.lift([marks[i][:2] for i in at]), [marks[i][2] for i in at]
    middle = np.where((np.abs(mean[:FACE, 0]) < .0008) & (mean[:FACE, 1] > .05))[0]
    q = his.v[np.unique(his.faces)]
    for there, here in zip(_profile(q[(np.abs(q[:, 0]) < .0015) & (q[:, 1] > .03)]), _profile(mean[middle])):
        i = middle[np.argmin(np.linalg.norm(mean[middle] - here, axis=1))]
        goal[i], weight[i] = there, 1.5

    q, up, dots = his.surface()
    tree = cKDTree(q)

    def nearest(x, far):
        """The closest place of his face that looks the same way, and whether it can be trusted."""
        own = normals(x, faces)
        _, j = tree.query(x, k=12)
        score = np.linalg.norm(q[j] - x[:, None], axis=2) + .02 * (1 - np.einsum("ij,ikj->ik", own, up[j]))
        j = j[np.arange(len(j)), np.argmin(score, 1)]
        return j, (np.einsum("ij,ij->i", own, up[j]) > .5) & (np.linalg.norm(q[j] - x, axis=1) < far)

    def slide(x):
        j, good = nearest(x, .02)
        good &= (his.crowned(x) < .02) & (np.arange(SKIN) < FACE) & (x[:, 2] > x[MENTON, 2] - .02)
        who = np.where(good)[0][::2]
        return who, q[j[who]], up[j[who]]
    _, _, base = _shares(goal, weight, slide)
    x = base
    for stiff, far in ((10, .015), (6.7, .012), (4.2, .010), (2.5, .008), (1.7, .006), (1.3, .005)):
        j, good = nearest(x, far)
        lead = weight > 0
        x = _soft(base, np.where(lead[:, None], goal, q[j]), np.where(lead, weight, (good & (his.crowned(x) < .05)) / 6), stiff)
    off = np.linalg.norm(x - goal, axis=1)[weight > 0]
    print(f"match: the landmarks are {1000 * np.sqrt((off ** 2).mean()):.2f} mm off, at most {1000 * off.max():.2f}")
    j, good = nearest(x, .03)
    out = dots[j].astype(float)
    out[at] = [marks[i][:2] for i in at]
    open_ = good & (his.crowned(x) < .05)
    np.savez(kept, dots=out, open=open_)
    return out, open_


def measured(v):
    """What the MEASURES of a head are, in millimetres. The scan's axes, not those of a man who is turned."""
    return {name: 1000 * sum(share * v[..., MARKS[i], axis] for i, axis, share in terms) for name, terms in MEASURES.items()}


def man(number, own=.75, wish=None):
    """The shape of one of the library's men in the points of the whole model, at rest: the likeliest scanned head that has his features, without what his face was doing when he
    was photographed, and a share of what still sets him apart from it. wish: for some PLACES
    by how many millimetres MEASURES shall change there. Of all heads that have them and are the same in the other MEASURES the one closest to himself lends him that place, and
    everything else about him stays."""
    his, (dots, open_) = Library(number), match()
    goal = his.lift(dots)
    open_ = open_ & (his.crowned(goal) < .05)
    use = open_ & (goal[:, 2] > goal[MENTON, 2] - .015)
    shares, (scale, turn, shift), fitted = _shares(goal, np.where(use, .12, 0.))
    m = model()
    extra = _soft(fitted, goal, use / 3, 6) - fitted
    whole = scale * (m["mean"] + np.tensordot(shares[:100], m["shapes"], 1))
    whole[:SKIN] += own * extra @ turn
    if wish:
        reach = measured(scale * m["shapes"])
        a = np.array([reach[n] for n in MEASURES]) / .4
        eyes = np.mean([whole[a_:b_].mean(0) for a_, b_ in WHITES], 0)
        d = (whole - eyes) * 1000
        for place, asked in wish.items():
            change = np.linalg.solve(a.T @ a + np.eye(100), a.T @ (np.array([asked.get(n, 0) for n in MEASURES]) / .4))
            whole = whole + scale * np.tensordot(change, m["shapes"], 1) * PLACES[place](np.abs(d[:, 0]), d[:, 1], d[:, 2])[:, None]
    return whole @ turn.T + shift, scale, turn
