"""Builds the skinned bodies: anatomy, kit and boots on the 51-bone rig of rig.py. Their heads come from heads.py.

    python footballer.py            all bodies
    python footballer.py -- 0 4     chosen ones
Run sources.py and textures.py first. Each body is written to godot/models/BodyN.glb.
"""
import sys
from functools import cache
from pathlib import Path
from types import SimpleNamespace
import numpy as np
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import human, kit, rig
from mesh import PLAIN, Part, beyond, border, compact, cut, hem, nearest, normals, pick, ramp, refine, rims, smooth

ROOT = Path(__file__).resolve().parents[2]
SLOTS = ["Skin", "Hand", "Shirt", "Shorts", "Socks", "Boots"]
SOLE = .021           # the trainers' soles reach this far below the bare foot
STUD = .009

# Stature in metres, build (muscle, weight, height, proportions) and where his people come from, which changes the build a little. The first is the one
# the motion clips are made on, and his neck is everybody's, so that every head fits every body. 4 and 9 are goalkeepers: long sleeves and gloves.
BODIES = [
    dict(tall=1.80, build=(.74, .40, .52, .55), background=dict(white=1)),
    dict(tall=1.84, build=(.80, .36, .58, .55), background=dict(african=1)),
    dict(tall=1.73, build=(.62, .36, .40, .55), background=dict(asian=1)),
    dict(tall=1.86, build=(.92, .50, .64, .55), background=dict(white=1)),
    dict(tall=1.855, build=(.76, .40, .72, .55), background=dict(white=1), keeper=True),
    dict(tall=1.78, build=(.66, .30, .50, .55), background=dict(african=.6, white=.4)),
    dict(tall=1.76, build=(.78, .42, .46, .55), background=dict(white=1)),
    dict(tall=1.83, build=(.94, .50, .56, .55), background=dict(african=.9, white=.1)),
    dict(tall=1.86, build=(.62, .30, .60, .55), background=dict(white=1)),
    dict(tall=1.86, build=(.82, .41, .66, .55), background=dict(african=.9, white=.1), keeper=True),
]
ATHLETE = {"legs/*-upperleg-muscle-incr": .6, "legs/*-lowerleg-muscle-incr": .55, "arms/*-upperarm-shoulder-muscle-incr": .3, "arms/*-lowerarm-muscle-incr": .3,
           "stomach/stomach-tone-incr": .5, "neck/neck-scale-horiz-incr": .1, "neck/neck-scale-vert-incr": .4}
# Distance between the shoulder joints as a share of the height. With the muscle around them it makes a man 27 % as wide as
# he is tall: soldiers measure 29 % (ANSUR II), and footballers are leaner. MakeHuman's athletes come out at 31 to 33 %.
SHOULDERS = .207
NARROW = {"torso/measure-shoulder-dist-decr": 1, "torso/torso-scale-horiz-decr": .4}


def targets(spec):
    """MakeHuman's shapes for the body of a man, with shoulders as wide as they should be."""
    muscle, weight, height, ideal = spec["build"]
    race = {"caucasian" if k == "white" else k: share for k, share in spec["background"].items()}
    out = human.macro(muscle, weight, height, ideal, race)
    for name, value in ATHLETE.items():
        for s in ("l", "r") if "*" in name else ("",):
            out[name.replace("*", s)] = value

    def breadth(narrow):
        raw = human.morph({**out, **{k: x * narrow for k, x in NARROW.items()}})
        p, stand = rig.joints(raw, 0), human.axes(raw[human.group_vertices("body")])[:, 2]
        return abs(p["Arm0"][0] - p["Arm1"][0]) / np.ptp(stand)
    wide, slim = breadth(0), breadth(1)
    share = np.clip((wide - SHOULDERS) / (wide - slim), 0, 1.5)
    return out | {k: x * share for k, x in NARROW.items()}


def figure(spec):
    """The vertices of a body in the space of the base mesh, as tall as it should be."""
    raw = human.morph(targets(spec))
    return raw * spec["tall"] / np.ptp(human.axes(raw[human.group_vertices("body")])[:, 2])


@cache
def stand(number):
    """The skin of a body on its feet, and its joints."""
    raw = figure(BODIES[number])
    lift = -human.axes(human.joint(raw, "ground"))[2] + SOLE - .004
    v, p = human.axes(raw) + (0, 0, lift), rig.joints(raw, lift)
    if number:
        # The neck and what sits on it are those of the first body.
        first, joints = stand(0)[2:]
        move = p["Neck"] - joints["Neck"]
        share = ramp(joints["Neck"][2] - .075, joints["Neck"][2] - .035, first[:, 2]) * (np.abs(first[:, 0]) < .12)
        v = v + (first + move - v) * share[:, None]
        p.update({b: joints[b] + move for b in ("Head", "Jaw", "HeadTop")})
    return raw, lift, v, p


def drapes(angles, count, seed):
    """The soft folds in which wide cloth falls: so many of them around, no two alike, from -1 to 1."""
    dice = np.random.default_rng(seed)
    shift = dice.uniform(0, 2 * np.pi, 3)
    return .55 * np.sin(count * angles + shift[0]) + .3 * np.sin((count - 2) * angles + shift[1]) + .15 * np.sin((2 * count - 1) * angles + shift[2])


def table(r, row, angle):
    """What girth found, between its heights and angles."""
    row, turn = np.clip(row, 0, len(r) - 1.001), (angle + np.pi) / (np.pi / 36)
    i, k = row.astype(int), np.clip(turn.astype(int), 0, 71)
    fr, fk = row - i, turn - k
    return (r[i, k] * (1 - fk) + r[i, k + 1] * fk) * (1 - fr) + (r[i + 1, k] * (1 - fk) + r[i + 1, k + 1] * fk) * fr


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


def build(number, fine=True):
    """Everything about one body: its parts, its joints, the edge of its collar with the way it stands up, and the bare skin under it all."""
    spec = BODIES[number]
    keeper = spec.get("keeper", False)
    base = human.base()
    raw, lift, v, p = stand(number)
    p, w = dict(p), rig.weights()
    place = lambda x: human.axes(x) + (0, 0, lift)
    column = lambda *names: w[:, [rig.BONES.index(n) for n in names]].sum(1)
    knee = (p["Leg0"][2] + p["Leg1"][2]) / 2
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
    chosen = lambda mask: [body[i] for i in np.where(mask)[0]]
    below_cuff = np.array([(centre - p[f"Arm{j}"]) @ (p[f"Fore{j}"] - p[f"Arm{j}"]) / ((p[f"Fore{j}"] - p[f"Arm{j}"]) ** 2).sum() for j in (0, 1)])
    below_cuff = np.where(arm, np.where(centre[:, 0] < 0, below_cuff[0], below_cuff[1]), 0)        # 0 at the shoulder, 1 at the elbow
    everything = [base.faces[i] for i in body]
    outward = normals(v, everything)
    own = human.group_vertices("body")
    bare = (arm & (hand < .5) & ~leg & ~np.full(len(arm), keeper)) | leg
    for slot, mask in (("Skin", bare), ("Hand", (hand >= .5) | (arm & keeper & (reach > -.05)))):
        faces, uv = pick(base.faces, base.face_uv, base.uv, chosen(mask))
        part = Part(slot, v.copy(), faces, uv, uv, w)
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
        part = Part(slot, verts, faces, uv, uv, weight)
        if shape:
            shape(part)
        parts.append(compact(part))
        return part

    suit = "clothes/male_casualsuit06/male_casualsuit06.mhclo"
    top = lambda verts, o: [i for i, f in enumerate(o.face_uv) if o.uv[list(f)][:, 1].mean() > .58]

    # Shorts end just above the kneecap.
    hem_z = knee + .050

    def shorts(part):
        crotch = p["Hips"][2] - .085
        part.v = part.v + normals(part.v, part.faces) * .008
        cut(part, hem_z)
        if fine:
            refine(part, .022)
        low = np.array([x for loop in rims(part.faces) if part.v[loop][:, 2].mean() < crotch for x in loop])
        # Each leg is a straight cut that widens towards the hem and touches the thigh nowhere below the seat.
        side = np.where(part.v[:, 0] < 0, 0, 1)
        heights, angles = np.arange(crotch + .03, hem_z - .009, -.01), np.arange(73) * np.pi / 36 - np.pi
        # The skin alone, without the shapes around it that only help to fit clothes, and with points along its edges as its rows lie far apart.
        edges = np.unique([sorted((f[i - 1], f[i])) for f in everything for i in range(len(f))], axis=0)
        along = lambda values: np.concatenate([values[edges[:, 0]] * (1 - t) + values[edges[:, 1]] * t for t in (0, .25, .5, .75, 1)])
        for j in (0, 1):
            top, foot = p[f"Thigh{j}"], p[f"Leg{j}"]
            axis = lambda z: top[:2] + (foot - top)[:2] * ((z - top[2]) / (foot[2] - top[2]))[:, None]
            thigh = along(v)[along(column(f"Thigh{j}", f"Quad{j}", f"Leg{j}")) > .5]
            thigh = np.c_[thigh[:, :2] - axis(thigh[:, 2]), thigh[:, 2]]
            close = girth(thigh, heights, 0, angles)
            r, inward = close.copy(), np.sin(angles) * (1 if j == 0 else -1)
            for k in range(len(r)):
                r[k] += .008 + .008 * k / len(r)
                if k:
                    r[k] = np.maximum(r[k], r[k - 1] + .0003)
            r = r + drapes(angles, 5, number * 2 + j) * .006 * np.linspace(0, 1, len(r))[:, None]
            # The two legs do not run into each other: a gap opens between them from the seat down.
            room = (np.abs(axis(heights)[:, 0]) - .004 - .16 * (heights[0] - heights))[:, None] / np.maximum(inward, 1e-3)
            room = np.maximum(room, close + .003)
            r = np.minimum(r, np.where(inward > .05, room, 9))
            own = side == j
            out = part.v[own, :2] - axis(part.v[own, 2])
            angle = np.arctan2(out[:, 0], out[:, 1])
            place = axis(part.v[own, 2]) + np.stack((np.sin(angle), np.cos(angle)), 1) * table(r, (heights[0] - part.v[own, 2]) / .01, angle)[:, None]
            share = ramp(crotch + .020, crotch - .045, part.v[own, 2])[:, None]
            part.v[own, :2] = part.v[own, :2] * (1 - share) + place * share
        part.v = smooth(part.v, part.faces, 3, ramp(crotch + .12, crotch + .02, part.v[:, 2]) * ramp(crotch - .10, crotch - .03, part.v[:, 2]) * .8)
        part.v[low, 2] = hem_z
        n = normals(part.v, part.faces)
        part.sheet = [[kit.leg(x[0] * unit, (x[2] - hem_z) * unit + kit.HEM, n[list(f)][:, 1].mean() <= 0) for x in part.v[list(f)]] for f in part.faces]
        # Hanging cloth follows the hip more than the knee.
        for j in (0, 1):
            a, b = rig.BONES.index(f"Leg{j}"), rig.BONES.index(f"Quad{j}")
            part.w[:, b] += part.w[:, a]
            part.w[:, a] = 0
        part.w = smooth(part.w, part.faces, 16, ramp(crotch - .06, crotch + .03, part.v[:, 2]))
        for loop in rims(part.faces):
            q = part.v[loop]
            if q[:, 2].mean() < crotch:
                away = (q.mean(0) - q) * (1, 1, 0)
                hem(part, loop, away / np.linalg.norm(away, axis=1, keepdims=True), np.array([0, 0, 1.]))
    below = asset("Shorts", suit, lambda verts, o: [i for i, f in enumerate(o.faces) if o.uv[list(o.face_uv[i])][:, 1].mean() < .58
                                                    and verts[list(f)][:, 2].max() > hem_z - .03], shorts)
    trunk = np.where((column(*[b for b in rig.BONES if b.startswith(("Arm", "Biceps", "Fore", "Twist", "Hand", "Finger", "Bend"))]) < .3) & np.isin(np.arange(len(v)), np.unique(np.concatenate(everything)))
                     & (v[:, 2] > knee) & (v[:, 2] < p["Neck"][2]))[0]
    under = np.concatenate((v[trunk], below.v)), np.concatenate((w[trunk], below.w))
    collar = []
    asset("Shirt", suit, top, lambda part: collar.append(shirt(part, p, under, (v[own], outward[own]), unit, keeper, number, fine)))
    # What the shirt covers is drawn in, or it comes through as soon as he leans forward.
    below.v = below.v - normals(below.v, below.faces) * (.020 * ramp(p["Hips"][2] - .175, p["Hips"][2] - .115, below.v[:, 2]))[:, None]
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
    sock = smooth(sock, faces, 2, np.where(np.isin(np.arange(len(sock)), rim), 0, .8)) + n * (.007 * guard + .005 * band)[:, None]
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
    # They hold on to the shin alone, so that no corner of the rim goes with a bending thigh, and so does the skin under them, or it would come through.
    for j in (0, 1):
        shin, *above = [rig.BONES.index(f"{n}{j}") for n in ("Leg", "Quad", "Thigh")]
        socks.w[:, shin] += socks.w[:, above].sum(1)
        socks.w[:, above] = 0
        for q in parts:
            if q.slot == "Skin":
                share = ramp(top_z + .035, top_z + .005, q.v[:, 2])
                q.w[:, shin] += q.w[:, above].sum(1) * share
                q.w[:, above] *= (1 - share)[:, None]
    if fine:
        for _ in range(2):
            refine(socks, .022)
    for loop in rims(socks.faces):
        q = socks.v[loop]
        if q[:, 2].mean() > knee - .16:
            # The elastic pulls the edge into an even, level ring.
            for _ in range(12):
                q = (np.roll(q, 1, 0) + 2 * q + np.roll(q, -1, 0)) / 4
            q[:, 2] = top_z
            socks.v[:, 2] = np.minimum(socks.v[:, 2], top_z - .003)
            socks.v[loop] = q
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
    floor = min(q.v[:, 2].min() for q in parts)
    down = np.array([0, 0, floor])
    for q in parts:
        q.v = q.v - down
    ring, up = collar[0]
    return SimpleNamespace(parts=parts, p={k: x - down for k, x in p.items()}, collar=(ring - down, up), skin=(v - down, everything, w))


def facing(q, skin):
    """Which way the skin nearest to each point faces."""
    away = skin[1][np.argsort(((skin[0][None] - q[:, None]) ** 2).sum(2), axis=1)[:, :4]].mean(1)
    return away / np.linalg.norm(away, axis=1, keepdims=True)


def neckline(part, loop, p, skin, under):
    """Cuts a round neck: at the front down to the hollow between the collarbones, at the sides and behind where the neck begins. The cloth round it
    moves along and lies on the skin again. Returns where its points are now."""
    from scipy.interpolate import griddata
    v, axis = part.v, p["Neck"][1] + .010
    round_it = lambda x: np.degrees(np.arctan2(x[:, 0], x[:, 1] - axis))
    near = (np.abs(skin[0][:, 0]) < .16) & (np.abs(skin[0][:, 2] - p["Neck"][2] + .02) < .10)
    body = skin[0][near]
    turn, far = round_it(body), np.hypot(body[:, 0], body[:, 1] - axis)
    turns = np.r_[turn, turn - 360, turn + 360]
    # Degrees weigh as much as millimetres.
    known = np.c_[turns, np.tile(body[:, 2], 3) * 1000]
    at = round_it(v[loop])
    z = p["Neck"][2] + np.interp(np.abs(at), (0, 45, 90, 135, 180), (-.068, -.047, -.018, -.014, -.018))
    reach = griddata(known, np.tile(far, 3), np.c_[at, z * 1000])
    q = np.stack((np.sin(np.radians(at)) * reach, axis + np.cos(np.radians(at)) * reach, z), 1)
    for _ in range(3):
        q = (np.roll(q, 1, 0) + 2 * q + np.roll(q, -1, 0)) / 4
    move, span = q - v[loop], np.linalg.norm(v[:, None] - v[loop][None], axis=2)
    pull = ramp(.11, 0, span.min(1))
    v = v + move[span.argmin(1)] * pull[:, None]
    v[loop] = q
    held = ramp(.13, .08, np.linalg.norm(v[:, None] - q[None], axis=2).min(1))
    for i in np.where(held > 0)[0]:
        for _ in range(3):
            d = ((skin[0] - v[i]) ** 2).sum(1)
            four = np.argpartition(d, 4)[:4]
            away = skin[1][four].mean(0)
            away /= np.linalg.norm(away)
            v[i] += away * (.0065 - ((v[i] - skin[0][four]) @ away).mean()) * held[i]
    share = held[:, None]
    part.w = part.w * (1 - share) + nearest(v, *under) * share
    return v


def shirt(part, p, under, skin, unit, keeper, seed, fine):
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
        v = v + t[:, None] * (way * .058 + out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-6) * (.003 if keeper else .020))
    # Over the shoulders the cloth lies close: 7 mm off the skin and no more, two centimetres where the sleeve ends.
    top, room = ramp(p["Arm0"][2] - .12, p["Arm0"][2] - .05, v[:, 2]), np.full(len(v), .007)
    for j in (0, 1):
        a, b = p[f"Arm{j}"], p[f"Fore{j}"]
        down = ((v - a) @ (b - a)) / ((b - a) @ (b - a))
        top, room = np.where(arms[j], 1, top), np.where(arms[j], .007 + (.007 if keeper else .013) * ramp(.2, .7, down), room)
    for _ in range(2):
        for i in np.where(top > 0)[0]:
            d = ((skin[0] - v[i]) ** 2).sum(1)
            near = np.argpartition(d, 4)[:4]
            away = skin[1][near].mean(0)
            away /= np.linalg.norm(away)
            v[i] -= away * max(((v[i] - skin[0][near]) @ away).mean() - room[i], 0) * top[i] * .8
    v = smooth(v, part.faces, 2, top * .5)
    # Below the armpits the cloth falls from the widest place above it and lies over the shorts.
    start, bottom = p["Chest"][2] - .02, p["Hips"][2] - .140
    middle = (v[(v[:, 2] < start) & (v[:, 2] > start - .1)][:, 1].min() + v[(v[:, 2] < start) & (v[:, 2] > start - .1)][:, 1].max()) / 2
    heights, angles = np.arange(start + .02, bottom - .021, -.01), np.arange(73) * np.pi / 36 - np.pi
    r = girth(under[0], heights, middle, angles)
    for k in range(len(r)):
        r[k] += .009 + .007 * k / len(r)
        if k:
            r[k] = np.maximum(r[k], r[k - 1] - .0004)
    for _ in range(3):
        r[1:-1] = (r[:-2] + 2 * r[1:-1] + r[2:]) / 4
    r = r + drapes(angles, 8, seed) * .007 * ramp(.25, 1, np.arange(len(r)) / len(r))[:, None]
    body = ~(arms[0] | arms[1])
    z = np.where(v[:, 2] < start, start - (start - v[:, 2]) * (start - bottom) / (start - edge), v[:, 2])
    angle = np.arctan2(v[:, 0], v[:, 1] - middle)
    reach = table(r, (heights[0] - z) / .01, angle)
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
    # One thigh ahead of the other does not tear the hem into two halves.
    part.w = smooth(part.w, part.faces, 24, share[:, 0])
    # Thigh and Quad differ only in how they twist. As one bone they leave no more than four that pull at the tail, which is what the game can hold.
    for j in (0, 1):
        thigh, quad = (rig.BONES.index(f"{n}{j}") for n in ("Thigh", "Quad"))
        part.w[:, thigh] += part.w[:, quad]
        part.w[:, quad] = 0
    neck = next(loop for loop in rims(part.faces) if v[loop][:, 2].mean() > p["Neck"][2] - .08 and abs(v[loop][:, 0].mean()) < .05)
    v = part.v = neckline(part, neck, p, skin, under)
    part.sheet = []
    for f, piece in zip(part.faces, kind):
        q = v[list(f)]
        if piece < 2:
            part.sheet.append([kit.torso(x[0] * unit, float(beyond(kit.FLOOR - .014, x[2] * unit, .013)), piece == 1) for x in q])
        else:
            part.sheet.append(around(q, p, piece - 2))
    # Finer first and hems after: the round surface that refine lays its points on knows no turned edge.
    if fine:
        compact(part)
        refine(part, .022)
    for loop in rims(part.faces):
        q = part.v[loop]
        centre = q.mean(0)
        if centre[2] > p["Neck"][2] - .08 and abs(centre[0]) < .05:
            # It stands up along the neck.
            out = facing(q, skin)
            up = p["Head"] - p["Neck"]
            up = up - (out @ up)[:, None] * out
            up /= np.linalg.norm(up, axis=1, keepdims=True)
            collar = q.copy(), up
            rings = [q + out * a + up * b for a, b in ((.0016, .001), (.0018, .006), (.0008, .0130), (-.0010, .0155), (-.0032, .0143), (-.0044, .004))]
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


# How far the middle of an iris stands outwards of the line of sight, in radians: 4 to 5 degrees in people. Without it a man who looks straight ahead seems
# to squint.
KAPPA = .075


def eyes(balls, v, skin):
    """The part of both eyeballs between and just behind the lids. The unwrap holds angles from straight ahead, to the right and up, so that the shader can
    turn the iris. The sheet holds how far a place is above the lower lid and below the upper one, in radians as well, and the red of its colour how far
    along the slit it lies, from the inner corner to the outer: lashes throw a shadow, tears stand on the lower lid, and the inner corner is flesh."""
    from mathutils.bvhtree import BVHTree
    tree = BVHTree.FromPolygons(v.tolist(), skin)
    across = np.array([-.30, -.08, 0, .05, .10, .18, .28, .40, .52, .64, .76, .87, .95, 1, 1.08, 1.30])
    out, faces, uv, lids, shade, facing = [], [], [], [], [], []

    def towards(a, b):
        r = np.hypot(a, b)
        return np.array([a, 0, b]) * (np.sin(r) / r if r else 1) + np.array([0, np.cos(r), 0])
    for centre, radius in balls:
        turn, start, seen = np.sign(centre[0]), len(out), []
        for a in np.arange(-1.2, 1.21, .03):
            clear = []
            for b in np.arange(-.75, .76, .03):
                at = centre + towards(a * turn, b) * radius
                if np.hypot(a, b) < 1.35 and tree.ray_cast((at + (0, .0002, 0)).tolist(), (0, 1, 0), .06)[0] is None:
                    clear.append(b)
            if len(clear) > 1:
                seen.append((a, clear[0], clear[-1]))
        seen = np.array(seen)
        inner, outer = seen[0, 0] - .015, seen[-1, 0] + .015
        s = (seen[:, 0] - inner) / (outer - inner)
        low, up = (np.polyval(np.polyfit(s, seen[:, k], 4), np.clip(across, 0, 1)) for k in (1, 2))
        up = np.maximum(up, low + .02)
        for i, share in enumerate(across):
            a, tall = inner + share * (outer - inner), up[i] - low[i]
            for b in (low[i] - .35, low[i], low[i] + min(.05, .2 * tall), low[i] + .33 * tall, low[i] + .6 * tall, up[i] - min(.10, .25 * tall), up[i], up[i] + .40):
                n = towards(np.clip(a, -1.4, 1.4) * turn, b)
                out.append(centre + n * radius)
                facing.append(n)
                uv.append(((a - KAPPA) * turn / 4 + .5, b / 4 + .5))
                lids.append((b - low[i], up[i] - b))
                shade.append((np.clip(share, 0, 1), 1, 1))
        rows = 8
        for i in range(len(across) - 1):
            for k in range(rows - 1):
                f = [start + i * rows + k, start + (i + 1) * rows + k, start + (i + 1) * rows + k + 1, start + i * rows + k + 1]
                faces.append(tuple(f if turn < 0 else f[::-1]))
    w = np.zeros((len(out), len(rig.BONES)))
    w[:, rig.BONES.index("Head")] = 1
    return Part("Eye", np.array(out), faces, [[uv[i] for i in f] for f in faces], [[lids[i] for i in f] for f in faces], w, np.array(shade), facing=np.array(facing))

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


def skeleton(p, bones=rig.BONES):
    data = bpy.data.armatures.new("Rig")
    obj = bpy.data.objects.new("Rig", data)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    end = dict(Hips="Spine", Spine="Ribs", Ribs="Chest", Chest="Neck", Neck="Head", Head="HeadTop")
    for j in (0, 1):
        end.update({f"Clav{j}": f"Arm{j}", f"Arm{j}": f"Fore{j}", f"Biceps{j}": f"Fore{j}", f"Fore{j}": f"Hand{j}", f"Twist{j}": f"Hand{j}", f"Hand{j}": f"Finger{j}2",
                    f"Thigh{j}": f"Leg{j}", f"Quad{j}": f"Leg{j}", f"Leg{j}": f"Foot{j}", f"Calf{j}": f"Foot{j}", f"Foot{j}": f"Toe{j}", f"Toe{j}": f"ToeTip{j}"})
    for b in bones:
        bone = data.edit_bones.new(b)
        bone.head = Vector(p[b])
        bone.tail = Vector(p[end[b]]) if b in end else bone.head + (Vector((0, .05, -.02)) if b == "Jaw" else Vector(p["tip" + b[-2]] - p["Hand" + b[-2]]) * .3)
        if rig.PARENT.get(b) in bones:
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


def assemble(parts, p, slots, bones=rig.BONES, expressions=()):
    """One mesh with a material slot per piece, skinned to a new armature. Returns both."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = 30
    v = np.concatenate([q.v for q in parts])
    faces, uv, sheet, slot, offset = [], [], [], [], 0
    for q in parts:
        faces += [tuple(i + offset for i in f) for f in q.faces]
        uv += [c for f in q.uv for c in f]
        sheet += [c for f in q.sheet for c in f]
        slot += [slots.index(q.slot)] * len(q.faces)
        offset += len(q.v)
    mesh = bpy.data.meshes.new("Footballer")
    mesh.from_pydata(v.tolist(), [], faces)
    for name, data in (("UVMap", uv), ("Sheet", sheet)):
        mesh.uv_layers.new(name=name).data.foreach_set("uv", np.array(data, float).ravel())
    if any(q.shade is not None for q in parts):
        shade = np.concatenate([np.ones((len(q.v), 3)) if q.shade is None else q.shade for q in parts])
        mesh.color_attributes.new("Shade", "FLOAT_COLOR", "POINT").data.foreach_set("color", np.c_[shade, np.ones(len(shade))].astype(np.float32).ravel())
    for name in slots:
        mesh.materials.append(bpy.data.materials.new(name))
    mesh.polygons.foreach_set("material_index", slot)
    mesh.shade_smooth()
    if "Shirt" in slots:
        crease(mesh, np.array(slot), np.array([np.mean([c[1] for c in f]) for q in parts for f in q.sheet]))
    if any(q.facing is not None for q in parts):
        # Where the direction is zero, that of the surface stays.
        mesh.normals_split_custom_set_from_vertices(np.concatenate([np.zeros_like(q.v) if q.facing is None else q.facing for q in parts]).tolist())
    obj = bpy.data.objects.new("Footballer", mesh)
    scene.collection.objects.link(obj)
    if expressions:
        obj.shape_key_add(name="Basis", from_mix=False)
    for name in expressions:
        key = obj.shape_key_add(name=name, from_mix=False)
        key.data.foreach_set("co", (v + np.concatenate([q.moves.get(name, np.zeros_like(q.v)) for q in parts])).ravel())
        key.value = 0
    groups = {b: obj.vertex_groups.new(name=b) for b in bones}
    offset = 0
    for q in parts:
        w = q.w.copy()
        # Four bones at most hold a point. What the fifth has is taken from all: simply dropping it tears the cloth where the fourth and the fifth change places.
        w = np.maximum(w - np.maximum(np.sort(w, axis=1)[:, -5][:, None], .004) * (w > 0), 0) if w.shape[1] > 4 else w
        w /= w.sum(1, keepdims=True)
        for i, b in zip(*np.nonzero(w)):
            groups[rig.BONES[b]].add([int(i) + offset], float(w[i, b]), "REPLACE")
        offset += len(q.v)
    arm = skeleton(p, bones)
    obj.parent = arm
    obj.modifiers.new("Armature", "ARMATURE").object = arm
    return obj, arm


def dressed(number):
    """A body with the T-pose, which tells the game how each of its bones relates to the shared motion data. Returns the armature and the joints."""
    him = build(number)
    slots = [{"Hand": "Glove"}.get(s, s) if BODIES[number].get("keeper") else s for s in SLOTS]
    for q in him.parts:
        q.slot = slots[SLOTS.index(q.slot)]
    obj, arm = assemble(him.parts, him.p, slots)
    pose_from(arm, rig.tpose(him.p))
    action = bpy.data.actions.new("TPose")
    arm.animation_data_create().action = action
    for b in rig.BONES:
        arm.pose.bones[b].keyframe_insert("rotation_quaternion", frame=0)
    bpy.context.scene.frame_start = bpy.context.scene.frame_end = 0
    return obj, arm, him.p


def export(name, obj):
    """What stands in the scene, for the game."""
    bpy.ops.export_scene.gltf(filepath=str(ROOT / "godot" / "models" / (name + ".glb")), export_format="GLB", export_yup=True, export_apply=False,
                              export_animations=True, export_animation_mode="ACTIONS", export_optimize_animation_size=False, export_force_sampling=False,
                              export_materials="EXPORT", export_image_format="NONE", export_tangents=False, export_vertex_color="ACTIVE", export_influence_nb=4,
                              export_def_bones=False, export_morph=True, export_morph_normal=True, export_try_sparse_sk=True, export_rest_position_armature=True)
    print(name, len(obj.data.vertices), "vertices", len(obj.data.polygons), "faces", flush=True)


if __name__ == "__main__":
    chosen = [int(a) for a in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else []
    for number in chosen or range(len(BODIES)):
        export(f"Body{number}", dressed(number)[0])
