using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class CombatManeuverChecks
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath,"combat-maneuver.txt");
        private static void Check(bool state,string text)
        {if(!state)throw new InvalidOperationException(text);}
        private static void Pass(string text)=>File.AppendAllText(Report,"PASS: "+text+"\n");
        private static async UniTask WaitFor(Func<bool> ready,string text,float limit=5f)
        {
            float until=Time.realtimeSinceStartup+limit;
            while(!ready()&&Time.realtimeSinceStartup<until)await UniTask.Yield();
            Check(ready(),text);
        }

        private static void HitTwice(Squad squad,Unit enemy)
        {
            var part=squad.Members[0].Part;
            for(int i=0;i<2;i++)part.TakeDamage(2f,0f,1f,0f,0f,enemy.persistentID);
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ other,float y)
        {
            File.WriteAllText(Report,"Native pressure, prone, split flank, and city approach.\n");
            int rifles=Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD");
            var at=new Vector3(65f,y+.05f,0f);
            var held=IndirectChecks068.Spawn(rifles,at,own);
            var hostile=IndirectChecks068.Spawn(rifles,at+Vector3.forward*95f,other);
            await UniTask.Delay(160);
            foreach(var main in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))main.tag="Untagged";
            var observer=new GameObject("Combat stance observer").AddComponent<Camera>();
            observer.tag="MainCamera";observer.depth=100;
            observer.transform.position=at+new Vector3(4f,2.1f,4f);
            observer.transform.LookAt(at+Vector3.up*.6f);
            // The camera can change after the spawn frame. Let the normal LOD budget
            // materialize each rig before measuring the response to a hit.
            Transform Body(Member m)=>m.Part.transform.Find("Blueprinter soldier visual");
            await WaitFor(()=>held.Members.All(m=>Body(m)!=null),
                "The close combat observer never received all soldier rigs.",12f);
            var foot=held.Members[0].Part.transform.position;
            HitTwice(held,hostile.Vehicle);
            await WaitFor(()=>held.Combat.ProneMask!=0,"Repeated hostile hits did not lower stationary infantry.");
            var prone=held.Members.First(m=>m.CombatProne);
            Check(prone.Hitbox.direction==2&&prone.Turret.transform.localPosition.y<.5f&&
                !held.HasDestination&&Vector3.Distance(held.Members[0].Part.transform.position,foot)<.2f,
                "Prone did not lower the native hitbox and muzzle while retaining HOLD.");
            var visual=Body(prone);
            Check(visual!=null,"The prone member lost its visible rig after taking damage.");
            // The authored animation rotates bones under an upright root. Verify
            // the actual head height and prone clip while the hitbox is still low.
            var head=visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Head");
            var sequence=visual.GetComponentInChildren<Animation>();
            Check(head!=null&&sequence!=null,"Missing animated head on close soldier rig.");
            float HeadHeight()=>head.position.y-prone.Part.transform.position.y;
            await WaitFor(()=>prone.CombatProne&&sequence.IsPlaying("Prone")&&HeadHeight()>.28f&&HeadHeight()<.83f,
                "The rig never reached a live supported prone pose during pressure.");
            File.AppendAllText(Report,$"Prone head height {HeadHeight():F3} m during actual pressure.\n");
            EquipmentChecks088.Capture("urban031-pressure-prone.png",prone.Part.transform.position+Vector3.up*.29f,
                prone.Part.transform.right*1.94f+prone.Part.transform.forward*.71f+Vector3.up*.56f,51);
            var order=held.transform.position.ToGlobalPosition()+Vector3.right*35f;
            Check(GroundMovement.SetDestination(held,order,true)&&!prone.CombatProne&&prone.Hitbox.direction==1&&
                prone.Turret.transform.localPosition.y>1.1f,"A manual move did not immediately restore the upright weapon and hitbox.");
            Pass("Native hits put HOLD infantry prone with a lowered weapon, collision capsule and rendered body. Manual movement restored upright stance.");

            // Do not let a still-live unit from the prone exercise renew
            // pressure in the independent regroup exercise.
            hostile.Vehicle.DisableUnit();
            var mover=IndirectChecks068.Spawn(rifles,new Vector3(-85f,y+.04f,0f),own);
            var threat=IndirectChecks068.Spawn(rifles,new Vector3(-85f,y+.04f,110f),other);
            await UniTask.Delay(160);
            mover.AutonomousObjectives=true;
            var destination=mover.transform.position.ToGlobalPosition()+Vector3.forward*200f;
            var commands=mover.GetComponent<UnitCommand>();
            Check(commands!=null&&NativeDestinationApi.TrySend(commands,destination,null)&&
                mover.HasDestination&&mover.Destination==destination&&commands.GetCommandCached().position==destination,
                $"Native objective failed to start. Active={mover.HasDestination} goal={mover.Destination} expected={destination}.");
            HitTwice(mover,threat.Vehicle);
            Check(mover.Combat.FlankMask==0,"A flank started against an unreported enemy.");
            IndirectChecks068.Observe(own,threat.Vehicle);
            var starts=mover.Members.Select(m=>m.Part.transform.position).ToArray();
            await WaitFor(()=>mover.Combat.FlankMask!=0,"No split flank formed against the reported squad.",5f);
            ushort mask=mover.Combat.FlankMask;
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            using(var reader=new BinaryReader(stream))
            {
                SquadNet.WriteState(writer,SquadState.Capture(mover));stream.Position=0;
                var decoded=SquadNet.ReadState(reader);
                Check(decoded.Flanking==mask&&decoded.CombatCover==mover.Combat.CoverOffset&&stream.Position==stream.Length,
                    "Squad snapshot lost the split flank.");
            }
            await WaitFor(()=>mover.Members.Select((m,i)=>(mask&(1<<i))!=0&&Vector3.Distance(m.Part.transform.position,starts[i])>2.5f).Any(b=>b),
                "The maneuver team never moved around the target.");
            Check(mover.Members.Select((m,i)=>(mask&(1<<i))!=0||Vector3.Distance(m.Part.transform.position,starts[i])<1.6f).All(b=>b)&&
                mover.Destination==destination,"The covering soldiers moved with the flank or lost the original waypoint.");
            threat.Vehicle.DisableUnit();
            await WaitFor(()=>mover.Combat.Returning,"The flank did not start returning after the enemy was defeated.");
            float began=Time.time,real=Time.realtimeSinceStartup;
            while(mover.Combat.FlankMask!=0&&Time.time-began<8f&&Time.realtimeSinceStartup-real<18f)
                await UniTask.Yield();
            float maxGap=0f;
            for(int i=0;i<mover.Members.Length;i++)
                if((mask&(1<<i))!=0)
                    maxGap=Mathf.Max(maxGap,Vector3.Distance(starts[i],mover.Members[i].Part.transform.position));
            File.AppendAllText(Report,$"Regroup mask={mask} remaining={mover.Combat.FlankMask} game={Time.time-began:F2}s real={Time.realtimeSinceStartup-real:F2}s farthest={maxGap:F2} m.\n");
            Check(mover.Combat.FlankMask==0&&Time.time-began<7f&&maxGap<1.10f,
                "The moving group did not return on foot before the recovery deadline.");
            Check(mover.HasDestination&&mover.Destination==destination,$"The original route was lost after the flank. Active={mover.HasDestination}, order={mover.Destination}, expected={destination}, mode={mover.Mode}, blocked={mover.BlockedRetryAt}, autonomous={mover.AutonomousObjectives}, root={mover.transform.position:F2}.");
            // Exercise the real low-frequency vehicle update even when this test
            // happens to finish between two native callbacks.
            var obstacleTick=HarmonyLib.AccessTools.Method(typeof(GroundVehicle),"CheckObstacles");
            Check(obstacleTick!=null,"The vehicle update used by the route regression was not found.");
            obstacleTick.Invoke(mover.Vehicle,null);
            var resumeFrom=mover.transform.position.ToGlobalPosition();
            await WaitFor(()=>mover.WalkingSpeed>.2f&&ParaFlight.Horizontal(mover.transform.position.ToGlobalPosition()-resumeFrom).sqrMagnitude>1f,
                "The controller retained its order but did not advance after regrouping.",10f);
            File.AppendAllText(Report,$"After regroup active={mover.HasDestination} destination={mover.Destination} requested={destination} cached={commands.GetCommandCached().position} pending={mover.PendingObjective} cover={mover.Combat.WalkingToCover} engagement={mover.Engagement!=null} attacker={mover.Combat.Attacker?.name} displacement={mover.transform.position.ToGlobalPosition()-resumeFrom}.\n");
            var advance=mover.transform.position.ToGlobalPosition()-resumeFrom;
            Check(mover.HasDestination&&mover.Destination==destination&&commands.GetCommandCached().position==destination&&
                mover.HasPendingObjective&&mover.PendingObjective==destination&&advance.z>.85f,
                "Regroup changed the resumed objective or the squad walked away.");
            var revised=destination+Vector3.right*35f;
            Check(NativeDestinationApi.TrySend(commands,revised,null)&&mover.Destination==revised&&
                mover.PendingObjective==revised&&commands.GetCommandCached().position==revised,
                "A later explicit objective could not replace the resumed order.");
            Pass("Only part of an autonomous squad moved, covering members stayed and every returning member walked back before the recovery deadline. The original order resumed after regroup and the network record preserved the maneuver.");

            var travelers=IndirectChecks068.Spawn(rifles,new Vector3(310f,y+.04f,0f),own);
            var lone=IndirectChecks068.Spawn(rifles,new Vector3(310f,y+.04f,128f),other);
            // The server can detect both targets during the same physics tick.
            // Isolate this check from the next one by spawning the vehicle later.
            await UniTask.Delay(160);
            travelers.AutonomousObjectives=true;
            foreach(var member in travelers.Members)
            {F.Set(member.Weapon,"bulletsLoaded",12);member.Weapon.ammo=12;}
            var trek=travelers.transform.position.ToGlobalPosition()+Vector3.forward*345f;
            Check(GroundMovement.SetDestination(travelers,trek),"The route fixture could not issue its objective.");
            IndirectChecks068.Observe(own,lone.Vehicle);
            var original=travelers.transform.position.ToGlobalPosition();
            travelers.ThreatDetour.Clear();
            int armed=travelers.Members.Count(m=>m.Weapon is Gun g&&SquadSupply.GunAmmo(g)>0);
            var known=NativeContacts.For(own).Where(u=>u is GroundVehicle&&!u.disabled&&
                ParaFlight.Horizontal(u.transform.position-lone.transform.position).sqrMagnitude<105f*105f).ToArray();
            File.AppendAllText(Report,$"Isolated infantry case: armed={armed}, opposing={lone.AliveCount}, nearby reports={known.Length}.\n");
            Check(armed==lone.AliveCount&&armed>0&&known.Length==1&&known[0]==lone.Vehicle,
                "The equal-strength route test was not isolated.");
            Check(!travelers.ThreatDetour.Guide(travelers,trek,out _,out _)&&travelers.Destination==trek,
                "An even infantry match provoked an unnecessary detour.");
            lone.Vehicle.DisableUnit();

            var tank=IndirectChecks068.Target(new Vector3(310f,y+.04f,128f),other);
            await UniTask.Delay(160);
            bool alreadyVisible=NativeContacts.KnownEnemy(own,tank);
            File.AppendAllText(Report,$"Vehicle automatically reported during spawn delay={alreadyVisible}.\n");
            // Establish the two report states in the same frame so a real
            // sensor has no opportunity to republish between set and assert.
            own.trackingDatabase.Remove(tank.persistentID);
            NativeContacts.Reset();
            travelers.ThreatDetour.Clear();
            Check(!NativeContacts.KnownEnemy(own,tank)&&!NativeContacts.For(own).Contains(tank),
                "Vehicle remained in the test report database.");
            Check(!travelers.ThreatDetour.Guide(travelers,trek,out _,out _)&&travelers.Destination==trek,
                "An unreported vehicle changed the route.");
            IndirectChecks068.Observe(own,tank);
            Check(NativeContacts.KnownEnemy(own,tank)&&NativeContacts.For(own).Contains(tank),
                "The test vehicle was not reported.");
            await WaitFor(()=>travelers.ThreatDetour.Active,"An infantry squad without anti-armor did not avoid a reported armored vehicle.",7f);
            float limit=Time.realtimeSinceStartup+13f;
            while(Mathf.Abs((travelers.transform.position.ToGlobalPosition()-original).x)<=5f&&Time.realtimeSinceStartup<limit)
                await UniTask.Yield();
            Check(Mathf.Abs((travelers.transform.position.ToGlobalPosition()-original).x)>5f,
                $"The mover did not follow the detour. Active={travelers.ThreatDetour.Active}, speed={travelers.WalkingSpeed:F1}, route={travelers.HasDestination}, blocked={travelers.BlockedRetryAt:F2}, progress={(travelers.transform.position.ToGlobalPosition()-original):F1}.");
            Check(travelers.Destination==trek&&travelers.HasDestination,"A tactical detour replaced the squad's original objective.");
            // A direct order supersedes an autonomous bypass even while
            // the reported vehicle is still alive. Reissue the undisturbed
            // autonomous objective to check removal of a defeated contact too.
            Check(GroundMovement.SetDestination(travelers,trek,true)&&travelers.ManualDestination&&
                !travelers.ThreatDetour.Guide(travelers,trek,out _,out _)&&!travelers.ThreatDetour.Active,
                "A manual movement order did not replace the detour.");
            travelers.AutonomousObjectives=true;
            Check(GroundMovement.SetDestination(travelers,trek),"The objective did not resume.");
            IndirectChecks068.Observe(own,tank);
            Check(travelers.ThreatDetour.Guide(travelers,trek,out _,out _),"A reported obstacle no longer produced a bypass.");
            tank.DisableUnit();
            await WaitFor(()=>!travelers.ThreatDetour.Active,"A dead route threat kept its detour active.");
            Pass("An equal rifle team and an unreported vehicle left the route intact. A reported vehicle triggered a detour that preserved the objective. Manual movement overrode the detour and a new objective dropped the bypass when the vehicle was disabled.");
            var street=UrbanShelterChecks716.FindStreet(Catalog.Specs[rifles].Members.Length);
            var city=IndirectChecks068.Spawn(rifles,street,own);
            var streetEnemy=IndirectChecks068.Spawn(rifles,street+Vector3.forward*45f,other);
            await UniTask.Delay(180);
            city.AutonomousObjectives=true;
            HitTwice(city,streetEnemy.Vehicle);
            bool triedEntry=false, sawPressure=false, foundFacade=false, couldMove=false;
            float until=Time.realtimeSinceStartup+13f;
            while(!city.CombatShelter&&Time.realtimeSinceStartup<until)
            {
                triedEntry|=UrbanShelter.IsApproaching(city);
                sawPressure|=city.Combat.UnderFire;
                couldMove|=InfantryCombat.CanMove(city);
                foundFacade|=UrbanShelter.TryFind(city.transform.position,city.Members.Length,out _,out _);
                await UniTask.Yield();
            }
            Check(city.CombatShelter,$"Combat building failed: pressure={sawPressure}, legal={couldMove}, facade={foundFacade}, approach={triedEntry}, auto={Plugin.AutoUrbanShelter.Value}, at={city.transform.position:F2}, inside={city.ShelterSlots!=null}.");
            Check(triedEntry,"City shelter skipped the exterior approach.");
            Check(city.ShelterSlots!=null&&UrbanShelter.IsCityBuilding(city.ShelterBuilding),
                "Combat shelter did not use validated native scenery.");
            var away=street.ToGlobalPosition()+Vector3.right*25f;
            Check(GroundMovement.SetDestination(city,away,true)&&city.ShelterSlots==null&&city.ManualDestination,
                "An explicit order did not make combat shelter release the squad.");
            Pass("A squad under fire occupied validated stock city scenery and left it on an explicit movement order.");
        }
    }
}
