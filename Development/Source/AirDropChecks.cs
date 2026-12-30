using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
using NuclearOption.Networking;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    internal static class AirDropChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string message)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"airdrop-validation.txt"),message+"\n");Plugin.Log.LogInfo("AIRDROP "+message);}
        internal static void Codec()
        {
            var state=new SquadState{Id=111,Carrier=19,Mode=SquadMode.Paradropping,Health=Enumerable.Repeat((ushort)100,8).ToArray(),Loaded=new int[8],Reserve=new int[8],Reload=new float[8],
                Flight=new AirDrop{Origin=new GlobalPosition(1000,200,1500),Yaw=37,Started=Time.time-3,Interval=.55f,Members=Enumerable.Range(0,8).Select(i=>new FlightMember{Phase=(FlightPhase)(i%7),Position=new Vector3(i,-i,i*2),Velocity=new Vector3(1,-5,2),CarrierLocal=new Vector3(i*.3f,0,-2),Age=i*.5f}).ToArray()}};
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {
                SquadNet.WriteState(writer,state);stream.Position=0;var copy=SquadNet.ReadState(new BinaryReader(stream));
                Check(copy.Flight.Members.Length==8&&copy.Flight.Origin==state.Flight.Origin&&copy.Flight.Yaw==37,"Airdrop origin/manifest did not round-trip.");
                for(int i=0;i<8;i++)Check(copy.Flight.Members[i].Position==state.Flight.Members[i].Position&&copy.Flight.Members[i].Phase==state.Flight.Members[i].Phase&&copy.Flight.Members[i].Velocity==state.Flight.Members[i].Velocity&&copy.Flight.Members[i].CarrierLocal==state.Flight.Members[i].CarrierLocal,"Individual pose/phase/carrier-relative waiting offset lost in airdrop packet.");
                Check(stream.Position==stream.Length&&stream.Length*SquadNet.RecordsPerPacket+2<24000,"Flight records exceed packet budget or leave unread bytes.");
            }
            state.Flight.Members[0].Velocity=new Vector3(float.NaN,0,0);bool rejected=false;
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {SquadNet.WriteState(writer,state);stream.Position=0;try{SquadNet.ReadState(new BinaryReader(stream));}catch(InvalidDataException){rejected=true;}}
            Check(rejected,"Invalid individual flight velocity was accepted.");
            state.Flight.Members[0].Velocity=Vector3.zero;
            state.Flight.Members[0].CarrierLocal=new Vector3(float.NaN,0,0);rejected=false;
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {SquadNet.WriteState(writer,state);stream.Position=0;try{SquadNet.ReadState(new BinaryReader(stream));}catch(InvalidDataException){rejected=true;}}
            Check(rejected,"Non-finite carrier-local waiting position was accepted.");
        }
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"airdrop-validation.txt"),"Native offline individual-airdrop fixture; controlled carrier, not player flight.\n");
            var motionProbe=Environment.GetCommandLineArgs().Contains("--infantry-motion-metrics")?new GameObject("Airdrop cabin motion regression").AddComponent<CabinMotionProbe>():null;
            bool chimera=Environment.GetCommandLineArgs().Contains("--infantry-chimera-fixture");if(chimera)await ChimeraChecks.Load();
            string airframe=chimera?"Chimera":Environment.GetCommandLineArgs().Contains("--infantry-ibis-fixture")?"Ibis":"Tarantula";
            bool para=Environment.GetCommandLineArgs().Contains("--infantry-para021");int count=para?10:8;int index=Array.FindIndex(Catalog.Specs,s=>s.Key==(para?"PARATROOPER":"STANDARD_SQUAD"));
            var definition=Encyclopedia.i.aircraft.First(a=>a.unitName.IndexOf(airframe,StringComparison.OrdinalIgnoreCase)>=0);
            var loadout=new Loadout();bool mounted=false;
            var selectedMount=Catalog.MountFor(index,!para);
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            {var mount=!mounted&&set.weaponOptions.Contains(selectedMount)?selectedMount:null;loadout.WeaponSlots().Add(mount);if(mount!=null)mounted=true;}
            RaycastHit ground;Check(Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out ground,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"Missing fixture terrain.");
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),new Vector3(240,ground.point.y+70,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Individual airdrop fixture",1,1);
            await UniTask.Delay(150);
            try{carrier.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations")||Transport.Fresh(carrier).Length!=1)throw;}
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            var ramps=Dismount.RampDoors(carrier).OfType<CargoRamp>().Select(r=>F.Get<AeroPart>(r,"rampPart").rb).ToArray();
            foreach(var body in carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=!ramps.Contains(body);
            F.Set(carrier,"radarAlt",70f);F.Set(carrier,"speed",10f);
            var mover=carrier.gameObject.AddComponent<AirDropCarrierMotion>();mover.Carrier=carrier;mover.Velocity=Vector3.right*10;
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,new Vector3(220,ground.point.y+1,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Airdrop survivors",1,true,null);
            UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var squad=unit.GetComponent<Squad>();uint id=unit.persistentID.Id;
            var weaponList=squad.Members.SelectMany(m=>new[]{m.Weapon,m.Secondary}).Where(w=>w!=null).ToArray();
            var halfAmmo=weaponList.Select(w=>w.GetFullAmmo()/2).ToArray();
            if(!para)
            {
                Check(!ParachuteKit.Available(squad)&&ParachuteKit.Equipped(Transport.Fresh(carrier).Single()),
                    "Normal infantry or equipped native cargo lost its chute distinction.");
                bool noKitRejected=false;
                try{squad.Deploy(carrier,true,0);}
                catch(InvalidOperationException error){noKitRejected=error.Message==ParachuteKit.Missing;}
                Check(noKitRejected,"An unequipped squad accepted an airborne release.");
                ParachuteKit.Equip(squad);
                for(int i=0;i<weaponList.Length;i++)
                    Check(weaponList[i].GetFullAmmo()==halfAmmo[i],
                        "Native capacity did not halve for "+weaponList[i].info.shortName+
                        ": got "+weaponList[i].GetFullAmmo()+" expected "+halfAmmo[i]);
                using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
                {
                    SquadNet.WriteState(writer,SquadState.Capture(squad));stream.Position=0;
                    Check(SquadNet.ReadState(new BinaryReader(stream)).OptionalParachutes,"Kit lost in squad state.");
                }
                Record("PASS normal and equipped cargo use separate stable native mounts; weapon and launcher capacities halve; kit state round-trips.");
            }
            var gun=(Gun)squad.Members[0].Weapon;
            int savedLoaded=Mathf.Min(17,F.Get<int>(gun,"bulletsLoaded"));
            int savedReserve=Mathf.Min(3,F.Get<int>(gun,"magazines"));
            F.Set(gun,"bulletsLoaded",savedLoaded);F.Set(gun,"magazines",savedReserve);
            float baseMass=Mass(carrier);
            squad.SetMode(SquadMode.Carried,carrier.persistentID.Id,count);
            Check(Mathf.Abs(Mass(carrier)-baseMass-count*95)<2,"Recovered eight-member payload mass was not added once.");
            mover.enabled=false;await UniTask.Delay(100);
            RepairChecks.MoveAircraft(carrier,Vector3.down*60);await UniTask.Delay(100);F.Set(carrier,"radarAlt",10f);
            Record("Unsafe envelope probe: carrier="+carrier.transform.position+", rb="+carrier.rb.position+", dropSafe="+Transport.DropSafe(carrier));
            Check(!Transport.DropSafe(carrier),"Fixture did not place the carrier below the permitted drop height.");
            int beforeInvalid=Squad.Live.Count;bool refused=false;
            try{squad.Deploy(carrier,true,0);}catch(InvalidOperationException){refused=true;}
            Check(refused&&squad.Mode==SquadMode.Carried&&squad.AliveCount==count,"Unsafe recovered airdrop lost passengers or was accepted.");
            var unsafeCargo=Transport.Fresh(carrier).Single();
            unsafeCargo.Fire(carrier,null,Vector3.zero,F.Get<WeaponStation>(unsafeCargo,"weaponStation"),default(GlobalPosition));
            await UniTask.Delay(100);
            Check(Transport.Fresh(carrier).Length==1&&Squad.Live.Count==beforeInvalid&&!F.Get<bool>(unsafeCargo,"fired"),"Unsafe fresh airdrop consumed cargo or spawned a unit.");
            RepairChecks.MoveAircraft(carrier,Vector3.up*60);await UniTask.Delay(100);F.Set(carrier,"radarAlt",70f);mover.enabled=true;
            Record("PASS "+airframe+": low-altitude fresh and recovered airdrops refused without consuming cargo, spawning units or losing passengers.");
            if(Environment.GetCommandLineArgs().Contains("--infantry-side-portals"))DoorRouting.Set(carrier,DoorOperation.Air,3);
            int nativeViewsBefore=NativeCanopy.NativeInstances;
            bool checkedDoorRelease=false;
            DeploymentGeometry.Reset();long prepScans=DeploymentGeometry.HierarchyScans;float prepStart=Time.time;bool firstExitMeasured=false;
            squad.Deploy(carrier,true,0);
            Check(squad.Mode==SquadMode.Paradropping&&squad.Vehicle.rb.isKinematic&&!squad.Vehicle.enabled,"Individual drop activated native vehicle propulsion.");
            Check(squad.Flight.Waiting==count&&Transport.SeatsUsed(carrier)==count*2,"Waiting airdrop passengers were removed from seats before exiting.");
            mover.enabled=false;await UniTask.Delay(100);RepairChecks.MoveAircraft(carrier,Vector3.down*60);await UniTask.Delay(100);
            F.Set(carrier,"radarAlt",10f);await UniTask.Delay(2200);
            Check(squad.Mode==SquadMode.Paradropping&&squad.Flight.Waiting==count&&squad.AliveCount==count&&Transport.SeatsUsed(carrier)==count*2,"Unsafe envelope during a queued drop killed or removed unexited passengers.");
            RepairChecks.MoveAircraft(carrier,Vector3.up*60);await UniTask.Delay(100);F.Set(carrier,"radarAlt",70f);mover.enabled=true;
            Record("PASS "+airframe+": a queued drop paused below safe altitude and retained all waiting passengers for resumed sequential release.");
            // Native idle Gun components may sleep; Fire wakes them. CanFire + finite ammunition is the firing-eligibility contract.
            bool sawStagger=false,sawDifferentLandings=false,sawFreefall=false,sawUpright=false,sawEarlyMove=false,sawEarlyFire=false;int captures=0;float start=Time.time;
            var firstAssembly=new Vector3?[count];
            var exitedAt=new float[count];var landedAt=new float[count];var exitPositions=new Vector3[count];float inherited=0;var finalFlight=squad.Flight;
            while(squad.Mode==SquadMode.Paradropping&&Time.time-start<100)
            {
                F.Set(carrier,"radarAlt",70f);F.Set(carrier,"speed",10f);
                var flight=squad.Flight;
                if(!firstExitMeasured&&flight.Waiting<count){firstExitMeasured=true;long scans=DeploymentGeometry.HierarchyScans-prepScans;Check(scans<=Mathf.CeilToInt((Time.time-prepStart)/2)+3,"Airdrop preparation rescanned full aircraft each tick");Vector3 a,b;Check(Dismount.TryAnchors(carrier,out a,out b)&&Vector3.Distance(a,DeploymentGeometry.For(carrier).Normal.position)<.01f,"Cached ramp anchor stopped following carrier");Record("PASS before first jumper: hierarchy scans="+scans+" over"+(Time.time-prepStart).ToString("F2")+"s; current moving ramp anchors retained.");}
                for(int i=0;i<count;i++)
                {
                    if(flight.Members[i].Phase==FlightPhase.Waiting)Check(squad.Members[i].Model.LOD.enabled&&!squad.Members[i].Hitbox.enabled,"A waiting passenger vanished or exposed its cabin hitbox.");
                    if(exitedAt[i]==0&&flight.Members[i].Phase!=FlightPhase.Waiting){exitedAt[i]=flight.Members[i].ExitTime;exitPositions[i]=flight.Members[i].CarrierLocal;inherited=Mathf.Max(inherited,Mathf.Abs(flight.Members[i].Velocity.x));}
                    if(landedAt[i]==0&&flight.Members[i].Phase>=FlightPhase.Landing&&flight.Members[i].Phase!=FlightPhase.Dead)landedAt[i]=Time.time;
                    bool ready=flight.CombatReady(i);
                    Check(Dismount.OnFoot(squad,i)==ready,"Individual control did not follow actual landing readiness.");
                    if(!ready)Check(!squad.CanFire(squad.Members[i].Weapon),"An unready descending or landing soldier can fire.");
                    if(ready&&flight.Members.Any(m=>m.Phase==FlightPhase.Chute||m.Phase==FlightPhase.Falling))
                    {
                        var position=squad.Members[i].Part.transform.position;
                        if(!firstAssembly[i].HasValue)firstAssembly[i]=position;
                        else if(Vector3.Distance(position,firstAssembly[i].Value)>.25f)sawEarlyMove=true;
                        if(squad.Members[i].Role==Role.Rifle||squad.Members[i].Role==Role.MachineGun)sawEarlyFire|=squad.CanFire(squad.Members[i].Weapon)&&squad.Members[i].Weapon.GetAmmoTotal()>0;
                    }
                    var animation=squad.Members[i].Part.GetComponentInChildren<Animation>(true);
                    var view=squad.Members[i].Part.transform.Find("Blueprinter soldier visual");
                    if(animation!=null&&view!=null&&flight.Members[i].Age>.2f&&flight.Members[i].Phase==FlightPhase.Falling)
                        sawFreefall|=animation.IsPlaying("Freefall")&&Mathf.Abs(Mathf.DeltaAngle(0,view.localEulerAngles.x))>70;
                    if(animation!=null&&view!=null&&flight.Members[i].Age>.5f&&flight.Members[i].Phase==FlightPhase.Chute)
                        sawUpright|=animation.IsPlaying("Parachute")&&Mathf.Abs(Mathf.DeltaAngle(0,view.localEulerAngles.x))<10;
                }
                if(!checkedDoorRelease&&flight.Waiting==0)
                {
                    var usedDoors=Dismount.RampDoors(carrier);
                    foreach(var door in usedDoors)F.Set(door,"openTimer",.1f);
                    flight.Render(squad);
                    foreach(var door in usedDoors)Check(F.Get<float>(door,"openTimer")<=.11f,"Airborne render reopened ramp after last jumper");
                    checkedDoorRelease=true;Record("PASS render no longer holds ramp open once all jumpers have exited; descending soldiers remain active.");
                }
                if(flight.Waiting>0&&flight.Waiting<count)sawStagger=true;
                Check(!squad.HasDestination,"Airborne squad can move as a vehicle.");
                Check(Transport.SeatsUsed(carrier)==count+flight.Waiting,"Aircraft passenger seats do not follow unexited members.");
                Check(Mathf.Abs(Mass(carrier)-baseMass-flight.Waiting*95)<2,"Waiting passenger mass was counted incorrectly during individual exits.");
                if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null&&captures<4&&Time.time-start>(captures==0?2f:captures*6f))
                {Capture(squad,"airdrop-"+airframe.ToLowerInvariant()+"-"+captures);captures++;}
                await UniTask.Yield();
            }
            Check(squad.Mode==SquadMode.Ground&&squad.AliveCount==count&&squad.Vehicle.persistentID.Id==id,"Individual airdrop did not finish as the original intact ground squad.");
            var center=finalFlight.Members.Where(m=>m.Landed&&m.Phase!=FlightPhase.Dead).Select(m=>m.LandingPoint.ToLocalPosition()).Aggregate(Vector3.zero,(sum,p)=>sum+p)/count;
            var difference=finalFlight.Origin.ToLocalPosition()-center;difference.y=0;
            Vector3 claimed;bool reserved=AssemblyAreas.TryGetCenter(squad,out claimed);
            Record("Landing centroid="+center+"; origin="+finalFlight.Origin.ToLocalPosition()+"; claimed="+(reserved?claimed.ToString():"none"));
            Check(reserved?Vector2.Distance(new Vector2(claimed.x,claimed.z),new Vector2(finalFlight.Origin.x,finalFlight.Origin.z))<.4f:difference.magnitude<.4f,"Regroup origin left its supported reserved assembly area / landing centroid.");
            Record("PASS: waiting current-model passengers stayed visible with cabin hitboxes disabled; regroup origin followed the actual landing group's centroid without moving their world feet.");
            Check(inherited>5,"Soldiers did not inherit the moving carrier's point velocity.");
            if(Environment.GetCommandLineArgs().Contains("--infantry-blueprinter-test"))
            {Check(sawFreefall&&sawUpright,"Dedicated horizontal freefall clip or upright canopy transition was not observed.");Record("PASS: horizontal Freefall animation transitions to upright Parachute animation in the native runtime.");}
            var orderedExits=exitedAt.OrderBy(t=>t).ToArray();
            Check(sawStagger&&exitedAt.All(t=>t>0)&&orderedExits[count-1]-orderedExits[0]>=3*DeploymentTempo.Duration(Plugin.AirdropPairInterval.Value)-.05f,
                "Eight exits did not use spaced waves.");
            // The nearest passenger now leaves first, so array index no longer
            // implies chronological order. Verify actual exit chronology.
            for(int i=1;i<orderedExits.Length;i++)
                Check(orderedExits[i]-orderedExits[i-1]>.05f,
                    "Airdrop released two soldiers into an overlapping position at the same instant.");
            for(int i=0;i<count;i++)for(int j=i+1;j<count;j++)
                if(Mathf.Abs(exitedAt[i]-exitedAt[j])<.4f&&finalFlight.Members[i].ExitLane!=finalFlight.Members[j].ExitLane)
                {
                    var separation=exitPositions[i]-exitPositions[j];separation.y=0;
                    Check(separation.magnitude>.15f,
                        "Paired paratroopers shared an aircraft-local ramp exit position: members="+i+","+j+", separation="+separation.magnitude);
                }
            Record("PASS: eight ordered, separated cabin walks and individually timed ramp exits, with no same-frame stack.");
            sawDifferentLandings=landedAt.All(t=>t>0)&&landedAt.Max()-landedAt.Min()>1;
            Check(sawDifferentLandings,"Members did not land individually.");
            Record("Early landing observations: moved="+sawEarlyMove+", rifle/MG fire eligibility="+sawEarlyFire);
            Check(sawEarlyMove&&sawEarlyFire,"Early landers did not begin moving and enable appropriate weapons while others descended: moved="+sawEarlyMove+", fire="+sawEarlyFire);
            Record("PASS: landed rifle/machine gunners walk and become eligible for native firing while later members descend; airborne/landing members remain inhibited. Live target response remains a separate combat test.");
            Check(NativeCanopy.NativeInstances-nativeViewsBefore>=count,"Round fabric canopy was not created for every soldier.");
            Check(F.Get<int>(gun,"bulletsLoaded")==savedLoaded&&F.Get<int>(gun,"magazines")==savedReserve,"Airdrop replenished ammunition.");
            Check(squad.DugIn&&squad.Vehicle.rb.isKinematic&&Transport.SeatsUsed(carrier)==count,"Assembly failed to resume ground state or clear airborne passenger seats.");
            Record("PASS "+airframe+": paired exits, individual native-canopy descents and separate landings, early walking assembly, one retained squad/controller, partial ammunition and passenger seat accounting.");
            if(motionProbe!=null)motionProbe.Verify();
            Record("Native canopy instances created: "+(NativeCanopy.NativeInstances-nativeViewsBefore)+"; exit spread seconds="+(orderedExits[count-1]-orderedExits[0])+"; landing spread="+(landedAt.Max()-landedAt.Min()));
            // Fresh native cargo is a distinct entry path; it must consume exactly one mount.
            // The first test flies for assembly time; continuing that trajectory
            // crosses the encyclopedia coastline. Put the second controlled
            // moving drop back over the SAME verified land corridor, not water.
            RepairChecks.MoveAircraft(carrier,new Vector3(240,ground.point.y+70,0)-carrier.transform.position);
            F.Set(carrier,"radarAlt",70f);F.Set(carrier,"speed",10f);
            var fresh=Transport.Fresh(carrier).Single();var oldIds=Squad.Live.Select(s=>s.Vehicle.persistentID.Id).ToArray();
            fresh.Fire(carrier,null,Vector3.zero,F.Get<WeaponStation>(fresh,"weaponStation"),default(GlobalPosition));
            await UniTask.WaitUntil(()=>Squad.Live.Any(s=>!oldIds.Contains(s.Vehicle.persistentID.Id))).Timeout(TimeSpan.FromSeconds(5));
            var purchased=Squad.Live.Single(s=>!oldIds.Contains(s.Vehicle.persistentID.Id));
            Check(purchased.Mode==SquadMode.Paradropping&&purchased.Members.Length==count&&Transport.Fresh(carrier).Length==0,"Fresh native cargo failed individual deployment/consumption.");
            if(!para)
            {
                Check(purchased.OptionalParachutes&&purchased.Flight.JumpMode==0,
                    "Fresh equipped cargo did not produce a fixed-chute squad.");
                var freshWeapons=purchased.Members.SelectMany(m=>new[]{m.Weapon,m.Secondary}).Where(w=>w!=null).ToArray();
                for(int i=0;i<freshWeapons.Length;i++)
                    Check(freshWeapons[i].GetFullAmmo()==halfAmmo[i]&&freshWeapons[i].GetAmmoTotal()<=halfAmmo[i],
                        "Native release restored full ammunition for "+freshWeapons[i].info.shortName);
                Record("PASS native equipped cargo launches with non-steerable chutes and reduced ammunition.");
            }
            start=Time.time;
            while(purchased.Mode==SquadMode.Paradropping&&Time.time-start<100){F.Set(carrier,"radarAlt",70f);F.Set(carrier,"speed",10f);await UniTask.Yield();}
            Record("Fresh completion state="+purchased.Mode+", alive="+purchased.AliveCount+", phases="+(purchased.Flight==null?"none":string.Join(";",purchased.Flight.Members.Select((m,i)=>i+":"+m.Phase+" at "+purchased.transform.TransformPoint(m.Position)+" blocked="+m.Blocked+" progress="+m.NoProgress).ToArray())));
            Check(purchased.Mode==SquadMode.Ground&&purchased.AliveCount==count,"Fresh cargo did not land and assemble eight living members.");
            Record("PASS "+airframe+": fresh native cargo consumed once and assembled exactly eight additional soldiers.");
            UnityEngine.Object.Destroy(mover);
        }
        private static float Mass(Aircraft a){return a.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct().Sum(b=>b.mass);}
        private static void Capture(Squad s,string name)
        {
            var positions=s.Flight.Members.Where(m=>m.Phase!=FlightPhase.Waiting&&m.Phase!=FlightPhase.Dead).Select(m=>s.transform.TransformPoint(m.Position)).ToArray();
            if(positions.Length==0)return;var center=positions.Aggregate(Vector3.zero,(sum,p)=>sum+p)/positions.Length;
            var go=new GameObject("Individual airdrop camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=48;
            camera.transform.position=center+(name.EndsWith("-0")?new Vector3(12,6,15):new Vector3(35,12,45));camera.transform.LookAt(center+Vector3.up*2);
            var target=new RenderTexture(1600,900,24);camera.targetTexture=target;camera.Render();var old=RenderTexture.active;RenderTexture.active=target;
            var image=new Texture2D(1600,900,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();RenderTexture.active=old;
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name+".png"),image.EncodeToPNG());camera.targetTexture=null;target.Release();UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(image);UnityEngine.Object.Destroy(go);
        }
    }
    internal sealed class AirDropCarrierMotion : MonoBehaviour
    {
        internal Aircraft Carrier;internal Vector3 Velocity;
        private void FixedUpdate()
        {
            if(Carrier==null)return;
            foreach(var rb in Carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct().Where(b=>b.isKinematic))rb.MovePosition(rb.position+Velocity*Time.fixedDeltaTime);
        }
    }
}
