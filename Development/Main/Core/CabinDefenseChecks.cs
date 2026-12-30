using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Cysharp.Threading.Tasks;
namespace NOInfantry.Squads
{
    internal sealed partial class CabinDefense
    {
        internal string Readout()=>string.Join(", ",posts.Select(p=>p.Side+"/"+p.Seat+" "+p.Move.ToString("F1")+" open="+p.Open+" "+p.Person?.Soldier.Role+" "+p.Foot.ToString("F2")));
    }
    internal static class CabinDefenseChecks
    {
        private static int hits;
        private static void Hit(Unit __instance, Unit __0)
        {
            if(__instance is Aircraft&&CabinDefense.For((Aircraft)__instance)!=null&&__0&&__0.HQ.Value!=__instance.HQ.Value)hits++;
        }
        private static string Log=>Path.Combine(BepInEx.Paths.GameRootPath,"cabin-validation.txt");
        private static void Note(string message)=>File.AppendAllText(Log,message+"\n");
        private static void Check(bool value,string label)
        {Note((value?"PASS ":"FAIL ")+label);if(!value)throw new Exception(label);}
        internal static async UniTask Run(FactionHQ own,FactionHQ other,float y)
        {
            File.WriteAllText(Log,"NOInfantry "+Plugin.Version+" automated cabin test\n");
            var tap=new HarmonyLib.Harmony("NOInfantry.DoorHitFixture");
            tap.Patch(HarmonyLib.AccessTools.Method(typeof(Unit),"RegisterHit"),prefix:new HarmonyLib.HarmonyMethod(typeof(CabinDefenseChecks),nameof(Hit)));
            int index=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            var names=Encyclopedia.i.aircraft.Any(d=>CompactAirTransport.Vepr(d))?new[]{"Vepr","Ibis","Tarantula"}:new[]{"Ibis","Tarantula"};
            foreach(string name in names)
            {
                Note(name);hits=0;
                bool compact=name=="Vepr";
                var center=new Vector3(compact?0:name=="Ibis"?-600:600,y+25,compact?710:0);
                var a=await MotorbikeChecks057.Carrier(name,index,center,own);
                // The game's physics LOD can turn the frozen aircraft dynamic
                // again when the fixture camera moves away. Constrain the root,
                // leaving the ramp joint and doors fully operational.
                a.rb.constraints=RigidbodyConstraints.FreezeAll;
                a.SetGear(false);
                foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>())
                {
                    var body=F.Get<AeroPart>(ramp,"rampPart").rb;
                    body.isKinematic=false;body.useGravity=true;
                }
                var cargo=Transport.Fresh(a).Single();var passengers=cargo.GetComponent<CabinPassengers>();
                passengers.Ensure(true);
                var template=cargo.definition.unitPrefab.GetComponent<Squad>();
                Check(template.Members.Count(m=>CabinDefense.Personal(m,true)!=null)==1,"one RPG eligible, AT-145 and MANPADS excluded");
                Unit left=compact?IndirectChecks068.Spawn(index,center+new Vector3(-120,-24.94f,0),other).Vehicle:
                    IndirectChecks068.Target(center+new Vector3(-125,-23,0),other);
                var right=IndirectChecks068.Spawn(index,center+new Vector3(150,-24.94f,0),other).Vehicle;
                var rear=IndirectChecks068.Spawn(index,center+new Vector3(0,-24.94f,-180),other).Vehicle;
                var targets=new[]{left,right,rear};
                foreach(var target in targets)IndirectChecks068.Observe(own,target);
                await UniTask.Delay(900);
                Check(CabinDefense.For(a)==null&&!a.gearDeployed,"gear up inhibits gunners");
                a.SetGear(true);
                var until=Time.time+10f;float next=0;CabinDefense watch=null;
                while(Time.time<until)
                {
                    foreach(var target in targets)if(target&&!target.disabled)IndirectChecks068.Observe(own,target);
                    await UniTask.Delay(230);
                    watch=CabinDefense.For(a);
                    if(next<Time.time)
                    {
                        next=Time.time+1;
                        Note($"gear={a.gearDeployed} crew={watch?.Readout()} bullets={watch?.Bullets} RPG={watch?.Rockets}");
                    }
                    if(watch!=null&&watch.Bullets>=5&&(compact||watch.Rockets>0)&&Time.time>until-5)break;
                }
                Check(watch!=null&&watch.Count==(compact?1:4),compact?"port only":"occupied both sides and two ramp posts");
                Check(Transport.Fresh(a).Single()==cargo,"mount retained");
                var at=a.transform.TransformPoint(new Vector3(0,Cabin.For(a).Floor+1.1f,0));
                EquipmentChecks088.Capture("gunners-"+name+".png",at,a.transform.TransformVector(new Vector3(-9,.65f,-4)),57);
                Check(watch.Bullets>0,"native bullets fired");
                Check(hits>0,"Native hostile hit registrations: "+hits);
                EquipmentChecks088.Capture("ramp-"+name+".png",a.transform.TransformPoint(new Vector3(0,Cabin.For(a).Floor+1.05f,Cabin.For(a).Rear)),a.transform.TransformVector(new Vector3(.3f,-.2f,-8)),43);
                if(!compact)Check(watch.Rockets>0,"RPG launched");
                var spent=cargo.GetComponent<CabinExpenditure>();
                Check(spent&&spent.spent.Sum()==watch.Bullets+watch.Rockets,"real expenditure attributed to passengers");
                a.SetGear(false);await UniTask.Delay(450);
                Check(CabinDefense.For(a)==null&&!TransportReadiness.Ordered(a),"stand down without changing readiness");
                var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,(center+Vector3.up*20).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Cabin check",1,true,null).GetComponent<Squad>();
                squad.Vehicle.HQ.Value=own;squad.Initialize();
                squad.SetMode(SquadMode.Carried,a.persistentID.Id,0);
                int Total()=>squad.Members.Sum(m=>SquadSupply.GunAmmo((Gun)m.Weapon)+ShortAT.Remaining(m.Secondary));
                int before=Total();
                passengers.Transfer(squad);
                Check(Total()==before-watch.Bullets-watch.Rockets,"ammo survives handoff");
                cargo.ammo=0;
                squad.HoldFire=true;a.SetGear(true);CabinDefense.Alert(a,left);
                await UniTask.Delay(900);
                Check(CabinDefense.For(a)==null,"recovered squad HOLD FIRE respected");
                squad.HoldFire=false;CabinDefense.Alert(a,right);
                await UniTask.Delay(1300);
                Check(CabinDefense.For(a)!=null,"picked-up squad responds to attack");
                if(!compact)
                {
                    // This fixture holds the aircraft body fixed and disables the
                    // native altimeter. Supply the actual height over the platform.
                    F.Set(a,"radarAlt",a.transform.position.y-y);
                    DoorRouting.Set(a,DoorOperation.Rope,3);
                    Note("Hover "+a.transform.position+" floor "+y+" radar "+a.radarAlt);
                    AirDrop.Begin(squad,a,true);
                    await UniTask.Delay(320);
                    Check(CabinDefense.For(a)==null&&squad.Mode==SquadMode.Paradropping,"insertion takes priority");
                }
                a.SetGear(false);
            }
            tap.UnpatchSelf();Note("PASS all cabin checks");
        }
    }
}
