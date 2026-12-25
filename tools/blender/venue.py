"""Builds the pitch, goals, ball and stadium, and the list of seats.

blender --background --factory-startup --python tools/blender/venue.py                 everything
blender --background --factory-startup --python tools/blender/venue.py -- Stadium      one model

Metres, z up, x along the pitch, +y the stand opposite the main camera. UVs are metres too, so that materials tile
at their real size. A colour attribute holds the share of the sky that each corner sees: open 1, under a roof near 0.
"""
import math
import struct
import sys
from pathlib import Path
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = Path(__file__).resolve().parent
MODELS = HERE.parents[1] / "godot" / "models"
SIDE, END, POST, BAR = 34.0, 52.5, 3.66, 2.44

# The bowl is one profile swept along rounded rectangles. d is the distance out from the front row's line.
FRONT_X, FRONT_Y, CORNER = 60.0, 41.0, 9.0
SEAT = .54            # seat spacing along a row
AISLE = 1.3
LOWER = dict(rows=24, d=.0, z=1.15, depth=.80, rise=(.30, .43))
UPPER = dict(rows=22, d=16.4, z=13.9, depth=.80, rise=(.50, .58))


class Mesh:
    """Flat faces by material, with metre UVs."""
    def __init__(self):
        self.v, self.faces, self.uv, self.slot, self.smooth, self.slots = [], [], [], [], [], []

    def face(self, points, slot, uv=None, smooth=False):
        if slot not in self.slots:
            self.slots.append(slot)
        points = [np.asarray(p, float) for p in points]
        if uv is None:
            n = np.cross(points[1] - points[0], points[-1] - points[0])
            across = np.array([-n[1], n[0], 0]) if abs(n[2]) < .9 * np.linalg.norm(n) else np.array([1., 0, 0])
            across /= max(np.linalg.norm(across), 1e-9)
            up = np.cross(n, across)
            up /= max(np.linalg.norm(up), 1e-9)
            uv = [(p.dot(across), p.dot(up)) for p in points]
        start = len(self.v)
        self.v += points
        self.faces.append(tuple(range(start, start + len(points))))
        self.uv += uv
        self.slot.append(self.slots.index(slot))
        self.smooth.append(smooth)

    def box(self, centre, size, slot, across=(1., 0), skip=""):
        """A box turned so that its x axis lies along across. skip names faces to leave out: x X y Y z Z."""
        a = np.array([across[0], across[1], 0.])
        b, c = np.array([-a[1], a[0], 0]), np.array([0, 0, 1.])
        h = np.asarray(size) / 2
        p = lambda i, j, k: np.asarray(centre, float) + a * h[0] * i + b * h[1] * j + c * h[2] * k
        sides = dict(x=[(-1, 1, -1), (-1, -1, -1), (-1, -1, 1), (-1, 1, 1)], X=[(1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1)],
                     y=[(-1, -1, -1), (1, -1, -1), (1, -1, 1), (-1, -1, 1)], Y=[(1, 1, -1), (-1, 1, -1), (-1, 1, 1), (1, 1, 1)],
                     z=[(-1, 1, -1), (1, 1, -1), (1, -1, -1), (-1, -1, -1)], Z=[(-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)])
        for name, corners in sides.items():
            if name not in skip:
                self.face([p(*q) for q in corners], slot)

    def tube(self, a, b, radius, slot, sides=8, caps=False):
        a, b = np.asarray(a, float), np.asarray(b, float)
        d = (b - a) / np.linalg.norm(b - a)
        s = np.cross(d, (0, 0, 1.) if abs(d[2]) < .9 else (1., 0, 0))
        s /= np.linalg.norm(s)
        t = np.cross(s, d)
        ring = [s * math.cos(i * math.tau / sides) * radius + t * math.sin(i * math.tau / sides) * radius for i in range(sides)]
        length = np.linalg.norm(b - a)
        for i in range(sides):
            p, q = ring[i], ring[(i + 1) % sides]
            u, w = i * math.tau * radius / sides, (i + 1) * math.tau * radius / sides
            self.face([a + p, b + p, b + q, a + q], slot, [(u, 0), (u, length), (w, length), (w, 0)], sides > 4)
        if caps:
            self.face([b + r for r in reversed(ring)], slot)
            self.face([a + r for r in ring], slot)

    def grid(self, at, nu, nv, slot, uv, smooth=True):
        """A sheet of nu by nv faces through at(u, v), u and v from 0 to 1."""
        for i in range(nu):
            for j in range(nv):
                q = [(i / nu, j / nv), ((i + 1) / nu, j / nv), ((i + 1) / nu, (j + 1) / nv), (i / nu, (j + 1) / nv)]
                self.face([at(*c) for c in q], slot, [uv(*c) for c in q], smooth)


def dome(n, count):
    """Cosine-distributed directions around a normal."""
    n = n / np.linalg.norm(n)
    s = np.cross(n, (0, 0, 1.) if abs(n[2]) < .9 else (1., 0, 0))
    s /= np.linalg.norm(s)
    t = np.cross(n, s)
    k = np.arange(count) + .5
    r, a = np.sqrt(k / count), k * 2.39996
    return np.outer(r * np.cos(a), s) + np.outer(r * np.sin(a), t) + np.outer(np.sqrt(1 - k / count), n)


def sky(tree, point, normal, rays=40):
    """Cosine-weighted share of the sky seen from a point."""
    seen = 0
    for d in dome(np.asarray(normal, float), rays):
        if d[2] > 0 and tree.ray_cast(Vector(point) + Vector(normal) * .04, Vector(d))[0] is None:
            seen += 1
    return seen / rays


def write(name, mesh, occlusion=False, weld=False):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    data = bpy.data.meshes.new(name)
    data.from_pydata([tuple(p) for p in mesh.v], [], mesh.faces)
    data.uv_layers.new(name="UVMap").data.foreach_set("uv", np.array(mesh.uv, float).ravel())
    for slot in mesh.slots:
        data.materials.append(bpy.data.materials.new(slot))
    data.polygons.foreach_set("material_index", mesh.slot)
    data.polygons.foreach_set("use_smooth", mesh.smooth)
    tree = None
    if occlusion:
        tree = BVHTree.FromPolygons([tuple(p) for p in mesh.v], mesh.faces)
        colour, known = np.ones((len(mesh.v), 4)), {}
        for face, poly in zip(mesh.faces, data.polygons):
            n = tuple(poly.normal)
            centre = np.mean([mesh.v[i] for i in face], 0)
            for i in face:
                p = mesh.v[i] * .97 + centre * .03     # just inside the face, clear of its neighbours
                key = (*np.round(mesh.v[i], 2), *np.round(n, 1))
                if key not in known:
                    known[key] = sky(tree, p, n, 32)
                colour[i, :3] = known[key]
        data.color_attributes.new("Sky", "FLOAT_COLOR", "CORNER").data.foreach_set("color", colour.ravel())
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    if weld:
        # Shared vertices give curved surfaces smooth normals.
        import bmesh
        bm = bmesh.new()
        bm.from_mesh(data)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        bm.to_mesh(data)
        bm.free()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE / (name + ".blend")), compress=True)
    bpy.ops.export_scene.gltf(filepath=str(MODELS / (name + ".glb")), export_format="GLB", export_yup=True, export_animations=False,
                              export_materials="EXPORT", export_image_format="NONE", export_vertex_color="ACTIVE" if occlusion else "NONE")
    print(name, len(data.polygons), "faces", flush=True)
    return tree


# ---------------------------------------------------------------- pitch, goals, ball

def pitch():
    m = Mesh()
    # Lines, stripes and wear are drawn by the turf shader. The grid only carries them.
    m.face([(-59, -39.5, 0), (59, -39.5, 0), (59, 39.5, 0), (-59, 39.5, 0)], "Turf")
    for sx in (-1, 1):
        for sy in (-1, 1):
            x, y = END * sx, SIDE * sy
            m.tube((x, y, 0), (x, y, 1.52), .016, "Pole", 10, True)
            m.grid(lambda u, v: (x - sx * u * .42, y, 1.18 + v * .32), 10, 3, "Flag", lambda u, v: (u, v))
    write("Pitch", m, weld=True)


def goals():
    m = Mesh()
    r, c = .06, .06
    for s in (-1, 1):
        x, back = s * END, s * (END + 1.95)
        for j in (-1, 1):
            m.tube((x, j * (POST + c), 0), (x, j * (POST + c), BAR + 2 * c), r, "Post", 28)
        m.tube((x, -POST - 2 * c, BAR + c), (x, POST + 2 * c, BAR + c), r, "Post", 28, True)
        for j in (-1, 1):
            # Poles behind the goal hold the net up by its corners.
            m.tube((s * 54.55, j * 4.6, 0), (s * 54.55, j * 4.6, 2.7), .025, "Steel", 12, True)
            m.tube((s * 54.55, j * 4.6, 2.66), (back, j * (POST + c), BAR + .02), .006, "Steel", 4)
        m.tube((back, -POST - c, .03), (back, POST + c, .03), .022, "Steel", 8)
        for j in (-1, 1):
            m.tube((x, j * (POST + c), .03), (back, j * (POST + c), .03), .022, "Steel", 8)
        w, top = POST + c, BAR + c
        # The cloth sags a little between its supports.
        sag = lambda u, v, a: -a * math.sin(math.pi * u) * math.sin(math.pi * v)
        m.grid(lambda u, v: (back + s * sag(u, v, .10), (2 * u - 1) * w, v * top), 40, 14, "Net", lambda u, v: (u * 2 * w, v * top))
        m.grid(lambda u, v: (x + (back - x) * v, (2 * u - 1) * w, top + sag(u, v, .07)), 40, 10, "Net", lambda u, v: (u * 2 * w, v * 1.95))
        for j in (-1, 1):
            m.grid(lambda u, v: (x + (back - x) * u, j * (w + sag(u, v, .05)), v * top), 10, 14, "Net", lambda u, v: (u * 1.95, v * top))
    write("Goals", m, weld=True)


def ball():
    m = Mesh()
    at = lambda u, v: (.11 * math.cos(u * math.tau) * math.sin(v * math.pi), .11 * math.sin(u * math.tau) * math.sin(v * math.pi), -.11 * math.cos(v * math.pi))
    m.grid(at, 48, 24, "Ball", lambda u, v: (u, v))
    write("Ball", m, weld=True)


# ---------------------------------------------------------------- stadium

def stations():
    """Points of the sweep: centre, outward normal, whether an aisle runs there. A point at distance d is centre + n (CORNER + d)."""
    out = []
    hx, hy = FRONT_X - CORNER, FRONT_Y - CORNER
    legs = [((hx, -hy), (hx, hy), 0), ((hx, hy), (-hx, hy), 90), ((-hx, hy), (-hx, -hy), 180), ((-hx, -hy), (hx, -hy), 270)]
    for a, b, angle in legs:
        n = (round(math.cos(math.radians(angle))), round(math.sin(math.radians(angle))))
        length = math.dist(a, b)
        bays = round(length / 12.6)
        for i in range(bays * 2):
            t = i / (bays * 2)
            out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, *n, i % 2 == 0))
        for i in range(9):
            q = math.radians(angle + i * 10)
            out.append((*b, math.cos(q), math.sin(q), i % 3 == 0))
    return out


STATIONS = stations()
COUNT = len(STATIONS)


def at(i, d, z=None):
    cx, cy, nx, ny, _ = STATIONS[i % COUNT]
    p = (cx + nx * (CORNER + d), cy + ny * (CORNER + d))
    return p if z is None else (*p, z)


# The players' tunnel: its place in the middle of the stand opposite the main camera, half the width of the portal and of the way through it,
# the height of the way and of the portal, and how far it goes in.
TUNNEL = min(range(COUNT), key=lambda i: math.dist(at(i, 0), (0, FRONT_Y)))
PORTAL, WAY, HEAD, LINTEL, DEEP = 3.4, 2.5, 2.65, 4.0, 11.0


def spans(i, open_way):
    """The parts of the bay between stations i and i + 1 that are there, from 0 to 1: all of it, or up to the players' tunnel."""
    if not open_way or i not in (TUNNEL - 1, TUNNEL):
        return 0, 1
    cut = PORTAL / math.dist(at(i, 0), at(i + 1, 0))
    return (0, 1 - cut) if i == TUNNEL - 1 else (cut, 1)


def sweep(m, d0, z0, d1, z1, slot, flip=False, open_way=False):
    """A band of the bowl from (d0, z0) to (d1, z1). Seen from the pitch side or from above unless flipped."""
    slope = math.hypot(d1 - d0, z1 - z0)
    along = 0
    for i in range(COUNT):
        s, t = spans(i, open_way)
        a, b, c, e = (np.array(at(k, d, z)) for k, d, z in ((i, d0, z0), (i + 1, d0, z0), (i + 1, d1, z1), (i, d1, z1)))
        step = math.dist(a, b)
        q = [a + (b - a) * s, a + (b - a) * t, e + (c - e) * t, e + (c - e) * s]
        uv = [(along + step * k, z0 + d0 + slope * v) for k, v in ((s, 0), (t, 0), (t, 1), (s, 1))]
        m.face(q[::-1] if not flip else q, slot, uv[::-1] if not flip else uv)
        along += step


def rows(tier):
    """Distance and height of each row's tread."""
    n, z = tier["rows"], tier["z"]
    for i in range(n):
        yield i, tier["d"] + i * tier["depth"], z
        z += tier["rise"][0] + (tier["rise"][1] - tier["rise"][0]) * i / (n - 1)


def tier_top(tier):
    *_, (i, d, z) = rows(tier)
    return d + tier["depth"], z


# Openings in the seating: the players' tunnel, and the stair mouths of the upper tier. (tier, station, half width, first row, last row)
def mouths():
    out = [("lower", TUNNEL, PORTAL, 0, 6)]
    aisles = [i for i in range(COUNT) if STATIONS[i][4]]
    out += [("upper", i, 1.5, 5, 9) for i in aisles[1::2]]
    return out


def tiers(m):
    gaps = mouths()
    for name, tier in (("lower", LOWER), ("upper", UPPER)):
        last = None
        for i, d, z in rows(tier):
            way = name == "lower" and i <= 6
            if last is not None:
                sweep(m, d, last, d, z, "Concrete", open_way=way)
            sweep(m, d, z, d + tier["depth"], z, "Concrete", open_way=way)
            last = z
            # Two half steps per row in each aisle.
            following = z + tier["rise"][0] + (tier["rise"][1] - tier["rise"][0]) * i / (tier["rows"] - 1)
            for k, s in enumerate(STATIONS):
                if s[4] and not any(g[0] == name and g[1] == k and g[3] <= i <= g[4] for g in gaps):
                    x, y = at(k, d + tier["depth"] * .75)
                    h = (following - z) / 2
                    m.box((x, y, z + h / 2), (AISLE - .1, tier["depth"] * .5, h), "Stair", (-s[3], s[2]), skip="zYxX")
    for name, k, half, first, final in gaps[1:]:
        table = {i: (d, z) for i, d, z in rows(UPPER)}
        cx, cy, nx, ny, _ = STATIONS[k]
        d0, z0 = table[first]
        d1, z1 = table[final]
        top = z0 + 2.45
        across = (-ny, nx)
        middle = at(k, (d0 + d1) / 2 + .1)
        depth = d1 - d0 + .6
        # A concrete portal, and the light of the concourse behind it.
        for side in (-1, 1):
            m.box((middle[0] + across[0] * side * half, middle[1] + across[1] * side * half, (z0 + top + .5) / 2), (.25, depth, top + .5 - z0), "Wall", across)
        m.box((*middle, top + .1), (half * 2, depth, .2), "Wall", across)
        front = at(k, d0 + .35)
        m.box((*front, (z0 + top) / 2), (half * 2, .02, top - z0), "Mouth", across, skip="zZxX")


def tunnel(m):
    """The way from the dressing rooms: a portal in the stand with a lit board over it, a passage with lamps in its ceiling and doors at its
    end, and a clear canopy out to the pitch."""
    front, inner = FRONT_Y - .3, FRONT_Y + 5.4
    middle, depth = (front + inner) / 2, inner - front
    for s in (-1, 1):
        m.box((s * (PORTAL + WAY) / 2, middle, LINTEL / 2), (PORTAL - WAY, depth, LINTEL), "Cladding")
        # Walls of the passage, with a pale band at the height of a hand.
        x, end = s * WAY, FRONT_Y + DEEP
        for low, high, slot in ((0, 1.0, "Cladding"), (1.0, 1.12, "Roof"), (1.12, HEAD, "Wall")):
            wall = [(x, inner, low), (x, end, low), (x, end, high), (x, inner, high)]
            m.face(wall if s > 0 else wall[::-1], slot)
        # Lamps along the ceiling.
        x = s * 1.1
        m.face([(x - .14, front + .5, HEAD - .02), (x - .14, end - .4, HEAD - .02), (x + .14, end - .4, HEAD - .02), (x + .14, front + .5, HEAD - .02)], "Lamp")
        # Double doors.
        m.box((s * .82, end - .05, 1.08), (1.56, .06, 2.16), "Cladding")
        m.box((s * .82, end - .09, 1.45), (.5, .04, .9), "Mouth")
        m.box((s * .16, end - .12, 1.05), (.05, .05, .5), "Steel")
    m.box((0, middle, (HEAD + LINTEL) / 2), (WAY * 2, depth, LINTEL - HEAD), "Cladding")
    m.face([(-WAY, inner, HEAD), (-WAY, FRONT_Y + DEEP, HEAD), (WAY, FRONT_Y + DEEP, HEAD), (WAY, inner, HEAD)], "Wall")
    m.face([(-WAY, FRONT_Y + DEEP, 0), (-WAY, FRONT_Y + DEEP, HEAD), (WAY, FRONT_Y + DEEP, HEAD), (WAY, FRONT_Y + DEEP, 0)][::-1], "Wall")
    m.face([(-WAY, front, .01), (WAY, front, .01), (WAY, FRONT_Y + DEEP, .01), (-WAY, FRONT_Y + DEEP, .01)], "Track")
    m.face([(-PORTAL, front - .03, HEAD + .3), (PORTAL, front - .03, HEAD + .3), (PORTAL, front - .03, LINTEL - .06), (-PORTAL, front - .03, LINTEL - .06)], "Boards",
           [(0, 0), (PORTAL * 2, 0), (PORTAL * 2, 1), (0, 1)])
    # The canopy: hoops and a clear skin.
    bend = [math.pi * k / 12 for k in range(13)]
    arch = [(-2.3, 0)] + [(-2.3 * abs(math.cos(a)) ** .6 * math.copysign(1, math.cos(a)), 1.55 + .95 * math.sin(a) ** .8) for a in bend] + [(2.3, 0)]
    hoops = np.linspace(front - .1, front - 3.0, 4)
    for (x0, z0), (x1, z1) in zip(arch, arch[1:]):
        m.face([(x0, hoops[0], z0), (x0, hoops[-1], z0), (x1, hoops[-1], z1), (x1, hoops[0], z1)], "Shelter")
        for y in hoops:
            m.tube((x0, y, z0), (x1, y, z1), .024, "Truss", 6)


def bowl(m):
    tiers(m)
    tunnel(m)
    low_d, low_z = tier_top(LOWER)
    up_d, up_z = tier_top(UPPER)
    # Front wall and its rail.
    sweep(m, -.18, 0, -.18, LOWER["z"], "Wall", open_way=True)
    sweep(m, -.18, LOWER["z"], 0, LOWER["z"], "Wall", open_way=True)
    for z in (.45, .9):
        for i in range(COUNT):
            a, b = (np.array(at(k, -.09, LOWER["z"] + z)) for k in (i, i + 1))
            s, t = spans(i, True)
            m.tube(a + (b - a) * s, a + (b - a) * t, .022, "Steel", 4)
    # Behind the lower tier: a walkway and a storey of glazed boxes under the upper tier.
    sweep(m, low_d, low_z, low_d + 1.4, low_z, "Concrete")
    glass = low_d + 1.4
    lip = UPPER["z"] - 1.9
    sweep(m, glass, low_z, glass, lip + .4, "Glass")
    for i in range(COUNT):
        cx, cy, nx, ny, _ = STATIONS[i]
        m.box((*at(i, glass - .06), (low_z + lip) / 2 + .2), (.16, .16, lip + .4 - low_z), "Steel", (-ny, nx), skip="zZ")
    # Upper tier: soffit, fascia with a light ribbon, parapet and rail.
    sweep(m, UPPER["d"] - .55, lip, glass, lip + .4, "Wall", flip=True)
    sweep(m, UPPER["d"] - .55, lip, UPPER["d"] - .55, lip + .35, "Wall")
    sweep(m, UPPER["d"] - .58, lip + .35, UPPER["d"] - .58, lip + 1.35, "Ribbon")
    sweep(m, UPPER["d"] - .55, lip + 1.35, UPPER["d"] - .55, UPPER["z"] + .55, "Wall")
    sweep(m, UPPER["d"] - .55, UPPER["z"] + .55, UPPER["d"] - .35, UPPER["z"] + .55, "Wall")
    sweep(m, UPPER["d"] - .35, UPPER["z"] + .55, UPPER["d"] - .35, UPPER["z"], "Wall", flip=True)
    sweep(m, UPPER["d"] - .35, UPPER["z"], UPPER["d"], UPPER["z"], "Concrete")
    # Back wall and the outside of the ground.
    roof = lambda d: 32.4 - .035 * d
    back = up_d + 2.4
    sweep(m, up_d, up_z, back, up_z, "Concrete")
    sweep(m, back, up_z, back, roof(back), "Cladding")
    sweep(m, back + .4, -1, back + .4, roof(back) + .8, "Cladding", flip=True)
    # Roof: a white deck carried by trusses, with a clear strip along its inner edge that lets light onto the grass.
    edge, clear = 1.5, 4.5
    sweep(m, clear, roof(clear), back + .4, roof(back), "Roof", flip=True)
    sweep(m, clear, roof(clear) + .3, back + .4, roof(back) + .8, "Roof")
    sweep(m, edge, roof(edge), clear, roof(clear), "Skylight", flip=True)
    sweep(m, edge, roof(edge) - .45, edge, roof(edge) + .35, "Roof")
    sweep(m, edge + .3, roof(edge) - .45, edge + .3, roof(edge) + .35, "Roof", flip=True)
    for i in range(COUNT):
        if not STATIONS[i][4]:
            continue
        depth = lambda d: .7 + 2.6 * (d - edge) / (back - edge)
        knots = np.linspace(edge + .3, back, 9)
        for a, b in zip(knots, knots[1:]):
            m.tube(at(i, a, roof(a) - .08), at(i, b, roof(b) - .08), .11, "Truss", 6)
            m.tube(at(i, a, roof(a) - depth(a)), at(i, b, roof(b) - depth(b)), .13, "Truss", 6)
            m.tube(at(i, a, roof(a) - depth(a)), at(i, b, roof(b) - .08), .07, "Truss", 4)
        m.tube(at(i, back - .4, up_z), at(i, back - .4, roof(back)), .22, "Truss", 8)
    # Floodlights hang in rows from the inner edge.
    for i in range(COUNT):
        cx, cy, nx, ny, _ = STATIONS[i]
        for t in (.2, .4, .6, .8):
            p, q = np.array(at(i, edge + .9)), np.array(at(i + 1, edge + .9))
            x, y = p + (q - p) * t
            z = roof(edge) - .75
            m.box((x, y, z), (.8, .28, .5), "Truss", (-ny, nx), skip="y")
            c, a, n = np.array([x, y, z]), np.array([-ny, nx, 0.]), np.array([-nx, -ny, 0.])
            up = np.array([0, 0, 1.])
            f = c + n * .145
            m.face([f + a * .36 - up * .2, f - a * .36 - up * .2, f - a * .36 + up * .2, f + a * .36 + up * .2], "Lamp", [(1, 0), (0, 0), (0, 1), (1, 1)])
    # Video screens above the corners of the upper tier's ends.
    for sx in (-1, 1):
        x = sx * (FRONT_X + 9.0)
        y, w, h, z = 0, 13.0, 6.2, 26.6
        a = -sx
        m.box((x + sx * .35, y, z), (.6, w + .6, h + .6), "Dark")
        f = x + sx * .04
        q = [(f, y + a * -w / 2, z - h / 2), (f, y + a * w / 2, z - h / 2), (f, y + a * w / 2, z + h / 2), (f, y + a * -w / 2, z + h / 2)]
        m.face(q, "Screen", [(0, 0), (1, 0), (1, 1), (0, 1)])
        for j in (-1, 1):
            m.tube((x + sx * .35, y + j * 5, z + h / 2), (x + sx * .35, y + j * 5, 32), .08, "Truss", 6)


def surround(m):
    # Hard standing between the grass and the stands.
    ring = [at(i, 0, -.05) for i in range(COUNT)]
    m.face(ring, "Track")
    # Advertising boards along the far touchline and behind both goals, leaning back a little.
    def board(a, b):
        a, b = np.array([*a, 0.]), np.array([*b, 0.])
        length = np.linalg.norm(b - a)
        along = (b - a) / length
        out = np.array([along[1], -along[0], 0.])      # towards the pitch
        up = np.array([0, 0, .92]) - out * .10
        low = np.array([0, 0, .06])
        m.face([a + low, b + low, b + low + up, a + low + up], "Boards", [(0, 0), (length, 0), (length, 1), (0, 1)])
        deep = -out * .16
        m.face([b + low + deep, a + low + deep, a + low + up + deep, b + low + up + deep], "Dark")
        m.face([a + low + up, b + low + up, b + low + up + deep, a + low + up + deep], "Dark")
        for p, q in ((a, 1), (b, -1)):
            f = [p + low, p + low + up, p + low + up + deep, p + low + deep]
            m.face(f if q > 0 else f[::-1], "Dark")
    y, x = 37.6, 56.9
    board((3.6, y), (51.6, y))
    board((-51.6, y), (-3.6, y))
    board((x, 30), (x, -30))
    board((-x, -30), (-x, 30))
    # Team benches either side of the tunnel, under curved clear shelters.
    for s in (-1, 1):
        cx, half = s * 14.0, 5.6
        arch = [(40.3, .1), (40.3, 1.5), (40.15, 1.95), (39.75, 2.2), (39.2, 2.28), (38.6, 2.2)]
        for (y0, z0), (y1, z1) in zip(arch, arch[1:]):
            m.face([(cx - half, y0, z0), (cx + half, y0, z0), (cx + half, y1, z1), (cx - half, y1, z1)], "Shelter")
        for k in range(5):
            px = cx - half + k * half / 2
            for (y0, z0), (y1, z1) in zip(arch, arch[1:]):
                m.tube((px, y0, z0), (px, y1, z1), .03, "Steel", 6)
        m.box((cx, 39.5, .06), (half * 2, 1.8, .12), "Concrete")
        for k in range(12):
            px = cx + (k - 5.5) * .9
            m.box((px, 39.45, .52), (.52, .5, .12), "Bench")
            m.box((px, 39.72, .95), (.52, .12, .9), "Bench")
            m.box((px, 39.5, .29), (.1, .3, .36), "Steel", skip="zZ")


def seats(tree):
    """Every seat as centimetres x, height, z, sky 0-255, and heading in 1/10000 turns, in Godot axes."""
    gaps, out = mouths(), []
    aisles = [i for i in range(COUNT) if STATIONS[i][4]]
    for name, tier in (("lower", LOWER), ("upper", UPPER)):
        for row, d, z in rows(tier):
            for a, b in zip(aisles, aisles[1:] + [aisles[0] + COUNT]):
                points = np.array([at(i, d + .5) for i in range(a, b + 1)])
                steps = np.linalg.norm(np.diff(points, axis=0), axis=1)
                along = np.r_[0, np.cumsum(steps)]
                free = along[-1] - AISLE
                n = int(free / SEAT)
                for k in range(n):
                    s = AISLE / 2 + free * (k + .5) / n
                    x, y = np.interp(s, along, points[:, 0]), np.interp(s, along, points[:, 1])
                    if any(g[0] == name and g[3] - 1 <= row <= g[4] and math.dist((x, y), at(g[1], d + .5)) < g[2] + .45 for g in gaps):
                        continue
                    q = np.interp(s, along, np.arange(len(points)))
                    i = a + min(int(q), len(points) - 2)
                    t = q - int(q)
                    nx = STATIONS[i % COUNT][2] * (1 - t) + STATIONS[(i + 1) % COUNT][2] * t
                    ny = STATIONS[i % COUNT][3] * (1 - t) + STATIONS[(i + 1) % COUNT][3] * t
                    # Heading about Godot's up axis: 0 faces +z, which is this file's -y.
                    out.append((x, z, -y, math.atan2(-nx, ny) / math.tau, name == "upper", row))
    light = {}
    for x, z, y, *_ in out:
        key = (round(x / 5), round(y / 5), round(z / 1.5))
        if key not in light:
            light[key] = sky(tree, (x, -y, z + .9), (0, 0, 1.), 32)
    data = bytearray(b"SEAT" + struct.pack("<i", len(out)))
    for x, z, y, turn, upper, row in out:
        value = light[(round(x / 5), round(y / 5), round(z / 1.5))]
        data += struct.pack("<hhhhBB", round(x * 100), round(z * 100), round(y * 100), round(turn * 10000), round(value * 255), row + 32 * upper)
    (MODELS / "Seats.bin").write_bytes(data)
    print("Seats", len(out), len(data), "bytes")


def stadium():
    m = Mesh()
    bowl(m)
    surround(m)
    seats(write("Stadium", m, occlusion=True))


if __name__ == "__main__":
    parts = dict(Pitch=pitch, Goals=goals, Ball=ball, Stadium=stadium)
    chosen = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name in chosen or parts:
        parts[name]()
