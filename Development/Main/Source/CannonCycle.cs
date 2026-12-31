using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One virtual breech for the two stores on the team's existing barrel.
    // The magazine, launcher and recharge time always belong to NOInfantry.
    internal static partial class VcsCannon
    {
        internal sealed class Cycle
        {
            internal bool Spent, Working, Deployed, Direct, QueuedPoint, Pressed;
            internal byte Stage, Kind, Progress, LastKind;
            internal ushort Serial=1;
            internal float Motion, LastWork, ShotAt=-100, Deadline, IdleSince=-100;
            internal Vector3 Axis;
            internal bool Plot;
            internal GlobalPosition PlotPoint;
            internal bool Matches(byte slot)=>Kind==0||Kind==slot;
            internal bool Open=>Spent&&Stage<6;
            // A closed breech has no stroke. In this phase the same byte
            // reports actual shared-barrel recovery in tenths of a second.
            internal float Recovery=>!Spent?Progress*.1f:0;
            internal float Position=>Working||Open&&Stage>0?Mathf.Clamp01((Stage+Progress/255f)/6f):-1;
            internal void Next()
            {
                if(++Serial==0)Serial=1;
                Progress=0;Motion=0;Working=false;LastWork=0;
            }
        }
        static readonly ConditionalWeakTable<Member,Cycle> cycles=new();
        internal static bool Is(Member m)=>m!=null&&m.Role==Role.Mortar&&m.Weapon&&CannonRules.IsGun(m.Weapon);
        internal static Cycle For(Member m)=>m!=null&&cycles.TryGetValue(m,out var b)?b:null;
        static Cycle Get(Member m)=>cycles.GetValue(m,_=>new Cycle());
        internal static bool Station(Member m,byte slot)=>Is(m)&&(slot==1||slot==2)&&!FieldOperators.Detached(m);
        static bool Stock(Member m,byte slot)=>slot==1?m.Secondary&&ShortAT.Remaining(m.Secondary)>0:
            slot==2&&m.Weapon is Gun gun&&SquadSupply.GunAmmo(gun)>0;
        internal static bool InPlace(Member m,VcsMotor.Drive d)
        {
            var s=m?.Owner;
            return d!=null&&s&&s.Initialized&&s.Server&&s.Mode==SquadMode.Ground&&s.Vehicle&&!s.Vehicle.disabled&&
                !s.Vehicle.IsSlung()&&m.Part&&m.Part.hitPoints>0&&!m.Model.Dead&&!VcsMedical.Down(m)&&Station(m,d.Slot)&&
                s.DugIn&&!s.HasDestination&&s.WalkingSpeed<=.02f&&d.Velocity.sqrMagnitude<=.015f&&
                Time.time>=d.SteadyAt&&Time.time>=d.ReadyAt;
        }
        static bool CanEmit(Member m,VcsMotor.Drive d,Cycle b)
        {
            return b!=null&&!b.Spent&&!b.Working&&InPlace(m,d)&&b.Matches(d.Slot)&&
                !m.Owner.HoldFire&&Time.time>=m.BreechReadyAt&&Stock(m,d.Slot);
        }
        internal static void Leave(Member m)
        {
            var b=For(m);
            if(b==null)return;
            b.Plot=b.Direct=b.Pressed=b.Deployed=b.QueuedPoint=false;b.IdleSince=Time.time;b.Next();
            VcsCannonCrew.Release(m);
            VcsCannonLoad.Release(m);
        }
        internal static void Spent(Member m,bool missile)
        {
            if(!Is(m)||!m.Owner.Server)return;
            var b=Get(m);
            b.Next();b.Plot=b.Direct=b.QueuedPoint=false;
            b.Stage=0;b.Spent=true;b.Kind=0;b.LastKind=(byte)(missile?1:2);b.ShotAt=Time.time;
            // Keep the stock barrel cooldown across pack, seat changes and AI handback.
            m.BreechReadyAt=Mathf.Max(m.BreechReadyAt,Time.time+9f/Plugin.MortarRateMultiplier.Value);
            m.Owner.PushWeaponState=true;
            SquadNet.Dirty=true;
        }
        static void Close(Member m,VcsMotor.Drive d,Cycle b)
        {
            b.Working=false;
            if(!b.Deployed||!b.Matches(d.Slot)||!Stock(m,b.Kind)||
                b.Kind==2&&!VcsSupply.FinishManualLoad(d.Gun))return;
            b.Next();b.Stage=7;b.Spent=false;
        }
        static void Work(Member m,VcsMotor.Drive d,Cycle b,float dt)
        {
            var input=d.Input;
            // Clients send a stroke for this assignment, cycle and handle only.
            // Endpoints are idempotent and repeated until a state update arrives.
            // No client can request ammunition, clear a cooldown or skip a handle.
            bool valid=b.Deployed&&input.Breech==b.Serial&&input.Handle>=1&&input.Handle<=6&&
                !input.Fire&&input.X==0&&input.Y==0&&Stock(m,d.Slot);
            if(valid&&!b.Spent&&!b.Matches(d.Slot))
            {
                // A cartridge was staged for the other store. Return it without
                // spending it. Inventory is debited only by a real projectile.
                b.LastKind=b.Kind;b.Stage=0;b.Spent=true;b.Kind=0;b.Progress=0;
            }
            if(b.Spent&&b.Kind!=0&&b.Kind!=d.Slot&&(d.Slot==1||d.Slot==2)&&valid)
            {
                b.Stage=(byte)Mathf.Min(2,(int)b.Stage);b.Motion=0;b.Progress=0;b.Kind=d.Slot;
            }
            // Once the block has opened the ejector runs under host time.
            // No second handle, local click or follow-up packet is required.
            if(b.Spent&&b.Stage==1)
            {
                b.Working=false;
                if(!b.Deployed)return;
                b.Motion=Mathf.MoveTowards(b.Motion,1f,Mathf.Min(.08f,dt)/.56f);
                b.Progress=(byte)Mathf.RoundToInt(b.Motion*255);
                if(b.Motion>=.999f){b.Stage=2;b.Motion=0;b.Progress=0;}
                return;
            }
            if(b.Spent&&b.Stage==6){Close(m,d,b);return;}
            b.Working=valid&&b.Open&&b.Matches(d.Slot);
            if(!b.Working)return;
            b.Kind=d.Slot;b.LastWork=Time.time;
            if(input.Handle!=b.Stage+1)return;
            float seconds=b.Stage==3?.31f:b.Stage==4?.26f:b.Stage==2?.115f:.17f;
            float speed=(1+.12f*VcsCannonCrew.Ready(m))/seconds;
            b.Motion=Mathf.MoveTowards(b.Motion,input.Stroke/255f,Mathf.Min(.08f,dt)*speed);
            b.Progress=(byte)Mathf.Clamp(Mathf.RoundToInt(b.Motion*255),0,255);
            if(input.Stroke==255&&b.Motion>=.999f)
            {
                b.Stage++;b.Motion=0;b.Progress=0;
                if(b.Stage==6)Close(m,d,b);
            }
        }

        internal static void Tick(Member m,VcsMotor.Drive d,float dt)
        {
            if(!Is(m)||!m.Owner.Server)return;
            var b=Get(m);
            if(b.IdleSince>=0)
            {
                if(Time.time-b.IdleSince>=9f/Plugin.MortarRateMultiplier.Value&&Time.time>=m.BreechReadyAt)
                {b.Spent=false;b.Stage=b.Kind=0;}
                b.IdleSince=-100;
            }
            b.Deployed=InPlace(m,d);
            if(!b.Deployed&&b.Direct){CombatSafety.ReleaseTrigger(d.Gun);b.Direct=false;}
            if(b.Direct&&Time.time>b.Deadline){b.Direct=false;CombatSafety.ReleaseTrigger(d.Gun);}
            Work(m,d,b,dt);
            if(!b.Spent)
            {
                float remaining=m.BreechReadyAt-Time.time;
                if(d.Slot==1&&m.Secondary)remaining=Mathf.Max(remaining,VcsSupply.Recovery(m.Secondary));
                b.Progress=(byte)Mathf.Clamp(Mathf.CeilToInt(remaining*10),0,255);
            }
            VcsCannonCrew.Set(m,b.Deployed,b.Position);
            if(!b.Deployed||b.Working||b.Spent)d.Input.Fire=false;
            bool tap=d.Input.Fire&&!b.Pressed;
            b.Pressed=d.Input.Fire;
            if(!b.Deployed)return;
            if(!b.Direct&&!b.QueuedPoint&&d.Muzzle)
            {
                var axis=Quaternion.Euler(Mathf.Clamp(d.Input.Pitch,-70,5),d.Input.Yaw,0)*Vector3.forward;
                var pivot=m.Part.transform.TransformPoint(new Vector3(0,.9f,.75f));
                d.Muzzle.SetPositionAndRotation(pivot+axis*1.9f,Quaternion.LookRotation(axis));
            }
            if(!tap||d.Slot!=2||b.Direct||b.QueuedPoint||!CanEmit(m,d,b))return;
            RequestShot(m,d,b);
        }

        internal static void Write(BinaryWriter w,Member m)
        {
            var b=For(m);
            if(b==null)return;
            w.Write((byte)((b.Spent?1:0)|(b.Working?2:0)|(b.Deployed?4:0)|(b.Kind<<3)|(b.LastKind<<5)|(b.QueuedPoint?128:0)));
            w.Write(b.Stage);w.Write(b.Progress);w.Write(b.Serial);w.Write(VcsCannonCrew.Pack(m));
        }
        internal static void Sync(Member m,byte[] buf)
        {
            if(!Is(m)||m.Owner.Server||buf.Length!=77||buf[71]>7)return;
            byte f=buf[70];
            var b=Get(m);
            bool before=b.Spent;
            b.Spent=(f&1)!=0;b.Working=(f&2)!=0;b.Deployed=(f&4)!=0;b.Kind=(byte)((f>>3)&3);
            b.LastKind=(byte)((f>>5)&3);b.QueuedPoint=(f&128)!=0;
            b.Stage=buf[71];b.Progress=buf[72];b.Serial=System.BitConverter.ToUInt16(buf,73);
            if(!before&&b.Spent)b.ShotAt=Time.time;
            VcsCannonCrew.Replica(m,System.BitConverter.ToUInt16(buf,75),b.Position);
        }
    }
}
