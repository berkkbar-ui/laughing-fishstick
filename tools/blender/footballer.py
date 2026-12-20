"""Original match rig. Run Blender 4.5+ in background with this script."""
import bpy, math, os
from mathutils import Vector
from math import sin,cos,pi
root=os.path.abspath(os.path.join(os.path.dirname(__file__),'../..'))
bpy.ops.wm.read_factory_settings(use_empty=True)
C=bpy.context
verts=[]; faces=[]
def shell(x,rows,n=16):
    start=len(verts)
    for z,w,d,y in rows:
        for j in range(n):
            a=j*2*pi/n
            offset=(max(0,min(1,(z-1.04)/.33))*.049*(1 if x>0 else -1)) if abs(x)>.2 else 0
            verts.append((x-offset+w*cos(a),y+d*sin(a),z))
    faces.append(tuple(reversed(range(start,start+n))))
    for i in range(len(rows)-1):
        for j in range(n):
            a=start+n*i+j;b=start+n*i+(j+1)%n
            faces.append((a,b,b+n,a+n))
    faces.append(tuple(range(len(verts)-n,len(verts))))
shell(0,[(.833,.147,.089,0),(.93,.183,.119,-.008),(1.01,.158,.107,0),(1.07,.161,.11,0),(1.15,.148,.097,0),(1.29,.171,.114,.007),(1.36,.197,.111,.003),(1.405,.158,.086,0),(1.436,.075,.067,0),(1.54,.056,.058,0)])
shell(0,[(1.493,.04,.044,.043),(1.52,.069,.077,.024),(1.566,.084,.09,.015),(1.62,.094,.105,0),(1.7,.085,.097,-.008),(1.745,.052,.066,-.014),(1.76,.012,.02,-.01)])
for side in [-1,1]:
    shell(side*.095,[(.019,.055,.13,.064),(.05,.059,.139,.065),(.079,.053,.111,.042),(.095,.043,.056,0),(.145,.034,.039,0),(.288,.057,.067,-.012),(.354,.054,.061,-.011),(.44,.053,.057,.01),(.485,.06,.06,.014),(.56,.066,.073,.013),(.642,.078,.087,.008),(.655,.091,.096,0),(.77,.091,.105,0),(.89,.096,.111,0),(.95,.088,.095,0)])
    shell(side*.251,[(.657,.019,.026,.026),(.698,.031,.046,.014),(.759,.034,.043,0),(.785,.026,.032,0),(.921,.043,.048,-.005),(1.013,.045,.047,0),(1.075,.042,.046,0),(1.165,.055,.053,.003),(1.172,.057,.062,0),(1.313,.066,.074,0),(1.367,.058,.061,0),(1.393,.027,.036,0)])
mesh=bpy.data.meshes.new('Match strip')
mesh.from_pydata(verts,[],faces);mesh.update()
player=bpy.data.objects.new('Outfielder',mesh)
C.collection.objects.link(player);C.view_layer.objects.active=player;player.select_set(True)
mesh.remesh_voxel_size=.009
bpy.ops.object.voxel_remesh()
for typ,amount in [('SMOOTH',3),('DECIMATE',.068)]:
    mod=player.modifiers.new(typ,typ)
    if typ=='SMOOTH':mod.iterations=amount
    else:mod.ratio=amount
    bpy.ops.object.modifier_apply(modifier=mod.name)
mesh=player.data
import bmesh
bm=bmesh.new();bm.from_mesh(mesh)
for z in [.101,.34,.365,.39,.65,.773,1.016,1.17,1.20,1.42]:
    bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),plane_co=(0,0,z),plane_no=(0,0,1),dist=.00001)
bm.to_mesh(mesh);bm.free();mesh.update()
palette=dict(Skin=(.58,.27,.15),Shirt=(.017,.17,.78),Shorts=(.93,.94,.96),Socks=(.01,.15,.83),Boots=(.014,.019,.025),Collar=(.96,.84,.12),Hair=(.037,.02,.015),Hand=(.58,.27,.15),Eye=(.012,.01,.008),White=(1,1,1))
for key,rgb in palette.items():
    mat=bpy.data.materials.new(key);mat.diffuse_color=(*rgb,1);mesh.materials.append(mat)
def arm(x,z):return abs(x)>(.201 if z<1.07 else .178) and z>.62 and z<1.41
for p in mesh.polygons:
    x,y,z=p.center
    if arm(x,z):s='Hand' if z<.773 else 'Skin' if z<1.17 else 'Collar' if z<1.2 else 'Shirt'
    elif z<.101:s='Boots'
    elif z<.39:s='Collar' if .34<z<.365 else 'Socks'
    elif z<.65:s='Skin'
    elif z<1.016:s='Shorts'
    elif z<1.42:s='Collar' if abs(x)<.07 and z>1.397 else 'Shirt'
    elif z>1.637+.38*y or y<-.045 and z>1.56:s='Hair'
    else:s='Skin'
    p.material_index=list(palette).index(s);p.use_smooth=True
# Inset facial features, eyebrows, ears and shirt crest.
def detail(pos,size,slot):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=12,ring_count=8,location=pos)
    ob=C.object;ob.scale=size;ob.data.materials.append(bpy.data.materials[slot])
    for p in ob.data.polygons:p.use_smooth=True
for i in [-1,1]:
    detail((i*.091,0,1.605),(.016,.021,.031),'Skin')
    detail((i*.036,.095,1.61),(.016,.007,.006),'White')
    detail((i*.036,.101,1.61),(.006,.004,.006),'Eye')
    detail((i*.038,.096,1.626),(.024,.006,.005),'Hair')
detail((0,.105,1.586),(.016,.023,.023),'Skin')
detail((0,.102,1.55),(.028,.005,.003),'Hair')
detail((-.076,.108,1.309),(.022,.008,.027),'Collar')
bpy.ops.object.select_all(action='SELECT');C.view_layer.objects.active=player;bpy.ops.object.join()
rig=bpy.data.armatures.new('Footballer')
obj=bpy.data.objects.new('MatchRig',rig);C.collection.objects.link(obj);C.view_layer.objects.active=obj
bpy.ops.object.mode_set(mode='EDIT')
def bone(name,parent,pos):
    b=rig.edit_bones.new(name);b.head=pos;b.tail=Vector(pos)+Vector((0,0,.095))
    if parent:b.parent=rig.edit_bones[parent]
bone('Hips',None,(0,0,.96));bone('Spine','Hips',(0,0,.96));bone('Neck','Spine',(0,0,1.44));bone('Head','Neck',(0,0,1.54))
for i,x in enumerate([-1,1]):
    for names,xx,zs,parent in [('Thigh Leg Foot',.095,[.92,.49,.07],'Hips'),('Arm Fore',.208,[1.375,1.075],'Spine')]:
        for n,z in zip(names.split(),zs):
            name=n+str(i);bone(name,parent,(xx*x,0,z));parent=name
bpy.ops.object.mode_set(mode='OBJECT')
groups={b.name:player.vertex_groups.new(name=b.name) for b in rig.bones}
for v in player.data.vertices:
    x,y,z=v.co;i=str(int(x>0))
    def blend(a,b,h,r):
        f=max(0,min(1,.5+.5*(z-h)/r))
        if f<1:groups[a].add([v.index],1-f,'REPLACE')
        if f>0:groups[b].add([v.index],f,'REPLACE')
    if arm(x,z):
        if z>1.30:blend('Arm'+i,'Spine',1.376,.068)
        else:blend('Fore'+i,'Arm'+i,1.075,.064)
    elif z<.26:blend('Foot'+i,'Leg'+i,.083,.033)
    elif z<.7:blend('Leg'+i,'Thigh'+i,.49,.075)
    elif z<.968:blend('Thigh'+i,'Hips',.889,.075)
    elif z<1.27:blend('Hips','Spine',1.035,.065)
    elif z<1.49:blend('Spine','Neck',1.44,.045)
    else:blend('Neck','Head',1.525,.035)
player.parent=obj;player.modifiers.new('Skin','ARMATURE').object=obj
assert all(abs(sum(g.weight for g in v.groups)-1)<.001 for v in player.data.vertices)
limb=obj.pose.bones['Leg0'];limb.rotation_mode='XYZ';limb.rotation_euler.x=-.9
C.view_layer.update()
posed=player.evaluated_get(C.evaluated_depsgraph_get()).data
travel=max((a.co-b.co).length for a,b in zip(player.data.vertices,posed.vertices))
print('RIG AUDIT',len(player.data.vertices),len(rig.bones),travel)
assert .32<travel<.65
limb.rotation_euler.x=0;C.view_layer.update()

bpy.ops.export_scene.gltf(filepath=os.path.join(root,'godot/models/Footballer.glb'),export_animations=False)

# Derive editable head profiles and hair silhouettes on the bound topology.
base=player.data
for style in [1,2,3]:
    shape=base.copy();shape.name='Profile'+str(style)
    for v in shape.vertices:
        x,y,z=v.co
        if z<1.51:continue
        cap=max(0,min(1,(z-1.66)/.08))
        v.co.x*= [1,1.09,.95,1.03][style]
        v.co.y*= [1,1.03,1.08,.98][style]
        if style==1:
            v.co.z+=cap*(.035+max(0,y)*.32);v.co.y+=.023*cap
        if style==2:
            v.co.x*=1+.25*cap;v.co.y*=1+.19*cap
            v.co.z+=cap*(.062+.009*sin(179*x)*cos(133*y))
        if style==3:
            v.co.z+=cap*.025;v.co.y-=cap*.052
    for p in shape.polygons:
        x,y,z=p.center
        if style==2 and z>1.636+.27*y and p.material_index==0:p.material_index=6
        if style==3 and 1.512<z<1.55 and y>.027 and p.material_index==0:p.material_index=6
    player.data=shape
    bpy.ops.export_scene.gltf(filepath=os.path.join(root,'godot/models/Footballer%d.glb'%style),export_animations=False)
    shape.use_fake_user=True
player.data=base
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(root,'tools/blender/Footballer.blend'))
