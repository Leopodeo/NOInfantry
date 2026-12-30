using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class NearImpactChecks714
    {
        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float y)
        {
            var report=Path.Combine(BepInEx.Paths.GameRootPath,"nearimpacts714.txt");
            File.WriteAllText(report,"Native bullets landing close to infantry.\n");
            int rifles=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="RIFLE_SQUAD");
            Vector3 at=new Vector3(0,y+.04f,0);
            var holding=IndirectChecks068.Spawn(rifles,at,own);
            var walking=IndirectChecks068.Spawn(rifles,at+Vector3.right*45f,own);
            var ally=IndirectChecks068.Target(at+Vector3.forward*65f,own);
            var hostile=IndirectChecks068.Target(at+Vector3.back*65f,enemy);
            await UniTask.Delay(1200);
            var gun=holding.Members.Select(m=>m.Weapon).OfType<Gun>().First();

            var holdMember=holding.Members.OrderBy(m=>m.Part.transform.position.x).First();
            var holdPosition=holdMember.Part.transform.position;
            var friendlyBullet=BulletSim.Create(ally,gun,null);
            var enemyBullet=BulletSim.Create(hostile,gun,null);
            var velocity=Vector3.down*gun.info.muzzleVelocity;
            Fire(friendlyBullet,holding,1.45f,y,velocity);
            Fire(enemyBullet,holding,7f,y,velocity);
            await UniTask.Delay(150);
            Check(!holding.Combat.UnderFire,"a friendly nearby impact or a distant hostile impact caused pressure.");

            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer=PhysicsLayers.Statics;
            wall.transform.position=new Vector3(holdPosition.x-.8f,y+1.3f,holdPosition.z);
            wall.transform.localScale=new Vector3(.25f,2.6f,12f);
            Fire(enemyBullet,holding,1.45f,y,velocity);
            await UniTask.Delay(150);
            Check(!holding.Combat.UnderFire,"a wall did not screen a nearby hostile impact.");
            UnityEngine.Object.Destroy(wall);
            await UniTask.Yield();

            float health=holding.Members.Sum(m=>m.Part.hitPoints);
            Fire(enemyBullet,holding,1.45f,y,velocity);
            await UniTask.Delay(180);
            Check(holding.Combat.UnderFire&&!holding.Combat.Threat(hostile)&&!holding.HasDestination&&
                 holding.Combat.CoverOffset==Vector3.zero&&
                 Mathf.Approximately(health,holding.Members.Sum(m=>m.Part.hitPoints))&&
                 Vector3.Distance(holdPosition,holdMember.Part.transform.position)<.3f,
                $"Hostile miss reaction did not respect HOLD: under fire={holding.Combat.UnderFire}, " +
                 $"health={holding.Members.Sum(m=>m.Part.hitPoints)}, start={holdPosition}, pos={holdMember.Part.transform.position}.");
            Check(holdMember.Street.Weight(Time.time)>0&&
                  holding.Members.Any(m=>(m.Part.transform.position-holdPosition).sqrMagnitude>4f*4f&&m.Street.Weight(Time.time)==0),
                  "Near miss did not stay local to the exposed soldier.");
            Check(F.Get<int>(holding.Combat,"pressure")==1,"One near miss counted as multiple impacts");
            File.AppendAllText(report,"PASS: exactly one squad pressure event, local flinch and a distant unaffected member.\n");
            File.AppendAllText(report,"PASS: only the exposed, nearby hostile impact put the holding squad under fire. No damage, target intel or movement order.\n");

            var destination=walking.transform.position.ToGlobalPosition()+Vector3.forward*55f;
            Check(GroundMovement.SetDestination(walking,destination,true),"manual movement failed to start.");
            Fire(enemyBullet,walking,1.45f,y,velocity);
            await UniTask.Delay(220);
            Check(walking.Combat.UnderFire&&walking.ManualDestination&&walking.Destination==destination&&
                 walking.Combat.CoverOffset==Vector3.zero,"hostile near impact redirected a manual order.");
            await UniTask.Delay(2200);
            Check(!holding.Combat.UnderFire&&!walking.Combat.UnderFire&&walking.Destination==destination,
                "pressure did not expire or route was lost.");
            File.AppendAllText(report,"PASS: pressure expired while the moving squad kept its original map destination.\n");
            // Start the last member on the far side of the final approach.
            // A near miss while the marker has already arrived must not cancel
            // this person's outstanding walk. Normal HOLD still cancels it.
            int last=Array.IndexOf(holding.Members,holdMember);
            var prior=holding.transform.position+Vector3.left*12;
            prior.y=y+.04f;
            MemberNavigation.Reseed(holding,last,prior);
            holdMember.Part.transform.position=prior;
            MemberNavigation.FinishWalk(holding);
            Fire(enemyBullet,holding,1.45f,y,velocity);
            await UniTask.Delay(230);
            Check(holding.Combat.UnderFire&&holding.MemberMotion[last].CatchingUp,
                "A near miss erased the final approach for a separated member.");
            float until=Time.time+8f;
            while(Time.time<until&&holding.MemberMotion[last].CatchingUp)await UniTask.Yield();
            Check(!holding.MemberMotion[last].CatchingUp&&
                ParaFlight.Horizontal(holding.MemberMotion[last].GlobalWorld.ToLocalPosition()-holding.transform.position).magnitude<6.4f,
                "The separated member never finished the walk after the near miss.");
            File.AppendAllText(report,"PASS final approach resumed after pressure cleared.\n");
            holding.Vehicle.DisableUnit();
            walking.Vehicle.DisableUnit();
            ally.DisableUnit();
            hostile.DisableUnit();
        }

        private static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException("Infantry near impacts: "+message);
        }

        private static void Fire(BulletSim sim,Squad squad,float offset,float y,Vector3 velocity)
        {
            var near=squad.Members.OrderBy(m=>m.Part.transform.position.x).First().Part.transform.position;
            var muzzle=new GameObject("Native impact test muzzle");
            muzzle.transform.SetPositionAndRotation(new Vector3(near.x-offset,y+6f,near.z),
                Quaternion.LookRotation(Vector3.down,Vector3.forward));
            Physics.SyncTransforms();
            sim.AddBullet(muzzle.transform,velocity,0f,2f,false,0f,Color.clear,0f,null);
            UnityEngine.Object.Destroy(muzzle);
        }
    }
}
