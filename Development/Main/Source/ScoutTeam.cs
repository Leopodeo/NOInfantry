using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Receipt=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    // One folding rail belongs to one squad. The native launcher animates and
    // consumes its own round, and the stock drone remains responsible for all
    // flight, visibility, spotting, defence, fuel, collision and replication.
    [HarmonyPatch]
    internal static partial class VcsScout
    {
        internal const byte Action=154, Report=155;
        internal enum Order:byte { Prepare, Abort, Watch, Left, Right, Ahead, Faster, Slower, Higher, Lower, Home, Circle }
        sealed class Rail
        {
            internal DroneAssignment Setup;
            internal Receipt Last;
            internal uint Token,Flight,Sent,Reported;
            internal float NextReport,NextTurn,Until;
            internal int Turn;
            internal byte Status,ReportedStatus;
        }
        static readonly Dictionary<Squad,Rail> teams=new();
        static readonly List<Squad> remove=new();
        static readonly Dictionary<DroneAssignment,Squad> manual=new();
        static readonly AccessTools.FieldRef<GroundDroneLauncher,DroneAssignment> job=
            AccessTools.FieldRefAccess<GroundDroneLauncher,DroneAssignment>("job");
        static readonly AccessTools.FieldRef<GroundDroneLauncher,float> start=
            AccessTools.FieldRefAccess<GroundDroneLauncher,float>("start");
        static readonly AccessTools.FieldRef<GroundDroneLauncher,int> slot=
            AccessTools.FieldRefAccess<GroundDroneLauncher,int>("preparing");
        static readonly System.Action<GroundDroneLauncher> sync=AccessTools.MethodDelegate<System.Action<GroundDroneLauncher>>(
            AccessTools.Method(typeof(GroundDroneLauncher),"Sync"));
        static readonly System.Action<GroundDroneLauncher,bool> end=AccessTools.MethodDelegate<System.Action<GroundDroneLauncher,bool>>(
            AccessTools.Method(typeof(GroundDroneLauncher),"End"));
        static float nextPulse;
        static uint mirror,remote;
        static Rail GetRail(Squad s)
        {
            if(!teams.TryGetValue(s,out var state))teams.Add(s,state=new Rail());
            return state;
        }
        internal static bool Team(Squad s)=>s&&s.Vehicle&&!s.Vehicle.disabled&&s.DroneTeam&&s.DroneTeam.Team;
        static bool Ready(Squad s)=>Team(s)&&s.Initialized&&s.Mode==SquadMode.Ground&&s.AliveCount>0;
        internal static DroneFlight Flight(Squad s)
        {
            if(!Ready(s))return null;
            uint id=s.Server?teams.TryGetValue(s,out var rail)?rail.Flight:0:
                mirror!=0&&mirror==VcsLink.Assignment(s)?remote:0;
            return id!=0&&ReconDrones.TryGet(id,s.Vehicle.NetworkHQ,out var flight)&&flight.ReconOnly&&flight.Health>0?flight:null;
        }

        // Do not race a human team with new AI reservations. If AI had already
        // begun assembling a rail, the original job may finish and is linkable.
        [HarmonyPrefix,HarmonyPatch(typeof(GroundDroneLauncher),"Consider")]
        static bool Consider(GroundDroneLauncher __instance)=>!__instance.Team||!VcsLink.AnyLease||
            !__instance.TryGetComponent<Squad>(out var s)||VcsLink.Assignment(s)==0;

        [HarmonyPrefix,HarmonyPatch(typeof(DroneDispatch),"StillNeeded")]
        static bool Need(DroneAssignment __0,ref bool __result)
        {
            if(__0==null||!manual.TryGetValue(__0,out var s))return true;
            // Last check on the native launch frame. A release, casualty
            // or pickup can arrive between two normal VCS setup checks.
            __result=__0.Active&&Ready(s)&&teams.TryGetValue(s,out var rail)&&rail.Setup==__0&&
                CanAssemble(s,rail)&&VcsLink.Controller(s)&&Time.time-__0.Started<35&&
                ReconDrones.ValidPoint(__0.Point)&&ReconDrones.HasCapacity(__0.HQ,1);
            return false;
        }
        [HarmonyPrefix,HarmonyPatch(typeof(GroundDroneLauncher),"End")]
        static void Done(GroundDroneLauncher __instance,bool __0)
        {
            if(!__instance.Team||!__instance.TryGetComponent<Squad>(out var s))return;
            var assignment=job(__instance);
            if(assignment==null)return;
            bool issue=manual.Remove(assignment);
            if(!issue&&!__0)return;
            var rail=GetRail(s);
            rail.Setup=null;rail.Status=0;rail.NextReport=0;
            if(__0&&assignment.Flight!=null&&assignment.Flight.ReconOnly)
            {
                var d=assignment.Flight;
                rail.Flight=d.Id;
                if(issue)
                {
                    assignment.Release();
                    d.LaunchPilot=VcsLink.Controller(s);
                    d.CruiseHeight=DroneFlightProfile.DefaultHeight;
                    d.CruiseSpeed=DroneFlightProfile.DefaultCruise;
                    d.NextTerrain=0;
                }
            }
            else if(issue)rail.Status=1;
        }
        [HarmonyPrefix,HarmonyPatch(typeof(GroundDroneLauncher),"OnDisable")]
        static void Disabled(GroundDroneLauncher __instance)
        {
            if(!__instance.Team||!__instance.TryGetComponent<Squad>(out var s)||!teams.TryGetValue(s,out var rail))return;
            if(rail.Setup!=null){manual.Remove(rail.Setup);rail.Setup=null;}
            rail.Turn=0;rail.Status=0;
        }

        static bool CrewReady(Squad s)
        {
            if(s.AliveCount!=6||s.Members==null||s.Members.Length!=6)return false;
            foreach(var m in s.Members)
                if(m==null||!m.Part||FieldOperators.Detached(m)||m.CombatProne||VcsMedical.Down(m)||
                    VcsMedical.Dragging(m)||VcsMedical.Treating(m))return false;
            return true;
        }
        // A rearmed rail can hold a spare while its first aircraft is still
        // linked. Expire the original launch ID once the server removes that
        // aircraft, including while the team is parked or travelling in cargo.
        static void ExpireLink(Squad s,Rail rail)
        {
            if(rail.Flight==0||!s.Server||!s.Vehicle.NetworkHQ)return;
            if(ReconDrones.TryGet(rail.Flight,s.Vehicle.NetworkHQ,out var flight)&&flight.ReconOnly&&flight.Health>0)return;
            rail.Flight=0;rail.Turn=0;rail.Status=0;rail.NextReport=0;
        }
        static string PrepareRail(Squad s,Rail rail,FactionHQ side,float axis,out bool ok)
        {
            var rack=s.DroneTeam;
            ok=false;
            if(rack.Gone(0)||rail.Flight!=0)return "This team's drone has already launched";
            if(rack.SettingUp)return "Rail already in progress";
            if(!ReconDrones.HasCapacity(side,1))return "Faction drone capacity reached";
            if(s.HoldFire)return "Hold fire inhibits launch. Release it on the wheel";
            if(s.AliveCount!=6)return "All six rail crew are required for launch";
            if(!VcsFollow.TaskAvailable(s)||s.ShelterApproachFeet!=null||s.Combat.CoverFeet!=null||
                s.Combat.CoverOffset.sqrMagnitude>.01f||s.Vehicle.IsSlung()||s.Vehicle.transform.up.y<.92f)
                return "Move the team to open, level ground";
            if(!CrewReady(s))return "Wait for the rail crew to regroup or recover";
            foreach(var m in s.Members)
                if((m.Part.transform.position-s.transform.position).sqrMagnitude>100)
                    return "Gather all six crew within 10 m of the rail";
            var origin=s.Vehicle.GlobalPosition();
            var point=origin+Quaternion.Euler(0,axis,0)*Vector3.forward*1350f;
            if(!ReconDrones.ValidPoint(point))point=origin;
            if(!VcsFollow.HoldForTask(s))return "Finish the current task before deploying the rail";
            VcsLink.CancelFollowOnMove(s);
            // Give the native driver a moment to settle without reserving or
            // expending the drone if it cannot prepare here.
            rail.Status=2;rail.Until=Time.time+5;rail.Turn=0;
            rail.Setup=new DroneAssignment{HQ=side,Origin=origin,Point=point,Scout=true};
            ok=true;return "Crew stopping   /   Assembling the launch rail";
        }
        // A possessed operator normally bypasses native station movement.
        // During assembly use the same feet targets as the five other crew.
        // The motor still tests obstacles and peer separation. No teleport.
        internal static void RailStation(Squad s,int i,ref VcsInput input)
        {
            if(!teams.TryGetValue(s,out var rail)||rail.Setup==null||
                rail.Token!=VcsLink.Assignment(s)||!s.DroneTeam.SettingUp)return;
            if(input.X*input.X+input.Y*input.Y>.04f||input.Fire)
            {Abort(s.DroneTeam,rail);return;}
            var to=s.DroneTeam.WorkStation(i)-s.Members[i].Part.transform.position;to.y=0;
            var axes=Quaternion.Euler(0,-input.Yaw,0)*Vector3.ClampMagnitude(to*1.35f,.83f);
            input.X=axes.x;input.Y=axes.z;
            input.Crouch=input.Prone=input.Sprint=input.Aim=input.Fire=input.Reload=false;
        }
        static bool CanAssemble(Squad s,Rail rail)=>Ready(s)&&rail.Setup.HQ&&rail.Setup.HQ==s.Vehicle.NetworkHQ&&
            CrewReady(s)&&!s.HoldFire&&VcsLink.Assignment(s)==rail.Token&&VcsFollow.TaskAvailable(s)&&!s.Vehicle.IsSlung();
        static void Assemble(Squad s,Rail rail)
        {
            var rack=s.DroneTeam;
            var a=rail.Setup;
            if(!CanAssemble(s,rail))
            {Abort(rack,rail);rail.Status=1;return;}
            if(rail.Status!=2)return;
            if(rack.SettingUp||rack.Gone(0)||Time.time>rail.Until)
            {rail.Setup=null;rail.Status=1;return;}
            if(s.HasDestination||s.WalkingSpeed>.1f||s.Vehicle.rb&&s.Vehicle.rb.linearVelocity.sqrMagnitude>.36f)return;
            a.LastFix=a.Started=Time.time;
            DroneDispatch.Active.Add(a);manual.Add(a,s);
            job(rack)=a;slot(rack)=0;start(rack)=Time.time;
            rail.Status=0;
            MemberNavigation.Wake(s);sync(rack);
        }
        static void Abort(GroundDroneLauncher rack,Rail rail)
        {
            var a=rail.Setup;
            if(a==null)return;
            manual.Remove(a);
            if(rack&&job(rack)==a&&rack.SettingUp)end(rack,false);
            else a.Release();
            rail.Setup=null;rail.Status=0;rail.NextReport=0;
        }
        // Course-hold is a short renewable lease. A lost key-up, ownership
        // change or disconnect leaves the aircraft on a valid native patrol.
        static bool Course(DroneFlight d,int turn)
        {
            var direction=Quaternion.Euler(0,d.Heading+turn*62f,0)*Vector3.forward;
            var point=d.Position+direction*1550;
            // Keep an aim point outside the orbit radius when approaching the
            // boundary. An invalid command must preserve the previous route.
            if(!ReconDrones.ValidPoint(point))point=d.Position+direction*320;
            if(!ReconDrones.ValidPoint(point))return false;
            d.Automatic?.Release();d.Swarm=null;
            d.Waypoint=null;d.Loiter=false;d.Patrol=point;
            return true;
        }
        static string Command(Player p,Squad s,Rail rail,Order op,float x,float z,out bool ok)
        {
            ok=false;
            if(op==Order.Prepare)
            {
                if(rail.Setup!=null)return "Rail in progress";
                return PrepareRail(s,rail,p.HQ,x,out ok);
            }
            if(op==Order.Abort)
            {
                if(rail.Setup!=null)Abort(s.DroneTeam,rail);
                else if(s.DroneTeam.SettingUp&&job(s.DroneTeam) is {Scout:true,Flight:null})
                {
                    // The player can take over while the native crew is
                    // already assembling. X still secures that same rail.
                    end(s.DroneTeam,false);rail.Status=0;rail.NextReport=0;
                }
                else return "No assembly in progress";
                ok=true;return "Launch cancelled   /   Drone secured";
            }
            var d=Flight(s);
            if(d==null)return "Recon link unavailable";
            if(op==Order.Watch||op==Order.Home||op==Order.Circle)
            {
                var point=op==Order.Home?s.Vehicle.GlobalPosition():op==Order.Circle?d.Position:new GlobalPosition(x,0,z);
                if(!ReconDrones.ValidPoint(point))return "Patrol point is outside the theatre";
                rail.Turn=0;
                ReconDrones.Order(d.HQ,new[]{d.Id},point);
                ok=true;return op==Order.Home?"Returning to orbit over your team":op==Order.Circle?"Orbit current position":"Patrol point assigned";
            }
            if(op==Order.Left||op==Order.Right||op==Order.Ahead)
            {
                rail.Turn=op==Order.Ahead?0:op==Order.Left?-1:1;
                if(!Course(d,rail.Turn))
                {rail.Turn=0;return "Map boundary   /   Turn back into the theatre";}
                rail.Until=Time.time+.86f;ok=true;
                return "Course set";
            }
            bool speed=op==Order.Faster||op==Order.Slower;
            int delta=op==Order.Faster||op==Order.Higher?1:-1;
            ushort value=speed?DroneFlightProfile.StepSpeed(d.CruiseSpeed,delta):DroneFlightProfile.StepHeight(d.CruiseHeight,delta);
            DroneFlightProfile.Set(d.HQ,d.Id,(byte)(speed?1:0),value);
            ok=speed?d.CruiseSpeed==value:d.CruiseHeight==value;
            return !ok?"Drone no longer available":speed?"Cruise   /   "+value+" m/s":"Terrain clearance   /   "+value+" m";
        }
        internal static Receipt Apply(Player p,INetworkPlayer peer,byte[] b,Receipt r)
        {
            r.Requested=1;r.Text="Recon team unavailable";
            if(!p||!p.HQ||b==null||b.Length!=30||b[4]!=Action||r.Id==0||r.Id!=BitConverter.ToUInt32(b,0)||b[17]>(byte)Order.Circle||
                !new PersistentID{Id=BitConverter.ToUInt32(b,9)}.TryGetUnit(out var unit)||!unit||unit.NetId!=BitConverter.ToUInt32(b,13)||
                !unit.TryGetComponent<Squad>(out var s)||!Ready(s)||!VcsLink.Controls(p,s)||
                VcsLink.Assignment(s)!=BitConverter.ToUInt32(b,5)||!VcsRules.Eligible(s,VcsLink.ControlledMember(s))||
                peer!=null&&(SquadNet.ResolvePlayer(peer)!=p||!SquadNet.VisibleTo(peer,unit)))return r;
            var member=s.Members[VcsLink.ControlledMember(s)];
            if(FieldOperators.Detached(member)||VcsMedical.Dragging(member)||VcsMedical.Treating(member))return r;
            var rail=GetRail(s);
            var token=VcsLink.Assignment(s);
            if(rail.Token==token&&rail.Last.Id!=0)
            {
                if(r.Id==rail.Last.Id)return rail.Last;
                if(unchecked((int)(r.Id-rail.Last.Id))<=0)return r;
            }
            ExpireLink(s,rail);
            float x=BitConverter.ToSingle(b,22),z=BitConverter.ToSingle(b,26);
            if(!(Mathf.Abs(x)<=360000&&Mathf.Abs(z)<=360000)||BitConverter.ToUInt32(b,18)!=rail.Flight)return r;
            if(rail.Token!=token)
            {
                // A new operator must never inherit an unfinished launch or
                // keep the previous operator's turn command alive.
                if(rail.Setup!=null)Abort(s.DroneTeam,rail);
                rail.Turn=0;
                rail.Token=token;
            }
            r.Text=Command(p,s,rail,(Order)b[17],x,z,out bool ok);
            r.Accepted=ok?1:0;rail.Last=r;
            return r;
        }

        static void NotifyPeer(INetworkPlayer peer,Player p,Squad s)
        {
            if(peer==null||!Team(s)||!teams.TryGetValue(s,out var rail)||!SquadNet.VisibleTo(peer,s.Vehicle))return;
            uint token=VcsLink.Assignment(s);
            if(rail.Sent==token&&rail.Reported==rail.Flight&&rail.ReportedStatus==rail.Status&&Time.unscaledTime<rail.NextReport)return;
            rail.Sent=token;rail.Reported=rail.Flight;rail.ReportedStatus=rail.Status;rail.NextReport=Time.unscaledTime+3;
            using var ms=new MemoryStream(17);using var w=new BinaryWriter(ms);
            w.Write(token);w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);w.Write(rail.Flight);w.Write(rail.Status);
            SquadNet.SendAuthenticated(peer,Report,ms.ToArray());
        }
        internal static void Receive(byte[] b)
        {
            var s=VcsLink.Local;
            if(!Team(s)||b==null||b.Length!=17||b[16]>2||BitConverter.ToUInt32(b,0)!=VcsLink.Assignment(s)||
                BitConverter.ToUInt32(b,4)!=s.Vehicle.persistentID.Id||BitConverter.ToUInt32(b,8)!=s.Vehicle.NetId)return;
            mirror=VcsLink.Assignment(s);remote=BitConverter.ToUInt32(b,12);
            remoteStatus=b[16];
        }
        static byte remoteStatus;
        static byte Status(Squad s)=>s.Server?teams.TryGetValue(s,out var rail)?rail.Status:(byte)0:mirror==VcsLink.Assignment(s)?remoteStatus:(byte)0;
        internal static void Tick()
        {
            CheckReceiver();Drain();VcsFpv.Tick();
            if(Open||chartCaptured||chartLinked)UpdateChart();
            if(teams.Count==0||Time.unscaledTime<nextPulse||!NetworkManagerNuclearOption.i.Server.Active)return;
            nextPulse=Time.unscaledTime+.14f;
            foreach(var pair in teams)
            {
                var s=pair.Key;var rail=pair.Value;
                if(!Team(s))
                {if(rail.Setup!=null)Abort(null,rail);remove.Add(s);continue;}
                ExpireLink(s,rail);
                if(rail.Setup!=null)Assemble(s,rail);
                if(rail.Turn==0)continue;
                var d=Flight(s);
                if(d==null||rail.Token!=VcsLink.Assignment(s)){rail.Turn=0;continue;}
                if(Time.time>rail.Until){rail.Turn=0;Course(d,0);continue;}
                if(Time.time>=rail.NextTurn)
                {
                    if(!Course(d,rail.Turn))rail.Turn=0;
                    rail.NextTurn=Time.time+.19f;
                }
            }
            foreach(var s in remove)teams.Remove(s);
            remove.Clear();
            if(VcsLink.AnyLease)VcsLink.ForControllers(NotifyPeer);
        }
        internal static void Clear()
        {
            foreach(var a in manual.Keys)a.Release();
            VcsFpv.Clear();manual.Clear();teams.Clear();remove.Clear();mirror=remote=closingStick=0;remoteStatus=0;nextPulse=0;ResetUplink();
            Close(false);
        }
    }
}
