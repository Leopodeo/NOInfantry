using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class FieldChecks071
    {
        private static void Check(bool value,string text){if(!value)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"field071.txt"),text+"\n");Plugin.Log.LogInfo("FIELD071 "+text);}
        private static Squad Spawn(int index,Vector3 p,FactionHQ hq)
        {var v=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,p.ToGlobalPosition(),Quaternion.identity,Vector3.zero,hq,"Field071 crew",1,true,null);v.HQ.Value=hq;UnitRegistry.persistentUnitLookup[v.persistentID]=new PersistentUnit(v,v.persistentID);var s=v.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);return s;}
        private static byte[] CrewPacket(byte action,Squad crew,uint target)
        {using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write(action);w.Write(crew.Vehicle.persistentID.Id);if(action==1)w.Write(target);return stream.ToArray();}}
        private static void Capture(Vector3 at)
        {
            var go=new GameObject("Field071 native review camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=55;camera.nearClipPlane=.05f;camera.transform.position=at+new Vector3(6,3,-6);camera.transform.LookAt(at+Vector3.up*.7f);
            var target=new RenderTexture(1100,750,24);var old=RenderTexture.active;var texture=new Texture2D(1100,750,TextureFormat.RGB24,false);
            try{camera.targetTexture=target;camera.Render();RenderTexture.active=target;texture.ReadPixels(new Rect(0,0,1100,750),0,0);texture.Apply();File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"field071.png"),texture.EncodeToPNG());}finally{camera.targetTexture=null;RenderTexture.active=old;target.Release();UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(go);}
        }
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ other,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"field071.txt"),"Native engineer construction, separate crew, native23mm firing, supply and real sling joint fixture. Player/remote acceptance separate.\n");
            Check(Catalog.Specs.Length==23&&Catalog.Specs[22].Key=="CREWMEN","Crew append altered old catalogue");
            Check(FieldEmplacements.Definition!=null&&Encyclopedia.Lookup[FieldEmplacements.Definition.jsonKey]==FieldEmplacements.Definition&&FieldEmplacements.Definition.CanSlingLoad,"Field gun not registered/sling-loadable");
            var engineers=Spawn(21,new Vector3(-80,y+.1f,0),own);await UniTask.Delay(200);
            var f7=UnityEngine.Object.FindObjectOfType<SquadCommandUI>()??new GameObject("Field071 F7").AddComponent<SquadCommandUI>();SquadCommandUI.Toggle();
            var selected=F.Get<HashSet<uint>>(f7,"selected");selected.Clear();selected.Add(engineers.Vehicle.persistentID.Id);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            F.Get<UnityEngine.UI.Button>(f7,"buildFob").onClick.Invoke();var button=F.Get<UnityEngine.UI.Button[]>(f7,"constructionButtons")[1];Check(button.gameObject.activeInHierarchy&&button.interactable,"Engineer gun button unavailable");button.onClick.Invoke();
            var site=engineers.transform.position+Vector3.right*8;
            AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(f7,new object[]{new GlobalPosition(site.ToGlobalPosition().x,0,site.ToGlobalPosition().z),0,0u});
            SquadCommandUI.CloseMenu();var work=engineers.GetComponent<EngineeringWork>();Record("BUILD accepted status="+work.Status+" supplies="+SupportTeams.Materials(engineers));
            float until=Time.time+30;while(work.LastGun==null&&Time.time<until)await UniTask.Yield();
            var field=work.LastGun;Check(field!=null&&SupportTeams.Materials(engineers)==360,"Timed gun build failed or charged wrong supplies");await UniTask.Delay(350);
            Record("BUILD gun="+field.Vehicle.persistentID.Id+" at="+field.transform.position+" rb="+field.Vehicle.rb.mass+" ammo="+field.Gun.GetAmmoTotal()+" renderers="+field.GetComponentsInChildren<Renderer>().Count(r=>r.enabled));
            Check(field.Gun.GetFullAmmo()==200&&field.Gun.GetAmmoTotal()==200&&!field.CanFire&&!field.Vehicle.rb.isKinematic,"Initial200 rounds/uncrewed/dynamic physics wrong");
            var station=F.Get<WeaponStation>(field.Gun,"weaponStation");Check(station!=null,"Native gun not registered with station");
            field.Gun.Fire(field.Vehicle,null,Vector3.zero,station,default(GlobalPosition));await UniTask.Delay(250);Check(field.Gun.GetAmmoTotal()==200,"Uncrewed gun fired");
            var crew=Spawn(22,field.transform.position+Vector3.back*55,own);var second=Spawn(22,field.transform.position+Vector3.left*7,own);await UniTask.Delay(200);
            var foreign=FieldEmplacements.Apply(null,CrewPacket(1,crew,field.Vehicle.persistentID.Id));Check(foreign.StartsWith("Invalid"),"Unauthenticated crew order accepted");
            SquadCommandUI.Toggle();selected.Clear();selected.Add(crew.Vehicle.persistentID.Id);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);F.Get<UnityEngine.UI.Button>(f7,"crewWeapon").onClick.Invoke();AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(f7,new object[]{field.transform.position.ToGlobalPosition(),0,field.Vehicle.persistentID.Id});SquadCommandUI.CloseMenu();Record("CREW F7 assignment id="+field.CrewId);until=Time.time+80;while(!field.CanFire&&Time.time<until)await UniTask.Yield();
            Check(field.CanFire,"Assigned two-survivor crew cannot operate: "+field.Status+" at="+field.transform.position+" crew="+crew.transform.position+" vel="+field.Vehicle.rb.velocity+" ground="+crew.Mode+" dest="+crew.HasDestination);
            Check(FieldEmplacements.Apply(player,CrewPacket(1,second,field.Vehicle.persistentID.Id)).Contains("already"),"Second crew stole occupied gun");
            foreach(var render in field.GetComponentsInChildren<Renderer>())Record("VIEW "+render.name+" mesh="+(render.GetComponent<MeshFilter>()?.sharedMesh?.name??"skinned"));Capture(field.transform.position);Record("PASS timed F7 zero-height site -> physical field gun, exactly120 materials, separate3-person crew and exclusive occupancy.");
            var targetDef=Encyclopedia.i.vehicles.First(d=>d.name=="UGV1_grenade");var target=Spawner.i.SpawnVehicle(targetDef.unitPrefab,(field.transform.position+Vector3.forward*160).ToGlobalPosition(),Quaternion.identity,Vector3.zero,other,"23mm target",1,true,null);target.HQ.Value=other;UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            target.enabled=false;target.radarAlt=0;foreach(var p in target.GetAllParts())if(p.rb!=null)p.rb.isKinematic=true;foreach(var t in target.GetComponentsInChildren<Turret>(true))t.enabled=false;
            var report=new TrackingInfo(target);report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;own.trackingDatabase[target.persistentID]=report;
            float hp=target.GetAllParts().Sum(p=>p.hitPoints);int ammo=field.Gun.GetAmmoTotal(),locks=0;until=Time.time+12;
            // Native autonomous acquisition is required; never force a target
            // or call Fire here. Synthetic floor is the target's ground datum.
            while(Time.time<until&&!target.disabled&&target.GetAllParts().Sum(p=>p.hitPoints)>=hp)
            {
                report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;
                if(field.Turret.GetTarget()==target)locks++;await UniTask.WaitForFixedUpdate();
            }
            Record("FIRE locks="+locks+" rounds="+(ammo-field.Gun.GetAmmoTotal())+" damage="+(hp-target.GetAllParts().Sum(p=>p.hitPoints)));
            Check(locks>0&&field.Gun.GetAmmoTotal()<ammo&&(target.disabled||target.GetAllParts().Sum(p=>p.hitPoints)<hp),"Crewed native23mm failed actual damage");
            // A movement order immediately disables the gun and frees the whole crew.
            GroundMovement.SetDestination(crew,(crew.transform.position+Vector3.back*25).ToGlobalPosition(),true);await UniTask.Delay(300);Check(field.CrewId==0&&!field.CanFire,"Movement order did not release gun");NavigationPolicy.Hold(crew);
            FieldEmplacements.Apply(player,CrewPacket(1,second,field.Vehicle.persistentID.Id));until=Time.time+20;while(!field.CanFire&&Time.time<until)await UniTask.Yield();Check(field.CanFire,"Replacement crew could not operate");
            second.Members[1].Part.hitPoints=0;second.Members[2].Part.hitPoints=0;second.RefreshCasualties();await UniTask.Delay(300);Check(!field.CanFire&&field.CrewId==0,"Insufficient surviving crew kept firing");
            // Actual native finite supply service while the weapon is uncrewed.
            var supply=Spawn(18,field.transform.position+Vector3.left*3,own);await UniTask.Delay(650);var rearmer=supply.GetComponent<Rearmer>();F.Set(field.Gun,"bulletsLoaded",0);F.Set(field.Gun,"magazines",0);field.Gun.ammo=0;station.AccountAmmo();float stock=rearmer.Capacity;int supplied;
            Check(rearmer.ProcessRearmRequest(field.Vehicle,out supplied),"Native supply refused field gun");await UniTask.Delay(200);Check(field.Gun.GetAmmoTotal()==200&&rearmer.Capacity<stock,"Field gun rearm not finite/complete");
            Record("PASS actual native23mm bullet damage, moving crew release, replacement/exclusive crew, casualty shutdown and finite200-round rearm.");
            // Load the game's hook, connect through Aircraft's native attachment
            // entry point, and check its real joint (no custom rope simulation).
            var aircraftDef=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));var loadout=new Loadout();bool hookLoaded=false;
            foreach(var set in aircraftDef.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets){var mount=!hookLoaded?set.weaponOptions.FirstOrDefault(m=>m!=null&&m.slingloadHook):null;loadout.WeaponSlots().Add(mount);hookLoaded|=mount!=null;}
            Check(hookLoaded,"Native Ibis hook not available");var a=Spawner.i.SpawnAircraft(null,aircraftDef.unitPrefab,loadout,1,default(LiveryKey),(field.transform.position+Vector3.up*12).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Field071 native hook",1,1);a.HQ.Value=own;await UniTask.Delay(250);
            a.enabled=false;foreach(var p in a.GetAllParts())if(p.rb!=null){p.rb.isKinematic=true;p.rb.useGravity=false;}a.rb.isKinematic=true;
            try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException e){if(!e.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            var hook=a.weaponStations.SelectMany(s=>s.Weapons).OfType<SlingloadHook>().FirstOrDefault()??a.GetComponentInChildren<SlingloadHook>(true);Check(hook!=null,"Hook did not load");
            a.SetSlingLoadAttachment(field.Vehicle,(SlingloadHook.DeployState)2);await UniTask.Delay(250);
            Check(hook.GetSuspendedUnit()==field.Vehicle&&field.Vehicle.IsSlung()&&F.Get<ConfigurableJoint>(hook,"joint")?.connectedBody==field.Vehicle.rb&&!field.CanFire,"Native hook attachment/joint failed");
            float beforeY=field.transform.position.y;var bodies=a.GetAllParts().Where(p=>p.rb!=null).Select(p=>p.rb).Concat(new[]{a.rb}).Distinct().ToArray();for(int step=0;step<250;step++){foreach(var rb in bodies)rb.position+=Vector3.up*.08f;Physics.SyncTransforms();await UniTask.WaitForFixedUpdate();}await UniTask.Delay(500);
            Record("SLING suspended="+field.Vehicle.IsSlung()+" rise="+(field.transform.position.y-beforeY)+" ammo="+field.Gun.GetAmmoTotal());Check(field.Vehicle.IsSlung()&&hook.GetSuspendedUnit()==field.Vehicle&&field.transform.position.y>beforeY+.5f,"Native sling joint did not retain and lift field gun");
            a.SetSlingLoadAttachment(field.Vehicle,(SlingloadHook.DeployState)3);await UniTask.Delay(2500);Check(!field.Vehicle.IsSlung()&&!field.CanFire&&field.Gun.GetAmmoTotal()==200,"Sling release lost gun or ammunition");
            Check(Mathf.Abs(field.transform.position.y-y)<3,"Released gun fell through supporting ground");Record("PASS native Ibis hook -> real joint -> physical lift -> release/landing, retained gun identity/ammunition and no suspended firing.");
            Record("PASS all focused field-emplacement checks; ordinary flight, remote peers, larger weapon types and persistent crew assignments remain separate.");
        }
    }
}
