using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class TransportContextChecks
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"transport-context.txt");
        private static void Check(bool state,string message)
        {
            if(!state)throw new InvalidOperationException(message);
        }

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Report,"Ground convoy and field-structure native fixture.\n");
            var bridge=GameObject.CreatePrimitive(PrimitiveType.Cube);
            bridge.layer=PhysicsLayers.Statics;
            bridge.transform.position=new Vector3(0,y+7.5f,-70f);
            bridge.transform.localScale=new Vector3(8f,1f,60f);
            Physics.SyncTransforms();
            var def=Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="6x6_1_APC");
            var carrier=GroundTransportChecks.Spawn(def,new Vector3(0,y+9.25f,-70f),own);
            await UniTask.Delay(3300);
            var squad=GroundTransport.Passenger(carrier);
            int rifle=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="RIFLE_SQUAD");
            var hostile=IndirectChecks068.Spawn(rifle,new Vector3(50f,y,-10f),enemy);
            try
            {
                Check(squad?.Mode==SquadMode.Carried,"APC did not start loaded.");
                GroundTransport.RecordHostileHit(carrier,hostile.Vehicle.persistentID);
                await UniTask.Delay(2000);
                Check(squad.Mode==SquadMode.Carried,"The APC unloaded onto a narrow elevated bridge.");
                carrier.rb.position=new Vector3(0,y+1.25f,40f);
                carrier.transform.position=carrier.rb.position;
                carrier.rb.velocity=Vector3.zero;
                Physics.SyncTransforms();
                float deadline=Time.realtimeSinceStartup+21f;
                while(squad.Mode!=SquadMode.Ground&&Time.realtimeSinceStartup<deadline)await UniTask.Yield();
                Check(squad.Mode==SquadMode.Ground,"The APC forgot hostile infantry contact while crossing the bridge.");
                File.AppendAllText(Report,"PASS: hostile infantry contact was retained across a narrow bridge and triggered dismount on open ground.\n");
            }
            finally {UnityEngine.Object.Destroy(bridge);}

            var type=Encyclopedia.i.vehicleTypes.FindIndex(entry=>entry.typeName==FieldStructures.CategoryName);
            var sprites=FieldStructures.Definitions.Select(definition=>definition.mapIcon).ToArray();
            Check(type>=0&&sprites[0]!=null&&sprites[1]!=null&&sprites[0]!=sprites[1],"Field structures lack separate icons.");
            for(int i=0;i<2;i++)
            {
                var placed=FieldStructures.Spawn(i,own,new Vector3(90f+i*8f,y,-25f),Quaternion.Euler(0,37f,0));
                var placedType=FieldStructures.Definitions[i].vehicleType;
                Check((int)placedType==type&&CategoryNames.Name(ref placedType)==FieldStructures.CategoryName&&!placed.definition.mapOrient,
                    "Field structure still uses the Infantry category or a rotating marker.");
                var rotation=placed.transform.rotation;
                var position=placed.transform.position;
                AccessTools.Method(typeof(UnitCommand),"ServerSetDestination").Invoke(placed.GetComponent<UnitCommand>(),
                    new object[]{(position+Vector3.right*25f).ToGlobalPosition(),player,false});
                await UniTask.Delay(450);
                Check(Vector3.Distance(placed.transform.position,position)<.05f&&Quaternion.Angle(placed.transform.rotation,rotation)<1f,
                    "A field structure obeyed a movement order.");
            }
            File.AppendAllText(Report,"PASS: cache and barricade have separate stationary map symbols and reject movement orders.\n");
        }
    }
}
