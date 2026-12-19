"""Generate metre-scale match assets. Blender Z is up."""
import bpy
import math as m
from pathlib import Path
from mathutils import Vector
out = Path(__file__).resolve().parents[2] / "unity/Assets/Models"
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
    bpy.ops.mesh.primitive_cube_add(size=1,location=pos)
    finish(c,c).scale=size
def oval(pos,size,c,bone=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16,ring_count=12,radius=1,location=pos)
    obj=finish(c,c,bone)
    obj.scale=size
    for poly in obj.data.polygons:
        poly.use_smooth=True
def arc(x,y,r,start=0,end=2*m.pi):
    for i in range(72):
        a=start+(i+.5)*(end-start)/72
        box((x+r*m.cos(a),y+r*m.sin(a),.008),(.11,r*(end-start)/72+.01,.012))
        bpy.context.object.rotation_euler.z=a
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
export('Pitch')
for s in (-1,1):
    box((52.5*s,0,2.5),(.12,7.56,.12))
    for j in (-1,1):
        box((52.5*s,3.72*j,1.25),(.12,.12,2.5))
        for i in range(11):
            box(((52.5+i*.18)*s,3.72*j,1.22),(.016,.016,2.44))
    for i in range(41):
        y=(i-20)*.186
        box((54.3*s,y,1.22),(.016,.016,2.44))
        box((53.4*s,y,2.44),(1.8,.016,.016))
    for i in range(15):
        box((54.3*s,0,2.44*i/14),(.016,7.44,.016))
        for j in (-1,1):
            box((53.4*s,3.72*j,2.44*i/14),(1.8,.016,.016))
export('Goals')
bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3,radius=.11)
obj=finish('Ball','Chalk')
obj.data.materials.append(materials['Panel'])
for f in obj.data.polygons:
    f.use_smooth=True
    if any(obj.data.vertices[i].index<12 for i in f.vertices):
        f.material_index=1
export('Ball')
for s in (-1,1):
    for i in range(18):
        z=i*.53
        color='Seats' if i%5 else 'Steel'
        box((0,s*(40+i),z),(116,1,z+.8),color)
        box((s*(59+i),0,z),(1,80,z+.8),color)
    for j in (-1,1):
        box((56*s,37*j,13),(.38,.38,26),'Steel')
        box((56*s,37*j,26),(7,.5,3),'Steel')
        for k in range(9):
            for l in range(3):
                box((56*s+(k-4)*.75,36.68*j,25.2+l*.8),(.6,.26,.62))
export('Stadium')
bpy.ops.object.armature_add(enter_editmode=True)
arm=bpy.context.object
arm.name='Athlete'
bones=arm.data.edit_bones
root=bones[0]
root.name='Spine'
root.head=(0,0,.92)
root.tail=(0,0,1.54)
for s,side in [(-1,'L'),(1,'R')]:
    for name,x,z,h,parent in [('Thigh',.115,.95,.51,'Spine'),('Shin',.115,.51,.1,'Thigh'+side),
                               ('Arm',.252,1.47,1.15,'Spine'),('Forearm',.252,1.15,.87,'Arm'+side)]:
        b=bones.new(name+side)
        b.head=(s*x,0,z)
        b.tail=(s*x,0,h)
        b.parent=bones[parent]
bpy.ops.object.mode_set(mode='OBJECT')
oval((0,0,1.27),(.245,.154,.36),'Shirt','Spine')
oval((0,0,1.02),(.206,.148,.15),'Panel','Spine')
oval((0,0,1.55),(.085,.083,.117),'Skin','Spine')
oval((0,-.024,1.72),(.117,.126,.151),'Skin','Spine')
oval((0,0,1.81),(.122,.133,.082),'Panel','Spine')
for s,side in [(-1,'L'),(1,'R')]:
    for name,x,y,z,w,d,h,c in [('Arm',.25,0,1.385,.091,.104,.148,'Shirt'),
        ('Arm',.256,0,1.22,.063,.067,.134,'Skin'),('Forearm',.253,-.038,1,.059,.062,.18,'Skin'),
        ('Thigh',.112,0,.88,.116,.135,.172,'Panel'),('Thigh',.115,0,.65,.089,.092,.178,'Skin'),
        ('Shin',.115,0,.3,.069,.079,.234,'Chalk'),('Shin',.115,-.054,.072,.084,.151,.071,'Gold')]:
        oval((s*x,y,z),(w,d,h),c,name+side)
export('Player')
