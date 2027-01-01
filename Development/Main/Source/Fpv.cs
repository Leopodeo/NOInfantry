using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    // One airframe in flight and one store per squad, independent of the current
    // operator. Only the server consumes stock, sweeps the world or creates rounds.
    internal static partial class VcsFpv
    {
        internal const string Key=FpvSquad.Key;
        internal const string WingKey=FpvSquad.WingKey;
        internal const int Capacity=FpvSquad.Capacity;
        internal const float LinkRange=FpvSquad.LinkRange;
        const float Step=1f/90;
        internal enum Event:byte { Idle, Flying, Impact, Lost, Battery, Blocked, Out, Unavailable, Failed, Discarded, Intercepted }
        internal sealed class Flight
        {
            internal Squad Owner;
            internal bool Active;
            internal bool Wing;
            internal float CameraFov;
            // The host simulates at 90 Hz while a local monitor may present
            // faster or out of phase. Use the fractional tick for the eye
            // only. Predicted peers already advance once per rendered frame.
            internal float EyeDelta=>Owner&&Owner.Server?Mathf.Clamp(Debt,0,Step):0;
            internal Quaternion EyePose=>FpvManual.AtTime(Rotation,AngularVelocity,EyeDelta);
            internal Quaternion Lens=>EyePose*Quaternion.Euler(Wing?2:-10,0,0);
            internal float ForwardSpeed=>Vector3.Dot(Velocity,Rotation*Vector3.forward);
            internal int Left
            {
                get=>Stock(Owner);
                set{if(Owner&&Owner.Server&&Owner.Fpv!=null)Owner.Fpv.SetReserve(value);}
            }
            internal Event Status;
            internal uint Lease,Sequence,Frame,FlightId,ReportedLease;
            internal float LastInput,NextPacket,LastPacket,NextAction,LastChange,Debt,Pending;
            internal float Motor,Age,Battery,Range,Altitude,Scan;
            internal Vector3 Velocity,Correction,AngularVelocity;
            internal Quaternion Rotation=Quaternion.identity,Received=Quaternion.identity;
            internal float Yaw=>Rotation.eulerAngles.y;
            internal float Roll=>Mathf.DeltaAngle(0,Rotation.eulerAngles.z);
            internal GlobalPosition Position;
            internal Controls Input;
            internal readonly PilotLink Radio=new();
            internal ReconDroneAirframe Airframe;
            internal uint AirframeId,Track,TrackNet,TrackSeq;
            internal GlobalPosition TrackFix;
            internal float TrackTime,NextFix;
            internal Collider Surface;
            internal float Signal=>Mathf.Clamp01(1-Mathf.Pow(Range/LinkRange,2));
            internal void Change(Event status)
            {
                Status=status;LastChange=Time.unscaledTime;Pending=0;
            }
        }
        internal struct Controls
        {
            internal Quaternion Aim; // Launch heading only.
            internal uint Track,TrackNet;
            internal Vector3 Rates;
            internal float Throttle;
        }
        static readonly Dictionary<Squad,Flight> flights=new();
        static readonly List<Squad> expired=new();
        static readonly System.Reflection.MethodInfo detonate=AccessTools.Method(typeof(Missile),"Detonate");
        static MissileDefinition payload;
        internal static MissileDefinition Payload
        {
            get
            {
                if(!payload&&Encyclopedia.i)
                    foreach(var d in Encyclopedia.i.missiles)
                        if(d&&d.jsonKey=="AGM1"){payload=d;break;}
                return payload;
            }
        }
        internal static bool Team(Squad s)=>s&&(uint)s.SpecIndex<Catalog.Specs.Length&&FpvSquad.Supports(s.Spec?.Key);
        internal static bool WingTeam(Squad s)=>s&&(s.Fpv?.Wing??((uint)s.SpecIndex<Catalog.Specs.Length&&s.Spec?.Key==WingKey));
        internal static int Maximum(Squad s)=>s?.Fpv?.Maximum??(Team(s)?FpvSquad.MaxFor(s.Spec.Key):0);
        internal static bool Ready(Squad s)=>Team(s)&&s.Initialized&&s.Vehicle&&!s.Vehicle.disabled&&
            s.Mode==SquadMode.Ground&&s.AliveCount>0;
        internal static Flight Find(Squad s)=>s&&flights.TryGetValue(s,out var f)?f:null;
        static Flight Get(Squad s)
        {
            if(!flights.TryGetValue(s,out var f))flights[s]=f=new Flight{Owner=s,Wing=WingTeam(s)};
            return f;
        }
        internal static int Stock(Squad s)=>s?.Fpv?.Left??Maximum(s);
        internal static bool Live(Squad s)=>Find(s)?.Active==true;
        static bool PilotValid(Squad s)
        {
            int index=VcsLink.ControlledMember(s);
            if(!Ready(s)||!VcsRules.Eligible(s,index))return false;
            var m=s.Members[index];
            return !FieldOperators.Detached(m)&&!VcsMedical.Assisting(m)&&!VcsMedical.Down(m)&&!VcsMedical.Dragging(m);
        }
        static Event Launch(Flight f,float heading)
        {
            if(f.Owner.Fpv==null||f.Owner.Fpv.InFlight)return Event.Unavailable;
            if(f.Left<=0)return Event.Out;
            if(!Payload||detonate==null||!Spawner.i)return Event.Unavailable;
            var s=f.Owner;
            var start=VcsLink.MemberFeet(s,VcsLink.ControlledMember(s))+Vector3.up*1.36f;
            var rot=Quaternion.Euler(f.Wing?-14:0,heading,0);
            var pos=start+Vector3.up*1.14f+Quaternion.Euler(0,heading,0)*Vector3.forward*(f.Wing?1.06f:.74f);
            var path=pos-start;
            if(Physics.SphereCast(start,.23f,path.normalized,out var obstruction,path.magnitude,
                    ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)&&WalkSurface.Owner(obstruction.collider)!=s.Vehicle||
               (f.Wing?Physics.CheckCapsule(pos,pos+rot*Vector3.forward*5f,.5f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore):
                   Physics.CheckSphere(pos,.27f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)))
                return Event.Blocked;
            f.Position=pos.ToGlobalPosition();f.Rotation=rot;
            if(!Attach(f,pos))return Event.Unavailable;
            f.AngularVelocity=f.Correction=Vector3.zero;
            ClearTrack(f);f.TrackSeq=0;
            f.Input=default;
            f.Motor=f.Wing?12f:0;
            f.Velocity=f.Wing?FpvFlight.WingLaunch(rot):Vector3.up*5.2f;
            f.CameraFov=f.Wing?70:76;f.Battery=1;
            f.LastInput=Time.unscaledTime;f.Range=0;
            f.Age=f.Debt=f.Scan=0;f.Active=true;f.Left--;f.FlightId++;
            return Event.Flying;
        }
        static void End(Flight f,Event reason)
        {
            if(!f.Active)return;
            ClearTrack(f);f.Active=false;f.Change(reason);f.NextAction=Time.unscaledTime+.85f;
            Retire(f);
            Publish(f,true);
        }
        static void Impact(Flight f,RaycastHit hit)
        {
            // Consume first. Reentrant damage callbacks cannot detonate it twice.
            var s=f.Owner;
            var player=VcsLink.Controller(s);
            var heading=f.Velocity.sqrMagnitude>.04f?Quaternion.LookRotation(f.Velocity):f.Rotation;
            var target=WalkSurface.Owner(hit.collider);
            End(f,Event.Impact);
            if(!s||!s.Vehicle||!Payload||!Spawner.i)return;
            var round=Spawner.i.SpawnMissile(Payload,hit.point,heading,Vector3.zero,target,s.Vehicle);
            if(!round){f.Change(Event.Failed);Publish(f,true);return;}
            VcsCredit.Charge(player,s.Vehicle.persistentID,round);
            round.Arm();
            detonate.Invoke(round,new object[]{hit.normal,true,hit.collider.gameObject.layer==PhysicsLayers.Statics});
        }

        // Both client prediction and server simulation consume body rates.
        // The wing's first fraction of rail flight bridges launch latency.
        static void StepBody(Flight f,Vector3 rates,float throttle,float dt)
        {
            if(f.Wing&&f.Track!=0){FollowTrack(f,dt);return;}
            if(f.Wing&&f.Age<.65f)throttle=Mathf.Max(.58f,throttle);
            FpvManual.Step(f.Wing,f.FlightId,f.Age,ref f.Rotation,ref f.AngularVelocity,
                ref f.Velocity,ref f.Motor,rates,throttle,dt);
        }
        internal static void Integrate(Flight f,float dt,bool idle)
        {
            var sample=NextInput(f,dt,idle);
            StepBody(f,sample.Rates,sample.Throttle,dt);
            f.Battery=Mathf.Clamp01(1-(f.Age+dt)/FpvSquad.Endurance);
            f.Age+=dt;
        }
        static void Advance(Flight f)
        {
            var s=f.Owner;
            if(!Ready(s)||VcsLink.Assignment(s)!=f.Lease||!PilotValid(s)||!VcsLink.Controller(s))
            {End(f,Event.Lost);return;}
            if(!f.Airframe||!f.Airframe.FpvOperational){End(f,Event.Intercepted);return;}
            MaintainTrack(f);
            bool idle=Time.unscaledTime-f.LastInput>.28f;
            f.Debt=Mathf.Min(.3f,f.Debt+Time.deltaTime);
            while(f.Debt>=Step)
            {
                f.Debt-=Step;
                Integrate(f,Step,idle);
                var from=f.Position.ToLocalPosition();
                var move=f.Velocity*Step;
                if(f.Battery<=0){End(f,Event.Battery);return;}
                if((f.Position+move-s.Vehicle.GlobalPosition()).sqrMagnitude>LinkRange*LinkRange){End(f,Event.Lost);return;}
                if(f.Airframe.FpvContact(from,move,out var hit))
                {
                    if(f.Age<.65f||(f.Position-s.Vehicle.GlobalPosition()).sqrMagnitude<36){End(f,Event.Discarded);return;}
                    Impact(f,hit);return;
                }
                f.Position+=move;
            }
            if(f.Battery<=0){End(f,Event.Battery);return;}
            if(f.Range>LinkRange||!ReconDrones.ValidPoint(f.Position)){End(f,Event.Lost);return;}
            f.Airframe.PlaceFpv(f.Position,f.Rotation,f.Velocity,f.Motor);
            if(Time.unscaledTime>=f.NextPacket)Publish(f,false);
        }

        static uint pilotToken,pilotDrone;
        static float cut;
        static int inputFrame=-1;
        internal static float Cut=>Mathf.Clamp01(cut/.8f);
        internal static void Pilot(Squad s)
        {
            var f=Get(s);
            if(!f.Active)
            {
                cut=0;
                if((!VcsScout.MouseOnMap&&VcsFpvHands.CanLaunch&&Input.GetMouseButtonDown(0))||Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)||VcsPad.Confirm)
                    Submit(s,Command.Launch,new Controls{Aim=Quaternion.Euler(0,Vcs.Yaw,0)});
                else
                {
                    Vcs.Yaw+=Input.GetAxisRaw("Mouse X")*Vcs.LookScale+VcsPad.Look.x*2.3f;
                    Vcs.Pitch=Mathf.Clamp(Vcs.Pitch+(Vcs.LookInverted?1:-1)*(Input.GetAxisRaw("Mouse Y")*Vcs.LookScale+VcsPad.Look.y*2.3f),-78,76);
                }
                return;
            }
            if(Time.unscaledTime<f.Pending)return; // reliable discard awaiting receipt
            if(pilotToken!=VcsLink.Assignment(s)||pilotDrone!=f.FlightId||inputFrame<Time.frameCount-1)
            {
                pilotToken=VcsLink.Assignment(s);pilotDrone=f.FlightId;
                cut=0;
            }
            inputFrame=Time.frameCount;
            if(f.Wing&&!VcsScout.MouseOnMap&&Input.GetKeyDown(KeyCode.E))
            {
                if(f.Track!=0)Submit(s,Command.Select,default);
                else if(VcsHud.Highlighted(f,out var pick))Submit(s,Command.Select,pick);
                else Vcs.Notify("Centre a reported contact to lock");
            }
            cut=Input.GetKey(KeyCode.X)||VcsPad.CrewModifier?cut+Time.deltaTime:0;
            if(cut>=.8f){Submit(s,Command.Cut,default);cut=0;return;}
            int Held(KeyCode k)=>Input.GetKey(k)?1:0;
            // The map pointer borrows the mouse only. Keep the sticks, yaw,
            // throttle and multiplayer flight packets live throughout.
            float scale=VcsScout.MouseOnMap?0f:Vcs.LookScale;
            float dx=Input.GetAxisRaw("Mouse X")*scale;
            float dy=(Vcs.LookInverted?1:-1)*(Input.GetAxisRaw("Mouse Y")*scale+VcsPad.Look.y*2.3f);
            float dt=Mathf.Clamp(Time.deltaTime,.001f,.10f);
            float yaw=(Held(KeyCode.D)-Held(KeyCode.A))*(f.Wing?66:125)+VcsPad.Look.x*2.3f/dt;
            float bank=-dx/dt-VcsPad.Move.x*(f.Wing?146:195);
            float limit=f.Wing?205:420;
            var rates=new Vector3(Mathf.Clamp(dy/dt,-limit,limit),Mathf.Clamp(yaw,-limit,limit),Mathf.Clamp(bank,-limit,limit));
            float power=Mathf.Clamp(Held(KeyCode.W)-Held(KeyCode.S)+VcsPad.FpvPower,-1,1);
            Submit(s,Command.Fly,new Controls{Rates=rates,Throttle=power});
        }
        internal static void Leave(Squad s)
        {
            if(Live(s)&&s==VcsLink.Local)
                Submit(s,Command.Fly,default);
            inputFrame=-1;cut=0;
        }
        internal static bool Camera(Squad s,CameraStateManager manager)
        {
            var f=Find(s);
            if(f==null||!f.Active)return false;
            // Both cameras are hard-mounted to the eye on their own fuselage.
            var pose=f.EyePose;
            var center=f.Position.ToLocalPosition()+f.Velocity*f.EyeDelta;
            manager.transform.SetPositionAndRotation(center+pose*new Vector3(0,.01f,f.Wing?.79f:.154f),
                pose*Quaternion.Euler(f.Wing?2:-10,0,0));
            manager.SetDesiredFoV(f.CameraFov,f.CameraFov);
            return true;
        }
        internal static void Tick()
        {
            ReconDroneAirframe.Riding??=IsRiding;
            FpvTrackingError.PlayerGun??=PlayerGun;
            FpvSquad.Manual??=s=>VcsLink.Assignment(s)!=0||Live(s);
            if(Time.unscaledTime>=nextRefresh&&VcsLink.AnyLease&&NetworkManagerNuclearOption.i.Server.Active)
            {
                nextRefresh=Time.unscaledTime+.55f;
                VcsLink.ForControllers(Refresh);
            }
            if(flights.Count==0)return;
            foreach(var pair in flights)
            {
                var s=pair.Key;var f=pair.Value;
                if(!s||!s.Vehicle||s.Vehicle.disabled||s.AliveCount==0)
                {Retire(f);expired.Add(s);continue;}
                if(!f.Active)continue;
                f.Range=(f.Position-s.Vehicle.GlobalPosition()).magnitude;
                if(s.Server)Advance(f);
                else if(VcsLink.Local!=s||VcsLink.Assignment(s)!=f.Lease)
                {f.Active=false;f.AirframeId=0;f.Change(Event.Lost);}
                else Interpolate(f);
                if(!f.Active)continue;
                float speed=f.Velocity.sqrMagnitude;
                float fov=f.Wing?Mathf.SmoothStep(70,76,Mathf.InverseLerp(576,4356,speed)):
                    Mathf.SmoothStep(76,81,Mathf.InverseLerp(144,2304,speed));
                f.CameraFov=Mathf.Lerp(f.CameraFov,fov,1-Mathf.Exp(-5*Time.deltaTime));
                if(Time.time>=f.Scan)
                {
                    f.Scan=Time.time+.09f;
                    var p=f.Position.ToLocalPosition();
                    f.Altitude=Physics.Raycast(p,Vector3.down,out var hit,3000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,
                        QueryTriggerInteraction.Ignore)?hit.distance:Mathf.Max(0,p.y-Datum.LocalSeaY);
                }
            }
            foreach(var s in expired)flights.Remove(s);
            expired.Clear();
        }
        internal static void Clear()
        {
            foreach(var f in flights.Values)Retire(f);
            FpvTrackingError.PlayerGun=null;
            ReconDroneAirframe.Riding=null;VcsHud.ReleaseFpv();nextRefresh=0;flights.Clear();expired.Clear();pilotToken=pilotDrone=0;cut=0;inputFrame=-1;payload=null;
        }
    }
}


