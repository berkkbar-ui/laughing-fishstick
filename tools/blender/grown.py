"""One real grown man in the polygons of the statistical model: what every head of the game is a variation of.

The mean of ICT-FaceKit is the mean of men and women and looks like a boy. "Infinite, 3D Head Scan" by Lee Perry-Smith (CC BY 3.0) is a scan of a man of about thirty.
The model is laid over it, first with its own hundred shapes and closed eyes, then freely but smoothly, and the eyes are opened again.
"""
import json
import struct
from functools import cache

import numpy as np
from scipy.sparse import coo_matrix, diags
from scipy.sparse.linalg import factorized
from scipy.spatial import cKDTree

import heads
from heads import MARKS, SKIN

KEPT = heads.SOURCES / "grown.npy"
# The expression that is on the scanned face, which is taken off again. The brow stays as it is: he had closed his eyes, not frowned.
WEARS = ("mouthFrown_L", "mouthFrown_R", "mouthPress_L", "mouthPress_R", "mouthShrugLower", "jawOpen")
SCAN = heads.SOURCES / "scan"
# Where some of the model's 68 landmarks lie on the scan, in its own units, read off a picture from the front. The depth comes from the surface.
SEEN = {36: (-1.16, 1.72), 39: (-.44, 1.70), 42: (.23, 1.70), 45: (.87, 1.67), 31: (-.44, .97), 35: (.14, .97), 48: (-.53, .37), 54: (.39, .37), 8: (-.08, -.48)}
# How strongly the free part of the way is kept smooth, from the first step to the last.
SMOOTH = (300, 100, 40, 15, 6, 3)


@cache
def scan():
    """Vertices, unwrap and triangles."""
    data = (SCAN / "LeePerrySmith.glb").read_bytes()
    length = struct.unpack("<I", data[12:16])[0]
    j, blob = json.loads(data[20:20 + length]), data[28 + length:]

    def read(index):
        a = j["accessors"][index]
        view = j["bufferViews"][a["bufferView"]]
        kind, wide = {5126: "f4", 5123: "u2", 5125: "u4"}[a["componentType"]], {"VEC3": 3, "VEC2": 2, "SCALAR": 1}[a["type"]]
        return np.frombuffer(blob, kind, a["count"] * wide, view.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(-1, wide)
    part = j["meshes"][0]["primitives"][0]
    return read(part["attributes"]["POSITION"]).astype(float), read(part["attributes"]["TEXCOORD_0"]).astype(float), read(part["indices"]).reshape(-1, 3).astype(int)


def triangles():
    return np.array([(f[0], f[k], f[k + 1]) for f in heads.polygons(0, SKIN) for k in range(1, len(f) - 1)])


def normals(v, faces):
    flat = np.cross(v[faces[:, 1]] - v[faces[:, 0]], v[faces[:, 2]] - v[faces[:, 0]])
    out = np.zeros_like(v)
    for k in range(3):
        np.add.at(out, faces[:, k], flat)
    return out / (np.linalg.norm(out, axis=1, keepdims=True) + 1e-12)


def surface(v, uv, faces, fine=5):
    """Points all over the scan with their normals and places in the unwrap: finer than the model's own polygons."""
    n = normals(v, faces)
    shares = np.array([(a, b, fine - a - b) for a in range(fine + 1) for b in range(fine + 1 - a)]) / fine
    spread = lambda q: np.einsum("sk,fkd->fsd", shares, q[faces]).reshape(-1, q.shape[1])
    return spread(v), spread(n), spread(uv)


def similar(a, b):
    """Scale, rotation and shift that bring a closest to b (Umeyama, 1991)."""
    ma, mb = a.mean(0), b.mean(0)
    u, s, vt = np.linalg.svd((b - mb).T @ (a - ma))
    flip = np.diag([1, 1, np.sign(np.linalg.det(u @ vt))])
    r = u @ flip @ vt
    k = (s * np.diag(flip)).sum() / ((a - ma) ** 2).sum()
    return k, r, mb - k * r @ ma


def register():
    """The model's vertices on the scan, in the model's millimetres and with closed eyes, and what was left open by its hundred shapes."""
    model = heads.model()
    v, uv, faces = scan()
    front = v[:, 2] > .3
    marks = {k: v[front][np.argmin(((v[front, :2] - at) ** 2).sum(1) - .02 * v[front, 2])] for k, at in SEEN.items()}
    closed = model["mean"] + heads.shift(dict(eyeBlink=1))
    k, r, t = similar(np.array(list(marks.values())), closed[[MARKS[i] for i in marks]])
    points, ways, _ = surface(v, uv, faces)
    points, ways = points * k @ r.T + t, ways @ r.T
    skin = np.unique(triangles())
    # Not the inside of the mouth and the nose, not behind the lids, not what the scan has under its chin line further down than the neck.
    y = closed[:, 1]
    usable = np.zeros(len(closed), bool)
    usable[skin] = True
    usable &= y > closed[MARKS[8], 1] - 45
    from skins import shelter
    usable &= shelter(model["mean"]) > .5
    tree = cKDTree(points)
    tri = triangles()
    names = [str(n) for n in model["names"]]
    moves = np.array([model["moves"][names.index(n)] for n in WEARS + ("browDown_L", "browDown_R")])
    basis = np.concatenate([model["shapes"], moves])
    share = np.zeros(len(basis))
    lids = near_lids()
    for step in range(40):
        now = closed + np.tensordot(share, basis, 1)
        n = normals(now, tri)
        far, hit = tree.query(now)
        limit = max(25 * .88 ** step, 4)
        good = usable & (far < limit) & ((n * ways[hit]).sum(1) > .6)
        # Point to plane, and the landmarks at the beginning.
        i = np.where(good)[0]
        w = ways[hit[i]]
        side = np.einsum("vd,vd->v", now[i] - points[hit[i]], w)
        slope = np.einsum("kvd,vd->vk", basis[:, i], w)
        ids = [MARKS[a] for a in marks]
        aim = np.array(list(marks.values())) * k @ r.T + t
        strong = 6 * .85 ** step
        pull, held = (now[ids] - aim).ravel() * strong, basis[:, ids].transpose(1, 2, 0).reshape(-1, len(basis)) * strong
        # The first steps also turn, shift and scale the scan.
        if step < 25:
            pairs = np.r_[i[::7], np.repeat(ids, 40)]
            to = np.r_[points[hit[i[::7]]], np.repeat(aim, 40, 0)]
            k2, r2, t2 = similar(to, now[pairs])
            k2 = 1 + (k2 - 1) * .7
            points, ways, t, r, k = points * k2 @ r2.T + t2, ways @ r2.T, k2 * r2 @ t + t2, r2 @ r, k * k2
            tree = cKDTree(points)
            continue
        a = slope.T @ slope + held.T @ held + 40 * np.eye(len(basis))
        share = np.linalg.solve(a, slope.T @ (slope @ share - side) + held.T @ (held @ share - pull))
    now = closed + np.tensordot(share, basis, 1)
    start = now.copy()
    # Freely: each vertex goes to the scan, and neighbours go nearly the same way.
    edges = np.unique(np.sort(np.concatenate([tri[:, [0, 1]], tri[:, [1, 2]], tri[:, [2, 0]]]), 1), axis=0)
    size = len(now)
    link = coo_matrix((np.ones(len(edges)), (edges[:, 0], edges[:, 1])), (size, size))
    link = link + link.T
    count = np.asarray(link.sum(1)).ravel()
    even = diags(1 / np.maximum(count, 1)) @ link - diags((count > 0) * 1.0)
    bend = even.T @ even
    for smooth in SMOOTH:
        for _ in range(4):
            n = normals(now, tri)
            far, hit = tree.query(now)
            trust = usable * np.exp(-(far / 5) ** 2) * np.clip(((n * ways[hit]).sum(1) - .5) / .4, 0, 1) * (1 - lids)
            goal = now + ((points[hit] - now) * ways[hit]).sum(1)[:, None] * ways[hit] * .9 + (points[hit] - now) * .1
            solve = factorized((diags(trust + 1e-5) + smooth * bend).tocsc())
            way = np.stack([solve(trust * (goal - start)[:, d]) for d in range(3)], 1)
            now = start + way
    # He opens his eyes, and the eyeballs go where the lids have gone.
    out = now - heads.shift(dict(eyeBlink=1)) - np.tensordot(share[100:100 + len(WEARS)], moves[:len(WEARS)], 1)
    for a, b in heads.EYES:
        about = np.linalg.norm(model["mean"] - model["mean"][a:b].mean(0), axis=1) < 17
        out[a:b] += (now - start)[about & (lids > .3)].mean(0)
    return heads.even(out, 1), dict(k=k, r=r, t=t, closed=now)


@cache
def man():
    """Him with open eyes, both halves of his face alike. Laid over the scan once and kept beside the sources."""
    if not KEPT.exists():
        v, way = register()
        np.save(KEPT, v)
        np.savez(KEPT.with_suffix(".npz"), **way)
    return np.load(KEPT)


def places():
    """Where each vertex of the model lies in the unwrap of the scan."""
    man()
    way = np.load(KEPT.with_suffix(".npz"))
    v, uv, faces = scan()
    points, _, at = surface(v, uv, faces, 12)
    far, hit = cKDTree(points * way["k"] @ way["r"].T + way["t"]).query(way["closed"], 3)
    near = 1 / (far + .05)
    return (at[hit] * near[..., None]).sum(1) / near.sum(1)[:, None]


def near_lids():
    """1 on the lids and the inside of the lips, where the scan with its closed eyes knows nothing: these parts go along with what surrounds them."""
    blink = np.linalg.norm(heads.shift(dict(eyeBlink=1)), axis=1)
    return np.clip(blink / 1.5, 0, 1)
