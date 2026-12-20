using System;using System.IO;using System.Linq;using Cysharp.Threading.Tasks;using UnityEngine;using NuclearOption.SavedMission;
namespace NOInfantry.Squads {
internal static class MixedCargoChecks015 {
static void Check(bool b,string m){if(!b)throw new Exception(m);}static void Record(string m){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"mixedcargo015.txt"),m+"\n");Plugin.Log.LogInfo("MIXED "+m);}
static void Assign(Aircraft a,Loadout value){try{a.Networkloadout=value;}catch(NullReferenceException e){if(CombatHUD.i!=null||!e.StackTrace.Contains("OrganizeWeaponStations"))throw;Record("Fixture omits CombatHUD: native loadout/weapon change completed before HUD organization.");}}
internal static async UniTask Run(){
File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"mixedcargo015.txt"),"Native hardpoint/loadout/physical seat/ground insertion fixture; ordinary mission and remote acceptance separate.\n");
var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);platform.layer=PhysicsLayers.Statics;platform.transform.position=new Vector3(500,499.5f,0);platform.transform.localScale=new Vector3(1600,1,500);Physics.SyncTransforms();
int index=0;
foreach(string type in new[]{"Ibis","Tarantula"})foreach(bool front in new[]{true,false}){
var def=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains(type));var prefab=def.unitPrefab.GetComponent<Aircraft>();var sets=prefab.weaponManager.hardpointSets;var loadout=new Loadout();foreach(var set in sets)loadout.WeaponSlots().Add(null);
int selected=Array.FindIndex(sets,set=>CargoBayOccupancy.Bay(set)==(front?CargoBayOccupancy.Bays.Front:CargoBayOccupancy.Bays.Rear));Check(selected>=0,"Native compartment not found");
var stock=sets[selected].weaponOptions.First(m=>m!=null&&!Catalog.CargoMounts.Contains(m)&&m.name.IndexOf("Munitions",StringComparison.OrdinalIgnoreCase)>=0);loadout.WeaponSlots()[selected]=stock;
var slots=Enumerable.Range(0,sets.Length).Where(i=>CargoConfiguration.Extra(sets[i])).Take(2).ToArray();Check(slots.Length==2,"Synthetic selectors missing");foreach(int i in slots)loadout.WeaponSlots()[i]=Catalog.CargoMounts[4];
bool airCase=Environment.GetCommandLineArgs().Contains("--infantry-mixed-air");var floor=new Vector3(160+index++*220,500,0);var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),(floor+Vector3.up*(airCase?(front?12f:70f):(type=="Ibis"?2.5f:4.7f))).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Mixed cargo fixture",1,1);await UniTask.Delay(200);TransportOverhaulChecks.Register(a);
foreach(var body in a.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}if(!airCase)TransportOverhaulChecks.Landed(a);
try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException e){if(CombatHUD.i!=null||!e.StackTrace.Contains("OrganizeWeaponStations"))throw;}
await UniTask.Delay(200);var bays=CargoBayOccupancy.ForLoadout(a);Check(bays==(front?CargoBayOccupancy.Bays.Front:CargoBayOccupancy.Bays.Rear),"Native bay mask wrong");int cap=CargoBayOccupancy.MaxInfantry(a,bays);Check(cap>=8&&cap<=CargoConfiguration.Limit(a)/2,"Mixed capacity invalid: "+cap);Check(a.loadout.WeaponSlots()[selected]==stock,"Infantry validation removed stock cargo");Check(Transport.Fresh(a).Length==2&&Transport.SeatsUsed(a)==8,"Mixed fresh cargo missing or duplicated");
float boundary=CargoBayOccupancy.Boundary(a);var seats=Enumerable.Range(0,cap).Select(i=>Cabin.Seat(a,i)).ToArray();Check(seats.All(p=>front?p.z<boundary-.14f:p.z>boundary+.14f),"Infantry crossed into occupied physical half");for(int i=0;i<seats.Length;i++)for(int j=i+1;j<seats.Length;j++)Check(Vector3.Distance(seats[i],seats[j])>.45f,"Mixed seats overlap");
for(int op=0;op<4;op++){DoorRouting.Set(a,(DoorOperation)op,front?4:0);Check(DoorRouting.Mask(a,(DoorOperation)op)==(front?1:6),"Cargo door restrictions bypassed");}
foreach(var c in Transport.Fresh(a))c.GetComponent<CabinPassengers>().Ensure();Record(type+" "+bays+" capacity="+cap+" boundary="+boundary+" fresh="+Transport.Fresh(a).Length+" native="+stock.name);
if(Environment.GetCommandLineArgs().Contains("--infantry-payload-seat-transition")){
var fresh=Transport.Fresh(a);
var preview=fresh[0].GetComponent<CabinPassengers>();
Check(preview!=null,"Missing fresh cabin view for payload test");
int savedSeat=preview.SeatBase;
try{
 preview.SeatBase=cap+1;
 Check(!CargoBayOccupancy.TryPhysicalSeat(a,preview.SeatBase,out _),"Test must use an invalid old seat index");
 PayloadBalance.Apply(a,fresh,false);
 var j=PayloadStructure.For(a).rb.centerOfMass;
 Check(!float.IsNaN(j.sqrMagnitude)&&!float.IsInfinity(j.sqrMagnitude),"A stale seat made the payload center invalid");
}finally{preview.SeatBase=savedSeat;}
PayloadBalance.Apply(a,fresh,false);
Record("PASS stale mixed-cargo seat does not throw during payload balancing; valid seats resume.");
return;
}
bool airborne=Environment.GetCommandLineArgs().Contains("--infantry-mixed-air");
var insertion=airborne?(front?Insertion.Rope:Insertion.Parachute):Insertion.Ground;
if(airborne)F.Set(a,"radarAlt",front?12f:70f);
bool old=Plugin.AllowAIAircraftInfantry.Value;Plugin.AllowAIAircraftInfantry.Value=true;try{Record(InfantryManifest.Release(a,insertion));}finally{Plugin.AllowAIAircraftInfantry.Value=old;}
await UniTask.Delay(100);CargoSelectionRefresh.Tick();var active=F.Get<WeaponStation>(a.weaponManager,"currentWeaponStation");Record("SELECTOR current="+(active==null?"null":active.Number+"/"+active.WeaponInfo.weaponName+"/"+active.GetAmmoTotal()+"/index"+F.Get<int>(active,"weaponIndex"))+" stations="+string.Join(";",a.weaponStations.Select(st=>st.Number+":"+st.WeaponInfo.weaponName+" ammo="+st.GetAmmoTotal()+" weapons="+string.Join(",",st.Weapons.Select(w=>w.info.weaponName+"/"+w.GetAmmoTotal()+"/"+w.gameObject.activeInHierarchy).ToArray())).ToArray()));Check(active!=null&&active.GetAmmoTotal()>0&&active.Weapons[F.Get<int>(active,"weaponIndex")] is MountedUnit&& !Catalog.Is(((MountedUnit)active.Weapons[F.Get<int>(active,"weaponIndex")]).definition)&&active.WeaponInfo==active.Weapons[F.Get<int>(active,"weaponIndex")].info,"F6 release retained stale infantry selection instead of native cargo");Record("PASS F6 release refreshed native cargo selector info/icon and active non-infantry weapon.");var squads=Squad.Live.Where(s=>s.CarrierId==a.persistentID.Id&&(s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Paradropping)).ToArray();Check(squads.Length==2,"Mixed native cargo failed deployment");if(!airborne)Check(squads.All(s=>front?s.Deployment.Portal==0:s.Deployment.Portal!=0),"Wrong mixed deployment door");else if(!front)Check(squads.All(s=>s.Flight.Portal!=0),"Wrong mixed parachute door");
float until=Time.time+100;while(squads.Any(s=>s.Mode!=SquadMode.Ground)&&Time.time<until){if(!airborne)TransportOverhaulChecks.Landed(a);await UniTask.Yield();}Check(squads.All(s=>s.Mode==SquadMode.Ground&&s.AliveCount==4),"Mixed dismount/landing stuck");Check(Transport.SeatsUsed(a)==0&&a.loadout.WeaponSlots()[selected]==stock,"Stock cargo changed or infantry retained after unload");
if(airborne){Check(!front||!PhysicalRopes.Deployed(a),"Mixed rope never detached");Record("PASS fresh mixed "+insertion+" "+type+" "+bays);continue;}
foreach(var s in squads)Check(Embark.Begin(s,a),"Mixed pickup refused");until=Time.time+100;while(squads.Any(s=>s.Mode==SquadMode.Boarding)&&Time.time<until){TransportOverhaulChecks.Landed(a);await UniTask.Yield();}Check(squads.All(s=>s.Mode==SquadMode.Carried&&s.AliveCount==4)&&Transport.SeatsUsed(a)==8,"Mixed pickup did not retain two original squads");
Record("PASS "+type+" "+bays+": native munitions retained, two4-person squads unloaded and reboarded through allowed exits; physical seats in free half.");
// Rearm cannot silently relocate or strand actual embarked survivors.
var proposed=new Loadout();foreach(var mount in a.loadout.WeaponSlots())proposed.WeaponSlots().Add(mount);proposed.WeaponSlots()[selected]=null;
var oldMask=CargoBayOccupancy.ForLoadout(a);Assign(a,proposed);Check(CargoBayOccupancy.ForLoadout(a)==oldMask&&Transport.SeatsUsed(a)==8,"Native loadout setter changed occupied bay with passengers aboard");
int usedBefore=Transport.SeatsUsed(a);a.weaponManager.SpawnWeapons();Check(Transport.Fresh(a).Length==0&&Transport.SeatsUsed(a)==usedBefore,"Weapon respawn duplicated infantry alongside survivors");
var savedLoadout=a.loadout;foreach(var squad in squads)squad.SetMode(SquadMode.Ground,0,0);Assign(a,proposed);Check(CargoBayOccupancy.ForLoadout(a)==CargoBayOccupancy.Bays.None,"Empty aircraft could not change bays");Assign(a,savedLoadout);
Record("PASS occupied-survivor bay reconfiguration rejected; empty aircraft reconfiguration accepted.");
// Same native aircraft: both bays and full-bay weapon/cargo must refuse all infantry.
int opposite=Array.FindIndex(sets,set=>CargoBayOccupancy.Bay(set)==(front?CargoBayOccupancy.Bays.Rear:CargoBayOccupancy.Bays.Front));a.loadout.WeaponSlots()[opposite]=sets[opposite].weaponOptions.First(m=>m!=null&&!Catalog.CargoMounts.Contains(m));Check(CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))==0&&DoorRouting.Options(a,DoorOperation.Ground).Length==0,"Both occupied compartments allowed infantry");a.loadout.WeaponSlots()[opposite]=null;
}
var unknownAnchor=new GameObject("unverified anchor");Check(CargoBayOccupancy.Bay(new HardpointSet{name="Cargo Bay Front",hardpoints=new System.Collections.Generic.List<Hardpoint>{new Hardpoint{transform=unknownAnchor.transform}}})==CargoBayOccupancy.Bays.Unknown,"Plausible label bypassed unknown physical geometry");
Check(!CargoBayOccupancy.Supported(CargoBayOccupancy.Bays.Unknown),"Unknown bay is unsafe");Record("PASS both-bay/unknown safety rejection");
}
}}
