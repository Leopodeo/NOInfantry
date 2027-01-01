# Offline state test. Compile the production handoff controller unchanged.
# Substitute tiny in-memory scene, input and squad objects for the game's
# Unity runtime. Mesh appearance and real host receipts need FpvAcroPeers.
$ErrorActionPreference='Stop'
$file=Join-Path $PSScriptRoot '../../Source/FpvHands.cs'
$text=[IO.File]::ReadAllText((Resolve-Path -LiteralPath $file).Path)
$end=$text.IndexOf('    internal static partial class VcsHands',[StringComparison]::Ordinal)
if ($end -le 0) {throw 'Could not isolate the production handoff controller'}
$text=$text.Substring(0,$end)
$mocks=@'
    public class Squad
    {
        public Member[] Members={new Member()};
        public int left=4;
        public bool wing;
        public Team Fpv=new Team();
        public Flight f=new Flight();
        public static implicit operator bool(Squad s)=>s!=null;
    }
    public class Member { public Squad Owner; }
    public class Team { public bool InFlight; }
    public class Flight { public bool Active;public float Pending,Age; }
    public class VcsFpv
    {
        public static Flight Find(Squad s)=>s.f;
        public static int Stock(Squad s)=>s.left;
        public static bool WingTeam(Squad s)=>s.wing;
    }
    public class VcsCommand{public static bool Busy;}
    public class VcsView {public static bool InMenu,Blocked;}
    public class Vcs {public static bool Roster;}
    public class TacticalInput {public static bool CycleAttempt,Alt;}
    public class VcsVehicle{public static bool Active;}
    public class VcsDeployment{public static bool Open;}
    public class VcsPad{public static Vector Move=new Vector();public static bool Wheel;}
    public class Vector{public float sqrMagnitude;}
    public class VcsTransport{public static bool Menu;}
    public class VcsDismount{public static bool Pointer;}
    public class VcsThermal{public static bool Pointer;}
    public class VcsTactical{public static bool Blocked;}
    public class VcsTransit{public static bool OnFoot(Squad s,int n)=>true;}
    public class VcsDeath{public static bool Blocked;}
    public class VcsLink{public static bool Pending;public static int Index;}
    public class VcsRules{public static bool Eligible(Squad s,int n)=>s&&n==0;}
    public class GameManager{public static bool IsHeadless;}
    public class DynamicMap{public static bool mapMaximized;}
    public enum Recording{Cloth,Webbing}
    public class VcsSoundPack {public static int equip,release;
    public static void Play(string id,Recording r,float a,float b,float c){if(r==Recording.Cloth)release++;else equip++;}}
    public class VcsHands{
        public class LaunchRig
        {
            public Transform View=new Transform();public Member Member;
            public bool Wing;
            public LaunchRig(Transform t,Member m,bool wing){Member=m;View.parent=t;Wing=wing;}
            public static float LastT;
            public void Pose(Camera eye,float t){LastT=t;}
        }
    }
    public class Exercise
    {
        static int tests;
        static void Check(bool b,string msg){if(!b)throw new System.Exception(msg);tests++;}
        public static int Run()
        {
            var s=new Squad();
            var cam=new Camera();
            s.Members[0].Owner=s;
            bool Eye()=>VcsFpvHands.AtEye(s,cam);
            bool Walk()=>VcsFpvHands.CanWalk(s);
            bool Visible()=>VcsFpvHands.Visible;
            Time.frameCount=7;Time.time=Time.unscaledTime=2;
            Input.left=true;
            VcsFpvHands.Equip();
            Check(!VcsFpvHands.CanLaunch,"click during open");
            Check(Eye()&&Visible(),"awaiting physical equip");
            Time.frameCount++;
            VcsFpvHands.CheckTrigger();
            Check(!VcsFpvHands.CanLaunch,"open held");
            Input.left=false;VcsFpvHands.CheckTrigger();
            Check(VcsFpvHands.CanLaunch&&Walk(),"on foot and ready");
            VcsView.Blocked=true;Check(!Walk(),"paused");
            VcsView.Blocked=false;TacticalInput.Alt=true;Check(!Walk(),"Alt");
            TacticalInput.Alt=false;
            VcsLink.Pending=true;Check(!Walk(),"lease transfer");VcsLink.Pending=false;
            VcsThermal.Pointer=true;Check(!Walk(),"thermal pointer");VcsThermal.Pointer=false;
            VcsTactical.Blocked=true;Check(!Walk(),"tactical menu");VcsTactical.Blocked=false;
            DynamicMap.mapMaximized=true;
            Check(!Eye()&&!Visible()&&!Walk()&&!VcsFpvHands.CanLaunch,"pointer map");
            DynamicMap.mapMaximized=false;
            Check(Eye()&&Visible()&&Walk()&&VcsSoundPack.equip==1,"map resume");
            VcsCommand.Busy=true;Check(!VcsFpvHands.CanLaunch,"menu busy");VcsCommand.Busy=false;
            s.f.Pending=4;s.left=0;
            Check(Eye()&&Visible()&&!Walk()&&VcsSoundPack.release==0,"reserves ahead of peer response");
            s.left=1;s.f.Pending=0;
            Check(Eye()&&Visible()&&Walk()&&VcsSoundPack.release==0,"blocked launch");
            s.f.Active=true;s.left=0;Input.w=true;
            Check(Eye()&&Visible()&&!Walk()&&VcsSoundPack.release==1,"accepted last quad");
            Time.time=2.1f;
            Check(Eye()&&VcsHands.LaunchRig.LastT>.095f&&VcsSoundPack.release==1,"release animation");
            Time.time=2.22f;
            Check(!Eye()&&!Visible()&&!Walk(),"camera switch");
            Check(!Eye()&&VcsSoundPack.release==1,"no second toss");
            s.f.Active=false;
            Check(!Eye()&&!Visible()&&!Walk(),"out of stock");
            s.left=4;
            Check(Eye()&&Visible()&&!Walk(),"throttle after autopilot exit");
            Input.w=false;
            VcsPad.Move.sqrMagnitude=.16f;
            Check(!Walk(),"non-neutral stick on return");
            VcsPad.Move.sqrMagnitude=0;
            Check(Walk(),"return to walking");
            s.f.Active=true;s.f.Age=1.5f;
            Check(!Eye()&&!Visible()&&VcsSoundPack.release==1,"no late handoff");
            VcsFpvHands.Clear();
            s.f.Active=false;
            s.wing=true;
            Check(Eye()&&Visible()&&!Walk(),"stationary wing transmitter");
            s.f.Active=true;s.f.Age=0;
            Check(Eye()&&Visible()&&!Walk(),"wing thumb press");
            Time.time+=.17f;
            Check(!Eye()&&!Visible()&&!Walk(),"wing video handoff");
            Check(!Eye()&&!Visible(),"wing re-entry without a duplicate press");
            s.f.Active=false;
            s.wing=false;s.Fpv.InFlight=true;
            Check(!Eye()&&!Visible()&&!Walk(),"AI sortie");
            s.Fpv.InFlight=false;
            VcsFpvHands.Equip();
            Check(!VcsFpvHands.CanLaunch,"click on same frame as opening via commands");
            Check(Eye()&&Visible()&&Walk(),"next quad");
            VcsFpvHands.Hide();
            Check(!Visible()&&!Walk(),"hidden when native camera changes");
            Check(Eye()&&Visible()&&Walk(),"resume native camera");
            VcsDeath.Blocked=true;
            Check(!Eye()&&!Visible()&&!Walk(),"death cleanup");
            return tests;
        }
    }
}
namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(GameObject o){}
        public static implicit operator bool(Object s)=>s!=null;
    }
    public class GameObject:Object
    {
        public bool activeSelf=true;
        public bool activeInHierarchy=>activeSelf;
        public void SetActive(bool active){activeSelf=active;}
    }
    public class Transform:Object{public Transform parent;public GameObject gameObject=new GameObject();}
    public class Camera:Object{public Transform transform=new Transform();}
    public class Time{public static int frameCount;public static float time,unscaledTime;}
    public enum KeyCode{A,D,W,S}
    public class Input
    {
        public static bool left,w;
        public static bool GetMouseButton(int n)=>left;
        public static bool GetKey(KeyCode k)=>w&&k==KeyCode.W;
    }
}
namespace UnityEngine.Rendering{public class Empty{}}
'@
Add-Type -TypeDefinition ($text+$mocks)
"FPV hand controller mocked checks passed: $([NOInfantry.Squads.Exercise]::Run())"
