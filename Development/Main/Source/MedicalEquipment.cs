using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // All changes are to instances. A medic can retire one native slot and
    // adopt another in the same frame. Nothing here is keyed by squad index,
    // carried over between units, or attached to the collision/weapon rig.
    [HarmonyPatch]
    internal static class VcsMedicalEquipment
    {
        const string StockPack="Support supply pack";
        const string FittedPack="Fitted support pack";
        static readonly ConditionalWeakTable<Member,Transform> fallback=new();
        static bool Support(TeamSpec spec)=>SupportTeams.Supply(spec)||SupportTeams.Engineer(spec);

        // SupportTeams adds this after SoldierModel.Build, outside both Details
        // and the LOD group. Before a detailed rig exists the fallback must also
        // disappear on a casualty, a hidden cabin or an empty split-team slot.
        [HarmonyPostfix,HarmonyPatch(typeof(SoldierAppearance),"Bind")]
        static void RegisterPack(Squad __0,Member __1)
        {
            if(!__0||!Support(__0.Spec)||__1?.Model==null||!__1.Part)return;
            var model=__1.Model;
            var pack=__1.Part.transform.Find(StockPack);
            if(!pack||!pack.TryGetComponent<MeshRenderer>(out var renderer)||model.Details==null||
                Array.IndexOf(model.Details,pack.gameObject)>=0)return;
            Array.Resize(ref model.Details,model.Details.Length+1);
            model.Details[model.Details.Length-1]=pack.gameObject;
            if(model.Dead||!model.LOD||!model.LOD.enabled)pack.gameObject.SetActive(false);
            if(!model.LOD||model.DetailedRig)return;
            fallback.Remove(__1);
            fallback.Add(__1,pack);
            var levels=model.LOD.GetLODs();
            if(levels.Length==0)return;
            var near=levels[0].renderers;
            if(Array.IndexOf(near,renderer)>=0)return;
            Array.Resize(ref near,near.Length+1);
            near[near.Length-1]=renderer;
            levels[0].renderers=near;
            model.LOD.SetLODs(levels);
        }

        // Asset-space forward can differ from the parent (especially on a
        // seated cargo handoff). The shoulder pocket and sling are on the
        // front of the vest. Use them instead of world up or the last aim.
        static Quaternion Vest(Transform spine,Transform head,Transform pocket,Transform sling,Quaternion fallback)
        {
            if(!head||!pocket||!sling)return fallback;
            var up=head.position-spine.position;
            var front=Vector3.ProjectOnPlane(((pocket.position-spine.position)+(sling.position-spine.position))*.5f,up);
            return up.sqrMagnitude>.01f&&front.sqrMagnitude>.001f?Quaternion.LookRotation(front,up):fallback;
        }

        // Fit before Adopt gathers detailed renderers. The native LOD group,
        // handoff from a cabin, a falling body, and the first-person visibility
        // pass all see exactly the same mesh. Preserve the stock object on Part
        // for its native fallback and shut its renderer on successful adoption.
        [HarmonyPostfix,HarmonyPatch(typeof(SoldierAppearance),"SquadVisual")]
        static void FitPack(TeamSpec __0,GameObject __result)
        {
            if(!__result||!Support(__0))return;
            using var bones=SoldierRigIndex.Open(__result);
            var spine=bones["Spine"];
            if(!spine||spine.Find(FittedPack))return;
            var root=__result.transform;
            var kit=bones["Ibis role equipment"]?.GetComponent<MeshRenderer>();
            bool fitted=kit&&kit.sharedMaterial;
            var pack=fitted?VcsSupportRoll.Fit(__result,kit,FittedPack):
                ModelAssets.MeshObject(FittedPack,root,Vector3.zero,
                    ModelAssets.Get("support backpack",SupportEquipmentModels.SupplyPack)).transform;
            // Captured at the authored rest pose. Preserve the imported spine's
            // FBX scale and axes by doing this conversion once in world space.
            var frame=Vest(spine,bones["Head"],bones["ShoulderPocket"],bones["Sling"],root.rotation);
            // The native Ibis kit has its own rucksack. Only fit the small
            // external load there, following the panel's measured 6 degree skew.
            var mount=fitted?new Vector3(.021f,.20f,-.327f):new Vector3(0,.12f,-.27f);
            pack.SetPositionAndRotation(spine.position+frame*mount,
                fitted?frame*Quaternion.Euler(0,-6,0):frame);
            pack.SetParent(spine,true);
        }

        [HarmonyPostfix,HarmonyPatch(typeof(SoldierAppearance),"Adopt")]
        static void RetireFallback(SoldierAppearance __instance)
        {
            if(!__instance.squad||__instance.member==null||!Support(__instance.squad.Spec))return;
            fallback.Remove(__instance.member);
            var pack=__instance.transform.Find(StockPack);
            if(pack&&pack.TryGetComponent<MeshRenderer>(out var source)&&
               __instance.jacket&&__instance.jacket.Find(FittedPack))source.enabled=false;
        }

        // ConstructionSupplies occupies an engineer's secondary inventory
        // slot. It isn't an AT-145. Don't manufacture an extra launcher and
        // two retainers for that inventory entry, even on a fresh cargo preview.
        static Transform buildingKit;
        [HarmonyPrefix,HarmonyPatch(typeof(WeaponAimPose),MethodType.Constructor,
            new[]{typeof(GameObject),typeof(Member),typeof(SoldierRigIndex)})]
        static void BeginKit(GameObject __0,Member __1)
        {buildingKit=__1?.Secondary is ConstructionSupplies&&__0?__0.transform:null;}

        [HarmonyPrefix,HarmonyPatch(typeof(SoldierAppearance),"CreateLauncher")]
        static bool ActualLauncher(Transform __1)=>ReferenceEquals(buildingKit,null)||buildingKit!=__1;

        [HarmonyPostfix,HarmonyPatch(typeof(WeaponAimPose),MethodType.Constructor,
            new[]{typeof(GameObject),typeof(Member),typeof(SoldierRigIndex)})]
        static void FitLauncher(WeaponAimPose __instance,ref Quaternion ___torsoAxes)
        {
            buildingKit=null;
            // Native Apply/Carry still place the weapon in world space. Parent
            // both pieces to Spine so a late skin sample, off-screen pose budget,
            // rope/cabin bend or a drag can't leave them at the old chest height.
            var spine=__instance.spine;
            if(!spine||!__instance.launcher)return;
            var back=spine.rotation*___torsoAxes;
            var frame=Vest(spine,__instance.head,__instance.shoulderPocket,__instance.sling,back);
            if(Quaternion.Angle(back,frame)>30f)
            {
                ___torsoAxes=Quaternion.Inverse(spine.rotation)*frame;
                __instance.CarryLauncher();
            }
            __instance.launcher.transform.SetParent(spine,true);
            if(__instance.tubeHarness)__instance.tubeHarness.SetParent(spine,true);
        }

        // Limit the pose override to the render call for this one casualty.
        // Confirmed incapacitation is separate from ordinary low health and
        // tactical prone. Boarding, revival and transfer use native poses.
        static SoldierAppearance patient;

        [HarmonyPrefix,HarmonyPatch(typeof(SoldierAppearance),"LateUpdate")]
        static void BeginPose(SoldierAppearance __instance)
        {
            patient=null;
            var m=__instance.member;
            // While the bundle is deferred, follow the procedural upper-body
            // pivot on both lowering and recovery, without searching by name.
            if(m?.Model is {DetailedRig:false,Dead:false} rig&&fallback.TryGetValue(m,out var pack)&&
                pack&&rig.Upper&&pack.gameObject.activeSelf)
                pack.SetPositionAndRotation(rig.Upper.TransformPoint(new Vector3(0,-.17f,-.28f)),rig.Upper.rotation);
            if(!VcsMedical.Down(m)||!m.CombatProne||m.Model.Dead||!__instance.squad||
                __instance.squad.Mode!=SquadMode.Ground||!m.Part||m.Part.hitPoints<=0)return;
            patient=__instance;
            var a=__instance.animation;
            if(!a)return;
            if(__instance.spotterPose?.Active==true)__instance.spotterPose.Lower(a);
            if(__instance.binocularLookout?.Raised==true)
                __instance.binocularLookout.Apply(false,__instance.weaponPose,a);
            __instance.lastShotWasSecondary=false;
            if(__instance.recoil!=null&&__instance.recoil.enabled)a.Stop("Fire");
        }

        [HarmonyPostfix,HarmonyPatch(typeof(SoldierAppearance),"LateUpdate")]
        static void EndPose()
        {
            var a=patient;
            patient=null;
            if(ReferenceEquals(a,null))return;
            var drone=a.squad.DroneTeam;
            if(drone&&drone.Team&&!drone.SettingUp&&!drone.Gone(0)&&drone.art!=null)
                SetDownKit(a,drone.art);
        }

        // Recon equipment belongs to the squad, outside the soldier hierarchy.
        // PresentKit runs before SoldierAppearance and uses standing offsets
        // even after a porter drops. Rest that load alongside the casualty
        // until native setup, boarding, recovery or a transfer takes over.
        static void SetDownKit(SoldierAppearance a,DroneRailArt kit)
        {
            var team=a.squad;
            int index=a.member.RuntimeIndex;
            if(team.Members.Length!=6||index<0||index>=6||!kit.equipment||!kit.equipment.gameObject.activeSelf)return;
            Transform gear;
            float height,yaw=0,side=1;
            if(index==0){gear=kit.body;height=.19f;}
            else if(index==3){gear=kit.rail;height=.125f;side=-1;}
            else
            {
                bool port=index==1||index==5;
                // Two soldiers share each wing. Only one may place it.
                if(index>=4&&VcsMedical.Down(team.Members[port?1:2]))return;
                gear=port?kit.leftWing:kit.rightWing;
                height=.058f;side=port?-1:1;yaw=-side*90;
            }
            if(!gear||!gear.gameObject.activeSelf)return;
            var foot=a.transform;
            float blend=a.visual?Mathf.SmoothStep(0f,1f,a.proneBlend):1f;
            var point=foot.TransformPoint(new Vector3(side*.68f,height,yaw==0?.81f:.32f));
            gear.SetPositionAndRotation(Vector3.Lerp(gear.position,point,blend),
                Quaternion.Slerp(gear.rotation,foot.rotation*Quaternion.Euler(0,yaw,0),blend));
        }

        [HarmonyPostfix,HarmonyPatch(typeof(LauncherLoadout),"SecondaryActive")]
        static void Stow(Member __0,ref bool __result)
        {
            if(__result&&__0!=null&&patient?.member==__0)__result=false;
        }

        [HarmonyPrefix,HarmonyPatch(typeof(SoldierAppearance),"ApplyReload")]
        static void SuspendVisualReload(SoldierAppearance __instance,ref bool __0)
        {
            if(ReferenceEquals(patient,__instance))__0=false;
        }

        [HarmonyPrefix,HarmonyPatch(typeof(WeaponAimPose),"Apply")]
        static bool Carry(WeaponAimPose __instance)
        {
            if(patient?.weaponPose!=__instance||!patient.hasProneClips||
                patient.current!="GoProne"&&patient.current!="Prone")return true;
            // Both clips key Weapon, ButtStock, the two grips and the brace hand
            // on the sampled skeleton. Keep those tracks instead of twisting the
            // rifle toward a stale live turret target when the casualty rotates.
            // Carry's authored-hand branch also resets the slide and tube blend.
            __instance.Carry("GoProne");
            return false;
        }

        [HarmonyPrefix,HarmonyPatch(typeof(SpottingScopePose),"Apply")]
        static bool StowScope(SpottingScopePose __instance)=>patient?.spotterPose!=__instance;

        [HarmonyPrefix,HarmonyPatch(typeof(DroneRailArt),"Pose")]
        static bool ReleaseRail(WeaponAimPose __2)=>ReferenceEquals(patient,null)||patient.weaponPose!=__2;
    }
}
