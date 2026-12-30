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
    internal static class HoldChecks201
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"hold201.txt"),text+"\n");Plugin.Log.LogInfo("HOLD201 "+text);}
        private static bool SkipHQVisuals(){return false;}
        private static FactionHQ HQ(string name)
        {
            var go=new GameObject(name);go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();
            var h=go.AddComponent<FactionHQ>();h.enabled=false;go.SetActive(true);return h;
        }
        private static void Send(Squad s,GlobalPosition target,Player player)
        {Check(NativeDestinationApi.TrySend(s.GetComponent<UnitCommand>(),target,player),"Could not issue real server waypoint through versioned binding.");}
        private static void Stopped(Squad s)
        {
            Check(!s.HasDestination&&!s.ManualDestination&&!s.AutonomousObjectives,"HOLD retained a movement/AI latch: moving="+s.HasDestination+" manual="+s.ManualDestination+" autonomous="+s.AutonomousObjectives);
            Check(!s.HasPendingManualOrder&&!s.HasPendingObjective&&s.BlockedRetryAt==0,"HOLD retained a deferred order/retry");
            Check(s.Route==null&&s.LocalPath==null&&s.WalkingSpeed==0&&s.Vehicle.speed==0,"HOLD retained a path or walking speed");
            Check(s.DugIn&&s.Vehicle.GetHoldPosition(),"HOLD did not stop the native controller");
            Check(!F.Get<bool>(s.Vehicle,"commandedDestination"),"Native manual destination flag remained set");
            if(s.MemberMotion!=null)Check(s.MemberMotion.All(x=>x==null||x.Route==null&&x.Speed==0),"A member retained walking/path motion");
        }
        private static GlobalPosition[] Feet(Squad s)
        {return s.Members.Select(m=>m.Part.transform.position.ToGlobalPosition()).ToArray();}
        private static void Unmoved(Squad s,GlobalPosition root,GlobalPosition[] feet)
        {
            Check(Vector3.Distance(s.transform.position,root.ToLocalPosition())<.15f,"Held root continued walking");
            for(int i=0;i<feet.Length;i++)Check(Vector3.Distance(s.Members[i].Part.transform.position,feet[i].ToLocalPosition())<.2f,"Held member continued walking: "+i);
        }
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"hold201.txt"),"Existing F6/F7 native button callbacks; controlled offline host, not remote/player mouse acceptance.\n");
            if(MissionManager.i==null)
            {
                var clock=new GameObject("Hold native command clock");clock.SetActive(false);clock.AddComponent<Mirage.NetworkIdentity>();
                clock.AddComponent<MissionManager>().enabled=false;clock.SetActive(true);
            }
            Check(MissionManager.IsRunning,"Hold test must run inside a live mission.");
            Player player;Check(GameManager.GetLocalPlayer<Player>(out player)&&player!=null,"Missing native local player");
            var hqPatch=new Harmony("NOInfantry.Hold201Fixture");
            hqPatch.Patch(AccessTools.Method(typeof(Player),"HQChanged"),prefix:new HarmonyMethod(typeof(HoldChecks201),nameof(SkipHQVisuals)));
            var native=UnityEngine.Object.FindObjectsByType<FactionHQ>(FindObjectsSortMode.None).Where(h=>h.IsServer).ToArray();Check(native.Length>=2,"Expected two real mission factions");var own=player.HQ!=null&&native.Contains(player.HQ)?player.HQ:native[0];var other=native.First(h=>h!=own);AccessTools.Property(typeof(Player),"HQ").SetValue(player,own,null);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Hold walkable fixture floor";floor.layer=PhysicsLayers.Statics;
            floor.transform.position=new Vector3(0,499.75f,200);floor.transform.localScale=new Vector3(200,.5f,200);Physics.SyncTransforms();
            // Keep the genuine factions for ownership, but put the non-selected
            // faction on its own walkable fixture so this is not a combat test.
            var foreignFloor=GameObject.CreatePrimitive(PrimitiveType.Cube);
            foreignFloor.name="Hold separate walkable fixture floor";foreignFloor.layer=PhysicsLayers.Statics;
            foreignFloor.transform.position=new Vector3(2500,499.75f,200);
            foreignFloor.transform.localScale=floor.transform.localScale;Physics.SyncTransforms();
            var list=new List<Squad>();
            for(int i=0;i<3;i++)
            {
                var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,new Vector3(i==2?2500:-35+i*35,500.12f,180).ToGlobalPosition(),Quaternion.identity,Vector3.zero,i<2?own:other,"Hold fixture "+i,1,true,null);
                var s=unit.GetComponent<Squad>();unit.HQ.Value=i<2?own:other; UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);list.Add(s);
            }
            await UniTask.Delay(200);
            foreach(var s in list){s.SafeDropUntil=0;GroundMovement.Snap(s);MemberNavigation.Reset(s);NavigationPolicy.SetSquad(s,false);}
            var selected=list[0];var unselected=list[1];var foreign=list[2];
            if(NuclearOption.UIStyleSystem.ThemeManager.Active==null)NuclearOption.UIStyleSystem.ThemeManager.InitThemeManager();
            var f7go=new GameObject("Existing F7 HOLD callback fixture");var f7=f7go.AddComponent<SquadCommandUI>();
            // Keep the real
            // button callbacks without UI update changes to the test selection.
            f7.enabled=false;F.Set(f7,"mapMode",false);
            AccessTools.Method(typeof(SquadCommandUI),"Build").Invoke(f7,null);
            F.Get<HashSet<uint>>(f7,"selected").Add(selected.Vehicle.persistentID.Id);
            AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            var f7canvas=F.Get<GameObject>(f7,"canvas");
            f7canvas.SetActive(true);Canvas.ForceUpdateCanvases();
            var squadRows=F.Get<List<Button>>(f7,"rowPool");
            Check(squadRows.Count(b=>b.gameObject.activeSelf)==2,"F7 failed to list both friendly squads");
            foreach(var b in squadRows.Where(b=>b.gameObject.activeSelf))
                Check(((RectTransform)b.transform).rect.width>500&&((RectTransform)b.transform).rect.height>35,"F7 row has no usable click area");
            await CargoStyleChecks.Capture(f7canvas.GetComponent<Canvas>(),"f7-squads035.png");
            AccessTools.Property(typeof(Player),"HQ").SetValue(player,null,null);
            AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            Check(squadRows.Count(b=>b.gameObject.activeSelf)==3,"Faction-less spectator could not inspect all three squads");
            Check(F.Get<Dictionary<byte,Button>>(f7,"controls").Values.All(b=>!b.gameObject.activeSelf||!b.interactable),"Faction-less spectator commands were enabled");
            AccessTools.Property(typeof(Player),"HQ").SetValue(player,own,null);
            F.Get<HashSet<uint>>(f7,"selected").Add(selected.Vehicle.persistentID.Id);
            AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            Record("PASS F7 renders two clickable friendly rows; faction-less spectator sees three squads with commands disabled.");
            var hold=F.Get<Dictionary<byte,Button>>(f7,"controls")[0];
            var manual=(selected.transform.position+Vector3.forward*65).ToGlobalPosition();
            Send(selected,manual,player);Send(unselected,(unselected.transform.position+Vector3.forward*65).ToGlobalPosition(),player);
            await UniTask.Delay(600);Check(selected.WalkingSpeed>0&&unselected.HasDestination,"Manual movement did not start");
            var local=LocalPaths.Request(selected.Vehicle,selected.transform.position,manual.ToLocalPosition(),16,Plugin.GroundHeight.Value);
            selected.LocalPath=local;selected.LocalPathIndex=2;selected.LocalPathAttempts=2;
            selected.HasPendingManualOrder=true;selected.PendingManualDestination=manual;
            selected.HasPendingObjective=true;selected.PendingObjective=manual;selected.BlockedRetryAt=Time.time+1;
            var memberPath=LocalPaths.Request(selected.Vehicle,selected.Members[0].Part.transform.position,manual.ToLocalPosition(),16,0);
            selected.MemberMotion[0].Route=memberPath;
            hold.onClick.Invoke();Stopped(selected);
            Check(local.Cancelled&&memberPath.Cancelled,"Queued root/member queries were not cancelled");
            Check(unselected.HasDestination&&unselected.ManualDestination,"F7 stopped an unselected squad");
            var root=selected.transform.position.ToGlobalPosition();var feet=Feet(selected);
            for(int i=0;i<12;i++){Send(selected,manual,null);await UniTask.Delay(200);Unmoved(selected,root,feet);}
            Check(selected.BlockedRetryAt==0&&!selected.HasDestination,"Cancelled retry resumed after HOLD");
            Record("PASS F7 existing HOLD button stops a moving manual map order, cancels queued root/member routes, pending manual/objective orders and retry; feet stay put beyond retry time, unselected squad continues.");

            // Explicitly delegate again, then use the same button during an AI objective move.
            NavigationPolicy.SetSquad(selected,true);Send(selected,(selected.transform.position+Vector3.right*30).ToGlobalPosition(),null);
            await UniTask.Delay(450);Check(selected.HasDestination&&!selected.ManualDestination&&selected.WalkingSpeed>0,"Objective move did not start: mode="+selected.Mode+" walking="+selected.WalkingSpeed+" hasOrder="+selected.HasDestination+" manual="+selected.ManualDestination+" auto="+selected.AutonomousObjectives+" pending="+selected.HasPendingObjective+" destination="+selected.Destination);
            hold.onClick.Invoke();Stopped(selected);root=selected.transform.position.ToGlobalPosition();feet=Feet(selected);
            for(int i=0;i<8;i++){Send(selected,manual,null);await UniTask.Delay(150);Unmoved(selected,root,feet);}
            NavigationPolicy.SetSquad(selected,true);
            Send(selected,(root.ToLocalPosition()+Vector3.forward*20).ToGlobalPosition(),player);
            Check(!selected.AutonomousObjectives&&!selected.HasPendingObjective,"Manual map order retained autonomous objective delegation");
            await UniTask.Delay(400);Check(selected.HasDestination&&selected.ManualDestination&&selected.WalkingSpeed>0,"A fresh native map order was not accepted after HOLD");
            Record("PASS F7 HOLD also stops objective movement and rejects later AI takeover; a fresh native player map order still starts normally.");
            AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            var row=F.Get<GameObject>(f7,"canvas").GetComponentsInChildren<TMPro.TMP_Text>(true)
                .Single(label=>label.gameObject.activeInHierarchy&&label.text.StartsWith(selected.Spec.Name+" #"+selected.Vehicle.persistentID.Id+"\n",StringComparison.Ordinal));
            Check(!selected.AutonomousObjectives&&row.text.Contains("Moving (map order)</color>"),
                "F7 still shows the default HOLD policy for an active map move: "+row.text);
            using(var packet=new MemoryStream())
            using(var writer=new BinaryWriter(packet))
            {
                SquadNet.WriteState(writer,SquadState.Capture(selected));packet.Position=0;
                var copy=SquadNet.ReadState(new BinaryReader(packet));
                Check(copy.HasDestination&&copy.ManualDestination&&!copy.AutonomousObjectives,
                    "Remote squad state did not carry the active order separately from HOLD policy.");
            }
            hold.onClick.Invoke();
            AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            Check(SquadCommandUI.NavigationStatus(selected)=="Hold"&&row.text.Contains("Hold</color>"),
                "F7 did not return to HOLD after cancelling the move.");
            Record("PASS F7 row changes from HOLD to Moving (map order) and back. The active move survives the network codec.");

            NavigationPolicy.SetSquad(selected,true);NavigationPolicy.SetSquad(unselected,true);
            Send(selected,(selected.transform.position+Vector3.forward*50).ToGlobalPosition(),player);
            Send(unselected,(unselected.transform.position+Vector3.forward*50).ToGlobalPosition(),null);
            var hqProperty=AccessTools.Property(typeof(Player),"HQ");
            hqProperty.SetValue(player,other,null);
            try{Send(foreign,(foreign.transform.position+Vector3.forward*60).ToGlobalPosition(),player);}
            finally{hqProperty.SetValue(player,own,null);}
            await UniTask.Delay(400);Check(list.All(s=>s.HasDestination),"F6 mixed manual/objective setup: selected="+selected.HasDestination+" unselected="+unselected.HasDestination+" foreign="+foreign.HasDestination);
            var f6go=new GameObject("Existing F6 navigation callback fixture");var f6=f6go.AddComponent<TransportUI>();
            var view=NativeTransportView.Build(f6go.transform,()=>AccessTools.Method(typeof(TransportUI),"ToggleNavigation").Invoke(f6,null),x=>{},()=>{});
            F.Set(f6,"view",view);view.Navigation.onClick.Invoke();
            Stopped(selected);Stopped(unselected);Check(foreign.HasDestination,"F6 HOLD changed another faction");
            root=selected.transform.position.ToGlobalPosition();feet=Feet(selected);
            var otherRoot=unselected.transform.position.ToGlobalPosition();var otherFeet=Feet(unselected);
            await UniTask.Delay(1500);Unmoved(selected,root,feet);Unmoved(unselected,otherRoot,otherFeet);
            Check(!NavigationPolicy.For(own),"F6 HOLD did not retain faction policy for future squads");
            // Already map-only, but a new right-click move is active: the same
            // F6 control must still stop it instead of enabling objective AI.
            Send(selected,(selected.transform.position+Vector3.forward*35).ToGlobalPosition(),player);
            await UniTask.Delay(400);Check(selected.HasDestination&&selected.ManualDestination,"Map-only F6 fixture did not start a fresh manual move");
            view.Navigation.onClick.Invoke();Stopped(selected);Stopped(unselected);
            Record("PASS F6 existing button also offers HOLD while a map-only squad is following a fresh right-click move; it does not enable AI instead.");
            view.Navigation.onClick.Invoke();Check(selected.AutonomousObjectives&&unselected.AutonomousObjectives,"F6 could not re-enable objectives");
            Send(selected,(selected.transform.position+Vector3.right*12).ToGlobalPosition(),null);
            Check(selected.HasDestination&&!selected.ManualDestination,"F6 objectives did not accept a new native objective");
            Record("PASS F6 existing navigation toggle to HOLD stops every friendly manual/objective move, leaves other faction untouched, and toggles objectives back on.");
            foreach(var member in foreign.Members)member.Part.hitPoints=0;
                foreign.RefreshCasualties(false);
                Check(foreign.Vehicle.disabled,"An empty squad did not finish its native cleanup.");
                Record("PASS empty squad invokes the original parameterless report and completes cleanup.");
                UnityEngine.Object.Destroy(f7go);UnityEngine.Object.Destroy(f6go);hqPatch.UnpatchSelf();
        }
    }
}
