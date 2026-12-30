using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Explicit offline-host regression fixture. Native landing inputs are fixed;
    // this is not a normal pilot landing, moving-deck or remote-peer acceptance.
    internal static class DismountChecks
    {
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        private static void Record(string text)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"dismount-validation.txt"),text+"\n");Plugin.Log.LogInfo("DISMOUNT "+text);}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"dismount-validation.txt"),"0.5.2 native controlled departure/clearance/casualty regression; not normal flight or multiplayer acceptance.\n");
            float previousTempo=Plugin.DeploymentTempo.Value;
            try
            {
            var probe=Environment.GetCommandLineArgs().Contains("--infantry-ground-motion")?new GameObject("Ground motion probe").AddComponent<GroundMotionProbe>():null;
            if(probe!=null){File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"ground-motion.txt"),"Ground continuous motion probe\n");Plugin.DeploymentTempo.Value=1.401408f;}
            string name=Environment.GetCommandLineArgs().Contains("--infantry-ibis-fixture")?"Ibis":"Tarantula";
            var definition=Encyclopedia.i.aircraft.First(a=>a.unitName.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0);
            RaycastHit floor;Check(Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out floor,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"Missing departure terrain.");
            var loadout=new Loadout();foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),(floor.point+Vector3.up*(name=="Ibis"?2.5f:4.7f)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Departure fixture",1,1);
            await UniTask.Delay(150);
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            foreach(var body in carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
            foreach(var ramp in Dismount.RampDoors(carrier).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
            F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
            var squads=new Squad[2];var ids=new uint[2];
            for(int i=0;i<2;i++)
            {
                squads[i]=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(floor.point+new Vector3(-6+i*12,.2f,-24)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Departure squad "+i,1,true,null).GetComponent<Squad>();
                ids[i]=squads[i].Vehicle.persistentID.Id;
                squads[i].SetMode(SquadMode.Carried,carrier.persistentID.Id,i*8);squads[i].Deploy(carrier,false,i);
            }
            var manifests=squads.Select(s=>s.Deployment).ToArray();
            float start=Time.time;bool departed=false,early=false;Vector3[] roots=null;
            while((!departed||squads.Any(s=>s.Mode==SquadMode.Deploying))&&Time.time-start<55)
            {
                F.Set(carrier,"radarAlt",departed?30f:0f);F.Set(carrier,"speed",departed?12f:0f);
                foreach(var squad in squads.Where(s=>s.Mode==SquadMode.Deploying&&s.Deployment.Ready))
                {
                    var d=squad.Deployment;
                    for(int i=0;i<squad.Members.Length;i++)
                    {
                        var member=squad.Members[i];
                        if(!d.Outside(i))
                        {
                            Check(!Dismount.OnFoot(squad,i)&&!squad.CanFire(member.Weapon),"An inside passenger acquired ground control or a live trigger.");
                            continue;
                        }
                        Check(Dismount.OnFoot(squad,i)&&member.Hitbox.enabled,"An outside soldier remained in cabin protection.");
                        Check(Vector3.Angle(member.Part.transform.up,Vector3.up)<.1f,"Ramp walking tilted the soldier's body instead of its foot path.");
                        if(d.Inside(squad)>0&&member.Role==Role.Rifle&&squad.CanFire(member.Weapon))early=true;
                    }
                }
                if(!departed&&manifests.All(d=>d!=null&&d.AirframeClear))
                {
                    Check(manifests.All(d=>Enumerable.Range(0,8).All(i=>d.Outside(i))),"All-clear was published with passengers still inside.");
                    Check(manifests.All(d=>d.BatchId==manifests[0].BatchId&&d.GuardSides.Count(side=>side!=0)==0),"Departure changed committed two-squad guard ownership.");
                    Check(Transport.SeatsUsed(carrier)==0,"Aircraft still carries cleared passengers.");
                    roots=squads.Select(s=>s.transform.position).ToArray();
                    var feet=squads.SelectMany(s=>s.Members).Select(m=>m.Part.transform.position).ToArray();
                    RepairChecks.MoveAircraft(carrier,Vector3.up*30);F.Set(carrier,"radarAlt",30f);F.Set(carrier,"speed",12f);departed=true;
                    foreach(var squad in squads)squad.Deployment?.Tick(squad);
                    Check(squads.All(s=>s.Mode==SquadMode.Ground),"All passengers were clear but the squad still waited for formation slots.");
                    Check(squads.SelectMany(s=>s.Members).Select((m,i)=>Vector3.Distance(m.Part.transform.position,feet[i])).All(d=>d<.35f),"Takeoff teleported soldiers after clearance.");
                    // Once clear, even a later loss of the aircraft cannot kill its former passengers.
                    F.Set(carrier,"disabled",true);
                    Record("PASS: "+name+" physical all-clear handed off both squads, with stable feet and IDs, empty cabin and no guards.");
                }
                if(departed)for(int i=0;i<squads.Length;i++)if(squads[i].Mode==SquadMode.Deploying)Check(Vector3.Distance(squads[i].transform.position,roots[i])<.02f,"Ground controller followed the departing aircraft.");
                await UniTask.Yield();
            }
            Check(early,"No rifleman had a live trigger outside while other passengers were still aboard.");
            Check(departed&&squads.All(s=>s.Mode==SquadMode.Ground&&s.AliveCount==8&&!s.Vehicle.enabled&&s.Vehicle.rb.isKinematic),"Departure/later carrier loss interrupted the intact ground squads.");
            Check(squads.Select((s,i)=>s.Vehicle.persistentID.Id==ids[i]).All(v=>v),"Departure replaced squad identities.");
            if(probe!=null)probe.Report();
            Record("PASS: both original eight-member squads regrouped and activated ground readiness after takeoff and injected carrier loss; no native wheeled controller takeover.");

            // Use another native airframe for later cases: an aircraft disabled
            // during the previous case cannot be resurrected by flipping one flag.
            carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),(floor.point+new Vector3(65,name=="Ibis"?2.5f:4.7f,0)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Cancellation fixture",1,1);Transport.SetHotDrop(carrier.persistentID.Id,true);
            await UniTask.Delay(150);
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            foreach(var body in carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
            foreach(var ramp in Dismount.RampDoors(carrier).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
            F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
            var survivor=squads[0];survivor.Members[7].Part.TakeDamage(1000,0,1,0,0,PersistentID.None);
            var gun=(Gun)survivor.Members[0].Weapon;F.Set(gun,"bulletsLoaded",17);F.Set(gun,"magazines",3);
            squads[1].SetMode(SquadMode.Carried,carrier.persistentID.Id,0);
            survivor.SetMode(SquadMode.Carried,carrier.persistentID.Id,0);survivor.Deploy(carrier,false,0);
            var manualExit=survivor.Deployment;
            Check(manualExit.SetManual(survivor,1,true)&&manualExit.Manual(1)&&!manualExit.Grounded(1),"Manual control did not reserve the cabin walker.");
            Check(!manualExit.TryGroundMember(survivor,1,survivor.transform.position+Vector3.right*100f)&&
                !manualExit.SetManual(survivor,7,true),"Remote release or dead passenger accepted.");
            manualExit.SetManual(survivor,1,false);
            Check(!manualExit.Manual(1)&&!manualExit.Grounded(1),"Abandoning manual transit incorrectly released a passenger.");
            F.Set(carrier,"speed",12f);survivor.Deployment.Tick(survivor);
            Check(survivor.Mode==SquadMode.Carried&&survivor.AliveCount==7&&survivor.Vehicle.persistentID.Id==ids[0]&&Transport.SeatsUsed(carrier)==15&&survivor.SeatOffset==8,"Pre-exit cancellation lost/duplicated passengers or overlapped the other squad's seats.");
            Check(F.Get<int>(gun,"bulletsLoaded")==17&&F.Get<int>(gun,"magazines")==3,"Pre-exit cancellation replenished ammunition.");
            Record("PASS: movement before the first exit retained the same seven-survivor cargo identity, ammunition and capacity; eight other passengers stayed aboard and seat ranges did not overlap.");

            F.Set(carrier,"speed",0f);survivor.Deploy(carrier,false,0);start=Time.time;bool guardKilled=false,partialChecked=false;
            while(survivor.Mode==SquadMode.Deploying&&Time.time-start<45)
            {
                F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);var d=survivor.Deployment;
                if(!guardKilled&&d.Ready)
                {
                    int guard=Array.FindIndex(d.GuardSides,side=>side!=0);Check(guard>=0,"Solo unload assigned no guard.");
                    survivor.Members[guard].Part.TakeDamage(1000,0,1,0,0,PersistentID.None);guardKilled=true;
                }
                if(d.Ready&&!partialChecked&&Enumerable.Range(0,8).Any(i=>d.Outside(i)&&survivor.Members[i].Part.hitPoints>0)&&d.Inside(survivor)>0)
                {
                    Check(!d.AirframeClear,"One exited soldier incorrectly cleared the whole aircraft.");partialChecked=true;
                }
                await UniTask.Yield();
            }
            Check(guardKilled&&partialChecked&&survivor.Mode==SquadMode.Ground&&survivor.AliveCount==6,"Guard casualty blocked the outside/regroup barriers or revived a casualty.");
            Record("PASS: a solo guard casualty did not block unloading; partial exit did not clear aircraft; six survivors assembled under the original identity.");
            }
            finally{Plugin.DeploymentTempo.Value=previousTempo;}
        }
    }
}

