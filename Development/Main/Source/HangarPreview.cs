using System;
using System.Collections.Generic;
using UnityEngine;
using NuclearOption.Networking;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        // Use the aircraft selector's camera and apron. The stand has no Unit,
        // driver, inventory or collider and does not enter the mission roster.
        sealed class Apron : IDisposable
        {
            readonly AircraftSelectionMenu menu;
            CameraSelectionState camera;
            Transform previous,stand,model,view,ride;
            int last=-1;
            float elevation,span;
            float yaw;
            bool failed;
            public bool Visible=>model&&view&&!failed;
            public Apron(AircraftSelectionMenu owner){menu=owner;}
            public void Rotate(float amount){yaw=Mathf.Repeat(yaw+amount+180,360)-180;}
            // The plane and some of its pylons are drawn by the game outside
            // the Aircraft hierarchy. Use a separate stretch of the same apron
            // and face away from the aircraft. No native renderer is disabled.
            static bool StandAt(Transform pad,out Vector3 position,out Quaternion facing)
            {
                position=pad.position;facing=pad.rotation;
                for(int i=0;i<15;i++)
                {
                    float angle=i==0?0:((i+1)/2)*22.5f*((i%2)==0?1:-1);
                    var back=Vector3.ProjectOnPlane(Quaternion.Euler(0,angle,0)*pad.forward,Vector3.up).normalized;
                    var probe=pad.position-back*38f;
                    if(!Physics.Linecast(probe+Vector3.up*3f,probe-Vector3.up*3f,out var floor,PhysicsLayers.StaticsMask)
                        ||floor.normal.y<.986f||Mathf.Abs(floor.point.y-pad.position.y)>.75f)continue;
                    if(Physics.Linecast(floor.point+Vector3.up*1.6f,floor.point+back*14+Vector3.up*1.6f,
                        PhysicsLayers.StaticsMask))continue;
                    position=floor.point;
                    facing=Quaternion.LookRotation(Vector3.ProjectOnPlane(back,floor.normal),floor.normal);
                    return true;
                }
                return false;
            }
            bool Start(CameraStateManager manager)
            {
                var current=manager.selectionState;
                var aircraft=F.Get<Aircraft>(menu,"previewAircraft");
                var pad=F.Get<GameObject>(menu,"groundSupportEquipment");
                if(current==null||manager.currentState!=current||!pad||!aircraft||!manager.mainCamera)return false;
                if(!StandAt(pad.transform,out var at,out var rotation)){failed=true;return false;}
                var shape=new GameObject("VCS selection stand");
                stand=shape.transform;stand.SetPositionAndRotation(at,rotation);
                stand.SetParent(pad.transform,true);
                var t=new GameObject("Selection eye");view=t.transform;view.SetParent(stand,false);
                camera=current;previous=F.Get<Transform>(current,"overrideView");
                current.SetOverrideView(view);
                return true;
            }
            public void Update(Item item,Player p)
            {
                if(failed)return;
                try
                {
                    var mgr=CameraStateManager.i;
                    if(!mgr||!mgr.mainCamera)return;
                    if(!stand&&!Start(mgr))return;
                    int key=item.Team<<12|item.Seat<<5|item.Carrier<<1|(item.Solo?1:0);
                    if(item.Air&&item.Type)key^=item.Type.GetInstanceID();
                    if(key!=last)
                    {
                        Rebuild(item,p);
                        last=key;
                    }
                    var c=mgr.mainCamera;
                    float dist=span/Mathf.Max(.12f,2f*Mathf.Tan(c.fieldOfView*Mathf.Deg2Rad*.5f));
                    if(model)model.localRotation=Quaternion.Euler(0,-yaw,0);
                    if(ride)ride.localRotation=Quaternion.Euler(0,55-yaw,0);
                    var aim=new Vector3(0,elevation,0);
                    float dip=item.Armor?.242f:item.Mounted?.097f:.175f;
                    view.localPosition=aim+new Vector3(0,dip,1)*dist;
                    view.localRotation=Quaternion.LookRotation(aim-view.localPosition,Vector3.up);
                }
                catch(Exception e)
                {
                    Dispose();failed=true;
                    Plugin.Log.LogWarning("Infantry apron unavailable: "+e.Message);
                }
            }
            void Rebuild(Item item,Player p)
            {
                if(model){model.gameObject.SetActive(false);Object.Destroy(model.gameObject);}
                if(ride){ride.gameObject.SetActive(false);Object.Destroy(ride.gameObject);ride=null;}
                model=new GameObject("VCS display models").transform;model.SetParent(stand,false);
                bool transport=item.Mounted;
                if(item.Armor||transport)
                {
                    var chassis=Chassis(item.Hull);
                    if(chassis&&chassis.unitPrefab)
                    {
                        var hull=ShowHull(chassis.unitPrefab,transport?stand:model,out var size);
                        if(transport)ride=hull;
                        hull.localRotation=Quaternion.Euler(0,item.Armor?38:55,0);
                        hull.localPosition+=item.Armor?Vector3.zero:new Vector3(.38f,0,-.58f*size.z-2.68f);
                        if(item.Armor)
                        {
                            span=Mathf.Max(10.2f,size.z*1.49f);
                            elevation=Mathf.Max(.08f,size.y*.39f-span*.075f);
                            return;
                        }
                    }
                }
                if(item.Index<0)return;
                var spec=Catalog.Specs[item.Index];
                var look=FactionUniform.Parse(p.HQ.faction?.factionName);
                bool special=FactionUniform.Special(spec);
                int seat=item.Solo?0:item.Seat;
                int count=Mathf.Min(spec.Members.Length,transport?2:3);
                for(int i=0;i<count;i++)
                {
                    int j=(seat+i)%spec.Members.Length;
                    var actor=SoldierAppearance.SquadVisual(spec,spec.Members[j],model,look,special);
                    if(!actor)continue;
                    foreach(var collider in actor.GetComponentsInChildren<Collider>(true))collider.enabled=false;
                    var pose=actor.GetComponentInChildren<Animation>();
                    if(pose&&pose["Idle"]!=null)
                    {
                        pose.Play("Idle");pose["Idle"].normalizedTime=.13f+.27f*i;pose.Sample();
                    }
                    var rig=actor.transform;
                    float side=i==1?1:-1;
                    rig.localPosition=i==0?new Vector3(transport?-.38f:0,0,0):
                        new Vector3(side*(transport?.79f:1.04f),0,-1.34f-(i-1)*.39f);
                    rig.localRotation=Quaternion.Euler(0,i==0?23:-side*20,0);
                }
                elevation=.46f;
                span=item.Solo?3.68f:3.98f;
                if(transport){span=4.83f;elevation=.852f;}
                if(item.Air&&item.Type&&item.Type.unitPrefab)
                {
                    // Mesh-only preview, with the squad in the foreground and
                    // the aircraft framed behind them. A modded skinned-only
                    // model may not have any exterior meshes to copy.
                    var holder=new GameObject("Airlift display").transform;
                    holder.SetParent(stand,false);
                    try
                    {
                        ShowHull(item.Type.unitPrefab,holder,out var dimensions);
                        ride=holder;
                        ride.localRotation=Quaternion.Euler(0,55-yaw,0);
                        ride.localPosition=new Vector3(0,0,-Mathf.Max(6,dimensions.magnitude*.52f+2));
                        span=Mathf.Clamp(Mathf.Max(dimensions.x,dimensions.z)*.62f,7,22);
                        elevation=Mathf.Min(dimensions.y*.42f,span*.22f);
                    }
                    catch(InvalidOperationException){Object.Destroy(holder.gameObject);}
                }
                if(item.Position)
                {
                    var field=FieldVariants.Get(item.GunType);
                    if(!field||!field.unitPrefab)return;
                    var mount=ShowHull(field.unitPrefab,model,out var dimensions);
                    mount.localRotation=Quaternion.Euler(0,39,0);
                    mount.localPosition+=new Vector3(1.38f,0,1.54f);
                    span=Mathf.Max(6.6f,dimensions.z*1.1f);elevation=.77f;
                }
            }
            // Copy only the intact exterior's mesh references. Instantiating
            // a dormant combat prefab can run vehicle Awake and network code.
            static Transform ShowHull(GameObject prefab,Transform parent,out Vector3 size)
            {
                var copy=new GameObject("Static vehicle display").transform;copy.SetParent(parent,false);
                var pieces=new Dictionary<Transform,Transform>{{prefab.transform,copy}};
                Transform Part(Transform source)
                {
                    if(pieces.TryGetValue(source,out var found))return found;
                    var segment=new GameObject(source.name).transform;
                    segment.SetParent(Part(source.parent),false);
                    segment.localPosition=source.localPosition;segment.localRotation=source.localRotation;
                    segment.localScale=source.localScale;
                    return pieces[source]=segment;
                }
                var skip=new HashSet<Renderer>();
                foreach(var lod in prefab.GetComponentsInChildren<LODGroup>(true))
                {
                    var groups=lod.GetLODs();
                    for(int i=groups.Length-1;i>=0;i--)
                        foreach(var r in groups[i].renderers)if(i!=0)skip.Add(r);else skip.Remove(r);
                }
                bool valid=false;
                var bounds=new Bounds();
                foreach(var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if(!r.enabled||skip.Contains(r)||r.shadowCastingMode==ShadowCastingMode.ShadowsOnly)continue;
                    bool hidden=false;
                    for(var root=r.transform;root&&root!=prefab.transform;root=root.parent)
                    {
                        if(!root.gameObject.activeSelf||root.name.IndexOf("destroyed",StringComparison.OrdinalIgnoreCase)>=0)
                        {hidden=true;break;}
                    }
                    if(hidden)continue;
                    var filter=r.GetComponent<MeshFilter>();
                    if(!filter||!filter.sharedMesh||filter.sharedMesh.vertexCount<3)continue;
                    var part=Part(r.transform);
                    var go=part.gameObject;
                    go.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
                    var display=go.AddComponent<MeshRenderer>();display.sharedMaterials=r.sharedMaterials;
                    var box=filter.sharedMesh.bounds;var xform=copy.worldToLocalMatrix*part.localToWorldMatrix;
                    for(int i=0;i<8;i++)
                    {
                        var v=xform.MultiplyPoint3x4(box.center+Vector3.Scale(box.extents,
                            new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                        if(!valid){bounds=new Bounds(v,Vector3.zero);valid=true;}else bounds.Encapsulate(v);
                    }
                }
                if(!valid)throw new InvalidOperationException("No exterior meshes");
                copy.localPosition=Vector3.up*(-bounds.min.y+.005f);
                size=bounds.size;return copy;
            }
            public void Dispose()
            {
                if(camera!=null&&F.Get<Transform>(camera,"overrideView")==view)camera.SetOverrideView(previous);
                if(stand){stand.gameObject.SetActive(false);Object.Destroy(stand.gameObject);}
                camera=null;previous=null;stand=null;model=null;view=null;last=-1;
            }
        }
    }
}
