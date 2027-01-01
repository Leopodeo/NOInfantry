using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Observe the actual projectile, including the stock non-guided mortar setting.
    // No target coordinates, combat logic, client spawns or map-wide unit scans.
    [HarmonyPatch]
    internal static class VcsShellTracks
    {
        internal const byte Report=181;
        const int PerPacket=36;
        struct Shot
        {
            internal Unit Origin;
            internal Missile Shell;
            internal BulletSim.Bullet Bullet;
            internal uint Id;
            internal bool Valid=>Origin&&!Origin.disabled&&(Bullet!=null?
                Bullet.active&&!Bullet.impacted:Shell&&!Shell.disabled&&Shell.owner==Origin);
            internal Fix Read()
            {
                if(Bullet!=null)return new Fix{Id=Id,At=Bullet.position,Speed=Bullet.velocity};
                return new Fix{Id=Id,At=Shell.transform.position.ToGlobalPosition(),
                    Speed=Shell.rb?Shell.rb.linearVelocity:Vector3.zero};
            }
        }
        internal struct Fix
        {
            internal uint Id;
            internal GlobalPosition At;
            internal Vector3 Speed;
            internal float TimeAt;
        }
        static readonly List<Shot> shots=new();
        static readonly List<Fix> host=new(),remote=new();
        static Unit active;
        static uint lease,last,serial;
        static int cleaned=-1;
        static float emptyUntil;

        internal static void Clear()
        {
            shots.Clear();host.Clear();remote.Clear();
            active=null;last=lease=serial=0;cleaned=-1;emptyUntil=0;
        }
        static void Prune()
        {
            if(cleaned==Time.frameCount)return;
            cleaned=Time.frameCount;
            for(int i=shots.Count-1;i>=0;i--)
                if(!shots[i].Valid){shots.RemoveAt(i);emptyUntil=Time.unscaledTime+.38f;}
        }
        static bool Artillery(Unit u)=>u is GroundVehicle v&&v.definition is VehicleDefinition hull&&
            (hull.vehicleType==VehicleType.ART||v.GetComponent<MobileArtilleryAI>());

        [HarmonyPostfix,HarmonyPatch(typeof(IndirectFire),nameof(IndirectFire.Spawned))]
        static void Fire(Missile __0,Unit __1)
        {
            if(!__1||!__1.IsServer||!__0||(!InfantryProjectiles.IndirectShell(__0.definition)&&!Artillery(__1)))return;
            Prune();
            shots.Add(new Shot{Id=++serial,Origin=__1,Shell=__0});
        }

        // A non-guided shell is a live BulletSim entry. Record its list index
        // before AddBullet, then pick up only the object actually appended.
        // Zero state also covers native shots vetoed by another prefix.
        [HarmonyPatch(typeof(BulletSim),"AddBullet")]
        static class Sampling
        {
            static void Prefix(Gun ___gun,bool ___visualOnly,List<BulletSim.Bullet> ___bullets,out int __state)
            {
                __state=0;
                if(___visualOnly||!___gun||!(___gun.attachedUnit is GroundVehicle source)||!source.IsServer||
                    !(source.definition is VehicleDefinition hull))return;
                if(hull.vehicleType==(VehicleType)Catalog.Category)
                {
                    if(InfantryTurretIndex.Shooter(___gun)?.Role!=Role.Mortar)return;
                }
                else if(hull.vehicleType!=VehicleType.ART&&!source.TryGetComponent<MobileArtilleryAI>(out _))return;
                __state=1+(___bullets?.Count??0);
            }
            static void Postfix(Gun ___gun,List<BulletSim.Bullet> ___bullets,int __state)
            {
                if(__state==0||___bullets==null||__state>___bullets.Count||!___gun)return;
                var bullet=___bullets[__state-1];
                if(bullet==null||!bullet.active||bullet.impacted)return;
                Prune();
                shots.Add(new Shot{Id=++serial,Origin=___gun.attachedUnit,Bullet=bullet});
            }
        }
        internal static Unit Gun(Member m)
        {
            if(m==null||!m.Owner)return null;
            var field=FieldOperators.For(m)?.Field;
            if(field)return field.Kind==3?field.Vehicle:null;
            return m.Role==Role.Mortar?m.Owner.Vehicle:null;
        }
        internal static List<Fix> Read(Unit gun,uint token)
        {
            host.Clear();
            if(!gun||gun.disabled)return host;
            if(gun.IsServer)
            {
                Prune();
                foreach(var s in shots)if(s.Origin==gun&&s.Valid)host.Add(s.Read());
                return host;
            }
            if(token==0||lease!=token||active!=gun)return host;
            for(int i=remote.Count-1;i>=0;i--)
            {
                var t=remote[i];float age=Time.unscaledTime-t.TimeAt;
                if(age>.42f){remote.RemoveAt(i);continue;}
                t.At+=t.Speed*Mathf.Min(.155f,age)*Time.timeScale;
                host.Add(t);
            }
            return host;
        }

        // Only the owning station receives data. The lease token and both
        // unit IDs scope delayed packets to the correct gun even after reuse.
        internal static void Send(INetworkPlayer peer,uint token,uint frame,Unit gun)
        {
            if(peer==null||!gun||!gun.IsServer||(frame&1)!=0||
                shots.Count==0&&Time.unscaledTime>emptyUntil||!SquadNet.VisibleTo(peer,gun))return;
            var data=Read(gun,token);
            if(data.Count==0&&Time.unscaledTime>emptyUntil)return;
            for(int offset=0;offset==0||offset<data.Count;offset+=PerPacket)
            {
                int n=Mathf.Min(PerPacket,data.Count-offset);
                using var buffer=new MemoryStream(17+n*28);
                using var w=new BinaryWriter(buffer);
                w.Write(token);w.Write(frame);w.Write(gun.persistentID.Id);w.Write(gun.NetId);w.Write((byte)n);
                for(int i=0;i<n;i++)
                {
                    var p=data[offset+i];
                    w.Write(p.Id);w.Write(p.At.x);w.Write(p.At.y);w.Write(p.At.z);
                    w.Write(p.Speed.x);w.Write(p.Speed.y);w.Write(p.Speed.z);
                }
                try{peer.Send(new InfantryPacket{Kind=Report,Data=buffer.ToArray()},Channel.Unreliable);}
                catch(InvalidOperationException){return;}
            }
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length<17||data[16]>PerPacket||data.Length!=17+28*data[16])return;
            uint token=BitConverter.ToUInt32(data,0),frame=BitConverter.ToUInt32(data,4);
            var team=VcsLink.Local;int i=VcsLink.Index;
            var gun=VcsVehicle.ShellSource(token);
            if(!gun&&team&&VcsLink.Assignment(team)==token&&(uint)i<team.Members.Length)gun=Gun(team.Members[i]);
            if(!gun||gun.disabled||gun.IsServer||token==0||gun.persistentID.Id!=BitConverter.ToUInt32(data,8)||
                gun.NetId!=BitConverter.ToUInt32(data,12))return;
            if(lease!=token||active!=gun){active=gun;lease=token;last=0;remote.Clear();}
            if(last!=0&&unchecked((int)(frame-last))<0)return;
            if(frame!=last)
            {
                // All packets in a split volley share a frame number.
                remote.Clear();last=frame;
            }
            for(int row=0;row<data[16];row++)
            {
                int p=17+row*28;
                var f=new Fix{Id=BitConverter.ToUInt32(data,p),TimeAt=Time.unscaledTime,
                    At=new GlobalPosition(BitConverter.ToSingle(data,p+4),BitConverter.ToSingle(data,p+8),BitConverter.ToSingle(data,p+12)),
                    Speed=new Vector3(BitConverter.ToSingle(data,p+16),BitConverter.ToSingle(data,p+20),BitConverter.ToSingle(data,p+24))};
                if(!(Mathf.Abs(f.At.x)<1e7f&&Mathf.Abs(f.At.y)<1e7f&&Mathf.Abs(f.At.z)<1e7f&&f.Speed.sqrMagnitude<1e10f))continue;
                int j=0;for(;j<remote.Count;j++)if(remote[j].Id==f.Id)break;
                if(j==remote.Count)remote.Add(f);else remote[j]=f;
            }
        }
    }

    internal static partial class VcsVehicle
    {
        internal static Unit ShellSource(uint token)=>mine!=null&&mine.Token==token&&ArtilleryDesk?mine.Unit:null;
        static void PlotRounds()
        {
            if(!ArtilleryDesk)return;
            var rounds=VcsShellTracks.Read(mine.Unit,mine.Token);
            foreach(var r in rounds)
            {
                var p=ToChart(r.At.ToLocalPosition());
                if(p.x<chart.x+10||p.y<chart.y+10||p.x>chart.xMax-10||p.y>chart.yMax-10)continue;
                var back=new Vector2(-r.Speed.x,r.Speed.z).normalized;
                for(int j=2;j<=6;j++)
                {
                    var q=p+back*(j*2);
                    if(q.x<=chart.x+2||q.y<=chart.y+2||q.x>=chart.xMax-2||q.y>=chart.yMax-2)break;
                    Tile(q.x-1,q.y-1,2,2,deckOrange);
                }
                Tile(p.x-4,p.y-4,8,8,deckInk);
                Tile(p.x-3,p.y-3,6,6,deckOrange);
                Tile(p.x-2,p.y-2,4,4,deckWhite);
            }
        }
    }
}
