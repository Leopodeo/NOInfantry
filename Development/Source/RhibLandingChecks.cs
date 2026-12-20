using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
using P = NOInfantry.Squads.RhibPolicy;

namespace NOInfantry.Squads
{
    internal static class RhibLandingChecks
    {
        private static void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
        }

        internal static async UniTask Run()
        {
            Check(Rhib.Definition!=null,"The RHIB was not registered.");
            var faction=new GameObject("RHIB fixture faction");
            faction.SetActive(false);
            faction.AddComponent<Mirage.NetworkIdentity>();
            var headquarters=faction.AddComponent<FactionHQ>();
            headquarters.enabled=false;
            faction.SetActive(true);

            var at=new Vector3(4500f,Datum.LocalSeaY,-4500f);
            float edge=at.x+Rhib.Definition.width*.5f+P.ShoreRange-.12f;
            var bank=GameObject.CreatePrimitive(PrimitiveType.Cube);
            bank.layer=PhysicsLayers.Statics;
            bank.transform.position=new Vector3(edge+5f,at.y+.5f,at.z);
            bank.transform.localScale=new Vector3(10f,4f,16f);
            var seawall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            seawall.layer=PhysicsLayers.Statics;
            seawall.transform.position=new Vector3(edge+.3f,at.y+3f,at.z);
            seawall.transform.localScale=new Vector3(.6f,2f,16f);
            Physics.SyncTransforms();

            var ship=Spawner.i.SpawnShip(Rhib.Definition.unitPrefab,at.ToGlobalPosition(),
                Quaternion.identity,headquarters,"RHIB shore fixture",1f,false);
            Check(ship!=null,"The fixture could not spawn the native RHIB.");
            ship.GetComponent<LandingCraftAI>().enabled=false;
            ship.rb.isKinematic=true;
            var boat=ship.GetComponent<RhibBoat>();
            var existing=Squad.Live.ToHashSet();

            await UniTask.Delay(500);
            Check(F.Get<float>(boat,"shoreSince")>=0f,"The six-metre check missed the bank abeam.");
            ship.rb.position=ship.transform.position=at-Vector3.right;
            await UniTask.Delay(500);
            Check(F.Get<float>(boat,"shoreSince")<0f,"Leaving the six-metre range did not reset the timer.");
            Check(Squad.Live.All(existing.Contains),"Troops unloaded outside the six-metre range.");

            ship.rb.position=ship.transform.position=at;
            await UniTask.Delay(750);
            var firstSeen=F.Get<float>(boat,"shoreSince");
            Check(firstSeen>=0f&&Squad.Live.All(existing.Contains),"Troops unloaded before eight seconds.");
            await UniTask.WaitUntil(()=>Squad.Live.Any(s=>!existing.Contains(s)))
                .Timeout(TimeSpan.FromSeconds(12));
            Check(Time.fixedTime-firstSeen>=P.ShoreStopSeconds,"The shore timer unloaded early.");
            var landed=Squad.Live.Single(s=>!existing.Contains(s));
            Check(landed.Mode==SquadMode.Ground&&landed.Members.Length==P.TeamSize&&landed.Members.All(m=>
                m.Part.transform.position.x>=edge+.6f&&m.Part.transform.position.y>at.y+2f),
                "The blocked bow exit did not place all eight soldiers on the dry bank.");
            Check(!landed.HasDestination,"An unordered RHIB gave the landed squad an unintended destination.");
            await UniTask.Delay(450);
            Check(Squad.Live.Count(s=>!existing.Contains(s))==1,"The stationary RHIB deployed a second squad.");
        }
    }
}
