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
            var foot=held.Members[0].Part.transform.position;
            HitTwice(held,hostile.Vehicle);
            await WaitFor(()=>held.Combat.ProneMask!=0,"Repeated hostile hits did not lower stationary infantry.");
            var prone=held.Members.First(m=>m.CombatProne);
            Check(prone.Hitbox.direction==2&&prone.Turret.transform.localPosition.y<.5f&&
                !held.HasDestination&&Vector3.Distance(held.Members[0].Part.transform.position,foot)<.2f,
                "Prone did not lower the native hitbox and muzzle while retaining HOLD.");
            var visual=prone.Part.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Blueprinter soldier visual");
            await WaitFor(()=>Mathf.Abs(Vector3.Dot(visual.up,Vector3.up))<.55f,
                "The visible soldier remained upright while the native capsule was prone.");
            var order=held.transform.position.ToGlobalPosition()+Vector3.right*35f;
            Check(GroundMovement.SetDestination(held,order,true)&&!prone.CombatProne&&prone.Hitbox.direction==1&&
                prone.Turret.transform.localPosition.y>1.1f,"A manual move did not immediately restore the upright weapon and hitbox.");
            Pass("Native hits put HOLD infantry prone with a lowered weapon, collision capsule and rendered body. Manual movement restored upright stance.");

            var mover=IndirectChecks068.Spawn(rifles,new Vector3(-85f,y+.04f,0f),own);
            var threat=IndirectChecks068.Spawn(rifles,new Vector3(-85f,y+.04f,110f),other);
            await UniTask.Delay(160);
            mover.AutonomousObjectives=true;
            var destination=mover.transform.position.ToGlobalPosition()+Vector3.forward*200f;
            Check(GroundMovement.SetDestination(mover,destination),"Autonomous order failed to start.");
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
            await WaitFor(()=>mover.Combat.FlankMask==0,"The flank did not finish regrouping.",9f);
            Check(mover.HasDestination&&mover.Destination==destination,$"The original route was lost after the flank. Active={mover.HasDestination}, order={mover.Destination}, expected={destination}, mode={mover.Mode}, blocked={mover.BlockedRetryAt}, autonomous={mover.AutonomousObjectives}, root={mover.transform.position:F2}.");
            Pass("Only part of an autonomous squad moved, the covering members stayed, and the original order resumed after regroup. The network record preserved the maneuver.");

            var travelers=IndirectChecks068.Spawn(rifles,new Vector3(310f,y+.04f,0f),own);
            var lone=IndirectChecks068.Spawn(rifles,new Vector3(310f,y+.04f,128f),other);
            var tank=IndirectChecks068.Target(new Vector3(310f,y+.04f,128f),other);
            await UniTask.Delay(160);
            travelers.AutonomousObjectives=true;
            foreach(var member in travelers.Members)
            {F.Set(member.Weapon,"bulletsLoaded",12);member.Weapon.ammo=12;}
            var trek=travelers.transform.position.ToGlobalPosition()+Vector3.forward*345f;
            Check(GroundMovement.SetDestination(travelers,trek),"The route fixture could not issue its objective.");
            IndirectChecks068.Observe(own,lone.Vehicle);
            var original=travelers.transform.position.ToGlobalPosition();
            travelers.ThreatDetour.Clear();
            Check(!travelers.ThreatDetour.Guide(travelers,trek,out _,out _),"An even infantry match provoked an unnecessary detour.");
            lone.Vehicle.DisableUnit();
            travelers.ThreatDetour.Clear();
            Check(!travelers.ThreatDetour.Guide(travelers,trek,out _,out _),"An unreported tank changed the route.");
            IndirectChecks068.Observe(own,tank);
            await WaitFor(()=>travelers.ThreatDetour.Active,"An infantry squad without anti-armor did not avoid a reported armored vehicle.",7f);
            float limit=Time.realtimeSinceStartup+13f;
            while(Mathf.Abs((travelers.transform.position.ToGlobalPosition()-original).x)<=5f&&Time.realtimeSinceStartup<limit)
                await UniTask.Yield();
            Check(Mathf.Abs((travelers.transform.position.ToGlobalPosition()-original).x)>5f,
                $"The mover did not follow the detour. Active={travelers.ThreatDetour.Active}, speed={travelers.WalkingSpeed:F1}, route={travelers.HasDestination}, blocked={travelers.BlockedRetryAt:F2}, progress={(travelers.transform.position.ToGlobalPosition()-original):F1}.");
            Check(travelers.Destination==trek&&travelers.HasDestination,"A tactical detour replaced the squad's original objective.");
            tank.DisableUnit();
            await WaitFor(()=>!travelers.ThreatDetour.Active,"A dead route threat kept its detour active.");
            Pass("A manageable rifle team and an unreported tank did not alter a route. Reported armor without a suitable counter caused a reachable detour and the original objective remained active.");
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
