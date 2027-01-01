#Requires -Version 7.0
# Run the shipping ownership rules and the server's real Ask, Accept and Tick
# handlers in memory. Only the scene, local UI, peers and message transport are fake.
param([string]$Core=(Join-Path $PSScriptRoot '../../Core'))
$ErrorActionPreference='Stop'
$ns='ConsentChecks'+[Guid]::NewGuid().ToString('N')
$code="using System; using System.Collections.Generic; namespace $ns {"
foreach($name in 'SquadOwnership','SquadHandoff'){
    $path=Join-Path $Core "$name.cs"
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $type=$tree.GetRoot().Members[0].Members[0]
    if($type.Identifier.ValueText -ne $name){throw "Missing $name in $path"}
    if($name -eq 'SquadOwnership'){$code+=$type.ToFullString();continue}
    $code+='internal static partial class SquadHandoff {'
    foreach($member in $type.Members){
        if($member.Identifier.ValueText -notin 'Request','Cancel','Respond','Send','Receive','Tell','NameOf','CanAsk','LocalPlayer'){
            $code+=$member.ToFullString()
        }
    }
    $code+='}'
}
$code+=@'
class SceneObject { public static implicit operator bool(SceneObject obj)=>obj!=null; }
class INetworkPlayer { public bool Online=true; }
class Player:SceneObject {
    public uint NetId;
    public ulong SteamID;
    public SceneObject HQ;
    public bool IsServer=true;
    public INetworkPlayer Owner=new();
}
enum SquadMode { Ground,Carried }
class Squad:SceneObject {
    public bool Server=true, Initialized=true, GroundPickupCarrier, F7PickupAircraft, AfterShelterPickup;
    public int AliveCount=4;
    public SquadMode Mode;
    public ulong CommandOwner;
    public uint CommandPlayerId;
    public Unit Vehicle;
    public (string Name,int Size) Spec=("Scouts",4);
}
class Unit:SceneObject {
    public uint NetId=17;
    public Squad Team;
    public bool disabled, IsServer=true;
    public SceneObject NetworkHQ;
    public (SceneObject Value,int Index) HQ=>(NetworkHQ,1);
    public bool IsSlung()=>false;
    public bool TryGetComponent<T>(out T component) where T:class { component=Team as T;return component!=null; }
}
struct PersistentID {
    public uint Id;
    public static Unit Vehicle;
    public bool TryGetUnit(out Unit unit){unit=Vehicle;return Id==45;}
}
static class SquadNet {
    public static Player[] Peers;
    public static bool Dirty;
    public static void ForConnected(Action<INetworkPlayer,Player> visit) {
        foreach(var p in Peers)if(p.Owner.Online)visit(p.Owner,p);
    }
    public static bool Authenticated(INetworkPlayer peer,Player p)=>peer==p.Owner&&peer.Online;
    public static bool VisibleTo(INetworkPlayer peer,Unit v)=>peer.Online;
}
static class Time { public static float unscaledTime; }
static class MissionManager { public static bool IsRunning=true; }
static class Mathf { public static float Max(float x,float y)=>Math.Max(x,y); }
static class GameManager { public static bool GetLocalPlayer<T>(out T p){p=default;return false;} }

internal static partial class SquadHandoff {
    static bool LocalPlayer(Player p)=>false;
    static string NameOf(Player p)=>p.NetId.ToString();
    static void ClearUI(){}
    static void ShowNotice(string message){}
    static Player restored;
    static void Tell(Player p,Op op,uint id,string message,string team="") {
        if(op==Op.Restored)restored=p;
    }
    static void Require(bool valid,string label){if(!valid)throw new Exception(label);}
    static void RunCase(string scenario,ulong steam) {
        Reset();restored=null;Time.unscaledTime=1;
        var faction=new SceneObject();var enemy=new SceneObject();
        var owner=new Player{NetId=1,SteamID=steam,HQ=faction};
        var guest=new Player{NetId=2,SteamID=steam,HQ=faction};
        var other=new Player{NetId=3,SteamID=steam,HQ=faction};
        SquadNet.Peers=new[]{owner,guest,other};
        var squad=new Squad{Vehicle=new Unit{NetworkHQ=faction}};
        squad.Vehicle.Team=squad;PersistentID.Vehicle=squad.Vehicle;
        SquadOwnership.SetOwner(squad,owner);
        int callbacks=0;Player assigned=null;
        Transferred=(s,p)=>{Require(s==squad,scenario+" changed another team");assigned=p;callbacks++;};
        byte[] ask=new byte[13];ask[0]=(byte)Op.Ask;
        BitConverter.GetBytes(41u).CopyTo(ask,1);BitConverter.GetBytes(45u).CopyTo(ask,5);
        BitConverter.GetBytes(squad.Vehicle.NetId).CopyTo(ask,9);
        Handle(guest.Owner,guest,ask);
        Require(pending.Count==1&&pending[0].To==owner&&callbacks==0,scenario+" failed to offer to the commander");
        byte[] accept=new byte[5];accept[0]=(byte)Op.Accept;BitConverter.GetBytes(pending[0].Ticket).CopyTo(accept,1);
        Handle(owner.Owner,owner,accept);
        Require(granted.Count==1&&pending.Count==0&&callbacks==1&&assigned==guest&&
            SquadOwnership.CanCommand(squad,guest)&&!SquadOwnership.CanCommand(squad,owner),scenario+" failed approval");
        void TickHost(){Time.unscaledTime+=1;Tick(true);}
        // Losing a camera or reaching the original request timeout cannot revoke an accepted grant.
        Time.unscaledTime+=90;TickHost();
        Require(granted.Count==1&&callbacks==1&&SquadOwnership.CanCommand(squad,guest),scenario+" grant expired");
        Player expected=owner;
        switch(scenario) {
            case "guest leaves": guest.Owner.Online=false;break;
            case "grantor leaves": owner.Owner.Online=false;expected=guest;break;
            case "both leave":
                owner.Owner.Online=false;TickHost();
                Require(granted.Count==1&&SquadOwnership.CanCommand(squad,guest),"Leaving grantor revoked the guest");
                guest.Owner.Online=false;expected=null;break;
            case "grantor changed faction": owner.HQ=enemy;guest.Owner.Online=false;expected=null;break;
            case "guest changed faction": guest.HQ=enemy;break;
            case "new recipient session":
                SquadOwnership.SetOwner(squad,other);guest.Owner.Online=false;expected=other;break;
            case "aboard": squad.Mode=SquadMode.Carried;guest.Owner.Online=false;expected=guest;break;
            default: throw new Exception(scenario);
        }
        Tick(false);
        Require(callbacks==1&&granted.Count==1,scenario+" client tick changed ownership");
        TickHost();TickHost();
        Require(squad.CommandPlayerId==(expected?.NetId??0)&&squad.CommandOwner==(expected?.SteamID??0),
            scenario+" stale or incorrect ownership");
        Require(SquadOwnership.CanCommand(squad,expected??other)&&SquadOwnership.HasOwner(squad)==(expected!=null),
            scenario+" wrong command access");
        Require(restored==(expected==owner?owner:null),scenario+" incorrect restoration notice");
        bool changed=expected==owner||expected==null;
        Require(callbacks==(changed?2:1)&&assigned==(changed?expected:guest),scenario+" incorrect add-on ownership callback");
        Require(granted.Count==(scenario=="grantor leaves"?1:0),scenario+" incorrect grant lifetime");
    }
    public static int Run() {
        int count=0;
        foreach(ulong steam in new ulong[]{0,917})
            foreach(string scenario in new[]{"guest leaves","grantor leaves","both leave","grantor changed faction",
                "guest changed faction","new recipient session","aboard"}){RunCase(scenario,steam);count++;}
        return count;
    }
}
}
'@
$types=Add-Type -TypeDefinition $code -PassThru -IgnoreWarnings -WarningAction SilentlyContinue
$probe=$types | Where-Object Name -eq SquadHandoff
"PASS  $($probe::Run()) approved squad handoffs with zero and shared platform IDs."
