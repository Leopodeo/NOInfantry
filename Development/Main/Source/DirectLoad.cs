using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDirectLoad
    {
        static readonly DirectModel rig=new();
        static Member operatorAt;
        static VcsDirect.Feed feed;
        static ushort cycle;
        static int step,lastShots;
        static bool requested,active,waiting,sticky,controller,padDown;
        static float blend,goal,visual,grabProgress,started,kick,noiseAt;
        static Vector2 grabPoint,pull,pad;
        static Vector3 head,look;
        internal static bool Active=>active;
        internal static bool Ready=>Station&&feed!=null&&feed.Ready;
        internal static bool Station=>operatorAt!=null&&rig.Root&&rig.Root.gameObject.activeInHierarchy;
        internal static bool Focused=>requested&&active&&blend>=.995f&&step<4&&!waiting&&!VcsView.Blocked&&
            (Dragging||Time.unscaledTime-started>.265f);
        internal static int Step=>step;
        internal static float Progress=>goal;
        internal static int Kind=>rig.Kind;
        internal static Vector3 Muzzle=>Station?rig.Muzzle:Vector3.zero;
        internal static string Label=>rig.Label(step);
        internal static bool Gamepad=>controller;
        internal static float RiflePitch(float pitch,float yaw)=>VcsRecoilless.LimitPitch(pitch,yaw,rig.Root.up);
        internal static bool Dragging{get;private set;}
        internal static Vector2 From{get;private set;}
        internal static Vector2 To{get;private set;}
        internal static Vector2 Control{get;private set;}
        internal static Vector2 Pointer{get;private set;}
        internal static bool Visible(Member m,Renderer r)=>m==operatorAt&&rig.Owns(r);
        internal static void Release(Member m){if(operatorAt==m)Clear();}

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
            SetFocus(false);VcsThermal.Clear();DropArms();rig.Clear();
            operatorAt=null;feed=null;active=controller=false;
            blend=goal=visual=kick=0;step=cycle=0;
        }
        static void ResetStep()
        {
            step=feed.Stage;goal=visual=feed.Progress/255f;
            started=Time.unscaledTime;waiting=false;Dragging=false;sticky=true;
        }
        internal static bool Commands(Member m)
        {
            if(!VcsDirect.CanInput(m,VcsKit.Slot))return false;
            bool reload=Input.GetKeyDown(KeyCode.R)||VcsPad.ReloadDown;
            bool click=Input.GetMouseButtonDown(0)||VcsPad.FireDown;
            if(!FieldOperators.Detached(m)&&(reload||click))
            {
                if(VcsTube.Preparing)return true;
                if(m.Owner.HoldFire&&click){Vcs.Notify("Team on hold fire");return true;}
                if(VcsTube.NeedsHold(m.Owner)||m!=operatorAt||!Station||feed==null||!feed.Deployed)
                {VcsTube.Prepare(m,reload);return true;}
            }
            if(!reload)
            {
                if((Input.GetMouseButtonDown(0)||VcsPad.FireDown)&&feed!=null&&feed.Open&&Station)
                {Vcs.Notify(feed.Kind==VcsRecoilless.FeedKind?(VcsPad.Last?"X    Load HEAT":"R    Load HEAT"):
                    VcsPad.Last?"X    Service station":"R    Service station");return true;}
                return false;
            }
            return ResumeReload(m,VcsPad.ReloadDown);
        }
        internal static bool ResumeReload(Member m,bool pad)
        {
            if(m!=operatorAt||!Station||feed==null||!feed.Deployed)
            {Vcs.Notify("Wait for the crew to reach the station");return true;}
            if(feed.Exhausted){Vcs.Notify("No rounds remaining");return true;}
            if(feed.Stage>=4){Vcs.Notify("Closing");return true;}
            if(!feed.Changed&&!feed.Open){Vcs.Notify(feed.Kind==VcsRecoilless.FeedKind?"VR-96 loaded":"Feed secured");return true;}
            cycle=feed.Serial;controller=pad;
            head=look=Vector3.zero;SetFocus(true);ResetStep();
            VcsSoundPack.Play("BreechEnter",Recording.RigShift,.61f,-.08f,1.08f);
            return true;
        }

        internal static void Tick()
        {
            var s=VcsLink.Local;int i=VcsLink.Index;
            var m=s&&(uint)i<s.Members.Length?s.Members[i]:null;
            var b=VcsDirect.For(m);
            if(b==null||!b.Deployed||VcsVehicle.Active||!VcsDirect.Resolve(m,VcsKit.Slot,out var field,out int kind)||
                b.FieldId!=VcsDirect.Id(field)||kind!=b.Kind)
            {
                if(operatorAt!=null||active)Clear();
                return;
            }
            if(m!=operatorAt||!ReferenceEquals(feed,b)||rig.Kind!=kind)
            {
                Clear();
                if(!rig.Bind(m,field))return;
                operatorAt=m;feed=b;lastShots=VcsLink.Shots;
            }
            if(!rig.Bind(m,field)){Clear();return;}
            if(VcsLink.Shots!=lastShots){kick=1;lastShots=VcsLink.Shots;}
            float dt=Mathf.Min(.07f,Time.deltaTime);
            if(requested&&waiting&&step==3&&cycle!=b.Serial&&!b.Open)Sound(step);
            if(requested&&(VcsView.Blocked||Vcs.Roster||!Station||VcsLink.Pending||
                VcsMedical.Assisting(m)||feed.Exhausted||cycle!=b.Serial))
                SetFocus(false);
            if(requested)
            {
                if(b.Stage!=step)
                {
                    if(b.Stage>step)Sound(step);
                    ResetStep();
                }
                if(step>=4)SetFocus(false);
                else PollPointer();
            }
            blend=Mathf.MoveTowards(blend,requested?1:0,dt*(requested?3.5f:4.15f));
            if(!requested&&blend<=0){active=false;step=b.Stage;goal=visual=b.Open?b.Progress/255f:0;}
            visual=Mathf.MoveTowards(visual,goal,dt*(step==0||step==3?7.2f:5.2f));
            float fraction=requested?step+visual:b.Open?b.Stage+b.Progress/255f:0;
            float ease=Mathf.SmoothStep(0,1,blend);
            int loaded=VcsLink.Ammo,reserve=VcsLink.Reserve;
            if(kind==2||kind==VcsRecoilless.FeedKind)
            {
                int total=loaded+reserve;
                loaded=b.Open&&fraction<(kind==2?2:2.99f)?0:Mathf.Min(1,total);
                reserve=Mathf.Max(0,total-loaded);
            }
            rig.Pose(fraction,kick*kick,loaded,reserve,1-ease);
            kick=Mathf.MoveTowards(kick,0,dt*7);
            if(active)Project();
        }
        static void Sound(int k)
        {
            int kind=rig.Kind;
            float pitch=kind==VcsRecoilless.FeedKind?.81f:kind==1?.72f:kind==4?1.13f:kind==2?.91f:.97f;
            switch(k)
            {
                case 0:VcsSoundPack.Play("FeedOpen",Recording.Latch,.73f,-.18f,pitch);break;
                case 1:VcsSoundPack.Play("FeedLift",Recording.Pack,.62f,.22f,pitch);break;
                case 2:VcsSoundPack.Play("FeedEngage",Recording.MagIn,.77f,.07f,pitch);break;
                case 3:VcsSoundPack.Play("FeedClose",Recording.Bolt,.76f,-.08f,pitch);break;
            }
        }
        internal static void Filter(ref VcsInput input)
        {
            input.Fire=input.Aim=input.Reload=false;input.X=input.Y=0;input.Lean=0;
            if(!requested||feed==null||step>=4||VcsView.Blocked)return;
            input.Breech=cycle;input.Handle=(byte)(step+1);
            input.Stroke=(byte)Mathf.Min(waiting?255:254,Mathf.RoundToInt(goal*255));
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PollPointer()
        {
            if(Input.GetMouseButtonDown(1)||Input.GetKeyDown(KeyCode.X)||Input.GetKeyDown(KeyCode.R)||VcsPad.Back)
            {
                SetFocus(false);
                VcsSoundPack.Play("BreechExit",Recording.Webbing,.54f);
                return;
            }
            if(!Focused)return;
            bool held=Input.GetMouseButton(0),start=Input.GetMouseButtonDown(0),up=Input.GetMouseButtonUp(0);
            if(start)controller=false;
            if(VcsPad.FireDown||VcsPad.Stick.sqrMagnitude>.12f)controller=true;
            if(controller)
            {
                if(sticky&&!Dragging){pad=Control;sticky=false;}
                pad+=VcsPad.Stick*Mathf.Min(Time.unscaledDeltaTime,.05f)*Screen.height*.72f;
                pad.x=Mathf.Clamp(pad.x,0,Screen.width);pad.y=Mathf.Clamp(pad.y,0,Screen.height);
                held=VcsPad.Fire;start=held&&!padDown;up=!held&&padDown;padDown=held;
            }
            Pointer=controller?pad:(Vector2)Input.mousePosition;
            var axis=To-From;
            if(start&&!Dragging&&!waiting&&ReloadStroke.CanGrab(Pointer,Control,axis,Screen.width,Screen.height))
            {
                Dragging=true;
                pull=ReloadStroke.Reachable(Pointer,axis,goal,Screen.width,Screen.height);
                grabPoint=Pointer;grabProgress=goal;
                VcsSoundPack.Play("BreechGrip",Recording.Buckle,.41f,rig.UseLeft(step)?-.18f:.18f,1.04f);
            }
            if(!Dragging)return;
            float span=Mathf.Max(8,pull.magnitude);
            float distance=Vector2.Dot(Pointer-grabPoint,pull/span);
            var proposed=Mathf.Clamp01(grabProgress+distance/span);
            if(Mathf.Abs(distance)>Mathf.Min(4,span*.085f))
            {
                if(Mathf.Abs(proposed-goal)>.006f&&Time.unscaledTime>noiseAt)
                {
                    noiseAt=Time.unscaledTime+.31f;
                    VcsSoundPack.Play("BreechSlide",step==1?Recording.Fabric:Recording.LineSlide,.39f,
                        rig.UseLeft(step)?-.19f:.19f,rig.Kind==1?.87f:1.04f);
                }
                goal=proposed;
                if(goal>.92f){goal=1;waiting=true;Dragging=false;}
            }
            if(up||!held)Dragging=false;
        }

        static void Project()
        {
            var cam=VcsView.Camera;
            if(!cam||!Station||step>=4)return;
            var c=cam.WorldToScreenPoint(rig.Contact(step));
            if(c.z<=0)return;
            Control=(Vector2)c;
            Vector2 a=cam.WorldToScreenPoint(rig.From(step)),d=cam.WorldToScreenPoint(rig.To(step));
            var delta=d-a;
            float h=Screen.height,w=Screen.width;
            if(delta.sqrMagnitude<25)delta=step==3?Vector2.down:Vector2.up;
            var axis=Dragging?pull.normalized:delta.normalized;
            float span=Dragging?pull.magnitude:Mathf.Clamp(delta.magnitude,h*.095f,h*.31f);
            if(!Dragging)
            {
                float dx=axis.x<0?c.x-.04f*w:.96f*w-c.x;
                float dy=axis.y<0?c.y-.18f*h:.95f*h-c.y;
                float room=Mathf.Min(dx/Mathf.Max(.001f,Mathf.Abs(axis.x)),dy/Mathf.Max(.001f,Mathf.Abs(axis.y)));
                span=Mathf.Max(18,Mathf.Min(span,room/Mathf.Max(.04f,1-goal)));
            }
            From=Control-axis*(span*goal);To=From+axis*span;
        }

        internal static void Camera(Transform eye,Member m,ref float fov)
        {
            if(m!=operatorAt||!Station)return;
            var root=rig.Root;
            float into=Mathf.SmoothStep(0,1,blend);
            var seat=VcsThermal.Active?rig.Objective:Vector3.Lerp(rig.Eye,rig.AimEye,Vcs.Aim);
            var yaw=eye.rotation;
            // Keep the eye on the actual 4x glass while the field
            // carriage is still traversing to the requested heading.
            if(rig.Kind==VcsRecoilless.FeedKind&&Vcs.Aim>0)
                yaw=Quaternion.Slerp(yaw,rig.RifleSightRotation,Mathf.SmoothStep(0,1,Vcs.Aim));
            if(active)
            {
                int k=Mathf.Clamp(step,0,3);
                var next=root.InverseTransformPoint(rig.WorkEye(k));
                var focus=root.InverseTransformPoint(rig.WorkFocus(k));
                // Interpolate in station space, so origin shifts and traversing
                // turrets cannot dislodge either the fingertips or the view.
                float spring=1-Mathf.Exp(-Mathf.Min(.064f,Time.deltaTime)*16f);
                if(head==Vector3.zero){head=next;look=focus;}
                head=Vector3.Lerp(head,next,spring);look=Vector3.Lerp(look,focus,spring);
                seat=Vector3.Lerp(seat,root.TransformPoint(head),into);
                yaw=Quaternion.Slerp(yaw,Quaternion.LookRotation(root.rotation*(look-head),root.up),into);
                fov=Mathf.Lerp(fov,Mathf.Clamp(64f*Mathf.Max(1f,1.45f*Screen.height/Screen.width),64,78),into);
            }
            eye.SetPositionAndRotation(seat,yaw);
            if(active)Project();
            Arms(m,eye,into);
        }
    }
}
