"""Generate metre-scale match assets. Blender Z is up."""
import bpy
import math as m
from pathlib import Path
from mathutils import Vector
out = Path(__file__).resolve().parents[2] / "godot/models"
out.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
materials = {}
def mat(name, rgb):
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*rgb, 1)
    materials[name] = material
mat('Chalk', (.96,.99,1))
mat('Turf', (.05,.29,.072))
mat('Stripe', (.066,.34,.09))
mat('Steel', (.036,.062,.088))
mat('Seats', (.04,.19,.32))
mat('Panel', (.022,.029,.064))
mat('Shirt', (.01,.36,.95))
mat('Skin', (.52,.25,.12))
mat('Gold', (1,.48,.03))
mat('Net', (.65,.76,.82))
mat('Roof', (.036,.052,.084))
mat('LED', (.02,.3,.6))
mat('Lamp', (.9,.98,1))
mat('Collar', (.96,.85,.3))
mat('Sleeve', (.01,.23,.85))
mat('Socks', (.92,.96,1))
mat('Shorts', (.02,.035,.078))
mat('Cleats', (1,.31,.03))
mat('Hair', (.027,.014,.012))
def export(name):
    # One mesh per asset. Keep material slots for kit selection and static batching.
    bpy.ops.object.select_all(action='DESELECT')
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.object.name = name + 'Mesh'
    if name == 'Player':
        # Preserve the nine-joint rig. Correct toe pitch in the boot and lower sock
        # with a local ankle shape on each side before skinning.
        obj = bpy.context.object
        obj.shape_key_add(name='Basis')
        for side in ['L','R']:
            shape = obj.shape_key_add(name='Ankle'+side)
            group = obj.vertex_groups['Shin'+side].index
            for vertex in obj.data.vertices:
                if vertex.co.z > .165 or not any(g.group==group for g in vertex.groups):
                    continue
                co = shape.data[vertex.index].co
                theta = min(1., (.165-co.z)/.075)*.48
                y,z=co.y,co.z-.09
                co.y = y*m.cos(theta)-z*m.sin(theta)
                co.z = .09+y*m.sin(theta)+z*m.cos(theta)
    bpy.ops.export_scene.gltf(filepath=str(out / (name+'.glb')), export_format='GLB',
                              export_animations=False, export_yup=True)
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
def finish(name, color, bone=None):
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(materials[color])
    if bone:
        obj.vertex_groups.new(name=bone).add(list(range(len(obj.data.vertices))),1,'REPLACE')
        obj.parent = arm
        obj.modifiers.new('Skin','ARMATURE').object = arm
    return obj
def box(pos,size,c='Chalk'):
    mesh=bpy.data.meshes.new(c)
    obj=bpy.data.objects.new(c,mesh)
    bpy.context.collection.objects.link(obj)
    mesh.from_pydata([(x*size[0]/2,y*size[1]/2,z*size[2]/2)
                      for z in [-1,1] for y in [-1,1] for x in [-1,1]], [],
                     [(0,2,3,1),(4,5,7,6),(0,1,5,4),(2,6,7,3),(0,4,6,2),(1,3,7,5)])
    obj.location=pos
    mesh.materials.append(materials[c])
    return obj
def oval(pos,size,c,bone=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16,ring_count=12,radius=1,location=pos)
    obj=finish(c,c,bone)
    obj.scale=size
    for poly in obj.data.polygons:
        poly.use_smooth=True
def arc(x,y,r,start=0,end=2*m.pi):
    for i in range(72):
        a=start+(i+.5)*(end-start)/72
        box((x+r*m.cos(a),y+r*m.sin(a),.008),(.11,r*(end-start)/72+.01,.012)).rotation_euler.z=a
box((0,0,-.09),(118,79,.16),'Turf')
for i in range(20):
    box((-52.5+(i+.5)*5.25,0,-.008),(5.25,68,.016),'Stripe' if i%2 else 'Turf')
arc(0,0,9.15)
box((0,0,.008),(.11,68,.012))
oval((0,0,.012),(.15,.15,.012),'Chalk')
for s in (-1,1):
    box((52.5*s,0,.008),(.11,68,.012))
    box((0,34*s,.008),(105,.11,.012))
    oval((41.5*s,0,.012),(.15,.15,.012),'Chalk')
    a=m.acos(5.5/9.15)
    arc(41.5*s,0,9.15,(m.pi if s>0 else 0)-a,(m.pi if s>0 else 0)+a)
    for d,w in [(16.5,40.32),(5.5,18.32)]:
        box(((52.5-d)*s,0,.008),(.11,w,.012))
        for j in (-1,1):
            box(((52.5-d/2)*s,j*w/2,.008),(d,.11,.012))
    for j in (-1,1):
        a=m.atan2(-j,-s)
        arc(52.5*s,34*j,1,a-m.pi/4,a+m.pi/4)
        box((52.5*s,34*j,.77),(.036,.036,1.54))
        box((52.5*s+.22*s,34*j,1.4),(.44,.02,.28),'Gold')
export('Pitch')
for s in (-1,1):
    bpy.ops.mesh.primitive_cylinder_add(vertices=24,radius=.06,depth=7.56,location=(52.5*s,0,2.5),rotation=(m.pi/2,0,0))
    finish('Crossbar','Chalk')
    box((54.3*s,0,.025),(.055,7.46,.05),'Steel')
    for i in range(1,10):
        box(((52.5+.18*i)*s,0,2.44),(.012,7.44,.012),'Net')
    for j in (-1,1):
        bpy.ops.mesh.primitive_cylinder_add(vertices=24,radius=.06,depth=2.5,location=(52.5*s,3.72*j,1.25))
        finish('Post','Chalk')
        box((54.55*s,3.86*j,1.39),(.05,.05,2.78),'Steel')
        box((53.4*s,3.72*j,.03),(1.8,.055,.06),'Steel')
        for i in range(11):
            box(((52.5+i*.18)*s,3.72*j,1.22),(.016,.016,2.44),'Net')
    # Short connected spans give the vertex shader enough samples for a local wave.
    for i in range(41):
        y=(i-20)*.186
        for k in range(7):
            box((54.3*s,y,(k+.5)*2.44/7),(.016,.016,2.44/7),'Net')
        box((53.4*s,y,2.44),(1.8,.016,.016),'Net')
    for i in range(15):
        for k in range(20):
            box((54.3*s,(k-9.5)*.372,2.44*i/14),(.016,.372,.016),'Net')
        for j in (-1,1):
            box((53.4*s,3.72*j,2.44*i/14),(1.8,.016,.016),'Net')
bpy.ops.wm.save_as_mainfile(filepath=str(Path(__file__).parent/'Goals.blend'))
export('Goals')
bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=4,radius=.11)
obj=finish('Ball','Chalk')
obj.data.materials.append(materials['Panel'])
for f in obj.data.polygons:
    f.use_smooth=True
    if max(f.center.normalized().dot(v.co.normalized()) for v in list(obj.data.vertices)[:12]) > .956:
        f.material_index=1
export('Ball')
for s in (-1,1):
    for i in range(18):
        top=.4+i*.795+(2.2 if i>=9 else 0)
        color='Seats' if i%5 else 'Steel'
        box((0,s*(40+i),top/2),(116,1,top),color)
        box((s*(59+i),0,top/2),(1,80,top),color)
    for y,z,w,c in [(37.2,.52,1,'LED'),(48.55,7.92,.68,'LED'),(54,20,.54,'Roof')]:
        depth=12 if c=='Roof' else .13
        box((0,s*y,z),(116,depth,w),c)
        box((s*(y+19),0,z),(min(depth,7),73,w),c)
    for i in range(-7,8):
        box((i*7.5,s*57,16),(.28,.32,8),'Steel')
        box((i*7.5,s*53.7,19.4),(.28,11.7,.66),'Steel')
        box((i*7.5,s*48,19.4),(6.7,.35,.22),'Lamp')
    for i in range(-5,6):
        box((s*75,i*7,16),(.3,.3,8),'Steel')
        box((s*71,i*7,19.55),(6.8,.22,.4),'Steel')
    for j in (-1,1):
        box((56*s,37*j,13),(.38,.38,26),'Steel')
        box((56*s,37*j,26),(7,.5,3),'Steel')
        for k in range(9):
            for l in range(3):
                box((56*s+(k-4)*.75,36.68*j,25.2+l*.8),(.6,.26,.62),'Lamp')
export('Stadium')
