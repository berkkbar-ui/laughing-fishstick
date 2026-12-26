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
from sources import LENDERS, MEN

ROOT = Path(__file__).resolve().parents[2]
SLOTS = ["Head", "Eye", "Strands"]
# The colour sheet is 2048 wide. Below this row it holds hats and the eyeballs, which nobody needs.
WIDE, HIGH = 2048, 1472
# The inside of the mouth moves from its corner of the sheet (left, top, right, bottom, in dots) to the free one at the lower left, on its side and smaller.
MOUTH, SHRUNK = (0, 1190, 352, 2048), .42
# The box, in dots from the left and from the top, that the necks leave to it.
CORNER = 366, 1304
# Two patches at the lower right hold the colour of his skin, for his arms and legs, and that of his hair.
PATCH = 96
# Rings of points that lengthen a neck.
RINGS = 7
# From the eyes to the top of the skull.
CROWN = .113
# How far the lids of a man at rest are apart in the middle, in metres: 9.8 to 10.4 mm in men of 20 to 40 (docs/realism.md), and half a millimetre more here, as the eyes of a
# game are seen from far away. LIKE is how much of his own difference from the others he keeps. The library's eyes stood open 11.9 mm, which looked startled.
OPEN, LIKE = .0104, .3
# Where the edges of the lids lie on every sheet, in dots.
LIDS = (880, 556), (880, 603)
# Light skin reflects red, green and blue in these proportions (light skin of the ColorChecker chart: 1.77 and 1.37), a little warmer after months outdoors. Some
# photographs are far more orange. HUE is how much of that stays.
WARM, HUE = (1.95, 1.55), .5
# The library's men were photographed with a stern look. How far the inner ends of their brows come up from that, in metres, on the picture and not in the shape
# of the face: enough to look calm, too little to look surprised. Most take CALM, some look sterner than the rest, and the brows of others are high as they are.
CALM, STERN = .0020, {2: .0012, 7: 0, 17: .0026}
# Dots of the sheet to a metre around the eyes.
DOTS = 3900
# Whose nose is too wide and too square at its tip: how much narrower it gets, as a share, and how far its colour goes over to that of the skin around it.
NOSES = {1: (.08, 0), 4: (.06, 0), 12: (.09, 0), 15: (.10, 0), 36: (.11, 0), 19: (.06, 0), 22: (.09, 0), 23: (.06, 0), 26: (.09, 0), 28: (.12, 0)}
# The library's faces are too wide, and their noses too long, for eyes as far apart as theirs: measured at the same places on all sheets, cheekbones 154 mm, jaws 137 mm
# and noses 59 mm, where men of 18 to 29 have 142, 119 and 51 to 57 (docs/realism.md). So all get this much narrower and shorter from the eyes to the lip, as a
# share. Everybody then lies within two standard deviations, and the differences between them stay.
NARROW, SHORT = .035, .085
# Whose jaw is wider than that of any real man, and how much narrower it gets, as a share.
JAWS = {17: .05, 20: .05, 28: .05, 27: .02}
# Whose neck is as wide as his jaw, and how much narrower it gets half way up, as a share.
SLIM = {21: .05}
# How much of the shading in the photograph of a neck stays, as the game has light of its own.
SHADED = .25
# How much of the bags under his eyes, of the shade in their hollows and of the creases of his face is taken off the photographs. Only a touch: more of it, or
# any smoothing of the shape, and they look like wax.
YOUNG = dict(bags=.50, hollow=.15, face=.12, folds=.65)
# The folds from the wings of the nose past the corners of the mouth, on the left half of the sheet, in dots: a line and how far it reaches. They make a man of 25 look 40.
FOLDS, REACH = ((944, 706), (908, 748), (878, 800), (868, 856), (884, 916)), 34
# Who has a beard. The others are shaved: how much of the grey that stubble leaves on their lips and chins is taken off.
BEARDS, SHAVED = {20, 22, 23, 32}, .45
# Nobody has dreadlocks, an afro or curls down to his neck, and hats leave nothing under them. Whose skull, ears and neck he has instead, and how light his hair is
# next to that man's, or None where his own hair stays on the picture.
HAIR = {0: (23, 1.3), 4: (2, 1), 5: (9, 1), 6: (34, 1.6), 8: (3, 1), 10: (34, 1), 12: (7, .7), 13: (35, 1), 14: (24, 1.7), 15: (21, 1), 16: (11, 1), 17: (36, .6), 18: (26, 1), 20: (36, .65), 25: (26, 1.5), 27: (22, 1), 28: (36, .7), 29: (9, 1), 30: (7, 1),
        31: (1, 1), 32: (35, 1)}
# Whose own hair or hat left its mark on his forehead, which then is that of the other man too, but for the lowest two fingers' breadth.
FRINGE = set(HAIR)
# Who has a haircut of his own, made here instead of by a photographer, and whose photograph lends the single strands. All else is his: the hairline, the
# colour, and the shape of his head under it.
CUT = {19: 24}
# The hairline of that cut on the left half of the sheet, in dots from the middle and from the top: forehead, temple, sideburn, around the ear, nape.
HAIRLINE = ((0, 274), (40, 279), (80, 293), (120, 307), (160, 315), (200, 319), (236, 328), (268, 349), (296, 384), (318, 424), (336, 460), (355, 513), (381, 560), (395, 620), (400, 687),
            (412, 702), (450, 702), (467, 640), (477, 607), (513, 594), (567, 604), (603, 640), (624, 693), (640, 747), (680, 780), (800, 787), (1024, 773))
# The library's men look blank or worried. At rest these are calm and sure of themselves, neither stern nor soft: lips closed, corners of the mouth a touch up, brows and lids
# as they are. CALMER are those who drew the inner ends of their brows up, and BRIGHTER is what single men need besides.
EASE = dict(EyeSquint=.08, MouthSmile=.12, MouthFrown=-.20, MouthPress=.08, JawOpen=-.075)
CALMER = dict.fromkeys((2, 10, 12, 23, 26, 32), dict(BrowInnerUp=-.22, BrowDown=.05))
BRIGHTER = {7: dict(MouthFrown=-.35, MouthStretch=-.25, BrowDown=.10), 27: dict(MouthFrown=-.40)}
# Men who are nobody of the library, and 12, 15, 19 and 28, who looked older than 26: whose skin they have, whose shape goes over that and by how much, and whose brows.
MIXED = {5: (11, 3, .7, 22), 8: (24, 11, .7, 3), 10: (2, 24, .7, 11), 12: (12, 21, .4, 12), 13: (26, 9, .7, 7), 14: (3, 29, .7, 24), 15: (15, 26, .55, 15), 16: (9, 0, .7, 26), 17: (29, 36, .5, 36), 19: (19, 24, .3, 24), 20: (22, 7, .7, 36), 25: (21, 18, .7, 6),
         27: (4, 36, .6, 22), 28: (28, 29, .6, 28), 30: (12, 6, .7, 4), 31: (29, 21, .7, 19), 32: (23, 26, .7, 9)}
# What the game mixes, as shares of the library's own expressions. A name without a side stands for both.
EXPRESSIONS = dict(
    Blink=dict(EyeBlink=1),
    Strain=dict(BrowDown=.7, EyeSquint=.7, CheekSquint=.5, NoseSneer=.6, MouthStretch=.5, MouthUpperUp=.35, MouthLowerDown=.45, JawOpen=.10),
    Joy=dict(MouthSmile=.85, CheekSquint=.7, EyeSquint=.4, BrowOuterUp=.3, MouthUpperUp=.25, MouthLowerDown=.2, JawOpen=.35),
    Grief=dict(BrowInnerUp=.9, BrowDown=.25, MouthFrown=.7, MouthShrugLower=.35, EyeSquint=.2, MouthPress=.3))


@cache
def seat():
    """What a head stands on: the first body with its skin, joints and weights, and the edge of its collar."""
    him = footballer.build(0, fine=False)
    return him.p, *him.skin, him.collar


@cache
def follows():
    """How far the edge of the collar follows the bones that a head knows: chest, neck and head. What it owes to the shoulders goes to the chest."""
    shirt, ring = next(q for q in footballer.build(0, fine=False).parts if q.slot == "Shirt"), seat()[4][0]
    w = nearest(ring, shirt.v, shirt.w, 2)
    neck, head = (w[:, rig.BONES.index(b)] / w.sum(1) for b in ("Neck", "Head"))
    out = np.zeros_like(w)
    for bone, share in (("Chest", 1 - neck - head), ("Neck", neck), ("Head", head)):
        out[:, rig.BONES.index(bone)] = share
    return out


def where(number):
    """The folder with the photograph of a man, or of the one whose skin a mixed man has."""
    return SOURCES / "rocketbox" / (MEN | LENDERS)[MIXED[number][0] if number in MIXED else number][0]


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
    for face, shares in (EXPRESSIONS | dict(Rest=EASE | CALMER.get(number, {}) | BRIGHTER.get(number, {}))).items():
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


def barber(up, back):
    """How far each place of the sheet is inside the hairline of a cut, in dots, and how much of the skin its hair hides, 0 to 1: all of it on top, little at
    the ears and the nape, half at the sideburns. up is how high a place is above the eyes and back how far behind the ears, in metres."""
    from PIL import ImageDraw
    from scipy.ndimage import distance_transform_edt, gaussian_filter
    tall, wide = up.shape
    size = WIDE // wide
    line = [(1024 - x, y) for x, y in HAIRLINE] + [(0, -200), (2048, -200)] + [(1024 + x, y) for x, y in HAIRLINE[::-1]]
    shape = Image.new("L", (wide * 4, tall * 4))
    ImageDraw.Draw(shape).polygon([(x * 4 / size, y * 4 / size) for x, y in line], fill=1)
    inside = np.pad(np.asarray(shape), 200, "edge")
    far = gaussian_filter(distance_transform_edt(inside) - distance_transform_edt(1 - inside), 6)[200:-200, 200:-200]
    return far.reshape(tall, 4, wide, 4).mean((1, 3)) * size / 4, .10 + .90 * ramp(-.010, .054, up + .020 * ramp(.02, .10, back) + .040 * ramp(.004, -.016, back))


def trimmed(number, light, relief, gloss, mask, cut):
    """Lays the hair of a cut on his pictures. Returns them, and where hair is."""
    from textures import soft
    far, dense = cut
    # The strands of the other photograph without its colour, moved down and to the middle a little: his hairline is higher, and nothing grows on his forehead.
    folder, down, middle, half = where(CUT[number]), 48, 120, WIDE // 2
    move = lambda a: np.concatenate((np.repeat(a[:1], down, 0), np.concatenate((a[:, :middle], a[:, :half - middle], a[:, half + middle:], a[:, -middle:]), 1)[:-down]))
    his = linear(laid_out(folder, "head_color"))
    level = his.mean(2)
    grown = ramp(.70, .45, soft(level, 2) / complexion(his).mean()) * (level > .002)
    fine = move(np.clip(level / among(his, grown + 1e-4, 18).mean(2), .3, 2.2) * grown + 1 - grown)
    strand = np.median(light[(far > 40) & (mask > .8)], 0)
    own = light.mean(2)
    stubble = np.clip(own / np.maximum(soft(own, 8), 1e-3), .5, 1.6)
    # Where it is short his skin shines through, all in the one colour of his hair.
    bare = np.maximum(np.stack([soft(light[..., k], 24) for k in range(3)], 2), 1e-3)
    hair = np.exp(np.log(bare) * (1 - dense[..., None]) + np.log(strand) * dense[..., None]) * (fine ** dense * stubble ** (1 - dense))[..., None]
    edge = ramp(-10, 24, far + 16 * np.clip(1 - fine, -.1, 1) * dense)
    # No pale strands where the hair is thin at its edge.
    hair *= (1 - np.clip(fine - 1, 0, 1) * ramp(40, 0, far))[..., None]
    put = edge[..., None]
    relief = relief * (1 - put * dense[..., None]) + move(laid_out(folder, "head_normal")) * put * dense[..., None]
    zone = ramp(-12, 0, far)
    return light * (1 - put) + hair * put, relief, gloss * (1 - put), mask * (1 - zone) + edge * ramp(0, .7, dense) * zone


def sheets(number, folder, places, strands, neck, cut=None):
    """The textures of one man. places: where on the sheet hair can grow, where the head is another man's, the hollows of the
    eyes, the bags under them, the rest of the face, the nose, and the brows with the skin around them, each 0 to 1. neck: see throat()."""
    from textures import OUT, soft
    hair, foreign, hollow, bags, face, nose, brow = places
    colour = laid_out(folder, "head_color")
    light = linear(colour)
    skin = complexion(light)
    red, blue = ((warm / own) ** (1 - HUE) for warm, own in zip(WARM, (skin[0] / skin[1], skin[1] / skin[2])))
    tone = np.array([red, 1, 1 / blue])
    tone *= (skin @ (.2126, .7152, .0722)) / ((skin * tone) @ (.2126, .7152, .0722))
    light, skin = light * tone.astype(np.float32), skin * tone
    relief, gloss = laid_out(folder, "head_normal"), laid_out(folder, "head_specular").mean(2, keepdims=True)
    flat = np.float32((.5, .5, 1))
    if number in MIXED:
        # The brows of another man, on skin as light as that around them here.
        folder, share = where(MIXED[number][3]), brow[..., None]
        his = linear(laid_out(folder, "head_color"))
        plain = [ramp(.55, .75, soft(q.mean(2), 2) / complexion(q).mean()) * face + 1e-4 for q in (light, his)]
        light = light * (1 - share) + his * among(light, plain[0], 40) / np.maximum(among(his, plain[1], 40), 1e-3) * share
        relief = relief * (1 - share) + laid_out(folder, "head_normal") * share
        gloss = gloss * (1 - share) + laid_out(folder, "head_specular").mean(2, keepdims=True) * share
    other, tint = HAIR.get(number, (0, None))
    if tint:
        # The other man's photograph, with skin like his own.
        folder, share = where(other), foreign[..., None]
        his = linear(laid_out(folder, "head_color"))
        its = complexion(his)
        grown = (hair * ramp(.62, .34, soft(his.mean(2), 2) / its.mean()))[..., None]
        # Thin hair takes the hue of the skin that shines through it.
        hue = skin / its / (skin / its).mean()
        light = light * (1 - share) + his * (skin / its * (1 - grown) + tint * hue * grown) * share
        relief = relief * (1 - share) + laid_out(folder, "head_normal") * share
        gloss = gloss * (1 - share) + laid_out(folder, "head_specular").mean(2, keepdims=True) * share
    # Hair is darker than the skin around it, or yellower where it is fair.
    level = soft(light.mean(2), 2) / skin.mean()
    warm = soft(light[..., 0], 2) / np.maximum(soft(light[..., 2], 2), 1e-3) / (skin[0] / skin[2])
    dark = ramp(.62, .34, level)
    mask = np.maximum(hair * np.maximum(dark, ramp(1.15, 1.5, warm)), dark * (1 - hair) * .9)
    if cut is not None:
        light, relief, gloss, mask = trimmed(number, light, relief, gloss, mask, cut)
    if NOSES.get(number, (0, 0))[1]:
        # A nose that is lighter and redder than the skin around it looks larger than it is.
        plain = np.clip(1 - 1.6 * mask, 0, 1) * ramp(.25, .45, level) + 1e-4
        ratio = np.clip(among(light, face * plain, 60) / among(light, nose * plain + 1e-4, 14), .55, 1.15)
        light = light * (1 + (ratio ** NOSES[number][1] - 1) * nose[..., None])
    # A little younger: what is a crease or a bag, larger than a pore and smaller than a cheek, is a little less deep.
    clear = np.clip(1 - 1.6 * mask, 0, 1) * ramp(.35, .55, level)
    fine, wide = (np.maximum(among(light, clear + 1e-4, r).mean(2), 1e-3) for r in (6, 55))
    y, x = np.mgrid[:HIGH, :WIDE].astype(np.float32)
    young = np.maximum.reduce([YOUNG["face"] * face, YOUNG["bags"] * bags, YOUNG["hollow"] * hollow, YOUNG["folds"] * folds(x, y)]) * clear
    light = light * (np.clip(wide / fine, 1, 1.5) ** young)[..., None]
    relief[..., :2] -= np.stack([soft(relief[..., k] - .5, 5) for k in (0, 1)], 2) * young[..., None]
    if number not in BEARDS:
        # Around the mouth down to the jaw, without the lips, he gets the colour of his cheeks, and the single hairs grow fainter.
        jowl = ramp(1.15, .75, np.hypot((x - 1024) / 330, (y - 900) / 240)) * ramp(722, 752, y) * ramp(.85, 1.15, np.hypot((x - 1024) / 138, (y - 826) / 46))
        plain = ramp(.10, .30, level) + 1e-4
        level = np.maximum(among(light, jowl * plain + 1e-4, 26), 1e-3)
        aim = complexion(light) * np.float32((1.0, .97, .97))
        fresh = aim * (level / aim) ** (1 - SHAVED) * np.where(light < level, np.maximum(light / level, 1e-3) ** .6, light / level)
        light = light * (1 - jowl[..., None]) + fresh * jowl[..., None]
        mask = mask * (1 - jowl)
    # The flash of the photographs left white glints on dark hair.
    grey = light.mean(2)
    glint = np.maximum(grey / np.maximum(1.5 * soft(grey, 14), 1e-3), 1)
    light = light * (glint ** (-.65 * hair * mask))[..., None]
    grown = light[(hair > .9) & (mask > .6)]
    strand = np.median(grown, 0) if len(grown) > 500 else skin * .2
    # Where hair thins out into skin the photographs turn orange or violet. There it takes a hue between the two.
    lum = light @ np.float32((.2126, .7152, .0722))
    hue = lambda c: np.float32(c / (c @ (.2126, .7152, .0722)))
    between = (hue(skin) * (1 - mask[..., None]) + hue(strand) * mask[..., None]) * lum[..., None]
    share = (.8 * hair * ramp(.02, .15, mask) * ramp(1, .8, mask))[..., None]
    light = light * (1 - share) + between * share
    # Plain skin is never quite even.
    random = np.random.default_rng(number)
    uneven = sum(a * soft(random.standard_normal((PATCH, PATCH)).astype(np.float32), s) * 2 * s for a, s in ((.030, 1), (.035, 3), (.035, 8)))[..., None]
    light, relief, gloss, mask = necked(number, light, relief, gloss, mask, hair, neck)
    colour = display(light)
    colour[-PATCH:, -PATCH:] = display(skin * (1 + uneven * (1, 1.25, 1.35)))
    colour[-PATCH:, -2 * PATCH:-PATCH] = display(strand)
    sheet = np.concatenate((colour, mask[..., None]), 2)
    Image.fromarray((np.clip(sheet, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / f"head{number}.webp", quality=90, method=6, exact=True)
    relief[-PATCH:, -PATCH:], gloss[-PATCH:, -PATCH:] = flat, np.median(gloss[640:760, 720:840])
    half = np.concatenate((relief[..., :2], np.clip(gloss * 4, 0, 1)), 2).reshape(HIGH // 2, 2, WIDE // 2, 2, 3).mean((1, 3))
    Image.fromarray((np.clip(half, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / f"head{number}_relief.webp", lossless=True, method=6)
    if strands:
        picture(folder, "opacity_color", (1024, 1024)).convert("RGBA").save(OUT / f"head{number}_hair.webp", quality=88, method=6, exact=True)


def necked(number, light, relief, gloss, mask, hair, neck):
    """The skin of the neck in the colour of his lower face and as fine as that of his cheeks. Nothing above the jaw changes.
    neck: fields on the sheet, see throat()."""
    from textures import soft
    skin, much, bare = complexion(light), neck["neck"].copy(), neck["bare"]
    # The inside of the mouth lies below the neck, in the corner.
    much[CORNER[1]:, :CORNER[0]] = 0
    grey = light.mean(2)
    rough = np.sqrt(np.maximum(soft((grey - soft(grey, 3)) ** 2, 9), 0)) / np.maximum(soft(grey, 9), 1e-3)
    level = soft(grey, 2) / skin.mean()
    # Beards are rough and dark. On very dark skin the photographs are rough everywhere, and none of these men has a beard under his jaw.
    flat, bright = 1, skin.mean() > .10
    beard = soft(ramp(.07, .15, rough) * ramp(.72, .42, soft(grey, 9) / skin.mean()) * neck["beard"] * (1 - bare) * bright, 5)

    def kept(level):
        """What stays as it is: beard and hair, with a finger's breadth around them. Returns also the hair alone."""
        # Hair is rough and a shadow is smooth, which very dark skin does not show.
        grown = np.maximum(hair, neck["roots"] * ramp(.05, .10, rough) * bright) * ramp(.80, .50, level) * (1 - bare)
        grown[:HIGH // 3] = 0
        return np.maximum(beard, np.clip(2.5 * soft(grown, 10 if bright else 22), 0, 1)), grown
    keep, grown = kept(level)
    clear = np.clip(1 - 1.5 * keep, 0, 1)
    # The colour of the lower face goes on over the neck: near the jaw that of the jaw beside it, further away that of all of it.
    source = neck["cheek"] * clear * ramp(.25, .40, level)
    near = [(r, r ** -.8 * 30) for r in (30, 60, 120, 240, 480)]
    total = sum(a * soft(source, r) for r, a in near)
    goal = np.stack([sum(a * soft(light[..., k] * source, r) for r, a in near) / np.maximum(total, 1e-7) for k in range(3)], 2)
    # Photographs turn red and dark towards the edge of the jaw, so that most of the hue comes from the cheeks, and below the jaw it gets lighter again.
    height = goal.mean(2)[..., None]
    goal = (goal / height * .2 + skin / skin.mean() * .8) * height * (1 + (.28 if bright else .05) * np.clip(soft(much, 30), 0, 1)[..., None] ** 2)
    # The skin between the lowest hairs changes like that below them, and they with it.
    between = (1 - np.clip(2 * grown, 0, 1)) * ramp(.45, .65, level) + 1e-5
    trust = np.clip(3 * soft(between, 13), 0, 1)[..., None] * neck["low"][..., None]
    light = light * (1 + trust * (np.clip(goal / np.maximum(among(light, between, 13), 1e-3), .75, 1.3) - 1))
    # Dark is what is darker than the skin right there.
    keep, grown = kept(soft(grey, 2) / goal.mean(2))
    clear = np.clip(1 - 1.5 * keep, 0, 1)
    photo = light * (1 - bare[..., None]) + goal * bare[..., None]
    there = clear * np.minimum(1, much * 2) + 1e-4
    own = among(photo, there, 13)
    shade = np.clip(own.mean(2) / np.maximum(among(photo, there, 200).mean(2), 1e-3), .4, 1.25)[..., None] ** SHADED
    smooth = goal * shade
    fine = np.clip(photo / np.maximum(own, 1e-3), .3, 1.8)
    # Pores: those of his cheek, drawn anew by noise with the same grain, wherever the photograph is smoother than that.
    area = slice(640, 760), slice(720, 840)
    window = np.hanning(120)[:, None] * np.hanning(120)[None]
    noise = np.fft.rfft2(np.random.default_rng(number).standard_normal((HIGH, WIDE)))

    def grain(picture, r):
        """Fine detail of the cheek, and how strong it is there."""
        bit = picture[area] - soft(picture[area], r)
        bit = (bit - bit.mean()) * window
        spread_ = np.zeros((HIGH, WIDE))
        spread_[:120, :120] = bit
        out = np.fft.irfft2(np.fft.rfft2(spread_) * noise, (HIGH, WIDE))
        size = np.sqrt((bit ** 2).sum() / (window ** 2).sum())
        return out / out.std() * size, size
    ratio = light / np.maximum(among(light, np.ones_like(grey), 5), 1e-3)
    tone, size = grain(ratio.mean(2), 5)
    has = soft((fine.mean(2) - soft(fine.mean(2), 5)) ** 2, 12)
    lack = np.sqrt(np.clip(1 - has / size ** 2, 0, 1))
    fine = fine * (1 + np.clip(tone * lack, -.35, .35))[..., None]
    mine = smooth * fine
    # The lowest stubble on a nape shone orange. It gets the hue of the skin. Where long hair was taken off this goes higher, and the relief of its shade goes too.
    edge = (np.maximum(.7 * neck["low"], neck["nape"] * (number in HAIR)) * ramp(.95, 1.25, light[..., 0] / np.maximum(light[..., 2], 1e-4) / (goal[..., 0] / goal[..., 2])))[..., None]
    light = light * (1 - edge) + goal * (light.mean(2) / goal.mean(2))[..., None] * edge
    if number in HAIR:
        flat = 1 - .8 * neck["nape"]
    amount = (much * (1 - keep))[..., None]
    light = light * (1 - amount) + mine * amount
    mask = mask * (1 - much) + np.minimum(mask, np.maximum(keep, grown)) * much
    # The same for its relief, and the light hint of what lies under the skin.
    relief = relief.copy()
    flat = flat * (1 - bare)
    for k in (0, 1):
        some, size = grain(relief[..., k], 5)
        whole = (relief[..., k] - .5) * flat
        has = soft((whole - soft(whole, 5)) ** 2, 12)
        whole = whole + some * np.sqrt(np.clip(1 - has / size ** 2, 0, 1)) + (.5 * neck["lift"] if k else 0)
        relief[..., k] = relief[..., k] * (1 - much) + (.5 + np.clip(whole, -.45, .45)) * much
    even = np.median(gloss[area])
    gloss = gloss * (1 - much[..., None]) + even * .8 * (1 + 2 * np.clip(tone, -.2, .2))[..., None] * much[..., None]
    return light, relief, gloss, mask


def throat(face, balls, chin, front, over, own):
    """What sheets() has to know of a neck, as pictures of the sheet: where it is, where the lower face is that lends its colour, and how far its
    muscles, the Adam's apple and the light from above turn its relief. own: whether the hair is another man's and ends higher."""
    v, out = face.v, normals(face.v, face.faces)
    level = np.mean([c[2] for c, _ in balls])
    x, back, z = np.abs(v[:, 0]), front - v[:, 1], v[:, 2]
    jaw = np.interp(back, (0, .03, .085, .100, .115, .135, .20), (chin - .002, chin + .003, chin + .022, chin + .042, level - .064, level - .055, level - .035))
    neck = ramp(jaw + .003, jaw - .009, z)
    lips = ramp(.036, .028, x) * ramp(chin + .010, chin + .018, z)
    cheek = (1 - neck) * ramp(.095, .080, back) * ramp(level - .014, level - .030, z) * (1 - lips)
    # A throat slopes away under the chin and sees only the grass. Part of that slope is taken out of its light.
    tilt = np.degrees(np.arcsin(np.clip(-out[:, 2], -1, 1)))
    lift = np.clip((tilt - 12) * .8, 0, 24) * ramp(68, 48, tilt) * neck * ramp(-.008, .002, over)
    beard = ramp(.105, .090, back) * ramp(chin - .045, chin - .025, z)
    nape = ramp(.10, .13, back) * ramp(level - .005, level - .025, z)
    behind = ramp(.095, .115, back)
    roots = behind * (ramp(level - .094, level - .080, z) if own else ramp(level - .115, level - .100, z))
    return dict(roots=roots, low=behind * neck, neck=neck, cheek=cheek, lift=np.sin(np.radians(lift)), beard=beard, nape=nape)


def on_sheet(uv, mouth):
    """Where a corner lies on the sheet of the game."""
    x, y = uv[0] * WIDE, (1 - uv[1]) * WIDE
    if mouth:
        # A quarter turn to the left: what was to the right is on top now.
        left, top, right, bottom = MOUTH
        x, y = (y - top) * SHRUNK, HIGH - (right - left) * SHRUNK + (right - x) * SHRUNK
    return x / WIDE, 1 - y / HIGH


def proportioned(number, v, eyes, chin):
    """Takes his face to the proportions of real ones. The eyes only move, as a ball stays a ball, and chin and neck stay where they are, so that he loses
    these few millimetres at the crown."""
    centres = np.array([ball(v[np.unique([i for f in q for i in f[1]])])[0] for q in eyes])
    middle, apart = centres.mean(0), np.abs(centres[:, 0]).mean()
    x, y, z = v[:, 0], v[:, 1] - middle[1], v[:, 2] - middle[2]
    low = chin - middle[2]
    much = NARROW * ramp(low - .045, low - .005, z) + JAWS.get(number, 0) * ramp(low - .030, low, z) * ramp(-.030, -.065, z) * ramp(.030, .050, np.abs(x))
    eye = ramp(.030, .021, np.hypot(np.abs(x) - apart, 1.2 * z)) * ramp(-.030, -.020, y)
    out = v.copy()
    out[:, 0] -= much * (x * (1 - eye) + np.sign(x) * apart * eye)
    out[:, 2] += SHORT * np.clip(-.008 - z, 0, .050) - SHORT * .050
    return out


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


def scalp(v, chin, soft=6, middle=None):
    """Where the hair of a head grows, 0 to 1, by the angle from straight ahead and the height above the eyes in millimetres. Generous: colour decides."""
    eyes = chin + .118
    at = np.degrees(np.abs(np.arctan2(v[:, 0], v[:, 1] - (v[:, 1].mean() if middle is None else middle))))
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
    skin, eyes = own[0], [q for q in own[1:] if len(q) == 126 and min(c[0] for f in q for c in f[2]) > .12][:2]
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
    if number not in HAIR:
        v[:, 1] += middle(body[np.unique([i for f in body_faces for i in f])]) - middle(v[used])
    if number in NOSES:
        level = np.mean([c[2] for c, _ in balls]) + lift
        v = nosed(v, used, level, NOSES[number][0])
    # How far his lids have to come down, as a share of a blink.
    who, places = unwrapped(skin)
    lids = [who[np.argmin(((places * WIDE - (x, WIDE - y)) ** 2).sum(1))] for x, y in LIDS]
    gap = lambda q: q[lids[0], 2] - q[lids[1], 2]
    down = (gap(v) - OPEN - LIKE * (gap(v) - .0112)) / -gap(moves["Blink"])
    calm, moves = moves["Rest"], {k: x for k, x in moves.items() if k != "Rest"} | dict(Blink=moves["Blink"] * (1 - down))
    v = v + down * (moves["Blink"] / (1 - down)) + calm
    # The folds beside his mouth are shallower, in his shape as in his picture.
    much = np.zeros(len(v))
    much[who] = folds(places[:, 0] * WIDE, (1 - places[:, 1]) * WIDE)
    v = smooth(v, [f[1] for f in skin], 3, much * .6)
    if number in MIXED:
        v, moves = blended(v, skin, eyes, moves, used, *MIXED[number][1:3])
    return v, skin, eyes, strands, moves, used, front[np.argmin(v[front, 2])]


def folds(x, y):
    """Where the folds beside the mouth lie on the sheet, 0 to 1."""
    x, far = WIDE / 2 - np.abs(x - WIDE / 2), 1e9
    for (a, b), (c, d) in zip(FOLDS, FOLDS[1:]):
        t = np.clip(((x - a) * (c - a) + (y - b) * (d - b)) / ((c - a) ** 2 + (d - b) ** 2), 0, 1)
        far = np.minimum(far, np.hypot(x - a - t * (c - a), y - b - t * (d - b)))
    return ramp(REACH * 1.6, REACH * .5, far)


def blended(v, skin, eyes, moves, used, other, share):
    """A man on his way to another: his shape and how his face moves. All sheets are laid out alike, so a place on the sheet is the same place of both."""
    from scipy.interpolate import LinearNDInterpolator, NearestNDInterpolator
    from scipy.spatial import cKDTree
    his, his_skin, his_eyes, _, his_moves, _, _ = settled(other)
    middle = lambda q, sides: np.mean([ball(q[np.unique([i for f in side for i in f[1]])])[0] for side in sides], 0)
    his = his + middle(v, eyes) - middle(his, his_eyes)
    who, places = unwrapped(skin)
    who, first = np.unique(who, return_index=True)
    places = places[first]
    their, at = unwrapped(his_skin)
    at, first = np.unique(np.round(at, 6), axis=0, return_index=True)
    their = their[first]
    # The inside of the mouth goes along with the lips.
    inner = np.setdiff1d(used, who)
    far, near = cKDTree(v[who]).query(v[inner], 12)
    pull = np.exp(-(far / .008) ** 2) + 1e-9
    pull /= pull.sum(1, keepdims=True)

    def on_way(own, theirs):
        there = LinearNDInterpolator(at, theirs[their])(places)
        there = np.where(np.isnan(there), NearestNDInterpolator(at, theirs[their])(places), there)
        out, shift = own.copy(), share * (there - own[who])
        out[who] += shift
        out[inner] += (shift[near] * pull[..., None]).sum(1)
        return out
    return on_way(v, his), {k: on_way(moves[k], his_moves[k]) for k in moves}


def unwrapped(faces):
    """Vertices and their places on the sheet, without the inside of the mouth. Those on a seam come once for each place."""
    inside, first = mouthed(faces), {}
    for f in faces:
        if id(f) not in inside:
            for i, c in zip(f[1], f[2]):
                first.setdefault(i, []).append(c)
    return np.array([i for i in first for _ in first[i]]), np.array([c for i in first for c in first[i]])


def nose_tip(v, used, level):
    near = used[(np.abs(v[used, 0]) < .008) & (np.abs(v[used, 2] - level + .040) < .020)]
    return v[near[np.argmax(v[near, 1])]]


def nosed(v, used, level, share):
    """The same nose with a tip that is smaller and rounder, narrower wings, and nostrils that arch up a little beside it, not all in one line with it."""
    tip = nose_tip(v, used, level)
    x, y, z = np.abs(v[:, 0]), v[:, 1] - tip[1], v[:, 2] - tip[2]
    much, out = share / .1, v.copy()
    wings = ramp(.032, .022, x) * ramp(-.031, -.022, y) * ramp(.020, .005, z) * ramp(-.017, -.010, z)
    end = ramp(-.013, -.004, y) * ramp(.013, .004, z) * ramp(-.013, -.006, z)
    out[:, 0] *= 1 - share * wings - .7 * share * end
    out[:, 1] -= .0016 * much * np.minimum((x / .011) ** 2, 1.6) * end
    below = ramp(.002, -.004, z) * ramp(-.016, -.010, z) * ramp(-.022, -.014, y)
    out[:, 2] += much * below * .0011 * ramp(.006, .015, x) * ramp(.026, .019, x)
    return np.where(np.isin(np.arange(len(v)), used)[:, None], out, v)


def mouthed(skin):
    """The faces of the inside of the mouth, by their place on the sheet."""
    return {id(f) for q in pieces(skin, lambda f: [(i, *np.round(c, 5)) for i, c in zip(f[1], f[2])])
            if np.mean([c for f in q for c in f[2]], 0)[0] < .17 and np.mean([c for f in q for c in f[2]], 0)[1] < .42 for f in q}


def reheaded(number, other):
    """Like settled, but with only the face of the man: his skull, his ears and his neck are those of the other one. Long hair hides these, and the library left
    them out. Its pictures of faces are laid out alike, so a place on the sheet is the same place of both. Returns also how far each vertex is the other's."""
    from scipy.interpolate import LinearNDInterpolator, NearestNDInterpolator
    from scipy.spatial import cKDTree
    own, own_skin, eyes, _, own_moves, _, own_tip = settled(number)
    v, skin, his_eyes, _, moves, used, _ = settled(other)
    # Under long hair a skull cannot be measured, so the eyes say where it is.
    middle = lambda q, sides: np.mean([ball(q[np.unique([i for f in side for i in f[1]])])[0] for side in sides], 0)
    level = middle(v, his_eyes)
    own = own + (0, level[1] - middle(own, eyes)[1], 0)

    who, places = unwrapped(own_skin)
    places, first = np.unique(np.round(places, 6), axis=0, return_index=True)
    who = who[first]
    his, at = unwrapped(skin)
    his, first = np.unique(his, return_index=True)
    at = at[first]

    def there(values):
        out = LinearNDInterpolator(places, values[who])(at)
        return np.where(np.isnan(out), NearestNDInterpolator(places, values[who])(at), out)
    low, face = own[own_tip, 2], there(own)
    around = np.degrees(np.abs(np.arctan2(v[his, 0], v[his, 1] - v[used, 1].mean())))
    share = (1 - scalp(v[his], level[2] - .118 - .020 * (number in FRINGE), 30, v[used, 1].mean())) * (ramp(96, 56, around) if number in FRINGE else ramp(84, 64, around)) * ramp(low - .060, low - .005, v[his, 2])
    # The inside of the mouth goes along with the lips.
    inner = np.setdiff1d(used, his)
    far, near = cKDTree(v[his]).query(v[inner], 12)
    pull = np.exp(-(far / .008) ** 2) + 1e-9
    pull /= pull.sum(1, keepdims=True)

    def merged(theirs, ours, mine):
        shift = (mine - theirs[his]) * share[:, None]
        out = theirs.copy()
        out[his] += shift
        out[inner] += (shift[near] * pull[..., None]).sum(1)
        return np.concatenate((out, ours))
    new = merged(v, own, face)
    foreign = np.zeros(len(new))
    foreign[his] = 1 - share
    eyes = [[(f[0], tuple(i + len(v) for i in f[1]), f[2]) for f in side] for side in eyes]
    tip = his[np.argmin(((new[his] - own[own_tip]) ** 2).sum(1))]
    return (new, skin, eyes, [], {k: merged(moves[k], own_moves[k], there(own_moves[k])) for k in moves}, used, tip), foreign


def build(number):
    p, body, body_faces, body_weights, (ring, up) = seat()
    tree = BVHTree.FromPolygons(body.tolist(), body_faces)

    def axis(z):
        share = (z - p["Neck"][2]) / (p["Head"][2] - p["Neck"][2])
        return np.array([0, p["Neck"][1] + (p["Head"][1] - p["Neck"][1]) * share, z])

    if number in HAIR:
        (v, skin, eyes, strands, moves, used, tip), foreign = reheaded(number, HAIR[number][0])
    else:
        v, skin, eyes, strands, moves, used, tip = settled(number)
        foreign = np.zeros(len(v))
    mouths, chin = mouthed(skin), v[tip, 2]
    v = proportioned(number, v, eyes, chin)
    corners = [[on_sheet(c, id(f) in mouths) for c in f[2]] for f in skin]
    lay = lambda x: spread(x, [c for f, c in zip(skin, corners) if id(f) not in mouths], [f[1] for f in skin if id(f) not in mouths], (WIDE // 4, HIGH // 4))
    balls = [ball(v[np.unique([i for f in q for i in f[1]])]) for q in eyes]
    cut = None
    if number in CUT:
        cut = barber(lay(v[:, 2] - np.mean([c[2] for c, _ in balls])), lay(v[used, 1].mean() - v[:, 1]))
        # It stands off his head by the length of the hair, and lies down towards its edges.
        spots = {i: c for f, q in zip(skin, corners) if id(f) not in mouths for i, c in zip(f[1], q)}
        at = tuple(np.clip((np.array([(1 - c[1], c[0]) for c in spots.values()]) * cut[0].shape).astype(int), 0, np.array(cut[0].shape) - 1).T)
        thick = .0065 * ramp(0, 90, cut[0][at]) * ramp(0, 1, cut[1][at])
        v[list(spots)] += normals(v, [f[1] for f in skin])[list(spots)] * thick[:, None]
    hollow, bags, face_ = features(v, balls, chin)
    x, z = np.abs(v[:, 0]), v[:, 2] - np.mean([c[2] for c, _ in balls])
    brows = ramp(.008, .014, x) * ramp(.062, .055, x) * ramp(.008, .013, z) * ramp(.036, .030, z)
    around = ramp(.066, .058, x) * ramp(.004, .010, z) * ramp(.046, .038, z)
    nose = ramp(.027, .017, x) * ramp(-.056, -.046, z) * ramp(.004, -.008, z) * ramp(-.004, .010, v[:, 1] - balls[0][0][1])
    line = np.mean([c[2] for c, _ in balls]) - .118 if number in HAIR else chin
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
    fade[used] = ramp(.040, .014, np.sqrt(((v[used][:, None] - v[rim][None]) ** 2).sum(2).min(1)))
    fade[len(v):] = 1
    size, count = len(v), len(rim)
    v = np.concatenate((v, skirt.reshape(-1, 3)))
    moves = {k: np.concatenate((d, np.zeros((RINGS * count, 3)))) for k, d in moves.items()}
    at = lambda k, i: rim[i % count] if k == 0 else size + (k - 1) * count + i % count
    lower = [(at(k, i + 1), at(k, i), at(k + 1, i), at(k + 1, i + 1)) for k in range(RINGS) for i in range(count)]
    # On the sheet it goes on under the picture of his neck, where that is empty. What shows above the collar gets most of the room.
    edges = {}
    for f, q in zip(skin, corners):
        for a in range(len(q)):
            b = (a + 1) % len(q)
            edges[f[1][a], f[1][b]], edges[f[1][b], f[1][a]] = (q[a], q[b]), (q[b], q[a])
    sides = [edges[rim[i], rim[(i + 1) % count]] for i in range(count)]
    room = lambda c, i: min(4000 * np.linalg.norm(skirt[-1, i] - v[rim[i]]), (CORNER[1] - 4 if abs(c[0] * WIDE - WIDE / 2) > 620 else HIGH - 5) - (1 - c[1]) * HIGH)
    deep = [min(room(sides[i][0], i), room(sides[i - 1][1], i)) for i in range(count)]
    under = lambda c, k, i: (c[0], c[1] - deep[i % count] * (1 - (1 - k / RINGS) ** 2) / HIGH)
    plain = [[under(sides[i][1], k, i + 1), under(sides[i][0], k, i), under(sides[i][0], k + 1, i), under(sides[i][1], k + 1, i + 1)] for k in range(RINGS) for i in range(count)]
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
    # The foot of the neck moves with the collar around it. Otherwise it comes over the edge when he turns his head or looks up.
    close = np.argmin(((v[:, None] - ring[None]) ** 2).sum(2), 1)
    foot = ramp(.042, .004, ((v - ring[close]) * up[close]).sum(1))[:, None]
    w = w * (1 - foot) + follows()[close] * foot

    triangles = [f[1] for f in skin]
    # The picture of the brows slides up with all the skin around and between them, but not the lids below. A frown slopes down to the nose, so their outer ends
    # move less.
    rise = STERN.get(number, CALM) * ramp(.004, .013, z) * ramp(.058, .028, z) * (.3 + .7 * ramp(.055, .020, x)) * ramp(.078, .060, x) * DOTS / HIGH
    calm = [q if id(f) in mouths else [(c[0], c[1] - rise[i]) for i, c in zip(f[1], q)] for f, q in zip(skin, corners)]
    face = Part("Head", v.copy(), triangles + lower, calm + plain, calm + plain, w.copy(), moves=moves)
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
    places = [lay(x) for x in (scalp(v, line), *(np.concatenate((x, more)) for x in (foreign, hollow * (1 - brows), bags, face_ * (1 - brows), nose, around)))]
    shown = [i for i, f in enumerate(face.faces) if below[list(f)].max() > -.024]
    face.faces, face.uv, face.sheet = ([x[i] for i in shown] for x in (face.faces, face.uv, face.sheet))
    compact(face)
    refine(face, .0125)
    close = np.argmin(((face.v[:, None] - ring[None]) ** 2).sum(2), 1)
    over = ((face.v - ring[close]) * up[close]).sum(1)
    neck = throat(face, balls, chin, v[tip, 1], over, number in HAIR)
    neck["bare"] = nearest(face.v, v[used], fade[used][:, None], 4)[:, 0]
    if number in SLIM:
        face.v[:, 0] *= 1 - SLIM[number] * neck["neck"] * ramp(.004, .026, over)
    sheet = [i for i, q in enumerate(face.uv) if not any(c[0] * WIDE < CORNER[0] and (1 - c[1]) * HIGH > CORNER[1] for c in q)]
    neck = {k: spread(x, [face.uv[i] for i in sheet], [face.faces[i] for i in sheet], (WIDE // 4, HIGH // 4)) for k, x in neck.items()}
    parts = [face, footballer.eyes(balls, v, triangles)]
    if strands:
        # Strands take light like the round head they lie on, not like the flat cards they are.
        centre = np.array([0, v[used, 1].mean(), chin + .13])
        locks = compact(Part("Strands", v.copy(), [f[1] for f in strands], [f[2] for f in strands], [f[2] for f in strands], np.tile(whole, (len(v), 1))))
        facing = locks.v - centre
        locks.facing = facing / np.linalg.norm(facing, axis=1, keepdims=True)
        parts.append(locks)
    return places, parts, {b: p[b] for b in ("Chest", "Neck", "Head", "HeadTop")}, cut, neck


def export(number):
    places, parts, p, cut, neck = build(number)
    whole = lambda x: np.asarray(Image.fromarray(x.astype(np.float32)).resize((WIDE, HIGH), Image.BILINEAR))
    sheets(number, where(number), [np.asarray(Image.fromarray((x * 255).astype(np.uint8)).resize((WIDE, HIGH), Image.BILINEAR), np.float32) / 255 for x in places],
           any(q.slot == "Strands" for q in parts), {k: whole(x) for k, x in neck.items()}, cut and [whole(x) for x in cut])
    slots = [s for s in SLOTS if any(q.slot == s for q in parts)]
    footballer.export(f"Head{number}", footballer.assemble(parts, p, slots, ["Chest", "Neck", "Head"], list(EXPRESSIONS))[0])


if __name__ == "__main__":
    chosen = [int(a) for a in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else []
    for number in chosen or sorted(MEN | MIXED):
        export(number)
