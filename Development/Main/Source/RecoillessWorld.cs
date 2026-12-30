using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DirectModel
    {
        // Native soldier LOD owns the portable gun. The field carriage has no
        // parent LOD, so it gets its own distant silhouette. Neither uses the
        // close-up glove, material atlas or case pool on a server or observer.
        internal static void InstallRifle(Transform mount,Turret turret,Squad squad,FieldWeapon field,float height)
        {
            if(Application.isBatchMode&&SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            MeshRenderer Mesh(string label,Transform parent,System.Action<MeshBuild> geometry)
                =>ModelAssets.MeshObject("VR-96 "+label,parent,Vector3.zero,ModelAssets.Get("VCS VR-96 "+label,geometry));
            bool fixedMount=field;
            var frame=Mesh(fixedMount?"yoke":"stand",mount,b=>Recoilless.Stand(b,fixedMount,false));
            var tube=Mesh("sleeve",mount,b=>
            {
                Recoilless.Barrel(b,false);Recoilless.SightHead(b,false);Recoilless.Rack(b,false);
            });
            var vent=Mesh("bell",tube.transform,b=>Recoilless.Vent(b,false));
            vent.transform.localPosition=Recoilless.Hinge;
            // Small shared meshes only in the near LOD. Reuse them across
            // reloads and across all observers instead of instantiating cases.
            void Payload(MeshBuild b)
            {
                b.Cylinder(Vector3.zero,Z*.19f,.043f,8,9);
                b.Cylinder(Z*.19f,Z*.34f,.041f,0,9);
                b.Frustum(Z*.34f,Z*.43f,.041f,.009f,0,9);
            }
            var round=Mesh("reserve round",tube.transform,Payload);
            var spare=Mesh("reserve round",tube.transform,Payload);
            var spent=Mesh("ejected sleeve",tube.transform,b=>b.Cylinder(Vector3.zero,Z*.19f,.043f,8,9));
            spare.transform.localPosition=Recoilless.Spare;
            Recoilless.Present(0,1,2,round.transform,spare.transform,spent.transform);
            if(field)
            {
                var far=Mesh("distant",tube.transform,b=>{
                    b.Cylinder(-Z*.328f,Z*VcsRecoilless.Length,.066f,1,7);
                    b.Frustum(-Z*.55f,-Z*.3f,.113f,.066f,2,7);
                    b.Cylinder(-Y*height,Vector3.zero,.083f,1,6);
                    b.Box(P(.35f,-.24f,-.432f),P(.25f,.095f,.46f),1);
                    b.Box(P(-.147f,.09f,-.19f),P(.095f,.095f,.26f),2);
                });
                var lod=mount.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[]{new LOD(.042f,new Renderer[]{frame,tube,vent,round,spare,spent}),new LOD(.00008f,new Renderer[]{far})});
                lod.RecalculateBounds();
            }
            else if(squad&&squad.Members[0].Model.LOD)
            {
                // Until SoldierAppearance adopts a detailed rig, and on a
                // machine using fallback art, use the same close/distant
                // cutoff as all of the other equipment on this operator.
                var group=squad.Members[0].Model.LOD;
                var levels=group.GetLODs();
                if(levels.Length>0)
                {
                    var items=levels[0].renderers;
                    int at=items.Length;
                    System.Array.Resize(ref items,at+6);
                    items[at]=frame;items[at+1]=tube;items[at+2]=vent;
                    items[at+3]=round;items[at+4]=spare;items[at+5]=spent;
                    levels[0].renderers=items;
                    group.SetLODs(levels);
                }
            }
            var rig=mount.gameObject.AddComponent<VcsRiflePresentation>();
            rig.Team=squad;rig.Field=field;
            rig.Axis=F.Get<Transform>(turret,"elevationTransform");
            rig.Tube=tube;rig.Vent=vent.transform;
            rig.Round=round.transform;rig.Spare=spare.transform;rig.Spent=spent.transform;
        }
        internal static Vector3 LoadingHand(VcsRiflePresentation rig,float phase,Vector3 handleAtRest)
            =>Recoilless.WorkHand(rig.Tube.transform,phase,handleAtRest);
        internal static void RifleMotion(VcsRiflePresentation rig,float phase,int total)
        {
            int loaded=phase>.001f&&phase<2.99f?0:Mathf.Min(1,total);
            rig.Vent.localRotation=Recoilless.Spin(Stroke(phase,0)-Stroke(phase,3));
            Recoilless.Present(phase,loaded,total-loaded,rig.Round,rig.Spare,rig.Spent);
        }
    }

    // The core samples the soldier's authored clips at 500. Seat the
    // hands on the handles after that pass, including the first visible frame.
    [DefaultExecutionOrder(560)]
    internal sealed class VcsRiflePresentation:MonoBehaviour
    {
        public Squad Team;
        public FieldWeapon Field;
        public Transform Axis,Vent,Round,Spare,Spent;
        public MeshRenderer Tube;
        Member gunner;
        SoldierAppearance actor;
        WeaponAimPose lastPose;
        float findOperator,phase=-1;
        int previousStock=-1;
        static readonly ConditionalWeakTable<FieldWeapon,VcsRiflePresentation> stations=new();
        void OnEnable()
        {
            if(Field&&!stations.TryGetValue(Field,out _))stations.Add(Field,this);
        }
        internal static Vector3 Handle(FieldWeapon mount,Vector3 grip)
        {
            if(!stations.TryGetValue(mount,out var art)||!art||art.phase<=0||!art.Tube||!art.Tube.isVisible)return grip;
            return DirectModel.LoadingHand(art,art.phase,grip);
        }
        void OnDisable()
        {
            if(Field)stations.Remove(Field);
            phase=-1;previousStock=-1;
            if(actor&&actor.visual)lastPose?.OperatorVisibility(false);
            gunner=null;lastPose=null;actor=null;
        }
        void LateUpdate()
        {
            if(!Tube||!Axis||!Vent)return;
            Tube.transform.rotation=Axis.rotation;
            if(!Tube.isVisible)return;
            Gun gun;
            if(Team)
            {
                if(Team.Members==null||Team.Members.Length==0)return;
                gunner=Team.Members[0];gun=gunner?.Weapon as Gun;
                Move(gun);
                // The authored Ibis body remains intact. Only stow its belt
                // gun while its VR-96 tripod is in the deployed state.
                if(gunner!=null&&gunner.Part&&gunner.Model?.DetailedRig==true)
                {
                    if(!actor)actor=gunner.Part.GetComponent<SoldierAppearance>();
                    var pose=actor?actor.weaponPose:null;
                    if(pose!=null)
                    {
                        lastPose=pose;pose.OperatorVisibility(true);
                        var g=VcsRecoilless.Handles;
                        for(int i=0;i<2;i++)
                        {
                            var at=transform.TransformPoint(g+Vector3.right*((i==0?-1:1)*VcsRecoilless.GripWidth));
                            if(i==1&&phase>0)at=DirectModel.LoadingHand(this,phase,at);
                            pose.SolveHand(i,at,.85f);
                        }
                        pose.gloves?.Handles(transform.rotation);
                    }
                }
            }
            else if(Field)
            {
                gun=Field.Gun;
                if(gunner!=null)
                {
                    var assigned=FieldOperators.For(gunner);
                    if(assigned==null||assigned.Returning||assigned.Slot!=0||assigned.Field!=Field)
                    {gunner=null;findOperator=0;}
                }
                if(gunner==null&&Field.AssignedCrew>0&&Time.time>=findOperator)
                {
                    findOperator=Time.time+.45f;
                    foreach(var op in FieldOperators.Operators(Field))
                        if(op.Slot==0){gunner=op.Member;break;}
                }
                Move(gun);
            }
        }
        void Move(Gun gun)
        {
            if(!gun||!Round||!Spare||!Spent)return;
            var feed=VcsDirect.For(gunner);
            // A displayed manual stroke can outlive the native reload timer.
            // Under AI control the native progress counts down to zero.
            bool direct=feed?.Kind==VcsRecoilless.FeedKind&&feed.Deployed&&
                feed.FieldId==VcsDirect.Id(Field);
            float remaining=direct?0:gun.GetReloadProgress();
            float progress=direct?(feed.Open?feed.Stage+feed.Progress/255f:0):
                remaining>0&&gun.GetAmmoLoaded()<=0?4f*Mathf.Clamp01(1-remaining):0;
            int stock=direct&&feed.Exhausted?0:Mathf.Max(0,gun.GetAmmoTotal());
            if(previousStock==stock&&phase==progress)return;
            phase=progress;previousStock=stock;
            DirectModel.RifleMotion(this,phase,stock);
        }
    }

    internal static partial class VcsRecoilless
    {
        [HarmonyPostfix,HarmonyPatch(typeof(FieldWeapon),"Slot")]
        static void OperatorSlot(FieldWeapon __instance,int __0,ref Vector3 __result)
        {
            if(!Is(__instance))return;
            // Let the normal crew navigator move both operators around the
            // turntable. A fixed world offset put the helper through the
            // reload camera whenever the gun traversed to the right.
            var body=__instance.transform;
            var traverse=__instance.Turret?DirectModel.Level(body,__instance.Turret.transform):body.rotation;
            __result=body.position+traverse*(__0==0?
                new Vector3(-.312f,0,-.644f):new Vector3(.816f,0,-.671f));
        }

        [HarmonyPostfix,HarmonyPatch(typeof(FieldWeapon),"Controls")]
        static void Contact(FieldWeapon __instance,int __0,int __1,ref Vector3 __result)
        {
            if(!Is(__instance))return;
            var axis=F.Get<Transform>(__instance.Turret,"elevationTransform");
            if(!axis)return;
            var right=__1==0?-1:1;
            var level=DirectModel.Level(__instance.transform,axis);
            __result=__0==0?axis.position+level*(Handles+Vector3.right*(right*GripWidth)):
                axis.TransformPoint(new Vector3(.558f,-.226f,-.423f+right*.083f));
            if(__0==0&&__1==1)__result=VcsRiflePresentation.Handle(__instance,__result);
        }
    }
}
