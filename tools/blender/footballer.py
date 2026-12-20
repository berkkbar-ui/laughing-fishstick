"""Matchday. Original metre-scale articulated strip, facing Blender +Y.
Run with -- reference for the fitting, -- squad for game meshes.
"""
import bpy, math, sys, json
from math import sin,cos,pi,exp,sqrt
from mathutils import Vector
from pathlib import Path
here=Path(__file__).resolve().parent
godot=here.parents[1]/'godot'
out=godot/'models'
C=bpy.context
def build(style):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    keeper=style==4
    rig=bpy.data.armatures.new('Matchday')
    obj=bpy.data.objects.new('Performance',rig);C.collection.objects.link(obj)
    C.view_layer.objects.active=obj
    bpy.ops.object.mode_set(mode='EDIT')
    def bone(name,parent,xyz):
        b=rig.edit_bones.new(name);b.head=xyz;b.tail=b.head+Vector((0,0,.06))
        if parent:b.parent=rig.edit_bones[parent]
    for nm,parent,z in [('Hips','',.96),('Spine','Hips',.96),('Ribs','Spine',1.15),('Chest','Ribs',1.28),('Neck','Chest',1.44),('Head','Neck',1.54),('Jaw','Head',1.59)]:
        bone(nm,parent,(0,0,z))
    for j,s in enumerate((-1,1)):
        k=str(j)
        for name,parent,x,y,z in [('Clav','Chest',.075,0,1.37),('Arm','Clav'+k,.208,0,1.375),('Biceps','Arm'+k,.224,0,1.20),('Fore','Arm'+k,.208,0,1.075),('Twist','Fore'+k,.23,0,.92),('Hand','Fore'+k,.235,.018,.803),('Thigh','Hips',.095,0,.92),('Quad','Thigh'+k,.095,0,.73),('Leg','Thigh'+k,.095,0,.49),('Calf','Leg'+k,.095,0,.29),('Foot','Leg'+k,.095,0,.07),('Toe','Foot'+k,.095,.116,.036)]:
            bone(name+k,parent,(x*s,y,z))
        for i in range(5):
            bone('Finger'+k+str(i),'Hand'+k,(s*.237,.055-i*.018,.731 if i<4 else .78))
    bpy.ops.object.mode_set(mode='OBJECT')
    colors={'Skin':(.62,.38,.26),'Shirt':(.04,.22,.62),'Shorts':(.03,.05,.12),'Collar':(.96,.94,.82),'Socks':(.05,.22,.64),'Hair':(.04,.025,.018),'Eye':(.04,.03,.025),'White':(.94,.94,.92),'Lip':(.42,.16,.14),'Boots':(.03,.035,.05),'Gold':(.94,.62,.12),'Glove':(.86,.92,.88)}
    verts=[];weights=[];faces=[];slots=[];uvs=[]
    def add(v,w):verts.append(v);weights.append({w:1} if isinstance(w,str) else w)
    def mix(a,b,t):
        t=max(0,min(1,t));return {a:1-t,b:t}
    def face(ids,c,uv):faces.append(ids);slots.append(list(colors).index(c));uvs.append(uv)
    # Each strip is a stack of elliptical sections in metres. Separate hems, footwear and skin share the underlying joint weights.
    def loft(c,x,rows,w,n=20,shape=None):
        start=len(verts)
        for i,(z,rx,ry,y) in enumerate(rows):
            for j in range(n):
                a=j*2*pi/n;v=[x+rx*sin(a),y+ry*cos(a),z]
                if shape:shape(v,a,i)
                add(v,w(v) if callable(w) else w)
        for i in range(len(rows)-1):
            for j in range(n):
                p=start+i*n+j;q=start+i*n+(j+1)%n
                u=j/n;v=(j+1)/n;t=i/(len(rows)-1);h=(i+1)/(len(rows)-1)
                face((p,p+n,q+n,q),c if isinstance(c,str) else c(i,j),[(u,t),(u,h),(v,h),(v,t)])
        for i in (0,len(rows)-1):
            loop=[start+i*n+j for j in range(n)]
            if i:loop.reverse()
            face(loop,c if isinstance(c,str) else c(max(0,i-1),0),[(.5,.5)]*n)
    def oval(c,w,x,y,z,rx,ry,rz,tilt=0,n=14):
        def slope(v,a,i):v[2]+=tilt*(v[0]-x)
        loft(c,x,[(z+rz*sin(t),rx*cos(t),ry*cos(t),y) for t in (-1.51,-.84,-.32,.32,.84,1.51)],w,n,slope)
    def torso(v):
        z=v[2]
        if z<1.06:return mix('Hips','Spine',(z-.944)/.116)
        if z<1.23:return mix('Spine','Ribs',(z-1.06)/.17)
        return mix('Ribs','Chest',(z-1.23)/.105)
    def cloth(v,a,i):
        f=(.005*sin(9*a+i*.47)+.0035*sin(15*a-i*.13))*(1 if i<7 else .45)
        v[0]+=sin(a)*f;v[1]+=cos(a)*f
        if i<6:v[2]+=.01*sin(a*3+.34*i)
        if 8<=i<=12:v[1]+=.006*max(0,cos(a))
    loft('Shorts',0,[(.811,.155,.084,0),(.846,.168,.104,-.004),(.88,.177,.115,-.007),(.926,.171,.113,-.004),(.973,.165,.11,0),(1.018,.153,.093,0),(1.028,.148,.088,0)],'Hips',48)
    loft('Shirt',0,[(.971,.164,.112,0),(.982,.179,.119,0),(1.006,.181,.121,0),(1.021,.163,.11,0),(1.048,.169,.112,0),(1.066,.157,.104,0),(1.098,.151,.103,0),(1.13,.148,.102,0),(1.172,.158,.107,0),(1.216,.168,.111,0),(1.258,.18,.118,.003),(1.299,.19,.124,.005),(1.325,.194,.121,.005),(1.35,.197,.117,.004),(1.373,.191,.106,.002),(1.395,.185,.092,0),(1.42,.116,.077,0),(1.435,.078,.065,0)],torso,52,cloth)
    def collar(v,a,i):v[2]-=.048*max(0,cos(a))**6
    loft('Collar',0,[(1.424,.114,.099,.003),(1.432,.107,.096,.003),(1.44,.099,.093,.003),(1.452,.077,.071,.003)],'Chest',36,collar)
    loft('Skin',0,[(1.387,.084,.07,0),(1.418,.072,.066,0),(1.45,.061,.06,0),(1.476,.057,.058,.005),(1.50,.055,.057,.008),(1.538,.06,.06,.01)],lambda v:mix('Neck','Head',(v[2]-1.48)*14),28)
    # Woven club badge with inset band and gold pip
    oval('Collar','Chest',-.084,.119,1.305,.022,.006,.028)
    oval('Gold','Chest',-.084,.125,1.308,.014,.003,.017)
    for i in range(3):oval('Collar','Chest',.08+i*.008,.122-i*.002,1.307+i*.003,.003,.003,.007+i*.002)
    for j,s in enumerate((-1,1)):
        k=str(j);x=.095*s
        def leg(v):
            z=v[2]
            if z>.84:return mix('Thigh'+k,'Hips',(z-.84)/.102)
            if z>.58:return mix('Thigh'+k,'Quad'+k,.43*exp(-((z-.712)/.085)**2))
            if z>.413:return mix('Leg'+k,'Thigh'+k,(z-.429)/.132)
            if z>.148:return mix('Leg'+k,'Calf'+k,.51*exp(-((z-.282)/.082)**2))
            return mix('Foot'+k,'Leg'+k,(z-.066)/.068)
        loft('Skin',x,[(.338,.052,.053,-.007),(.378,.049,.051,-.004),(.417,.047,.051,0),(.438,.050,.053,.004),(.458,.054,.055,.007),(.483,.056,.064,.013),(.515,.055,.062,.008),(.538,.058,.066,.007),(.56,.063,.071,.006),(.601,.069,.080,.003),(.642,.074,.088,0),(.688,.080,.092,0),(.732,.086,.095,0)],leg,32)
        def trouser(v,a,i):
            v[0]+=s*.004*(4-i);v[2]+=.008*cos(3*a+i*.16)
            v[1]+=.005*sin(a*6)*cos(a)
        loft(lambda i,b:'Collar' if i==1 or b in ([5,6] if j else [18,19]) else 'Shorts',x,[(.628,.085,.101,0),(.635,.088,.103,0),(.646,.087,.102,0),(.67,.088,.105,0),(.695,.089,.108,0),(.734,.093,.111,-.003),(.773,.097,.114,-.006),(.817,.096,.115,-.006),(.861,.095,.116,-.005),(.895,.089,.113,-.002),(.928,.082,.109,0)],leg,28,trouser)
        loft(lambda i,b:'Collar' if i in (7,10) else 'Socks',x,[(.067,.038,.046,0),(.092,.036,.042,0),(.116,.034,.039,0),(.137,.034,.04,0),(.158,.035,.042,0),(.198,.04,.049,-.004),(.237,.044,.056,-.008),(.273,.05,.063,-.01),(.309,.056,.069,-.012),(.332,.056,.067,-.009),(.354,.056,.064,-.006),(.37,.055,.063,-.004),(.38,.055,.062,-.004),(.39,.054,.061,-.003),(.398,.055,.062,-.003),(.412,.055,.061,-.003)],leg,24)
        def shoe(v):return mix('Foot'+k,'Toe'+k,(v[1]-.105)/.047)
        loft('Boots',x,[(.012,.050,.128,.062),(.016,.054,.136,.066),(.022,.056,.138,.067),(.032,.057,.138,.067),(.046,.057,.137,.066),(.060,.054,.126,.056),(.074,.051,.104,.038),(.088,.048,.082,.022),(.101,.046,.062,.004),(.114,.043,.052,-.005)],shoe,32)
        loft('Gold',x,[(.012,.052,.133,.067),(.017,.054,.135,.067),(.022,.056,.137,.066)],shoe,24)
        for y in [-.031,.087,.147]:
            for t in (-1,1):oval('Boots',shoe,x+.029*t,y,.012,.011,.011,.011,n=6)
        for a in range(4):oval('Collar',shoe,x,.063+a*.016,.104-a*.005,.024,.006,.005,n=6)
        for a in range(3):oval('Gold',shoe,x+s*.054,.042+a*.018,.053,.003,.006,.015,n=6)
        def arm(v):
            z=v[2]
            if z>1.30:return mix('Arm'+k,'Clav'+k,max(0,(z-1.32)*5)*max(0,(.27-abs(v[0]))*8))
            if z>1.14:return mix('Arm'+k,'Biceps'+k,.4)
            if z>.997:return mix('Fore'+k,'Arm'+k,(z-1.015)/.12)
            if z>.86:return mix('Fore'+k,'Twist'+k,.54)
            return mix('Hand'+k,'Fore'+k,(z-.785)/.07)
        def sleeve(v,a,i):
            v[0]+=s*(1.34-v[2])*.16;v[2]+=.012*sin(a)*s
        loft(lambda i,b:'Collar' if i==1 or (i>=5 and b in ([4,5] if j else [15,16])) else 'Shirt',.205*s,[(1.161,.058,.065,0),(1.17,.067,.072,0),(1.183,.066,.071,0),(1.202,.067,.072,0),(1.222,.067,.072,0),(1.264,.067,.074,0),(1.305,.066,.076,0),(1.33,.064,.075,0),(1.354,.061,.074,0),(1.374,.054,.068,0),(1.394,.047,.062,0),(1.403,.025,.038,0)],arm,22,sleeve)
        loft('Skin',.234*s,[(.764,.031,.031,.025),(.787,.028,.032,.022),(.81,.026,.034,.019),(.84,.027,.036,.016),(.869,.029,.039,.012),(.922,.036,.046,.006),(.976,.043,.052,0),(1.003,.042,.05,-.002),(1.03,.041,.047,-.004),(1.052,.039,.045,-.006),(1.073,.037,.044,-.008),(1.09,.039,.044,-.004),(1.106,.041,.044,0),(1.136,.047,.05,.003),(1.165,.052,.056,.005),(1.215,.052,.057,.002),(1.265,.051,.057,0)],arm,24)
        h='Hand'+k;col='Glove' if keeper else 'Skin';g=1.26 if keeper else 1
        oval(col,h,.237*s,.017,.753,.023*g,.044*g,.063)
        if keeper:loft('Gold',.235*s,[(.78,.038,.051,.018),(.82,.036,.048,.018)],h)
        for i in range(4):
            l=[.069,.082,.076,.058][i]
            oval(col,'Finger'+k+str(i),.232*s,(.049-.021*i)*g,.721-l*.43,.012*g,.011*g,l*.57,-.65*s,10)
        oval(col,'Finger'+k+'4',.216*s,.059,.748,.014*g,.016*g,.04,-.63*s)
    # Face loops. Sculpt recessed orbits, infraorbital pads, brow, cheek and philtrum.
    skullStart=len(verts)
    def faceform(v,a,i):
        x=abs(v[0]);z=v[2]
        def d(px,pz,w,h):return exp(-((x-px)/w)**2-((z-pz)/h)**2)
        if cos(a)>0:
            v[1]+=.014*d(.035,1.674,.031,.012)-.018*d(.036,1.649,.026,.016)+.01*d(.049,1.622,.026,.02)+.012*d(0,1.58,.033,.02)+.02*d(0,1.64,.012,.04)+.007*d(.028,1.612,.02,.012)+.006*d(.0,1.545,.04,.018)
        v[0]*=[1,1.07,.96,1.04,.99][style]
    head=[(1.531,.029,.036,.055),(1.538,.038,.048,.047),(1.545,.047,.061,.039),(1.556,.058,.073,.026),(1.568,.068,.084,.015),(1.583,.073,.091,.009),(1.598,.077,.096,.005),(1.611,.081,.101,.002),(1.623,.084,.105,0),(1.632,.085,.106,0),(1.64,.085,.106,0),(1.65,.085,.105,0),(1.661,.084,.107,0),(1.676,.086,.109,0),(1.689,.087,.109,-.002),(1.702,.088,.109,-.004),(1.722,.085,.103,-.007),(1.741,.081,.095,-.01),(1.756,.07,.082,-.011),(1.771,.057,.068,-.012),(1.787,.018,.023,-.01)]
    def jaw(i,j):
        arc=min(j,51-j)
        if i>=15 or i>=13 and arc>=8 or i>=10 and arc>=14 or i>=7 and arc>=18:return "Hair"
        return 'Hair' if style in (1,4) and (i<3 or i==3 and arc in range(5,12) or i==4 and arc in range(8,12)) else 'Skin'
    loft(jaw,0,head,lambda v:mix('Jaw','Head',(v[2]-1.54)/.06),52,faceform)
    loft('Skin',0,[(1.602,.011,.01,.107),(1.606,.015,.013,.109),(1.610,.018,.016,.11),(1.618,.014,.017,.112),(1.626,.012,.015,.111),(1.633,.011,.013,.11),(1.652,.009,.01,.107),(1.67,.008,.008,.105)],'Head',18)
    for s in (-1,1):
        oval('Skin','Head',s*.087,.001,1.621,.014,.019,.032,-s*.14)
        oval('Lip','Head',s*.096,.011,1.623,.005,.01,.019)
        oval('White','Head',s*.035,.092,1.65,.015,.005,.0048,s*.095)
        oval('Eye','Head',s*.035,.096,1.65,.0052,.003,.006)
        oval('Hair','Head',s*.036,.104,1.671,.024,.004,.0045,s*.13)
        oval('Eye','Head',s*.009,.122,1.609,.004,.002,.002)
    oval('Lip','Jaw',0,.109,1.582,.023,.004,.005)
    oval('Eye','Jaw',0,.112,1.583,.021,.002,.0014)
    def haircut(v,a,i):
        v[2]-=(.028*(1-cos(a))+.064*max(0,-cos(a))+.024*abs(sin(a))**8)*(1-i/5)**2
        v[0]*=1.056;v[1]*=1.05
        v[2]+=[.016,.003,.044,.025,.008][style]*i/5+.004*sin(12*a)
        v[0]+=(i/5)**2*[.018,0,0,-.024,0][style]
    loft('Hair',0,[(1.71,.09,.114,-.005),(1.72,.091,.112,-.008),(1.729,.092,.11,-.01),(1.743,.089,.104,-.011),(1.756,.085,.096,-.012),(1.767,.076,.09,-.01),(1.778,.067,.082,-.008),(1.789,.048,.056,0),(1.795,.009,.018,0)],'Head',40,haircut)
    if style in (0,3,4):
        for i in range(-6,7):
            a=i*.145
            oval('Hair','Head',.081*sin(a),.093*cos(a),1.73+.006*cos(i),.014,.02,.037,.35+.12*sin(i))
    if style in (2,3):
        for i in range(15):
            a=i*2*pi/15
            oval('Hair','Head',sin(a)*.072,cos(a)*.087,1.774,.026,.029,.034)
    for i in range(skullStart,len(verts)):
        x,y,z=verts[i];verts[i]=(x*1.01,y*1.02,1.494+(z-1.53)*1.04)
    mesh=bpy.data.meshes.new('Tailored strip');mesh.from_pydata(verts,[],faces);mesh.update()
    uv=mesh.uv_layers.new(name='Weave')
    for p,slot,layout in zip(mesh.polygons,slots,uvs):
        p.material_index=slot;p.use_smooth=len(p.vertices)<=4
        for idx,xy in zip(p.loop_indices,layout):uv.data[idx].uv=xy
    for name,rgb in colors.items():
        m=bpy.data.materials.new(name);m.diffuse_color=(*rgb,1);mesh.materials.append(m)
    player=bpy.data.objects.new('Player',mesh);C.collection.objects.link(player)
    groups={b.name:player.vertex_groups.new(name=b.name) for b in rig.bones}
    for i,d in enumerate(weights):
        assert abs(sum(d.values())-1)<.0001
        for key,v in d.items():
            if v>0:groups[key].add([i],v,'REPLACE')
    player.parent=obj;player.modifiers.new('Skin','ARMATURE').object=obj
    print('PROFILE',style,len(verts),'vertices',len(groups),'bones',len(faces),'polygons')
    return obj,player
def fit(rig,model):
    scene=C.scene
    scene.render.engine='CYCLES';scene.cycles.samples=6
    scene.render.resolution_percentage=100;scene.render.resolution_x=520;scene.render.resolution_y=720
    scene.world=bpy.data.worlds.new('Studio');scene.world.color=(.22,.25,.31)
    bpy.ops.object.camera_add(location=(1.55,4.6,1.48))
    camera=C.object;scene.camera=camera;camera.data.lens=87
    camera.rotation_euler=(Vector((0,0,.92))-camera.location).to_track_quat('-Z','Y').to_euler()
    for pos,e in [((-2,3,4),330),((2,-1,3),205)]:
        bpy.ops.object.light_add(type='AREA',location=pos);light=C.object;light.data.energy=e;light.data.size=2.3
        light.rotation_euler=(Vector((0,0,1))-light.location).to_track_quat('-Z','Y').to_euler()
    for n,a in [('Thigh0',.72),('Leg0',-1.24),('Arm1',.52),('Fore1',.88),('Arm0',-.6),('Fore0',.6),('Leg1',-.22),('Spine',.13)]:
        b=rig.pose.bones[n];b.rotation_mode='XYZ';b.rotation_euler.x=a
    C.view_layer.update()
    bent=model.evaluated_get(C.evaluated_depsgraph_get()).data
    print("DEFORMATION",max((a.co-b.co).length for a,b in zip(model.data.vertices,bent.vertices)))
    scene.render.filepath=str(here.parents[2]/'fit.png')
    bpy.ops.render.render(write_still=True)
if 'reference' in sys.argv: fit(*build(0))
# Keyed pose library. Channels in degrees: thigh, flexion, ankle, arm, elbow, spine, roll.
# Kicking clips meet the ball at 60 percent. Gait snapshots describe one leg.
clips={
 'Walk':[(22,8,-9,-18,18,-3,2),(18,22,4,-10,20,-4,1),(4,12,6,4,22,-4,0),(-14,10,16,18,26,-3,-2),(-16,32,18,20,28,-3,-2),(2,46,20,10,28,-4,-1),(20,34,7,-6,24,-4,0),(28,18,-6,-16,20,-3,2),(22,8,-9,-18,18,-3,2)],
 'Jog':[(34,18,-14,-28,42,-7,3),(22,26,6,-16,46,-8,2),(0,16,16,4,48,-7,0),(-24,22,20,24,52,-8,-3),(-22,58,20,30,56,-8,-3),(4,82,12,18,56,-8,-1),(38,70,10,-4,52,-7,0),(48,42,-2,-22,46,-6,2),(34,18,-14,-28,42,-7,3)],
 'Sprint':[(44,18,-18,-42,58,-13,4),(16,22,10,-24,64,-15,2),(-16,12,22,6,66,-13,0),(-32,42,10,32,70,-12,-4),(-12,92,4,44,76,-13,-4),(22,108,6,26,76,-15,-2),(62,86,2,-6,70,-13,0),(70,46,-14,-32,64,-12,3),(44,18,-18,-42,58,-13,4)],
 'Carry':[(28,14,-12,-22,40,-12,3),(16,18,2,-12,44,-13,2),(-4,18,18,6,46,-12,0),(-20,24,18,20,50,-11,-2),(-16,52,14,24,52,-12,-3),(6,62,16,14,52,-13,-2),(36,52,9,-6,48,-12,0),(42,32,-12,-20,44,-11,2),(28,14,-12,-22,40,-12,3)],
 'Drive':[(8,16,2,-4,26,-6,0),(-12,34,6,-10,30,-8,3),(-34,68,6,-26,36,-13,8),(-42,96,2,-40,36,-16,12),(-14,82,2,-40,38,-17,12),(18,54,4,-32,44,-15,10),(32,39,6,-23,52,-11,7),(58,18,-26,-6,54,-8,5),(76,10,-34,10,46,-4,1),(48,30,-16,18,38,-5,-2),(8,15,0,0,24,-7,0)],
 'Pass':[(8,16,0,0,22,-7,0),(-4,28,3,-5,26,-8,1),(-18,44,7,-11,30,-9,3),(-22,60,8,-18,32,-11,6),(-8,56,11,-20,32,-12,6),(14,48,8,-18,34,-10,5),(30,36,6,-12,38,-9,4),(46,24,-14,-4,38,-7,2),(52,16,-20,6,36,-5,0),(34,24,-6,10,30,-7,-2),(8,18,0,0,22,-7,0)],
 'Receive':[(6,12,0,-2,20,-4,0),(22,28,6,6,30,-7,5),(38,30,-8,14,28,-9,8),(20,36,16,18,28,-10,5),(6,14,1,3,22,-6,0)],
 'Brake':[(10,18,0,4,26,-8,0),(32,32,2,20,42,2,4),(46,52,10,28,40,6,6),(28,42,10,16,30,-4,3),(10,20,3,2,22,-5,0)],
 'Tackle':[(8,14,1,0,18,-4,0),(38,34,2,-14,24,-11,5),(76,10,-22,-36,30,-22,9),(54,28,-14,-18,28,-16,5),(8,16,3,2,22,-6,0)],
 'Slide':[(18,30,10,-14,32,-12,0),(46,52,4,-18,24,-20,9),(10,8,0,-20,14,-42,16),(2,5,0,-16,16,-42,15),(18,28,12,-6,20,-30,6),(34,56,22,16,32,-14,3),(8,20,2,4,24,-6,0)],
 'Dive':[(14,24,4,28,40,-14,0),(26,44,5,64,34,-14,18),(4,28,5,128,18,-8,48),(-14,30,3,164,10,-5,70),(-10,42,1,158,12,-8,76),(8,52,5,108,30,-13,56),(22,42,10,54,36,-16,22),(12,22,8,20,28,-8,0)],
 'Celebrate':[(8,18,6,10,26,-6,0),(18,38,10,78,32,-9,4),(6,8,-6,156,26,2,-2),(4,10,-8,136,50,5,3),(18,30,4,162,16,-6,-2),(10,18,3,14,28,-5,0)],
 'Fall':[(8,16,2,10,20,-8,0),(20,42,3,52,44,-16,7),(4,66,6,82,28,-20,12),(-16,38,10,98,26,-11,20),(28,66,20,56,42,-18,12),(16,26,3,12,28,-8,0)]}
def actions(obj):
    obj.animation_data_create()
    for name,keys in clips.items():
        act=bpy.data.actions.new(name);act.use_fake_user=True;obj.animation_data.action=act
        for i,key in enumerate(keys):
            vals={'Spine':key[5],'Thigh1':key[0],'Leg1':-key[1],'Foot1':key[2],'Arm1':key[3],'Fore1':key[4]}
            if name in ['Walk','Jog','Sprint','Carry']:
                q=keys[(i+4)%8];vals.update(Thigh0=q[0],Leg0=-q[1],Foot0=q[2],Arm0=q[3],Fore0=q[4])
            for n,x in vals.items():
                b=obj.pose.bones[n];b.rotation_mode='XYZ';b.rotation_euler=(x*pi/180,key[6]*pi/180 if n=='Spine' else 0,0)
                b.keyframe_insert(data_path='rotation_euler',frame=i*3+1)
        obj.animation_data.action=None
        for b in obj.pose.bones:b.matrix_basis.identity();b.rotation_euler=(0,0,0)

if 'squad' in sys.argv:
    text='// Generated by tools/blender/footballer.py from the keyed actions.\ninternal static class Moves {\n'
    for name,keys in clips.items():
        text+='    internal static readonly float[] '+name+' = [\n'+''.join('        '+','.join(map(str,row))+',\n' for row in keys)+'    ];\n'
    (godot/'Moves.cs').write_text(text+'}\n')
    for style in range(5):
        rig,model=build(style)
        name='Footballer'+(str(style) if style else '')
        bpy.ops.export_scene.gltf(filepath=str(out/(name+'.glb')),export_format='GLB',export_animations=False,export_yup=True)
        actions(rig)
        bpy.ops.wm.save_as_mainfile(filepath=str(here/(name+'.blend')),compress=True)
