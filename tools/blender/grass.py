"""Renders one square metre of mown turf that repeats without a seam: godot/textures/grass.jpg and grass_normal.jpg.

blender --background --factory-startup --python tools/blender/grass.py
"""
import math
from pathlib import Path
import bpy
import numpy as np

OUT = Path(__file__).resolve().parents[2] / "godot" / "textures"
SIZE, BLADES = 1024, 120000


def blades(rng):
    """Bent three-part blades. Those near an edge are repeated beyond the opposite one."""
    root = rng.random((BLADES, 2))
    # Tufts lean together.
    k = np.arange(1, 4)
    swirl = sum(np.sin(2 * np.pi * (root @ np.array([(i * 2 + 1), (3 - i)]) + i * .37)) for i in k)
    heading = swirl * 1.4 + rng.normal(0, 1.1, BLADES)
    length, lean, width = rng.uniform(.018, .036, BLADES), rng.uniform(.3, 1.2, BLADES), rng.uniform(.0020, .0036, BLADES)
    extra = [(dx, dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1)]
    keep = [(root + e, np.all((root + e > -.05) & (root + e < 1.05), 1)) for e in extra]
    index = np.concatenate([np.where(m)[0] for _, m in keep])
    at = np.concatenate([r[m] for r, m in keep])
    h, l, a, w = heading[index], length[index], lean[index], width[index]
    ahead, across = np.stack((np.cos(h), np.sin(h)), 1), np.stack((-np.sin(h), np.cos(h)), 1)
    v = []
    for t in (0, .4, .75, 1):
        out = l * np.sin(a * t) * t * 1.05
        up = l * np.cos(a * t * .9) * t
        half = w * (1 - .92 * t ** 2.2) * .5
        for s in (-1, 1):
            v.append(np.concatenate((at + ahead * out[:, None] + across * (half * s)[:, None], up[:, None]), 1))
    v = np.stack(v, 1).reshape(-1, 3)
    start = np.arange(len(index))[:, None] * 8
    faces = np.concatenate([start + np.array([2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2]) for i in range(3)])
    return v, faces, index


def even(path):
    """Divide out everything broader than a tuft, so that the repeat does not show from the stands."""
    image = bpy.data.images.load(str(path))
    a = np.array(image.pixels[:]).reshape(SIZE, SIZE, 4)
    f = np.fft.fftfreq(SIZE)[:, None] ** 2 + np.fft.fftfreq(SIZE)[None] ** 2
    soft = np.exp(-2 * (np.pi * 14) ** 2 * f)
    for c in range(3):
        broad = np.fft.ifft2(np.fft.fft2(a[..., c]) * soft).real
        a[..., c] *= a[..., c].mean() / broad
    image.pixels[:] = np.clip(a, 0, 1).ravel()
    image.file_format = "JPEG"
    image.save()


def main():
    rng = np.random.default_rng(4)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    v, faces, index = blades(rng)
    mesh = bpy.data.meshes.new("Turf")
    mesh.from_pydata(v.tolist(), [], faces.tolist())
    shade = rng.random(BLADES)
    dry = rng.random(BLADES) < .03
    fresh = np.stack((.075 + .075 * shade, .21 + .13 * shade, .022 + .02 * shade), 1)
    fresh[dry] = np.stack((.34 + .1 * shade, .32 + .08 * shade, .12 + 0 * shade), 1)[dry]
    colour = np.ones((len(v), 4))
    colour[:, :3] = np.repeat(fresh[index], 8, 0) * np.tile(np.repeat([.55, .8, 1, 1.1], 2), len(index))[:, None]
    mesh.color_attributes.new("Tint", "FLOAT_COLOR", "POINT").data.foreach_set("color", colour.ravel())
    turf = bpy.data.materials.new("Turf")
    turf.use_nodes = True
    mesh.materials.append(turf)
    scene.collection.objects.link(bpy.data.objects.new("Turf", mesh))
    ground = bpy.data.meshes.new("Soil")
    ground.from_pydata([(-1, -1, 0), (2, -1, 0), (2, 2, 0), (-1, 2, 0)], [], [(0, 1, 2, 3)])
    soil = bpy.data.materials.new("Soil")
    soil.use_nodes = True
    soil.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.028, .062, .012, 1)
    ground.materials.append(soil)
    scene.collection.objects.link(bpy.data.objects.new("Soil", ground))
    tree = turf.node_tree
    surface, tint = tree.nodes["Principled BSDF"], tree.nodes.new("ShaderNodeVertexColor")
    tint.layer_name = "Tint"
    tree.links.new(tint.outputs[0], surface.inputs["Base Color"])
    surface.inputs["Roughness"].default_value = .8
    camera = bpy.data.cameras.new("Camera")
    camera.type, camera.ortho_scale = "ORTHO", 1
    view = bpy.data.objects.new("Camera", camera)
    view.location = (.5, .5, 1)
    scene.collection.objects.link(view)
    scene.camera = view
    world = scene.world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1, 1, 1, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.7
    scene.render.engine = "CYCLES"
    scene.cycles.use_denoising = False
    scene.render.resolution_x = scene.render.resolution_y = SIZE
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.file_format = "JPEG"
    scene.render.image_settings.quality = 92
    scene.cycles.samples = 40
    scene.render.filepath = str(OUT / "grass.jpg")
    bpy.ops.render.render(write_still=True)
    even(OUT / "grass.jpg")
    # Normals: red to the right, green up the picture, softened towards the vertical.
    for m in (turf, soil):
        tree = m.node_tree
        where, scale, glow = tree.nodes.new("ShaderNodeNewGeometry"), tree.nodes.new("ShaderNodeVectorMath"), tree.nodes.new("ShaderNodeEmission")
        scale.operation = "MULTIPLY_ADD"
        scale.inputs[1].default_value, scale.inputs[2].default_value = (.5, .5, .5), (.5, .5, .5)
        tree.links.new(where.outputs["Normal"], scale.inputs[0])
        tree.links.new(scale.outputs[0], glow.inputs[0])
        out = next(n for n in tree.nodes if n.type == "OUTPUT_MATERIAL")
        tree.links.new(glow.outputs[0], out.inputs[0])
    world.node_tree.nodes["Background"].inputs[1].default_value = 0
    scene.view_settings.view_transform = "Raw"
    scene.cycles.samples = 16
    scene.render.filepath = str(OUT / "grass_normal.jpg")
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
