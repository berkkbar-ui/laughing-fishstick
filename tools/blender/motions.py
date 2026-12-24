"""Build and export the motion library.

    python motions.py -- build     recordings and key poses -> Motions.blend, one action per clip
    python motions.py -- export    Motions.blend -> godot/motion/Motions.bin

Edit any action in Motions.blend and run export to bring it into the game. An action's custom properties are:
rate (key frames per second), start (time of its first frame; 0 is contact), loop, and for gaits speed and duration.
"""
import struct
import sys
from pathlib import Path
import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import footballer
import motion
import moves
import rig

HERE = Path(__file__).resolve().parent
BLEND, OUT = HERE / "Motions.blend", HERE.parents[1] / "godot" / "motion" / "Motions.bin"


def quaternions(m):
    """(n, 3, 3) rotations to (n, 4) x, y, z, w without sign jumps from frame to frame."""
    n = len(m)
    k = np.empty((n, 4, 4))
    a, b, c = m[:, 0, 0], m[:, 1, 1], m[:, 2, 2]
    k[:, 0, 0], k[:, 1, 1], k[:, 2, 2], k[:, 3, 3] = a - b - c, b - a - c, c - a - b, a + b + c
    for i, j, v in ((0, 1, m[:, 1, 0] + m[:, 0, 1]), (0, 2, m[:, 2, 0] + m[:, 0, 2]), (1, 2, m[:, 2, 1] + m[:, 1, 2]),
                    (0, 3, m[:, 2, 1] - m[:, 1, 2]), (1, 3, m[:, 0, 2] - m[:, 2, 0]), (2, 3, m[:, 1, 0] - m[:, 0, 1])):
        k[:, i, j] = k[:, j, i] = v
    q = np.linalg.eigh(k)[1][:, :, -1]
    q[0] *= 1 if q[0, 3] >= 0 else -1
    flips = np.sign(np.sum(q[1:] * q[:-1], 1))
    q[1:] *= np.cumprod(np.where(flips == 0, 1, flips))[:, None]
    return q


def matrices(q):
    x, y, z, w = np.moveaxis(q / np.linalg.norm(q, axis=-1, keepdims=True), -1, 0)
    return np.stack((1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w), 2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w),
                     2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)), -1).reshape(q.shape[:-1] + (3, 3))


def rests(arm):
    return {b: np.array(arm.data.bones[b].matrix_local.to_3x3()) for b in rig.BONES}


def spread(rotation):
    """Rotations of all bones (n, 3, 3) from the motion bones: swing and twist are split along the limbs."""
    g = {b: rotation[:, i] for i, b in enumerate(motion.MBONES)}
    n = len(rotation)
    for j, side in (("0", -1.), ("1", 1.)):
        for upper, lower, parent, rest in (("Arm", "Biceps", "Clav", (side, 0, 0)), ("Thigh", "Quad", None, (0, 0, -1.))):
            up = g[parent + j] if parent else g["Hips"]
            full, rest = g[upper + j], np.array(rest, float)
            g[lower + j] = full
            g[upper + j] = np.array([up[f] @ rig.swing(rest, up[f].T @ full[f] @ rest) for f in range(n)])
        g["Twist" + j], g["Calf" + j] = g["Fore" + j], g["Leg" + j]
        for f in range(5):
            g[f"Finger{j}{f}"] = g[f"Bend{j}{f}"] = g["Hand" + j]
    g["Jaw"] = g["Head"]
    return g


def build():
    obj, arm, p = footballer.assemble(0)
    ref, rest, tpose = motion.reference(), rests(arm), rig.tpose(p)
    hips = np.array(arm.data.bones["Hips"].matrix_local.translation)
    bpy.data.actions["TPose"].use_fake_user = True
    for clip in moves.library(ref):
        action = bpy.data.actions.new(clip.name)
        action.use_fake_user = True
        for key, value in dict(rate=clip.rate, start=clip.info.get("start", 0.), loop=bool(clip.info.get("loop")), speed=clip.info.get("speed", 0.),
                               duration=clip.info.get("duration", (len(clip) - 1) / clip.rate)).items():
            action[key] = value
        slot = action.slots.new(id_type="OBJECT", name="Rig")
        bag = action.layers.new("Pose").strips.new(type="KEYFRAME").channelbag(slot, ensure=True)
        frames = np.arange(1, len(clip) + 1, dtype=float)

        def curves(path, values):
            for i in range(values.shape[1]):
                c = bag.fcurves.new(path, index=i)
                c.keyframe_points.add(len(frames))
                c.keyframe_points.foreach_set("co", np.stack((frames, values[:, i]), 1).ravel())
                c.keyframe_points.foreach_set("interpolation", np.ones(len(frames), int))
                c.update()

        g = {b: r @ tpose[b] for b, r in spread(clip.rotation).items()}
        for b in rig.BONES:
            # Global rotation relative to the model's rest pose -> the bone's own channel.
            up = rig.PARENT.get(b)
            full = g[b] @ rest[b]
            base = np.repeat(rest[b][None], len(clip), 0) if up is None else (g[up] @ rest[up]) @ (rest[up].T @ rest[b])
            q = quaternions(np.swapaxes(base, -1, -2) @ full)
            curves(f'pose.bones["{b}"].rotation_quaternion', q[:, [3, 0, 1, 2]])
        curves('pose.bones["Hips"].location', (clip.hips - hips) @ rest["Hips"])
        arm.animation_data_create().action = action
        arm.animation_data.action_slot = slot
    for b in arm.pose.bones:
        b.rotation_mode = "QUATERNION"
    arm.animation_data.action = bpy.data.actions["Stand"]
    bpy.context.scene.render.fps = 60
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND), compress=True)


def evaluate(action, rest):
    """Global rotations of every bone (n, 3, 3) and the hips' channel for each frame of an action."""
    curves = {(c.data_path, c.array_index): c for l in action.layers for s in l.strips for bag in s.channelbags for c in bag.fcurves}
    first, last = (int(round(v)) for v in action.frame_range)
    frames = range(first, last + 1)

    def track(path, i, empty):
        return np.array([curves[path, i].evaluate(f) for f in frames]) if (path, i) in curves else np.full(len(frames), empty)

    g = {}
    for b in rig.BONES:
        q = np.stack([track(f'pose.bones["{b}"].rotation_quaternion', i, float(i == 0)) for i in (1, 2, 3, 0)], -1)
        up = rig.PARENT.get(b)
        g[b] = (rest[b][None] if up is None else g[up] @ (rest[up].T @ rest[b])) @ matrices(q)
    return g, np.stack([track('pose.bones["Hips"].location', i, 0.) for i in range(3)], -1)


def calm(q, rate, limit=1000.):
    """Quaternions (n, bones, 4) in which no joint speeds up or slows down faster than limit (radians per second squared). Recordings hold
    such knocks where a boot met a ball or a marker slipped. Every pose at a knock moves towards the middle of its neighbours."""
    q = q.copy()
    for _ in range(200):
        a, b, c = q[:-2], q[1:-1], q[2:]
        a, c = a * np.sign(np.sum(a * b, -1, keepdims=True)), c * np.sign(np.sum(c * b, -1, keepdims=True))
        middle = a + c
        middle /= np.linalg.norm(middle, axis=-1, keepdims=True)
        # The angle from a pose to the middle of its neighbours is half of what the acceleration adds in one frame.
        knock = 4 * np.arccos(np.clip(np.abs(np.sum(b * middle, -1, keepdims=True)), 0, 1)) * rate * rate
        if knock.max() < limit:
            break
        b = b + (middle - b) * np.clip(1 - limit * .9 / np.maximum(knock, 1e-6), 0, .5)
        q[1:-1] = b / np.linalg.norm(b, axis=-1, keepdims=True)
    return q


def export():
    bpy.ops.wm.open_mainfile(filepath=str(BLEND))
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    rest = rests(arm)
    head = {b: np.array(arm.data.bones[b].head_local) for b in rig.BONES}
    tpose = {b: r[0] for b, r in evaluate(bpy.data.actions["TPose"], rest)[0].items()}
    actions = sorted((a for a in bpy.data.actions if "rate" in a), key=lambda a: a.name)
    # Leg length and ankle height of the body the clips were made on. The game fits the hips' path to each body.
    leg = np.linalg.norm(head["Leg1"] - head["Thigh1"]) + np.linalg.norm(head["Foot1"] - head["Leg1"])
    data = [b"FKM1", struct.pack("<iiff", len(actions), len(motion.MBONES), leg, head["Foot1"][2])]
    # The full rotation of an arm or thigh, twist included, is carried by the bone below it.
    source = {"Arm0": "Biceps0", "Arm1": "Biceps1", "Thigh0": "Quad0", "Thigh1": "Quad1"}
    total = 0
    for action in actions:
        g, at = evaluate(action, rest)
        turn = np.stack([g[b] @ tpose[b].T for b in (source.get(b, b) for b in motion.MBONES)], 1)
        q = np.stack([quaternions(r) for r in np.moveaxis(motion.local(turn), 1, 0)], 1)
        if not action["loop"]:
            q = calm(q, action["rate"])
        at = at @ rest["Hips"].T + head["Hips"]
        # Godot's axes: x right, y up, z back.
        q = np.stack((q[..., 0], q[..., 2], -q[..., 1], q[..., 3]), -1)
        at = np.stack((at[:, 0], at[:, 2], -at[:, 1]), -1)
        name = action.name.encode()
        data.append(struct.pack("<B", len(name)) + name + struct.pack("<iffffB", len(at), *(float(action[k]) for k in ("rate", "start", "speed", "duration")), bool(action["loop"])))
        data.append(at.astype("<f4").tobytes() + np.round(q * 32767).astype("<i2").tobytes())
        total += len(at)
    OUT.parent.mkdir(exist_ok=True)
    OUT.write_bytes(b"".join(data))
    print(f"{len(actions)} clips, {total} frames, {OUT.stat().st_size} bytes")


if __name__ == "__main__":
    wanted = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else ["build", "export"]
    for step in wanted:
        dict(build=build, export=export)[step]()
