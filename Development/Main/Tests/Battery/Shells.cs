using System;
using System.Collections.Generic;
using HarmonyLib;
using NOInfantry.Squads;
using UnityEngine;

public sealed partial class VcsPeerTest
{
    // Private, opt-in telemetry. Observe one projectile from Spawner and the
    // real howitzer chart. Do not feed any positions back into the tracker.
    sealed class ShellProbe
    {
        internal Missile Round;
        internal int Samples,EmptyFrames;
        internal float Distance,MaxError;
        internal bool Moving=>Samples>=3&&Distance>120;
        internal bool Ended=>Moving&&EmptyFrames>=3;
        uint trackId;
        int lastFrame=-1,points;
        Vector2 start,marker;
        bool watch;
        delegate void DrawBox(float x,float y,float width,float height,Color color);
        static DrawBox draw;

        internal ShellProbe(Harmony hooks)
        {
            var box=AccessTools.Method(typeof(VcsHud),"Box");
            draw=(DrawBox)Delegate.CreateDelegate(typeof(DrawBox),box);
            hooks.Patch(AccessTools.Method(typeof(VcsHud),"GunMap"),
                prefix:new HarmonyMethod(typeof(ShellProbe),nameof(Begin)),
                postfix:new HarmonyMethod(typeof(ShellProbe),nameof(End)),
                transpiler:new HarmonyMethod(typeof(ShellProbe),nameof(ObserveBoxes)));
        }

        // Restrict instrumentation to calls issued by GunMap. Other HUD
        // boxes and the stowed miniature chart cannot qualify as a hit.
        static IEnumerable<CodeInstruction> ObserveBoxes(IEnumerable<CodeInstruction> source)
        {
            var box=AccessTools.Method(typeof(VcsHud),"Box");
            var sample=AccessTools.Method(typeof(ShellProbe),nameof(Paint));
            foreach(var op in source)
            {
                if(op.Calls(box))op.operand=sample;
                yield return op;
            }
        }
        static void Begin(Member __1,bool __3)
        {
            var q=running;
            if(!q||q.probe==null)return;
            var p=q.probe;
            p.points=0;
            p.watch=!__3&&!p.Ended&&q.errors==0&&q.shots==1&&q.gunner==__1&&
                q.Controlling&&VcsFirePanel.Open&&Event.current.type==EventType.Repaint&&Time.frameCount!=p.lastFrame;
        }
        static void Paint(float x,float y,float w,float h,Color tint)
        {
            draw(x,y,w,h,tint);
            if(w!=4||h!=4||!running||running.probe==null||!running.probe.watch||
                tint!=(Color)VcsInterface.P.Text)return;
            running.probe.marker=new Vector2(x+2,y+2);
            running.probe.points++;
        }
        static void End()
        {
            var q=running;
            if(!q||q.probe==null||!q.probe.watch)return;
            var p=q.probe;
            p.watch=false;
            p.lastFrame=Time.frameCount;
            try{p.Verify(q);}
            catch(Exception e)
            {
                q.errors++;
                q.reason=e.GetBaseException().Message;
                q.Logger.LogError(e);
            }
        }
        void Verify(VcsPeerTest q)
        {
            Require(VcsShellTracks.Gun(q.gunner)==q.field.Vehicle,"Wrong chart source");
            var live=VcsShellTracks.Read(q.field.Vehicle,q.token);
            if(!Round||Round.disabled)
            {
                Require(Moving,"Shell expired before three visible chart samples and 120 m travel");
                Require(live.Count==0&&points==0,"Stale map marker after shell removal");
                if(++EmptyFrames==3)
                    q.Logger.LogInfo($"SHELL cleared. Track {trackId}, {Samples} chart frames, {Distance:F0} m travel, max error {MaxError:F2} m.");
                return;
            }
            Require(Round.owner==q.field.Vehicle&&Round.IsServer,"Wrong native shell owner");
            Require(live.Count==1&&points==1,$"Expected one live shell and dot, got {live.Count} and {points}");
            var t=live[0];
            var world=Round.transform.position;
            var expected=VcsFirePanel.XZ(world.ToGlobalPosition());
            if(Samples==0){trackId=t.Id;start=expected;}
            Require(trackId!=0&&t.Id==trackId,"Shell identity changed in flight");
            float positionError=Vector3.Distance(t.At.ToLocalPosition(),world);
            float plotError=Vector2.Distance(VcsFirePanel.ToMap(marker),expected);
            Require(positionError<.25f&&plotError<.5f,$"Position error {positionError:F3} m, plot error {plotError:F3} m");
            MaxError=Mathf.Max(MaxError,Mathf.Max(positionError,plotError));
            Distance=Mathf.Max(Distance,Vector2.Distance(start,expected));
            Samples++;
        }
    }
    ShellProbe probe;
}

