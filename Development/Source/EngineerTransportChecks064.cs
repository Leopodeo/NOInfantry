using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class EngineerTransportChecks064
    {
        private static string path;
        private static void Check(bool ok,string text){if(!ok)throw new Exception("Engineer064: "+text);}
        private static void Record(string text){File.AppendAllText(path,text+"\n");Plugin.Log.LogInfo("ENGINEER064 "+text);}
        private static async UniTask WaitFor(Squad team,Aircraft carrier,SquadMode mode,float seconds)
        {
            float until=Time.time+seconds;
            while(team.Mode!=mode&&Time.time<until){TransportOverhaulChecks.Landed(carrier);await UniTask.Yield();}
            Check(team.Mode==mode,"Expected "+mode+", got "+team.Mode+" for "+carrier.definition.unitName);
        }
        internal static async UniTask Run(FactionHQ own,float y)
        {
            path=Path.Combine(BepInEx.Paths.GameRootPath,"engineer064.txt");File.WriteAllText(path,"Focused actual engineer cargo, twelve-person unload, pickup and redeployment. Ordinary terrain/remote acceptance separate.\n");
            foreach(string name in new[]{"Ibis","Tarantula"})
            {
                var a=await MotorbikeChecks057.Carrier(name,21,new Vector3(name=="Ibis"?-200:200,y+(name=="Ibis"?2.5f:4.7f),0),own);
                TransportOverhaulChecks.Landed(a);DoorRouting.Set(a,DoorOperation.Ground,0);DoorRouting.Set(a,DoorOperation.Pickup,0);
                foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
                var cargo=Transport.Fresh(a).Single();cargo.GetComponent<CabinPassengers>().Ensure(true);await UniTask.Delay(100);
                var before=Squad.Live.ToArray();string result=InfantryManifest.ReleaseFresh(a,cargo,Insertion.Ground);
                var team=Squad.Live.Single(s=>s!=null&&!before.Contains(s)&&SupportTeams.Engineer(s.Spec));team.HoldFire=true;
                Check(team.Mode==SquadMode.Deploying&&team.Deployment!=null&&team.Deployment.BatchId!=0,"Fresh unloading stopped before registering its exit sequence: "+result);
                Check(team.Members.Length==12&&team.Members.All(m=>m.Secondary is ConstructionSupplies&&m.SecondaryTurret==null),"Engineer equipment does not exercise the non-turret path");
                await WaitFor(team,a,SquadMode.Ground,75);NavigationPolicy.Hold(team);
                Check(team.AliveCount==12&&SupportTeams.Materials(team)==480&&cargo.ammo==0,"Fresh unloading lost crew/materials or kept duplicate cargo");
                Vector3 inside,outside,foot;Check(DoorRouting.Geometry(a,0,true,out inside,out outside,out foot,team.Vehicle),"Ramp geometry disappeared");
                Check(team.Members.All(m=>Vector3.Dot(m.Part.transform.position-outside,a.transform.forward)<-.3f),"A member still remains inside the aircraft despite ground state");
                Record("PASS "+name+" native fresh cargo: all12 engineers physically leave ramp and regroup,480 supplies, cargo consumed, no secondary-turret exception.");
                if(name!="Ibis")continue;
                uint id=team.Vehicle.persistentID.Id;Check(SupportTeams.Spend(team,120),"Failed to prepare finite-material persistence check");
                Check(Embark.Begin(team,a),"Engineer pickup refused");await WaitFor(team,a,SquadMode.Carried,65);
                Check(team.AliveCount==12&&SupportTeams.Materials(team)==360&&Transport.SeatsUsed(a)==12,"Boarding lost crew/materials or duplicated seats");
                Check(team.Members.All(m=>!m.Secondary.enabled),"Supplies mode gating lost during carriage");
                RecoveredCargo.Sync();var recovered=a.GetComponentsInChildren<RecoveredCargo>(true).Single(c=>c.Squad==team);Check(recovered.GetAmmoTotal()==1,"Recovered engineers absent from native cargo selector");
                result=RecoveredCargo.Release(a,id);Check(team.Mode==SquadMode.Deploying&&team.Deployment.BatchId!=0,"Recovered engineer deployment interrupted: "+result);
                await WaitFor(team,a,SquadMode.Ground,75);NavigationPolicy.Hold(team);
                Check(team.Vehicle.persistentID.Id==id&&team.AliveCount==12&&SupportTeams.Materials(team)==360&&recovered.GetAmmoTotal()==0&&Transport.SeatsUsed(a)==0,"Redeployment corrupts identity/materials/cargo");
                Check(team.Members.All(m=>m.Secondary.enabled)&&team.Members.All(m=>Vector3.Dot(m.Part.transform.position-outside,a.transform.forward)<-.3f),"Recovered passengers did not leave/restore ground inventory state");
                Record("PASS Ibis actual pickup/native recovered cargo/redeployment: same12-member identity,360 remaining supplies, all outside and no passenger duplication.");
            }
        }
    }
}
