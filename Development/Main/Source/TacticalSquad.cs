using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Commands change native orders and targets, never the clicked actor's
    // transform. A new map order always supersedes the posture it replaces.
    [HarmonyPatch]
    internal static partial class VcsSquadTactics
    {
        internal enum Form:byte { Auto,File,Spread,Assault,Defend,Cover }
        internal sealed class Team
        {
            internal Squad Squad;
            internal FactionHQ Side;
            internal Unit Vehicle;
            internal uint Revision;
            internal float NextProbe,NextSearch,EndFocus,NextVoice,Expires,NextSync,LastControlled,NextPosture;
            internal int Gunner,Alive=-1,Injured;
            internal ushort Low,Returning;
            internal bool Suppress,Disperse,Area,FollowingWhenPaused;
            internal float NextArea;
            internal GlobalPosition Sector;
            internal Form Posture,Formation;
            internal Unit Target,LastCall;
            internal GlobalPosition[] Posts;
            internal byte[] Poses;
            internal bool WaitingForWalkers;
            internal GlobalPosition Goal;
            internal string Radio;
            internal byte RadioSequence;
            internal byte[] RadioBytes;
            internal float HideVoice;
            internal byte Evac;
            internal uint AircraftId;
            internal bool Active=>Target&&Time.time<EndFocus;
            internal bool Suppressing=>Suppress&&Time.time<EndFocus;
        }
        static readonly Dictionary<Squad,Team> teams=new();
        static readonly List<Squad> remove=new();
        static readonly Dictionary<Unit,Team> targets=new();
        static readonly Action<Turret> search=Delegate.CreateDelegate(typeof(Action<Turret>),
            AccessTools.Method(typeof(Turret),"DatalinkTargetSearch")) as Action<Turret>;
        static float next;
        internal static Team Find(Squad s)=>s&&teams.TryGetValue(s,out var t)?t:null;
        internal static ushort Low(Squad s)
        {
            int mask=Find(s)?.Low??0;
            if(mask!=0&&s.Members!=null)
                for(int i=0;i<s.Members.Length;i++)
                    if((mask&(1<<i))!=0&&(VcsLink.Active(s,i)||VcsMotor.Driver(s.Members[i])!=null))mask&=~(1<<i);
            return (ushort)mask;
        }
        static Team Track(Squad s)
        {
            if(teams.TryGetValue(s,out var t))return t;
            t=new Team{Squad=s,Vehicle=s.Vehicle,Side=s.Vehicle.NetworkHQ,Revision=s.GroundOrderRevision,LastControlled=Time.time};
            teams.Add(s,t);
            return t;
        }
        static bool Ground(Squad s)=>s&&s.Vehicle&&!s.Vehicle.disabled&&s.Initialized&&s.Mode==SquadMode.Ground&&
            !s.GroundPickupCarrier&&!s.F7PickupAircraft&&s.Passage==null&&s.ShelterSlots==null&&
            !UrbanShelter.IsApproaching(s)&&!Motorbikes.Riding(s);
        static void SetFocus(Team t,Unit target,bool suppress)
        {
            var s=t.Squad;t.Target=target;t.Suppress=suppress;t.Area=!target&&suppress;
            // G keeps its prior waypoint revision so that the second tap
            // can restore it. A change of follow state is still a new move.
            t.FollowingWhenPaused=suppress&&VcsFollow.Active(s);
            t.NextSync=t.NextArea=0;
            t.EndFocus=Time.time+(suppress?TacticalRules.SuppressSeconds:22f);t.NextSearch=0;
            targets[s.Vehicle]=t;
            CombatIdleBudget.WakeNow(s);
            if(target)t.Side.RpcUpdateTrackingInfo(target.persistentID);
        }
        static void EndFocus(Team t)
        {
            if(!ReferenceEquals(t.Vehicle,null))targets.Remove(t.Vehicle);
            t.Target=null;t.Area=t.Suppress=false;t.EndFocus=t.NextSync=0;
        }
        static void StandDown(Team t)
        {
            var s=t.Squad;
            t.Posture=t.Formation=Form.Auto;t.Posts=null;t.Poses=null;t.WaitingForWalkers=false;
            t.Disperse=false;t.Returning=0;
            EndFocus(t);
            if(t.Low!=0&&s&&s.Members!=null)
            {t.Low=0;CombatProne.Apply(s,s.Combat.ProneMask);}
            if(s)t.Revision=s.GroundOrderRevision;
        }
        internal static string Order(Player p,Squad s,Member caller,TacticalTask kind,Unit target,GlobalPosition mark,out bool ok)
        {
            ok=false;
            if(!Ground(s))return "Complete the current movement first";
            var t=Track(s);
            if(t.Revision!=s.GroundOrderRevision)StandDown(t);
            if(kind==TacticalTask.Designate)
            {
                if(!target)return "Aim at a reported enemy";
                SetFocus(t,target,false);
                ok=true;return s.HoldFire?"Target shared   /   Holding fire":"Priority target shared";
            }
            if(kind==TacticalTask.Spread)
            {
                t.Disperse=!t.Disperse;t.NextProbe=0;
                if(!s.HasDestination&&t.Posture!=Form.Cover)
                    t.Posts=Slots(s,t.Disperse?1.85f:1f);
                MemberNavigation.Wake(s);IdleMaintenance.Wake(s);
                ok=true;return t.Disperse?"Increase spacing":"Adaptive formation";
            }
            if(s.ChargeOrder!=null||EngineeringWork.Backing(s)||SFRescue.Owns(s)||MortarOrders.HasMission(s))
                return "Finish the current task before changing orders";
            if(kind==TacticalTask.Suppress)
            {
                if(s.HoldFire)return "Select weapons free before suppressing";
                if(!target)
                {
                    if(!SectorPoint(caller,mark,out var sector))return "Aim at visible ground within 850 m";
                    t.Sector=sector;
                }
                SetFocus(t,target,true);IdleMaintenance.Wake(s);ok=true;
                return target?"Suppressing marked contact":"Watching marked ground   /   Engage contacts";
            }
            if(kind==TacticalTask.Cover)
            {
                bool Threat(Unit u)=>u is GroundVehicle&&u&&NativeContacts.KnownEnemy(t.Side,u);
                var danger=Threat(target)?target:t.Active&&Threat(t.Target)?t.Target:s.Combat.Attacker;
                var plan=Threat(danger)?SoldierCover.Assign(s,danger):default;
                NavigationPolicy.Hold(s);StandDown(t);
                t.Posture=t.Formation=Form.Cover;t.Posts=plan.Feet;t.Poses=plan.Poses;
                t.NextPosture=t.NextProbe=t.NextSync=0;
                IdleMaintenance.Wake(s);MemberNavigation.Wake(s);SquadNet.Dirty=true;
                ok=true;return plan.Feet!=null?"Taking cover":"No protected positions   /   Get low";
            }
            if(kind!=TacticalTask.Assault&&kind!=TacticalTask.Defend)return "Order unavailable";
            bool defend=kind==TacticalTask.Defend;
            var here=caller.Part.transform.position;
            var point=mark.ToLocalPosition();
            if(!((point-here).sqrMagnitude<851*851))return "Choose ground within 850 m";
            if(target)
            {
                if(target is Aircraft)return "Choose a ground target";
                point-=ParaFlight.Horizontal(point-here).normalized*7f;
            }
            if(ParaFlight.Horizontal(point-s.transform.position).sqrMagnitude<2f*2f)
                NavigationPolicy.Hold(s);
            else
            {
                var route=MapRoutes.Encode(new[]{s.Vehicle.persistentID.Id},point.ToGlobalPosition(),false);
                string reason=MapRoutes.Apply(p,route,out int accepted);
                if(accepted!=1)return reason;
            }
            StandDown(t);t.Goal=point.ToGlobalPosition();t.NextProbe=t.NextPosture=0;
            t.Posture=t.Formation=defend?Form.Defend:Form.Assault;
            if(target)SetFocus(t,target,false);
            ok=true;
            return defend?"Defend marked ground":"Assault marked position";
        }

        // Preserve the game's own opportunity test, station selection, line of
        // sight, safety, ammunition, trajectory and rate of fire.
        [HarmonyPostfix,HarmonyPatch(typeof(CombatAI),"AnalyzeTarget")]
        static void Prioritize(WeaponStation __0,Unit __1,TrackingInfo __2,ref OpportunityThreat __result)
        {
            if(__result.opportunity<=0||__1==null||__2==null)return;
            if(targets.TryGetValue(__1,out var t)&&t.Active&&t.Squad&&!t.Squad.HoldFire&&
               t.Squad.GroundOrderRevision==t.Revision&&__2.TryGetUnit(out var unit)&&unit==t.Target&&
               unit.NetworkHQ!=t.Side&&!unit.disabled)
            {
                __result=new OpportunityThreat(__result.opportunity*(t.Suppress?28f:9f),__result.threat);
                return;
            }
            if(__1 is Aircraft a)VcsRecon.Prioritize(a,__0,__2,ref __result);
        }

        // Resolve every member through the stock targeting loop. Stagger probes
        // so an order does not cause all squads to rescan all contacts at once.
        static void Focus(Team t)
        {
            if(t.EndFocus==0)return;
            var s=t.Squad;
            if(Time.time>=t.EndFocus||t.Suppress&&(s.HoldFire||t.FollowingWhenPaused!=VcsFollow.Active(s)))
            {EndFocus(t);return;}
            if(t.Area)
            {
                if(Time.time>=t.NextArea)ScanSector(t);
                if(!t.Target)return;
            }
            if(!NativeContacts.KnownEnemy(t.Side,t.Target))
            {
                if(t.Area){t.Target=null;t.NextArea=t.NextSync=0;}else EndFocus(t);
                return;
            }
            if(s.HoldFire||Time.time<t.NextSearch)return;
            t.NextSearch=Time.time+(t.Suppress?.16f:.34f);
            for(int j=0;j<s.Members.Length;j++)
            {
                int i=t.Gunner++%s.Members.Length;
                var m=s.Members[i];
                if(!AvailableGunner(s,m,i)||m.Turret.GetTarget()==t.Target)continue;
                var eye=m.Part.transform.position+Vector3.up*(m.CombatProne?.37f:1.45f);
                var aim=RocketFireControl.TargetPoint(t.Target);
                if(!VcsGrenades.Blocked(eye,aim)&&ShotPath.Segment(eye,aim,s.Vehicle,t.Target))search(m.Turret);
                break;
            }
        }

        static GlobalPosition[] Slots(Squad s,float scale)
        {
            var posts=new GlobalPosition[s.Members.Length];
            for(int i=0;i<posts.Length;i++)
            {
                var m=s.Members[i];var from=m.Part.transform.position;
                var goal=s.transform.TransformPoint(Catalog.Formation(i,posts.Length)*scale);
                posts[i]=from.ToGlobalPosition();
                if(VcsMedical.Down(m)||FieldOperators.Detached(m)||VcsLink.Active(s,i)||m.Model.Dead||
                   (goal-from).sqrMagnitude>22*22)continue;
                if(WalkSurface.GroundNear(goal,s.Vehicle,null,.04f,1.8f,1.8f,out var floor)&&
                   WalkSurface.Free(floor,s.Vehicle,null)&&WalkSurface.ConnectedGround(from,floor,s.Vehicle,null,.04f))
                    posts[i]=floor.ToGlobalPosition();
            }
            return posts;
        }

        // The native walker reads the existing cover positions first. An
        // explicit defensive line is just another set of candidate feet for
        // that walker. Never displace a shelter approach or an AI cover order.
        static GlobalPosition[] UsePosts(GlobalPosition[] original,Squad s)
        {
            if(original!=null||!s.Server||s.HasDestination||!teams.TryGetValue(s,out var t)||
               t.Revision!=s.GroundOrderRevision||t.Posts==null||t.Posts.Length!=s.Members.Length)return original;
            // Let the crew reach the rail, then resume their assigned positions.
            if(s.DroneTeam&&s.DroneTeam.SettingUp)return original;
            // The core clears CatchingUp when any cover feet are supplied.
            // A released player or revived casualty needs the native recovery
            // walk first. Retire the placeholder captured when they were away
            // so they cannot double back to stale player/drag positions.
            bool regroup=false;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                if(m.Model.Dead||!m.Part||m.Part.hitPoints<=0||FieldOperators.Detached(m))continue;
                int bit=1<<i;
                if(VcsMotor.Driver(m)!=null||VcsMedical.Down(m))
                {t.Returning|=(ushort)bit;continue;}
                var walk=s.MemberMotion?[i];
                if(walk==null)continue;
                if(walk.CatchingUp)
                {t.Returning|=(ushort)bit;regroup=true;continue;}
                if((t.Returning&bit)==0)continue;
                if(t.Poses==null||t.Poses[i]==0)t.Posts[i]=walk.GlobalWorld;
                t.Returning&=(ushort)~bit;
            }
            t.WaitingForWalkers=regroup;
            return regroup?original:t.Posts;
        }
        [HarmonyTranspiler,HarmonyPatch(typeof(MemberNavigation),"Tick")]
        static IEnumerable<CodeInstruction> Walk(IEnumerable<CodeInstruction> instructions)
        {
            var feet=AccessTools.PropertyGetter(typeof(InfantryCombat),"CoverFeet");
            foreach(var op in instructions)
            {
                yield return op;
                if(op.Calls(feet))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(VcsSquadTactics),nameof(UsePosts)));
                }
            }
        }
        [HarmonyPostfix,HarmonyPatch(typeof(MemberNavigation),"FormationTarget")]
        static void Shape(Squad __0,int __1,float __2,ref Vector3 __result)
        {
            if(!__0.Server||!__0.HasDestination||__2<.8f||!teams.TryGetValue(__0,out var t)||
               __0.GroundOrderRevision!=t.Revision||t.Formation==Form.Auto||__0.Combat.CoverFeet!=null)return;
            var origin=__0.transform;
            var offset=origin.InverseTransformPoint(__result);
            if(t.Formation==Form.File)
            {
                // Spread longitudinally through a narrow opening. Preserve
                // local route compression and the walker's collision checks.
                offset.x=(__1%2==0?-.26f:.26f)*__2;offset.z=-__1*1.35f*__2;
            }
            else if(t.Formation==Form.Spread)offset*=1.75f;
            else if(t.Formation==Form.Assault)
            {
                int line=(__1+1)/2;
                offset.x=(__1%2==1?-1:1)*line*1.45f*__2;
                offset.z=-line*1.10f*__2;
            }
            else return;
            __result=origin.TransformPoint(offset);
        }
        static void Formation(Team t)
        {
            var s=t.Squad;
            if(Time.time>=t.NextProbe)
            {
                t.NextProbe=Time.time+.75f;
                bool file=false;
                if(s.HasDestination)
                {
                    var eye=s.transform.position+Vector3.up;
                    var right=s.transform.right;
                    file=!ShotPath.Segment(eye,eye+right*3.1f,s.Vehicle,null)||
                        !ShotPath.Segment(eye,eye-right*3.1f,s.Vehicle,null)||
                        !WalkSurface.GroundNear(eye+right*2.7f,s.Vehicle,null,.04f,2.1f,1f,out _)||
                        !WalkSurface.GroundNear(eye-right*2.7f,s.Vehicle,null,.04f,2.1f,1f,out _);
                    t.Posts=null;
                }
                // A temporary routing failure also clears HasDestination.
                // Never promote that interruption to a successful assault.
                if(!s.HasDestination&&!s.HasPendingManualOrder&&s.BlockedRetryAt<=0&&
                   (t.Posture==Form.Assault||t.Posture==Form.Defend)&&MapRoutes.Count(s)==0&&
                   ParaFlight.Horizontal(t.Goal.ToLocalPosition()-s.transform.position).sqrMagnitude<=36f)
                {
                    if(t.Posture==Form.Assault)
                    {
                        t.Posture=Form.Defend;Report(s,"Position reached   /   Defending");
                    }
                    if(t.Posts==null)t.Posts=Slots(s,t.Disperse?1.85f:1.35f);
                }
                t.Formation=file?Form.File:t.Disperse||s.HasDestination&&s.Combat.UnderFire?
                    Form.Spread:t.Posture;
            }
            if(t.Posts!=null)IdleMaintenance.Wake(s);
            if(Time.time<t.NextPosture)return;
            t.NextPosture=Time.time+1.15f;
            ushort mask=(ushort)(!s.HasDestination&&(t.Posture==Form.Defend||t.Posture==Form.Cover)?
                CombatProne.Choose(s):0);
            if(t.Low!=mask)
            {
                t.Low=mask;CombatProne.Apply(s,s.Combat.ProneMask);
                t.NextSync=0;
            }
        }

        // Contact reports name the actual observing team member. No enemy ID
        // is announced without an active native track and an open sightline.
        static void Radio(Team t,string message,bool? alert)
        {
            t.Radio=message;t.HideVoice=Time.time+4;
            if(++t.RadioSequence==0)++t.RadioSequence;
            t.RadioBytes=Encoding.UTF8.GetBytes(message);
            if(t.Squad==VcsLink.Local)
            {
                if(alert.HasValue)VcsSoundPack.Radio(alert.Value);
                else VcsAudio.Cue(4);
            }
            t.NextSync=0;
        }
        // The small status line already has a sequence number and travels
        // only to the current controller. A pilot update is a radio cue,
        // never a casualty alarm or a new remotely issued command.
        internal static void Report(Squad s,string message)
        {
            if(!s||!s.Server||VcsLink.Assignment(s)==0||!teams.TryGetValue(s,out var t))return;
            Radio(t,message,null);t.NextVoice=t.HideVoice;
        }
        static void Observe(Team t)
        {
            var s=t.Squad;
            int casualties=VcsMedical.Count(s);
            if(t.Alive>=0&&(s.AliveCount<t.Alive||casualties>t.Injured))
            {
                bool wounded=casualties>t.Injured;
                Radio(t,wounded?"Wounded soldier   /   Request aid":"Casualty   /   "+Math.Max(0,s.AliveCount-casualties)+" still up",true);
                t.NextVoice=Time.time+4;
            }
            t.Alive=s.AliveCount;t.Injured=casualties;
            if(Time.time<t.NextVoice)return;
            t.NextVoice=Time.time+1.25f;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                if(VcsLink.Active(s,i)||VcsMedical.Down(m)||m.Model.Dead||!m.Turret)continue;
                var enemy=m.Turret.GetTarget();
                if(!enemy||enemy==t.LastCall||!NativeContacts.KnownEnemy(t.Side,enemy))continue;
                var eye=m.Part.transform.position+Vector3.up*1.4f;
                var pt=RocketFireControl.TargetPoint(enemy);
                if(VcsGrenades.Blocked(eye,pt)||!ShotPath.Segment(eye,pt,s.Vehicle,enemy))continue;
                var delta=pt-eye;
                var brg=TacticalRules.Bearing(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg);
                string type=enemy is Aircraft?"Aircraft":enemy.TryGetComponent<Squad>(out _)?"Infantry":enemy is GroundVehicle?"Vehicle":"Contact";
                Radio(t,$"{i+1:00}   {type}   /   {brg:000}°   /   {Mathf.RoundToInt(delta.magnitude/10)*10} m",false);
                t.LastCall=enemy;t.NextVoice=Time.time+10;
                return;
            }
        }
        static void Controller(INetworkPlayer peer,Player p,Squad s)
        {
            if(!s||!s.Vehicle||s.Vehicle.disabled)return;
            var t=Track(s);t.LastControlled=Time.time;
            if(Time.time<t.NextSync)return;
            t.NextSync=Time.time+.65f;
            VcsMedicalEvac.Status(s,out t.Evac,out t.AircraftId);
            if(peer==null)return;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);w.Write(VcsLink.Assignment(s));
            w.Write((byte)t.Formation);w.Write(t.Suppress);w.Write(t.Low);
            w.Write(t.Active?t.Target.persistentID.Id:0u);w.Write(t.Evac);w.Write(t.AircraftId);
            w.Write((byte)Mathf.Clamp(Mathf.CeilToInt(t.EndFocus-Time.time),0,22));w.Write(t.Disperse);
            bool voice=Time.time<t.HideVoice&&t.RadioBytes!=null&&t.RadioBytes.Length<=64;
            w.Write(voice?t.RadioSequence:(byte)0);
            if(voice)w.Write(t.RadioBytes);
            SquadNet.SendAuthenticated(peer,VcsTactical.SquadReport,stream.ToArray());
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length<28||data.Length>92||!VcsTactical.Team(data,out var s)||s!=VcsLink.Local||
               VcsLink.Assignment(s)!=BitConverter.ToUInt32(data,8)||data[12]>(byte)Form.Cover||
               data[13]>1||data[20]>(byte)VcsMedicalEvac.Stage.Aborted||data[25]>22||data[26]>1||
               (data[27]==0)!=(data.Length==28))return;
            var t=Track(s);
            t.LastControlled=Time.time;t.Formation=(Form)data[12];t.Suppress=data[13]!=0;t.Low=BitConverter.ToUInt16(data,14);
            t.EndFocus=Time.time+data[25];t.Disperse=data[26]!=0;t.Evac=data[20];t.AircraftId=BitConverter.ToUInt32(data,21);
            if(data[27]!=0&&data[27]!=t.RadioSequence)
            {
                t.RadioSequence=data[27];t.Radio=Encoding.UTF8.GetString(data,28,data.Length-28);
                t.HideVoice=Time.time+4;
                if(!string.IsNullOrEmpty(t.Radio))
                {
                    if(t.Radio.StartsWith("Air support",StringComparison.Ordinal)||
                       t.Radio.StartsWith("MEDEVAC",StringComparison.Ordinal)||
                       t.Radio.StartsWith("Laser",StringComparison.Ordinal))VcsAudio.Cue(4);
                    else VcsSoundPack.Radio(!char.IsDigit(t.Radio[0]));
                }
            }
            new PersistentID{Id=BitConverter.ToUInt32(data,16)}.TryGetUnit(out t.Target);
            if(t.Target&&!NativeContacts.KnownEnemy(t.Side,t.Target))t.Target=null;
            CombatProne.Apply(s,s.Combat.ProneMask);
        }
        internal static void Tick(bool server)
        {
            if(Time.time<next)return;
            next=Time.time+.14f;
            if(server)VcsLink.ForControllers(Controller);
            else if(VcsLink.Local)Track(VcsLink.Local);
            remove.Clear();
            foreach(var pair in teams)
            {
                var s=pair.Key;var t=pair.Value;
                if(!s||!s.Vehicle||s.Vehicle.disabled||s.Vehicle.NetworkHQ!=t.Side||
                   Time.time-t.LastControlled>(server?90f:3f))
                {StandDown(t);remove.Add(s);continue;}
                if(!server)continue;
                if(s.Mode==SquadMode.Ground&&VcsLink.Assignment(s)!=0)Observe(t);
                if(!Ground(s)||s.GroundOrderRevision!=t.Revision){StandDown(t);continue;}
                Focus(t);Formation(t);
            }
            foreach(var s in remove)teams.Remove(s);
        }
        internal static void Clear()
        {
            foreach(var t in teams.Values)StandDown(t);
            teams.Clear();targets.Clear();remove.Clear();next=0;
        }
    }
}
