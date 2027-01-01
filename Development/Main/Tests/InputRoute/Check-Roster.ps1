#Requires -Version 7.0
# Run the production key sampler, native key guard and squad toggle in
# memory. Only the device and scene state are substitutes.
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../../Source'
$inputCode=Get-Content -Raw -LiteralPath (Join-Path $root 'TacticalInput.cs')
$vcsCode=Get-Content -Raw -LiteralPath (Join-Path $root 'Vcs.cs')
function Get-RosterSource([string]$source,[string]$from,[string]$until) {
    $a=$source.IndexOf($from,[StringComparison]::Ordinal)
    if($a -lt 0){throw "Missing source marker $from"}
    $b=$source.IndexOf($until,$a,[StringComparison]::Ordinal)
    if($b -lt 0){throw "Missing source marker $until"}
    $source.Substring($a,$b-$a)
}
$policy=Get-RosterSource $inputCode 'enum Context' '[HarmonyPostfix'
$chord=Get-RosterSource $vcsCode 'if(TacticalInput.CycleAttempt)' 'if(VcsCommand.Handle())'
$toggle=Get-RosterSource $vcsCode 'if(TacticalInput.RosterTab(' 'if(Roster)'
$code=@"
using System;
namespace RosterChecks
{
    internal static class TacticalInput
    {
        $policy
        public static bool ClaimsTab()=>Claim(KeyCode.Tab);
    }
    internal static class Vcs
    {
        public static KeyCode ReleaseKey=KeyCode.F9;
        public static bool Roster,safe,modified;
        public static int CursorIndex,member=2,switched;
        static void SwitchMember(){switched+=TacticalInput.Reverse?-1:1;Roster=false;}
        static bool Down(KeyCode k)=>Input.GetKeyDown(k);
        public static void Commands()
        {
            $chord
            $toggle
        }
    }
"@
$code+=@'
    enum KeyCode { None,T,Tab,G,N,E,Q,LeftControl,RightControl,LeftShift,RightShift,LeftAlt,RightAlt,H,L,U,
        B,V,F9,Return,Backspace,LeftArrow,RightArrow,UpArrow,DownArrow,J,K,KeypadEnter,R,X,W,A,S,D,C,Home,
        F,P,Space,LeftBracket,RightBracket,Y,Z,Alpha0,Alpha9,Keypad0,Keypad9,Mouse3 }
    enum SquadMode { Ground,Paradropping }
    enum VehicleSeat { Driver,Passenger }
    class ConfigEntry<T> {public T Value;}
    class ConfigFile {public ConfigEntry<T> Bind<T>(string a,string b,T v,string c)=>new(){Value=v};}
    class Squad
    {
        public int[] Members={0,1,2};
        public SquadMode Mode;
        public static implicit operator bool(Squad squad)=>squad!=null;
    }
    static class Input
    {
        public static KeyCode[] keys={};
        public static bool press;
        public static bool GetKey(KeyCode k)=>Array.IndexOf(keys,k)>=0;
        public static bool GetKeyDown(KeyCode k)=>press&&k==KeyCode.Tab;
        public static bool GetMouseButtonDown(int i)=>false;
        public static int mousePosition=>0;
    }
    static class VcsAudio {public static int cues;public static void Cue(int id)=>cues++;}
    static class Time {public static int frameCount;public static float timeScale=1;}
    static class MissionManager {public static bool IsRunning=>true;}
    static class GameManager {public static bool IsHeadless=>false;}
    static class Application {public static bool isFocused=true;}
    static class VcsDeath {public static bool Blocked=>false;}
    static class VcsView {public static bool InMenu;}
    static class VcsCommand {public static bool Busy;}
    static class VcsDeployment {public static bool Open=>false;}
    static class VcsTransport {public static bool Menu=>false;}
    static class VcsTactical {public static bool Open=>false;}
    static class VcsFirePanel {public static bool Open=>false;}
    static class VcsCannonLoad {public static bool Active=>false;}
    static class VcsDirectLoad {public static bool Active=>false;}
    static class VcsHowitzer {public static bool Active=>false;}
    static class VcsPad {public static bool Wheel=>false;public static bool SwitchChord,RosterDown;}
    static class VcsLink {public static Squad Local=new();public static int Index=>2;public static bool Pending;}
    static class VcsManifest {public static object Current=>null;public static int Count=>0;public static bool Pending=>false;}
    static class VcsScout {public static bool Open;public static bool Video=>false;}
    static class VcsVehicle {public static bool Active;public static bool ConsoleOpen=>false;public static bool Door=>false;public static VehicleSeat Seat=>VehicleSeat.Driver;}
    static class VcsMotorcycle {public static bool Active;}
    static class VcsMedical {public static bool Assisting(int i)=>false;}
    static class VcsGrenades {public static bool Charging=>false;}
    static class VcsTube {public static bool Locked=>false;}
    static class VcsJourney {public static bool Aboard;public static bool Direct=>false;public static bool OtherPilot=>false;}
    static class VcsTransit {public static bool OnFoot(Squad s,int i)=>!VcsJourney.Aboard;}
    static class VcsKit {public static bool Optical;public static bool DroneBinding(KeyCode k)=>false;}
    static class VcsLean {public static bool AdsQ=>false;}
    static class VcsInterface {public static KeyCode Key=>KeyCode.Q;public static KeyCode SightKey=>KeyCode.Mouse3;}
    static class VcsSettings {public static KeyCode SeatKey=KeyCode.Tab;}
    static class FieldOperators {public static bool Mounted;public static bool Detached(int i)=>Mounted;}
    static class DynamicMap {public static bool mapMaximized;}
    static class NativeInfantryPage {public static bool HasActiveTool=>false;public static bool BlocksScreenPoint(int p)=>false;}

    public static class Test
    {
        static int frames;
        static void Step(string name,bool claims,bool open,int switches=0,bool down=true,params KeyCode[] held)
        {
            Input.keys=held;Input.press=down;Time.frameCount++;
            int before=Vcs.switched,cues=VcsAudio.cues;
            bool prior=Vcs.Roster;
            bool native=TacticalInput.ClaimsTab();
            Vcs.Commands();
            if(native!=claims||TacticalInput.ClaimsTab()!=claims||Vcs.Roster!=open||
               Vcs.switched-before!=switches||VcsAudio.cues-cues!=(prior!=open&&switches==0?1:0)||
               open&&Vcs.CursorIndex!=Vcs.member)throw new Exception(name);
            frames++;
        }
        public static int Run()
        {
            Step("open on foot",true,true);
            Step("hold without repeat",true,true,0,false,KeyCode.Tab);
            Step("release without closing",true,true,0,false);
            Step("close on foot",true,false);
            VcsKit.Optical=true;Step("open with optics",true,true);
            Step("cycle from roster",true,false,1,true,KeyCode.LeftControl);
            VcsKit.Optical=false;
            Step("reverse cycle",true,false,-1,true,KeyCode.RightControl,KeyCode.LeftShift);
            VcsLink.Pending=true;Step("pending cycle stays consumed",true,false,0,true,KeyCode.LeftControl);
            VcsLink.Pending=false;
            VcsPad.SwitchChord=true;Step("controller cycle",true,false,1,false);VcsPad.SwitchChord=false;
            VcsPad.RosterDown=true;Step("controller open",true,true,0,false);Step("controller close",true,false,0,false);
            VcsPad.RosterDown=false;
            DynamicMap.mapMaximized=true;Step("native map",false,false);DynamicMap.mapMaximized=false;
            VcsCommand.Busy=true;Step("command tab",true,false);VcsCommand.Busy=false;
            VcsScout.Open=true;Step("receiver",true,false);VcsScout.Open=false;
            VcsJourney.Aboard=true;Step("passenger seat",true,false);
            Vcs.Roster=true;Step("close passenger roster",true,false);
            VcsSettings.SeatKey=KeyCode.F;Step("rebound passenger seat",false,false);
            VcsJourney.Aboard=false;VcsVehicle.Active=true;Step("rebound crew key",false,false);
            VcsSettings.SeatKey=KeyCode.Tab;Step("crew weapon",true,false);
            Step("no crew cycle",true,false,0,true,KeyCode.LeftControl);
            VcsVehicle.Active=false;VcsMotorcycle.Active=true;Step("rider",false,false);VcsMotorcycle.Active=false;
            FieldOperators.Mounted=true;Step("emplacement",false,false);FieldOperators.Mounted=false;
            VcsLink.Local.Mode=SquadMode.Paradropping;Step("airborne",false,false);
            VcsLink.Local.Mode=SquadMode.Ground;
            VcsView.InMenu=true;Step("chat or menu",false,false);VcsView.InMenu=false;
            Application.isFocused=false;Step("unfocused",false,false);Application.isFocused=true;
            VcsLink.Local=null;Step("aircraft pilot",false,false);
            return frames;
        }
    }
}
'@
Add-Type -TypeDefinition $code
"Tab input routing passed $([RosterChecks.Test]::Run()) simulated frames."
