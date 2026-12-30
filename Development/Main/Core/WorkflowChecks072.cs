using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
namespace NOInfantry.Squads
{
    internal static class WorkflowChecks072
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception("Workflow072: "+text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"workflow072.txt"),text+"\n");Plugin.Log.LogInfo("WORKFLOW072 "+text);}
        internal static async UniTask Run(Player player,FactionHQ own,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"workflow072.txt"),"Native equipment UI/departure spawn funds/sites; shared portable23mm model/muzzle; engineer clearance. Host controlled, player/remote separate.\n");
            var def=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));var aircraft=def.unitPrefab.GetComponent<Aircraft>();
            var canvasGo=new GameObject("Workflow072 native cargo UI",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));var canvas=canvasGo.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            var donor=NativeTransportView.Donor();int quantity=0;
            var view=NativeCargoView.Build(canvasGo.transform,canvas,donor,donor.GetComponentInChildren<TMP_Text>(true),null,(i,d)=>{},()=>{},()=>{},null,null,()=>quantity,q=>quantity=q);
            view.Root.SetActive(true);var tab=view.Root.GetComponentsInChildren<Button>(true).Single(b=>b.GetComponentInChildren<TMP_Text>(true)?.text=="EMPLACEMENTS");tab.onClick.Invoke();Check(view.FieldPage.activeInHierarchy,"Equipment tab did not open separate page");view.FieldPlus.onClick.Invoke();view.FieldPlus.onClick.Invoke();Check(quantity==2&&view.FieldQuantity.text=="2","Equipment quantities did not update");view.Root.SetActive(false);UnityEngine.Object.Destroy(canvasGo);Record("PASS native-styled separate Emplacements page, independent quantity and click callbacks.");
            FieldLoadout.Set(aircraft,2);Check(FieldLoadout.Count(aircraft)==2&&FieldLoadout.Requested(player,def)==2,"Saved aircraft selection not accepted by host preset");
            var padDef=Encyclopedia.i.buildings.First(d=>d.unitPrefab.GetComponentsInChildren<Hangar>(true).Length>0&&(d.unitName.IndexOf("helipad",StringComparison.OrdinalIgnoreCase)>=0||d.name.IndexOf("helipad",StringComparison.OrdinalIgnoreCase)>=0));
            var pad=Spawner.i.SpawnUnit(padDef,new Vector3(200,y,200),Quaternion.identity,Vector3.zero,null,null);pad.HQ.Value=own;await UniTask.Delay(200);var hangar=pad.GetComponentInChildren<Hangar>(true);var loadout=new Loadout();foreach(var set in aircraft.weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            float funds=own.factionFunds;own.SetFunds(0);var old=FieldEmplacements.Live.ToArray();
            var plane=Spawner.i.SpawnAircraft(player,def.unitPrefab,loadout,1,default(LiveryKey),new Vector3(200,y+3,200).ToGlobalPosition(),Quaternion.identity,Vector3.zero,hangar,own,"Preset072",1,1);await UniTask.Delay(1200);
            var guns=FieldEmplacements.Live.Where(g=>g!=null&&!old.Contains(g)).ToArray();Check(guns.Length==2,"Actual player+Hangar aircraft spawn did not place two emplacements");
            Check(Mathf.Abs(own.factionFunds)<.001f,"Spawning emplacements used faction funds");Check(Vector3.Distance(guns[0].transform.position,guns[1].transform.position)>4,"Multiple guns overlapped");Check(guns.All(g=>(g.transform.position-plane.transform.position).sqrMagnitude>18f*18f&&!g.CanFire&&g.CrewId==0),"Departure gun placed in aircraft or crewed itself");
            Check(FieldLoadout.Count(aircraft)==0&&FieldLoadout.Requested(player,def)==0,"Departure did not clear the player and host selections.");
            FieldLoadout.Sync(aircraft);
            Spawner.i.SpawnAircraft(player,def.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(240,y+3,200).ToGlobalPosition(),Quaternion.identity,Vector3.zero,hangar,own,"Second departure",1,1);
            await UniTask.Delay(800);
            Check(FieldEmplacements.Live.Count(g=>g!=null&&!old.Contains(g))==2,"Respawn duplicated the departed emplacements");
            own.SetFunds(funds);
            Record("PASS actual aircraft and native Hangar place two free uncrewed guns, clear the local and host selections, and avoid respawn duplicates.");
            var team=IndirectChecks068.Spawn(11,pad.transform.position+new Vector3(-380,.1f,-40),own);team.HoldFire=true;NavigationPolicy.Hold(team);team.SetDugIn(true);await UniTask.Delay(500);
            var member=team.Members.First(m=>AirDefense.HasCannon(team.Spec,m.Role));var root=member.Part.transform.Find("Shared native23mm model");Check(root!=null&&root.gameObject.activeSelf,"Paratrooper AA has no shared model: mode="+team.Mode+" dug="+team.DugIn+" moving="+team.HasDestination+" speed="+team.WalkingSpeed+" root="+(root!=null));Check(root.GetComponentsInChildren<MeshFilter>().Any(f=>f.sharedMesh!=null&&f.sharedMesh.name.Contains("emplacement1_25mm")),"Portable AA still uses old placeholder model");
            var gun=(Gun)member.Weapon;var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];var before=muzzle.forward;await UniTask.Delay(400);Check(Vector3.Angle(before,muzzle.forward)<2,"Visual muzzle orientation feeds back/oscillates");Check(!member.Model.Tripod.activeSelf,"Old tripod still overlaps native model");Check(root.GetComponentsInChildren<Weapon>(true).Length==0&&root.GetComponentsInChildren<Collider>(true).Length==0,"Visual copy duplicated weapons/colliders");Record("PASS native23mm mesh shared with airborne AA, stable muzzle and visual-only copy without duplicate gun/collision.");
            // IndirectChecks068.Spawn intentionally empties all secondaries,
            // which includes engineer construction supplies. Use a fresh team.
            var vehicle=Spawner.i.SpawnVehicle(Catalog.Definitions[21].unitPrefab,(pad.transform.position+new Vector3(-550,.1f,-350)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Engineer clearance072",1,true,null);vehicle.HQ.Value=own;UnitRegistry.persistentUnitLookup[vehicle.persistentID]=new PersistentUnit(vehicle,vehicle.persistentID);var engineer=vehicle.GetComponent<Squad>();engineer.Initialize();NavigationPolicy.Hold(engineer);engineer.HoldFire=true;await UniTask.Delay(200);var work=engineer.GetComponent<EngineeringWork>();var site=engineer.transform.position+Vector3.right*8;var start=engineer.transform.position;
            string answer=EngineeringWork.OrderGun(engineer,site.ToGlobalPosition());Check(answer.Contains("ordered"),"Engineer construction rejected: "+answer+" start="+start+" site="+site);float until=Time.time+27;while(work.LastGun==null&&Time.time<until)await UniTask.Yield();Check(work.LastGun!=null,"Engineer did not build");await UniTask.Delay(1800);Check(Vector3.Distance(engineer.transform.position,site)>Vector3.Distance(start,site)+1,"Engineers did not clear construction");
            Record("PASS engineers physically move away after construction; backward gait/facing is scoped to this clearance task.");
        }
    }
}
