"""The heads: the shape of scanned people (scan.py) with skin from photographs (skins.py), and hair that is
grown on them (hair.py).

    python heads.py            all of them
    python heads.py -- 0 4     chosen ones

Writes godot/models/HeadN.glb (skin, eyes with mouth, and strands of hair, on the bones Chest, Neck and Head), and to godot/textures headN.webp (colour, with
the hair in the alpha) and headN_relief.webp (normals in red and green, gloss in blue). Any head fits any body: all stand on the neck of the first body of footballer.py.
Run sources.py first.
"""
import sys
from functools import cache
from pathlib import Path
import numpy as np
import bpy
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import footballer, hair, rig, scan, skins
from mesh import Part, compact, cut, nearest, normals, ramp, rims, smooth
from skins import HIGH, WIDE, on_sheet
from sources import MEN

SLOTS = ["Head", "Eye", "Strands"]
# Rings of points that lengthen a neck.
RINGS = 7
# How wide a neck is next to that of the scan.
NECK = .95
# From the eyes to the top of the skull.
CROWN = .113
# The scanned people looked into a ring of cameras with wide eyes, 10.9 mm open over the pupil. Men of 20 to 40 have 9.8 mm (PMC9759541): the lids come down by this
# share of a blink.
RELAXED = .16
# What a face looks like while nothing happens: nobody alive is quite blank. Shares of the scan's expressions, the same on both sides.
CALM = dict(eyeBlink=RELAXED, mouthSmile=.10, browInnerUp=.06, browOuterUp=.04)
# What makes each man himself. face: for PLACES by how many millimetres MEASURES differ from those of the photographs, see scan.py. cut: one of CUTS in hair.py, or none if he
# is bald. tan: how much of red, green and blue light his skin gives back, next to the photograph. beard: how strong his stubble is, 0 to 1. brows: how much fuller than in
# the photograph.
LOOKS = {
    21: dict(cut="quiff", tan=(.95, .89, .83), beard=.75, brows=.8, face=dict(jaw=dict(chin_out=2, throat=2.5, lower=-1.5, low=-1.5), cheeks=dict(bones=3, hollow=-1.5))),
}
# What the game mixes, as shares of the scan's own expressions. A name without a side stands for both.
EXPRESSIONS = dict(
    Blink=dict(eyeBlink=1 - RELAXED),
    Strain=dict(browDown=.75, eyeSquint=.7, cheekSquint=.4, noseSneer=.5, mouthStretch=.5, mouthUpperUp=.35, mouthLowerDown=.5, jawOpen=.12),
    Joy=dict(mouthSmile=.95, cheekSquint=.6, eyeSquint=.35, browOuterUp=.35, browInnerUp=.2, mouthUpperUp=.30, mouthLowerDown=.25, jawOpen=.42),
    Grief=dict(browInnerUp=.9, browDown=.25, mouthFrown=.65, mouthShrugLower=.35, eyeSquint=.15, mouthPress=.2))


@cache
def seat():
    """What a head stands on: the first body with its skin, joints and weights, and the edge of its collar."""
    him = footballer.build(0, fine=False)
    return him.p, *him.skin, him.collar


def ball(points):
    """The sphere through the points of an eyeball: centre and radius (least squares)."""
    found = np.linalg.lstsq(np.c_[2 * points, np.ones(len(points))], (points ** 2).sum(1), rcond=None)[0]
    return found[:3], np.sqrt(found[3] + found[:3] @ found[:3])


def thin(v, faces, share):
    """Fewer polygons for what is seen in passing: Blender's edge collapse. Returns the new vertices and faces."""
    used = np.unique([i for f in faces for i in f])
    index = {int(k): i for i, k in enumerate(used)}
    mesh = bpy.data.meshes.new("thin")
    mesh.from_pydata(v[used].tolist(), [], [tuple(index[i] for i in f) for f in faces])
    obj = bpy.data.objects.new("thin", mesh)
    bpy.context.scene.collection.objects.link(obj)
    modifier = obj.modifiers.new("thin", "DECIMATE")
    modifier.ratio = share
    done = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    out = np.array([p.co for p in done.vertices]), [tuple(p.vertices) for p in done.polygons]
    bpy.data.objects.remove(obj)
    return out


def lengthen(v, rim, tree, axis, ring):
    """Rings of points from the lower edge of a neck down to 3 cm under the collar, on the skin of the body."""
    out = np.zeros((RINGS, len(rim), 3))
    for j, i in enumerate(rim):
        way = (v[i] - axis(v[i, 2])) * (1, 1, 0)
        far = np.linalg.norm(way)
        way /= far
        turn = ring[:, :2] - axis(v[i, 2])[:2]
        end = min(ring[np.argmax(turn @ way[:2] / np.linalg.norm(turn, axis=1)), 2] - .030, v[i, 2] - .006)

        def reach(z):
            hit = tree.ray_cast((axis(z) + way * .20).tolist(), (-way).tolist(), .20)
            return far if hit[0] is None else .20 - hit[3]
        apart = far - reach(v[i, 2])
        for k in range(1, RINGS + 1):
            t = k / RINGS
            z = v[i, 2] + (end - v[i, 2]) * t
            out[k - 1, j] = axis(z) + way * (reach(z) + apart * (1 - t) ** 2)
    return out


class Head:
    """The head of one man on the neck of the first body: v are all points of the scan, moves how far each expression shifts them, w what each hangs on."""

    def __init__(self, number):
        self.p, body, body_faces, body_weights, (ring, up) = seat()
        self.number, self.ring = number, ring
        p, tree = self.p, BVHTree.FromPolygons(body.tolist(), body_faces)
        self.look = look = LOOKS.get(number, {})
        self.v, scale, turn = scan.man(number, wish=look.get("face"))
        moved = lambda shares: scale * scan.expression(shares) @ turn.T
        self.v = self.v + moved(CALM)
        # The jaw closes until the lips meet.
        jaw = moved(dict(jawOpen=1))
        apart = self.v[scan.LIP_UP, 2] - self.v[scan.LIP_LOW, 2]
        self.v = self.v - jaw * (apart + .0005) / (jaw[scan.LIP_UP, 2] - jaw[scan.LIP_LOW, 2])
        self.moves = {name: moved(shares) for name, shares in EXPRESSIONS.items()}
        self.faces, self.unwrapped = scan.polygons("skin")
        self.corners = [[(x / WIDE, 1 - y / HIGH) for x, y in map(on_sheet, c)] for c in self.unwrapped]
        v, skin = self.v, np.arange(scan.SKIN)
        balls = [ball(v[a:b]) for a, b in scan.WHITES]
        crown = body[np.unique([i for f in body_faces for i in f]), 2].max()

        # The skull sits where that of the body did, a little ahead of the neck. Lined up by their necks, all of them would pull in their chins.
        def middle(q):
            line = q[(np.abs(q[:, 0]) < .02) & (np.abs(q[:, 2] - crown + .085) < .02), 1]
            return (line.min() + line.max()) / 2
        lift = crown - CROWN - np.mean([c[2] for c, _ in balls])
        v[:, 2] += lift
        v[:, 1] += middle(body[np.unique([i for f in body_faces for i in f])]) - middle(v[skin])
        v = self.v = self.slim(v)
        self.balls = [ball(v[a:b]) for a, b in scan.WHITES]
        self.middle = np.mean([c for c, _ in self.balls], 0)
        self.eyes = self.middle[2]
        self.chin = chin = v[scan.MENTON, 2]

        def axis(z):
            share = (z - p["Neck"][2]) / (p["Head"][2] - p["Neck"][2])
            return np.array([0, p["Neck"][1] + (p["Head"][1] - p["Neck"][1]) * share, z])
        # The scan's shoulders begin where a shirt has its collar, so its neck is cut off along this line, which falls towards the throat, and goes on as that of the body.
        self.line = lambda y: np.interp(y - self.v[scan.MENTON, 1], (-.150, -.040), (chin - .012, chin - .046))
        self.bare = ramp(.026, .002, v[skin, 2] - self.line(v[skin, 1]))
        self.skin = self.necked(tree, axis, ring, up, body, body_weights)
        # Everything inside the head moves with the skull.
        self.w = np.zeros((len(v), len(rig.BONES)))
        self.w[:, rig.BONES.index("Head")] = 1

    def slim(self, v):
        """The scan's necks, which had to hold still for the cameras, are a little too strong."""
        eyes, front = np.mean([ball(v[a:b])[0] for a, b in scan.WHITES], 0), v[scan.MENTON]
        # The line under the jaw, from the nape past the lobe of the ear to the chin.
        line = eyes[2] + np.interp((v[:, 1] - eyes[1]) * 1000, (-170, -80, -58, -30, 5), (-.048, -.058, -.080, -.100, front[2] - eyes[2]))
        below = ramp(.002, -.022, v[:, 2] - line) * (np.arange(len(v)) < scan.SKIN)
        v = v.copy()
        v[:, 0] *= 1 - (1 - NECK) * below
        return v

    def necked(self, tree, axis, ring, up, body, weights):
        """The skin of the head with a neck down into the collar."""
        part = Part("Head", self.v.copy(), self.faces, self.corners, self.corners, np.zeros((len(self.v), 1)), moves=dict(self.moves))
        compact(part)
        down = lambda v: np.c_[np.zeros((len(v), 2)), self.line(v[:, 1])]
        part.v = part.v - down(part.v)
        cut(part, 0, .0015)
        part.v = part.v + down(part.v)
        # Nobody shall see where the two meet, so over the last centimetres the skin moves onto that of the body. How far is evened out, not the skin, or the neck would shrink.
        low = np.where((part.v[:, 2] < self.line(part.v[:, 1]) + .034) & (np.linalg.norm(part.v[:, :2] - [axis(z)[:2] for z in part.v[:, 2]], axis=1) < .10))[0]
        gap, ways = np.zeros((len(part.v), 1)), np.zeros((len(part.v), 3))
        for i in low:
            way = (part.v[i] - axis(part.v[i, 2])) * (1, 1, 0)
            far = np.linalg.norm(way)
            ways[i] = way / far
            hit = tree.ray_cast((axis(part.v[i, 2]) + ways[i] * .20).tolist(), (-ways[i]).tolist(), .20)
            gap[i] = 0 if hit[0] is None else np.clip(.20 - hit[3] - far, -.012, .012)
        gap = smooth(gap, part.faces, 12, np.ones(len(gap)))
        part.v = part.v + ways * gap * ramp(.034, .002, part.v[:, 2] - self.line(part.v[:, 1]))[:, None]
        # What is left of the shoulders beside the neck is a piece of its own.
        loop = max((q for q in rims(part.faces) if part.v[q][:, 2].mean() < self.chin), key=len)
        count, start = len(loop), len(part.v)
        rings = lengthen(part.v, loop, tree, axis, ring)
        at = lambda k, i: loop[i % count] if k == 0 else start + (k - 1) * count + i % count
        patch = lambda k, i: (1 - (8 + 80 * i / count) / WIDE, (8 + 80 * k / RINGS) / HIGH)
        for k in range(RINGS):
            for i in range(count):
                part.faces.append((at(k, i + 1), at(k, i), at(k + 1, i), at(k + 1, i + 1)))
                plain = [patch(k, i + 1), patch(k, i), patch(k + 1, i), patch(k + 1, i + 1)]
                part.uv.append(plain)
                part.sheet = part.uv
        part.v = np.concatenate((part.v, rings.reshape(-1, 3)))
        part.moves = {k: np.concatenate((d, np.zeros((RINGS * count, 3)))) for k, d in part.moves.items()}
        # The plain patch has no pores, so they fade out before it (COLOR.r).
        seam = part.v[loop]
        away = np.linalg.norm(part.v[:, None, :] - seam[None, ::3], axis=2).min(1)
        part.v = smooth(part.v, part.faces, 4, ramp(.012, .003, away) * (part.v[:, 2] < self.chin))
        part.shade = np.ones((len(part.v), 3))
        part.shade[:, 0] = np.where(np.arange(len(part.v)) < start, ramp(.004, .030, away) + (part.v[:, 2] > self.chin), 0).clip(0, 1)
        self.weigh(part, body, weights)
        self.tuck(part, ring, up, axis)
        compact(part)
        part.facing = self.lit(part.v, part.faces)
        return part

    def lit(self, v, faces):
        """Which way the skin faces the light. That under the brows and under the cheekbones looks at the grass, and would be dark and green or grey: the first takes part of its light
        from ahead, and the second lies as if the cheek were fuller."""
        out, d = normals(v, faces), (v - self.middle) * 1000
        cheek = ramp(24, 36, np.abs(d[:, 0])) * ramp(-14, -28, d[:, 2]) * ramp(-88, -70, d[:, 2]) * ramp(-62, -45, d[:, 1])
        even = normals(smooth(v, faces, 160, cheek), faces)
        out = out + (even - out) * (.8 * cheek)[:, None]
        out[:, 2] += .10 * cheek
        out /= np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-9)
        for centre, _ in self.balls:
            d = (v - centre) * 1000 * (np.sign(centre[0]), 1, 1)
            near = ramp(-32, -18, d[:, 0]) * ramp(26, 14, d[:, 0]) * ramp(0, 6, d[:, 2]) * ramp(30, 22, d[:, 2]) * ramp(-8, 0, d[:, 1])
            share = (.55 * near * ramp(.25, -.30, out[:, 2]))[:, None]
            out = out * (1 - share) + np.array([0, .90, .40]) * share
            out /= np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-9)
        return out

    def weigh(self, part, body, weights):
        """The skull moves as one. The neck bends as that of the body does."""
        w = nearest(part.v, body, weights)
        keep = [rig.BONES.index(b) for b in ("Chest", "Neck", "Head")]
        w[:, [i for i in range(w.shape[1]) if i not in keep]] = 0
        # What lies over the shoulders under the collar goes with the chest.
        w[w.sum(1) < 1e-6, keep[0]] = 1
        w /= w.sum(1, keepdims=True)
        whole = np.zeros(w.shape[1])
        whole[keep[2]] = 1
        firm = ramp(self.chin - .045, self.chin + .008, part.v[:, 2] - .35 * np.minimum(part.v[:, 1] - self.v[scan.MENTON, 1] + .06, 0))[:, None]
        part.w = w * (1 - firm) + whole * firm

    def tuck(self, part, ring, up, axis):
        """Under the collar the skin goes straight down, not out along the shoulders, gives way and ends. Otherwise it comes through the shirt when he leans over."""
        v, low = part.v, np.where(part.v[:, 2] < self.chin)[0]
        for i in low:
            inside = axis(v[i, 2])[:2]
            way, spokes = v[i, :2] - inside, ring[:, :2] - inside
            long = np.linalg.norm(spokes, axis=1)
            near = np.argmax(spokes @ way / long)
            if v[i, 2] < ring[near, 2]:
                v[i, :2] = inside + way * min(1, (long[near] - .002) / np.linalg.norm(way))
        out, below = normals(v, part.faces), np.zeros(len(v))
        for i in low:
            near = np.argmin(((ring - v[i]) ** 2).sum(1))
            away, aside = v[i] - ring[near], ring[near] - ring.mean(0)
            aside = aside - aside @ up[near] * up[near]
            below[i] = away @ up[near]
            if below[i] < .010:
                below[i] = min(below[i], -2 * (away @ aside) / np.linalg.norm(aside))
            v[i] -= out[i] * .010 * ramp(-.004, -.020, below[i])
        shown = [i for i, f in enumerate(part.faces) if below[list(f)].max() > -.024]
        part.faces, part.uv = ([x[i] for i in shown] for x in (part.faces, part.uv))
        part.sheet = part.uv

    def loose(self, slot, faces, mark, share):
        """A thinner copy of some polygons that all have one place on the sheet."""
        v, faces = thin(self.v, faces, share) if share < 1 else (self.v, faces)
        carry = lambda values: nearest(v, self.v, values, 1)
        uv = [[mark] * len(f) for f in faces]
        return compact(Part(slot, v, faces, uv, uv, carry(self.w), moves={k: carry(d) for k, d in self.moves.items()}))

    def mouth(self):
        """Teeth, gums with the tongue, and the hollow behind the lips share the material of the eyes. The shader knows them by a U of 3, 4 and 5. V numbers the
        teeth from the middle outwards, from 20 for the lower ones, and a half, because the shader draws the gaps at whole numbers."""
        # Polygons of the teeth from the second bicuspid on the left to that on the right, above and below: the model's own table.
        upper = [17593, 17718, 17886, 17980, 18054, 18128, 18202, 18276, 18370, 18538, 18663]
        lower = [19832, 19973, 20104, 20194, 20289, 20373, 20457, 20552, 20642, 20773, 20914]
        some = lambda a, b: [tuple(int(i) for i in f if i >= 0) for f in scan.model()["faces"][a:b]]

        def crown(faces, way):
            """What the gums leave bare of a tooth. way: 1 if it stands up, -1 if it hangs down. The crown of a front tooth is 9 to 11 mm long."""
            z = self.v[:, 2] * way
            edge = max(z[list(f)].max() for f in faces)
            return [f for f in faces if z[list(f)].min() > edge - .0115]
        parts = [self.loose("Eye", crown(some(a, b), way), (3, first + 4.5 - min(k, 9 - k)), .5)
                 for first, row, way in ((0, upper, -1), (20, lower, 1)) for k, (a, b) in enumerate(zip(row[:-1], row[1:]))]
        return [*parts, self.loose("Eye", scan.polygons("tongue")[0], (4, 0), .14), self.loose("Eye", scan.polygons("mouth")[0], (5, 0), .20)]


def build(number):
    him = Head(number)
    parts = [him.skin, footballer.eyes(him.balls, him.v, him.faces), *him.mouth()]
    if "cut" in him.look:
        parts.append(hair.grow(him.v[:scan.SKIN], him.faces, him.eyes, him.look["cut"], number))
    return him, parts


def export(number):
    him, parts = build(number)
    skins.sheets(him, him.look)
    footballer.export(f"Head{number}", footballer.assemble(parts, {b: him.p[b] for b in ("Chest", "Neck", "Head", "HeadTop")}, SLOTS, ["Chest", "Neck", "Head"], list(EXPRESSIONS))[0])


if __name__ == "__main__":
    chosen = [int(a) for a in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else []
    for number in chosen or range(len(MEN)):
        export(number)
