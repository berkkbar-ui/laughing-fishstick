"""Generate metre-scale match assets. Blender Z is up."""
import bpy
import math as m
from pathlib import Path

out = Path(__file__).resolve().parents[2] / "godot/models"
out.mkdir(parents=True, exist_ok=True)
blend = Path(__file__).resolve().parent
bpy.ops.wm.read_factory_settings(use_empty=True)
materials = {}


def mat(name, rgb):
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*rgb, 1)
    materials[name] = material


mat("Chalk", (.96, .99, 1))
mat("Turf", (.05, .29, .072))
mat("Stripe", (.066, .34, .09))
mat("Steel", (.036, .062, .088))
mat("Seats", (.04, .19, .32))
mat("Panel", (.022, .029, .064))
mat("Gold", (1, .48, .03))
mat("Net", (.65, .76, .82))
mat("Roof", (.036, .052, .084))
mat("LED", (.02, .3, .6))
mat("Lamp", (.9, .98, 1))
mat("Post", (.93, .95, .97))


def export(name):
    bpy.ops.object.select_all(action="DESELECT")
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.object.name = name + "Mesh"
    bpy.ops.export_scene.gltf(
        filepath=str(out / (name + ".glb")),
        export_format="GLB",
        export_animations=False,
        export_yup=True,
    )
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()


def save(name):
    bpy.ops.wm.save_as_mainfile(filepath=str(blend / (name + ".blend")), compress=True)


def finish(name, color):
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(materials[color])
    return obj


def box(pos, size, c="Chalk"):
    mesh = bpy.data.meshes.new(c)
    obj = bpy.data.objects.new(c, mesh)
    bpy.context.collection.objects.link(obj)
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    mesh.from_pydata(
        [(-hx, -hy, -hz), (hx, -hy, -hz), (-hx, hy, -hz), (hx, hy, -hz),
         (-hx, -hy, hz), (hx, -hy, hz), (-hx, hy, hz), (hx, hy, hz)],
        [],
        [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)],
    )
    obj.location = pos
    mesh.materials.append(materials[c])
    return obj


def oval(pos, size, c, segments=32, rings=20):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, radius=1, location=pos)
    obj = finish(c, c)
    obj.scale = size
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj


def cylinder(pos, radius, depth, rot, c, verts=36):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=pos, rotation=rot)
    obj = finish(c, c)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj


def plane(pos, size, rot, c, cuts=12):
    bpy.ops.mesh.primitive_grid_add(x_subdivisions=cuts, y_subdivisions=cuts, size=1, location=pos, rotation=rot)
    obj = finish(c, c)
    obj.scale = (size[0], size[1], 1)
    return obj


def arc(x, y, r, start=0, end=2 * m.pi, width=.12, steps=128):
    span = end - start
    for i in range(steps):
        a = start + (i + .5) * span / steps
        mark = box((x + r * m.cos(a), y + r * m.sin(a), .008), (width, r * span / steps + .01, .012))
        mark.rotation_euler.z = a


def disc(x, y, r, c="Chalk"):
    cylinder((x, y, .012), r, .01, (0, 0, 0), c, 28)


# Pitch: 105 x 68 playing surface on a 118 x 79 surround.
box((0, 0, -.09), (118, 79, .16), "Turf")
for i in range(20):
    box((-52.5 + (i + .5) * 5.25, 0, -.008), (5.25, 68, .016), "Stripe" if i % 2 else "Turf")
# Worn goalmouths and centre circle keep the same metre layout as the chalk.
for s in (-1, 1):
    box((48.6 * s, 0, -.004), (7.6, 18.4, .01), "Turf")
box((0, 0, -.004), (18.4, 18.4, .01), "Turf")
arc(0, 0, 9.15, steps=160)
box((0, 0, .008), (.12, 68, .012))
disc(0, 0, .16)
for s in (-1, 1):
    box((52.5 * s, 0, .008), (.12, 68, .012))
    box((0, 34 * s, .008), (105, .12, .012))
    disc(41.5 * s, 0, .16)
    a = m.acos(5.5 / 9.15)
    arc(41.5 * s, 0, 9.15, (m.pi if s > 0 else 0) - a, (m.pi if s > 0 else 0) + a, steps=72)
    for d, w in [(16.5, 40.32), (5.5, 18.32)]:
        box(((52.5 - d) * s, 0, .008), (.12, w, .012))
        for j in (-1, 1):
            box(((52.5 - d / 2) * s, j * w / 2, .008), (d, .12, .012))
    for j in (-1, 1):
        a = m.atan2(-j, -s)
        arc(52.5 * s, 34 * j, 1, a - m.pi / 4, a + m.pi / 4, steps=28)
        cylinder((52.5 * s, 34 * j, .77), .018, 1.54, (0, 0, 0), "Steel", 16)
        cylinder((52.5 * s, 34 * j, 1.52), .028, .04, (0, 0, 0), "Post", 16)
        box((52.5 * s + .22 * s, 34 * j, 1.4), (.44, .02, .28), "Gold")
    # Technical area and dugout chalk, still inside the 118 m surround.
    box((s * 12.4, -37.15, .008), (12.2, .1, .012))
    box((s * 6.3, -38.3, .008), (.1, 2.3, .012))
    box((s * 18.5, -38.3, .008), (.1, 2.3, .012))
# Run-off kerb just outside the touchlines.
for s in (-1, 1):
    box((0, 35.15 * s, .02), (106.4, .18, .04), "Steel")
    box((53.7 * s, 0, .02), (.18, 70.1, .04), "Steel")
save("Pitch")
export("Pitch")

# Goals: round posts and subdivided net cloth. Stanchions at ±54.55 keep the 109.15 m span.
for s in (-1, 1):
    cylinder((52.5 * s, 0, 2.5), .06, 7.56, (m.pi / 2, 0, 0), "Post", 40)
    for j in (-1, 1):
        cylinder((52.5 * s, 3.72 * j, 1.25), .06, 2.5, (0, 0, 0), "Post", 40)
        cylinder((52.5 * s, 3.72 * j, 2.5), .072, .08, (m.pi / 2, 0, 0), "Post", 28)
        cylinder((52.5 * s, 3.72 * j, .04), .09, .08, (0, 0, 0), "Steel", 24)
        box((54.55 * s, 3.86 * j, 1.39), (.05, .05, 2.78), "Steel")
        box((54.55 * s, 3.86 * j, 2.8), (.05, .05, .06), "Steel")
        box((53.4 * s, 3.72 * j, .03), (1.8, .055, .06), "Steel")
        box((53.4 * s, 3.72 * j, 2.44), (1.8, .04, .04), "Steel")
        cylinder((53.4 * s, 3.72 * j, 1.22), .018, 2.44, (0, 0, 0), "Steel", 12)
    box((54.3 * s, 0, .025), (.055, 7.46, .05), "Steel")
    box((54.3 * s, 0, 2.42), (.04, 7.46, .04), "Steel")
    plane((54.28 * s, 0, 1.22), (7.44, 2.44), (0, m.pi / 2, 0), "Net", 48)
    plane((53.4 * s, 0, 2.44), (1.8, 7.44), (0, 0, 0), "Net", 36)
    for j in (-1, 1):
        plane((53.4 * s, 3.72 * j, 1.22), (1.8, 2.44), (m.pi / 2, 0, 0), "Net", 28)
save("Goals")
export("Goals")

# Classic truncated-icosahedron ball: 0.22 m diameter.
phi = (1 + 5 ** .5) / 2
raw = []
for a in (-1, 1):
    for b in (-phi, phi):
        raw.extend([(0, a, b), (a, b, 0), (b, 0, a)])
uniq = []
for v in raw:
    if not any(sum((v[i] - u[i]) ** 2 for i in range(3)) < 1e-8 for u in uniq):
        uniq.append(v)
scale = .11 / m.sqrt(1 + phi * phi)
verts = [(v[0] * scale, v[1] * scale, v[2] * scale) for v in uniq]


def dist2(a, b):
    return sum((a[i] - b[i]) ** 2 for i in range(3))


# Neighbours on an icosahedron sit at edge length 2 / sqrt(1+phi^2) after unit scaling of the raw points.
edge = (2 * scale) ** 2 * 1.05
nbrs = [[] for _ in verts]
for i, v in enumerate(verts):
    for j, w in enumerate(verts):
        if i != j and dist2(v, w) < edge:
            nbrs[i].append(j)

faces = []
for i, v in enumerate(verts):
    n = [v[0], v[1], v[2]]
    # Order the five neighbours around the vertex normal.
    axis = n
    helper = (1, 0, 0) if abs(axis[0]) < .9 else (0, 1, 0)
    tx = (axis[1] * helper[2] - axis[2] * helper[1], axis[2] * helper[0] - axis[0] * helper[2], axis[0] * helper[1] - axis[1] * helper[0])
    tl = m.sqrt(sum(c * c for c in tx)) or 1
    tx = (tx[0] / tl, tx[1] / tl, tx[2] / tl)
    ty = (axis[1] * tx[2] - axis[2] * tx[1], axis[2] * tx[0] - axis[0] * tx[2], axis[0] * tx[1] - axis[1] * tx[0])
    ordered = sorted(nbrs[i], key=lambda j: m.atan2(
        sum((verts[j][k] - v[k]) * ty[k] for k in range(3)),
        sum((verts[j][k] - v[k]) * tx[k] for k in range(3)),
    ))
    faces.append(("p", ordered, i))

# Hexagons sit on original icosahedron faces: triples of mutually adjacent vertices.
seen = set()
for i in range(len(verts)):
    for j in nbrs[i]:
        if j <= i:
            continue
        for k in nbrs[i]:
            if k <= j or k not in nbrs[j]:
                continue
            key = tuple(sorted((i, j, k)))
            if key in seen:
                continue
            seen.add(key)
            faces.append(("h", key, None))

# Truncate: each original edge contributes two points at 1/3 and 2/3.
cut = {}
ball_verts = []


def cut_point(a, b):
    key = (a, b)
    if key not in cut:
        pa, pb = verts[a], verts[b]
        p = tuple(pa[i] + (pb[i] - pa[i]) / 3 for i in range(3))
        cut[key] = len(ball_verts)
        ball_verts.append(p)
    return cut[key]


mesh = bpy.data.meshes.new("Ball")
obj = bpy.data.objects.new("Ball", mesh)
bpy.context.collection.objects.link(obj)
polys = []
mat_ids = []
for kind, ids, origin in faces:
    if kind == "p":
        ring = []
        for n, j in enumerate(ids):
            ring.append(cut_point(origin, j))
        polys.append(ring)
        mat_ids.append(1)
    else:
        i, j, k = ids
        # Hexagon walks the six truncated edge points around the face.
        ring = [
            cut_point(i, j), cut_point(j, i),
            cut_point(j, k), cut_point(k, j),
            cut_point(k, i), cut_point(i, k),
        ]
        # Reorder by angle around the face centre so the hex is convex.
        cx = sum(ball_verts[p][0] for p in ring) / 6
        cy = sum(ball_verts[p][1] for p in ring) / 6
        cz = sum(ball_verts[p][2] for p in ring) / 6
        nx, ny, nz = cx, cy, cz
        helper = (1, 0, 0) if abs(nx) < .08 else (0, 1, 0)
        tx = (ny * helper[2] - nz * helper[1], nz * helper[0] - nx * helper[2], nx * helper[1] - ny * helper[0])
        tl = m.sqrt(sum(c * c for c in tx)) or 1
        tx = (tx[0] / tl, tx[1] / tl, tx[2] / tl)
        ty = (ny * tx[2] - nz * tx[1], nz * tx[0] - nx * tx[2], nx * tx[1] - ny * tx[0])
        ring.sort(key=lambda p: m.atan2(
            sum((ball_verts[p][c] - (cx, cy, cz)[c]) * ty[c] for c in range(3)),
            sum((ball_verts[p][c] - (cx, cy, cz)[c]) * tx[c] for c in range(3)),
        ))
        polys.append(ring)
        mat_ids.append(0)

# Project onto the sphere, then scale so the X span stays the 0.22 m contract.
ball_verts = [tuple(c * .11 / m.sqrt(sum(x * x for x in v)) for c in v) for v in ball_verts]
half = max(abs(v[0]) for v in ball_verts)
ball_verts = [tuple(c * .11 / half for c in v) for v in ball_verts]
# Fan-triangulate pentagons and hexagons so the exporter keeps a valid mesh.
tris = []
tri_mats = []
for ring, mid in zip(polys, mat_ids):
    for i in range(1, len(ring) - 1):
        tris.append((ring[0], ring[i], ring[i + 1]))
        tri_mats.append(mid)
mesh.from_pydata(ball_verts, [], tris)
mesh.materials.append(materials["Chalk"])
mesh.materials.append(materials["Panel"])
for poly, mid in zip(mesh.polygons, tri_mats):
    poly.material_index = mid
    poly.use_smooth = True
mesh.update()
# Recessed inner shell reads as panel seams without growing the 0.22 m silhouette.
bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=24, radius=.104, location=(0, 0, 0))
inner = finish("Seam", "Panel")
for poly in inner.data.polygons:
    poly.use_smooth = True
save("Ball")
export("Ball")

# Stadium bowl. End-stand boxes at ±76.5 m keep the 153 m contract width.
for s in (-1, 1):
    for i in range(18):
        top = .4 + i * .795 + (2.2 if i >= 9 else 0)
        color = "Seats" if i % 5 else "Steel"
        box((0, s * (40 + i), top / 2), (116, 1, top), color)
        box((s * (59 + i), 0, top / 2), (1, 80, top), color)
        # Row nosing and a thin seat lip give the terrace a sharper edge.
        box((0, s * (40.48 + i), top + .03), (115.4, .08, .06), "Steel")
        box((s * min(59.46 + i, 76.46), 0, top + .03), (.08, 79.4, .06), "Steel")
        if i % 3 == 0:
            for k in range(-8, 9):
                box((k * 6.4, s * (40.15 + i), top + .18), (.08, .7, .36), "Steel")
            for k in range(-5, 6):
                box((s * (59.15 + i), k * 6.4, top + .18), (.7, .08, .36), "Steel")
    for y, z, w, c in [(37.2, .52, 1, "LED"), (48.55, 7.92, .68, "LED"), (54, 20, .54, "Roof")]:
        depth = 12 if c == "Roof" else .13
        box((0, s * y, z), (116, depth, w), c)
        box((s * (y + 19), 0, z), (min(depth, 7), 73, w), c)
        if c == "LED":
            for k in range(-18, 19):
                box((k * 3.05, s * (y + .08), z), (2.7, .04, w * .72), "Panel")
    for i in range(-7, 8):
        box((i * 7.5, s * 57, 16), (.28, .32, 8), "Steel")
        box((i * 7.5, s * 53.7, 19.4), (.28, 11.7, .66), "Steel")
        box((i * 7.5, s * 48, 19.4), (6.7, .35, .22), "Lamp")
        box((i * 7.5, s * 51.2, 19.15), (.12, 5.4, .12), "Steel")
        box((i * 7.5, s * 57.4, 19.55), (6.9, .18, .18), "Roof")
    for i in range(-5, 6):
        box((s * 75, i * 7, 16), (.3, .3, 8), "Steel")
        box((s * 71, i * 7, 19.55), (6.8, .22, .4), "Steel")
        box((s * 73.2, i * 7, 19.2), (3.4, .12, .12), "Steel")
    # Halfway tunnel mouths and fascia under the main stand.
    box((0, s * 39.55, 1.35), (6.4, .28, 2.7), "Panel")
    box((0, s * 39.7, 2.78), (6.8, .18, .16), "Steel")
    for j in (-1, 1):
        box((56 * s, 37 * j, 13), (.38, .38, 26), "Steel")
        box((56 * s, 37 * j, 26), (7, .5, 3), "Steel")
        box((56 * s, 36.55 * j, 26), (7.2, .12, 3.2), "Panel")
        for k in range(9):
            for l in range(3):
                box((56 * s + (k - 4) * .75, 36.68 * j, 25.2 + l * .8), (.6, .26, .62), "Lamp")
                box((56 * s + (k - 4) * .75, 36.52 * j, 25.2 + l * .8), (.66, .04, .68), "Steel")
save("Stadium")
export("Stadium")
