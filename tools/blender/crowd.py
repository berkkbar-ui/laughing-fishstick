"""Renders the spectators: godot/textures/crowd.png (colour, alpha) and crowd_masks.png (R clothing to tint, G scarf).

blender --background --factory-startup --python tools/blender/crowd.py
Sixteen people in columns and four poses in rows: sitting, sitting forward, clapping, arms up. A cell is 1.05 by 2.1 metres
with the floor at its lower edge. Run sources.py first.
"""
import math
import sys
from pathlib import Path
import bpy
import cv2
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import footballer
import human
import rig

OUT = Path(__file__).resolve().parents[2] / "godot" / "textures"
WIDTH, HEIGHT, CELL = 1.05, 2.1, (256, 512)
CLOTHES = human.PACK / "clothes"
SAMPLES = 48
# Sixteen people: men and women from 18 to 70, as they sit in a stand. build: muscles, weight, height and proportions, each from 0 to 1.
PEOPLE = [
    dict(sex="male", build=(.5, .55, .48, .6), race=dict(caucasian=1), age=0, suit="male_casualsuit01", hair="short03", skin="young_caucasian_male", tint=(.05, .03, .02)),
    dict(sex="female", build=(.4, .5, .48, .7), race=dict(caucasian=1), age=0, suit="female_casualsuit02", shorts=True, hair="long01", skin="young_caucasian_female", tint=(.25, .13, .05)),
    dict(sex="male", build=(.5, .72, .48, .5), race=dict(african=1), age=0, suit="male_casualsuit04", hair=None, skin="young_african_male", tint=(.02, .015, .01)),
    dict(sex="male", build=(.5, .45, .48, .6), race=dict(asian=1), age=0, suit="male_casualsuit03", hair="short02", skin="young_asian_male", tint=(.02, .015, .012)),
    dict(sex="female", build=(.4, .55, .45, .6), race=dict(african=1), age=0, suit="female_casualsuit01", hair="afro01", skin="young_african_female", tint=(.03, .02, .015)),
    dict(sex="male", build=(.45, .8, .48, .4), race=dict(caucasian=1), age=.55, suit="male_casualsuit06", hair="short01", skin="middleage_caucasian_male", tint=(.22, .2, .18)),
    dict(sex="male", build=(.55, .5, .48, .6), race=dict(caucasian=.6, african=.4), age=0, suit="male_casualsuit02", hair="short01", skin="young_african_male", tint=(.04, .025, .015)),
    dict(sex="female", build=(.4, .48, .48, .6), race=dict(caucasian=.8, asian=.2), age=0, suit="female_casualsuit01", hair="ponytail01", skin="young_caucasian_female2", tint=(.12, .06, .03)),
    dict(sex="male", build=(.4, .62, .45, .4), race=dict(caucasian=1), age=.85, suit="male_casualsuit03", hair="short01", skin="old_caucasian_male", tint=(.45, .44, .42)),
    dict(sex="male", build=(.6, .55, .48, .7), race=dict(caucasian=1), age=0, suit="male_casualsuit05", hair="short03", skin="young_caucasian_male2", tint=(.3, .2, .09)),
    dict(sex="female", build=(.4, .62, .4, .5), race=dict(caucasian=1), age=.5, suit="female_casualsuit02", shorts=True, hair="braid01", skin="middleage_caucasian_female", tint=(.16, .1, .06)),
    dict(sex="male", build=(.5, .68, .48, .5), race=dict(asian=.7, caucasian=.3), age=.45, suit="male_worksuit01", hair="short02", skin="middleage_asian_male", tint=(.05, .045, .04)),
    dict(sex="male", build=(.6, .6, .48, .6), race=dict(african=1), age=.4, suit="male_casualsuit01", hair=None, skin="middleage_african_male", tint=(.05, .045, .04)),
    dict(sex="female", build=(.45, .45, .48, .7), race=dict(asian=1), age=0, suit="female_casualsuit01", hair="braid01", skin="young_asian_female", tint=(.02, .015, .012)),
    dict(sex="male", build=(.5, .85, .48, .4), race=dict(caucasian=1), age=.3, suit="male_casualsuit04", hair="short01", skin="middleage_caucasian_male", tint=(.1, .06, .03)),
    dict(sex="male", build=(.5, .4, .48, .6), race=dict(caucasian=1), age=0, suit="male_casualsuit06", hair=None, skin="young_caucasian_male", tint=(.06, .04, .025)),
]


def turn(x=0., y=0., z=0.):
    """Rotation by degrees about x, then y, then z."""
    a, b, c = np.radians((x, y, z))
    rx = np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])
    ry = np.array([[math.cos(b), 0, math.sin(b)], [0, 1, 0], [-math.sin(b), 0, math.cos(b)]])
    rz = np.array([[math.cos(c), -math.sin(c), 0], [math.sin(c), math.cos(c), 0], [0, 0, 1]])
    return rz @ ry @ rx


def along(p, a, b, direction):
    """The rotation that points the rest bone from a to b in a direction."""
    return rig.swing(p[b] - p[a], np.array(direction, float))


def stance(p, kind, k):
    """Global rotations of the bones from the modelled pose. Bones without an entry follow their parent."""
    r, sway = {}, (k * 37 % 11 - 5) / 5
    sitting = kind < 2
    lean = (-4, -24, -5, 6)[kind] + 4 * sway
    r["Hips"] = turn(lean * .4, 0, 0)
    r["Spine"] = r["Ribs"] = turn(lean * .7, 3 * sway, 0)
    r["Chest"] = turn(lean, 4 * sway, 0)
    r["Head"] = turn(lean * .2 - 4, 3 * sway, 14 * sway)
    for j, s in ((0, -1), (1, 1)):
        if sitting:
            r[f"Thigh{j}"] = along(p, f"Thigh{j}", f"Leg{j}", (s * (.12 + .06 * sway), 1, -.06))
            r[f"Leg{j}"] = along(p, f"Leg{j}", f"Foot{j}", (s * .03, .10 * sway * s, -1))
        else:
            r[f"Thigh{j}"] = along(p, f"Thigh{j}", f"Leg{j}", (s * .12, .05 * s * sway, -1))
            r[f"Leg{j}"] = along(p, f"Leg{j}", f"Foot{j}", (s * .05, -.05, -1))
        r[f"Foot{j}"] = np.eye(3)
        upper, fore = {
            0: (((s * .34, .38, -1), (-s * .30, 1, -.28)),         # hands in the lap, arms folded, or hands on the knees
                ((s * .42, .50, -1), (-s, .42, .10 + .12 * s)),
                ((s * .46, .60, -1), (s * .06, 1, -.30)))[k % 3],
            1: ((s * .30, .95, -.62), (-s * .42, .80, .12)),       # elbows on the knees
            2: ((s * .42, .62, -.75), (-s * .62, .62, .40)),       # clapping
            3: ((s * (.86 + .12 * sway), .14, .34), (s * (.18 - .3 * sway), .12, 1)),
        }[kind]
        if kind == 3 and k % 3 == 0:                               # a scarf held up between the hands
            upper, fore = (s * .9, .2, .56), (s * .02, .12, 1)
        r[f"Arm{j}"] = along(p, f"Arm{j}", f"Fore{j}", upper)
        r[f"Fore{j}"] = along(p, f"Fore{j}", f"Hand{j}", fore)
    for b in rig.BONES:
        if b not in r:
            r[b] = r[rig.PARENT[b]]
    return r


def place_bones(p, r):
    at = {}
    for b in rig.BONES:
        up = rig.PARENT.get(b)
        at[b] = p[b] if up is None else at[up] + r[up] @ (p[b] - p[up])
    return at


def skin(v, w, p, r, at):
    out = np.zeros_like(v)
    for i, b in enumerate(rig.BONES):
        used = w[:, i] > 0
        out[used] += w[used, i:i + 1] * ((v[used] - p[b]) @ r[b].T + at[b])
    return out


def material(name, picture=None, colour=(1, 1, 1), alpha=False, grey=False, mask=0.):
    """A diffuse surface. The index of the material picks what the mask render shows."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    tree = m.node_tree
    surface = tree.nodes.get("Principled BSDF")
    surface.inputs["Roughness"].default_value = .85
    surface.inputs["Base Color"].default_value = (*colour, 1)
    m["mask"] = mask
    if picture:
        image = tree.nodes.new("ShaderNodeTexImage")
        image.image = bpy.data.images.load(str(picture), check_existing=True)
        last = image.outputs[0]
        if grey:
            # Clothing keeps its folds and prints but loses its hue; the game tints it.
            bw = tree.nodes.new("ShaderNodeRGBToBW")
            lift = tree.nodes.new("ShaderNodeMapRange")
            tree.links.new(last, bw.inputs[0])
            tree.links.new(bw.outputs[0], lift.inputs[0])
            lift.inputs[1].default_value, lift.inputs[2].default_value = 0, grey
            lift.inputs[3].default_value, lift.inputs[4].default_value = .18, .95
            last = lift.outputs[0]
        if alpha:
            mix = tree.nodes.new("ShaderNodeMix")
            mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
            mix.inputs[0].default_value = 1
            tree.links.new(last, mix.inputs[6])
            mix.inputs[7].default_value = (*[c * 3 for c in colour], 1)
            last = mix.outputs[2]
            tree.links.new(image.outputs[1], surface.inputs["Alpha"])
        tree.links.new(last, surface.inputs["Base Color"])
    return m


def add(name, v, faces, uv, surface):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(v.tolist(), [], faces)
    if uv is not None:
        mesh.uv_layers.new(name="UVMap").data.foreach_set("uv", np.array([c for f in uv for c in f], float).ravel())
    for s in surface if isinstance(surface, list) else [surface]:
        mesh.materials.append(s)
    mesh.shade_smooth()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return mesh


def unprinted(picture):
    """The picture of a garment without the emblem that MakeHuman prints on it: a median wider than the strokes swallows them and leaves the folds."""
    out = Path(bpy.app.tempdir) / picture.name
    image = cv2.imread(str(picture), cv2.IMREAD_UNCHANGED)
    size = image.shape[0] // 22 | 1
    image[..., :3] = cv2.medianBlur(image[..., :3].copy(), size)
    cv2.imwrite(str(out), image)
    return out


def held(bone, count):
    """The weights of something stiff that follows one bone, or for a pair of shoes each its own foot."""
    w = np.zeros((count, len(rig.BONES)))
    w[np.arange(count), bone] = 1
    return w


def person(k):
    spec, base = PEOPLE[k], human.base()
    raw = human.morph(human.macro(*spec["build"], spec["race"], spec["sex"], spec["age"]))
    lift = -human.axes(human.joint(raw, "ground"))[2]
    game = lambda x: human.axes(x) + (0, 0, lift)
    v, p, w = game(raw), rig.joints(raw, lift), rig.weights()
    body = [i for i, g in enumerate(base.groups) if g == "body"]
    suit = human.Fitted(next((CLOTHES / spec["suit"]).glob("*.mhclo")))
    picture = next((CLOTHES / spec["suit"]).glob("*_diffuse.png"))
    picture = unprinted(picture)
    level = np.array(bpy.data.images.load(str(picture), check_existing=True).pixels[:]).reshape(-1, 4)
    level = np.percentile(level[level[:, 3] > .5][:, :3].mean(1), 85)
    top = material("top", picture, grey=float(level), mask=1.)
    legs = material("legs", picture)
    cloth_v, cloth_w = game(suit.place(raw)), suit.carry(w)
    waist = p["Hips"][2] + .02
    # Bare skin only where the clothes leave it: hands, forearms, neck and head.
    centre = np.array([v[list(base.faces[i])].mean(0) for i in body])
    bare = (np.abs(centre[:, 0]) > .30) | (centre[:, 2] > p["Neck"][2] - .06) | (centre[:, 2] < p["Foot0"][2] + .10)
    if spec.get("shorts"):
        bare |= centre[:, 2] < p["Hips"][2] - .16
    faces, uv = footballer.pick(base.faces, base.face_uv, base.uv, [i for i, b in zip(body, bare) if b])
    shoes = human.Fitted(CLOTHES / "shoes04" / "shoes04.mhclo")
    shoe_v = game(shoes.place(raw))
    pieces = [("skin", v, w, faces, uv, material("skin", next((human.PACK / "skins" / spec["skin"]).glob("*.png")))),
              ("clothes", cloth_v, cloth_w, suit.obj.faces, footballer.pick(suit.obj.faces, suit.obj.face_uv, suit.obj.uv, range(len(suit.obj.faces)))[1], [top, legs]),
              ("shoes", shoe_v, held(np.where(shoe_v[:, 0] < 0, rig.BONES.index("Foot0"), rig.BONES.index("Foot1")), len(shoe_v)), shoes.obj.faces, None, material("shoes", colour=(.05, .05, .055)))]
    if spec["hair"]:
        path = human.PACK / "hair" / spec["hair"]
        hair = human.Fitted(path / (spec["hair"] + ".mhclo"))
        picture = next(q for q in sorted(path.glob("*.png")) if "diffuse" in q.name or q.stem == spec["hair"])
        on = game(hair.place(raw))
        pieces.append(("hair", on, held(rig.BONES.index("Head"), len(on)), hair.obj.faces,
                       footballer.pick(hair.obj.faces, hair.obj.face_uv, hair.obj.uv, range(len(hair.obj.faces)))[1], material("hair", picture, spec["tint"], alpha=True)))
    else:
        cap = centre[:, 2] > p["Head"][2] + .11
        cap &= centre[:, 1] < p["Head"][1] + .10
        n = footballer.normals(v, [base.faces[i] for i in body])
        pieces.append(("hair", v + n * .004, w, [base.faces[i] for i, c in zip(body, cap) if c], None, material("crop", colour=spec["tint"])))
    for kind in range(4):
        r = stance(p, kind, k)
        at = place_bones(p, r)
        # Feet on the floor; a sitter's hips end up over the seat.
        floor = min(at[f"Foot{j}"][2] for j in (0, 1)) - p["Foot0"][2]
        shift = np.array([(k + .5) * WIDTH, kind * 6 - (0 if kind > 1 else .15), (3 - kind) * HEIGHT + .02]) - (at["Hips"][0], at["Hips"][1], floor)
        for name, pv, pw, f, u, m in pieces:
            mesh = add(f"{name}{k}{kind}", skin(pv, pw, p, r, at) + shift, f, u, m)
            if name == "clothes":
                low = [pv[list(q)][:, 2].mean() < waist for q in f]
                mesh.polygons.foreach_set("material_index", np.array(low, int))
        if kind == 3 and k % 3 == 0:
            a, b = at["Hand0"] + shift, at["Hand1"] + shift
            grid = np.array([a * (1 - t) + b * t + (0, .06, (.07 if q else -.10) - .05 * math.sin(math.pi * t)) for t in np.linspace(-.12, 1.12, 9) for q in (0, 1)])
            add(f"scarf{k}", grid, [(2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1) for i in range(8)], None, material("scarf", colour=(.8, .8, .8), mask=.5))


def render(path, samples):
    scene = bpy.context.scene
    scene.cycles.samples = samples
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    for k in range(len(PEOPLE)):
        person(k)
    camera = bpy.data.cameras.new("Camera")
    camera.type, camera.ortho_scale = "ORTHO", max(len(PEOPLE) * WIDTH, 4 * HEIGHT)
    view = bpy.data.objects.new("Camera", camera)
    view.location, view.rotation_euler = (len(PEOPLE) / 2 * WIDTH, 60, 2 * HEIGHT), (math.pi / 2, 0, math.pi)
    camera.clip_end = 200
    scene.collection.objects.link(view)
    scene.camera = view
    world = scene.world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (.92, .95, 1, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = .75
    key = bpy.data.lights.new("Key", "SUN")
    key.energy, key.angle = 2.2, .5
    sun = bpy.data.objects.new("Key", key)
    sun.rotation_euler = (math.radians(-48), 0, math.radians(18))
    scene.collection.objects.link(sun)
    scene.render.engine = "CYCLES"
    scene.cycles.use_denoising = False
    scene.cycles.transparent_max_bounces = 24
    scene.render.film_transparent = True
    scene.render.resolution_x, scene.render.resolution_y = CELL[0] * len(PEOPLE), CELL[1] * 4
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    render(OUT / "crowd.png", SAMPLES)
    # The same picture again with every surface showing only what the game should tint.
    for m in bpy.data.materials:
        tree = m.node_tree
        if not tree or "mask" not in m:
            continue
        surface, value = tree.nodes["Principled BSDF"], m["mask"]
        glow = tree.nodes.new("ShaderNodeEmission")
        glow.inputs[0].default_value = (float(value == 1), float(value == .5), 0, 1)
        out = next(n for n in tree.nodes if n.type == "OUTPUT_MATERIAL")
        if surface.inputs["Alpha"].is_linked:
            clear, mix = tree.nodes.new("ShaderNodeBsdfTransparent"), tree.nodes.new("ShaderNodeMixShader")
            tree.links.new(surface.inputs["Alpha"].links[0].from_socket, mix.inputs[0])
            tree.links.new(clear.outputs[0], mix.inputs[1])
            tree.links.new(glow.outputs[0], mix.inputs[2])
            glow = mix
        tree.links.new(glow.outputs[0], out.inputs[0])
    scene.render.film_transparent = False
    world.node_tree.nodes["Background"].inputs[1].default_value = 0
    scene.view_settings.view_transform = "Raw"
    scene.render.image_settings.color_mode = "RGB"
    render(OUT / "crowd_masks.png", SAMPLES // 3)


if __name__ == "__main__":
    main()
