using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    // Explicit disposable native-host fixture, never run in a normal mission.
    internal static class SARChecks048
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"sar048.txt"),message+"\n");Plugin.Log.LogInfo("SAR048 "+message);}
        private static Squad Spawn(int index,Vector3 at,FactionHQ hq)
        {
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"SAR048",1,true,null);unit.HQ.Value=hq;
            UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var s=unit.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);
            foreach(var detector in s.GetComponentsInChildren<TargetDetector>(true))detector.enabled=false;
            foreach(var m in s.Members){m.Turret.enabled=false;m.Weapon.Safety=true;if(m.Secondary!=null){m.SecondaryTurret.enabled=false;m.Secondary.Safety=true;}}
            return s;
        }
        private static PilotDismounted Pilot(Vector3 at,FactionHQ hq)
        {
            var pilot=Spawner.i.SpawnPilot(GameAssets.i.pilotDismounted,at.ToGlobalPosition(),Quaternion.identity,hq,"SAR048 native pilot");
            UnitRegistry.persistentUnitLookup[pilot.persistentID]=new PersistentUnit(pilot,pilot.persistentID);
            pilot.NetworkisKinematic=true;pilot.rb.isKinematic=true;pilot.rb.useGravity=false;return pilot;
        }
        private static float Score(Player player)=>(float)AccessTools.Property(typeof(Player),"PlayerScore").GetValue(player,null);
        private static void Codec(Squad s)
        {
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {SquadNet.WriteState(writer,SquadState.Capture(s));stream.Position=0;var state=SquadNet.ReadState(new BinaryReader(stream));Check(state.FieldRescueCredit==s.FieldRescueCredit&&state.AutoRescue==s.AutoRescue&&state.Health.Length==3,"SAR state codec lost mode or member count");Check(stream.Position==stream.Length,"SAR state codec left unread bytes");}
        }
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"sar048.txt"),"Native SAR catalogue, real UI/host commands, pilot completion and actual player score. Controlled local host only.\n");
            Check(Catalog.Specs.Length==15&&Catalog.Definitions.Count==15&&Catalog.CargoMounts.Count==15&&Economy.Prices.Length==15,"Appended catalogue/economy/cargo mismatch");
            string[] keys={"RIFLE_SQUAD","AT_SQUAD","MG_TEAM","MANPADS","RECON","MORTAR","STANDARD_SQUAD","ASSAULT_SQUAD","CSAR_SF","SNIPER_TEAM","PARATROOPER","PARA_AA","GROUND_MORTAR","PARA_AT"};
            for(int i=0;i<keys.Length;i++)Check(Catalog.Specs[i].Key==keys[i]&&Catalog.Definitions[i].unitPrefab.GetComponent<Mirage.NetworkIdentity>().PrefabHash==1280198240+i,"Legacy catalogue identity changed at "+i);
            Check(Catalog.Specs[14].Key=="SAR_TEAM"&&Catalog.CargoMounts[14]!=null,"SAR native loadout/cargo entry missing");
            var team=Spawn(14,new Vector3(0,y+.1f,0),own);var sf=Spawn(8,new Vector3(40,y+.1f,0),own);
            await UniTask.Delay(250);
            Check(team.AliveCount==3&&team.Members.All(m=>m.Weapon is Gun),"SAR primary rifle roster incorrect");
            Check(team.Members[0].Role==Role.AntiTank&&team.Members[0].Secondary is Gun&&team.Members[1].Role==Role.Manpads&&team.Members[1].Secondary is MissileLauncher&&team.Members[2].Secondary==null,"SAR specialist launcher kit incorrect");
            Check(!ReconGSR.Eligible("SAR_TEAM")&&!sf.FieldRescueCredit,"SAR received GSR or SF base-return default changed");
            Record("PASS fifteen append-only native definitions/cargo mounts/prices, all fourteen legacy keys/hashes, three SAR rifles, RPG + MANPADS, no rifleman launcher or SAR radar, old SF base-return mode preserved.");
            var uiObject=new GameObject("SAR048 native command UI");var ui=uiObject.AddComponent<SquadCommandUI>();ui.enabled=false;
            AccessTools.Method(typeof(SquadCommandUI),"Build").Invoke(ui,null);
            var selected=F.Get<HashSet<uint>>(ui,"selected");selected.Add(team.Vehicle.persistentID.Id);
            void Refresh(){AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(ui,null);Canvas.ForceUpdateCanvases();}
            Refresh();var controls=F.Get<Dictionary<byte,Button>>(ui,"controls");
            Check(controls[9].gameObject.activeSelf&&controls[18].gameObject.activeSelf,"SAR contextual controls missing");
            controls[9].onClick.Invoke();Check(team.AutoRescue&&team.RescueController==player,"SAR active toggle/credit owner did not reach native host");
            controls[18].onClick.Invoke();Check(team.FieldRescueCredit,"Field toggle did not reach native host");Codec(team);
            controls[18].onClick.Invoke();Check(!team.FieldRescueCredit,"Base-return toggle failed");Codec(team);
            Check(((RectTransform)controls[18].transform).rect.width>0&&((RectTransform)controls[18].transform).rect.height>0,"SAR handover control has invalid layout");
            Record("PASS first-build F7 SAR context, active/normal and field/base native button callbacks, protocol40 mode round trips and positive control geometry.");
            var start=team.transform.position;var pilot=Pilot(start+Vector3.right*2,own);await UniTask.Delay(250);
            float escortUntil=Time.time+10;while(!pilot.disabled&&SFRescue.EscortedCount(team)==0&&Time.time<escortUntil){SFRescue.Tick();await UniTask.Yield();}
            Record("Base approach: mode="+team.Mode+" auto="+team.AutoRescue+" manual="+team.ManualDestination+" owned="+SFRescue.Owns(team)+" escorted="+SFRescue.EscortedCount(team)+" pilot="+pilot.transform.position+" team="+team.transform.position+" rail="+pilot.IsOnEjectionRail);
            Check(!pilot.disabled&&SFRescue.EscortedCount(team)==1,"Base-return mode prematurely rescued or failed to escort pilot");
            Check(!CSAR.CompleteFieldRescue(team,pilot),"Field completion bypassed base-return mode");
            float before=Score(player),reward=2f*(1+pilot.GetPilotRank());
            controls[18].onClick.Invoke();SFRescue.Tick();
            Check(pilot.disabled&&F.Get<bool>(pilot,"captured"),"Field toggle did not complete native friendly pilot rescue");
            Check(Mathf.Abs(Score(player)-before-reward)<.001f,"Native rescue player score was not credited exactly once");
            Check(!CSAR.CompleteFieldRescue(team,pilot)&&Mathf.Abs(Score(player)-before-reward)<.001f,"Repeated field completion duplicated reward");
            Record("PASS existing escorted pilot switches to field mode at physical rescue distance, native Capture rescued state and actual native player score increase exactly once.");
            await UniTask.Yield();Refresh();
            team.ManualDestination=true;
            var hostile=Pilot(start+Vector3.left*2,enemy);var far=Pilot(start+Vector3.forward*20,own);var next=Pilot(start+Vector3.right*2,own);await UniTask.Delay(200);
            Check(!CSAR.CompleteFieldRescue(team,hostile)&&!CSAR.CompleteFieldRescue(team,far),"Field rescue ignored faction or physical distance");
            team.ManualDestination=true;SFRescue.Tick();Check(!next.disabled,"Rescue overrode explicit manual movement");team.ManualDestination=false;
            SFRescue.Set(team,true);float afterFirst=Score(player);float nextReward=2f*(1+next.GetPilotRank());
            float until=Time.time+10;while(next!=null&&!next.disabled&&Time.time<until){SFRescue.Tick();await UniTask.Yield();}
            Record("Second field rescue: pilot removed="+(next==null||next.disabled)+" native score delta="+(Score(player)-afterFirst)+" expected="+nextReward);
            Check((next==null||next.disabled)&&Mathf.Abs(Score(player)-afterFirst-nextReward)<.001f,"Automatic field search did not complete second native pilot");
            NavigationPolicy.Hold(team);Check(!team.AutoRescue&&!SFRescue.Owns(team),"HOLD did not cancel automatic rescue");
            Check(!SFRescue.SetFieldMode(sf,true,player).StartsWith("Select")&&sf.FieldRescueCredit,"Special Forces cannot opt into field mode");
            SFRescue.SetFieldMode(sf,false,player);Check(!sf.FieldRescueCredit,"Special Forces could not restore base-return mode");
            Record("PASS second-pilot automatic field completion and native score, hostile/distant rejection, manual-order priority, HOLD cancellation and opt-in/out Special Forces field mode. No normal-player or remote multiplayer acceptance claimed.");
            uiObject.SetActive(false);UnityEngine.Object.Destroy(uiObject);
        }
    }
}
