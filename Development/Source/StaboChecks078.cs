using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class StaboChecks078
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath, "stabo078.txt");

        private static void Check(bool condition, string text)
        {
            if (!condition) throw new InvalidOperationException("STABO fixture: " + text);
        }

        private static void Note(string text)
        {
            File.AppendAllText(Report, text + "\n");
            Plugin.Log.LogInfo("STABO078 " + text);
        }

        private static void Position(Aircraft aircraft, Vector3 at, float radarAltitude)
        {
            var displacement=at-aircraft.transform.position;
            var bodies=aircraft.GetAllParts().Where(part=>part!=null&&part.rb!=null).Select(part=>part.rb)
                .Distinct().ToDictionary(body=>body,body=>body.position+displacement);
            aircraft.transform.position = at;
            foreach(var pair in bodies){pair.Key.position=pair.Value;pair.Key.transform.position=pair.Value;}
            aircraft.rb.position = at;
            F.Set(aircraft, "radarAlt", radarAltitude);
            F.Set(aircraft, "speed", 0f);
            Physics.SyncTransforms();
        }

        private static async UniTask<Aircraft> SpawnAircraft(string name, FactionHQ own, Vector3 ground)
        {
            var definition = Encyclopedia.i.aircraft.First(a => a.unitName.Contains(name));
            var template = definition.unitPrefab.GetComponent<Aircraft>();
            var loadout = LoadoutWeaponSlots.Create(template.weaponManager.hardpointSets.Select(_ => (WeaponMount)null).ToList() );
            var a = Spawner.i.SpawnAircraft(null, definition.unitPrefab, loadout, 1, default(LiveryKey),
                (ground + Vector3.up * 14).ToGlobalPosition(), Quaternion.identity, Vector3.zero, null, null, name + " STABO fixture", 1, 1);
            a.HQ.Value = own;
            await UniTask.Delay(220);
            TransportOverhaulChecks.Register(a);
            Position(a, ground + Vector3.up * 14, 14);
            return a;
        }

        private static PilotDismounted Pilot(FactionHQ own, Vector3 point)
        {
            var pilot = Spawner.i.SpawnPilot(GameAssets.i.pilotDismounted, point.ToGlobalPosition(), Quaternion.identity, own, "STABO pilot");
            UnitRegistry.persistentUnitLookup[pilot.persistentID] = new PersistentUnit(pilot, pilot.persistentID);
            pilot.NetworkisKinematic = true;
            pilot.rb.isKinematic = true;
            pilot.rb.useGravity = false;
            return pilot;
        }

        private static void AddBase(Vector3 position, FactionHQ hq)
        {
            var holder = new GameObject("STABO friendly handover area");
            holder.SetActive(false);
            holder.AddComponent<Mirage.NetworkIdentity>();
            var airbase = holder.AddComponent<Airbase>();
            airbase.enabled = false;
            AccessTools.Property(typeof(Airbase), "SavedAirbase").SetValue(airbase, new SavedAirbase { CaptureRange = 120 }, null);
            AccessTools.Property(typeof(Airbase), "CurrentHQ").SetValue(airbase, hq, null);
            holder.transform.position = position;
            holder.SetActive(true);
        }

        private static async UniTask WaitFor(Func<bool> condition, string message, float seconds = 8f, Action frame = null)
        {
            float until = Time.time + seconds;
            while (!condition() && Time.time < until)
            {
                frame?.Invoke();
                await UniTask.Yield();
            }
            Check(condition(), message);
        }

        private static StaboFlight RoundTrip(Squad team)
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            using(var reader=new BinaryReader(stream))
            {
                SquadNet.WriteState(writer,SquadState.Capture(team));
                stream.Position=0;
                var restored=SquadNet.ReadState(reader);
                Check(stream.Length==stream.Position && restored.Mode==SquadMode.ExternalLift &&
                    restored.Seat==0 && restored.Carrier==team.CarrierId && restored.External.Phase==team.External.Phase &&
                    restored.Health.Length==team.Members.Length,"the squad protocol failed to round trip");
                return restored.External;
            }
        }

        internal static async UniTask Run(Player player, FactionHQ own, FactionHQ enemy, float y)
        {
            File.WriteAllText(Report, "Offline native STABO fixture on controlled terrain\n");
            var ground = new Vector3(-130, y, -100);
            var ibis = await SpawnAircraft("Ibis", own, ground);
            var ordinary = IndirectChecks068.Spawn(6,ground+Vector3.up*.1f,own);
            var hostile = IndirectChecks068.Spawn(14,ground+Vector3.up*.1f+Vector3.right*2,enemy);
            Position(ibis,ground+Vector3.up*70,70);
            Check(Transport.Execute(ibis,0).Contains("steady hover"),"pickup command accepted a high hover");
            Position(ibis,ground+Vector3.up*14,14);
            string blocked=Transport.Execute(ibis,0);
            Check(blocked.Contains("bring a friendly")&&ordinary.Mode==SquadMode.Ground&&hostile.Mode==SquadMode.Ground,
                "ordinary or enemy squad accepted, or hover refused: "+blocked);

            var sf=IndirectChecks068.Spawn(8,ground+Vector3.right*5+Vector3.up*.1f,own);
            SFRescue.Set(sf,true);
            SFRescue.SetFieldMode(sf,false,player);
            var one=Pilot(own,sf.transform.position+Vector3.forward*2f);
            var two=Pilot(own,sf.transform.position+Vector3.right*2f);
            await UniTask.Delay(220);
            SFRescue.RejoinEscort(sf,one,.15f,sf.transform.position);
            SFRescue.RejoinEscort(sf,two,.15f,sf.transform.position);
            uint identity=sf.Vehicle.persistentID.Id;
            int seats=Transport.SeatsUsed(ibis), living=sf.AliveCount;
            float mass=PayloadStructure.For(ibis).rb.mass;
            var f6=NativeTransportView.Build(ibis.transform,()=>{},action=>Note(Transport.Execute(ibis,(byte)action)),()=>{});
            f6.Root.SetActive(true);
            f6.SetPassengerContext(false,false,false,true);
            Check(f6.StaboButton.gameObject.activeInHierarchy&&f6.StaboButton.GetComponent<RectTransform>().rect.width>0,
                "usable F6 STABO control missing");
            Position(ibis,ground+Vector3.up*14,14);
            f6.StaboButton.onClick.Invoke();
            Check(sf.Mode==SquadMode.ExternalLift&&Stabo.Attached(ibis)==sf&&CSAR.ExternalCount(ibis)==2,"F6 did not attach team and both pilots");
            Check(Transport.SeatsUsed(ibis)==seats&&CSAR.Count(ibis)==0,"external passengers incorrectly used cabin space");
            Check(!sf.CanFire(sf.Members[0].Weapon)&&!sf.Vehicle.rb.detectCollisions&&sf.Vehicle.rb.isKinematic,
                "external squad could fire or apply forces to the aircraft");
            Check(RoundTrip(sf).StartFeet.Length==sf.Members.Length,"hoist start omitted member poses");
            await WaitFor(()=>sf.External?.Phase==StaboFlight.Stage.Suspended,"Ibis pickup did not finish");
            Check(sf.External.Lines.Count(l=>l!=null&&l.enabled)==living&&RoundTrip(sf).Phase==StaboFlight.Stage.Suspended,
                "secured squad missing extraction lines or synchronized phase");
            Check(PayloadStructure.For(ibis).rb.mass>mass+190,"external mass not applied");
            Check(CSAR.Snapshot()[0]==2&&!one.disabled&&!two.disabled,"pilot allocation or identity lost during hoist");
            Note($"PASS Ibis F6 attachment, high-hover/faction/role rejection, protocol {SquadNet.Protocol}, lines, non-colliding rig, original identities and zero cabin seats.");

            var before=sf.transform.position;
            var destination=ground+Vector3.forward*90;
            Position(ibis,destination+Vector3.up*14,14);
            await WaitFor(()=>Vector3.Distance(before,sf.transform.position)>75&&Vector3.Distance(one.transform.position,sf.transform.position)<6,
                "attached squad or pilot did not follow carrier",3f,()=>Position(ibis,destination+Vector3.up*14,14));
            Note("In-flight carrier="+ibis.transform.position+" squad="+sf.transform.position+" pilot="+one.transform.position);
            Check(CSAR.Dropoff(ibis).Contains("friendly base")&&!one.disabled&&!two.disabled,"airborne delivery awarded rescue");
            AddBase(destination,own);
            var touchdown=destination+Vector3.up*2.5f;
            Position(ibis,touchdown,0);
            Check(CSAR.FriendlyBase(ibis)&&!one.disabled&&!two.disabled,"landing at friendly base credited pilots prematurely");
            await WaitFor(()=>sf.External?.Phase==StaboFlight.Stage.Lowering,"base touchdown did not begin automatic set-down",3f,
                ()=>TransportOverhaulChecks.Landed(ibis));
            Check(!one.disabled&&!two.disabled,"rescue credit issued before the pilots were set down");
            Check(RoundTrip(sf).LandingFeet.Length==sf.Members.Length,"lowering snapshot omitted landing positions");
            await WaitFor(()=>sf.Mode==SquadMode.Ground,"base set-down did not finish",8f,()=>TransportOverhaulChecks.Landed(ibis));
            Check((one==null||one.disabled)&&(two==null||two.disabled)&&CSAR.ExternalCount(ibis)==0,"a pilot missed native base handover");
            Check(sf.Vehicle.persistentID.Id==identity&&sf.AliveCount==living&&sf.External==null&&Transport.SeatsUsed(ibis)==seats,
                "squad was duplicated, lost or left reserved after handover");
            Check(Mathf.Abs(PayloadStructure.For(ibis).rb.mass-mass)<.1f,"base handover left phantom external mass");
            f6.Destroy();
            Note("PASS both pilots followed the aircraft and completed native rescue only after automatic set-down at a friendly base. Identities, mass and seats restored.");

            ground=new Vector3(180,y,-100);
            var tarantula=await SpawnAircraft("Tarantula",own,ground);
            var para=IndirectChecks068.Spawn(10,ground+Vector3.up*.1f,own);
            uint paratrooperID=para.Vehicle.persistentID.Id;
            var casualty=para.Members[1];
            casualty.Part.hitPoints=0;
            para.RefreshCasualties(false);
            int ammo=para.Members[0].Weapon.GetAmmoTotal();
            Position(tarantula,ground+Vector3.up*14,14);
            // The normal pickup shortcut and the F6 pickup button both send action 0.
            string pickup=Transport.Execute(tarantula,0);
            Check(pickup.Contains("lifting")&&para.Mode==SquadMode.ExternalLift,"Tarantula airborne troop pickup refused: "+pickup);
            await WaitFor(()=>para.External?.Phase==StaboFlight.Stage.Suspended,"Tarantula pickup did not finish");
            Position(tarantula,ground+Vector3.up*14,14);
            Check(Transport.Execute(tarantula,0).Contains("already on the line")&&para.External?.Phase==StaboFlight.Stage.Suspended,
                "repeated pickup released an attached team");
            Check(para.AliveCount==9&&para.External.Lines.Count(l=>l!=null&&l.enabled)==9,"casualty occupied a live slot");
            float hoverUntil=Time.time+.35f;
            while(Time.time<hoverUntil)
            {
                Position(tarantula,ground+Vector3.up*7.35f,3);
                await UniTask.Yield();
            }
            Check(para.External?.Phase==StaboFlight.Stage.Suspended,"a low hover was mistaken for touchdown");
            Position(tarantula,ground+Vector3.up*4.35f,0);
            await WaitFor(()=>para.External?.Phase==StaboFlight.Stage.Lowering,"Tarantula touchdown did not initiate set-down",3f,
                ()=>TransportOverhaulChecks.Landed(tarantula));
            Position(tarantula,ground+Vector3.up*9f,9);
            await WaitFor(()=>para.External?.Phase==StaboFlight.Stage.Lifting,"lifting off during set-down did not keep the squad attached",2f,
                ()=>Position(tarantula,ground+Vector3.up*9f,9));
            await WaitFor(()=>para.External?.Phase==StaboFlight.Stage.Suspended,"team did not secure again after lift-off");
            Position(tarantula,ground+Vector3.up*4.35f,0);
            await WaitFor(()=>para.Mode==SquadMode.Ground,"Tarantula set-down did not finish",8f,()=>TransportOverhaulChecks.Landed(tarantula));
            var board=Transport.Execute(tarantula,0);
            Check(para.Mode==SquadMode.Boarding,"restored squad failed normal pickup: "+board);
            await WaitFor(()=>para.Mode==SquadMode.Carried,"restored squad could not board in normal pickup",90f,()=>TransportOverhaulChecks.Landed(tarantula));
            Check(Transport.SeatsUsed(tarantula)==9&&para.Vehicle.persistentID.Id==paratrooperID&&para.Members[0].Weapon.GetAmmoTotal()==ammo,
                "ordinary pickup lost original identity, casualties or ammunition");
            Note("PASS airborne pickup hoisted nine Tarantula paratroopers. Touchdown started automatic set-down, a lift-off interrupted it, and the next landing set the team down for normal boarding.");
        }
    }
}
