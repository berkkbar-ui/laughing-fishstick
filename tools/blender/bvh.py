"""Reads the motion-capture recordings (BVH, one text file each) as joint rotations and positions in game axes."""
import numpy as np

METRE = 2.54 / 45                 # recorded length units to metres
# Recording axes: left +x, up +y, forward +z at the T-pose. Game axes: right +x, forward +y, up +z.
AXES = np.array([[-1., 0, 0], [0, 0, 1], [0, 1, 0]])


def matrices(axis, degrees):
    a = np.radians(degrees)
    c, s, o, i = np.cos(a), np.sin(a), np.zeros_like(a), np.ones_like(a)
    rows = {"X": (i, o, o, o, c, -s, o, s, c), "Y": (c, o, s, o, i, o, -s, o, c), "Z": (c, -s, o, s, c, o, o, o, i)}[axis]
    return np.stack(rows, -1).reshape(-1, 3, 3)


class Recording:
    """name -> global rotation (n, 3, 3) relative to the T-pose in frame 0, and global position (n, 3)."""
    def __init__(self, text, start=1, end=None, step=4):
        head, data = text.split("MOTION")
        names, parents, offsets, channels, stack = [], [], [], [], []
        for line in head.splitlines():
            part = line.split()
            if not part:
                continue
            if part[0] in ("ROOT", "JOINT", "End"):
                names.append(part[1] if part[0] != "End" else names[stack[-1]] + "End")
                parents.append(stack[-1] if stack else -1)
                channels.append([])
            elif part[0] == "{":
                stack.append(len(names) - 1)
            elif part[0] == "}":
                stack.pop()
            elif part[0] == "OFFSET":
                offsets.append([float(x) for x in part[1:4]])
            elif part[0] == "CHANNELS":
                channels[-1] = part[2:]
        rows = data.strip().splitlines()
        self.interval = float(rows[1].split()[-1])
        frames = np.array([np.fromstring(r, sep=" ") for r in [rows[2]] + rows[2 + start:None if end is None else 2 + end][::step]])
        self.interval *= step
        self.names, self.rotation, self.position, column = names, {}, {}, 0
        n = len(frames)
        for i, name in enumerate(names):
            local, move = np.tile(np.eye(3), (n, 1, 1)), np.tile(np.array(offsets[i]), (n, 1))
            for c in channels[i]:
                value = frames[:, column]
                column += 1
                if c.endswith("position"):
                    move[:, "XYZ".index(c[0])] = value + (0 if parents[i] < 0 else offsets[i]["XYZ".index(c[0])])
                else:
                    local = local @ matrices(c[0], value)
            if parents[i] < 0:
                self.rotation[name], self.position[name] = local, move
            else:
                up = names[parents[i]]
                self.rotation[name] = self.rotation[up] @ local
                self.position[name] = self.position[up] + np.einsum("nij,nj->ni", self.rotation[up], move)
        for name in names:
            # Relative to the T-pose, in game axes, without the T-pose frame itself.
            r = self.rotation[name]
            self.rotation[name] = np.einsum("ab,nbc,cd->nad", AXES, r[1:] @ r[0].T, AXES.T)
            self.position[name] = self.position[name][1:] @ AXES.T * METRE
        self.frames = n - 1
