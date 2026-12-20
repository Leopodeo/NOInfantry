using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class GroundAircraftChecks077
    {
        private static void Check(bool ok,string message)
        {if(!ok)throw new Exception(message);}

        internal static async UniTask Run(FactionHQ own,float y)
        {
            var report=Path.Combine(BepInEx.Paths.GameRootPath,"groundair077.txt");
            File.WriteAllText(report,"Normal ground moves with a native aircraft on the route.\n");
            var definition=Encyclopedia.i.aircraft.First(Transport.IsIbis);
            var loadout=new Loadout();
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
                loadout.WeaponSlots().Add(null);
            var rotation=Quaternion.Euler(0,37f,0);
            var plane=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(0,y+2.5f,0).ToGlobalPosition(),rotation,Vector3.zero,null,null,"Parked Ibis fixture",1,1);
            await UniTask.Delay(200);
            plane.HQ.Value=own;
            TransportOverhaulChecks.Register(plane);
            // Native altitude sensing does not use this test scene's elevated
            // floor as a terrain tile. Keep the parked fixture pose stable.
            plane.enabled=false;
            plane.rb.isKinematic=true;

            Vector3 At(float x,float z)
            {var at=plane.transform.TransformPoint(new Vector3(x,0,z));at.y=y+.04f;return at;}
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,At(-15,0).ToGlobalPosition(),
                rotation*Quaternion.Euler(0,90,0),Vector3.zero,null,"Walking across the apron",1,true,null);
            unit.HQ.Value=own;
            UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var squad=unit.GetComponent<Squad>();
            squad.Initialize();
            NavigationPolicy.Hold(squad);
            squad.HoldFire=true;

            TransportOverhaulChecks.Landed(plane);
            GroundAircraftClearance.Reset();
            Check(plane.IsLanded(),"Fixture aircraft did not register as landed");
            Check(GroundAircraftClearance.Blocks(At(-10,0),At(10,0)),"Rotated fuselage did not block a crossing");
            Check(!WalkSurface.Step(At(-10,0),At(10,0),unit,null,.04f,out _),
                "Normal infantry step still crosses a parked aircraft");
            Check(!GroundAircraftClearance.Blocks(At(-10,-20),At(10,-20)),"A clear apron route is blocked");
            Check(!GroundAircraftClearance.Blocks(At(-.7f,0),At(-10,0))&&GroundAircraftClearance.Blocks(At(-.7f,0),At(10,0)),
                "Infantry inside the footprint could not leave by the near side only");

            var goal=At(15,0).ToGlobalPosition();
            Check(GroundMovement.SetDestination(squad,goal,true),"Normal infantry order was rejected");
            float deadline=Time.time+36f;
            while(squad.HasDestination&&Time.time<deadline)
            {
                var root=squad.transform.position;
                if(GroundAircraftClearance.Blocks(root,root,0))
                    throw new Exception("Squad root entered the parked aircraft at "+plane.transform.InverseTransformPoint(root).ToString("F5")+
                        ", length "+definition.length);
                for(int i=0;i<squad.MemberMotion.Length;i++)
                {
                    var member=squad.MemberMotion[i];
                    var position=member.GlobalWorld.ToLocalPosition();
                    if(GroundAircraftClearance.Blocks(position,position,0))
                        throw new Exception("Member "+i+" entered the parked aircraft at "+plane.transform.InverseTransformPoint(position).ToString("F5")+
                            ", previous "+plane.transform.InverseTransformPoint(member.PreviousGlobalWorld.ToLocalPosition()).ToString("F5")+
                            ", root "+plane.transform.InverseTransformPoint(squad.transform.position).ToString("F5")+
                            ", length "+definition.length+" mode "+squad.Mode);
                }
                await UniTask.Yield();
            }
            float remaining=Vector3.Distance(squad.transform.position,goal.ToLocalPosition());
            Check(remaining<1.5f,"Squad did not finish routing around the parked aircraft, remaining distance "+remaining);
            File.AppendAllText(report,"PASS: rotated Ibis blocked at squad and member level, clear apron pass, nearest-side escape, manual move reached far side.\n");
        }
    }
}
