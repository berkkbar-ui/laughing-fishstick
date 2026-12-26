"""Reads the men of the Microsoft Rocketbox library (MIT licence), whose skin, brows and beards were painted from photographs."""
import glob
from functools import cache
import numpy as np
from PIL import Image
from human import SOURCES
from sources import MEN

# The inside of the mouth lies in this corner of a sheet, as shares from the lower left.
MOUTH = (.17, .42)


def where(number):
    return SOURCES / "rocketbox" / list(MEN)[number]


@cache
def read(number):
    """One man in metres, turned to the axes of the game: vertices, and for each face its material, its vertices and its unwrap."""
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(next(where(number).glob("Export/*_facial.fbx"))))
    obj = next(o for o in bpy.data.objects if o.type == "MESH")
    mesh, matrix = obj.data, np.array(obj.matrix_world)
    flat = np.empty(len(mesh.vertices) * 3, np.float32)
    mesh.shape_keys.key_blocks["Basis"].data.foreach_get("co", flat)
    v = (flat.reshape(-1, 3) @ matrix[:3, :3].T + matrix[:3, 3]) * (-1, -1, 1)
    uv = np.empty(len(mesh.loops) * 2, np.float32)
    mesh.uv_layers[0].data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    kinds = [m.name.lower().split(".")[0].split("_", 1)[-1] for m in mesh.materials]
    return v, [(kinds[f.material_index], tuple(f.vertices), [tuple(uv[i].tolist()) for i in f.loop_indices]) for f in mesh.polygons]


def pieces(faces, key):
    """Groups of faces that share a corner, the largest first. key tells corners apart."""
    parent = {}

    def root(a):
        while parent.setdefault(a, a) != a:
            parent[a] = a = parent[parent[a]]
        return a
    for f in faces:
        first, *others = key(f)
        for k in others:
            parent[root(k)] = root(first)
    out = {}
    for f in faces:
        out.setdefault(root(key(f)[0]), []).append(f)
    return sorted(out.values(), key=len, reverse=True)


def mouthed(skin):
    """The faces of the inside of the mouth, by their place on the sheet."""
    inside = lambda q: np.all(np.mean([c for f in q for c in f[2]], 0) < MOUTH)
    return {id(f) for q in pieces(skin, lambda f: [(i, *np.round(c, 5)) for i, c in zip(f[1], f[2])]) if inside(q) for f in q}


def sheet(number, kind):
    """His sheet of a kind as red, green and blue, 0 to 1."""
    found = sorted(x for x in glob.glob(str(where(number) / "Textures" / f"*{kind}*.tga")) if " - " not in x)
    return np.asarray(Image.open(found[0]).convert("RGB")).astype(np.float32) / 255
