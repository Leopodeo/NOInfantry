using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;
using BepInEx;
using Mirage.Serialization;

namespace NOInfantry.Squads
{
    internal static class MercatorChecks
    {
        private static string PathToReport => Path.Combine(Paths.GameRootPath,"mercator.txt");

        private static AircraftDefinition Definition() =>
            Encyclopedia.i.aircraft.Single(d=>d.unitName.IndexOf("Mercator",StringComparison.OrdinalIgnoreCase)>=0);

        private static void Check(bool state,string message)
        {
            if(!state)throw new InvalidOperationException(message);
        }

        private static Loadout CheckExtendedManifest(Aircraft prefab,Loadout original,int first)
        {
            var cabin=Cabin.For(prefab);
            int seats=CargoConfiguration.Limit(prefab);
            Check(seats==120&&cabin.DoubleBenches,"Expected the expanded Mercator profile, got "+seats);
            for(int i=0;i<seats;i++)
            {
                var place=cabin.Seat(i);
                Check(place.z>=cabin.Rear&&place.z<cabin.Front&&Mathf.Abs(place.x)<cabin.HalfWidth-.25f,
                    "Seat outside main deck at "+i);
                for(int j=0;j<i;j++)
                    Check(Vector3.Distance(place,cabin.Seat(j))>.59f,"Overlapping seats "+i+"/"+j);
            }
            var packed=original.Clone();
            int team=Array.FindIndex(Catalog.Specs,s=>s.Members.Length==2);
            Check(team>=0&&packed.mounts.Count>=first+60,"Insufficient two-man stations.");
            var mount=Catalog.MountFor(team,false);
            for(int i=0;i<60;i++)packed.WeaponSlots()[first+i]=mount;
            Check(CargoConfiguration.Seats(packed)==seats,"Passenger count mismatch.");
            using(var writer=NetworkWriterPool.GetWriter())
            {
                LoadoutWriters.WriteLoadout(writer,packed);
                using(var reader=NetworkReaderPool.GetReader(writer.ToArraySegment(),null))
                    Check(packed.SameManifest(LoadoutWriters.ReadLoadout(reader)),"Mounts changed in transit.");
            }
            Check(original.WeaponSlots()[first+1]==null,"Extended test modified original loadout.");
            Plugin.Log.LogInfo("PASS Mercator 120 distinct seats, 60 teams, "+packed.mounts.Count+" mounts round-tripped through native loadout serialization.");
            return packed;
        }

        internal static async UniTask Ground(FactionHQ faction=null,float y=600f)
        {
            var definition=Definition();
            var prefab=definition.unitPrefab.GetComponent<Aircraft>();
            var sets=prefab.weaponManager.hardpointSets;
            int extra=Array.FindIndex(sets,CargoConfiguration.Extra);
            int main=Array.FindIndex(sets,MercatorCompatibility.MainBay);
            int drop=Array.FindIndex(sets,MercatorCompatibility.DropBay);
            Check(extra>=0&&main>=0&&drop>=0,"Mercator cargo or infantry slots unavailable.");
            var loadout=new Loadout();
            foreach(var set in sets)loadout.WeaponSlots().Add(null);
            var teamMount=Catalog.CargoMounts[4];
            loadout.WeaponSlots()[extra]=teamMount;
            loadout.WeaponSlots()[drop]=sets[drop].weaponOptions.First(m=>m!=null&&m.jsonKey=="Capacitor_20MJ_CJ1");

            bool maximum=Environment.GetCommandLineArgs().Contains("--infantry-mercator-max-load");
            if(maximum)loadout=CheckExtendedManifest(prefab,loadout,extra);
            else if(Environment.GetCommandLineArgs().Contains("--infantry-mercator-full"))CheckExtendedManifest(prefab,loadout,extra);
            bool turnaround=Environment.GetCommandLineArgs().Contains("--infantry-mercator-turnaround");
            const int count=12;
            if(turnaround)
            {
                var mount=Catalog.MountFor(Array.FindIndex(Catalog.Specs,s=>s.Members.Length==2),false);
                for(int i=0;i<count;i++)loadout.WeaponSlots()[extra+i]=mount;
            }
            if(faction==null)
            {
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name="Mercator test runway";
                floor.layer=PhysicsLayers.Statics;
                floor.transform.position=new Vector3(250f,y-.25f,-50f);
                floor.transform.localScale=new Vector3(140f,.5f,220f);
                Physics.SyncTransforms();
            }
            var position=new Vector3(250f,y+4.65f,0f);
            var aircraft=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,.5f,default,
                position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,faction,"Mercator infantry fixture",1f,1f);
            if(faction!=null)aircraft.HQ.Value=faction;
            TransportOverhaulChecks.Register(aircraft);
            if(aircraft.pilots!=null)
                foreach(var pilot in aircraft.pilots)if(pilot!=null)pilot.enabled=false;
            await UniTask.Delay(200);
            try{aircraft.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            await UniTask.Delay(250);
            TransportOverhaulChecks.Landed(aircraft);
            var cabin=Cabin.For(aircraft);
            if(maximum)
            {
                var teams=Transport.Fresh(aircraft);
                Check(teams.Length==60&&Transport.SeatsUsed(aircraft)==120,
                    "The live Mercator did not spawn all 60 teams: "+teams.Length);
                var models=teams.SelectMany(team=>{
                    var view=team.GetComponent<CabinPassengers>();
                    view.Ensure();
                    return F.Get<GameObject[]>(view,"views");
                }).ToArray();
                Check(models.Length==120&&models.All(view=>view!=null&&view.activeInHierarchy),
                    "The Mercator did not render all 120 passengers.");
                Check(models.Select(view=>view.transform.position).Distinct().Count()==120,
                    "Two passengers were assigned the same seat.");
                File.WriteAllText(PathToReport,"PASS: 60 native teams and 120 passengers spawned in distinct seats, with underfloor cargo installed.\n");
                return;
            }
            Check(Transport.Fresh(aircraft).Length==(turnaround?count:1),"Fresh squads failed to load.");
            Check(CargoBayOccupancy.ForLoadout(aircraft)==CargoBayOccupancy.Bays.None,
                "The underfloor capacitor blocked the infantry cabin.");
            var mixed=loadout.Clone();
            var holder=sets[main].weaponOptions.First(m=>m!=null&&m.Cargo);
            mixed.mounts[main]=new Loadout.Mount(holder,new CargoLoad(new System.Collections.Generic.List<string>
                {Encyclopedia.i.vehicles.First(d=>!Catalog.Is(d)).jsonKey}));
            Check(CargoBayOccupancy.MaxInfantry(aircraft,CargoBayOccupancy.ForLoadout(aircraft,mixed))==0,
                "An occupied main hold admitted infantry.");
            if(Environment.GetCommandLineArgs().Contains("--infantry-payload-seat-transition"))
            {
                var ready=Transport.Fresh(aircraft);
                var actual=aircraft.loadout.mounts[main];
                try
                {
                    aircraft.loadout.mounts[main]=mixed.mounts[main];
                    Check(!CargoBayOccupancy.TryPhysicalSeat(aircraft,0,out _),
                        "Payload fixture did not reserve the old seat.");
                    PayloadBalance.Apply(aircraft,ready,false);
                    var center=PayloadStructure.For(aircraft).rb.centerOfMass;
                    Check(!float.IsNaN(center.sqrMagnitude)&&!float.IsInfinity(center.sqrMagnitude),
                        "Cargo transition produced an invalid center of mass.");
                    Plugin.Log.LogInfo("PASS payload mass still balances while a loadout change invalidates prior seats.");
                }
                finally{aircraft.loadout.mounts[main]=actual;}
                PayloadBalance.Apply(aircraft,ready,false);
            }
            Check(DoorRouting.Mask(aircraft,DoorOperation.Rope)==0&&DoorRouting.Mask(aircraft,DoorOperation.Air)==1&&
                DoorRouting.Mask(aircraft,DoorOperation.Ground)==1&&Dismount.TryAnchors(aircraft,out _,out _),
                "Rear ramp geometry or mode filtering unavailable.");
            if(faction!=null&&Environment.GetCommandLineArgs().Contains("--infantry-mercator-guns"))
            {
                await MercatorFieldCargoChecks.Run(aircraft,faction,mixed);
                return;
            }
            var id=aircraft.persistentID.Id;
            if(turnaround)
            {
                using(var report=new StreamWriter(PathToReport){AutoFlush=true})
                    await Turnaround(aircraft,count,mixed,report);
                return;
            }
            var content=Transport.Fresh(aircraft).Single();
            content.GetComponent<CabinPassengers>().Ensure();
            var station=F.Get<WeaponStation>(content,"weaponStation");
            F.Set(aircraft.weaponManager,"currentWeaponStation",station);
            float readyUntil=Time.time+8f;
            while(!station.Ready()&&Time.time<readyUntil)
            {
                TransportOverhaulChecks.Landed(aircraft);
                await UniTask.Yield();
            }
            float start=Time.time,next=0f;
            using(var report=new StreamWriter(PathToReport))
            {
                report.AutoFlush=true;
                report.WriteLine($"Cabin floor={cabin.Floor:F2} length={cabin.Front-cabin.Rear:F2} seats={CargoConfiguration.Limit(aircraft)}, native cargo and underfloor restrictions passed.");
                report.WriteLine($"Native selector: ready={station.Ready()}, safety={station.SafetyIsOn(aircraft)}, landed={Transport.GroundSafe(aircraft)}.");
                Check(station.Ready(),"The native station did not become ready.");
                aircraft.weaponManager.Fire();
                await UniTask.Yield();
                var squad=Squad.Live.FirstOrDefault(s=>s.CarrierId==id&&s.Mode==SquadMode.Deploying);
                Check(squad!=null,"The normal selector did not start a Mercator dismount.");
                while(squad.Mode!=SquadMode.Ground&&Time.time-start<85f)
                {
                    TransportOverhaulChecks.Landed(aircraft);
                    if(Time.time>=next)
                    {
                        next=Time.time+5f;
                        report.WriteLine($"{Time.time-start:F1}s squad={squad.Mode}, ramp ready={DoorRouting.Ready(aircraft,0)}, cleared={squad.Deployment?.AirframeClear}");
                    }
                    await UniTask.Yield();
                }
                Check(squad.Mode==SquadMode.Ground&&squad.AliveCount==squad.Members.Length,
                    "Mercator dismount stalled or lost passengers.");
                report.WriteLine($"PASS: all {squad.AliveCount} soldiers unloaded through the rear ramp.");
                if(Environment.GetCommandLineArgs().Contains("--infantry-verify-custom-visuals"))
                {
                    var model=new GameObject("Mercator compatibility visual probe");
                    try
                    {
                        var custom=SoldierAppearance.CreateVisual(Role.Rifle,model.transform);
                        Check(custom!=null&&custom.GetComponentInChildren<Animation>(true)!=null&&
                            custom.GetComponentInChildren<SkinnedMeshRenderer>(true)!=null,
                            "The loaded pack did not supply the animated rifleman model after mission start.");
                        float deadline=Time.unscaledTime+4f;
                        Func<int> attached=()=>squad.Members.Count(m=>m.Part!=null&&
                            m.Part.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="Blueprinter soldier visual"));
                        while(attached()!=squad.Members.Length&&Time.unscaledTime<deadline)
                        {
                            TransportOverhaulChecks.Landed(aircraft);
                            await UniTask.Yield();
                        }
                        Check(attached()==squad.Members.Length,"Custom models did not attach to every unloaded soldier.");
                        report.WriteLine($"PASS: animated custom soldier models attached to all {attached()} unloaded soldiers.");
                    }
                    finally{UnityEngine.Object.Destroy(model);}
                }
                start=Time.time;
                Check(Embark.Begin(squad,aircraft),"Mercator rejected the returning squad.");
                while(squad.Mode==SquadMode.Boarding&&Time.time-start<100f)
                {
                    TransportOverhaulChecks.Landed(aircraft);
                    await UniTask.Yield();
                }
                Check(squad.Mode==SquadMode.Carried&&squad.CarrierId==id&&squad.AliveCount==squad.Members.Length,
                    "Mercator pickup did not return the same squad.");
                report.WriteLine($"PASS: all {squad.AliveCount} soldiers walked back aboard with their original squad.");
            }
        }

        // Regrouping and pickup use the same commands and safety checks as
        // live transports. The fixture keeps the pilotless test aircraft parked.
        private static async UniTask Turnaround(Aircraft a,int count,Loadout changed,StreamWriter report)
        {
            var id=a.persistentID.Id;
            var mounts=Transport.Fresh(a);
            foreach(var mount in mounts)mount.GetComponent<CabinPassengers>().Ensure();
            float t=Time.time;
            while(Time.time-t<1f){TransportOverhaulChecks.Landed(a);await UniTask.Yield();}
            var initial=a.GetMass();
            Check(Transport.SeatsUsed(a)==2*count,"Bad seat count before departure.");
            report.WriteLine($"Initial mass={initial:F1} kg. {count} teams, {Transport.SeatsUsed(a)} passengers.");
            bool ai=Plugin.AllowAIAircraftInfantry.Value;
            try
            {
                Plugin.AllowAIAircraftInfantry.Value=true;
                report.WriteLine(InfantryManifest.Release(a,Insertion.Ground));
            }
            finally{Plugin.AllowAIAircraftInfantry.Value=ai;}
            await UniTask.Yield();
            var teams=Squad.Live.Where(s=>s!=null&&s.CarrierId==id&&s.Mode==SquadMode.Deploying).ToArray();
            Check(teams.Length==count&&Transport.Fresh(a).Length==0,"Initial ground release lost or retained a team.");
            float start=Time.time, next=0f;
            while(teams.Any(s=>s.Mode==SquadMode.Deploying)&&Time.time-start<135f)
            {
                TransportOverhaulChecks.Landed(a);
                if(Time.time>=next)
                {
                    report.WriteLine($"{Time.time-start:F1}s unloading, {teams.Count(s=>s.Mode==SquadMode.Ground)} on foot, {teams.Count(s=>s.Deployment?.AirframeClear==true)} clear of deck, disabled={a.disabled}, mission={MissionManager.IsRunning}.");
                    next=Time.time+5f;
                }
                await UniTask.Yield();
            }
            Check(teams.All(s=>s.Mode==SquadMode.Ground&&s.AliveCount==2)&&Transport.SeatsUsed(a)==0,"Incomplete ground release.");
            var empty=a.GetMass();
            report.WriteLine($"Empty mass={empty:F1} kg. All {count} teams on foot at {Time.time-start:F1}s.");
            Check(initial>empty+count*100f,"Aircraft retained its passenger weight after unloading.");
            // Native weapon resupply must never manufacture replacement squads.
            int rearmed=0;
            foreach(var mount in mounts)
            {
                if(mount==null)continue;
                var station=F.Get<WeaponStation>(mount,"weaponStation");
                if(station==null)continue;
                mount.Rearm(1,station);
                rearmed++;
            }
            report.WriteLine($"Rearm attempted on {rearmed} expended mounts.");
            Check(rearmed>0&&Transport.Fresh(a).Length==0,"Native rearming duplicated cargo or no expended stations remained.");
            start=Time.time;
            report.WriteLine($"Ready for return. Server={a.IsServer}, aircraft disabled={a.disabled}, active mission={MissionManager.IsRunning}, supported={Transport.Supported(a.definition)}, available={Transport.Nearby(a).Length}, ground={Transport.GroundSafe(a)}.");
            report.WriteLine(Transport.Execute(a,0));
            Check(teams.All(s=>s.Mode==SquadMode.Boarding),"Some teams did not start returning.");
            Check(CargoRearmSafety.Blocked(a,changed),"A different manifest was accepted during boarding.");
            next=0f;
            while(teams.Any(s=>s.Mode==SquadMode.Boarding)&&Time.time-start<130f)
            {
                TransportOverhaulChecks.Landed(a);
                if(Time.time>=next)
                {
                    report.WriteLine($"{Time.time-start:F1}s pickup, {Transport.Carried(a).Length} aboard, {Transport.SeatsUsed(a)} reserved seats.");
                    next=Time.time+5f;
                }
                await UniTask.Yield();
            }
            await UniTask.Yield();
            Check(teams.All(s=>s.Mode==SquadMode.Carried&&s.CarrierId==id&&s.AliveCount==2)&&
                Transport.Carried(a).Length==count&&Transport.SeatsUsed(a)==2*count,"Returning roster changed.");
            var seats=teams.SelectMany(s=>new[]{s.SeatOffset,s.SeatOffset+1}).ToArray();
            Check(seats.Distinct().Count()==2*count&&seats.All(i=>i>=0&&i<CargoConfiguration.Limit(a)),"Duplicate or invalid returning seat.");
            Check(CargoRearmSafety.Blocked(a,changed)&&!CargoRearmSafety.Blocked(a,a.loadout.Clone()),"Manifest protection failed after boarding.");
            var after=a.GetMass();
            var expected=teams.Sum(s=>s.AliveCount*SupportTeams.CarriedMemberMass(s));
            report.WriteLine($"Returned mass={after:F1} kg. Expected passenger mass {expected:F1} kg.");
            Check(Mathf.Abs(after-empty-expected)<Mathf.Max(40f,expected*.04f),"Passenger weight did not return after pickup.");
            report.WriteLine($"PASS: {count} identical squad IDs and {seats.Length} independent seats recovered, rearm guarded.");
        }

        internal static void Audit()
        {
            var d=Definition();
            var plane=d.unitPrefab.GetComponent<Aircraft>();
            using(var report=new StreamWriter(PathToReport))
            {
                report.WriteLine($"{d.unitName} id={d.jsonKey} size={d.width:F2}/{d.height:F2}/{d.length:F2} cockpit={plane.cockpit?.name} autopilot={plane.autopilot?.GetType().Name}");
                foreach(var set in plane.weaponManager.hardpointSets)
                {
                    report.WriteLine($"{set.name}: space={set.dimensions:F2} mass limit={set.massLimit:F0}, options=[{string.Join(",",set.weaponOptions.Where(m=>m!=null).Select(m=>m.jsonKey+":"+m.Cargo))}]");
                    foreach(var h in set.hardpoints)
                        report.WriteLine($"  {h.transform.name} at {plane.transform.InverseTransformPoint(h.transform.position):F3} part={h.part?.name}, doors={string.Join(",",h.bayDoors.Select(b=>b.name+":"+b.GetType().Name))}");
                }
                foreach(var t in plane.GetComponentsInChildren<Transform>(true).Where(t=>
                    new[]{"floor","ramp","cargo","door","launch","drop"}.Any(k=>t.name.IndexOf(k,StringComparison.OrdinalIgnoreCase)>=0)))
                {
                    var model=t.GetComponent<MeshFilter>();
                    var mesh=model!=null?model.sharedMesh:null;
                    report.WriteLine($"  {t.name} parent={t.parent?.name} at {plane.transform.InverseTransformPoint(t.position):F3} mesh={mesh?.name} bounds={mesh?.bounds} components={string.Join(",",t.GetComponents<Component>().Where(c=>c!=null).Select(c=>c.GetType().Name))}");
                }
            }
        }
    }
}
