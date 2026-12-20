using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class BoardingChecks061
    {
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        internal static async UniTask Run(FactionHQ own,float y)
        {
            var path=Path.Combine(BepInEx.Paths.GameRootPath,"board061.txt");File.WriteAllText(path,"Controlled real aircraft/concurrent pickup. Ordinary terrain/dense/remote acceptance separate.\n");
            foreach(string name in new[]{"Ibis","Tarantula"})
            {
                var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains(name));var loadout=new Loadout();
                foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
                Vector3 at=new Vector3(name=="Ibis"?-180:180,y+(name=="Ibis"?2.5f:4.7f),0);
                var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Concurrent boarding061",1,1);
                await UniTask.Delay(200);carrier.HQ.Value=own;TransportOverhaulChecks.Register(carrier);DoorRouting.Set(carrier,DoorOperation.Pickup,1);
                int count=name=="Ibis"?2:4;var teams=new Squad[count];
                for(int k=0;k<count;k++)
                {
                    var offset=new Vector3(k%2==0?-18:18,0,k<2?-18:18);
                    var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,new Vector3(at.x+offset.x,y+.1f,offset.z).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"R190 approach "+k,1,true,null);
                    unit.HQ.Value=own;UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);teams[k]=unit.GetComponent<Squad>();
                    await UniTask.Delay(80);NavigationPolicy.Hold(teams[k]);teams[k].HoldFire=true;
                }
                foreach(var team in teams)Check(Embark.Begin(team,carrier),name+" refused concurrent pickup");
                Check(Physics.GetIgnoreCollision(teams[0].Members[0].Hitbox,teams[1].Members[0].Hitbox),"Passenger physical contacts were not isolated");
                float started=Time.time,until=Time.time+75;int concurrent=0;
                while(teams.Any(s=>s.Mode==SquadMode.Boarding)&&Time.time<until)
                {
                    TransportOverhaulChecks.Landed(carrier);
                    concurrent=Math.Max(concurrent,teams.Where(s=>s.Boarding!=null).Sum(s=>s.Boarding.InsideCount(s)));
                    await UniTask.Yield();
                }
                File.AppendAllText(path,name+" duration="+(Time.time-started).ToString("F2")+" concurrent="+concurrent+" modes="+string.Join(",",teams.Select(s=>s.Mode.ToString()))+"\n");
                foreach(var team in teams)
                {
                    if(team.Boarding!=null)File.AppendAllText(path,"Remaining phases="+string.Join(",",team.Boarding.Phases)+"\n");
                    Check(team.Mode==SquadMode.Carried&&team.AliveCount==8,name+" pickup failed/lost survivors");
                }
                Check(concurrent>=count,name+" boarding unexpectedly serialized");
                Check(teams.SelectMany(s=>Enumerable.Range(s.SeatOffset,8)).Distinct().Count()==count*8,"Duplicate aircraft seats");
                Check(Transport.Carried(carrier).Count()==count&&Transport.SeatsUsed(carrier)==count*8,"Cargo identity/capacity mismatch");
                File.AppendAllText(path,"PASS "+name+" concurrent multi-angle pickup, survivors, unique seats and actual cargo.\n");
            }
        }
    }
}

