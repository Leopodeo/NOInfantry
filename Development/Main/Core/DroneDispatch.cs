using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One entry on the host from the beginning of setup to the end of a flight.
    // Positions here are faction reports, including while a target is out of sight.
    internal sealed class DroneAssignment
    {
        internal FactionHQ HQ;
        internal uint Contact;
        internal GlobalPosition Point, Origin;
        internal bool Scout;
        internal float Started, Arrived=-1, LastFix;
        internal DroneFlight Flight;
        internal bool Active => DroneDispatch.Active.Contains(this);

        internal void Bind(DroneFlight flight)
        {
            Flight=flight;
            flight.Automatic=this;
            flight.Patrol=Point;
            flight.Loiter=false;
            if(Scout)
            {
                flight.CruiseHeight=DroneFlightProfile.MaximumHeight;
                flight.CruiseSpeed=DroneFlightProfile.MaximumCruise;
                flight.Scouting=true;
            }
            else if(!AssignStrike()) flight.Patrol=Origin;
        }

        internal bool AssignStrike()
        {
            var target=DroneStrike.ReportedTarget(HQ,Contact);
            return target!=null && target.HQ.Value!=HQ && DroneStrike.AssignSwarm(Flight,target);
        }

        internal void Release()
        {
            DroneDispatch.Active.Remove(this);
            if(Flight!=null)
            {
                Flight.Scouting=false;
                Flight.Automatic=null;
            }
        }
    }

    internal static class DroneDispatch
    {
        internal const float Range=15000f, Minimum=3000f, Orbit=3650f;
        internal static readonly List<DroneAssignment> Active=new List<DroneAssignment>();
        internal static readonly List<GroundDroneLauncher> Ground=new List<GroundDroneLauncher>();
        internal static readonly List<AIReconStore> Stores=new List<AIReconStore>();
        private static readonly HashSet<Aircraft> considered=new HashSet<Aircraft>();
        private static readonly Dictionary<(FactionHQ,uint),float> searched=new Dictionary<(FactionHQ,uint),float>();
        private static readonly Dictionary<FactionHQ,List<Contact>> contacts=new Dictionary<FactionHQ,List<Contact>>();
        private static float next;
        private static bool running;

        private struct Contact
        {
            internal uint Id;
            internal Unit Unit;
            internal GlobalPosition Point;
            internal bool Stale;
            internal float LastSeen, Priority;
            internal int Slots;
        }

        internal static float DistanceSquared(GlobalPosition a,GlobalPosition b)
        {
            float x=a.x-b.x,z=a.z-b.z;
            return x*x+z*z;
        }

        internal static bool InRange(float distanceSquared,bool scout) =>
            distanceSquared<=Range*Range && (!scout||distanceSquared>=Minimum*Minimum);

        // These are the game's economy, role and damage-tolerance ratings.
        internal static int Slots(float value,float aa,float tolerance,float yield) =>
            aa>=.7f || value>=5f || yield>0 && tolerance>yield ? 2 : 1;

        private static bool Eligible(Unit unit,FactionHQ hq)
        {
            if(unit==null||unit.disabled||unit.definition==null||unit.HQ.Value==null||unit.HQ.Value==hq||
               !(unit is GroundVehicle||unit is Building||unit is Ship)||
               unit.SavedUnit is SavedScenery{indestructible:true})return false;
            if(unit.TryGetComponent<Squad>(out var s) && (s.Mode!=SquadMode.Ground||s.AliveCount==0))return false;
            return !unit.TryGetComponent<FieldWeapon>(out var field)||FieldCabin.CarrierId(field)==0;
        }

        private static float AirDefense(UnitDefinition d)
        {
            if(d is VehicleDefinition vehicle && (vehicle.vehicleType==VehicleType.IR_SAM||
                vehicle.vehicleType==VehicleType.R_SAM))return 1f;
            return d.roleIdentity.antiAir;
        }

        private static float Payload=>DroneImpact.Native?.unitPrefab?.GetComponent<Missile>()?.GetYield()??0;
        private static int Rating(Unit unit)=>Slots(unit.definition.value,AirDefense(unit.definition),
            unit.definition.damageTolerance,Payload);

        private static List<Contact> Reports(FactionHQ hq)
        {
            if(contacts.TryGetValue(hq,out var list))return list;
            contacts[hq]=list=new List<Contact>();
            float yield=Payload;
            foreach(var pair in hq.trackingDatabase)
            {
                var report=pair.Value;
                if(report==null||!pair.Key.IsValid||!report.TryGetUnit(out var unit)||!Eligible(unit,hq))continue;
                bool stale=!report.Observed();
                if(stale && (unit is Building || Time.timeSinceLevelLoad-report.lastSpottedTime>600f))continue;
                var point=report.GetPosition();
                if(!ReconDrones.ValidPoint(point))continue;
                var d=unit.definition;
                float aa=AirDefense(d);
                list.Add(new Contact{Id=pair.Key.Id,Unit=unit,Point=point,Stale=stale,LastSeen=report.lastSpottedTime,
                    Slots=Slots(d.value,aa,d.damageTolerance,yield),
                    Priority=(aa>=.7f?5f:0f)+Mathf.Clamp(d.value,0,10)*.45f+Mathf.Min(d.damageTolerance,3f)});
            }
            return list;
        }

        private static bool Pick(FactionHQ hq,GlobalPosition origin,bool allowScout,bool allowStrike,
            out Contact chosen,uint skip=0,bool fpv=false)
        {
            chosen=default;
            float best=float.NegativeInfinity;
            // Count flights once per decision, including player orders and other vehicles.
            if(allowStrike)
            {
                strikes.Clear();
                FpvSquad.CountInbound(hq,CountStrike);
                foreach(var d in ReconDrones.For(hq))
                    if(d.StrikeTargetId!=0)CountStrike(d.StrikeTargetId);
                foreach(var job in Active)
                    if(job.HQ==hq&&!job.Scout&&job.Flight==null)CountStrike(job.Contact);
            }
            foreach(var c in Reports(hq))
            {
                if(c.Id==skip || !(c.Stale?allowScout:allowStrike))continue;
                var dist=DistanceSquared(origin,c.Point);
                if(!InRange(dist,c.Stale)||fpv&&(dist>FpvSquad.DispatchRange*FpvSquad.DispatchRange||dist<65f*65f))continue;
                int inbound=0;
                if(c.Stale)
                {
                    if(searched.TryGetValue((hq,c.Id),out var seen)&&seen>=c.LastSeen)continue;
                    foreach(var job in Active)
                        if(job.HQ==hq&&job.Scout&&(job.Contact==c.Id||DistanceSquared(job.Point,c.Point)<1400f*1400f))
                        { inbound++; break; }
                    if(inbound>0)continue;
                }
                else
                {
                    strikes.TryGetValue(c.Id,out inbound);
                    if(inbound>=c.Slots)continue;
                }
                float score=c.Priority-dist/(Range*Range)*3f-inbound*4f;
                if(c.Stale)score+=1f-(Time.timeSinceLevelLoad-c.LastSeen)/150f;
                if(score<best||score==best&&c.Id>=chosen.Id)continue;
                if(!c.Stale)
                {
                    if(!surfaces.TryGetValue(c.Id,out bool valid))
                        surfaces[c.Id]=valid=c.Unit!=null&&DroneStrike.FindContact(c.Unit)!=null;
                    if(!valid)continue;
                }
                chosen=c;
                best=score;
            }
            return chosen.Id!=0;
        }

        private static readonly Dictionary<uint,int> strikes=new Dictionary<uint,int>();
        private static readonly Dictionary<uint,bool> surfaces=new Dictionary<uint,bool>();
        private static void CountStrike(uint id)=>strikes[id]=strikes.TryGetValue(id,out var count)?count+1:1;

        internal static Unit ForFpv(FactionHQ hq,Squad launcher)
        {
            // Fixed-wing and quad teams draw from the same observed contact
            // list and reservation budget. Never allocate a stale report here.
            if(!hq||!launcher||!launcher.Server||!launcher.Vehicle||launcher.Vehicle.NetworkHQ!=hq||
               launcher.HoldFire||launcher.Fpv==null||launcher.Fpv.InFlight||launcher.Fpv.Left<=0)return null;
            return Pick(hq,launcher.Vehicle.GlobalPosition(),false,true,out var chosen,0,true)?chosen.Unit:null;
        }

        internal static bool Demand(FactionHQ hq,GlobalPosition origin) => Pick(hq,origin,true,false,out _);

        internal static DroneAssignment Reserve(FactionHQ hq,GlobalPosition origin,bool scout,bool strike)
        {
            if(hq==null||!ReconDrones.HasCapacity(hq,1)||!Pick(hq,origin,scout,strike,out var c))return null;
            var job=new DroneAssignment{HQ=hq,Contact=c.Id,Origin=origin,Point=c.Point,Scout=c.Stale,
                Started=Time.time,LastFix=c.LastSeen};
            Active.Add(job);
            return job;
        }

        internal static bool StillNeeded(DroneAssignment job,GlobalPosition from)
        {
            if(job==null||!job.Active||job.HQ==null||Time.time-job.Started>35f||
                !job.HQ.trackingDatabase.TryGetValue(new PersistentID{Id=job.Contact},out var report)
                ||report==null||!report.TryGetUnit(out var unit)||!Eligible(unit,job.HQ)
                ||job.Scout==report.Observed())return false;
            job.Point=report.GetPosition();
            if(!ReconDrones.ValidPoint(job.Point)||!InRange(DistanceSquared(from,job.Point),job.Scout))return false;
            if(job.Scout)return true;
            if(DroneStrike.FindContact(unit)==null)return false;
            // A manual order may have filled the last slot during elevation.
            int slots=Rating(unit);
            return ReconDrones.For(job.HQ).Count(d=>d.StrikeTargetId==job.Contact)<slots;
        }

        private static void Maintain(DroneAssignment job)
        {
            var d=job.Flight;
            if(d==null){if(Time.time-job.Started>35f)job.Release();return;}
            if(d.Airframe==null||d.HQ==null||d.Airframe.Aircraft.disabled){job.Release();return;}
            if(!job.Scout)
            {
                if(d.StrikeTargetId!=0)return;
                // Replace a lost assignment with a free slot in the launching vehicle's area.
                if(Pick(job.HQ,job.Origin,false,true,out var alternate,job.Contact))
                {
                    job.Contact=alternate.Id;
                    job.Point=alternate.Point;
                    if(job.AssignStrike())return;
                }
                job.Release();
                return;
            }

            var key=new PersistentID{Id=job.Contact};
            if(job.HQ.trackingDatabase.TryGetValue(key,out var report)&&report!=null&&
                report.TryGetUnit(out var unit)&&Eligible(unit,job.HQ))
            {
                var point=report.GetPosition();
                if(ReconDrones.ValidPoint(point))
                {
                    job.Point=d.Patrol=point;
                    if(report.Observed()||report.lastSpottedTime>job.LastFix)
                    {
                        job.LastFix=report.lastSpottedTime;
                        job.Arrived=-1;
                    }
                }
                if(d.Loiter&&job.Arrived<0)job.Arrived=Time.time;
                if(job.Arrived<0||Time.time-job.Arrived<90f)return;
                searched[(job.HQ,job.Contact)]=job.LastFix;
            }
            // Keep the existing aircraft useful when its contact disappears.
            if(Pick(job.HQ,d.Position,true,false,out var nextTarget,job.Contact))
            {
                job.Contact=nextTarget.Id;
                job.Point=d.Patrol=nextTarget.Point;
                job.LastFix=nextTarget.LastSeen;
                job.Arrived=-1;
                d.Loiter=false;
                return;
            }
            // Leave it on a patrol at its current position instead of flying over the lost fix.
            d.Patrol=d.Position;
            d.Loiter=true;
            job.Release();
        }

        internal static void Tick()
        {
            FpvSquad.Tick();
            if(!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
                !NetworkManagerNuclearOption.i.Server.Active)
            {
                if(running)
                {
                    Active.Clear();searched.Clear();contacts.Clear();considered.Clear();surfaces.Clear();strikes.Clear();
                    next=0;running=false;
                }
                return;
            }
            running=true;
            if(Time.time<next||Time.deltaTime<=0)return;
            next=Time.time+.75f;
            contacts.Clear();surfaces.Clear();
            FpvSquad.Dispatch();
            if(Active.Count==0&&Ground.Count==0&&Stores.Count==0)return;
            for(int i=Active.Count-1;i>=0;i--)Maintain(Active[i]);
            // Process each vehicle once. A reservation is visible to the next vehicle immediately.
            for(int i=0;i<Ground.Count;i++)Ground[i].Consider();
            considered.Clear();
            for(int i=0;i<Stores.Count;i++)
            {
                var store=Stores[i];
                if(store.Rack?.attachedUnit is Aircraft a && store.Rack.ammo>0 && considered.Add(a))
                    AIReconStore.Consider(a);
            }
        }

        // Fly to the outside of the watch circle, then bank into an orbit.
        internal static Vector3 ScoutCourse(DroneFlight d,Vector3 offset,float distance)
        {
            var toward=distance>.01f?offset/distance:d.Direction;
            d.Loiter=distance<=Orbit+(d.Loiter?500f:240f);
            d.CruiseSpeed=d.Loiter?DroneFlightProfile.DefaultCruise:DroneFlightProfile.MaximumCruise;
            if(!d.Loiter)return toward;
            var side=Vector3.Cross(Vector3.up,toward);
            return side+Mathf.Clamp((distance-Orbit)/270f,-3f,1.4f)*toward;
        }

        internal static Vector3 ProtectOrbit(DroneFlight d,Vector3 from,Vector3 nextPoint)
        {
            // Moving reports can jump inside the ring. Never teleport a drone to compensate.
            var outward=Vector3.ProjectOnPlane(from-d.Patrol.ToLocalPosition(),Vector3.up);
            var radius=outward.magnitude;
            if(radius<.01f)return nextPoint;
            var normal=outward/radius;
            float inward=-Vector3.Dot(nextPoint-from,normal);
            float excess=inward-Mathf.Max(0,radius-Minimum);
            if(excess>0)
            {
                nextPoint+=normal*excess;
                d.Velocity-=normal*Mathf.Min(0,Vector3.Dot(d.Velocity,normal));
            }
            return nextPoint;
        }
    }
}
