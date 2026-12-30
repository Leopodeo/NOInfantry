using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class AIAircraftChecks
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath,"ai-aircraft-fixture.txt");
        private static void Record(string message) => File.AppendAllText(Report,message+"\n");
        private static int landingLosses;
        private static bool observing;
        internal static void RecordLoss(Squad s,int index,FlightMember m,Vector3 velocity,string reason)
        {
            if(!observing)return;
            landingLosses++;
            Record($"Drop loss team={s.Vehicle.persistentID.Id} index={index} state={m.Phase} age={m.Age:F1} velocity={velocity:F1} reason={reason}.");
        }
        private static void Check(bool condition,string message)
        {if(!condition)throw new InvalidOperationException(message);}

        private static AircraftDefinition Definition(bool heavy) =>
            Encyclopedia.i.aircraft.First(d=>heavy?d.unitName.Contains("Tarantula"):Transport.IsIbis(d));

        private static Loadout Empty(AircraftDefinition definition)
        {
            var loadout=new Loadout();
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
                loadout.WeaponSlots().Add(null);
            return loadout;
        }

        private static Aircraft Spawn(AircraftDefinition definition,Loadout loadout,Vector3 position,FactionHQ faction,Vector3 velocity=default)
        {
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),position.ToGlobalPosition(),
                Quaternion.identity,velocity,null,faction,"AI transport fixture",1,1);
            carrier.HQ.Value=faction;
            return carrier;
        }

        private static async UniTask Exercise(FactionHQ faction,Insertion method,float y,float x,bool standardOnly=false)
        {
            bool jump=method==Insertion.Parachute;
            var definition=Definition(jump);
            var loadout=Empty(definition);
            var prefab=definition.unitPrefab.GetComponent<Aircraft>();
            string[] keys=jump&&!standardOnly?new[]{"PARATROOPER","MORTAR"}:new[]{"RIFLE_SQUAD","MANPADS"};
            foreach(string key in keys)
            {
                var mount=Catalog.MountFor(Array.FindIndex(Catalog.Specs,s=>s.Key==key),standardOnly);
                int index=Array.FindIndex(prefab.weaponManager.hardpointSets,
                    set=>loadout.WeaponSlots()[Array.IndexOf(prefab.weaponManager.hardpointSets,set)]==null&&set.weaponOptions.Contains(mount));
                Check(index>=0,"No native hardpoint for "+key);
                loadout.WeaponSlots()[index]=mount;
            }
            // Enter the moving test on a real run-in. Teleporting a stopped
            // fixture onto the intercept produced a lethal acceleration spike.
            float altitude=jump?(standardOnly?150f:580f):method==Insertion.Rope?12f:2.5f;
            var origin=new Vector3(x,y+altitude,jump?(standardOnly?-805f:-1790f):0f);
            var carrier=Spawn(definition,loadout,origin,faction,jump?Vector3.forward*66f:Vector3.zero);
            carrier.onDisableUnit+=unit=>Record($"Fixture carrier disabled {unit.persistentID.Id} t={Time.time:F2} "+Environment.StackTrace);
            await UniTask.Delay(200);
            if(jump)UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            else TransportOverhaulChecks.Register(carrier);
            try{carrier.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            foreach(var cargo in Transport.Fresh(carrier))cargo.GetComponent<CabinPassengers>()?.Ensure();
            Check(Transport.Fresh(carrier).Length==2,"Expected two actually mounted squads for "+method);
            var pilot=carrier.pilots.First(p=>p!=null);
            pilot.enabled=false;
            carrier.enabled=false;
            var point=new Vector3(x,y+.04f,0f);
            var goal=point+Vector3.forward*95f;
            var plan=new InfantrySortiePlan{Method=method,Site=point.ToGlobalPosition(),Goal=goal.ToGlobalPosition()};
            var state=new InfantryTransportPilotState(plan);
            pilot.SwitchState(state);
            Check(state.Method==method,"Pilot failed to initialize "+method);
            if(jump)
            {
                carrier.rb.useGravity=false;
                carrier.rb.drag=0f;
                // The rig supplies level flight in place of the disabled pilot.
                // Keep doors and cargo physical and never teleport the airframe.
                carrier.rb.constraints|=RigidbodyConstraints.FreezeRotation|RigidbodyConstraints.FreezePositionY;
                Record($"Moving pass started at {carrier.rb.velocity:F1}, requested {state.DropPlan.Cruise:F1} m/s, height {state.DropPlan.Height:F1} m, intercept {(state.DropPlan.Commit-carrier.GlobalPosition()):F1}.");
            }
            Record($"{(jump?standardOnly?"Standard moving":"Steerable moving":"Stationary")} {method} fixture, fuel {carrier.GetFuelLevel():F2}, AI server {carrier.IsServer}.");
            var deployed=new HashSet<Squad>();
            bool reportedInvalid=false;
            float until=Time.realtimeSinceStartup+80f;
            float startBy=Time.realtimeSinceStartup+50f;
            float nextSample=0f;
            while(Time.realtimeSinceStartup<until)
            {
                if(jump)
                {
                    if(carrier.disabled)break;
                    // Stabilise the isolated test track with bounded changes.
                    // Keep the native joints, pilot damage and moving exit live.
                    var body=carrier.rb;
                    if(!body.isKinematic)
                    {
                        body.velocity=Vector3.MoveTowards(body.velocity,state.DropPlan.Course*state.DropPlan.Cruise,30f*Time.fixedDeltaTime);
                    }
                    F.Set(carrier,"radarAlt",carrier.transform.position.y-y);
                    F.Set(carrier,"speed",body.velocity.magnitude);
                    if(!state.ReleaseStarted&&Time.time>=nextSample)
                    {
                        nextSample=Time.time+.5f;
                        bool interval=AIInsertionRelease.Ready(state.DropPlan,standardOnly?(byte)0:(byte)2,carrier.GlobalPosition(),body.velocity,carrier.radarAlt);
                        Record($"Track {carrier.persistentID.Id} time={Time.time:F1} velocity={body.velocity:F1}, delta={(state.DropPlan.Commit-carrier.GlobalPosition()):F1}, aim={carrier.transform.forward:F2}, approach={F.Get<bool>(state,"approach")}, ready={interval}, valid={AirDrop.Validate(carrier,out var why)} {why}");
                    }
                }
                else
                {
                    F.Set(carrier,"radarAlt",method==Insertion.Ground?0f:altitude);
                    F.Set(carrier,"speed",0f);
                }
                if(!reportedInvalid&&!state.ReleaseStarted&&(carrier.disabled||!ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),state)))
                {
                    reportedInvalid=true;
                    Record($"Carrier lost before release id={carrier.persistentID.Id} disabled={carrier.disabled} pilot={F.Get<PilotBaseState>(pilot,"currentState")?.GetType().Name} frame={Time.frameCount} fuel={carrier.GetFuelLevel():F2} at {carrier.transform.position:F1}");
                }
                if(ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),state))
                    state.FixedUpdateState(pilot);
                foreach(var squad in Squad.Live)
                    if(squad!=null&&squad.CarrierId==carrier.persistentID.Id)deployed.Add(squad);
                if(jump&&!state.ReleaseStarted&&Time.realtimeSinceStartup>=startBy)
                {
                    var current=carrier.transform.position.ToGlobalPosition();
                    bool envelope=AirDrop.Validate(carrier,out var reason);
                    bool intercept=AIInsertionRelease.Ready(state.DropPlan,standardOnly?(byte)0:(byte)2,current,carrier.rb.velocity,carrier.radarAlt);
                    Record($"Drop readiness {(standardOnly?"standard":"steerable")}: approach {F.Get<bool>(state,"approach")}, envelope {envelope} ({reason}), intercept {intercept}, vel {carrier.rb.velocity:F1}, alt {carrier.radarAlt:F0}, aligned {Vector3.Dot(state.DropPlan.Course,carrier.transform.forward):F2}, site Y {(current-state.DropPlan.Landing).y:F1}, offset {(current-state.DropPlan.Commit):F1}.");
                    break;
                }
                if(state.ReleaseStarted&&Transport.Fresh(carrier).Length==0&&Transport.Carried(carrier).Length==0&&
                    !ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),state))break;
                await UniTask.Yield(PlayerLoopTiming.FixedUpdate);
            }
            bool cleared=deployed.Count==2&&deployed.All(s=>s.Mode==SquadMode.Ground||
                s.Mode==SquadMode.Deploying&&s.Deployment?.AirframeClear==true||
                s.Mode==SquadMode.Paradropping&&s.Flight!=null&&s.Flight.Waiting==0&&s.Flight.Roping==0);
            if(!cleared)
                Record($"{(standardOnly?"Standard":"Steerable")} cabin: doors {string.Join(", ",Dismount.RampDoors(carrier).Select(door=>$"{door.name}={DoorRouting.Ready(carrier,0)}"))}; " +
                    string.Join("; ",deployed.Select(s=>$"{s.Mode} waiting {s.Flight?.Waiting} alive {s.AliveCount} portal {s.Flight?.Portal}.")));
            Check(state.ReleaseStarted&&Transport.Fresh(carrier).Length==0&&cleared&&
                !ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),state),
                $"{method} did not clear the aircraft and resume native AI. Started={state.ReleaseStarted}, remaining={Transport.Fresh(carrier).Length}, teams={deployed.Count}, clear={cleared}, state={F.Get<PilotBaseState>(pilot,"currentState")?.GetType().Name}");
            Record("PASS: "+(jump?(standardOnly?"Standard forward drop":"Calculated steerable drop"):method.ToString())+" removed exactly two native cargo mounts, cleared the cabin and handed the AI back to native flight.");
        }

        private static async UniTask FlyApproach(Airbase origin,Insertion method,float offset)
        {
            var definition=Definition(false);
            var prefab=definition.unitPrefab.GetComponent<Aircraft>();
            var loadout=Empty(definition);
            var rifle=Catalog.MountFor(Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD"),false);
            int index=Array.FindIndex(prefab.weaponManager.hardpointSets,p=>p.weaponOptions.Contains(rifle));
            Check(index>=0,"No native transport rack for the flight fixture.");
            loadout.WeaponSlots()[index]=rifle;
            var center=F.Get<Transform>(origin,"center").position+Vector3.right*offset;
            if(method==Insertion.Parachute)
                loadout.WeaponSlots()[index]=Catalog.MountFor(Array.FindIndex(Catalog.Specs,s=>s.Key=="MORTAR"),false);
            float startHeight=method==Insertion.Parachute?180f:60f;
            var carrier=Spawn(definition,loadout,center+new Vector3(75f,startHeight,0f),origin.CurrentHQ);
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            var site=Vector3.zero;
            bool found=false;
            for(int z=-220;z<=220&&!found;z+=35)
                for(int x=-160;x<=160&&!found;x+=35)
                    if(AIAircraftPolicy.TryLandSurface(center+new Vector3(x,0f,z),carrier,out site)&&
                        AIAircraftPolicy.GroundFootprint(carrier,site))found=true;
            Check(found,"No clear real terrain around the aircraft's airbase.");
            await UniTask.Delay(300);
            var pilot=carrier.pilots.First(p=>p!=null);
            var nativeState=F.Get<AIHeloCombatState>(pilot,"AIHeloCombatState");
            Check(nativeState!=null,"Native AI pilot was not initialized.");
            var plan=new InfantrySortiePlan{Method=method,Site=site.ToGlobalPosition(),Goal=site.ToGlobalPosition()};
            AIAircraftPolicy.Remember(carrier,plan);
            pilot.SwitchState(nativeState);
            var state=F.Get<PilotBaseState>(pilot,"currentState") as InfantryTransportPilotState;
            Check(state!=null,$"{method}: the regular pilot transition did not take ownership of authored cargo. Cargo={Transport.Fresh(carrier).Length}, state={F.Get<PilotBaseState>(pilot,"currentState")?.GetType().Name}");
            float until=Time.realtimeSinceStartup+86f,nextRecord=0f;
            bool heightChecked=false;
            while(!carrier.disabled&&Time.realtimeSinceStartup<until)
            {
                if(Time.time>=nextRecord)
                {
                    nextRecord=Time.time+5f;
                    Vector3 delta=plan.Site.ToLocalPosition()-carrier.transform.position;
                    Record($"Free flying Ibis {method}: relative {delta.ToString("F1")} radar {carrier.radarAlt:F1}, velocity {carrier.rb.velocity.ToString("F1")}, gear {carrier.gearDeployed}, throttle {carrier.GetInputs().throttle:F2}");
                }
                if(method==Insertion.Parachute&&state.ReleaseStarted&&!heightChecked)
                {
                    float height=(carrier.GlobalPosition()-plan.Site).y;
                    Check(height>=state.DropPlan.Height-28f,$"Ibis released during the climb at {height:F1} m.");
                    Record($"PASS: AI helicopter initiated HAHO at {height:F1} m above LZ.");
                    heightChecked=true;
                }
                if(state.ReleaseStarted&&Transport.Fresh(carrier).Length==0&&Transport.Carried(carrier).Length==0&&
                    !ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),state))
                {
                    Record($"PASS: native AI Ibis flew to real terrain, completed {method}, then changed to native departure.");
                    return;
                }
                await UniTask.Yield();
            }
            throw new InvalidOperationException("Native AI Ibis failed to complete its freely flown "+method+" sortie. Disabled="+carrier.disabled);
        }
        private static async UniTask FlyFixedWing(Airbase origin)
        {
            var definition=Encyclopedia.i.aircraft.FirstOrDefault(ChimeraCompatibility.Is);
            if(definition==null){Record("SKIP: optional Chimera is unavailable.");return;}
            var mount=Catalog.MountFor(Array.FindIndex(Catalog.Specs,s=>s.Key=="MORTAR"),false);
            var prefab=definition.unitPrefab.GetComponent<Aircraft>();
            int rack=Array.FindIndex(prefab.weaponManager.hardpointSets,p=>p.weaponOptions.Contains(mount));
            Check(rack>=0,"Chimera infantry mount was not registered.");
            var loadout=Empty(definition);
            loadout.WeaponSlots()[rack]=mount;
            var center=F.Get<Transform>(origin,"center").position;
            var from=center+new Vector3(0f,425f,-1620f);
            var faction=origin.CurrentHQ;
            var aircraft=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1f,default(LiveryKey),from.ToGlobalPosition(),
                Quaternion.identity,Vector3.forward*95f,null,faction,"AI fixed-wing drop fixture",1f,1f);
            UnitRegistry.persistentUnitLookup[aircraft.persistentID]=new PersistentUnit(aircraft,aircraft.persistentID);
            Vector3 at=default;
            bool found=false;
            for(int z=410;z>=-210&&!found;z-=25)
                for(int x=0;x<=180&&!found;x+=30)
                    if(AIAircraftPolicy.TryLandSurface(center+new Vector3(x,0f,z),aircraft,out at)&&
                        AIAircraftPolicy.GroundFootprint(aircraft,at,true))found=true;
            Check(found,"No clear LZ for the Chimera near the fixture airbase.");
            await UniTask.Delay(300);
            var pilot=aircraft.pilots.First(p=>p!=null);
            var nativeState=F.Get<AIPilotCombatModes>(pilot,"AICombatState");
            Check(nativeState!=null&&AIAircraftPolicy.FixedWing(aircraft),"Chimera did not get a fixed-wing pilot.");
            var plan=new InfantrySortiePlan{Method=Insertion.Parachute,Site=at.ToGlobalPosition(),Goal=at.ToGlobalPosition()};
            AIAircraftPolicy.Remember(aircraft,plan);
            pilot.SwitchState(nativeState);
            var state=F.Get<PilotBaseState>(pilot,"currentState") as InfantryTransportPilotState;
            Check(state!=null,"Chimera pilot did not accept the airborne sortie.");
            float until=Time.realtimeSinceStartup+86f,nextRecord=0f;
            while(!aircraft.disabled&&Time.realtimeSinceStartup<until)
            {
                if(Time.time>=nextRecord)
                {
                    nextRecord=Time.time+5f;
                    Vector3 delta=at-aircraft.transform.position;
                    Record($"Free flying Chimera: relative {delta.ToString("F1")} radar {aircraft.radarAlt:F1}, velocity {aircraft.rb.velocity.ToString("F1")}, throttle {aircraft.GetInputs().throttle:F2}, pitch {aircraft.GetInputs().pitch:F2}");
                }
                if(state.ReleaseStarted&&Transport.Fresh(aircraft).Length==0&&
                    !ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),state))
                {
                    Record("PASS: optional Chimera flew a forward drop run, cleared its parachute-equipped team, and resumed native flight.");
                    return;
                }
                await UniTask.Yield();
            }
            throw new InvalidOperationException("Chimera failed to complete a forward drop run. Disabled="+aircraft.disabled);
        }
        private static void NativeSelector(Aircraft carrier,Airbase origin,float terrain)
        {
            var faction=origin.CurrentHQ;
            var enemy=UnityEngine.Object.FindObjectsOfType<FactionHQ>().First(h=>h.IsServer&&h!=faction);
            var definition=Encyclopedia.i.vehicles.First(d=>d.vehicleType==VehicleType.MBT);
            var enemyPosition=new Vector3(810f,terrain+1f,810f);
            var target=Spawner.i.SpawnVehicle(definition.unitPrefab,enemyPosition.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,enemy,"Reported hostile tank",1,true,null);
            target.HQ.Value=enemy;
            target.SetHoldPosition(true);
            IndirectChecks068.Observe(faction,target);
            var old=Plugin.AllowAIInfantryLoadouts.Value;
            try
            {
                Plugin.AllowAIInfantryLoadouts.Value=true;
                var loadout=carrier.weaponManager.SelectAIAircraftWeapons(origin);
                var mounts=loadout.WeaponSlots().Where(Catalog.InfantryMount).ToArray();
                var keys=mounts.Select(m=>Catalog.Specs[Catalog.MountIndex(m,out _)].Key).ToArray();
                Check(mounts.Length>=2&&keys.Contains("PARATROOPER")&&keys.Contains("PARA_AT"),
                    "Native AI selector did not equip a troop/AT mix for a known tank near the drop zone: "+string.Join(", ",keys));
                Plugin.AllowAIInfantryLoadouts.Value=false;
                Check(!carrier.weaponManager.SelectAIAircraftWeapons(origin).WeaponSlots().Any(Catalog.InfantryMount),
                    "The automatic loadout opt-out failed.");
                Record("PASS: native loadout selector prepared complementary airborne squads for a faction-reported tank, and respected automatic loadout opt-out.");
            }
            finally
            {
                Plugin.AllowAIInfantryLoadouts.Value=old;
                target.DisableUnit();
                NativeContacts.Reset();
            }
        }
        internal static async UniTask CheckReleasePlan(FactionHQ faction,FactionHQ other,float floor)
        {
            File.WriteAllText(Report,"Calculated airborne releases and native manifest gating.\n");
            Check(AIAircraftPolicy.EvasionHeight(60f,2800f,0f)>2600f &&
                AIAircraftPolicy.EvasionHeight(1000f,2700f,-40f)>2700f &&
                AIAircraftPolicy.EvasionHeight(80f,125f,-5f)==80f &&
                AIAircraftPolicy.EvasionHeight(950f,760f,4f)==950f,"Evasion altitude guard altered low flight or climb requests.");
            Record("PASS: paused high-altitude helo delivery limits sudden dive demand, preserves low approaches and climbing.");

            var lz=new Vector3(0f,floor+.04f,0f).ToGlobalPosition();
            var origin=lz+Vector3.back*5400f+Vector3.up*280f;
            var definition=Definition(false);
            var scout=Spawn(definition,Empty(definition),origin.ToLocalPosition(),faction);
            TransportOverhaulChecks.Register(scout);
            scout.enabled=false;
            foreach(var pilot in scout.pilots)if(pilot!=null)pilot.enabled=false;
            Check(AIInsertionRelease.Plan(scout,origin,lz,2,Vector3.forward,3f,out var haho)&&
                haho.Height>=330f&&haho.Height<1700f&&ParaFlight.Horizontal(haho.Drop-lz).magnitude>=1150f,
                $"Clear HAHO did not plan an early standoff release: distance={ParaFlight.Horizontal(haho.Drop-lz).magnitude:F0}, height={haho.Height:F0}.");
            Check(AIInsertionRelease.Plan(scout,origin,lz,1,Vector3.forward,3f,out var halo)&&
                halo.Height>=390f,"HALO did not account for the game canopy opening height.");
            var course=haho.Course;
            var sideways=Vector3.Cross(course,Vector3.up);
            var arrival=haho.Commit+Vector3.up*(haho.Height+20f);
            Check(AIInsertionRelease.Ready(haho,2,arrival+sideways*125f,course*haho.Cruise,haho.Height)&&
                !AIInsertionRelease.Ready(haho,2,arrival+sideways*220f,course*haho.Cruise,haho.Height)&&
                !AIInsertionRelease.Ready(haho,2,arrival+sideways*125f-Vector3.up*55f,course*haho.Cruise,haho.Height)&&
                !AIInsertionRelease.Ready(haho,2,arrival+course*125f,course*haho.Cruise,haho.Height),
                "Steerable cross-track tolerance accepted an overshoot, a low pass or an unreachable offset.");
            Check(AIInsertionRelease.Ready(haho,2,arrival,course*haho.Cruise,haho.Height)&&
                !AIInsertionRelease.Ready(haho,2,arrival,course*haho.Cruise,haho.Height,8f)&&
                AIInsertionRelease.Ready(haho,2,arrival+Vector3.up*160f,course*haho.Cruise,haho.Height+160f,1f),
                "A centred pass did not check both ends of the moving exit stream.");
            foreach(var step in new[]{.0166667f,.05f,.1f})
            {
                float height=40f,sink=20f;
                while(height>0f)
                {
                    sink=Mathf.MoveTowards(sink,Mathf.Min(20f,ParaFlight.SafeSink(height)),10f*step);
                    height-=step*sink;
                }
                Check(sink<4f,"Steep descent exceeded the flare envelope.");
            }
            Record("PASS: leading and trailing release checks, steep approach braking at three time steps.");
            var obstacle=new GameObject("Airborne overlap check");
            try
            {
                var shape=obstacle.AddComponent<BoxCollider>();
                var top=new Vector3(172f,floor+31f,-285f);
                obstacle.transform.position=top-Vector3.up*.5f;
                Physics.SyncTransforms();
                Check(AirDrop.ResolveContact(shape,top+Vector3.up*.12f,Vector3.down,out var hit)&&
                    (hit.point-top).sqrMagnitude<.01f&&!AirDrop.ResolveContact(shape,top+Vector3.up*25f,Vector3.down,out _),
                    "A canopy starting against the ground failed to resolve a nearby contact.");
                Record("PASS: initial overlap resolves to the local surface and rejects a distant hit.");
            }
            finally {UnityEngine.Object.Destroy(obstacle);}
            float baseline=ParaFlight.Horizontal(haho.Drop-lz).magnitude;
            var offsetCourse=Quaternion.AngleAxis(17f,Vector3.up)*course;
            var curve=lz-offsetCourse*(baseline+haho.LeadTime*haho.Cruise)+Vector3.up*(haho.Height+35f);
            Check(AIInsertionRelease.TurningIntercept(haho,2,curve,offsetCourse*haho.Cruise,haho.Height)&&
                !AIInsertionRelease.TurningIntercept(haho,2,curve,-offsetCourse*haho.Cruise,haho.Height)&&
                !AIInsertionRelease.TurningIntercept(haho,2,curve+offsetCourse*220f,offsetCourse*haho.Cruise,haho.Height)&&
                !AIInsertionRelease.TurningIntercept(haho,0,curve,offsetCourse*haho.Cruise,haho.Height),
                "A turning parachute approach accepted the wrong type, direction, or stand-off.");

            Check(AIInsertionRelease.Plan(scout,origin,lz,0,Vector3.forward,3f,out var standard),"No standard release profile.");
            var initial=standard.Commit+Vector3.up*standard.Height;
            var velocity=standard.Course*standard.Cruise;
            Check(AIInsertionRelease.Ready(standard,0,initial,velocity,standard.Height),
                "Actual forward velocity and drop estimate disagreed at the calculated standard commit point.");
            Check(!AIInsertionRelease.Ready(standard,0,initial,Vector3.zero,standard.Height)&&
                !AIInsertionRelease.Ready(standard,0,initial+standard.Course*180f,velocity,standard.Height),
                "Standard release accepted a hover or an overshoot.");
            Record($"PASS: clear HAHO {baseline:F0} m out at {haho.Height:F0} m, HALO at {halo.Height:F0} m. Standard CCIP accepts the moving intercept only.");

            var stockAA=Encyclopedia.i.vehicles.First(d=>d.vehicleType==VehicleType.AAA);
            var threats=new List<GroundVehicle>();
            try
            {
                foreach(float x in new[]{-32f,32f})
                {
                    var unit=Spawner.i.SpawnVehicle(stockAA.unitPrefab,(lz+Vector3.right*x).ToLocalPosition().ToGlobalPosition(),
                        Quaternion.identity,Vector3.zero,other,"Reported in-game AA",1f,true,null);
                    unit.HQ.Value=other;unit.enabled=false;
                    UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
                    foreach(var turret in unit.GetComponentsInChildren<Turret>(true))turret.enabled=false;
                    IndirectChecks068.Observe(faction,unit);
                    threats.Add(unit);
                }
                Check(AIInsertionRelease.Plan(scout,origin,lz,2,Vector3.forward,3f,out var defended)&&
                    ParaFlight.Horizontal(defended.Drop-lz).magnitude>baseline+200f&&defended.Height>haho.Height&&
                    defended.Cruise>haho.Cruise,
                    $"Reported AA did not move the release outward/upward (clear={baseline:F0}/{haho.Height:F0}, defended={ParaFlight.Horizontal(defended.Drop-lz).magnitude:F0}/{defended.Height:F0}).");
                Record($"PASS: two reported stock AA guns moved the HAHO release from {baseline:F0} m to {ParaFlight.Horizontal(defended.Drop-lz).magnitude:F0} m with a higher, faster planned approach.");
            }
            finally
            {
                foreach(var unit in threats){faction.trackingDatabase.Remove(unit.persistentID);unit.DisableUnit();}
                NativeContacts.Reset();
            }
            await UniTask.WhenAll(Exercise(faction,Insertion.Parachute,floor,330f),
                Exercise(faction,Insertion.Parachute,floor,-330f,true));
        }

        internal static async UniTask CheckInterruptedAssignments(FactionHQ faction,float terrain)
        {
            File.WriteAllText(Report,"Pilot switch test: editor LZ and automatic transport, with a synthetic pause.\n");
            bool oldRelease=Plugin.AllowAIAircraftInfantry.Value;
            Plugin.AllowAIAircraftInfantry.Value=true;
            var flights=new List<(Aircraft Carrier,Pilot Pilot,InfantrySortiePlan Plan,PilotBaseState Native)>();
            try
            {
                foreach(var test in new[]{(authored:true,wing:false),(authored:false,wing:false),(authored:true,wing:true)})
                {
                    bool authored=test.authored,wing=test.wing;
                    float x=wing?905f:authored?-280f:280f;
                    var definition=wing?Encyclopedia.i.aircraft.First(MercatorCompatibility.Is):Definition(false);
                    var loadout=Empty(definition);
                    var mount=Catalog.MountFor(Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD"),wing);
                    var prefab=definition.unitPrefab.GetComponent<Aircraft>();
                    int slot=Array.FindIndex(prefab.weaponManager.hardpointSets,s=>s.weaponOptions.Contains(mount));
                    Check(slot>=0,"No native transport hardpoint.");
                    loadout.WeaponSlots()[slot]=mount;
                    if(wing)
                    {
                        int second=Array.FindIndex(prefab.weaponManager.hardpointSets,slot+1,s=>s.weaponOptions.Contains(mount));
                        Check(second>=0,"No second parachute-equipped Mercator mount.");
                        loadout.WeaponSlots()[second]=mount;
                    }
                    var spawn=new Vector3(x,terrain+(wing?250f:90f),wing?-2310f:-190f);
                    var carrier=Spawn(definition,loadout,spawn,faction);
                    await UniTask.Delay(225);
                    TransportOverhaulChecks.Register(carrier);
                    try{carrier.weaponManager.InitializeWeaponManager();}
                    catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
                    foreach(var cargo in Transport.Fresh(carrier))cargo.GetComponent<CabinPassengers>()?.Ensure();
                    Check(Transport.Fresh(carrier).Length==(wing?2:1),"Incorrect transport manifest.");
                    var pilot=carrier.pilots.First(p=>p!=null);
                    PilotBaseState native,combat;
                    if(wing)
                    {
                        var cargoState=F.Get<AIPilotTransportState>(pilot,"AITransportState")??new AIPilotTransportState(carrier);
                        var combatState=F.Get<AIPilotCombatModes>(pilot,"AICombatState")??new AIPilotCombatModes(carrier);
                        F.Set(pilot,"AITransportState",cargoState);
                        F.Set(pilot,"AICombatState",combatState);
                        native=cargoState;combat=combatState;
                    }
                    else
                    {
                        var cargoState=F.Get<AIHeloTransportState>(pilot,"AIHeloTransportState")??new AIHeloTransportState(carrier);
                        var combatState=F.Get<AIHeloCombatState>(pilot,"AIHeloCombatState")??new AIHeloCombatState(pilot);
                        F.Set(pilot,"AIHeloTransportState",cargoState);
                        F.Set(pilot,"AIHeloCombatState",combatState);
                        native=cargoState;combat=combatState;
                    }
                    pilot.enabled=false;
                    carrier.enabled=false;
                    carrier.rb.isKinematic=true;
                    F.Set(carrier,"radarAlt",wing?250f:90f);
                    Check(!carrier.IsLanded(),"Pause requires an airborne carrier.");
                    var point=new Vector3(x,terrain+.04f,100f).ToGlobalPosition();
                    if(authored)AircraftLandingZones.AttachSpawnOrder(carrier,new AircraftLandingZones.Order{Point=point,Mode=wing?EditorInsertion.Parachute:EditorInsertion.Ground});
                    var plan=new InfantrySortiePlan{Method=wing?Insertion.Parachute:Insertion.Ground,Site=point,Goal=point,Authored=authored};
                    var active=new InfantryTransportPilotState(plan);
                    AIAircraftPolicy.Remember(carrier,plan);
                    pilot.SwitchState(active);
                    if(wing)
                    {
                        CheckParallelRamp(carrier);
                        var load=Transport.Fresh(carrier);
                        Check(AIInsertionRelease.RampForecast(carrier,load,out float mean,out float aft)&&aft>0f,
                            "Mercator ramp geometry unavailable.");
                        Check(AIInsertionRelease.RampForecast(carrier,load.Take(1).ToArray(),out float smaller,out _)&&mean>smaller,
                            "Adding a second squad did not increase the measured jump stream lead.");
                        var drop=active.DropPlan;
                        Check(drop.Valid&&Mathf.Abs(drop.LeadTime-mean)<.01f&&Mathf.Abs(drop.ExitAft-aft)<.01f,
                            "Fixed-wing pilot lost the physical release forecast.");
                        var velocity=drop.Course*drop.Cruise;
                        var atCommit=drop.Commit+Vector3.up*drop.Height;
                        Check(AIInsertionRelease.Ready(drop,0,atCommit,velocity,drop.Height)&&
                            !AIInsertionRelease.Ready(drop,0,atCommit-velocity,velocity,drop.Height)&&
                            !AIInsertionRelease.Ready(drop,0,atCommit+velocity,velocity,drop.Height),
                            "Fixed-wing standard release must accept the centred pass and reject early/late releases.");
                        Record($"PASS: Mercator ramp lead {smaller:F2} s for one team, {mean:F2} s for two, aft {aft:F1} m.");
                    }
                    pilot.SwitchState(native);
                    Check(ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),active),
                        "An active infantry delivery was replaced by native transport.");
                    active.CancelForReplacement();
                    string reason="synthetic interruption";
                    AIAircraftPolicy.EndOrPause(carrier,false,false,true,ref reason);
                    pilot.SwitchState(combat);
                    pilot.SwitchState(native);
                    Check(ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),combat),
                        "Native transport replaced the paused assignment before the retry guard.");
                    flights.Add((carrier,pilot,plan,native));
                }
                float until=Time.realtimeSinceStartup+30f;
                while(Time.realtimeSinceStartup<until)
                {
                    bool allReady=true;
                    foreach(var flight in flights)
                    {
                        if(!(F.Get<PilotBaseState>(flight.Pilot,"currentState") is InfantryTransportPilotState))
                            flight.Pilot.SwitchState(flight.Native);
                        var state=F.Get<PilotBaseState>(flight.Pilot,"currentState");
                        Check(!(state is AIHeloTransportState||state is AIPilotTransportState),"Native cargo state took over while the infantry sortie was paused.");
                        if(state is InfantryTransportPilotState resumed)
                        {
                            Check(ReferenceEquals(F.Get<InfantrySortiePlan>(resumed,"plan"),flight.Plan) &&
                                F.Get<GlobalPosition>(resumed,"site")==flight.Plan.Site,"The original plan or point was replaced.");
                        }
                        else allReady=false;
                    }
                    if(allReady)
                    {
                        Record("PASS: actual Pilot.SwitchState kept the same plan and landing point for editor and automatic helicopters and an editor Mercator before and after interruption.");
                        return;
                    }
                    await UniTask.Delay(500,ignoreTimeScale:true);
                }
                throw new InvalidOperationException("The paused transport assignments did not resume.");
            }
            finally
            {
                Plugin.AllowAIAircraftInfantry.Value=oldRelease;
            }
        }

        private static void CheckSavedSlots()
        {
            var definition=Definition(false);
            var sets=definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            int extra=Array.FindIndex(sets,CargoConfiguration.Extra);
            Check(extra>0,"No synthetic cargo slots to exercise.");
            var load=Empty(definition);
            var rifle=Catalog.MountFor(Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD"),false);
            int index=Array.FindIndex(sets,set=>set.weaponOptions.Contains(rifle));
            Check(index>=0&&index<extra,"Ibis native cabin slot missing.");
            load.WeaponSlots()[index]=rifle;
            var original=load.WeaponSlots().ToArray();
            load.WeaponSlots().RemoveRange(extra,sets.Length-extra);
            Check(AircraftLandingZones.CompleteCargoSlots(sets,load)&&load.WeaponSlots().SequenceEqual(original)&&
                !AircraftLandingZones.CompleteCargoSlots(sets,load),"Saved manifest was not restored exactly once.");
            load.WeaponSlots().RemoveRange(extra-1,sets.Length-extra+1);
            Check(!AircraftLandingZones.CompleteCargoSlots(sets,load),"A missing native station was guessed.");
            load.WeaponSlots().Add(null);
            load.WeaponSlots()[index]=null;
            Check(!AircraftLandingZones.CompleteCargoSlots(sets,load),"Stock mission loadout changed.");
            Record("PASS: missing infantry-only slots restored once. Missing native slots and stock manifests untouched.");
        }

        private static void CheckParallelRamp(Aircraft a)
        {
            var original=Transport.AirdropPattern(a);
            var deck=Cabin.For(a);
            var limit=Dismount.SafeRampLane(a);
            try
            {
                foreach(byte mode in new byte[]{0,2,1})
                {
                    Transport.SetAirdropMode(a.persistentID.Id,mode);
                    int width=AirDrop.RampWidth(a,deck,limit);
                    Check(width==(mode==1?4:1),"Incorrect file count for selected aircraft pattern.");
                }
                Check(AirDrop.RampWidth(a,deck,1.3f)==2&&
                    AirDrop.RampWidth(a,new Cabin.Layout{DoubleBenches=false},limit)==2&&
                    Transport.PatternName(a)=="FOUR FILES","Narrow deck or ramp incorrectly accepted four files.");
                Check(DoorRouting.Geometry(a,0,false,out var entry,out var lip,out _),"Missing rear ramp.");
                var passengers=new List<FlightMember>();
                var last=new float[4];
                var counts=new int[4];
                for(int seat=0;seat<Mathf.Min(deck.Seats,96);seat++)
                {
                    var m=new FlightMember{CabinStart=deck.Seat(seat)};
                    var start=a.transform.TransformPoint(m.CabinStart);
                    var inside=entry;var exit=lip;
                    AirDrop.RampPath(m,4,limit,true,a.transform.right,ref inside,ref exit);
                    float dx=Vector3.Dot(exit-lip,a.transform.right);
                    Check(Mathf.Abs(dx)<=limit+.001f&&Mathf.Sign(dx)==Mathf.Sign(m.CabinStart.x)&&
                        Mathf.Abs(m.ExitLane)==1&&m.RampFile==seat%4,
                        "An aisle crossed the cabin, left the ramp, or changed the wire lane.");
                    m.MinimumExitAt=AirDrop.EarliestExit(start,inside,exit,a.transform.right,false,4);
                    passengers.Add(m);
                }
                float interval=AirDrop.RampInterval(a,4);
                float mean=AirDrop.ScheduleRamp(passengers,interval,AirDrop.PartnerInterval(a),4);
                foreach(var member in passengers.OrderBy(m=>m.CabinExitAt))
                {
                    int file=member.RampFile;
                    Check(member.CabinExitAt>=member.MinimumExitAt&&
                        member.CabinExitAt-last[file]>=Mathf.Max(interval,.72f/AirDrop.RampPace(4))-.001f,
                        "Four-file schedule violated seat traversal or headway.");
                    last[file]=member.CabinExitAt;
                    counts[file]++;
                }
                Check(Math.Abs(mean-passengers.Average(m=>m.CabinExitAt))<.002f&&
                    counts.Max()-counts.Min()<=1&&counts.Min()>0,"Ramp schedule is skewed or lost the mean exit.");
                Record($"PASS: {passengers.Count} seats, four separated paths, {counts.Min()}-{counts.Max()} per file, mean {mean:F2}s. Narrow exit and manual patterns preserved.");
            }
            finally { Transport.SetAirdropMode(a.persistentID.Id,original); }
        }

        // Observe an objective handoff without supplying orders, touching
        // navigation state or prolonging the aircraft's own assignment.
        private sealed class FollowGround
        {
            private readonly float begin=Time.time;
            private readonly GlobalPosition target;
            private readonly float startDistance;
            private readonly uint id;
            private float next=.5f;
            internal bool Finished;
            internal FollowGround(Squad s,GlobalPosition goal)
            {
                target=goal;
                id=s.Vehicle.persistentID.Id;
                startDistance=ParaFlight.Horizontal(s.transform.position-target.ToLocalPosition()).magnitude;
            }
            internal void Poll(Squad s)
            {
                float elapsed=Time.time-begin;
                if(Finished||elapsed<next)return;
                if(s==null||s.Vehicle==null||s.Vehicle.disabled||s.AliveCount==0)
                {
                    Record($"Ground track team={id} lost after {elapsed:F1}s.");
                    Finished=true;
                    return;
                }
                float range=ParaFlight.Horizontal(s.transform.position-target.ToLocalPosition()).magnitude;
                float residual=ParaFlight.Horizontal(s.Destination-target).magnitude;
                Record($"Ground track team={id} elapsed={elapsed:F1} objective={range:F1} progress={startDistance-range:F1} dest={s.HasDestination} targetOffset={residual:F1} manual={s.ManualDestination} autonomous={s.AutonomousObjectives} alive={s.AliveCount} speed={s.WalkingSpeed:F1}.");
                next+=15f;
                Finished=elapsed>=60f;
            }
        }

        internal static async UniTask ObserveAuthored(Mission mission)
        {
            File.WriteAllText(Report,"Authored aircraft delivery, freely flown pilots and native terrain.\n");
            Check(ReferenceEquals(mission,MissionManager.CurrentMission),"The requested air mission is not active.");
            var orders=mission.aircraft.Where(a=>AircraftLandingZones.Get(a)!=null).ToArray();
            Check(orders.Length>0,"No authored delivery points in the mission.");
            landingLosses=0;
            observing=true;
            var manifests=new Dictionary<SavedAircraft,HashSet<Squad>>();
            var initial=new Dictionary<SavedAircraft,int>();
            var exited=new Dictionary<Squad,int>();
            bool observeGround=Environment.GetCommandLineArgs().Contains("--infantry-follow-ground");
            var watches=new Dictionary<Squad,FollowGround>();
            var touched=new HashSet<FlightMember>();
            var jumped=new HashSet<FlightMember>();
            bool late=false;
            var missing=new HashSet<SavedAircraft>();
            var next=new Dictionary<SavedAircraft,float>();
            var lastState=new Dictionary<SavedAircraft,PilotBaseState>();
            var landed=new HashSet<Squad>();
            var released=new HashSet<SavedAircraft>();
            TimeScaleManager.Scale=3f;
            float t=Time.time,until=Time.realtimeSinceStartup+690f;
            foreach(var order in orders)
            {
                manifests[order]=new HashSet<Squad>();
                next[order]=0f;
            }
            // Keep the original deadline visible. Continue observing long enough
            // to tell a late release from an uncompleted assignment or a loss.
            while((Time.time-t<900f) && Time.realtimeSinceStartup<until)
            {
                if(!late&&Time.time-t>=330f)
                {
                    late=true;
                    Record($"330s checkpoint: {released.Count}/{orders.Length} handoffs, {landed.Count} on foot, {missing.Count} carriers lost.");
                }
                bool all=true;
                foreach(var saved in orders)
                {
                    var goal=AircraftLandingZones.Get(saved);
                    var mode=goal.Mode;
                    var teams=manifests[saved];
                    // Native aircraft may despawn at their pad before the last parachutist
                    // regroups. Keep observing the released squad identities independently.
                    foreach(var s in teams)
                    {
                        if(landed.Contains(s))
                        {
                            if(observeGround&&watches.TryGetValue(s,out var check))check.Poll(s);
                            continue;
                        }
                        Check(s!=null&&s.Vehicle!=null&&!s.Vehicle.disabled&&s.AliveCount>0,
                              $"{saved.UniqueName} lost a released squad before regrouping at {Time.time-t:F1}s.");
                        if(s.Flight?.Members!=null)
                            foreach(var member in s.Flight.Members)
                            {
                                if(member.ExitTime>0f&&jumped.Add(member))
                                    Record($"{member.ExitTime-t:F3}s Depart {s.Spec.Key} team={s.Vehicle.persistentID.Id} lane={member.ExitLane} file={member.RampFile} deckX={member.CarrierLocal.x:F2} mode={s.Flight.JumpMode} cabin={member.ExitTime-s.Flight.Started:F3}.");
                                if(member.Landed&&touched.Add(member))
                                    Record($"{Time.time-t:F1}s Touchdown {s.Spec.Key} team={s.Vehicle.persistentID.Id} offset={ParaFlight.Horizontal(member.LandingPoint-goal.Point).magnitude:F1} m.");
                            }
                        if(s.Flight!=null&&s.Mode==SquadMode.Paradropping&&
                            (!exited.TryGetValue(s,out var waiting)||waiting!=s.Flight.Waiting))
                        {
                            exited[s]=s.Flight.Waiting;
                            Record($"{Time.time-t:F1}s {s.Spec.Key} team={s.Vehicle.persistentID.Id} exit={s.Flight.Portal}, waiting={s.Flight.Waiting}, cabin={Time.time-s.Flight.Started:F1}s.");
                        }
                        if(s.Mode==SquadMode.Ground&&s.AliveCount>0&&landed.Add(s))
                        {
                            if(observeGround)watches.Add(s,new FollowGround(s,goal.Point));
                            Record($"{Time.time-t:F1}s {s.Spec.Key} on foot, survivors={s.AliveCount}, offset={ParaFlight.Horizontal(s.transform.position-goal.Point.ToLocalPosition()).magnitude:F1} m, team={s.Vehicle.persistentID.Id}.");
                        }
                    }
                    if(released.Contains(saved))
                    {
                        if(!teams.All(landed.Contains))all=false;
                        continue;
                    }
                    if(!(saved.Unit is Aircraft a)||a==null||a.disabled)
                    {
                        if(initial.ContainsKey(saved)&&missing.Add(saved))Record($"{Time.time-t:F1}s {saved.UniqueName} unavailable before handoff.");
                        all=false;continue;
                    }
                    var pilot=a.pilots.FirstOrDefault(p=>p!=null);
                    var state=pilot==null?null:F.Get<PilotBaseState>(pilot,"currentState");
                    var move=state as InfantryTransportPilotState;
                    var passengers=Transport.Fresh(a);
                    if(next[saved]==0f)
                    {
                        var ap=a.GetAircraftParameters();
                        var layout=Cabin.For(a);
                        Record($"Deck #{a.persistentID.Id} halfWidth={layout.HalfWidth:F2} doubleBenches={layout.DoubleBenches} rampLimit={Dismount.SafeRampLane(a):F2} rearOnly={DoorRouting.RearRampOnly(a.definition)} walk={DeploymentTempo.Walking:F2} files={AirDrop.RampWidth(a,layout,Dismount.SafeRampLane(a))} cadence={AirDrop.RampInterval(a,AirDrop.RampWidth(a,layout,Dismount.SafeRampLane(a)),AirDrop.BriskDeck(a,layout)):F2} dt={Time.fixedDeltaTime:F3}.");
                        if(Dismount.TryAnchors(a,out var threshold,out var edge))
                            Record($"Ramp #{a.persistentID.Id} at rest threshold={a.transform.InverseTransformPoint(threshold)} edge={a.transform.InverseTransformPoint(edge)}.");
                        Record($"Aircraft #{a.persistentID.Id} max={ap.maxSpeed:F1} corner={ap.cornerSpeed:F1} approach={ap.approachSpeed:F1} landing={ap.landingSpeed:F1} turn={ap.turningRadius:F1}");
                        var planned=saved.savedLoadout.Selected.OfType<SavedWeaponMount>().Select(m=>m.Key)
                            .Where(k=>Catalog.InfantryMounts.Any(m=>m.jsonKey==k)).OrderBy(k=>k).ToArray();
                        var loaded=a.loadout.WeaponSlots().Where(Catalog.InfantryMount).Select(m=>m.jsonKey).OrderBy(k=>k).ToArray();
                        Record($"{saved.UniqueName} saved slots={saved.savedLoadout.Selected.Count}, live slots={a.loadout.WeaponSlots().Count}, squads=[{string.Join(",",loaded)}].");
                        // A carrier starting inside its release window can already
                        // have spent its rails in the first native physics step.
                        // Account for those exact squad identities, never a missing rail.
                        var actual=passengers.Select(p=>p.definition.unitPrefab.GetComponent<Squad>().Spec.Key)
                            .Concat(Squad.Live.Where(s=>s!=null&&s.CarrierId==a.persistentID.Id&&
                                (s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Paradropping)).Select(s=>s.Spec.Key)).OrderBy(k=>k);
                        var expected=a.loadout.WeaponSlots().Where(Catalog.InfantryMount)
                            .Select(m=>m.prefab.GetComponent<MountedUnit>().definition.unitPrefab.GetComponent<Squad>().Spec.Key).OrderBy(k=>k);
                        Check(planned.Length>0&&planned.SequenceEqual(loaded)&&expected.SequenceEqual(actual),
                            $"{saved.UniqueName} did not spawn with its authored manifest [{string.Join(",",planned)}].");
                        initial[saved]=planned.Length;
                    }
                    foreach(var s in Squad.Live)
                    {
                        if(s==null||s.CarrierId!=a.persistentID.Id||
                            s.Mode!=SquadMode.Deploying && s.Mode!=SquadMode.Paradropping)continue;
                        if(teams.Add(s))
                        {
                            Check((mode!=EditorInsertion.Parachute&&mode!=EditorInsertion.Haho&&mode!=EditorInsertion.Halo)||
                                s.Mode==SquadMode.Paradropping,"Airborne order fell back to a ground exit.");
                            if(mode==EditorInsertion.Ground||mode==EditorInsertion.HotDrop)
                                Check(s.Mode==SquadMode.Deploying,"Ground order did not use a ground exit.");
                            if(mode==EditorInsertion.FastRope)
                                Check(s.Flight!=null&&s.Flight.RopeMode,"Fast rope order used another exit.");
                            if(mode==EditorInsertion.Haho||mode==EditorInsertion.Halo||mode==EditorInsertion.Parachute)
                            {
                                int expected=mode==EditorInsertion.Parachute||!ParachutePlan.Capable(s.Spec)?0:mode==EditorInsertion.Haho?2:1;
                                Check(s.Flight!=null&&!s.Flight.RopeMode&&s.Flight.JumpMode==expected,
                                    $"Requested {mode} but {s.Spec.Key} used mode {s.Flight?.JumpMode}.");
                            }
                            string operation=s.Flight==null?"Ground":s.Flight.RopeMode?"Fast rope":ParachutePlan.Name(s.Flight.JumpMode);
                            Record($"{Time.time-t:F1}s {operation} {s.Spec.Key} entered {s.Mode}, height={(a.GlobalPosition()-goal.Point).y:F0} m.");
                        }
                    }
                    if(Time.time>=next[saved]||!lastState.TryGetValue(saved,out var prior)||!ReferenceEquals(prior,state))
                    {
                        lastState[saved]=state;
                        next[saved]=Time.time+((a.rb.velocity.y < -15f || a.GetMissileWarningSystem()?.IsWarning()==true)?1f:10f);
                        var offset=ParaFlight.Horizontal(a.GlobalPosition()-goal.Point);
                        Record($"{Time.time-t:F1}s {saved.UniqueName} {mode} {state?.GetType().Name} LZ={offset.magnitude:F0} m agl={a.radarAlt:F0} m rel={(a.GlobalPosition()-goal.Point).y:F0} m speed={a.rb.velocity.magnitude:F1} release={move?.ReleaseStarted} fresh={passengers.Length} fuel={a.GetFuelLevel():P1} warning={a.GetMissileWarningSystem()?.IsWarning()} id={a.persistentID.Id} vy={a.rb.velocity.y:F1} nose={a.transform.forward.y:F2} hp={a.GetAllParts().Where(p=>p!=null).Sum(p=>Mathf.Max(0f,p.hitPoints)):F1} liveParts={a.GetAllParts().Count(p=>p!=null && p.hitPoints>0)}.");
                        if(move!=null&&move.DropPlan.Valid)
                            Record(AIInsertionRelease.Describe(a,move.DropPlan));
                        if(mode==EditorInsertion.Automatic&&a.NetworkHQ!=null)
                        {
                            var credits=F.Get<Dictionary<PersistentID,float>>(a,"damageCredit");
                            var sources=credits==null?"":string.Join(",",credits.Select(c=>c.Key.TryGetUnit(out var unit)&&unit!=null?
                                $"{unit.definition.unitName}#{unit.persistentID.Id}":c.Key.Id.ToString()));
                            var at=goal.Point.ToLocalPosition();
                            var reports=NativeContacts.For(a.NetworkHQ).Where(u=>u!=null&&u is Aircraft&&!u.disabled)
                                .Select(u=>AIAircraftPolicy.ReportedPosition(a.NetworkHQ,u)-at)
                                .Where(d=>d.sqrMagnitude<8000f*8000f).Select(d=>$"{d.magnitude:F0}/{d.y:F0}");
                            var aa=AIInsertionRelease.ReportedDefenses(a,at);
                            Record($"Context #{a.persistentID.Id} sources={sources} airRange/height={string.Join(",",reports)} here={AIInsertionRelease.RiskAt(a.transform.position,aa):F2} LZ={AIInsertionRelease.RiskAt(at+Vector3.up*80f,aa):F2}.");
                        }
                    }
                    if(teams.Count==initial[saved] && passengers.Length==0 && move==null && released.Add(saved))
                    {
                        Check(Transport.Carried(a).Length==0&&!teams.Any(s=>s!=null&&s.Mode==SquadMode.Carried),
                            saved.UniqueName+" left the delivery with passengers reseated.");
                        Record($"{Time.time-t:F1}s {mode} all cargo clear and pilot departed.");
                    }
                    if(!initial.TryGetValue(saved,out int count)||teams.Count!=count||!released.Contains(saved)||
                        !teams.All(landed.Contains))all=false;
                }
                if(orders.All(order=>released.Contains(order)||missing.Contains(order)&&initial.ContainsKey(order))&&
                    orders.Any(order=>!released.Contains(order))&&
                    orders.Where(released.Contains).All(order=>manifests[order].All(landed.Contains))&&watches.Values.All(watch=>watch.Finished))
                    throw new InvalidOperationException($"Carrier lost before delivery. {released.Count}/{orders.Length} handoffs, {landed.Count} grounded squads.");
                if(all&&watches.Values.All(watch=>watch.Finished))
                {
                    Check(landingLosses==0,$"{landingLosses} landing casualties were recorded before regroup.");
                    Record($"PASS: {orders.Length} authored transports delivered {landed.Count} squads to the ground and left their drop states.");
                    return;
                }
                await UniTask.Delay(150);
            }
            foreach(var pair in manifests)
                foreach(var team in pair.Value.Where(s=>!landed.Contains(s)))
                    Record(team==null?$"{pair.Key.UniqueName}: squad removed before regroup.":
                        $"{pair.Key.UniqueName}: {team.Spec.Key}, mode={team.Mode}, alive={team.AliveCount}, waiting={team.Flight?.Waiting}.");
            throw new InvalidOperationException($"Authored flights only completed {released.Count}/{orders.Length} deliveries with {landed.Count} grounded squads.");
        }

        internal static async UniTask Run(float terrain)
        {
            File.WriteAllText(Report,"Native pilot transport, mixed loadouts and manifest clearance.\n");
            CheckSavedSlots();
            var origin=UnityEngine.Object.FindObjectsOfType<Airbase>().First(a=>a.CurrentHQ!=null&&!a.disabled);
            var faction=origin.CurrentHQ;
            float oldFunds=faction.factionFunds;
            bool oldRelease=Plugin.AllowAIAircraftInfantry.Value;
            try
            {
                Plugin.AllowAIAircraftInfantry.Value=true;
                faction.SetFunds(40f);
                var definition=Definition(true);
                var carrier=Spawn(definition,Empty(definition),new Vector3(700f,terrain+90f,-550f),faction);
                await UniTask.Delay(200);
                TransportOverhaulChecks.Register(carrier);
                foreach(var pilot in carrier.pilots)if(pilot!=null)pilot.enabled=false;
                carrier.enabled=false;
                var goal=new Vector3(700f,terrain+.04f,100f).ToGlobalPosition();
                Check(AIAircraftPolicy.PlanAt(carrier,goal,InfantrySortiePlan.Intent.Reinforce,true,out var ground)&&
                    ground.Method==Insertion.Ground,"Planner did not choose a clear landing over an airdrop.");
                var combat=Empty(definition);
                ground.Armor=true;ground.AirThreat=true;
                int count=AIAircraftPolicy.Fill(carrier,origin,combat,ground);
                var keys=combat.WeaponSlots().Where(Catalog.InfantryMount).Select(m=>Catalog.Specs[Catalog.MountIndex(m,out _)].Key).ToArray();
                Record("General loadout "+count+": "+string.Join(", ",keys));
                Check(count>=3&&keys.Contains("AT_SQUAD")&&keys.Contains("MANPADS")&&!keys.Contains("SAR_TEAM"),
                    "Regular sortie did not mix infantry, AT and AA.");
                var rescue=Empty(definition);
                ground.Purpose=InfantrySortiePlan.Intent.Rescue;
                AIAircraftPolicy.Fill(carrier,origin,rescue,ground);
                Check(rescue.WeaponSlots().Count(m=>Catalog.InfantryMount(m)&&Catalog.Specs[Catalog.MountIndex(m,out _)].Key=="SAR_TEAM")==1,
                    "A rescue sortie failed to select exactly one SAR squad.");
                var airborne=Empty(definition);
                ground.Method=Insertion.Parachute;ground.Purpose=InfantrySortiePlan.Intent.Assault;
                Check(AIAircraftPolicy.Fill(carrier,origin,airborne,ground)>=2,"Airborne package lacked multiple squads.");
                foreach(var mount in airborne.WeaponSlots().Where(Catalog.InfantryMount))
                    Check(ParachutePlan.Capable(Catalog.Specs[Catalog.MountIndex(mount,out var kit)])||kit,"Unqualified cargo selected for a drop.");
                Record("PASS: safe site prefers landing; combat cargo mixes AT/AA; one rescue team on CSAR; airborne loads all carry chutes.");
                NativeSelector(carrier,origin,terrain);
                if(Environment.GetCommandLineArgs().Contains("--infantry-mercator-full"))
                {
                    var jet=Encyclopedia.i.aircraft.First(MercatorCompatibility.Is);
                    var heavy=Spawn(jet,Empty(jet),new Vector3(1350f,terrain+560f,1150f),faction);
                    await UniTask.Delay(200);
                    foreach(var pilot in heavy.pilots)if(pilot!=null)pilot.enabled=false;
                    heavy.rb.isKinematic=true;
                    var massDrop=Empty(jet);
                    int allocated=AIAircraftPolicy.Fill(heavy,origin,massDrop,ground);
                    var picks=massDrop.WeaponSlots().Where(Catalog.InfantryMount)
                        .Select(m=>Catalog.Specs[Catalog.MountIndex(m,out _)]).ToArray();
                    Record("AI Mercator load: "+allocated+" squads, "+CargoConfiguration.Seats(massDrop)+" seats, "+
                        string.Join(", ",picks.Select(team=>team.Key)));
                    Check(allocated>8&&allocated==picks.Length&&picks.All(ParachutePlan.Capable)&&
                        picks.Count(team=>team.Key=="PARA_SUPPLY")==1&&CargoConfiguration.Seats(massDrop)<=CargoConfiguration.Limit(heavy),
                        "Heavy transport failed to fill a legal steerable package.");
                }
                await UniTask.WhenAll(Exercise(faction,Insertion.Ground,terrain,-470f),
                    Exercise(faction,Insertion.Rope,terrain,-95f),Exercise(faction,Insertion.Parachute,terrain,325f),FlyApproach(origin,Insertion.Ground,0f),FlyApproach(origin,Insertion.Rope,-450f),
                    FlyApproach(origin,Insertion.Parachute,450f),FlyFixedWing(origin));
            }
            finally
            {
                faction.SetFunds(oldFunds);
                Plugin.AllowAIAircraftInfantry.Value=oldRelease;
            }
        }
    }
}
