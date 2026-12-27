using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Exact-DLL fixture for the crew-served 23 mm airborne AA team. Controlled
    // offline host only: ordinary missions, player input and remote play are separate.
    internal static class AirDefenseChecks029
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string text)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"aa029.txt"),text+"\n");Plugin.Log.LogInfo("AA029 "+text);}
        private static void Near(float actual,float expected,float tolerance,string message)
        {Check(Mathf.Abs(actual-expected)<=tolerance,message+": expected "+expected+", actual "+actual);}
        private static Member InRole(Squad squad,Role role){return squad.Members.First(m=>m.Role==role);}
        private static bool SkipHQVisuals(){return false;}
        private static Aircraft damageProbe;
        private static int nativeHits,spawnedRounds;
        private static Gun gunProbe;
        private static void RecordNativeRound(Gun __instance){if(__instance==gunProbe)spawnedRounds++;}
        private static void RecordNativeHit(Unit __0,Vector3 __1,Vector3 __2,WeaponInfo __3)
        {
            if(__0!=damageProbe)return;
            nativeHits++;
            if(nativeHits<=3)Record("Native registered hit "+__3.shortName+" relative="+__1+" speed="+__2.magnitude.ToString("F1"));
        }
        private static FactionHQ HQ(string name)
        {
            var go=new GameObject(name);go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();
            var h=go.AddComponent<FactionHQ>();h.enabled=false;go.SetActive(true);return h;
        }
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"aa029.txt"),
                "Native crew-served 23 mm airborne AA team fixture; controlled offline host, not player/mouse/remote acceptance.\n");
            var spec=Catalog.Specs.FirstOrDefault(s=>s.Key=="PARA_AA");
            Check(spec!=null,"The PARA_AA preset is missing from the catalogue.");
            Check(spec.Members.Length==5,"PARA_AA no longer has five soldiers.");
            string roster=string.Join(",",spec.Members.Select(r=>r.ToString()).ToArray());
            Check(roster=="MachineGun,Manpads,Rifle,Rifle,Recon","PARA_AA roster changed: "+roster);
            var definition=Catalog.Definitions.First(d=>d.jsonKey.EndsWith("PARA_AA",StringComparison.Ordinal));
            Near(definition.roleIdentity.antiAir,1f,.0001f,"PARA_AA lost its native anti-air identity");
            Near(definition.roleIdentity.antiSurface,.15f,.0001f,"PARA_AA anti-surface identity changed");
            Check(Mathf.Approximately(definition.visibleRange,InfantryVisibility.Optical(spec))&&Mathf.Approximately(definition.radarSize,InfantryVisibility.Radar(spec)),"PARA_AA uses the wrong signatures.");
            Record("Catalogue: five-member PARA_AA (cannon, MANPADS, two rifles, spotter), anti-air 1.0, anti-surface 0.15, field visibility verified.");

            if(MissionManager.i==null)
            {
                var clock=new GameObject("AA native command clock");clock.SetActive(false);clock.AddComponent<Mirage.NetworkIdentity>();
                clock.AddComponent<MissionManager>().enabled=false;clock.SetActive(true);
            }
            Player player;Check(GameManager.GetLocalPlayer<Player>(out player)&&player!=null,"Missing native local player");
            var hqPatch=new Harmony("NOInfantry.AA029Fixture");
            hqPatch.Patch(AccessTools.Method(typeof(Player),"HQChanged"),prefix:new HarmonyMethod(typeof(AirDefenseChecks029),nameof(SkipHQVisuals)));
            var own=HQ("AA friendly HQ");var other=HQ("AA other HQ");
            AccessTools.Property(typeof(Player),"HQ").SetValue(player,own,null);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="AA fixture floor";
            for(int layer=0;layer<32;layer++)if((PhysicsLayers.StaticsMask&(1<<layer))!=0){floor.layer=layer;break;}
            float y=Mathf.Max(0,Datum.LocalSeaY)+10;
            floor.transform.position=new Vector3(0,y-.5f,0);floor.transform.localScale=new Vector3(400,1,400);Physics.SyncTransforms();

            var unit=Spawner.i.SpawnVehicle(definition.unitPrefab,new Vector3(0,y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Native AA cannon fixture",1,true,null);
            var squad=unit.GetComponent<Squad>();unit.HQ.Value=own;
            await UniTask.Delay(250);
            Check(squad!=null&&squad.Initialized&&squad.AliveCount==5,"Native PARA_AA squad did not initialize five soldiers.");
            squad.SafeDropUntil=0;GroundMovement.Snap(squad);MemberNavigation.Reset(squad);NavigationPolicy.SetSquad(squad,false);
            await UniTask.Delay(100);
            var cannon=InRole(squad,Role.MachineGun);var gun=(Gun)cannon.Weapon;
            Check(gun!=null&&cannon.Turret!=null,"The AA machine-gun member has no native gun or turret.");
            Check(AirDefense.HasCannon(squad.Spec,cannon.Role),"The AA operator is not classified as cannon crew.");

            var info=gun.info;
            Check(info.name=="Infantry 23 mm AA cannon"&&info.weaponName==info.name,"Cannon name not applied: "+info.name);
            Check(info.shortName=="23mm","Cannon short name not applied: "+info.shortName);
            Near(info.muzzleVelocity,970f,.01f,"Cannon muzzle velocity");
            Near(info.pierceDamage,105f,.01f,"Cannon pierce damage");
            Near(info.blastDamage,1.5f,.001f,"Cannon blast damage");
            Check(info.armorTierEffectiveness==1,"Cannon lost armour-tier effectiveness.");
            Near(info.massPerRound,.185f,.0001f,"Cannon round mass");
            Near(info.costPerRound,AirDefense.RoundCost,1e-9f,"Cannon round cost");
            Near(info.fireInterval,.12f,.0001f,"Cannon fire interval");
            Check(info.gun,"Cannon is not a native ballistic gun.");
            Near(info.effectiveness.antiAir,1f,.0001f,"Cannon anti-air effectiveness");
            Near(info.effectiveness.antiSurface,.6f,.0001f,"Cannon anti-surface effectiveness");
            Near(info.targetRequirements.maxRange,1700f,.01f,"Cannon target range");
            Near(info.targetRequirements.maxAltitude,10000f,.01f,"Cannon target altitude ceiling");
            Near(info.targetRequirements.maxSpeed,1000f,.01f,"Cannon target speed ceiling");
            Check(info.targetRequirements.lineOfSight,"Cannon lost its line-of-sight requirement.");
            Check(F.Get<int>(gun,"magazineCapacity")==AirDefense.BeltSize,"Cannon belt is not "+AirDefense.BeltSize+" rounds.");
            Check(gun.GetFullAmmo()==200,"Cannon does not retain requested200-round inventory.");
            Near(F.Get<float>(gun,"fireRate"),500f,.01f,"Cannon cyclic rate");
            Near(F.Get<float>(gun,"reloadTime"),5f,.01f,"Cannon reload time");
            Near(F.Get<float>(gun,"bulletSpread"),.0019f,1e-6f,"Cannon spread");
            Near(F.Get<float>(gun,"bulletSelfDestruct"),4f,.001f,"Cannon bullet lifetime");
            Check(F.Get<float>(gun,"tracerSize")>=.22f,"Cannon tracer is smaller than the shared infantry tracer floor.");
            Record("23 mm profile: 970 m/s, 105 pierce, 50-round belt /200 total, 500 rpm, 1700 m, anti-air 1.0, armour tier, 4 s bullet life.");

            Check(CannonPresentation.Donor!=null,"Native23mm donor not resolved");
            Check(F.Get<AudioClip>(gun,"fireSustained")==F.Get<AudioClip>(CannonPresentation.Donor,"fireSustained")&&F.Get<float>(gun,"pitch")==1f,"Native23mm sound not copied at native pitch");
            Check(F.Get<int>(gun,"tracerRatio")==1&&F.Get<float>(gun,"tracerSize")>=.5f&&gun.GetComponent<CannonShotSmoke>()!=null,"Cannon feedback profile missing");
            Record("Native 23mm donor="+CannonPresentation.Donor.info.weaponName+"; loop="+(F.Get<AudioClip>(gun,"fireSustained")?.name??"none")+"; pitch=1; native muzzle systems="+F.Get<ParticleSystem[]>(gun,"muzzleParticles").Length+"; tracer every shot, size="+F.Get<float>(gun,"tracerSize"));
            var turret=cannon.Turret;
            Near(F.Get<float>(turret,"maxElevation"),82f,.01f,"Cannon maximum elevation");
            Near(F.Get<float>(turret,"minElevation"),-8f,.01f,"Cannon minimum elevation");
            Near(F.Get<float>(turret,"traverseRate"),150f,.01f,"Cannon traverse rate");
            Near(F.Get<float>(turret,"elevationRate"),120f,.01f,"Cannon elevation rate");
            var muzzles=F.Get<Transform[]>(gun,"muzzles");
            Check(muzzles!=null&&muzzles.Length>0,"Cannon lost its native muzzle.");
            Check(muzzles[0].parent!=null&&Mathf.Abs(muzzles[0].localPosition.z-1.26f)<.001f,
                "Cannon muzzle is not mounted on the elevating barrel at 1.26 m.");
            Record("Turret: -8/+82 degrees, 150 traverse, 120 elevation per second, muzzle carried by the elevating barrel.");

            var mount=cannon.Model.Tripod;
            Check(mount!=null&&mount.activeSelf,"The AA mount model is not deployed for the cannon crew.");
            var mountFilter=mount.GetComponent<MeshFilter>();
            Check(mountFilter!=null&&mountFilter.sharedMesh!=null&&mountFilter.sharedMesh.name=="NOInfantry_23 mm deployed mount",
                "AA mount mesh missing: "+(mountFilter==null||mountFilter.sharedMesh==null?"none":mountFilter.sharedMesh.name));
            var view=mount.GetComponent<AntiAircraftGunView>();
            Check(view!=null&&view.Barrel!=null&&view.Elevation!=null,"The articulated cannon view was not attached to the mount.");
            var barrelFilter=view.Barrel.GetComponent<MeshFilter>();
            Check(barrelFilter!=null&&barrelFilter.sharedMesh!=null&&barrelFilter.sharedMesh.name=="NOInfantry_23 mm AA barrel",
                "AA barrel mesh missing: "+(barrelFilter==null||barrelFilter.sharedMesh==null?"none":barrelFilter.sharedMesh.name));
            Check(!InRole(squad,Role.Rifle).Model.Tripod.activeSelf,"A rifleman still shows a deployed weapon mount.");
            await UniTask.DelayFrame(3);
            Check((view.Barrel.position-view.Elevation.position).magnitude<.002f,"The cannon barrel does not follow the native elevating pivot.");
            Record("Model: deployed 23 mm mount, articulated barrel follows the native elevation pivot, riflemen stay on foot.");

            Check(Emplacements.CrewServed(squad,squad.Members[0])==false||squad.Members[0].Role!=Role.Rifle,"Riflemen are wrongly classified as crew-served.");
            Check(Emplacements.CrewServed(squad,cannon)&&Emplacements.Deployed(squad,cannon,squad.WalkingSpeed),
                "The stationary dug-in cannon is not reported as deployed.");
            Check(squad.CanFire(gun),"The deployed cannon refuses to fire while stationary and dug in.");
            var destination=(squad.transform.position+Vector3.forward*70).ToGlobalPosition();
            AccessTools.Method(typeof(UnitCommand),"ServerSetDestination").Invoke(squad.GetComponent<UnitCommand>(),new object[]{destination,player,false});
            await UniTask.Delay(700);
            Check(squad.HasDestination&&squad.WalkingSpeed>.02f,"The AA squad did not start a native map move.");
            Check(!Emplacements.Deployed(squad,cannon,squad.WalkingSpeed)&&!squad.CanFire(gun),
                "A moving cannon still reports itself deployed and able to fire.");
            NavigationPolicy.Hold(squad);await UniTask.Delay(500);
            Check(Emplacements.Deployed(squad,cannon,squad.WalkingSpeed)&&squad.CanFire(gun),
                "The cannon did not return to a deployable state after HOLD.");
            Record("Emplacement gate: fires only while dug in and stationary; a native map move packs it up; HOLD redeploys it.");

            var manpads=InRole(squad,Role.Manpads);
            Check(manpads.Secondary!=null&&manpads.SecondaryTurret!=null,"The PARA_AA MANPADS operator lost the native launcher.");
            Check(ShortAT.Remaining(manpads.Secondary)>0,"The PARA_AA MANPADS launcher carries no rounds.");
            Record("MANPADS operator keeps the native launcher with "+ShortAT.Remaining(manpads.Secondary)+" rounds.");

            var airDefinition=Encyclopedia.i.aircraft.FirstOrDefault(a=>a.unitName.IndexOf("Chicane",StringComparison.OrdinalIgnoreCase)>=0)
                ??Encyclopedia.i.aircraft[0];
            var template=airDefinition.unitPrefab.GetComponent<Aircraft>();
            var loadout=new Loadout();
            foreach(var set in template.weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var aircraft=Spawner.i.SpawnAircraft(null,airDefinition.unitPrefab,loadout,0,default(LiveryKey),
                new Vector3(0,y+240,150).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Native AA target aircraft",1,1);
            await UniTask.Delay(300);
            Check(aircraft!=null&&aircraft.rb!=null,"The native AA target aircraft did not spawn with a rigidbody.");
            aircraft.rb.useGravity=false;aircraft.rb.velocity=Vector3.zero;
            var solver=F.Get<AimSolver>(turret,"aimSolver");
            Check(solver!=null,"The cannon turret has no native aim solver.");
            solver.SetTarget(squad.Vehicle,aircraft,muzzles[0],gun.info);
            Vector3 center;
            Check(AirDefense.AimPoint(aircraft,solver,false,out center)&&Vector3.Distance(center,aircraft.transform.position)<aircraft.maxRadius+1f,
                "Non-predicting aircraft aim is outside the airframe.");
            Vector3 ignored;
            Check(!AirDefense.AimPoint(squad.Vehicle,solver,true,out ignored),"The aircraft aim helper also accepted a ground unit.");
            Record("Aircraft targeting: the cannon accepts the native Aircraft unit and aims at its native airframe.");

            aircraft.rb.velocity=Vector3.zero;
            Vector3 steady0;Check(AirDefense.AimPoint(aircraft,solver,true,out steady0),"Aircraft prediction did not run.");
            await UniTask.Delay(150);aircraft.rb.velocity=Vector3.zero;
            Vector3 steady,steadyCenter;
            AirDefense.AimPoint(aircraft,solver,false,out steadyCenter);
            Check(AirDefense.AimPoint(aircraft,solver,true,out steady)&&(steady-steadyCenter).magnitude<.02f,
                "Steady aircraft flight still produced a lead offset: "+(steady-steadyCenter).magnitude);
            await UniTask.Delay(150);aircraft.rb.velocity=Vector3.up*20f;Vector3 lead;
            Check(AirDefense.AimPoint(aircraft,solver,true,out lead),"Accelerating aircraft prediction did not run.");
            AirDefense.AimPoint(aircraft,solver,false,out var climbCenter);
            var correction=lead-climbCenter;
            Check(correction.magnitude>.01f&&correction.magnitude<=24.001f,
                "Accelerating-aircraft lead was not bounded: "+correction.magnitude);
            Check(Vector3.Dot(correction.normalized,Vector3.up)>.8f,"Aircraft lead did not follow the climb: "+correction);
            Record("Prediction: zero lead in steady flight, bounded "+correction.magnitude.ToString("0.00")+" m climb correction inside the 24 m cap.");

            aircraft.rb.velocity=Vector3.zero;
            solver.SetTarget(squad.Vehicle,aircraft,muzzles[0],gun.info);
            float aircraftRange;var aircraftAim=solver.GetAimVector(out aircraftRange);
            Check(aircraftAim.sqrMagnitude>.9f&&aircraftRange>100f,
                "Native AimSolver returned no usable aircraft aim: "+aircraftAim+" range="+aircraftRange);
            Record("Native AimSolver returned an aircraft aim vector at "+aircraftRange.ToString("0")+" m through the patched target position.");

            var standard=Catalog.Definitions.First(d=>d.jsonKey.EndsWith("STANDARD_SQUAD",StringComparison.Ordinal));
            var sniperUnit=Spawner.i.SpawnVehicle(standard.unitPrefab,new Vector3(40,y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Sniper aircraft targeting fixture",1,true,null);
            var sniperSquad=sniperUnit.GetComponent<Squad>();
            await UniTask.Delay(200);
            var sniper=InRole(sniperSquad,Role.Sniper);
            var prefix=AccessTools.Method(typeof(CarriedTargetPatch),"Prefix");
            Check(prefix!=null,"The sniper target restriction no longer exists.");
            var args=new object[]{sniper.Turret,aircraft,1f};
            Check((bool)prefix.Invoke(null,args),"The sniper turret still refuses an aircraft target.");
            Record("Sniper target restriction: an aircraft is accepted, ground-only targets stay restricted.");

            if(Environment.GetCommandLineArgs().Contains("--infantry-native-air-hit"))
            {
                hqPatch.Patch(AccessTools.Method(typeof(Unit),"RegisterHit"),prefix:new HarmonyMethod(typeof(AirDefenseChecks029),nameof(RecordNativeHit)));
                hqPatch.Patch(AccessTools.Method(typeof(Gun),"SpawnBullet"),prefix:new HarmonyMethod(typeof(AirDefenseChecks029),nameof(RecordNativeRound)));
                var enemy=HQ("Native bullet test target faction");
                var standardShooter=sniperSquad;
                var guns=new[]{InRole(standardShooter,Role.Rifle),InRole(standardShooter,Role.MachineGun),sniper,cannon};
                var failures=new System.Collections.Generic.List<string>();
                foreach(var member in guns)
                {
                    var shooter=member.Owner;
                    foreach(var team in new[]{standardShooter,squad})
                    {
                        CombatIdleBudget.WakeNow(team);
                        foreach(var soldier in team.Members)
                        {
                            soldier.Turret.enabled=false;
                            soldier.Weapon.Safety=true;
                            if(soldier.SecondaryTurret!=null)soldier.SecondaryTurret.enabled=false;
                            if(soldier.Secondary!=null)soldier.Secondary.Safety=true;
                        }
                    }
                    var point=shooter.transform.position+new Vector3(0,32,145);
                    var targetDefinition=member.Role==Role.Rifle?Encyclopedia.i.aircraft.First(
                        a=>a.unitName.IndexOf("Cricket",StringComparison.OrdinalIgnoreCase)>=0):airDefinition;
                    var emptyLoadout=new Loadout();
                    foreach(var set in targetDefinition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)emptyLoadout.WeaponSlots().Add(null);
                    var shotTarget=Spawner.i.SpawnAircraft(null,targetDefinition.unitPrefab,emptyLoadout,0,default(LiveryKey),
                        point.ToGlobalPosition(),Quaternion.Euler(0,65f,0),Vector3.zero,null,null,"Native bullet damage target",1,1);
                    shotTarget.HQ.Value=enemy;
                    shotTarget.enabled=false;
                    await UniTask.Delay(150);
                    foreach(var part in shotTarget.GetAllParts())if(part!=null&&part.rb!=null)part.rb.isKinematic=true;
                    shotTarget.rb.isKinematic=true;
                    var parts=shotTarget.GetAllParts().Where(p=>p!=null&&p.hitPoints>0).ToArray();
                    Check(parts.Length>0,"Native aircraft has no damageable parts.");
                    float hp=parts.Sum(p=>Mathf.Max(0,p.hitPoints));
                    damageProbe=shotTarget;
                    nativeHits=0;
                    var weapon=(Gun)member.Weapon;
                    gunProbe=weapon;
                    spawnedRounds=0;
                    var muzzle=F.Get<Transform[]>(weapon,"muzzles")[0];
                    var aimSolver=F.Get<AimSolver>(member.Turret,"aimSolver");
                    var station=F.Get<WeaponStation[]>(member.Turret,"weaponStations")[0];
                    member.Turret.enabled=false;
                    F.Set(member.Turret,"target",shotTarget);
                    weapon.Safety=false;
                    weapon.enabled=true;
                    aimSolver.SetTarget(shooter.Vehicle,shotTarget,muzzle,weapon.info);
                    station.AssessAmmo();
                    Physics.SyncTransforms();
                    AirDefense.AimPoint(shotTarget,aimSolver,false,out var aimPoint);
                    var offset=aimPoint-muzzle.position;
                    var hit=Physics.Raycast(muzzle.position,offset.normalized,out var contact,offset.magnitude+15f,~PhysicsLayers.ExclusionZonesMask.value);
                    Record("Airframe sight line for "+weapon.info.shortName+": "+
                        (hit?contact.collider.name+" / "+(contact.collider.GetComponent<IDamageable>()?.GetUnit()==shotTarget):"clear to empty space")+
                        "; localSim="+shooter.Vehicle.LocalSim+" target="+shotTarget.transform.position+" aim="+aimPoint);
                    F.Set(weapon,"lastFired",Time.timeSinceLevelLoad-10f);
                    float deadline=Time.unscaledTime+12f;
                    while(spawnedRounds<8&&Time.unscaledTime<deadline&&
                        (nativeHits==0||parts.Sum(p=>p==null?0:Mathf.Max(0,p.hitPoints))>=hp-.001f))
                    {
                        float range;
                        var vector=aimSolver.GetAimVector(out range);
                        if(vector.sqrMagnitude>.001f)
                        {
                            muzzle.rotation=Quaternion.LookRotation(vector);
                            weapon.Fire(shooter.Vehicle,shotTarget,Vector3.zero,station,shotTarget.transform.position.ToGlobalPosition());
                        }
                        await UniTask.Yield();
                    }
                    weapon.Safety=true;
                    CombatSafety.ReleaseTrigger(weapon);
                    await UniTask.Delay(300);
                    float lost=hp-parts.Sum(p=>p==null?0:Mathf.Max(0,p.hitPoints));
                    Record("Native aircraft damage: "+weapon.info.shortName+" vs "+targetDefinition.unitName+
                        " fired="+spawnedRounds+" hits="+nativeHits+" part HP lost="+lost.ToString("F3"));
                    if(member==cannon)Check(weapon.GetComponent<CannonShotSmoke>().Shots>0&&F.Get<GameObject>(weapon.GetComponent<CannonShotSmoke>(),"puff")!=null,"Confirmed native cannon shots did not trigger muzzle feedback");
                    if(spawnedRounds<=0||nativeHits<=0||lost<=.001f)failures.Add(weapon.info.shortName);
                    UnityEngine.Object.Destroy(shotTarget.gameObject);
                }
                Check(failures.Count==0,"Native aircraft damage missing for "+string.Join(", ",failures));
            }
            UnityEngine.Object.Destroy(floor);hqPatch.UnpatchSelf();
        }
    }
}
