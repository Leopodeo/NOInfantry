using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
using NuclearOption.Networking;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    internal static class PickupChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"pickup-validation.txt"),message+"\n");Plugin.Log.LogInfo("PICKUP "+message);}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"pickup-validation.txt"),"Controlled native host pickup/cargo-selector fixture; not player UI or remote multiplayer acceptance.\n");
            string name=Environment.GetCommandLineArgs().Contains("--infantry-ibis-fixture")?"Ibis":"Tarantula";
            var definition=Encyclopedia.i.aircraft.First(a=>a.unitName.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0);
            RaycastHit floor;Check(Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out floor,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"Missing pickup terrain.");
            var loadout=new Loadout();foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),(floor.point+Vector3.up*(name=="Ibis"?2.5f:4.7f)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Pickup fixture",1,1);
            await UniTask.Delay(150);
            try{carrier.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            foreach(var body in carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
            foreach(var ramp in Dismount.RampDoors(carrier).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
            F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
            float baseMass=Mass(carrier),baseValue=carrier.weaponManager.GetCurrentValue(true);
            var squads=new Squad[2];var ids=new uint[2];
            for(int i=0;i<2;i++)
            {
                var position=floor.point+new Vector3(i==0?-6:6,.2f,-24);
                var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Pickup survivors "+i,1,true,null);
                UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);squads[i]=unit.GetComponent<Squad>();ids[i]=unit.persistentID.Id;
            }
            squads[0].Members[7].Part.TakeDamage(1000,0,1,0,0,PersistentID.None);
            var gun=(Gun)squads[0].Members[0].Weapon;F.Set(gun,"bulletsLoaded",17);F.Set(gun,"magazines",3);
            int originalUnits=Squad.Live.Count;
            for(int q=0;q<2;q++)
            {
                var squad=squads[q];var before=squad.Members[0].Part.transform.position;bool walked=false,ramp=false,cabin=false;
                Check(Embark.Begin(squad,carrier),"Physical boarding did not start.");
                Check(Transport.SeatsUsed(carrier)==(q==0?7:15),"Boarding did not reserve exact survivor capacity.");
                // Parallel multi-squad pickup is covered by TransportOverhaulChecks;
                // this fixture retains the original sequential cargo-cycle regression.
                float start=Time.time;
                while(squad.Mode==SquadMode.Boarding&&Time.time-start<90)
                {
                    F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
                    walked|=Vector3.Distance(before,squad.Members[0].Part.transform.position)>1;
                    ramp|=squad.Boarding.Phases.Any(p=>p==2);cabin|=squad.Boarding.Phases.Any(p=>p>=3);
                    Check(squad.Members.All(m=>!squad.CanFire(m.Weapon)),"A boarding soldier can fire.");
                    await UniTask.Yield();
                }
                Record("Board outcome "+q+": mode="+squad.Mode+", walked="+walked+", ramp="+ramp+", cabin="+cabin+", elapsed="+(Time.time-start));
                Check(squad.Mode==SquadMode.Carried&&walked&&ramp&&cabin,"Squad failed to walk through ramp and become embarked cargo.");
                Check(squad.Vehicle.persistentID.Id==ids[q]&&Squad.Live.Count==originalUnits,"Pickup duplicated or replaced a squad identity.");
            }
            Check(Transport.Carried(carrier).Length==2&&Transport.SeatsUsed(carrier)==15&&Transport.Fresh(carrier).Length==0,"Recovered/fresh cargo or seat accounting is wrong.");
            Check(F.Get<int>(gun,"bulletsLoaded")==17&&F.Get<int>(gun,"magazines")==3&&squads[0].AliveCount==7,"Pickup replenished casualties or ammunition.");
            RecoveredCargo.Sync();var slots=carrier.GetComponentsInChildren<RecoveredCargo>(true);
            Check(slots.Length==2&&slots.All(s=>s.Station.Cargo&&carrier.weaponStations.Contains(s.Station)&&s.GetAmmoTotal()==1),"Picked-up squads lack native cargo selector stations.");
            Check(slots.All(s=>s.info.costPerRound==0&&s.info.massPerRound==0)&&Mathf.Abs(carrier.weaponManager.GetCurrentValue(true)-baseValue)<.00001f,"Survivor selector duplicated the already-owned squad's economic value.");
            Check(Mathf.Abs(Mass(carrier)-baseMass-15*95)<2,"Recovered passengers were not counted once in physical payload mass.");
            RepairChecks.MoveAircraft(carrier,Vector3.up*70);await UniTask.Delay(150);F.Set(carrier,"radarAlt",70f);F.Set(carrier,"speed",10f);
            var selected=slots.Single(s=>s.Squad==squads[0]);F.Set(carrier.weaponManager,"currentWeaponStation",selected.Station);
            carrier.weaponManager.Fire();await UniTask.Yield();
            Check(squads[0].Mode==SquadMode.Paradropping&&squads[1].Mode==SquadMode.Carried,"Normal native selector/fire did not release only the selected recovered squad.");
            Check(RecoveredCargo.Release(carrier,ids[0]).Contains("no longer aboard"),"Repeated release accepted an already deployed squad.");
            float fall=Time.time;while(squads[0].Mode==SquadMode.Paradropping&&Time.time-fall<100){F.Set(carrier,"radarAlt",70f);F.Set(carrier,"speed",10f);await UniTask.Yield();}
            Check(squads[0].Mode==SquadMode.Ground&&squads[0].AliveCount==7&&squads[1].Mode==SquadMode.Carried,"Selected survivor airdrop lost casualties or the other cargo.");
            RepairChecks.MoveAircraft(carrier,Vector3.down*70);await UniTask.Delay(150);F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
            F.Set(carrier.weaponManager,"currentWeaponStation",slots.Single(s=>s.Squad==squads[1]).Station);carrier.weaponManager.Fire();
            float dismount=Time.time;while(squads[1].Mode==SquadMode.Deploying&&Time.time-dismount<60){F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);await UniTask.Yield();}
            Check(squads.All(s=>s.Mode==SquadMode.Ground)&&squads[1].AliveCount==8&&Transport.Carried(carrier).Length==0&&Transport.SeatsUsed(carrier)==0,"Remaining picked-up squad did not unload normally.");
            Check(Squad.Live.Count==originalUnits&&squads[0].Vehicle.persistentID.Id==ids[0]&&squads[1].Vehicle.persistentID.Id==ids[1]&&F.Get<int>(gun,"bulletsLoaded")==17&&F.Get<int>(gun,"magazines")==3,"Cargo cycle duplicated units, changed identity, casualties or ammunition.");
            Check(Mathf.Abs(Mass(carrier)-baseMass)<2,"Aircraft retained stale passenger payload after unloading.");
            Record("PASS "+name+": physically boarded two squads (7+8 survivors), native cargo station selection/fire airdropped only the selected squad, landed and unloaded the other; original identities, casualties, partial ammunition, exact seats and no duplication preserved.");
        }
        private static float Mass(Aircraft a){return a.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct().Sum(b=>b.mass);}
    }
}
