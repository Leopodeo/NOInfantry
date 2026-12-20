import bpy, os, json
from mathutils import Vector
root=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
folder=os.path.join(root,'Assets','Soldiers')
results=[]
for role in ['Rifle','MachineGun','AntiTank','Manpads','Sniper']:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(folder,role+'.fbx'))
    rig=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
    mesh=next(o for o in bpy.context.scene.objects if o.type=='MESH')
    clips=list(bpy.data.actions)
    for name in ['Idle','Walk','Run','Dismount','Aim','Fire','Crouch','Death','Freefall','Parachute','Land','Sit','StandUp','Board','FastRope','TurnLeft','TurnRight','CombatCrouch','LowReady','Shoulder','Reload','CrewAim','CrewLoad','GoProne','Prone','ProneDeath','SeatDown','StepOut','ClimbIn','BraceLand']:
        assert any(a.name.endswith(name) for a in clips),(role,name,[a.name for a in clips])
    assert {'Grip_L','Grip_R','MuzzleVisual','Sling','ButtStock','BoreRear','ShoulderPocket','Palm_L','Palm_R','Kit'} <= set(rig.data.bones.keys()),role
    assert len(mesh.data.materials)==1,(role,'multiple materials')
    rig.animation_data_create()
    for track in rig.animation_data.nla_tracks:track.mute=True
    walk=next(a for a in clips if a.name.endswith('Walk'));rig.animation_data.action=walk
    def points(frame):
        bpy.context.scene.frame_set(frame);bpy.context.view_layer.update()
        evaluated=mesh.evaluated_get(bpy.context.evaluated_depsgraph_get());m=evaluated.to_mesh()
        p=[v.co.copy() for v in m.vertices];evaluated.to_mesh_clear();return p
    a=points(1);b=points(7);delta=max((x-y).length for x,y in zip(a,b))
    assert delta>.03,(role,'walk does not deform mesh',delta)
    results.append({'role':role,'clips':[a.name for a in clips],'bones':len(rig.data.bones),'materials':len(mesh.data.materials),'walk_max_vertex_displacement':delta})
for name in ['RPG','LightRPG','MANPADS','AT145']:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(folder,'Launcher_'+name+'.fbx'))
    weapon=next(o for o in bpy.context.scene.objects if o.type=='MESH')
    assert len(weapon.data.materials)==1 and len(weapon.data.polygons)>20,name
with open(os.path.join(folder,'fbx-validation.json'),'w') as f:json.dump(results,f,indent=2)
print('PASS: five soldier rigs, 30 clips, grip/muzzle/sling anchors, one material, four launcher meshes and measurable walking deformation')
