"""How deep the men stand, by speed and by how hard they push off: python tools/bones.py bones.bin JOINTS

Reads what the game writes with --bones=FROM:TO (bones.bin in its user data folder): sixty times a second 22 men with JOINTS joints each, the ball, and per man
his speed and whether he is in a duel. Prints the median and the lowest twentieth of the height of the hips as a share of the usual one. Needs numpy."""
import sys

import numpy as np

path, joints = sys.argv[1], int(sys.argv[2])
rows = np.fromfile(path, np.float32)
width = 22 * joints * 3 + 3 + 22 * 2
rows = rows[:len(rows) // width * width].reshape(-1, width)
hips = rows[:, :22 * joints * 3].reshape(-1, 22, joints, 3)[:, :, 0]
free = rows[:, -44:].reshape(-1, 22, 2)[..., 1] == 0
way = np.apply_along_axis(lambda x: np.convolve(x, np.ones(9) / 9, "same"), 0, np.gradient(hips[..., [0, 2]], 1 / 60, axis=0))
speed, push = np.linalg.norm(way, axis=-1), np.linalg.norm(np.gradient(way, 1 / 60, axis=0), axis=-1)
height = hips[..., 1] / np.median(hips[..., 1], 0)
print(len(rows), "pictures. Height of the hips, median and lowest twentieth, pushing with 0-2, 2-5, 5-8 and more than 8 m/s2")
for low, high in ((0, .5), (.5, 2), (2, 3.5), (3.5, 5), (5, 7), (7, 10)):
    cells = []
    for weak, strong in ((0, 2), (2, 5), (5, 8), (8, 20)):
        these = height[free & (speed >= low) & (speed < high) & (push >= weak) & (push < strong)]
        cells.append(f"{np.median(these):.3f}/{np.percentile(these, 5):.3f} ({len(these) / free.size:.1%})" if len(these) > 50 else "-")
    print(f"{low}-{high} m/s".ljust(12), "   ".join(cells))
