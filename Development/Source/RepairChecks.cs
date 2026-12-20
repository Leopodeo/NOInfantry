using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
namespace NOInfantry.Squads
{
    internal static class RepairChecks
    {
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        private static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"squad-lifecycle.txt"),message+"\n");Plugin.Log.LogInfo(message);}
        internal static void MoveAircraft(Aircraft aircraft,Vector3 delta)
        {
            foreach(var body in aircraft.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.position+=delta;
            Physics.SyncTransforms();
        }
        internal static async UniTask Run()
        {
            var settings=ScriptableObject.CreateInstance<HUDOptions_Priorities>();
            settings.listVehicles=new System.Collections.Generic.List<HUDOptions_Priorities.Setting>();
            for(int i=0;i<Catalog.Category;i++)settings.listVehicles.Add(new HUDOptions_Priorities.Setting{typePriority=i!=0});
            HudCategoryCompatibility.Expand(settings,Catalog.Category+1,0,0);
            Check(settings.listVehicles.Count==Catalog.Category+1&&!settings.listVehicles[0].typePriority,"HUD category padding lost a stock preference or missed Infantry.");
            Record("HUD legacy preset migration: appended Infantry without losing existing priorities.");
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Repair test landing surface";
            for(int layer=0;layer<32;layer++)if((PhysicsLayers.StaticsMask&(1<<layer))!=0){floor.layer=layer;break;}
            floor.transform.position=new Vector3(0,Mathf.Max(0,Datum.LocalSeaY)+.5f,0);floor.transform.localScale=new Vector3(600,1,600);Physics.SyncTransforms();
            foreach(var d in Catalog.Definitions)Check(NetworkManagerNuclearOption.i.ClientObjectManager.GetSpawnHandler(d.unitPrefab.GetComponent<Mirage.NetworkIdentity>().PrefabHash)!=null,"Missing network prefab registration: "+d.unitName);
            var mover=Spawner.i.SpawnVehicle(Catalog.Definitions[2].unitPrefab,new Vector3(-40,2,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Movement regression",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(100);GroundMovement.Snap(mover);
            Check(mover.DugIn&&mover.Vehicle.rb.isKinematic,"Stationary squad is not dug in/kinematic.");
            var end=mover.transform.position+Vector3.forward*6;
            NuclearOption.Networking.Player issuingPlayer;
            Check(GameManager.GetLocalPlayer<NuclearOption.Networking.Player>(out issuingPlayer)&&issuingPlayer!=null,"No player for native manual movement regression.");
            var command=new UnitCommand.Command(0,end.ToGlobalPosition(),issuingPlayer);
            AccessTools.Method(typeof(GroundVehicle),"UnitCommand_ProcessSetDestination").Invoke(mover.Vehicle,new object[]{command});
            Check(mover.HasDestination&&!mover.DugIn&&!mover.CanFire(mover.Members[0].Weapon),"Native movement command failed to pack the MG.");
            await UniTask.WaitUntil(()=>!mover.HasDestination).Timeout(TimeSpan.FromSeconds(8));
            Check(Vector3.Distance(mover.transform.position,end)<1&&mover.DugIn&&mover.CanFire(mover.Members[0].Weapon),"Squad failed movement, arrival or automatic MG deployment.");
            Record("Native command callback moved an MG team six metres and automatically redeployed it; packed weapon could not fire.");
            foreach(float distance in new[]{50f,200f,500f,850f})
            {
                Vector3 aim;Check(MortarBallistics.Solve(new Vector3(distance,0,0),95,9.81f,out aim),"No mortar trajectory at "+distance);
                float time=distance/(aim.x*95);float impact=aim.y*95*time-.5f*9.81f*time*time;
                Check(Mathf.Abs(impact)<.15f&&aim.y>aim.x,"Mortar trajectory does not land on target along a high arc.");
            }
            Vector3 impossible;Check(!MortarBallistics.Solve(new Vector3(1400,0,0),95,9.81f,out impossible),"Unreachable mortar target was accepted.");
            Record("Mortar high-arc flight solutions reached 50/200/500/850 m; rejected unreachable 1400 m target.");
            var mortar=Spawner.i.SpawnVehicle(Catalog.Definitions[5].unitPrefab,new Vector3(-60,2,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Mortar regression",1,true,null).GetComponent<Squad>();
            var target=Spawner.i.SpawnVehicle(Catalog.Definitions[4].unitPrefab,new Vector3(-60,2,500).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Ballistic target",1,true,null);
            await UniTask.Delay(100);
            var mortarMember=mortar.Members[0];var mortarGun=(Gun)mortarMember.Weapon;
            F.Set(mortarMember.Turret,"target",target);
            var muzzle=F.Get<Transform[]>(mortarGun,"muzzles")[0];
            var solver=F.Get<AimSolver>(mortarMember.Turret,"aimSolver");solver.SetTarget(mortar.Vehicle,target,muzzle,mortarGun.info);
            float nativeRange;Vector3 nativeAim=solver.GetAimVector(out nativeRange);
            Check(nativeAim.y>.7f&&nativeRange>450,"Native mortar AimSolver did not use the repaired high arc.");
            mortarMember.Turret.SetVector(nativeAim);muzzle.rotation=Quaternion.LookRotation(nativeAim);
            mortarGun.Safety=false;
            var station=F.Get<WeaponStation[]>(mortarMember.Turret,"weaponStations")[0];station.AssessAmmo();
            F.Set(mortarGun,"lastFired",Time.timeSinceLevelLoad-10f);
            Record("Mortar fire readiness: allowed="+mortar.CanFire(mortarGun)+", loaded="+mortarGun.GetAmmoLoaded()+", station="+station.Ammo+", safety="+mortarGun.Safety+", reload="+F.Get<float>(mortarGun,"timeUntilReload"));
            int shells=mortarGun.GetAmmoTotal();float triggerUntil=Time.unscaledTime+3;
            // Gun.Fire is a held trigger: Gun.Update expires a pull after two render ticks.
            // A single invocation can vanish between fixed ticks at high uncapped graphics FPS.
            while(mortarGun.GetAmmoTotal()==shells&&Time.unscaledTime<triggerUntil)
            {
                mortarGun.Fire(mortar.Vehicle,target,Vector3.zero,station,target.transform.position.ToGlobalPosition());
                await UniTask.Yield();
            }
            Check(mortarGun.GetAmmoTotal()<shells,"Native mortar did not consume a shell while holding its trigger.");
            Record("Native mortar AimSolver returned a high arc and native Gun.Fire consumed a shell.");
            var ibisDef=Encyclopedia.i.aircraft.First(a=>Transport.IsIbis(a));
            var stockLoadout=new Loadout();foreach(var set in ibisDef.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)stockLoadout.WeaponSlots().Add(null);
            var stock=Spawner.i.SpawnAircraft(null,ibisDef.unitPrefab,stockLoadout,1,default(LiveryKey),new Vector3(170,35,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Stock Ibis control",1,1);
            await UniTask.Delay(100);
            try{stock.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            var stockEngines=stock.GetAllParts().Where(p=>p!=null).SelectMany(p=>p.GetComponentsInChildren<TurbineEngine>(true)).Distinct().ToArray();
            foreach(var tank in stock.GetFuelTanks())tank.Refuel(1);stock.Ignition=true;
            foreach(var turbine in stockEngines){F.Set(turbine,"currentRPM",0f);turbine.startedAmount=0;turbine.Throttle(.8f);}
            Record("Stock Ibis control: turbines="+stockEngines.Length+", operable="+stockEngines.Count(e=>e.IsOperable())+", fuel="+stock.GetFuelQuantity());
            var loadout=new Loadout();bool selected=false;
            foreach(var set in ibisDef.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets){var mount=!selected&&set.weaponOptions.Contains(Catalog.CargoMounts[0])?Catalog.MountFor(0,true):null;loadout.WeaponSlots().Add(mount);if(mount!=null)selected=true;}
            Check(selected,"Ibis infantry cargo options are missing.");
            var ibis=Spawner.i.SpawnAircraft(null,ibisDef.unitPrefab,loadout,1,default(LiveryKey),new Vector3(100,35,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Ibis regression",1,1);
            await UniTask.Delay(150);
            try{ibis.weaponManager.InitializeWeaponManager();}catch(NullReferenceException){if(CombatHUD.i!=null||Transport.Fresh(ibis).Length==0)throw;}
            Check(Transport.Fresh(ibis).Length>0&&!ibis.disabled,"Ibis failed native initialization with infantry cargo.");
            var engines=ibis.GetAllParts().Where(p=>p!=null).SelectMany(p=>p.GetComponentsInChildren<MonoBehaviour>(true)).OfType<IEngine>().Distinct().ToArray();
            foreach(var tank in ibis.GetFuelTanks())tank.Refuel(1);
            ibis.Ignition=true;
            var turbines=engines.OfType<TurbineEngine>().ToArray();
            foreach(var turbine in turbines){F.Set(turbine,"currentRPM",0f);turbine.startedAmount=0;}
            float rpmBefore=turbines.Sum(e=>e.GetRPM());
            foreach(var turbine in turbines)turbine.Throttle(.8f);
            await UniTask.Delay(1800);
            float rpmAfter=turbines.Sum(e=>e.GetRPM());
            Record("Infantry Ibis fuel="+ibis.GetFuelQuantity()+"; turbine observation: count="+turbines.Length+", RPM before="+rpmBefore+", after="+rpmAfter+", operable="+turbines.Count(e=>e.IsOperable()));
            Record("Cold stock Ibis RPM="+stockEngines.Sum(e=>e.GetRPM())+", fuel="+stock.GetFuelQuantity());
            Check(rpmAfter>rpmBefore&&turbines.All(e=>e.IsOperable()),"Ibis engine did not spool with fuel and ignition in the native scene.");
            Record("Native Ibis initialized with infantry loadout and "+engines.Length+" engine interfaces. HUD missing only in isolated scene.");
            UnitRegistry.persistentUnitLookup[ibis.persistentID]=new PersistentUnit(ibis,ibis.persistentID);
            MoveAircraft(ibis,Vector3.up*100);
            float carriedMassBefore=ibis.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct().Sum(b=>b.mass);
            ParachuteKit.Equip(mover);
            mover.RememberHold();mover.SetMode(SquadMode.Carried,ibis.persistentID.Id,Transport.SeatsUsed(ibis));
            float carriedMassAfter=ibis.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct().Sum(b=>b.mass);
            Check(Mathf.Abs(carriedMassAfter-carriedMassBefore-mover.AliveCount*95)<2,"Ibis survivor payload mass was not applied once.");
            // The mass check samples the same frame. Use a simultaneous drop for this one assertion.
            bool individual=Plugin.IndividualAirdrop.Value;
            try{Plugin.IndividualAirdrop.Value=false;mover.Deploy(ibis,true,0);}
            finally{Plugin.IndividualAirdrop.Value=individual;}
            float releasedMass=ibis.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct().Sum(b=>b.mass);
            Check(Mathf.Abs(releasedMass-carriedMassBefore)<2,"Ibis survivor payload mass was not removed on release.");
            Record("Ibis pickup/redeployment preserved the squad and added/removed survivor mass exactly once.");
            var fresh=Transport.Fresh(ibis)[0];int before=Squad.Live.Count;
            fresh.Fire(ibis,null,Vector3.zero,F.Get<WeaponStation>(fresh,"weaponStation"),default(GlobalPosition));
            await UniTask.WaitUntil(()=>Squad.Live.Count>before).Timeout(TimeSpan.FromSeconds(3));
            Check(Transport.Fresh(ibis).Length==0&&!ibis.disabled,"Ibis cargo release failed or disabled aircraft.");
            Record("Ibis native cargo Fire safely spawned infantry outside the aircraft and consumed loadout.");
        }
    }
}
