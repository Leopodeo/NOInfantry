using System;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    internal static class WorkflowChecks040
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception("040: "+text);}
        private static void Refresh(SquadCommandUI ui)=>AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(ui,null);
        internal static async UniTask Run(SquadCommandUI ui,CommandMapView map,Player player,Aircraft carrier,CommandLandingZones.Zone one,CommandLandingZones.Zone two)
        {
            var squads=new List<Squad>();
            for(int i=0;i<4;i++)squads.Add((Squad)AccessTools.Method(typeof(CommandMapChecks038),"SquadAt").Invoke(null,new object[]{carrier,i*10,player.HQ}));
            bool accepted;string result=TeamLandingBatch.Apply(player,TeamLandingBatch.Encode(carrier,squads.Take(2),new MountedUnit[0],one.Point),out accepted);Check(accepted,"First group rejected: "+result);
            TeamLandingBatch.Apply(player,TeamLandingBatch.Encode(carrier,squads.Skip(2),new MountedUnit[0],two.Point),out accepted);Check(accepted,"Second group rejected");
            CommandLandingZones.Select(one.Id);
            foreach(var s in squads){GlobalPosition p;Check(TeamLandingZones.TryGet(s,out p)&&Vector3.Distance(p.ToLocalPosition(),(squads.IndexOf(s)<2?one:two).Point.ToLocalPosition())<1,"Active selection wiped an assignment");}
            var clear=TeamLandingBatch.Encode(carrier,new[]{squads[0]},new MountedUnit[0],null);TeamLandingBatch.Apply(player,clear,out accepted);Check(accepted&&!TeamLandingZones.Has(squads[0])&&TeamLandingZones.Has(squads[1]),"Clear changed another team");
            TeamLandingBatch.Apply(player,TeamLandingBatch.Encode(carrier,new[]{squads[0]},new MountedUnit[0],one.Point),out accepted);
            var invalid=TeamLandingBatch.Encode(carrier,new[]{squads[0]},new MountedUnit[0],two.Point);invalid[1]^=64;TeamLandingBatch.Apply(player,invalid,out accepted);Check(!accepted,"Foreign carrier accepted");
            TeamLandingBatch.Apply(player,new byte[3],out accepted);Check(!accepted,"Malformed batch accepted");
            var controls=F.Get<Dictionary<byte,Button>>(ui,"controls");controls[14].onClick.Invoke();
            var selected=F.Get<HashSet<uint>>(ui,"selected");Check(squads.All(s=>selected.Contains(s.Vehicle.persistentID.Id)),"Select on board omitted carried teams");
            var canvas=F.Get<GameObject>(ui,"canvas");canvas.SetActive(true);Refresh(ui);map.Center=new Vector2((one.Point.x+two.Point.x)*.5f,(one.Point.z+two.Point.z)*.5f);map.ChangeZoom(64f/map.Zoom);await CargoStyleChecks.Capture(canvas.GetComponent<Canvas>(),"f7-coordinated040.png");
            var inputs=new ControlInputs{pitch=.7f,roll=-.6f,yaw=.4f,throttle=.63f,customAxis1=.28f};var state=new PilotPlayerState();F.Set(state,"controlInputs",inputs);
            bool nativeFlag=GameManager.flightControlsEnabled;
            AccessTools.Method(typeof(PilotPlayerState),"PlayerAxisControls").Invoke(state,null);AccessTools.Method(typeof(PilotPlayerState),"PlayerControls").Invoke(state,null);
            Check(inputs.pitch==0&&inputs.roll==0&&inputs.yaw==0&&inputs.throttle==.63f&&inputs.customAxis1==.28f,"F7 axes not blocked or throttle changed");
            Check(GameManager.flightControlsEnabled==nativeFlag,"Global flight setting overwritten");
            canvas.SetActive(false);Check(MenuFlightSafety.Axes(state),"Closed menu kept axes blocked");
            var transport=UnityEngine.Object.FindObjectOfType<TransportUI>();bool owned=transport==null;if(owned)transport=new GameObject("F6 input fixture").AddComponent<TransportUI>();var view=NativeTransportView.Build(transport.transform,()=>{},_=>{},()=>{});view.Root.SetActive(true);F.Set(transport,"view",view);F.Set(transport,"open",true);
            Check(MenuFlightSafety.Blocked,"F6 not recognized");inputs.pitch=.5f;AccessTools.Method(typeof(PilotPlayerState),"PlayerAxisControls").Invoke(state,null);Check(inputs.pitch==0,"F6 did not block axes");
            TransportUI.CloseMenu();Check(!MenuFlightSafety.Blocked&&MenuFlightSafety.Axes(state),"F6 close stuck");
            Check(!MenuFlightSafety.AllowFire(true,true)&&!MenuFlightSafety.AllowFire(false,true),"Closing click leaked fire");Check(MenuFlightSafety.AllowFire(false,false)&&MenuFlightSafety.AllowFire(false,true),"Trigger release did not restore fire");
            MenuFlightSafety.ArmFireRelease();Check(MenuFlightSafety.AllowFire(false,true,true)&&!MenuFlightSafety.AllowFire(false,true,false)&&MenuFlightSafety.AllowFire(false,false),"Cargo continuation/combat spillover guard failed");
            if(owned)UnityEngine.Object.Destroy(transport.gameObject);
            var emptySlot=new GameObject("Recovered trigger test").AddComponent<RecoveredCargo>();MenuFlightSafety.AllowFire(false,false);emptySlot.Fire(carrier,null,Vector3.zero,null,default(GlobalPosition));Check(!MenuFlightSafety.AllowFire(false,true),"Recovered cargo did not arm trigger safety");UnityEngine.Object.Destroy(emptySlot.gameObject);MenuFlightSafety.AllowFire(false,false);
            canvas.SetActive(true);controls[4].onClick.Invoke();await UniTask.Delay(150);
            for(int i=0;i<squads.Count;i++)Check(squads[i].Flight!=null&&Vector3.Distance(squads[i].Flight.LZ.ToLocalPosition(),(i<2?one:two).Point.ToLocalPosition())<1,"Single command did not retain distinct flight plans");
            var rescueUnit=Spawner.i.SpawnVehicle(Catalog.Definitions[8].unitPrefab,carrier.transform.position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Signal rescue team",1,true,null);rescueUnit.HQ.Value=player.HQ;UnitRegistry.persistentUnitLookup[rescueUnit.persistentID]=new PersistentUnit(rescueUnit,rescueUnit.persistentID);var rescue=rescueUnit.GetComponent<Squad>();rescue.Initialize();rescue.SetMode(SquadMode.Carried,carrier.persistentID.Id,0);
            var pilot=Spawner.i.SpawnPilot(GameAssets.i.pilotDismounted,(one.Point.ToLocalPosition()+Vector3.up*.1f).ToGlobalPosition(),Quaternion.identity,player.HQ,"Signal040");await UniTask.Delay(200);pilot.NetworkisKinematic=true;pilot.rb.isKinematic=true;pilot.transform.position=one.Point.ToLocalPosition()+Vector3.up*.5f;Physics.SyncTransforms();await UniTask.Yield();
            var signal=pilot.GetComponent<PilotSignalSmoke>()??pilot.gameObject.AddComponent<PilotSignalSmoke>();var previous=carrier.transform.position;carrier.transform.position=pilot.transform.position+Vector3.up*10;
            Vector3 smokeRoot;float smokeOffset;System.IO.File.AppendAllText(System.IO.Path.Combine(BepInEx.Paths.GameRootPath,"map038.txt"),"SMOKE pilot="+pilot.transform.position+" ground="+CSAR.TryGround(pilot,null,out smokeRoot,out smokeOffset)+" offset="+smokeOffset+" disabled="+pilot.disabled+" HQ="+(pilot.HQ.Value==carrier.HQ.Value)+" rail="+pilot.IsOnEjectionRail+" hp="+F.Get<float>(pilot,"hitPoints")+" captured="+F.Get<bool>(pilot,"captured")+" slung="+pilot.IsSlung()+" controlled="+CSAR.Controlled(pilot)+"\n");
            Check(PilotSignalSmoke.Eligible(pilot,carrier,true)&&PilotSignalSmoke.Eligible(pilot,carrier,false),"Smoke should work without a rescue team");signal.RefreshSignal(carrier,true);Check(signal.Emitting,"Native smoke not created");await UniTask.Delay(1100);Check(signal.Emitting,"Native smoke disappeared immediately");
            var smoke=F.Get<GameObject>(signal,"smoke");Check(smoke.GetComponentsInChildren<ParticleSystem>(true).Length>0&&smoke.GetComponentsInChildren<ParticleSystemRenderer>(true).All(p=>p.sharedMaterial!=null),"Native smoke emitters/materials missing");
            signal.RefreshSignal(carrier,false);Check(!signal.Emitting,"Signal did not stop after eligibility lost");signal.RefreshSignal(carrier,true);Check(!signal.Emitting,"Signal cooldown bypassed");
            carrier.transform.position=pilot.transform.position+Vector3.right*5001;Check(!PilotSignalSmoke.Eligible(pilot,carrier,true),"Smoke range exceeds5km");carrier.transform.position=previous;UnityEngine.Object.Destroy(pilot.gameObject);
            System.IO.File.AppendAllText(System.IO.Path.Combine(BepInEx.Paths.GameRootPath,"map038.txt"),"PASS040 coordinated4-team/2-LZ single release, assignment clear/preservation/security; native F6/F7 axis/action gates and trigger-release latch; native pilot smoke materials, eligibility, range, stop and cooldown. Player input feel/remote acceptance separate.\n");
        }
    }
}
