"""Pieces of a model as plain arrays, and what is done to all of them."""
import numpy as np

PLAIN = (.88, .30)            # a place without folds on the kit's unwrap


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
    part.shade, part.facing = (None if a is None else a[used] for a in (part.shade, part.facing))
    part.faces = [tuple(int(index[i]) for i in f) for f in part.faces]
    return part


def cut(part, height, near=.006):
    """Take off whatever lies below a height, in a straight line through the faces. Points as near to it as this are moved onto it, so that no splinters
    are left."""
    z = part.v[:, 2]
    z[np.abs(z - height) < near] = height
    v, w, made = list(part.v), list(part.w), {}
    moves = {k: list(d) for k, d in part.moves.items()}
    mix = lambda a, b, t: tuple(x + (y - x) * t for x, y in zip(a[:2], b[:2]))
    faces, uv, sheet = [], [], []
    for f, c, d in zip(part.faces, part.uv, part.sheet):
        if max(z[list(f)]) <= height:
            continue
        rows = []
        for i, a in enumerate(f):
            k = (i + 1) % len(f)
            b = f[k]
            if z[a] >= height:
                rows.append((a, c[i], d[i]))
            if (z[a] - height) * (z[b] - height) < 0:
                t, edge = (height - z[a]) / (z[b] - z[a]), (min(a, b), max(a, b))
                if edge not in made:
                    made[edge] = len(v)
                    v.append(part.v[a] + (part.v[b] - part.v[a]) * t)
                    w.append(part.w[a] + (part.w[b] - part.w[a]) * t)
                    for name, far in part.moves.items():
                        moves[name].append(far[a] + (far[b] - far[a]) * t)
                rows.append((made[edge], mix(c[i], c[k], t), mix(d[i], d[k], t)))
        for target, column in zip((faces, uv, sheet), zip(*rows)):
            target.append(tuple(column) if target is faces else list(column))
    part.v, part.w, part.faces, part.uv, part.sheet = np.array(v), np.array(w), faces, uv, sheet
    part.moves = {k: np.array(d) for k, d in moves.items()}
    return compact(part)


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
    # Each face goes on with the place on the sheet of the one it grows from: two that meet at a seam lie far apart there.
    own = {(f[i], f[i - 1]): (q[i], q[i - 1]) for f, q in zip(part.faces, part.sheet) for i in range(len(f))}
    own |= {(b, a): (y, x) for (a, b), (x, y) in own.items()}
    v, first = part.v[loop], len(part.sheet)
    border(part, loop, [v + inward * .0035 - up * .001, v + inward * .005 + up * .014], lambda k, i: None)
    for k in range(2):
        for i in range(len(loop)):
            here, there = own[loop[i], loop[(i + 1) % len(loop)]]
            part.sheet[first + k * len(loop) + i] = [there, here, here, there]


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


def nearest(points, pool, values, k=8):
    """Values of the pool's closest points, weighted by nearness."""
    from scipy.spatial import cKDTree
    far, near = cKDTree(pool).query(points, k=k)
    if k == 1:
        return values[near]
    share = 1 / (far ** 2 + 1e-5)
    return np.einsum("ij,ijk->ik", share, values[near]) / share.sum(1, keepdims=True)
