// Native trigger and menu stand-ins for Check-Orders. Calls to the simulated
// station go through the production prefix, never through an installed mod.
class HarmonyPrefix:Attribute {}
class HarmonyPostfix:Attribute {}
class FieldWeapon:Live {}
static class SquadCommands
{
    internal const string Unavailable="Squad unavailable";
    internal static void Execute(Player p,uint id,byte action,uint target)
    {
        if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit.TryGetComponent<Squad>(out var s)||
            !SquadOwnership.CanCommand(s,p))return;
        s.HoldFire=action==15;
        VcsDeployment.RecordNativeFire(p,id,action);
    }
}
static class CombatIdleBudget {internal static void WakeNow(Squad s){}}
static class CombatSafety
{
    internal static void ReleaseTriggers(Squad s){}
    internal static void ReleaseTrigger(WeaponStation w)=>w.Released=true;
}
class WeaponStation:Live
{
    internal Unit OwnerUnit;
    internal WeaponStation[] Weapons=>new[]{this};
    internal bool Released;
}
partial class GroundVehicle {internal WeaponStation[] weaponStations;}
partial class Lease
{
    internal bool Weapons,Pulling,AutoGun;
    internal Lease Operated=>this;
    internal WeaponStation Rack;
}
static partial class GameManager
{
    internal static bool GetLocalAircraft(out Aircraft aircraft){aircraft=Local?.Aircraft;return aircraft;}
}
static class VcsFerry
{
    internal static Aircraft Pilot;
    internal static bool Steering(Aircraft a)=>a==Pilot;
}
internal static partial class VcsView
{
    internal class Eye {internal Aircraft Parked;internal float WheelsOffAt=-1;}
    internal static Eye state;
    static bool Active=>state!=null;
}
internal static partial class VcsCommand
{
    internal enum Sheet {Platoon,Actions}
    internal static Sheet page;
    internal static bool Open,ignoreHover,expanded,leftFocus;
    internal static int rosterCount,selected;
    static void Show(Sheet sheet){Open=true;page=sheet;}
    static void SelectGroup(int i)=>selected=i;
}
internal static partial class VcsDeployment
{
    struct Item {internal bool Air;internal int Flight;}
    class Plan {internal bool Set;}
    static readonly Plan directive=new();
    static readonly List<Item> cart=new();
    static bool Open,utility;
    internal static bool Requested;
    internal static void Reinforce()=>Requested=true;
    static void ReinforcementTick(){}
    static void MissionUpdate(byte[] b)=>throw new Exception("Unexpected reinforcement report");
    internal static bool Trigger(WeaponStation w)=>SectionTrigger(w);
    internal static void RecordNativeFire(Player p,uint id,byte action,string reply="Applied")=>NativeFireOverride(p,id,action,reply);
}
public static partial class OrderChecks
{
    static void AssertAircraftBounce()
    {
        GameManager.Local=local;
        var plane=local.Aircraft=new Aircraft{Landed=true};
        VcsView.state=new VcsView.Eye{Parked=plane};
        Check(!VcsView.LostAircraftContext,"Parked lease");
        plane.Landed=false;plane.linearVelocity=Vector3.up*-2.08f;
        Check(!VcsView.LostAircraftContext,"Lost a lease on suspension bounce");
        Time.time+=.27f;
        Check(!VcsView.LostAircraftContext,"Released while settling");
        plane.Landed=true;Check(!VcsView.LostAircraftContext,"Lost lease on touchdown");
        Time.time+=1;plane.Landed=false;plane.linearVelocity=Vector3.zero;
        Check(!VcsView.LostAircraftContext,"Reused an old suspension timer");
        Time.time+=.51f;Check(VcsView.LostAircraftContext,"Did not release after wheels off");
        plane.Landed=true;Check(!VcsView.LostAircraftContext,"Landing did not restore state");
        plane.Landed=false;plane.linearVelocity=Vector3.up*2;
        Check(VcsView.LostAircraftContext,"Kept control during takeoff");
        plane.linearVelocity=Vector3.forward*3;
        Check(VcsView.LostAircraftContext,"Kept control while flying away");
        VcsFerry.Pilot=plane;
        Check(!VcsView.LostAircraftContext,"Interrupted AI ferry");
        local.Aircraft=new Aircraft{Landed=true};
        Check(VcsView.LostAircraftContext,"Lost track of aircraft change");
        VcsFerry.Pilot=null;VcsView.state=null;local.Aircraft=null;
    }
    static void AssertWheelAndFire()
    {
        VcsDeployment.ResetTest();VcsVehicle.active.Clear();VcsVehicle.mine=null;
        VcsVehicle.Pending=false;VcsLink.Local=null;VcsOrders.Delay=false;
        GameManager.Local=local;SquadNet.Receiver=null;
        var caller=Team(local);
        VcsLink.Take(caller,0);
        Check(TacticalRules.WheelSize==8&&TacticalRules.Sector(0,0)<0,"Wheel dead zone");
        for(int i=0;i<TacticalRules.WheelSize;i++)
        {
            double a=2*Math.PI*i/TacticalRules.WheelSize;
            int sector=TacticalRules.Sector((float)Math.Sin(a),(float)-Math.Cos(a));
            Check(sector==i,"Wheel sector "+i);
            VcsCommand.Open=false;
            VcsCommand.FromWheel(caller,sector);
            if(i==3)Check(VcsTransport.Requested==caller,"No transport menu");
            else if(i==6)Check(VcsDeployment.Requested,"No reinforcements menu");
            else Check(VcsCommand.Open&&(VcsCommand.page==VcsCommand.Sheet.Platoon)==(i==1||i==7),"Wrong command page "+i);
        }
        VcsLink.Release();
        foreach(var p in new[]{local,second})
        {
            GameManager.Local=p;SquadNet.Receiver=p==second?peer:null;
            var alpha=Team(p);var bravo=Team(p);var vehicle=Make(p);
            var rack=new WeaponStation{OwnerUnit=vehicle};vehicle.weaponStations=new[]{rack};
            VcsVehicle.owners[vehicle]=p;
            bravo.HoldFire=true;
            Select(alpha.Vehicle,bravo.Vehicle,vehicle);
            bool Send(uint id,byte op,int expected)=>VcsDeployment.PlatoonCommand(p,id,op)&&VcsOrders.Last.Accepted==expected;
            Check(Send(0,D.PlatoonHoldFire,3)&&alpha.HoldFire&&bravo.HoldFire&&rack.Released&&!D.Trigger(rack),"Mixed platoon hold");
            var seat=new Lease{Ground=vehicle,Player=p,Weapons=true,Pulling=true,Rack=rack};
            VcsVehicle.active.Add(seat);
            Check(D.Trigger(rack),"Player trigger blocked");
            seat.AutoGun=true;Check(!D.Trigger(rack),"Auto trigger not blocked");
            VcsVehicle.active.Remove(seat);
            Check(Send(0,D.PlatoonWeaponsFree,3)&&!alpha.HoldFire&&bravo.HoldFire&&D.Trigger(rack),"Lost preexisting individual hold");
            Check(Send(alpha.Vehicle.persistentID.Id,D.PlatoonHoldFire,1)&&alpha.HoldFire,"Individual hold");
            var packet=(byte[])VcsOrders.Packet.Clone();
            packet[5]=7;
            var intruder=p==local?second:local;
            Check(VcsOrders.Apply(intruder,intruder==second?peer:null,packet).Accepted==0&&alpha.HoldFire,"Foreign order accepted");
            packet[11]^=1;
            Check(VcsOrders.Apply(p,SquadNet.Receiver,packet).Accepted==0&&alpha.HoldFire,"Stale network ID");
            Check(Send(0,D.PlatoonWeaponsFree,3)&&alpha.HoldFire,"Platoon release cleared individual hold");
            Check(Send(alpha.Vehicle.persistentID.Id,D.PlatoonWeaponsFree,1)&&!alpha.HoldFire,"Individual release");
            Select(alpha.Vehicle);
            Check(Send(0,D.PlatoonHoldFire,1),"Standing hold");
            // Transfer command, wait longer than a full fire-order cleanup and
            // release on the new lease. Neither lease may rearm the squad.
            alpha.Player=intruder;
            VcsLink.Take(alpha,1);
            D.TickTest(1f);
            VcsLink.Release();
            D.TickTest(1f);
            Check(alpha.HoldFire,"Lease transfer or cleanup cleared stance");
            alpha.Player=p;
            // A denied same-state command must not become an individual
            // stance just because the next lookup would now be authorized.
            D.RecordNativeFire(p,alpha.Vehicle.persistentID.Id,15,SquadCommands.Unavailable);
            alpha.Token=78; // stale observer pose, live server owner has released
            Check(Send(0,D.PlatoonWeaponsFree,1)&&!alpha.HoldFire,"Platoon release after handoff");
            alpha.Token=0;
            Select(alpha.Vehicle,bravo.Vehicle);
            Check(Send(0,D.PlatoonHoldFire,2)&&alpha.HoldFire&&bravo.HoldFire,"Group stance before pose handoff");
            alpha.Token=99;
            Check(Send(0,D.PlatoonWeaponsFree,2)&&VcsOrders.Packet[6]==2&&!alpha.HoldFire&&bravo.HoldFire,
                "Handoff receipt silently lost one platoon member or cleared a personal hold");
            alpha.Token=0;
            Select(alpha.Vehicle);
            Check(Send(0,D.PlatoonHoldFire,1),"Second hold");
            SquadCommands.Execute(p,alpha.Vehicle.persistentID.Id,15,0);
            Check(Send(0,D.PlatoonWeaponsFree,1)&&alpha.HoldFire,"F7 individual hold not preserved");
            SquadCommands.Execute(p,alpha.Vehicle.persistentID.Id,16,0);
            alpha.Mode=SquadMode.Carried;alpha.CarrierId=vehicle.persistentID.Id;
            Check(Send(0,D.PlatoonHoldFire,1)&&alpha.HoldFire&&!D.Trigger(rack),"Mounted hold for own passenger and carrier");
            alpha.Mode=SquadMode.Ground;alpha.CarrierId=0;D.TickTest(1f);
            Check(alpha.HoldFire&&D.Trigger(rack),"Dismount changed stance or retained control of carrier");
            Check(Send(0,D.PlatoonWeaponsFree,1)&&!alpha.HoldFire,"Unload release");
            alpha.Mode=SquadMode.Carried;alpha.CarrierId=vehicle.persistentID.Id;
            VcsVehicle.owners[vehicle]=intruder;
            Check(Send(0,D.PlatoonHoldFire,1)&&alpha.HoldFire&&D.Trigger(rack),"Order leaked into foreign transport");
            VcsDeployment.ResetTest();
            Check(alpha.HoldFire,"Unlink reset the squad");
        }
    }
}
