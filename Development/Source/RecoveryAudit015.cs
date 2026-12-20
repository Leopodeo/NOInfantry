using System;using System.IO;using System.Linq;using UnityEngine;using Cysharp.Threading.Tasks;
namespace NOInfantry.Squads {
internal static class RecoveryAudit015 {
static void Record(string m){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"recovery-audit.txt"),m+"\n");Plugin.Log.LogInfo("RECOVERY "+m);}
internal static async UniTask Run(){
File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"recovery-audit.txt"),"Native audit; controlled offline host.\n");
foreach(var def in Encyclopedia.i.aircraft.Where(d=>d.unitName.Contains("Ibis")||d.unitName.Contains("Tarantula"))){var a=def.unitPrefab.GetComponent<Aircraft>();Record("AIRCRAFT "+def.unitName+" limit="+CargoConfiguration.Limit(a));foreach(var set in a.weaponManager.hardpointSets.Where(s=>!CargoConfiguration.Extra(s))){Record("SET "+set.name+" POINTS "+string.Join(";",set.hardpoints.Select(h=>h.transform.name+" at "+a.transform.InverseTransformPoint(h.transform.position)).ToArray())+" OPTIONS "+string.Join(";",set.weaponOptions.Where(m=>m!=null).Select(m=>m.name+" cargo="+m.Cargo+" troops="+m.Troops).ToArray()));}}
RaycastHit floor;if(!Physics.Raycast(new Vector3(150,5000,0),Vector3.down,out floor,10000,WalkSurface.Mask))throw new Exception("no floor");
var s=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(floor.point+Vector3.up*.2f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Root audit",1,true,null).GetComponent<Squad>();await UniTask.Delay(150);var pos=s.transform.position.ToGlobalPosition();
Record("ROOT body="+s.Vehicle.rb.name+" root="+s.name+" datum="+Datum.originPosition+" parent="+(s.transform.parent==null?"null":s.transform.parent.name));
for(int i=0;i<5;i++){await UniTask.Delay(1000);Record("IDLE "+i+" root="+s.transform.position+" rb="+s.Vehicle.rb.position+" foot="+s.Members[0].Part.transform.position+" cached="+s.MemberMotion[0].GlobalWorld.ToLocalPosition()+" datum="+Datum.originPosition);}
var origin=FloatingOrigin.Instance;Record("ORIGIN "+(origin==null?"missing":origin.name));
if(origin!=null)for(int i=0;i<6;i++){origin.OriginShift(new Vector3(i%2==0?6000:-6000,4000,5000));await UniTask.Delay(500);Record("SHIFT "+i+" rootGlobal="+s.transform.position.ToGlobalPosition()+" expected="+pos+" rb="+s.Vehicle.rb.position+" foot="+s.Members[0].Part.transform.position+" datum="+Datum.originPosition);}
File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"cargo-icon-015.png"),ModelAssets.CargoFor(6).texture.EncodeToPNG());
}
}}
