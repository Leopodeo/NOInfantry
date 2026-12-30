using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    // This is a closure interlock on the existing crew weapon. A feed does
    // not have its own ammo count. The native weapon retains its magazines,
    // firing interval and its supply-truck accounting.
    internal static class VcsDirect
    {
        internal sealed class Feed
        {
            internal ushort Serial;
            internal bool Open,Deployed,Exhausted,Changed,SeenShot,Waiting;
            internal byte Stage,Progress,Kind;
            internal int Prior,Loaded;
            internal float Motion;
            internal uint FieldId;
            internal Weapon Weapon;
            // Closed feeds have no stroke. Reuse that byte for remaining
            // firing interval in tenths, without growing the lease packet.
            internal float Recovery=>!Open&&Waiting?Progress*.1f:0;
            internal bool Ready=>Deployed&&!Open&&!Waiting&&!Exhausted;
            internal void Next()
            {
                Serial=NextSerial();
                Stage=Progress=0;Motion=0;
            }
            internal void Write(BinaryWriter w)
            {
                w.Write(Serial);w.Write(Stage);w.Write(Progress);
                w.Write((byte)((Open?1:0)|(Deployed?2:0)|(Exhausted?4:0)|(Changed?8:0)|
                    (Waiting?16:0)|(Kind<<5)));
                w.Write(FieldId);
            }
        }
        static readonly ConditionalWeakTable<Member,Feed> feeds=new();
        static ushort serial;
        static ushort NextSerial(){if(++serial==0)serial=1;return serial;}
        internal static Feed For(Member m)=>m!=null&&feeds.TryGetValue(m,out var b)?b:null;
        internal static void Release(Member m)
        {
            if(m==null)return;
            feeds.Remove(m);VcsDirectLoad.Release(m);
        }
        internal static bool Resolve(Member m,byte slot,out FieldWeapon field,out int kind)
        {
            field=null;kind=-1;
            if(m==null||!m.Owner||slot!=2||m.Model==null||m.Model.Dead||!m.Part||m.Part.hitPoints<=0||
                m.Owner.Mode!=SquadMode.Ground||VcsMedical.Down(m))return false;
            var a=FieldOperators.For(m);
            if(a!=null)
            {
                if(!a.Ready||a.Slot!=0||a.Returning||!a.Field||!a.Field.Vehicle||a.Field.Vehicle.disabled||
                    !a.Field.Turret||!a.Field.Armament||a.Field.Kind<0||a.Field.Kind>2&&!VcsRecoilless.Is(a.Field)||
                    a.Field.Vehicle.HQ.Value!=m.Owner.Vehicle.HQ.Value)return false;
                field=a.Field;kind=VcsRecoilless.Is(field)?VcsRecoilless.FeedKind:field.Kind;return true;
            }
            if(m.Role!=Role.MachineGun||!Emplacements.CrewServed(m.Owner,m)||!m.Weapon)return false;
            kind=VcsRecoilless.Gunner(m)?VcsRecoilless.FeedKind:AirDefense.HasCannon(m.Owner.Spec,m.Role)?0:4;return true;
        }
        internal static bool CanInput(Member m,byte slot)=>Resolve(m,slot,out _,out _);
        internal static uint Id(FieldWeapon f)=>f?f.Vehicle.persistentID.Id:0;
        internal static bool Valid(byte[] b)
        {
            if(b.Length!=79||System.BitConverter.ToUInt16(b,70)==0||b[72]>4)return false;
            int k=b[74]>>5;
            return k==0||k==1||k==2||k==4||k==VcsRecoilless.FeedKind;
        }
        internal static void Sync(Member m,byte[] buf)
        {
            if(m==null||m.Owner.Server||!Valid(buf))return;
            var b=feeds.GetValue(m,_=>new Feed());
            b.Serial=System.BitConverter.ToUInt16(buf,70);
            b.Stage=buf[72];b.Progress=buf[73];
            int f=buf[74];
            b.Open=(f&1)!=0;b.Deployed=(f&2)!=0;b.Exhausted=(f&4)!=0;
            b.Changed=(f&8)!=0;b.Waiting=(f&16)!=0;b.Kind=(byte)(f>>5);
            b.FieldId=System.BitConverter.ToUInt32(buf,75);
        }
        internal static bool Locks(Member m)=>For(m) is Feed b&&b.Open;
        static void Open(Feed b)
        {
            b.Next();b.Open=true;
            if(b.Weapon is Gun gun)CombatSafety.ReleaseTrigger(gun);
        }
        static void Close(Feed b)
        {
            if(!b.Deployed||b.Exhausted||b.Weapon is Gun gun&&!VcsSupply.FinishManualLoad(gun))return;
            b.Next();b.Open=false;b.SeenShot=b.Changed=false;
        }
        static void Work(VcsMotor.Drive d,Feed b,float dt)
        {
            var input=d.Input;
            if(b.Open&&b.Stage==4){Close(b);return;}
            if(!b.Deployed||b.Exhausted||input.Handle<1||input.Handle>4||input.Handle!=b.Stage+1||
                input.Breech!=b.Serial||input.Fire||input.X!=0||input.Y!=0||input.Sprint||dt<=0)return;
            // A partial belt can be inspected and re-seated. It remains the
            // very same belt and retains every remaining round. Only opening
            // the mechanism commits the player to finishing this interaction.
            if(!b.Open)
            {
                if(!b.Changed||input.Stroke==0||b.Kind==2)return;
                b.Open=true;
                if(b.Weapon is Gun gun)CombatSafety.ReleaseTrigger(gun);
            }
            float duration=b.Stage==1?.34f:b.Stage==2?.29f:.19f;
            b.Motion=Mathf.MoveTowards(b.Motion,input.Stroke/255f,Mathf.Min(.075f,dt)/duration);
            b.Progress=(byte)Mathf.RoundToInt(b.Motion*255);
            if(input.Stroke==255&&b.Motion>=.999f)
            {
                ++b.Stage;b.Progress=0;b.Motion=0;
                if(b.Stage==4)Close(b);
            }
        }
        // Called once per authoritative lease step before a trigger reaches
        // either the squad weapon or the assigned field mount.
        internal static bool Tick(Member m,VcsMotor.Drive d,float dt)
        {
            if(!Resolve(m,d.Slot,out var field,out int kind))
            {
                // Preserve opened covers across changing equipment. Changing
                // to a different gun or ending the lease releases the old one.
                if(d.Slot!=2&&For(m) is Feed paused){paused.Deployed=false;return false;}
                if(For(m)!=null)Release(m);
                return false;
            }
            var w=field?field.Armament:m.Weapon;
            var id=Id(field);
            var b=feeds.GetValue(m,_=>new Feed());
            int loaded=Mathf.Max(0,w is Gun belt?F.Get<int>(belt,"bulletsLoaded"):w.GetAmmoLoaded());
            int total=w is Gun g?SquadSupply.GunAmmo(g):ShortAT.Remaining(w);
            bool gunCycle=w is Gun cycling&&F.Get<float>(cycling,"timeUntilReload")>0;
            bool waiting=gunCycle||w.GetReloadProgress()>0||loaded==0;
            if(b.Weapon!=w||b.FieldId!=id)
            {
                b.FieldId=id;b.Weapon=w;b.Kind=(byte)kind;b.Prior=d.Shots;b.Loaded=loaded;
                b.Open=b.SeenShot=false;b.Next();
                b.Changed=w is Gun partial&&loaded>0&&loaded<F.Get<int>(partial,"magazineCapacity");
            }
            b.Deployed=field?field.Vehicle.IsServer&&field.CanFire&&d.Mount==field:
                m.Owner.DugIn&&!m.Owner.HasDestination&&m.Owner.WalkingSpeed<=.02f&&
                d.Velocity.sqrMagnitude<=.015f&&Time.time>=d.SteadyAt;
            int shots=unchecked(d.Shots-b.Prior);
            bool shot=shots>0,wasEmpty=b.Exhausted;
            b.Exhausted=total<=0;b.Waiting=waiting;
            if(shot){b.SeenShot=true;b.Changed=true;}
            // The native reload may finish while the map is open. Remember
            // the empty-to-loaded boundary even if one frame spans both.
            if(!b.Open&&!b.Exhausted&&b.SeenShot&&
                VcsFeedRules.NeedsService(kind==2,shots,b.Loaded,loaded,gunCycle,wasEmpty))
            {
                Open(b);b.SeenShot=false;
            }
            b.Prior=d.Shots;b.Loaded=loaded;
            Work(d,b,dt);
            if(!b.Open)
            {
                float remaining=!b.Exhausted&&!waiting&&(kind==2||kind==VcsRecoilless.FeedKind)?
                    VcsSupply.Recovery(w):0;
                b.Progress=(byte)Mathf.Min(255,Mathf.CeilToInt(remaining*10));
                b.Waiting|=remaining>0;
            }
            bool block=b.Open||d.Input.Handle>0;
            if(block)
            {
                d.Input.Fire=d.Input.Reload=false;d.PressUntil=0;
                if(d.Pulling&&d.Gun)CombatSafety.ReleaseTrigger(d.Gun);
                d.Pulling=false;
            }
            return true;
        }
    }
}
