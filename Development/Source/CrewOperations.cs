using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal enum CrewDuty { Routine, Fuel, Rearm, Inspect, Marshall, Unload, Recover, Clear, Brace, Shelter, Respond }

    // One observer per visible site. The native servicing and damage systems remain authoritative.
    internal sealed class CrewOperations
    {
        internal sealed class Visit
        {
            internal readonly Aircraft Plane;
            internal bool Seen,Parked;
            internal Vector3 Point;
            internal float FuelUntil,ArmsUntil,CheckUntil,CrashUntil;
            float fuel,health;
            bool failed,asked;
            internal Visit(Aircraft a,float now)
            {
                Plane=a;
                if(!a)return;
                fuel=a.GetFuelLevel();
                health=Health(a);
                a.OnRearmUnit+=Reload;
                a.onLoadoutChanged+=Reload;
                if(a.partDamageTracker!=null&&a.partDamageTracker.GetDetachedRatio()>.001f)CheckUntil=now+28;
            }
            void Reload()=>ArmsUntil=Time.time+16;
            internal void Release()
            {
                if(!Plane)return;
                Plane.OnRearmUnit-=Reload;
                Plane.onLoadoutChanged-=Reload;
            }
            internal void Observe(float now,float level,float hp,bool disabled,bool stationary,bool rearming)
            {
                if(level>fuel+.00002f)FuelUntil=now+13;
                if(rearming&&!asked)ArmsUntil=now+14;
                asked=rearming;
                if(hp<health-.001f)CheckUntil=now+32;
                if(disabled&&!failed)CrashUntil=now+26;
                failed=disabled;
                if(stationary&&!Parked)CheckUntil=Mathf.Max(CheckUntil,now+9);
                Parked=stationary;fuel=level;health=hp;
            }
        }
        readonly List<Visit> visitors=new List<Visit>();
        readonly List<DeckHand> hands;
        readonly Transform root;
        readonly Ship ship;
        readonly Airbase site;
        float hull=-1,alarm,incidentUntil;
        bool listening;
        Vector3 incident;
        internal bool Danger(float now)=>now<alarm||now<incidentUntil;
        internal CrewOperations(Transform root,List<DeckHand> hands,Ship ship,Airbase site)
        {this.root=root;this.hands=hands;this.ship=ship;this.site=site;}
        void Disabled(Unit unit)
        {
            if(!unit||!root||!(unit is Aircraft))return;
            var at=root.InverseTransformPoint(unit.transform.position);
            if(!OnSite(at,ship?28:58,6))return;
            Emergency(at,Time.time);
        }
        bool OnSite(Vector3 p,float distance,float vertical)
        {
            foreach(var h in hands)
            {
                if(!h.Root||!h.Root.gameObject.activeInHierarchy)continue;
                var d=CrewOperations.Nearest(h.Post,p)-p;
                if(Mathf.Abs(d.y)<vertical&&d.sqrMagnitude<=distance*distance)return true;
            }
            return false;
        }
        internal void Reset()
        {
            if(listening)UnitRegistry.onUnitDisabled-=Disabled;
            listening=false;
            foreach(var v in visitors)v.Release();
            visitors.Clear();hull=-1;alarm=incidentUntil=0;
        }
        internal void Alert(float now)=>alarm=Mathf.Max(alarm,now+9);
        internal void Emergency(Vector3 point,float now)
        {
            incident=point;incidentUntil=now+22;
        }
        static float Health(Unit unit)
        {
            float sum=0;
            var parts=unit.GetAllParts();
            if(parts!=null)foreach(var part in parts)if(part)sum+=Mathf.Max(0,part.hitPoints);
            return sum;
        }
        // Every response stays on an assigned, pre-cleared strip. Even the
        // emergency team must not take a shortcut across an active runway.
        internal static Vector3 Nearest(DeckPost post,Vector3 p)
        {
            Vector3 line=post.End-post.Local;
            return post.Local+line*Mathf.Clamp01(Vector3.Dot(p-post.Local,line)/Mathf.Max(.001f,line.sqrMagnitude));
        }
        void Send(DeckJob job,CrewDuty task,Vector3 p,float range,Transform stand=null)
        {
            DeckHand closest=null;
            float best=float.MaxValue;
            for(int i=0;i<hands.Count;i++)
            {
                var h=hands[i];
                if(h.Post.Job!=job||h.Request>=task||!h.Root.gameObject.activeInHierarchy)continue;
                float d=(Nearest(h.Post,p)-p).sqrMagnitude;
                if(d>range*range)continue;
                // Keep a neighbouring stand's technician free if this one is staffed.
                if(stand&&h.Stand!=stand)d+=range*range+1;
                if(d>=best)continue;
                best=d;closest=h;
            }
            closest?.Assign(task,p);
        }
        internal void Dispatch(Visit v,float now)
        {
            var p=v.Point;
            if(v.CrashUntil>now)
            {
                if(v.CrashUntil-4>incidentUntil)Emergency(p,v.CrashUntil-26);
                return;
            }
            if(!v.Parked)return;
            Transform stand=null;
            if(!ship)
            {
                var world=root.TransformPoint(p);
                float best=32*32;
                foreach(var h in hands)
                {
                    if(!h.Stand||!h.Root||!h.Root.gameObject.activeInHierarchy)continue;
                    float d=(h.Stand.position-world).sqrMagnitude;
                    if(d<best){best=d;stand=h.Stand;}
                }
            }
            if(v.FuelUntil>now)Send(DeckJob.Fuel,CrewDuty.Fuel,p,85,stand);
            if(v.ArmsUntil>now)
            {
                Send(DeckJob.Ordnance,CrewDuty.Rearm,p,85,stand);
                Send(DeckJob.Tractor,CrewDuty.Rearm,p,210);
            }
            if(v.CheckUntil>now)
            {
                Send(DeckJob.Mechanic,CrewDuty.Inspect,p,105,stand);
                Send(DeckJob.Handler,CrewDuty.Unload,p,85,stand);
            }
            if(Mathf.Max(v.CheckUntil,v.ArmsUntil,v.FuelUntil)>now)
                Send(DeckJob.Safety,CrewDuty.Marshall,p,100,stand);
        }
        internal void Traffic(Vector3 p,Vector3 forward,Vector3 velocity,float radius,bool rotor,bool powered,bool landing)
        {
            Vector3 next=p+velocity*1.6f;
            float width=Mathf.Clamp(radius*.7f+1,5,16);
            foreach(var h in hands)
            {
                if(h.Post.Job==DeckJob.Director)continue;
                var point=Nearest(h.Post,p);
                var offset=point-p;
                if(Mathf.Abs(offset.y)>28)continue;
                var dv=next-p;
                var miss=offset-dv*Mathf.Clamp01(Vector3.Dot(offset,dv)/Mathf.Max(.001f,dv.sqrMagnitude));
                float aft=-Vector3.Dot(offset,forward);
                bool wash=powered&&(rotor?offset.sqrMagnitude<(width+13)*(width+13):
                    aft>0&&aft<46&&(offset+forward*aft).sqrMagnitude<(width+aft*.18f)*(width+aft*.18f));
                if(wash)h.Assign(CrewDuty.Brace,p);
                else if(miss.sqrMagnitude<width*width)h.Assign(CrewDuty.Clear,p);
                else if(landing&&offset.sqrMagnitude<60*60&&(h.Post.Job==DeckJob.Watch||h.Post.Job==DeckJob.Safety))
                    h.Assign(CrewDuty.Recover,p);
            }
        }
        internal void Begin()
        {
            foreach(var h in hands)h.Request=CrewDuty.Routine;
        }
        internal void Finish(float now)
        {
            if(Danger(now))
            {
                foreach(var h in hands)
                    if(h.Post.Job!=DeckJob.Director&&(ship||now<alarm||(h.Post.Local-incident).sqrMagnitude<125*125))
                        h.Assign(CrewDuty.Shelter,incident);
                if(now>=alarm&&now<incidentUntil)Send(DeckJob.Rescue,CrewDuty.Respond,incident,ship?260:125);
                else if(now<alarm)foreach(var h in hands)
                    if(h.Duty==CrewDuty.Respond)h.EndResponse();
            }
            foreach(var h in hands)h.Commit(now);
        }
        internal void Update(float now)
        {
            if(!listening){UnitRegistry.onUnitDisabled+=Disabled;listening=true;}
            Begin();
            if(ship)
            {
                float hp=Health(ship);
                if(hull>=0&&hp<hull-.01f)Alert(now);
                hull=hp;
            }
            foreach(var v in visitors)v.Seen=false;
            var all=UnitRegistry.allAircraft;
            if(all!=null)for(int j=0;j<all.Count;j++)
            {
                var a=all[j];
                if(!a||!a.gameObject.activeInHierarchy||!a.definition)continue;
                var pos=a.transform.position;
                if(ship&&(pos-root.position).sqrMagnitude>220*220)continue;
                if(!ship&&(pos-root.position).sqrMagnitude>4700*4700)continue;
                var p=root.InverseTransformPoint(pos);
                if(ship)
                {
                    if(p.y<hands[0].Post.Local.y-2||p.y>hands[0].Post.Local.y+35)continue;
                }
                if(!OnSite(p,ship?72:110,36))continue;
                var relative=(a.rb?a.rb.linearVelocity:Vector3.zero)-(ship&&ship.rb?ship.rb.GetPointVelocity(pos):Vector3.zero);
                var velocity=root.InverseTransformDirection(relative);
                bool down=a.radarAlt<.65f||a.IsLanded();
                bool pad=a.autopilot is AutopilotHelo||a.definition is AircraftDefinition def&&def.aircraftParameters.verticalLanding;
                float throttle=a.GetInputs()?.throttle??0;
                bool parked=down&&relative.sqrMagnitude<.85f&&throttle<.32f;
                if(!parked&&!a.disabled)
                    Traffic(p,root.InverseTransformDirection(a.transform.forward),velocity,a.maxRadius,pad,
                        throttle>.31f||pad&&!down,!down&&velocity.y<-.45f);
                if(!down&&!a.disabled)continue;
                if(a.disabled&&!OnSite(p,ship?30:64,7))continue;
                Visit current=null;
                for(int k=0;k<visitors.Count;k++)if(visitors[k].Plane==a){current=visitors[k];break;}
                if(current==null)
                {
                    if(a.disabled)continue; // Old wrecks must not restart a response when the camera returns.
                    current=new Visit(a,now);visitors.Add(current);
                }
                current.Point=p;current.Seen=true;
                current.Observe(now,a.disabled?0:a.GetFuelLevel(),Health(a),a.disabled,parked&&!a.disabled,a.HasRequestedRearm);
                if(a.disabled||!site||!site.CurrentHQ||site.CurrentHQ==a.NetworkHQ)Dispatch(current,now);
            }
            for(int i=visitors.Count-1;i>=0;i--)
            {
                var v=visitors[i];
                if(v.Seen)continue;
                if(v.Plane&&v.Plane.disabled&&v.Parked)Emergency(v.Point,now);
                v.Release();visitors.RemoveAt(i);
            }
            Finish(now);
        }
    }
}
