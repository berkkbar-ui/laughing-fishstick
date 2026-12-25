"""Simulates the shirt and shorts as cloth on a moving body and bakes the folds: godot/textures/folds.png.

blender --background --factory-startup --python tools/blender/folds.py
Red and green hold the tangent-space normal, blue the occlusion in the creases. Every body shares the kit's unwrap, so
one simulation serves them all. The seams and stitching of the CC0 suit are kept on top.
"""
import math
import sys
from pathlib import Path
import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import crowd
import footballer
import human
import rig
import textures

OUT = Path(__file__).resolve().parents[2] / "godot" / "textures"
SIZE, FRAMES = 2048, 56
DENSE = {"Shirt": 2, "Shorts": 3}


def posed(v, w, p, amount):
    """The body with its arms lowered and one leg a little forward: amount 0 is the modelled pose."""
    r = {}
    for j, s in ((0, -1.), (1, 1.)):
        for upper, lower, direction in ((f"Arm{j}", f"Fore{j}", (s * .22, .06 - .16 * s, -1)), (f"Fore{j}", f"Hand{j}", (s * .10, .42 - .1 * s, -1)),
                                        (f"Thigh{j}", f"Leg{j}", (s * .06, .16 * s, -1)), (f"Leg{j}", f"Foot{j}", (s * .03, -.10, -1))):
            rest = p[lower] - p[upper]
            rest = rest / np.linalg.norm(rest)
            goal = np.array(direction) / np.linalg.norm(direction)
            r[upper] = rig.swing(rest, rest * (1 - amount) + goal * amount)
    turn = {"Hips": np.eye(3), "Chest": crowd.turn(-5 * amount, 0, 7 * amount), "Neck": np.eye(3)}
    for b in rig.BONES:
        r[b] = r.get(b, turn.get(b, r[rig.PARENT[b]] if b in rig.PARENT else np.eye(3)))
    return crowd.skin(v, w, p, r, crowd.place_bones(p, r))


def add(name, v, faces, uv=None):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(v.tolist(), [], faces)
    if uv is not None:
        mesh.uv_layers.new(name="UVMap").data.foreach_set("uv", np.array([c for f in uv for c in f], float).ravel())
    mesh.shade_smooth()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def dense(obj, levels):
    bpy.context.view_layer.objects.active = obj
    m = obj.modifiers.new("Dense", "SUBSURF")
    m.levels = m.render_levels = levels
    bpy.ops.object.modifier_apply(modifier="Dense")
    return obj


def vertices(mesh):
    v = np.empty(len(mesh.vertices) * 3, np.float32)
    mesh.vertices.foreach_get("co", v)
    return v.reshape(-1, 3).astype(float)


def drape(part, body, faces, p):
    """Tangent-space normals and creases at the corners of the dense mesh, with its UVs."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.frame_end = FRAMES
    # Collar and turned edges have no folds of their own.
    own = [i for i, uv in enumerate(part.uv) if tuple(uv[0]) != footballer.PLAIN]
    part.faces, part.uv = [part.faces[i] for i in own], [part.uv[i] for i in own]
    footballer.compact(part)
    start = part.v
    shirt = part.slot == "Shirt"
    cloth = dense(add("Cloth", start, part.faces, part.uv), DENSE[part.slot])
    smooth = dense(add("Base", posed(part.v, part.w, p, 1), part.faces, part.uv), DENSE[part.slot])
    v, w = body
    collider = add("Body", posed(v, w, p, 0), faces)
    collider.shape_key_add(name="Basis")
    for k in range(1, 5):
        key = collider.shape_key_add(name=f"P{k}", from_mix=False)
        key.data.foreach_set("co", posed(v, w, p, k / 4).astype(np.float32).ravel())
        for frame, value in ((4 + (k - 1) * 8, 0), (4 + k * 8, 1), (4 + (k + 1) * 8, 0)):
            if frame <= 36:
                key.value = value
                key.keyframe_insert("value", frame=frame)
    footballer.solid(collider)
    at = vertices(cloth.data)
    # The waistband holds the shorts; the neckband holds the shirt.
    held = np.where(at[:, 2] > (p["Neck"][2] + .005 if shirt else at[:, 2].max() - .035))[0]
    m = footballer.fabric(cloth, held, -.035 if shirt else -.03)
    m.point_cache.frame_end = FRAMES
    for frame in range(1, FRAMES + 1):
        scene.frame_set(frame)
        if frame % 14 == 0:
            print(part.slot, "frame", frame, flush=True)
    result = cloth.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    after, before = vertices(result), vertices(smooth.data)
    loops = np.empty(len(result.loops), np.int32)
    result.loops.foreach_get("vertex_index", loops)
    uv = np.empty(len(loops) * 2, np.float32)
    result.uv_layers[0].data.foreach_get("uv", uv)
    loops, uv = loops.reshape(-1, 4), uv.reshape(-1, 4, 2)
    n0, n1 = footballer.normals(before, loops), footballer.normals(after, loops)
    # Large differences are the drape itself; only what is sharper than a hand's breadth belongs in the map.
    pairs = np.concatenate([np.stack((loops[:, i], loops[:, (i + 1) % 4]), 1) for i in range(4)])
    count = np.bincount(pairs[:, 0], minlength=len(after))[:, None] + 1e-9

    def spread(a, rounds):
        for _ in range(rounds):
            total = np.zeros_like(a)
            np.add.at(total, pairs[:, 0], a[pairs[:, 1]])
            a = a * .5 + .5 * total / count
        return a
    broad = spread(n1, 90)
    broad /= np.linalg.norm(broad, axis=1, keepdims=True)
    crease = np.sum((spread(after, 4) - after) * n1, 1)
    # Tangent and bitangent of each corner from the unwrap.
    e1, e2 = before[loops[:, 1]] - before[loops[:, 0]], before[loops[:, 3]] - before[loops[:, 0]]
    d1, d2 = uv[:, 1] - uv[:, 0], uv[:, 3] - uv[:, 0]
    det = d1[:, 0] * d2[:, 1] - d2[:, 0] * d1[:, 1]
    det = np.where(np.abs(det) < 1e-12, 1e-12, det)[:, None]
    t = (e1 * d2[:, 1:] - e2 * d1[:, 1:]) / det
    b = (e2 * d1[:, :1] - e1 * d2[:, :1]) / det
    out = np.empty((len(loops), 4, 3))
    for k in range(4):
        i = loops[:, k]
        delta = n1[i] - broad[i]
        for axis, d in enumerate((t, b)):
            d = d - n0[i] * np.sum(d * n0[i], 1, keepdims=True)
            d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
            out[:, k, axis] = np.sum(delta * d, 1)
        out[:, k, 2] = crease[i]
    print(part.slot, len(after), "vertices, slope", np.abs(out[..., :2]).mean().round(3), "crease", np.percentile(out[..., 2], (2, 50, 98)).round(5), flush=True)
    return uv, out


def paint(pieces):
    """Rasterise corner values over the unwrap by rendering the unwrap itself."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    uv, value = np.concatenate([a for a, _ in pieces]), np.concatenate([b for _, b in pieces])
    flat = np.concatenate((uv.reshape(-1, 2), np.zeros((uv.shape[0] * 4, 1))), 1)
    mesh = bpy.data.meshes.new("Unwrap")
    mesh.from_pydata(flat.tolist(), [], np.arange(len(flat)).reshape(-1, 4).tolist())
    colour = np.ones((len(flat), 4), np.float32)
    colour[:, :2] = np.clip(.5 + .5 * value.reshape(-1, 3)[:, :2], 0, 1)
    colour[:, 2] = np.clip(.5 + value.reshape(-1, 3)[:, 2] * 90, 0, 1)
    mesh.color_attributes.new("Value", "FLOAT_COLOR", "POINT").data.foreach_set("color", colour.ravel())
    m = bpy.data.materials.new("Value")
    m.use_nodes = True
    tree = m.node_tree
    tree.nodes.clear()
    a, e, o = tree.nodes.new("ShaderNodeVertexColor"), tree.nodes.new("ShaderNodeEmission"), tree.nodes.new("ShaderNodeOutputMaterial")
    a.layer_name = "Value"
    tree.links.new(a.outputs[0], e.inputs[0])
    tree.links.new(e.outputs[0], o.inputs[0])
    mesh.materials.append(m)
    scene.collection.objects.link(bpy.data.objects.new("Unwrap", mesh))
    camera = bpy.data.cameras.new("Camera")
    camera.type, camera.ortho_scale = "ORTHO", 1
    view = bpy.data.objects.new("Camera", camera)
    view.location = (.5, .5, 1)
    scene.collection.objects.link(view)
    scene.camera = view
    scene.render.engine, scene.cycles.samples, scene.cycles.use_denoising = "CYCLES", 8, False
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = SIZE
    scene.view_settings.view_transform = "Raw"
    scene.render.image_settings.color_mode = "RGBA"
    path = human.SOURCES / "folds_raw.png"
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    return path


def compose(path):
    from PIL import Image, ImageFilter
    raw = Image.open(path)
    a = np.asarray(raw, float) / 255
    cover = a[..., 3:]
    rgb = a[..., :3]
    # Grow the islands so that mipmaps do not pull in the background.
    fill, weight = rgb * cover, cover.copy()
    for r in (2, 4, 8, 16):
        soft = np.stack([np.asarray(Image.fromarray((fill[..., c] * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), float) / 255 for c in range(3)], -1)
        mass = np.asarray(Image.fromarray((weight[..., 0] * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), float)[..., None] / 255
        grown = np.where(mass > .02, soft / np.maximum(mass, .02), .5)
        fill, weight = np.where(weight > .5, fill, grown * (mass > .02)), np.where(weight > .5, weight, (mass > .02) * 1.)
    value = np.where(weight > .5, fill, .5)
    # Where the cloth is caught between the arm and the shoulder it trembles instead of folding. There only its broad shape is kept.
    broad = np.stack([textures.soft(value[..., c], 9) for c in range(3)], -1)
    rough = textures.soft(np.abs(value[..., :2] - np.stack([textures.soft(value[..., c], 4) for c in range(2)], -1)).sum(-1), 16)
    calm = np.clip((rough - .045) / .05, 0, 1)[..., None]
    print("calmed", (calm > .5).mean().round(4), "of the sheet", flush=True)
    value = value * (1 - calm) + broad * calm
    suit = human.PACK / "clothes" / "male_casualsuit06"
    seams = np.asarray(Image.open(suit / "male_casualsuit06_normal.png").convert("RGB").resize((SIZE, SIZE), Image.LANCZOS), float) / 255
    shade = np.asarray(Image.open(suit / "male_casualsuit06_ao.png").convert("L").resize((SIZE, SIZE), Image.LANCZOS), float) / 255
    # Only the cloth itself: the suit's picture carries a signature beside it.
    slope = (value[..., :2] - .5) * 2 * 1.15 + (seams[..., :2] - .5) * 2 * .55 * (weight > .5)
    shade = np.where(weight[..., 0] > .5, shade, 1)
    length = np.linalg.norm(slope, axis=-1, keepdims=True)
    slope *= np.minimum(1, .93 / np.maximum(length, 1e-6))
    crease = np.clip(1 - np.maximum(value[..., 2] - .5, 0) * 1.1, .35, 1) * (.35 + .65 * shade)
    out = np.dstack((slope * .5 + .5, crease))
    Image.fromarray((np.clip(out, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / "folds.png")


def main():
    # "compose" alone paints the last simulation again.
    if sys.argv[-1] == "compose":
        compose(human.SOURCES / "folds_raw.png")
        return
    parts, p = footballer.build(3, fine=False)
    chosen = {q.slot: q for q in parts}
    base = human.base()
    raw = human.morph(footballer.targets(footballer.FACES[3]))
    faces = [base.faces[i] for i, g in enumerate(base.groups) if g == "body"]
    v = human.axes(raw)
    v = v + (p["Hips"] - (human.axes(human.joint(raw, "l-upper-leg")) + human.axes(human.joint(raw, "r-upper-leg"))) / 2)
    body = (v, rig.weights())
    compose(paint([drape(chosen[s], body, faces, p) for s in ("Shirt", "Shorts")]))


if __name__ == "__main__":
    main()
