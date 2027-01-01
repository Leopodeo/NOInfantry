using System;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class EngineeringWork
    {
        internal readonly struct Project
        {
            internal readonly int Recipe,Seconds;
            internal readonly bool Building;
            internal readonly float Fraction;
            internal readonly Unit Target;
            internal Project(int recipe,bool building,float left,Unit target=null)
            {
                Recipe=recipe;
                Target=recipe==RepairIndex?target:null;
                Building=building;
                // A replicated deadline minus the local clock can round a
                // fraction above the full duration on the first frame.
                Seconds=building?Mathf.CeilToInt(Mathf.Clamp(left,0,Duration(recipe))):0;
                Fraction=building?Mathf.Clamp01(1-left/Duration(recipe)):0;
            }
            internal string Name=>Recipe==RepairIndex?"Repair"+(Target?" "+Target.unitName:""):EngineerRecipes.Names[Recipe];
            internal int Percent=>Mathf.FloorToInt(Fraction*100);
            internal string Label=>Building?Name+"   /   "+Percent+"%   /   "+Seconds+" s":
                Recipe==RepairIndex?"Moving to repair "+(Target?Target.unitName:"target"):"Moving to "+Name+" site";
        }
        private static float Duration(int key)=>key==RepairIndex?RepairSeconds:EngineerRecipes.Seconds[key];

        // This is a display-only replica. Only the server's ordered/completes
        // fields may start construction, create a unit or consume supplies.
        internal const byte ProgressKind=59;
        private byte lastPhase,remotePhase;
        private int lastRecipe,remoteRecipe;
        private float lastDeadline,refreshAt,remoteDeadline,remoteUntil;

        internal bool TryProgress(out Project project)
        {
            project=default;
            if(!squad||!squad.Vehicle||squad.Vehicle.disabled||squad.Mode!=SquadMode.Ground)return false;
            if(squad.Server)
            {
                if(!ordered||recipe!=RepairIndex&&!EngineerRecipes.Valid(recipe))return false;
                project=new Project(recipe,completes>0,completes-Time.time,repairTarget);
            }
            else
            {
                if(remotePhase==0||Time.unscaledTime>=remoteUntil||
                   !GameManager.GetLocalPlayer<Player>(out var local)||!local||!local.HQ||
                   local.HQ!=squad.Vehicle.HQ.Value)return false;
                project=new Project(remoteRecipe,remotePhase==2,remoteDeadline-Time.time,repairTarget);
            }
            return true;
        }

        // Optional scalar interface for independently installed HUD versions.
        // No nested core types cross this boundary.
        internal static bool ReadBuildMeter(EngineeringWork work,out int index,out bool building,
            out float fraction,out int seconds)
        {
            Project project=default;
            bool available=work&&work.TryProgress(out project);
            index=project.Recipe;building=project.Building;
            fraction=project.Fraction;seconds=project.Seconds;
            return available;
        }

        // Check the final state after route replacement, site validation and
        // cancellation. A small heartbeat reaches players joining mid-build.
        private void LateUpdate()
        {
            if(!squad||!squad.Server||!squad.Vehicle||!MissionManager.IsRunning)return;
            byte phase=(byte)(!ordered?0:completes>0?2:1);
            if(phase==0&&lastPhase==0)return;
            if(phase==lastPhase&&recipe==lastRecipe&&lastDeadline==completes&&Time.unscaledTime<refreshAt)return;
            lastPhase=phase;lastRecipe=recipe;lastDeadline=completes;
            refreshAt=Time.unscaledTime+1f;
            if(!SquadNet.HasRemotePeers||!MissionManager.i||squad.Vehicle.NetId==0)return;
            PublishProgress(phase);
        }
        private void PublishProgress(byte phase)
        {
            var unit=squad.Vehicle;
            var data=new byte[recipe==RepairIndex?22:14];
            BitConverter.GetBytes(unit.persistentID.Id).CopyTo(data,0);
            BitConverter.GetBytes(unit.NetId).CopyTo(data,4);
            data[8]=(byte)recipe;data[9]=phase;
            if(phase==2)BitConverter.GetBytes(MissionManager.i.MissionTime+Mathf.Max(0,completes-Time.time)).CopyTo(data,10);
            if(recipe==RepairIndex)
            {
                BitConverter.GetBytes(repairId).CopyTo(data,14);
                BitConverter.GetBytes(repairNet).CopyTo(data,18);
            }
            SquadNet.ForConnected((peer,player)=>
            {
                if(player.HQ&&player.HQ==unit.HQ.Value&&SquadNet.VisibleTo(peer,unit))
                    SquadNet.SendAuthenticated(peer,ProgressKind,data);
            });
        }
        internal static void ReceiveProgress(byte[] data)
        {
            if(data==null||!MissionManager.IsRunning||!MissionManager.i)return;
            if(data.Length==10){ReceiveRepair(data);return;}
            if(data.Length!=14&&data.Length!=22)return;
            uint id=BitConverter.ToUInt32(data,0),net=BitConverter.ToUInt32(data,4);
            byte index=data[8],phase=data[9];
            if(id==0||net==0||phase>2||(index==RepairIndex?data.Length!=22:data.Length!=14||!EngineerRecipes.Valid(index))||
               !new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.IsServer||unit.disabled||
               unit.NetId!=net||unit.persistentID.Id!=id||
               !GameManager.GetLocalPlayer<Player>(out var local)||!local||!local.HQ||local.HQ!=unit.HQ.Value||
               !unit.TryGetComponent<EngineeringWork>(out var work))return;
            float left=phase==2?BitConverter.ToSingle(data,10)-MissionManager.i.MissionTime:0;
            if(!(left>=-3f&&left<=Duration(index)+1f))return;
            if(index==RepairIndex)
            {
                work.repairId=BitConverter.ToUInt32(data,14);
                work.repairNet=BitConverter.ToUInt32(data,18);
                work.repairTarget=ResolveRepairUnit(work.repairId,work.repairNet);
            }
            work.remotePhase=phase;work.remoteRecipe=index;
            work.remoteDeadline=Time.time+Mathf.Clamp(left,0,Duration(index));
            work.remoteUntil=Time.unscaledTime+3.5f;
        }
    }

    internal static class EngineerProgressBar
    {
        internal static Image Create(Transform parent,Color background,Color foreground)
        {
            var track=NativeCargoView.Rect("Construction progress",parent);
            track.anchorMin=Vector2.zero;track.anchorMax=Vector2.right;
            track.offsetMin=new Vector2(4,2);track.offsetMax=new Vector2(-4,7);
            var baseInk=track.gameObject.AddComponent<Image>();
            baseInk.raycastTarget=false;baseInk.color=background;
            var bar=NativeCargoView.Rect("Work completed",track);
            NativeCargoView.Stretch(bar);
            var fill=bar.gameObject.AddComponent<Image>();
            fill.raycastTarget=false;fill.color=foreground;
            track.gameObject.SetActive(false);
            return fill;
        }
        internal static void Show(Image fill,EngineeringWork work)
        {
            EngineeringWork.Project p=default;
            bool visible=work&&work.TryProgress(out p)&&p.Building;
            fill.transform.parent.gameObject.SetActive(visible);
            if(visible)fill.rectTransform.anchorMax=new Vector2(p.Fraction,1);
        }
    }
}
