using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
namespace NOInfantry.Squads {
 internal static class FactionVisualChecks095 {
  static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
  static void Pose(GameObject go,string clip){var a=go.GetComponentInChildren<Animation>();a.Stop();a.Play(clip);a[clip].speed=0;a.Sample();a.Stop();foreach(var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))r.updateWhenOffscreen=true;}
  internal static async UniTask Run(float y) {
   var root=new GameObject("Visual inspection"); root.transform.position=new Vector3(150,y,60);
   var bdf=SoldierAppearance.CreateVisual(Role.Rifle,root.transform,InfantryFactionLook.BDF,true);var pala=SoldierAppearance.CreateVisual(Role.Rifle,root.transform,InfantryFactionLook.PALA,true);
   Check(bdf&&pala,"Missing soldier model"); bdf.transform.localPosition=Vector3.left*.61f;pala.transform.localPosition=Vector3.right*.61f;
   Pose(bdf,"Idle");Pose(pala,"Idle");
   await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
   using(var w=new StreamWriter(Path.Combine(BepInEx.Paths.GameRootPath,"faction095-inspect.txt"))) {
    foreach(var t in Resources.FindObjectsOfTypeAll<Texture2D>().Where(t=>t.name.IndexOf("roundel",StringComparison.OrdinalIgnoreCase)>=0))w.WriteLine($"ROUNDEL {t.name} {t.width}x{t.height}");
    foreach(var model in new[]{bdf,pala}) {
     w.WriteLine($"LOOK {model.GetComponent<FactionUniform>()?.Current}");
     foreach(var r in model.GetComponentsInChildren<Renderer>(true))w.WriteLine($"RENDERER {r.name} {r.bounds} materials {string.Join(",",r.sharedMaterials.Select(m=>m?.name+":"+m?.mainTexture?.name))}");
     foreach(var b in model.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Arm_L"||t.name=="Arm_R"||t.name=="Head"||t.name=="Spine"||t.name=="Forearm_L"||t.name=="Forearm_R"))w.WriteLine($"BONE {b.name} local={model.transform.InverseTransformPoint(b.position)} rotation={b.rotation.eulerAngles}");
    }
    foreach(var h in UnityEngine.Object.FindObjectsOfType<FactionHQ>())w.WriteLine("FACTION " + h.faction?.factionName);
   }
   var normalBdf=SoldierAppearance.CreateVisual(Role.Rifle,root.transform,InfantryFactionLook.BDF);var normalPala=SoldierAppearance.CreateVisual(Role.Rifle,root.transform,InfantryFactionLook.PALA);
   Check(bdf.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(m=>m.sharedMesh.name.Contains("refined sleeve fit")),"Shared sleeve tailoring not applied");
   Check(normalBdf.GetComponent<FactionUniform>().IsSpecialOps==false&&normalPala.GetComponent<FactionUniform>().IsSpecialOps==false,"Regular infantry accidentally uses SF palette");
   Check(normalBdf.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r=>r.sharedMesh).SequenceEqual(bdf.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r=>r.sharedMesh)),"BDF silhouette changed");
   Check(normalPala.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r=>r.sharedMesh).SequenceEqual(pala.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r=>r.sharedMesh)),"PALA silhouette changed");
   bdf.transform.localPosition=Vector3.left*.48f;pala.transform.localPosition=Vector3.right*.48f;normalBdf.transform.localPosition=Vector3.left*1.44f;normalPala.transform.localPosition=Vector3.right*1.44f;Pose(normalBdf,"Idle");Pose(normalPala,"Idle");
   await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
   EquipmentChecks088.Capture("faction095-lineup.png",root.transform.position+Vector3.up*.90f,new Vector3(0,.24f,4.7f),36);
   normalBdf.SetActive(false);normalPala.SetActive(false);
   EquipmentChecks088.Capture("faction095-comparison.png",root.transform.position+Vector3.up*.90f,new Vector3(0,.35f,3.8f),40);
   foreach(var model in new[]{bdf,pala}) {
    string name=model.GetComponent<FactionUniform>().Current.ToString(); var center=model.transform.position;var other=model==bdf?pala:bdf;other.SetActive(false);
    EquipmentChecks088.Capture("faction095-"+name+"-front.png",center+Vector3.up*.99f,new Vector3(.66f,.49f,2.5f),42);
    EquipmentChecks088.Capture("faction095-"+name+"-side.png",center+Vector3.up*1.22f,new Vector3(1.30f,.12f,.15f),36);
    EquipmentChecks088.Capture("faction095-"+name+"-other-side.png",center+Vector3.up*1.22f,new Vector3(-1.30f,.12f,.15f),36);other.SetActive(true);
   }
   Check(bdf.GetComponentsInChildren<MeshRenderer>(true).Count(r=>r.name.StartsWith("Faction shoulder patch"))==2,"BDF missing patches");
   Check(pala.GetComponentsInChildren<MeshRenderer>(true).Count(r=>r.name.StartsWith("Faction shoulder patch"))==2,"PALA missing patches");
   Pose(bdf,"Sit");Pose(pala,"Sit");await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
   EquipmentChecks088.Capture("faction095-seated.png",root.transform.position+Vector3.up*.70f,new Vector3(0,.45f,3.6f),39);
   Pose(bdf,"Walk");Pose(pala,"Walk");await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
   EquipmentChecks088.Capture("faction095-walking.png",root.transform.position+Vector3.up*.90f,new Vector3(3.0f,.45f,3.9f),39);
   Check(FactionUniform.Parse("Boscali Defense Force")==InfantryFactionLook.BDF&&FactionUniform.Parse("Primeva Armed Liberation Alliance")==InfantryFactionLook.PALA&&FactionUniform.Parse("Neutral")==InfantryFactionLook.Unknown,"Faction classification failed");
   File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"faction095-inspect.txt"),"PASS: two faction models, 4 shoulder patches, idle/sit/walk sample, correct label classification.\n");
   var hqs=UnityEngine.Object.FindObjectsOfType<FactionHQ>().Where(h=>h.faction!=null&&FactionUniform.Parse(h.faction.factionName)!=InfantryFactionLook.Unknown).GroupBy(h=>FactionUniform.Parse(h.faction.factionName)).Select(g=>g.First()).ToArray();
   Check(hqs.Length==2,"Missing both native faction HQs");
   int index=Array.FindIndex(Catalog.Specs,s=>s.Key=="CSAR_SF");Check(index>=0,"Missing special forces squad");
   foreach(var hq in hqs) {
    var look=FactionUniform.Parse(hq.faction.factionName);var location=new Vector3(look==InfantryFactionLook.BDF?-500:500,y+.03f,-500);
    var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,location.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Visual fixture",1,true,null);
    unit.HQ.Value=hq;UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);var squad=unit.GetComponent<Squad>();squad.Initialize();
    Check(FactionUniform.For(unit)==look,"Unit faction classification failed");
    await UniTask.WaitUntil(()=>squad.Members.All(m=>m.Part.GetComponentInChildren<FactionUniform>()?.Current==look&&m.Part.GetComponentInChildren<FactionUniform>()?.IsSpecialOps==true)).Timeout(TimeSpan.FromSeconds(15));
    var carrier=await MotorbikeChecks057.Carrier("Ibis",index,location+new Vector3(0,2.6f,20),hq);
    var cargo=Transport.Fresh(carrier).Single();var passengers=cargo.GetComponent<CabinPassengers>();passengers.Ensure(true);await UniTask.Delay(100);
    var views=cargo.GetComponentsInChildren<FactionUniform>(true);Check(views.Length==Catalog.Specs[index].Members.Length&&views.All(v=>v.Current==look&&v.IsSpecialOps),"Cabin preview faction differs from carrier");
    var layout=Cabin.For(carrier);var focus=carrier.transform.TransformPoint(new Vector3(0,layout.Floor+1.05f,layout.Rear+1.15f));var position=carrier.transform.TransformPoint(new Vector3(0,layout.Floor+1.10f,layout.Rear+.05f));EquipmentChecks088.Capture("faction095-"+look+"-cabin.png",focus,position-focus,76);
    passengers.Transfer(squad);await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
    Check(squad.Members.All(m=>m.Part.GetComponentInChildren<FactionUniform>()?.Current==look&&m.Part.GetComponentInChildren<FactionUniform>()?.IsSpecialOps==true),"Seat-to-squad presentation transfer lost faction");
    File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"faction095-inspect.txt"),"PASS: "+look+" actual unit faction, "+views.Length+" cabin previews and same-faction visual adoption.\n");
    squad.gameObject.SetActive(false);carrier.gameObject.SetActive(false);
    int regularIndex=Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD");var regularCarrier=await MotorbikeChecks057.Carrier("Ibis",regularIndex,location+new Vector3(0,2.6f,45),hq);var regularCargo=Transport.Fresh(regularCarrier).Single();regularCargo.GetComponent<CabinPassengers>().Ensure(true);await UniTask.Delay(100);var regularViews=regularCargo.GetComponentsInChildren<FactionUniform>(true);Check(regularViews.Length==Catalog.Specs[regularIndex].Members.Length&&regularViews.All(v=>v.Current==look&&!v.IsSpecialOps),"Regular cabin palette changed unexpectedly");var regularLayout=Cabin.For(regularCarrier);var regularFocus=regularCarrier.transform.TransformPoint(new Vector3(0,regularLayout.Floor+1.05f,regularLayout.Rear+1.15f));var regularPosition=regularCarrier.transform.TransformPoint(new Vector3(0,regularLayout.Floor+1.10f,regularLayout.Rear+.05f));EquipmentChecks088.Capture("faction095-"+look+"-regular-cabin.png",regularFocus,regularPosition-regularFocus,76);regularCarrier.gameObject.SetActive(false);
   }
   // Observe all authored specialist visual prototypes (without changing simulation behaviour).
   foreach(var faction in new[]{InfantryFactionLook.BDF,InfantryFactionLook.PALA})foreach(var role in new[]{Role.Rifle,Role.MachineGun,Role.AntiTank,Role.Manpads,Role.Sniper}){
     var model=SoldierAppearance.CreateVisual(role,root.transform,faction,true);Check(model&&model.GetComponent<FactionUniform>()?.Current==faction&&model.GetComponent<FactionUniform>()?.IsSpecialOps==true&&model.GetComponentsInChildren<MeshRenderer>(true).Count(r=>r.name.StartsWith("Faction shoulder patch"))==2,"Missing role insignia: "+faction+" "+role);model.SetActive(false);UnityEngine.Object.Destroy(model);
   }
      File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"faction095-inspect.txt"),"PASS: all ten faction/role combinations.\n");
   // Legacy authored visual when the native body setting is disabled.
   var setting=Plugin.IbisBodyModels;bool saved=setting.Value;bool autosave=setting.ConfigFile.SaveOnConfigSet;setting.ConfigFile.SaveOnConfigSet=false;setting.Value=false;
   try {
    bdf.SetActive(false);pala.SetActive(false);
    var f1=SoldierAppearance.CreateVisual(Role.Rifle,root.transform,InfantryFactionLook.BDF,true);var f2=SoldierAppearance.CreateVisual(Role.Rifle,root.transform,InfantryFactionLook.PALA,true);
    f1.transform.localPosition=Vector3.left*.61f;f2.transform.localPosition=Vector3.right*.61f;Pose(f1,"Idle");Pose(f2,"Idle");await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
    EquipmentChecks088.Capture("faction095-legacy.png",root.transform.position+Vector3.up*.9f,new Vector3(0,.35f,3.8f),40);
    foreach(var model in new[]{f1,f2}){var other=model==f1?f2:f1;other.SetActive(false);EquipmentChecks088.Capture("faction095-legacy-"+model.GetComponent<FactionUniform>().Current+"-side.png",model.transform.position+Vector3.up*1.22f,new Vector3(1.30f,.12f,.15f),36);other.SetActive(true);}
   } finally {setting.Value=saved;setting.ConfigFile.SaveOnConfigSet=autosave;}
   UnityEngine.Object.Destroy(root);
  }
 }
}
