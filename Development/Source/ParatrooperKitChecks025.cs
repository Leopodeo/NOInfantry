using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class ParatrooperKitChecks025
    {
        private static Gun testedLauncher;
        private static Squad testedSquad;
        private static Unit damageTarget;
        private static MissionStatsTracker fixtureStats;
        private static int grenadeShots;
        private static bool reportedStray;
        private static void ObserveShot(Gun __instance){if(__instance==testedLauncher)grenadeShots++;}
        private static bool CountCost(MissionStatsTracker __instance)=>__instance!=fixtureStats;
        private static bool IsolateGun(Gun __instance)=>testedSquad==null||
            __instance.attachedUnit!=testedSquad.Vehicle||__instance==testedLauncher;
        private static bool IsolateImpact(Unit __instance,Unit __0,WeaponInfo __3)
        {
            if(damageTarget==null||__0!=damageTarget)return true;
            if(__instance==testedSquad.Vehicle&&__3==testedLauncher.info)
            {
                Record("Native hit from assigned grenade WeaponInfo.");
                return true;
            }
            if(!reportedStray)
            {
                reportedStray=true;
                Record("Isolated a native bullet from another weapon: "+__instance.unitName+" / "+__3.weaponName);
            }
            return false;
        }
        private static bool SkipEscalation()=>false;
        private static void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);}
        private static void Record(string text)
        {
            File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"parakit025.txt"),text+"\n");
            Plugin.Log.LogInfo("PARAKIT025 "+text);
        }
        private static FactionHQ HQ(string name)
        {
            var root=new GameObject(name);root.SetActive(false);
            root.AddComponent<Mirage.NetworkIdentity>();var hq=root.AddComponent<FactionHQ>();
            hq.enabled=false;root.SetActive(true);return hq;
        }
        private static TrackingInfo Report(FactionHQ own,Unit target)
        {
            UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            var report=new TrackingInfo(target);own.trackingDatabase[target.persistentID]=report;
            Update(report,target);NativeContacts.Reset();return report;
        }
        private static void Update(TrackingInfo report,Unit target)
        {
            report.UpdateInfo(target.transform.position.ToGlobalPosition());
            report.lastSpottedTime=Time.timeSinceLevelLoad;
        }
        private static float Health(Unit target)=>target.GetAllParts().Where(p=>p!=null).Sum(p=>Mathf.Max(0,p.hitPoints));

        // Set non-default F1 entries before the native catalogue builds its
        // prefabs. This is the same point at which the production restart applies them.
        internal static void UseTestAmmo()
        {
            var config=Plugin.ParaGrenades.ConfigFile;
            bool save=config.SaveOnConfigSet;
            config.SaveOnConfigSet=false;
            try
            {
                Plugin.ParaCarbineMagazines.Value=4;
                Plugin.ParaLMGBelts.Value=3;
                Plugin.ParaGrenades.Value=9;
                Plugin.ParaRockets.Value=5;
                Plugin.ParaMissiles.Value=4;
                Plugin.ParaCharges.Value=0;
            }
            finally { config.SaveOnConfigSet=save; }
        }

        internal static void CheckConfiguredAmmo()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"parakit025.txt"),"Custom ammunition entries.\n");
            var point=new Vector3(0,Mathf.Max(550f,Datum.LocalSeaY+550f),0).ToGlobalPosition();
            var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[10].unitPrefab,point,Quaternion.identity,
                Vector3.zero,null,"Custom paratrooper ammo",1,true,null).GetComponent<Squad>();
            foreach(var member in squad.Members)
            {
                int expected=member.Role==Role.LightMachineGun?180:member.Weapon.info.shortName=="7.62 DMR"?80:120;
                Check(member.Weapon.GetFullAmmo()==expected&&member.Weapon.GetAmmoTotal()==expected,
                    "Wrong fresh primary capacity for "+member.Role+": "+member.Weapon.GetAmmoTotal()+" / "+member.Weapon.GetFullAmmo());
                if(member.Secondary==null)continue;
                int rounds=member.Role==Role.Grenadier?9:member.Role==Role.AntiTank?5:member.Role==Role.Manpads?4:0;
                Check(member.Secondary.GetFullAmmo()==rounds&&ShortAT.Remaining(member.Secondary)==rounds,
                    "Wrong fresh secondary capacity for "+member.Role+": "+member.Secondary.GetAmmoTotal()+" / "+member.Secondary.GetFullAmmo());
                var station=F.Get<WeaponStation[]>(member.SecondaryTurret,"weaponStations")[0];
                ShortAT.Restore(member.Secondary,Mathf.Max(0,rounds-2));
                int index=Array.IndexOf(squad.Members,member);
                Check(SquadState.Capture(squad).Secondary[index]==Mathf.Max(0,rounds-2),
                    "A snapshot refilled or lost ammunition for "+member.Role);
                member.Secondary.Rearm(1,station);
                Check(ShortAT.Remaining(member.Secondary)==Mathf.Max(0,rounds-1),
                    "Partial rearm did not respect the custom inventory for "+member.Role);
            }
            var support=Spawner.i.SpawnVehicle(Catalog.Definitions[5].unitPrefab,point,Quaternion.identity,
                Vector3.zero,null,"Custom support carbine ammo",1,true,null).GetComponent<Squad>();
            Check(support.Members.Where(m=>m.Role!=Role.Mortar).All(m=>m.Weapon.GetAmmoTotal()==120),
                "Airborne support carbines missed the shared setting.");
            Check(support.Members.Single(m=>m.Role==Role.Mortar).Weapon.GetFullAmmo()==Plugin.MortarRounds.Value,
                "The paratrooper settings replaced the existing mortar capacity.");
            Record("PASS: custom carbine, LMG, grenade, RPG, MANPADS and zero-charge capacities; exact snapshot, partial rearm and support carbine checks.");
        }

        internal static async UniTask Run()
        {
            var fixture=new Harmony("NOInfantry.ParaKitFixture");
            fixture.Patch(AccessTools.Method(typeof(FactionHQ),"CheckEscalation"),
                prefix:new HarmonyMethod(typeof(ParatrooperKitChecks025),nameof(SkipEscalation)));
            fixture.Patch(AccessTools.Method(typeof(Gun),"SpawnBullet"),
                postfix:new HarmonyMethod(typeof(ParatrooperKitChecks025),nameof(ObserveShot)));
            fixture.Patch(AccessTools.Method(typeof(Gun),"Fire"),
                prefix:new HarmonyMethod(typeof(ParatrooperKitChecks025),nameof(IsolateGun)));
            fixture.Patch(AccessTools.Method(typeof(Unit),"RegisterHit"),
                prefix:new HarmonyMethod(typeof(ParatrooperKitChecks025),nameof(IsolateImpact)));
            fixture.Patch(AccessTools.Method(typeof(MissionStatsTracker),"MunitionCost"),
                prefix:new HarmonyMethod(typeof(ParatrooperKitChecks025),nameof(CountCost)));
            float oldTime=Time.timeScale;
            try
            {
                reportedStray=false;
                File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"parakit025.txt"),"Native grenade and timed demolition fixture.\n");
                var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);
                float y=Mathf.Max(550f,Datum.LocalSeaY+550f);
                ground.layer=PhysicsLayers.Statics;ground.transform.position=new Vector3(0,y-.25f,0);
                ground.transform.localScale=new Vector3(400,.5f,400);Physics.SyncTransforms();
                var own=HQ("Paratrooper kit friendly HQ");var enemy=HQ("Paratrooper kit hostile HQ");
                // The Encyclopedia fixture creates its own faction without a
                // mission stats service. Give Gun.SpawnBullet a valid receiver.
                fixtureStats=own.gameObject.AddComponent<MissionStatsTracker>();
                fixtureStats.enabled=false;
                F.Set(own,"missionStatsTracker",fixtureStats);
                var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[10].unitPrefab,new Vector3(0,y+.1f,-35).ToGlobalPosition(),
                    Quaternion.identity,Vector3.zero,null,"Paratrooper kit",1,true,null).GetComponent<Squad>();
                testedSquad=squad;
                squad.Vehicle.HQ.Value=own;NavigationPolicy.Hold(squad);
                var grenadier=squad.Members.Single(m=>m.Role==Role.Grenadier);
                var launcher=(Gun)grenadier.Secondary;
                testedLauncher=launcher;grenadeShots=0;
                var engineer=squad.Members.Single(m=>m.Role==Role.Demolition);
                var charges=(DemolitionWeapon)engineer.Secondary;
                foreach(var member in squad.Members)
                {
                    member.Turret.enabled=false;member.Weapon.Safety=true;
                    if(member.Weapon is Gun primary)
                    {F.Set(primary,"bulletsLoaded",0);F.Set(primary,"magazines",0);primary.ammo=0;}
                    if(member.SecondaryTurret!=null&&member!=grenadier)member.SecondaryTurret.enabled=false;
                    if(member.Secondary!=null&&member!=grenadier&&member!=engineer)ShortAT.Restore(member.Secondary,0);
                }
                var definition=Encyclopedia.i.buildings.First(d=>d.name=="Emplacement1_MANPADS");
                Building BuildingAt(Vector3 point)
                {
                    var b=(Building)Spawner.i.SpawnUnit(definition,point,Quaternion.identity,Vector3.zero,squad.Vehicle,null);
                    b.HQ.Value=enemy;
                    foreach(var turret in b.GetComponentsInChildren<Turret>(true))turret.enabled=false;
                    return b;
                }
                await UniTask.Delay(160);
                var targetDefinition=Encyclopedia.i.vehicles.First(d=>d.name=="UGV1_grenade");
                var grenadeTarget=Spawner.i.SpawnVehicle(targetDefinition.unitPrefab,new Vector3(0,y+.1f,38).ToGlobalPosition(),
                    Quaternion.identity,Vector3.zero,enemy,"Grenade impact target",1,true,null);
                grenadeTarget.enabled=false;grenadeTarget.rb.isKinematic=true;
                foreach(var turret in grenadeTarget.GetComponentsInChildren<Turret>(true))turret.enabled=false;
                damageTarget=grenadeTarget;
                int ammo=launcher.GetAmmoTotal();float hp=Health(grenadeTarget);
                Check(ammo==Plugin.ParaGrenades.Value&&charges.ammo==2,"Fresh paratroopers have wrong finite equipment.");
                var contact=Report(own,grenadeTarget);
                var muzzle=F.Get<Transform[]>(launcher,"muzzles")[0];
                Record("Grenade setup: muzzle="+muzzle.position+" target="+grenadeTarget.transform.position+
                    " velocity="+launcher.info.muzzleVelocity+" gravity="+launcher.info.gravMult+" blast="+launcher.info.blastDamage);
                float deadline=Time.time+12f;
                while(Time.time<deadline&&Health(grenadeTarget)>=hp)
                {Update(contact,grenadeTarget);await UniTask.Yield();}
                bool grenadePassed=grenadeShots>0&&launcher.GetAmmoTotal()==ammo-grenadeShots&&Health(grenadeTarget)<hp;
                string grenadeResult="Grenade fixture emitted "+grenadeShots+" round(s), ammo "+ammo+" -> "+launcher.GetAmmoTotal()+", HP "+hp+" -> "+Health(grenadeTarget);
                Record(grenadePassed?"PASS: "+grenadeResult:grenadeResult);
                if(grenadePassed)
                {
                    int remaining=launcher.GetAmmoTotal();
                    launcher.Rearm(1,F.Get<WeaponStation[]>(grenadier.SecondaryTurret,"weaponStations")[0]);
                    Check(launcher.GetAmmoTotal()==remaining+1&&SquadSupply.GunAmmo(launcher)==remaining+1,
                        "A partial rearm lost or duplicated grenade ammunition.");
                    Record("PASS: one-round native rearm updated the inventory exactly.");
                }
                ShortAT.Restore(launcher,0);
                own.trackingDatabase.Clear();NativeContacts.Reset();

                var target=BuildingAt(new Vector3(12,y+.04f,-17));
                damageTarget=target;
                Check(squad.ChargeOrder==null&&Demolition.Designate(squad,target).StartsWith("Choose"),"Unreported building accepted.");
                contact=Report(own,target);
                string order=Demolition.Designate(squad,target);
                Check(squad.ChargeOrder!=null,"Demolition order refused: "+order);
                NavigationPolicy.Hold(squad);
                Check(squad.ChargeOrder==null&&!squad.HasDestination&&charges.ammo==2,"HOLD failed to cancel unplanted charge.");
                order=Demolition.Designate(squad,target);
                Check(squad.ChargeOrder!=null,"Second demolition order refused: "+order);
                hp=Health(target);Time.timeScale=2f;
                deadline=Time.time+34f;
                while(Time.time<deadline&&charges.ammo==2)
                {Update(contact,target);await UniTask.Yield();}
                Check(charges.ammo==1&&squad.ChargeOrder==null&&squad.HasDestination,
                    "The specialist did not plant once and withdraw. Charge ammo="+charges.ammo);
                Check(SquadState.Capture(squad).Secondary[Array.IndexOf(squad.Members,engineer)]==1,
                    "The squad snapshot lost the remaining charge.");
                Check(Health(target)>=hp,"Planted charge exploded before its fuse.");
                var planted=UnityEngine.Object.FindObjectsOfType<Missile>().SingleOrDefault(m=>m.definition==InfantryProjectiles.Charge);
                Check(planted!=null&&planted.IsArmed(),"Planted charge did not spawn or arm.");
                var plantedPosition=planted.transform.position.ToGlobalPosition();
                float plantedAt=Time.time;
                deadline=plantedAt+DemolitionFuse.Delay+4f;
                while(Time.time<deadline&&Health(target)>=hp)await UniTask.Yield();
                Check(Health(target)<hp&&Time.time-plantedAt>=DemolitionFuse.Delay-.25f,
                    "Timed charge produced no native building damage or detonated early.");
                Check(Vector3.Distance(squad.transform.position,plantedPosition.ToLocalPosition())>10f,
                    "The squad did not physically withdraw before the charge detonated.");
                Record("PASS: unreported building rejected, HOLD cancelled, one charge planted, squad withdrew, timed native blast damaged building.");
                Check(grenadePassed,grenadeResult);
            }
            finally {testedLauncher=null;testedSquad=null;damageTarget=null;fixtureStats=null;Time.timeScale=oldTime;fixture.UnpatchSelf();}
        }
    }
}
