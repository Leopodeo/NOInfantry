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
        internal const int Capacity=FpvSquad.Capacity;
        internal const float LinkRange=FpvSquad.LinkRange;
        const float Step=1f/90;
        internal enum Event:byte { Idle, Flying, Impact, Lost, Battery, Blocked, Out, Unavailable, Failed, Discarded, Intercepted }
        internal sealed class Flight
        {
            internal Squad Owner;
            internal bool Active;
            internal int Left
            {
                get=>Owner?.Fpv?.Left??Capacity;
                set{if(Owner?.Fpv!=null)Owner.Fpv.Left=Mathf.Min(Owner.Fpv.Left,value);}
            }
            internal Event Status;
            internal uint Lease,Sequence,Frame,FlightId;
            internal float LastInput,NextPacket,LastPacket,NextAction,LastChange,Debt,Pending;
            internal float Motor,Age,Battery,Range,Altitude,Scan;
            internal Vector3 Velocity,Correction,AngularVelocity;
            internal Quaternion Rotation=Quaternion.identity,Received=Quaternion.identity;
            internal float Yaw=>Rotation.eulerAngles.y;
            internal float Roll=>Mathf.DeltaAngle(0,Rotation.eulerAngles.z);
            internal GlobalPosition Position;
            internal Controls Input;
            internal FpvSquad.View Model;
            internal float Signal=>Mathf.Clamp01(1-Mathf.Pow(Range/LinkRange,2));
            internal void Change(Event status)
            {
                Status=status;LastChange=Time.unscaledTime;Pending=0;
            }
        }
        internal struct Controls
        {
            internal Quaternion Aim;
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
        internal static bool Team(Squad s)=>s&&(uint)s.SpecIndex<Catalog.Specs.Length&&s.Spec?.Key==Key;
        internal static bool Ready(Squad s)=>Team(s)&&s.Initialized&&s.Vehicle&&!s.Vehicle.disabled&&
            s.Mode==SquadMode.Ground&&s.AliveCount>0;
        internal static Flight Find(Squad s)=>s&&flights.TryGetValue(s,out var f)?f:null;
        static Flight Get(Squad s)
        {
            if(!flights.TryGetValue(s,out var f))flights[s]=f=new Flight{Owner=s};
            return f;
        }
        internal static int Stock(Squad s)=>s?.Fpv?.Left??Capacity;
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
            if(f.Owner.Fpv==null)return Event.Unavailable;
            if(f.Left<=0)return Event.Out;
            if(!Payload||detonate==null||!Spawner.i)return Event.Unavailable;
            var s=f.Owner;
            var start=VcsLink.MemberFeet(s,VcsLink.ControlledMember(s))+Vector3.up*1.36f;
            var pos=start+Vector3.up*1.14f+Quaternion.Euler(0,heading,0)*Vector3.forward*.74f;
            var path=pos-start;
            if(Physics.SphereCast(start,.23f,path.normalized,out var obstruction,path.magnitude,
                    ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)&&WalkSurface.Owner(obstruction.collider)!=s.Vehicle||
               Physics.CheckSphere(pos,.27f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                return Event.Blocked;
            f.Position=pos.ToGlobalPosition();f.Rotation=Quaternion.Euler(0,heading,0);
            f.AngularVelocity=Vector3.zero;
            f.Input=new Controls{Aim=f.Rotation};
            // Brief hand toss. The pilot has to add power to stay in flight.
            f.Motor=0;f.Velocity=Vector3.up*5.2f;f.Battery=1;
            f.LastInput=Time.unscaledTime;f.Range=0;
            f.Age=f.Debt=f.Scan=0;f.Active=true;airborne.Add(f);f.Left--;f.FlightId++;
            return Event.Flying;
        }
        static void End(Flight f,Event reason)
        {
            if(!f.Active)return;
            f.Active=false;airborne.Remove(f);f.Change(reason);f.NextAction=Time.unscaledTime+.85f;
            f.Model?.Dispose();f.Model=null;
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

        // The mouse rotates the commanded airframe on its own axes. Quaternions
        // keep yaw, pitch and continuous roll well-defined through inverted flight.
        internal static void Attitude(Flight f,Quaternion aim,float dt)
        {
            var error=Quaternion.Inverse(f.Rotation)*aim;
            if(error.w<0)error=new Quaternion(-error.x,-error.y,-error.z,-error.w);
            error.ToAngleAxis(out float angle,out var axis);
            var target=angle>.001f?Vector3.ClampMagnitude(axis*(angle*19),420):Vector3.zero;
            f.AngularVelocity=Vector3.MoveTowards(f.AngularVelocity,target,dt*5600);
            float speed=f.AngularVelocity.magnitude;
            if(speed>.001f)f.Rotation=(f.Rotation*Quaternion.AngleAxis(speed*dt,f.AngularVelocity/speed)).normalized;
        }
        internal static void Integrate(Flight f,float dt,bool idle)
        {
            Attitude(f,idle?f.Rotation:f.Input.Aim,dt);
            // Signed motor response. Reversing must spin down through zero.
            // There is no velocity target, automatic leveling or altitude hold.
            float throttle=idle?0:f.Input.Throttle;
            float demand=throttle*(throttle<0?22:32);
            bool slowing=Mathf.Abs(demand)<Mathf.Abs(f.Motor)||demand*f.Motor<0;
            f.Motor=Mathf.Lerp(f.Motor,demand,1-Mathf.Exp(-dt*(slowing?14:7.8f)));
            var body=Quaternion.Inverse(f.Rotation)*f.Velocity;
            var drag=body*(.068f+.0037f*body.magnitude);
            drag.y+=.004f*body.y*Mathf.Abs(body.y);
            var acceleration=Physics.gravity+f.Rotation*(Vector3.up*f.Motor-drag);
            f.Velocity+=acceleration*dt;
            f.Battery=Mathf.Clamp01(1-(f.Age+dt)/FpvSquad.Endurance);
            f.Age+=dt;
        }
        static void Advance(Flight f)
        {
            var s=f.Owner;
            if(!Ready(s)||VcsLink.Assignment(s)!=f.Lease||!PilotValid(s)||!VcsLink.Controller(s))
            {End(f,Event.Lost);return;}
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
                if(move.sqrMagnitude>.00000001f&&Physics.SphereCast(from,.135f,move.normalized,out var hit,move.magnitude,
                    ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                {
                    if(f.Age<.65f||(f.Position-s.Vehicle.GlobalPosition()).sqrMagnitude<36){End(f,Event.Discarded);return;}
                    Impact(f,hit);return;
                }
                f.Position+=move;
            }
            if(f.Battery<=0){End(f,Event.Battery);return;}
            if(f.Range>LinkRange||!ReconDrones.ValidPoint(f.Position)){End(f,Event.Lost);return;}
            if(Time.unscaledTime>=f.NextPacket)Publish(f,false);
        }

        static uint pilotToken,pilotDrone;
        static Quaternion aim;
        static float sendAfter,cut;
        static int previousPower;
        static int inputFrame=-1;
        internal static float Cut=>Mathf.Clamp01(cut/.8f);
        internal static void Pilot(Squad s)
        {
            var f=Get(s);
            if(!f.Active)
            {
                cut=0;
                if(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)||VcsPad.Confirm)
                    Submit(s,Command.Launch,new Controls{Aim=Quaternion.Euler(0,Vcs.Yaw,0)});
                else
                {
                    Vcs.Yaw+=Input.GetAxisRaw("Mouse X")*Vcs.LookScale+VcsPad.Look.x*2.3f;
                    Vcs.Pitch=Mathf.Clamp(Vcs.Pitch+(Vcs.LookInverted?1:-1)*(Input.GetAxisRaw("Mouse Y")*Vcs.LookScale+VcsPad.Look.y*2.3f),-78,76);
                }
                return;
            }
            if(pilotToken!=VcsLink.Assignment(s)||pilotDrone!=f.FlightId||inputFrame<Time.frameCount-1)
            {
                pilotToken=VcsLink.Assignment(s);pilotDrone=f.FlightId;
                aim=f.Rotation;cut=sendAfter=0;previousPower=0;
            }
            inputFrame=Time.frameCount;
            cut=Input.GetKey(KeyCode.X)||VcsPad.CrewModifier?cut+Time.deltaTime:0;
            if(cut>=.8f){Submit(s,Command.Cut,default);cut=0;return;}
            int Held(KeyCode k)=>Input.GetKey(k)?1:0;
            float dx=Input.GetAxisRaw("Mouse X")*Vcs.LookScale;
            float dy=(Vcs.LookInverted?1:-1)*(Input.GetAxisRaw("Mouse Y")*Vcs.LookScale+VcsPad.Look.y*2.3f);
            float dt=Mathf.Min(.055f,Time.deltaTime);
            float yaw=(Held(KeyCode.D)-Held(KeyCode.A))*125f*dt+VcsPad.Look.x*2.3f;
            float bank=-dx-VcsPad.Move.x*195f*dt;
            var delta=Quaternion.Euler(dy,yaw,bank);
            aim=(aim*delta).normalized;
            // Do not queue a long spin behind an unusually large mouse flick.
            aim=Quaternion.RotateTowards(f.Rotation,aim,80);
            float power=Mathf.Clamp(Held(KeyCode.W)-Held(KeyCode.S)+VcsPad.FpvPower,-1,1);
            var input=new Controls{Aim=aim,Throttle=power};
            int sign=power>.005f?1:power<-.005f?-1:0;
            if(!s.Server)
            {
                f.Input=input;f.LastInput=Time.unscaledTime;
                if(Time.unscaledTime<sendAfter&&sign==previousPower)return;
            }
            previousPower=sign;sendAfter=Time.unscaledTime+.033f;
            Submit(s,Command.Fly,input);
        }
        internal static void Leave(Squad s)
        {
            if(Live(s)&&s==VcsLink.Local)
                Submit(s,Command.Fly,new Controls{Aim=Find(s).Rotation});
            inputFrame=-1;cut=0;
        }
        internal static bool Camera(Squad s,CameraStateManager manager)
        {
            var f=Find(s);
            if(f==null||!f.Active)return false;
            // Rigid nose camera. No independent gimbal or simulated screen roll.
            manager.transform.SetPositionAndRotation(f.Position.ToLocalPosition()+f.Rotation*new Vector3(0,.01f,.154f),
                f.Rotation*Quaternion.Euler(-10,0,0));
            manager.SetDesiredFoV(76,76);
            return true;
        }
        internal static void Tick()
        {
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
                {airborne.Remove(f);f.Model?.Dispose();expired.Add(s);continue;}
                if(!f.Active)continue;
                f.Range=(f.Position-s.Vehicle.GlobalPosition()).magnitude;
                if(s.Server)Advance(f);
                else Interpolate(f);
                if(!f.Active)continue;
                if(Time.time>=f.Scan)
                {
                    f.Scan=Time.time+.09f;
                    var p=f.Position.ToLocalPosition();
                    f.Altitude=Physics.Raycast(p,Vector3.down,out var hit,3000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,
                        QueryTriggerInteraction.Ignore)?hit.distance:Mathf.Max(0,p.y-Datum.LocalSeaY);
                }
                if(!GameManager.IsHeadless&&SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    Present(f,VcsScout.Open&&s==VcsLink.Local);
                }
            }
            foreach(var s in expired)flights.Remove(s);
            expired.Clear();
        }
        internal static void Clear()
        {
            foreach(var f in flights.Values)f.Model?.Dispose();
            airborne.Clear();VcsHud.ReleaseFpv();nextRefresh=0;flights.Clear();expired.Clear();pilotToken=pilotDrone=0;cut=0;inputFrame=-1;payload=null;
        }
    }
}


