using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class RepairsChecks019
    {
        static void Check(bool b,string m){if(!b)throw new Exception(m);}
        static void Record(string m){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"repairs019.txt"),m+"\n");Plugin.Log.LogInfo("REPAIRS019 "+m);}
        static GameObject Box(Vector3 p,Vector3 scale){var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.layer=PhysicsLayers.Statics;o.transform.position=p;o.transform.localScale=scale;return o;}
        static bool SkipHQVisuals(){return false;}
        static int Actual(Gun g){return F.Get<int>(g,"bulletsLoaded")+F.Get<int>(g,"magazines")*F.Get<int>(g,"magazineCapacity");}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"repairs019.txt"),"Controlled reported-fault regressions; normal missions, remote peers and performance separate.\n");
            Box(new Vector3(0,499.5f,0),new Vector3(3000,1,3000));
            var curb=Box(new Vector3(50,500.2f,0),new Vector3(5,.4f,6));Physics.SyncTransforms();Vector3 end;
            Check(WalkSurface.Step(new Vector3(46,500,0),new Vector3(50,500.4f,0),null,null,0,out end)&&Mathf.Abs(end.y-500.4f)<.03f,"Supported .4m helipad curb rejected");
            Check(WalkSurface.Step(new Vector3(50,500.4f,0),new Vector3(46,500,0),null,null,0,out end)&&Mathf.Abs(end.y-500)<.03f,"Supported .4m helipad step down rejected");
            curb.transform.position=new Vector3(50,500.5f,0);curb.transform.localScale=new Vector3(5,1,6);Physics.SyncTransforms();
            Check(!WalkSurface.Step(new Vector3(46,500,0),new Vector3(50,501,0),null,null,0,out end),"One-metre wall admitted as curb");UnityEngine.Object.Destroy(curb);
            Record("PASS supported .4m raised surface climbed and descended; one-metre wall rejected.");

            if(MissionManager.i==null){var clock=new GameObject("Repair command clock");clock.SetActive(false);clock.AddComponent<Mirage.NetworkIdentity>();clock.AddComponent<MissionManager>().enabled=false;clock.SetActive(true);}
            GroundVehicle vehicle;var saved=new SavedVehicle{type=Catalog.Definitions[6].jsonKey,globalPosition=new Vector3(100,500.1f,0).ToGlobalPosition(),rotation=Quaternion.identity,holdPosition=true,skill=1};
            Check(Spawner.i.TrySpawnVehicle(saved,out vehicle),"Native saved infantry spawn failed");var s=vehicle.GetComponent<Squad>();await UniTask.Delay(250);
            Check(s.EditorHold,"Mission-editor hold flag lost after native spawn");using(var ms=new MemoryStream()){using(var w=new BinaryWriter(ms,System.Text.Encoding.UTF8,true))SquadNet.WriteState(w,SquadState.Capture(s));ms.Position=0;Check(SquadNet.ReadState(new BinaryReader(ms)).EditorHold,"Editor hold lost from protocol27 state");}s.AutonomousObjectives=true;
            var command=s.GetComponent<UnitCommand>();AccessTools.Method(typeof(UnitCommand),"ServerSetDestination").Invoke(command,new object[]{(s.transform.position+Vector3.forward*20).ToGlobalPosition(),null,false});
            Check(!s.HasDestination&&!NavigationPolicy.Allow(s,null),"Saved hold accepted native objective override");
            Check(GroundMovement.SetDestination(s,(s.transform.position+Vector3.right*3).ToGlobalPosition(),true)&&!s.EditorHold,"Explicit map order could not release editor hold");s.RememberHold();NavigationPolicy.SetSquad(s,false);
            Record("PASS real saved Hold Position blocks autonomous order; explicit map movement releases it.");

            int dead=7;s.Members[dead].Part.TakeDamage(1000,0,1,0,0,PersistentID.None);s.RefreshCasualties(false);var corpse=s.Members[dead].Part.transform.position;
            var far=s.transform.position+Vector3.forward*80;MemberNavigation.Reseed(s,0,far);s.Members[0].Part.transform.position=far;
            RegroupRecovery.Tick(s);
            var timer=s.MemberMotion[0];
            Check(timer.RecoveryDue>Time.time+39f,"No initial recovery window");
            timer.RecoveryDue=Time.time+1;RegroupRecovery.Tick(s);Check(Vector3.Distance(s.Members[0].Part.transform.position,far)<.05f,"Recovery occurred before 40 seconds");
            timer.RecoveryDue=Time.time;RegroupRecovery.Tick(s);Check(Vector3.Distance(s.Members[0].Part.transform.position,s.transform.position)<15&&s.Members[dead].Part.transform.position==corpse&&s.AliveCount==7,"Recovery stranded survivor or changed casualty");
            var wire=RegroupRelocation.Encode(s,new List<int>{0});uint id;int[] indices;GlobalPosition[] points;RegroupRelocation.Decode(wire,out id,out indices,out points);
            Check(id==s.Vehicle.persistentID.Id&&indices.SequenceEqual(new[]{0})&&Vector3.Distance(points[0].ToLocalPosition(),s.Members[0].Part.transform.position)<.01f,"Recovery event global coordinates lost");
            bool rejected=false;try{RegroupRelocation.Decode(wire.Take(wire.Length-1).ToArray(),out id,out indices,out points);}catch(InvalidDataException){rejected=true;}Check(rejected,"Truncated recovery accepted");
            Record("PASS40second fallback retained casualty; bounded global recovery event roundtrip and malformed rejection.");

            var mortar=Spawner.i.SpawnVehicle(Catalog.Definitions[5].unitPrefab,new Vector3(140,500.1f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Supply mortar",1,true,null).GetComponent<Squad>();await UniTask.Delay(150);NavigationPolicy.SetSquad(mortar,false);
            var guns=new[]{s,mortar}.SelectMany(q=>q.Members).SelectMany(m=>new[]{m.Weapon,m.Secondary}).OfType<Gun>().Distinct().ToArray();
            foreach(var gun in guns){var st=F.Get<WeaponStation>(gun,"weaponStation");int cap=F.Get<int>(gun,"magazineCapacity");F.Set(gun,"bulletsLoaded",1);F.Set(gun,"magazines",0);gun.ammo=1;gun.Rearm(2,st);Check(Actual(gun)==Mathf.Min(3,gun.GetFullAmmo()),"Partial native rearm changed supplied count: "+gun.info.weaponName);}
            Record("PASS exact partial native Gun.Rearm across"+guns.Length+" rifle/MG/sniper/RPG/mortar weapons.");
            var ownGo=new GameObject("Native supply HQ");ownGo.SetActive(false);ownGo.AddComponent<Mirage.NetworkIdentity>();var own=ownGo.AddComponent<FactionHQ>();own.enabled=false;var logistics=ownGo.AddComponent<RearmMissionController>();logistics.enabled=false;F.Set(own,"RearmMissionController",logistics);ownGo.SetActive(true);s.Vehicle.HQ.Value=own;mortar.Vehicle.HQ.Value=own;
            var supplyDef=Encyclopedia.i.vehicles.First(d=>!Catalog.Is(d)&&d.unitPrefab!=null&&d.unitPrefab.GetComponentInChildren<Rearmer>(true)!=null);
            var supply=Spawner.i.SpawnVehicle(supplyDef.unitPrefab,new Vector3(125,500.1f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"All-weapon native supply",1,true,null);supply.enabled=false;supply.rb.isKinematic=true;var rearmer=supply.GetComponentInChildren<Rearmer>(true);rearmer.enabled=false;rearmer.SetCapacity(10000);
            foreach(var squad in new[]{s,mortar}){foreach(var member in squad.Members){foreach(var w in new[]{member.Weapon,member.Secondary}){if(w==null)continue;w.Rearmable=!member.Model.Dead&&member.Part.hitPoints>0;if(!w.Rearmable)continue;var g=w as Gun;if(g!=null){F.Set(g,"bulletsLoaded",0);F.Set(g,"magazines",0);}w.ammo=0;}}SquadSupply.Tick(squad);foreach(var st in squad.Vehicle.weaponStations){st.AssessAmmo();st.AccountAmmo();}Check((bool)AccessTools.Method(typeof(Rearmer),"ProcessRearmRequest").Invoke(rearmer,new object[]{squad.Vehicle,0}),"Native supply refused infantry");}
            await UniTask.Delay(900);
            foreach(var w in new[]{s,mortar}.SelectMany(q=>q.Members).Where(m=>!m.Model.Dead&&m.Part.hitPoints>0).SelectMany(m=>new[]{m.Weapon,m.Secondary}).Where(w=>w!=null))Check(w.GetAmmoTotal()==w.GetFullAmmo(),"Native supply left weapon short: "+w.info.weaponName+" "+w.GetAmmoTotal()+"/"+w.GetFullAmmo());
            Check(s.Members[dead].Model.Dead&&s.AliveCount==7,"Rearm resurrected a casualty");Record("PASS native Rearmer refilled all living primaries and RPG/AT145/MANPADS secondaries; casualty preserved.");


            var def=Encyclopedia.i.aircraft.First(d=>Transport.IsIbis(d));var loadout=new Loadout();foreach(var h in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),new Vector3(220,502.5f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Payload and rope fixture",1,1);await UniTask.Delay(200);TransportOverhaulChecks.Register(a);
            try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException e){if(!e.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            float mass=a.cockpit.rb.mass;Vector3 original=a.cockpit.rb.centerOfMass;
            s.SetMode(SquadMode.Carried,a.persistentID.Id,0);Transport.UpdateMasses();var balanced=a.cockpit.rb.centerOfMass;
            Check(Mathf.Abs(a.cockpit.rb.mass-mass-s.AliveCount*95)<1,"Passenger payload mass not conserved");
            Check(Vector3.Distance(original,balanced)>.01f,"Passenger seat locations did not affect COM");Transport.UpdateMasses();Check(Vector3.Distance(a.cockpit.rb.centerOfMass,balanced)<.002f,"Passenger balance accumulated each poll");
            s.SetMode(SquadMode.Ground,0,0);Transport.UpdateMasses();Check(Mathf.Abs(a.cockpit.rb.mass-mass)<1&&Vector3.Distance(a.cockpit.rb.centerOfMass,original)<.01f,"Empty mass/COM not restored");
            Record("PASS passenger mass exact; seat moment shifts COM once and restores on unload.");
            a.transform.position+=Vector3.up*10;F.Set(a,"radarAlt",10f);F.Set(a,"speed",5f);a.rb.isKinematic=false;a.rb.useGravity=false;a.rb.velocity=new Vector3(0,5,0);string error;
            Check(FastRope.Validate(a,out error),"Vertical-only rope velocity refused: "+error);a.rb.velocity=new Vector3(Plugin.FastRopeHoverSpeed.Value+1,0,0);Check(!FastRope.Validate(a,out error)&&error.Contains("horizontal"),"Horizontal overspeed not rejected");a.rb.isKinematic=true;
            Record("PASS vertical-only rope speed accepted; excessive horizontal drift rejected.");

            Player player;Check(GameManager.GetLocalPlayer<Player>(out player)&&player!=null,"Native local command player missing");
            var hqGo=new GameObject("F7 row fixture HQ");hqGo.SetActive(false);hqGo.AddComponent<Mirage.NetworkIdentity>();var hq=hqGo.AddComponent<FactionHQ>();hq.enabled=false;hqGo.SetActive(true);var visualPatch=new Harmony("NOInfantry.Repairs019Fixture");visualPatch.Patch(AccessTools.Method(typeof(Player),"HQChanged"),prefix:new HarmonyMethod(typeof(RepairsChecks019),nameof(SkipHQVisuals)));AccessTools.Property(typeof(Player),"HQ").SetValue(player,hq,null);s.Vehicle.HQ.Value=hq;mortar.Vehicle.HQ.Value=hq;
            if(NuclearOption.UIStyleSystem.ThemeManager.Active==null)NuclearOption.UIStyleSystem.ThemeManager.InitThemeManager();
            var uiObject=new GameObject("F7 stability fixture");var ui=uiObject.AddComponent<SquadCommandUI>();AccessTools.Method(typeof(SquadCommandUI),"Build").Invoke(ui,null);var refresh=AccessTools.Method(typeof(SquadCommandUI),"Refresh");refresh.Invoke(ui,null);
            var rows=F.Get<List<Button>>(ui,"rowPool");Check(rows.Count>=2,"F7 has no live squad rows");var rowIds=rows.Select(b=>b.GetInstanceID()).ToArray();
            for(int i=0;i<6;i++){refresh.Invoke(ui,null);await UniTask.Yield();Check(rows.Select(b=>b.GetInstanceID()).SequenceEqual(rowIds)&&rows.All(b=>b!=null&&b.gameObject.activeSelf),"F7 refresh destroyed/toggled rows");}
            rows[0].onClick.Invoke();Check(F.Get<HashSet<uint>>(ui,"selected").Count==1,"Reused row lost selection callback");refresh.Invoke(ui,null);Check(rows.Select(b=>b.GetInstanceID()).SequenceEqual(rowIds),"Selecting squad rebuilt list");
            F.Get<HashSet<uint>>(ui,"selected").Clear();
            var eg=new GameObject("F7 reported enemy HQ");eg.SetActive(false);eg.AddComponent<Mirage.NetworkIdentity>();var enemy=eg.AddComponent<FactionHQ>();enemy.enabled=false;eg.SetActive(true);
            var targetDef=Encyclopedia.i.vehicles.First(d=>d.unitName.IndexOf("Linebreaker",StringComparison.OrdinalIgnoreCase)>=0);
            var target=Spawner.i.SpawnVehicle(targetDef.unitPrefab,new Vector3(140,500.1f,600).ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"F7 manual target",1,true,null);target.enabled=false;target.rb.isKinematic=true;target.HQ.Value=enemy;UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            var report=new TrackingInfo(target);hq.trackingDatabase[target.persistentID]=report;report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;NativeContacts.Reset();
            NavigationPolicy.SetSquad(mortar,true);Check(GroundMovement.SetDestination(mortar,(mortar.transform.position+Vector3.right*30).ToGlobalPosition(),false),"Mortar objective test route not staged");
            AccessTools.Method(typeof(SquadCommandUI),"OpenMortarTargetPicker").Invoke(ui,null);
            var targetRow=rows.FirstOrDefault(b=>b.gameObject.activeSelf&&b.GetComponentInChildren<TMPro.TMP_Text>().text.Contains("#"+target.persistentID.Id+" "));Check(targetRow!=null,"Reported ground target missing from actual F7 picker");targetRow.onClick.Invoke();
            Check(MortarOrders.Target(mortar)==target&&!mortar.HasDestination&&mortar.DugIn,"F7 contact click failed production fire command or retained marching objective");
            Record("PASS real F7 contact-picker click sent manual fire task, paused autonomous movement, and selected a reported target with zero squads selected.");
            UnityEngine.Object.Destroy(uiObject);visualPatch.UnpatchSelf();
            Record("PASS F7 retained native button instances across six refreshes and selection callback.");
        }
    }
}
