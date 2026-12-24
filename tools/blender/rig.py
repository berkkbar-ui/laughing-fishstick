"""The 51-bone footballer skeleton: names, parents, joint positions, skin weights and the T-pose used by motion data."""
import numpy as np
import human

# Side 0 is the left limb and 1 the right, as in godot/Athlete.cs.
CORE = ["Hips", "Spine", "Ribs", "Chest", "Neck", "Head", "Jaw"]
LIMB = ["Clav", "Arm", "Biceps", "Fore", "Twist", "Hand", "Finger{j}0", "Finger{j}1", "Finger{j}2", "Finger{j}3", "Finger{j}4",
        "Bend{j}0", "Bend{j}1", "Bend{j}2", "Bend{j}3", "Bend{j}4", "Thigh", "Quad", "Leg", "Calf", "Foot", "Toe"]


def limb(name, j):
    return name.format(j=j) if "{" in name else name + str(j)


BONES = CORE + [limb(n, j) for j in (0, 1) for n in LIMB]
PARENT = dict(Spine="Hips", Ribs="Spine", Chest="Ribs", Neck="Chest", Head="Neck", Jaw="Head")
for j in (0, 1):
    # Arm and Thigh swing without twisting. Biceps and Quad add the twist, so the forearm and shin hang from them.
    chain = dict(Clav="Chest", Arm="Clav", Biceps="Arm", Fore="Biceps", Twist="Fore", Hand="Fore",
                 Thigh="Hips", Quad="Thigh", Leg="Quad", Calf="Leg", Foot="Leg", Toe="Foot")
    for child, parent in chain.items():
        PARENT[child + str(j)] = parent if parent in CORE else parent + str(j)
    for f in range(5):
        # A finger turns at the knuckle and bends once more at its middle joint.
        PARENT[f"Finger{j}{f}"], PARENT[f"Bend{j}{f}"] = f"Hand{j}", f"Finger{j}{f}"

SOURCE = dict(Hips=["root", "pelvis.L", "pelvis.R", "spine05"], Spine=["spine04", "spine03"], Ribs=["spine02"], Chest=["spine01"],
              Neck=["neck01", "neck02"], Jaw=["jaw", "oris05", "oris06", "oris06.L", "oris06.R", "oris07.L", "oris07.R", "special04"]
              + [f"tongue0{i}" for i in range(5)] + [f"tongue0{i}.{s}" for i in (5, 6, 7) for s in "LR"])
for j, s in enumerate("LR"):
    SOURCE.update({f"Clav{j}": ["clavicle." + s, "shoulder01." + s], f"Arm{j}": ["upperarm01." + s], f"Biceps{j}": ["upperarm02." + s],
                   f"Fore{j}": ["lowerarm01." + s], f"Twist{j}": ["lowerarm02." + s],
                   f"Hand{j}": ["wrist." + s] + [f"metacarpal{i}.{s}" for i in range(1, 5)],
                   f"Thigh{j}": ["upperleg01." + s], f"Quad{j}": ["upperleg02." + s], f"Leg{j}": ["lowerleg01." + s],
                   f"Calf{j}": ["lowerleg02." + s], f"Foot{j}": ["foot." + s],
                   f"Toe{j}": [f"toe{t}-{k}.{s}" for t in range(1, 6) for k in range(1, 4)]})
    SOURCE["Chest"] = SOURCE["Chest"] + ["breast." + s]
    for f in range(5):
        SOURCE[f"Finger{j}{f}"] = [f"finger{f + 1}-1.{s}"]
        SOURCE[f"Bend{j}{f}"] = [f"finger{f + 1}-{k}.{s}" for k in (2, 3)]


def weights():
    """Weights of the base vertices for BONES. Face muscles belong to the head."""
    data = human.rig_weights()
    owner = {s: b for b, names in SOURCE.items() for s in names}
    out = np.zeros((len(human.base().v), len(BONES)))
    for name, rows in data.items():
        column = BONES.index(owner.get(name, "Head"))
        if rows:
            r = np.array(rows, float)
            np.add.at(out[:, column], r[:, 0].astype(int), r[:, 1])
    return out / np.maximum(out.sum(1, keepdims=True), 1e-9)


def joints(v, lift):
    """Joint positions in game axes for a morphed body. lift moves the soles to the ground."""
    at = lambda name: human.axes(human.joint(v, name)) + (0, 0, lift)
    p = dict(Hips=at("pelvis"), Spine=at("spine-4"), Ribs=at("spine-2"), Chest=at("spine-1"), Neck=at("neck"), Head=at("head"), Jaw=at("mouth"))
    p["Hips"] = (at("l-upper-leg") + at("r-upper-leg")) / 2
    for j, s in enumerate("lr"):
        q = lambda n: at(f"{s}-{n}")
        p[f"Clav{j}"], p[f"Arm{j}"], p[f"Fore{j}"], p[f"Hand{j}"] = q("clavicle"), q("shoulder"), q("elbow"), q("hand")
        p[f"Thigh{j}"], p[f"Leg{j}"], p[f"Foot{j}"], p[f"Toe{j}"] = q("upper-leg"), q("knee"), q("ankle"), q("toe-3-1")
        for a, b, c in (("Biceps", "Arm", "Fore"), ("Twist", "Fore", "Hand"), ("Quad", "Thigh", "Leg"), ("Calf", "Leg", "Foot")):
            p[a + str(j)] = (p[b + str(j)] + p[c + str(j)]) / 2
        for f in range(5):
            p[f"Finger{j}{f}"], p[f"Bend{j}{f}"] = q(f"finger-{f + 1}-1"), q(f"finger-{f + 1}-2")
        p[f"tip{j}"] = q("finger-3-4")
        p[f"ToeTip{j}"] = q("toe-3-4")
    p["HeadTop"] = at("head-2")
    return p


def frame(direction, hinge):
    """Orthonormal columns: the bone direction, its hinge made square to it, and their cross product."""
    d = direction / np.linalg.norm(direction)
    h = hinge - d * d.dot(hinge)
    h /= np.linalg.norm(h)
    return np.stack((d, h, np.cross(d, h)), 1)


def swing(a, b):
    """Shortest rotation from direction a to direction b."""
    a, b = a / np.linalg.norm(a), b / np.linalg.norm(b)
    v, c = np.cross(a, b), a.dot(b)
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k / (1 + c)


def tpose(p):
    """Global rotation of every bone from the modelled A-pose to the T-pose: arms level, elbows bending forward,
    legs vertical and feet pointing ahead."""
    r = {b: np.eye(3) for b in BONES}
    down = np.array([0, 0, -1.])
    for j, side in enumerate((-1, 1)):
        upper, fore = p[f"Fore{j}"] - p[f"Arm{j}"], p[f"Hand{j}"] - p[f"Fore{j}"]
        out, hinge = np.array([side, 0, 0.]), np.cross(upper, fore)
        flat = frame(out, np.array([0, 0, float(side)]))
        r[f"Arm{j}"] = r[f"Biceps{j}"] = flat @ frame(upper, hinge).T
        r[f"Fore{j}"] = flat @ frame(fore, hinge).T
        for n in ["Twist", "Hand"]:
            r[n + str(j)] = r[f"Fore{j}"]
        for f in range(5):
            r[f"Finger{j}{f}"] = r[f"Bend{j}{f}"] = r[f"Fore{j}"]
        r[f"Thigh{j}"] = r[f"Quad{j}"] = swing(p[f"Leg{j}"] - p[f"Thigh{j}"], down)
        r[f"Leg{j}"] = r[f"Calf{j}"] = swing(p[f"Foot{j}"] - p[f"Leg{j}"], down)
        ahead = p[f"ToeTip{j}"] - p[f"Foot{j}"]
        r[f"Foot{j}"] = r[f"Toe{j}"] = swing(np.array([ahead[0], ahead[1], 0]), np.array([0, 1., 0]))
    return r
