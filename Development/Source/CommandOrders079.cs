using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class CommandOrders079
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}

        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float y)
        {
            string report=Path.Combine(BepInEx.Paths.GameRootPath,"orders079.txt");
            File.WriteAllText(report,"Native scene, command-map handlers and crewed howitzer.\n");
            var how=FieldEmplacements.Spawn(3,own,new Vector3(0,y+.08f,0),Quaternion.identity);
            var aa=FieldEmplacements.Spawn(0,own,new Vector3(-120,y+.08f,0),Quaternion.identity);
            var crew=IndirectChecks068.Spawn(22,new Vector3(0,y+.09f,-8),own);
            var mortar=IndirectChecks068.Spawn(19,new Vector3(130,y+.09f,0),own);
            crew.HoldFire=false;
            var first=IndirectChecks068.Target(new Vector3(0,y+.1f,520),enemy);
            var second=IndirectChecks068.Target(new Vector3(130,y+.1f,620),enemy);
            foreach(var target in new[]{first,second})
                foreach(var part in target.GetAllParts())part.hitPoints=100000;
            await UniTask.Delay(250);
            IndirectChecks068.Observe(own,first);
            IndirectChecks068.Observe(own,second);
            Check(!how.AutomaticFire&&aa.AutomaticFire,"Indirect and direct emplacement defaults are wrong.");

            var ui=UnityEngine.Object.FindObjectOfType<SquadCommandUI>()??
                new GameObject("Orders079").AddComponent<SquadCommandUI>();
            SquadCommandUI.Toggle();
            var refresh=AccessTools.Method(typeof(SquadCommandUI),"Refresh");
            var click=AccessTools.Method(typeof(SquadCommandUI),"MapClick");
            var selected=F.Get<HashSet<uint>>(ui,"selected");
            var controls=F.Get<Dictionary<byte,Button>>(ui,"controls");
            uint gunId=how.Vehicle.persistentID.Id,firstId=first.persistentID.Id,secondId=second.persistentID.Id;
            var firstAt=first.transform.position.ToGlobalPosition();
            var secondAt=second.transform.position.ToGlobalPosition();
            selected.Clear();selected.Add(gunId);selected.Add(mortar.Vehicle.persistentID.Id);
            refresh.Invoke(ui,null);
            how.Mobility.Order((how.transform.position-Vector3.right*8).ToGlobalPosition());
            Check(how.Repositioning,"Fixture could not start a normal move.");
            click.Invoke(ui,new object[]{firstAt,1,firstId});
            Check(!how.Repositioning&&IndirectFire.Visible(own).Single(m=>m.TargetId==firstId).Crews.Count==2,
                "F7 right-click failed to queue the enemy for both crews or left the gun moving.");
            click.Invoke(ui,new object[]{secondAt,1,secondId});
            Check(IndirectFire.Visible(own).Count(m=>m.TargetId!=0)==2,"A second enemy replaced the first.");
            click.Invoke(ui,new object[]{firstAt,1,firstId});
            Check(IndirectFire.Visible(own).All(m=>m.TargetId!=firstId),"Repeat right-click failed to remove just that target.");
            var clear=F.Get<Button>(ui,"clearFireMissions");
            Check(clear.gameObject.activeSelf,"Clear fire orders was hidden while a queue existed.");
            clear.onClick.Invoke();
            Check(!IndirectFire.Visible(own).Any(),"Shared clear did not clear both crew types.");
            click.Invoke(ui,new object[]{firstAt,0,firstId});
            Check(!IndirectFire.Visible(own).Any(),"Normal left-click issued a fire order.");
            selected.Add(gunId);refresh.Invoke(ui,null);
            Check(controls[0].gameObject.activeSelf&&controls[6].gameObject.activeSelf&&controls[15].gameObject.activeSelf&&
                F.Get<Button>(ui,"mapFire").gameObject.activeSelf&&!clear.gameObject.activeSelf,"Selection-specific controls are incorrect.");
            Check(GameManager.GetLocalPlayer<Player>(out var player)&&
                UnitRegistry.TryGetPersistentUnit(how.Vehicle.persistentID,out var ownerRecord)&&ownerRecord.player==player,
                "Accepted fire order did not attach native player credit to the unclaimed howitzer.");

            var map=F.Get<CommandMapView>(ui,"commandMap");
            var hover=AccessTools.Method(typeof(CommandMapView),"ShowUnitTooltip");
            var tooltip=F.Get<RectTransform>(map,"unitTooltip");
            var typeLabel=F.Get<TMP_Text>(map,"tooltipText");
            map.Fit();
            hover.Invoke(map,new object[]{map.Project(how.Vehicle.transform.position.ToGlobalPosition())});
            Check(tooltip.gameObject.activeSelf&&typeLabel.text==how.Vehicle.definition.unitName,
                "F7 did not display the hovered howitzer type.");
            map.OnPointerExit(null);
            Check(!tooltip.gameObject.activeSelf,"Unit type stayed visible after leaving the map.");
            var selectionBeforeHover=selected.ToArray();
            var enemyAt=first.transform.position.ToGlobalPosition();
            map.Center=new Vector2(enemyAt.x,enemyAt.z);
            map.ChangeZoom(1);
            hover.Invoke(map,new object[]{map.Project(enemyAt)});
            Check(tooltip.gameObject.activeSelf&&typeLabel.text==first.definition.unitName,
                "F7 did not display the reported vehicle type. Tooltip: "+typeLabel.text);
            Check(selected.SetEquals(selectionBeforeHover),"Hovering changed F7 unit selection.");
            hover.Invoke(map,new object[]{new Vector2(99999,99999)});
            Check(!tooltip.gameObject.activeSelf,"Unit type stayed visible over empty space.");
            File.AppendAllText(report,"PASS F7 hover names the emplacement and reported enemy vehicle without changing selection.\n");
            File.AppendAllText(report,"PASS F7 right-click queues both crew types, cancels movement, repeats remove one, and clears both.\n");
            SquadCommandUI.CloseMenu();

            var native=DynamicMap.i;
            native.Maximize();
            await UniTask.Delay(200);
            var icons=F.Get<Dictionary<Unit,UnitMapIcon>>(native,"iconLookup");
            var selection=F.Get<List<MapIcon>>(native,"selectedIcons");
            selection.Clear();
            Check(icons.ContainsKey(how.Vehicle)&&icons.ContainsKey(first),"Native howitzer or contact has no map icon.");
            selection.Add(icons[how.Vehicle]);
            Canvas.ForceUpdateCanvases();
            var marker=icons[first];
            var canvas=marker.GetComponentInParent<Canvas>();
            var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            var screen=RectTransformUtility.WorldToScreenPoint(camera,marker.transform.position);
            IndirectChecks068.Observe(own,first);
            Check(IndirectMapInput.RightClickTarget(native,firstAt,screen)&&
                IndirectFire.Visible(own).Any(m=>m.TargetId==firstId&&m.Crews.Contains(gunId)),
                "Native right-click did not identify and queue the actual ground contact.");
            Check(IndirectMapInput.RightClickTarget(native,firstAt,screen)&&!IndirectFire.Visible(own).Any(),
                "Native repeat right-click did not remove the order.");
            native.Minimize();
            File.AppendAllText(report,"PASS native-map icon targeting and repeat cancellation.\n");

            how.Assign(crew);
            Check(how.CannonCrew==null&&aa.CannonCrew!=null&&
                Vector3.Distance(how.Slot(1),how.Slot(2))>1f,"Howitzer inherited the AA crew stations.");
            float until=Time.time+21;
            while(!how.CanFire&&Time.time<until)await UniTask.Yield();
            Check(how.CanFire,"Howitzer crew never became ready.");
            native.Maximize();
            await UniTask.Delay(200);
            selection.Clear();selection.Add(icons[crew.Vehicle]);
            Check(IndirectMapInput.Selection(native).Single()==how.Vehicle,"Assigned crew did not select its howitzer.");
            var groundPoint=(how.transform.position+new Vector3(-350,0,500)).ToGlobalPosition();
            var gun=how.Gun;
            var station=F.Get<WeaponStation>(gun,"weaponStation");
            Check(station!=null&&gun.GetAmmoLoaded()>0,"Fixture howitzer needs a loaded station.");
            station.Ammo=0;

            var image=F.Get<GameObject>(native,"mapImage");
            var mapCanvas=image.GetComponentInParent<Canvas>();
            var mapCamera=mapCanvas.renderMode==RenderMode.ScreenSpaceOverlay?null:mapCanvas.worldCamera;
            float displayFactor=F.Get<float>(native,"mapDisplayFactor");
            var worldPoint=image.transform.TransformPoint(new Vector3(groundPoint.x*displayFactor,groundPoint.z*displayFactor,0));
            var mapPoint=RectTransformUtility.WorldToScreenPoint(mapCamera,worldPoint);
            int pointAmmo=gun.GetAmmoTotal();
            Check(IndirectMapInput.Pointer(native,mapPoint)&&IndirectFire.HasOrders(how.Vehicle),
                "Native middle-click point order was ignored.");
            native.Minimize();

            var gunUpdate=AccessTools.Method(typeof(Gun),"Update");
            var howitzer=how.GetComponent<FieldHowitzer>();
            until=Time.time+10;
            while(Time.time<until&&howitzer.FireStatus!="Firing")
                await UniTask.Yield(PlayerLoopTiming.LastPreLateUpdate);
            Check(howitzer.FireStatus=="Firing"&&station.Ammo>0,"Loaded station did not recover: "+howitzer.FireStatus);
            for(int i=0;i<4;i++)gunUpdate.Invoke(gun,null);
            Check(F.Get<int>(gun,"ticksSinceTriggerPull")<2,"Native render updates expired the trigger before physics.");
            File.AppendAllText(report,"PASS recovered stale station ammo and kept the howitzer trigger through four native render updates.\n");

            var clips=F.Get<AudioClip[]>(gun,"fireSounds");
            float detail=F.Get<float>(how.Vehicle,"displayDetail");
            try
            {
                // In the live game a visible gun's donor had no usable shot
                // audio, which threw inside SpawnBullet before spending ammo.
                F.Set<AudioClip[]>(gun,"fireSounds",null);
                F.Set(how.Vehicle,"displayDetail",1f);
                F.Set(gun,"lastFired",Time.timeSinceLevelLoad-F.Get<float>(gun,"fireInterval")-1f);
                AccessTools.Method(typeof(Gun),"FixedUpdate").Invoke(gun,null);
                Check(gun.GetAmmoTotal()==pointAmmo-1&&
                    IndirectFire.Visible(own).Any(m=>m.Crews.Contains(gunId)&&m.Remaining==2&&m.ActiveFlights==1),
                    "A visible howitzer with missing audio did not spawn a shell.");
            }
            finally
            {
                F.Set(gun,"fireSounds",clips);
                F.Set(how.Vehicle,"displayDetail",detail);
            }
            File.AppendAllText(report,"PASS a visible howitzer spawned a guided shell with no shot audio.\n");

            until=Time.time+60;
            while(Time.time<until&&IndirectFire.HasOrders(how.Vehicle))await UniTask.Yield();
            Check(pointAmmo-how.Gun.GetAmmoTotal()==3,"Crew-selected point mission failed: "+how.GetComponent<FieldHowitzer>().FireStatus);
            File.AppendAllText(report,"PASS three separate crew stations and a three-round howitzer salvo from a crew-selected native point order.\n");
            SquadCommandUI.Toggle();
            selected.Clear();selected.Add(gunId);refresh.Invoke(ui,null);
            var mode=controls[6];
            Check(mode.GetComponentInChildren<TMP_Text>().text.EndsWith("MANUAL"),"Manual mode label missing.");
            var ammo=how.Gun.GetAmmoTotal();
            var hold=controls[15];
            hold.onClick.Invoke();
            mode.onClick.Invoke();
            Check(how.AutomaticFire&&how.HoldFire&&!how.CanFire&&(how.OrderFlags&6)==6,"Howitzer mode or hold state did not apply.");
            await UniTask.Delay(350);
            Check(how.Gun.GetAmmoTotal()==ammo,"The howitzer fired while hold fire was enabled.");
            hold.onClick.Invoke();
            Check(!how.HoldFire,"Weapons Free did not release Hold Fire.");
            until=Time.time+24;
            while(how.Gun.GetAmmoTotal()==ammo&&Time.time<until)
            {
                IndirectChecks068.Observe(own,first);
                IndirectChecks068.Observe(own,second);
                await UniTask.Yield();
            }
            Check(how.Gun.GetAmmoTotal()<ammo,"Automatic mode did not launch a shell: "+how.GetComponent<FieldHowitzer>().FireStatus);
            mode.onClick.Invoke();
            Check(!how.AutomaticFire&&!IndirectFire.Visible(own).Any(),"Manual mode retained automatic targeting or created a fire mission.");
            File.AppendAllText(report,"PASS ready howitzer fires a native round in Auto; Hold Fire prevents shots; Manual can be restored.\n");
            await CheckKillCredit(player,how,enemy,y,report);
            SquadCommandUI.CloseMenu();
        }

        private static Unit scoredTarget;
        private static Player scoredPlayer;
        private static int scoreEvents;

        private static void RecordScore(Player __0,Unit __1)
        {
            if(__1!=scoredTarget)return;
            scoredPlayer=__0;
            scoreEvents++;
        }

        private static async UniTask CheckKillCredit(Player player,FieldWeapon how,FactionHQ enemy,float y,string report)
        {
            var target=IndirectChecks068.Target(new Vector3(700,y+.1f,400),enemy);
            await UniTask.Delay(150);
            scoredTarget=target;scoredPlayer=null;scoreEvents=0;
            var native=AccessTools.Method(typeof(FactionHQ),"ReportKillAction");
            var observer=new Harmony("NOInfantry.Test.EmplacementCredit");
            observer.Patch(native,prefix:new HarmonyMethod(typeof(CommandOrders079),nameof(RecordScore)));
            try
            {
                float score=player.PlayerScore;
                foreach(var part in target.GetAllParts())
                    if(part!=null)part.hitPoints=1;
                var shell=Spawner.i.SpawnMissile(InfantryProjectiles.HowitzerShell,target.transform.position+Vector3.up,
                    Quaternion.identity,Vector3.zero,target,how.Vehicle);
                shell.Arm();
                AccessTools.Method(typeof(Missile),"Detonate").Invoke(shell,new object[]{Vector3.up,true,false});
                await UniTask.Delay(250);
                Check(target.disabled&&scoreEvents==1&&scoredPlayer==player&&player.PlayerScore>score,
                    "Native emplacement kill was not credited once to the player. Score events "+scoreEvents+".");
                File.AppendAllText(report,"PASS native howitzer shell kill credits the owning player exactly once.\n");
            }
            finally
            {
                observer.Unpatch(native,HarmonyPatchType.Prefix,observer.Id);
                scoredTarget=null;scoredPlayer=null;
            }
        }
    }
}
