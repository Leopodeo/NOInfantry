using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class MotorbikeChecks058
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception("Motor058: "+text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"motor058.txt"),text+"\n");Plugin.Log.LogInfo("MOTOR058 "+text);}
        internal static async UniTask Run(float y,FactionHQ own)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"motor058.txt"),"Focused Ibis four-rider and100km/h native smoke check.\n");
            Check(Catalog.Specs.Length>=17&&Catalog.Specs[15].Key=="MOTORBIKE"&&Catalog.Specs[16].Key=="MOTORBIKE_4"&&Catalog.Specs[15].Members.Length==6&&Catalog.Specs[16].Members.Length==4,"Appended four-rider roster missing");
            foreach(int index in new[]{15,16})
            {
                var squad=Catalog.Definitions[index].unitPrefab.GetComponent<Squad>();
                Check(squad.Members.All(m=>m.Weapon!=null)&&squad.Members.Any(m=>m.Role==Role.AntiTank&&m.Secondary is Gun)&&squad.Members.Any(m=>m.Role==Role.Grenadier&&m.Secondary is Gun)&&squad.Members.Any(m=>m.Role==Role.Demolition&&m.Secondary is DemolitionWeapon),"Assault equipment absent: "+index);
                Check(squad.Members.Single(m=>m.Role==Role.AntiTank).Secondary.GetFullAmmo()==Plugin.AssaultRPGRounds.Value,"Assault RPG budget not applied");
            }
            var a=await MotorbikeChecks057.Carrier("Ibis",16,new Vector3(0,y+2.5f,0),own);TransportOverhaulChecks.Landed(a);
            foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
            Check(Motorbikes.Fits(a,0,4)&&!Motorbikes.Fits(a,0,6),"Ibis size/geometry constraints wrong");
            var cargo=Transport.Fresh(a).Single();cargo.GetComponent<CabinPassengers>().Ensure(true);await UniTask.Delay(100);
            Transport.UpdateMasses();Check(Transport.TrackedCarrierCount==1,"Fresh infantry cargo did not register its carrier");
            Check(cargo.GetComponentsInChildren<BikeRiderVisual>(true).Length==4&&Transport.SeatsUsed(a)==16,"Ibis cargo did not hold four mounted riders/16 spaces");
            var before=Squad.Live.ToArray();var result=InfantryManifest.ReleaseFresh(a,cargo,Insertion.Ground);await UniTask.Delay(100);
            var team=Squad.Live.Single(s=>s!=null&&!before.Contains(s)&&s.SpecIndex==16);float until=Time.time+55;
            while(team.Mode!=SquadMode.Ground&&Time.time<until){TransportOverhaulChecks.Landed(a);await UniTask.Yield();}
            Check(team.Mode==SquadMode.Ground&&team.AliveCount==4&&cargo.ammo==0,"Four-rider Ibis ramp deployment failed: "+result);
            Transport.UpdateMasses();Check(Transport.TrackedCarrierCount==0,"Empty carrier kept background mass maintenance");
            NavigationPolicy.Hold(team);team.HoldFire=true;
            Check(GroundMovement.SetDestination(team,(team.transform.position+Vector3.right*700).ToGlobalPosition(),true),"Bike movement order refused");
            var bike=team.Members[0].Part.transform.Find("Motorbike");
            var tyre=bike.Find("Front spokes");
            var start=tyre.localRotation;
            bool turned=false;
            float maximum=0;until=Time.time+6;
            while(Time.time<until)
            {
                maximum=Mathf.Max(maximum,team.WalkingSpeed);
                if(!turned&&Quaternion.Angle(tyre.localRotation,start)>30f&&team.BikeRiding)
                {
                    turned=true;
                    EquipmentChecks088.Capture("presentation031-ride-field.png",bike.position+Vector3.up*.89f,
                        bike.right*2.00f+Vector3.up*.59f+bike.forward*1.98f,47);
                }
                await UniTask.Yield();
            }
            Check(turned&&team.GetComponents<BikeSound031>().Length==1,"Missing real wheel rotation or shared bike emitter");
            Record("PASS distance-driven tyres and one group emitter.");
            Check(maximum>27f&&maximum<=Motorbikes.MaxSpeed+.1f,"Wrong actual maximum bike speed: "+maximum);
            NavigationPolicy.Hold(team);Motorbikes.Tick(team);Check(!team.BikeRiding,"HOLD dismount changed");
            Transport.UpdateMasses();float emptyMass=a.cockpit.rb.mass;
            team.SetMode(SquadMode.Carried,a.persistentID.Id,0);Cabin.Pose(team,a);Transport.UpdateMasses();
            Check(Transport.TrackedCarrierCount==1&&Mathf.Abs(a.cockpit.rb.mass-emptyMass-840f)<1f,"Recovered riders lost carried mass");
            team.SetMode(SquadMode.Ground,0,0);Transport.UpdateMasses();
            Check(Transport.TrackedCarrierCount==0&&Mathf.Abs(a.cockpit.rb.mass-emptyMass)<1f,"Last passenger mass/maintenance did not clear");
            Record("PASS both assault inventories, Ibis four-rider mounted cargo,16-space accounting, actual ramp release and100km/h native movement; peak_mps="+maximum);
        }
    }
}
