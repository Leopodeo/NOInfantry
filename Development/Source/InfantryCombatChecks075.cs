using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class InfantryCombatChecks075
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"combat075.txt");
        private static void Check(bool valid,string message)
        {
            if(!valid)throw new InvalidOperationException("Infantry combat: "+message);
        }
        private static void Record(string message)=>File.AppendAllText(Report,message+"\n");

        private static void Damage(Squad squad,Unit source)
        {
            var part=squad.Members[0].Part;
            var previous=part.hitPoints;
            part.TakeDamage(2f,0f,1f,0f,0f,source.persistentID);
            Check(part.hitPoints<previous,"native damage did not reach a member.");
        }

        internal static async UniTask Run(FactionHQ friendly,FactionHQ hostile,float floor)
        {
            File.WriteAllText(Report,"Native infantry combat fixture.\n");
            int rifles=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="RIFLE_SQUAD");
            var at=new Vector3(0,floor+.04f,0);
            var squad=IndirectChecks068.Spawn(rifles,at,friendly);
            var ally=IndirectChecks068.Target(at+new Vector3(80,0,-10),friendly);
            var enemy=IndirectChecks068.Target(at+new Vector3(0,0,-75),hostile);
            await UniTask.Delay(800);
            var pivot=squad.Members[0].Part.transform.position;
            Damage(squad,ally);
            Check(!squad.Combat.UnderFire,"friendly damage changed combat stance.");
            Damage(squad,enemy);
            await UniTask.Delay(250);
            Check(squad.Combat.UnderFire&&squad.Combat.Threat(enemy)&&
                  squad.Combat.CoverOffset==Vector3.zero&&!squad.HasDestination&&
                  Vector3.Distance(pivot,squad.Members[0].Part.transform.position)<.15f&&
                  SquadCommandUI.NavigationStatus(squad).Contains("Hold  \u00b7  Under fire"),
                  $"a hostile hit did not preserve HOLD (status={SquadCommandUI.NavigationStatus(squad)}, threat={squad.Combat.Threat(enemy)}, destination={squad.HasDestination}, movement={Vector3.Distance(pivot,squad.Members[0].Part.transform.position):F2} m).");
            Record("PASS: actual hostile damage wakes the squad and sets Under fire. Friendly damage leaves stance alone. HOLD preserves feet and orders.");

            var saved=squad.transform.position.ToGlobalPosition()+Vector3.right*45f;
            Check(GroundMovement.SetDestination(squad,saved,true),"manual movement failed to start.");
            Damage(squad,enemy);
            Check(squad.ManualDestination&&squad.Destination==saved&&squad.Combat.CoverOffset==Vector3.zero,
                "incoming damage redirected the explicit map order.");

            enemy.DisableUnit();
            var moving=IndirectChecks068.Spawn(rifles,at+Vector3.right*25f,friendly);
            var attacker=IndirectChecks068.Target(at+new Vector3(25,0,-70),hostile);
            await UniTask.Delay(180);
            for(int i=0;i<moving.Members.Length;i++)
            {
                var position=at+new Vector3(25+(i%2)*.8f,0,(i/2)*.65f);
                moving.Members[i].Part.transform.position=position;
                MemberNavigation.Reseed(moving,i,position);
            }
            var cover=GameObject.CreatePrimitive(PrimitiveType.Cube);
            cover.layer=PhysicsLayers.Statics;
            cover.name="Native combat test wall";
            cover.transform.position=at+new Vector3(28.1f,1.3f,-5);
            cover.transform.localScale=new Vector3(2.6f,2.6f,.6f);
            Physics.SyncTransforms();
            moving.AutonomousObjectives=true;
            var objective=moving.transform.position.ToGlobalPosition()+Vector3.forward*70;
            Check(GroundMovement.SetDestination(moving,objective),"automatic movement failed to start.");
            var oldRoot=moving.transform.position;
            Damage(moving,attacker);
            // Remove the hostile contact while keeping the hull live so the cover timer must expire.
            // The native AI can otherwise issue a new attack order against this fixture target.
            attacker.HQ.Value=friendly;
            var feet=moving.Combat.CoverFeet;
            var poses=moving.Combat.CoverPoses;
            Check(feet!=null&&poses.Any(p=>p!=0)||moving.Combat.CoverOffset.sqrMagnitude>1f,
                "no nearby supported cover was chosen.");
            var state=SquadState.Capture(moving);
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            using(var reader=new BinaryReader(stream))
            {
                SquadNet.WriteState(writer,state);stream.Position=0;
                var copy=SquadNet.ReadState(reader);
                Check(copy.UnderFire&&copy.CombatCover==moving.Combat.CoverOffset&&
                      (feet==null||copy.SoldierCoverFeet.SequenceEqual(feet)&&copy.SoldierCoverPoses.SequenceEqual(poses))&&
                      stream.Position==stream.Length,
                    "combat posture or cover offset was lost in the squad packet.");
            }
            float arriveBy=Time.realtimeSinceStartup+5f;
            bool Arrived() => feet==null?moving.Members[0].Part.transform.position.x>26.6f:
                moving.Members.Where((m,i)=>poses[i]!=0&&
                    Vector3.Distance(m.Part.transform.position,feet[i].ToLocalPosition())<.65f).Any();
            while(!Arrived()&&Time.realtimeSinceStartup<arriveBy)await UniTask.Yield();
            Check(Arrived()&&Vector3.Distance(oldRoot,moving.transform.position)<.3f&&moving.Destination==objective,
                  "members did not reach cover with their route held safely.");
            float resumeBy=Time.time+21f;
            float resumeTimeout=Time.realtimeSinceStartup+36f;
            bool Resumed() => moving.Combat.CoverFeet==null&&moving.Combat.CoverOffset==Vector3.zero&&
                moving.HasDestination&&Vector3.Distance(moving.Destination.ToLocalPosition(),objective.ToLocalPosition())<.65f&&
                Vector3.Distance(oldRoot,moving.transform.position)>.3f;
            while(!Resumed()&&Time.time<resumeBy&&Time.realtimeSinceStartup<resumeTimeout)await UniTask.Yield();
            Check(Resumed(),$"the squad did not resume its objective after taking cover. Under fire={moving.Combat.UnderFire}, individual posts={moving.Combat.CoverFeet!=null}, offset={moving.Combat.CoverOffset}, paused={moving.Combat.PausedAdvance}, walking to cover={moving.Combat.WalkingToCover}, manual={moving.ManualDestination}, route={moving.HasDestination}, destination={moving.Destination.ToLocalPosition():F2}, expected={objective.ToLocalPosition():F2}, root moved={Vector3.Distance(oldRoot,moving.transform.position):F2} m.");
            Record("PASS: autonomous riflemen moved to supported nearby cover, held their formation, resumed the original objective, and retained cover state in the squad packet.");

            var distantAt=at+Vector3.right*450f;
            var distant=IndirectChecks068.Spawn(rifles,distantAt,friendly);
            var distantAttacker=IndirectChecks068.Target(distantAt-Vector3.forward*50f,hostile);
            await UniTask.Delay(160);
            var distantWall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            distantWall.layer=PhysicsLayers.Statics;
            distantWall.transform.position=distantAt+new Vector3(36.5f,1.3f,50f);
            distantWall.transform.localScale=new Vector3(6f,2.6f,.6f);
            Physics.SyncTransforms();
            distant.AutonomousObjectives=true;
            var distantStart=distant.transform.position;
            var distantObjective=distantStart.ToGlobalPosition()+Vector3.left*130f;
            Check(GroundMovement.SetDestination(distant,distantObjective),"distant cover fixture could not start movement.");
            Damage(distant,distantAttacker);
            float coverDistance=Vector3.Distance(distantStart,distant.Destination.ToLocalPosition());
            Check(distant.Combat.WalkingToCover&&coverDistance>60f&&coverDistance<=100.1f,
                $"no walkable distant cover selected (distance {coverDistance:F1}).");
            await UniTask.Delay(1600);
            Check(Vector3.Distance(distantStart,distant.transform.position)>1f&&distant.Combat.WalkingToCover,
                "distant cover used no ordinary walking movement.");
            var manualOrder=distant.transform.position.ToGlobalPosition()+Vector3.left*55f;
            Check(GroundMovement.SetDestination(distant,manualOrder,true)&&!distant.Combat.WalkingToCover&&
                distant.ManualDestination&&distant.Destination==manualOrder,"the manual order did not replace the cover approach.");
            Record($"PASS: cover {coverDistance:F1} m away is reachable through ordinary walking and explicit map orders take priority.");
            UnityEngine.Object.Destroy(distantWall);

            int sniperType=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="SNIPER_TEAM");
            var sniper=IndirectChecks068.Spawn(sniperType,at+new Vector3(120,0,0),friendly);
            var opponent=IndirectChecks068.Spawn(rifles,at+new Vector3(120,0,170),hostile);
            await UniTask.Delay(180);
            var marksman=sniper.Members.First(m=>m.Role==Role.Sniper);
            var station=F.Get<WeaponStation[]>(marksman.Turret,"weaponStations")[0];
            F.Set(marksman.Turret,"target",null);
            var assess=AccessTools.Method(typeof(Turret),"AssessTargetPriority");
            // Earlier scenarios may have nearby friendly spotters in this host.
            friendly.trackingDatabase.Remove(opponent.Vehicle.persistentID);
            NativeContacts.Reset();
            assess.Invoke(marksman.Turret,new object[]{opponent.Vehicle,0f});
            Check(marksman.Turret.GetTarget()==null,"the sniper acquired unreported infantry.");
            IndirectChecks068.Observe(friendly,opponent.Vehicle);
            var priority=new object[]{opponent.Vehicle,0f};
            assess.Invoke(marksman.Turret,priority);
            Check(marksman.Turret.GetTarget()==opponent.Vehicle&&(float)priority[1]>0f,
                "native selection did not commit the reported infantry target for the sniper.");
            Check(PrecisionWeapons.Heavy(marksman)&&station.WeaponInfo.shortName=="20 mm AMR","fixture did not use the 20 mm sniper rifle.");
            Record("PASS: the native sniper turret selected reported infantry and ignored the unreported squad.");
            UnityEngine.Object.Destroy(cover);
        }
    }
}
