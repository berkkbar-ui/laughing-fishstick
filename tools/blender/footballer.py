"""Builds the skinned footballers: anatomy, kit, boots and hair on the 51-bone rig of rig.py.

blender --background --factory-startup --python tools/blender/footballer.py            all models
blender --background --factory-startup --python tools/blender/footballer.py -- 0 4     chosen models
Run sources.py and textures.py first. Each model is written to tools/blender/FootballerN.blend and godot/models/FootballerN.glb.
"""
import sys
from pathlib import Path
import numpy as np
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import human, kit, rig

ROOT = Path(__file__).resolve().parents[2]
SLOTS = ["Skin", "Hand", "Eye", "Brow", "Hair", "Shirt", "Shorts", "Socks", "Boots"]
SOLE = .021           # the trainers' soles reach this far below the bare foot
STUD = .009

# Stature in metres, body build (muscle, weight, height, proportions), age (0 is 25 years), face and hair of each model.
# 4 and 9 are goalkeepers: long sleeves and gloves.
FACES = [
    dict(tall=1.80, build=(.74, .42, .52, .55), age=.10, race=dict(caucasian=.75, african=.25), hair="quiff", brow=1,
         face={"head/head-oval": .7, "chin/chin-width-incr": .15, "nose/nose-hump-incr": .5, "cheek/*-cheek-bones-incr": .5, "chin/chin-bones-incr": .4, "eyes/*-eye-push1-in": .3}),
    dict(tall=1.83, build=(.78, .38, .58, .55), age=.06, race=dict(african=.9, caucasian=.1), hair="fade", brow=4,
         face={"head/head-oval": .5, "chin/chin-prominent-incr": .3, "cheek/*-cheek-bones-incr": .7, "nose/nose-width3-incr": .3, "mouth/mouth-lowerlip-volume-incr": .3}),
    dict(tall=1.75, build=(.66, .42, .42, .55), age=.08, race=dict(asian=.85, caucasian=.15), hair="fringe", brow=3,
         face={"head/head-round": .25, "chin/chin-triangle": .4, "nose/nose-scale-vert-decr": .2, "cheek/*-cheek-inner-decr": .5, "cheek/*-cheek-volume-decr": .5, "chin/chin-bones-incr": .4}),
    dict(tall=1.86, build=(.82, .45, .62, .55), age=.16, race=dict(caucasian=1), hair="crop", brow=3,
         face={"head/head-oval": .3, "head/head-square": .2, "chin/chin-cleft-incr": .4, "cheek/*-cheek-volume-decr": .3, "nose/nose-scale-vert-incr": .4, "forehead/forehead-scale-vert-incr": .3,
               "nose/nose-greek-incr": .3}),
    dict(tall=1.90, build=(.76, .44, .78, .55), age=.18, race=dict(caucasian=.85, asian=.15), hair="swept", brow=8, keeper=True,
         face={"head/head-rectangular": .25, "head/head-oval": .3, "nose/nose-curve-convex": .5, "chin/chin-height-incr": .4, "cheek/*-cheek-volume-decr": .4}),
    dict(tall=1.79, build=(.72, .36, .50, .55), age=.04, race=dict(african=.6, caucasian=.4), hair="afro", brow=1,
         face={"head/head-diamond": .3, "head/head-oval": .3, "nose/nose-width2-decr": .3, "mouth/mouth-scale-horiz-incr": .3, "cheek/*-cheek-bones-incr": .4}),
    dict(tall=1.76, build=(.70, .46, .46, .55), age=.22, race=dict(caucasian=.7, asian=.3), hair="buzz", brow=4,
         face={"head/head-invertedtriangular": .4, "nose/nose-point-down": .3, "cheek/*-cheek-inner-decr": .6, "chin/chin-bones-incr": .5, "forehead/forehead-nubian-decr": .3}),
    dict(tall=1.87, build=(.84, .42, .60, .55), age=.10, race=dict(african=.75, asian=.25), hair="curls", brow=2,
         face={"head/head-oval": .5, "nose/nose-volume-incr": .3, "forehead/forehead-temple-decr": .3, "chin/chin-width-incr": .2, "mouth/mouth-upperlip-volume-incr": .3}),
    dict(tall=1.81, build=(.68, .40, .55, .55), age=.08, race=dict(caucasian=.9, african=.1), hair="swept", brow=9,
         face={"head/head-triangular": .3, "nose/nose-greek-incr": .5, "cheek/*-cheek-volume-decr": .6, "chin/chin-prognathism-incr": .15, "eyes/*-eye-corner2-down": .3}),
    dict(tall=1.92, build=(.80, .43, .72, .55), age=.14, race=dict(african=.75, caucasian=.25), hair="none", brow=10, keeper=True,
         face={"head/head-oval": .4, "chin/chin-prominent-incr": .5, "nose/nose-flaring-incr": .3, "cheek/*-cheek-bones-incr": .5}),
]
# Lean, trained legs and arms on every body.
ATHLETE = {"legs/*-upperleg-muscle-incr": .6, "legs/*-lowerleg-muscle-incr": .55, "arms/*-upperarm-shoulder-muscle-incr": .3, "arms/*-lowerarm-muscle-incr": .3,
           "stomach/stomach-tone-incr": .5, "neck/neck-scale-horiz-incr": .35,
           # The lids of the plain head open 8 mm and cut the iris off above and below. Real ones open 10 to 11 mm.
           "eyes/*-eye-height1-incr": .6, "eyes/*-eye-height2-incr": .5, "mouth/mouth-angles-up": .25}
# Distance between the shoulder joints as a share of the height. With the muscle around them it makes a man 27 % as wide as
# he is tall: soldiers measure 29 % (ANSUR II), and footballers are leaner. MakeHuman's athletes come out at 31 to 33 %.
SHOULDERS = .207
NARROW = {"torso/measure-shoulder-dist-decr": 1, "torso/torso-scale-horiz-decr": .4}
# Faces the game can make: MakeHuman's expression shapes, which exist for each race. AthletePose.cs mixes them.
EXPRESSIONS = dict(
    Blink={"eye-*-closure": 1},
    Strain={"eyebrows-*-down": .7, "eye-*-slit": .45, "nose-compression": .5, "mouth-retraction": .6, "mouth-part-later": .5},
    Joy={"mouth-corner-puller": .8, "mouth-elevation": .5, "mouth-open": .4, "eyebrows-*-up": .35, "eye-*-slit": .2},
    Grief={"eyebrows-*-inner-up": .9, "mouth-depression": .7, "eye-*-slit": .2})

# Hair by height on the head (0 at the eyes, 1 at the crown): its length in metres, the way it is combed and how far it lies down.
HAIR = dict(
    buzz=(lambda h, front: .0030 + .001 * ramp(.4, .7, h), (0, 0, 0), 0),
    crop=(lambda h, front: .0050 + .0110 * ramp(.35, .75, h), (0, .8, -.2), .6),
    fade=(lambda h, front: .0012 + .0130 * ramp(.48, .66, h), (0, 0, 0), 0),
    quiff=(lambda h, front: .0045 + .0300 * ramp(.42, .70, h) * (.55 + .55 * front), (.30, -.35, .9), .5),
    swept=(lambda h, front: .0080 + .0300 * ramp(.34, .66, h), (.95, -.30, .1), .85),
    fringe=(lambda h, front: .0080 + .0250 * ramp(.32, .66, h), (.15, 1, -.2), .8),
    afro=(lambda h, front: .0230 + .0200 * ramp(.1, .8, h), (0, 0, 0), 0),
    curls=(lambda h, front: .0015 + .0320 * ramp(.46, .60, h), (0, .25, .2), .3))


def targets(spec):
    muscle, weight, height, ideal = spec["build"]
    out = human.macro(muscle, weight, height, ideal, spec["race"], age=spec["age"])
    for name, value in {**ATHLETE, **spec["face"]}.items():
        for s in ("l", "r") if "*" in name else ("",):
            out[name.replace("*", s)] = value

    def breadth(narrow):
        raw = human.morph({**out, **{k: x * narrow for k, x in NARROW.items()}})
        p, stand = rig.joints(raw, 0), human.axes(raw[human.group_vertices("body")])[:, 2]
        return abs(p["Arm0"][0] - p["Arm1"][0]) / (stand.max() - stand.min())
    wide, slim = breadth(0), breadth(1)
    share = np.clip((wide - SHOULDERS) / (wide - slim), 0, 1.5)
    out.update({k: x * share for k, x in NARROW.items()})
    return out


class Part:
    """Vertices, faces, two UV sets, weights and the material slot of one piece of the model."""
    def __init__(self, slot, v, faces, uv, sheet, w, shade=None, moves=None):
        """shade is a colour for each vertex, white if left out. moves is how far each expression shifts each vertex."""
        self.slot, self.v, self.faces, self.uv, self.sheet, self.w, self.shade, self.moves = slot, v, faces, uv, sheet, w, shade, moves or {}


def pick(faces, face_uv, uv, keep):
    """Faces chosen by index with their per-corner UVs."""
    faces = [faces[i] for i in keep]
    return faces, [[tuple(uv[k]) for k in face_uv[i]] for i in keep]


def compact(part):
    """Drop vertices that no face uses."""
    used = np.unique([i for f in part.faces for i in f])
    index = np.full(len(part.v), -1)
    index[used] = np.arange(len(used))
    part.v, part.w, part.moves = part.v[used], part.w[used], {k: d[used] for k, d in part.moves.items()}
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


# Edges longer than this, in metres, are split so many times. A chord of 22 mm on a thigh is less than 1 mm off its round.
FINE = dict(Skin=(.011, 1), Shirt=(.022, 1), Socks=(.022, 2))


def ramp(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def beyond(line, x, within):
    """x, but never below the line: from `within` above it on, it closes in on the line without reaching it."""
    return np.where(x < line + within, line + within * np.exp((x - line) / within - 1), x)


def rims(faces):
    """Open edges as directed pairs, in the order in which their face runs, grouped into loops."""
    count = {}
    for f in faces:
        for i in range(len(f)):
            e = tuple(sorted((f[i], f[i - 1])))
            count[e] = count.get(e, 0) + 1
    after = {f[i - 1]: f[i] for f in faces for i in range(len(f)) if count[tuple(sorted((f[i], f[i - 1])))] == 1}
    loops = []
    while after:
        loop = [next(iter(after))]
        while loop[-1] in after:
            loop.append(after.pop(loop[-1]))
        loops.append(loop[:-1])
    return loops


def border(part, loop, rings, place):
    """Continue the cloth from an open edge through rings of points. place(k, i) gives the sheet place of point i on ring k."""
    n, start = len(loop), len(part.v)
    at = lambda k, i: loop[i % n] if k == 0 else start + (k - 1) * n + i % n
    for k in range(len(rings)):
        for i in range(n):
            part.faces.append((at(k, i + 1), at(k, i), at(k + 1, i), at(k + 1, i + 1)))
            part.uv.append([PLAIN] * 4)
            part.sheet.append([place(k, i + 1), place(k, i), place(k + 1, i), place(k + 1, i + 1)])
    part.v = np.concatenate([part.v, *rings])
    part.w = np.concatenate([part.w] + [part.w[loop]] * len(rings))


def hem(part, loop, inward, up):
    """Turn an open edge inside, so that the cloth has a thickness."""
    own = {i: c for f, q in zip(part.faces, part.sheet) for i, c in zip(f, q)}
    v = part.v[loop]
    border(part, loop, [v + inward * .0035 - up * .001, v + inward * .005 + up * .014], lambda k, i: own[loop[i % len(loop)]])


def refine(part, longest):
    """Split every face with an edge longer than this, in metres, and lay the new points on the round surface that the
    vertex normals describe (the curved triangles of Vlachos 2001). The old points stay, so nothing shrinks."""
    ends = lambda f: [tuple(sorted((f[i], f[(i + 1) % len(f)]))) for i in range(len(f))]
    far = lambda a, b: np.linalg.norm(part.v[a] - part.v[b])
    large = [max(far(*e) for e in ends(f)) > longest for f in part.faces]
    middle = {}
    for f, split in zip(part.faces, large):
        if split:
            for e in ends(f):
                middle.setdefault(e, len(part.v) + len(middle))
    if not middle:
        return part
    a, b = np.array(list(middle)).T
    first = len(part.v) + len(middle)

    def points(v):
        n = normals(v, part.faces)
        lift = ((v[b] - v[a]) * n[a]).sum(1)[:, None] * n[a] + ((v[a] - v[b]) * n[b]).sum(1)[:, None] * n[b]
        # Across a crease, such as a turned hem, the straight line is right.
        mid = (v[a] + v[b]) / 2 - lift / 8 * ((n[a] * n[b]).sum(1) > .5)[:, None]
        out = np.concatenate((v, mid))
        hubs = []
        for f, split in zip(part.faces, large):
            if split:
                rim, corner = out[[middle[e] for e in ends(f)]].mean(0), v[list(f)].mean(0)
                hubs.append(rim + (rim - corner) * (1 if len(f) == 4 else 1 / 3))
        return np.concatenate((out, hubs))

    fine = points(part.v)
    part.moves = {k: points(part.v + d) - fine for k, d in part.moves.items()}
    part.w = np.concatenate((part.w, (part.w[a] + part.w[b]) / 2, [part.w[list(f)].mean(0) for f, split in zip(part.faces, large) if split]))
    faces, uv, sheet, hub = [], [], [], first
    half = lambda p, q: ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2)
    for f, c, d, split in zip(part.faces, part.uv, part.sheet, large):
        n, e = len(f), ends(f)
        if split:
            whole = [tuple(np.mean([x[:2] for x in m], 0)) for m in (c, d)]
            for i in range(n):
                faces.append((hub, middle[e[i - 1]], f[i], middle[e[i]]))
                for target, m, at in ((uv, c, whole[0]), (sheet, d, whole[1])):
                    target.append([at, half(m[i - 1], m[i]), m[i], half(m[i], m[(i + 1) % n])])
            hub += 1
        else:
            # Neighbours of a split face take over its points, so that no gap opens.
            row = [(f[i], c[i], d[i]) if k == 0 else (middle[e[i]], half(c[i], c[(i + 1) % n]), half(d[i], d[(i + 1) % n]))
                   for i in range(n) for k in range(1 + (e[i] in middle))]
            faces.append(tuple(x[0] for x in row))
            uv.append([x[1] for x in row])
            sheet.append([x[2] for x in row])
    part.v, part.faces, part.uv, part.sheet = fine, faces, uv, sheet
    return part


def fabric(obj, held, shrink):
    """Polyester jersey for Blender's cloth simulation. The vertices in held do not move."""
    m = obj.modifiers.new("Cloth", "CLOTH")
    s, hit = m.settings, m.collision_settings
    s.quality, s.mass, s.air_damping = 5, .18, 3
    s.tension_stiffness = s.compression_stiffness = 12
    s.shear_stiffness, s.bending_stiffness = 4, .06
    s.tension_damping = s.compression_damping = 8
    s.shrink_min = shrink
    hit.distance_min, hit.collision_quality, hit.use_self_collision = .003, 2, False
    group = obj.vertex_groups.new(name="Pin")
    if len(held):
        group.add([int(i) for i in held], 1, "REPLACE")
        s.vertex_group_mass = "Pin"
    return m


def solid(obj):
    """Something for cloth to lie on."""
    obj.modifiers.new("Collision", "COLLISION")
    c = obj.collision
    c.thickness_outer, c.thickness_inner, c.cloth_friction = .003, .02, 12


def hang(part, body, held, frames=45):
    """Let a garment fall on the body until it rests. body: vertices and faces. held: a mask of the vertices that are sewn on."""
    scene = bpy.context.scene
    made = []
    for v, faces in (body, (part.v, part.faces)):
        mesh = bpy.data.meshes.new("Drape")
        mesh.from_pydata(v.tolist(), [], faces)
        made.append(bpy.data.objects.new("Drape", mesh))
        scene.collection.objects.link(made[-1])
    solid(made[0])
    m = fabric(made[1], np.where(held)[0], -.02)
    m.point_cache.frame_end = frames
    for frame in range(1, frames + 1):
        scene.frame_set(frame)
    result = made[1].evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    out = np.empty(len(part.v) * 3, np.float32)
    result.vertices.foreach_get("co", out)
    part.v = out.reshape(-1, 3).astype(float)
    for obj in made:
        mesh = obj.data
        bpy.data.objects.remove(obj)
        bpy.data.meshes.remove(mesh)
    scene.frame_set(0)


PLAIN = (.88, .30)            # a place without folds on the kit's unwrap


def girth(points, heights, middle, angles):
    """How far the convex outline of the points reaches at each height and angle around the vertical through (0, middle)."""
    out, last = [], None
    cross = lambda a, b: a[0] * b[1] - a[1] * b[0]
    for z in heights:
        q = points[np.abs(points[:, 2] - z) < .014][:, :2] - (0, middle)
        q = q[np.lexsort((q[:, 1], q[:, 0]))]
        chain = []
        for row in (q, q[::-1]):
            part = []
            for x in row:
                while len(part) > 1 and cross(part[-1] - part[-2], x - part[-2]) <= 0:
                    part.pop()
                part.append(x)
            chain += part[:-1]
        c = np.array(chain)
        e = np.roll(c, -1, 0) - c
        n = np.stack((e[:, 1], -e[:, 0]), 1)
        n /= np.linalg.norm(n, axis=1, keepdims=True)
        reach = n @ np.stack((np.sin(angles), np.cos(angles)))
        last = np.where(reach > 1e-3, (n * c).sum(1)[:, None] / np.maximum(reach, 1e-3), 9).min(0)
        out.append(last)
    return np.array(out)


def nearest(points, pool, values, k=8):
    """Values of the pool's closest points, weighted by nearness."""
    out = np.empty((len(points), values.shape[1]))
    for i, x in enumerate(points):
        d = ((pool - x) ** 2).sum(1)
        near = np.argpartition(d, k)[:k]
        share = 1 / (d[near] + 1e-5)
        out[i] = share @ values[near] / share.sum()
    return out


def build(number, fine=True):
    spec = FACES[number]
    keeper = spec.get("keeper", False)
    base = human.base()
    raw = human.morph(targets(spec))
    skin = sorted({i for f, g in zip(base.faces, base.groups) if g == "body" for i in f})
    stand = human.axes(raw[skin])[:, 2]
    size = spec["tall"] / (stand.max() - stand.min())
    raw = raw * size
    faces_of = {name: raw + (human.morph({f"expression/units/{race}/{t.replace('*', side)}": share * amount for race, share in spec["race"].items()
                                          for t, amount in units.items() for side in (("left", "right") if "*" in t else ("",))}) - base.v) * size
                for name, units in EXPRESSIONS.items()}
    lift = -human.axes(human.joint(raw, "ground"))[2] + SOLE - .004
    place = lambda x: human.axes(x) + (0, 0, lift)
    v, p, w = place(raw), rig.joints(raw, lift), rig.weights()
    column = lambda *names: w[:, [rig.BONES.index(n) for n in names]].sum(1)
    knee, wrist_x = (p["Leg0"][2] + p["Leg1"][2]) / 2, abs(p["Hand1"][0])
    parts = []
    # Heights and widths on the kit sheet are those of a player of one size.
    unit = kit.NECK / p["Neck"][2]

    # Skin that the kit leaves bare, plus a margin under each hem.
    body = [i for i, g in enumerate(base.groups) if g == "body"]
    centre = np.array([v[list(base.faces[i])].mean(0) for i in body])
    face_w = lambda values: np.array([values[list(base.faces[i])].mean() for i in body])
    hand = face_w(column(*[f"Hand{j}" for j in (0, 1)], *[f"{n}{j}{f}" for n in ("Finger", "Bend") for j in (0, 1) for f in range(5)]))
    arm = (np.abs(centre[:, 0]) > .5 * (abs(p["Arm1"][0]) + abs(p["Fore1"][0])) - .05) & (centre[:, 2] > p["Hips"][2] - .1)
    reach = np.array([(centre - p[f"Hand{j}"]) @ (p[f"Finger{j}2"] - p[f"Hand{j}"]) / np.linalg.norm(p[f"Finger{j}2"] - p[f"Hand{j}"]) for j in (0, 1)])
    reach = np.where(centre[:, 0] < 0, reach[0], reach[1])        # metres from the wrist towards the fingers
    leg = (centre[:, 2] < knee + .21) & (centre[:, 2] > knee - .085) & (np.abs(centre[:, 0]) < .3) & (hand < .2)
    neck = centre[:, 2] > p["Neck"][2] - .075 - .55 * np.abs(centre[:, 0])
    neck &= np.abs(centre[:, 0]) < .13
    chosen = lambda mask: [body[i] for i in np.where(mask)[0]]
    below_cuff = np.array([(centre - p[f"Arm{j}"]) @ (p[f"Fore{j}"] - p[f"Arm{j}"]) / ((p[f"Fore{j}"] - p[f"Arm{j}"]) ** 2).sum() for j in (0, 1)])
    below_cuff = np.where(arm, np.where(centre[:, 0] < 0, below_cuff[0], below_cuff[1]), 0)        # 0 at the shoulder, 1 at the elbow
    everything = [base.faces[i] for i in body]
    outward = normals(v, everything)
    # The inside of the mouth has its own patch on the sheet of the base mesh.
    lining = np.array([np.mean([base.uv[k] for k in base.face_uv[i]], 0) for i in body])
    lining = (lining[:, 0] > .755) & (lining[:, 1] < .135) & (np.abs(centre[:, 0]) < .1)
    bare = ((arm & (hand < .5) & ~leg & ~np.full(len(arm), keeper)) | leg | neck) & ~lining
    for slot, mask in (("Skin", bare), ("Hand", (hand >= .5) | (arm & keeper & (reach > -.05)))):
        faces, uv = pick(base.faces, base.face_uv, base.uv, chosen(mask))
        part = Part(slot, v.copy(), faces, uv, uv, w, moves={k: place(x) - v for k, x in faces_of.items()} if slot == "Skin" else None)
        if slot == "Hand" and keeper:
            glove(part, p, outward)
        parts.append(compact(part))
    if keeper:
        parts.append(compact(long_sleeves(base, v, w, p, outward, chosen((below_cuff > .62) & (reach < -.012) & (hand < .6)))))

    def asset(slot, path, keep=None, shape=None):
        f = human.Fitted(human.PACK / path)
        verts, weight = place(f.place(raw)), f.carry(w)
        index = list(range(len(f.obj.faces))) if keep is None else keep(verts, f.obj)
        faces, uv = pick(f.obj.faces, f.obj.face_uv, f.obj.uv, index)
        part = Part(slot, verts, faces, uv, uv, weight, moves={k: place(f.place(x)) - verts for k, x in faces_of.items()} if slot == "Brow" else None)
        if shape:
            shape(part)
        parts.append(compact(part))
        return part

    parts.append(eyes([place(human.joint(raw, side + "-eye")) for side in ("r", "l")], .01496 * size))
    # Teeth, tongue and the inside of the mouth share the material of the eyes. The shader knows them by a U of 3, 4 and 5. V counts the teeth
    # from the middle outwards, from 20 for the lower ones. All of them stand 3 mm lower than in the base mesh, where the lip hides them.
    of = lambda name: [i for i, g in enumerate(base.groups) if g == name]
    upper = of("helper-upper-teeth")
    arch = v[np.unique([i for f in upper for i in base.faces[f]]), 1]
    count = np.arctan2(v[:, 0], v[:, 1] - arch.min()) * np.ptp(arch) / .0085
    for mark, first, drop, shown in ((3, 0, .003, upper), (3, 20, .003, of("helper-lower-teeth")), (4, 0, 0, of("helper-tongue")), (5, 0, 0, chosen(lining))):
        faces, _ = pick(base.faces, base.face_uv, base.uv, shown)
        sheet = [[(mark, first + count[i]) for i in f] for f in faces]
        parts.append(compact(Part("Eye", v - (0, 0, drop), faces, sheet, sheet, w, moves={k: place(x) - v for k, x in faces_of.items()})))
    asset("Brow", f"eyebrows/eyebrow{spec['brow']:03d}/eyebrow{spec['brow']:03d}.mhclo", shape=brow)
    asset("Brow", "eyelashes/eyelashes01/eyelashes01.mhclo", shape=lash)
    if spec["hair"] != "none":
        parts.append(strands(base, v, w, outward, body, spec["hair"], p))
    else:
        # A shaved head is only painted. A few hidden faces keep the material slots equal on every model.
        asset("Hair", "eyes/low-poly/low-poly.mhclo", keep=lambda a, o: range(4), shape=lambda q: setattr(q, "v", q.v * (1, .9, 1)))

    suit = "clothes/male_casualsuit06/male_casualsuit06.mhclo"
    top = lambda verts, o: [i for i, f in enumerate(o.face_uv) if o.uv[list(f)][:, 1].mean() > .58]

    hem_z = knee + .135
    bareskin = v[np.arange(len(v))], everything

    def shorts(part):
        z = part.v[:, 2]
        crotch = p["Hips"][2] - .085
        # Level the cut edge and widen the legs into a straight cut. Then the cloth hangs as it likes.
        part.v[:, 2] = np.where(z < hem_z + .035, hem_z + (z - hem_z) * .25, z)
        low = np.array([x for loop in rims(part.faces) if part.v[loop][:, 2].mean() < crotch for x in loop])
        part.v[low, 2] = hem_z
        side = np.where(part.v[:, 0] < 0, 0, 1)
        axis, foot = np.array([p["Thigh0"], p["Thigh1"]])[side], np.array([p["Leg0"], p["Leg1"]])[side]
        t = ((part.v[:, 2] - axis[:, 2]) / (foot[:, 2] - axis[:, 2]))[:, None]
        out = (part.v - axis - (foot - axis) * t) * (1, 1, 0)
        r = np.linalg.norm(out, axis=1, keepdims=True)
        part.v = part.v + out / np.maximum(r, 1e-6) * ramp(crotch + .10, hem_z + .03, part.v[:, 2])[:, None] * .026
        part.v = smooth(part.v, part.faces, 3, ramp(crotch + .12, crotch - .05, part.v[:, 2]) * .8)
        part.v = part.v + normals(part.v, part.faces) * .005
        part.v[low, 2] = hem_z
        n = normals(part.v, part.faces)
        part.sheet = [[kit.leg(x[0] * unit, (x[2] - hem_z) * unit + kit.HEM, n[list(f)][:, 1].mean() <= 0) for x in part.v[list(f)]] for f in part.faces]
        # Hanging cloth follows the hip more than the knee.
        for j in (0, 1):
            a, b = rig.BONES.index(f"Leg{j}"), rig.BONES.index(f"Quad{j}")
            part.w[:, b] += part.w[:, a]
            part.w[:, a] = 0
        if fine:
            compact(part)
            for _ in range(2):
                refine(part, .027)
            hang(part, bareskin, part.v[:, 2] > part.v[:, 2].max() - .04)
        for loop in rims(part.faces):
            q = part.v[loop]
            if q[:, 2].mean() < crotch:
                away = (q.mean(0) - q) * (1, 1, 0)
                hem(part, loop, away / np.linalg.norm(away, axis=1, keepdims=True), np.array([0, 0, 1.]))
    below = asset("Shorts", suit, lambda verts, o: [i for i, f in enumerate(o.faces) if o.uv[list(o.face_uv[i])][:, 1].mean() < .58
                                                    and verts[list(f)][:, 2].max() > hem_z - .01], shorts)
    trunk = np.where((column(*[b for b in rig.BONES if b.startswith(("Arm", "Biceps", "Fore", "Twist", "Hand", "Finger", "Bend"))]) < .3) & np.isin(np.arange(len(v)), np.unique(np.concatenate(everything)))
                     & (v[:, 2] > knee) & (v[:, 2] < p["Neck"][2]))[0]
    under = np.concatenate((v[trunk], below.v)), np.concatenate((w[trunk], below.w))
    collar = []
    asset("Shirt", suit, top, lambda part: collar.append(shirt(part, p, under, (v[skin], outward[skin]), unit, keeper)))
    # Skin just under the collar gives way and ends a little further down, so that it does not come through when the shoulders rise.
    ring, up = collar[0]
    bared, out, below = parts[0], normals(parts[0].v, parts[0].faces), np.zeros(len(parts[0].v))
    for i in np.where((bared.v[:, 2] > p["Chest"][2]) & (np.abs(bared.v[:, 0]) < .16))[0]:
        near = np.argmin(((ring - bared.v[i]) ** 2).sum(1))
        away, aside = bared.v[i] - ring[near], ring[near] - ring.mean(0)
        aside = aside - aside @ up * up
        below[i] = away @ up
        # On the shoulder the collar covers what lies outside it as well.
        if below[i] < .010:
            below[i] = min(below[i], -2 * (away @ aside) / np.linalg.norm(aside))
        bared.v[i] -= out[i] * .008 * ramp(.002, -.010, below[i])
    shown = [i for i, f in enumerate(bared.faces) if below[list(f)].max() > -.016]
    bared.faces, bared.uv, bared.sheet = ([x[i] for i in shown] for x in (bared.faces, bared.uv, bared.sheet))
    compact(bared)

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
    socks = compact(Part("Socks", sock, faces, uv, list(uv), w.copy()))
    # They hold on to the shin alone, so that no corner of the rim goes with a bending thigh.
    for j in (0, 1):
        shin, *above = [rig.BONES.index(f"{n}{j}") for n in ("Leg", "Quad", "Thigh")]
        socks.w[:, shin] += socks.w[:, above].sum(1)
        socks.w[:, above] = 0
    for loop in rims(socks.faces):
        q = socks.v[loop]
        if q[:, 2].mean() > knee - .16:
            away = (q.mean(0) - q) * (1, 1, 0)
            hem(socks, loop, away / np.linalg.norm(away, axis=1, keepdims=True) * 1.2, np.array([0, 0, -1.]))
    parts.append(socks)

    def boots(part):
        # A lower, flatter plate than the trainer it is cut from.
        z = part.v[:, 2]
        floor = z.min()
        part.v[:, 2] = np.where(z < floor + .035, floor + STUD + (z - floor) * (1 - STUD / .035), z)
        studs(part, p, floor)
    asset("Boots", "clothes/shoes05/shoes05.mhclo", lambda verts, o: [i for i, f in enumerate(o.face_uv) if not (np.array([o.uv[k] for k in f]).mean(0)[0] > .77
                                                                     and np.array([o.uv[k] for k in f]).mean(0)[1] < .16)], boots)
    if fine:
        for q in parts:
            longest, rounds = FINE.get(q.slot, (0, 0))
            for _ in range(rounds):
                refine(q, longest)
    floor = min(q.v[:, 2].min() for q in parts)
    for q in parts:
        q.v = q.v - (0, 0, floor)
    return parts, {k: x - (0, 0, floor) for k, x in p.items()}


def shirt(part, p, under, skin, unit, keeper):
    """Turns the jumper into a football shirt: it hangs straight from the chest and over the shorts, with a collar and turned hems. Returns
    the edge of the collar and the way it stands up."""
    v, n = part.v, normals(part.v, part.faces)
    arms = [np.zeros(len(v), bool), np.zeros(len(v), bool)]
    kind = []
    for f, uv in zip(part.faces, part.uv):
        sleeve = np.mean(uv, 0)[0] > .69
        j = 0 if v[list(f)][:, 0].mean() < 0 else 1
        kind.append(2 + j if sleeve else 0 if np.mean(uv, 0)[0] < .38 else 1)
        if sleeve:
            arms[j][list(f)] = True
    edge = v[np.unique(np.concatenate(part.faces)), 2].min()
    v = v + n * .004
    for j in (0, 1):
        # Sleeves reach almost to the elbow and stand off the arm.
        a, b = p[f"Arm{j}"], p[f"Fore{j}"]
        way = (b - a) / np.linalg.norm(b - a)
        along = (v - a) @ way
        out = v - a - along[:, None] * way
        t = ramp(.35, 1, along / along[arms[j]].max()) * arms[j]
        v = v + t[:, None] * (way * .034 + out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-6) * (.003 if keeper else .006))
    # Over the shoulders the cloth lies close: 7 mm off the skin and no more, 14 mm where the sleeve ends.
    top, room = ramp(p["Arm0"][2] - .12, p["Arm0"][2] - .05, v[:, 2]), np.full(len(v), .007)
    for j in (0, 1):
        a, b = p[f"Arm{j}"], p[f"Fore{j}"]
        down = ((v - a) @ (b - a)) / ((b - a) @ (b - a))
        top, room = np.where(arms[j], 1, top), np.where(arms[j], .007 + .007 * ramp(.2, .7, down), room)
    for _ in range(2):
        for i in np.where(top > 0)[0]:
            d = ((skin[0] - v[i]) ** 2).sum(1)
            near = np.argpartition(d, 4)[:4]
            away = skin[1][near].mean(0)
            away /= np.linalg.norm(away)
            v[i] -= away * max(((v[i] - skin[0][near]) @ away).mean() - room[i], 0) * top[i] * .8
    v = smooth(v, part.faces, 2, top * .5)
    # Below the armpits the cloth falls from the widest place above it and lies over the shorts.
    start, bottom = p["Chest"][2] - .02, p["Hips"][2] - .115
    middle = (v[(v[:, 2] < start) & (v[:, 2] > start - .1)][:, 1].min() + v[(v[:, 2] < start) & (v[:, 2] > start - .1)][:, 1].max()) / 2
    heights, angles = np.arange(start + .02, bottom - .021, -.01), np.arange(73) * np.pi / 36 - np.pi
    r = girth(under[0], heights, middle, angles)
    for k in range(len(r)):
        r[k] += .010 + .012 * k / len(r)
        if k:
            r[k] = np.maximum(r[k], r[k - 1] - .0003)
    for _ in range(3):
        r[1:-1] = (r[:-2] + 2 * r[1:-1] + r[2:]) / 4
    body = ~(arms[0] | arms[1])
    z = np.where(v[:, 2] < start, start - (start - v[:, 2]) * (start - bottom) / (start - edge), v[:, 2])
    angle = np.arctan2(v[:, 0], v[:, 1] - middle)
    row, turn = np.clip((heights[0] - z) / .01, 0, len(r) - 1.001), (angle + np.pi) / (np.pi / 36)
    i, k = row.astype(int), np.clip(turn.astype(int), 0, 71)
    fr, fk = row - i, turn - k
    reach = (r[i, k] * (1 - fk) + r[i, k + 1] * fk) * (1 - fr) + (r[i + 1, k] * (1 - fk) + r[i + 1, k + 1] * fk) * fr
    hang = np.stack((np.sin(angle) * reach, middle + np.cos(angle) * reach, z), 1)
    share = (ramp(start, start - .10, z) * body)[:, None]
    v = np.where(share > 0, v * (1 - share) + hang * share, v)
    v[:, 2] = np.where(body, z, v[:, 2])
    low = ramp(start, start - .10, v[:, 2]) * body
    v = smooth(v, part.faces, 4, low * .7)
    rim = np.array([x for loop in rims(part.faces) if v[loop][:, 2].mean() < start - .2 for x in loop])
    # The back is cut a little longer than the front.
    v[rim, 2] = bottom - .014 * ramp(.2, -.6, np.cos(np.arctan2(v[rim, 0], v[rim, 1] - middle)))
    part.v = v
    # The tail follows whatever it lies on: the hips and, at the front, the thighs.
    share = (ramp(p["Hips"][2] + .16, p["Hips"][2] + .02, v[:, 2]) * body)[:, None]
    tail = np.where(share[:, 0] > 0)[0]
    part.w[tail] = part.w[tail] * (1 - share[tail]) + nearest(v[tail], *under) * share[tail]
    part.w = smooth(part.w, part.faces, 6, share[:, 0])
    part.sheet = []
    for f, piece in zip(part.faces, kind):
        q = v[list(f)]
        if piece < 2:
            part.sheet.append([kit.torso(x[0] * unit, float(beyond(kit.FLOOR - .014, x[2] * unit, .013)), piece == 1) for x in q])
        else:
            part.sheet.append(around(q, p, piece - 2))
    for loop in rims(part.faces):
        q = v[loop]
        centre = q.mean(0)
        if centre[2] > p["Neck"][2] - .08 and abs(centre[0]) < .05:
            for _ in range(2):
                q = (np.roll(q, 1, 0) + 4 * q + np.roll(q, -1, 0)) / 6
            part.v[loop] = q
            up = p["Head"] - p["Neck"]
            up = up / np.linalg.norm(up)
            out = q - centre
            out = out - (out @ up)[:, None] * up
            out /= np.linalg.norm(out, axis=1, keepdims=True)
            collar = q.copy(), up
            rings = [q + out * a + up * b for a, b in ((.0030, .001), (.0032, .006), (.0005, .015), (-.0025, .0185), (-.0060, .017), (-.0075, .006))]
            border(part, loop, rings, lambda k, i: (i / len(loop), kit.COLLAR + .003 + .028 * k / 6))
        elif abs(centre[0]) > .15:
            j = 0 if centre[0] < 0 else 1
            way = p[f"Fore{j}"] - p[f"Arm{j}"]
            way = way / np.linalg.norm(way)
            out = centre - q
            out = out - (out @ way)[:, None] * way
            hem(part, loop, out / np.linalg.norm(out, axis=1, keepdims=True), -way)
        else:
            out = (centre - q) * (1, 1, 0)
            hem(part, loop, out / np.linalg.norm(out, axis=1, keepdims=True), np.array([0, 0, 1.]))
    return collar


def around(q, p, j, long=False):
    """Sheet places of a sleeve's corners: around the arm, then along it. The shader takes whatever lies above the shoulder line for the tail of the
    shirt, so the round of the shoulder stays below it."""
    a, b, c = p[f"Arm{j}"], p[f"Fore{j}"], p[f"Hand{j}"]
    length = np.linalg.norm(b - a)
    along = (b - a) / length
    run = (q - a) @ along
    if long:
        # Beyond the elbow it goes on along the forearm.
        lower = (c - b) / np.linalg.norm(c - b)
        past = (q - b) @ lower
        run = np.where(past > 0, length + past, np.minimum(run, length))
        if past.mean() > 0:
            a, along = b, lower
    side = np.cross(along, (0, 1., 0))
    side = side / np.linalg.norm(side)
    front = np.cross(side, along)
    angle = np.array([np.arctan2((x - a) @ front, (x - a) @ side * (1 if j else -1)) for x in q])
    angle = np.where(angle - angle[0] > np.pi, angle - 2 * np.pi, np.where(angle - angle[0] < -np.pi, angle + 2 * np.pi, angle))
    return [kit.sleeve(j, t, r, long) for t, r in zip(angle, beyond(0, run, .025).tolist())]


def long_sleeves(base, v, w, p, outward, keep):
    """The tight layer that a goalkeeper wears under the shirt, from inside the sleeves to the wrist."""
    faces, _ = pick(base.faces, base.face_uv, base.uv, keep)
    used = np.unique(np.concatenate(faces))
    v, move = v.copy(), np.zeros(len(v))
    j = np.where(v[:, 0] < 0, 0, 1)
    a, b, c = (np.array([p[n + "0"], p[n + "1"]])[j] for n in ("Arm", "Fore", "Hand"))
    along = ((v - b) * (c - b)).sum(1) / np.linalg.norm(c - b, axis=1) ** 2
    move[used] = 1
    # Close to the arm, with a few soft rolls about the elbow.
    roll = np.sin(along * 30 + np.arctan2(v[:, 1] - b[:, 1], v[:, 2] - b[:, 2]) * 1.5) * .0012 * ramp(-.3, 0, along) * ramp(1, .8, along)
    v = smooth(v, faces, 4, move) + outward * (.0052 + roll)[:, None]
    part = Part("Shirt", v, faces, [], [], w)
    for f in faces:
        q = v[list(f)]
        side = 0 if q[:, 0].mean() < 0 else 1
        part.sheet.append(around(q, p, side, True))
        # The folds of the shirt's front serve the sleeves too.
        part.uv.append([(.10 + .18 * abs(((x - .25 - .5 * side) / .062 / np.pi + 1) % 2 - 1), .64 + .60 * y) for x, y in part.sheet[-1]])
    return part


def glove(part, p, outward):
    """A padded glove with a strap. The sheet holds the distance from the wrist and how much a point faces out from the back of the hand."""
    v = smooth(part.v, part.faces, 3, np.ones(len(part.v)))
    place = np.zeros((len(v), 2))
    for j in (0, 1):
        mine = (v[:, 0] < 0) == (j == 0)
        way = p[f"Finger{j}2"] - p[f"Hand{j}"]
        way = way / np.linalg.norm(way)
        back = np.cross(way, p[f"Finger{j}1"] - p[f"Finger{j}4"])
        back = back / np.linalg.norm(back)
        back = back * np.sign(back[0] * (-1 if j == 0 else 1))
        along = (v - p[f"Hand{j}"]) @ way
        thick = .0075 + .0045 * ramp(.02, -.02, along) + .0025 * ramp(.03, .07, along) * ramp(.11, .08, along)
        v = np.where(mine[:, None], v + outward * thick[:, None], v)
        place = np.where(mine[:, None], np.stack((along / .25 + .25, (outward @ back) * .5 + .5), 1), place)
    part.v = v
    part.sheet = [[tuple(place[i]) for i in f] for f in part.faces]


def eyes(centres, radius):
    """The front of both eyeballs. The unwrap holds angles from straight ahead, to the right and up, so that the shader can turn the iris."""
    around, rings = 20, np.array([.14, .27, .36, .44, .60, .85, 1.15])
    turn = np.arange(around) * 2 * np.pi / around
    v, faces, uv = [], [], []
    for centre in centres:
        start = len(v)
        angles = [(0, 0)] + [(r * np.cos(a), r * np.sin(a)) for r in rings for a in turn]
        for a, b in angles:
            r = np.hypot(a, b)
            side = np.sin(r) / r if r else 1
            v.append(centre + np.array([a * side, np.cos(r), b * side]) * radius)
        at = lambda k, i: start + 1 + (k - 1) * around + i % around
        for i in range(around):
            faces.append((start, at(1, i + 1), at(1, i)))
            faces += [(at(k, i), at(k, i + 1), at(k + 1, i + 1), at(k + 1, i)) for k in range(1, len(rings))]
        uv += angles
    w = np.zeros((len(v), len(rig.BONES)))
    w[:, rig.BONES.index("Head")] = 1
    corners = [[(uv[i][0] / 4 + .5, uv[i][1] / 4 + .5) for i in f] for f in faces]
    return Part("Eye", np.array(v), faces, corners, corners, w)


def brow(part):
    """Clear of the skin, which would otherwise hide the upper half of the strip."""
    n = normals(part.v, part.faces)
    part.v = part.v + n * np.sign(n[:, 1:2]) * .0013


def lash(part):
    """Eyelashes share the eyebrows' material. The shader finds their picture by a U above 2."""
    part.uv = part.sheet = [[(a + 2, b) for a, b in f] for f in part.uv]


def strands(base, v, w, outward, body, style, p):
    """Hair as layers over the scalp. The shader leaves of each layer only what the strands reach.

    The unwrap spreads the scalp around the crown, half a metre wide. The sheet is the skin's unwrap, so that the painted
    hairline fits. The colour holds the layer, 0 to 1, and the length there as a share of five centimetres."""
    from PIL import Image, ImageFilter
    mask = Image.open(ROOT / "godot" / "textures" / "skin_masks.png").getchannel("R")
    size = mask.size[0]
    mask = np.asarray(mask.filter(ImageFilter.GaussianBlur(size / 300)), float) / 255
    cover = {}
    keep = []
    for i in body:
        at = [mask[min(int((1 - b) * size), size - 1), min(int(a * size), size - 1)] for a, b in (base.uv[k] for k in base.face_uv[i])]
        if max(at) > .06:
            keep.append(i)
            for vertex, value in zip(base.faces[i], at):
                cover[vertex] = max(value, cover.get(vertex, 0))
    faces, uv = pick(base.faces, base.face_uv, base.uv, keep)
    used = np.array(sorted(cover))
    index = {x: i for i, x in enumerate(used)}
    faces = [tuple(index[i] for i in f) for f in faces]
    at, n, dense = v[used], outward[used], np.array([cover[i] for i in used])
    crown, eyes = at[:, 2].max(), p["Head"][2] + .055
    length_of, comb, lie = HAIR[style]
    h = (at[:, 2] - eyes) / (crown - eyes)
    front = ramp(at[:, 1].min(), at[:, 1].max(), at[:, 1])
    # Short at the hairline, so that it does not stand out like the edge of a cap.
    length = length_of(h, front) * (.45 + .55 * ramp(.10, .85, dense))
    length = smooth(length[:, None], faces, 2, np.ones(len(at)))[:, 0]
    way = np.array(comb, float)
    way = way - n * (n @ way)[:, None]
    layers = int(np.clip(np.ceil(length.max() / .0021), 4, 16))
    # Straight lines from the crown keep their length on the flat, as on a map around the pole.
    centre = np.array([0, (at[:, 1].min() + at[:, 1].max()) / 2, crown - .10])
    ball = at - centre
    radius = np.linalg.norm(ball, axis=1)
    arc = np.arccos(np.clip(ball[:, 2] / radius, -1, 1)) * radius.mean()
    bearing = np.arctan2(ball[:, 0], ball[:, 1])
    flat = np.stack((arc * np.sin(bearing), arc * np.cos(bearing)), 1) / .5 + .5
    vs, fs, shade = [], [], []
    for k in range(layers):
        t = (k + 1) / layers
        bend = lie * t ** 1.4
        vs.append(at + n * t * (1 - .45 * bend) * length[:, None] + way * (bend * t * length)[:, None] + n * .0008)
        fs += [tuple(i + k * len(at) for i in f) for f in faces]
        shade.append(np.stack((np.full(len(at), t), length / .05, np.ones(len(at))), 1))
    return Part("Hair", np.concatenate(vs), fs, [[tuple(flat[i]) for i in f] for f in faces] * layers, uv * layers, np.tile(w[used], (layers, 1)), np.concatenate(shade))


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


def crease(mesh, slot, height):
    """The turned edges of the socks and the collar are sharp. Loose cloth must not be: cloth.gdshader moves it along its normals, and two of them
    in one place would tear it open there. height is that of each face on the kit sheet."""
    kit_faces = (slot == SLOTS.index("Socks")) | (slot == SLOTS.index("Shirt")) & (height > kit.COLLAR)
    n = np.empty(len(mesh.polygons) * 3, np.float32)
    mesh.polygons.foreach_get("normal", n)
    n, seen = n.reshape(-1, 3), {}
    sharp = np.zeros(len(mesh.edges), bool)
    for face in np.where(kit_faces)[0]:
        for e in mesh.polygons[face].loop_indices:
            e = mesh.loops[e].edge_index
            if e in seen:
                sharp[e] = n[seen[e]] @ n[face] < .5
            seen[e] = face
    mesh.attributes.new("sharp_edge", "BOOLEAN", "EDGE").data.foreach_set("value", sharp)


def assemble(number):
    """One mesh object with a material slot per piece, skinned to a new armature. Returns (mesh, armature, joints)."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = 30
    parts, p = build(number)
    v = np.concatenate([q.v for q in parts])
    shade = np.concatenate([np.ones((len(q.v), 3)) if q.shade is None else q.shade for q in parts])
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
    mesh.color_attributes.new("Shade", "FLOAT_COLOR", "POINT").data.foreach_set("color", np.c_[shade, np.ones(len(shade))].astype(np.float32).ravel())
    for name in SLOTS:
        mesh.materials.append(bpy.data.materials.new("Glove" if name == "Hand" and FACES[number].get("keeper") else name))
    mesh.polygons.foreach_set("material_index", slot)
    mesh.shade_smooth()
    crease(mesh, np.array(slot), np.array([np.mean([c[1] for c in f]) for q in parts for f in q.sheet]))
    obj = bpy.data.objects.new("Footballer", mesh)
    scene.collection.objects.link(obj)
    obj.shape_key_add(name="Basis", from_mix=False)
    for name in EXPRESSIONS:
        key = obj.shape_key_add(name=name, from_mix=False)
        key.data.foreach_set("co", (v + np.concatenate([q.moves.get(name, np.zeros_like(q.v)) for q in parts])).ravel())
        key.value = 0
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
                              export_materials="EXPORT", export_image_format="NONE", export_tangents=False, export_vertex_color="ACTIVE", export_influence_nb=4,
                              export_def_bones=False, export_morph=True, export_morph_normal=True, export_try_sparse_sk=True, export_rest_position_armature=True)
    print(name, len(obj.data.vertices), "vertices", len(obj.data.polygons), "faces", flush=True)


if __name__ == "__main__":
    chosen = [int(a) for a in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else []
    for number in chosen or range(len(FACES)):
        export(number)
