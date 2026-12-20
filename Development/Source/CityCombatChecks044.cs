using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class CityCombatChecks044
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"city044.txt");

        private static void Check(bool state,string message)
        {
            if(!state)throw new InvalidOperationException(message);
        }

        internal static Func<bool> Monitor(Squad s,string label,Func<bool> done)
        {
            float stamp=-1,start=Time.time;
            return () =>
            {
                bool success=done();
                if(success||Time.time>=stamp)
                {
                    stamp=Time.time+1f;
                    string gaps="";
                    if(s.ShelterApproachFeet!=null)
                        for(int i=0;i<s.Members.Length;i++)
                            gaps+=" "+Vector3.Distance(s.ShelterApproachFeet[i].ToLocalPosition(),s.Members[i].Part.transform.position).ToString("F2");
                    Plugin.Log.LogInfo($"[CityCheck] {label} {Time.time-start:F1}s {UrbanShelter.Description(s)} active={s.Combat.UnderFire} manual={s.Combat.ManualCoverActive(s)} {s.Combat.WalkingToCover}/{s.Combat.CoverFeet!=null} here={s.transform.position:F1} member distances:{gaps}");
                }
                return success;
            };
        }

        private static void Pass(string message)=>File.AppendAllText(Report,"PASS: "+message+"\n");

        private static async UniTask WaitFor(Func<bool> done, Func<string> error,float seconds)
        {
            float until=Time.realtimeSinceStartup+seconds;
            while(!done()&&Time.realtimeSinceStartup<until)await UniTask.Yield();
            Check(done(),error());
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ other,float floor)
        {
            File.WriteAllText(Report,"Native city combat regression.\n");
            int specialForces=Array.FindIndex(Catalog.Specs,s=>s.Key=="CSAR_SF");
            var street=UrbanShelterChecks716.FindStreet(Catalog.Specs[specialForces].Members.Length);
            Check(UrbanShelter.TryFind(street,Catalog.Specs[specialForces].Members.Length,out var building,out _),
                "No native building available to the street fixture.");
            var away=Vector3.ProjectOnPlane(street-building.GetComponentInChildren<Collider>().bounds.center,Vector3.up).normalized;
            var squad=IndirectChecks068.Spawn(specialForces,street,own);
            var hostile=IndirectChecks068.Spawn(0,street+away*42f,other);
            await UniTask.Delay(160);
            var waypoint=(street+away*46f).ToGlobalPosition();
            Check(GroundMovement.SetDestination(squad,waypoint,true),"Manual street waypoint rejected.");
            var start=squad.transform.position.ToGlobalPosition();
            for(int i=0;i<2;i++)squad.Members[0].Part.TakeDamage(2f,0f,1f,0f,0f,hostile.Vehicle.persistentID);
            bool approached=false;
            await WaitFor(Monitor(squad,"manual",() =>
            {
                approached|=UrbanShelter.IsApproaching(squad);
                return squad.ShelterSlots!=null;
            }),()=> $"Manual-order squad failed to take city shelter. Active={squad.HasDestination}, pressure={squad.Combat.UnderFire}, " +
                $"approached={approached}, blocked={squad.BlockedRetryAt}, root delta={squad.transform.position.ToGlobalPosition()-start:F2}.",13f);
            Check(approached&&squad.CombatShelter&&squad.ManualDestination&&squad.Destination==waypoint&&
                (squad.transform.position.ToGlobalPosition()-start).sqrMagnitude<1f,
                "Building approach replaced the native waypoint or moved the squad anchor.");
            Pass("A manually ordered Special Forces squad walked to a stock city building and entered without losing its waypoint.");
            // Advance past the legacy manual-cover window, while the actual attacker is still firing.
            F.Set(squad.Combat,"manualCoverUntil",Time.time-1f);
            squad.CombatShelterUntil=Time.time-.1f;
            squad.Members[0].Part.TakeDamage(2f,0f,1f,0f,0f,hostile.Vehicle.persistentID);
            await UniTask.Delay(300);
            Check(squad.ShelterSlots!=null&&squad.CombatShelterUntil>Time.time&&squad.Destination==waypoint,
                "A sustained ground fight prematurely evicted an occupied squad on a manual route.");
            Pass("A fresh attack retains the occupied building past the original cover timer.");
            hostile.Vehicle.DisableUnit();
            await WaitFor(()=>squad.ShelterSlots==null&&squad.WalkingSpeed>.2f,
                ()=>"Squad failed to leave cover and resume the manual waypoint.",23f);
            Check(squad.ManualDestination&&squad.Destination==waypoint,"The resumed order went to the wrong point.");
            NavigationPolicy.Hold(squad);
            Check(!squad.HasDestination&&!squad.ManualDestination&&squad.BlockedRetryAt==0f,"HOLD failed to stop the recovered route.");
            Pass("After contact ended, the squad left the building and resumed the same waypoint. HOLD then stopped it.");

            var at=new Vector3(700f,floor+.04f,0);
            var mover=IndirectChecks068.Spawn(specialForces,at,own);
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer=PhysicsLayers.Statics;
            wall.transform.position=at+Vector3.forward*8f+Vector3.up;
            wall.transform.localScale=new Vector3(14f,3f,1f);
            Physics.SyncTransforms();
            var beyond=at+Vector3.forward*18f;
            // Simulate a squad just outside a road corridor, with a solid wall
            // between its heading and its waypoint.
            var path=LocalPaths.Request(mover.Vehicle,at,beyond,16f,.04f,null,p=>p.z>at.z+.5f);
            await WaitFor(()=>path.Done,()=>"Local planner did not finish within the shared budget.",10f);
            Check(path.ReachedGoal&&path.Points.Any(p=>Mathf.Abs(p.ToLocalPosition().x-at.x)>7.1f),
                "The obstructed start did not find a physical route around the wall.");
            Check(GroundMovement.SetDestination(mover,beyond.ToGlobalPosition(),true),"Wall detour waypoint rejected.");
            await WaitFor(()=>!mover.HasDestination&&Vector3.Distance(mover.transform.position,beyond)<1.1f,
                ()=> $"Squad failed to walk around the wall. Position={mover.transform.position:F1}, waiting={mover.BlockedRetryAt}, active={mover.HasDestination}.",18f);
            Pass("The shared planner escaped an off-corridor start and a manually ordered squad walked around a solid wall.");
            UnityEngine.Object.Destroy(wall);

            CheckGun(mover,Role.Rifle,Array.Empty<AudioSource>());
            CheckGun(mover,Role.MachineGun,null);
            Pass("A native SF rifle fired without audio sources and its HMG fired without a one-shot clip. Both spawned bullets and used ammunition.");
            var aim=new AimSolver();
            aim.SetTarget(mover.Vehicle,null,mover.transform,mover.Members[0].Weapon.info);
            Check(aim.GetAimVector(out float range)==mover.transform.forward&&float.IsPositiveInfinity(range),
                "A cleared solver target did not prevent firing.");
            Pass("A native aim solver with a cleared target skipped the shot without throwing.");

            var carrierType=Encyclopedia.i.vehicles.First(d=>d.jsonKey=="6x6_1_APC");
            var apc=GroundTransportChecks.Spawn(carrierType,new Vector3(-540f,floor+1.15f,-435f),own);
            var screen=GameObject.CreatePrimitive(PrimitiveType.Cube);
            screen.layer=PhysicsLayers.Statics;
            screen.transform.position=new Vector3(-540f,floor+21f,-375f);
            screen.transform.localScale=new Vector3(110f,42f,2f);
            Physics.SyncTransforms();
            await WaitFor(()=>GroundTransport.Passenger(apc)?.Mode==SquadMode.Carried,
                ()=>"Native APC did not get mechanized passengers.",5f);
            foreach(var turret in apc.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            apc.weaponStations.ForEach(station=>station.Weapons.ForEach(weapon=>weapon.Safety=true));
            var passengers=GroundTransport.Passenger(apc);
            await UniTask.Delay(3300);
            Check(passengers.Mode==SquadMode.Carried,"The APC unloaded before a nearby enemy was present.");
            var spotted=IndirectChecks068.Spawn(0,apc.transform.position+Vector3.forward*135f,other);
            spotted.HoldFire=true;
            IndirectChecks068.Observe(own,spotted.Vehicle);
            NativeContacts.Reset();
            await WaitFor(()=>passengers.Mode!=SquadMode.Carried,
                ()=>"Native APC stayed loaded near reported hostile infantry.",12f);
            Pass("An APC stayed loaded in a quiet area, then dismounted when hostile infantry were reported nearby without exchanging fire.");

            await InfantryFootsteps.Load();
            Check(InfantryFootsteps.Ready,"One or more recorded footstep clips did not decode.");
            Pass("Unity decoded the six recorded grass and concrete footstep clips.");

            var order=MapOrderReceipt.Ground(8001,0,new[]{squad.Vehicle.persistentID.Id});
            Check(MapOrderReceipt.Decode(MapOrderReceipt.Snapshot(MapOrderReceipt.Cooldown(order)),out var receipt)&&
                receipt.Id==8001&&receipt.Status==MapOrderReceipt.State.Rejected,
                "The cooldown response did not reject the correct native map request.");
            Pass("A throttled order returns a decodable rejection with its original request id.");
        }

        private static void CheckGun(Squad squad,Role role,AudioSource[] testSources)
        {
            var member=squad.Members.First(m=>m.Role==role);
            var gun=(Gun)member.Weapon;
            var station=F.Get<WeaponStation[]>(member.Turret,"weaponStations")[0];
            var sources=F.Get<AudioSource[]>(gun,"sources");
            var clips=F.Get<AudioClip[]>(gun,"fireSounds");
            float detail=F.Get<float>(squad.Vehicle,"displayDetail");
            try
            {
                F.Set(gun,"sources",testSources??new[]{gun.gameObject.AddComponent<AudioSource>()});
                F.Set(gun,"fireSounds",Array.Empty<AudioClip>());
                F.Set(squad.Vehicle,"displayDetail",1f);
                F.Set(gun,"bulletsLoaded",3);
                F.Set(gun,"timeUntilReload",0f);
                gun.ammo=3;
                gun.Safety=false;
                F.Set(gun,"weaponStation",station);
                F.Set(gun,"ticksSinceTriggerPull",0);
                F.Set(gun,"lastFired",Time.timeSinceLevelLoad-F.Get<float>(gun,"fireInterval")-.5f);
                AccessTools.Method(typeof(Gun),"FixedUpdate").Invoke(gun,null);
                Check(gun.GetAmmoLoaded()<3&&F.Get<BulletSim>(gun,"bulletSim")!=null,
                    role+" did not emit a native bullet and spend ammo with a missing audio asset.");
            }
            finally
            {
                CombatSafety.ReleaseTrigger(gun);
                F.Set(gun,"sources",sources);
                F.Set(gun,"fireSounds",clips);
                F.Set(squad.Vehicle,"displayDetail",detail);
            }
        }
    }
}
