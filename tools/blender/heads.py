"""The heads: men of the Microsoft Rocketbox library (MIT licence), whose skin, brows, beards and hair were painted from photographs.

    python heads.py            all of them
    python heads.py -- 0 4     chosen ones

Writes godot/models/HeadN.glb (skin, eyes and strands of hair on the bones Chest, Neck and Head), and to godot/textures headN.webp (colour, with the hair in the
alpha), headN_relief.webp (normals in red and green, gloss in blue) and headN_hair.webp for those with loose hair. Any head fits any body: all stand on the neck
of the first body of footballer.py. Run sources.py first.
"""
import glob
import sys
from functools import cache
from pathlib import Path
import numpy as np
import bpy
from mathutils.bvhtree import BVHTree
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import footballer, rig
from human import SOURCES
from mesh import Part, compact, nearest, normals, ramp, refine, rims, smooth
from sources import MEN

ROOT = Path(__file__).resolve().parents[2]
SLOTS = ["Head", "Eye", "Strands"]
# The colour sheet is 2048 wide. Below this row it holds hats and the eyeballs, which nobody needs.
WIDE, HIGH = 2048, 1472
# The inside of the mouth moves from its corner of the sheet (left, top, right, bottom, in dots) to the free one at the lower left, on its side and smaller.
MOUTH, SHRUNK = (0, 1190, 352, 2048), .42
# Two patches at the lower right hold the colour of his skin, for his arms and legs, and that of his hair.
PATCH = 96
# Rings of points that lengthen a neck.
RINGS = 7
# From the eyes to the top of the skull.
CROWN = .113
# How far the lids of a relaxed man hang down, as a share of a blink. The library's men narrow their eyes, so theirs are lifted.
RELAXED = -.13
# What makes the library's men, who were photographed with a stern look, calm: shares of its expressions.
CALM = dict(BrowDown=-.50, BrowInnerUp=.06, BrowOuterUp=.14, MouthSmile=.06)
# Who wears another man's haircut instead of his own, how light his hair is next to that man's, and how much shorter than in the photographs.
HAIR = {0: (24, 1.15), 1: (23, .85), 5: (18, 1), 12: (26, .95), 16: (22, 1), 19: (11, 1.7), 25: (21, .8)}
# What the game mixes, as shares of the library's own expressions. A name without a side stands for both.
EXPRESSIONS = dict(
    Blink=dict(EyeBlink=1 - RELAXED),
    Strain=dict(BrowDown=.7, EyeSquint=.7, CheekSquint=.5, NoseSneer=.6, MouthStretch=.5, MouthUpperUp=.35, MouthLowerDown=.45, JawOpen=.10),
    Joy=dict(MouthSmile=.85, CheekSquint=.7, EyeSquint=.4, BrowOuterUp=.3, MouthUpperUp=.25, MouthLowerDown=.2, JawOpen=.35),
    Grief=dict(BrowInnerUp=.9, BrowDown=.25, MouthFrown=.7, MouthShrugLower=.35, EyeSquint=.2, MouthPress=.3))


@cache
def seat():
    """What a head stands on: the first body with its skin, joints and weights, and the edge of its collar."""
    him = footballer.build(0, fine=False)
    return him.p, *him.skin, him.collar


def where(number):
    return SOURCES / "rocketbox" / list(MEN)[number]


def read(number):
    """The library's man in metres, turned to the axes of the game: vertices, faces, unwrap, material of each face and the shift of each expression."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    folder = where(number)
    bpy.ops.import_scene.fbx(filepath=str(next(folder.glob("Export/*_facial.fbx"))))
    obj = next(o for o in bpy.data.objects if o.type == "MESH")
    mesh, matrix = obj.data, np.array(obj.matrix_world)
    count = len(mesh.vertices)

    def points(data):
        flat = np.empty(count * 3, np.float32)
        data.foreach_get("co", flat)
        return flat.reshape(-1, 3) @ matrix[:3, :3].T * (-1, -1, 1)
    keys = mesh.shape_keys.key_blocks
    rest = points(keys["Basis"].data)
    names = {k.name.split("_", 2)[-1]: k for k in keys if k.name.startswith("AK_")}
    moves = {}
    for face, shares in (EXPRESSIONS | dict(Calm=CALM)).items():
        moves[face] = sum(share * (points(names[n].data) - rest) for one, share in shares.items() for n in ([one] if one in names else [one + "Left", one + "Right"]))
    uv = np.empty(len(mesh.loops) * 2, np.float32)
    mesh.uv_layers[0].data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    kinds = [m.name.lower().split(".")[0].split("_", 1)[-1] for m in mesh.materials]
    faces = [(kinds[f.material_index], tuple(f.vertices), [tuple(uv[i].tolist()) for i in f.loop_indices]) for f in mesh.polygons]
    return rest + matrix[:3, 3] * (-1, -1, 1), faces, moves


def pieces(faces, key):
    """Groups of faces that share a corner. key tells corners apart."""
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


def picture(folder, kind, size=None):
    found = sorted(x for x in glob.glob(str(folder / "Textures" / f"*{kind}*.tga")) if " - " not in x)
    image = Image.open(found[0])
    return image if size is None else image.resize(size, Image.LANCZOS)


def linear(c):
    return np.where(c > .04045, ((c + .055) / 1.055) ** 2.4, c / 12.92)


def display(c):
    return np.where(c > .0031308, 1.055 * np.maximum(c, 0) ** (1 / 2.4) - .055, c * 12.92)


def laid_out(folder, kind):
    """A sheet of the library as the game has it: without its lower part, and with the inside of the mouth in the corner that became free."""
    whole = np.asarray(picture(folder, kind).convert("RGB")).astype(np.float32) / 255
    out = whole[:HIGH].copy()
    left, top, right, bottom = MOUTH
    mouth = Image.fromarray((np.rot90(whole[top:bottom, left:right]) * 255).astype(np.uint8))
    mouth = mouth.resize((round((bottom - top) * SHRUNK), round((right - left) * SHRUNK)), Image.LANCZOS)
    out[HIGH - mouth.height:, :mouth.width] = np.asarray(mouth, np.float32) / 255
    return out


def complexion(light):
    """What his skin is like, from the cheeks and the forehead."""
    return np.median(np.concatenate([light[a:b, c:d].reshape(-1, 3) for a, b, c, d in ((640, 760, 720, 840), (640, 760, 1208, 1328), (330, 440, 900, 1148))]), 0)


def among(picture, weight, r):
    """A blur that takes in only what has weight."""
    from textures import soft
    total = np.maximum(soft(weight, r), 1e-3)
    return np.stack([soft(picture[..., k] * weight, r) / total for k in range(picture.shape[2])], 2)


def parted(light, skin, hair):
    """A picture of a head as skin and hair: the skin as it is under the hair, how much hair covers it, 0 to 1, and what the hair adds."""
    from textures import soft
    level = light.mean(2) / skin.mean()
    grown = np.quantile(level[hair > .9], .3)
    cover = np.clip((1 - level) / (1 - grown), 0, 1) * hair
    clear = np.clip(1 - 3 * cover, 0, 1) * (level < 1.6)
    # Close to clear skin its colour, further inside that of the whole face.
    under = among(light, clear + 1e-4, 40)
    near = np.clip(3 * soft(clear, 40), 0, 1)[..., None]
    under = under * near + skin * (1 - near)
    return under, cover, np.maximum(light - (1 - cover[..., None]) * under, 0)


def sheets(number, folder, places, strands):
    """The textures of one man. places: where on the sheet hair can grow, where the sheet runs into plain skin, where another man's hair takes the place of his
    own, the hollows of the eyes, the bags under them, and the rest of the face, each 0 to 1."""
    from textures import OUT, soft
    hair, bare, crop, hollow, bags, face = places
    colour = laid_out(folder, "head_color")
    light = linear(colour)
    skin = complexion(light)
    relief, gloss = laid_out(folder, "head_normal"), laid_out(folder, "head_specular").mean(2, keepdims=True)
    flat = np.float32((.5, .5, 1))
    if number in HAIR:
        # His own hair comes off, and the other man's is laid on his skin: what covered that one's skin covers his.
        other, tint = HAIR[number]
        donor = where(other)
        his = linear(laid_out(donor, "head_color"))
        own, cover, _ = parted(light, skin, np.maximum(hair, crop))
        _, worn, strand = parted(his, complexion(his), np.maximum(hair, crop))
        shorn = light + (own - light) * np.clip(2 * cover, 0, 1)[..., None]
        put, over = crop[..., None], worn[..., None]
        light = light * (1 - put) + (shorn * (1 - over) + strand * tint) * put
        relief = relief * (1 - put) + (flat * (1 - over) + laid_out(donor, "head_normal") * over) * put
        gloss = gloss * (1 - put) + (np.median(gloss[640:760, 720:840]) * (1 - over) + laid_out(donor, "head_specular").mean(2, keepdims=True) * over) * put
    # Hair is darker than the skin around it, or yellower where it is fair.
    level = soft(light.mean(2), 2) / skin.mean()
    warm = soft(light[..., 0], 2) / np.maximum(soft(light[..., 2], 2), 1e-3) / (skin[0] / skin[2])
    dark = ramp(.62, .34, level)
    mask = np.maximum(hair * np.maximum(dark, ramp(1.15, 1.5, warm)), dark * (1 - hair) * .9)
    # A man of twenty: what is a crease or a blotch, larger than a pore and smaller than a cheek, is only half as deep. Little is left of the bags under
    # his eyes and of the shade beside his nose.
    clear = np.clip(1 - 1.6 * mask, 0, 1) * ramp(.35, .55, level)
    fine, wide = (np.maximum(among(light, clear + 1e-4, r), 1e-3) for r in (6, 55))
    even = np.clip(wide.mean(2) / fine.mean(2), .8, 1.7)
    share = np.maximum(np.maximum(.45 * face, .85 * bags), .55 * hollow) * clear
    tone = np.clip(wide / fine / even[..., None], .85, 1.2)
    light = light * (even[..., None] * tone) ** share[..., None]
    light = light * (1 + .10 * soft(hollow, 6) * clear)[..., None]
    folds = np.stack([soft(relief[..., k] - .5, 5) for k in (0, 1)], 2)
    relief[..., :2] -= folds * (np.maximum(.55 * face, .9 * np.maximum(hollow, bags)) * (1 - mask))[..., None]
    colour = display(light)
    grown = light[(hair > .9) & (mask > .6)]
    strand = np.median(grown, 0) if len(grown) > 500 else skin * .2
    # Plain skin is never quite even.
    random = np.random.default_rng(number)
    uneven = sum(a * soft(random.standard_normal((PATCH, PATCH)).astype(np.float32), s) * 2 * s for a, s in ((.030, 1), (.035, 3), (.035, 8)))[..., None]
    colour = colour * (1 - bare[..., None]) + display(skin) * bare[..., None]
    mask = mask * (1 - bare)
    colour[-PATCH:, -PATCH:] = display(skin * (1 + uneven * (1, 1.25, 1.35)))
    colour[-PATCH:, -2 * PATCH:-PATCH] = display(strand)
    sheet = np.concatenate((colour, mask[..., None]), 2)
    Image.fromarray((np.clip(sheet, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / f"head{number}.webp", quality=90, method=6, exact=True)
    relief = relief * (1 - bare[..., None]) + flat * bare[..., None]
    relief[-PATCH:, -PATCH:], gloss[-PATCH:, -PATCH:] = flat, np.median(gloss[640:760, 720:840])
    half = np.concatenate((relief[..., :2], np.clip(gloss * 4, 0, 1)), 2).reshape(HIGH // 2, 2, WIDE // 2, 2, 3).mean((1, 3))
    Image.fromarray((np.clip(half, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / f"head{number}_relief.webp", lossless=True, method=6)
    if strands:
        picture(folder, "opacity_color", (1024, 1024)).convert("RGBA").save(OUT / f"head{number}_hair.webp", quality=88, method=6, exact=True)


def on_sheet(uv, mouth):
    """Where a corner lies on the sheet of the game."""
    x, y = uv[0] * WIDE, (1 - uv[1]) * WIDE
    if mouth:
        # A quarter turn to the left: what was to the right is on top now.
        left, top, right, bottom = MOUTH
        x, y = (y - top) * SHRUNK, HIGH - (right - left) * SHRUNK + (right - x) * SHRUNK
    return x / WIDE, 1 - y / HIGH


def features(v, balls, chin):
    """Where the hollows of the eyes are, the bags under them, and the rest of the face without its nose and its lips, each 0 to 1."""
    level = np.mean([c[2] for c, _ in balls])
    x, y, z = np.abs(v[:, 0]) * 1000, v[:, 1] - np.mean([c[1] for c, _ in balls]), (v[:, 2] - level) * 1000
    apart = np.mean([abs(c[0]) for c, _ in balls]) * 1000
    ahead = ramp(-.012, .004, y)
    hollow = ahead * ramp(48, 34, x) * ramp(-7, -1, z) * ramp(24, 14, z)
    bags = ahead * ramp(24, 14, np.abs(x - apart)) * ramp(-34, -22, z) * ramp(-5, -10, z)
    lips = ramp(36, 26, x) * ramp(chin * 1000 + 16, chin * 1000 + 24, v[:, 2] * 1000) * ramp(chin * 1000 + 62, chin * 1000 + 54, v[:, 2] * 1000)
    nose = ramp(22, 14, x) * ramp(-62, -54, z) * ramp(-2, -10, z)
    lids = ramp(24, 17, np.hypot(x - apart, z * 1.5))
    return hollow, bags, ramp(-.060, -.030, y) * ramp(chin * 1000 - 5, chin * 1000 + 10, v[:, 2] * 1000) * (1 - lips) * (1 - nose) * (1 - lids)


def scalp(v, chin, soft=6):
    """Where the hair of a head grows, 0 to 1, by the angle from straight ahead and the height above the eyes in millimetres. Generous: colour decides."""
    eyes = chin + .118
    at = np.degrees(np.abs(np.arctan2(v[:, 0], v[:, 1] - v[:, 1].mean())))
    line = np.interp(at, (0, 30, 50, 65, 80, 110, 180), (48, 46, 20, -15, -35, -50, -75))
    return ramp(-4, soft, (v[:, 2] - eyes) * 1000 - line)


def spread(values, corners, faces, size):
    """A value per vertex as a picture on the sheet, by the nearest corners."""
    from scipy.interpolate import LinearNDInterpolator, NearestNDInterpolator
    at = np.array([c for q in corners for c in q])
    value = np.array([values[i] for f in faces for i in f])
    at, first = np.unique(at, axis=0, return_index=True)
    x, y = np.meshgrid((np.arange(size[0]) + .5) / size[0], 1 - (np.arange(size[1]) + .5) / size[1])
    out = LinearNDInterpolator(at, value[first])(x, y)
    return np.where(np.isnan(out), NearestNDInterpolator(at, value[first])(x, y), out)


def ball(points):
    """The sphere through the points of an eyeball: centre and radius (least squares)."""
    found = np.linalg.lstsq(np.c_[2 * points, np.ones(len(points))], (points ** 2).sum(1), rcond=None)[0]
    return found[:3], np.sqrt(found[3] + found[:3] @ found[:3])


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


def settled(number):
    """The library's man with his eyes where those of the body would be and his skull where its skull was: vertices, the faces of the skin, of both eyes
    and of his loose hair, what moves, the vertices of the skin, and the point of his chin."""
    _, body, body_faces, _, _ = seat()
    v, faces, moves = read(number)
    # One piece is the skin with the inside of the mouth, two are the eyes. What else there is are hats and glasses.
    own = pieces([f for f in faces if f[0] == "head" or f[0].startswith("head")], lambda f: f[1])
    skin, eyes = own[0], [q for q in own[1:] if len(q) == 126 and min(c[0] for f in q for c in f[2]) > .19][:2]
    strands = [f for f in faces if f[0].startswith("opacity")]
    used = np.unique([i for f in skin for i in f[1]])
    front = used[(np.abs(v[used, 0]) < .012) & (v[used, 1] > .09) & (v[used, 2] < 1.60) & (v[used, 2] > 1.53)]
    chin = v[front, 2].min()
    crown = body[np.unique([i for f in body_faces for i in f]), 2].max()
    balls = [ball(v[np.unique([i for f in q for i in f[1]])]) for q in eyes]
    lift = crown - CROWN - np.mean([c[2] for c, _ in balls])
    v, chin = v + (0, 0, lift), chin + lift

    # The skull sits where that of the body did, a little ahead of the neck. Lined up by their necks, all of them would pull in their chins.
    def middle(q):
        line = q[(np.abs(q[:, 0]) < .02) & (np.abs(q[:, 2] - crown + .085) < .02), 1]
        return (line.min() + line.max()) / 2
    v[:, 1] += middle(body[np.unique([i for f in body_faces for i in f])]) - middle(v[used])
    return v + RELAXED / (1 - RELAXED) * moves["Blink"] + moves.pop("Calm"), skin, eyes, strands, moves, used, front[np.argmin(v[front, 2])]


def mouthed(skin):
    """The faces of the inside of the mouth, by their place on the sheet."""
    return {id(f) for q in pieces(skin, lambda f: [(i, *np.round(c, 5)) for i, c in zip(f[1], f[2])])
            if np.mean([c for f in q for c in f[2]], 0)[0] < .17 and np.mean([c for f in q for c in f[2]], 0)[1] < .42 for f in q}


def shorn(v, skin, eyes, mouths, other):
    """The skull with the hair of another man: above the hairline and behind the ears the shape of his head, at the same place of the sheet, which is laid
    out alike for all. Returns the vertices and how far each has gone over to the other."""
    from scipy.interpolate import LinearNDInterpolator, NearestNDInterpolator
    his, his_skin, his_eyes, *_ = settled(other)
    # Under long hair a skull cannot be measured, so the eyes say where it is.
    ahead = lambda q, sides: np.mean([ball(q[np.unique([i for f in side for i in f[1]])])[0][1] for side in sides])
    v = v + (0, ahead(his, his_eyes) - ahead(v, eyes), 0)
    inside = mouthed(his_skin)
    places = np.array([(*c, i) for f in his_skin if id(f) not in inside for i, c in zip(f[1], f[2])])
    at, first = np.unique(np.round(places[:, :2], 6), axis=0, return_index=True)
    value = his[places[first, 2].astype(int)]
    own = {}
    for f in skin:
        if id(f) not in mouths:
            for i, c in zip(f[1], f[2]):
                own.setdefault(i, c)
    who, spots = np.array(list(own)), np.array(list(own.values()))
    to = LinearNDInterpolator(at, value)(spots)
    to = np.where(np.isnan(to), NearestNDInterpolator(at, value)(spots), to)
    low = his[np.unique([i for f in his_skin for i in f[1]])]
    chin = low[(np.abs(low[:, 0]) < .012) & (low[:, 1] > .09) & (low[:, 2] > 1.53), 2].min()
    around = np.degrees(np.abs(np.arctan2(to[:, 0], to[:, 1] - low[:, 1].mean())))
    share = np.zeros(len(v))
    share[who] = np.maximum(scalp(to, chin, 14), ramp(98, 112, around) * ramp(chin - .060, chin - .030, to[:, 2]))
    # As wide as his own head where the two meet on the forehead and the temples.
    near = (share[who] > .02) & (share[who] < .7) & (around < 75)
    to[:, 0] *= np.clip((to[near, 0] * v[who][near, 0]).sum() / (to[near, 0] ** 2).sum(), .95, 1.05)
    v[who] += (to - v[who]) * share[who][:, None]
    return v, share


def build(number):
    p, body, body_faces, body_weights, (ring, up) = seat()
    tree = BVHTree.FromPolygons(body.tolist(), body_faces)

    def axis(z):
        share = (z - p["Neck"][2]) / (p["Head"][2] - p["Neck"][2])
        return np.array([0, p["Neck"][1] + (p["Head"][1] - p["Neck"][1]) * share, z])

    v, skin, eyes, strands, moves, used, tip = settled(number)
    mouths, chin = mouthed(skin), v[tip, 2]
    crop = np.zeros(len(v))
    if number in HAIR:
        (v, crop), strands = shorn(v, skin, eyes, mouths, HAIR[number][0]), []
    balls = [ball(v[np.unique([i for f in q for i in f[1]])]) for q in eyes]
    hollow, bags, face_ = features(v, balls, chin)
    v = smooth(v, [f[1] for f in skin], 6, np.maximum(.7 * bags, .25 * face_))
    # A hand above the collar one skin runs into the other.
    close = np.argmin(((v[:, None] - ring[None]) ** 2).sum(2), 1)
    into = ramp(.048, .010, ((v - ring[close]) * up[close]).sum(1))
    mouth = {i for f in skin if id(f) in mouths for i in f[1]}
    for i in used[into[used] > 0]:
        inside = axis(v[i, 2])
        out = (v[i] - inside) * (1, 1, 0)
        far = np.linalg.norm(out)
        hit = None if i in mouth or far < 1e-4 else tree.ray_cast((inside + out / far * .15).tolist(), (-out / far).tolist(), .15)
        if hit and hit[0] is not None:
            v[i] += out / far * np.clip(.15 - hit[3] - far, -.03, .03) * into[i]
    # Where his neck ends above the collar it goes on as that of the body, in the plain colour of his skin.
    rim = min((loop for loop in rims([f[1] for f in skin]) if len(loop) > 10), key=lambda loop: v[loop][:, 2].mean())
    skirt, fade = lengthen(v, rim, tree, axis, ring), np.zeros(len(v) + RINGS * len(rim))
    fade[used] = ramp(.026, .002, np.sqrt(((v[used][:, None] - v[rim][None]) ** 2).sum(2).min(1)))
    size, count = len(v), len(rim)
    v = np.concatenate((v, skirt.reshape(-1, 3)))
    moves = {k: np.concatenate((d, np.zeros((RINGS * count, 3)))) for k, d in moves.items()}
    at = lambda k, i: rim[i % count] if k == 0 else size + (k - 1) * count + i % count
    lower = [(at(k, i + 1), at(k, i), at(k + 1, i), at(k + 1, i + 1)) for k in range(RINGS) for i in range(count)]
    patch = lambda k, i: (1 - (8 + 80 * i / count) / WIDE, (8 + 80 * k / RINGS) / HIGH)
    plain = [[patch(k, i + 1), patch(k, i), patch(k + 1, i), patch(k + 1, i + 1)] for k in range(RINGS) for i in range(count)]
    used = np.r_[used, np.arange(size, len(v))]
    w = nearest(v, body, body_weights)
    keep = [rig.BONES.index(b) for b in ("Chest", "Neck", "Head")]
    w[:, [i for i in range(w.shape[1]) if i not in keep]] = 0
    # What lies over the shoulders under the collar goes with the chest.
    w[w.sum(1) < 1e-6, keep[0]] = 1
    w /= w.sum(1, keepdims=True)
    whole = np.zeros(w.shape[1])
    whole[keep[2]] = 1
    firm = ramp(chin - .045, chin + .008, v[:, 2] - .35 * np.minimum(v[:, 1] - v[tip, 1] + .06, 0))[:, None]
    w = w * (1 - firm) + whole * firm

    corners = [[on_sheet(c, id(f) in mouths) for c in f[2]] for f in skin]
    triangles = [f[1] for f in skin]
    face = Part("Head", v.copy(), triangles + lower, corners + plain, corners + plain, w.copy(), moves=moves)
    # Under the collar the skin goes straight down, not out along the shoulders, gives way and ends. Otherwise it comes through the shirt when he leans over.
    low = used[face.v[used, 2] < chin]
    for i in low:
        inside = axis(face.v[i, 2])[:2]
        way, spokes = face.v[i, :2] - inside, ring[:, :2] - inside
        long = np.linalg.norm(spokes, axis=1)
        near = np.argmax(spokes @ way / long)
        if face.v[i, 2] < ring[near, 2]:
            face.v[i, :2] = inside + way * min(1, (long[near] - .002) / np.linalg.norm(way))
    out, below = normals(face.v, face.faces), np.zeros(len(v))
    for i in low:
        near = np.argmin(((ring - face.v[i]) ** 2).sum(1))
        away, aside = face.v[i] - ring[near], ring[near] - ring.mean(0)
        aside = aside - aside @ up[near] * up[near]
        below[i] = away @ up[near]
        if below[i] < .010:
            below[i] = min(below[i], -2 * (away @ aside) / np.linalg.norm(aside))
        face.v[i] -= out[i] * .010 * ramp(-.004, -.020, below[i])
    more = np.zeros(RINGS * count)
    places = [spread(x, [c for f, c in zip(skin, corners) if id(f) not in mouths], [f[1] for f in skin if id(f) not in mouths], (WIDE // 4, HIGH // 4))
              for x in (scalp(v, chin), fade, *(np.concatenate((x, more)) for x in (crop, hollow, bags, face_)))]
    shown = [i for i, f in enumerate(face.faces) if below[list(f)].max() > -.024]
    face.faces, face.uv, face.sheet = ([x[i] for i in shown] for x in (face.faces, face.uv, face.sheet))
    compact(face)
    refine(face, .0125)
    # Light falls on a young face as on a smoother one. The hollows of the eyes take it from ahead: the skin under the brows looks at the ground, and would be
    # black between them under the lamps of a stadium.
    hollow, bags, rest = features(face.v, balls, chin)
    own = normals(face.v, face.faces)
    even = normals(smooth(face.v, face.faces, 14, np.maximum(rest, np.maximum(hollow, bags))), face.faces)
    turned = own + (even - own) * np.maximum(.5 * rest, .7 * np.maximum(hollow, bags))[:, None]
    turned += (np.array([0, .92, .39]) - turned) * .48 * hollow[:, None]
    face.facing = turned / np.maximum(np.linalg.norm(turned, axis=1, keepdims=True), 1e-9)
    parts = [face, footballer.eyes(balls, v, triangles)]
    if strands:
        # Strands take light like the round head they lie on, not like the flat cards they are.
        centre = np.array([0, v[used, 1].mean(), chin + .13])
        locks = compact(Part("Strands", v.copy(), [f[1] for f in strands], [f[2] for f in strands], [f[2] for f in strands], np.tile(whole, (len(v), 1))))
        facing = locks.v - centre
        locks.facing = facing / np.linalg.norm(facing, axis=1, keepdims=True)
        parts.append(locks)
    return places, parts, {b: p[b] for b in ("Chest", "Neck", "Head", "HeadTop")}


def export(number):
    places, parts, p = build(number)
    sheets(number, where(number), [np.asarray(Image.fromarray((x * 255).astype(np.uint8)).resize((WIDE, HIGH), Image.BILINEAR), np.float32) / 255 for x in places],
           any(q.slot == "Strands" for q in parts))
    slots = [s for s in SLOTS if any(q.slot == s for q in parts)]
    footballer.export(f"Head{number}", footballer.assemble(parts, p, slots, ["Chest", "Neck", "Head"], list(EXPRESSIONS))[0])


if __name__ == "__main__":
    chosen = [int(a) for a in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else []
    for number in chosen or range(len(MEN)):
        export(number)
