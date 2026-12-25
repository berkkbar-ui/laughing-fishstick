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

# Stature in metres, body build (muscle, weight, height, proportions), age (0 is 25 years), face and hair of each model. soft is how much the head has of
# a gentler one: see soften. They differ by eyes, nose, lips, length, skin and hair. None is rugged.
# 4 and 9 are goalkeepers: long sleeves and gloves.
FACES = [
    # Balanced: a long face with a straight nose and brown eyes whose outer corners hang a little.
    dict(tall=1.80, build=(.74, .40, .52, .55), age=.08, race=dict(caucasian=.8, african=.2), hair="quiff", soft=.35,
         bones=dict(lean=.6, chin=1, bridge=2.5, hump=.5, nose=1.5, cheek=.5),
         eyes=dict(apart=-.15, outer=-.45, inner=.2, long=.3, hood=.25, deep=-.3), brow=dict(up=0, tilt=-1.5, arch=.2),
         mouth=(.15, .26, .3, .15, .1, .5), mood=dict(smile=.12, left=.12), face={"nose/nose-point-up": .15}),
    # Balanced: broad cheekbones, a wide nose with a low bridge, full lips, large eyes set wide.
    dict(tall=1.84, build=(.80, .36, .58, .55), age=.06, race=dict(african=.95, caucasian=.05), hair="fade", soft=.35,
         bones=dict(lean=-.7, cheek=1.5, jaw=1, bridge=-1, wings=2, wide=2, temple=1, long=-1),
         eyes=dict(size=.5, apart=.65, open=.1, outer=.2, deep=1.2), brow=dict(up=1.5, tilt=-.5, arch=.6),
         mouth=(0, .48, .52, .3, .2, 0), mood=dict(calm=.10, smile=.10), face={}),
    # Soft: a smooth, round face with a short nose and narrow eyes that rise outwards.
    dict(tall=1.73, build=(.62, .36, .40, .55), age=.03, race=dict(asian=.9, caucasian=.1), hair="parted", soft=.40,
         bones=dict(lean=-.5, cheek=2, jaw=.5, bridge=-.5, nose=-2, long=-4, slim=-3),
         eyes=dict(size=-.1, apart=.25, outer=.55, inner=-.3, open=-.3, fold=-.6, deep=.5), brow=dict(up=2, tilt=.3, arch=0),
         mouth=(-.35, .36, .34, .25, .15, .4), mood=dict(smile=.14), face={"head/head-fat-decr": .6}),
    # Balanced: a broad face with a cleft chin, a straight, strong nose and calm, grey eyes under straight brows.
    dict(tall=1.89, build=(.92, .50, .64, .55), age=.10, race=dict(caucasian=1), hair="crop", soft=.40,
         bones=dict(lean=.7, jaw=1.5, corner=1, chinwide=1.5, temple=1, hump=1, bridge=1.5, thick=1, wings=1),
         eyes=dict(size=-.2, open=-.1, hood=.3, deep=-.8), brow=dict(up=-.4, tilt=-.5, arch=-.2),
         mouth=(.25, .04, .12, 0, 0, .3), mood=dict(calm=.14, right=.12), face={"chin/chin-cleft-incr": .35}),
    # Balanced: a keeper with a lean, long face, an aquiline nose and narrow eyes that stand close.
    dict(tall=1.88, build=(.76, .40, .78, .55), age=.08, race=dict(caucasian=.9, asian=.1), hair="swept", keeper=True, soft=.30,
         bones=dict(lean=-.6, corner=-1, chin=1.5, hump=2, nose=2, bridge=2, cheek=1.5, long=5, slim=1),
         eyes=dict(apart=-.65, long=.2, open=-.4, outer=.15, deep=-.6), brow=dict(up=-.2, tilt=.3, arch=.2),
         mouth=(-.05, .08, .18, 0, .05, .6), mood=dict(smile=.08, left=.18), face={"nose/nose-curve-convex": .15}),
    # Soft: a light, narrow face with a small chin and big, open eyes under arched brows.
    dict(tall=1.78, build=(.66, .30, .50, .55), age=.02, race=dict(african=.55, caucasian=.45), hair="afro", soft=.45,
         bones=dict(lean=.5, cheek=1.5, jaw=-1, corner=-1, chinwide=-1, wide=2, long=-1, slim=1),
         eyes=dict(size=.6, open=.2, outer=.35, long=.2, deep=1), brow=dict(up=2.2, tilt=0, arch=.8),
         mouth=(-.25, .44, .48, .3, .2, .4), mood=dict(smile=.12, wide=.15), face={}),
    # Soft: a boyish face with a short, turned-up nose, ears that stand out and round, blue eyes.
    dict(tall=1.75, build=(.68, .38, .46, .55), age=.01, race=dict(caucasian=.85, asian=.15), hair="crew", soft=.40,
         bones=dict(lean=-.7, nose=-2.5, jaw=.5, cheek=1, long=-2, slim=-2),
         eyes=dict(size=0, open=.4, long=-.4, apart=.1, outer=-.1, deep=.8), brow=dict(up=1, tilt=-1, arch=.4),
         mouth=(-.2, .22, .34, .1, .15, .8), mood=dict(smile=.18, wide=.12), face={"nose/nose-curve-concave": .30, "nose/nose-point-up": .30, "ears/*-ear-wing-incr": .30}),
    # Balanced: a round head with a broad nose, full lips and sleepy lids.
    dict(tall=1.82, build=(.94, .52, .56, .55), age=.06, race=dict(african=.80, asian=.20), hair="curls", soft=.35,
         bones=dict(lean=.4, jaw=1.5, wings=3, bridge=-.5, thick=1, temple=2, wide=3, cheek=1, long=-3, slim=-3),
         eyes=dict(size=.3, apart=.4, open=-.4, outer=-.3, hood=.6, bag=.2, deep=.4), brow=dict(up=.5, tilt=-1, arch=.2),
         mouth=(.25, .46, .46, .25, .2, .2), mood=dict(smile=.12, calm=.12), face={}),
    # Soft: fine features, a thin nose, a narrow chin and pale eyes that stand close.
    dict(tall=1.85, build=(.60, .30, .60, .55), age=.03, race=dict(caucasian=1), hair="swept", soft=.50,
         bones=dict(lean=.8, cheek=1.5, corner=-1, chinwide=-1, chin=1, thick=-1, wings=-1, bridge=2, nose=1, long=3, slim=2),
         eyes=dict(apart=-.4, size=.3, long=.3, outer=-.15, deep=-.4, fold=.5), brow=dict(up=.3, tilt=0, arch=.5),
         mouth=(.05, .02, .32, 0, .15, .5), mood=dict(smile=.10, right=.14), face={}),
    # Balanced: a keeper with high cheekbones, a clear chin and long eyes that rise outwards.
    dict(tall=1.92, build=(.82, .41, .72, .55), age=.08, race=dict(african=.8, caucasian=.2), hair="none", keeper=True, soft=.35,
         bones=dict(lean=-.4, cheek=2, jaw=1, chin=1.5, chinwide=.5, wings=1.5, bridge=1),
         eyes=dict(long=.8, outer=.55, inner=-.2, open=-.1, apart=.15, deep=0), brow=dict(up=.4, tilt=.4, arch=.3),
         mouth=(.3, .36, .36, .2, .15, .3), mood=dict(calm=.06, smile=.14), face={}),
    # Soft: eyes set wide with long lids, a small, soft nose and a broad mouth.
    dict(tall=1.77, build=(.78, .42, .48, .55), age=.03, race=dict(caucasian=.45, asian=.35, african=.2), hair="fringe", soft=.45,
         bones=dict(lean=-.6, cheek=1.5, jaw=.5, wings=1, wide=4, nose=-1, long=-3, slim=-2),
         eyes=dict(apart=.9, long=.6, open=.1, inner=-.4, outer=.15, deep=.7), brow=dict(up=1.2, tilt=0, arch=-.3),
         mouth=(.35, .2, .22, .15, .05, .7), mood=dict(smile=.16, left=.08), face={}),
    # Soft: a slender face with a slightly hooked nose and dark, dreamy eyes under full brows.
    dict(tall=1.83, build=(.72, .34, .56, .55), age=.05, race=dict(caucasian=.7, asian=.2, african=.1), hair="slick", soft=.45,
         bones=dict(lean=.5, hump=2, bridge=2, nose=1.5, chin=.5, corner=-.5),
         eyes=dict(size=.45, apart=-.3, outer=-.55, inner=.35, bag=.3, hood=.2, deep=-.4), brow=dict(up=0, tilt=-.5, arch=.6),
         mouth=(.05, .1, .12, .05, 0, 0), mood=dict(calm=.12, smile=.08), face={"nose/nose-point-down": .10}),
]
# What all of them have on top of the plain head: open eyes, soft lips with a clear edge and no fat under the skin.
FEATURES = {"nose/nose-point-up": .10, "head/head-fat-decr": .05, "nose/nose-width2-decr": .15, "mouth/mouth-cupidsbow-incr": .40, "mouth/mouth-scale-depth-decr": .20, "head/head-oval": .30, "chin/chin-triangle": .20,
            "eyebrows/eyebrows-trans-backward": .25, "cheek/*-cheek-volume-incr": .30}
# What a face says of its mouth: how wide it is, how full each lip and how high, and how far its corners turn up, in millimetres.
MOUTH = ("scale-horiz", "upperlip-volume", "lowerlip-volume", "upperlip-height", "lowerlip-height")
# What a face looks like while nothing happens, as shares of MakeHuman's expressions. No living face is blank.
MOODS = dict(smile={"mouth-corner-puller": 1, "eye-*-slit": .5}, wide={"eyebrows-*-up": 1}, calm={"eye-*-slit": 1}, left={"eyebrows-left-up": 1}, right={"eyebrows-right-up": 1})
# The plain head is an egg without bones. These points give it some: where they lie beside, before and above the middle between the eyes, how far they
# reach along the same axes, and which way they move the skin (outwards, forwards, up), all in millimetres. FACES says how many millimetres more or less a
# face has of each, and BONES how many they all have.
POINTS = dict(
    temple=[((60, -42, 48), (24, 34, 26), (1, 0, 0)), ((46, -22, 76), (22, 26, 18), (.5, .1, 0))],
    crown=[((0, -62, 116), (50, 60, 26), (0, 0, -1))],
    slope=[((0, 6, 62), (44, 22, 20), (0, -1, 0))],
    brow=[((25, 10, 17), (15, 14, 6.5), (.2, 1, 0)), ((0, 24, 15), (9, 12, 7), (0, .8, 0))],
    cheek=[((50, -10, -21), (15, 17, 8.5), (.7, .75, 0))],
    apple=[((34, 8, -33), (13, 13, 11), (.3, 1, 0))],
    beside=[((37, 2, -72), (11, 13, 13), (.6, .8, 0))],
    tear=[((28, 12, -17), (12, 10, 6), (0, 1, 0))],
    hollow=[((49, -16, -52), (13, 19, 14), (-1, -.35, 0))],
    jaw=[((58, -56, -62), (22, 34, 17), (1, 0, 0))],
    corner=[((52, -52, -96), (20, 26, 13), (1, 0, -.35))],
    under=[((34, -44, -122), (26, 32, 11), (-.5, 0, 1))],
    chin=[((0, 22, -106), (17, 13, 12), (0, 1, 0))],
    chinwide=[((16, 14, -107), (9, 12, 11), (1, .1, 0))],
    bridge=[((0, 26, -4), (7, 12, 11), (0, 1, 0)), ((0, 34, -22), (7, 12, 9), (0, .6, 0))],
    hump=[((0, 34, -17), (7, 12, 6.5), (0, 1, 0))],
    thick=[((8, 22, -16), (5, 9, 14), (1, 0, 0))],
    wings=[((17, 26, -47), (6.5, 9, 8), (1, 0, 0)), ((8, 42, -42), (6, 8, 7), (.5, 0, 0))],
    nose=[((0, 42, -46), (17, 17, 11), (0, .35, -1))],
    wide=[((26, 18, -72), (9, 10, 8), (1, -.25, 0))],
    smile=[((27, 16, -72), (9, 10, 8), (0, 0, 1))])
BONES = dict(temple=1.2, crown=-3, slope=1, brow=-.4, cheek=1, apple=2.4, beside=1.5, tear=1, jaw=1, corner=-1, under=3, chin=.5, bridge=1.5, smile=2.6, slim=2)
# What a face may say of its eyes, from -1 to 1, and the shapes of MakeHuman for more and for less of it: how large they are, how far apart, how high
# the inner and the outer corner lie, how long the slit is and how wide it opens, how high the fold of the upper lid runs and how far the skin over it
# hangs, and the bag under it. deep is in millimetres: how much further forward the eyes stand.
LIDS = dict(size=("scale-incr", "scale-decr"), apart=("trans-out", "trans-in"), inner=("corner1-up", "corner1-down"), outer=("corner2-up", "corner2-down"),
            long=("push2-out", "push2-in"), open=("height2-incr", "height2-decr"), fold=("eyefold-up", "eyefold-down"), hood=("eyefold-convex", "eyefold-concave"),
            bag=("bag-incr", "bag-decr"))
# How far the upper lid hangs over the eye at rest, as a share of a blink. A face may add its own as lid.
LID = 0
# How much larger all this is on the left than on the right.
UNEVEN = .05
LEVEL = dict(size=.58, open=.22, long=.60)
# The line of the eyebrows from the nose outwards, in metres beside and above the middle of the eye, and half the height of the strip they lie on. A face
# has its own higher (up), falling outwards or rising (tilt) or more arched (arch), in millimetres.
BROW = np.array([(-.0195, .0092), (-.0090, .0107), (.0030, .0120), (.0140, .0123), (.0230, .0109), (.0300, .0080)])
BROW_HIGH = .0075
# Lean, trained legs and arms on every body.
ATHLETE = {"legs/*-upperleg-muscle-incr": .6, "legs/*-lowerleg-muscle-incr": .55, "arms/*-upperarm-shoulder-muscle-incr": .3, "arms/*-lowerarm-muscle-incr": .3,
           "stomach/stomach-tone-incr": .5, "neck/neck-scale-horiz-incr": .22, "neck/neck-scale-vert-decr": .35,
           # The lids of the plain head open 8 mm and cut the iris off above and below. Real ones open 10 to 11 mm: see also LEVEL.
           "eyes/*-eye-height1-incr": .35, "mouth/mouth-angles-up": 0}
# The brow of the plain head stands 10 mm in front of the eyes. This far, in decimetres, they come forward with their lids.
EYES = .034
# How much larger the features are than those of the plain head, and by how many millimetres the cheeks, each side of the skull, the ears with the back of the
# head and the crown draw in: see gather.
FEATURE, SIDES, SKULL, DEPTH, CROWN = 1.055, 7, 6, 14, 9
# From the eyes downwards, where the face gets shorter, in millimetres below them, and by how many: the nose, the upper lip and the chin. Without it the part
# from the nose to the chin is far longer than that from the brows to the nose, and with it all three are about equal.
SHORTER = [(14, 44, 4), (50, 68, 3.5), (82, 120, 9)]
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

# Hair by height on the head (0 at the eyes, 1 at the crown) and from the back to the front, 0 to 1.
# Tight curls and hair that is cut short stand on the scalp: their length in metres.
CURLS = dict(
    fade=lambda h, front: .0010 + .0120 * ramp(.48, .64, h),
    afro=lambda h, front: .0050 + .0230 * ramp(.10, .60, h),
    curls=lambda h, front: .0015 + .0225 * ramp(.44, .60, h),
    crew=lambda h, front: .0018 + .0100 * ramp(.38, .62, h) * (.55 + .45 * front),
    crop=lambda h, front: .0025 + .0065 * ramp(.36, .62, h))
# Straight hair lies in locks: their length in metres, the way it is combed on top, and how steeply a lock leaves the scalp and ends, in radians.
# Hair parts in a star where the scalp faces against the comb: at the crown, or on no part of the scalp at all.
LOCKS = dict(
    fringe=(lambda h, front: .006 + .036 * ramp(.46, .74, h) * (1 - .55 * ramp(.86, .98, front)), (.35, .80, -.60), .42, -.25),
    slick=(lambda h, front: .006 + .054 * ramp(.42, .66, h), (.10, -.95, .10), .40, -.10),
    quiff=(lambda h, front: .006 + .036 * ramp(.48, .80, h) * (.40 + .60 * front), (.30, -.75, .60), .80, -.10),
    swept=(lambda h, front: .011 + .054 * ramp(.36, .66, h), (.70, -.45, .60), .60, -.05),
    parted=(lambda h, front: .009 + .050 * ramp(.42, .68, h) * (.65 + .35 * front), (-.72, -.45, .62), .70, -.05))
# How the barber fades the sides: the height at which no hair stands off the skin, and that from which it is full. Below lies a shadow of stubble, which runs
# out over four centimetres. Behind the ears all of it runs down to the nape.
FADES = dict(fade=(.22, .60), afro=(-.02, .28), curls=(.18, .54), crew=(.08, .52), crop=(.06, .44), fringe=(.12, .50), slick=(.18, .54), quiff=(.10, .50),
             swept=(-.22, .14), parted=(.00, .36), none=(-.90, -.40))


def full(style, h, front, lower=0):
    """How full the hair stands, 0 to 1, or how dense the stubble is that begins so much lower."""
    bare, thick = FADES[style]
    return ramp(bare - lower, thick - lower / 3, h + .42 * ramp(.62, .20, front))


def targets(spec):
    muscle, weight, height, ideal = spec["build"]
    out = human.macro(muscle, weight, height, ideal, spec["race"], age=spec["age"])
    lids = {k: LEVEL.get(k, 0) + spec["eyes"].get(k, 0) for k in LIDS}
    lids = {f"eyes/{s}-eye-{LIDS[k][x < 0]}": abs(x) * (1 + turn * UNEVEN) for k, x in lids.items() for s, turn in (("l", 1), ("r", -1))}
    lid = LID + spec["eyes"].get("lid", 0)
    lids |= {f"expression/units/{race}/eye-{side}-closure": share * lid for race, share in spec["race"].items() for side in ("left", "right")}
    *lips, _ = spec["mouth"]
    mouth = {f"mouth/mouth-{name}-{'incr' if x > 0 else 'decr'}": abs(x) for name, x in zip(MOUTH, lips)}
    for mood, share in spec["mood"].items():
        for name, value in MOODS[mood].items():
            for side in ("left", "right") if "*" in name else ("",):
                for race, part in spec["race"].items():
                    key = f"expression/units/{race}/{name.replace('*', side)}"
                    lids[key] = lids.get(key, 0) + part * share * value
    for name, value in {**ATHLETE, **FEATURES, **lids, **mouth, **spec["face"]}.items():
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


def soften(raw, spec):
    """Give the head this share of the difference between the plain man's and the plain woman's, which has a lighter brow and jaw. Only shapes change:
    both are laid on each other by their eyes and as large as each other."""
    him, her = (human.morph({f"macrodetails/{race}-{sex}-young": share for race, share in spec["race"].items()}) for sex in ("male", "female"))
    middle = lambda v: (human.joint(v, "l-eye") + human.joint(v, "r-eye")) / 2
    apart = lambda v: np.linalg.norm(human.joint(v, "l-eye") - human.joint(v, "r-eye"))
    head = ramp(human.joint(him, "neck")[1], middle(him)[1] - 1.0, him[:, 1])
    return raw + ((her - middle(her)) * apart(him) / apart(her) + middle(him) - him) * (head * spec["soft"])[:, None]


def sculpt(raw, bones, uneven):
    """Move the points of POINTS by so many millimetres, and the skin around them with them. long: how much further down the chin is. slim: how
    much narrower the face gets towards the chin, in hundredths. lean: how far the chin and the mouth stand to his left. No face is the same on both sides: uneven draws small differences besides."""
    v, eyes = human.axes(raw) * 1000, [human.axes(human.joint(raw, s)) * 1000 for s in ("l-eye", "r-eye")]
    at = v - np.mean(eyes, 0)
    way = np.zeros_like(v)
    for name, far in bones.items():
        for middle, reach, push in POINTS.get(name, ()):
            for side in (1, -1) if middle[0] else (1,):
                turn = np.array((side, 1, 1))
                way += (far + uneven.normal(0, .35)) * np.exp(-.5 * (((at - np.array(middle) * turn) / reach) ** 2).sum(1))[:, None] * np.array(push) * turn
    way[:, 0] -= at[:, 0] * bones["slim"] * .01 * ramp(-20, -90, at[:, 2]) * ramp(-150, -118, at[:, 2]) * ramp(-110, -60, at[:, 1])
    way[:, 0] += bones["lean"] * ramp(-35, -100, at[:, 2]) * ramp(-175, -120, at[:, 2]) * ramp(-75, -35, at[:, 1])
    way[:, 2] -= bones["long"] * ramp(-42, -108, at[:, 2]) * ramp(-175, -120, at[:, 2])
    # The lids stay on the eyes.
    way *= np.min([ramp(11, 24, np.linalg.norm(v - e, axis=1)) for e in eyes], 0)[:, None]
    return raw + np.stack((-way[:, 0], way[:, 2], way[:, 1]), 1) * .01


def gather(raw):
    """Eyes, nose and mouth grow by FEATURE, and the sides, the back and the top of the head draw in around them, so that the head stays as large as it was.
    The plain head is a ball on which they stand close together, with a wide, empty cheek between the eye and the ear."""
    neck = human.joint(raw, "neck")
    raw = neck + (raw - neck) * (1 + (FEATURE - 1) * ramp(0, .9, raw[:, 1] - neck[1]))[:, None]
    v = human.axes(raw) * 1000
    at = v - np.mean([human.axes(human.joint(raw, s)) * 1000 for s in ("l-eye", "r-eye")], 0)
    held, way = ramp(-190, -128, at[:, 2]), np.zeros_like(v)
    # Millimetres lost on the way from the first place to the second.
    lost = lambda x, start, end, far: far * np.clip((x - start) / (end - start), 0, 1)
    way[:, 0] = -np.sign(at[:, 0]) * lost(np.abs(at[:, 0]), 40, 74, SIDES + (SKULL - SIDES) * ramp(5, 60, at[:, 2]))
    way[:, 1] = lost(-at[:, 1], 6, 64, DEPTH)
    way[:, 2] = -lost(at[:, 2], 55, 125, CROWN) + sum(lost(-at[:, 2], start, end, far) for start, end, far in SHORTER)
    way *= held[:, None]
    return raw + np.stack((-way[:, 0], way[:, 2], way[:, 1]), 1) * .01


def figure(spec):
    """The vertices of a model in the space of the base mesh, as tall as they should be, and how much they grew for it."""
    shapes = targets(spec)
    raw, plain = soften(human.morph(shapes), spec), human.morph({k: x for k, x in shapes.items() if "-eye-" not in k})
    # A lid moved along the eye goes round the ball as it does on the plain head. Otherwise it would stand off at the corners.
    for side in ("l-eye", "r-eye"):
        middle = human.joint(raw, side)
        out, before = np.linalg.norm(raw - middle, axis=1), np.linalg.norm(plain - human.joint(plain, side), axis=1)
        raw = middle + (raw - middle) * (1 + (np.minimum(before / np.maximum(out, 1e-6), 1) - 1) * ramp(.22, .165, before))[:, None]
    stand = human.axes(raw[human.group_vertices("body")])[:, 2]
    grown = spec["tall"] / (stand.max() - stand.min())
    raw = sculpt(raw * grown, {k: BONES.get(k, 0) + (spec["bones"] | {"smile": spec["mouth"][-1]}).get(k, 0) for k in POINTS | {"long": 0, "slim": 0, "lean": 0}}, np.random.default_rng(FACES.index(spec)))
    for side in ("l-eye", "r-eye"):
        away = np.linalg.norm(raw - human.joint(raw, side), axis=1)
        raw = raw + ramp(.32, .17, away)[:, None] * (0, 0, EYES + spec["eyes"]["deep"] * .01)
    raw = gather(raw)
    # The shorter head has cost him some height.
    stand = human.axes(raw[human.group_vertices("body")])[:, 2]
    size = spec["tall"] / (stand.max() - stand.min())
    return raw * size, grown * size * FEATURE


class Part:
    """Vertices, faces, two UV sets, weights and the material slot of one piece of the model."""
    def __init__(self, slot, v, faces, uv, sheet, w, shade=None, moves=None, facing=None):
        """shade is a colour for each vertex, white if left out. moves is how far each expression shifts each vertex. facing is the direction of each
        vertex where it is not that of the surface."""
        self.slot, self.v, self.faces, self.uv, self.sheet, self.w, self.shade, self.moves, self.facing = slot, v, faces, uv, sheet, w, shade, moves or {}, facing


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


def lining(base, v, body):
    """Which of the faces are the inside of the mouth. It has its own patch on the sheet of the base mesh."""
    at = np.array([np.mean([base.uv[k] for k in base.face_uv[i]], 0) for i in body])
    middle = np.array([v[list(base.faces[i]), 0].mean() for i in body])
    return (at[:, 0] > .755) & (at[:, 1] < .135) & (np.abs(middle) < .1)


def closed(base, v, body):
    """The plain head leaves a slit between its lips. Here they meet: at each place across the mouth both come half the way."""
    inside = lining(base, v, body)
    of = lambda mask: np.unique(np.concatenate([base.faces[i] for i, x in zip(body, mask) if x]))
    rim = np.intersect1d(of(inside), of(~inside))
    middle, wide = v[rim].mean(0), np.abs(v[rim, 0]).max()
    lips = of(~inside)
    lips = lips[(np.abs(v[lips, 0]) < wide + .012) & (np.abs(v[lips, 2] - middle[2]) < .022) & (v[lips, 1] > middle[1] - .012)]
    at = np.linspace(-wide, wide, 21)
    # What goes down when the mouth opens is the lower lip.
    drop = -human.axes(human.morph({"expression/units/caucasian/mouth-open": 1}) - base.v)[:, 2]
    upper = drop[lips] < (drop[rim].min() + drop[rim].max()) / 2

    def edge(side, pick):
        """How far down the upper lip comes, or up the lower one, across the mouth."""
        own = v[lips[side]]
        z = np.array([pick(own[np.argsort(np.abs(own[:, 0] - x))[:7], 2]) for x in at])
        for _ in range(3):
            z[1:-1] = (z[:-2] + 2 * z[1:-1] + z[2:]) / 4
        return z
    v = v.copy()
    # What the first round smooths away is left for the second.
    for _ in range(2):
        top, bottom = edge(upper, np.min), edge(~upper, np.max)
        gap = np.maximum(top - bottom + .0008, 0)
        for side, rows, sign in ((upper, top, -1), (~upper, bottom, 1)):
            i = lips[side]
            x = v[i, 0]
            near = ramp(.013, .001, np.abs(v[i, 2] - np.interp(x, at, rows))) * ramp(wide + .010, wide, np.abs(x))
            v[i, 2] += sign * np.interp(x, at, gap) / 2 * near
    return v


def build(number, fine=True):
    spec = FACES[number]
    keeper = spec.get("keeper", False)
    base = human.base()
    raw, size = figure(spec)
    faces_of = {name: raw + (human.morph({f"expression/units/{race}/{t.replace('*', side)}": share * amount for race, share in spec["race"].items()
                                          for t, amount in units.items() for side in (("left", "right") if "*" in t else ("",))}) - base.v) * size
                for name, units in EXPRESSIONS.items()}
    lift = -human.axes(human.joint(raw, "ground"))[2] + SOLE - .004
    place = lambda x: human.axes(x) + (0, 0, lift)
    v, p, w = place(raw), rig.joints(raw, lift), rig.weights()
    column = lambda *names: w[:, [rig.BONES.index(n) for n in names]].sum(1)
    knee, wrist_x = (p["Leg0"][2] + p["Leg1"][2]) / 2, abs(p["Hand1"][0])
    parts, plain = [], v
    # Heights and widths on the kit sheet are those of a player of one size.
    unit = kit.NECK / p["Neck"][2]

    # Skin that the kit leaves bare, plus a margin under each hem.
    body = [i for i, g in enumerate(base.groups) if g == "body"]
    v = closed(base, v, body)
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
    own = human.group_vertices("body")
    inside = lining(base, v, body)
    bare = ((arm & (hand < .5) & ~leg & ~np.full(len(arm), keeper)) | leg | neck) & ~inside
    for slot, mask in (("Skin", bare), ("Hand", (hand >= .5) | (arm & keeper & (reach > -.05)))):
        faces, uv = pick(base.faces, base.face_uv, base.uv, chosen(mask))
        part = Part(slot, v.copy(), faces, uv, uv, w, moves={k: place(x) - plain for k, x in faces_of.items()} if slot == "Skin" else None)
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

    eye_at = [place(human.joint(raw, side + "-eye")) for side in ("r", "l")]
    parts.append(eyes(eye_at, .01496 * size, v, everything))
    # Teeth, tongue and the inside of the mouth share the material of the eyes. The shader knows them by a U of 3, 4 and 5. V counts the teeth
    # from the middle outwards, from 20 for the lower ones. At rest the lips hide them. In a smile, or a mouth drawn tight, the upper ones come down 3 mm
    # below their place in the base mesh, so that they show, and the lower ones make way for the tongue.
    of = lambda name: [i for i, g in enumerate(base.groups) if g == name]
    upper = of("helper-upper-teeth")
    arch = v[np.unique([i for f in upper for i in base.faces[f]]), 1]
    count = np.arctan2(v[:, 0], v[:, 1] - arch.min()) * np.ptp(arch) / .0085
    for mark, first, rest, open_, shown in ((3, 0, .003, -.006, upper), (3, 20, -.005, -.005, of("helper-lower-teeth")), (4, 0, 0, 0, of("helper-tongue")), (5, 0, 0, 0, chosen(inside))):
        faces, _ = pick(base.faces, base.face_uv, base.uv, shown)
        sheet = [[(mark, first + count[i]) for i in f] for f in faces]
        parts.append(compact(Part("Eye", v + (0, 0, rest), faces, sheet, sheet, w, moves={k: place(x) - plain + (0, 0, open_ if k in ("Joy", "Strain") else 0) for k, x in faces_of.items()})))
    parts.append(brows(number, spec["brow"], eye_at, v, everything, w, {k: place(x) - plain for k, x in faces_of.items()}))
    asset("Brow", "eyelashes/eyelashes01/eyelashes01.mhclo", shape=lash)
    if spec["hair"] != "none":
        parts.append((locks if spec["hair"] in LOCKS else curls)(base, v, w, outward, body, spec["hair"], p))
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
    asset("Shirt", suit, top, lambda part: collar.append(shirt(part, p, under, (v[own], outward[own]), unit, keeper)))
    # What the shirt covers is drawn in, or it comes through as soon as he leans forward.
    below.v = below.v - normals(below.v, below.faces) * (.014 * ramp(p["Hips"][2] - .130, p["Hips"][2] - .085, below.v[:, 2]))[:, None]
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
    # The skin knows how full the hair stands on it.
    skin = parts[0]
    skin.shade = np.ones((len(skin.v), 3))
    skin.shade[:, 0] = full(spec["hair"], *around_head(skin.v, skin.v, p), .36)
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
            # The neck stays inside.
            for _ in range(3):
                near = np.argsort(((skin[0][None] - q[:, None]) ** 2).sum(2), axis=1)[:, :4]
                away = skin[1][near].mean(1)
                away /= np.linalg.norm(away, axis=1, keepdims=True)
                q = q + away * np.maximum(.0045 - ((q - skin[0][near].mean(1)) * away).sum(1), 0)[:, None]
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


def eyes(centres, radius, v, skin):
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
    for centre in centres:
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
                uv.append((a * turn / 4 + .5, b / 4 + .5))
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


def brows(style, own, eyes, v, skin, w, moves):
    """Two strips on the skin over the eyes, from the nose outwards. Picture number style of brows.png lies on them: see brows in textures.py. own is
    how the line of this face differs from BROW."""
    from mathutils.bvhtree import BVHTree
    tree = BVHTree.FromPolygons(v.tolist(), skin)
    along, across = np.linspace(0, 1, 23), np.linspace(-1, 1, 7)
    line = np.stack([np.polyval(np.polyfit(np.linspace(0, 1, len(BROW)), BROW[:, k], 3), along) for k in (0, 1)], 1)
    line[:, 1] += (own["up"] + own["tilt"] * (2 * along - 1) + own["arch"] * (np.sin(np.pi * along ** 1.3) - .5)) * .001
    side = np.gradient(line, axis=0)
    side = np.stack((-side[:, 1], side[:, 0]), 1) / np.linalg.norm(side, axis=1, keepdims=True)
    at = (line[:, None] + side[:, None] * across[:, None] * BROW_HIGH).reshape(-1, 2)
    left, top, n = style % 2 / 2, 1 - style // 2 / 8, len(across)
    uv = [(left + a / 2, top - (1 - b) / 16) for a in along for b in across]
    cells = [(i * n + j, i * n + j + 1, (i + 1) * n + j + 1, (i + 1) * n + j) for i in range(len(along) - 1) for j in range(n - 1)]
    out, faces, weight, shift = [], [], [], {k: [] for k in moves}
    for eye in eyes:
        turn = np.sign(eye[0])
        faces += [tuple(len(out) + a for a in f) for f in cells]
        for x, z in at:
            # The brow bone goes round the head, so the strip is laid on from around its middle.
            aim = np.array((eye[0] + turn * x, .075, 0)) / np.hypot(eye[0] + turn * x, .075)
            hit, up, face, _ = tree.ray_cast((np.array((0, eye[1] - .060, eye[2] + z)) + aim * .3).tolist(), (-aim).tolist())
            near = list(skin[face])
            share = 1 / (np.linalg.norm(v[near] - np.array(hit), axis=1) + 1e-5)
            share /= share.sum()
            out.append(np.array(hit) + np.array(up) * .0008)
            weight.append(share @ w[near])
            for k, d in moves.items():
                shift[k].append(share @ d[near])
    corners = [[uv[a] for a in f] for f in cells] * 2
    return Part("Brow", np.array(out), faces, corners, corners, np.array(weight), moves={k: np.array(d) for k, d in shift.items()})


def lash(part):
    """Eyelashes share the eyebrows' material. The shader finds their picture by a U above 2."""
    part.uv = part.sheet = [[(a + 2, b) for a, b in f] for f in part.uv]


def scalp(base, v, body, p, least):
    """The faces that hair grows on, how deep in the hair each of their vertices is (0 to 1, a half on the hairline), and each vertex' height on the
    head and distance from its back, both 0 to 1."""
    from PIL import Image
    mask = Image.open(ROOT / "godot" / "textures" / "skin_masks.png").getchannel("R")
    size, mask = mask.size[0], np.asarray(mask, float) / 255
    depth, keep = np.zeros(len(v)), []
    for i in body:
        if v[list(base.faces[i]), 2].mean() < p["Neck"][2]:
            continue
        at = [mask[min(int((1 - b) * size), size - 1), min(int(a * size), size - 1)] for a, b in (base.uv[k] for k in base.face_uv[i])]
        if max(at) > least:
            keep.append(i)
            depth[list(base.faces[i])] = np.maximum(depth[list(base.faces[i])], at)
    return keep, depth, *around_head(v, v[np.unique(np.concatenate([base.faces[i] for i in keep]))], p)


def around_head(v, skull, p):
    """The height of points on the head, 0 at the eyes and 1 at the crown, and how far they lie from its back, 0 to 1 at the hairline of the forehead."""
    eyes = p["Head"][2] + .055
    above = skull[skull[:, 2] > eyes + .06, 1]
    return (v[:, 2] - eyes) / (skull[:, 2].max() - eyes), ramp(above.min(), above.max(), v[:, 1])


def curls(base, v, w, outward, body, style, p):
    """Tight curls as layers over the scalp. The shader leaves of each layer only what the hair reaches.

    The unwrap spreads the scalp around the crown, half a metre wide. The sheet is the skin's unwrap, so that the painted
    hairline fits. The colour holds the layer, 0 to 1, the length there as a share of five centimetres, and how full the hair stands."""
    keep, depth, h, front = scalp(base, v, body, p, .10)
    dense = full(style, h, front)
    keep = [i for i in keep if dense[list(base.faces[i])].max() > .02]
    faces, uv = pick(base.faces, base.face_uv, base.uv, keep)
    used = np.unique(np.concatenate(faces))
    index = {x: i for i, x in enumerate(used)}
    faces = [tuple(index[i] for i in f) for f in faces]
    at, n = v[used], outward[used]
    # Short at the hairline, so that it does not stand out like the edge of a cap.
    length = CURLS[style](h[used], front[used]) * (.25 + .75 * ramp(.35, .95, depth[used])) * (.35 + .65 * dense[used])
    length = smooth(length[:, None], faces, 2, np.ones(len(at)))[:, 0]
    layers = int(np.clip(np.ceil(length.max() / .0011), 5, 20))
    # Straight lines from the crown keep their length on the flat, as on a map around the pole.
    centre = np.array([0, (at[:, 1].min() + at[:, 1].max()) / 2, at[:, 2].max() - .10])
    ball = at - centre
    radius = np.linalg.norm(ball, axis=1)
    arc = np.arccos(np.clip(ball[:, 2] / radius, -1, 1)) * radius.mean()
    bearing = np.arctan2(ball[:, 0], ball[:, 1])
    flat = np.stack((arc * np.sin(bearing), arc * np.cos(bearing)), 1) / .5 + .5
    vs, fs, shade = [], [], []
    for k in range(layers):
        t = (k + 1) / layers
        vs.append(at + n * (t * length[:, None] + .0008))
        fs += [tuple(i + k * len(at) for i in f) for f in faces]
        shade.append(np.stack((np.full(len(at), t), length / .05, dense[used]), 1))
    return Part("Hair", np.concatenate(vs), fs, [[tuple(flat[i]) for i in f] for f in faces] * layers, uv * layers, np.tile(w[used], (layers, 1)), np.concatenate(shade))


def locks(base, v, w, outward, body, style, p):
    """Straight hair as some two thousand flat locks. Each leaves the scalp at a slope, bends the way it is combed and slides over the skull and the
    locks below it.

    The unwrap runs across a lock and along it from the root. The sheet holds a number that is the lock's own, and how deep in the hair its root is,
    0 to 1. Light falls on it as on a round head."""
    long, comb, rise, end = LOCKS[style]
    rng = np.random.default_rng(11)
    keep, depth, h, front = scalp(base, v, body, p, .12)
    dense = full(style, h, front)
    depth = np.minimum(depth, .30 + .70 * dense)
    head = np.unique(np.concatenate([base.faces[i] for i in body]))
    head = head[(v[head, 2] > p["Neck"][2]) & (np.abs(v[head, 0]) < .12)]
    skull, out = v[head], outward[head]
    # Roots, spread evenly by dropping whatever falls too close to another one.
    tri = np.array([(f[0], f[k], f[k + 1]) for f in (base.faces[i] for i in keep) for k in range(1, len(f) - 1)])
    area = np.linalg.norm(np.cross(v[tri[:, 1]] - v[tri[:, 0]], v[tri[:, 2]] - v[tri[:, 0]]), axis=1)
    from_ = tri[rng.choice(len(tri), 24000, p=area / area.sum())]
    a, b = np.sqrt(rng.random(len(from_))), rng.random(len(from_))
    share = np.stack((1 - a, a * (1 - b), a * b), 1)
    mix = lambda values: np.einsum("ij,ij...->i...", share, values[from_])
    root, deep, high, fore, weight = mix(v), mix(depth), mix(h), mix(front), mix(w)
    # Where hair is short there are more locks and they are narrower.
    cells, chosen, apart = {}, [], .0046
    room = apart * (.70 + .30 * ramp(.40, .66, high))
    for i in np.where(rng.random(len(root)) < ramp(.20, .75, deep))[0]:
        cell = tuple((root[i] / apart).astype(int))
        near = [k for dx in (-1, 0, 1) for dy in (-1, 0, 1) for dz in (-1, 0, 1) for k in cells.get((cell[0] + dx, cell[1] + dy, cell[2] + dz), ())]
        if not near or ((root[near] - root[i]) ** 2).sum(1).min() > room[i] ** 2:
            cells.setdefault(cell, []).append(i)
            chosen.append(i)
    root, deep, high, fore, weight = (x[chosen] for x in (root, deep, high, fore, weight))
    count, steps = len(root), 5

    def ground(q):
        """The skull's height below each point and its direction there."""
        n, foot = np.empty_like(q), np.empty_like(q)
        for i in range(0, len(q), 400):
            d = ((q[i:i + 400, None] - skull[None]) ** 2).sum(2)
            near = np.argpartition(d, 4, axis=1)[:, :4]
            k = 1 / (np.take_along_axis(d, near, 1) + 1e-6)
            k /= k.sum(1, keepdims=True)
            n[i:i + 400], foot[i:i + 400] = np.einsum("ij,ijk->ik", k, out[near]), np.einsum("ij,ijk->ik", k, skull[near])
        n /= np.linalg.norm(n, axis=1, keepdims=True)
        return ((q - foot) * n).sum(1), n
    # On the sides and the nape hair falls down and back, on top the way it is combed. Neighbours lean the same way.
    length = long(high, fore) * (.65 + .35 * ramp(.35, .90, deep)) * rng.uniform(.80, 1.12, count)
    top = ramp(.42, .72, high)[:, None]
    lean = sum(np.sin(root @ rng.normal(0, 130, 3) + rng.uniform(0, 6.3)) for _ in range(4)) * .10 + rng.normal(0, .10, count)
    way = np.array(comb) * top + np.array([0, -.45, -1.]) * (1 - top)
    way += np.stack((np.zeros(count), np.full(count, .5) * (1 - top[:, 0]) * ramp(.55, .8, fore), np.zeros(count)), 1)
    lies = rng.uniform(0, 1, count) * (.0012 + .055 * length)
    at, rows = root.copy(), []
    _, n = ground(root)
    for k in range(steps + 1):
        t = k / steps
        flat = way - n * (way * n).sum(1)[:, None]
        flat /= np.maximum(np.linalg.norm(flat, axis=1, keepdims=True), 1e-6)
        aside = np.cross(n, flat)
        flat = flat * np.cos(lean)[:, None] + aside * np.sin(lean)[:, None]
        slope = (rise * (.30 + .40 * top[:, 0] + .30 * top[:, 0] * fore)) * (1 - t) ** 1.3 + end * t
        along = flat * np.cos(slope)[:, None] + n * np.sin(slope)[:, None]
        rows.append((at.copy(), np.cross(along, n), n.copy()))
        at = at + along * (length / steps)[:, None]
        height, n = ground(at)
        # Nothing goes into the skin, and each lock keeps its own height above it.
        at += n * np.maximum(.0014 + lies * min(t * 3, 1) - height, 0)[:, None]
    wide = .0040 * (1 + 18 * length)
    # Where hair is combed back, a lock that hangs onto the forehead all the same is a short one.
    if comb[1] < 0:
        short = np.where((fore > .75) & (high < .85) & (at[:, 2] < root[:, 2]), .3, 1)[:, None]
        rows = [(root + (at - root) * short, side, n) for at, side, n in rows]
    vs, fs, uv, sheet, facing = [], [], [], [], []
    for k, (at, side, n) in enumerate(rows):
        half = side / np.linalg.norm(side, axis=1, keepdims=True) * (wide * (1 - .45 * (k / steps) ** 2) / 2)[:, None]
        vs += [at - half, at + half]
        facing += [n] * 2
    at = lambda k, s: (2 * k + s) * count
    for k in range(steps):
        for i in range(count):
            fs.append((at(k, 0) + i, at(k, 1) + i, at(k + 1, 1) + i, at(k + 1, 0) + i))
            uv.append([(0, k / steps), (1, k / steps), (1, (k + 1) / steps), (0, (k + 1) / steps)])
            sheet.append([(i / count, deep[i])] * 4)
    print(style, count, "locks", flush=True)
    return Part("Locks", np.concatenate(vs), fs, uv, sheet, np.tile(weight, (2 * steps + 2, 1)), facing=np.concatenate(facing))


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
        slot += [SLOTS.index({"Locks": "Hair"}.get(q.slot, q.slot))] * len(q.faces)
        offset += len(q.v)
    mesh = bpy.data.meshes.new("Footballer")
    mesh.from_pydata(v.tolist(), [], faces)
    for name, data in (("UVMap", uv), ("Sheet", sheet)):
        mesh.uv_layers.new(name=name).data.foreach_set("uv", np.array(data, float).ravel())
    mesh.color_attributes.new("Shade", "FLOAT_COLOR", "POINT").data.foreach_set("color", np.c_[shade, np.ones(len(shade))].astype(np.float32).ravel())
    for name in SLOTS:
        other = {"Hand": "Glove" if FACES[number].get("keeper") else name, "Hair": "Locks" if FACES[number]["hair"] in LOCKS else name}
        mesh.materials.append(bpy.data.materials.new(other.get(name, name)))
    mesh.polygons.foreach_set("material_index", slot)
    mesh.shade_smooth()
    crease(mesh, np.array(slot), np.array([np.mean([c[1] for c in f]) for q in parts for f in q.sheet]))
    if any(q.facing is not None for q in parts):
        # Where the direction is zero, that of the surface stays.
        mesh.normals_split_custom_set_from_vertices(np.concatenate([np.zeros_like(q.v) if q.facing is None else q.facing for q in parts]).tolist())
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
