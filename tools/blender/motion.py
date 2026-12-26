"""Shared motion maths: poses in T-pose space, retargeting, forward kinematics, clean gait cycles and keyed moves.

A pose is one global rotation per motion bone relative to the T-pose of rig.py, plus the hip position. The game rebuilds
any body from it, so clips work on every footballer. Axes: right +x, forward +y, up +z, metres.
"""
import numpy as np
import human, rig

MBONES = ["Hips", "Spine", "Ribs", "Chest", "Neck", "Head"] + [n + str(j) for j in (0, 1) for n in
          ("Clav", "Arm", "Fore", "Hand", "Thigh", "Leg", "Foot", "Toe")]
MPARENT = dict(Spine="Hips", Ribs="Spine", Chest="Ribs", Neck="Chest", Head="Neck")
for j in "01":
    MPARENT.update({"Clav" + j: "Chest", "Arm" + j: "Clav" + j, "Fore" + j: "Arm" + j, "Hand" + j: "Fore" + j,
                    "Thigh" + j: "Hips", "Leg" + j: "Thigh" + j, "Foot" + j: "Leg" + j, "Toe" + j: "Foot" + j})
RECORDED = dict(Hips="Hips", Spine="LowerBack", Ribs="Spine", Chest="Spine1", Neck="Neck", Head="Head")
for j, s in enumerate(("Left", "Right")):
    RECORDED.update({f"Clav{j}": s + "Shoulder", f"Arm{j}": s + "Arm", f"Fore{j}": s + "ForeArm", f"Hand{j}": s + "Hand",
                     f"Thigh{j}": s + "UpLeg", f"Leg{j}": s + "Leg", f"Foot{j}": s + "Foot", f"Toe{j}": s + "ToeBase"})
INDEX = {b: i for i, b in enumerate(MBONES)}
PARENTS = [INDEX[MPARENT[b]] if b in MPARENT else -1 for b in MBONES]
SWAP = [INDEX[b[:-1] + "10"[int(b[-1])]] if b[-1] in "01" else INDEX[b] for b in MBONES]
MIRROR = np.diag([-1., 1, 1])


def reference():
    """T-pose bone offsets of the first footballer, and the bone positions they come from."""
    import footballer
    p = footballer.build(0, fine=False).p
    r = rig.tpose(p)
    offset = np.zeros((len(MBONES), 3))
    for b in MBONES:
        if b in MPARENT:
            offset[INDEX[b]] = r[MPARENT[b]] @ (p[b] - p[MPARENT[b]])
    leg = np.linalg.norm(p["Leg1"] - p["Thigh1"]) + np.linalg.norm(p["Foot1"] - p["Leg1"])
    return dict(offset=offset, leg=leg, ankle=p["Foot1"][2], hips=p["Hips"][2], p=p, t=r)


def orthonormal(m):
    u, _, v = np.linalg.svd(m)
    d = np.sign(np.linalg.det(u @ v))
    u[..., 2] *= d[..., None]
    return u @ v


def yaw(angle):
    c, s = np.cos(angle), np.sin(angle)
    o, i = np.zeros_like(c), np.ones_like(c)
    return np.stack((c, -s, o, s, c, o, o, o, i), -1).reshape(np.shape(angle) + (3, 3))


def euler(pitch=0, roll=0, turn=0):
    """Rotation from degrees: turn to the left about up, then roll to the right about forward, then pitch back about right."""
    x, y, z = np.radians((pitch, roll, turn))
    rx = np.array([[1, 0, 0], [0, np.cos(x), -np.sin(x)], [0, np.sin(x), np.cos(x)]])
    ry = np.array([[np.cos(y), 0, np.sin(y)], [0, 1, 0], [-np.sin(y), 0, np.cos(y)]])
    return yaw(z) @ ry @ rx


class Clip:
    """rotation (n, bones, 3, 3), hips (n, 3), samples per second and the facts the game needs about the move."""
    def __init__(self, name, rotation, hips, rate, **info):
        self.name, self.rotation, self.hips, self.rate, self.info = name, rotation, hips, rate, info

    def __len__(self):
        return len(self.rotation)

    def copy(self, **info):
        return Clip(self.name, self.rotation.copy(), self.hips.copy(), self.rate, **{**self.info, **info})

    def joints(self, ref):
        """Positions of every motion bone (n, bones, 3)."""
        out = np.zeros((len(self), len(MBONES), 3))
        for i, parent in enumerate(PARENTS):
            out[:, i] = self.hips if parent < 0 else out[:, parent] + self.rotation[:, parent] @ ref["offset"][i]
        return out

    def mirrored(self):
        r = MIRROR @ self.rotation[:, SWAP] @ MIRROR
        return Clip(self.name, r, self.hips * (-1, 1, 1), self.rate, **self.info)

    def turned(self, angle, about=(0, 0, 0)):
        r = yaw(np.asarray(angle, float))
        return Clip(self.name, r[..., None, :, :] @ self.rotation, np.einsum("...ij,...j->...i", r, self.hips - about) + about, self.rate, **self.info)

    def sample(self, times):
        """Poses at fractional frame numbers."""
        t = np.clip(np.asarray(times, float), 0, len(self) - 1)
        i = np.minimum(t.astype(int), len(self) - 2)
        u = (t - i)[:, None]
        r = self.rotation[i] * (1 - u)[..., None, None] + self.rotation[i + 1] * u[..., None, None]
        return Clip(self.name, orthonormal(r), self.hips[i] * (1 - u) + self.hips[i + 1] * u, self.rate, **self.info)

    def cut(self, a, b):
        return Clip(self.name, self.rotation[a:b].copy(), self.hips[a:b].copy(), self.rate, **self.info)

    def heading(self):
        f = self.rotation[:, 0, :, 1] + self.rotation[:, INDEX["Chest"], :, 1]
        return np.unwrap(np.arctan2(-f[:, 0], f[:, 1]))


def retarget(name, recording, ref, **info):
    """Copy a recording onto the footballer. Bone lengths are the footballer's; the hips scale with the legs."""
    r = np.stack([recording.rotation[RECORDED[b]] for b in MBONES], 1)
    q = recording.position
    leg = np.linalg.norm(q["LeftLeg"] - q["LeftUpLeg"], axis=1).mean() + np.linalg.norm(q["LeftFoot"] - q["LeftLeg"], axis=1).mean()
    clip = Clip(name, orthonormal(r), q["Hips"] * ref["leg"] / leg, 1 / recording.interval, **info)
    # Recorded marker ankles sit at another height: put the lowest standing ankle on the footballer's.
    ankles = clip.joints(ref)[:, [INDEX["Foot0"], INDEX["Foot1"]], 2].min(1)
    clip.hips[:, 2] += ref["ankle"] - np.percentile(ankles, 12)
    return clip


def straighten(clip):
    """Turn the clip so that it travels along +y from the origin."""
    d = clip.hips[-1] - clip.hips[0]
    out = clip.turned(np.arctan2(d[0], d[1]), clip.hips[0])
    out.hips[:, :2] -= out.hips[0, :2]
    return out


def strikes(clip, ref, j):
    """Frames where foot j lands: the foot is furthest ahead of the hips just before it starts to move backwards."""
    q = clip.joints(ref)
    ahead = q[:, INDEX[f"Foot{j}"], 1] - q[:, 0, 1]
    return [i for i in range(2, len(clip) - 2) if ahead[i] >= ahead[i - 2:i + 3].max() - 1e-9 and ahead[i] > .1]


SAMPLES = 32


def cycle(clip, ref, **info):
    """One symmetric stride of SAMPLES poses, left foot landing at sample 0. The travel is removed and kept as speed."""
    clip = straighten(clip)
    left, right = strikes(clip, ref, 0), strikes(clip, ref, 1)
    spans = [(c, 0) for c in zip(left, left[1:])] + [(c, 1) for c in zip(right, right[1:])]
    spans = [(a, b, k) for (a, b), k in spans if b - a > .4 * clip.rate]
    total = []
    for a, b, k in spans:
        one = clip.sample(a + (b - a) * np.arange(SAMPLES + 1) / SAMPLES)
        speed = np.linalg.norm(one.hips[-1, :2] - one.hips[0, :2]) / ((b - a) / clip.rate)
        # Spread the seam over the stride so that the last pose meets the first.
        one.hips -= np.linspace(0, 1, SAMPLES + 1)[:, None] * (one.hips[-1] - one.hips[0])
        one.hips[:, 1] -= one.hips[:, 1].mean()
        one.hips[:, 0] -= one.hips[:, 0].mean()
        w = np.linspace(0, 1, SAMPLES + 1)[:, None, None, None]
        gap = one.rotation[:1] @ np.swapaxes(one.rotation[-1:], -1, -2)
        one.rotation = orthonormal((1 - w) * one.rotation + w * (gap @ one.rotation))
        one = one.cut(0, SAMPLES)
        total.append((one.mirrored() if k else one, speed, (b - a) / clip.rate))
    assert total, clip.name
    poses = [c for c, _, _ in total]
    poses += [Clip(c.name, np.roll(c.mirrored().rotation, SAMPLES // 2, 0), np.roll(c.mirrored().hips, SAMPLES // 2, 0), c.rate) for c in poses]
    r, h = orthonormal(sum(c.rotation for c in poses)), sum(c.hips for c in poses) / len(poses)
    duration = np.mean([d for _, _, d in total])
    return Clip(clip.name, r, h, SAMPLES / duration, loop=True, speed=float(np.mean([s for _, s, _ in total])), duration=float(duration), **info)


def rotvec(m):
    angle = np.arccos(np.clip((np.trace(m, axis1=-2, axis2=-1) - 1) / 2, -1, 1))
    v = np.stack((m[..., 2, 1] - m[..., 1, 2], m[..., 0, 2] - m[..., 2, 0], m[..., 1, 0] - m[..., 0, 1]), -1)
    s = np.linalg.norm(v, axis=-1)
    return v * np.where(s > 1e-9, angle / np.maximum(s, 1e-9), .5)[..., None]


def from_rotvec(v):
    angle = np.linalg.norm(v, axis=-1)
    a = v / np.maximum(angle, 1e-12)[..., None]
    o = np.zeros_like(angle)
    k = np.stack((o, -a[..., 2], a[..., 1], a[..., 2], o, -a[..., 0], -a[..., 1], a[..., 0], o), -1).reshape(v.shape[:-1] + (3, 3))
    return np.eye(3) + np.sin(angle)[..., None, None] * k + (1 - np.cos(angle))[..., None, None] * k @ k


def local(rotation):
    """Rotations relative to the parent bone."""
    out = rotation.copy()
    for i, parent in enumerate(PARENTS):
        if parent >= 0:
            out[:, i] = np.swapaxes(rotation[:, parent], -1, -2) @ rotation[:, i]
    return out


def world(relative):
    out = relative.copy()
    for i, parent in enumerate(PARENTS):
        if parent >= 0:
            out[:, i] = out[:, parent] @ relative[:, i]
    return out


def mix(a, b, weight):
    """Pose blend between two clips of equal length. weight may vary per frame, and per bone in a second axis."""
    w = np.asarray(weight, float)
    w = np.broadcast_to(w.reshape(w.shape + (1,) * (2 - w.ndim)), (len(a), len(MBONES)))
    la, lb = local(a.rotation), local(b.rotation)
    step = rotvec(np.swapaxes(la, -1, -2) @ lb)
    h = w[:, :1]
    return Clip(a.name, world(la @ from_rotvec(step * w[..., None])), a.hips * (1 - h) + b.hips * h, a.rate, **a.info)


def join(a, b, overlap):
    """a, then b, crossfaded over overlap frames. b is turned and moved to continue from a."""
    turn = a.heading()[-overlap] - b.heading()[0]
    b = b.turned(turn, b.hips[0])
    b.hips[:, :2] += a.hips[-overlap, :2] - b.hips[0, :2]
    t = np.linspace(0, 1, overlap + 2)[1:-1]
    middle = mix(a.cut(len(a) - overlap, len(a)), b.cut(0, overlap), t * t * (3 - 2 * t))
    r = np.concatenate((a.rotation[:-overlap], middle.rotation, b.rotation[overlap:]))
    h = np.concatenate((a.hips[:-overlap], middle.hips, b.hips[overlap:]))
    return Clip(a.name, r, h, a.rate, **a.info)


def resample(clip, rate):
    n = int(round((len(clip) - 1) * rate / clip.rate)) + 1
    out = clip.sample(np.linspace(0, len(clip) - 1, n))
    out.rate = rate
    return out


def loop(clip, fade):
    """Close a clip into a loop by fading its end into its start."""
    n = len(clip) - fade
    t = np.linspace(0, 1, fade)
    head = mix(clip.cut(n, len(clip)), clip.cut(0, fade), t * t * (3 - 2 * t))
    r = np.concatenate((head.rotation, clip.rotation[fade:n]))
    return Clip(clip.name, r, np.concatenate((head.hips, clip.hips[fade:n])), clip.rate, loop=True, **clip.info)


def limb_ik(root, target, a, b, pole):
    """Middle joint and hinge normal of a two-bone limb that reaches from root to target, bending towards pole."""
    d = target - root
    r = np.linalg.norm(d)
    d = d / max(r, 1e-9)
    r = np.clip(r, abs(a - b) + 1e-4, (a + b) * .9995)
    side = pole - d * d.dot(pole)
    side /= max(np.linalg.norm(side), 1e-9)
    x = (a * a - b * b + r * r) / (2 * r)
    return root + d * x + side * np.sqrt(max(a * a - x * x, 0)), root + d * r


def basis(direction, hinge, rest, axis):
    """Rotation that takes the T-pose bone direction rest to direction and the T-pose hinge axis to hinge."""
    return rig.frame(direction, hinge) @ rig.frame(np.asarray(rest, float), np.asarray(axis, float)).T


def pchip(times, values, t):
    """Smooth monotone interpolation, so keyed poses ease through each key without overshooting."""
    times, values = np.asarray(times, float), np.asarray(values, float)
    if len(times) == 1:
        return np.repeat(values, len(t), 0)
    h = np.diff(times)[:, None]
    d = np.diff(values, axis=0) / h
    m = np.zeros_like(values)
    if len(times) > 2:
        w1, w2 = 2 * h[1:] + h[:-1], h[1:] + 2 * h[:-1]
        same = d[:-1] * d[1:] > 0
        with np.errstate(divide="ignore", invalid="ignore"):
            m[1:-1] = np.where(same, (w1 + w2) / (w1 / d[:-1] + w2 / d[1:]), 0)
    i = np.clip(np.searchsorted(times, t, "right") - 1, 0, len(times) - 2)
    u = np.clip((t - times[i]) / (times[i + 1] - times[i]), 0, 1)[:, None]
    k = h[i]
    return ((1 + 2 * u) * (1 - u) ** 2 * values[i] + u * (1 - u) ** 2 * k * m[i] + u * u * (3 - 2 * u) * values[i + 1] + u * u * (u - 1) * k * m[i + 1])


# A relaxed standing pose. Angles are degrees: forward lean, lean to the right, turn to the left.
# The knees are straight but not locked, some 8 degrees, and the trunk is upright.
STAND = dict(hips=(0, 0, .982), body=(0, 0, 0), bend=(2, 0, 0), head=(-1, 0, 0),
             hand0=(-.13, .10, -.47), hand1=(.13, .10, -.47), elbow0=(-.5, -1, -.1), elbow1=(.5, -1, -.1), wrist0=(0, 0, 0), wrist1=(0, 0, 0),
             foot0=(-.12, 0, .092), foot1=(.12, 0, .092), toe0=(0, 8), toe1=(0, -8), knee0=(-.12, 1, 0), knee1=(.12, 1, 0), flat0=(1,), flat1=(1,))


def keyed(name, ref, keys, rate=30, start=STAND, **info):
    """A clip from key poses. Each key is (time, changes); values it leaves out carry over from the key before.
    Hands are relative to their shoulder in the chest's frame; feet are ankle positions relative to the moving player;
    toe is (point down, turn left), measured from the ground where flat is 1 and from the shin where flat is 0."""
    state, times, rows = dict(start), [], []
    for t, change in keys:
        state = {**state, **change}
        times.append(t)
        rows.append(np.concatenate([np.atleast_1d(np.asarray(state[k], float)) for k in STAND]))
    span = np.arange(int(round((times[-1] - times[0]) * rate)) + 1) / rate + times[0]
    values = pchip(times, np.array(rows), span)
    slots, at = {}, 0
    for k in STAND:
        n = len(STAND[k])
        slots[k] = values[:, at:at + n]
        at += n
    r, hips = np.zeros((len(span), len(MBONES), 3, 3)), slots["hips"].copy()
    o = ref["offset"]
    length = lambda b: np.linalg.norm(o[INDEX[b]])
    for f in range(len(span)):
        g = {}
        lean = lambda v: euler(-v[0], v[1], v[2])
        g["Hips"] = lean(slots["body"][f])
        third = slots["bend"][f] / 3
        for b, up in (("Spine", "Hips"), ("Ribs", "Spine"), ("Chest", "Ribs")):
            g[b] = g[up] @ lean(third)
        half = slots["head"][f] / 2
        g["Neck"] = g["Chest"] @ lean(half)
        g["Head"] = g["Neck"] @ lean(half)
        at = {"Hips": hips[f]}
        for b, up in (("Spine", "Hips"), ("Ribs", "Spine"), ("Chest", "Ribs")):
            at[b] = at[up] + g[up] @ o[INDEX[b]]
        for j, s in ((0, -1), (1, 1)):
            reach = slots[f"hand{j}"][f]
            # The shoulder girdle lifts and reaches with the hand.
            g[f"Clav{j}"] = g["Chest"] @ euler(0, -s * 22 * np.clip((reach[2] + .1) / .6, 0, 1), s * 14 * np.clip(reach[1] / .5, -1, 1))
            shoulder = at["Chest"] + g["Chest"] @ o[INDEX[f"Clav{j}"]] + g[f"Clav{j}"] @ o[INDEX[f"Arm{j}"]]
            elbow, hand = limb_ik(shoulder, shoulder + g["Chest"] @ reach, length(f"Fore{j}"), length(f"Hand{j}"), g["Chest"] @ slots[f"elbow{j}"][f])
            hinge = np.cross(g["Chest"] @ slots[f"elbow{j}"][f], hand - shoulder)
            g[f"Arm{j}"] = basis(elbow - shoulder, hinge, (s, 0, 0), (0, 0, s))
            g[f"Fore{j}"] = basis(hand - elbow, hinge, (s, 0, 0), (0, 0, s))
            g[f"Hand{j}"] = g[f"Fore{j}"] @ euler(*slots[f"wrist{j}"][f])
            hip = hips[f] + g["Hips"] @ o[INDEX[f"Thigh{j}"]]
            pole = slots[f"knee{j}"][f]
            knee, ankle = limb_ik(hip, slots[f"foot{j}"][f], length(f"Leg{j}"), length(f"Foot{j}"), pole)
            hinge = np.cross(ankle - hip, pole)
            g[f"Thigh{j}"] = basis(knee - hip, hinge, (0, 0, -1), (1, 0, 0))
            g[f"Leg{j}"] = basis(ankle - knee, hinge, (0, 0, -1), (1, 0, 0))
            point, turn = slots[f"toe{j}"][f]
            level, w = euler(-point, 0, turn), slots[f"flat{j}"][f][0]
            g[f"Foot{j}"] = g[f"Toe{j}"] = level @ from_rotvec(rotvec(level.T @ g[f"Leg{j}"] @ euler(-point)) * (1 - w))
        for b in MBONES:
            r[f, INDEX[b]] = g[b]
    return Clip(name, r, hips, rate, start=times[0], **info)
