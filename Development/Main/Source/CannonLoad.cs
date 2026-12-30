using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Geometry is attached to the squad's actual carriage. Hit targets are
    // projections of the moving parts in the same camera as the player's hands.
    internal static partial class VcsCannonLoad
    {
        internal const CursorFlags Flag=(CursorFlags)(1<<27);
        static readonly CannonModel model=new();
        internal static CannonModel Body=>model;
        static Member operatorAt;
        static VcsCannon.Cycle chamber;
        static float blend,goal,grasp,stepAt,visual,grabProgress,lastDragSound;
        static bool requested,active,waiting,sticky,controller,padDown;
        static byte store;
        static int step;
        static Vector2 grabPoint,pad,pull;
        internal static bool Active=>active;
        internal static bool Station=>operatorAt!=null&&model.Root&&model.Root.gameObject.activeInHierarchy;
        internal static bool Ready=>chamber!=null&&chamber.Deployed&&!chamber.Spent&&chamber.Matches(store)&&
            !chamber.Working&&!chamber.QueuedPoint&&chamber.Recovery<=0&&operatorAt!=null&&
            (store==1?VcsLink.Ammo>0:VcsLink.Ammo>0&&!VcsLink.Reloading);
        internal static bool Focused=>requested&&active&&blend>=.99f&&(Dragging||Time.unscaledTime-stepAt>.225f)&&Step!=1&&Step<6&&!waiting&&!VcsView.Blocked;
        internal static bool Dragging{get;private set;}
        internal static float Progress=>goal;
        internal static int Step=>step;
        internal static Vector2 From{get;private set;}
        internal static Vector2 To{get;private set;}
        internal static Vector2 Pointer{get;private set;}
        internal static Vector2 Control{get;private set;}
        internal static bool Gamepad=>controller;
        internal static int Helpers=>operatorAt!=null?VcsCannonCrew.Ready(operatorAt):0;
        internal static bool Guided=>store==1;
        internal static bool Offered=>model.Offered;
        internal static bool Visible(Member m,Renderer r)=>m==operatorAt&&Station&&model.Owns(r);
        internal static void Release(Member m){if(operatorAt==m)Clear();}

        static void SetFocus(bool focus)
        {
            if(focus==requested)return;
            requested=focus;
            if(focus)active=true;
            else {waiting=false;Dragging=false;sticky=false;padDown=false;}
            CursorManager.SetFlag(Flag,focus);
        }
        internal static void Clear()
        {
            SetFocus(false);
            model.Clear();DropArms();
            operatorAt=null;chamber=null;active=controller=false;
            blend=goal=visual=grasp=graspHeld=0;posed=false;step=0;store=0;
        }
        internal static bool Commands(Member m)
        {
            bool reload=Input.GetKeyDown(KeyCode.R)||VcsPad.ReloadDown;
            bool click=Input.GetMouseButtonDown(0)||VcsPad.FireDown;
            if(!reload&&!click)return false;
            if(VcsTube.Preparing)return true;
            if(m.Owner.HoldFire&&click){Vcs.Notify("Team on hold fire");return true;}
            if(VcsTube.NeedsHold(m.Owner)||VcsCannon.For(m)?.Deployed!=true||operatorAt!=m||!Station)
            {
                VcsTube.Prepare(m,reload);
                return true;
            }
            return Handle(m,reload,VcsPad.ReloadDown);
        }
        internal static void ResumeReload(Member m,bool pad)=>Handle(m,true,pad);
        static bool Handle(Member m,bool reload,bool pad)
        {
            var b=VcsCannon.For(m);
            if(b==null||!b.Deployed||operatorAt!=m||!Station)return true;
            if(b.QueuedPoint){if(reload)Vcs.Notify("X   Cancel the assigned mission");return reload;}
            if(!b.Spent&&b.Matches(VcsKit.Slot))
            {
                if(reload)Vcs.Notify(VcsLink.Ammo+VcsLink.Reserve>0?"Round already chambered":"No rounds remaining");
                return reload;
            }
            if(VcsLink.Ammo+VcsLink.Reserve<=0)
            {Vcs.Notify(store==1?"No guided rounds remaining":"No shells remaining");return true;}
            if(b.Stage==6&&b.Matches(store)){Vcs.Notify("Breech cycling");return true;}
            if(!reload){Vcs.Notify("R   Work the breech");return true;}
            SetFocus(true);
            controller=pad;padDown=false;
            ResetStep(b.Spent?(b.Matches(store)?b.Stage:Mathf.Min(2,(int)b.Stage)):0,b.Matches(store)?b.Progress/255f:0);
            VcsSoundPack.Play("BreechEnter",Recording.RigShift,.61f,-.08f,.96f);
            return true;
        }

        static void ResetStep(int next,float progress)
        {
            step=next;goal=visual=progress;stepAt=Time.unscaledTime;
            waiting=false;Dragging=false;sticky=true;grasp=0;
        }
        internal static void Tick()
        {
            var s=VcsLink.Local;int i=VcsLink.Index;
            var m=s&&s.Mode==SquadMode.Ground&&(uint)i<s.Members.Length?s.Members[i]:null;
            var b=VcsCannon.For(m);
            if(!VcsCannon.Station(m,VcsKit.Slot)||b==null||!b.Deployed||VcsVehicle.Active||!m.Part||m.Model.Dead)
            {if(operatorAt!=null||active)Clear();return;}
            if(m!=operatorAt||VcsKit.Slot!=store)
            {
                Clear();
                if(!model.Bind(m))return;
                operatorAt=m;chamber=b;store=VcsKit.Slot;
            }
            if(!model.Bind(m)){Clear();return;}
            if(requested&&(VcsView.Blocked||Vcs.Roster||!Station||VcsLink.Pending||VcsMedical.Assisting(m)))
                SetFocus(false);
            if(requested)
            {
                int next=!b.Spent?(b.Matches(store)?7:0):b.Matches(store)?b.Stage:Mathf.Min(2,(int)b.Stage);
                if(next!=step)
                {
                    if(next>step&&step<6)Touch(step);
                    ResetStep(next,b.Spent?b.Progress/255f:0);
                }
                if(step>=6)SetFocus(false);
                else
                {
                    if(step==1)goal=b.Progress/255f;
                    PollPointer();
                }
            }
            float dt=Mathf.Min(Time.deltaTime,.06f);
            blend=Mathf.MoveTowards(blend,requested?1:0,dt*(requested?3.5f:4.15f));
            if(!requested&&blend<=0){active=false;DropArms();}
            grasp=Mathf.MoveTowards(grasp,Dragging||waiting?1:0,dt*11f);
            visual=Mathf.MoveTowards(visual,goal,dt*(step==3?4.8f:step==4?5.8f:8f));
            float fraction=requested?step+visual:b.Stage+b.Progress/255f;
            bool working=b.Spent||requested&&step<6;
            float completed=working?Mathf.Clamp(fraction,0,6):0;
            float ease=Mathf.SmoothStep(0,1,blend);
            float recoil=Mathf.Max(0,1-(Time.time-b.ShotAt)/.39f);
            bool available=VcsLink.Ammo+VcsLink.Reserve>0;
            model.Pose(completed,recoil*recoil,working,Guided,available,1-ease);
            if(active)Project();
            else {step=b.Spent?b.Stage:b.Stage==7?7:0;goal=visual=b.Spent?b.Progress/255f:0;}
        }
        internal static void Filter(ref VcsInput input)
        {
            if(!requested||chamber==null||step>=6||VcsView.Blocked)return;
            input.Fire=input.Aim=input.Reload=false;input.X=input.Y=0;input.Lean=0;
            if(step==1)return;
            input.Breech=chamber.Serial;input.Handle=(byte)(step+1);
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
                VcsSoundPack.Play("BreechGrip",Recording.Buckle,.46f,step==2||step==3?.22f:-.19f,1.07f);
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
                case 0:VcsSoundPack.Play("BreechOpen",Recording.HatchOpen,.73f,-.18f,1.18f);break;
                case 1:VcsSoundPack.Play("CaseDrop",Recording.MagOut,.79f,-.27f,.76f);break;
                case 2:VcsSoundPack.Play("RoundTake",Recording.Webbing,.84f,.23f,.84f);break;
                case 3:VcsSoundPack.Play("RoundAlign",Recording.RigShift,.67f,.13f,.8f);break;
                case 4:VcsSoundPack.Play("RoundSeat",Recording.Bolt,.85f,.02f,.69f);break;
                case 5:VcsSoundPack.Play("BreechShut",Recording.HatchClose,.84f,-.13f,1.05f);break;
            }
        }

        static Vector3 Contact=>step switch
        {
            1=>model.Case,2=>model.Round,3=>model.Round,4=>model.Base,_=>model.Handle
        };
        static void Project()
        {
            var cam=VcsView.Camera;
            if(!cam||!Station)return;
            var from=step switch {1=>model.SpentBase,2=>model.PickStart,3=>model.PickEnd,4=>model.AlignedBase,5=>model.OpenHandle,_=>model.ClosedHandle};
            var to=step switch {1=>model.ExtractEnd,2=>model.PickEnd,3=>model.AlignedRound,4=>model.SeatedBase,5=>model.ClosedHandle,_=>model.OpenHandle};
            From=cam.WorldToScreenPoint(from);To=cam.WorldToScreenPoint(to);Control=cam.WorldToScreenPoint(Contact);
            // A standing destination may be above the player's view when
            // crouched over the case. Show a short, reachable stroke in the
            // direction of motion. Clamp before the cursor reaches the HUD.
            if(step==2&&!model.Offered)
            {
                From=Control-Vector2.up*(goal*Screen.height*.242f);
                To=From+Vector2.up*(Screen.height*.242f);
            }
            else if(step<6)
            {
                var delta=To-From;
                float limit=Screen.height*.355f;
                if(delta.y<0)limit=Mathf.Min(limit,Mathf.Max(22,From.y-Screen.height*.172f));
                if(delta.y>0)limit=Mathf.Min(limit,Mathf.Max(22,Screen.height*.946f-From.y));
                // Keep the grab location exactly on the moving model.
                if(delta.magnitude>limit)
                {
                    var path=delta.normalized*limit;
                    From=Control-path*goal;To=From+path;
                }
            }
        }
        static Vector3 head,lookAt;
        static bool posed;
        static void Stance(out Vector3 pos,out Vector3 target)
        {
            // Different head positions for the side lever, handoff and
            // opening. Move with a solo lift, then lean in as it slides away.
            float f=Mathf.SmoothStep(0,1,visual);
            switch(step)
            {
                case 1:
                    pos=P(-.215f,1.324f,-1.094f);target=P(-.098f,.884f,-.521f);break;
                case 2:
                    var high=P(.20f,1.36f,-1.191f);
                    pos=model.Offered?high:Vector3.Lerp(P(.261f,.902f,-1.182f),high,f);
                    target=model.Offered?P(.34f,.919f,-.713f):
                        Vector3.Lerp(P(.421f,.361f,-.751f),P(.34f,.919f,-.713f),f);
                    break;
                case 3:
                    pos=Vector3.Lerp(P(.202f,1.402f,-1.285f),P(-.064f,1.367f,-1.254f),f);
                    target=Vector3.Lerp(P(.247f,.938f,-.74f),P(.011f,.891f,-.725f),f);
                    break;
                case 4:
                    pos=Vector3.Lerp(P(-.116f,1.322f,-1.224f),P(-.153f,1.329f,-.956f),f);
                    target=Vector3.Lerp(P(-.014f,.881f,-.725f),P(-.033f,.877f,-.477f),f);
                    break;
                default:
                    pos=P(-.231f,1.322f,-1.078f);target=P(-.12f,.902f,-.439f);break;
            }
        }
        internal static void Camera(Transform eye,Member m,ref float fov)
        {
            if(m!=operatorAt||!Station)return;
            var root=model.Root;
            float into=Mathf.SmoothStep(0,1,blend);
            var sight=root.TransformPoint(P(-.292f,1.22f,-.83f));
            var rest=root.TransformPoint(P(-.41f,1.53f,-1.15f));
            Stance(out var next,out var focus);
            float spring=1-Mathf.Exp(-Mathf.Min(.064f,Time.deltaTime)*(Dragging?23f:16f));
            if(!posed){head=next;lookAt=focus;posed=true;}
            head=Vector3.Lerp(head,next,spring);lookAt=Vector3.Lerp(lookAt,focus,spring);
            var working=root.TransformPoint(head);
            var look=Quaternion.LookRotation(root.TransformPoint(lookAt)-working,Vector3.up);
            var seat=Vector3.Lerp(rest,sight,Vcs.Aim);
            eye.SetPositionAndRotation(Vector3.Lerp(seat,working,into),Quaternion.Slerp(eye.rotation,look,into));
            fov=Mathf.Lerp(fov,Mathf.Clamp(63.5f*Mathf.Max(1f,1.42f*Screen.height/Screen.width),63.5f,77f),into);
            if(active){Project();Arms(m,eye,into);}
        }
    }
}
