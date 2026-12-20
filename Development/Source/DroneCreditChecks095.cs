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
    internal static class DroneCreditChecks095
    {
        private static Player credited;
        private static Unit scoredTarget;
        private static int credits;

        private static void Check(bool ok,string error)
        {
            if(!ok)throw new InvalidOperationException("DroneCredit095: "+error);
        }

        private static void RecordCredit(Player __0,Unit __1)
        {
            if(__1!=scoredTarget)return;
            credited=__0;
            credits++;
        }

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            var def=Encyclopedia.i.aircraft.First(definition=>Transport.IsIbis(definition));
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            int pylon=Array.FindIndex(sets,set=>set.weaponOptions.Contains(ReconDroneRack.Mount));
            var loadout=LoadoutWeaponSlots.Create(sets.Select((set,i)=>i==pylon?ReconDroneRack.Mount:null).ToList());
            var carrier=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(-650,y+300,-600).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,own,"Attribution fixture Ibis",1,1);
            await UniTask.Delay(140);
            try{carrier.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            carrier.enabled=false;
            TransportOverhaulChecks.Register(carrier);
            carrier.radarAlt=300f;
            foreach(var part in carrier.GetAllParts())
                if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            var playerAircraft=AccessTools.Property(typeof(Player),"Aircraft");
            playerAircraft.SetValue(player,carrier,null);
            var station=carrier.weaponStations.Single(s=>s.WeaponInfo==ReconDroneRack.Mount.info);
            carrier.weaponManager.SetActiveStation(station.Number);
            MenuFlightSafety.AllowFire(false,false);
            carrier.weaponManager.Fire();
            var drone=ReconDrones.For(own).SingleOrDefault();
            Check(drone!=null&&drone.LaunchPilot==player&&drone.Airframe.Aircraft.Player==null,
                $"Native pod fire did not remember the launching pilot on an uncrewed drone. {TransportUI.RecentNotice}");

            var at=new Vector3(300,y+55,-260);
            var center=at.ToGlobalPosition();
            // Start the steering check from an already clear drone.
            drone.Age=2f;
            drone.TubeCarrier=null;
            drone.Position=center;
            drone.Heading=drone.Pitch=drone.Roll=0;
            drone.Speed=drone.CruiseSpeed;
            drone.Velocity=Vector3.forward*drone.Speed;
            drone.DesiredY=center.y;
            drone.NextTerrain=Time.time+10f;
            ReconDrones.Order(own,new[]{drone.Id},(at+Vector3.right*600f).ToGlobalPosition());
            var advance=AccessTools.Method(typeof(ReconDrones),"Advance");
            advance.Invoke(null,new object[]{drone,.08f});
            drone.Airframe.Position(drone,.08f);
            Check(drone.Airframe.transform.forward.x>.02f&&Mathf.Abs(drone.Velocity.x)<.001f,
                "The first sideways movement preceded the rendered turn.");
            advance.Invoke(null,new object[]{drone,.08f});
            drone.Airframe.Position(drone,.08f);
            Check(drone.Velocity.x>0&&drone.Velocity.normalized.x<drone.Airframe.transform.forward.x,
                "The path did not follow the visible turn.");

            // The pilot can land or leave the carrier before the former sortie's drone gets a kill.
            playerAircraft.SetValue(player,null,null);
            var target=IndirectChecks068.Target(new Vector3(300,y+.12f,-40),enemy);
            IndirectChecks068.Observe(own,target);
            drone.Position=center;
            drone.Pitch=drone.Heading=drone.Roll=0;
            drone.Speed=56f;
            drone.Velocity=Vector3.forward*drone.Speed;
            drone.Airframe.Position(drone);
            Check(DroneStrike.Assign(own,drone.Id,target.persistentID.Id).Contains("assigned"),
                "Could not submit the in-game strike.");

            ScoredKill(player,target,out var harmony);
            try
            {
                float score=player.PlayerScore;
                Check(DroneStrike.Advance(drone,at,.045f),"The aligned drone did not begin its approach.");
                drone.Airframe.Position(drone,.045f);
                Check(drone.Airframe.transform.forward.y<-.025f&&Mathf.Abs(drone.Velocity.y)<.001f,
                    "Dive movement started before the displayed nose dipped.");
                var next=drone.Position.ToLocalPosition();
                Check(DroneStrike.Advance(drone,next,.045f)&&drone.Velocity.y<-.01f,
                    "The flight path did not follow the visible dip.");
                float until=Time.time+18f;
                while(!target.disabled&&Time.time<until)await UniTask.Yield();
                await UniTask.Yield();
                Check(target.disabled&&credits==1&&credited==player&&player.PlayerScore>score,
                    $"Native kill credit failed or duplicated. Awards={credits}, score delta={player.PlayerScore-score:F2}.");
                File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"credit095.txt"),
                    $"PASS: native carrier Fire assigns the launching pilot, the drone remains uncrewed, and native kill credit fires once after the player leaves the carrier. Score gain {player.PlayerScore-score:F2}. Banking and dive attitude changed one controller step ahead of flight motion."+Environment.NewLine);
            }
            finally
            {
                harmony.Unpatch(AccessTools.Method(typeof(FactionHQ),"ReportKillAction"),HarmonyPatchType.Prefix,harmony.Id);
                credited=null;
                scoredTarget=null;
            }
        }

        private static void ScoredKill(Player player,Unit target,out Harmony harmony)
        {
            Check(player!=null,"fixture needs a real local player");
            credited=null;
            scoredTarget=target;
            credits=0;
            harmony=new Harmony("NOInfantry.Test.DroneKillCredit095");
            harmony.Patch(AccessTools.Method(typeof(FactionHQ),"ReportKillAction"),
                prefix:new HarmonyMethod(typeof(DroneCreditChecks095),nameof(RecordCredit)));
        }
    }
}
