using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One operator, one mission, one authenticated round. All motions use
    // positions on the physical assembly in the player camera.
    internal static partial class VcsHowitzer
    {
        internal static readonly CannonModel.HowitzerBody Body=new();
        static Member operatorAt;
        static VcsIndirect.HowitzerCycle cycle;
        static float blend,goal,grasp,stepAt,visual,grabProgress,lastDragSound,lastShot,cancelAt;
        static bool requested,active,waiting,sticky,controller,padDown,spent,disposed;
        static int step,shots;
        static Vector2 grabPoint,pad,pull;
        internal static bool Active=>active;
        internal static bool Station=>operatorAt!=null&&Body.Working;
        internal static bool Focused=>requested&&active&&blend>=.99f&&(Dragging||Time.unscaledTime-stepAt>.225f)&&step<6&&!waiting&&!VcsView.Blocked;
        internal static bool Dragging{get;private set;}
        internal static float Progress=>goal;
        internal static int Step=>step;
        internal static Vector2 From{get;private set;}
        internal static Vector2 To{get;private set;}
        internal static Vector2 Pointer{get;private set;}
        internal static Vector2 Control{get;private set;}
        internal static bool Gamepad=>controller;
        internal static bool Offered=>Body.Offered;
        internal static bool StationFor(Member m,byte slot)
        {
            if(slot!=2||m==null||!m.Owner||m.Owner.Mode!=SquadMode.Ground||!m.Part||m.Part.hitPoints<=0||
                m.Model==null||m.Model.Dead)return false;
            var a=FieldOperators.For(m);
            return a!=null&&!a.Returning&&a.Ready&&a.Slot==0&&a.Field&&a.Field.Kind==3&&
                a.Field.Vehicle&&!a.Field.Vehicle.disabled&&m.Owner.Vehicle&&
                m.Owner.Vehicle.HQ.Value==a.Field.Vehicle.HQ.Value;
        }

        static void SetFocus(bool focus)
        {
            if(focus==requested)return;
            requested=focus;
            if(focus)active=true;
            else {waiting=false;Dragging=false;sticky=false;padDown=false;}
            CursorManager.SetFlag(VcsCannonLoad.Flag,focus);
        }
        internal static void Clear()
        {
            SetFocus(false);
            Body.Clear();DropArms();
            operatorAt=null;cycle=null;active=controller=spent=disposed=false;
            blend=goal=visual=grasp=graspHeld=brace=0;posed=false;step=0;
            lastShot=-50;
        }
        static void ResetStep(int next,float progress)
        {
            step=next;goal=visual=progress;stepAt=Time.unscaledTime;
            waiting=false;Dragging=false;sticky=true;grasp=0;
        }
        internal static void Tick(Member m)
        {
            if(!StationFor(m,VcsKit.Slot)||VcsVehicle.Active)
            {if(operatorAt!=null||active)Clear();return;}
            var field=FieldOperators.For(m).Field;
            if(m!=operatorAt||field!=Body.Field||!Body.Working)
            {
                Clear();
                if(!Body.Bind(field))return;
                operatorAt=m;shots=VcsLink.Shots;
            }
            if(VcsLink.Shots>shots)lastShot=Time.time;
            shots=VcsLink.Shots;
            cycle=VcsIndirect.FieldCycle(m);
            bool loading=cycle!=null&&VcsIndirect.Loading(m);
            bool blocked=VcsView.Blocked||Vcs.Roster||VcsLink.Pending||VcsMedical.Assisting(m)||VcsFirePanel.Open;
            if(!loading||Time.unscaledTime-cancelAt>1.5f)disposed=false;
            if(requested&&!loading&&cycle?.Stage==6&&step==5)Touch(step);
            if(requested&&(!loading||blocked))
                SetFocus(false);
            if(loading&&!requested&&!blocked&&!disposed&&cycle.Stage<6)
            {
                SetFocus(true);controller=VcsPad.Last;padDown=false;
                spent=cycle.Spent;
                ResetStep(cycle.Stage,cycle.Progress/255f);
                VcsSoundPack.Play("BreechEnter",Recording.RigShift,.67f,-.08f,.84f);
            }
            if(requested)
            {
                if(cycle.Stage!=step)
                {
                    if(cycle.Stage>step&&step<6)Touch(step);
                    ResetStep(cycle.Stage,cycle.Progress/255f);
                }
                if(step>=6)SetFocus(false);
                else PollPointer();
            }
            float dt=Mathf.Min(Time.deltaTime,.06f);
            blend=Mathf.MoveTowards(blend,requested?1:0,dt*(requested?3.5f:4.15f));
            if(!requested&&blend<=0){active=false;DropArms();}
            grasp=Mathf.MoveTowards(grasp,Dragging||waiting?1:0,dt*11f);
            visual=Mathf.MoveTowards(visual,goal,dt*(step==1?3.45f:step==3?4.1f:step==2?4.6f:6f));
            float phase=!loading?0:requested?step+visual:cycle.Stage+cycle.Progress/255f;
            float recoil=Mathf.Max(0,1-(Time.time-lastShot)/.39f);
            Body.Pose(phase,recoil*recoil,Mathf.SmoothStep(0,1,blend),loading,spent);
            if(active)Project();
            else {step=loading?cycle.Stage:0;goal=visual=loading?cycle.Progress/255f:0;}
        }
        internal static void Filter(ref VcsInput input)
        {
            if(!requested||cycle==null||step>=6||VcsView.Blocked)return;
            input.Fire=input.Aim=input.Reload=false;input.X=input.Y=0;input.Lean=0;
            input.Breech=cycle.Serial;input.Handle=(byte)(step+1);
            input.Stroke=(byte)Mathf.Min(waiting?255:254,Mathf.RoundToInt(goal*255));
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PollPointer()
        {
            if(Input.GetMouseButtonDown(1)||Input.GetKeyDown(KeyCode.X)||VcsPad.Back)
            {
                disposed=true;cancelAt=Time.unscaledTime;VcsTools.Cancel(operatorAt.Owner);
                SetFocus(false);
                VcsSoundPack.Play("BreechExit",Recording.Webbing,.54f);
                return;
            }
            if(!Focused)return;
            bool left=Input.GetMouseButton(0),start=Input.GetMouseButtonDown(0),up=Input.GetMouseButtonUp(0);
            if(start)controller=false;
            if(VcsPad.FireDown||VcsPad.Stick.sqrMagnitude>.12f)controller=true;
            if(controller)
            {
                if(sticky&&!Dragging){pad=Control;sticky=false;}
                pad+=VcsPad.Stick*Mathf.Min(Time.unscaledDeltaTime,.05f)*Screen.height*.72f;
                pad.x=Mathf.Clamp(pad.x,0,Screen.width);pad.y=Mathf.Clamp(pad.y,0,Screen.height);
                left=VcsPad.Fire;start=left&&!padDown;up=!left&&padDown;padDown=left;
            }
            Pointer=controller?pad:(Vector2)Input.mousePosition;
            var axis=Dragging?pull:To-From;
            float span=axis.magnitude;
            if(span<4)return;
            float radius=Mathf.Max(18,Screen.height*.032f);
            if(start&&!Dragging&&!waiting&&(ReloadStroke.CanGrab(Pointer,Control,axis,Screen.width,Screen.height)||
                (Pointer-Vector2.Lerp(From,To,goal)).sqrMagnitude<radius*radius))
            {
                Dragging=true;
                pull=ReloadStroke.Reachable(Pointer,axis,goal,Screen.width,Screen.height);
                grabPoint=Pointer;grabProgress=goal;
                VcsSoundPack.Play("BreechGrip",Recording.Buckle,.46f,step==1||step==3?.22f:-.19f,1.07f);
            }
            if(!Dragging)return;
            float distance=Vector2.Dot(Pointer-grabPoint,axis/span);
            var proposed=Mathf.Clamp01(grabProgress+distance/span);
            // Require a genuine directed pull even on a foreshortened lever.
            if(Mathf.Abs(distance)>Mathf.Min(4,span*.09f))
            {
                if(Mathf.Abs(proposed-goal)>.007f&&Time.unscaledTime>lastDragSound)
                {
                    lastDragSound=Time.unscaledTime+.31f;
                    VcsSoundPack.Play("BreechSlide",step==3?Recording.Fabric:Recording.LineSlide,.37f,
                        Mathf.Clamp((Pointer.x/Screen.width-.5f)*.65f,-.35f,.35f),step==4?.91f:1.15f);
                }
                goal=proposed;
                if(goal>.92f){goal=1;waiting=true;Dragging=false;}
            }
            if(up||!left)Dragging=false;
        }


        static void Touch(int completed)
        {
            switch(completed)
            {
                case 0:
                    VcsSoundPack.Play("BreechOpen",Recording.HatchOpen,.81f,-.18f,.9f);
                    if(spent)VcsSoundPack.Play("CaseDrop",Recording.MagOut,.64f,.17f,1.04f);
                    spent=false;break;
                case 1:VcsSoundPack.Play("RoundAlign",Recording.RigShift,.82f,.12f,.79f);break;
                case 2:VcsSoundPack.Play("RoundSeat",Recording.Bolt,.81f,.02f,.65f);break;
                case 3:VcsSoundPack.Play("ChargeTake",Recording.Fabric,.74f,.22f,.81f);break;
                case 4:VcsSoundPack.Play("ChargeSeat",Recording.Webbing,.86f,.08f,.69f);break;
                case 5:VcsSoundPack.Play("BreechShut",Recording.HatchClose,.89f,-.11f,.86f);break;
            }
        }
        static void Project()
        {
            var cam=VcsView.Camera;
            if(!cam||!Station||step>=6)return;
            bool bag=step>=3;
            var start=step switch {1 or 3=>Body.Rest,2 or 4=>Body.StartBase(bag),5=>Body.HandleAt(1),_=>Body.HandleAt(0)};
            var end=step switch {1 or 3=>Body.Align(bag),2 or 4=>Body.Chamber,5=>Body.HandleAt(0),_=>Body.HandleAt(1)};
            var at=step switch {1 or 3=>Body.Round(bag),2 or 4=>Body.Base(bag),_=>Body.Handle};
            From=cam.WorldToScreenPoint(start);To=cam.WorldToScreenPoint(end);Control=cam.WorldToScreenPoint(at);
            // Maintain a reachable on-screen stroke as the loader leans in.
            // Where a direction is foreshortened, preserve the actual grip.
            var delta=To-From;
            if((step==1||step==3)&&!Body.Offered)delta=new Vector2(-.43f,.90f)*Screen.height*.264f;
            if(delta.sqrMagnitude<9)delta=Vector2.up*Screen.height*.19f;
            float limit=Screen.height*.32f;
            var dir=delta.normalized;
            if(dir.y>0)limit=Mathf.Min(limit,(Screen.height*.949f-Control.y)/dir.y);
            if(dir.y<0)limit=Mathf.Min(limit,(Screen.height*.171f-Control.y)/dir.y);
            if(dir.x>0)limit=Mathf.Min(limit,(Screen.width*.967f-Control.x)/dir.x);
            if(dir.x<0)limit=Mathf.Min(limit,(Screen.width*.033f-Control.x)/dir.x);
            var path=dir*Mathf.Clamp(delta.magnitude,Screen.height*.103f,Mathf.Max(limit,Screen.height*.103f));
            From=Control-path*goal;To=From+path;
        }
    }
}
