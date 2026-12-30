using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using NuclearOption.Networking;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    internal static class MilestoneChecks
    {
        private static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
        private static void Record(string message)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"squad-lifecycle.txt"),message+"\n");Plugin.Log.LogInfo(message);}
        internal static void CatalogChecks()
        {
            // Deterministic stock-bay name interpretation. Physical airframe
            // and mixed-cargo acceptance still require an actual game mission.
            Check(CargoBayOccupancy.Bay(new HardpointSet{name="Cargo Bay Front"})==CargoBayOccupancy.Bays.Front,
                "Front stock cargo bay is not recognized.");
            Check(CargoBayOccupancy.Bay(new HardpointSet{name="Cargo Bay Rear"})==CargoBayOccupancy.Bays.Rear,
                "Rear stock cargo bay is not recognized.");
            Check(!CargoBayOccupancy.Supported(CargoBayOccupancy.Bays.Front|CargoBayOccupancy.Bays.Rear),
                "Both occupied native cargo bays must leave no infantry section.");
            var standard=Catalog.Specs.Single(s=>s.Key=="STANDARD_SQUAD");
            Check(standard.Members.Length==8&&standard.Members.Count(r=>r==Role.Rifle)==2&&standard.Members.Count(r=>r==Role.MachineGun)==2,"Standard squad must have two riflemen, two machine gunners and eight members.");
            foreach(var role in new[]{Role.GuidedAntiTank,Role.AntiTank,Role.Manpads,Role.Sniper})Check(standard.Members.Count(r=>r==role)==1,"Missing/duplicate role "+role);
            Check(Catalog.Specs.Single(s=>s.Key=="ASSAULT_SQUAD").Members.Length==8,"Assault squad must remain one eight-member unit.");
            Check(Catalog.Specs[0].Members.Length==6,"Legacy rifle squad was changed; preserve mission identity.");
            foreach(int count in new[]{2,3,4,6,8})
            {
                Vector3 centroid=Vector3.zero;
                for(int i=0;i<count;i++)
                {centroid+=Catalog.Formation(i,count);for(int j=i+1;j<count;j++)Check(Vector3.Distance(Catalog.Formation(i,count),Catalog.Formation(j,count))>=1.59f*Catalog.FormationScale,"Staggered formation crowds its members.");}
                Check(centroid.magnitude<.001f,"Formation no longer centres the native squad identity.");
            }
            Check(Mathf.Abs(Catalog.FormationScale-2.5f)<.001f||Plugin.FormationSpread!=null,"Formation spread setting was not initialized.");
            Check(Catalog.MinimumAssemblySeparation>=Catalog.FormationScale*1.25f,"Assembly fallback spacing ignores formation spread.");
            for(int i=0;i<8;i++)for(int j=0;j<8;j++)Check(Vector3.Distance(Dismount.CoverPoint(Vector3.zero,i,0),Dismount.CoverPoint(Vector3.zero,j,1))>4,"Two squads share covering positions.");
            Check(Dismount.DistanceAt(2,0,2.5f,.55f,2.5f)==0&&Dismount.DistanceAt(3,1,2.5f,.55f,2.5f)==0,"Soldiers exit before the ramp delay or out of sequence.");
            Vector3 dir;
            Check(Dismount.Point(Vector3.zero,Vector3.forward*3,Vector3.forward*10,5,out dir)==Vector3.forward*5,"Dismount path changed speed at ramp edge.");
            Check(Dismount.Point(Vector3.zero,Vector3.forward*3,Vector3.forward*10,100,out dir)==Vector3.forward*10,"Soldier overshoots assembly position.");

            // Shared Ibis/Tarantula egress variation must start from the actual
            // ramp entrance, remain stable per manifest and converge at regroup.
            float requested=Plugin.GroundExitSpread.Value,clearance=.45f;
            float spread=ExitFlow.GroundOffset(111u,7u,0,requested,clearance);
            Check(spread==ExitFlow.GroundOffset(111u,7u,0,requested,clearance)&&Mathf.Abs(spread)<=Mathf.Min(requested,clearance),"Ground egress variation is unstable or excessive.");
            Check(requested==0||ExitFlow.GroundOffset(111u,7u,0,requested,clearance)*ExitFlow.GroundOffset(111u,7u,1,requested,clearance)<0,"Ground egress put consecutive soldiers on the same side.");
            var rampEntry=new Vector3(0,1,3);var rampExit=new Vector3(0,1,0);
            var stepOff=new Vector3(0,0,-1);var muster=new Vector3(1,0,-7);
            Check(Vector3.Distance(ExitFlow.GroundPoint(rampEntry,rampExit,stepOff,muster,0,spread,out dir),rampEntry)<.001f,"Ground variation offsets passengers inside the cabin.");
            float total=Vector3.Distance(rampEntry,rampExit)+Vector3.Distance(rampExit,stepOff)+Vector3.Distance(stepOff,muster);
            Check(Vector3.Distance(ExitFlow.GroundPoint(rampEntry,rampExit,stepOff,muster,total,spread,out dir),muster)<.001f,"Ground variation prevents final assembly.");
            var seats=new Cabin.Layout{Floor=0,Rear=1,Front=10,HalfWidth=1.4f,Pitch=.65f};
            Check(seats.PackedSeats==seats.Seats+seats.MiddleRows*seats.StandingColumns,"Packed cabin capacity ignores reserved rear aisle.");
            Check(seats.Seat(seats.Seats).z>seats.Front-.5f,"Middle overflow did not start near the cockpit.");
            Check(seats.Seat(seats.PackedSeats-1).z>seats.Rear+1.5f,"Middle overflow obstructs the rear of the cabin.");
            Check(seats.SeatYaw(0)==90f&&seats.SeatYaw(1)==270f&&seats.SeatYaw(seats.Seats)==180f,"Cabin overflow passengers must face the rear ramp; side benches face inward.");
            float lateralLimit=Plugin.AirdropLateralVariation.Value;
            float laneOffset=ExitFlow.AirOffset(111u,0,lateralLimit);
            Check(Mathf.Abs(laneOffset)<=lateralLimit+.0001f&&laneOffset==ExitFlow.AirOffset(111u,0,lateralLimit),"Air exit variation is unstable or excessive.");
            float delay=ExitFlow.AirPartnerDelay(111u,0,Plugin.AirdropPartnerDelay.Value);
            Check(delay>0&&delay<Plugin.AirdropPairInterval.Value&&delay==ExitFlow.AirPartnerDelay(111u,0,Plugin.AirdropPartnerDelay.Value),"Double-file partner delay is unstable or exceeds the wave interval.");
            Check(Mathf.Abs(ExitFlow.AirWaveShift(111u,0,Plugin.AirdropWaveJitter.Value))<=Plugin.AirdropWaveJitter.Value+.0001f,"Air wave timing variation exceeds its configured range.");
            var lane=Vector3.right*(.6f+laneOffset);
            Check(Vector3.Distance(ExitFlow.RampPoint(rampEntry,rampExit,0,lane,out dir),rampEntry)<.001f,"Airdrop lane starts outside the cabin aisle.");
            Check(Vector3.Distance(ExitFlow.RampPoint(rampEntry,rampExit,Vector3.Distance(rampEntry,rampExit),lane,out dir),rampExit+lane)<.001f,"Airdrop lane does not reach the assigned exit side.");
            var state=new SquadState{Id=41,Carrier=23,Mode=SquadMode.Deploying,Health=Enumerable.Repeat((ushort)100,8).ToArray(),Loaded=new int[8],Reserve=new int[8],Reload=new float[8],
                Deployment=new Dismount{Ready=true,AirframeClear=true,Started=Time.time-4,Entry=new Vector3(0,1,9),Exit=Vector3.forward*4,StepOff=Vector3.forward*3,Interval=.55f,Speed=2.5f,DoorDelay=2.5f,CoverSector=3,RegroupAt=Time.time+1.5f,
                    BatchId=7,ReleaseTimes=Enumerable.Range(0,8).Select(i=>Time.time+i*.55f).ToArray(),GuardSides=new[]{-1,1,0,0,0,0,0,0}}};
            using(var ms=new MemoryStream())using(var writer=new BinaryWriter(ms))
            {
                SquadNet.WriteState(writer,state);ms.Position=0;var copy=SquadNet.ReadState(new BinaryReader(ms));
                Check(copy.Health.Length*2==16&&copy.Deployment.Entry==state.Deployment.Entry&&copy.Carrier==23&&copy.Deployment.Ready,"Eight-member deployment packet lost its manifest or path.");
                Check(Mathf.Abs(copy.Deployment.Started-state.Deployment.Started)<.1f&&ms.Position==ms.Length,"Deployment phase did not round-trip.");
                Check(copy.Deployment.CoverSector==3&&Mathf.Abs(copy.Deployment.RegroupAt-state.Deployment.RegroupAt)<.01f,"Covering sector or future regroup phase did not round-trip.");
                Check(copy.Deployment.BatchId==7&&copy.Deployment.GuardSides.SequenceEqual(state.Deployment.GuardSides)&&Mathf.Abs(copy.Deployment.ReleaseTimes[7]-state.Deployment.ReleaseTimes[7])<.01f,"Committed guard/exit manifest did not round-trip.");
                Check(copy.Deployment.AirframeClear&&copy.Deployment.StepOff==state.Deployment.StepOff&&Mathf.Abs(copy.Deployment.RampClearance-state.Deployment.RampClearance)<.001f,"Aircraft clearance, ramp width, or step-off geometry lost in network state.");
                Check(ms.Length*SquadNet.RecordsPerPacket+2<24000,"Snapshot batch exceeds packet limit.");
            }
            state.Deployment.Started=Time.time+8;
            using(var ms=new MemoryStream())using(var writer=new BinaryWriter(ms))
            {SquadNet.WriteState(writer,state);ms.Position=0;var copy=SquadNet.ReadState(new BinaryReader(ms));Check(copy.Deployment.Started>Time.time+7.5f,"Queued squad lost its future exit schedule.");}
            state.Deployment.Entry=new Vector3(float.NaN,0,0);bool rejected=false;
            using(var ms=new MemoryStream())using(var writer=new BinaryWriter(ms))
            {SquadNet.WriteState(writer,state);ms.Position=0;try{SquadNet.ReadState(new BinaryReader(ms));}catch(InvalidDataException){rejected=true;}}
            Check(rejected,"Non-finite dismount geometry was accepted.");
        }
        private static bool LateQueueValid(Squad first,Squad second)
        {
            var a=first.Deployment;
            var b=second.Deployment;
            if(a==null)return false;
            if(b==null)return a.RegroupAt>=0f&&second.Mode==SquadMode.Ground;
            var early=a.ReleaseTimes;
            var late=b.ReleaseTimes;
            if(early?.Length!=8||late?.Length!=8||b.GuardSides?.Length!=8)return false;
            float after=Mathf.Max(early),spacing=Plugin.DismountInterval.Value-.01f;
            for(int i=0;i<late.Length;i++)
            {
                if(b.GuardSides[i]!=0||!(late[i]-after>=spacing))return false;
                for(int j=0;j<i;j++)
                    if(!(Mathf.Abs(late[i]-late[j])>=spacing))return false;
            }
            return true;
        }

        private static void CheckCarrierLoss(Squad squad)
        {
            // Unit.ServerDisableUnit is suppressed in Encyclopedia. Only this synchronous
            // offline check needs single-player rules, with no scene change or yield.
            Check(Environment.GetCommandLineArgs().Contains("--infantry-lifecycle-test")&&
                GameManager.gameState==GameState.Encyclopedia,"Carrier test requires the offline test host.");
            var state=AccessTools.Field(typeof(GameManager),"<gameState>k__BackingField");
            Check(state!=null,"Game state backing field unavailable for carrier loss test.");
            try
            {
                state.SetValue(null,GameState.SinglePlayer);
                squad.Deployment.Tick(squad);
            }
            finally{state.SetValue(null,GameState.Encyclopedia);}
        }

        internal static async UniTask RuntimeChecks()
        {
            int index=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            string airframe=Environment.GetCommandLineArgs().Contains("--infantry-ibis-fixture")?"Ibis":"Tarantula";
            var d=Encyclopedia.i.aircraft.First(a=>a.unitName.IndexOf(airframe,StringComparison.OrdinalIgnoreCase)>=0);
            var loadout=new Loadout();bool mounted=false;
            foreach(var set in d.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            {var mount=!mounted&&set.weaponOptions.Contains(Catalog.CargoMounts[index])?Catalog.CargoMounts[index]:null;loadout.WeaponSlots().Add(mount);if(mount!=null)mounted=true;}
            Check(mounted,"Standard eight-member cargo is missing from native Tarantula options.");
            RaycastHit floor;Check(Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out floor,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore),"No fixture ground under Tarantula.");
            var carrier=Spawner.i.SpawnAircraft(null,d.unitPrefab,loadout,1,default(LiveryKey),new Vector3(240,floor.point.y+(airframe=="Ibis"?2.5f:4.7f),0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Dismount fixture",1,1);
            await UniTask.Delay(150);
            try{carrier.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations")||Transport.Fresh(carrier).Length!=1)throw;}
            Check(Transport.Fresh(carrier).Length==1,"Standard native cargo was not mounted.");
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            // This fixture intentionally fixes carrier motion and native landed inputs. It tests
            // deployment integration, not player landing or ramp clearance in a normal mission.
            foreach(var body in carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
            // The native lower ramp is a physical hinged AeroPart, unlike the upper BayDoor.
            foreach(var ramp in Dismount.RampDoors(carrier).OfType<CargoRamp>())
            {var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
            F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
            Vector3 entry,exit;Check(Dismount.TryAnchors(carrier,out entry,out exit),"Native Tarantula ramp anchors not found.");
            foreach(var door in Dismount.RampDoors(carrier))Record("Native ramp door="+door.name+", speed="+F.Get<float>(door,"openSpeed")+", hinge="+F.Get<float>(door,"hingeAngle"));
            Check(Dismount.RampDoors(carrier).Length>0,"No native Tarantula ramp BayDoor found.");
            Record("Native "+airframe+" ramp entry="+entry+", edge="+exit+". Geometry exists; actual open-ramp clearance still needs visual playtest.");
            // This test checks a single guarded queue across both squads.
            DoorRouting.Set(carrier,DoorOperation.Ground,0);
            Transport.SetHotDrop(carrier.persistentID.Id,true);
            var squads=new Squad[2];
            for(int i=0;i<2;i++)
            {
                squads[i]=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,new Vector3(230+i*10,2,-24).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Eight-member dismount "+i,1,true,null).GetComponent<Squad>();
                squads[i].SetMode(SquadMode.Carried,carrier.persistentID.Id,i*8);
                squads[i].Deploy(carrier,false,i);
                Record("Dismount staging "+i+"="+squads[i].transform.position+", carrier="+carrier.transform.position+", ground="+floor.point.y);
                Check(squads[i].Mode==SquadMode.Deploying&&squads[i].AliveCount==8&&squads[i].Vehicle.rb.isKinematic&&!squads[i].Vehicle.enabled,"Deployment activated native vehicle propulsion or lost a member.");
                Check(!GroundMovement.SetDestination(squads[i],Vector3.zero.ToGlobalPosition()),"Ground order moved the controller during dismount.");
                Check(squads[i].Members.All(m=>!squads[i].CanFire(m.Weapon)),"A soldier can fire while exiting the carrier.");
            }
            Check(squads[1].Deployment.BatchId==squads[0].Deployment.BatchId,"Two committed pre-exit squads did not join one aircraft batch.");
            Check(squads.Sum(s=>s.AliveCount)==16,"Two standard squads do not contain 16 soldiers.");
            // Avoid physics changing native landed inputs between checks in the test scene.
            var manifests=squads.Select(team=>team.Deployment).ToArray();
            float start=Time.time;bool sawWalking=false,sawCover=false,sawClear=false,checkedManifest=false,sawGuardFire=false,sawRifleFire=false;int captures=0;
            while((!sawClear||squads.Any(s=>s.Mode==SquadMode.Deploying))&&Time.time-start<40)
            {
                F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
                if(!checkedManifest&&squads.All(s=>s.Deployment!=null&&s.Deployment.Ready))
                {
                    Check(squads.All(s=>s.Deployment.GuardSides.Count(side=>side!=0)==1),"Paired unload did not assign exactly one guard per original squad.");
                    var exits=squads.SelectMany(s=>s.Deployment.ReleaseTimes).OrderBy(t=>t).ToArray();
                    for(int i=1;i<exits.Length;i++)Check(exits[i]-exits[i-1]>=Plugin.DismountInterval.Value-.01f,"Aircraft queue releases two ground passengers together.");
                    Check(squads[0].Deployment.GuardSides.Contains(-1)&&squads[1].Deployment.GuardSides.Contains(1),"Guards are not on opposite sides.");
                    checkedManifest=true;
                }
                foreach(var deployed in squads.Where(s=>s.Mode==SquadMode.Deploying&&s.Deployment!=null))
                {
                    if(Enumerable.Range(0,deployed.Members.Length).Any(i=>deployed.Deployment.Covering(i)))sawCover=true;
                    for(int i=0;i<deployed.Members.Length;i++)
                    {
                        bool guard=deployed.Deployment.Covering(i);var member=deployed.Members[i];
                        if(guard&&deployed.CanFire(member.Weapon)&&member.Weapon.enabled)sawGuardFire=true;
                        if(!deployed.Deployment.Grounded(i))
                            Check(!deployed.CanFire(member.Weapon),"A passenger could fire from inside the carrier or on the ramp.");
                        else if(!guard&&member.Role==Role.Rifle&&deployed.Deployment.Inside(deployed)>0)
                            sawRifleFire|=deployed.CanFire(member.Weapon)&&member.Hitbox.enabled;
                    }
                }
                if(!sawClear&&manifests.Any(d=>d.AirframeClear))
                {
                    sawClear=true;
                    Check(manifests.All(d=>d.AirframeClear&&d.RegroupAt>=0&&Enumerable.Range(0,8).All(d.Outside)),
                        "Shared clearance preceded the last passenger's safe step.");
                    var guards=squads.SelectMany(other=>other.Members).ToArray();
                    for(int i=0;i<guards.Length;i++)for(int j=i+1;j<guards.Length;j++)Check(Vector3.Distance(guards[i].Part.transform.position,guards[j].Part.transform.position)>.8f,"Covering soldiers overlap.");
                    if(Environment.GetCommandLineArgs().Contains("--infantry-dismount-preview"))DismountPreview.Capture(carrier,"covering-"+airframe.ToLowerInvariant());
                }
                if(squads.Any(s=>s.Mode==SquadMode.Deploying&&s.Members.Any(m=>m.Hitbox.enabled)))sawWalking=true;
                if(squads.Any(s=>s.Mode==SquadMode.Deploying&&s.Deployment!=null&&s.Deployment.Ready&&!s.Deployment.AirframeClear))
                    foreach(var ramp in Dismount.RampDoors(carrier).OfType<CargoRamp>())Check(F.Get<float>(ramp,"openTimer")>0,"Physical ramp hold expired while soldiers were dismounting.");
                if(Environment.GetCommandLineArgs().Contains("--infantry-dismount-preview")&&captures<3&&Time.time-start>4+captures*4)
                {
                    foreach(var door in Dismount.RampDoors(carrier))Record("Ramp observation "+captures+": "+door.name+", active="+door.gameObject.activeInHierarchy+", enabled="+door.enabled+", amount="+F.Get<float>(door,"openAmount")+", timer="+F.Get<float>(door,"openTimer")+", angles="+door.transform.localEulerAngles);
                    DismountPreview.Capture(carrier,airframe.ToLowerInvariant()+"-dismount-fixture-"+captures);captures++;
                }
                // Sample after Dismount.Tick has armed the guards for this frame.
                await UniTask.Yield(PlayerLoopTiming.LastUpdate);
            }
            Check(sawWalking&&squads.All(s=>s.Mode==SquadMode.Ground&&s.AliveCount==8&&s.DugIn),"Sequential dismount did not finish with two intact ground squads.");
            Check(checkedManifest&&sawCover&&sawClear&&sawGuardFire&&sawRifleFire,"Missing hot-exit evidence: manifest="+checkedManifest+", cover="+sawCover+", clearance="+sawClear+", guard="+sawGuardFire+", rifle="+sawRifleFire);
            Record("PASS: two opposite guards, a shared ramp queue, early rifle and guard fire, and all passengers outside before clearance.");
            if(Environment.GetCommandLineArgs().Contains("--infantry-dismount-preview"))DismountPreview.Capture(carrier,"regrouped-"+airframe.ToLowerInvariant());
            Check(squads.All(s=>s.Members.All(m=>m.Hitbox.enabled)),"Dismount left soldier hitboxes disabled.");
            Record("PASS: "+airframe+" handed off all 16 soldiers, kept passengers protected until their own exit and retained the kinematic controller.");
            // Late arrivals join the active ramp queue without changing the original guards.
            squads[0].SetMode(SquadMode.Carried,carrier.persistentID.Id,0);squads[0].Deploy(carrier,false,0);
            float lateStart=Time.time;
            while(!squads[0].Deployment.Ready&&Time.time-lateStart<20){F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);await UniTask.Yield();}
            Check(squads[0].Deployment.Ready,"Solo unload never sealed.");
            uint sealedBatch=squads[0].Deployment.BatchId;
            var frozenGuards=(int[])squads[0].Deployment.GuardSides.Clone();
            Check(frozenGuards.Count(side=>side!=0)==2,"A confirmed solo eight-member batch did not assign two guards.");
            squads[1].SetMode(SquadMode.Carried,carrier.persistentID.Id,8);squads[1].Deploy(carrier,false,1);
            Check(squads[1].Deployment!=null&&squads[1].Deployment.BatchId==sealedBatch&&squads[1].Deployment.Ready&&squads[0].Deployment.GuardSides.SequenceEqual(frozenGuards),"Late squad did not join the active aircraft queue with the original guard assignments.");
            while(squads.Any(s=>s.Mode==SquadMode.Deploying)&&Time.time-lateStart<90)
            {
                F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
                if(squads[0].Mode==SquadMode.Deploying)
                {Check(LateQueueValid(squads[0],squads[1]),"Late squad changed the guards or violated ramp spacing.");Check(squads[0].Deployment.GuardSides.SequenceEqual(frozenGuards),"Solo guards changed after a late request.");}
                await UniTask.Yield();
            }
            Check(squads.All(s=>s.Mode==SquadMode.Ground&&s.AliveCount==8),"Late squad did not finish intact.");
            Record("PASS: eight late arrivals queued behind the original eight passengers. Both guards stayed assigned and both squads finished intact.");
            if(Environment.GetCommandLineArgs().Contains("--infantry-blueprinter-test"))
            {
                foreach(var squad in squads)foreach(var member in squad.Members)
                {
                    var skinned=member.Part.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    Check(skinned.Length==1,"Blueprinter did not attach exactly one skinned model to "+member.Role);
                    Check(skinned[0].sharedMaterials.Length==1,"Blueprinter model lost its shared palette material.");
                    var levels=member.Model.LOD.GetLODs();
                    Check(levels.Length==2&&levels[0].renderers.Contains(skinned[0])&&levels[1].renderers.Length>0&&!levels[1].renderers.Contains(skinned[0]),"Detailed soldier did not retain a separate distant LOD.");
                    var animator=member.Part.GetComponentInChildren<Animation>(true);
                    foreach(var clip in new[]{"Idle","Walk","Run","Dismount","Aim","Fire","Crouch","Death","Freefall","Parachute","Land"})Check(animator!=null&&animator[clip]!=null,"Missing Blueprinter animation "+clip);
                }
                Record("PASS: Blueprinter 2.1.1 loaded the custom bundle and attached all 16 role-specific skinned soldiers, one material each, with all eleven animation clips.");
            }
            var fresh=Transport.Fresh(carrier).Single();var oldIds=Squad.Live.Select(s=>s.Vehicle.persistentID.Id).ToArray();
            fresh.Fire(carrier,null,Vector3.zero,F.Get<WeaponStation>(fresh,"weaponStation"),default(GlobalPosition));
            await UniTask.WaitUntil(()=>Squad.Live.Any(s=>!oldIds.Contains(s.Vehicle.persistentID.Id))).Timeout(TimeSpan.FromSeconds(5));
            var newSquad=Squad.Live.Single(s=>!oldIds.Contains(s.Vehicle.persistentID.Id));
            Check(newSquad.SpecIndex==index&&newSquad.Members.Length==8&&newSquad.Mode==SquadMode.Deploying,"Native fresh cargo bypassed eight-member animated deployment.");
            Check(Transport.Fresh(carrier).Length==0,"Native cargo transaction was not consumed.");
            foreach(var prior in squads)Check(new Vector2(newSquad.transform.position.x-prior.transform.position.x,newSquad.transform.position.z-prior.transform.position.z).sqrMagnitude>=42.25f,"Fresh and recovered squads overlap their staging area.");
            float freshStart=Time.time;
            while(newSquad.Mode==SquadMode.Deploying&&Time.time-freshStart<40)
            {F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);await UniTask.Yield();}
            Check(newSquad.Mode==SquadMode.Ground&&newSquad.AliveCount==8&&Squad.Live.Count(s=>!oldIds.Contains(s.Vehicle.persistentID.Id))==1,"Fresh cargo duplicated or failed assembly.");
            Record("PASS: "+airframe+": native MountedUnit.Fire consumed one standard cargo and created exactly one new eight-member squad through animated ramp deployment.");
            var interrupted=squads[0];uint originalId=interrupted.Vehicle.persistentID.Id;
            interrupted.Members[2].Part.TakeDamage(1000,0,1,0,0,PersistentID.None);
            Check(interrupted.AliveCount==7,"Standard squad casualty was not individual.");
            interrupted.SetMode(SquadMode.Carried,carrier.persistentID.Id,0);interrupted.Deploy(carrier,false,0);
            Check(interrupted.Mode==SquadMode.Deploying,"Survivor dismount did not start.");
            F.Set(carrier,"speed",10f);interrupted.Deployment.Tick(interrupted);
            Check(interrupted.Mode==SquadMode.Carried&&interrupted.AliveCount==7&&interrupted.Vehicle.persistentID.Id==originalId,"Pre-exit cancellation did not retain the same seven survivors aboard.");
            F.Set(carrier,"speed",0f);
            interrupted.SetMode(SquadMode.Carried,carrier.persistentID.Id,0);interrupted.Deploy(carrier,false,0);
            // Aircraft.ServerDisableUnit intentionally does nothing in Encyclopedia.
            // Inject its disabled state here; native destruction propagation remains a playtest.
            F.Set(carrier,"disabled",true);CheckCarrierLoss(interrupted);
            Check(interrupted.AliveCount==0&&interrupted.Vehicle.disabled,"Carrier destruction preserved unexited passengers.");
            Record("PASS: standard-squad casualty, pre-exit cancellation retained seven-survivor cargo, identity preservation, dead-turret handling and unexited-passenger handling with an injected carrier-disabled flag.");
        }
    }
}

