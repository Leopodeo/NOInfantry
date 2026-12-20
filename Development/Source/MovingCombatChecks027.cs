using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class MovingCombatChecks027
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"moving027.txt");
        private static bool startingRound;
        private static bool SkipEscalation()=>false;
        private static bool FixtureFlight(ref GameState __result)
        {
            if(!startingRound)return true;
            __result=GameState.SinglePlayer;
            return false;
        }

        private static void Check(bool ok,string message)
        {if(!ok)throw new InvalidOperationException(message);}

        private static void Record(string message)
        {
            File.AppendAllText(Report,message+Environment.NewLine);
            Plugin.Log.LogInfo("MOVING027 "+message);
        }

        private static FactionHQ Faction(string name)
        {
            var obj=new GameObject(name);
            obj.SetActive(false);
            obj.AddComponent<Mirage.NetworkIdentity>();
            var hq=obj.AddComponent<FactionHQ>();
            hq.enabled=false;
            obj.SetActive(true);
            return hq;
        }

        private static void Observe(TrackingInfo report,Unit unit)
        {
            report.UpdateInfo(unit.transform.position.ToGlobalPosition());
            report.lastSpottedTime=Time.timeSinceLevelLoad;
        }

        private static float Health(Unit unit)=>unit.GetAllParts().Where(p=>p!=null).Sum(p=>Mathf.Max(0,p.hitPoints));

        private static async UniTask Scenario(FactionHQ own,FactionHQ enemy,Vector3 origin,Role role,float crossingSpeed)
        {
            var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[1].unitPrefab,origin.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,own,"Moving AT team",1,true,null).GetComponent<Squad>();
            UnitRegistry.persistentUnitLookup[squad.Vehicle.persistentID]=new PersistentUnit(squad.Vehicle,squad.Vehicle.persistentID);
            NavigationPolicy.Hold(squad);
            var operatorMember=squad.Members.First(m=>m.Role==role);
            foreach(var member in squad.Members)
            {
                if(member!=operatorMember)member.Part.hitPoints=0;
                var primary=(Gun)member.Weapon;
                F.Set(primary,"bulletsLoaded",0);F.Set(primary,"magazines",0);primary.ammo=0;
            }
            await UniTask.Delay(200);
            var order=(origin+Vector3.forward*125).ToGlobalPosition();
            Check(GroundMovement.SetDestination(squad,order,true),"Manual route did not start.");
            await UniTask.WaitUntil(()=>squad.WalkingSpeed>.2f).Timeout(TimeSpan.FromSeconds(6));

            var weapon=operatorMember.Secondary;
            var range=weapon.info.targetRequirements;
            bool guided=weapon is MissileLauncher;
            float distance=guided?Mathf.Max(450f,range.minRange+125f):300f;
            var targetPosition=origin+new Vector3(35,0,distance);
            var definition=Encyclopedia.i.vehicles.First(d=>d.unitName.Contains("Linebreaker"));
            var target=Spawner.i.SpawnVehicle(definition.unitPrefab,targetPosition.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,enemy,"Moving launcher target",1,true,null);
            target.enabled=false;
            target.rb.isKinematic=!guided;
            if(guided)
            {
                target.rb.useGravity=false;
                target.rb.constraints=RigidbodyConstraints.FreezePositionY|RigidbodyConstraints.FreezePositionZ|RigidbodyConstraints.FreezeRotation;
            }
            foreach(var turret in target.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            var contact=new TrackingInfo(target);
            own.trackingDatabase[target.persistentID]=contact;
            Observe(contact,target);NativeContacts.Reset();
            var projectile=guided?((MissileLauncher)weapon).missile:InfantryProjectiles.Rocket;
            int originalAmmo=ShortAT.Remaining(weapon);
            Record(weapon.info.shortName+" target "+distance.ToString("F0")+" m, crossing "+crossingSpeed+
                " m/s, native range "+range.minRange+"–"+range.maxRange+" m.");

            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer=PhysicsLayers.Statics;
            wall.transform.position=origin+new Vector3(3,1.8f,16);
            wall.transform.localScale=new Vector3(14,3.6f,1);
            Physics.SyncTransforms();
            float until=Time.time+.45f;
            while(Time.time<until)
            {
                Observe(contact,target);
                Check(ShortAT.Remaining(weapon)==originalAmmo,"Launcher fired into terrain obstruction.");
                await UniTask.Yield();
            }
            wall.GetComponent<Collider>().enabled=false;
            UnityEngine.Object.Destroy(wall);
            Physics.SyncTransforms();

            float originalHealth=Health(target);
            if(guided)target.rb.velocity=Vector3.right*crossingSpeed;
            void UpdateTarget()
            {
                if(!guided)
                {
                    targetPosition.x+=crossingSpeed*Time.deltaTime;
                    target.rb.position=targetPosition;
                    target.transform.position=targetPosition;
                }
                Observe(contact,target);
            }
            Missile round=null;
            until=Time.time+17f;
            while(round==null&&Time.time<until)
            {
                UpdateTarget();
                round=UnityEngine.Object.FindObjectsOfType<Missile>().FirstOrDefault(m=>m.ownerID==squad.Vehicle.persistentID&&m.definition==projectile);
                await UniTask.Yield();
            }
            var turretState=operatorMember.SecondaryTurret;
            Check(round!=null,weapon.info.shortName+" did not emit. Ammo="+ShortAT.Remaining(weapon)+
                " target="+(turretState.GetTarget()==target)+" rangeOK="+LauncherLoadout.InRange(operatorMember,target)+
                " clear="+LauncherLoadout.Clear(squad,operatorMember,target)+" onTarget="+turretState.IsOnTarget()+
                " lock="+F.Get<float>(turretState,"timeOnTarget")+" of "+F.Get<float>(turretState,"lockTime"));
            Check(squad.WalkingSpeed>.2f&&squad.ManualDestination&&squad.Destination==order&&
                ShortAT.Remaining(weapon)==originalAmmo-1,"Launcher emission changed the move or spent the wrong ammo.");
            float height=F.Get<GlobalPosition>(round,"startPosition").ToLocalPosition().y-origin.y;
            var seeker=round.GetComponent<MissileSeeker>();
            if(guided)
            {
                Check(round.targetID==target.persistentID,"Native AT-145 launched without its acquired target.");
                Record("AT-145 seeker "+seeker.GetType().Name+" initial velocity "+F.Get<Vector3>(round,"startingVelocity")+
                    " target velocity "+target.rb.velocity+".");
            }
            Check(height>1f&&height<4f,"Launcher projectile did not start at shoulder height: "+height);
            Record("PASS: "+weapon.info.shortName+" native moving emission, correct ammo and shoulder height; blocker spent no ammo.");

            // The offline Encyclopedia disables ordinary missile physics. Start
            // only this test round using the game's normal in-mission startup.
            round.HQ.Value=own;
            startingRound=true;
            try
            {
                round.enabled=true;round.rb.isKinematic=false;round.rb.velocity=F.Get<Vector3>(round,"startingVelocity");
                if(guided)
                {
                    round.SetTarget(target);
                    AccessTools.Method(typeof(Missile),"TargetIDChanged").Invoke(round,new object[]{PersistentID.None,target.persistentID});
                }
                AccessTools.Method(typeof(Missile),"LocalStart").Invoke(round,null);
            }
            finally {startingRound=false;}
            // One projectile owns the impact test. Clear the gun so a second
            // round cannot silently cover for a miss from the first.
            ShortAT.Restore(weapon,0);
            until=Time.time+(guided?10f:4f);
            float nearest=float.MaxValue;
            float traceAt=0f;
            while(Time.time<until&&!target.disabled&&Health(target)>=originalHealth)
            {
                UpdateTarget();
                if(round!=null)
                {
                    var relative=RocketFireControl.TargetPoint(target)-round.transform.position;
                    nearest=Mathf.Min(nearest,relative.magnitude);
                    if(guided&&Time.time>=traceAt)
                    {
                        traceAt=Time.time+.5f;
                        Record("AT-145 delta "+relative+" velocity "+round.rb.velocity+" armed "+round.IsArmed()+
                            " tangible "+round.IsTangible()+" disabled "+round.disabled+
                            " visual "+F.Get<bool>(seeker,"hasVisual")+" obstructed "+F.Get<bool>(seeker,"targetObstructed"));
                    }
                }
                await UniTask.Yield();
            }
            Record(weapon.info.shortName+" impact: health "+originalHealth+" -> "+Health(target)+", nearest "+nearest.ToString("F2")+" m.");
            Check(target.disabled||Health(target)<originalHealth,"The "+weapon.info.shortName+" missed or failed to damage the target.");
            own.trackingDatabase.Remove(target.persistentID);
            NativeContacts.Reset();
            NavigationPolicy.Hold(squad);
            UnityEngine.Object.Destroy(target.gameObject);
        }

        private static async UniTask Engagement(FactionHQ own,FactionHQ enemy,float y)
        {
            var origin=new Vector3(0,y+.1f,0);
            var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[1].unitPrefab,origin.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,own,"Engagement route fixture",1,true,null).GetComponent<Squad>();
            var definition=Encyclopedia.i.vehicles.First(d=>d.unitName.Contains("Linebreaker"));
            var target=Spawner.i.SpawnVehicle(definition.unitPrefab,(origin+Vector3.forward*300).ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,enemy,"Reported engagement contact",1,true,null);
            target.enabled=false;target.rb.isKinematic=true;
            foreach(var turret in target.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            await UniTask.WaitUntil(()=>MortarFireControl.MotionReady(target)).Timeout(TimeSpan.FromSeconds(4));

            var objective=(origin+Vector3.forward*150).ToGlobalPosition();
            var manual=(origin+Vector3.right*40).ToGlobalPosition();
            squad.AutonomousObjectives=true;
            Check(GroundMovement.SetDestination(squad,objective),"Autonomous route did not start.");
            Plugin.OpportunisticVehicleEngagement.Value=true;
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement==null,"An unreported vehicle interrupted the route.");

            var contact=new TrackingInfo(target);
            own.trackingDatabase[target.persistentID]=contact;
            Observe(contact,target);NativeContacts.Reset();
            Plugin.OpportunisticVehicleEngagement.Value=false;
            squad.NextVehicleEngagement=0;
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement==null&&squad.Destination==objective,"Disabled F1 setting interrupted an objective.");
            Plugin.OpportunisticVehicleEngagement.Value=true;
            squad.NextVehicleEngagement=0;
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement!=null&&!squad.HasDestination,"A clear engagement did not pause the objective.");
            own.trackingDatabase.Remove(target.persistentID);
            NativeContacts.Reset();
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement==null&&squad.HasDestination&&squad.Destination==objective,
                "Losing contact failed to restore the exact objective.");

            own.trackingDatabase[target.persistentID]=contact;
            NativeContacts.Reset();
            squad.NextVehicleEngagement=0;
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement!=null,"Second clear engagement did not start.");
            Check(GroundMovement.SetDestination(squad,manual,true),"Explicit order was refused during engagement.");
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement==null&&squad.HasDestination&&squad.ManualDestination&&squad.Destination==manual,
                "An opportunistic engagement overrode an explicit map route.");

            Check(GroundMovement.SetDestination(squad,objective),"Objective did not resume after manual test.");
            squad.NextVehicleEngagement=0;
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement!=null,"Third clear engagement did not start.");
            NavigationPolicy.Hold(squad);
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement==null&&!squad.HasDestination&&!squad.HasPendingObjective,
                "HOLD retained opportunistic movement or restored the old objective.");
            Record("PASS: F1 opt-in, reported contacts, autonomous pause and route resume, manual movement priority and explicit HOLD.");

            // Force a blocked straight shot while leaving room to approach on
            // either side. Check the real temporary destination and cancellation.
            var rifleman=squad.Members.First(m=>m.Role==Role.AntiTank);
            var muzzle=F.Get<Transform[]>(rifleman.Secondary,"muzzles")[0];
            var crossing=Vector3.Lerp(muzzle.position,RocketFireControl.TargetPoint(target),.027f);
            var barrier=GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.layer=PhysicsLayers.Statics;
            barrier.transform.position=new Vector3(crossing.x,y+1.5f,crossing.z);
            barrier.transform.localScale=new Vector3(2.4f,3,.8f);
            Physics.SyncTransforms();
            squad.AutonomousObjectives=true;
            Check(GroundMovement.SetDestination(squad,objective),"Objective did not start for the obstacle test.");
            Check(!LauncherLoadout.Clear(squad,rifleman,target),"Obstacle fixture did not block the firing path.");
            squad.NextVehicleEngagement=0;
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement!=null&&squad.HasDestination&&squad.Destination!=objective&&
                squad.HasPendingObjective&&squad.PendingObjective==objective,
                "An obstructed shot did not get a short approach while retaining its objective.");
            Check(Vector3.Distance(squad.Destination.ToLocalPosition(),squad.transform.position)<13f,
                "The temporary firing approach was outside its local search.");
            Plugin.OpportunisticVehicleEngagement.Value=false;
            VehicleEngagement.Tick(squad);
            Check(squad.Engagement==null&&squad.HasDestination&&squad.Destination==objective,
                "Disabling the option during an approach lost the objective.");
            Record("PASS: blocked direct shot selected a short walkable approach and retained its objective.");
        }

        internal static async UniTask Run(bool engagement)
        {
            File.WriteAllText(Report,"Controlled moving native launchers."+Environment.NewLine);
            var patch=new Harmony("NOInfantry.Moving027Fixture");
            patch.Patch(AccessTools.Method(typeof(FactionHQ),"CheckEscalation"),
                prefix:new HarmonyMethod(typeof(MovingCombatChecks027),nameof(SkipEscalation)));
            patch.Patch(AccessTools.PropertyGetter(typeof(GameManager),"gameState"),
                prefix:new HarmonyMethod(typeof(MovingCombatChecks027),nameof(FixtureFlight)));
            var priorHud=CombatHUD.i;
            var hudRoot=new GameObject("Offline combat HUD fixture");
            hudRoot.SetActive(false);
            CombatHUD.i=hudRoot.AddComponent<CombatHUD>();
            bool debug=Plugin.RocketFireDebug.Value;
            bool oldEngagement=Plugin.OpportunisticVehicleEngagement.Value;
            try
            {
                Plugin.RocketFireDebug.Value=true;
                float y=Mathf.Max(550f,Datum.LocalSeaY+550f);
                var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);
                platform.layer=PhysicsLayers.Statics;
                platform.transform.position=new Vector3(0,y-.5f,0);
                platform.transform.localScale=new Vector3(1600,1,1600);
                Physics.SyncTransforms();
                var own=Faction("Moving launcher friendly HQ");
                var enemy=Faction("Moving launcher enemy HQ");
                Plugin.OpportunisticVehicleEngagement.Value=false;
                if(engagement)await Engagement(own,enemy,y);
                else
                {
                    await Scenario(own,enemy,new Vector3(-350,y+.10f,0),Role.AntiTank,0);
                    await Scenario(own,enemy,new Vector3(0,y+.10f,0),Role.AntiTank,8f);
                    await Scenario(own,enemy,new Vector3(350,y+.10f,0),Role.GuidedAntiTank,8f);
                }
            }
            finally
            {
                CombatHUD.i=priorHud;
                UnityEngine.Object.Destroy(hudRoot);
                Plugin.RocketFireDebug.Value=debug;
                Plugin.OpportunisticVehicleEngagement.Value=oldEngagement;
                patch.UnpatchSelf();
            }
        }
    }
}
