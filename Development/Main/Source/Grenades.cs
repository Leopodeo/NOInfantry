using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using NuclearOption.Networking;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static partial class VcsGrenades
    {
        internal const byte Report=88;
        const float Step=.02f;
        sealed class Pouch
        {
            internal int Frag,Smoke;
            internal float Next;
        }
        sealed class Throw
        {
            internal uint Id;
            internal GlobalPosition Position;
            internal Vector3 Velocity;
            internal PersistentID Source;
            internal Player Player;
            internal Squad Auto;
            internal FactionHQ Side;
            internal GameObject Model;
            internal float Fuse,Last;
            internal bool Smoke,Local,Grounded;
        }
        static readonly List<Throw> flying=new();
        static ConditionalWeakTable<Member,Pouch> bags=new();
        static uint sequence;
        internal static SmokeTint Tint {get;private set;}=SmokeTint.Gray;
        internal static void CycleSmoke()=>Tint=VcsGrenadeRules.NextTint(Tint);
        static float start,release=-10,lockout;
        internal static bool Charging{get;private set;}
        internal static float Power=>Mathf.Clamp01((Time.time-start)/.9f);
        internal static bool ReturnAfterThrow=>release>=0f&&Time.time-release>=.58f;
        internal static float Thrown=>Mathf.Clamp01((Time.time-release)/.56f);
        static bool Render=>!GameManager.IsHeadless&&SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
        static Pouch Issue(Member m)
        {
            string key=m.Owner.Spec.Key;
            bool assault=key=="ASSAULT_SQUAD"||key=="MOTORBIKE"||key=="MOTORBIKE_4"||key=="CSAR_SF";
            int frag=VcsGrenadeRules.Frags(assault,m.Role==Role.Grenadier,m.Role==Role.AntiTank||m.Role==Role.Demolition);
            return new Pouch{Frag=frag,Smoke=VcsGrenadeRules.Screens(assault,m.Role==Role.Recon,m.Role==Role.Grenadier)};
        }
        static Pouch Bag(Member m)=>bags.GetValue(m,Issue);
        internal static int Count(Member m,int slot)=>slot==6?Bag(m).Frag:Bag(m).Smoke;
        internal static void Sync(Member m,int frag,int screen)
        {
            if(m==null||!m.Owner||m.Owner.Server)return;
            var bag=Bag(m);bag.Frag=frag;bag.Smoke=screen;
        }
        internal static void ResetInput(){Charging=false;release=-10;lockout=0;}
        internal static void Inputs(Squad s,Member m,bool ready)
        {
            // Movement and sprint changes do not return a prepared grenade to the pouch.
            if(!ready||Time.time<lockout||Input.GetKeyDown(KeyCode.X)){Charging=false;return;}
            bool quick=Input.GetMouseButtonDown(1)||VcsPad.AimDown;
            // A second device or a quick throw while aiming must not
            // restart the pull animation, power meter or pin sound.
            if(!Charging&&(Input.GetMouseButtonDown(0)||VcsPad.FireDown||quick))
            {
                if(Count(m,VcsKit.Slot)<=0){Vcs.Notify("No grenades left in this pouch");VcsAudio.Cue(3);return;}
                start=Time.time;Charging=true;VcsSoundPack.Play("GrenadePin",Recording.Latch,.42f,0,1.33f);
            }
            if(!Charging)return;
            if(quick||Input.GetMouseButtonUp(0)||VcsPad.FireUp)
            {
                int power=quick?101:Mathf.RoundToInt(Power*100);
                Charging=false;release=Time.time;lockout=release+.8f;
                VcsTools.Throw(s,VcsKit.Slot,power);VcsSoundPack.Play("Throw",Recording.Cloth,.83f,0,.92f);
            }
            else if(!Input.GetMouseButton(0)&&!VcsPad.Fire)Charging=false;
        }

        static bool LaunchLine(Vector3 eye,float yaw,float pitch,int power,out Vector3 from,out Vector3 velocity)
        {
            var axis=Quaternion.Euler(pitch,yaw,0);
            from=eye+axis*new Vector3(.13f,-.1f,.43f);
            float loft=power==101?9:14;
            velocity=Quaternion.Euler(Mathf.Clamp(pitch-loft,-87,82),yaw,0)*Vector3.forward*
                (power==101?6.8f:Mathf.Lerp(12f,22f,power*.01f));
            return !Physics.SphereCast(eye,.055f,(from-eye).normalized,out _,Vector3.Distance(eye,from),
                ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
        }
        internal static string Launch(Player p,Member m,VcsMotor.Drive d,int power,SmokeTint tint,out int sent)
        {
            sent=0;
            var bag=Bag(m);bool screen=d.Slot==7;
            if(Time.time<bag.Next||FieldOperators.Detached(m))return "Cannot throw yet";
            if(Count(m,d.Slot)<=0)return "Pouch empty";
            var eye=m.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low);
            eye+=VcsLean.Offset(eye,d.Input.Yaw,d.Input.Lean);
            if(!LaunchLine(eye,d.Input.Yaw,d.Input.Pitch,power,out var from,out var velocity))
                return "Throw obstructed";
            if(screen)bag.Smoke--;else bag.Frag--;
            bag.Next=Time.time+.8f;
            var t=new Throw{Id=VcsGrenadeRules.NextReport(ref sequence,tint),Source=m.Owner.Vehicle.persistentID,Player=p,Smoke=screen,
                Local=true,Position=from.ToGlobalPosition(),Velocity=velocity};
            Spawn(t);Broadcast(t,false);
            sent=1;
            return (screen?"Smoke out":"Frag out")+"   /   "+Count(m,d.Slot)+" left";
        }
        static void Spawn(Throw t)
        {
            t.Last=Time.time;t.Fuse=t.Last+(t.Smoke?1.85f:VcsGrenadeRules.FragFuse);
            flying.Add(t);
            if(Render)
            {
                t.Model=new GameObject("VCS / airborne grenade");
                t.Model.transform.position=t.Position.ToLocalPosition();
                t.Model.AddComponent<MeshFilter>().sharedMesh=VcsFieldWeapons.Grenade(t.Smoke);
                t.Model.AddComponent<MeshRenderer>().sharedMaterial=VcsFieldWeapons.HandMaterial;
            }
        }
        static void Drop(Throw t)
        {
            if(!t.Model)return;
            Object.Destroy(t.Model.GetComponent<MeshFilter>().sharedMesh);Object.Destroy(t.Model);
        }
        // Both views use the same release point and swept path. Smoke is
        // evaluated separately and never inserts a solid collider into the world.
        static bool Advance(ref Vector3 at,ref Vector3 velocity,float dt)
        {
            velocity+=Physics.gravity*dt;
            float length=velocity.magnitude*dt;
            if(length>.00001f&&Physics.SphereCast(at,.046f,velocity.normalized,out var hit,length,
                ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
            {
                at+=velocity.normalized*hit.distance+hit.normal*.007f;
                velocity=Vector3.Reflect(velocity,hit.normal)*.39f;
                if(hit.normal.y>.65f&&velocity.sqrMagnitude<.35f)velocity=Vector3.zero;
                return true;
            }
            at+=velocity*dt;return false;
        }
        internal static void Preview(Member m,float width,float height)
        {
            var cam=VcsView.Camera;if(!cam)return;
            if(!LaunchLine(cam.transform.position,Vcs.Yaw,Vcs.Pitch,Mathf.RoundToInt(Power*100),out var pos,out var vel))return;
            var old=GUI.color;
            for(int i=1;i<=145;i++)
            {
                bool hit=Advance(ref pos,ref vel,Step);
                if(hit||i%6==0)
                {
                    var screen=cam.WorldToViewportPoint(pos);
                    if(screen.z>.3f)
                    {
                        float size=hit?7:3;
                        GUI.color=hit?new Color32(255,195,84,255):new Color32(148,255,225,222);
                        GUI.DrawTexture(new Rect(screen.x*width-size/2,(1-screen.y)*height-size/2,size,size),Texture2D.whiteTexture);
                    }
                }
                if(hit)break;
            }
            GUI.color=old;
        }
        static void Detonate(Throw t)
        {
            if(t.Smoke){Screen(t.Id,t.Position,0);return;}
            Vector3 at=t.Position.ToLocalPosition();
            if(t.Auto!=null)DamageEffects.BlastFrag(.34f,at+Vector3.up*.085f,t.Source,PersistentID.None);
            else if(t.Local)VcsCredit.Grenade(t.Player,t.Source,at+Vector3.up*.085f);
            if(Render)VcsGrenadeEffects.Blast(at);
        }
        internal static void Tick()
        {
            VcsEquipmentSync.Tick();Think();
            if(Charging&&(Vcs.Roster||VcsView.Blocked||!VcsLink.Local||!VcsTransit.OnFoot(VcsLink.Local,VcsLink.Index)||
                VcsKit.Slot<6))Charging=false;
            for(int i=flying.Count-1;i>=0;i--)
            {
                var t=flying[i];var point=t.Position.ToLocalPosition();
                // Do not freeze a smoke canister in mid-air at the end of a high lob.
                float deadline=t.Smoke&&!t.Grounded?t.Fuse+6f:t.Fuse;
                while(t.Last+Step>t.Last&&t.Last+Step<=Mathf.Min(Time.time,deadline))
                {
                    t.Last+=Step;
                    if(t.Velocity.sqrMagnitude<.00001f)break;
                    if(Advance(ref point,ref t.Velocity,Step)&&t.Smoke)
                    {
                        t.Grounded=Physics.Raycast(point,Vector3.down,.24f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
                        if(t.Grounded&&t.Last>=t.Fuse)break;
                    }
                    if(t.Smoke&&t.Grounded&&t.Velocity.y>.8f)t.Grounded=false;
                }
                t.Position=point.ToGlobalPosition();
                if(t.Model)t.Model.transform.SetPositionAndRotation(point,Quaternion.Euler(t.Velocity.sqrMagnitude<.001f?85:Time.time*430,0,31));
                if(Time.time<t.Fuse+(t.Local?0:3)||t.Smoke&&!t.Grounded&&Time.time<t.Fuse+(t.Local?6:9))continue;
                flying.RemoveAt(i);Drop(t);
                if(t.Local){
                    if(!t.Smoke&&!ReferenceEquals(t.Auto,null)&&!Safe(t.Auto,t.Side,point))
                    {
                        // A friendly entered the area. Remove the remote replica
                        // at the same instant, without playing a detonation.
                        SquadNet.ForConnected((peer,p)=>Withdraw(peer,t.Id));
                        continue;
                    }
                    Broadcast(t,true);Detonate(t);
                }
            }
            TickSmoke();
        }
        static void Broadcast(Throw t,bool end)
        {
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            w.Write(t.Id);w.Write(t.Smoke);w.Write(end);
            w.Write(t.Position.x);w.Write(t.Position.y);w.Write(t.Position.z);
            w.Write(t.Velocity.x);w.Write(t.Velocity.y);w.Write(t.Velocity.z);
            var data=stream.ToArray();
            SquadNet.ForConnected((peer,p)=>
            {
                if(VcsEquipmentSync.Compatible(peer))SquadNet.SendAuthenticated(peer,Report,data);
            });
        }
        internal static void Receive(byte[] data)
        {
            if(data==null)return;
            if(data.Length!=30){ReceiveSupplement(data);return;}
            if(!VcsEquipmentSync.Current(false))return;
            using var r=new BinaryReader(new MemoryStream(data));
            var t=new Throw{Id=r.ReadUInt32(),Smoke=r.ReadBoolean()};bool end=r.ReadBoolean();
            t.Position=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            t.Velocity=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            if(!(t.Position.ToLocalPosition().sqrMagnitude<1e14f&&t.Velocity.sqrMagnitude<2500))return;
            if(!end){if(!t.Smoke||FindCloud(t.Id)==null)Spawn(t);return;}
            DropRemote(t.Id);
            Detonate(t);
        }
        static void DropRemote(uint id)
        {
            for(int i=flying.Count-1;i>=0;i--)
                if(!flying[i].Local&&flying[i].Id==id){Drop(flying[i]);flying.RemoveAt(i);}
        }
        internal static void ClearReports()
        {
            foreach(var t in flying)Drop(t);
            flying.Clear();ClearSmoke();
        }
        internal static void Clear()
        {
            VcsEquipmentSync.Clear();ClearAI();bags=new ConditionalWeakTable<Member,Pouch>();ResetInput();
            Tint=SmokeTint.Gray;
        }
    }
}
