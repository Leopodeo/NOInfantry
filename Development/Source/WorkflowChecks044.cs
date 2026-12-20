using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    internal static class WorkflowChecks044
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"workflow044.txt"),text+"\n");Plugin.Log.LogInfo("WORKFLOW044 "+text);}
        private static void Refresh(SquadCommandUI ui)=>AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(ui,null);
        internal static async UniTask Run(SquadCommandUI ui,CommandMapView map,Player player,FactionHQ own,FactionHQ enemy,Aircraft carrier,Squad ground,Squad flight,Squad carried,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"workflow044.txt"),"Native UI reuse, modes, hold-fire, LZ lifecycle, held LATGM size and charge placement/power.\n");
            // Force the exact pooled-row lifecycle in the player's exception:
            // display, hide, then reuse a disabled Button and its disabled label.
            foreach(bool mode in new[]{false,true,false,true}){F.Set(ui,"mapMode",mode);Refresh(ui);}
            foreach(var button in F.Get<List<Button>>(ui,"aboardPool"))button.gameObject.SetActive(false);
            foreach(var button in F.Get<List<Button>>(ui,"rowPool"))button.gameObject.SetActive(false);
            F.Set(ui,"advancedMode",false);Refresh(ui);F.Set(ui,"advancedMode",true);Refresh(ui);F.Set(ui,"advancedMode",false);Refresh(ui);
            Check(map.HasTerrain,"Map terrain did not recover after repeated roster rebuilds");
            // Reproduce a persistent controller surviving a mission canvas.
            UnityEngine.Object.DestroyImmediate(F.Get<GameObject>(ui,"canvas"));
            AccessTools.Method(typeof(SquadCommandUI),"Show").Invoke(ui,null);
            map=F.Get<CommandMapView>(ui,"commandMap");Refresh(ui);
            Check(map!=null&&map.HasTerrain,"F7 failed to rebuild after its prior scene canvas was destroyed");
            Record("PASS actual hidden ON BOARD/AVAILABLE row and advanced-control reuse: no NullReferenceException; native terrain remains loaded.");
            var selected=F.Get<HashSet<uint>>(ui,"selected");selected.Clear();selected.Add(ground.Vehicle.persistentID.Id);Refresh(ui);
            var controls=F.Get<Dictionary<byte,Button>>(ui,"controls");
            controls[15].onClick.Invoke();Check(ground.HoldFire,"F7 HOLD FIRE did not reach host squad state");
            Check(ground.Members.All(m=>!ground.CanFire(m.Weapon)&&(m.Secondary==null||!ground.CanFire(m.Secondary))),"Hold fire permits an owned weapon");
            var state=SquadState.Capture(ground);using(var buffer=new MemoryStream())using(var writer=new BinaryWriter(buffer)){SquadNet.WriteState(writer,state);buffer.Position=0;Check(SquadNet.ReadState(new BinaryReader(buffer)).HoldFire,"Hold-fire state lost in wire codec");}
            controls[15].onClick.Invoke();Check(!ground.HoldFire,"F7 weapons-free did not restore permission");
            var plan=ParachutePlan.For(carrier);for(int i=0;i<3;i++){byte expected=(byte)((ParachutePlan.For(carrier).Mode+1)%3);controls[17].onClick.Invoke();Check(ParachutePlan.For(carrier).Mode==expected,"F7 jump-mode control did not cycle STANDARD/HALO/HAHO");}
            Check(ParachutePlan.For(carrier).Mode==plan.Mode,"Jump-mode full cycle changed the original selection");
            Record("PASS F7 hold/weapons-free buttons, every owned-weapon firing gate, hold-fire wire codec and all three F7 jump modes.");
            // Use the runtime flights already emitted by the native cargo test.
            var point=flight.Flight.LZ;CommandLandingZones.Add(point);Check(CommandLandingZones.Active!=null,"Could not establish active test LZ");map.SavedZones();Check(F.Get<Dictionary<int,Button>>(map,"savedZones").Count>0,"LZ marker was not drawn before completion");
            var oldMode=carried.Mode;var oldFlight=carried.Flight;carried.enabled=false;flight.enabled=false;
            var phases=flight.Flight.Members.Select(m=>m.Phase).ToArray();
            carried.Mode=SquadMode.Paradropping;carried.Flight=new AirDrop{HasLZ=true,LZ=point,Members=Enumerable.Range(0,carried.Members.Length).Select(i=>new FlightMember{Phase=FlightPhase.Chute}).ToArray()};
            void Poll(){AccessTools.Field(typeof(CommandLandingZones),"nextPoll").SetValue(null,0f);CommandLandingZones.Tick();}
            Poll();foreach(var member in flight.Flight.Members)member.Phase=FlightPhase.Landing;Poll();Check(CommandLandingZones.Active!=null,"LZ cleared while another squad is descending");
            foreach(var member in carried.Flight.Members)member.Phase=FlightPhase.Landing;Poll();
            Check(CommandLandingZones.Active==null&&!ParachutePlan.For(carrier).HasLZ&&!CommandLandingZones.Contains(point)&&flight.Flight.HasLZ,"LZ completion retained marker/active plan or changed released flight");
            map.SavedZones();Check(F.Get<Dictionary<int,Button>>(map,"savedZones").Count==0,"Completed saved LZ map marker survived cleanup");
            carried.Mode=oldMode;carried.Flight=oldFlight;for(int i=0;i<phases.Length;i++)flight.Flight.Members[i].Phase=phases[i];
            Record("PASS active LZ waits for both squads' landed phases, then removes actual map marker/future active plan and retains immutable flight LZ.");
            var weaponVisual=SoldierAppearance.CreateLauncher("LightRPG",new GameObject("Scaled launcher parent").transform);Check(weaponVisual!=null,"Actual authored LightRPG bundle prefab missing");
            float length=LauncherVisualScale.Length(weaponVisual);Check(length>.79f&&length<.85f,"Held light launcher size not normalized: "+length);
            Record("PASS actual Blueprinter LightRPG/LATGM held visual length="+length.ToString("F3")+"m.");UnityEngine.Object.Destroy(weaponVisual.transform.parent.gameObject);
            var auger=Encyclopedia.i.missiles.First(d=>d.jsonKey=="bomb_penetrator1"||d.unitName.Contains("Auger")).unitPrefab.GetComponent<Missile>();
            var charge=InfantryProjectiles.Charge.unitPrefab.GetComponent<Missile>();var shell=Encyclopedia.i.missiles.First(d=>d.jsonKey=="Shell_155mm_guided").unitPrefab.GetComponent<Missile>();
            Check(charge.GetYield()==auger.GetYield()&&charge.GetPierce()==auger.GetPierce(),"Charge does not match native Auger explosive/penetration power");
            var warhead=F.Get<object>(charge,"warhead");var baseWarhead=F.Get<object>(shell,"warhead");var augerWarhead=F.Get<object>(auger,"warhead");
            var composite=F.Get<GameObject>(warhead,"airEffect");
            Check(composite.GetComponent<CompactDemolitionBlast>()!=null&&composite.transform.Find("Compact artillery visual")!=null&&composite.GetComponentInChildren<Shockwave>(true)!=null&&
                composite.transform.Find("Native blast damage (invisible)").GetComponentsInChildren<Renderer>(true).All(r=>r.forceRenderingOff),"Charge lacks native blast damage or exposes Auger presentation");
            var building=(Building)Spawner.i.SpawnUnit(Encyclopedia.i.buildings.First(d=>d.name=="Emplacement1_ATGM"),new Vector3(500,y+.1f,200),Quaternion.identity,Vector3.zero,null,null);building.HQ.Value=enemy;
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.SetParent(building.transform,false);wall.transform.localPosition=new Vector3(0,2,0);wall.transform.localScale=new Vector3(8,4,8);Physics.SyncTransforms();
            Check(Demolition.Wall(building,building.transform.position+new Vector3(9,1,0),out var contact,out var normal),"Exact target wall ray did not find a surface");var planted=contact-normal*.03f;
            Check(Vector3.Distance(wall.GetComponent<Collider>().ClosestPoint(planted),planted)<.01f,"Charge point is outside target wall");
            var round=Spawner.i.SpawnMissile(InfantryProjectiles.Charge,planted,Quaternion.identity,Vector3.zero,building,ground.Vehicle);round.GetComponent<DemolitionFuse>().StartFuse();await UniTask.Delay(120);
            Check(round.ownerID==ground.Vehicle.persistentID&&round.targetID==building.persistentID&&Vector3.Distance(round.transform.position,planted)<.05f,"Native planted charge lost target/owner/wall anchor");
            Record("PASS charge native Auger yield="+charge.GetYield()+", penetration="+charge.GetPierce()+", artillery-shell VFX retained; actual native charge remains anchored3cm inside exact target wall with correct ownership.");
            Check(Demolition.WithdrawalDistance>=100f,"Auger-power charge retained the old22m withdrawal");
            Record("Charge native armor FX="+F.Get<GameObject>(warhead,"armorEffect")?.name+" shockwave="+(F.Get<GameObject>(warhead,"armorEffect")?.GetComponentInChildren<Shockwave>(true)!=null));
            var specialist=(DemolitionWeapon)flight.Members.Single(m=>m.Role==Role.Demolition).Secondary;
            Check(specialist.Plant(flight,building,planted),"Normal charge plant rejected valid target");
            var extended=UnityEngine.Object.FindObjectsOfType<DemolitionFuse>().First(f=>f.gameObject!=round.gameObject);
            float remaining=F.Get<float>(extended,"expires")-Time.time;
            Check(remaining>40f,"Normal Auger-power charge did not allow a full withdrawal before detonation");
            Record("PASS normal charge Plant reserves "+remaining.ToString("F1")+"s fuse for "+Demolition.WithdrawalDistance.ToString("F0")+"m withdrawal.");UnityEngine.Object.Destroy(extended.gameObject);
            UnityEngine.Object.Destroy(wall);
            float hp=building.GetAllParts().Sum(p=>Mathf.Max(0,p.hitPoints));float until=Time.time+17f;
            while(Time.time<until&&building.GetAllParts().Sum(p=>Mathf.Max(0,p.hitPoints))>=hp)await UniTask.Yield();
            Record("Charge actual target HP "+hp+" -> "+building.GetAllParts().Sum(p=>Mathf.Max(0,p.hitPoints)));
            Check(building.disabled||building.GetAllParts().Sum(p=>Mathf.Max(0,p.hitPoints))<hp,"Auger-power native charge did not damage actual target after fuse");
            Refresh(ui);await CargoStyleChecks.Capture(F.Get<GameObject>(ui,"canvas").GetComponent<Canvas>(),"f7-recovered044.png");
        }
    }
}
