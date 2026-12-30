using System;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    // One leased soldier, one native motorbike squad. The bike is a movement
    // mode of the soldier. No proxy vehicle or second set of damage/seat IDs.
    [HarmonyPatch]
    internal static partial class VcsMotorcycle
    {
        internal const byte Action=142,ParkReport=143;
        internal enum Key:byte { Mount,Start,Stop,Dismount }
        internal enum Ignition:byte { Locked,Starting,Running }
        internal const float SpinTime=.84f;
        internal const float MountRange=2.8f;
        internal sealed class Ride
        {
            internal uint Token,LastRequest,ParkToken;
            internal GlobalPosition ParkAt;
            internal Quaternion ParkFacing;
            internal int Index=-1,Frame=-1;
            internal Ignition Phase;
            internal float Speed,Yaw,Steer,Grade,SwitchAt,Reverse,NextAction,Released=-10;
            internal float TargetSpeed,TargetYaw,TargetSteer,TargetGrade;
            internal int Kph=>Mathf.RoundToInt(Speed*3.6f);
            internal string Gear=>Kph switch{<0=>"R",0=>"N",<21=>"1",<42=>"2",<63=>"3",<84=>"4",_=>"5"};
            internal float Bank=>-Steer*Mathf.Clamp(Speed*1.65f,-3.5f,23f);
            internal Quaternion Rotation=>Quaternion.Euler(-Grade,Yaw,Bank);
            internal float Turn=>Phase==Ignition.Starting?Mathf.Clamp01((Time.time-SwitchAt)/SpinTime):
                Phase==Ignition.Locked?0:1;
        }
        static ConditionalWeakTable<Squad,Ride> rides=new();
        static bool Ground(Squad s)=>s&&s.Mode==SquadMode.Ground&&Motorbikes.Is(s.Spec);
        static bool Manual(Squad s)=>Ground(s)&&!s.GroundPickupCarrier&&!s.F7PickupAircraft;
        internal static bool Active=>VcsLink.Local&&VcsLink.Local.BikeRiding&&Manual(VcsLink.Local)&&!VcsVehicle.Active;
        internal static bool Assigned(Squad s)=>Ground(s)&&
            (VcsLink.Assignment(s)!=0||rides.TryGetValue(s,out var r)&&r.Token!=0);
        internal static Ride Local=>Active&&rides.TryGetValue(VcsLink.Local,out var r)&&
            r.Token!=0&&r.Index==VcsLink.Index&&r.Token==VcsLink.Assignment(VcsLink.Local)?r:null;

        // Native AI still selects riding mode whenever a player hands the
        // assigned squad back. While leased, respect the driver's key.
        [HarmonyPrefix,HarmonyPatch(typeof(Motorbikes),"Tick")]
        static bool KeepSeat(Squad __0)=>!Manual(__0)||VcsLink.Assignment(__0)==0;

        [HarmonyPrefix,HarmonyPatch(typeof(BikeSound031),"Roll")]
        static bool Engine(BikeSound031 __instance,Squad __0,Vector3 __1,float __2)
        {
            if(!Manual(__0)||!rides.TryGetValue(__0,out var r)||r.Token==0)return true;
            // A held or moving squad order can send the other motorcycles
            // ahead while the lease holder has left their ignition off.
            if(r.Phase!=Ignition.Running)
                return __2>.65f&&(uint)r.Index<__0.Members.Length&&__0.Members[r.Index].Part&&
                    (__1-__0.Members[r.Index].Part.transform.position).sqrMagnitude>.16f;
            if(__0==VcsLink.Local&&Mathf.Abs(r.Speed)>.65f)__instance.moving=true;
            return true;
        }

        static void SetPhase(Ride r,Ignition next,bool local)
        {
            if(r.Phase==next)return;
            r.Phase=next;r.SwitchAt=Time.time;
            if(local&&!GameManager.IsHeadless)
            {
                if(next==Ignition.Starting)
                {
                    VcsSoundPack.Play("BikeKey",Recording.Latch,.42f,0,1.14f);
                    VcsSoundPack.Play("BikeStarter",Recording.StartBike,.55f);
                }
                else if(next==Ignition.Locked)VcsSoundPack.Play("BikeKey",Recording.Latch,.48f,0,.81f);
            }
        }
        static Ride Adopt(Squad s,int index,uint token,bool startMoving)
        {
            var r=rides.GetValue(s,_=>new Ride());
            if(r.Token==token&&r.Index==index)return r;
            bool handoff=Time.time-r.Released<.28f&&startMoving;
            bool switching=handoff&&VcsMotor.Eligible(s,r.Index);
            r.Token=token;r.Index=index;r.NextAction=r.LastRequest=0;
            r.Yaw=s.Members[index].Part.transform.eulerAngles.y;
            r.Grade=r.Steer=r.Reverse=0;
            if(!switching)
            {
                r.Phase=startMoving?Ignition.Running:Ignition.Locked;
                // A casualty must not send the next rider off at full throttle
                // behind the death transition. Ordinary seat changes coast.
                r.Speed=startMoving&&!handoff?Mathf.Clamp(s.WalkingSpeed,0,Motorbikes.MaxSpeed):0;
            }
            return r;
        }

        static bool Mountable(Squad s,int i)
        {
            if(!Ground(s)||!VcsRules.Eligible(s,i)||s.F7PickupAircraft||s.GroundPickupCarrier||
               s.AfterShelterPickup||s.ChargeOrder!=null||s.Vehicle.IsSlung()||FieldOperators.Detached(s.Members[i])||
               VcsMedical.Treating(s.Members[i])||VcsMedical.Dragging(s.Members[i]))return false;
            return true;
        }
        internal static float BikeRange(Member m,out Vector3 spot)
        {
            spot=default;
            if(m==null||!m.Part||!m.Part.TryGetComponent<MotorbikeView>(out var bike)||!bike.bike)return float.MaxValue;
            spot=bike.parked.ToLocalPosition();
            return Vector3.Distance(m.Part.transform.position,spot);
        }
        // Native snapshots contain the mounted bit, but a newly arrived
        // controller may have missed parking entirely. Synchronize their own
        // bike once per grant and dismount, independently of walking poses.
        internal static void SendPark(INetworkPlayer peer,Squad s,int index,uint token)
        {
            if(peer==null||!Manual(s)||!s.Server||s.BikeRiding||token==0||VcsLink.Assignment(s)!=token||
               !VcsLink.Active(s,index)||!VcsLink.Controls(SquadNet.ResolvePlayer(peer),s)||
               !SquadNet.VisibleTo(peer,s.Vehicle)||(uint)index>=s.Members.Length||
               !s.Members[index].Part.TryGetComponent<MotorbikeView>(out var view)||!view.bike)return;
            using var stream=new MemoryStream(27);
            using var w=new BinaryWriter(stream);
            w.Write(token);w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);w.Write((byte)index);
            var p=view.parked;
            w.Write(p.x);w.Write(p.y);w.Write(p.z);
            w.Write((ushort)Mathf.RoundToInt(Mathf.Repeat(view.parkedYaw.eulerAngles.y,360)*65535f/360f));
            SquadNet.SendAuthenticated(peer,ParkReport,stream.ToArray());
        }
        internal static void ReceivePark(byte[] b)
        {
            var s=VcsLink.Local;
            if(b==null||b.Length!=27||!Manual(s)||s.Server||!s.Vehicle||s.Vehicle.disabled||
               b[12]!=VcsLink.Index||b[12]>=s.Members.Length||
               BitConverter.ToUInt32(b,4)!=s.Vehicle.persistentID.Id||BitConverter.ToUInt32(b,8)!=s.Vehicle.NetId)return;
            uint token=BitConverter.ToUInt32(b,0);
            if(token==0||token!=VcsLink.Assignment(s))return;
            var p=new GlobalPosition(BitConverter.ToSingle(b,13),BitConverter.ToSingle(b,17),BitConverter.ToSingle(b,21));
            if(!(Mathf.Abs(p.x)<1e7f&&Mathf.Abs(p.y)<1e7f&&Mathf.Abs(p.z)<1e7f))return;
            var r=rides.GetValue(s,_=>new Ride());
            r.ParkToken=token;r.ParkAt=p;
            r.ParkFacing=Quaternion.Euler(0,BitConverter.ToUInt16(b,25)*360f/65535f,0);
            // The reliable report and the last mounted pose travel on different
            // channels. LateUpdate still owns the model until the foot pose.
            if(!s.BikeRiding&&r.Token!=token)PlacePark(s,b[12],r);
        }
        static void PlacePark(Squad s,int index,Ride r)
        {
            var m=s.Members[index];
            if(m?.Part&&m.Part.TryGetComponent<MotorbikeView>(out var view))
            {view.parked=r.ParkAt;view.parkedYaw=r.ParkFacing;}
            r.ParkToken=0;
        }
        static bool StepAside(Squad s,Member m,Ride r)
        {
            var state=s.MemberMotion?[m.RuntimeIndex];
            if(state==null)return false;
            var at=state.GlobalWorld.ToLocalPosition();
            var right=Quaternion.Euler(0,r.Yaw,0)*Vector3.right*.45f;
            for(int sign=-1;sign<=1;sign+=2)
            {
                var move=right*sign;
                if(!VcsMotor.TryWalk(s,m,at,move,out var mid)||!VcsMotor.TryWalk(s,m,mid,move,out var foot))continue;
                if(m.Part.TryGetComponent<MotorbikeView>(out var bike))
                {
                    bike.parked=at.ToGlobalPosition();bike.parkedYaw=Quaternion.Euler(0,r.Yaw,0);
                }
                MemberNavigation.Reseed(s,m.RuntimeIndex,foot);
                m.Part.transform.position=foot;
                return true;
            }
            return false;
        }
        internal static Result Apply(Player p,INetworkPlayer peer,byte[] b,Result result)
        {
            result.Requested=1;result.Text="Rider unavailable";
            if(b==null||b.Length!=19||b[4]!=Action||result.Id==0||BitConverter.ToUInt32(b,0)!=result.Id||
               b[18]>(byte)Key.Dismount||!p||!p.HQ||
               !new PersistentID{Id=BitConverter.ToUInt32(b,9)}.TryGetUnit(out var unit)||!unit||unit.disabled||
               unit.NetId!=BitConverter.ToUInt32(b,13)||!unit.TryGetComponent<Squad>(out var s)||!s.Server||
               !VcsLink.Controls(p,s)||!VcsLink.Active(s,b[17])||!Mountable(s,b[17])||
               peer!=null&&(SquadNet.ResolvePlayer(peer)!=p||!SquadNet.VisibleTo(peer,unit)))return result;
            uint token=VcsLink.Assignment(s);
            if(token==0||token!=BitConverter.ToUInt32(b,5))return result;
            var m=s.Members[b[17]];
            var r=Adopt(s,b[17],token,s.BikeRiding);
            if(r.LastRequest!=0&&unchecked((int)(result.Id-r.LastRequest))<=0||Time.time<r.NextAction)
            {result.Text="Wait for the rider";return result;}
            r.LastRequest=result.Id;r.NextAction=Time.time+.20f;
            var op=(Key)b[18];
            if(op==Key.Mount)
            {
                if(s.BikeRiding){result.Text="Already mounted";return result;}
                if(VcsMedical.Count(s)>0||VcsMedicalEvac.Waiting(s)||VcsTransport.Assigned(s))
                {result.Text="Resolve casualties or transport first";return result;}
                if(BikeRange(m,out var parked)>MountRange+.35f)
                {result.Text="Move closer to your motorcycle";return result;}
                if(s.MemberMotion==null)MemberNavigation.Reset(s);
                var state=s.MemberMotion?[b[17]];
                if(state==null)return result;
                // Approach the parked saddle along a validated walking path.
                // Repeated dismounts must not move the bike sideways each time.
                var at=state.GlobalWorld.ToLocalPosition();
                if(!ShotPath.Segment(at+Vector3.up*.83f,parked+Vector3.up*.83f,s.Vehicle,null))
                {result.Text="Move around the obstruction";return result;}
                var approach=ParaFlight.Horizontal(parked-at);
                if(approach.sqrMagnitude>.0025f)
                {
                    if(!VcsMotor.TryWalk(s,m,at,approach,out var saddle)||Mathf.Abs(saddle.y-parked.y)>.55f)
                    {result.Text="Clear the path to your motorcycle";return result;}
                    MemberNavigation.Reseed(s,b[17],saddle);
                    m.Part.transform.position=saddle;
                }
                if(m.Part.TryGetComponent<MotorbikeView>(out var bike))r.Yaw=bike.parkedYaw.eulerAngles.y;
                r.Speed=r.Steer=r.Reverse=r.Grade=0;
                SetPhase(r,Ignition.Locked,s==VcsLink.Local);
                r.SwitchAt=Time.time;
                // Stow the actual operator's weapons as well as hiding the
                // local hands. No retained seeker or queued station trigger.
                VcsLauncher.Release(m);
                if(VcsMotor.Driver(m) is VcsMotor.Drive driver)
                {
                    VcsStation.Release(driver);
                    VcsBore.Release(driver);
                    driver.Velocity=Vector3.zero;
                }
                s.BikeCombatUntil=0;s.BikeLastMoved=Time.time;
                Motorbikes.Set(s,true);
                result.Text="Mounted   /   R starter";
            }
            else
            {
                if(!s.BikeRiding){result.Text="Mount your motorcycle first";return result;}
                if(op==Key.Start)
                {
                    if(r.Phase!=Ignition.Locked){result.Text="Ignition already on";return result;}
                    SetPhase(r,Ignition.Starting,s==VcsLink.Local);
                    result.Text="Turning starter key";
                }
                else
                {
                    if(Mathf.Abs(r.Speed)>1.1f){result.Text="Brake before stopping the engine";return result;}
                    if(op==Key.Dismount)
                    {
                        if(!StepAside(s,m,r)){result.Text="Leave space alongside the bike";return result;}
                        Motorbikes.Set(s,false);
                        SendPark(peer,s,b[17],token);
                        s.BikeCombatUntil=Time.time+3f;
                        var d=VcsMotor.Driver(m);
                        if(d!=null)
                        {
                            d.Velocity=Vector3.zero;d.ReadyAt=Time.time+.32f;
                            if(d.Gun)d.Gun.Safety=d.Safety;
                        }
                        result.Text="Dismounted";
                    }
                    else result.Text="Engine off";
                    r.Speed=r.Steer=r.Reverse=r.Grade=0;
                    SetPhase(r,Ignition.Locked,s==VcsLink.Local);
                }
            }
            result.Accepted=1;
            return result;
        }

        static bool WheelClear(Squad s,Vector3 foot,Vector3 lead)
        {
            // The core motorcycle axles sit 70 cm ahead of and behind the
            // rider. Sweep to the leading tire in either direction. A normal
            // walking capsule alone would let that wheel sink into a wall.
            if(!WalkSurface.GroundNear(foot+lead,s.Vehicle,null,0,.55f,.55f,out var contact))return false;
            var lower=Vector3.up*.39f;
            return WalkSurface.Segment(foot-lower,contact-lower,s.Vehicle,null);
        }
        internal static bool Drive(Squad s,int index,VcsMotor.Drive d,VcsInput input,float dt)
        {
            if(!s.BikeRiding||!Manual(s))return false;
            var r=Adopt(s,index,VcsLink.Assignment(s),true);
            var m=s.Members[index];
            if(d.Pulling||d.Held)CombatSafety.ReleaseTrigger(d.Gun);
            d.Pulling=d.Held=d.ReloadHeld=false;d.PressUntil=d.Low=0;
            d.Input.Fire=d.Input.Reload=d.Input.Aim=d.Input.Crouch=d.Input.Prone=false;
            d.Gun.Safety=true;
            if(r.Phase==Ignition.Starting&&Time.time-r.SwitchAt>=SpinTime)
                SetPhase(r,Ignition.Running,s==VcsLink.Local);
            var state=s.MemberMotion?[index];
            if(state==null||dt<=0)return true;
            float throttle=Mathf.Clamp(input.Y,-1,1);
            bool power=r.Phase==Ignition.Running;
            r.Steer=Mathf.MoveTowards(r.Steer,power?input.X:0,dt*4.4f);
            if(!power||input.Sprint)
            {
                r.Reverse=0;
                r.Speed=Mathf.MoveTowards(r.Speed,0,dt*14f);
            }
            else if(throttle<-.1f)
            {
                if(r.Speed>.01f){r.Reverse=0;r.Speed=Mathf.Max(0,r.Speed+dt*10.4f*throttle);}
                else if((r.Reverse+=dt)>.44f)r.Speed=Mathf.MoveTowards(r.Speed,throttle*2.15f,dt*2.8f);
            }
            else
            {
                r.Reverse=0;
                float cap=Motorbikes.MaxSpeed*Mathf.Max(0,throttle);
                float rate=r.Speed<0?8f:cap<=r.Speed?2.45f:Mathf.Lerp(6.7f,2.1f,r.Speed/Motorbikes.MaxSpeed);
                r.Speed=Mathf.MoveTowards(r.Speed,cap,rate*dt);
            }
            float abs=Mathf.Abs(r.Speed);
            float turn=Mathf.Min(abs*30f,Mathf.Lerp(72,20,abs/Motorbikes.MaxSpeed));
            r.Yaw=Mathf.Repeat(r.Yaw+Mathf.Sign(r.Speed)*turn*r.Steer*dt,360);
            var heading=Quaternion.Euler(0,r.Yaw,0)*Vector3.forward;
            var start=state.GlobalWorld.ToLocalPosition();
            var here=start;
            // Small swept increments use the same physical surface, water,
            // obstacle and squadmate clearance tests as on-foot movement.
            // Stay below the core's .30 m support-sampling interval. A .31 m
            // segment would pay for two terrain queries on every substep.
            int steps=Mathf.CeilToInt(abs*dt/.29f);
            if(steps>0)
            {
                var delta=heading*(r.Speed*dt/steps);
                var lead=heading*(Mathf.Sign(r.Speed)*.70f);
                float rise=delta.magnitude*.74f+.09f;
                for(int j=0;j<steps;j++)
                {
                    if(!VcsMotor.TryWalk(s,m,here,delta,out var next)||
                       Mathf.Abs(next.y-here.y)>rise||!WheelClear(s,next,lead))
                    {
                        r.Speed=0;break;
                    }
                    here=next;
                }
            }
            var travel=here-start;
            float distance=ParaFlight.Horizontal(travel).magnitude;
            if(distance>.003f)
            {
                float slope=Mathf.Atan2(travel.y,distance)*Mathf.Rad2Deg*Mathf.Sign(Vector3.Dot(heading,travel));
                r.Grade=Mathf.Lerp(r.Grade,Mathf.Clamp(slope,-23,23),1-Mathf.Exp(-dt*7f));
                s.BikeLastMoved=Time.time;
            }
            d.Velocity=heading*r.Speed;
            state.PreviousGlobalWorld=state.GlobalWorld;
            state.GlobalWorld=here.ToGlobalPosition();state.World=here;
            state.PreviousPhase=state.Phase;state.Speed=distance/dt;
            state.Motion=state.Speed>.05f?MemberNavigation.Motion.Follow:MemberNavigation.Motion.Hold;
            state.LastStep=state.LastMoved=Time.time;
            m.Part.transform.position=here;
            return true;
        }

        // Reuse the authoritative soldier pose, its lease token, sequence and
        // unicast/visibility checks. A 76-byte record is unambiguous against
        // the existing foot, lean, gun, howitzer and emplacement payloads.
        internal static bool Write(Squad s,int i,uint token,BinaryWriter w)
        {
            if(!s.BikeRiding||!Manual(s)||!rides.TryGetValue(s,out var r)||r.Index!=i||r.Token!=token)return false;
            w.Write((byte)r.Phase);
            w.Write((ushort)Mathf.RoundToInt(Mathf.Repeat(r.Yaw,360)*65535f/360f));
            w.Write((short)Mathf.RoundToInt(r.Speed*100));
            w.Write((sbyte)Mathf.RoundToInt(r.Steer*127));
            w.Write((sbyte)Mathf.RoundToInt(r.Grade*4));
            return true;
        }
        internal static bool Valid(Squad s,byte[] b)=>Motorbikes.Is(s.Spec)&&b.Length==76&&
            b[69]<=(byte)Ignition.Running&&BitConverter.ToInt16(b,72) is >=-216 and <=2779&&
            b[74]!=128&&Mathf.Abs(unchecked((sbyte)b[75]))<=92;
        internal static void Read(Squad s,int index,uint token,byte[] b)
        {
            if(b.Length!=76)
            {
                if(Manual(s)&&rides.TryGetValue(s,out var prior)&&(prior.Token==token||prior.ParkToken==token))
                {
                    if(prior.Token==token)SetPhase(prior,Ignition.Locked,s==VcsLink.Local);
                    prior.Token=0;s.BikeRiding=false;
                    if(prior.ParkToken==token)PlacePark(s,index,prior);
                    if(s==VcsLink.Local)DropView();
                }
                return;
            }
            if(s.Mode!=SquadMode.Ground)return;
            bool first=!rides.TryGetValue(s,out var r)||r.Token!=token||r.Index!=index;
            if(first)r=Adopt(s,index,token,false);
            s.BikeRiding=true;
            SetPhase(r,(Ignition)b[69],s==VcsLink.Local);
            r.TargetYaw=BitConverter.ToUInt16(b,70)*360f/65535f;
            r.TargetSpeed=BitConverter.ToInt16(b,72)*.01f;
            r.TargetSteer=unchecked((sbyte)b[74])/127f;
            r.TargetGrade=unchecked((sbyte)b[75])*.25f;
            if(first)
            {r.Speed=r.TargetSpeed;r.Yaw=r.TargetYaw;r.Steer=r.TargetSteer;r.Grade=r.TargetGrade;}
        }
        static void Blend(Squad s,Ride r)
        {
            if(s.Server||r.Frame==Time.frameCount)return;
            r.Frame=Time.frameCount;
            float blend=1-Mathf.Exp(-Time.unscaledDeltaTime*24f);
            r.Yaw=Mathf.LerpAngle(r.Yaw,r.TargetYaw,blend);
            r.Grade=Mathf.Lerp(r.Grade,r.TargetGrade,blend);
            r.Steer=Mathf.Lerp(r.Steer,r.TargetSteer,blend);
            r.Speed=Mathf.Lerp(r.Speed,r.TargetSpeed,blend);
        }
        internal static bool Pose(Member m,VcsMotor.Drive d)
        {
            var s=m.Owner;
            if(!s||!s.BikeRiding||!Manual(s)||!rides.TryGetValue(s,out var r)||r.Token==0||r.Index!=m.RuntimeIndex)return false;
            Blend(s,r);
            m.Part.transform.rotation=r.Rotation;
            m.Hitbox.direction=d.UprightAxis;m.Hitbox.height=d.Height;m.Hitbox.center=d.Center;
            m.Turret.transform.localPosition=d.TurretHome;
            return true;
        }
        internal static void Release(Squad s,uint token)
        {
            if(!s||!Motorbikes.Is(s.Spec)||!rides.TryGetValue(s,out var r))return;
            if(r.ParkToken==token)r.ParkToken=0;
            if(r.Token!=token)return;
            r.Token=0;r.Released=Time.time;
            if(s==localTeam)DropView();
        }
        internal static void Clear()
        {
            DropView();rides=new();
        }
    }
}
