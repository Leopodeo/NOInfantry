using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using System.Collections.Generic;
using UnityEngine.UI;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class SupportChecks062
    {
        private static string path;
        private static void Check(bool value,string text){if(!value)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(path,text+"\n");Plugin.Log.LogInfo("SUPPORT062 "+text);}
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ other,float y)
        {
            path=Path.Combine(BepInEx.Paths.GameRootPath,"support062.txt");File.WriteAllText(path,"Controlled new support types, actual native logistics/cannon projectiles; ordinary/remote acceptance separate.\n");
            var teams=new Squad[5];
            for(int k=0;k<5;k++)
            {
                var definition=Catalog.Definitions[17+k];var unit=Spawner.i.SpawnVehicle(definition.unitPrefab,new Vector3(0,y+.1f,k*22).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Support062 "+k,1,true,null);unit.HQ.Value=own;
                UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);teams[k]=unit.GetComponent<Squad>();await UniTask.Delay(150);NavigationPolicy.Hold(teams[k]);teams[k].HoldFire=true;
                Check(teams[k].Members.Length==new[]{6,4,6,8,12}[k],"Wrong support crew size");
                Check(ParachutePlan.Capable(teams[k].Spec)==(k==0||k==2),"Incorrect airborne eligibility");
                Record(teams[k].Spec.Key+" members="+teams[k].Members.Length+" mass="+definition.mass+" price="+definition.value);
            }
            var supply=teams[0].GetComponent<Rearmer>();await UniTask.Delay(600);Check(supply!=null&&supply.attachedUnit==teams[0].Vehicle&&supply.Capacity==600&&supply.Range==45,"Airborne native finite supply station missing");
            var engineer=teams[4];Check(SupportTeams.Materials(engineer)==480,"Missing engineer material inventory");Check(SupportTeams.Spend(engineer,240)&&SupportTeams.Materials(engineer)==240&&!SupportTeams.Spend(engineer,241),"Material transaction not finite/atomic");
            var utility=engineer.Vehicle.weaponStations.FirstOrDefault(s=>s.WeaponInfo?.shortName=="SUPPLIES");Check(utility!=null,"Materials absent from native station system");utility.AssessAmmo();utility.AccountAmmo();Check(utility.GetAmmoTotal()==240&&utility.FullAmmo==480,"Native material station counts wrong");
            using(var memory=new MemoryStream())
            {
                using(var writer=new BinaryWriter(memory,System.Text.Encoding.UTF8,true))SquadNet.WriteState(writer,SquadState.Capture(engineer));memory.Position=0;
                using(var reader=new BinaryReader(memory)){var state=SquadNet.ReadState(reader);Check(state.Health.Length==12&&state.Secondary.Length==12&&state.Secondary.Sum()==240,"Twelve-member material snapshot failed round trip");}
            }
            Record("PASS protocol42 twelve-member health/material snapshot round trip.");
            var cannon=teams[2];var member=cannon.Members.Single(m=>m.Role==Role.Mortar);var gun=(Gun)member.Weapon;Check(gun.GetFullAmmo()==25&&gun.GetAmmoTotal()==25,"120mm cannon did not spawn with25 real rounds");
            // Service from the actual native station with a small service radius:
            // not every member of the wide formation has to fit in that circle.
            teams[0].transform.position=cannon.Members[1].Part.transform.position;Physics.SyncTransforms();supply.Range=2;
            Check(SquadSupply.Reachable(cannon,supply),"Container-sized station rejects an extended squad");
            F.Set(gun,"bulletsLoaded",0);F.Set(gun,"magazines",0);F.Set(gun,"timeUntilReload",0f);gun.ammo=0;
            foreach(var station in cannon.Vehicle.weaponStations){station.AssessAmmo();station.AccountAmmo();}
            float before=supply.Capacity;int supplied;Check(supply.ProcessRearmRequest(cannon.Vehicle,out supplied),"Native supply team refused rearm");await UniTask.Delay(250);
            Check(gun.GetAmmoTotal()==25&&supply.Capacity<=before-387.4f,"Supply failed to charge real25x15.5kg cannon ammunition");Record("PASS native25-shell rearm and finite supply consumption="+(before-supply.Capacity));
            float speed;Vector3 aim;var muzzles=F.Get<Transform[]>(gun,"muzzles");var point=(muzzles[0].position+Vector3.forward*300).ToGlobalPosition();
            Check(MortarTrajectory.Try(gun,point,Vector3.zero,null,out speed,out aim),"120mm cannon has no clear short-range trajectory: "+MortarTrajectory.Problem(gun));
            Check(Vector3.Angle(aim,Vector3.up)>65,"120mm AT gun retained a mortar-only high arc");Record("PASS shallow AT trajectory "+MortarTrajectory.Problem(gun));
            cannon.HoldFire=false;string result=MortarPointFire.Apply(player,MortarPointFire.Encode(cannon.Vehicle.persistentID.Id,point));Check(MortarOrders.PointRounds(cannon)==3,"Cannon did not accept native mortar point order: "+result);
            Missile round=null;float until=Time.time+12;
            while(round==null&&Time.time<until){round=UnitRegistry.allUnits.OfType<Missile>().FirstOrDefault(m=>m.owner==cannon.Vehicle&&m.definition==InfantryProjectiles.CannonShell&&!m.disabled);await UniTask.Yield();}
            Check(round!=null&&gun.GetAmmoTotal()<25,"Cannon did not emit the actual custom120mm shell/consume ammunition");
            Record("PASS actual native custom120mm shell, finite ammunition, shared artillery point orders and distinct support crew sizes. Engineer FOB must pass separately before operational-base claims.");
            // Build through the actual timed/material order, then exercise
            // native airbase availability rather than accepting a decorative pad.
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {
                var site=(engineer.transform.position+Vector3.right*20).ToGlobalPosition();
                writer.Write(engineer.Vehicle.persistentID.Id);writer.Write(site.x);writer.Write(site.y);writer.Write(site.z);
                string build=EngineeringWork.Apply(player,stream.ToArray());Record("FOB order: "+build);Check(build.Contains("ordered"),"Engineer construction order refused: "+build);
            }
            var work=engineer.GetComponent<EngineeringWork>();until=Time.time+70;
            while(work.LastBuilt==null&&Time.time<until)await UniTask.Yield();
            Check(work.LastBuilt!=null&&SupportTeams.Materials(engineer)==0,"Timed FOB did not complete or charged wrong materials");
            var fob=work.LastBuilt;var available=fob.GetAvailableAircraft();
            Check(fob.CurrentHQ==own&&available.Any(d=>d.unitName.Contains("Ibis")),"FOB not registered as friendly/Ibis-capable");
            Record("PASS real native FOB: "+fob.name+" hangars="+fob.hangars.Count+" available="+string.Join(",",available.Select(d=>d.unitName)));
            var ibis=available.First(d=>d.unitName.Contains("Ibis"));var empty=new NuclearOption.SavedMission.Loadout();foreach(var set in ibis.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)empty.WeaponSlots().Add(null);
            var beforeAircraft=UnitRegistry.allUnits.OfType<Aircraft>().ToArray();
            var spawn=fob.TrySpawnAircraft(player,ibis,default(LiveryKey),empty,new System.Collections.Generic.Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply>(),0);Record("FOB native spawn result="+spawn);
            until=Time.time+15;Aircraft spawned=null;while(spawned==null&&Time.time<until){spawned=UnitRegistry.allUnits.OfType<Aircraft>().FirstOrDefault(a=>!beforeAircraft.Contains(a)&&a.definition==ibis);await UniTask.Yield();}
            Check(spawned!=null,"FOB native aircraft spawn did not create an Ibis");
            Check((spawned.transform.position-fob.transform.position).sqrMagnitude<60f*60f,"Ibis spawned away from FOB: aircraft="+spawned.transform.position+" base="+fob.transform.position+" pad="+F.Get<Unit>(fob,"attachedUnit").transform.position);
            foreach(var body in spawned.GetAllParts().Where(p=>p?.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
            Record("PASS actual Ibis spawned through native Airbase.TrySpawnAircraft.");
            var second=EngineeringWork.CreateFob(engineer,fob.transform.position+Vector3.right*80);
            Check(second.SavedAirbase.UniqueName!=fob.SavedAirbase.UniqueName,"Multiple FOBs reuse a native registry identity");
            Record("PASS distinct native FOB identities: "+fob.SavedAirbase.UniqueName+" / "+second.SavedAirbase.UniqueName);
            // A real dropped ammunition container, not a supply truck.
            var crate=Encyclopedia.i.weaponMounts.Where(m=>m.prefab!=null).Select(m=>m.prefab.GetComponentInChildren<MountedUnit>(true)).Where(c=>c!=null&&c.definition!=null&&!Catalog.Is(c.definition)).Select(c=>c.definition).FirstOrDefault(d=>d.unitPrefab!=null&&d.unitPrefab.GetComponentInChildren<Rearmer>(true)!=null);
            Check(crate!=null,"Native ammunition cargo container template missing");
            var box=Spawner.i.SpawnUnit(crate,cannon.Members[1].Part.transform.position,Quaternion.identity,Vector3.zero,cannon.Vehicle,null);box.HQ.Value=own;
            var stationBox=box.GetComponentInChildren<Rearmer>(true);await UniTask.Delay(200);Check(SquadSupply.Reachable(cannon,stationBox),"Native ammunition container not reachable");
            F.Set(gun,"bulletsLoaded",0);F.Set(gun,"magazines",0);gun.ammo=0;foreach(var station in cannon.Vehicle.weaponStations){station.AssessAmmo();station.AccountAmmo();}
            float boxStock=stationBox.Capacity;Check(stationBox.ProcessRearmRequest(cannon.Vehicle,out supplied),"Real ammunition container refused cannon replenishment");
            Check(gun.GetAmmoTotal()>0&&stationBox.Capacity<boxStock,"Container granted no real ammunition or did not consume stock");Record("PASS actual cargo container "+crate.jsonKey+" replenishes120mm rounds with finite stock");
            Check(Mathf.Abs(SupportTeams.CarriedMemberMass(teams[0])*teams[0].AliveCount-(570+supply.Capacity))<.1f,"Recovered supply mass ignores consumed stock");
            Check(Mathf.Abs(SupportTeams.CarriedMemberMass(cannon)*cannon.AliveCount-(570+400+SquadSupply.GunAmmo(gun)*15.5f))<.1f,"Recovered cannon/round mass not preserved");
            Check(SupportTeams.CarriedMemberMass(engineer)==95f,"Spent construction materials remain in transported mass");
            var f7=UnityEngine.Object.FindObjectOfType<SquadCommandUI>()??new GameObject("Owned support F7 UI").AddComponent<SquadCommandUI>();SquadCommandUI.Toggle();
            var selection=F.Get<HashSet<uint>>(f7,"selected");selection.Clear();selection.Add(engineer.Vehicle.persistentID.Id);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            var buildButton=F.Get<Button>(f7,"buildFob");Check(buildButton.gameObject.activeSelf&&!buildButton.interactable,"F7 engineer construction/material gate missing");
            selection.Clear();selection.Add(cannon.Vehicle.persistentID.Id);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);Check(!buildButton.gameObject.activeSelf,"Unrelated squads show engineer-only controls");SquadCommandUI.CloseMenu();
            Record("PASS remaining equipment/stock mass, native F7 engineer button visibility and exhausted-material gate.");
            await SupportVisualChecks062.Run(cannon,spawned,y);Record("PASS generated cannon carriage and active dense SAR emitters/materials; screenshots saved. Distant/weather/player visual acceptance remains.");
            foreach(var d in Encyclopedia.i.buildings.Where(d=>d.unitName.IndexOf("helipad",StringComparison.OrdinalIgnoreCase)>=0||d.name.IndexOf("helipad",StringComparison.OrdinalIgnoreCase)>=0))
                Record("PAD TEMPLATE "+d.jsonKey+" hangars="+d.unitPrefab.GetComponentsInChildren<Hangar>(true).Length+" airbases="+d.unitPrefab.GetComponentsInChildren<Airbase>(true).Length);
        }
    }
}
