using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneRackRelease
    {
        private sealed class Release
        {
            internal Aircraft Carrier;
            internal Player LaunchPilot;
            internal DroneAssignment Scout;
            internal WeaponStation Station;
            internal ReconDroneRack Rack;
            internal BayDoor[] Doors;
            internal float Deadline,NextRound;
            internal bool Detached,RolledOut,Front,Belly;
            internal int Remaining;
            internal float RollDistance;
            internal Transform LoadedVisual;
            internal Vector3 LoadedVisualPosition;
            internal GlobalPosition PalletAt;
            internal float DetachedAt,PalletHeading;
            internal Quaternion PalletTip;
            internal DronePallet PalletModel;
            internal Vector3 PalletVelocity;
            internal Transform Visual;
        }

        private static readonly List<Release> pending=new List<Release>();
        private static readonly Collider[] bellyHits=new Collider[24];

        internal static (int total,int friendly) Reserved(FactionHQ faction)
        {
            int total=0,friendly=0;
            foreach(var release in pending)
            {
                if(release.Carrier==null||release.Carrier.disabled||
                    release.Rack==null||release.Rack.Style!=DroneReleaseStyle.Pallet)continue;
                int count=release.Remaining;
                total+=count;
                if(release.Carrier.HQ.Value==faction)friendly+=count;
            }
            return (total,friendly);
        }

        internal static bool UsesFrontBay(ReconDroneRack rack)
        {
            if(rack==null||rack.Style!=DroneReleaseStyle.Pallet)return false;
            var point=rack.Anchor?.transform;
            return point!=null&&(point.name=="cargoBayMount_F"||point.name=="cargoBayFrontMount");
        }

        private static bool ClearRearBay(Aircraft carrier,ReconDroneRack rack,bool allowQueuedRear)
        {
            if(FieldCabin.HasLoad(carrier)||FieldCabin.RampBusy(carrier)||Transport.SeatsUsed(carrier)>0)return false;
            Loadout loadout=carrier.loadout;
            if(loadout==null)return true;
            var sets=carrier.weaponManager.hardpointSets;
            for(int i=0;i<Mathf.Min(sets.Length,loadout.WeaponSlots().Count);i++)
            {
                var set=sets[i];
                var mount=loadout.WeaponSlots()[i];
                if(!CargoBayOccupancy.Native(set,mount)||CargoBayOccupancy.Bay(set)==CargoBayOccupancy.Bays.Front)continue;
                // A rear pallet that has completely left the carrier no longer occupies the aisle.
                if(mount==ReconDroneRack.PalletMount&&carrier.weaponStations.SelectMany(s=>s.Weapons)
                    .OfType<ReconDroneRack>().Any(w=>w!=rack&&set.hardpoints.Contains(w.Anchor)&&
                        (w.ammo==0||allowQueuedRear&&pending.Any(p=>p.Rack==w))))continue;
                return false;
            }
            return true;
        }

        internal static string QueuePallets(Aircraft carrier,WeaponStation station,ReconDroneRack[] racks,Player launchPilot)
        {
            int accepted=0;
            string reason=null;
            foreach(var rack in racks.OrderBy(UsesFrontBay))
            {
                var failure=TryQueue(carrier,station,rack,launchPilot,accepted*.23f);
                if(failure==null)accepted++;else if(reason==null)reason=failure;
            }
            if(accepted==0)return reason??"No loaded drone pallets.";
            return accepted==1
                ?"Opening the doors for one drone pallet."+(reason==null?"":" "+reason)
                :"Opening the doors for "+accepted+" drone pallets."+(reason==null?"":" "+reason);
        }

        internal static bool QueueScout(Aircraft carrier,WeaponStation station,ReconDroneRack rack,DroneAssignment scout)
        {
            if(pending.Any(p=>p.Carrier==carrier))return false;
            return TryQueue(carrier,station,rack,null,0,scout)==null;
        }

        internal static string QueueBay(Aircraft carrier,WeaponStation station,ReconDroneRack rack,Player launchPilot)
        {
            if(pending.Any(p=>p.Carrier==carrier&&p.Rack.Style==DroneReleaseStyle.Bay))
                return "A bay drone release is already in progress.";
            return TryQueue(carrier,station,rack,launchPilot,0)??"Opening the bay to release the drone.";
        }

        private static string TryQueue(Aircraft carrier,WeaponStation station,ReconDroneRack rack,Player launchPilot,float delay,DroneAssignment scout=null)
        {
            if(pending.Any(x=>x.Rack==rack))return "That pallet is already scheduled.";
            bool pallet=rack.Style==DroneReleaseStyle.Pallet;
            bool belly=pallet&&carrier.definition.jsonKey=="Darkreach";
            bool front=!belly&&UsesFrontBay(rack);
            if(front&&!ClearRearBay(carrier,rack,true))
                return "Clear the rear bay and unload passengers before releasing the front drone pallet.";
            if(pallet&&carrier.HQ.Value is FactionHQ faction&&
                !ReconDrones.HasCapacity(faction,DronePallet.Capacity))
                return "Wait for enough active drones to finish before releasing the pallet.";
            var doors=(front?Dismount.RampDoors(carrier):rack.Anchor?.bayDoors)?.Where(d=>d!=null).Distinct().ToArray();
            if(doors==null||doors.Length==0)return "No usable doors for this drone store.";
            if(pallet&&!belly&&!Dismount.TryAnchors(carrier,out _,out _))
                return "The cargo ramp exit is unavailable.";
            var visual=pallet?rack.GetComponent<DroneRackDisplay>()?.Inserts?.FirstOrDefault():null;
            pending.Add(new Release{Carrier=carrier,LaunchPilot=launchPilot,Scout=scout,Station=station,Rack=rack,Doors=doors,Deadline=Time.time+24f,
                NextRound=Time.time+delay,Remaining=pallet?DronePallet.Capacity:1,Front=front,Belly=belly,
                LoadedVisual=visual,LoadedVisualPosition=visual!=null?visual.localPosition:Vector3.zero});
            return null;
        }

        internal static void Tick()
        {
            if(pending.Count==0)return;
            if(!MissionManager.IsRunning)
            {
                for(int i=pending.Count-1;i>=0;i--)Finish(i,pending[i]);
                return;
            }
            float now=Time.time;
            for(int i=pending.Count-1;i>=0;i--)
            {
                var p=pending[i];
                var carrier=p.Carrier;
                var rack=p.Rack;
                if(carrier==null||carrier.disabled||rack==null||!p.Detached&&(!rack.IsAttached()||rack.ammo<=0)||
                    carrier.HQ.Value is not FactionHQ hq||now>=p.Deadline||
                    p.Scout!=null&&(!AIReconStore.Autonomous(carrier)||p.Scout.HQ!=hq||
                        !DroneDispatch.StillNeeded(p.Scout,carrier.GlobalPosition())))
                {
                    Finish(i,p);
                    continue;
                }

                bool pallet=rack.Style==DroneReleaseStyle.Pallet;
                if(p.Detached)MovePallet(p,Time.deltaTime);
                else
                {
                    if(p.Front&&!ClearRearBay(carrier,rack,true))
                    {
                        if(MenuFlightSafety.Local(carrier))TransportUI.Notice("Front drone pallet retained. The rear exit is blocked.");
                        Finish(i,p);
                        continue;
                    }
                    Transport.HoldDeploymentDoors(p.Doors);
                    if(p.Front&&!ClearRearBay(carrier,rack,false))continue;
                }
                if(now<p.NextRound||!p.Detached&&p.Doors.Any(d=>d==null||(d is CargoRamp ramp?!ramp.IsOpen():F.Get<float>(d,"openAmount")<.78f)))continue;
                if(!Exit(p,out var at)||!p.Detached&&carrier.IsLanded())
                {
                    if(MenuFlightSafety.Local(carrier))
                        TransportUI.Notice("Drone store retained. Its release path is obstructed or the aircraft has landed.");
                    Finish(i,p);
                    continue;
                }
                if(pallet&&!p.Detached)
                {
                    if(ReconDrones.Clearance(at)<45f||carrier.transform.up.y<.6f)
                    {
                        if(MenuFlightSafety.Local(carrier))TransportUI.Notice("Climb and level out before dropping the drone pallet.");
                        Finish(i,p);
                        continue;
                    }
                    if(!p.Belly&&!p.RolledOut&&!RollToRamp(p))continue;
                    DropPallet(p,at);
                    continue;
                }

                int slot=pallet?DronePallet.Capacity-p.Remaining:0;
                float? heading=pallet?p.PalletHeading+DronePallet.Outlet(slot).x*21f:(float?)null;
                if(!ReconDrones.Launch(carrier,at,hq,out var reason,rack.Style,p.Detached?p.PalletVelocity:(Vector3?)null,heading,p.LaunchPilot,reservedRound:p.Detached,assignment:p.Scout))
                {
                    if(reason.StartsWith("Wait for")){p.NextRound=now+.06f;continue;}
                    if(MenuFlightSafety.Local(carrier))TransportUI.Notice(reason);
                    Finish(i,p);
                    continue;
                }
                p.PalletModel?.Drop(slot);
                p.Remaining--;
                if(!pallet)rack.Consume(carrier,p.Station);
                if(p.Remaining==0)Finish(i,p);
                else p.NextRound=now+DronePallet.DropInterval;
            }
        }

        private static bool Exit(Release release,out Vector3 at)
        {
            var carrier=release.Carrier;
            if(release.Rack.Style==DroneReleaseStyle.Pallet)
            {
                if(release.Detached)
                {
                    int slot=DronePallet.Capacity-release.Remaining;
                    var orientation=Quaternion.Euler(0,release.PalletHeading,0)*release.PalletTip;
                    at=release.PalletAt.ToLocalPosition()+orientation*DronePallet.Outlet(slot);
                    return true;
                }
                if(release.Belly)return BellyExit(release,out at);
                if(!Dismount.TryAnchors(carrier,out _,out at))return false;
                at-=carrier.transform.forward*3.2f+carrier.transform.up*1.25f;
                return true;
            }
            var position=carrier.transform.InverseTransformPoint(release.Rack.transform.position);
            float bottom=release.Doors.Min(d=>carrier.transform.InverseTransformPoint(d.transform.position).y);
            position.y=Mathf.Clamp(bottom-.78f,position.y-3.3f,position.y-1f);
            at=carrier.transform.TransformPoint(position);
            return true;
        }

        private static bool BellyExit(Release release,out Vector3 at)
        {
            var airframe=release.Carrier.transform;
            var outlet=airframe.InverseTransformPoint(release.Rack.transform.position);
            float bottom=release.Doors.Min(door=>airframe.InverseTransformPoint(door.transform.position).y);
            outlet.y=Mathf.Min(outlet.y-1.1f,bottom-1f);
            int mask=WalkSurface.Mask|PhysicsLayers.CockpitMask|PhysicsLayers.CockpitAndExternalMask;
            var extent=new Vector3(1.12f,.9f,1.22f);
            for(int i=0;i<6;i++)
            {
                at=airframe.TransformPoint(outlet-Vector3.up*(i*.42f));
                if(Physics.OverlapBoxNonAlloc(at,extent,bellyHits,airframe.rotation,mask,QueryTriggerInteraction.Ignore)==0)
                    return true;
            }
            at=airframe.TransformPoint(outlet);
            return false;
        }

        private static bool RollToRamp(Release release)
        {
            var carrier=release.Carrier;
            if(!Dismount.TryAnchors(carrier,out var entry,out var exit))return false;
            if(release.LoadedVisual==null)
            {
                release.RolledOut=true;
                return true;
            }
            var model=release.LoadedVisual;
            Vector3 start=model.parent.TransformPoint(release.LoadedVisualPosition);
            entry+=carrier.transform.up*.25f;
            exit+=carrier.transform.up*.25f;
            float deck=Vector3.Distance(start,entry);
            float ramp=Vector3.Distance(entry,exit);
            release.RollDistance+=Time.deltaTime*8f;
            release.RolledOut=release.RollDistance>=deck+ramp;
            model.position=release.RollDistance<deck?
                Vector3.Lerp(start,entry,release.RollDistance/Mathf.Max(.01f,deck)):
                Vector3.Lerp(entry,exit,(release.RollDistance-deck)/Mathf.Max(.01f,ramp));
            return release.RolledOut;
        }

        private static void Finish(int index,Release release)
        {
            if(release.LoadedVisual!=null)release.LoadedVisual.localPosition=release.LoadedVisualPosition;
            if(release.Visual!=null)UnityEngine.Object.Destroy(release.Visual.gameObject,2f);
            if(release.Scout!=null&&release.Scout.Flight==null)release.Scout.Release();
            pending.RemoveAt(index);
        }

        private static void MovePallet(Release release,float dt)
        {
            float elapsed=Time.time-release.DetachedAt;
            float canopy=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.10f,.88f,elapsed));
            var fall=release.PalletVelocity+Vector3.down*(9.81f*dt);
            release.PalletVelocity=Vector3.Lerp(fall,Vector3.down*6f,Mathf.Min(1,canopy*1.75f*dt));
            release.PalletAt+=release.PalletVelocity*dt;
            float tip=Mathf.SmoothStep(0,DronePallet.TipDegrees,Mathf.InverseLerp(.10f,DronePallet.TipSeconds,elapsed));
            release.PalletTip=Quaternion.Euler(-tip,0,0);
            if(release.Visual==null)return;
            release.Visual.position=release.PalletAt.ToLocalPosition();
            release.PalletModel.Frame.localRotation=release.PalletTip;
        }

        private static void DropPallet(Release release,Vector3 at)
        {
            var owner=release.Carrier;
            release.Detached=true;
            release.DetachedAt=Time.time;
            release.NextRound=Time.time+DronePallet.TipSeconds;
            release.Rack.Consume(owner,release.Station);
            release.PalletAt=at.ToGlobalPosition();
            release.PalletHeading=owner.transform.eulerAngles.y;
            release.PalletVelocity=owner.rb.GetPointVelocity(at)-owner.transform.up*3f;
            if(!release.Belly)release.PalletVelocity-=owner.transform.forward*4f;
            release.PalletTip=Quaternion.identity;
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            var crate=new GameObject("Released recon pallet").transform;
            crate.SetParent(Datum.origin,false);
            crate.SetPositionAndRotation(at,Quaternion.Euler(0,release.PalletHeading,0));
            release.PalletModel=new DronePallet(crate);
            ModelAssets.MeshObject("Pallet canopy and lines",crate,Vector3.zero,ModelAssets.Get("large pallet canopy",mesh=>{
                mesh.Ellipsoid(Vector3.up*3.15f,new Vector3(1.63f,.41f,1.15f),6,24,9);
                foreach(float side in new[]{-1f,1f})
                {
                    mesh.Beam(new Vector3(side*.98f,1.18f,0),new Vector3(side*1.36f,3.05f,-.55f),.016f,2);
                    mesh.Beam(new Vector3(side*.98f,1.18f,0),new Vector3(side*1.36f,3.05f,.55f),.016f,2);
                }
            }));
            release.Visual=crate;
        }
    }
}
