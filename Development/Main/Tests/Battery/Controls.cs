using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using NOInfantry.Squads;
using UnityEngine;

public sealed partial class VcsPeerTest
{
    // Agentic background runs do not have OS focus. Retain the game's other
    // menu, map, ownership and safety checks. Aim by feeding mouse deltas.
    static IEnumerable<CodeInstruction> Controls(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var raw=AccessTools.Method(typeof(Input),"GetAxisRaw");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(raw))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Axis));
            yield return op;
        }
    }
    static float Axis(string name)
    {
        var q=running;
        if(!q||!q.Controlling||VcsKit.Slot!=2||q.Active||q.Howitzer)return Input.GetAxisRaw(name);
        float scale=Vcs.LookScale*VcsKit.Sensitivity(Vcs.Aim);
        if(name=="Mouse X")return Mathf.Clamp(Mathf.DeltaAngle(Vcs.Yaw,q.yaw),-4,4)/scale;
        if(name=="Mouse Y")return Mathf.Clamp(q.pitch-Vcs.Pitch,-2,2)*(Vcs.LookInverted?1:-1)/scale;
        return Input.GetAxisRaw(name);
    }

    // Only the two loading-mode pointer samplers see synthetic mouse movement.
    // F, R, F9, sight acquisition and trigger presses come from Agentic itself.
    static bool Send=>running&&running.inject;
    static Vector3 Pixel()=>Send?running.pointer:Input.mousePosition;
    static bool Press(int k)=>k==0&&Send?running.down:Input.GetMouseButtonDown(k);
    static bool Hold(int k)=>k==0&&Send?running.held:Input.GetMouseButton(k);
    static bool Lift(int k)=>k==0&&Send?running.up:Input.GetMouseButtonUp(k);
    static IEnumerable<CodeInstruction> DragControls(IEnumerable<CodeInstruction> instructions)
    {
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var press=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        var held=AccessTools.Method(typeof(Input),"GetMouseButton");
        var lift=AccessTools.Method(typeof(Input),"GetMouseButtonUp");
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pixel));
            else if(op.Calls(press))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Press));
            else if(op.Calls(held))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Hold));
            else if(op.Calls(lift))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Lift));
            yield return op;
        }
    }

    bool Active=>Howitzer?VcsHowitzer.Active:VcsDirectLoad.Active;
    bool Focused=>Howitzer?VcsHowitzer.Focused:VcsDirectLoad.Focused;
    bool Dragging=>Howitzer?VcsHowitzer.Dragging:VcsDirectLoad.Dragging;
    int Step=>Howitzer?VcsHowitzer.Step:VcsDirectLoad.Step;
    int Strokes=>Howitzer?6:4;
    int ServerStage=>Howitzer?(VcsIndirect.FieldCycle(gunner)?.Stage??-1):(VcsDirect.For(gunner)?.Stage??-1);
    float Progress=>Howitzer?VcsHowitzer.Progress:VcsDirectLoad.Progress;
    static bool Visible(Vector2 point)=>point.x>=1&&point.y>=1&&point.x<Screen.width-1&&point.y<Screen.height-1;
    Vector2 from,to;
    Vector3 pointer;
    bool down,held,up,inject;
    int phase,photo,completed,partialMask,acceptedMask;
    float elapsed;
    void ResetGesture()
    {
        phase=photo=completed=partialMask=acceptedMask=0;
        elapsed=0;inject=down=held=up=false;
    }
    void Gesture()
    {
        down=up=false;
        if(completed==Strokes)return;
        // Observe host acceptance independently of the visible local step.
        // Each acknowledgement must exist before trying the next grab.
        if(ServerStage==completed+1)acceptedMask|=1<<completed;
        if(phase==0)
        {
            if(!Active||!Focused||Step!=completed||ServerStage!=completed){elapsed=0;return;}
            if((elapsed+=Time.unscaledDeltaTime)<.22f)return;
            from=Howitzer?VcsHowitzer.From:VcsDirectLoad.From;
            to=Howitzer?VcsHowitzer.To:VcsDirectLoad.To;
            Require(Visible(from)&&Visible(to)&&(to-from).sqrMagnitude>16,
                $"Unusable control {profile}:{completed} at {from} -> {to} in {Screen.width} x {Screen.height}");
            // Approach the part from behind and well off its centreline.
            var direction=(to-from).normalized;
            var sideways=new Vector2(-direction.y,direction.x);
            var original=from;
            for(int i=0;i<4;i++)
            {
                var shift=(-direction*(i<2?.205f:.11f)+sideways*(i%2==0?.106f:-.106f))*Screen.height;
                if(!Visible(from+shift)||!Visible(to+shift))continue;
                from+=shift;to+=shift;break;
            }
            Require((from-original).magnitude>Screen.height*.12f,"Test needs an off-centre grab");
            Logger.LogInfo($"OFFSET_GRAB step={completed} offset={(from-original).magnitude:F1} height={Screen.height}");
            Logger.LogInfo($"Station {profile} step {completed} at {from} -> {to}, rounds {ammo}");
            inject=true;held=false;pointer=from;phase=1;return;
        }
        if(phase==1){down=held=true;phase=2;elapsed=0;return;}
        if(phase==2)
        {
            Require(Dragging,"Failed to grab step "+completed);phase=3;
        }
        if(phase==3)
        {
            if(Step==completed&&Dragging)
            {
                var p=Progress;
                if(p>.07f&&p<.94f)partialMask|=1<<completed;
                // Hold the pointer, not the simulation. The weapon, hands,
                // camera and normal server state continue to run in real time.
                bool capture=Howitzer?(completed==1||completed==3):completed==2;
                int id=profile*10+completed;
                if(capture&&resume.Value<id&&p>=.43f&&p<.9f){photo=id;return;}
                if(elapsed<1.05f)
                {
                    elapsed+=Mathf.Min(.035f,Time.unscaledDeltaTime);
                    pointer=Vector2.Lerp(from,to,Mathf.SmoothStep(0,1,elapsed/.67f));
                    return;
                }
            }
            held=false;up=true;phase=4;return;
        }
        if(phase==4){inject=false;phase=5;elapsed=0;return;}
        if((elapsed+=Time.unscaledDeltaTime)<.2f)return;
        bool accepted=(acceptedMask&(1<<completed))!=0;
        if(!accepted&&elapsed<2)return;
        Require(accepted&&!Dragging&&(partialMask&(1<<completed))!=0,
            $"Unconfirmed motion at {profile}:{completed}, host {ServerStage}, mask {partialMask}");
        completed++;phase=0;elapsed=0;
    }
}
