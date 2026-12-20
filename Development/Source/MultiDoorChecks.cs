using System;using System.IO;using System.Linq;using HarmonyLib;using Cysharp.Threading.Tasks;using UnityEngine;using NuclearOption.SavedMission;
namespace NOInfantry.Squads {
internal static class MultiDoorChecks {
static void Check(bool v,string m){if(!v)throw new Exception(m);}static void Record(string m){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"multidoor-validation.txt"),m+"\n");Plugin.Log.LogInfo("DOORS "+m);}
internal static async UniTask Run(){
File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"multidoor-validation.txt"),"Controlled native physical portal fixture; ordinary mission and remote acceptance separate.\n");
var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);ground.layer=PhysicsLayers.Statics;ground.transform.position=new Vector3(300,499.5f,0);ground.transform.localScale=new Vector3(600,1,500);Physics.SyncTransforms();
foreach(string type in new[]{"Ibis","Tarantula"}){
var def=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains(type));var loadout=new Loadout();foreach(var set in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
RaycastHit floor;Check(Physics.Raycast(new Vector3(240+(type=="Ibis"?0:150),5000,0),Vector3.down,out floor,10000,WalkSurface.Mask),"Missing fixture floor");
var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),(floor.point+Vector3.up*(type=="Ibis"?2.5f:4.7f)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Door routing",1,1);await UniTask.Delay(200);TransportOverhaulChecks.Register(a);
foreach(var body in a.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>()){var body=F.Get<AeroPart>(ramp,"rampPart");body.rb.isKinematic=false;body.rb.useGravity=true;}TransportOverhaulChecks.Landed(a);
var squads=new Squad[2];for(int k=0;k<2;k++){squads[k]=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(floor.point+new Vector3((k==0?-1:1)*15,.1f,0)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Portal squad "+k,1,true,null).GetComponent<Squad>();await UniTask.Delay(100);}
DoorRouting.Set(a,DoorOperation.Pickup,3);
foreach(var squad in squads){Check(Embark.Begin(squad,a),"Side-door boarding rejected");for(int i=0;i<squad.Members.Length;i++){int expected=DoorRouting.Nearest(a,DoorOperation.Pickup,squad.Members[i].Part.transform.position);Check(squad.Boarding.Portals[i]==expected&&expected!=0,"Pickup ignored nearest allowed side door");}}
float trace=0;float until=Time.time+110;while(squads.Any(s=>s.Mode==SquadMode.Boarding)&&Time.time<until){TransportOverhaulChecks.Landed(a);if(Time.time>trace){trace=Time.time+3;foreach(var t in squads.Where(s=>s.Boarding!=null)){var b=t.Boarding;Record(type+" t="+Time.time+" phases="+string.Join(",",b.Phases.Select(p=>p.ToString()).ToArray())+" first="+t.transform.TransformPoint(b.Positions[0])+" portal="+b.Portals[0]);}}await UniTask.Yield();}
Record(type+" pickup modes="+string.Join(",",squads.Select(s=>s.Mode.ToString()).ToArray()));Check(squads.All(s=>s.Mode==SquadMode.Carried&&s.AliveCount==8),"Concurrent side pickup failed");Check(Transport.SeatsUsed(a)==16,"Side pickup duplicated/lost cargo");
DoorRouting.Set(a,DoorOperation.Ground,3);foreach(var squad in squads)squad.Deploy(a,false,0);until=Time.time+70;while(squads.Any(s=>s.Mode==SquadMode.Deploying)&&Time.time<until){TransportOverhaulChecks.Landed(a);await UniTask.Yield();}
Check(squads.All(s=>s.Mode==SquadMode.Ground&&s.AliveCount==8),"Side ground unload failed");Check(Transport.SeatsUsed(a)==0,"Side ground unload retained cargo");Record("PASS "+type+": two eight-member squads used nearest permitted side doors, boarded as real cargo and unloaded via both side doors; identities and passengers preserved.");
for(int mode=0;mode<5;mode++){DoorRouting.Set(a,DoorOperation.Ground,mode);foreach(int portal in DoorRouting.Options(a,DoorOperation.Ground)){Vector3 i,o,g;Check(DoorRouting.Geometry(a,portal,false,out i,out o,out g),"Native portal missing for mode "+mode);}}
DoorRouting.Set(a,DoorOperation.Pickup,0);Check(DoorRouting.Nearest(a,DoorOperation.Pickup,a.transform.position+a.transform.right*30)==0,"Ramp-only pickup leaked to side door");
for(int k=0;k<4;k++){DoorRouting.Set(a,DoorOperation.Ground,4);Check(DoorRouting.Sequence(a,DoorOperation.Ground,k)==(k%3==0?0:k%3==1?-1:1),"Mixed squad split changed");}
Record("PASS "+type+": five masks, physical native portals and ramp-only exclusion.");
if(type=="Ibis")await AllDoorPickup(a,floor.point);
}
}
static async UniTask AllDoorPickup(Aircraft a,Vector3 floor)
{
    var teams=new Squad[3];
    for(int i=0;i<teams.Length;i++)
    {
        var position=floor+new Vector3((i-1)*4,.1f,-20);
        teams[i]=Spawner.i.SpawnVehicle(Catalog.Definitions[3].unitPrefab,position.ToGlobalPosition(),
            Quaternion.identity,Vector3.zero,null,"Three-door pickup team "+i,1,true,null).GetComponent<Squad>();
    }
    await UniTask.Delay(120);TransportOverhaulChecks.Landed(a);
    DoorRouting.Set(a,DoorOperation.Pickup,4);
    foreach(var team in teams)
    {
        Check(Embark.Begin(team,a),"All-door pickup rejected a team.");
        Check(team.Boarding.Portals.Distinct().Count()==1,"All-door pickup split one squad between doors.");
    }
    Check(teams.Select(t=>t.Boarding.Portals[0]).OrderBy(p=>p).SequenceEqual(new[]{-1,0,1}),
        "Three equally sized teams did not fill all three doors.");
    float timeScale=Time.timeScale;
    try
    {
        Time.timeScale=2;
        float until=Time.time+90;
        while(teams.Any(t=>t.Mode==SquadMode.Boarding)&&Time.time<until)
        {
            TransportOverhaulChecks.Landed(a);
            await UniTask.Yield();
        }
    }
    finally { Time.timeScale=timeScale; }
    Check(teams.All(t=>t.Mode==SquadMode.Carried&&t.AliveCount==2),"Balanced pickup did not finish with three intact squads.");
    Record("PASS Ibis: three simultaneous pickup squads split evenly across ramp and both sides, then finished boarding.");
}
}
}
