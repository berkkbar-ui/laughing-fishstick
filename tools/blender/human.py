"""MakeHuman base mesh, morph targets, fitted assets and joints as plain numpy arrays.

Reads the CC0 data that sources.py downloads. Everything is returned in metres and in Blender axes for this game:
x to the character's right, y forward, z up, feet at z = 0. glTF export then gives forward -Z and right +X in Godot.
"""
import gzip, itertools, json
from functools import lru_cache
from pathlib import Path
import numpy as np

SOURCES = Path(__file__).resolve().parents[2] / "build" / "sources"
DATA = SOURCES / "mpfb"
PACK = SOURCES / "makehuman"


def axes(v):
    """MakeHuman decimetres (left +x, up +y, forward +z) to game metres."""
    v = np.asarray(v, float)
    return np.stack((-v[..., 0], v[..., 2], v[..., 1]), -1) * .1


class Obj:
    """A Wavefront file: v, uv, faces as tuples of vertex indices, their uv indices and their group names."""
    def __init__(self, path):
        v, uv, self.faces, self.face_uv, self.groups = [], [], [], [], []
        group = ""
        for line in Path(path).read_text().splitlines():
            part = line.split()
            if not part:
                continue
            if part[0] == "v":
                v.append([float(x) for x in part[1:4]])
            elif part[0] == "vt":
                uv.append([float(x) for x in part[1:3]])
            elif part[0] == "g":
                group = part[1]
            elif part[0] == "f":
                corner = [c.split("/") for c in part[1:]]
                self.faces.append(tuple(int(c[0]) - 1 for c in corner))
                self.face_uv.append(tuple(int(c[1]) - 1 if len(c) > 1 and c[1] else -1 for c in corner))
                self.groups.append(group)
        self.v, self.uv = np.array(v), np.array(uv)


@lru_cache(None)
def base():
    return Obj(DATA / "3dobjs" / "base.obj")


@lru_cache(None)
def target(name):
    path = DATA / "targets" / (name + ".target.gz")
    rows = np.array([[float(x) for x in l.split()] for l in gzip.open(path, "rt") if l.strip() and l[0] != "#"]).reshape(-1, 4)
    return rows[:, 0].astype(int), rows[:, 1:]


def spread(value, low, middle, high):
    """MakeHuman's piecewise linear weights for a 0..1 slider with a neutral value of 0.5."""
    if value <= .5:
        return {low: 1 - 2 * value, middle: 2 * value}
    return {middle: 2 - 2 * value, high: 2 * value - 1}


def macro(muscle=.5, weight=.5, height=.5, proportions=.5, race=None, sex="male", age=0):
    """Weighted macro targets of an adult. race maps african, asian and caucasian to shares that sum to 1. age 0 is 25 years, 1 is 90."""
    out = {}
    for name, share in (race or dict(caucasian=1)).items():
        out[f"macrodetails/{name}-{sex}-young"] = share * (1 - age)
        if age:
            out[f"macrodetails/{name}-{sex}-old"] = share * age
    m = spread(muscle, "minmuscle", "averagemuscle", "maxmuscle")
    w = spread(weight, "minweight", "averageweight", "maxweight")
    for (mn, mv), (wn, wv) in itertools.product(m.items(), w.items()):
        if mv * wv == 0:
            continue
        out[f"macrodetails/universal-{sex}-young-{mn}-{wn}"] = mv * wv
        if height != .5:
            out[f"macrodetails/height/{sex}-young-{mn}-{wn}-{'maxheight' if height > .5 else 'minheight'}"] = mv * wv * abs(2 * height - 1)
        if proportions != .5:
            out[f"macrodetails/proportions/{sex}-young-{mn}-{wn}-{'idealproportions' if proportions > .5 else 'uncommonproportions'}"] = mv * wv * abs(2 * proportions - 1)
    return out


def morph(targets):
    """Base vertices in MakeHuman space with {target: weight} applied."""
    v = base().v.copy()
    for name, weight in targets.items():
        if weight:
            index, delta = target(name)
            v[index] += delta * weight
    return v


@lru_cache(None)
def group_vertices(name):
    b = base()
    return np.array(sorted({i for f, g in zip(b.faces, b.groups) if g == name for i in f}))


def joint(v, name):
    return v[group_vertices("joint-" + name)].mean(0)


@lru_cache(None)
def rig_weights():
    return json.loads((DATA / "rigs/standard/weights.default.json").read_text())["weights"]


class Fitted:
    """An .mhclo asset (hair, shoes, eyes...) that follows the base mesh."""
    def __init__(self, path):
        path = Path(path)
        self.obj = None
        self.scales, rows, reading = {}, [], False
        for line in path.read_text().splitlines():
            part = line.split()
            if not part or part[0].startswith("#"):
                continue
            if part[0] == "obj_file":
                self.obj = Obj(path.parent / part[1])
            elif part[0] in ("x_scale", "y_scale", "z_scale"):
                self.scales["xyz".index(part[0][0])] = (int(part[1]), int(part[2]), float(part[3]))
            elif part[0] == "verts":
                reading = True
            elif reading and part[0].lstrip("-").isdigit():
                if len(part) == 1:
                    rows.append([int(part[0])] * 3 + [1, 0, 0, 0, 0, 0])
                else:
                    rows.append([float(x) for x in part[:9]])
            elif reading and part[0] == "delete_verts":
                break
        rows = np.array(rows, float)
        self.index, self.weight, self.offset = rows[:, :3].astype(int), rows[:, 3:6], rows[:, 6:]
        assert len(rows) == len(self.obj.v), path

    def place(self, v):
        scale = np.ones(3)
        for axis, (a, b, rest) in self.scales.items():
            scale[axis] = abs(v[a, axis] - v[b, axis]) / rest
        return (v[self.index] * self.weight[..., None]).sum(1) + self.offset * scale

    def carry(self, values):
        """Carry per-vertex values (rows for base vertices) onto the asset."""
        return np.einsum("ij,ij...->i...", self.weight, values[self.index])
