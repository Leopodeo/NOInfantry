using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Use the physical gun and operator's stand already visible to other soldiers.
    // No second controllable weapon, collider, barrel or source of ammunition.
    internal static partial class VcsVisualMotion
    {
        static Member operatorAtTube;
        static Transform mount,tube,stand,display;
        static Vector3 mountHome,standHome,worldOffset,standOffset;
        static Quaternion mountRotation,standRotation,worldRotation,standFacing;
        static float azimuth,angle,latestAim;
        static bool substitute;
        static int posedOn=-1;

        internal static bool Mortar(Member m)=>m!=null&&m.Role==Role.Mortar&&m.Owner&&
            VcsKit.Slot==2&&m.Owner.Mode==SquadMode.Ground&&m.Part&&!m.Model.Dead&&
            !FieldOperators.Detached(m)&&!CannonRules.IsGun(m.Weapon)&&
            m.Model.Tripod&&m.Model.Tripod.activeInHierarchy&&
            VcsTube.Ready(m.Owner)&&Emplacements.Deployed(m.Owner,m,m.Owner.WalkingSpeed);

        internal static void Stow()
        {
            if(mount)mount.SetLocalPositionAndRotation(mountHome,mountRotation);
            if(stand)
            {
                if(substitute){stand.gameObject.SetActive(false);Object.Destroy(stand.gameObject);}
                else stand.SetLocalPositionAndRotation(standHome,standRotation);
            }
            if(display&&display.name=="VCS / optical datum")Object.Destroy(display.gameObject);
            mount=tube=stand=display=null;operatorAtTube=null;substitute=false;posedOn=-1;
        }
        static void SetStation(Member member)
        {
            if(!Mortar(member)){if(operatorAtTube!=null)Stow();return;}
            var part=member.Part.transform;
            if(operatorAtTube!=member||!mount||mount.gameObject!=member.Model.Tripod)
            {
                Stow();operatorAtTube=member;
                mount=member.Model.Tripod.transform;
                tube=mount.Find("Mortar elevating tube");
                mountHome=mount.localPosition;mountRotation=mount.localRotation;
                worldOffset=mount.position-part.position;worldRotation=mount.rotation;
                azimuth=Vcs.Yaw;angle=68f;latestAim=-10;
            }
            // The skeleton can become available a frame after the tripod, especially
            // when coming out of a transport or changing LOD at the same time.
            if(!stand||substitute)
            {
                var actual=part.Find("Portable sight and grips");
                if(actual&&substitute)
                {
                    stand.gameObject.SetActive(false);Object.Destroy(stand.gameObject);
                    if(display&&display.name=="VCS / optical datum")Object.Destroy(display.gameObject);
                    stand=display=null;substitute=false;
                }
                if(!stand)
                {
                    stand=actual;
                    if(!stand)
                    {
                        // Lower LOD stock soldiers can omit the portable sight altogether.
                        // Use the stock folding stand mesh until the rig becomes available.
                        stand=ModelAssets.MeshObject("VCS / folding sight",part,new Vector3(-.181f,0,-.036f),
                            ModelAssets.Get("Folding sight and handles",PortableControls.Build)).transform;
                        stand.localRotation=Quaternion.Euler(0,13,0);substitute=true;
                    }
                    standHome=stand.localPosition;standRotation=stand.localRotation;
                    standOffset=worldRotation*standHome;
                    standFacing=worldRotation*standRotation;
                    display=stand.Find("Mortar display plane");
                    if(!display)
                    {
                        // 0.9.22–0.9.25 retain the smaller yoke. The marker has no renderer.
                        display=new GameObject("VCS / optical datum").transform;
                        display.SetParent(stand,false);
                        // A stand generated before the detailed soldier rig arrives
                        // has the core's mesh but no native camera marker yet.
                        bool full=substitute&&typeof(PortableControls).Assembly.GetType("NOInfantry.Squads.MortarConsoleArt")!=null;
                        var tilt=Quaternion.Euler(full?22:-13,0,0);
                        display.localPosition=full?new Vector3(0,1.224f,.486f)+tilt*Vector3.back*.061f:
                            new Vector3(0,1.128f,.449f);
                        display.localRotation=tilt*Quaternion.Euler(0,180,0);
                    }
                }
            }
            Anchor();
        }
        static void Anchor()
        {
            if(operatorAtTube?.Part==null||!mount)return;
            var at=operatorAtTube.Part.transform.position;
            mount.SetPositionAndRotation(at+worldOffset,worldRotation);
            if(stand)stand.SetPositionAndRotation(at+standOffset,standFacing);
        }
        internal static Transform Screen(Member m)
        {
            SetStation(m);
            return operatorAtTube==m?display:null;
        }
        internal static Transform Tube(Member m)
        {
            SetStation(m);
            return operatorAtTube==m?tube:null;
        }
        internal static bool VisibleStation(Member member,Renderer renderer)
        {
            if(member==null||member!=operatorAtTube||!renderer)return false;
            var part=renderer.transform;
            return mount&&part.IsChildOf(mount)||stand&&part.IsChildOf(stand);
        }
        internal static void Aim(Member member,float worldYaw,float elevationDeg)
        {
            SetStation(member);
            if(!tube||member!=operatorAtTube)return;
            azimuth=worldYaw;angle=Mathf.Clamp(elevationDeg,5f,89f);latestAim=Time.time;
            AlignTube();
        }
        static void AlignTube()
        {
            if(!tube||posedOn==Time.frameCount)return;
            posedOn=Time.frameCount;
            if(Time.time-latestAim>.2f)azimuth=Vcs.Yaw;
            var desired=Quaternion.Euler(-angle,azimuth,0);
            tube.rotation=Quaternion.RotateTowards(tube.rotation,desired,150*Time.deltaTime);
        }

        // The native bipod updates after the tube. Restore the planted pose
        // after movement and late rig presentation, before its feet are evaluated.
        [HarmonyPatch(typeof(MortarTubeView),"LateUpdate")]
        static class OperatorTube
        {
            static bool Prefix(MortarTubeView __instance)
            {
                if(!tube||__instance.transform!=tube||!Mortar(operatorAtTube))return true;
                Anchor();
                if(Crockett.Is(operatorAtTube.Owner)&&operatorAtTube.Weapon is Gun gun)
                {
                    var round=tube.Find("DC loaded round");
                    if(round&&round.gameObject.activeSelf!=(gun.GetAmmoTotal()>0))round.gameObject.SetActive(gun.GetAmmoTotal()>0);
                }
                if(Time.time-latestAim>.2f&&MortarOrders.HasMission(operatorAtTube.Owner))return true;
                AlignTube();return false;
            }
        }
    }
}
