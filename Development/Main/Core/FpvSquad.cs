using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One finite magazine per squad. BattleSpace consumes the same stock and
    // inhibits automatic launches for as long as a player holds the team.
    internal sealed partial class FpvSquad
    {
        internal const string Key="FPV_TEAM";
        internal const string WingKey="LANCET_TEAM";
        internal static bool Supports(string key)=>key==Key||key==WingKey;
        internal static int MaxFor(string key)=>key==WingKey?2:key==Key?Capacity:0;
        internal bool Wing { get; }
        internal int Maximum { get; }
        internal const byte StateKind=60;
        internal const int Capacity=4;
        internal const float DispatchRange=7000,LinkRange=30000,Endurance=600;
        internal static Func<Squad,bool> Manual;
        static readonly List<FpvSquad> teams=new List<FpvSquad>();
        static readonly List<FpvSquad> flying=new List<FpvSquad>();
        static readonly System.Reflection.MethodInfo detonate=AccessTools.Method(typeof(Missile),"Detonate");
        static MissileDefinition payload;
        internal static bool Airborne=>flying.Count!=0;
        internal int Left;
        readonly Squad team;
        FactionHQ faction;
        Unit target;
        Collider surface;
        ReconDroneAirframe airframe;
        GlobalPosition position,aim;
        FpvPilot pilot;
        float retry,expires,updateAt,fixUntil,sendAt,receivedAt,ground;
        uint sequence;
        bool active;
        internal bool InFlight=>active;

        internal FpvSquad(Squad owner)
        {
            team=owner;
            Wing=owner.Spec.Key==WingKey;
            Maximum=MaxFor(owner.Spec.Key);
            Left=Maximum;
            retry=Time.time+8+owner.Vehicle.persistentID.Id%6;
            teams.Add(this);
        }

        internal void Dispose()
        {
            ClearFlight();
            teams.Remove(this);
            if(teams.Count==0){View.Clear();payload=null;}
        }

        internal static void CountInbound(FactionHQ hq,Action<uint> count)
        {
            foreach(var d in flying)
                if(d.faction==hq&&d.target)count(d.target.persistentID.Id);
        }

        internal static void Dispatch()
        {
            foreach(var d in teams)
                if(!d.active&&d.Left>0&&Time.time>=d.retry&&d.team&&!d.team.HoldFire)d.Consider();
        }

        void Consider()
        {
            var s=team;
            retry=Time.time+2.25f;
            if(!s||!s.Initialized||!s.Server||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||
               s.HoldFire||s.HasDestination||s.WalkingSpeed>.15f||s.AliveCount<1||
               s.ShelterSlots!=null||s.Passage!=null||s.Vehicle.HQ.Value is not FactionHQ hq||
               Manual?.Invoke(s)==true||!Spawner.i||detonate==null)return;
            if(!payload&&Encyclopedia.i)
                foreach(var def in Encyclopedia.i.missiles)
                    if(def&&def.jsonKey=="AGM1"){payload=def;break;}
            if(!payload)return;
            // Use the ordinary faction report cache and shared reservation budget.
            var unit=DroneDispatch.ForFpv(hq,s);
            if(!unit)return;
            var contact=DroneStrike.FindContact(unit);
            if(!contact)return;
            foreach(var m in s.Members)
            {
                if(!m.Part||m.Part.hitPoints<=0||m.Model.Dead||FieldOperators.Detached(m)||!m.Hitbox)continue;
                var origin=m.Hitbox.bounds.center+Vector3.up*(Wing?1.55f:1.35f);
                var rotation=FpvPilot.Facing(Wing,contact.bounds.center-origin);
                if(Wing)
                {
                    var forward=rotation*Vector3.forward;
                    var rear=origin-forward*.8f;
                    if(Physics.CheckSphere(rear,.50f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
                        Physics.SphereCast(rear,.50f,forward,out _,5.8f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))continue;
                }
                else if(Physics.CheckSphere(origin,.26f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
                    Physics.SphereCast(origin,.22f,Vector3.up,out _,6f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))continue;
                if(s.HoldFire||Manual?.Invoke(s)==true||Left<=0||active)return;
                airframe=ReconDroneAirframe.LaunchFpv(origin,rotation,hq,Wing);
                if(!airframe)return;
                target=unit;surface=contact;faction=hq;
                position=origin.ToGlobalPosition();aim=contact.bounds.center.ToGlobalPosition();
                pilot.Begin(Wing,rotation,airframe.Aircraft.persistentID.Id);
                airframe.PlaceFpv(position,pilot.Pose,pilot.Velocity,pilot.Motor);
                expires=Time.time+Endurance;fixUntil=Time.time+6f;updateAt=0;
                active=true;flying.Add(this);SetReserve(Left-1);return;
            }
        }

        static bool Valid(Squad s)=>s&&s.Vehicle&&!s.Vehicle.disabled&&s.Mode==SquadMode.Ground&&s.AliveCount>0;
        internal static void Tick()
        {
            if(teams.Count==0)return;
            if(!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)
            {
                while(flying.Count!=0)flying[flying.Count-1].ClearFlight();
                return;
            }
            for(int i=teams.Count-1;i>=0;i--)
            {
                if(i>=teams.Count)continue;
                var d=teams[i];
                if(!d.team||!d.team.Vehicle){d.Dispose();continue;}
                if(d.team.Server)
                {
                    if(d.active&&Time.deltaTime>0)d.Advance();
                    if((d.active||d.Left<d.Maximum||d.sequence!=0)&&Time.time>=d.sendAt)d.Publish(false);
                }
                else if(d.active&&Time.time-d.receivedAt>3f)d.ClearFlight();
                if(!d.active||!d.team.Server||!d.airframe)continue;
                d.airframe.PlaceFpv(d.position,d.pilot.Pose,d.pilot.Velocity,d.pilot.Motor);
            }
        }

        void Advance()
        {
            if(!airframe||!airframe.FpvOperational||!Valid(team)||team.HoldFire||!faction||team.Vehicle.HQ.Value!=faction||!target||target.disabled||
               target.HQ.Value==null||target.HQ.Value==faction||Time.time>=expires||Time.time>fixUntil)
            {End();return;}
            var at=position.ToLocalPosition();
            if(Time.time>=updateAt)
            {
                updateAt=Time.time+.2f;
                if(DroneStrike.ReportedTarget(faction,target.persistentID.Id)==target)
                {
                    if(!surface||!surface.enabled)surface=DroneStrike.FindContact(target);
                    if(!surface){End();return;}
                    aim=surface.bounds.center.ToGlobalPosition();fixUntil=Time.time+6f;
                }
                var ahead=Vector3.ProjectOnPlane(aim.ToLocalPosition()-at,Vector3.up).normalized;
                ground=Mathf.Max(ReconDrones.Terrain(at),ReconDrones.Terrain(at+ahead*50),ReconDrones.Terrain(at+ahead*110));
            }
            Vector3 motion=pilot.Move(at,aim.ToLocalPosition(),ground,Mathf.Min(.2f,Time.deltaTime));
            var next=position+motion;
            if(!ReconDrones.ValidPoint(next)||(next-team.Vehicle.GlobalPosition()).sqrMagnitude>LinkRange*LinkRange)
            {End();return;}
            if(airframe.FpvContact(at,motion,out var hit))
            {
                var contact=WalkSurface.Owner(hit.collider);
                bool hitTarget=contact==target&&(position-team.Vehicle.GlobalPosition()).sqrMagnitude>36;
                End();
                if(!hitTarget||!payload||!Spawner.i)return;
                var round=Spawner.i.SpawnMissile(payload,hit.point,Quaternion.LookRotation(motion),Vector3.zero,contact,team.Vehicle);
                if(!round)return;
                round.Arm();
                detonate.Invoke(round,new object[]{hit.normal,true,hit.collider.gameObject.layer==PhysicsLayers.Statics});
                return;
            }
            position=next;
        }

        void ClearFlight()
        {
            if(active)flying.Remove(this);
            active=false;surface=null;target=null;faction=null;
            ReconDroneAirframe.RetireFpv(ref airframe);
        }
        void End()
        {
            ClearFlight();retry=Time.time+10f;Publish(true);
        }

        void Publish(bool edge)
        {
            // Mirage owns the aircraft pose. Teammates need just a stock and
            // status heartbeat for late join, plus reliable launch/end edges.
            sendAt=Time.time+(active?.75f:Left<Maximum?4f:20f);
            if(!SquadNet.HasRemotePeers||!team||!team.Vehicle)return;
            var hq=team.Vehicle.NetworkHQ;
            if(!hq)return;
            using var stream=new MemoryStream(14);
            using var w=new BinaryWriter(stream);
            w.Write(team.Vehicle.persistentID.Id);w.Write(team.Vehicle.NetId);
            w.Write(++sequence);w.Write((byte)Left);w.Write(active);
            var packet=new InfantryPacket{Kind=StateKind,Data=stream.ToArray()};
            SquadNet.ForConnected((peer,p)=>{
                if(!p||p.HQ!=hq||!SquadNet.VisibleTo(peer,team.Vehicle))return;
                try{peer.Send(packet,edge?Channel.Reliable:Channel.Unreliable);}
                catch(InvalidOperationException){}
            });
        }
        internal static void Receive(byte[] b)
        {
            // Also accept the old 38-byte flying packet, ignoring its pose.
            if(b==null||b.Length<14||b[12]>Capacity||b[13]>1||b.Length!=14&&(b[13]!=1||b.Length!=38))return;
            if(!new PersistentID{Id=BitConverter.ToUInt32(b,0)}.TryGetUnit(out var unit)||!unit||
                unit.NetId!=BitConverter.ToUInt32(b,4)||!unit.TryGetComponent<Squad>(out var s)||s.Server||s.Fpv==null)return;
            var d=s.Fpv;
            if(b[12]>d.Maximum)return;
            uint n=BitConverter.ToUInt32(b,8);
            if(d.sequence!=0&&unchecked((int)(n-d.sequence))<=0)return;
            d.sequence=n;d.Left=b[12];d.receivedAt=Time.time;
            if(d.Stock)d.Stock.Refresh();
            if(b[13]==0){d.ClearFlight();return;}
            if(!d.active){d.active=true;flying.Add(d);}
        }
    }
}
