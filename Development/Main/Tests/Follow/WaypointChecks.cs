// In-memory fixture for Check-Waypoints.ps1. These declarations model Harmony's
// instruction shape and Unity's outside-world state. The policy test executes
// the injected calls on a dynamic method with the same argument positions.
class CodeInstruction
{
    internal OpCode opcode;
    internal object operand;
    internal CodeInstruction(OpCode code,object value=null){opcode=code;operand=value;}
}
static class AccessTools
{
    const BindingFlags Flags=BindingFlags.Static|BindingFlags.NonPublic;
    public static MethodInfo Method(Type t,string n)=>t.GetMethod(n,Flags);
    public static MethodBase DeclaredMethod(Type t,string n,Type[] a)=>t.GetMethod(n,Flags,null,a,null);
}
class Player:Live {public FactionHQ HQ;public ulong SteamID;}
static partial class VcsTransport
{
    internal class Transfer {public Player Holder;}
    internal static Dictionary<Squad,Transfer> grants=new();
    static bool InHandoff(Squad s)=>grants.ContainsKey(s);
    internal static bool Assigned(Squad s)=>s.Booked;
}
static class NavigationPolicy
{
    internal static bool Allow(Squad s,Player p)=>true;
    internal static string Apply(Player p,bool auto)=>null;
    internal static void Hold(Squad s,bool explicitOrder=true)
    {
        if(explicitOrder)s.GroundOrderRevision++;
        MapRoutes.Clear(s);
        s.HasDestination=s.HasPendingManualOrder=s.AutonomousObjectives=s.ManualDestination=false;
        s.EditorRoutePaused=true;
    }
    internal static void RememberManual(Squad s,GlobalPosition mark){s.PendingManualDestination=mark;s.HasPendingManualOrder=true;}
    internal static void RememberObjective(Squad s,GlobalPosition mark){s.PendingObjective=mark;s.HasPendingObjective=true;}
}
static class GroundMovement
{
    internal static bool SetDestination(Squad s,GlobalPosition mark,bool manual=false,bool boardingApproach=false)
    {
        if(manual&&!boardingApproach){s.GroundOrderRevision++;s.GroundPickupCarrier=null;MapRoutes.ManualOrder(s);}
        s.HasDestination=true;s.Destination=mark;s.ManualDestination=manual;
        return true;
    }
}
static class MapOrderReceipt
{
    public struct Result {public uint Id;public int Accepted,Requested;public string Text;}
    static uint n;
    public static uint NextId()=>++n;
}
static class VcsOrders
{
    public static MapOrderReceipt.Result Last;
    internal static void Send(byte[] packet,string title)=>Last=VcsFollow.Apply(GameManager.Local,null,packet,
       new MapOrderReceipt.Result{Id=BitConverter.ToUInt32(packet,0)});
}
public static class FollowChecks
{
    static int checks;
    static Player p,q;
    static GlobalPosition a=new(50,0,20),b=new(100,0,10),c=new(150,0,0);
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}
    static Squad Team(uint id,Player who)
    {
        var v=new GroundVehicle{persistentID=new PersistentID{Id=id},NetId=id+100,NetworkHQ=who.HQ};
        PersistentID.Units[id]=v;
        var s=v.Team=new Squad{Vehicle=v,Player=who,Token=id+12,Index=1};
        Squad.Live.Add(s);return s;
    }
    static int Command(Player player,byte[] bytes)
    {
        int n=0;string answer="";
        if(VcsFollow.NativeWaypoints.Prefix(player,ref bytes,ref n,ref answer))answer=MapRoutes.Apply(player,bytes,out n);
        return n;
    }
    static byte[] Packet(GlobalPosition x,bool append=true,params uint[] ids)=>MapRoutes.Encode(ids.Length==0?new uint[]{1}:ids,x,append);
    static void Toggle(Squad s){VcsLink.Local=s;GameManager.Local=s.Player;VcsFollow.Toggle(s);}
    static Func<Player,IEnumerable<Squad>,Func<Squad,bool>,IEnumerable<Squad>> PolicyFilter()
    {
        Func<IEnumerable<Squad>,Func<Squad,bool>,IEnumerable<Squad>> where=Enumerable.Where;
        Func<IEnumerable<int>,Func<int,bool>,IEnumerable<int>> other=Enumerable.Where;
        var unchanged=new CodeInstruction(OpCodes.Call,other.Method);
        Check(VcsFollow.NativePolicy.Transpiler(new[]{unchanged}).Single()==unchanged,"Unrelated predicate patched");
        var selected=new CodeInstruction(OpCodes.Call,where.Method);
        var ops=VcsFollow.NativePolicy.Transpiler(new[]{selected}).ToArray();
        Check(ops.Length==3&&ops[0]==selected&&ops[1].opcode==OpCodes.Ldarg_0&&ops[2].opcode==OpCodes.Call,"Wrong native filter injection");
        var method=new DynamicMethod("Policy",typeof(IEnumerable<Squad>),
            new[]{typeof(Player),typeof(IEnumerable<Squad>),typeof(Func<Squad,bool>)},typeof(FollowChecks),true);
        var il=method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_1);il.Emit(OpCodes.Ldarg_2);
        foreach(var op in ops)if(op.operand is MethodInfo m)il.Emit(op.opcode,m);else il.Emit(op.opcode);
        il.Emit(OpCodes.Ret);
        return (Func<Player,IEnumerable<Squad>,Func<Squad,bool>,IEnumerable<Squad>>)method.CreateDelegate(
            typeof(Func<Player,IEnumerable<Squad>,Func<Squad,bool>,IEnumerable<Squad>>));
    }
    public static string Run()
    {
        var hq=new FactionHQ();p=new Player{HQ=hq,SteamID=31};q=new Player{HQ=hq,SteamID=32};
        var s=Team(1,p);var t=Team(2,q);var other=Team(3,p);other.Token=0;
        MapRoutes.Restore(s,new[]{a,b});
        foreach(var mode in new[]{SquadMode.Deploying,SquadMode.Paradropping})
        {
            NavigationPolicy.Hold(s);s.Mode=mode;
            uint before=s.GroundOrderRevision;
            s.EarlyFeet=0;Toggle(s);
            Check(!VcsFollow.Active(s)&&before==s.GroundOrderRevision,"Allowed caller who had not reached safe ground");
            s.EarlyFeet=s.Index;Toggle(s);
            Check(VcsFollow.Active(s)&&before==s.GroundOrderRevision,"Released soldier could not order the rest to follow");
            Toggle(s);
            Check(!VcsFollow.Active(s)&&before==s.GroundOrderRevision,"Ending early Follow overwrote a native order");
            Toggle(s);s.HasPendingManualOrder=true;s.PendingManualDestination=c;
            VcsFollow.Tick();
            Check(!VcsFollow.Active(s)&&s.HasPendingManualOrder&&s.PendingManualDestination==c,"A newer order lost to early Follow");
            s.HasPendingManualOrder=false;Toggle(s);
            s.HasPendingManualOrder=true;s.PendingManualDestination=b;
            VcsFollow.BeforeHandoff(s);
            Check(!VcsFollow.Active(s)&&s.HasPendingManualOrder&&s.PendingManualDestination==b,"Last frame order lost at handoff");
            s.HasPendingManualOrder=false;Toggle(s);VcsFollow.BeforeHandoff(s);
            s.Mode=SquadMode.Ground;s.EarlyFeet=-1;
            MapRoutes.Restore(s,new[]{a,b});
            VcsFollow.Landed(s);
            Check(VcsFollow.Active(s)&&MapRoutes.Count(s)==0,"Follow lost at handoff");
            Toggle(s);
            Check(!VcsFollow.Active(s)&&MapRoutes.Pending(s).SequenceEqual(new[]{a,b}),"Transport route lost on ending Follow");
        }
        VcsMedicalEvac.Inbound=s;uint rev=s.GroundOrderRevision;
        VcsFollow.Acquired(p,null,s,s.Index);
        Check(!VcsFollow.Active(s)&&MapRoutes.Pending(s).SequenceEqual(new[]{a,b})&&rev==s.GroundOrderRevision,"Automatic Follow displaced evacuation");
        Toggle(s);Check(!VcsFollow.Active(s)&&VcsOrders.Last.Accepted==0&&MapRoutes.Pending(s).SequenceEqual(new[]{a,b})&&rev==s.GroundOrderRevision,"Evacuation guard");
        VcsMedicalEvac.Inbound=null;Toggle(s);
        Check(VcsFollow.Active(s)&&MapRoutes.Count(s)==0,"Follow after recall");
        VcsFollow.Tick();Check(s.HasDestination&&s.Destination!=a,"No transient approach");
        var bad=Packet(c);bad[13]=2;
        foreach(var bytes in new[]{bad,Packet(new(float.NaN,0,0)),Packet(new(0,float.PositiveInfinity,0)),Packet(new(-6000,0,0)),Packet(new(0,0,1e7f)),Packet(c,true,99),Packet(c).Take(15).ToArray()})
            Check(Command(p,bytes)==0&&VcsFollow.Active(s)&&MapRoutes.Count(s)==0,"Invalid point displaced Follow");
        Check(Command(q,Packet(c))==0&&VcsFollow.Active(s),"Second commander");
        Check(Command(p,Packet(c))==1&&MapRoutes.Pending(s).SequenceEqual(new[]{a,b,c})&&!VcsFollow.Active(s),"Native append included chase point or lost saved legs");
        MapRoutes.Restore(s,Enumerable.Range(0,16).Select(i=>new GlobalPosition(i+1,0,0)).ToArray());
        var full=MapRoutes.Pending(s);Toggle(s);VcsFollow.Tick();
        Check(Command(p,Packet(c))==0&&VcsFollow.Active(s),"Full queue displaced");
        MapRoutes.Restore(t,new[]{a,b});Toggle(t);
        var original=Packet(c,true,1,2,3);var copy=(byte[])original.Clone();
        Check(Command(p,original)==1&&original.SequenceEqual(copy)&&VcsFollow.Active(s)&&VcsFollow.Active(t)&&MapRoutes.Count(other)==1,"Mixed selection changed a blocked team or original packet");
        Toggle(s);Check(MapRoutes.Pending(s).SequenceEqual(full),"Suspended full queue changed");
        Toggle(t);Check(MapRoutes.Pending(t).SequenceEqual(new[]{a,b}),"Competing player's saved route changed");
        Toggle(s);Check(Command(p,Packet(c,false))==1,"Replacement rejected");VcsFollow.Tick();
        Check(!VcsFollow.Active(s)&&MapRoutes.Pending(s).SequenceEqual(new[]{c}),"Old legs overrode replacement");
        NavigationPolicy.Hold(s);Toggle(s);VcsFollow.Tick();
        Check(Command(p,Packet(c))==1&&MapRoutes.Pending(s).SequenceEqual(new[]{c})&&!VcsFollow.Active(s),"Chase destination became a waypoint on an empty route");
        for(int i=1;i<=16;i++)
        {
            var route=Enumerable.Range(1,i).Select(k=>new GlobalPosition(k,0,k)).ToArray();
            MapRoutes.Restore(s,route);Toggle(s);VcsFollow.Tick();
            var appended=Command(p,Packet(c));
            Check(appended==(i==16?0:1),"Incorrect count for "+i);
            if(i==16)Toggle(s);
            Check(MapRoutes.Pending(s).SequenceEqual(i<16?route.Append(c):route),"Incorrect order for "+i);
        }
        bool Native(Squad team,Player caller,bool valid=true)
        {
            VcsFollow.NativeDestination.Postfix(team,caller,ref valid);
            return valid;
        }
        foreach(bool append in new[]{true,false})
        {
            var rally=new GroundVehicle();s.GroundPickupCarrier=rally;
            var starting=MapRoutes.Pending(s);uint firstRev=s.GroundOrderRevision;
            Check(Command(q,Packet(c,append,1))==0&&s.GroundPickupCarrier==rally&&firstRev==s.GroundOrderRevision,"Vehicle crew broke another player's pickup");
            Check(!Native(s,q)&&Native(s,p)&&Native(s,null)&&!Native(s,p,false),"UnitCommand player gate or AI regression");
            Check(Command(q,Packet(c,append,1,2))==1&&s.GroundPickupCarrier==rally&&MapRoutes.Pending(s).SequenceEqual(starting),"Mixed pickup request rejected or modified wrong squad");
            uint token=s.Token;s.Token=0;
            VcsTransport.grants[s]=new VcsTransport.Transfer{Holder=p};
            Check(!Native(s,q)&&Native(s,p)&&Command(q,Packet(c,append,1))==0&&s.GroundPickupCarrier==rally,"Lost temporary pickup right after F9");
            Check(Command(p,Packet(c,append,1))==1&&s.GroundPickupCarrier==null,"Authorized passenger could not override pickup");
            VcsTransport.grants.Remove(s);s.Token=token;
        }
        Check(Native(s,q)&&Native(s,p)&&!Native(s,q,false),"Idle native destination altered");
        // Private, disabled, enemy and uninitialized squads must stay outside
        // the policy loop. An expired passenger lease must stop blocking it.
        var policy=PolicyFilter();
        var wrongSide=Team(4,new Player{HQ=new FactionHQ()});
        var privateTeam=Team(5,p);privateTeam.CommandOwner=31;privateTeam.Token=0;
        var disabled=Team(6,p);disabled.Vehicle.disabled=true;
        var unready=Team(7,p);unready.Initialized=false;
        var friendly=Team(8,p);friendly.Token=0;
        var waiting=Team(9,p);waiting.Token=0;
        s.GroundPickupCarrier=new GroundVehicle();t.GroundPickupCarrier=new GroundVehicle();waiting.GroundPickupCarrier=new GroundVehicle();
        VcsTransport.grants[waiting]=new VcsTransport.Transfer{Holder=p};
        Squad[] All(Player caller)=>policy(caller,Squad.Live,team=>team!=null&&team.Initialized&&
            !team.Vehicle.disabled&&SquadOwnership.CanCommand(team,caller)).ToArray();
        Check(All(q).ToHashSet().SetEquals(new[]{t,other,friendly}),"Global Hold allowed driver to redirect other passengers or removed unrelated public teams");
        Check(All(p).ToHashSet().SetEquals(new[]{s,other,privateTeam,friendly,waiting}),"Passenger or private team denied in global policy");
        Check(policy(null,Squad.Live,_=>true).SequenceEqual(Squad.Live),"AI caller changed");
        uint revision=s.GroundOrderRevision, customer=t.GroundOrderRevision, handed=waiting.GroundOrderRevision, publicRevision=friendly.GroundOrderRevision;
        foreach(var squad in All(q))NavigationPolicy.Hold(squad);
        Check(s.GroundOrderRevision==revision&&waiting.GroundOrderRevision==handed&&t.GroundOrderRevision==customer+1&&friendly.GroundOrderRevision==publicRevision+1,"Hold touched protected team or skipped allowed team");
        foreach(var squad in All(q))squad.AutonomousObjectives=true;
        Check(!s.AutonomousObjectives&&!waiting.AutonomousObjectives&&t.AutonomousObjectives&&friendly.AutonomousObjectives&&!wrongSide.AutonomousObjectives&&!privateTeam.AutonomousObjectives,"Objective policy altered blocked team");
        s.Token=0;
        Check(All(q).Contains(s)&&!All(q).Contains(waiting),"Unclaimed AI rally or F9 rights mishandled");
        VcsTransport.grants.Remove(waiting);
        Check(All(q).Contains(waiting),"Expired grant still blocking public team");
        waiting.GroundPickupCarrier=null;
        Check(All(q).Contains(waiting),"Disembarked public team still blocked");
        var chase=Team(10,p);
        chase.SafeDropUntil=Time.time+1.6f;
        Check(VcsFollow.Acquired(p,null,chase,chase.Index)&&!VcsFollow.Active(chase),"Lost deferred follow on a protected spawn");
        Time.time+=2;
        chase.Members[chase.Index].Drive.Velocity=Vector3.forward*5.8f;
        VcsFollow.Acquired(p,null,chase,chase.Index,walking:true);
        VcsFollow.Tick();
        Check(VcsFollow.Active(chase)&&chase.HasDestination,"Failed to engage delayed follow");
        Check(VcsFollow.PaceForTest(chase)>5.8f&&VcsFollow.PaceForTest(chase)<=6.65f,"No paced sprint catch-up");
        var goal=chase.Destination;
        chase.LastProgressDistance=goal.ToLocalPosition().magnitude;
        chase.NoProgressSeconds=1.1f;
        Check(VcsFollow.Approach(chase,goal+Vector3.forward*4f)&&chase.Destination==goal,"Rebuilt a distant route unnecessarily");
        var shifted=goal+Vector3.forward*10f;
        Check(VcsFollow.Approach(chase,shifted)&&chase.Vehicle.Destination==shifted&&chase.NoProgressSeconds==1.1f&&
            Math.Abs(chase.LastProgressDistance-shifted.ToLocalPosition().magnitude)<.05f,"Moving leader reset obstruction timer");
        chase.LocalPath=new object();chase.LocalPathGoal=shifted;
        var detour=chase.LocalPath;
        Check(VcsFollow.Approach(chase,shifted+Vector3.forward*10f)&&chase.LocalPath==detour,"Cancelled a valid pending detour");
        NavigationPolicy.Hold(chase);VcsFollow.Tick();
        Check(!VcsFollow.Active(chase)&&VcsFollow.PaceForTest(chase)==0,"Explicit hold lost to sprint recovery");
        return "PASS "+checks+" checks for Follow Me, sprint recovery, native waypoints, pickup permissions and group policy";
    }
}
