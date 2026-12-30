using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;
namespace NOInfantry.Squads
{
    internal static class IndirectChecks072
    {
        private static void Check(bool value,string text){if(!value)throw new Exception("Indirect072: "+text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"indirect072.txt"),text+"\n");Plugin.Log.LogInfo("INDIRECT072 "+text);}
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"indirect072.txt"),"Native/F7 point replacement, retained enemy queues, exact marker projection and actual point salvo. Controlled host only.\n");
            var teams=new[]{IndirectChecks068.Spawn(19,new Vector3(-180,y+.1f,-300),own),IndirectChecks068.Spawn(19,new Vector3(0,y+.1f,-300),own),IndirectChecks068.Spawn(19,new Vector3(180,y+.1f,-300),own)};await UniTask.Delay(250);foreach(var s in teams)s.HoldFire=true;
            var points=new[]{new Vector3(-300,y,450).ToGlobalPosition(),new Vector3(0,y,550).ToGlobalPosition(),new Vector3(300,y,450).ToGlobalPosition()};
            for(int i=0;i<3;i++){var answer=IndirectFire.Apply(player,IndirectFire.Encode(new[]{teams[i]},points[i],0));Record(answer);Check(answer.StartsWith("Point mission set"),answer);}
            Check(IndirectFire.Visible(own).Count()==3,"Three independent point missions not retained");
            uint first=IndirectFire.Visible(own).Single(m=>m.Crews.Contains(teams[0].Vehicle.persistentID.Id)).Id;
            for(int i=0;i<10;i++){var p=points[0];p.x+=i*8;IndirectFire.Apply(player,IndirectFire.Encode(new[]{teams[0]},p,0));}
            Check(IndirectFire.Visible(own).Count()==3&&!IndirectFire.Visible(own).Any(m=>m.Id==first)&&teams.All(s=>IndirectFire.Visible(own).Count(m=>m.Crews.Contains(s.Vehicle.persistentID.Id))==1),"Point replacements accumulated or affected independent crews");
            var before=IndirectFire.Visible(own).Single(m=>m.Crews.Contains(teams[1].Vehicle.persistentID.Id)).Id;
            var rejected=IndirectFire.Apply(player,IndirectFire.Encode(new[]{teams[1]},new GlobalPosition(float.NaN,0,0),0));Check(IndirectFire.Visible(own).Any(m=>m.Id==before),"Invalid replacement discarded a valid order");
            var targets=new[]{IndirectChecks068.Target(new Vector3(-400,y+.1f,600),enemy),IndirectChecks068.Target(new Vector3(400,y+.1f,600),enemy)};await UniTask.Delay(120);foreach(var u in targets)IndirectChecks068.Observe(own,u);
            foreach(var u in targets)Check(IndirectFire.Apply(player,IndirectFire.Encode(new[]{teams[0]},u.transform.position.ToGlobalPosition(),u.persistentID.Id)).Contains("queued"),"Enemy queue rejected");
            Check(IndirectFire.Visible(own).Count(m=>m.TargetId!=0&&m.Crews.Contains(teams[0].Vehicle.persistentID.Id))==2&&!IndirectFire.Visible(own).Any(m=>m.TargetId==0&&m.Crews.Contains(teams[0].Vehicle.persistentID.Id)),"Target queue erased itself or retained a competing point");
            IndirectFire.Apply(player,IndirectFire.Encode(new[]{teams[0]},targets[0].transform.position.ToGlobalPosition(),targets[0].persistentID.Id));Check(IndirectFire.Visible(own).Count(m=>m.TargetId!=0)==1,"Repeat enemy click did not remove one queued target");
            Record("PASS ten point replacements/three independent units/invalid-order retention; enemy queue keeps multiple targets and repeat cancellation.");
            var native=DynamicMap.i;native.Maximize();await UniTask.Delay(120);var icons=F.Get<Dictionary<Unit,UnitMapIcon>>(native,"iconLookup");var selected=F.Get<List<MapIcon>>(native,"selectedIcons");selected.Clear();Check(icons.ContainsKey(teams[0].Vehicle),"Native selected icon missing");selected.Add(icons[teams[0].Vehicle]);
            var image=F.Get<GameObject>(native,"mapImage");var canvas=image.GetComponentInParent<Canvas>();var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;var oldScale=image.transform.localScale;var oldPos=image.transform.localPosition;
            foreach(float zoom in new[]{.7f,1f,3f})
            {
                await UniTask.Yield();IndirectFire.CancelCrew(teams[0]);image.transform.localScale=oldScale*zoom;image.transform.localPosition=oldPos+new Vector3(22,-17,0);IndirectMapMarkers.Refresh(native);Canvas.ForceUpdateCanvases();
                // Keep this empty-point click clear of enemy icon hit areas,
                // including at the most zoomed-out scale.
                var p=points[0];p.x+=3000;p.z+=2400;float factor=F.Get<float>(native,"mapDisplayFactor");var screen=RectTransformUtility.WorldToScreenPoint(camera,image.transform.TransformPoint(new Vector3(p.x*factor,p.z*factor,0)));
                bool invert=IndirectMapInput.TryPoint(native,screen,out var back);Record("PROJECT zoom="+zoom+" rect="+(image.GetComponent<RectTransform>()!=null)+" factor="+factor+" screen="+screen+" expected="+p+" actual="+back+" delta="+new Vector2(back.x-p.x,back.z-p.z).magnitude);Check(invert&&new Vector2(back.x-p.x,back.z-p.z).magnitude<.5f,"Native projection does not invert zoom/pan");
                var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Middle,position=screen};image.GetComponent<IndirectMapPointer>().OnPointerDown(data);
                var current=IndirectFire.Visible(own).Single(m=>m.Crews.Contains(teams[0].Vehicle.persistentID.Id));Check(current.TargetId==0&&new Vector2(current.Point.x-p.x,current.Point.z-p.z).magnitude<.5f,"Pointer target drift/queue interference: target="+current.TargetId+" expected="+p+" actual="+current.Point);
                IndirectMapMarkers.Refresh(native);Canvas.ForceUpdateCanvases();var cross=image.GetComponentsInChildren<RectTransform>(true).Single(t=>t.name=="Infantry strike cross"&&t.gameObject.activeSelf&&Vector3.Distance(t.localPosition,new Vector3(current.Point.x*factor,current.Point.z*factor,0))<.01f);
                Check(Vector2.Distance(screen,RectTransformUtility.WorldToScreenPoint(camera,cross.position))<.1f,"Cross is not centred on the actual aim point");
            }
            image.transform.localScale=oldScale;image.transform.localPosition=oldPos;native.Minimize();
            var f7=UnityEngine.Object.FindObjectOfType<SquadCommandUI>()??new GameObject("Indirect072 F7").AddComponent<SquadCommandUI>();SquadCommandUI.Toggle();var selection=F.Get<HashSet<uint>>(f7,"selected");selection.Clear();selection.Add(teams[1].Vehicle.persistentID.Id);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            var next=points[1];next.z+=250;AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(f7,new object[]{next,2,0u});Check(IndirectFire.Visible(own).Count(m=>m.Crews.Contains(teams[1].Vehicle.persistentID.Id))==1,"F7 added an obsolete point marker");
            Check(IndirectFire.Snapshot(own).Length<24000,"Owner snapshot too large");Record("PASS native pointer event projection under zoom/pan, exact separate X centre and cross-map point replacement; owner-bearing snapshot bounded.");SquadCommandUI.CloseMenu();
            foreach(var s in teams.Skip(1))IndirectFire.CancelCrew(s);var final=points[0];final.x+=60;IndirectFire.Apply(player,IndirectFire.Encode(new[]{teams[0]},final,0));var gun=(Gun)teams[0].Members.First(m=>m.Role==Role.Mortar).Weapon;int ammo=gun.GetAmmoTotal();teams[0].HoldFire=false;float until=Time.time+40;
            while(IndirectFire.Visible(own).Any()&&Time.time<until){MortarFireControl.Tick(teams[0]);await UniTask.Yield();}
            Check(!IndirectFire.Visible(own).Any()&&ammo-gun.GetAmmoTotal()==3,"Point mission did not fire exactly3/finish");IndirectMapMarkers.Refresh(native);Check(!image.GetComponentsInChildren<RectTransform>(true).Any(t=>t.name=="Infantry strike cross"&&t.gameObject.activeSelf),"Completed marker survived");Record("PASS actual native three-shell point salvo completes and removes its cross.");
        }
    }
}
