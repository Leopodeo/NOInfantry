using System.Collections.Generic;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Discover custom and stock installations through their native service
    // facilities. No saved units or network objects are created.
    internal sealed partial class AirfieldCrew : MonoBehaviour
    {
        static float next;
        static readonly Collider[] space=new Collider[16];
        // Additional people, vehicles and props stop at this soft limit.
        const int Limit=40;
        readonly List<DeckHand> hands=new List<DeckHand>();
        readonly List<Transform> spawns=new List<Transform>();
        readonly List<Facility> work=new List<Facility>();
        sealed class Facility
        {
            internal Transform Spawn,Group;
            internal VehicleDepot Depot;
            internal Hangar Hangar;
            internal bool Planned,Closed,Service,Present;
            internal float LastSpawn,NextPose,Retry;
            internal readonly List<DeckHand> Team=new List<DeckHand>();
            internal bool Disabled=>!Spawn||!Service&&(Depot?Depot.Disabled:!Hangar||Hangar.Disabled);
        }
        Airbase field;
        Transform group;
        float refresh,poseAt,discardAt;
        CrewOperations service;
        void Remove()
        {
            service?.Reset();service=null;
            if(group){group.gameObject.SetActive(false);Destroy(group.gameObject);}
            group=null;hands.Clear();work.Clear();spawns.Clear();
        }
        void Gather()
        {
            group=new GameObject("NO Infantry airfield services").transform;
            group.SetParent(transform,false);
            group.position=field&&field.center?field.center.position:transform.position;
            group.rotation=Quaternion.identity;
            Collect();
            service=new CrewOperations(group,hands,null,field);
        }
        void Retire(Facility f)
        {
            foreach(var h in f.Team)hands.Remove(h);
            f.Team.Clear();
            if(f.Group){f.Group.gameObject.SetActive(false);Destroy(f.Group.gameObject);}
            f.Group=null;f.Planned=f.Closed=false;f.Retry=0;
        }
        void Add(Transform spawn,Hangar hangar=null,VehicleDepot depot=null)
        {
            if(!spawn)return;
            foreach(var f in work)
            {
                if(f.Spawn==spawn)
                {
                    if(f.Present)return;
                    f.Present=true;
                    f.Hangar=hangar;f.Depot=depot;f.Service=!depot&&!hangar;
                    return;
                }
                if(f.Present&&!depot&&!f.Depot&&SameStand(f.Spawn,spawn.position))return;
            }
            work.Add(new Facility{Spawn=spawn,Hangar=hangar,Depot=depot,Present=true,Service=!depot&&!hangar,
                LastSpawn=depot?F.Get<float>(depot,"lastSpawnedTime"):0});
        }
        void Collect()
        {
            int previous=spawns.Count;
            foreach(var f in work)f.Present=false;
            if(field)
            {
                if(field.hangars!=null)foreach(var h in field.hangars)if(h)Add(h.GetSpawnTransform(),h);
                var points=F.Get<Transform[]>(field,"servicePoints");
                if(points!=null)foreach(var t in points)Add(t);
                if(field.verticalLandingPoints!=null)foreach(var pad in field.verticalLandingPoints)
                    if(pad!=null)Add(pad.point);
                if(field.depots!=null)foreach(var d in field.depots)if(d)Add(F.Get<Transform>(d,"spawnTransform"),null,d);
            }
            foreach(var spawn in custom)Add(spawn);
            bool changed=previous!=work.Count;
            spawns.Clear();
            for(int i=work.Count-1;i>=0;i--)
            {
                var f=work[i];
                if(f.Present)spawns.Add(f.Spawn);
                else {Retire(f);work.RemoveAt(i);changed=true;}
            }
            if(changed)RecheckStrips();
        }
        // A later SpawnUnit can introduce a new aircraft start inside an
        // existing crew's walk. Re-plan only intersecting work strips.
        void RecheckStrips()
        {
            foreach(var site in sites)
            {
                if(!site||!site.group)continue;
                foreach(var f in site.work)
                {
                    bool unsafeLane=false;
                    foreach(var hand in f.Team)
                    {
                        var post=hand.Post;
                        WorkingStrip(post,out var start,out var finish);
                        var a=site.group.TransformPoint(start);
                        var b=site.group.TransformPoint(finish);
                        float radius=post.Driving?1.32f:post.Cart?.89f:.54f;
                        if(post.Cart&&Reserved(site.group.TransformPoint(post.Gear),radius))unsafeLane=true;
                        int n=1+Mathf.CeilToInt((b-a).magnitude);
                        for(int k=0;k<=n&&!unsafeLane;k++)unsafeLane=Reserved(Vector3.Lerp(a,b,k/(float)n),radius);
                        if(unsafeLane)break;
                    }
                    if(unsafeLane)site.Retire(f);
                }
            }
        }
        bool Reserved(Vector3 point,float radius)
        {
            foreach(var spawn in spawns)
            {
                if(!spawn)continue;
                var d=point-spawn.position;
                if(Mathf.Abs(d.y)>5f||d.sqrMagnitude>55*55)continue;
                var diff=Quaternion.Inverse(spawn.rotation)*d;
                if(diff.sqrMagnitude<13*13||Mathf.Abs(diff.x)<11+radius&&diff.z> -12&&diff.z<38)return true;
            }
            return false;
        }
        bool Surface(Vector3 p,float radius,out Vector3 floor)
        {
            floor=default;
            // Keep the accepted surface close to the actual wheel contact
            // level. Roofs, weapons and spawn platforms are never a fallback.
            int mask=PhysicsLayers.StaticsMask|PhysicsLayers.DefaultMask|PhysicsLayers.WaterMask;
            if(!Physics.Raycast(p+Vector3.up*2.35f,Vector3.down,out var hit,4.8f,mask,QueryTriggerInteraction.Ignore)||
               Mathf.Abs(hit.point.y-p.y)>2.35f||hit.normal.y<.975f||hit.point.y<Datum.LocalSeaY+.12f||
               hit.collider.attachedRigidbody&&!hit.collider.attachedRigidbody.isKinematic)return false;
            var owner=hit.collider.GetComponentInParent<Unit>();
            // Shelters and garages include the concrete apron in their
            // building collider. Only accept that plane at spawn level.
            if(owner&&(!(owner is Building)||Mathf.Abs(hit.point.y-p.y)>.35f))return false;
            floor=hit.point;
            int n=Physics.OverlapCapsuleNonAlloc(floor+Vector3.up*(radius+.08f),floor+Vector3.up*1.72f,
                radius,space,~0,QueryTriggerInteraction.Ignore);
            if(n>=space.Length)return false;
            for(int j=0;j<n;j++)if(space[j]!=hit.collider)return false;
            var at=floor.ToGlobalPosition();
            if(field&&RoadGeometry.Overlaps(field.GetTaxiNetwork(),at,Mathf.Ceil(9f+radius))||
               LevelInfo.i&&RoadGeometry.Overlaps(LevelInfo.i.roadNetwork,at,Mathf.Ceil(5f+radius))||
               hit.collider.name.IndexOf("road",System.StringComparison.OrdinalIgnoreCase)>=0)return false;
            foreach(var site in sites)if(site&&site.Reserved(floor,radius))return false;
            if(field&&field.runways!=null)foreach(var rw in field.runways)
            {
                if(rw==null||!rw.Start||!rw.End)continue;
                var line=rw.End.position-rw.Start.position;
                var d=floor-rw.Start.position;
                d-=line*Mathf.Clamp01(Vector3.Dot(d,line)/Mathf.Max(.01f,line.sqrMagnitude));
                if(d.magnitude<rw.GetWidth()*.5f+radius+5)return false;
            }
            if(field&&field.verticalLandingPoints!=null)foreach(var pad in field.verticalLandingPoints)
                if(pad!=null&&pad.point&&(floor-pad.point.position).magnitude<pad.size*.5f+radius+2)return false;
            return FreeOfTeams(floor,radius);
        }
        bool Place(Facility f,DeckJob role,int ordinal)
        {
            Transform spawn=f.Spawn;
            var axis=Vector3.ProjectOnPlane(spawn.forward,Vector3.up).normalized;
            if(axis.sqrMagnitude<.5f)return false;
            var right=Vector3.Cross(Vector3.up,axis);
            bool tractor=role==DeckJob.Tractor;
            bool cart=role==DeckJob.Fuel||role==DeckJob.Ordnance;
            float radius=tractor?1.32f:cart?.89f:.54f;
            // Broad service lanes first, shorter lanes for crowded aprons.
            // Reserve the wider ring for the two essential people per stand.
            int samples=tractor||f.Depot||ordinal>=2?32:264;
            for(int step=0;step<samples;step++)
            {
                int k=(step+ordinal*3)%32;
                float side=(k%2==0?1:-1);
                var from=spawn.position+right*side*((f.Depot?14:16)+(k/8%2)*7)+axis*((k/2%4)*8-(k<16?6:30));
                if(step>=32)
                {
                    float angle=(step*137.508f+ordinal*83)*Mathf.Deg2Rad;
                    from=spawn.position+(right*Mathf.Cos(angle)+axis*Mathf.Sin(angle))*(17+((step-32)%8)*4.7f);
                }
                // Some vertical start transforms sit well above the apron.
                // Only search farther if the immediate service lanes failed.
                // Rebase on exposed ground, never on a roof, ship or vehicle.
                var lane=axis;
                if(step>=88)
                {
                    var n=step-88;
                    float a=(n*137.508f+ordinal*83f)*Mathf.Deg2Rad;
                    var radial=right*Mathf.Cos(a)+axis*Mathf.Sin(a);
                    from=spawn.position+radial*(22.5f+(n%13)*4.2f);
                    if(!Physics.Raycast(from+Vector3.up*25,Vector3.down,out var ground,58f,
                        PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask|PhysicsLayers.WaterMask|PhysicsLayers.DefaultMask,
                        QueryTriggerInteraction.Ignore))continue;
                    // An elevated spawn marker is not a good ground reference
                    // for a city or hillside. Native terrain may be a static
                    // mesh. Require a broad continuous surface below the cart.
                    if(WalkSurface.Landscape(ground,.965f))from.y=ground.point.y;
                    else if(Mathf.Abs(ground.point.y-from.y)>2.35f)continue;
                    lane=Vector3.Cross(Vector3.up,radial);
                }
                if(!Surface(from,radius,out var foot))continue;
                float length=step>=88?1.2f:step>=32?1.8f:tractor?13:cart?4:k<16?6:3;
                // Include the parked trolley and both ends of a loader in the clearance test.
                bool ok=true;
                for(float j=tractor?-3:cart?-2:.5f;j<=length+(tractor?2:.49f);j+=.5f)
                {
                    if(!Surface(from+lane*j,radius,out var pt)||Mathf.Abs(pt.y-foot.y)>.145f){ok=false;break;}
                }
                if(!ok)continue;
                var start=group.InverseTransformPoint(foot);
                var along=group.InverseTransformDirection(lane);
                var finish=start+along*length;
                var face=cart?-along:group.InverseTransformDirection(-right*side);
                var post=new DeckPost(role,start.x,start.y,start.z,finish.x,finish.z,Mathf.Atan2(face.x,face.z)*Mathf.Rad2Deg);
                var hand=new DeckHand(f.Group,post,hands.Count){Stand=f.Depot?null:spawn};
                hands.Add(hand);f.Team.Add(hand);
                return true;
            }
            return false;
        }
        static readonly DeckJob[] garage={DeckJob.Mechanic,DeckJob.Safety,DeckJob.Handler,DeckJob.Rescue};
        static readonly DeckJob[] apron={DeckJob.Fuel,DeckJob.Ordnance,DeckJob.Mechanic,DeckJob.Rescue,DeckJob.Handler,DeckJob.Safety};
        void Plan(Facility f)
        {
            if(!f.Group)
            {
                f.Group=new GameObject(f.Depot?"Depot detail":"Apron detail").transform;
                f.Group.SetParent(group,false);
            }
            var roles=f.Depot?garage:apron;
            // Keep the 40-person budget for extras. Every real aircraft
            // position gets a fuel and ordnance assignment even on large maps.
            for(int i=0;i<roles.Length&&(hands.Count<Limit||!f.Depot&&i<2);i++)
            {
                bool placed=false;
                foreach(var h in f.Team)if(h.Post.Job==roles[i]){placed=true;break;}
                if(!placed)Place(f,roles[i],i);
            }
            if(hands.Count<Limit&&!f.Depot&&!hands.Exists(h=>h.Post.Driving))Place(f,DeckJob.Tractor,6);
            f.Planned=f.Team.Count>0;
            f.Retry=Time.time+6f;
        }
        bool NeedsCrew(Facility f)
        {
            if(f.Depot)return !f.Planned&&hands.Count<Limit;
            bool fuel=false,ordnance=false;
            foreach(var h in f.Team)
            {
                fuel|=h.Post.Job==DeckJob.Fuel;
                ordnance|=h.Post.Job==DeckJob.Ordnance;
            }
            return !fuel||!ordnance;
        }
        void LateUpdate()
        {
            float now=Time.time;
            if(now>=refresh)
            {
                refresh=now+.35f;
                if(mission!=MissionManager.CurrentMission||GameManager.gameState==GameState.Editor)
                {
                    if(detached){gameObject.SetActive(false);Destroy(gameObject);return;}
                    Remove();ClearCustom();mission=MissionManager.CurrentMission;
                    if(mission==null||GameManager.gameState==GameState.Editor)return;
                }
                if(detached?!InfantryViewCache.Near(transform.position,2400):
                   !field||field.disabled||!InRange(field,3300))
                {if(group)Remove();return;}
                if(!group)Gather();
                if(work.Count==0)
                {
                    Collect();
                    if(work.Count==0){refresh=now+3;return;}
                }
                Facility first=null;
                float best=float.MaxValue;
                bool active=false;
                foreach(var f in work)
                {
                    bool close=f.Spawn&&InfantryViewCache.Near(f.Spawn.position,1050);
                    if(f.Group&&(!f.Spawn||!InfantryViewCache.Near(f.Spawn.position,1350)))Retire(f);
                    if(f.Planned)
                    {
                        bool closed=f.Disabled;
                        if(!f.Closed&&closed&&f.Spawn)service.Emergency(group.InverseTransformPoint(f.Spawn.position),now);
                        f.Closed=closed;
                        bool visible=close&&!closed;
                        if(f.Group.gameObject.activeSelf!=visible)f.Group.gameObject.SetActive(visible);
                        active|=visible;
                    }
                    if(close&&!f.Disabled&&now>=f.Retry&&NeedsCrew(f))
                    {
                        float d=(f.Spawn.position-InfantryViewCache.Position).sqrMagnitude+(f.Depot?2000000f:0);
                        if(d<best){best=d;first=f;}
                    }
                }
                if(first!=null){Plan(first);active|=first.Planned;}
                if(!active)
                {
                    if(discardAt==0){discardAt=now+6;service.Reset();}
                    if(now>discardAt)Remove();
                    return;
                }
                discardAt=0;
                service.Update(now);
                foreach(var f in work)
                {
                    if(!f.Depot||!f.Planned||f.Closed)continue;
                    float t=F.Get<float>(f.Depot,"lastSpawnedTime");
                    if(t>f.LastSpawn)
                    {
                        f.LastSpawn=t;
                        foreach(var h in f.Team)
                        {
                            h.Assign(CrewDuty.Clear,group.InverseTransformPoint(f.Spawn.position));
                            h.Commit(now,4);
                        }
                    }
                }
            }
            if(!group||now<poseAt||discardAt!=0)return;
            poseAt=now+.032f;
            foreach(var f in work)
            {
                if(!f.Planned||!f.Group||!f.Group.gameObject.activeInHierarchy||!f.Spawn||now<f.NextPose)continue;
                float distance=(f.Spawn.position-InfantryViewCache.Position).sqrMagnitude;
                f.NextPose=now+(distance>600*600?.14f:distance>230*230?.06f:0);
                if(!InfantryViewCache.Near(f.Spawn.position,170)&&!InfantryViewCache.Visible(f.Spawn.position,1050,65))continue;
                foreach(var h in f.Team)h.Pose(now);
            }
        }
        internal bool AuditRefuel(System.IO.StreamWriter report)
        {
            foreach(var f in work)
            {
                if(!f.Hangar||!f.Team.Exists(h=>h.Post.Job==DeckJob.Fuel))continue;
                var def=System.Linq.Enumerable.First(Encyclopedia.i.aircraft,x=>x&&x.unitName.Contains("Ibis"));
                var load=new Loadout();
                foreach(var set in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)load.WeaponSlots().Add(null);
                var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,load,1,default(LiveryKey),
                    (f.Spawn.position+Vector3.up*2.35f).ToGlobalPosition(),f.Spawn.rotation,Vector3.zero,null,null,"Crew servicing check",1,1);
                if(!a)continue;
                a.HQ.Value=field.CurrentHQ;
                a.radarAlt=0;
                a.UseFuel(50);
                float low=a.GetFuelLevel();
                float t=Time.time;
                service.Update(t);
                a.Refuel(f.Hangar.attachedUnit);
                service.Update(t+.45f);
                bool worked=f.Team.Exists(h=>h.Duty==CrewDuty.Fuel&&h.Stand==f.Spawn);
                report.WriteLine($"Ibis fuel {low:F4} -> {a.GetFuelLevel():F4}, registered={UnitRegistry.allAircraft.Contains(a)}, dispatched={worked}");
                report.Flush();
                if(!worked||a.GetFuelLevel()<=low)throw new System.Exception("Ibis fuel detail missing");
                return true;
            }
            return false;
        }
        internal int Audit(Airbase b,System.IO.StreamWriter report,out int missing)
        {
            field=b;
            if(group)Remove();
            Gather();
            int garages=0;
            foreach(var f in work)
            {
                if(f.Disabled||!NeedsCrew(f))continue;
                Plan(f);
                if(f.Team.Count>2&&(f.Depot||f.Spawn.parent?.name=="shelter1"))
                    DeckCrewChecks.Capture(f.Team[0].Root,f.Depot?"depot":"shelter",2.5f);
                if(f.Depot)garages+=f.Team.Count;
                report.WriteLine($"  {f.Spawn.parent?.name} {(f.Depot?"depot":"hangar")} {f.Team.Count}");
                foreach(var hand in f.Team)hand.Pose(Time.time);
            }
            service.Update(Time.time);
            if(group.GetComponentInChildren<Collider>(true))throw new System.Exception("Physical ground crew");
            int stands=0,staffed=0,full=0;
            foreach(var f in work)
            {
                if(f.Disabled||f.Depot)continue;
                stands++;
                if(f.Team.Count>0)staffed++;
                if(!NeedsCrew(f))full++;
                foreach(var h in f.Team)if(h.Stand!=f.Spawn)throw new System.Exception("Aircraft team lost its stand");
                if(NeedsCrew(f))
                {
                    var p=f.Spawn.position;
                    report.WriteLine($"GAP {b.name} {f.Spawn.name} @ {p} crew={f.Team.Count} axis={f.Spawn.forward}");
                    for(int i=0;i<8;i++)
                    {
                        var v=p+Quaternion.AngleAxis(i*45,Vector3.up)*Vector3.forward*46f;
                        if(Physics.Raycast(v+Vector3.up*40,Vector3.down,out var g,100f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                            report.WriteLine($"  support {g.collider.name} {g.collider.GetType().Name} y={g.point.y-p.y:F2} normal={g.normal.y:F3} landscape={WalkSurface.Landscape(g,.965f)} ext={g.collider.bounds.size:F1} unit={g.collider.GetComponentInParent<Unit>()}");
                    }
                }
            }
            report.WriteLine($"BASE {b.name} crew={hands.Count} depot={garages} staffed={staffed}/{stands} full={full}");
            missing=stands-full;
            return hands.Count;
        }
    }
}


