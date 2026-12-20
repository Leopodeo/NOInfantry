"""Original infantry assets, generated with Blender 4.1 background mode.
Z up in authoring; FBX export converts to Unity Y up. No game assets used.
"""
import bpy, math, os, json
from mathutils import Vector, Quaternion
import sys
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from field_kit import new_kit,new_weapon,launcher_detail
from field_dress import tailor
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'Assets', 'Soldiers')
os.makedirs(OUT, exist_ok=True)
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
bpy.context.scene.render.fps = 30
mats = {}
for name, color in {'cloth':(.23,.28,.17), 'armor':(.16,.19,.115), 'boots':(.065,.060,.045),
                    'skin':(.53,.36,.26), 'metal':(.038,.045,.048), 'glass':(.075,.13,.12),
                     'straps':(.126,.11,.075), 'patch':(.28,.41,.47),
                    'shell':(.15,.19,.185), 'coyote':(.185,.146,.094),
                    'sage':(.26,.32,.26), 'mask':(.087,.113,.10),
                    'slate':(.088,.125,.146),'olive':(.115,.151,.093),'earth':(.196,.156,.095),
                    'graphite':(.031,.043,.049),'web':(.211,.203,.142),'velcro':(.066,.077,.064),
                    'steel':(.122,.138,.139),'rubber':(.011,.013,.012),'mark':(.61,.60,.49),
                    'ink':(.122,.273,.312),'lens':(.043,.332,.405),'brass':(.56,.346,.134)}.items():
    m=bpy.data.materials.new(name); m.diffuse_color=(*color,1); m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF'); bs.inputs['Base Color'].default_value=(*color,1)
    bs.inputs['Roughness'].default_value=.75; mats[name]=m
# A single palette texture/material keeps each soldier to one skinned draw.
# Original camouflage and woven-equipment atlas, shared by all five roles.
# Tile UVs preserve surface coordinates instead of collapsing faces to one colour.
tile=192;cols=4;rows=6
image=bpy.data.images.new('InfantryPalette',width=cols*tile,height=rows*tile)
pixels=[];camo=[(.28,.30,.23),(.13,.185,.151),(.37,.32,.222),(.20,.25,.19)]
for y in range(rows*tile):
    for x in range(cols*tile):
        index=(y//tile)*cols+x//tile;u=(x%tile)/tile;v=(y%tile)/tile
        color=list(mats.values())[index].diffuse_color[:3]
        grain=math.sin(x*17.3+y*31.7)*.012+(.008 if (x+y)%2 else -.008)
        if index==0:
            # Offset, scale and erode little groups of cells in the twill.
            # Keep large shapes readable when Unity picks a lower mip.
            pu=math.floor(u*129)/129
            pv=math.floor(v*111)/111
            streak=math.sin(pu*124+pv*67)*.31+math.cos(pv*151-pu*63)*.28
            fuzz=math.sin(pu*256+pv*129)+math.cos(pv*237-pu*175)
            field=math.sin(pu*42+math.sin(pv*23)*1.5+streak)+math.cos(pv*43+math.cos(pu*39)*1.4)+.48*math.sin(pu*61+pv*103)+streak+.18*fuzz
            ink=0 if field< -1.05 else 1 if field<-.19 else 2 if field>1.24 else 3
            if abs(fuzz+streak)>2.13:ink=1 if fuzz>0 else 0
            grain+=.019*math.sin(x*math.pi/2)*math.cos(y*math.pi/2)+.012*fuzz
            color=camo[ink]
        elif index in [1,6,12,13,14,16,17]:
            grain+=.011*math.cos(v*math.tau*42)+.006*math.cos(u*math.tau*49)
            if index in [12,13,14]:
                pu=math.floor(u*51.0)/51.; pv=math.floor(v*56.)/56.
                broad=math.sin(pu*26+math.sin(pv*13)*2.1)+math.sin(pv*31+pu*5)+.52*math.sin(63*pu+43*pv)
                grain+=(-.021 if broad<-1.08 else .024 if broad>.71 else .009 if broad>.2 else -.005)
                if math.sin(104*pu+pv*49)+math.cos(pv*111) > 1.65:grain-=.024
                if x%4==0 or y%4==0:grain*=.8
        elif index in [4,15,18,19]:
            grain*=.28
            grain+=.0023*math.sin(140*u+v*3)+.003*math.sin(201*u)
        elif index==22:
            color=[c*(.30+max(0,1.21-abs(u+v-.8))) for c in color]
        pixels.extend([max(0,min(1,c+grain)) for c in color]+[1])
image.pixels=pixels
image.filepath_raw=os.path.join(OUT,'InfantryPalette.png');image.file_format='PNG';image.save();image.pack()
atlas=bpy.data.materials.new('InfantryAtlas');atlas.use_nodes=True
tex=atlas.node_tree.nodes.new('ShaderNodeTexImage');tex.image=image;tex.interpolation='Linear'
atlas.node_tree.links.new(tex.outputs['Color'],atlas.node_tree.nodes.get('Principled BSDF').inputs['Base Color'])
atlas.node_tree.nodes.get('Principled BSDF').inputs['Roughness'].default_value=.75
bones = [('Root',(0,0,0),(0,0,.15),None), ('Pelvis',(0,0,.86),(0,0,1.0),'Root'),
         ('Spine',(0,0,1.0),(0,0,1.43),'Pelvis'), ('Kit',(0,0,1.16),(0,0,1.34),'Spine'), ('Head',(0,0,1.43),(0,0,1.77),'Spine')]
for side,x in [('L',-.105),('R',.105)]:
    bones += [(f'Thigh_{side}',(x,0,.88),(x,0,.48),'Pelvis'),
              (f'Shin_{side}',(x,0,.48),(x,0,.10),f'Thigh_{side}'),
              (f'Foot_{side}',(x,0,.10),(x,.16,.07),f'Shin_{side}'),
              (f'Arm_{side}',(x*2,0,1.39),(x*2,.08,1.10),'Spine'),
              (f'Forearm_{side}',(x*2,.08,1.10),(x*.8,.34,1.26),f'Arm_{side}')]
def weapon_anchors(role):
    muzzle = 1.145 if role == 'Sniper' else .91 if role == 'MachineGun' else .817
    return [
        ('Grip_L', (.080, .568 if role == 'MachineGun' else .55, 1.236), 'Weapon'),
        ('Grip_R', (.08, .333, 1.196), 'Weapon'),
        ('MuzzleVisual', (.08, muzzle, 1.28), 'Weapon'),
        ('Sling', (-.134, .198, 1.365), 'Spine'),
        ('ButtStock', (.08,.145,1.254), 'Weapon'),
        ('BoreRear', (.08,.145,1.28), 'Weapon'),
        ('ShoulderPocket', (.168,.126,1.401), 'Spine'),
        ('Palm_L', (-.084,.354,1.26), 'Forearm_L'),
        ('Palm_R', (.084,.354,1.26), 'Forearm_R'),
    ]

def make_rig(role):
    arm=bpy.data.armatures.new('InfantrySharedRig'); rig=bpy.data.objects.new('NOInfantrySoldier_'+role,arm)
    bpy.context.collection.objects.link(rig); bpy.context.view_layer.objects.active=rig;rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    anchors=[(name,pos,(pos[0],pos[1]+.055,pos[2]),parent) for name,pos,parent in weapon_anchors(role)]
    for name,head,tail,parent in bones+[("Weapon",(.08,.30,1.28),(.08,.55,1.28),"Spine"),("Magazine",(.08,.45,1.17),(.08,.51,1.17),"Weapon")]+anchors:
        b=arm.edit_bones.new(name);b.head=head;b.tail=tail
        if parent:b.parent=arm.edit_bones[parent]
        b.use_deform = name not in {anchor[0] for anchor in anchors}
    # Mark fitted pieces for the layered native body without including
    # authored limbs. The children inherit their parent's real animation.
    for joint in ['Head','Pelvis','Spine']+[a+'_'+side for side in ['L','R'] for a in ('Arm','Forearm','Thigh','Shin','Foot')]:
        parent=arm.edit_bones[joint]
        trim=arm.edit_bones.new('RigTrim_'+joint)
        trim.head=parent.head;trim.tail=parent.tail;trim.roll=parent.roll
        trim.parent=parent;trim.use_deform=True
    bpy.ops.object.mode_set(mode='OBJECT');rig.select_set(False)
    return rig
def bind_shape(rig,o,name,material,bone):
    o.name=name;o.data.materials.append(mats[material]);o.parent=rig
    if rig.type=='ARMATURE':
        group=o.vertex_groups.new(name=bone);group.add(list(range(len(o.data.vertices))),1,'REPLACE')
        mod=o.modifiers.new('Shared rig','ARMATURE');mod.object=rig
    return o
def loft(rig,name,rings,material,bone,segments=12):
    verts=[];faces=[]
    for z,cx,cy,rx,ry in rings:
        for i in range(segments):
            angle=i/segments*math.tau;verts.append((cx+rx*math.cos(angle),cy+ry*math.sin(angle),z))
    for ring in range(len(rings)-1):
        for i in range(segments):
            a=ring*segments+i;b=ring*segments+(i+1)%segments
            faces.append((a,b,b+segments,a+segments))
    faces.extend([tuple(reversed(range(segments))),tuple((len(rings)-1)*segments+i for i in range(segments))])
    mesh=bpy.data.meshes.new(name);mesh.from_pydata(verts,[],faces);mesh.update()
    uv=mesh.uv_layers.new()
    for face in mesh.polygons:
        for loop in face.loop_indices:
            vid=mesh.loops[loop].vertex_index;uv.data[loop].uv=((vid%segments)/segments,(vid//segments)/(len(rings)-1))
        face.use_smooth=True
    o=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(o)
    return bind_shape(rig,o,name,material,bone)
def shape(rig,name,pos,size,material,bone,ellipsoid=False):
    if ellipsoid:bpy.ops.mesh.primitive_uv_sphere_add(segments=16,ring_count=8,location=pos)
    else:bpy.ops.mesh.primitive_cube_add(size=2,location=pos)
    o=bpy.context.object;o.name=name;o.scale=Vector(size)*.5
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if not ellipsoid and min(size)>.06:
        bevel=o.modifiers.new('Tailored edges','BEVEL');bevel.width=min(.025,min(size)*.2);bevel.segments=2
        bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=bevel.name)
        normal=o.modifiers.new('Weighted normals','WEIGHTED_NORMAL');bpy.ops.object.modifier_apply(modifier=normal.name)
    if ellipsoid:
        for face in o.data.polygons:face.use_smooth=True
    return bind_shape(rig,o,name,material,bone)
def cylinder(rig,name,a,b,radius,material,bone='Spine',segments=12):
    a,b=Vector(a),Vector(b);delta=b-a
    bpy.ops.mesh.primitive_cylinder_add(vertices=segments,radius=radius,depth=delta.length,location=(a+b)*.5)
    o=bpy.context.object;o.rotation_euler=delta.to_track_quat('Z','Y').to_euler()
    for face in o.data.polygons:face.use_smooth=len(face.vertices)==4
    return bind_shape(rig,o,name,material,bone)
def pack_atlas(mesh):
    colors=list(mats)
    uv=mesh.data.uv_layers.active or mesh.data.uv_layers.new()
    for poly in mesh.data.polygons:
        index=colors.index(mesh.data.materials[poly.material_index].name)
        for loop in poly.loop_indices:
            old=uv.data[loop].uv.copy()
            uv.data[loop].uv=((index%cols+.025+old.x*.95)/cols,(index//cols+.025+old.y*.95)/rows)
        poly.material_index=0
    mesh.data.materials.clear()
    mesh.data.materials.append(atlas)

def aim_bone(rig,name,child,desired):
    bpy.context.view_layer.update()
    bone=rig.pose.bones[name]
    current=(rig.pose.bones[child].head if child else bone.tail)-bone.head
    if current.length<1e-6 or desired.length<1e-6:
        return
    matrix=current.rotation_difference(desired).to_matrix().to_4x4() @ bone.matrix
    matrix.translation=bone.matrix.translation
    bone.matrix=matrix

def leg(rig,side,ankle,toe):
    bpy.context.view_layer.update()
    hip=rig.pose.bones['Thigh_'+side].head.copy()
    target=Vector(ankle)-hip
    axis=target.normalized()
    distance=max(.08,min(.779,target.length))
    upper,lower=.4,.38
    along=(upper*upper+distance*distance-lower*lower)/(2*distance)
    knee_axis=Vector((0,1,0))-axis*axis.y
    knee=hip+axis*along+knee_axis.normalized()*math.sqrt(max(0,upper*upper-along*along))
    aim_bone(rig,'Thigh_'+side,'Shin_'+side,knee-hip)
    aim_bone(rig,'Shin_'+side,'Foot_'+side,hip+axis*distance-knee)
    aim_bone(rig,'Foot_'+side,None,Vector((0,.16,toe)))

def grip_arm(rig,side,target,relax=0):
    arm,forearm,palm=(rig.pose.bones[name+'_'+side] for name in ('Arm','Forearm','Palm'))
    shoulder=arm.head.copy()
    direction=target-shoulder
    axis=direction.normalized()
    upper=(forearm.head-shoulder).length
    lower=(palm.head-forearm.head).length
    distance=min(upper+lower-.007,max(abs(upper-lower)+.007,direction.length))
    along=(upper*upper+distance*distance-lower*lower)/(2*distance)
    pole=Vector((-.52 if side=='L' else .86,-.14,-1.62))
    if relax:
        # Open the elbow toward the side as the shoulder settles.
        pole=pole.lerp(Vector((-.94 if side=='L' else 1.0,-.65,-.27)),relax)
    bend=(pole-axis*pole.dot(axis)).normalized()
    elbow=shoulder+axis*along+bend*math.sqrt(max(0,upper*upper-along*along))
    if relax:elbow.z=max(elbow.z,.066*relax)
    aim_bone(rig,arm.name,forearm.name,elbow-shoulder)
    bpy.context.view_layer.update()
    aim_bone(rig,forearm.name,palm.name,shoulder+axis*distance-forearm.head)

def mount_rifle(rig,weapon,contact,direction):
    bpy.context.view_layer.update()
    stock=rig.pose.bones['ButtStock'].head.copy()
    bore=rig.pose.bones['MuzzleVisual'].head-rig.pose.bones['BoreRear'].head
    rotation=bore.rotation_difference(direction)
    matrix=rotation.to_matrix().to_4x4() @ weapon.matrix
    matrix.translation=contact+rotation @ (weapon.head-stock)
    weapon.matrix=matrix
    bpy.context.view_layer.update()

def smooth(t):
    t=min(1,max(0,t))
    return t*t*(3-2*t)

def key_pose(rig,clip,t,role):
    phase=t*math.tau
    pelvis=rig.pose.bones['Pelvis']
    spine=rig.pose.bones['Spine']
    head=rig.pose.bones['Head']
    weapon=rig.pose.bones['Weapon']
    for bone in rig.pose.bones:
        bone.rotation_euler=(0,0,0)
        bone.location=(0,0,0)
    breath=math.sin(phase)
    head.rotation_euler.x=.012*breath
    spine.rotation_euler.x=.009*breath
    if clip in ('Idle','LowReady','Aim'):
        watch=clip!='Aim'
        pelvis.location.y=-.022+.004*breath
        pelvis.location.x=.008*math.cos(phase)
        spine.rotation_euler.y=-.092+.015*breath
        head.rotation_euler.y=.11*math.sin(phase+.3) if watch else .02
        leg(rig,'L',(-.132,.081,.112),-.018)
        leg(rig,'R',(.135,-.086,.112),-.018)
    if clip in {'Walk','Run','Board','Dismount','ClimbIn','StepOut'}:
        # Foot-contact distance, swing and pelvis timing match GaitCycleDistance.
        stride,lift,stance,drop,sway,pitch={
            'Walk':(.325,.095,.58,.051,.021,.057),
            'Run':(.409,.221,.39,.087,.019,.177),
            'Board':(.219,.147,.63,.084,.023,.14),
            'Dismount':(.278,.127,.57,.064,.021,.124),
            'ClimbIn':(.235,.255,.60,.158,.035,.365),
            'StepOut':(.261,.17,.56,.156,.028,.334),
        }[clip]
        tight=clip in ('StepOut','ClimbIn')
        cabin=tight or clip in ('Board','Dismount')
        offset=.044 if tight else .020
        pelvis.location.y=-drop-offset*math.cos(2*phase-.42)
        if clip=='Run':pelvis.location.y=-drop-.036*math.cos(2*phase-1.6)
        pelvis.location.x=-sway*math.sin(phase)
        pelvis.rotation_euler.y=(.088 if not tight else .061)*math.cos(phase)
        pelvis.rotation_euler.z=(.018 if tight else .034)*math.sin(phase-.22)
        spine.rotation_euler.x=-pitch+.021*math.cos(2*phase)
        spine.rotation_euler.y=-.114*math.cos(phase)-.06
        spine.rotation_euler.z=.043*math.sin(phase-.4)
        head.rotation_euler.x=pitch*(.46 if tight else .74)
        head.rotation_euler.y=.056*math.cos(phase+.24)
        for i,(side,x) in enumerate((('L',-.096),('R',.096))):
            step=(t+i*.5)%1
            if step<stance:
                u=step/stance
                travel=stride*(1-2*u)
                roll=smooth((u-.687)/.313)
                heel=1-smooth(u/.19)
                height=.078*roll+.027*heel
                toe=-.03+.05*heel-.093*roll
            else:
                u=(step-stance)/(1-stance)
                # Heel peels first, then passes beneath the hip and reaches.
                travel=stride*(-1+2*smooth(u))-.042*math.sin(math.tau*u)
                height=.078-.051*smooth(u)+lift*math.sin(math.pi*u)**1.54
                toe=-.123+.143*smooth((u-.12)/.74)
            leg(rig,side,(x,travel,.077+height),toe)
    elif clip in {'CrewAim','CrewLoad'}:
        gunner=clip=='CrewAim'
        ready=math.sin(phase-.1)
        # Mounted operators sit on the moving support frame. IK in the client
        # binds both hands to the yokes and both boots to the actual steps.
        pelvis.location.y=-.243+.003*ready
        pelvis.location.x=(.005 if gunner else .014)*ready
        spine.rotation_euler.y=(-.029 if gunner else .061)*ready
        spine.rotation_euler.x=(-.136 if gunner else -.12)+.014*breath
        head.rotation_euler.x=-.084 if gunner else .027
        head.rotation_euler.y=.036*breath if gunner else .074*breath
        leg(rig,'L',(-.143,.312,.176),-.046)
        leg(rig,'R',(.142,.286,.176),-.046)
        # The in-game hands reach the moving controls. Keep the baked
        # shoulders relaxed so the same clip fits guns at different elevations.
        for side,sign in [('L',-1),('R',1)]:
            aim_bone(rig,'Arm_'+side,'Forearm_'+side,Vector((sign*.025,.10,-.27)))
            aim_bone(rig,'Forearm_'+side,None,Vector((sign*.025,.21,.08)))
    elif clip in {'Sit','StandUp','SeatDown'}:
        sit=clip=='SeatDown'
        rise=(1-smooth((t-.03)/.73)) if sit else smooth((t-.125)/.759) if clip=='StandUp' else 0
        weight=1-rise
        load=math.sin(math.pi*min(1.0,t/.73)) if clip=='StandUp' else 0
        # The passenger braces over the boots, lowers onto the bench, then
        # settles back. This has different timing to leaving the seat.
        settle=0
        if sit:
            load=math.sin(math.pi*smooth(t/.95))
            settle=.025*math.sin(math.pi*smooth((t-.605)/.38))
        pelvis.location.y=-.324*weight-.032*rise-settle
        pelvis.location.z=-.103*math.sin(math.pi*rise)
        pelvis.location.x=(-.023 if sit else .02)*load
        spine.rotation_euler.x=-.108*weight-(.19 if sit else .309)*load
        head.rotation_euler.x=.14*load+.024*breath
        for side,x in (('L',-.112),('R',.112)):
            leg(rig,side,(x,weight*(.285 if x<0 else .253)+(.06 if x<0 else -.04)*rise,.108),-.022)
        weapon.rotation_euler.x=.35*weight
    elif clip in {'Crouch','CombatCrouch','Land'}:
        if clip=='Land':
            bend=smooth(t/.24)*(1-smooth((t-.32)/.68))
            depth=.251
        else:
            bend=1
            depth=.24 if clip=='Crouch' else .12
        pelvis.location.y=-depth*bend
        if clip=='Land':
            pelvis.location.y-=.03
            pelvis.location.x=.039*bend
            spine.rotation_euler.y=.134*bend
            head.rotation_euler.x=.09*bend
        spine.rotation_euler.x=-.28*bend if clip=='Land' else -.089
        if clip=='CombatCrouch':
            spine.rotation_euler.y=-.26
        leg(rig,'L',(-.133,.13*bend,.10),-.03)
        leg(rig,'R',(.134,-.09*bend,.10),-.03)
    elif clip in {'TurnLeft','TurnRight'}:
        sign=-1 if clip=='TurnLeft' else 1
        step=math.sin(math.pi*t)
        pelvis.location.y=-.035*step
        spine.rotation_euler.y=sign*.15*step
        for i,(side,x) in enumerate((('L',-.105),('R',.105))):
            lift=max(0,math.sin(phase*(1 if i==0 else -1)))*.075
            leg(rig,side,(x+sign*.09*step,.05*step*(1 if i==0 else -1),.10+lift),-.03)
    elif clip in {'Parachute','Freefall','FastRope','BraceLand'}:
        fast=clip=='FastRope'
        falling=clip=='Freefall'
        pelvis.location.y=-.052+.012*math.sin(2*phase)
        spine.rotation_euler.y=.05*math.cos(phase)
        if fast:
            # Stagger the boots on the rope and flex the hips independently.
            leg(rig,'L',(-.057,.30,.281+.065*breath),-.081)
            leg(rig,'R',(.059,.20,.208-.064*breath),-.065)
            spine.rotation_euler.x=-.09
        elif falling:
            leg(rig,'L',(-.259,-.186,.235+.04*breath),-.137)
            leg(rig,'R',(.245,-.249,.310-.04*breath),-.143)
            spine.rotation_euler.x=-.146
        else:
            extend=smooth(t) if clip=='BraceLand' else 0
            leg(rig,'L',(-.097,.369-.222*extend,.239+.026*breath-.124*extend),-.052+.022*extend)
            leg(rig,'R',(.114,.27-.332*extend,.189-.026*breath-.098*extend),-.065+.031*extend)
            spine.rotation_euler.x=-.126+.072*extend
        bpy.context.view_layer.update()
        matrix=weapon.matrix.copy()
        matrix.translation=Vector((.20,-.165,1.24))
        matrix=Vector((0,1,0)).rotation_difference(Vector((.18,0,.99))).to_matrix().to_4x4() @ matrix
        matrix.translation=Vector((.20,-.165,1.24))
        weapon.matrix=matrix
        for side,sign in [('L',-1),('R',1)]:
            arm=Vector((sign*.30,.08,.02)) if falling else Vector((sign*(.05 if fast else .20),.13,.24))
            aim_bone(rig,'Arm_'+side,'Forearm_'+side,arm)
            aim_bone(rig,'Forearm_'+side,None,Vector((sign*.10,.13,.12 if falling else .23)))
        head.rotation_euler.x=.18 if falling else -.07
    elif clip=='Reload':
        hand=smooth((t-.091)/.229)*(1-smooth((t-.436)/.149))
        swap=smooth((t-.178)/.15)*(1-smooth((t-.405)/.141))
        magazine=rig.pose.bones['Magazine']
        magazine.location.z=-.193*hand
        magazine.location.x=-.125*swap
        magazine.location.y=-.072*swap
        magazine.rotation_euler.x=.19*hand
        magazine.rotation_euler.y=-.154*swap
        spine.rotation_euler.x=-.098*hand
        head.rotation_euler.x=-.20*hand
        spine.rotation_euler.y=.135*swap
        aim_bone(rig,'Arm_L','Forearm_L',Vector((-.02,.19,-.22)))
        aim_bone(rig,'Forearm_L',None,Vector((.16,.13,.075+.07*math.sin(phase))))
    elif clip in {'Aim','LowReady','Shoulder','Fire'}:
        if clip=='LowReady':
            weapon.rotation_euler.x=.25
        elif clip=='Shoulder':
            spine.rotation_euler.y=.13
        elif clip=='Fire':
            peak=smooth(t/.17)*(1-smooth((t-.17)/.71))
            # Absorb the impulse backward, with a much smaller secondary return.
            spring=math.sin(math.pi*smooth((t-.52)/.48))
            spine.rotation_euler.x=(.064 if role=='MachineGun' else .042)*peak-.008*spring
            spine.rotation_euler.y=-.018*peak
            head.rotation_euler.x=-.023*peak
            weapon.location.y=-.036*peak
        else:
            head.rotation_euler.x=.09
    elif clip in {'Prone','GoProne','ProneDeath','Death'}:
        # Tilt the hips, not the upright model root. The final firing
        # position stays inside a metre of the individual ground contact.
        falling=clip=='Death'
        expired=clip in ('Death','ProneDeath')
        entry=clip in ('GoProne','Death')
        descent=smooth((t-.05)/.78) if entry else 1.
        knee=math.sin(math.pi*smooth(t/.89)) if entry else 0
        flat=smooth((t-.21)/.65) if entry else 1.
        slump=smooth((t-.42)/.46) if falling else smooth((t-.04)/.68) if expired else 0
        hit=math.sin(math.pi*smooth((t-.69)/.22)) if falling else 0.
        # Lower through a bent knee and catch the weight on the forearms.
        h=.84-.686*descent-.112*knee+.012*slump-.025*hit
        pelvis.location.y=h-.86
        pelvis.location.z=.316*flat+.094*knee-.084*slump
        pelvis.location.x=-.085*knee+.038*slump
        pelvis.rotation_euler.x=-1.52*flat-.19*knee
        pelvis.rotation_euler.y=.046*flat+.13*slump
        spine.rotation_euler.x=(-.20*knee+.52*flat-.45*slump+.008*breath)
        spine.rotation_euler.y=-.062+.15*slump
        head.rotation_euler.x=.94*flat-.63*slump-.22*hit+.019*breath
        head.rotation_euler.y=-.11*flat+.93*slump
        head.rotation_euler.z=.04*flat-.21*slump
        bpy.context.view_layer.update()
        for side,sign in [('L',-1),('R',1)]:
            # Splay the right knee. The left leg extends naturally.
            right=side=='R'
            x=sign*(.134+flat*(.201 if right else .086)+.062*knee)
            ankle=(x,(-.318 if right else .15)*knee-(.89 if right else 1.03)*flat+.066*slump,.101+.032*flat+.076*knee)
            # Blend a planted, forward-facing knee into a sideways ground bend.
            hip=rig.pose.bones['Thigh_'+side].head.copy()
            v=Vector(ankle)-hip;d=max(.06,min(.779,v.length));u=v.normalized()
            pole=Vector((sign*flat*(1 if right else .55),1-flat,-.24*flat))
            bend=(pole-u*pole.dot(u)).normalized()
            l=(.4**2+d*d-.38**2)/(2*d)
            k=hip+u*l+bend*math.sqrt(max(0,.40**2-l**2))
            if flat>.45 and k.z<.089:k.z=.089
            aim_bone(rig,'Thigh_'+side,'Shin_'+side,k-hip)
            aim_bone(rig,'Shin_'+side,'Foot_'+side,Vector(ankle)-k)
            aim_bone(rig,'Foot_'+side,None,Vector((sign*.10*flat,.16*(1-flat)-.104*flat,-.031-.039*flat)))
        bpy.context.view_layer.update()
        shoulder=rig.pose.bones['ShoulderPocket'].head.copy()
        contact=shoulder+Vector((.258*slump,.093*slump,0))
        contact.z=max(.149,contact.z)*(1-slump)+.072*slump
        direction=Vector((.67*slump,1,-.28*(1-flat)-.015*slump))
        mount_rifle(rig,weapon,contact,direction)
        if expired and slump>0:
            # Drop the rifle beside the body, letting the magazine roll clear.
            # Roll around the actual bore axis, keeping the stock on the ground.
            axis=direction.normalized()
            up=rig.pose.bones['BoreRear'].head-rig.pose.bones['ButtStock'].head
            local_up=(up-axis*up.dot(axis)).normalized()
            laid=axis.cross(Vector((0,0,1))).normalized()
            turn=math.atan2(local_up.cross(laid).dot(axis),local_up.dot(laid))
            rotation=Quaternion(axis,turn*slump)
            matrix=rotation.to_matrix().to_4x4()@weapon.matrix
            matrix.translation=contact+rotation@(weapon.head-contact)
            weapon.matrix=matrix
        bpy.context.view_layer.update()
        for side,sign in [('L',-1),('R',1)]:
            target=rig.pose.bones['Grip_'+side].head.copy()
            catch=math.sin(math.pi*smooth((t-.16)/.68)) if entry and side=='L' else 0
            brace=Vector((-.285,.26,.095))
            target=target.lerp(brace,catch*.87)
            target=target.lerp(Vector((sign*(.46 if side=='L' else .34),.415 if side=='L' else -.016,.048)),slump)
            grip_arm(rig,side,target,slump)
        return

    if clip in {'TurnLeft','TurnRight','Land','Crouch','Aim','CombatCrouch','Shoulder','LowReady','Idle','Walk','Run','Dismount','Board','ClimbIn','StepOut','Reload','Fire','Sit','StandUp','SeatDown'}:
        bpy.context.view_layer.update()
        shoulder=rig.pose.bones['ShoulderPocket'].head.copy()
        if clip=='Shoulder':
            sling=rig.pose.bones['Sling'].head.copy()
            mount_rifle(rig,weapon,sling,Vector((-.30,.27,-1)))
            rest=shoulder+Vector((0,-.06,.055))
            targets=(rest+Vector((0,.225,.014)),rest+Vector((0,.075,-.035)))
        else:
            ready=clip in {'Aim','CombatCrouch','Fire'}
            if ready:
                head.rotation_euler.x=.13
                head.rotation_euler.z=-.09
            else:
                shoulder+=Vector((0,.055,-.109))
                if clip in ('Walk','Run','Dismount','Board','ClimbIn','StepOut'):
                    shoulder+=Vector((-.036,.022*math.cos(phase),.021*math.cos(2*phase-.55)))
            direction=Vector((0,1,0 if ready else -.38))
            if clip in ('Walk','Run','Dismount','Board','ClimbIn','StepOut'):
                direction=Vector((-.19+.063*math.sin(phase),1,-(.65 if clip=='Run' else .48)+.062*math.cos(2*phase)))
                if cabin:
                    # Keep the muzzle close inside the vehicle without letting
                    # the support hand punch through the thigh.
                    shoulder+=Vector((.008,.046,.026))
                    direction=Vector((-.99 if tight else -.59,1,-.28+.055*math.sin(phase)))
            if clip=='Reload':
                cant=smooth(t/.18)*(1-smooth((t-.79)/.21))
                direction=Vector((-.18*cant,1,-.29+.17*cant))
                shoulder+=Vector((-.023*cant,.023*cant,.017*cant))
            if clip in {'Sit','StandUp','SeatDown'}:
                seated=weight
                shoulder+=Vector((-.05,.146,-.157))*seated
                direction=direction.lerp(Vector((-.71,1,-.17)),seated)
            mount_rifle(rig,weapon,shoulder,direction)
            support='Magazine' if clip=='Reload' and .12<t<.88 else 'Grip_L'
            targets=(rig.pose.bones[support].head.copy(),rig.pose.bones['Grip_R'].head.copy())
        for side,target in zip(('L','R'),targets):
            grip_arm(rig,side,target)

roles=['Rifle','MachineGun','AntiTank','Manpads','Sniper']
rigs=[]; counts={}
for idx,role in enumerate(roles):
    rig=make_rig(role); parts=[]
    def box(name,pos,size,mat,bone='Spine',ell=False):
        p=shape(rig,name,pos,size,mat,bone,ell);parts.append(p);return p
    def tube(name,a,b,radius,mat,bone='Spine'):
        p=cylinder(rig,name,a,b,radius,mat,bone);parts.append(p);return p
    def body(name,rings,mat,bone='Spine',segments=12):
        p=loft(rig,name,rings,mat,bone,segments);parts.append(p);return p
    armor_tone={'Rifle':'sage','MachineGun':'shell','AntiTank':'coyote','Manpads':'shell','Sniper':'mask'}[role]
    body('Tapered combat shirt',[(.96,0,0,.128,.086),(1.08,0,0,.150,.103),(1.27,0,0,.171,.108),
        (1.405,0,0,.197,.086),(1.46,0,0,.084,.074)],'cloth')
    body('Segmented plate carrier',[(1.035,0,.014,.158,.123),(1.11,0,.014,.177,.139),
        (1.29,0,.008,.169,.125),(1.39,0,.008,.131,.112)],armor_tone)
    box('Raised ceramic chest panel',(0,.138,1.256),(.235,.042,.207),'shell')
    box('Soft lower armor panel',(0,.123,1.07),(.244,.036,.126),armor_tone)
    for side in [-1,1]:
        x=side*.178
        plate=box('Floating shoulder guard',(x,.014,1.377),(.085,.160,.092),armor_tone)
        plate.rotation_euler.y=side*.36
        if role in ['MachineGun','Manpads']:
            plate=box('Broad upper arm guard',(x+side*.037,.020,1.297),(.105,.154,.124),'shell',
                      'Arm_L' if side<0 else 'Arm_R')
            plate.rotation_euler.y=side*.34
    box('Elastic waist seal',(0,.013,1.014),(.285,.217,.075),'mask','Pelvis')
    pack_width,pack_depth,pack_height={
        'Rifle':(.28,.15,.34),'MachineGun':(.34,.21,.39),'AntiTank':(.25,.16,.38),
        'Manpads':(.31,.18,.42),'Sniper':(.23,.13,.31),
    }[role]
    pack_y=-.14-pack_depth*.5
    body('Formed assault pack',[
        (1.18-pack_height*.5,0,pack_y,pack_width*.40,pack_depth*.40),
        (1.21-pack_height*.35,0,pack_y,pack_width*.50,pack_depth*.54),
        (1.21+pack_height*.35,0,pack_y,pack_width*.50,pack_depth*.54),
        (1.21+pack_height*.5,0,pack_y,pack_width*.41,pack_depth*.42),
    ],'cloth')
    box('Pack compression panel',(0,pack_y-pack_depth*.49,1.22),(pack_width*.72,.026,pack_height*.80),armor_tone)
    for x in (-pack_width*.31,pack_width*.31):
        box('Pack tension strap',(x,pack_y-pack_depth*.59,1.22),(.028,.016,pack_height*.85),'straps')
        box('Pack quick release',(x,pack_y-pack_depth*.66,1.20),(.036,.017,.045),'metal')
    if role=='MachineGun':
        box('Belt reserve pack',(-.16,-.17,1.02),(.15,.14,.18),'straps')
    if role=='Manpads':
        box('Battery and coolant pouch',(.145,-.19,1.035),(.105,.16,.18),'straps')
    if role=='AntiTank':
        for x in (-.11,.11):
            box('Padded rocket carrier',(x,-.27,1.25),(.075,.10,.38),'straps')
    if role=='Sniper':
        box('Rangefinder case',(-.195,.04,1.03),(.12,.14,.12),'straps')
    for x in (-.147,.147):
        box('Chest harness buckle',(x,.171,1.35),(.041,.027,.05),'metal')
    for x in [-.081,0,.081]:
        tone='coyote' if role in ['AntiTank','MachineGun'] else 'mask'
        box('Close-fit chest magazine cell',(x,.163,1.105),(.066,.052,.119),tone)
        box('Retention strap',(x,.193,1.148),(.032,.012,.076),'straps')
    for x in [-.117,.117]:
        strap=box('Shoulder load strap',(x,.078,1.365),(.041,.026,.197),'coyote')
        strap.rotation_euler.x=-.39
    for x in [-.178,.178]:
        box('Side cummerbund',(x,.002,1.105),(.037,.197,.13),armor_tone)
    if role=='MachineGun':
        for i in range(7):
            x=-.134+i*.041
            tube('Spare belt link',(x,.174,1.21),(x,.174,1.25),.012,'straps')
    if role=='Sniper':
        box('Slim chest range card',(-.089,.169,1.275),(.095,.016,.064),'straps')
    if role=='AntiTank':
        tube('Spare rocket transport pod',(-.162,-.276,1.04),(-.162,-.276,1.55),.047,'coyote')
    if role=='Manpads':
        box('Air-search handset',(.174,.106,1.245),(.079,.09,.15),'shell')
        box('Handset screen',(.176,.16,1.267),(.051,.012,.068),'glass')
    box('Radio',(-.205,-.08,1.16),(.07,.08,.15),'metal')
    tube('Radio whip',(-.205,-.08,1.23),(-.205,-.08,1.56),.005,'boots')
    box('IFAK pouch',(.19,-.08,1.02),(.11,.12,.13),'cloth','Pelvis')
    box('Belt buckle',(0,.15,.94),(.065,.025,.045),'metal','Pelvis')
    box('Belt',(0,0,.94),(.335,.233,.055),'mask','Pelvis')
    body('Uniform seat',[(.80,0,0,.13,.10),(.88,0,0,.17,.12),(.98,0,0,.15,.11)],'cloth','Pelvis')
    body('Soft collar',[(1.39,0,0,.097,.086),(1.455,0,.004,.078,.072),
        (1.479,0,.012,.063,.060)],'mask','Spine',12)
    body('Neck',[(1.418,0,.008,.059,.058),(1.478,0,.008,.053,.055),
        (1.54,0,.010,.056,.061)],'skin','Head',16)
    body('Head',[(1.497,0,.029,.047,.052),(1.525,0,.027,.063,.067),
        (1.574,0,.009,.078,.089),(1.624,0,-.004,.086,.100),
        (1.683,0,-.012,.084,.095),(1.724,0,-.013,.064,.074),
        (1.749,0,-.014,.027,.042)],'skin','Head',18)
    body('Cloth lower face cover',[(1.493,0,.030,.048,.054),(1.525,0,.028,.065,.071),
        (1.566,0,.013,.077,.087),(1.578,0,.012,.076,.087)],'mask','Head',18)
    shell_tone='coyote' if role=='AntiTank' else 'sage' if role=='Sniper' else 'shell'
    body('Fitted high-cut helmet',[(1.630,0,-.011,.092,.105),(1.650,0,-.015,.100,.115),
        (1.708,0,-.019,.100,.113),(1.754,0,-.019,.075,.092),(1.777,0,-.018,.037,.053)],
        shell_tone,'Head',18)
    box('Eye protection bridge',(0,.098,1.605),(.043,.024,.025),'mask','Head',True)
    for x in [-.046,.046]:
        lens=box('Protective lens',(x,.087,1.605),(.083,.028,.047),'glass','Head',True)
        lens.rotation_euler.z=.27 if x<0 else -.27
    for x in [-.089,.089]:
        box('Helmet rail',(x,-.024,1.662),(.026,.108,.023),'metal','Head')
        box('Earcup',(x,-.022,1.604),(.031,.052,.061),'mask','Head',True)
        tube('Helmet retention strap',(x,-.030,1.620),(x*.68,.047,1.532),.006,'straps','Head')
    if role=='Sniper':
        body('Camouflage helmet cover',[(1.635,0,-.012,.097,.109),(1.709,0,-.019,.105,.117),
            (1.755,0,-.019,.080,.097),(1.780,0,-.018,.040,.056)],'cloth','Head',18)
    else:
        box('Helmet front mount',(0,.088,1.686),(.054,.032,.045),'armor','Head')
    tube('Comms microphone',(-.094,.003,1.586),(-.045,.098,1.56),.006,'metal','Head')
    box('Microphone capsule',(-.042,.102,1.56),(.024,.016,.019),'mask','Head')
    for side,x in [('L',-.105),('R',.105)]:
        body('Trouser thigh',[(.47,x,.005,.071,.082),(.57,x,0,.084,.096),(.78,x,-.012,.096,.115),(.89,x,-.01,.085,.09)],'cloth',f'Thigh_{side}')
        box('Cargo pocket',(x+(-.07 if x<0 else .07),.005,.69),(.045,.13,.17),'cloth',f'Thigh_{side}')
        box('Kneepad',(x,.097,.49),(.101,.052,.116),armor_tone,f'Shin_{side}',True)
        body('Trouser shin',[(.13,x,-.01,.055,.064),(.25,x,-.015,.066,.077),(.39,x,0,.071,.084),(.49,x,0,.065,.074)],'cloth',f'Shin_{side}')
        body('Contoured combat boot',[(.033,x,.036,.062,.116),(.070,x,.037,.067,.122),(.113,x,.025,.061,.103),(.166,x,-.015,.055,.069),(.211,x,-.023,.049,.062)],'boots',f'Foot_{side}')
        body('Boot sole',[(.013,x,.036,.068,.124),(.034,x,.036,.068,.124)],'metal',f'Foot_{side}')
        for z in [.145,.17,.195]:box('Boot lace',(x,.052,z),(.063,.009,.007),'straps',f'Foot_{side}')
        body('Sleeve',[(1.13,x*2.15,.07,.056,.064),(1.25,x*2.2,.02,.075,.08),(1.39,x*2.0,0,.079,.083)],'cloth',f'Arm_{side}')
        tube('Rolled cuff',(x*2.15,.065,1.13),(x*2.15,.10,1.155),.063,'armor',f'Forearm_{side}')
        tube('Bent forearm',(x*2.15,.10,1.15),(x*.8,.32,1.255),.051,'cloth',f'Forearm_{side}')
        box('Glove',(x*.8,.34,1.26),(.088,.11,.085),'straps',f'Forearm_{side}',True)
        for f in range(3):box('Glove finger',(x*.8+(f-1)*.024,.394,1.245),(.018,.03,.032),'straps',f'Forearm_{side}')
    parts.append(tailor(rig,mats,role))
    parts.append(new_kit(rig,mats,role))
    parts.append(new_weapon(rig,mats,role))
    bpy.ops.object.select_all(action='DESELECT')
    for p in parts:p.select_set(True)
    bpy.context.view_layer.objects.active=parts[0];bpy.ops.object.join();mesh=bpy.context.object
    mesh.name='SoldierMesh_'+role;counts[role]=len(mesh.data.polygons)
    pack_atlas(mesh)
    for pb in rig.pose.bones:
        pb.rotation_mode='XYZ'
    actions=[]
    clips={'Idle':42,'Walk':32,'Run':22,'Dismount':30,'Aim':36,'Fire':9,
           'Crouch':30,'CombatCrouch':30,'LowReady':30,'Shoulder':30,'Reload':36,
           'Death':42,'ProneDeath':25,'GoProne':29,'Prone':58,'Freefall':32,'Parachute':34,'Land':21,'Sit':30,'StandUp':24,
           'Board':34,'SeatDown':23,'ClimbIn':28,'StepOut':26,'BraceLand':20,'FastRope':32,'TurnLeft':20,'TurnRight':20,'CrewAim':36,'CrewLoad':36}
    for clip,frames in clips.items():
        act=bpy.data.actions.new(role+'_'+clip)
        act.use_fake_user=True
        rig.animation_data_create()
        rig.animation_data.action=act
        for frame in sorted(set(range(1,frames+2,2 if clip in ("Death","ProneDeath","GoProne","Prone","Fire","Run","Walk","Dismount","Board","StandUp","SeatDown","ClimbIn","StepOut","BraceLand","FastRope","Land","Reload","CrewAim","CrewLoad") else 3)) | {frames+1}):
            key_pose(rig,clip,(frame-1)/frames,role)
            for pb in rig.pose.bones:
                if pb.bone.use_deform and not pb.name.startswith('RigTrim_'):
                    pb.keyframe_insert('rotation_euler',frame=frame)
                    pb.keyframe_insert('location',frame=frame)
        actions.append(act)
    rig.animation_data.action=None
    for act in actions:
        track=rig.animation_data.nla_tracks.new();track.name=act.name.split('_',1)[1]
        strip=track.strips.new(track.name,1,act);strip.name=track.name
        track.mute=False
    bpy.ops.object.select_all(action='DESELECT');rig.select_set(True);mesh.select_set(True)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT,role+'.fbx'),use_selection=True,object_types={'ARMATURE','MESH'},
        add_leaf_bones=False,use_armature_deform_only=False,axis_forward='-Z',axis_up='Y',bake_anim=True,bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False,bake_anim_force_startend_keying=True)
    for track in rig.animation_data.nla_tracks:track.mute=track.name!='Idle'
    rig.location.x=(idx-2)*1.1;rigs.append(rig)
    for child in list(rig.children):child.select_set(False)
    rig.select_set(False)
def build_launcher(name, length, bore, grip, paint):
    # Muzzle is the origin. Mesh extends toward Blender -Y, the rear.
    holder=bpy.data.objects.new(name+' authoring',None)
    bpy.context.collection.objects.link(holder)
    pieces=[]
    def pipe(a,b,radius,material):
        pieces.append(cylinder(holder,name,(0,a,0),(0,b,0),radius,material,segments=18))
    def block(pos,size,material):
        pieces.append(shape(holder,name,pos,size,material,'Spine'))
    pipe(-length,-.012,bore,paint)
    pipe(-.073,-.008,bore*1.19,'metal')
    pipe(-length,-length+.09,bore*1.24,'boots')
    pipe(-.008,0,bore*.83,'boots')
    for rear in (-length*.72,-length*.59,-length*.37):
        pipe(rear,rear+.025,bore*1.12,'straps')
    block((0,-grip,-.087),(.042,.065,.13),'boots')
    block((0,-grip+.075,-.055),(.041,.08,.025),'metal')
    block((-.044,-grip-.075,.075),(.067,.175,.038),'metal')
    block((-.065,-grip+.018,.075),(.024,.027,.026),'glass')
    if name in {'RPG','LightRPG'}:
        pipe(-length,-length+.046,bore*1.45,'metal')
        block((0,-.25,-.055),(.047,.11,.037),'rubber')
    else:
        block((.038,-length*.57,-.05),(.072,.21,.08),'armor')
    if name=='LightRPG':
        block((0,-length*.53,-.043),(.073,.29,.064),'armor')
        block((-.051,-grip+.039,.086),(.055,.105,.065),'shell')
    elif name=='MANPADS':
        block((.060,-length*.46,-.028),(.095,.178,.10),'shell')
        pipe(-.185,-.124,bore*1.17,'metal')
    elif name=='AT145':
        block((-.045,-length*.56,.064),(.075,.24,.079),'armor')
        block((-.082,-length*.42,.072),(.043,.079,.060),'shell')
    else:
        pipe(-length+.06,-length+.111,bore*1.22,'metal')
        block((0,-grip-.13,-.055),(.057,.12,.064),'graphite')
    pieces.append(launcher_detail(holder,mats,name,length,bore,grip))
    bpy.ops.object.select_all(action='DESELECT')
    for part in pieces:
        part.modifiers.clear()
        part.vertex_groups.clear()
        part.parent=None
        part.select_set(True)
    bpy.context.view_layer.objects.active=pieces[0]
    bpy.ops.object.join()
    mesh=bpy.context.object
    mesh.name='NOInfantryLauncher_'+name
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    pack_atlas(mesh)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT,'Launcher_'+name+'.fbx'),
        use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_anim=False)
    # Include the modular launcher models in the editable studio file.
    mesh.location=((len(launchers)-2)*.96,1.8,.51)
    for offset in (-.27,-.59):
        bpy.ops.mesh.primitive_cube_add(size=1,location=(mesh.location.x,mesh.location.y+offset,.225))
        support=bpy.context.object
        support.name='Studio launcher stand'
        support.scale=(.15,.14,.45)
        support.data.materials.append(mats['armor'])
    launchers.append(mesh)
    bpy.data.objects.remove(holder,do_unlink=True)

launchers=[]
build_launcher('RPG',1.02,.037,.52,'armor')
build_launcher('LightRPG',.79,.036,.44,'cloth')
build_launcher('MANPADS',1.31,.053,.61,'armor')
build_launcher('AT145',1.19,.064,.59,'straps')

with open(os.path.join(OUT,'mesh_counts.json'),'w') as f:json.dump(counts,f,indent=2)
# A real studio render of generated assets, not a gameplay screenshot.
bpy.ops.mesh.primitive_plane_add(size=200);floor=bpy.context.object;floor.name='PreviewFloor'
mat=bpy.data.materials.new('Studio');mat.diffuse_color=(.055,.07,.075,1);floor.data.materials.append(mat)
for loc,power,size in [((0,4,7),1800,7),((-5,0,4),1000,5),((3,-4,5),1700,4)]:
    bpy.ops.object.light_add(type='AREA',location=loc);l=bpy.context.object;l.data.energy=power;l.data.shape='DISK';l.data.size=size
    l.rotation_euler=(Vector((0,0,1))-l.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(6,10,4.5));cam=bpy.context.object;cam.rotation_euler=(Vector((0,.15,1))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type='ORTHO';cam.data.ortho_scale=7.0
scene=bpy.context.scene;scene.camera=cam;scene.render.engine='CYCLES';scene.cycles.samples=20
scene.render.resolution_x=1400;scene.render.resolution_y=788;scene.render.resolution_percentage=100
scene.world.color=(.2,.2,.2);scene.render.filepath=os.path.join(OUT,'soldier-loadouts.png')
scene.frame_set(1);bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT,'InfantrySoldiers.blend'));
if os.environ.get('NOINFANTRY_STUDIO')=='1':
    bpy.ops.render.render(write_still=True)
print('SOLDIER ASSETS COMPLETE',counts)

