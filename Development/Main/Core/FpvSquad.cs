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
        internal const byte StateKind=60;
        internal const int Capacity=4;
        internal const float DispatchRange=7000,LinkRange=30000,Endurance=600;
        internal static Func<Squad,bool> Manual;
        static readonly List<FpvSquad> teams=new List<FpvSquad>();
        static readonly List<FpvSquad> flying=new List<FpvSquad>();
        static readonly System.Reflection.MethodInfo detonate=AccessTools.Method(typeof(Missile),"Detonate");
        static MissileDefinition payload;
        internal static bool Airborne=>flying.Count!=0;
        internal int Left=Capacity;
        readonly Squad team;
        FactionHQ faction;
        Unit target;
        Collider surface;
        View model;
        GlobalPosition position,aim;
        Vector3 velocity,correction;
        float retry,expires,updateAt,fixUntil,sendAt,receivedAt,ground;
        uint sequence;
        bool active;
        internal bool InFlight=>active;

        internal FpvSquad(Squad owner)
        {
            team=owner;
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
                if(!d.active&&d.Left>0&&Time.time>=d.retry)d.Consider();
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
            var unit=DroneDispatch.ForFpv(hq,s.Vehicle.GlobalPosition());
            if(!unit)return;
            var contact=DroneStrike.FindContact(unit);
            if(!contact)return;
            foreach(var m in s.Members)
            {
                if(!m.Part||m.Part.hitPoints<=0||m.Model.Dead||FieldOperators.Detached(m)||!m.Hitbox)continue;
                var origin=m.Hitbox.bounds.center+Vector3.up*1.35f;
                if(Physics.CheckSphere(origin,.26f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
                    Physics.SphereCast(origin,.22f,Vector3.up,out _,6f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))continue;
                target=unit;surface=contact;faction=hq;
                position=origin.ToGlobalPosition();aim=contact.bounds.center.ToGlobalPosition();
                velocity=Vector3.up*5f;
                expires=Time.time+Endurance;fixUntil=Time.time+6f;updateAt=0;
                active=true;Left--;flying.Add(this);Publish(true);return;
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
                    if(d.Left<Capacity&&Time.time>=d.sendAt)d.Publish(false);
                }
                else if(d.active)
                {
                    float lag=Time.time-d.receivedAt;
                    if(lag>3)d.ClearFlight();
                    else if(lag<.25f)
                    {
                        var adjust=d.correction*(1-Mathf.Exp(-20*Time.deltaTime));
                        d.position+=d.velocity*Time.deltaTime+adjust;d.correction-=adjust;
                    }
                }
                if(!d.active||GameManager.IsHeadless||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)continue;
                var flat=Vector3.ProjectOnPlane(d.velocity,Vector3.up);
                var rotation=flat.sqrMagnitude<.01f?Quaternion.identity:Quaternion.LookRotation(flat)*Quaternion.Euler(24,0,0);
                if(d.model==null)d.model=new View();
                d.model.Update(d.position,rotation,22,false);
            }
        }

        void Advance()
        {
            if(!Valid(team)||team.HoldFire||!faction||team.Vehicle.HQ.Value!=faction||!target||target.disabled||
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
            var destination=aim.ToLocalPosition();
            var offset=Vector3.ProjectOnPlane(destination-at,Vector3.up);
            float distance=offset.magnitude;
            float dt=Mathf.Min(.2f,Time.deltaTime);
            // Follow the game terrain until entering the final approach.
            Vector3 desired;
            if(distance>120)
            {
                float vertical=Mathf.Clamp(ground+42-at.y,-22,27);
                float forward=Mathf.Lerp(52,4,Mathf.Clamp01((ground+30-at.y)/30f));
                desired=offset.normalized*forward+Vector3.up*vertical;
            }
            else desired=(destination-at).normalized*46;
            velocity=Vector3.MoveTowards(velocity,desired,dt*(distance>120?26:92));
            Vector3 motion=velocity*dt;
            var next=position+motion;
            if(!ReconDrones.ValidPoint(next)||(next-team.Vehicle.GlobalPosition()).sqrMagnitude>LinkRange*LinkRange)
            {End();return;}
            if(motion.sqrMagnitude>.000001f&&Physics.SphereCast(at,.135f,motion.normalized,out var hit,
                motion.magnitude,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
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

        internal static void Intercept(Vector3 from,Vector3 to)
        {
            var segment=to-from;
            float length=segment.sqrMagnitude;
            if(length<.000001f)return;
            for(int i=flying.Count-1;i>=0;i--)
            {
                var d=flying[i];
                if(!d.team||!d.team.Server)continue;
                var delta=d.position.ToLocalPosition()-from;
                var nearest=segment*Mathf.Clamp01(Vector3.Dot(delta,segment)/length);
                if((delta-nearest).sqrMagnitude<.21f*.21f){d.End();return;}
            }
        }

        void ClearFlight()
        {
            if(active)flying.Remove(this);
            active=false;surface=null;target=null;faction=null;model?.Dispose();model=null;
        }
        void End()
        {
            ClearFlight();retry=Time.time+10f;Publish(true);
        }

        void Publish(bool edge)
        {
            sendAt=Time.time+(active?.1f:4f);
            if(!SquadNet.HasRemotePeers||!team||!team.Vehicle)return;
            using var stream=new MemoryStream(38);
            using var w=new BinaryWriter(stream);
            w.Write(team.Vehicle.persistentID.Id);w.Write(team.Vehicle.NetId);
            w.Write(++sequence);w.Write((byte)Left);w.Write(active);
            if(active)
            {
                w.Write(position.x);w.Write(position.y);w.Write(position.z);
                w.Write(velocity.x);w.Write(velocity.y);w.Write(velocity.z);
            }
            var packet=new InfantryPacket{Kind=StateKind,Data=stream.ToArray()};
            SquadNet.ForConnected((peer,p)=>{
                if(!SquadNet.VisibleTo(peer,team.Vehicle))return;
                try{peer.Send(packet,edge?Channel.Reliable:Channel.Unreliable);}
                catch(InvalidOperationException){}
            });
        }
        internal static void Receive(byte[] b)
        {
            if(b==null||b.Length<14||b[12]>Capacity||b[13]>1||b.Length!=(b[13]==1?38:14))return;
            if(!new PersistentID{Id=BitConverter.ToUInt32(b,0)}.TryGetUnit(out var unit)||!unit||
                unit.NetId!=BitConverter.ToUInt32(b,4)||!unit.TryGetComponent<Squad>(out var s)||s.Server||s.Fpv==null)return;
            var d=s.Fpv;
            uint n=BitConverter.ToUInt32(b,8);
            if(d.sequence!=0&&unchecked((int)(n-d.sequence))<=0)return;
            d.sequence=n;d.Left=Mathf.Min(d.Left,b[12]);d.receivedAt=Time.time;
            if(b[13]==0){d.ClearFlight();return;}
            var point=new GlobalPosition(BitConverter.ToSingle(b,14),BitConverter.ToSingle(b,18),BitConverter.ToSingle(b,22));
            d.velocity=new Vector3(BitConverter.ToSingle(b,26),BitConverter.ToSingle(b,30),BitConverter.ToSingle(b,34));
            d.correction=point-d.position;
            if(!d.active||d.correction.sqrMagnitude>144){d.position=point;d.correction=Vector3.zero;}
            if(!d.active){d.active=true;flying.Add(d);}
        }
    }
}
