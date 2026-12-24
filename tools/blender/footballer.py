"""Builds the skinned footballers: anatomy, kit, boots and hair on the 51-bone rig of rig.py.

blender --background --factory-startup --python tools/blender/footballer.py            all models
blender --background --factory-startup --python tools/blender/footballer.py -- 0 4     chosen models
Run sources.py first. Each model is written to tools/blender/FootballerN.blend and godot/models/FootballerN.glb.
"""
import sys
from pathlib import Path
import numpy as np
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import human, rig

ROOT = Path(__file__).resolve().parents[2]
SLOTS = ["Skin", "Hand", "Eye", "Brow", "Hair", "Shirt", "Shorts", "Socks", "Boots"]
SOLE = .021           # the trainers' soles reach this far below the bare foot
STUD = .009

# Stature in metres, body build (muscle, weight, height, proportions), face and hair of each model. 4 and 9 are goalkeepers and wear gloves.
FACES = [
    dict(tall=1.80, build=(.70, .42, .52, .80), race=dict(caucasian=.75, african=.25), hair="short02", brow=1,
         face={"head/head-oval": .6, "chin/chin-width-incr": .3, "nose/nose-hump-incr": .3, "cheek/*-cheek-bones-incr": .3}),
    dict(tall=1.83, build=(.74, .38, .58, .75), race=dict(african=.9, caucasian=.1), hair="none", brow=5,
         face={"head/head-rectangular": .3, "chin/chin-prominent-incr": .3, "cheek/*-cheek-bones-incr": .5, "nose/nose-width3-incr": .2}),
    dict(tall=1.75, build=(.62, .44, .42, .85), race=dict(asian=.8, caucasian=.2), hair="short04", brow=2,
         face={"head/head-round": .25, "chin/chin-triangle": .3, "nose/nose-scale-vert-decr": .3}),
    dict(tall=1.86, build=(.78, .45, .62, .70), race=dict(caucasian=1), hair="short01", brow=3,
         face={"head/head-square": .5, "chin/chin-jaw-drop-incr": .3, "chin/chin-cleft-incr": .5, "nose/nose-scale-vert-incr": .3, "forehead/forehead-scale-vert-incr": .3}),
    dict(tall=1.90, build=(.72, .44, .78, .75), race=dict(caucasian=.85, asian=.15), hair="short04", brow=6, keeper=True,
         face={"head/head-rectangular": .5, "nose/nose-curve-convex": .4, "chin/chin-height-incr": .4}),
    dict(tall=1.79, build=(.68, .36, .50, .85), race=dict(african=.55, caucasian=.45), hair="afro01", brow=4,
         face={"head/head-diamond": .4, "nose/nose-width2-decr": .3, "mouth/mouth-scale-horiz-incr": .3}),
    dict(tall=1.76, build=(.66, .46, .46, .80), race=dict(caucasian=.6, asian=.4), hair="none", brow=7,
         face={"head/head-invertedtriangular": .4, "nose/nose-point-up": .3, "cheek/*-cheek-inner-decr": .4}),
    dict(tall=1.87, build=(.80, .42, .60, .72), race=dict(african=.7, asian=.3), hair="short01", brow=8,
         face={"head/head-square": .3, "nose/nose-volume-incr": .2, "forehead/forehead-temple-decr": .3, "chin/chin-width-incr": .4}),
    dict(tall=1.81, build=(.64, .40, .55, .85), race=dict(caucasian=.9, african=.1), hair="short04", brow=9,
         face={"head/head-triangular": .3, "nose/nose-greek-incr": .4, "cheek/*-cheek-volume-decr": .5, "chin/chin-prognathism-incr": .15}),
    dict(tall=1.92, build=(.76, .43, .72, .75), race=dict(african=.75, caucasian=.25), hair="none", brow=10, keeper=True,
         face={"head/head-oval": .4, "chin/chin-prominent-incr": .4, "nose/nose-flaring-incr": .2}),
]
# Lean, trained legs and arms on every body.
ATHLETE = {"legs/*-upperleg-muscle-incr": .55, "legs/*-lowerleg-muscle-incr": .45, "arms/*-upperarm-shoulder-muscle-incr": .25,
           "torso/torso-vshape-incr": .25, "stomach/stomach-tone-incr": .5, "neck/neck-scale-horiz-incr": .25}


def targets(spec):
    muscle, weight, height, ideal = spec["build"]
    out = human.macro(muscle, weight, height, ideal, spec["race"])
    for name, value in {**ATHLETE, **spec["face"]}.items():
        for s in ("l", "r") if "*" in name else ("",):
            out[name.replace("*", s)] = value
    return out


class Part:
    """Vertices, faces, two UV sets, weights and the material slot of one piece of the model."""
    def __init__(self, slot, v, faces, uv, sheet, w):
        self.slot, self.v, self.faces, self.uv, self.sheet, self.w = slot, v, faces, uv, sheet, w


def pick(faces, face_uv, uv, keep):
    """Faces chosen by index with their per-corner UVs."""
    faces = [faces[i] for i in keep]
    return faces, [[tuple(uv[k]) for k in face_uv[i]] for i in keep]


def compact(part):
    """Drop vertices that no face uses."""
    used = np.unique([i for f in part.faces for i in f])
    index = np.full(len(part.v), -1)
    index[used] = np.arange(len(used))
    part.v, part.w = part.v[used], part.w[used]
    part.faces = [tuple(int(index[i]) for i in f) for f in part.faces]
    return part


def normals(v, faces):
    n = np.zeros_like(v)
    for f in faces:
        a = np.cross(v[f[1]] - v[f[0]], v[f[-1]] - v[f[0]])
        n[list(f)] += a
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def smooth(v, faces, rounds, move):
    """Laplacian smoothing of the vertices in the mask move, weighted 0 to 1."""
    pairs = np.unique(np.sort([(f[i], f[i - 1]) for f in faces for i in range(len(f))], axis=1), axis=0)
    a, b = np.r_[pairs[:, 0], pairs[:, 1]], np.r_[pairs[:, 1], pairs[:, 0]]
    count = np.bincount(a, minlength=len(v)).clip(1)[:, None]
    for _ in range(rounds):
        total = np.zeros_like(v)
        np.add.at(total, a, v[b])
        v = v + (total / count - v) * move[:, None] * .5
    return v


def ramp(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def torso_sheet(p, front):
    """Kit sheet coordinates, one unit per 1.1 m of cloth: the front as seen from the front on the left half, the back on the right."""
    u = .25 - p[0] / 1.1 if front else .75 + p[0] / 1.1
    return (u, (p[2] - .80) / 1.1 + .36)


def build(number):
    spec = FACES[number]
    keeper = spec.get("keeper", False)
    base = human.base()
    raw = human.morph(targets(spec))
    skin = sorted({i for f, g in zip(base.faces, base.groups) if g == "body" for i in f})
    stand = human.axes(raw[skin])[:, 2]
    raw = raw * (spec["tall"] / (stand.max() - stand.min()))
    lift = -human.axes(human.joint(raw, "ground"))[2] + SOLE - .004
    place = lambda x: human.axes(x) + (0, 0, lift)
    v, p, w = place(raw), rig.joints(raw, lift), rig.weights()
    column = lambda *names: w[:, [rig.BONES.index(n) for n in names]].sum(1)
    knee, wrist_x = (p["Leg0"][2] + p["Leg1"][2]) / 2, abs(p["Hand1"][0])
    parts = []

    # Skin that the kit leaves bare, plus a margin under each hem.
    body = [i for i, g in enumerate(base.groups) if g == "body"]
    centre = np.array([v[list(base.faces[i])].mean(0) for i in body])
    face_w = lambda values: np.array([values[list(base.faces[i])].mean() for i in body])
    hand = face_w(column(*[f"Hand{j}" for j in (0, 1)], *[f"{n}{j}{f}" for n in ("Finger", "Bend") for j in (0, 1) for f in range(5)]))
    arm = np.abs(centre[:, 0]) > .5 * (abs(p["Arm1"][0]) + abs(p["Fore1"][0])) - .05
    leg = (centre[:, 2] < knee + .17) & (centre[:, 2] > knee - .085) & (np.abs(centre[:, 0]) < .3) & (hand < .2)
    neck = centre[:, 2] > p["Neck"][2] - .075 - .55 * np.abs(centre[:, 0])
    neck &= np.abs(centre[:, 0]) < .13
    chosen = lambda mask: [body[i] for i in np.where(mask)[0]]
    for slot, mask in (("Skin", (arm & (hand < .5) & ~leg) | leg | neck), ("Hand", hand >= .5)):
        faces, uv = pick(base.faces, base.face_uv, base.uv, chosen(mask))
        verts = v.copy()
        if slot == "Hand" and keeper:
            everything = [base.faces[i] for i in body]
            verts = smooth(verts, faces, 3, np.ones(len(v))) + normals(v, everything) * .0065
        parts.append(compact(Part(slot, verts, faces, uv, uv, w)))

    def asset(slot, path, keep=None, shape=None):
        f = human.Fitted(human.PACK / path)
        verts, weight = place(f.place(raw)), f.carry(w)
        index = list(range(len(f.obj.faces))) if keep is None else keep(verts, f.obj)
        faces, uv = pick(f.obj.faces, f.obj.face_uv, f.obj.uv, index)
        part = Part(slot, verts, faces, uv, uv, weight)
        if shape:
            shape(part)
        parts.append(compact(part))
        return part

    asset("Eye", "eyes/low-poly/low-poly.mhclo")
    asset("Brow", f"eyebrows/eyebrow{spec['brow']:03d}/eyebrow{spec['brow']:03d}.mhclo")
    if spec["hair"] != "none":
        asset("Hair", f"hair/{spec['hair']}/{spec['hair']}.mhclo")
    else:
        # Cropped hair is painted on the scalp. A few hidden faces keep the material slots equal on every model.
        asset("Hair", "eyes/low-poly/low-poly.mhclo", keep=lambda a, o: range(4), shape=lambda q: setattr(q, "v", q.v * (1, .9, 1)))

    suit = "clothes/male_casualsuit06/male_casualsuit06.mhclo"
    top = lambda verts, o: [i for i, f in enumerate(o.face_uv) if o.uv[list(f)][:, 1].mean() > .58]

    def shirt(part):
        n = normals(part.v, part.faces)
        z, sleeve = part.v[:, 2], np.abs(part.v[:, 0]) > .235
        hem = z.min()
        # Room at the waist and cuffs, close at the shoulders.
        loose = .004 + .012 * ramp(1.42, hem + .1, z) * ~sleeve + .010 * ramp(.24, .30, np.abs(part.v[:, 0])) * sleeve
        part.v = part.v + n * loose[:, None]
        part.sheet = []
        for f, uv in zip(part.faces, part.uv):
            q = part.v[list(f)]
            u = np.mean(uv, 0)
            if u[0] > .69:                      # sleeves: around the arm, then along it
                j = 0 if q[:, 0].mean() < 0 else 1
                a, b = p[f"Arm{j}"], p[f"Fore{j}"]
                along = (b - a) / np.linalg.norm(b - a)
                side, row = np.cross(along, (0, 1., 0)), []
                angles = [np.arctan2((x - a).dot((0, 1., 0)), (x - a).dot(side) * (1 if j else -1)) for x in q]
                for x, angle in zip(q, angles):
                    if angle - angles[0] > np.pi: angle -= 2 * np.pi
                    if angle - angles[0] < -np.pi: angle += 2 * np.pi
                    row.append((.25 + .5 * j + angle * .075, .30 - (x - a).dot(along) / 1.1))
                part.sheet.append(row)
            else:
                part.sheet.append([torso_sheet(x, u[0] < .38) for x in q])
    asset("Shirt", suit, top, shirt)

    hem = knee + .075

    def shorts(part):
        z = part.v[:, 2]
        side = np.where(part.v[:, 0] < 0, 0, 1)
        crotch = p["Hips"][2] - .085
        # Pull the cut edge level, then flare the legs away from the thigh so the cloth hangs clear of the skin.
        part.v[:, 2] = np.where(z < hem + .035, hem + (z - hem) * .25, z)
        axis = np.array([p["Thigh0"], p["Thigh1"]])[side]
        foot = np.array([p["Leg0"], p["Leg1"]])[side]
        t = ((part.v[:, 2] - axis[:, 2]) / (foot[:, 2] - axis[:, 2]))[:, None]
        middle = axis + (foot - axis) * t
        out = (part.v - middle) * (1, 1, 0)
        r = np.linalg.norm(out, axis=1, keepdims=True)
        flare = ramp(crotch + .08, hem, part.v[:, 2])[:, None]
        inner = ramp(-.02, .05, np.sign(middle[:, 0]) * (part.v[:, 0] - middle[:, 0]) + .06)[:, None]
        part.v = part.v + out / np.maximum(r, 1e-6) * flare * (.012 + .030 * inner)
        part.v = smooth(part.v, part.faces, 4, ramp(crotch + .12, crotch - .05, part.v[:, 2]) * .8)
        part.v = part.v + normals(part.v, part.faces) * .004
        n = normals(part.v, part.faces)
        part.sheet = []
        for f in part.faces:
            q = part.v[list(f)]
            front = n[list(f)][:, 1].mean() > 0
            part.sheet.append([(.25 - x[0] / 1.1 if front else .75 + x[0] / 1.1, (x[2] - .55) / 1.1) for x in q])
        # Hanging cloth follows the hip more than the knee.
        for j in (0, 1):
            a, b = rig.BONES.index(f"Leg{j}"), rig.BONES.index(f"Quad{j}")
            part.w[:, b] += part.w[:, a]
            part.w[:, a] = 0
    asset("Shorts", suit, lambda verts, o: [i for i, f in enumerate(o.faces) if o.uv[list(o.face_uv[i])][:, 1].mean() < .58
                                            and verts[list(f)][:, 2].max() > hem - .01], shorts)

    # Socks follow the lower leg, with a guard under the front and a turned band below the knee.
    low = [body[i] for i in np.where((centre[:, 2] < knee - .045) & (centre[:, 2] > p["Foot1"][2] - .025) & (hand < .2) & (np.abs(centre[:, 0]) < .4)
                                     & (centre[:, 1] < p["Foot1"][1] + .11))[0]]
    faces, _ = pick(base.faces, base.face_uv, base.uv, low)
    n = normals(v, [base.faces[i] for i in body])
    top_z = knee - .055
    height = (v[:, 2] - p["Foot1"][2]) / (top_z - p["Foot1"][2])
    # Thinner than the skin inside the boot, so that it never comes through the tongue.
    sock = v + n * (-.005 + .0095 * ramp(.10, .22, height))[:, None]
    guard = ramp(.18, .35, height) * ramp(.86, .70, height) * np.clip(n[:, 1], 0, 1) ** 1.5
    band = ramp(.90, .93, height) * ramp(1.03, 1.0, height)
    edges = {}
    for f in faces:
        for i in range(len(f)):
            e = tuple(sorted((f[i], f[i - 1])))
            edges[e] = edges.get(e, 0) + 1
    rim = np.array(sorted({i for e, count in edges.items() if count == 1 for i in e}))
    rim = rim[sock[rim, 2] > knee - .16]
    sock[rim, 2] = top_z
    height[rim] = 1
    sock = smooth(sock, faces, 2, np.where(np.isin(np.arange(len(sock)), rim), 0, .8)) + n * (.007 * guard + .003 * band)[:, None]
    uv = []
    for f in faces:
        q = sock[list(f)]
        j = 0 if q[:, 0].mean() < 0 else 1
        t = (q[:, 2] - p[f"Foot{j}"][2]) / (p[f"Leg{j}"][2] - p[f"Foot{j}"][2])
        middle = p[f"Foot{j}"] + (p[f"Leg{j}"] - p[f"Foot{j}"]) * t[:, None]
        angle = np.arctan2(q[:, 0] - middle[:, 0], q[:, 1] - middle[:, 1])
        angle = np.where(angle - angle[0] > np.pi, angle - 2 * np.pi, np.where(angle - angle[0] < -np.pi, angle + 2 * np.pi, angle))
        uv.append([(.5 + a / (2 * np.pi), h) for a, h in zip(angle, height[list(f)])])
    parts.append(compact(Part("Socks", sock, faces, uv, uv, w)))

    def boots(part):
        # A lower, flatter plate than the trainer it is cut from.
        z = part.v[:, 2]
        floor = z.min()
        part.v[:, 2] = np.where(z < floor + .035, floor + STUD + (z - floor) * (1 - STUD / .035), z)
        studs(part, p, floor)
    asset("Boots", "clothes/shoes05/shoes05.mhclo", lambda verts, o: [i for i, f in enumerate(o.face_uv) if not (np.array([o.uv[k] for k in f]).mean(0)[0] > .77
                                                                     and np.array([o.uv[k] for k in f]).mean(0)[1] < .16)], boots)
    floor = min(q.v[:, 2].min() for q in parts)
    for q in parts:
        q.v = q.v - (0, 0, floor)
    return parts, {k: x - (0, 0, floor) for k, x in p.items()}


def studs(part, p, floor):
    """Twelve moulded studs under each boot."""
    spots = [(-.026, .02), (.026, .02), (-.022, -.025), (.022, -.025)] + [(s * .036, y) for y in (.10, .135) for s in (-1, 1)] + [(-.028, .168), (.022, .172), (0, .115), (0, .15)]
    v, w = [part.v], [part.w]
    count = len(part.v)
    for j in (0, 1):
        at, foot, toe = p[f"Foot{j}"], rig.BONES.index(f"Foot{j}"), rig.BONES.index(f"Toe{j}")
        for x, y in spots:
            ring = [(np.cos(a), np.sin(a)) for a in np.arange(6) * np.pi / 3]
            top = [(at[0] + x + .0075 * c, at[1] + y + .0075 * s, floor + STUD + .004) for c, s in ring]
            tip = [(at[0] + x + .0045 * c, at[1] + y + .0045 * s, floor) for c, s in ring]
            v.append(np.array(top + tip))
            row = np.zeros((12, len(rig.BONES)))
            row[:, toe if at[1] + y > p[f"Toe{j}"][1] else foot] = 1
            w.append(row)
            for i in range(6):
                k = (i + 1) % 6
                part.faces.append((count + i, count + 6 + i, count + 6 + k, count + k))
            part.faces.append(tuple(count + 6 + i for i in reversed(range(6))))
            for f in part.faces[-7:]:
                part.uv.append([(.6, .9)] * len(f))
            count += 12
    part.v, part.w = np.concatenate(v), np.concatenate(w)
    part.sheet = part.uv


def skeleton(p, name="Rig"):
    data = bpy.data.armatures.new(name)
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    end = dict(Hips="Spine", Spine="Ribs", Ribs="Chest", Chest="Neck", Neck="Head", Head="HeadTop")
    for j in (0, 1):
        end.update({f"Clav{j}": f"Arm{j}", f"Arm{j}": f"Fore{j}", f"Biceps{j}": f"Fore{j}", f"Fore{j}": f"Hand{j}", f"Twist{j}": f"Hand{j}", f"Hand{j}": f"Finger{j}2",
                    f"Thigh{j}": f"Leg{j}", f"Quad{j}": f"Leg{j}", f"Leg{j}": f"Foot{j}", f"Calf{j}": f"Foot{j}", f"Foot{j}": f"Toe{j}", f"Toe{j}": f"ToeTip{j}"})
    for b in rig.BONES:
        bone = data.edit_bones.new(b)
        bone.head = Vector(p[b])
        bone.tail = Vector(p[end[b]]) if b in end else bone.head + (Vector((0, .05, -.02)) if b == "Jaw" else Vector(p["tip" + b[-2]] - p["Hand" + b[-2]]) * .3)
        if b in rig.PARENT:
            bone.parent = data.edit_bones[rig.PARENT[b]]
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def pose_from(obj, rotation, hips=None):
    """Pose the armature from global rotations relative to the rest pose."""
    placed = {}
    for b in rig.BONES:
        bone = obj.pose.bones[b]
        rest = bone.bone.matrix_local
        parent = rig.PARENT.get(b)
        head = rest.translation
        if parent:
            head = placed[parent] @ (obj.data.bones[parent].matrix_local.inverted() @ rest).translation
        elif hips is not None:
            head = Vector(hips)
        placed[b] = Matrix.Translation(head) @ (Matrix(rotation[b].tolist()).to_4x4() @ rest.to_3x3().to_4x4())
        relative = placed[b] if not parent else placed[parent].inverted() @ placed[b]
        local = rest if not parent else obj.data.bones[parent].matrix_local.inverted() @ rest
        bone.rotation_mode = "QUATERNION"
        bone.matrix_basis = local.inverted() @ relative
    return placed


def assemble(number):
    """One mesh object with a material slot per piece, skinned to a new armature. Returns (mesh, armature, joints)."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = 30
    parts, p = build(number)
    v = np.concatenate([q.v for q in parts])
    faces, uv, sheet, slot, offset = [], [], [], [], 0
    for q in parts:
        faces += [tuple(i + offset for i in f) for f in q.faces]
        uv += [c for f in q.uv for c in f]
        sheet += [c for f in q.sheet for c in f]
        slot += [SLOTS.index(q.slot)] * len(q.faces)
        offset += len(q.v)
    mesh = bpy.data.meshes.new("Footballer")
    mesh.from_pydata(v.tolist(), [], faces)
    for name, data in (("UVMap", uv), ("Sheet", sheet)):
        mesh.uv_layers.new(name=name).data.foreach_set("uv", np.array(data, float).ravel())
    for name in SLOTS:
        mesh.materials.append(bpy.data.materials.new("Glove" if name == "Hand" and FACES[number].get("keeper") else name))
    mesh.polygons.foreach_set("material_index", slot)
    mesh.shade_smooth()
    obj = bpy.data.objects.new("Footballer", mesh)
    scene.collection.objects.link(obj)
    groups = [obj.vertex_groups.new(name=b) for b in rig.BONES]
    offset = 0
    for q in parts:
        w = q.w.copy()
        small = np.sort(w, axis=1)[:, -4][:, None]
        w[w < np.maximum(small, .004)] = 0
        w /= w.sum(1, keepdims=True)
        for i, b in zip(*np.nonzero(w)):
            groups[b].add([int(i) + offset], float(w[i, b]), "REPLACE")
        offset += len(q.v)
    arm = skeleton(p)
    obj.parent = arm
    obj.modifiers.new("Armature", "ARMATURE").object = arm
    # The T-pose tells the game how each bone of this body relates to the shared motion data.
    placed = pose_from(arm, rig.tpose(p))
    action = bpy.data.actions.new("TPose")
    arm.animation_data_create().action = action
    for b in rig.BONES:
        arm.pose.bones[b].keyframe_insert("rotation_quaternion", frame=0)
    scene.frame_start = scene.frame_end = 0
    return obj, arm, p


def export(number):
    name = "Footballer" + (str(number) if number else "")
    obj, arm, _ = assemble(number)
    folder = ROOT / "tools" / "blender"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(folder / (name + ".blend")), compress=True)
    bpy.ops.export_scene.gltf(filepath=str(ROOT / "godot" / "models" / (name + ".glb")), export_format="GLB", export_yup=True, export_apply=False,
                              export_animations=True, export_animation_mode="ACTIONS", export_optimize_animation_size=False, export_force_sampling=False,
                              export_materials="EXPORT", export_image_format="NONE", export_tangents=False, export_influence_nb=4,
                              export_def_bones=False, export_rest_position_armature=True)
    print(name, len(obj.data.vertices), "vertices", len(obj.data.polygons), "faces", flush=True)


if __name__ == "__main__":
    chosen = [int(a) for a in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else []
    for number in chosen or range(len(FACES)):
        export(number)
