using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        internal static string DebugTransfer(GroundVehicle carrier)
        {
            if (!active.TryGetValue(carrier.persistentID.Id, out var transfer)) return "no assignment";
            var route = destinations.GetOrCreateValue(carrier);
            return $"{transfer.LastDecision}, cached={route.Target}, used={route.Used}, held={transfer.Holding}, active={transfer.Unloading}, manual={transfer.PlayerMovePending}, grace={transfer.EarliestAuto-Time.time:F1}, dist={AssaultDistance}, retry={transfer.NextExitCheck-Time.time:F1}";
        }

        private static string BattleReport => Path.Combine(BepInEx.Paths.GameRootPath,"ground-battle.txt");
        private static void BattleRecord(string text) => File.AppendAllText(BattleReport,text+"\n");
        private static void BattleCheck(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static async UniTask TestCombatDismount(FactionHQ own, FactionHQ enemy, float y)
        {
            File.WriteAllText(BattleReport,"Controlled fight, real vehicle prefabs, host AI and infantry.\n");
            var apc = Encyclopedia.i.vehicles.Single(d => d.jsonKey == "6x6_1_APC");
            var tank = Encyclopedia.i.vehicles.Single(d => d.jsonKey == "MBT1");
            if(Environment.GetCommandLineArgs().Contains("--infantry-footlane"))
            {
                await CheckFootDetour(own,y,apc,Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD"));
                return;
            }
            var lead = GroundTransportChecks.Spawn(apc,new Vector3(15,y+1.35f,0),own);
            var wing = GroundTransportChecks.Spawn(apc,new Vector3(46,y+1.35f,-16),own);
            var foe = GroundTransportChecks.Spawn(tank,new Vector3(18,y+1.35f,118),enemy);
            var secondFoe = GroundTransportChecks.Spawn(tank,new Vector3(34,y+1.35f,124),enemy);
            var rifle = Array.FindIndex(Catalog.Specs,s => s.Key == "RIFLE_SQUAD");
            var threat = IndirectChecks068.Spawn(rifle,new Vector3(22,y+.07f,80),enemy);
            await UniTask.Delay(1600);
            var first = active[lead.persistentID.Id];
            var second = active[wing.persistentID.Id];
            first.EarliestAuto = Time.time + 60f;
            second.EarliestAuto = Time.time + 60f;
            own.trackingDatabase[foe.persistentID] = new TrackingInfo(foe){lastSpottedTime=Time.timeSinceLevelLoad};
            own.trackingDatabase[secondFoe.persistentID] = new TrackingInfo(secondFoe){lastSpottedTime=Time.timeSinceLevelLoad};
            NativeContacts.Reset();
            var againstArmor = ObserveBattle(first,false,default);
            var armoredDecision = Decide(first,againstArmor);
            BattleCheck(againstArmor.HostileArmor>1f && armoredDecision==DismountDecision.Outmatched,
                $"Unsupported carrier pulled up for a hostile tank: armor={againstArmor.HostileArmor:F1} decision={armoredDecision}.");
            BattleRecord("PASS: an armored threat that outweighs the local force keeps the APC mounted.");

            // 0.7.49.17: Native movement commands, sustained decisions, supported weapons, and air cover.
            lead.SetHoldPosition(false);
            var originalRoute = new Vector3(15,y,210).ToGlobalPosition();
            lead.UnitCommand.SetDestination(originalRoute,false);
            PublishDecision(first,againstArmor,armoredDecision);
            ApplyDismountPosture(first,armoredDecision);
            BattleCheck(first.Holding && first.PostureOwned && lead.GetHoldPosition() && lead.GetDestination()==originalRoute,
                "Outmatched did not issue a native hold while retaining the original route.");
            BattleRecord("PASS: outmatched APC takes native HOLD and retains its prior route.");
            var borderline = new DismountBattle { Readiness=1f, HostileFoot=Plugin.GroundDismountOutmatchedRatio.Value-.05f };
            BattleCheck(Decide(first,borderline)==DismountDecision.Outmatched,"The minimum decision dwell did not hold.");
            first.DecisionSince=Time.time-Plugin.GroundDismountDecisionLock.Value-1f;
            BattleCheck(Decide(first,borderline)==DismountDecision.Outmatched,"Marginal pressure incorrectly released an outmatched carrier.");
            borderline.HostileFoot=1f;
            BattleCheck(Decide(first,borderline)==DismountDecision.Fight,"A substantial change did not release a held decision.");
            BattleRecord("PASS: small strength changes during and after the dwell do not flip OUTMATCHED into FIGHT.");
            first.DecisionSince=Time.time-Plugin.GroundDismountHoldTimeout.Value-1f;
            float retreatUntil=Time.time+4f;
            while(!first.LocalMoveActive&&Time.time<retreatUntil)
            {
                ApplyDismountPosture(first,DismountDecision.Outmatched);
                await UniTask.Delay(100);
            }
            BattleCheck(first.LocalMoveActive&&Vector3.Dot(
                Flat(first.LocalMoveGoal.ToLocalPosition()-lead.transform.position),
                Flat(againstArmor.FrontGlobal.ToLocalPosition()-lead.transform.position))<0f,
                "Outmatched escalation did not choose a screened waypoint away from contact.");
            BattleCheck(SetAuto(lead,false)&&!first.LocalMoveActive&&!first.Holding&&lead.GetDestination()==originalRoute,
                "Disabling automatic dismount did not cancel its retreat and restore the original route.");
            SetAuto(lead,true);
            first.EarliestAuto=Time.time+60f;
            lead.SetHoldPosition(false);
            lead.UnitCommand.SetDestination(originalRoute,false);
            PublishDecision(first,againstArmor,DismountDecision.Outmatched);
            first.DecisionSince=Time.time-Plugin.GroundDismountDecisionLock.Value-1f;
            HoldForDecision(first);
            BattleRecord("PASS: a persistent outmatch escalates to a move away from contact; disabling auto restores the route.");

            var support = new List<GroundVehicle>();
            for (int i=0;i<6;i++) support.Add(GroundTransportChecks.Spawn(tank,new Vector3(-12-i*14f,y+1.4f,29+i*6f),own));
            await UniTask.Delay(350);
            own.trackingDatabase[foe.persistentID].lastSpottedTime = Time.timeSinceLevelLoad;
            own.trackingDatabase[secondFoe.persistentID].lastSpottedTime = Time.timeSinceLevelLoad;
            NativeContacts.Reset();
            var reinforced = ObserveBattle(first,false,default);
            BattleCheck(reinforced.FriendlyArmor>1f && Decide(first,reinforced)==DismountDecision.Fight,
                $"Friendly armor did not change decision: support={reinforced.FriendlyArmor:F1}, demand={reinforced.Demand:F1}.");
            BattleRecord("PASS: nearby armed friendly vehicles turn the same hostile contact into an unloading opportunity.");
            PublishDecision(first,default,DismountDecision.Passing);
            ApplyDismountPosture(first,DismountDecision.Passing);
            BattleCheck(!lead.GetHoldPosition() && !first.Holding && lead.GetDestination()==originalRoute,
                "Passing did not release an outmatched hold and restore its route.");
            lead.SetHoldPosition(true);
            lead.StopImmediately();
            BattleRecord("PASS: passing returns control to the original native route.");

            own.trackingDatabase.Remove(foe.persistentID);
            own.trackingDatabase.Remove(secondFoe.persistentID);
            Spawner.i.ServerObjectManager.Destroy(foe.gameObject);
            Spawner.i.ServerObjectManager.Destroy(secondFoe.gameObject);
            foreach(var friendly in support) Spawner.i.ServerObjectManager.Destroy(friendly.gameObject);
            own.trackingDatabase[threat.Vehicle.persistentID] = new TrackingInfo(threat.Vehicle){lastSpottedTime=Time.timeSinceLevelLoad};
            NativeContacts.Reset();
            var foot = ObserveBattle(first,false,default);
            BattleCheck(foot.ContactId==threat.Vehicle.persistentID.Id && Decide(first,foot)==DismountDecision.Fight,
                "Infantry contact in the path did not warrant a dismount.");
            BattleCheck(foot.CarrierFirepower>0f && GroundWeaponScore(lead,100f)==0f,
                "Carrier firepower did not recognize a usable weapon or reject an unsuitable armor tier.");
            var ifv = GroundTransportChecks.Spawn(Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="6x6_1_IFV"),
                new Vector3(440,y+1.35f,290),own);
            float weaponStrength=GroundWeaponScore(ifv,0f);
            BattleCheck(weaponStrength>0f,"The native IFV did not supply its weapons to the strength score.");
            var stations=ifv.weaponStations.ToArray();
            ifv.weaponStations.AddRange(stations);
            BattleCheck(GroundWeaponScore(ifv,0f)==weaponStrength,"Duplicating stations double-counted IFV weapons.");
            ifv.weaponStations.RemoveRange(stations.Length,stations.Length);
            foreach(var weapon in stations.SelectMany(station=>station.Weapons))
            {
                if(weapon is MissileLauncher missile)F.Set(missile,"reloadingAmmo",0);
                weapon.ammo=0;
            }
            BattleCheck(GroundWeaponScore(ifv,0f)==0f,"Empty IFV weapons were counted.");
            Spawner.i.ServerObjectManager.Destroy(ifv.gameObject);
            BattleRecord("PASS: loaded native APC/IFV weapons contribute against suitable targets and duplicate/unavailable stations add no strength.");
            float wingCooldown = second.EarliestAuto;
            RecordHostileHit(lead,threat.Vehicle.persistentID);
            BattleCheck(second.GroupHitUntil > Time.time && second.HitUntil <= Time.time &&
                second.EarliestAuto == wingCooldown, "Convoy report bypassed a protected boarding cooldown.");
            var shared = ObserveBattle(second,false,default);
            second.GroupHitUntil = 0f;
            var observedOnly = ObserveBattle(second,false,default);
            BattleCheck(shared.Demand == observedOnly.Demand, "Shared contact was counted twice.");
            second.GroupHitUntil = first.HitUntil;
            BattleCheck(ObserveBattle(first,false,default).Incoming>.9f,"Incoming fire did not change urgency.");
            first.EarliestAuto=Time.time;
            second.EarliestAuto=Time.time+.2f;
            CheckAutomaticDismount(first);
            // Check the wing while the shared contact is still alive. It can
            // legitimately return to transit before the last passenger exits.
            second.NextExitCheck=0f;
            CheckAutomaticDismount(second);
            BattleCheck(second.LastDecision==DismountDecision.Fight && second.Unloading,
                $"Wing with its own clear lane did not commit. Got {second.LastDecision}.");
            float until=Time.realtimeSinceStartup+21f;
            while((first.Squad.Mode!=SquadMode.Ground||second.Squad.Mode!=SquadMode.Ground)&&Time.realtimeSinceStartup<until)
            {
                var target = threat.Vehicle;
                if (!target.disabled)
                {
                    if (!own.trackingDatabase.TryGetValue(target.persistentID,out var report))
                        own.trackingDatabase[target.persistentID] = report = new TrackingInfo(target);
                    report.lastSpottedTime = Time.timeSinceLevelLoad;
                }
                await UniTask.Delay(125);
            }
            BattleCheck(first.Squad.Mode==SquadMode.Ground,"The protected lead squad did not complete its native dismount.");
            BattleCheck(second.Squad.Mode==SquadMode.Ground,"Wing did not finish unloading through its own exit.");
            BattleRecord("PASS: two carriers responding to one contact both unload through distinct lanes.");
            await CheckLocalExitAndAir(own,enemy,y,apc,rifle);
            await CheckIncomingMissile(own,enemy,y,apc);
            await CheckTightStreet(own,y,apc);
            await CheckReactionWindow(own,enemy,y);
            await CheckFootDetour(own,y,apc,rifle);
        }

        // 0.7.49.17: Exercise actual hull geometry, native waypoint acceptance, and the aircraft damage hook.
        private static async UniTask CheckLocalExitAndAir(FactionHQ own, FactionHQ enemy, float y, VehicleDefinition def, int rifle)
        {
            var carrier=GroundTransportChecks.Spawn(def,new Vector3(525,y+1.35f,-340),own);
            var threat=IndirectChecks068.Spawn(rifle,new Vector3(525,y+.07f,-430),enemy);
            await UniTask.Delay(900);
            var order=active[carrier.persistentID.Id];
            order.EarliestAuto=Time.time+60f;
            carrier.SetHoldPosition(false);
            BattleCheck(GroundTransportHatch.RearSill(carrier,out var hull,out var sill),"Carrier hatch fixture was unavailable.");
            var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.layer=PhysicsLayers.Statics;
            blocker.transform.position=hull.transform.TransformPoint(sill)-carrier.transform.forward*.9f;
            blocker.transform.localScale=new Vector3(5f,2f,1.3f);
            Physics.SyncTransforms();
            RecordHostileHit(carrier,threat.Vehicle.persistentID);
            BattleCheck(!TryExitRoute(carrier,order.Squad,out _,out _,out _,true,null,default),
                "Fixture obstacle failed to block the actual exit.");
            order.NextExitCheck=0f;
            CheckAutomaticDismount(order);
            BattleCheck(order.LastDecision==DismountDecision.NoSafeExit&&order.PostureOwned,
                $"Blocked exit did not enter clearance posture. Decision={order.LastDecision}.");
            float until=Time.time+5f;
            while(!order.LocalMoveActive&&Time.time<until)
            {
                order.NextExitCheck=0f;
                CheckAutomaticDismount(order);
                await UniTask.Delay(150);
            }
            BattleCheck(order.LocalMoveActive&&carrier.GetDestination()==order.LocalMoveGoal,
                "Blocked rear exit produced no short native reposition order.");
            var stalled=order.LocalMoveGoal;
            order.LocalMoveUntil=Time.time-.01f;
            BattleCheck(UpdateLocalMove(order)&&!order.LocalMoveActive&&UnavailableLocalWaypoint(order,stalled),
                "A timed-out native maneuver left the same endpoint available for an immediate retry.");
            order.NextReposition=0f;
            until=Time.time+5f;
            while(!order.LocalMoveActive&&Time.time<until)
            {
                order.NextExitCheck=0f;
                CheckAutomaticDismount(order);
                if(!order.LocalMoveActive)await UniTask.Delay(150);
            }
            BattleCheck(order.LocalMoveActive&&HorizontalDistanceSq(stalled,order.LocalMoveGoal)>=5f*5f,
                "The blocked carrier did not select a different local route.");
            BattleRecord("PASS: after a native clearance move times out, the automatic retry chooses a different waypoint.");
            var start=carrier.transform.position;
            until=Time.time+5f;
            while(Flat(carrier.transform.position-start).sqrMagnitude<4f&&Time.time<until)await UniTask.Delay(125);
            BattleCheck(Flat(carrier.transform.position-start).sqrMagnitude>=4f,
                "Native carrier accepted but did not physically begin the clearance move.");
            blocker.SetActive(false);
            Physics.SyncTransforms();
            BattleRecord("PASS: blocked ramp produces a short native order that physically moves the carrier.");

            var manual=(carrier.transform.position+Vector3.right*50f).ToGlobalPosition();
            carrier.UnitCommand.SetDestination(manual,true);
            BattleCheck(!order.LocalMoveActive&&!order.Holding&&!order.PostureOwned&&
                order.EarliestAuto>Time.time&&HorizontalDistanceSq(manual,carrier.GetDestination())<25f&&ManualMoveContinues(order),
                "Accepted native player waypoint did not cancel the clearance maneuver.");
            carrier.SetHoldPosition(true);
            carrier.StopImmediately();
            BattleCheck(!ManualMoveContinues(order) && order.EarliestAuto>Time.time,
                "Cleared native route still blocks automation or lost its minimum grace.");
            BattleRecord("PASS: accepted player movement cancels a borrowed clearance route and a native stop releases it.");

            var pos=carrier.transform.position;
            var aircraft=DroneContactChecks096.TestAircraft(enemy,pos+Vector3.up*100f+Vector3.forward*24f);
            UnitRegistry.persistentUnitLookup[aircraft.persistentID]=new PersistentUnit(aircraft,aircraft.persistentID);
            var baseline=ObserveBattle(order,false,default);
            BattleCheck(baseline.AirPressure==0f,"Unreported aircraft changed carrier decisions.");
            RecordGroundExchange(carrier,aircraft);
            BattleCheck(!ObserveBattle(order,false,default).Exchanging, "Firing at aircraft triggered a ground deployment.");
            RecordHostileHit(carrier,aircraft.persistentID);
            var air=ObserveBattle(order,false,default);
            BattleCheck(air.AirPressure>.9f && air.Incoming>0f,"Air attack was lost or overwrote incoming ground hit memory.");
            Vector3 foot=pos+Vector3.right*6f, approach=foot-Vector3.forward*3f;
            // Leave this test's ground risk intact in the observation, then isolate the air-cover predicate.
            air.HasFront=false;
            BattleCheck(!CombatRouteScore(carrier,order.Squad,air,approach,foot,out _),"Exposed exit accepted active air attack.");
            var canopy=GameObject.CreatePrimitive(PrimitiveType.Cube);
            canopy.layer=PhysicsLayers.Statics;
            canopy.transform.position=foot+Vector3.up*3f;
            canopy.transform.localScale=new Vector3(5f,.5f,5f);
            Physics.SyncTransforms();
            BattleCheck(CombatRouteScore(carrier,order.Squad,air,approach,foot,out var score)&&score>0f,
                "Multi-ray check failed to recognize genuine overhead cover.");
            canopy.transform.position=foot+Vector3.up*.95f+Vector3.forward*1.1f;
            canopy.transform.localScale=new Vector3(.10f,.12f,.15f);
            Physics.SyncTransforms();
            BattleCheck(!NearCover(foot,air.AirPoint.ToLocalPosition(),order.Squad,carrier),
                "A tiny obstruction was mistaken for broad cover.");
            aircraft.HQ.Value=own;
            BattleCheck(ObserveBattle(order,false,default).AirPressure==0f,"Aircraft that changed faction remained hostile.");
            BattleRecord("PASS: air attack gates exposed exits, broad overhead cover satisfies the rays, and friendly aircraft are ignored.");
            UnityEngine.Object.Destroy(canopy);
            UnityEngine.Object.Destroy(blocker);
            Spawner.i.ServerObjectManager.Destroy(aircraft.gameObject);

            F.Set(carrier,"slung",true);
            CheckAutomaticDismount(order);
            BattleCheck(!order.Unloading&&!order.LocalMoveActive&&!Unload(carrier,out bool slung).Contains("will dismount")&&!slung,
                "A slung carrier accepted an unload or moved itself.");
            F.Set(carrier,"slung",false);
            carrier.HQ.Value=enemy;
            BattleCheck(!ValidPassengers(order),"Passengers remained valid after their carrier changed faction.");
            carrier.HQ.Value=own;
            var alive=order.Squad.Members.Select(member=>member.Part.hitPoints).ToArray();
            foreach(var member in order.Squad.Members)member.Part.hitPoints=0f;
            BattleCheck(!ValidPassengers(order),"An empty squad still had an automatic transport assignment.");
            for(int i=0;i<alive.Length;i++)order.Squad.Members[i].Part.hitPoints=alive[i];
            BattleCheck(SquadNet.Protocol==76,"This release changed the wire protocol.");
            BattleRecord("PASS: sling, faction mismatch, and missing survivors block automatic movement; wire protocol remains 76.");

            SetAuto(carrier,true);
            order.NextExitCheck=0f;
            RecordHostileHit(carrier,threat.Vehicle.persistentID);
            // Give the automatic retry its original 18 seconds after the player
            // grace period. No extra ground hits are injected during this wait.
            until=Mathf.Max(Time.time,order.EarliestAuto)+18f;
            while(order.Squad.Mode!=SquadMode.Ground&&Time.time<until)await UniTask.Delay(125);
            BattleCheck(order.Squad.Mode==SquadMode.Ground,$"Exit retry failed: mode={order.Squad.Mode}, decision={order.LastDecision}, pending={order.PlayerMovePending}, grace={order.EarliestAuto-Time.time:F1}, speed={order.Speed:F1}.");
            BattleRecord("PASS: once the exit becomes usable, the carrier retries and completes a native dismount.");
        }

        // A live APC and an offset, immobile wreck-sized obstruction. Each
        // actual soldier must get through before the 40 s fallback can fire.
        private static async UniTask CheckFootDetour(FactionHQ own,float y,VehicleDefinition apc,int rifle)
        {
            var early=new MemberNavigation.State();
            var late=new MemberNavigation.State();
            BattleCheck(!RegroupRecovery.Due(early,38f,false,1f) &&
                !RegroupRecovery.Due(late,38f,false,40f) &&
                RegroupRecovery.Due(early,38f,false,41f) &&
                !RegroupRecovery.Due(late,38f,false,41f) &&
                !RegroupRecovery.Due(late,30f,false,79f) &&
                !RegroupRecovery.Due(late,30f,false,80f),
                "A walker inherited another timeout or lost its progress extension.");
            BattleRecord("PASS: independent recovery clocks and a fresh window after closing the gap.");
            var origin=new Vector3(-700f,y,-690f);
            var parked=GroundTransportChecks.Spawn(apc,origin+Vector3.up*1.25f,own);
            SetAuto(parked,false);
            var wreck=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wreck.layer=PhysicsLayers.Statics;
            wreck.transform.position=origin+new Vector3(-1.6f,.68f,10f);
            wreck.transform.localScale=new Vector3(6f,1.36f,3.2f);
            wreck.transform.rotation=Quaternion.Euler(0,22f,0);
            var walkers=IndirectChecks068.Spawn(rifle,origin+new Vector3(0,.07f,-15f),own);
            await UniTask.Delay(900);
            Physics.SyncTransforms();
            BattleCheck(!WalkSurface.Step(origin-Vector3.forward*6f,origin+Vector3.forward*6f,walkers.Vehicle,null,0f,out _),
                "Fixture failed to block the direct route through the APC.");
            // Reprisal logged stranded walkers 0.91 to 1.16 m under the
            // terrain. Prove that the repair cannot be used to climb a wreck.
            var tile=new GameObject("Foot support check");
            var data=new TerrainData { heightmapResolution=33, size=new Vector3(8,3,8) };
            try
            {
                tile.layer=PhysicsLayers.Statics;
                tile.transform.position=origin+new Vector3(10,8,2);
                tile.AddComponent<TerrainCollider>().terrainData=data;
                Physics.SyncTransforms();
                var top=tile.transform.position+new Vector3(4,0,4);
                var low=top-Vector3.up*1.16f;
                BattleCheck(WalkSurface.RecoverTerrainHeight(low,walkers.Vehicle,null,0f,out var floor) &&
                    (floor-top).sqrMagnitude<.0004f &&
                    WalkSurface.Step(floor,floor+Vector3.forward*.2f,walkers.Vehicle,null,0f,out _),
                    "A buried walker did not regain a valid first step.");
                BattleCheck(WalkSurface.RecoverTerrainHeight(top-Vector3.up*3.93f,walkers.Vehicle,null,0f,out var deep) &&
                    (deep-top).sqrMagnitude<.0004f, "Reprisal terrain height change still trapped a walker.");
                BattleCheck(WalkSurface.RecoverTerrainHeight(top+Vector3.up*.97f,walkers.Vehicle,null,0f,out var lowered) &&
                    (lowered-top).sqrMagnitude<.0004f, "A floating walker did not recover its actual support.");
                BattleCheck(!WalkSurface.RecoverTerrainHeight(wreck.transform.position-Vector3.up*.55f,walkers.Vehicle,null,0f,out _),
                    "Surface recovery accepted a wreck as terrain.");
                BattleRecord("PASS: recovered a 1.16 m terrain overlap at the original horizontal position, took the first step and rejected a wreck top.");
            }
            finally { UnityEngine.Object.Destroy(tile);UnityEngine.Object.Destroy(data); }
            // A broad static mesh, a lower deck and a small prop have the
            // same collision layer. Object names deliberately carry no hints.
            var sheet=new GameObject("Support test");
            var deck=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh=new Mesh();
            try
            {
                sheet.layer=deck.layer=PhysicsLayers.Statics;
                var top=origin+new Vector3(12,18,8);
                sheet.transform.position=top;
                mesh.vertices=new[]{new Vector3(-200,0,-200),new Vector3(-200,0,200),
                    new Vector3(200,0,200),new Vector3(200,0,-200)};
                mesh.triangles=new[]{0,1,2,0,2,3};
                mesh.RecalculateBounds();
                sheet.AddComponent<MeshCollider>().sharedMesh=mesh;
                deck.transform.position=top-Vector3.up*9f;
                deck.transform.localScale=new Vector3(4,.25f,4);
                Physics.SyncTransforms();
                foreach(float delta in new[]{-1.10f,-.58f,.92f,-3.93f})
                    BattleCheck(WalkSurface.RecoverTerrainHeight(top+Vector3.up*delta,walkers.Vehicle,null,0f,out var floor)&&
                        (floor-top).sqrMagnitude<.0004f&&WalkSurface.Step(floor,floor+Vector3.right*.14f,walkers.Vehicle,null,0f,out _),
                        "Mesh support did not recover an isolated height error "+delta);
                deck.transform.position=top-Vector3.up*1.65f;
                Physics.SyncTransforms();
                BattleCheck(!WalkSurface.RecoverTerrainHeight(top-Vector3.up*3f,walkers.Vehicle,null,0f,out _)&&
                    !WalkSurface.RecoverTerrainHeight(top-Vector3.up*.90f,walkers.Vehicle,null,0f,out _),
                    "Mesh support moved a walker across an intervening deck.");
                sheet.transform.localScale=Vector3.one*.02f;
                deck.SetActive(false);
                Physics.SyncTransforms();
                BattleCheck(!WalkSurface.RecoverTerrainHeight(top-Vector3.up*.9f,walkers.Vehicle,null,0f,out _),
                    "Mesh support accepted a small prop.");
                BattleRecord("PASS: terrain mesh recovery, first step, lower deck, prop and vertical continuity.");
            }
            finally
            {
                sheet.SetActive(false);
                UnityEngine.Object.Destroy(sheet);UnityEngine.Object.Destroy(deck);UnityEngine.Object.Destroy(mesh);
            }
            // A live vehicle can leave a newly spawned wreck across a foot.
            // Test real collision shapes from the game's installed MRAP prefab.
            var stock=Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="Truck2-MRAP");
            var truck=GroundTransportChecks.Spawn(stock,origin+new Vector3(30,1.3f,-17),own);
            SetAuto(truck,false);
            var asset=F.Get<object>(truck,"wreckage");
            var source=asset as GameObject ?? (asset as Component)?.gameObject;
            BattleCheck(source!=null,"Missing MRAP wreck prefab "+asset?.GetType().Name);
            var shell=UnityEngine.Object.Instantiate(source,origin+new Vector3(21,.26f,8),Quaternion.Euler(0,25,0));
            try
            {
                shell.SetActive(true);
                foreach(var rb in shell.GetComponentsInChildren<Rigidbody>())rb.isKinematic=true;
                Physics.SyncTransforms();
                int clear=0;
                foreach(var body in new[]{shell,parked.gameObject})
                {
                    bool found=false;
                    var middle=body.transform.position;
                    for(int j=0;j<20&&!found;j++)
                    {
                        Vector3 point=middle+body.transform.right*(2f-j*.105f);
                        point.y=origin.y;
                        if(WalkSurface.Free(point,walkers.Vehicle,null))continue;
                        var exit=new WalkerClearance();
                        var from=point;
                        for(int k=0;k<36;k++)
                        {
                            if(!exit.TryStep(from,walkers.Vehicle,null,0f,.10f,out var next))break;
                            BattleCheck(ParaFlight.Horizontal(next-from).magnitude<=.105f,"Hull separation exceeded one walking step.");
                            from=next;
                            if(WalkSurface.Free(from,walkers.Vehicle,null)&&WalkSurface.Free(from+Vector3.up*.35f,walkers.Vehicle,null))
                            {found=true;clear++;break;}
                        }
                        BattleCheck(found,"Could not separate the walker at "+point+" from "+body.name);
                    }
                    BattleCheck(found,"No valid hull overlap at "+body.name);
                }
                var outside=new WalkerClearance();
                BattleCheck(clear==2&&!outside.TryStep(origin+Vector3.right*8,walkers.Vehicle,null,0f,.10f,out _),
                    "A walker on free ground incorrectly used overlap recovery.");
                // Force the proxy into an existing contact without placing its
                // individual walkers inside. Their original coordinates must survive.
                var goal=(origin+Vector3.forward*28).ToGlobalPosition();
                BattleCheck(GroundMovement.SetDestination(walkers,goal,true),"Could not assign the overlap recovery order.");
                var before=walkers.MemberMotion[0].GlobalWorld;
                var proxy=walkers.Vehicle.rb.position;
                shell.transform.position=proxy+new Vector3(.94f,.18f,0f);
                Physics.SyncTransforms();
                BattleCheck(GroundMovement.RecoverRoot(walkers,.05f),"A new wreck trapped the shared squad position.");
                BattleCheck(walkers.HasDestination && walkers.ManualDestination && walkers.Destination==goal &&
                    (walkers.Members[0].Part.transform.position-before.ToLocalPosition()).sqrMagnitude<.001f &&
                    ParaFlight.Horizontal(walkers.Vehicle.rb.position-proxy).magnitude<=.115f,
                    "Unsticking the squad changed the order, exceeded the stride or displaced a walker.");
                BattleRecord("PASS: squad proxy stepped outside a new MRAP overlap without changing its manual goal or displacing the first walker.");
                BattleRecord("PASS: walkers left an overlapping native MRAP wreck and a live APC in steps of 10 cm or less. Open ground did not trigger recovery.");
            }
            finally
            {
                UnityEngine.Object.Destroy(shell);
                Spawner.i.ServerObjectManager.Destroy(truck.gameObject);
            }
            var trace=new MemberNavigation.Trail();
            var trailStart=origin+new Vector3(12,0,-12);
            trace.Record((trailStart+Vector3.forward*2f).ToGlobalPosition());
            trace.Record((trailStart+Vector3.forward*4f).ToGlobalPosition());
            var probe=new MemberNavigation.State();
            var desired=trailStart+Vector3.forward*12f;
            BattleCheck(trace.Next(walkers,probe,trailStart,desired) &&
                !trace.Next(walkers,probe,trailStart,desired),"Unable to rejoin a fresh trail or repeated an old point.");
            var stored=wreck.transform.position;
            wreck.transform.position=trailStart+new Vector3(0,.68f,3);
            Physics.SyncTransforms();
            BattleCheck(!trace.Next(walkers,new MemberNavigation.State(),trailStart,desired),"Stale trail crossed a new obstruction.");
            wreck.transform.position=stored;
            Physics.SyncTransforms();
            BattleRecord("PASS: walkers could rejoin an open path but rejected it when a wreck blocked it.");
            var finish=origin+Vector3.forward*30f;
            BattleCheck(GroundMovement.SetDestination(walkers,finish.ToGlobalPosition(),true),"Walk test order rejected.");
            float start=Time.time;
            int past=0;float logAt=0;
            while(Time.time-start<33f)
            {
                past=0;
                foreach(var m in walkers.Members)
                    if(m.Part!=null && m.Part.hitPoints>0f && m.Part.transform.position.z>origin.z+14f)past++;
                if(Time.time>=logAt && walkers.MemberMotion!=null)
                {
                    logAt=Time.time+3f;
                    BattleRecord($"Walk {Time.time-start:F1}s root={walkers.transform.position-origin:F1} "+
                        string.Join(" ",walkers.MemberMotion.Select(m=>m==null?"-":$"{m.GlobalWorld.ToLocalPosition()-origin:F1} {m.Motion} r{m.RouteIndex}/{m.Route?.Points.Count} f{m.RouteFailures} v{m.Speed:F1}")));
                }
                if(past==walkers.Members.Length)break;
                await UniTask.Delay(100);
            }
            if(past<walkers.Members.Length)
                foreach(var st in walkers.MemberMotion)
                {
                    if(st==null||st.World.z>origin.z+14f)continue;
                    int directions=0;
                    for(int i=0;i<8;i++)
                        if(WalkSurface.Step(st.World,st.World+Quaternion.Euler(0,45*i,0)*Vector3.forward*.25f,
                            walkers.Vehicle,null,0f,out _))directions++;
                    BattleRecord($"Stalled at {st.World-origin:F4}, free={WalkSurface.Free(st.World,walkers.Vehicle,null)}, directions={directions}, retry={st.RouteRetryAt-Time.time:F2}.");
                }
            BattleCheck(past==walkers.Members.Length,$"Obstacle route stalled: {past}/{walkers.Members.Length}, center={walkers.transform.position}, assigned={walkers.HasDestination}.");
            BattleRecord($"PASS: {past} walkers passed the live APC and offset wreck proxy in {Time.time-start:F1}s before timeout.");
            UnityEngine.Object.Destroy(wreck);
        }

        private static async UniTask CheckReactionWindow(FactionHQ own,FactionHQ enemy,float y)
        {
            // Fixed conditions allow timing comparisons even when the authored
            // missions produce different contact types from one run to the next.
            var stock=Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="Truck2-MRAP");
            var truck=GroundTransportChecks.Spawn(stock,new Vector3(775f,y+1.25f,-580f),own);
            var foe=GroundTransportChecks.Spawn(stock,new Vector3(775f,y+1.25f,795f),enemy);
            SetAuto(foe,false);
            await UniTask.Delay(900);
            var order=active[truck.persistentID.Id];
            order.EarliestAuto=Time.time;
            order.NextExitCheck=Time.time+4f;
            float start=Time.time;
            BattleCheck(TryExitRoute(truck,order.Squad,out _,out _,out _,true,null,default),"MRAP test requires a clear standing area.");
            var proximity=ObserveBattle(order,false,default);
            BattleCheck(!proximity.HasFront,"An unengaged contact was given the direct-exchange range.");
            order.EarliestAuto=Time.time+25f;
            order.RecoveryCooldown=false;
            RecordGroundExchange(truck,foe);
            BattleCheck(order.EarliestAuto>Time.time+24f,"A fresh report bypassed a manual pickup cooldown.");
            order.RecoveryCooldown=true;
            order.NextExitCheck=Time.time+4f;
            RecordGroundExchange(truck,foe);
            BattleCheck(order.EarliestAuto<=Time.time && !order.RecoveryCooldown && order.NextExitCheck<=Time.time,
                "Fresh ground fire left an automatic pickup cooldown active.");
            BattleRecord("PASS: direct ground fire interrupts automatic pickup delay only. Manual grace is retained.");
            while(!order.Unloading && Time.time-start<1f)await UniTask.Yield();
            float brake=Time.time-start;
            BattleCheck(order.Unloading && brake<=.6f,$"Loaded MRAP ignored exchange. decision={order.LastDecision} demand={order.Battle.Demand}.");
            while(order.Squad.Mode==SquadMode.Carried && Time.time-start<3f)await UniTask.Yield();
            float door=Time.time-start;
            BattleCheck(order.Squad.Mode==SquadMode.Deploying,"Stationary MRAP did not open.");
            while(order.Squad.Mode==SquadMode.Deploying && order.Squad.Deployment.Inside(order.Squad)==order.Squad.AliveCount &&
                Time.time-start<6f)await UniTask.Yield();
            float clear=Time.time-start;
            BattleCheck(clear<6f,"First passenger did not clear the MRAP.");
            BattleRecord($"PASS: stationary MRAP, injected 1375 m ground event, requested brake at {brake:F2}s, door at {door:F2}s, first out at {clear:F2}s.");
        }

        private static async UniTask CheckTightStreet(FactionHQ own,float y,VehicleDefinition def)
        {
            var center=new Vector3(-315f,y+1.35f,415f);
            var first=GroundTransportChecks.Spawn(def,center,own);
            var next=GroundTransportChecks.Spawn(def,center-Vector3.forward*24f,own);
            await UniTask.Delay(900);
            var a=active[first.persistentID.Id];
            var b=active[next.persistentID.Id];
            a.EarliestAuto=b.EarliestAuto=Time.time+35f;
            var walls=new GameObject[2];
            try
            {
                for(int i=0;i<2;i++)
                {
                    var wall=walls[i]=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wall.layer=PhysicsLayers.Statics;
                    wall.transform.position=center-Vector3.forward*12f+Vector3.right*(i==0?-4.6f:4.6f);
                    wall.transform.localScale=new Vector3(1f,5f,18f);
                }
                Physics.SyncTransforms();
                BattleCheck(TryExitRoute(first,a.Squad,out var gate,out _,out var rally,true,null,default),
                    "A connected 8.2 m street failed the compact assembly check.");
                a.ReservedExit=true;
                a.Rally=rally.ToGlobalPosition();
                BattleCheck(!ExitIsClear(next,gate-Vector3.forward*16f,rally+Vector3.right),
                    "The second truck reserved a lane in the first squad's assembly area.");
                float pace=float.PositiveInfinity;
                ConsiderTraffic(next,first,Vector3.forward,true,ref pace);
                BattleCheck(pace<8f,"An occupied rear lane did not slow following traffic.");
                // Model the native drive adding fresh throttle every fixed step.
                var oldSpeed=next.rb.velocity;
                next.rb.velocity=Vector3.forward*13f;
                SetConvoySpeed(next,null);
                float before=next.rb.velocity.z;
                for(int sample=0;sample<12;sample++)
                {
                    next.rb.velocity+=Vector3.forward*.18f;
                    BattleCheck(ApplyConvoyPace(next),"Follower lost convoy control.");
                }
                BattleCheck(next.rb.velocity.z<before-.25f,"A driver accelerating into the queue overcame convoy braking.");
                next.rb.velocity=oldSpeed;
                BattleRecord("PASS: following transport slowed against repeated native throttle at a reserved lane.");
                var across=float.PositiveInfinity;
                var clear=float.PositiveInfinity;
                var above=float.PositiveInfinity;
                LimitForRampSegment(next,Vector3.forward,new Vector3(6,0,15),new Vector3(-1,0,8),ref across);
                LimitForRampSegment(next,Vector3.forward,new Vector3(6,0,15),new Vector3(6,0,8),ref clear);
                LimitForRampSegment(next,Vector3.forward,new Vector3(6,9,15),new Vector3(-1,9,8),ref above);
                BattleCheck(across<4f && float.IsPositiveInfinity(clear) && float.IsPositiveInfinity(above),
                    $"Ramp corridor error across={across}, side={clear}, above={above}.");
                BattleCheck(SameRoadHeight(new Vector3(0,.1f,1f).normalized,6f,60f) &&
                    !SameRoadHeight(Vector3.forward,6f,60f),"Slope and bridge separation test failed.");
                BattleRecord("PASS: a crossing ramp slowed an approaching vehicle. The adjacent lane and overhead ramp stayed open. A queue on a 10% grade was visible.");
                a.ReservedExit=false;
                foreach(var wall in walls)wall.transform.position=center-Vector3.forward*12f+
                    Vector3.right*(wall.transform.position.x<center.x?-2.3f:2.3f);
                Physics.SyncTransforms();
                BattleCheck(!TryExitRoute(first,a.Squad,out _,out _,out _,true,null,default),
                    "An alley without room for a squad was accepted.");
                BattleRecord("PASS: urban pocket works between walls, a narrower alley is rejected and trailing traffic respects the ramp lane.");
            }
            finally
            {
                foreach(var wall in walls)if(wall!=null)UnityEngine.Object.Destroy(wall);
                a.ReservedExit=false;
            }
        }

        private static async UniTask CheckIncomingMissile(FactionHQ own, FactionHQ enemy, float y, VehicleDefinition def)
        {
            var carrier = GroundTransportChecks.Spawn(def,new Vector3(-525,y+1.35f,360),own);
            var shooter = GroundTransportChecks.Spawn(def,new Vector3(-525,y+1.35f,615),enemy);
            SetAuto(shooter,false);
            // Keep the new carrier aboard during spawn settling. Otherwise a
            // proximity response can already own this transfer before the event.
            SetAuto(carrier,false);
            await UniTask.Delay(900);
            var order = active[carrier.persistentID.Id];
            BattleCheck(SetAuto(carrier,true) && !order.Unloading && order.Squad.Mode==SquadMode.Carried,
                "The response check needs a loaded carrier at rest before the event.");
            BattleRecord($"Response precondition: exit={TryExitRoute(carrier,order.Squad,out _,out _,out _,true,null,default)}, speed={order.Speed:F2}, position={carrier.transform.position}.");
            order.EarliestAuto = order.NextExitCheck = Time.time + 60f;
            var at = shooter.transform.position + Vector3.up * 50f;
            var aim = Quaternion.LookRotation(carrier.transform.position - at);
            var missile = Spawner.i.SpawnMissile(LightGuidedLauncher.Projectile,at,aim,Vector3.zero,carrier,shooter);
            BattleCheck(missile != null && HasIncomingMissile(order),"The native missile spawn did not register its target.");
            float until = Time.time + .6f;
            while (!order.MissileRelease && Time.time < until) await UniTask.Yield();
            // A carrier already below the stopping threshold can open its
            // hatch on the same tick. The stop may already have handed off.
            BattleCheck(order.MissileRelease && (order.Holding || order.Squad.Mode == SquadMode.Deploying),
                $"Missile response did not start on the transport tick. Mode={order.Squad.Mode}, holding={order.Holding}, next={order.NextExitCheck-Time.time:F2}, incoming={HasIncomingMissile(order)}, decision={order.LastDecision}, auto={order.AutoDismount}, unloading={order.Unloading}.");
            missile.SetTarget(null);
            BattleCheck(!HasIncomingMissile(order),"A missile with a cleared target remained incoming.");
            Spawner.i.ServerObjectManager.Destroy(missile.gameObject);
            until = Time.time + 18f;
            while (order.Squad.Mode != SquadMode.Ground && Time.time < until) await UniTask.Delay(125);
            BattleCheck(order.Squad.Mode == SquadMode.Ground,"The missile-triggered unload did not complete.");
            BattleRecord("PASS: actual hostile missile targeting bypasses the deployment delay, requests a stop within .6 seconds and completes the safe unload.");
        }

        // Only active inside a fixture. Actual ground exchange, brake request,
        // door sequence and first living passenger clear are separate events.
        private sealed class TransferTiming
        {
            internal uint Id;
            internal string Model, Trigger, End, Reason;
            internal float Event=-1f, Brake=-1f, Door=-1f, Clear=-1f, StartSpeed, Range=-1f;
            internal string Contact, Initial;
            internal float Evaluated=-1f;
        }
        private static Dictionary<Transfer,TransferTiming> measurements;
        private static int blockedMembers,blockedRoutes,recoveries,boardTimeouts;
        internal static void RecordPathEvent(string kind)
        {
            if(measurements==null)return;
            if(kind=="member_blocked")blockedMembers++;
            else if(kind=="route_blocked")blockedRoutes++;
            else if(kind=="regroup_timeout_recovered")recoveries++;
            else if(kind=="board_timeout")boardTimeouts++;
        }
        private static float clockStart;
        private static void Measure(Transfer transfer,string phase)
        {
            if (measurements==null || transfer.Vehicle==null) return;
            if (!measurements.TryGetValue(transfer,out var m))
            {
                m=new TransferTiming{Id=transfer.Vehicle.persistentID.Id,Model=transfer.Vehicle.definition.jsonKey};
                measurements[transfer]=m;
            }
            float now=Time.time-clockStart;
            switch(phase)
            {
                case "brake":
                    if(m.Brake<0f && m.Door<0f){m.Brake=now;m.StartSpeed=transfer.Vehicle.rb==null?0f:Flat(transfer.Vehicle.rb.velocity).magnitude;}
                    break;
                case "door":
                    m.Door=now;
                    m.Reason=transfer.MissileRelease?"missile":transfer.HitUntil>Time.time?"hit":transfer.Assault?"objective":"contact";
                    break;
                case "clear": if(m.Clear<0f)m.Clear=now; break;
                default:
                    if(m.Event<0f && m.Door<0f){m.Event=now;m.Trigger=phase;}
                    break;
            }
        }

        internal static async UniTask ObserveReprisal(Mission mission)
        {
            var name=Path.GetFileNameWithoutExtension(Environment.GetEnvironmentVariable("NOINF_MAP_FIXTURE_JSON"));
            File.WriteAllText(BattleReport,name+" mission, native offline host. No fixture units added.\n");
            blockedMembers=blockedRoutes=recoveries=boardTimeouts=0;
            measurements=new Dictionary<Transfer,TransferTiming>();
            clockStart=Time.time;
            int moving=0,behind=0,overlap=0;
            float nextSample=0f;
            BattleCheck(ReferenceEquals(mission,MissionManager.CurrentMission),"The requested Reprisal mission is not the active mission.");
            TimeScaleManager.Scale = 6f;
            var observed = new HashSet<uint>();
            var traffic=new ConvoySamples();
            var squads = new Dictionary<uint,Squad>();
            var modes = new Dictionary<uint,SquadMode>();
            var decisions = new Dictionary<DismountDecision,HashSet<uint>>();
            var landed = new HashSet<uint>();
            var lastBoard = new Dictionary<uint,float>();
            var starts = new Dictionary<uint,float>();
            int exits=0, completed=0, boarded=0, rapid=0;
            float started = Time.time;
            // A busy mission can run below the requested time scale.
            // Retain the same observation window in simulated seconds.
            float until = Time.realtimeSinceStartup + 675f;
            while (Time.realtimeSinceStartup < until && Time.time-started < 510f)
            {
                foreach (var pair in active)
                {
                    if (pair.Value.Vehicle == null || pair.Value.Squad == null) continue;
                    if(observed.Add(pair.Key))traffic.Carriers.Add(pair.Value.Vehicle);
                    squads[pair.Key]=pair.Value.Squad;
                    var decision=pair.Value.LastDecision;
                    if (!decisions.TryGetValue(decision,out var seen)) decisions[decision]=seen=new HashSet<uint>();
                    seen.Add(pair.Key);
                }
                if(Time.time>=nextSample)
                {
                    nextSample=Time.time+1f;
                    traffic.Sample(squads,Time.time-started);
                    foreach(var pair in escorts)
                    {
                        var v=pair.Key;var foot=pair.Value.Squad;
                        if(v==null || v.disabled || v.rb==null || foot==null || foot.Mode!=SquadMode.Ground ||
                           !foot.HasDestination || foot.GroundPickupCarrier!=null || foot.WalkingSpeed<.3f)continue;
                        var direction=Flat(foot.Destination.ToLocalPosition()-foot.transform.position).normalized;
                        var offset=Flat(foot.transform.position-v.transform.position);
                        if(offset.sqrMagnitude>100f*100f || Vector3.Dot(direction,Flat(v.rb.velocity))<.5f)continue;
                        moving++;
                        if(Vector3.Dot(offset,direction)>0f)behind++;
                        if(offset.sqrMagnitude<25f)overlap++;
                    }
                }
                // Follow the squad after its transfer leaves active. An escort registration
                // alone says nothing about whether anyone actually made it outside.
                foreach(var pair in squads)
                {
                    var team=pair.Value;
                    if(team==null || team.Vehicle==null || team.Vehicle.disabled || team.AliveCount==0) continue;
                    var id=pair.Key;
                    bool previous=modes.TryGetValue(id,out var mode);
                    if(previous && mode==team.Mode) continue;
                    modes[id]=team.Mode;
                    if(team.Mode==SquadMode.Deploying)
                    {
                        exits++;
                        starts[id]=Time.time;
                        if(lastBoard.TryGetValue(id,out var t) && Time.time-t<10f)rapid++;
                    }
                    if(team.Mode==SquadMode.Ground && starts.Remove(id)){completed++;landed.Add(id);}
                    if(team.Mode==SquadMode.Carried && previous && mode==SquadMode.Boarding){boarded++;lastBoard[id]=Time.time;}
                    if(previous || team.Mode!=SquadMode.Carried)
                        BattleRecord($"{Time.time-started:F1}s #{id} {mode} -> {team.Mode}, alive={team.AliveCount}");
                }
                await UniTask.Delay(200);
            }
            foreach(var pair in measurements)
            {
                var t=pair.Value;
                t.End=pair.Key.Vehicle==null||pair.Key.Vehicle.disabled?"lost":pair.Key.LastDecision.ToString();
                BattleRecord(FormattableString.Invariant($"TIMING {t.Id} {t.Model} {t.Trigger??"-"} {t.Event:F2} {t.Brake:F2} {t.Door:F2} {t.Clear:F2} {t.StartSpeed:F2} {t.Reason??"-"} {t.End} {t.Range:F0} {t.Contact??"-"} {t.Initial??"-"} {t.Evaluated:F2}"));
            }
            traffic.Close();
            BattleRecord($"Routing events: {blockedMembers} member blocks, {blockedRoutes} blocked routes, {recoveries} regroup timeouts, {boardTimeouts} boarding timeouts.");
            measurements=null;
            BattleRecord($"Advancing pairs sampled each second: {moving}, infantry ahead: {behind}, centers under 5 m apart: {overlap}.");
            BattleRecord($"Observed {observed.Count} carriers; {exits} starts, {completed} completed ({landed.Count} distinct), {boarded} reboards, {rapid} repeat starts within 10s after {Time.time-started:F1} simulation seconds.");
            foreach(var pair in decisions) BattleRecord($"{pair.Key}: {pair.Value.Count} carriers");
            BattleCheck(Time.time-started>=510f,name+" stopped short of the full 510 second observation.");
            BattleCheck(observed.Count>=10,name+" did not exercise the native transport roster.");
            BattleCheck(landed.Count>=3,"Fewer than three distinct passenger squads reached the ground.");
            BattleRecord("PASS: authored "+name+" convoy with confirmed ground arrivals.");
        }
    }
}
