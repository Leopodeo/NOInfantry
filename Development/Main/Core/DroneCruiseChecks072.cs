using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneCruiseChecks072
    {
        private static void Check(bool condition,string detail)
        {
            if(!condition)throw new InvalidOperationException("Cruise072: "+detail);
        }

        internal static async UniTask Run(FactionHQ faction,float y)
        {
            var definition=Encyclopedia.i.aircraft.First(Transport.IsIbis);
            var points=definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            var loadout=LoadoutWeaponSlots.Create(points.Select(_=>(WeaponMount)null).ToList());
            var start=new Vector3(-320,y+26f,-410);
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),
                (start+Vector3.up*80f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,faction,"Cruise fixture",1,1);
            carrier.enabled=false;
            foreach(var part in carrier.GetAllParts())
                if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            var ridge=GameObject.CreatePrimitive(PrimitiveType.Cube);
            ridge.layer=PhysicsLayers.Statics;
            ridge.transform.position=new Vector3(start.x,y+72.5f,-161);
            ridge.transform.localScale=new Vector3(240,145,8);
            Physics.SyncTransforms();
            Check(ReconDrones.Launch(carrier,start,faction,out var reason),reason);
            var drone=ReconDrones.For(faction).Single();
            drone.Age=2f;
            drone.CruiseHeight=25;
            drone.CruiseSpeed=82;
            drone.Speed=82;
            drone.Velocity=Vector3.forward*82;
            drone.Position=start.ToGlobalPosition();
            ReconDrones.Order(faction,new[]{drone.Id},new Vector3(start.x,y,850).ToGlobalPosition());

            bool slowed=false,climbed=false,crossed=false,recovered=false;
            float minimumCrossing=float.PositiveInfinity;
            float deadline=Time.time+26f;
            var trace=new System.Collections.Generic.List<string>();
            float nextTrace=Time.time;
            while(Time.time<deadline&&ReconDrones.TryGet(drone.Id,faction,out _))
            {
                var at=drone.Position.ToLocalPosition();
                if(Time.time>=nextTrace)
                {
                    nextTrace=Time.time+1f;
                    trace.Add($"{at.z:F1} m along route, {at.y-y:F1} m above flat ground, {drone.Speed:F1} m/s.");
                }
                if(at.z<-170f)
                {
                    slowed|=drone.Speed<65f;
                    climbed|=at.y>y+70f;
                }
                if(Mathf.Abs(at.z+161f)<4f)minimumCrossing=Mathf.Min(minimumCrossing,at.y-y-145f);
                crossed|=at.z>-150f;
                if(crossed&&at.y<y+49f&&drone.Speed>72f){recovered=true;break;}
                await UniTask.Yield();
            }
            var report=Path.Combine(BepInEx.Paths.GameRootPath,"cruise072.txt");
            File.WriteAllLines(report,trace);
            Check(slowed&&climbed&&crossed&&minimumCrossing>0&&recovered,
                $"ridge crossing did not complete. Slowed={slowed}, climb={climbed}, crossed={crossed}, crest clearance={minimumCrossing:F1}, recovered={recovered}.");
            File.AppendAllText(report,$"PASS: 25 m / 82 m/s cruise spotted an 8 m-wide, 145 m-high ridge, slowed and crossed with {minimumCrossing:F1} m clearance, then resumed low cruise."+Environment.NewLine);
        }
    }
}
