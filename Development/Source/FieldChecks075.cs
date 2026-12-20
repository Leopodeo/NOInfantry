using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class FieldChecks075
    {
        private static string PathFor(string name)=>Path.Combine(BepInEx.Paths.GameRootPath,name);
        private static void Check(bool pass,string message){if(!pass)throw new Exception("Field075: "+message);}
        private static void Record(string message){File.AppendAllText(PathFor("field075.txt"),message+"\n");Plugin.Log.LogInfo("FIELD075 "+message);}

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y,float targetDistance=700)
        {
            File.WriteAllText(PathFor("field075.txt"),"Field commands, actual crew and shell tests\n");
            var how=FieldEmplacements.Spawn(3,own,new Vector3(80,y+.08f,0),Quaternion.identity);
            var aa=FieldEmplacements.Spawn(0,own,new Vector3(-100,y+.08f,0),Quaternion.identity);
            var crew=IndirectChecks068.Spawn(22,new Vector3(80,y+.09f,-8),own);crew.HoldFire=false;
            var aaCrew=IndirectChecks068.Spawn(22,new Vector3(-100,y+.09f,-8),own);aaCrew.HoldFire=false;
            var reinforcement=IndirectChecks068.Spawn(0,new Vector3(95,y+.09f,-8),own);reinforcement.HoldFire=false;
            await UniTask.Delay(300);
            var command=how.GetComponent<UnitCommand>();
            var move=AccessTools.Method(typeof(UnitCommand),"ServerSetDestination");
            var order=(how.transform.position+Vector3.forward*25).ToGlobalPosition();
            move.Invoke(command,new object[]{order,null,false});
            Check(!how.Repositioning,"Native AI order started player emplacement movement.");

            var ui=UnityEngine.Object.FindObjectOfType<SquadCommandUI>()??
                new GameObject("Field075 F7").AddComponent<SquadCommandUI>();
            SquadCommandUI.Toggle();
            Check(F.Get<GameObject>(ui,"canvas")!=null,"F7 did not open.");
            var canvas=F.Get<GameObject>(ui,"canvas").GetComponent<Canvas>();
            var select=F.Get<HashSet<uint>>(ui,"selected");
            var refresh=AccessTools.Method(typeof(SquadCommandUI),"Refresh");
            var map=F.Get<CommandMapView>(ui,"commandMap");
            var roster=F.Get<RectTransform>(ui,"rows");
            uint gunId=how.Vehicle.persistentID.Id;
            var row=roster.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.GetComponentInChildren<TMP_Text>().text.Contains("155mm Howitzer #"+gunId));
            Check(row!=null,"Howitzer missing from friendly roster.");
            row.onClick.Invoke();
            var controls=F.Get<Dictionary<byte,Button>>(ui,"controls");
            Check(select.Contains(gunId)&&controls[0].gameObject.activeInHierarchy&&F.Get<Button>(ui,"mapFire").gameObject.activeInHierarchy,"Roster selection did not expose controls.");
            select.Clear();refresh.Invoke(ui,null);Canvas.ForceUpdateCanvases();map.Fit();
            var screen=RectTransformUtility.WorldToScreenPoint(null,map.Viewport.TransformPoint(map.Project(how.transform.position.ToGlobalPosition())));
            map.OnPointerClick(new PointerEventData(EventSystem.current){position=screen,button=PointerEventData.InputButton.Left});
            Check(select.Contains(gunId),"Howitzer map icon did not select the unit.");
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)await CargoStyleChecks.Capture(canvas,"field075-f7.png");

            select.Clear();select.Add(crew.Vehicle.persistentID.Id);refresh.Invoke(ui,null);Canvas.ForceUpdateCanvases();
            F.Get<Button>(ui,"crewWeapon").onClick.Invoke();
            AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(ui,new object[]{how.transform.position.ToGlobalPosition(),0,gunId});
            Check(how.AssignedCrew==3,"MAN WEAPON did not assign all three howitzer slots.");
            CheckVisibleButtons(canvas);
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)await CargoStyleChecks.Capture(canvas,"field075-crew.png");
            aa.Assign(aaCrew);
            Check(aa.AssignedCrew==2&&FieldOperators.Count(aaCrew)==2,"AA did not reserve two operators.");
            float until=Time.time+24;
            while((!aa.CanFire||!how.CanFire)&&Time.time<until)await UniTask.Yield();
            if(!aa.CanFire||!how.CanFire)
                foreach(var field in new[]{aa,how})
                    foreach(var operatorState in FieldOperators.Operators(field))
                    {
                        var position=operatorState.World.ToLocalPosition();
                        var goal=field.Slot(operatorState.Slot);
                        Record(field.Kind+" slot "+operatorState.Slot+" at "+position+" goal "+goal+
                            " path "+(operatorState.Path?.Points.Count??0)+" speed "+operatorState.Speed+
                            " body velocity "+field.Vehicle.rb.velocity.magnitude);
                    }
            Check(aa.CanFire&&how.CanFire,"Crew did not reach operating positions: "+aa.Status+" / "+how.Status);
            var casualty=FieldOperators.Operators(how).First().Member;
            casualty.Part.hitPoints=0;crew.RefreshCasualties();await UniTask.Delay(150);
            Check(!how.CanFire&&how.AssignedCrew==2&&aa.CanFire,"Losing one howitzer operator did not halt firing.");
            how.Assign(reinforcement);
            Check(how.AssignedCrew==3&&FieldOperators.Count(reinforcement)==1&&FieldOperators.Count(crew)==2,"Reinforcements did not fill only the empty slot.");
            Record("PASS F7 map/roster selection, visible actions, button bounds, two-person AA and three-person howitzer crews, casualty and replacement.");

            select.Clear();select.Add(gunId);refresh.Invoke(ui,null);
            move.Invoke(command,new object[]{order,player,false});
            Check(how.Repositioning,"Native player move did not enter repositioning.");
            controls[0].onClick.Invoke();
            Check(!how.Repositioning,"F7 HOLD did not cancel the native move.");
            move.Invoke(command,new object[]{order,player,false});
            var point=(how.transform.position+Vector3.forward*550).ToGlobalPosition();point.y=0;
            F.Get<Button>(ui,"mapFire").onClick.Invoke();
            AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(ui,new object[]{point,0,0u});
            Check(!how.Repositioning&&IndirectFire.Visible(own).Any(m=>m.TargetId==0&&m.Crews.Contains(gunId)),"F7 fire click did not replace pending move.");
            SquadCommandUI.CloseMenu();
            int ammo=how.Gun.GetAmmoTotal();
            until=Time.time+55;
            float sample=0;
            while(IndirectFire.Visible(own).Any(m=>m.Crews.Contains(gunId))&&Time.time<until)
            {
                if(Time.time>=sample)
                {
                    sample=Time.time+6;
                    var mission=IndirectFire.Visible(own).First(m=>m.Crews.Contains(gunId));
                    var flights=mission.Flights.Where(m=>m!=null&&!m.disabled).Select(m=>
                        "distance "+Vector3.Distance(m.transform.position,mission.Point.ToLocalPosition()).ToString("F1")+
                        " speed "+m.rb.velocity.magnitude.ToString("F0"));
                    Record("Point mission "+mission.Remaining+" remaining | "+how.GetComponent<FieldHowitzer>().FireStatus+
                        " | "+MortarTrajectory.Problem(how.Gun)+" | "+string.Join(" / ",flights));
                }
                await UniTask.Delay(80);
            }
            Record("Point mission ammo "+ammo+" -> "+how.Gun.GetAmmoTotal()+" | "+how.GetComponent<FieldHowitzer>().FireStatus);
            Check(ammo-how.Gun.GetAmmoTotal()==3&&!IndirectFire.Visible(own).Any(m=>m.Crews.Contains(gunId)),
                "Point fire did not finish a three-round mission.");
            Record("PASS actual F7 fire mission replaces movement, reloads and launches three native custom rounds, then clears the order.");

            var approach=(how.transform.position+Vector3.forward*targetDistance+Vector3.up*.25f).ToGlobalPosition();
            if(targetDistance>800)
            {
                var targetPad=GameObject.CreatePrimitive(PrimitiveType.Cube);
                targetPad.layer=PhysicsLayers.Statics;
                targetPad.transform.position=approach.ToLocalPosition()-Vector3.up*.50f;
                targetPad.transform.localScale=new Vector3(2200f,.5f,600f);
                Physics.SyncTransforms();
            }
            var target=IndirectChecks068.Target(approach.ToLocalPosition(),enemy);target.radarAlt=0;
            IndirectChecks068.Observe(own,target);
            var response=IndirectFire.Apply(player,IndirectFire.EncodeUnits(new[]{how.Vehicle},approach,target.persistentID.Id));
            Check(response.StartsWith("Enemy target queued"),response);
            Missile shell=null;
            until=Time.time+22;
            while(shell==null&&Time.time<until)
            {
                IndirectChecks068.Observe(own,target);
                shell=IndirectFire.Visible(own).Where(m=>m.TargetId==target.persistentID.Id).SelectMany(m=>m.Flights).FirstOrDefault();
                await UniTask.Yield();
            }
            Check(shell!=null,"No guided round launched at reported vehicle.");
            var seeker=shell.GetComponent<InertialSeekerShell>();
            Check(F.Get<bool>(seeker,"useDatalink")&&F.Get<float>(shell,"finArea")>0&&F.Get<float>(shell,"torque")>0,
                "Shell has no native steering authority.");
            float before=target.GetAllParts().Sum(p=>p.hitPoints);
            var lateral=Vector3.right*7;
            float best=float.MaxValue;
            until=Time.time+Mathf.Max(23,targetDistance*.008f);
            while(shell!=null&&!shell.disabled&&Time.time<until)
            {
                var destination=target.transform.position+lateral*Time.fixedDeltaTime;
                target.rb.position=destination;target.transform.position=destination;
                IndirectChecks068.Observe(own,target);
                best=Mathf.Min(best,Vector3.Distance(shell.transform.position,target.transform.position));
                await UniTask.WaitForFixedUpdate();
            }
            float damage=before-target.GetAllParts().Sum(p=>p.hitPoints);
            Record("Guided shell at "+targetDistance+" m initial range, closest tracked sample "+best.ToString("F1")+" m, damage "+damage.ToString("F1"));
            Check(damage>0||target.disabled,"Guided shell did not damage the moving target.");
            Record("PASS actual guided shell tracks and damages a moving reported vehicle.");
        }

        private static void CheckVisibleButtons(Canvas canvas)
        {
            Canvas.ForceUpdateCanvases();
            var panel=canvas.transform.Find("Squad selection");
            var buttons=panel.GetComponentsInChildren<Button>().Where(b=>b.transform.parent==panel).ToArray();
            for(int i=0;i<buttons.Length;i++)
            {
                var a=Bounds((RectTransform)buttons[i].transform);
                for(int j=i+1;j<buttons.Length;j++)
                    Check(!a.Overlaps(Bounds((RectTransform)buttons[j].transform)),"Overlapping buttons "+buttons[i].name+" / "+buttons[j].name);
            }
        }

        private static Rect Bounds(RectTransform transform)
        {
            var corners=new Vector3[4];transform.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
        }
    }
}
