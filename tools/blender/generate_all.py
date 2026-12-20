"""Generate metre-scale match assets. Blender Z is up."""
import bpy
import math as m
from pathlib import Path

out = Path(__file__).resolve().parents[2] / "godot/models"
out.mkdir(parents=True, exist_ok=True)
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


def finish(name, color):
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(materials[color])
    return obj


def box(pos, size, c="Chalk"):
    mesh = bpy.data.meshes.new(c)
    obj = bpy.data.objects.new(c, mesh)
    bpy.context.collection.objects.link(obj)
    mesh.from_pydata(
        [(x * size[0] / 2, y * size[1] / 2, z * size[2] / 2) for z in [-1, 1] for y in [-1, 1] for x in [-1, 1]],
        [],
        [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)],
    )
    obj.location = pos
    mesh.materials.append(materials[c])
    return obj


def oval(pos, size, c):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=16, radius=1, location=pos)
    obj = finish(c, c)
    obj.scale = size
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj


def cylinder(pos, radius, depth, rot, c, verts=28):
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


def arc(x, y, r, start=0, end=2 * m.pi):
    steps = 96
    for i in range(steps):
        a = start + (i + .5) * (end - start) / steps
        mark = box((x + r * m.cos(a), y + r * m.sin(a), .008), (.12, r * (end - start) / steps + .012, .012))
        mark.rotation_euler.z = a


# Pitch: 105 x 68 playing surface on a 118 x 79 surround.
box((0, 0, -.09), (118, 79, .16), "Turf")
for i in range(20):
    box((-52.5 + (i + .5) * 5.25, 0, -.008), (5.25, 68, .016), "Stripe" if i % 2 else "Turf")
arc(0, 0, 9.15)
box((0, 0, .008), (.12, 68, .012))
oval((0, 0, .012), (.16, .16, .012), "Chalk")
for s in (-1, 1):
    box((52.5 * s, 0, .008), (.12, 68, .012))
    box((0, 34 * s, .008), (105, .12, .012))
    oval((41.5 * s, 0, .012), (.16, .16, .012), "Chalk")
    a = m.acos(5.5 / 9.15)
    arc(41.5 * s, 0, 9.15, (m.pi if s > 0 else 0) - a, (m.pi if s > 0 else 0) + a)
    for d, w in [(16.5, 40.32), (5.5, 18.32)]:
        box(((52.5 - d) * s, 0, .008), (.12, w, .012))
        for j in (-1, 1):
            box(((52.5 - d / 2) * s, j * w / 2, .008), (d, .12, .012))
    for j in (-1, 1):
        a = m.atan2(-j, -s)
        arc(52.5 * s, 34 * j, 1, a - m.pi / 4, a + m.pi / 4)
        cylinder((52.5 * s, 34 * j, .77), .02, 1.54, (0, 0, 0), "Steel", 12)
        box((52.5 * s + .22 * s, 34 * j, 1.4), (.44, .02, .28), "Gold")
export("Pitch")

# Goals: round posts and subdivided net cloth. Stanchions at ±54.55 keep the 109.15 m span.
for s in (-1, 1):
    cylinder((52.5 * s, 0, 2.5), .06, 7.56, (m.pi / 2, 0, 0), "Post")
    box((54.3 * s, 0, .025), (.055, 7.46, .05), "Steel")
    for j in (-1, 1):
        cylinder((52.5 * s, 3.72 * j, 1.25), .06, 2.5, (0, 0, 0), "Post")
        box((54.55 * s, 3.86 * j, 1.39), (.05, .05, 2.78), "Steel")
        box((53.4 * s, 3.72 * j, .03), (1.8, .055, .06), "Steel")
    plane((54.28 * s, 0, 1.22), (7.44, 2.44), (0, m.pi / 2, 0), "Net", 28)
    plane((53.4 * s, 0, 2.44), (1.8, 7.44), (0, 0, 0), "Net", 20)
    for j in (-1, 1):
        plane((53.4 * s, 3.72 * j, 1.22), (1.8, 2.44), (m.pi / 2, 0, 0), "Net", 16)
bpy.ops.wm.save_as_mainfile(filepath=str(Path(__file__).parent / "Goals.blend"), compress=True)
export("Goals")

# Classic truncated-icosahedron ball: 0.22 m diameter.
bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=4, radius=.11)
obj = finish("Ball", "Chalk")
obj.data.materials.append(materials["Panel"])
for f in obj.data.polygons:
    f.use_smooth = True
    if max(f.center.normalized().dot(v.co.normalized()) for v in list(obj.data.vertices)[:12]) > .948:
        f.material_index = 1
export("Ball")

# Stadium bowl. End-stand boxes at ±76.5 m keep the 153 m contract width.
for s in (-1, 1):
    for i in range(18):
        top = .4 + i * .795 + (2.2 if i >= 9 else 0)
        color = "Seats" if i % 5 else "Steel"
        box((0, s * (40 + i), top / 2), (116, 1, top), color)
        box((s * (59 + i), 0, top / 2), (1, 80, top), color)
    for y, z, w, c in [(37.2, .52, 1, "LED"), (48.55, 7.92, .68, "LED"), (54, 20, .54, "Roof")]:
        depth = 12 if c == "Roof" else .13
        box((0, s * y, z), (116, depth, w), c)
        box((s * (y + 19), 0, z), (min(depth, 7), 73, w), c)
    for i in range(-7, 8):
        box((i * 7.5, s * 57, 16), (.28, .32, 8), "Steel")
        box((i * 7.5, s * 53.7, 19.4), (.28, 11.7, .66), "Steel")
        box((i * 7.5, s * 48, 19.4), (6.7, .35, .22), "Lamp")
    for i in range(-5, 6):
        box((s * 75, i * 7, 16), (.3, .3, 8), "Steel")
        box((s * 71, i * 7, 19.55), (6.8, .22, .4), "Steel")
    for j in (-1, 1):
        box((56 * s, 37 * j, 13), (.38, .38, 26), "Steel")
        box((56 * s, 37 * j, 26), (7, .5, 3), "Steel")
        for k in range(9):
            for l in range(3):
                box((56 * s + (k - 4) * .75, 36.68 * j, 25.2 + l * .8), (.6, .26, .62), "Lamp")
export("Stadium")
