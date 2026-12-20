using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SavedMission;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class GroundTransportChecks
    {
        private static void Check(bool state, string description)
        {
            if (!state) throw new InvalidOperationException(description);
        }

        private static async UniTask WaitFor(Func<bool> done, Func<string> failed, float limit)
        {
            float until = Time.realtimeSinceStartup + limit;
            while (!done() && Time.realtimeSinceStartup < until) await UniTask.Yield();
            if (!done()) throw new InvalidOperationException(failed());
        }

        // A single, test-only contact sheet from the real hulls. Capture the
        // live walking surface before the next stage closes the hatch.
        private static void Photograph(GroundVehicle carrier, Texture2D sheet, int index, string report)
        {
            if(sheet == null) return;
            var go=new GameObject("Rear access inspection");
            var camera=go.AddComponent<Camera>();
            camera.enabled=false;
            camera.fieldOfView=48f;
            camera.nearClipPlane=.07f;
            camera.farClipPlane=65f;
            var point=carrier.GetComponent<GroundTransportHatch>().Lip;
            var target=point+carrier.transform.forward*.94f+Vector3.up*.89f;
            go.transform.position=target+carrier.transform.TransformDirection(new Vector3(2.45f,1.56f,-3.6f));
            go.transform.LookAt(target);
            var render=RenderTexture.GetTemporary(640,420,24);
            var previous=RenderTexture.active;
            try
            {
                camera.targetTexture=render;
                camera.Render();
                RenderTexture.active=render;
                sheet.ReadPixels(new Rect(0,0,640,420),index%4*640,sheet.height-(1+index/4)*420,false);
                File.AppendAllText(report,$"Rear access inspection {index+1} {carrier.definition.jsonKey}\n");
            }
            finally
            {
                camera.targetTexture=null;
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(render);
                UnityEngine.Object.Destroy(go);
            }
        }

        private static void RoundTrip(Squad squad, Action<SquadState> check)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            using var reader = new BinaryReader(stream);
            SquadNet.WriteState(writer, SquadState.Capture(squad));
            stream.Position = 0;
            check(SquadNet.ReadState(reader));
            Check(stream.Position == stream.Length, "Transport codec did not consume the whole packet.");
        }

        internal static GroundVehicle Spawn(VehicleDefinition definition, Vector3 position, FactionHQ hq)
        {
            var vehicle = Spawner.i.SpawnVehicle(definition.unitPrefab, position.ToGlobalPosition(), Quaternion.identity,
                Vector3.zero, hq, definition.unitName + " transport fixture", 1f, true, null);
            vehicle.HQ.Value = hq;
            vehicle.SetHoldPosition(true);
            UnitRegistry.persistentUnitLookup[vehicle.persistentID] = new PersistentUnit(vehicle, vehicle.persistentID);
            return vehicle;
        }

        internal static async UniTask Run(Player player, FactionHQ own, FactionHQ other, float y)
        {
            string report = Path.Combine(BepInEx.Paths.GameRootPath, "ground-transport-fixture.txt");
            File.WriteAllText(report, "Ground transport lifecycle in an isolated native mission host.\n");
            var definitions = Encyclopedia.i.vehicles.Where(d => GroundTransport.Capacity(d) > 0).ToArray();
            foreach (var key in new[]{"6x6_1_APC","AFV8_APC","Linebreaker_APC","6x6_1_IFV","AFV8_IFV","Linebreaker_IFV","Truck2-MRAP"})
                Check(definitions.Any(d => d.jsonKey == key), "Missing transport " + key);
            var carriers = definitions.Select((d,i) => Spawn(d, new Vector3(i*35f,y+1.15f,0f), own)).ToArray();
            float startY = carriers[0].transform.position.y;
            await UniTask.Delay(900);
            foreach (var carrier in carriers)
            {
                var shell=carrier.GetComponent<MeshCollider>();
                var hatch=GroundTransportHatch.Placement(carrier,shell);
                Check(hatch.Sampled&&hatch.Height>.65f&&hatch.Width>1f,$"{carrier.unitName} could not sample its native rear armor: readable={shell.sharedMesh.isReadable}, enabled={shell.enabled}, sample={hatch.Sampled}, size={hatch.Width:F2}/{hatch.Height:F2}.");
                File.AppendAllText(report,$"{carrier.definition.jsonKey} hatch sill={hatch.Sill:F2} size={hatch.Width:F2}/{hatch.Height:F2} tilt={hatch.Tilt:F1} degrees.\n");
            }
            var embarked = carriers.Select(GroundTransport.Passenger).ToArray();
            for (int i = 0; i < carriers.Length; i++)
            {
                var carrier = carriers[i];
                var team = embarked[i];
                int seats = GroundTransport.Capacity(carrier.definition);
                Check(team != null && team.Mode == SquadMode.Carried && team.AliveCount == seats &&
                    team.Spec.Key == (seats == 9 ? GroundTransportEditor.MechanizedSquad : GroundTransportEditor.MechanizedTeam),
                    carrier.unitName + " spawned without the correct embarked squad.");
            }
            Check(embarked.Distinct().Count() == carriers.Length, "Carriers shared a passenger squad.");
            File.AppendAllText(report, "PASS: stock APC/IFV and MRAP variants receive one capacity-matched native mechanized squad.\n");
            var apc = carriers.First(v => v.definition.jsonKey == "6x6_1_APC");
            if (Environment.GetCommandLineArgs().Contains("--infantry-mechanized-stage-only"))
            {
                var start=apc.transform.position+Vector3.forward*230f;
                apc.rb.position=start;
                apc.transform.position=start;
                await UniTask.Delay(300);
                await CheckObjectiveEscort(apc,GroundTransport.Passenger(apc),own,y,report);
                return;
            }
            var ifv = carriers.First(v => v.definition.jsonKey == "6x6_1_IFV");
            int standard = Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            var location = apc.transform.position - apc.transform.forward * 20f;
            location.y = y+.05f;
            var squad = IndirectChecks068.Spawn(standard, location, own);
            var identity = squad.Vehicle.persistentID;
            uint id = identity.Id;

            var tooLarge = MapOrderReceipt.Apply(player, MapOrderReceipt.BoardTransport(1, ifv.persistentID.Id, new[] { id }));
            Check(tooLarge.Accepted == 0 && tooLarge.Text.Contains("6 soldiers"), "IFV accepted an eight-person squad.");
            var enemy = Spawn(definitions[0], location+Vector3.right*100f, other);
            var foreign = MapOrderReceipt.Apply(player, MapOrderReceipt.BoardTransport(2, enemy.persistentID.Id, new[] { id }));
            Check(foreign.Accepted == 0, "A foreign transport was accepted.");
            Spawner.i.ServerObjectManager.Destroy(enemy.gameObject);

            var full = MapOrderReceipt.Apply(player, MapOrderReceipt.BoardTransport(3, apc.persistentID.Id, new[] { id }));
            Check(full.Accepted == 0, "A loaded APC accepted another squad.");
            Spawner.i.ServerObjectManager.Destroy(GroundTransport.Passenger(apc).gameObject);
            await UniTask.Delay(500);

            var order = MapOrderReceipt.Apply(player, MapOrderReceipt.BoardTransport(3, apc.persistentID.Id, new[] { id }));
            Check(order.Accepted == 1, "APC rejected an eligible squad. " + order.Text + " ground " + y + " start height " + startY);
            await WaitFor(() => squad.Mode == SquadMode.Boarding,
                () => $"Squad never began boarding. {squad.Mode}, {squad.transform.position}, goal {squad.Destination}, hold {squad.EditorHold}", 22f);
            RoundTrip(squad, state => Check(state.Boarding.GroundCarrier && state.Carrier == apc.persistentID.Id,
                "Boarding carrier type or identity was lost in the codec."));
            await WaitFor(() => squad.Mode == SquadMode.Carried,
                () => $"Squad failed to board. {squad.Mode} at {squad.transform.position}.", 34f);
            Check(squad.Vehicle.persistentID == identity && squad.AliveCount == 8 && GroundTransport.Passenger(apc) == squad &&
                squad.Members.All(m => !m.Hitbox.enabled && !m.Weapon.enabled) && squad.Vehicle.CaptureStrength == 0,
                "Passengers lost identity or remained exposed, armed, or able to capture while aboard.");
            var move = apc.transform.position + Vector3.right * 2f;
            apc.rb.position = move;
            apc.transform.position = move;
            await UniTask.Delay(200);
            Check((squad.transform.position-apc.transform.position).sqrMagnitude < .04f, "Squad did not follow its moving carrier.");
            var off = MapOrderReceipt.Apply(player, MapOrderReceipt.Ground(4,MapOrderReceipt.AutoDismountOff,new[] { apc.persistentID.Id }));
            Check(off.Accepted == 1 && !squad.GroundAutoDismount,"Manual-only order was not applied.");
            RoundTrip(squad, state => Check(!state.GroundAutoDismount && state.Mode==SquadMode.Carried && state.Carrier==apc.persistentID.Id,
                "Transport settings or carried identity were lost in the codec."));
            var release = MapOrderReceipt.Apply(player, MapOrderReceipt.Ground(5,MapOrderReceipt.DismountTransport,new[] { apc.persistentID.Id }));
            Check(release.Accepted == 1, "Dismount order was rejected. " + release.Text);
            await WaitFor(() => squad.Mode == SquadMode.Deploying,
                () => $"No dismount began. {squad.Mode}", 7f);
            await WaitFor(()=>apc.GetComponent<GroundTransportHatch>().Fraction>=.999f,()=>"Hatch did not open.",3f);
            var sheet=SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null ? null :
                new Texture2D(640*4,420*((carriers.Length+3)/4),TextureFormat.RGB24,false);
            Photograph(apc,sheet,Array.IndexOf(carriers,apc),report);
            var error=Vector3.Distance(apc.GetComponent<GroundTransportHatch>().Lip,squad.transform.TransformPoint(squad.Deployment.Exit));
            Check(error<.18f,$"Ramp lip missed the actual step by {error:F3}m");
            File.AppendAllText(report,$"PASS: visible ramp lip to walking step error={error:F3}m.\n");
            RoundTrip(squad, state => Check(state.Deployment.GroundCarrier && state.Deployment.Ready,
                "Ground dismount geometry was lost in the codec."));
            await WaitFor(() => squad.Mode == SquadMode.Ground,
                () => $"Dismount never finished. {squad.Mode}", 14f);
            Check(squad.AliveCount == 8 && squad.Vehicle.persistentID == identity &&
                Vector3.Dot(squad.transform.position-apc.transform.position,apc.transform.forward) <-4f &&
                squad.Members.All(m=>m.Hitbox.enabled), "Dismount lost survivors or placed them inside the vehicle.");
            File.AppendAllText(report, "PASS: authenticated boarding and dismount, occupancy, capacity/faction rejects, passenger concealment, carrier movement, shared animated exit and exact codec.\n");

            await UniTask.Delay(250);
            squad.Members[0].Part.hitPoints=0f;
            F.Set((Gun)squad.Members[1].Weapon,"bulletsLoaded",7);
            squad.RefreshCasualties();
            var reboard=MapOrderReceipt.Apply(player,MapOrderReceipt.BoardTransport(6,apc.persistentID.Id,new[] { id }));
            Check(reboard.Accepted==1,"Reboard was rejected. "+reboard.Text);
            await WaitFor(() => squad.Mode==SquadMode.Carried,()=> "Casualty squad could not reboard.",34f);
            Check(squad.Vehicle.persistentID==identity && squad.AliveCount==7 && F.Get<int>(squad.Members[1].Weapon,"bulletsLoaded")==7,
                "Reboarding reset casualties or ammunition.");
            foreach(var carrier in carriers.Where(v=>v!=apc))
            {
                Check(GroundTransport.Passenger(carrier)!=null,"Default passenger squad was lost.");
                string response=GroundTransport.Unload(carrier,out bool started);
                Check(started,carrier.unitName+" exit unavailable. "+response);
            }
            var pendingHatches=carriers.Where(v=>v!=apc).ToList();
            var untilOpen=Time.time+6f;
            while(pendingHatches.Count>0 && Time.time<untilOpen)
            {
                for(int i=pendingHatches.Count-1;i>=0;i--)
                {
                    var v=pendingHatches[i];
                    var hatch=v.GetComponent<GroundTransportHatch>();
                    var team=GroundTransport.Passenger(v);
                    if(team?.Deployment==null || hatch==null || hatch.Fraction<.999f)continue;
                    float gap=Vector3.Distance(hatch.Lip,team.transform.TransformPoint(team.Deployment.Exit));
                    Check(gap<.18f,$"{v.definition.jsonKey} ramp lip missed the actual step by {gap:F3}m");
                    File.AppendAllText(report,$"PASS: {v.definition.jsonKey} lip to step error={gap:F3}m.\n");
                    Photograph(v,sheet,Array.IndexOf(carriers,v),report);
                    pendingHatches.RemoveAt(i);
                }
                await UniTask.Yield();
            }
            if(sheet!=null)
            {
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"ground-hatches.png"),sheet.EncodeToPNG());
                UnityEngine.Object.Destroy(sheet);
            }
            Check(pendingHatches.Count==0,"A second hull failed to open the boarding ramp.");
            await WaitFor(()=>carriers.Where(v=>v!=apc).All(v=>GroundTransport.Passenger(v)==null),()=>
                "One or more additional hulls did not dismount: "+string.Join(", ",carriers.Where(v=>v!=apc&&GroundTransport.Passenger(v)!=null).Select(v=>v.unitName)),15f);
            File.AppendAllText(report,"PASS: casualties and ammo survive reboarding; rear exits run on all six native APC/IFV variants.\n");
            await CheckRecoveryLoss(apc.definition as VehicleDefinition,own,y,report);
            await CheckMissionManifests(own,other,y,report);
        }
        private static async UniTask CheckRecoveryLoss(VehicleDefinition definition,FactionHQ own,float y,string report)
        {
            for(int i=0;i<2;i++)
            {
                var vehicle=Spawn(definition,new Vector3(-120f-70f*i,y+1.25f,65f),own);
                await UniTask.Delay(900);
                var foot=GroundTransport.Passenger(vehicle);
                Check(foot!=null,"Missing recovery fixture squad");
                GroundTransport.Unload(vehicle,out var ok);
                Check(ok,"Recovery fixture could not open the ramp");
                await WaitFor(()=>foot.Mode==SquadMode.Ground,()=>"Recovery fixture did not dismount",17f);
                await UniTask.Delay(400);
                int initial=foot.AliveCount;
                var status=GroundTransport.Board(vehicle,foot,out var accepted);
                Check(accepted,"Failed to start pickup before carrier loss. "+status);
                if(i==1)
                {
                    await WaitFor(()=>foot.Mode==SquadMode.Boarding && foot.Boarding.Phases.Any(p=>p==4),
                        ()=>"Missing the partial entry state",12f);
                    initial-=foot.Boarding.Phases.Count(p=>p==4);
                    Check(initial>0,"All passengers had entered before carrier loss.");
                }
                Spawner.i.ServerObjectManager.Destroy(vehicle.gameObject);
                await UniTask.Delay(600);
                Check(foot.Mode==SquadMode.Ground && foot.CarrierId==0 && foot.AliveCount==initial &&
                    foot.GroundPickupCarrier==null && foot.Boarding==null && !foot.ManualDestination,
                    $"Lost carrier left pickup state or changed survivors. Phase={i}, mode={foot.Mode}, alive={foot.AliveCount}/{initial}, manual={foot.ManualDestination}.");
            }
            File.AppendAllText(report,"PASS: carrier loss during approach and partial entry releases the surviving foot squad.\n");
        }

        private static async UniTask CheckMissionManifests(FactionHQ own,FactionHQ other,float y,string report)
        {
            var mission=MissionManager.CurrentMission;
            SavedVehicle Make(string key,string name,float x)
            {
                return new SavedVehicle(name)
                {
                    type=key,faction=own.faction.factionName,holdPosition=true,skill=1f,
                    rotation=Quaternion.identity,globalPosition=new Vector3(x,y+1.4f,210f).ToGlobalPosition()
                };
            }
            var apc=Make("6x6_1_APC","Check 8-man APC",220f);
            var ifv=Make("AFV8_IFV","Check 6-man IFV",250f);
            var empty=Make("AFV8_APC","Check empty APC",280f);
            mission.vehicles.AddRange(new[]{apc,ifv,empty});
            try
            {
                Check(GroundTransportEditor.SetStartingSquad(apc,"STANDARD_SQUAD")&&
                    !GroundTransportEditor.SetStartingSquad(ifv,"STANDARD_SQUAD")&&
                    GroundTransportEditor.SetStartingSquad(ifv,"RIFLE_SQUAD")&&
                    GroundTransportEditor.SetStartingSquad(empty,"NONE"),"Editor loadout capacity validation failed.");
                string json=NewtonsoftHelper.ToJson(mission,false);
                var key=new MissionKey("Ground transport editor round trip",MissionGroup.User);
                var args=new object[]{key,json,null,null};
                Check((bool)AccessTools.Method(typeof(MissionSaveLoad),"TryReadJson").Invoke(null,args),
                    "The native parser refused a mission with troop transport data.");
                var loaded=(Mission)args[2];
                SavedVehicle Get(SavedVehicle original)=>loaded.vehicles.Single(v=>v.UniqueName==original.UniqueName);
                Check(GroundTransportEditor.StartingSquad(Get(apc))=="STANDARD_SQUAD"&&
                    GroundTransportEditor.StartingSquad(Get(ifv))=="RIFLE_SQUAD"&&GroundTransportEditor.StartingSquad(Get(empty))=="NONE" ,
                    "The native save/load path lost or assigned an editor manifest.");
                GroundVehicle SpawnAuthored(SavedVehicle original)
                {
                    var data=new object[]{Get(original),null};
                    Check((bool)AccessTools.Method(typeof(Spawner),"TrySpawnVehicle").Invoke(Spawner.i,data),"Native saved carrier did not spawn.");
                    var unit=(GroundVehicle)data[1];
                    Check(unit.HQ.Value==own,"Authored carrier spawned for the wrong faction.");
                    UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
                    return unit;
                }
                var loadedApc=SpawnAuthored(apc);
                var loadedIfv=SpawnAuthored(ifv);
                var emptyApc=SpawnAuthored(empty);
                await WaitFor(()=>GroundTransport.Passenger(loadedApc)?.AliveCount==8&&GroundTransport.Passenger(loadedIfv)?.AliveCount==6,
                    ()=>"Native authored carrier did not start with the correct squad aboard.",4f);
                Check(GroundTransport.Passenger(emptyApc)==null,"An explicitly empty carrier spawned passengers.");
                var apcSquad=GroundTransport.Passenger(loadedApc);
                var ifvSquad=GroundTransport.Passenger(loadedIfv);
                await UniTask.Delay(3300);
                Check(apcSquad.Mode==SquadMode.Carried&&ifvSquad.Mode==SquadMode.Carried,"Parked carriers dismounted without an order or enemy.");
                var transit=loadedApc.transform.position.ToGlobalPosition()+Vector3.forward*45f;
                loadedApc.UnitCommand.SetDestination(transit,false);
                var air=DroneContactChecks096.TestAircraft(other,new Vector3(300,y+120,320));
                UnitRegistry.persistentUnitLookup[air.persistentID]=new PersistentUnit(air,air.persistentID);
                loadedIfv.GetAllParts().First(p=>p!=null&&p.hitPoints>0).TakeDamage(0f,0f,0f,0f,5f,air.persistentID);
                await UniTask.Delay(1700);
                Check(apcSquad.Mode==SquadMode.Carried&&ifvSquad.Mode==SquadMode.Carried,
                    "An ordinary transit waypoint or damage from an aircraft triggered dismount.");
                File.AppendAllText(report,"PASS: transit waypoints and damage from an aircraft leave the squad aboard.\n");
                var attacker=Spawn(Encyclopedia.i.vehicles.First(d=>d.jsonKey=="AFV8_IFV"),new Vector3(300,y+1.4f,210),other);
                loadedIfv.GetAllParts().First(p=>p!=null&&p.hitPoints>0).TakeDamage(0f,0f,0f,0f,5f,attacker.persistentID);
                await WaitFor(()=>ifvSquad.Mode==SquadMode.Deploying||ifvSquad.Mode==SquadMode.Ground,
                    ()=>"Actual native vehicle damage did not trigger a defensive dismount.",8f);
                File.AppendAllText(report,"PASS: native JSON round trip and spawn preserve explicit empty and legacy loads. Actual hostile ground-vehicle damage triggers defensive dismount.\n");
                // Isolate the next objective from the previous test's nearby
                // exchange. The loaded APC may already be braking for that hit.
                Spawner.i.ServerObjectManager.Destroy(attacker.gameObject);
                Spawner.i.ServerObjectManager.Destroy(air.gameObject);
                GroundTransport.SetAuto(loadedApc,false);
                GroundTransport.SetAuto(loadedApc,true);
                await CheckObjectiveEscort(loadedApc,apcSquad,own,y,report);
            }
            finally {mission.vehicles.Remove(apc);mission.vehicles.Remove(ifv);mission.vehicles.Remove(empty);}
        }

        private static async UniTask CheckObjectiveEscort(GroundVehicle carrier,Squad squad,FactionHQ own,float y,string report)
        {
            var start=carrier.transform.position;
            var target=(start-Vector3.forward*1080f).ToGlobalPosition();
            var saved=new SavedVehicle("Mechanized assault fixture")
            {
                type=carrier.definition.jsonKey, faction=own.faction.factionName,
                waypoints=new System.Collections.Generic.List<VehicleWaypoint>
                {
                    new VehicleWaypoint { position=target, objective="Unit Spawn" }
                }
            };
            var previous=carrier.SavedUnit;
            AccessTools.Property(typeof(Unit),"SavedUnit").SetValue(carrier,saved);
            try
            {
                carrier.SetHoldPosition(true);
                AccessTools.Method(typeof(GroundVehicle),"GetMissionWaypoints").Invoke(carrier,new object[]{saved});
                await UniTask.Delay(1600);
                Check(squad.Mode==SquadMode.Carried,"The squad dismounted outside 1 km of a mission goal.");
                var threshold=start-Vector3.forward*180f;
                carrier.rb.position=threshold;carrier.transform.position=threshold;
                carrier.UnitCommand.SetDestination(target,false);
                await WaitFor(()=>squad.Mode==SquadMode.Deploying,()=>
                {
                    var route=new object[]{carrier,squad,Vector3.zero,Vector3.zero,Vector3.zero,false,null};
                    var goalArgs=new object[]{carrier,new GlobalPosition(),null};
                    var destinationNear=AccessTools.Method(typeof(GroundTransport),"NearAssignedDestination").Invoke(null,new object[]{carrier});
                    var goal=AccessTools.Method(typeof(GroundTransport),"TryAssaultGoal").Invoke(null,goalArgs);
                    var clear=AccessTools.Method(typeof(GroundTransport),"TryRoute").Invoke(null,route);
                    return $"The squad did not dismount inside 1 km. mode={squad.Mode}, actual={carrier.GetDestination()}, expected={target}, carrier={carrier.transform.position:F1}, held={carrier.GetHoldPosition()}, near={destinationNear}, goal={goal}, clear={clear}, status={GroundTransport.DebugTransfer(carrier)}, saved={carrier.SavedUnit==saved}, doorway={route[2]}, foot={route[3]}, velocity={carrier.rb.velocity:F1}.";
                },9f);
                await WaitFor(()=>squad.Mode==SquadMode.Ground&&squad.HasDestination,()=>"The infantry did not take the assault objective after dismount.",22f);
                Check(squad.Destination==target&&carrier.GetDestination()==target,
                    $"Carrier and infantry did not share the objective (squad={squad.Destination}, vehicle={carrier.GetDestination()}).");
                carrier.SetHoldPosition(false);
                var origin=carrier.transform.position;
                var toward=(target.ToLocalPosition()-origin).normalized;
                await WaitFor(()=>Vector3.Dot(squad.transform.position-carrier.transform.position,toward)>9f,
                    ()=> $"Infantry could not pass their escort. squad={squad.transform.position:F1}, carrier={carrier.transform.position:F1}, order={squad.HasDestination}, speed={squad.WalkingSpeed:F1}.",25f);
                File.AppendAllText(report,$"PASS: infantry moved ahead under their own order, along-route lead={Vector3.Dot(squad.transform.position-carrier.transform.position,toward):F1}m, driver progress={Vector3.Dot(carrier.transform.position-origin,toward):F1}m.\n");
                var ahead=squad.transform.position-Vector3.forward*55f;
                ahead.y=carrier.transform.position.y;
                carrier.rb.position=ahead;carrier.transform.position=ahead;
                await WaitFor(()=>GroundTransport.LimitPace(carrier,12f)<12f,()=>"The leading carrier did not throttle its pace.",2f);
                Check(!carrier.GetHoldPosition(),"The carrier entered the old stop-and-go hold loop.");
                File.AppendAllText(report,"PASS: automatic dismount began inside 1 km and the carrier reduced speed without stopping the route.\n");

                var advance=target.ToLocalPosition()-squad.transform.position;
                advance.y=0f;
                var group=squad.transform.position+advance;
                squad.Vehicle.rb.position=group;squad.transform.position=group;
                for(int i=0;i<squad.Members.Length;i++)
                {
                    var feet=group+Catalog.Formation(i,squad.Members.Length);
                    squad.Members[i].Part.transform.position=feet;
                    MemberNavigation.Reseed(squad,i,feet);
                }
                GroundPose.Capture(squad);
                ahead=group-Vector3.forward*18f+Vector3.right*110f; ahead.y=carrier.transform.position.y;
                var heading=Quaternion.LookRotation(Vector3.right);
                carrier.rb.position=ahead;carrier.rb.rotation=heading;
                carrier.transform.SetPositionAndRotation(ahead,heading);
                carrier.UnitCommand.SetDestination(ahead.ToGlobalPosition(),false);
                carrier.StopImmediately();
                var id=squad.Vehicle.persistentID;
                await WaitFor(()=>squad.GroundPickupCarrier==carrier,()=> $"The original carrier did not begin recovery beyond the manual pickup range. position={squad.transform.position:F1}, carrier={carrier.transform.position:F1}, destination={squad.Destination}, mode={squad.Mode}, active={squad.HasDestination}, combat={squad.Combat.UnderFire}.",26f);
                NavigationPolicy.RememberObjective(squad,target);
                var rally=squad.Destination;
                Check(!GroundMovement.SetDestination(squad,target,false) && squad.Destination == rally,
                    "An autonomous move replaced the pickup waypoint.");
                await UniTask.Delay(300);
                Check(squad.Destination==rally&&squad.ManualDestination,"Native objective follow interrupted the recovery approach.");
                var assembly=rally.ToLocalPosition();
                squad.Vehicle.rb.position=assembly;
                squad.transform.position=assembly;
                for(int i=0;i<squad.Members.Length;i++)
                {
                    var feet=squad.Members[i].Part.transform.position;
                    MemberNavigation.Reseed(squad,i,feet);
                }
                GroundPose.Capture(squad);
                await WaitFor(()=>squad.Mode==SquadMode.Carried,()=> $"The surviving squad did not reboard. Mode={squad.Mode}, destination={squad.HasDestination}, assigned={squad.GroundPickupCarrier!=null}.",26f);
                Check(squad.Vehicle.persistentID==id&&GroundTransport.Passenger(carrier)==squad,"Recovery changed the passenger identity.");
                File.AppendAllText(report,"PASS: infantry boarded its original carrier on reaching the objective after the combat cooldown.\n");
            }
            finally
            {
                AccessTools.Property(typeof(Unit),"SavedUnit").SetValue(carrier,previous);
            }
        }
    }
}
